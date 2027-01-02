using Content.Arcane.Server.Fishing.Weather;
using Content.Arcane.Shared.Bitrunning;
using Content.Arcane.Shared.Bitrunning.Components;
using Content.Arcane.Shared.Fishing;
using Content.Arcane.Shared.Fishing.Weather;
using Content.Goobstation.Shared.Fishing.Components;
using Content.Goobstation.Shared.Fishing.Events;
using Content.Goobstation.Shared.Fishing.Systems;
using Content.Shared.ActionBlocker;
using Content.Shared.EntityTable;
using Content.Shared.Hands;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Item;
using Content.Shared.Mind;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Random.Helpers;
using Content.Trauma.Common.Knowledge.Systems;
using Content.Trauma.Shared.Knowledge.Systems;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Arcane.Server.Fishing;

/// <summary>
/// Owns opt-in, server-authoritative float sessions. Existing fishing uses its own unchanged cycle.
/// </summary>
public sealed partial class FloatCycleSystem : EntitySystem
{
    private static readonly EntProtoId ThrowingKnowledge = "ThrowingKnowledge";
    private static readonly TimeSpan CastTimeout = TimeSpan.FromSeconds(8);
    private static readonly TimeSpan InputLease = TimeSpan.FromMilliseconds(600);
    private static readonly TimeSpan InputInterval = TimeSpan.FromMilliseconds(160);
    private static readonly TimeSpan ViewInterval = TimeSpan.FromMilliseconds(250);
    private static readonly TimeSpan ViewHeartbeat = TimeSpan.FromSeconds(1);
    private const float LandingDistance = 3f;
    private const float ReelSpeed = 1.7f;
    private const float PayoutSpeed = 0.15f;
    private const float PayoutEpsilon = 0.0001f;
    private const float CautiousBiteDelaySeconds = 0.6f;

    [Dependency] private ActionBlockerSystem _actions = default!;
    [Dependency] private EntityTableSystem _tables = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private FishingMapEnvironmentSystem _environment = default!;
    [Dependency] private SharedFishingSystem _fishing = default!;
    [Dependency] private FishingRigSystem _rigs = default!;
    [Dependency] private PrivateEmeraldE3LeaseSystem _e3 = default!;
    [Dependency] private PrivateStationFloatProjectionSystem _projection = default!;
    [Dependency] private PublicTexasProjectionResultSystem _publicTexas=default!;
    [Dependency] private LoneStarLoanerAuthoritySystem _loanerAuthority = default!;
    [Dependency] private SharedFishingWaterSystem _water = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedKnowledgeSystem _knowledge = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedMindSystem _minds = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private readonly Dictionary<EntityUid, Session> _sessions = new();
    private uint _nonce;
    private readonly List<Session> _updateSessions = new();
    private bool _updatingSessions;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<FishingRodComponent, ExternalFishingCastAttemptEvent>(OnCastAttempt);
        SubscribeLocalEvent<FishingRodComponent, ExternalFishingCastEvent>(OnCast);
        SubscribeLocalEvent<FishingRodComponent, ExternalFishingRodActionEvent>(OnRodAction);
        SubscribeLocalEvent<FishingRodComponent, HandDeselectedEvent>(OnReservedRodDeselected);
        SubscribeLocalEvent<FishingRodComponent, GotUnequippedHandEvent>(OnReservedRodUnequipped);
        SubscribeLocalEvent<PlayerDetachedEvent>(OnDetached);
        InitializeMeasuredDrag();
        SubscribeNetworkEvent<FloatCycleInputEvent>(OnNetworkInput);
    }

    private void OnCastAttempt(Entity<FishingRodComponent> rod, ref ExternalFishingCastAttemptEvent args)
    {
        args.Allowed = false;
        if (rod.Comp.FishingLure is not null ||
            _sessions.TryGetValue(args.Actor, out var current) && current.BaitDebitInProgress ||
            !TryPlanCast(rod, args.Actor, args.Target, out var plan))
            return;

        args.Allowed = TryReserveBait(rod.Owner, plan, out _);
        if (!args.Allowed && MetaData(rod.Owner).EntityPrototype?.ID == MudwaterLoanerRuntimeComponent.Prototype)
            _mudwaterBait.PopupMissing(args.Actor, rod.Owner);
    }

    private void OnCast(Entity<FishingRodComponent> rod, ref ExternalFishingCastEvent args)
    {
        // A start must name the actual newly assigned lure and its server-set ownership.
        // Ignore replayed start callbacks without replacing the session or deleting its lure.
        if (rod.Comp.FishingLure != args.Lure || TerminatingOrDeleted(args.Lure) ||
            !TryComp<FishingLureComponent>(args.Lure, out var lure) || !lure.ExternalCycle ||
            lure.FishingRod != rod.Owner || lure.Fisher != args.Actor ||
            _sessions.TryGetValue(args.Actor, out var current) && current.Lure == args.Lure)
        {
            return;
        }

        if (!TryPlanCast(rod, args.Actor, args.Target, out var plan))
        {
            EndUntrackedCast(rod, args.Lure, args.Actor);
            return;
        }

        if (_sessions.TryGetValue(args.Actor, out var old))
        {
            if (old.Lure == args.Lure)
                return;
            if (old.BaitDebitInProgress)
            {
                EndUntrackedCast(rod, args.Lure, args.Actor);
                return;
            }
            var prototype = MetaData(rod.Owner).EntityPrototype?.ID;
            var revalidateLoaner = prototype == LoneStarLoanerRuntimeComponent.FittedPrototype ||
                                   prototype == MudwaterLoanerRuntimeComponent.Prototype || plan.E3 != null || plan.Projection != null;
            Abort(old);

            // Retiring the previous session can synchronously restore its old action
            // and run native action/container callbacks. Fitted Texas and Missouri
            // originals cannot inherit a stale actor, map, active hand or physical plan.
            if (revalidateLoaner &&
                (!TryPlanCast(rod, args.Actor, args.Target, out var revalidated) ||
                 !ReferenceEquals(plan.Player, revalidated.Player) || revalidated != plan))
            {
                EndUntrackedCast(rod, args.Lure, args.Actor);
                return;
            }
        }

        // Capture the physical portion only after the real lure is assigned and old callbacks have returned.
        if (rod.Comp.FishingLure != args.Lure || TerminatingOrDeleted(args.Lure) ||
            !TryReserveBait(rod.Owner, plan, out var bait))
        {
            EndUntrackedCast(rod, args.Lure, args.Actor);
            return;
        }

        var nonce = ++_nonce;
        if (plan.E3 is { } privatePlan && !_e3.BindCast(privatePlan, args.Lure, nonce))
        {
            EndUntrackedCast(rod, args.Lure, args.Actor);
            return;
        }
        if (plan.Projection is { } projected && !_projection.BindCast(projected,args.Lure,nonce))
        {
            EndUntrackedCast(rod,args.Lure,args.Actor);
            return;
        }
        if (!_sessions.TryAdd(args.Actor,
                new Session(args.Actor, rod, args.Lure, plan, nonce, _timing.CurTime + CastTimeout, bait)))
        {
            if (plan.E3 is { } failed) _e3.RetireCast(failed, args.Lure, nonce);
            if (plan.Projection is { } failedProjection) _projection.RetireCast(failedProjection,args.Lure,nonce);
            EndUntrackedCast(rod, args.Lure, args.Actor);
        }
    }

    private bool TryPlanCast(Entity<FishingRodComponent> rod, EntityUid actor, EntityCoordinates target, out CastPlan plan)
    {
        plan = default;
        if (!rod.Comp.ExternalCycle || !CanUseRod(actor, rod, out var player) ||
            Transform(actor).GridUid is not { } grid ||
            !TryComp<MapGridComponent>(grid, out var gridComp))
        {
            return false;
        }

        var from = _transform.GetMapCoordinates(actor);
        var to = _transform.ToMapCoordinates(target);
        var castDistance = (from.Position - to.Position).LengthSquared();
        var skill = GetThrowingBonus(actor);
        var castLimit = 7f + 2f * skill;
        var breakDistance = castLimit + 1f;
        FishingFloatRigSnapshot? gear = null;
        StationFloatProjectionObservation? projection=null;
        if (_projection.HasCarrierEvidence(rod.Owner))
        {
            // No physical copy or replacement: only the exact existing TX loaner carrier
            // plus a currently held, locked ORIGINAL station rig supplies measured balance.
            if (HasComp<FishingRigComponent>(rod)||!_projection.TryCapture(actor,rod.Owner,out var captured)||
                captured.Gear.Balance.FloatCastTiles(skill) is not {} projectedCast||
                captured.Gear.Balance.FloatLineTiles is not {} projectedLine)return false;
            projection=captured;
            castLimit=(float)projectedCast;breakDistance=Math.Min(castLimit+1f,(float)projectedLine);
        }
        else if (HasComp<FishingRigComponent>(rod))
        {
            if (!_rigs.TryCaptureFloatRig(rod, out var measured) ||
                measured.Balance.FloatCastTiles(skill) is not { } castTiles ||
                measured.Balance.FloatLineTiles is not { } lineTiles)
            {
                return false;
            }

            gear = measured;
            castLimit = (float) castTiles;
            breakDistance = Math.Min(castLimit + 1f, (float) lineTiles);
        }
        // The explicit private map remains private until native teardown even if
        // its escrow/permit/lease has been retired. No ordinary carrier fallback.
        if(projection==null&&(_projection.InPrivateProjectionMap(actor)||_projection.RequiresPersonalProjection(actor)))return false;
        if(_publicTexas.IsRunForActor(actor)&&!_publicTexas.CanCast(actor))return false;
        if (from.MapId == MapId.Nullspace || from.MapId != to.MapId ||
            !float.IsFinite(castDistance) || castDistance < 0.25f || castDistance > castLimit * castLimit ||
            !_map.TryFindGridAt(to.MapId, to.Position, out var targetGrid, out _) || targetGrid != grid ||
            !TryGetProfile((grid, gridComp), target, out var water))
        {
            return false;
        }

        var profile = MetaData(water.Owner).EntityPrototype!.ID;
        // Public Texas water accepts only the two exact original domain loaner types.
        // Ordinary station-owned modular rigs remain separately unauthorized here.
        var loaner = LoneStarLoanerRuntimeComponent.IsLoanerPrototype(MetaData(rod.Owner).EntityPrototype?.ID);
        var publicTexas = profile is "ArcaneLoneStarCoveFishingWater" or "ArcaneLoneStarDamFishingWater";
        if (loaner != publicTexas || projection != null && !publicTexas)
            return false;

        // Public Mudwater accepts only its own original basic loaners.
        var mudwaterLoaner = MetaData(rod.Owner).EntityPrototype?.ID == MudwaterLoanerRuntimeComponent.Prototype;
        if (mudwaterLoaner != MudwaterLoanerRuntimeComponent.IsPublicWater(profile))
            return false;

        PrivateEmeraldE3CastPlan? e3 = null;
        if (_e3.IsE3Evidence(actor) || _e3.IsE3Evidence(rod.Owner) || _e3.IsE3Evidence(water.Owner) ||
            MetaData(rod.Owner).EntityPrototype?.ID == PrivateEmeraldE3LeaseSystem.Rod)
        {
            if (gear is not { } fitted || !_e3.TryPlanCast(actor, rod.Owner, water.Owner, fitted, out var privatePlan))
                return false;
            e3 = privatePlan;
        }
        plan = new CastPlan(player, GetMind(actor), from.MapId, grid, profile,
            breakDistance, skill, gear, e3, projection);
        return true;
    }

    private float GetThrowingBonus(EntityUid actor)
    {
        if (!_knowledge.SkillsEnabled || _knowledge.GetContainer(actor) == null)
            return 0f;

        var multiplier = CommonKnowledgeSystem.SkillMultiplier(_knowledge.GetKnowledgeLevel(actor, ThrowingKnowledge));
        return Math.Clamp((multiplier - 1f) * 2f, 0f, 1f);
    }

    private bool TryGetProfile(Entity<MapGridComponent> grid, EntityCoordinates coordinates,
        out Entity<FishingSpotComponent> water)
    {
        return TryGetProfile(grid, _map.TileIndicesFor(grid.Owner, grid.Comp, coordinates), out water);
    }

    private bool TryGetProfile(Entity<MapGridComponent> grid, Vector2i tile, out Entity<FishingSpotComponent> water)
    {
        water = default;
        if (!_water.TryGetWater(grid, tile, out var uid, out var profile) || profile?.ExternalCycle != true ||
            !TryComp<FishingSpotComponent>(uid, out var spot) || !spot.ZoneWater)
        {
            return false;
        }

        water = (uid, spot);
        return true;
    }

    private bool CanUseRod(EntityUid actor, EntityUid rod, out ICommonSession player)
    {
        player = default!;
        if (TerminatingOrDeleted(actor) || TerminatingOrDeleted(rod) || _projection.IsLockedOriginal(rod) ||
            !TryComp<ActorComponent>(actor, out var owner) || owner.PlayerSession.AttachedEntity != actor ||
            owner.PlayerSession.Status is not (SessionStatus.Connected or SessionStatus.InGame) ||
            !_hands.TryGetActiveItem(actor, out var active) || active != rod || !_actions.CanInteract(actor, rod))
        {
            return false;
        }

        if (TerminatingOrDeleted(actor) || TerminatingOrDeleted(rod))
            return false;

        // CanInteract above raises local events. Recheck the actual active hand and
        // attached authority before accepting either original domain loaner.
        if (LoneStarLoanerRuntimeComponent.IsLoanerPrototype(MetaData(rod).EntityPrototype?.ID) &&
            (!_loanerAuthority.CanUse(actor, rod) ||
             !_hands.TryGetActiveItem(actor, out var currentActive) || currentActive != rod ||
             !TryComp<ActorComponent>(actor, out var currentOwner) || !ReferenceEquals(owner, currentOwner)))
            return false;

        // The same interaction callback can also invalidate a Missouri loaner or change its held hand.
        if (MetaData(rod).EntityPrototype?.ID == MudwaterLoanerRuntimeComponent.Prototype &&
            (!CanUseMudwaterLoaner(actor, rod) ||
             !_hands.TryGetActiveItem(actor, out var mudwaterActive) || mudwaterActive != rod ||
             !TryComp<ActorComponent>(actor, out var mudwaterOwner) || !ReferenceEquals(owner, mudwaterOwner)))
            return false;

        player = owner.PlayerSession;
        return true;
    }

    private bool CanUseMudwaterLoaner(EntityUid actor, EntityUid rod)
        => _mudwaterBait.CanUse(actor, rod);

    private EntityUid? GetMind(EntityUid actor)
    {
        return _minds.TryGetMind(actor, out var mind, out _) ? mind : null;
    }

    private bool StillValid(Session session, out float distance, bool e3PendingDeleted = false)
    {
        distance = 0f;
        if (!CanUseRod(session.Actor, session.Rod, out var player) || !ReferenceEquals(session.Plan.Player, player) ||
            GetMind(session.Actor) != session.Plan.Mind || TerminatingOrDeleted(session.Lure) || TerminatingOrDeleted(session.Plan.Grid) ||
            !TryComp<FishingRodComponent>(session.Rod, out var rod) || rod.FishingLure != session.Lure ||
            !TryComp<FishingLureComponent>(session.Lure, out var lure) || !lure.ExternalCycle ||
            lure.Fisher != session.Actor || lure.FishingRod != session.Rod || lure.AttachedEntity != null ||
            Transform(session.Actor).GridUid != session.Plan.Grid ||
            session.Plan.Gear is { } gear && !_rigs.MatchesFloatRig(session.Rod, gear) ||
            session.Plan.E3 is { } privatePlan && !_e3.CastLive(privatePlan, session.Lure, session.Nonce, e3PendingDeleted) ||
            session.Plan.Projection is { } projected && !_projection.CastLive(projected,session.Lure,session.Nonce))
        {
            return false;
        }

        var actor = _transform.GetMapCoordinates(session.Actor);
        var lurePos = _transform.GetMapCoordinates(session.Lure);
        distance = (actor.Position - lurePos.Position).Length();
        if (actor.MapId != session.Plan.Map || lurePos.MapId != session.Plan.Map ||
            !float.IsFinite(distance) || distance > session.Plan.BreakDistance)
        {
            return false;
        }

        if (session.Phase == FloatPhase.Cast)
            return true;

        var xform = Transform(session.Lure);
        return xform.ParentUid == session.Plan.Grid &&
               TryComp<MapGridComponent>(session.Plan.Grid, out var grid) &&
               TryGetProfile((session.Plan.Grid, grid), xform.Coordinates, out var water) &&
               SessionWaterMatches(session, (session.Plan.Grid, grid), xform.Coordinates, water,
                   session.Phase is FloatPhase.Cast or FloatPhase.Settled) &&
               (session.Phase != FloatPhase.Settled || MatchesSettledMixedWater(session, water));
    }

    private static bool MatchesSettledMixedWater(Session session, Entity<FishingSpotComponent> current)
    {
        if (session.MixedCatchTable is not { } expectedTable)
            return true;

        // A cautious delay and synchronous bait-deletion callbacks must not turn a roll
        // from the original physical water into a catch from a replaced/retabled water.
        return session.MixedSource is { } source && source.Owner == current.Owner &&
               ReferenceEquals(source.Comp, current.Comp) &&
               current.Comp.MixedCatchTable == expectedTable;
    }

    /// <summary>
    /// Accepts only the physical settlement reported by the existing fishing-zone system.
    /// </summary>
    public void OnSettled(Entity<FishingLureComponent> lure)
    {
        if (!_sessions.TryGetValue(lure.Comp.Fisher, out var session) || session.Lure != lure.Owner ||
            session.Phase != FloatPhase.Cast)
        {
            return;
        }

        var xform = Transform(lure);
        var now = _timing.CurTime;
        if (!StillValid(session, out var distance) || now >= session.Deadline ||
            xform.GridUid != session.Plan.Grid || !TryComp<MapGridComponent>(session.Plan.Grid, out var grid) ||
            !TryGetProfile((session.Plan.Grid, grid), xform.Coordinates, out var water) ||
            !SessionWaterMatches(session, (session.Plan.Grid, grid), xform.Coordinates, water, true))
        {
            Abort(session);
            return;
        }

        session.MixedCatchTable = water.Comp.MixedCatchTable;
        if (session.MixedCatchTable != null)
            session.MixedSource = water;
        var cautious = false;
        if (session.MixedCatchTable is null)
        {
            // Preserve the usual selection timing and cautious behavior on all unflagged maps.
            using var fish = _tables.GetSpawns(water.Comp.FishList).GetEnumerator();
            if (!fish.MoveNext() || !_prototypes.TryIndex(fish.Current, out EntityPrototype? prototype) ||
                !prototype.TryComp<FishComponent>(out _, Factory))
            {
                Abort(session);
                return;
            }

            session.Fish = fish.Current;
            cautious = SetFishBehavior(session, prototype);
        }

        RemComp<ItemComponent>(lure);
        RemComp<PullableComponent>(lure);
        session.ReelRemaining = Math.Max(distance, 0.5f);
        session.Tension = 0.35f;
        // Take one activity sample for this bite. A front crossing does not restart the timer or redraw a catch.
        session.HasWeather = _environment.TryGetConditions(session.Plan.Map, out var conditions);
        var biteActivity = session.HasWeather ? (float) conditions.BiteMultiplier : 1f;
        session.LinePressure = session.HasWeather ? conditions.LinePressure : 0f;
        // A gentle float changes presentation, not the table, fish rarity or strike window.
        // Freeze the real calm-weather observation at settlement as for bite activity.
        // For a projected rod this is the locked original part, never the carrier sprite.
        session.GentleFloatPresentation = session.HasWeather &&
            session.Plan.EffectiveFloat is { } floatPart && !TerminatingOrDeleted(floatPart) &&
            TryComp(floatPart, out MetaDataComponent? floatMeta) &&
            FishingGearWikiRatings.FloatPresentation(floatMeta.EntityPrototype?.ID) == FishingFloatPresentation.Gentle &&
            conditions.LinePressure == 0f &&
            conditions.Weather is (FishingWeather.Clear or FishingWeather.PartlyCloudy or FishingWeather.Overcast);
        session.NextWeatherSample = now + TimeSpan.FromSeconds(1);
        var delay = Math.Clamp(water.Comp.FishDefaultTimer, 0.1f, 45f);
        if (session.Plan.EffectiveBalance is not null)
        {
            var variance = water.Comp.FishTimerVariety;
            // Independent, local draw: don't perturb the weighted table RNG or legacy casts.
            var sample = float.IsFinite(variance) && variance > 0f
                ? SharedRandomExtensions.PredictedRandom(_timing, GetNetEntity(session.Rod),
                    GetNetEntity(session.Lure)).NextFloat()
                : 0.5f;
            delay = GetMeasuredBiteDelay(water.Comp.FishDefaultTimer, variance, false, sample);
        }

        delay = Math.Clamp(delay / biteActivity, 0.1f, 45f);
        if (cautious && session.Plan.EffectiveBalance is not null && !session.GentleFloatPresentation)
        {
            // Keep the existing fish-specific pause in rough, unknown or ordinary conditions.
            delay = Math.Min(45f, delay + CautiousBiteDelaySeconds);
        }
        session.SettledDelaySeconds = delay;
        session.Phase = FloatPhase.Settled;
        session.Deadline = now + TimeSpan.FromSeconds(delay);
    }

    private bool SetFishBehavior(Session session, EntityPrototype prototype)
    {
        var cautious = false;
        // Set only from the actual selected fish. Mixed outcomes reach here once
        // at the authorized bite; debris and unmeasured sessions retain scale 1.
        if (session.Plan.EffectiveBalance is not null &&
            prototype.TryComp<FishComponent>(out var fish, Factory))
        {
            session.MeasuredSpeciesDifficulty = fish.FishDifficulty;
            session.MeasuredSpeciesScale = MeasuredFloatLoadDemand.ScaleForDifficulty(fish.FishDifficulty);
        }
        if (session.Plan.EffectiveBalance is not null &&
            prototype.TryComp<MeasuredFloatFishBehaviorComponent>(out var behavior, Factory))
        {
            cautious = behavior.CautiousBite;
            session.MeasuredFightPattern = behavior.FightPattern;
        }

        session.NibbleDuration = prototype.TryComp<FloatStrikeFishComponent>(out var strikeFish, Factory)
            ? FloatStrikeTiming.DurationFor(strikeFish.Rarity)
            : FloatStrikeTiming.NibbleDuration;
        return cautious;
    }

    internal static float GetMeasuredBiteDelay(float mean, float variance, bool cautious, float sample)
    {
        if (!float.IsFinite(mean))
            mean = 0.1f;

        // Bound before arithmetic so invalid or extreme map values cannot create a bad deadline.
        var spread = float.IsFinite(variance) ? Math.Clamp(variance, 0f, 45f) : 0f;
        var delay = Math.Clamp(mean + (2f * sample - 1f) * spread, 0.1f, 45f);
        return Math.Min(45f, delay + (cautious ? CautiousBiteDelaySeconds : 0f));
    }

    /// <summary>
    /// Server-only observation of the scheduled bite time, without revealing fish identity.
    /// </summary>
    internal TimeSpan? GetSettledBiteDeadline(EntityUid actor)
        => _sessions.TryGetValue(actor, out var session) && session.Phase == FloatPhase.Settled
            ? session.Deadline
            : null;

    /// <summary>
    /// Indicates the current authoritative state without exposing the selected fish.
    /// </summary>
    public FloatCycleSnapshot? GetState(EntityUid actor)
    {
        return _sessions.TryGetValue(actor, out var session)
            ? new FloatCycleSnapshot(session.Nonce, session.Phase, session.Tension, session.ReelRemaining,
                session.NibbleStartedAt, session.NibbleEndsAt, session.StrikeZoneMin, session.StrikeZoneMax)
            : null;
    }

    /// <summary>
    /// Accepts intent after the network adapter or a trusted server caller resolves the fisherman.
    /// </summary>
    public bool TryIntent(EntityUid actor, uint nonce, FloatIntent intent)
    {
        if (!_sessions.TryGetValue(actor, out var session) || nonce != session.Nonce ||
            !StillValid(session, out _) || _timing.CurTime >= session.Deadline)
        {
            return false;
        }

        var now = _timing.CurTime;
        if (session.Phase is not (FloatPhase.Strike or FloatPhase.Fight) ||
            intent is not (FloatIntent.Pull or FloatIntent.Release or FloatIntent.Neutral))
        {
            return false;
        }

        // Renewing intent changes no progress; only the bounded tick step moves the line.
        session.Intent = intent;
        session.IntentUntil = now + InputLease;
        return true;
    }

    private void OnNetworkInput(FloatCycleInputEvent message, EntitySessionEventArgs args)
    {
        if (args.SenderSession.AttachedEntity is not { } actor ||
            !_sessions.TryGetValue(actor, out var session) || session.Nonce != message.Nonce ||
            !ReferenceEquals(session.Plan.Player, args.SenderSession) ||
            session.Phase is not (FloatPhase.Strike or FloatPhase.Fight) ||
            message.Intent is not (FloatIntent.Neutral or FloatIntent.Pull or FloatIntent.Release))
        {
            return;
        }

        if (message.Intent == FloatIntent.Neutral)
        {
            if (session.Intent != FloatIntent.Neutral)
                TryIntent(actor, message.Nonce, message.Intent);
            return;
        }

        var now = _timing.CurTime;
        if (now < session.NextInput)
        {
            // A reversal must not leave the previous direction running while the rate limit is closed.
            if (message.Intent == FloatIntent.Pull && session.Intent == FloatIntent.Release ||
                message.Intent == FloatIntent.Release && session.Intent == FloatIntent.Pull)
            {
                TryIntent(actor, message.Nonce, FloatIntent.Neutral);
            }

            return;
        }

        session.NextInput = now + InputInterval;
        TryIntent(actor, message.Nonce, message.Intent);
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        var now = _timing.CurTime;
        if (_updatingSessions)
            return;

        _updatingSessions = true;
        try
        {
            // Native deletion can synchronously reach handlers that mutate the active-session dictionary.
            _updateSessions.AddRange(_sessions.Values);
            foreach (var session in _updateSessions)
                UpdateSession(session, now);
        }
        finally
        {
            _updateSessions.Clear();
            _updatingSessions = false;
        }
    }

    private void UpdateSession(Session session, TimeSpan now)
    {
        if (!IsCurrent(session))
            return;

        if (!StillValid(session, out var distance))
        {
            Abort(session);
            return;
        }

        if (!IsCurrent(session))
            return;

        if (session.Phase == FloatPhase.Settled && now >= session.Deadline)
        {
            if (session.MixedCatchTable != null && session.MixedOutcome is null)
            {
                var xform = Transform(session.Lure);
                if (!TryComp<MapGridComponent>(session.Plan.Grid, out var grid) ||
                    !TryGetProfile((session.Plan.Grid, grid), xform.Coordinates, out var water) ||
                    !MatchesSettledMixedWater(session, water) ||
                    (session.Bait is { } reservation && !MatchesBait(reservation)) ||
                    !_fishing.TrySelectMixedCatch(water.Comp, out var outcome))
                {
                    Abort(session);
                    return;
                }

                session.MixedOutcome = outcome;
                if (outcome.Kind == FishingCatchKind.Fish &&
                    _prototypes.TryIndex(outcome.Prototype, out EntityPrototype? prototype) &&
                    SetFishBehavior(session, prototype) && !session.GentleFloatPresentation)
                {
                    // The single selected fish retains its cautious pause unless the same
                    // settled original float had a gentle presentation in confirmed calm weather.
                    // No second draw or early bait charge.
                    var extra = Math.Clamp(45f - session.SettledDelaySeconds, 0f, CautiousBiteDelaySeconds);
                    session.Deadline += TimeSpan.FromSeconds(extra);
                    if (now < session.Deadline)
                        return;
                }
            }

            // Revalidate after the draw and any callbacks in its authorization, before
            // debiting bait. TryDebitBait also calls StillValid after synchronous deletion.
            if (session.MixedCatchTable != null &&
                (!IsCurrent(session) || !StillValid(session, out distance) || !IsCurrent(session)))
            {
                Abort(session);
                return;
            }

            if (!TryDebitBait(session, ref distance))
            {
                Abort(session, session.DeferredBaitAbort ?? FloatOutcome.Cancelled);
                return;
            }

            session.Phase = FloatPhase.Nibble;
            session.NibbleStartedAt = now;
            session.NibbleEndsAt = now + session.NibbleDuration;
            session.Deadline = session.NibbleEndsAt;
        }
        else if (now >= session.Deadline)
        {
            Abort(session, session.Phase switch
            {
                FloatPhase.Nibble => FloatOutcome.MissedBite,
                FloatPhase.Fight or FloatPhase.Ready => FloatOutcome.Escaped,
                _ => FloatOutcome.Cancelled,
            });
            return;
        }
        else
        {
            if (session.Phase == FloatPhase.Strike)
                session.Phase = FloatPhase.Fight;

            if (session.Phase == FloatPhase.Fight)
                AdvanceFight(session, now, ref distance);
        }

        if (IsCurrent(session))
            PublishView(session, now, distance);
    }

    private static FloatLinePresentation GetPresentation(Session session)
    {
        if (session.Phase == FloatPhase.Nibble && session.MixedCatchTable != null)
            return FloatLinePresentation.NeutralContact;

        if (!session.PassiveLoad || session.Phase is not (FloatPhase.Strike or FloatPhase.Fight or FloatPhase.Ready))
            return FloatLinePresentation.Ordinary;

        return session.Phase == FloatPhase.Fight && session.MeasuredDrag is not null
            ? FloatLinePresentation.PassiveMeasuredLoad
            : FloatLinePresentation.PassiveRetrieve;
    }

    private void PublishView(Session session, TimeSpan now, float distance)
    {
        var tensionRatio = session.Plan.EffectiveBalance is { } balance && session.MeasuredDrag is { } measured
            ? (float) (measured.LoadKgf / balance.FailureLimitKgf)
            : session.Tension;
        var tension = (byte) Math.Clamp((int) MathF.Round(tensionRatio * 100f), 0, 100);
        var tenths = (ushort) Math.Clamp((int) MathF.Round(distance * 10f), 0, ushort.MaxValue);
        var presentation = GetPresentation(session);
        if (session.LastViewPhase == session.Phase && session.LastPresentation == presentation &&
            (now < session.NextView ||
             session.LastTension == tension && session.LastDistance == tenths && now < session.LastViewAt + ViewHeartbeat))
        {
            return;
        }

        session.LastViewPhase = session.Phase;
        session.LastPresentation = presentation;
        session.LastTension = tension;
        session.LastDistance = tenths;
        session.LastViewAt = now;
        session.NextView = now + ViewInterval;
        var nibble = session.Phase == FloatPhase.Nibble;
        RaiseNetworkEvent(new FloatCycleViewEvent(session.Nonce, GetNetEntity(session.Actor), GetNetEntity(session.Rod),
            session.Phase, tension, tenths, nibble ? session.NibbleStartedAt : default,
            nibble ? session.NibbleEndsAt : default, nibble ? session.StrikeZoneMin : 0f,
            nibble ? session.StrikeZoneMax : 0f, presentation),
            session.Plan.Player.Channel);
    }

    private void PublishEnd(Session session, FloatOutcome outcome)
    {
        var player = session.Plan.Player;
        if (player.AttachedEntity == session.Actor && player.Status is SessionStatus.Connected or SessionStatus.InGame)
            RaiseNetworkEvent(new FloatCycleEndedEvent(session.Nonce, outcome), player.Channel);
    }

    private void AdvanceFight(Session session, TimeSpan now, ref float distance)
    {
        var step = (float) Math.Clamp((now - session.LastStep).TotalSeconds, 0, 0.15);
        session.LastStep = now;
        var intent = now < session.IntentUntil ? session.Intent : FloatIntent.Neutral;
        if (session.HasWeather && now >= session.NextWeatherSample)
        {
            session.HasWeather = _environment.TryGetConditions(session.Plan.Map, out var current);
            session.LinePressure = session.HasWeather ? current.LinePressure : 0f;
            session.NextWeatherSample = now + TimeSpan.FromSeconds(1);
        }
        // Physical line load precedes the normal drag/weakest-link calculation. No jump at a weather boundary.
        session.Tension += session.LinePressure * step;
        if (session.Plan.EffectiveBalance is { } balance)
        {
            if (!AdvanceMeasuredDrag(session, balance, intent, step, ref distance))
                return;
        }
        else
        {
            // Keep the existing B2 behavior, including the abstract payout and normalized tension.
            switch (intent)
            {
                case FloatIntent.Pull:
                    if (step > 0f && !TryReel(session, step, ref distance))
                    {
                        Abort(session, FloatOutcome.Escaped);
                        return;
                    }

                    session.Tension += 0.38f * step;
                    if (!session.PassiveLoad)
                        session.ReelRemaining = Math.Max(0f, session.ReelRemaining - RetrieveSpeed(session) * step);
                    break;
                case FloatIntent.Release:
                    session.Tension -= 0.5f * step;
                    if (!session.PassiveLoad)
                        session.ReelRemaining += PayoutSpeed * step;
                    break;
                default:
                    session.Tension -= 0.15f * step;
                    break;
            }
        }

        // A slack hook can rest on the bottom. Only an actual fish can use slack to escape.
        if (session.PassiveLoad)
            session.Tension = Math.Max(0f, session.Tension);
        if ((!session.PassiveLoad && session.Tension < 0.05f) || (session.Plan.EffectiveBalance is null && session.Tension > 0.95f) ||
            session.ReelRemaining > session.Plan.BreakDistance)
        {
            Abort(session, FloatOutcome.Escaped);
            return;
        }

        if (session.MeasuredDrag is not { SpoolSlips: true } &&
            (session.PassiveLoad ? intent == FloatIntent.Pull && step > 0f : session.ReelRemaining <= 0.2f) &&
            distance <= LandingDistance && HasClearFishingLine(session))
        {
            session.Phase = FloatPhase.Ready;
            session.Deadline = now + TimeSpan.FromSeconds(4);
            session.Intent = FloatIntent.Neutral;
        }
    }

    private bool HasClearFishingLine(Session session)
    {
        return _interaction.InRangeUnobstructed(_transform.GetMapCoordinates(session.Actor),
            _transform.GetMapCoordinates(session.Lure), session.Plan.BreakDistance,
            predicate: uid => uid == session.Actor || uid == session.Lure);
    }

    private static float RetrieveSpeed(Session session)
        => session.Plan.EffectiveBalance is { } balance ? (float) balance.RetrieveTilesPerSecond : ReelSpeed;

    private bool TryReel(Session session, float step, ref float distance)
    {
        if (!HasClearFishingLine(session))
            return false;
        if (distance <= LandingDistance)
            return true;
        if (!TryComp<MapGridComponent>(session.Plan.Grid, out var gridComp))
            return false;

        var grid = (session.Plan.Grid, gridComp);
        var position = Transform(session.Lure).Coordinates;
        var playerPosition = _transform.GetMapCoordinates(session.Actor).Position;
        var playerLocal = Vector2.Transform(playerPosition, _transform.GetInvWorldMatrix(session.Plan.Grid));
        var direction = Vector2.Normalize(playerLocal - position.Position);
        // Keep the lure over water. Only the caught fish is thrown across the shoreline by the reward bridge.
        var next = position.Offset(direction * Math.Min(RetrieveSpeed(session) * step, distance - LandingDistance + 0.02f));
        if (!IsClearWaterStep(session, grid, position, next))
            return false;
        if (session.Plan.E3 != null && (!IsCurrent(session) || !StillValid(session, out distance) || !IsCurrent(session) ||
            Transform(session.Lure).Coordinates != position || _transform.GetMapCoordinates(session.Actor).Position != playerPosition))
            return false;
        _transform.SetCoordinates(session.Lure, next);
        if (session.PassiveLoad)
        {
            // A movement hook may redirect, block or retire the lure synchronously.
            // Charge line only for travel on the same live water after that hook.
            if (!IsCurrent(session) || !StillValid(session, out distance) || !IsCurrent(session) ||
                !TryComp<MapGridComponent>(session.Plan.Grid, out var liveGrid) || !HasClearFishingLine(session) || !IsCurrent(session))
                return false;

            var actual = Transform(session.Lure).Coordinates;
            if (actual.EntityId != position.EntityId)
                return false;

            if (Vector2.DistanceSquared(actual.Position, position.Position) <= PayoutEpsilon * PayoutEpsilon)
                return true;

            var fromTile = _map.TileIndicesFor(session.Plan.Grid, liveGrid, position);
            if (!MatchesProfile(session, (session.Plan.Grid, liveGrid), fromTile) ||
                Vector2.DistanceSquared(actual.Position, next.Position) > PayoutEpsilon * PayoutEpsilon ||
                !IsClearWaterStep(session, (session.Plan.Grid, liveGrid), position, actual) || !IsCurrent(session))
                return false;

            var travel = Vector2.Distance(position.Position, playerLocal) - Vector2.Distance(actual.Position, playerLocal);
            session.ReelRemaining = Math.Max(0f, session.ReelRemaining -
                Math.Clamp(travel, 0f, RetrieveSpeed(session) * step));
            return true;
        }

        if (session.Plan.E3 != null)
        {
            if (!IsCurrent(session) || !StillValid(session, out distance) || !IsCurrent(session) ||
                !TryComp<MapGridComponent>(session.Plan.Grid, out var liveGrid) || !HasClearFishingLine(session))
                return false;
            var actual = Transform(session.Lure).Coordinates;
            var fromTile = _map.TileIndicesFor(session.Plan.Grid, liveGrid, position);
            return actual.EntityId == next.EntityId && MatchesProfile(session, (session.Plan.Grid, liveGrid), fromTile) &&
                Vector2.DistanceSquared(actual.Position, next.Position) <= PayoutEpsilon * PayoutEpsilon &&
                IsClearWaterStep(session, (session.Plan.Grid, liveGrid), position, actual) && IsCurrent(session) &&
                Transform(session.Lure).Coordinates == actual && _transform.GetMapCoordinates(session.Actor).Position == playerPosition;
        }
        distance = (_transform.ToMapCoordinates(next).Position - playerPosition).Length();
        return true;
    }

    /// <summary>
    /// Lets a measured fish take a small amount of line. A blocked path still relieves the
    /// angler's tension but does not move the lure or accrue imaginary payout.
    /// </summary>
    private bool TryPayOut(Session session, float step, ref float distance, float runSide = 0f)
    {
        // Leave a small margin for expressing world distance in grid-local coordinates.
        var available = Math.Min(session.Plan.BreakDistance - distance,
            session.Plan.BreakDistance - session.ReelRemaining) - PayoutEpsilon;
        var travel = Math.Min(PayoutSpeed * step, available);
        if (travel <= PayoutEpsilon || !TryComp<MapGridComponent>(session.Plan.Grid, out var gridComp))
            return true;

        var position = Transform(session.Lure).Coordinates;
        var actor = _transform.GetMapCoordinates(session.Actor);
        var playerLocal = Vector2.Transform(actor.Position, _transform.GetInvWorldMatrix(session.Plan.Grid));
        var away = position.Position - playerLocal;
        var length = away.Length();
        if (!float.IsFinite(length) || length <= PayoutEpsilon)
            return true;

        var grid = (session.Plan.Grid, gridComp);
        var direction = away / length;
        if (runSide != 0f)
        {
            // Equal bounded path speed, deterministic side-run in the actual grid frame.
            // ReelRemaining is still charged by the real radial distance, not path length.
            direction = Vector2.Normalize(direction + new Vector2(-direction.Y, direction.X) * runSide);
        }
        var next = position.Offset(direction * travel);
        if (!HasClearFishingLine(session) || !IsClearWaterStep(session, grid, position, next) ||
            !_interaction.InRangeUnobstructed(actor, _transform.ToMapCoordinates(next), session.Plan.BreakDistance,
                predicate: uid => uid == session.Actor || uid == session.Lure))
        {
            return true;
        }

        // New autonomous run only: preflight interaction callbacks must not move an
        // obsolete lure or operate on a changed actor sample. Existing explicit release is unchanged.
        if ((runSide != 0f || session.Plan.E3 != null) && (!IsCurrent(session) || !StillValid(session, out distance) || !IsCurrent(session) ||
            Transform(session.Lure).Coordinates != position || _transform.GetMapCoordinates(session.Actor) != actor))
        {
            return false;
        }

        _transform.SetCoordinates(session.Lure, next);
        // A movement callback can synchronously retire the session or change the lure.
        if (!IsCurrent(session) || !StillValid(session, out distance) || !IsCurrent(session))
            return false;

        var actual = Transform(session.Lure).Coordinates;
        if (actual.EntityId != next.EntityId || !HasClearFishingLine(session) || !IsCurrent(session))
            return false;

        if (Vector2.DistanceSquared(actual.Position, position.Position) <= PayoutEpsilon * PayoutEpsilon)
            return true;
        if (Vector2.DistanceSquared(actual.Position, next.Position) > PayoutEpsilon * PayoutEpsilon ||
            !TryComp<MapGridComponent>(session.Plan.Grid, out var liveGridComp))
        {
            return false;
        }

        // Recheck the travelled water/corners and segment against the live grid after movement callbacks.
        var liveGrid = (session.Plan.Grid, liveGridComp);
        var fromTile = _map.TileIndicesFor(liveGrid.Item1, liveGridComp, position);
        if (!MatchesProfile(session, liveGrid, fromTile) ||
            !IsClearWaterStep(session, liveGrid, position, actual) || !IsCurrent(session))
        {
            return false;
        }

        if (session.Plan.E3 != null && (Transform(session.Lure).Coordinates != actual ||
            _transform.GetMapCoordinates(session.Actor) != actor)) return false;
        // The same local actor sample isolates lure motion from actor or grid movement in callbacks.
        var payout = Vector2.Distance(actual.Position, playerLocal) - length;
        session.ReelRemaining += Math.Clamp(payout, 0f, travel);
        return true;
    }

    private bool IsClearWaterStep(Session session, Entity<MapGridComponent> grid,
        EntityCoordinates position, EntityCoordinates next)
    {
        var fromTile = _map.TileIndicesFor(grid.Owner, grid.Comp, position);
        var toTile = _map.TileIndicesFor(grid.Owner, grid.Comp, next);
        if (!MatchesProfile(session, grid, toTile))
            return false;

        // A diagonal step cannot cut across the corner of dry or differently profiled cells.
        if (fromTile.X != toTile.X && fromTile.Y != toTile.Y &&
            (!MatchesProfile(session, grid, new Vector2i(fromTile.X, toTile.Y)) ||
             !MatchesProfile(session, grid, new Vector2i(toTile.X, fromTile.Y))))
        {
            return false;
        }

        // Check the travelled segment as well as the line to the player. A moved or rotated grid stays grid-local.
        return _interaction.InRangeUnobstructed(_transform.ToMapCoordinates(position), _transform.ToMapCoordinates(next),
            predicate: uid => uid == session.Actor || uid == session.Lure);
    }

    private bool MatchesProfile(Session session, Entity<MapGridComponent> grid, Vector2i tile)
    {
        return TryGetProfile(grid, tile, out var water) && (session.Plan.E3 is { } p
            ? _e3.CastWater(p, session.Lure, session.Nonce, tile, water.Owner, water.Comp, false)
            : MetaData(water.Owner).EntityPrototype?.ID == session.Plan.Profile);
    }

    private bool SessionWaterMatches(Session session, Entity<MapGridComponent> grid, EntityCoordinates coordinates,
        Entity<FishingSpotComponent> water, bool settlement)
        => session.Plan.E3 is { } p
            ? _e3.CastWater(p, session.Lure, session.Nonce, _map.TileIndicesFor(grid.Owner, grid.Comp, coordinates),
                water.Owner, water.Comp, settlement)
            : MetaData(water.Owner).EntityPrototype?.ID == session.Plan.Profile;

    private void OnRodAction(Entity<FishingRodComponent> rod, ref ExternalFishingRodActionEvent action)
    {
        if (!_sessions.TryGetValue(action.Actor, out var session) || session.Rod != rod.Owner)
            return;

        if (action.Cancel)
        {
            Abort(session);
            return;
        }

        var now = _timing.CurTime;
        if (session.Phase == FloatPhase.Nibble)
        {
            var (position, _) = FloatStrikeTiming.Sample(now, session.NibbleStartedAt, session.NibbleEndsAt);
            var (min, max) = FloatStrikeTiming.SampleZone(now, session.NibbleStartedAt,
                session.StrikeZoneMin, session.StrikeZoneMax);
            if (now >= session.NibbleEndsAt ||
                !FloatStrikeTiming.IsInside(position, min, max) ||
                !StillValid(session, out _))
            {
                return;
            }

            session.Phase = FloatPhase.Strike;
            session.Deadline = now + TimeSpan.FromSeconds(20);
            session.Tension += 0.1f + 0.1f * session.Plan.Skill;
            session.LastStep = now;
            RaiseNetworkEvent(new FloatCycleStrikeAcceptedEvent(session.Nonce),
                session.Plan.Player.Channel);
            return;
        }

        if (session.Phase != FloatPhase.Ready || now >= session.Deadline ||
            !StillValid(session, out var distance) || distance > LandingDistance || !HasClearFishingLine(session) ||
            (session.MixedOutcome is null && session.Fish is null))
        {
            return;
        }

        if (session.Plan.E3 is { } e3)
        {
            if (!IsCurrent(session) || !StillValid(session, out var e3distance) || !IsCurrent(session) || e3distance > LandingDistance)
            { Abort(session); return; }
            var actorAt = _transform.GetMapCoordinates(session.Actor);
            var lureAt = Transform(session.Lure).Coordinates;
            if (!HasClearFishingLine(session) || !IsCurrent(session) || _transform.GetMapCoordinates(session.Actor) != actorAt ||
                Transform(session.Lure).Coordinates != lureAt || ! _e3.CastLive(e3, session.Lure, session.Nonce))
            { Abort(session); return; }
            if (session.MixedOutcome is not { Kind: FishingCatchKind.Fish } privateFish ||
                !TryComp<MapGridComponent>(session.Plan.Grid, out var grid) ||
                !TryGetProfile((session.Plan.Grid, grid), Transform(session.Lure).Coordinates, out var finalWater) ||
                !SessionWaterMatches(session, (session.Plan.Grid, grid), Transform(session.Lure).Coordinates, finalWater, false) ||
                !_e3.RetireForLanding(e3, session.Lure, session.Nonce, privateFish.Prototype))
            {
                Abort(session);
                return;
            }
            var finalTile = _map.TileIndicesFor(session.Plan.Grid, grid, Transform(session.Lure).Coordinates);
            _sessions.Remove(session.Actor);
            LandE3(session, e3, privateFish.Prototype, finalTile, finalWater);
            return;
        }
        if(_publicTexas.IsRunForActor(session.Actor)||(session.Plan.Projection is {} publicProjection&&_projection.IsPublicProjection(publicProjection)))
        {
            LandPublicTexasTyped(session);
            return;
        }
        if (session.Plan.Projection is { } projected)
        {
            // Private measured gameplay only, using the existing native domain carrier.
            // No public FishCaughtEvent, achievement, receipt or NP objective is awarded.
            if (!IsCurrent(session)||!StillValid(session,out var projectedDistance)||!IsCurrent(session)||projectedDistance>LandingDistance)
            {Abort(session);return;}
            var actorAt=_transform.GetMapCoordinates(session.Actor);var lureAt=Transform(session.Lure).Coordinates;
            if(!HasClearFishingLine(session)||!IsCurrent(session)||_transform.GetMapCoordinates(session.Actor)!=actorAt||Transform(session.Lure).Coordinates!=lureAt||
               !TryComp<MapGridComponent>(session.Plan.Grid,out var projectedGrid)||!TryGetProfile((session.Plan.Grid,projectedGrid),lureAt,out var finalWater)||
               !SessionWaterMatches(session,(session.Plan.Grid,projectedGrid),lureAt,finalWater,false)||!_projection.BeginLanding(projected,session.Lure,session.Nonce))
            {Abort(session);return;}
            var finalTile=_map.TileIndicesFor(session.Plan.Grid,projectedGrid,lureAt);var table=finalWater.Comp.MixedCatchTable;
            var outcome=session.MixedOutcome??(session.Fish is {} fish?new FishingCatchOutcome(FishingCatchKind.Fish,fish):(FishingCatchOutcome?)null);
            if(outcome==null){Abort(session);return;}
            _sessions.Remove(session.Actor);
            bool Authorize()=>!_sessions.ContainsKey(session.Actor)&&_projection.LandingLive(projected,session.Lure,session.Nonce)&&
                _transform.GetMapCoordinates(session.Actor)==actorAt&&TryComp<MapGridComponent>(session.Plan.Grid,out var nowGrid)&&ReferenceEquals(nowGrid,projectedGrid)&&
                _map.TileIndicesFor(session.Plan.Grid,nowGrid,lureAt)==finalTile&&TryGetProfile((session.Plan.Grid,nowGrid),lureAt,out var water)&&
                water.Owner==finalWater.Owner&&ReferenceEquals(water.Comp,finalWater.Comp)&&water.Comp.MixedCatchTable==table&&
                MetaData(water.Owner).EntityPrototype?.ID==session.Plan.Profile;
            bool Commit(EntityUid physical)=>_projection.CommitLanding(projected,session.Lure,session.Nonce,physical,outcome.Value.Prototype,Authorize);
            var awarded=false;
            try
            {
                awarded=outcome.Value.Kind==FishingCatchKind.Fish
                    ?_fishing.EndExternalFishingPrivateFish(session.Rod,session.Lure,session.Actor,outcome.Value.Prototype,Authorize,Commit,out _)
                    :outcome.Value.Kind==FishingCatchKind.Junk&&_fishing.EndExternalFishingPrivateJunk(session.Rod,session.Lure,session.Actor,outcome.Value.Prototype,Authorize,Commit);
                if(!awarded&&!TerminatingOrDeleted(session.Rod)&&TryComp<FishingRodComponent>(session.Rod,out var remaining)&&remaining.FishingLure==session.Lure)
                    _fishing.EndExternalFishing(session.Rod,session.Lure,session.Actor);
            }
            finally{_projection.RetireCast(projected,session.Lure,session.Nonce);}
            PublishEnd(session,!awarded?FloatOutcome.Cancelled:outcome.Value.Kind==FishingCatchKind.Junk?FloatOutcome.JunkLanded:FloatOutcome.Landed);
            return;
        }
        _sessions.Remove(session.Actor);
        if (session.MixedOutcome is { } mixed)
        {
            // The HUD is the one B2 terminal result. Report success only after awarding
            // the authoritative outcome; the packet contains a category, not an item or species ID.
            var awarded = _fishing.EndExternalFishingOutcome(session.Rod, session.Lure, session.Actor, mixed,
                out var verifiedFish);
            PublishEnd(session, !awarded
                ? FloatOutcome.Cancelled
                : mixed.Kind == FishingCatchKind.Junk ? FloatOutcome.JunkLanded : FloatOutcome.Landed);
            if (awarded && mixed.Kind == FishingCatchKind.Fish && verifiedFish is { } landed)
                RecordVerifiedCatch(session, mixed.Prototype, landed);
        }
        else
        {
            var awarded = _fishing.EndExternalFishing(session.Rod, session.Lure, session.Actor, session.Fish,
                out var verifiedFish);
            PublishEnd(session, awarded ? FloatOutcome.Landed : FloatOutcome.Cancelled);
            if (awarded && session.Fish is { } prototype && verifiedFish is { } landed)
                RecordVerifiedCatch(session, prototype, landed);
        }
    }

    private void OnDetached(PlayerDetachedEvent args)
    {
        if (_sessions.TryGetValue(args.Entity, out var session) && ReferenceEquals(session.Plan.Player, args.Player))
            Abort(session);
    }

    private void Abort(Session session, FloatOutcome outcome = FloatOutcome.Cancelled)
    {
        if (!IsCurrent(session))
            return;
        if (session.BaitDebitInProgress)
        {
            session.DeferredBaitAbort ??= outcome;
            return;
        }

        _sessions.Remove(session.Actor);
        if (session.Plan.E3 is { } e3)
            _e3.RetireCast(e3, session.Lure, session.Nonce);
        if (session.Plan.Projection is {} projected)
            _projection.RetireCast(projected,session.Lure,session.Nonce);
        PublishEnd(session, outcome == FloatOutcome.Escaped && session.PassiveLoad
            ? FloatOutcome.RetrieveFailed
            : outcome);
        _fishing.EndExternalFishing(session.Rod, session.Lure, session.Actor);
    }

    private readonly record struct CastPlan(ICommonSession Player, EntityUid? Mind, MapId Map, EntityUid Grid, string Profile,
        float BreakDistance, float Skill, FishingFloatRigSnapshot? Gear, PrivateEmeraldE3CastPlan? E3 = null,
        StationFloatProjectionObservation? Projection=null)
    {
        // Physical gear remains unchanged for every existing native path and bait slot.
        public FishingRigBalance? EffectiveBalance=>Projection?.Gear.Balance??Gear?.Balance;
        public EntityUid? EffectiveFloat => Projection?.Gear.Float ?? Gear?.Float;
    }

    private sealed class Session(EntityUid actor, EntityUid rod, EntityUid lure, CastPlan plan, uint nonce, TimeSpan deadline,
        PhysicalBaitReservation? bait)
    {
        public readonly EntityUid Actor = actor;
        public readonly EntityUid Rod = rod;
        public readonly EntityUid Lure = lure;
        public readonly CastPlan Plan = plan;
        public readonly uint Nonce = nonce;
        public readonly PhysicalBaitReservation? Bait = bait;
        public bool BaitDebitStarted;
        public bool BaitDebitInProgress;
        public FloatOutcome? DeferredBaitAbort;
        public FloatPhase Phase = FloatPhase.Cast;
        public FloatIntent Intent;
        public TimeSpan Deadline = deadline;
        public TimeSpan NibbleDuration = FloatStrikeTiming.NibbleDuration;
        public TimeSpan NibbleStartedAt;
        public TimeSpan NibbleEndsAt;
        public readonly float StrikeZoneMin = 0.325f - 0.049f * plan.Skill;
        public readonly float StrikeZoneMax = 0.675f + 0.049f * plan.Skill;
        public TimeSpan IntentUntil;
        public TimeSpan LastStep;
        public TimeSpan NextInput;
        public TimeSpan LastViewAt;
        public TimeSpan NextView;
        public FloatPhase? LastViewPhase;
        public FloatLinePresentation LastPresentation;
        public byte LastTension;
        public ushort LastDistance;
        public EntProtoId? Fish;
        public ProtoId<EntityTablePrototype>? MixedCatchTable;
        public Entity<FishingSpotComponent>? MixedSource;
        public FishingCatchOutcome? MixedOutcome;
        public bool PassiveLoad => MixedOutcome is { Kind: FishingCatchKind.Junk };
        public float SettledDelaySeconds;
        public bool HasWeather;
        public bool GentleFloatPresentation;
        public float LinePressure;
        public TimeSpan NextWeatherSample;
        public float Tension;
        public float ReelRemaining;
        public int DragClick = plan.EffectiveBalance?.HighestSafeDragClick(MeasuredDragSteps) ?? 0;
        public uint DragRevision;
        public TimeSpan NextDragAdjust;
        public FishingDragResponse? MeasuredDrag;
        public float? MeasuredSpeciesDifficulty;
        public double MeasuredSpeciesScale = 1d;
        public MeasuredFloatFightPattern MeasuredFightPattern;
        public double MeasuredFightSeconds;
        public bool NotifiedMeasuredSlip;
    }
}

public readonly record struct FloatCycleSnapshot(uint Nonce, FloatPhase Phase, float Tension, float ReelRemaining,
    TimeSpan NibbleStartedAt, TimeSpan NibbleEndsAt, float StrikeZoneMin, float StrikeZoneMax);
