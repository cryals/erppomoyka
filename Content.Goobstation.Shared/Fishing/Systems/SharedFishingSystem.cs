// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Goobstation.Shared.Fishing.Components;
using Content.Goobstation.Shared.Fishing.Events;
using Content.Shared.Actions;
using Content.Shared.EntityTable;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction.Events;
using Content.Shared.Item;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Physics;
using Content.Shared.Popups;
using Content.Shared.Random.Helpers;
using Content.Shared.Throwing;
using Robust.Shared.Map;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Events;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Player;
using Robust.Shared.Random;
using Robust.Shared.Timing;
using System.Linq;
using Robust.Shared.Network; // Arcane

namespace Content.Goobstation.Shared.Fishing.Systems;

/// <summary>
/// This handles... da fish
/// </summary>
public abstract partial class SharedFishingSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private EntityTableSystem _table = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private ThrowingSystem _throwing = default!;
    [Dependency] private EntityQuery<FishingSpotComponent> _spotQuery = default!;
    [Dependency] private EntityQuery<ActiveFisherComponent> _fisherQuery;
    [Dependency] private EntityQuery<ActiveFishingRodComponent> _activeRodQuery;
    [Dependency] private EntityQuery<FishingRodComponent> _rodQuery;
    [Dependency] private EntityQuery<FishingLureComponent> _lureQuery;

    [Dependency] private INetManager _net = default!; // Arcane

    private CompName _fishName;

    public override void Initialize()
    {
        base.Initialize();

        _fishName = Factory.CompName<FishComponent>();
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (!_timing.IsFirstTimePredicted || _timing.ApplyingState)
            return;

        var now = _timing.CurTime;
        var activeFishers = EntityQueryEnumerator<ActiveFisherComponent>();
        while (activeFishers.MoveNext(out var fisher, out var fisherComp))
        {
            var rod = fisherComp.FishingRod;
            if (!_rodQuery.TryComp(rod, out var rodComp) ||
                rodComp.FishingLure is not { } lure ||
                !_activeRodQuery.TryComp(rod, out var active))
            {
                RemCompDeferred(fisher, fisherComp);
                continue;
            }

            // Fish fighting logic
            // Arcane-Start
            var struggle = active.FishDifficulty;
            if (active.ServerAuthoritativeBite)
            {
                if (_net.IsClient)
                    continue;
                if (!TryComp<PendingMixedLegacyFishingComponent>(rod, out var privateCatch) ||
                    privateCatch.Outcome is null || active.Fisher != fisher ||
                    !IsCurrentLegacyMixedLure(rod, rodComp, fisher, privateCatch))
                {
                    StopFishing((rod, rodComp), fisher);
                    continue;
                }
                struggle = privateCatch.Struggle;
            }
            // Arcane-End

            CalculateFightingTimings((fisher, fisherComp), struggle); // Arcane-Edit: active > struggle

            if (fisherComp.TotalProgress < 0)
            {
                // It's over
                _popup.PopupEntity(Loc.GetString("fishing-progress-fail"), fisher, fisher);
                StopFishing((rod, rodComp), fisher);
            }
            else if (fisherComp.TotalProgress >= 1)
            {
                // Arcane-Start
                if (!_net.IsClient && TryComp<PendingMixedLegacyFishingComponent>(rod, out var mixed))
                {
                    var outcome = mixed.Outcome;
                    var position = Transform(lure).Coordinates;
                    StopFishing((rod, rodComp), fisher);
                    if (outcome is { } mixedOutcome && AwardSelectedFishingCatch(mixedOutcome, position, fisher) &&
                        mixedOutcome.Kind == FishingCatchKind.Fish)
                    {
                        _popup.PopupEntity(Loc.GetString("fishing-progress-success"), fisher, fisher);
                    }
                    continue;
                }
                // Arcane-End

                if (active.Fish is { } fish)
                {
                    ThrowFishReward(fish, lure, fisher);
                    _popup.PopupEntity(Loc.GetString("fishing-progress-success"), fisher, fisher);
                }

                StopFishing((rod, rodComp), fisher);
            }
        }

        var fishingSpots = EntityQueryEnumerator<ActiveFishingRodComponent>();
        while (fishingSpots.MoveNext(out var rod, out var active))
        {
            if (active.Reeling || active.FishingStartTime == null || now < active.FishingStartTime)
                continue;

            // Arcane-Start
            if (active.ServerAuthoritativeBite && _net.IsClient)
                continue;
            // Arcane-End

            // Trigger start of the fishing process
            if (!_rodQuery.TryComp(rod, out var comp) || TerminatingOrDeleted(active.Fisher))
            {
                RemCompDeferred(rod, active);
                // Arcane-Start
                if (!_net.IsClient)
                    RemComp<PendingMixedLegacyFishingComponent>(rod);
                // Arcane-End
                continue;
            }

            var fisher = active.Fisher;
            // Arcane-Start
            if (active.ServerAuthoritativeBite &&
                (!TryComp<PendingMixedLegacyFishingComponent>(rod, out var mixed) ||
                 !TryLatchLegacyMixedCatch(rod, comp, active, mixed)))
            {
                StopFishing((rod, comp), fisher);
                continue;
            }
            // Arcane-End

            var activeFisher = EnsureComp<ActiveFisherComponent>(fisher);
            activeFisher.FishingRod = rod;
            activeFisher.ProgressPerUse *= comp.Efficiency;
            activeFisher.TotalProgress = comp.StartingProgress;
            activeFisher.NextStruggle = now + comp.StartingStruggleTime; // Compensate for ping, give them a bit of time
            Dirty(fisher, activeFisher);

            _popup.PopupEntity(Loc.GetString("fishing-progress-start"), fisher, fisher);
            active.Reeling = true;
            // Arcane-Start
            if (active.ServerAuthoritativeBite)
                Dirty(rod, active);
            // Arcane-End
        }

        var fishingLures = EntityQueryEnumerator<FishingLureComponent, TransformComponent>();
        while (fishingLures.MoveNext(out var fishingLure, out var lureComp, out var xform))
        {
            if (lureComp.ExternalCycle || now < lureComp.NextUpdate) // Arcane-Edit: External lures have their own lifecycle.
                continue;

            lureComp.NextUpdate = now + lureComp.UpdateInterval;

            if (TerminatingOrDeleted(lureComp.FishingRod) ||
                !_rodQuery.TryComp(lureComp.FishingRod, out var fishingRodComp))
                continue;

            var lurePos = _transform.GetMapCoordinates(xform);
            var rodPos = _transform.GetMapCoordinates(lureComp.FishingRod);
            var distance = lurePos.Position - rodPos.Position;
            var fisher = Transform(lureComp.FishingRod).ParentUid;

            if (TerminatingOrDeleted(fisher) ||
                distance.Length() > fishingRodComp.BreakOnDistance ||
                lurePos.MapId != rodPos.MapId ||
                !_hands.IsHolding(fisher, lureComp.FishingRod) ||
                !HasComp<ActorComponent>(fisher))
            {
                var rod = (lureComp.FishingRod, fishingRodComp);
                StopFishing(rod, fisher);
                ToggleFishingActions(rod, fisher, false);
            }
        }
    }

    /// <summary>
    /// if AddPulling is true, we ADD Pulling action and REMOVE Throwing action.
    /// Basically true if we start, and false if we end.
    /// </summary>
    private void ToggleFishingActions(Entity<FishingRodComponent> ent, EntityUid fisher, bool addPulling)
    {
        if (TerminatingOrDeleted(ent) || TerminatingOrDeleted(fisher))
            return;

        if (addPulling)
        {
            _actions.RemoveAction(ent.Comp.ThrowLureActionEntity);
            _actions.AddAction(fisher, ref ent.Comp.PullLureActionEntity, ent.Comp.PullLureActionId, ent);
        }
        else
        {
            _actions.RemoveAction(ent.Comp.PullLureActionEntity);
            _actions.AddAction(fisher, ref ent.Comp.ThrowLureActionEntity, ent.Comp.ThrowLureActionId, ent);
        }
    }

    private void CalculateFightingTimings(Entity<ActiveFisherComponent> fisher, float struggle) // Arcane-Edit: ActiveFishingRodComponent active > float struggle
    {
        if (_timing.CurTime < fisher.Comp.NextStruggle)
            return;

        var rand = SharedRandomExtensions.PredictedRandom(_timing, GetNetEntity(fisher));
        fisher.Comp.NextStruggle = _timing.CurTime + TimeSpan.FromSeconds(rand.NextFloat(0.06f, 0.18f));
        fisher.Comp.TotalProgress -= struggle; // Arcane-Edit: active.FishDifficulty > struggle
        Dirty(fisher);
    }

    /// <summary>
    /// Sets up fishing lure and throws it
    /// </summary>
    private EntityUid? SpawnLure(Entity<FishingRodComponent> ent, EntityUid player, EntityCoordinates target, bool external = false) // Arcane-Edit
    {
        var (uid, comp) = ent;
        var targetCoords = _transform.ToMapCoordinates(target);
        var playerCoords = _transform.GetMapCoordinates(player);

        var lure = PredictedSpawnNextToOrDrop(comp.FloatPrototype, player);
        comp.FishingLure = lure;
        Dirty(uid, comp);

        // Calculate throw direction
        var direction = targetCoords.Position - playerCoords.Position;
        if (direction == Vector2.Zero)
            direction = Vector2.UnitX; // If the user somehow manages to click directly in the center of themself, just toss it to the right i guess.

        // Arcane-Start: Classify the authoritative lure before any shared contact handling.
        if (external)
            EnsureComp<FishingLureComponent>(lure).ExternalCycle = true;
        // Arcane-End

        // Yeet
        var thrown = _throwing.TryThrow(lure, direction, 15f, player, 2f, null, true); // Arcane-Edit: Check the external launch result.
        // Arcane-Start
        if (external && !thrown)
        {
            EndExternalFishing(uid, lure, player);
            return null;
        }
        // Arcane-End

        // Set up lure component
        var lureComp = EnsureComp<FishingLureComponent>(lure);
        lureComp.FishingRod = uid;
        lureComp.Fisher = player;
        Dirty(lure, lureComp);

        // Rope visuals
        var visuals = EnsureComp<JointVisualsComponent>(lure);
        visuals.Sprite = comp.RopeSprite;
        visuals.OffsetA = comp.RopeLureOffset;
        visuals.OffsetB = comp.RopeUserOffset;
        visuals.Target = uid;
        Dirty(lure, visuals);
        return lure; // Arcane
    }

    /// <summary>
    /// Spawns a fish and throws it to our player!
    /// </summary>
    private void ThrowFishReward(EntProtoId fishId, EntityUid lure, EntityUid target)
    {
        // Arcane-Edit-Start: Allow the authoritative cycle to save the position before retiring its session.
        ThrowFishReward(fishId, Transform(lure).Coordinates, target);
    }

    private bool ThrowFishReward(EntProtoId fishId, EntityCoordinates position, EntityUid target,
        bool verifyAuthoritative = false)
        => ThrowFishReward(fishId, position, target, out _, verifyAuthoritative);

    private bool ThrowFishReward(EntProtoId fishId, EntityCoordinates position, EntityUid target,
        out EntityUid? verifiedFish, bool verifyAuthoritative = false,
        Func<bool>? authorizePrivate = null, Action<EntityUid>? observePrivateSpawn = null,
        bool publishCaught = true, Func<EntityUid,bool>? stageBeforeStartup = null)
    {
        verifiedFish = null;
        // Arcane-Edit-End
        if (authorizePrivate != null && !authorizePrivate())
            return false;
        EntityUid fish;
        if(stageBeforeStartup==null)
            fish=PredictedSpawnAtPosition(fishId,position);
        else if(authorizePrivate==null||!TrySpawnTypedBeforeStartup(fishId,position,authorizePrivate,stageBeforeStartup,observePrivateSpawn,out fish))
            return false;
        // Capture the exact native UID even if a later callback invalidates the award.
        if(stageBeforeStartup==null)observePrivateSpawn?.Invoke(fish);

        // The original predicted legacy path remains unchanged. Authoritative
        // external/mixed awards must be a live physical fish on the original map.
        bool LiveAward()
        {
            return (authorizePrivate == null || authorizePrivate()) &&
                   !TerminatingOrDeleted(fish) && !EntityManager.IsQueuedForDeletion(fish) &&
                   !TerminatingOrDeleted(target) && !EntityManager.IsQueuedForDeletion(target) &&
                   HasComp<FishComponent>(fish) && HasComp<ItemComponent>(fish) &&
                   MetaData(fish).EntityPrototype?.ID == fishId.Id && _transform.IsValid(position) &&
                   _transform.GetMapCoordinates(fish).MapId == _transform.GetMapId(position) &&
                   _transform.GetMapCoordinates(target).MapId == _transform.GetMapId(position);
        }

        if (verifyAuthoritative && !LiveAward())
            return false;

        // The separate private proof has no generic objective/achievement or payout.
        if (publishCaught)
        {
            var ev = new FishCaughtEvent(fish, target);
            RaiseLocalEvent(fish, ref ev);
        }
        if (verifyAuthoritative && !LiveAward())
            return false;

        // Throw da fish back to the player because it looks funny
        var direction = _transform.GetWorldPosition(target) - _transform.ToWorldPosition(position);
        if (direction == Vector2.Zero)
        // Arcane-Edit-Start: Preserve the verified UID when no throw is needed.
        {
            if (verifyAuthoritative)
                verifiedFish = fish;
            return true;
        }
        // Arcane-Edit-End

        var length = direction.Length();
        var distance = Math.Clamp(length, 0.5f, 15f);
        direction *= distance / length;

        var thrown = _throwing.TryThrow(fish, direction, 7f);
        if (authorizePrivate != null && !thrown) return false;
        // Arcane-Edit-Start: Publish the verified UID only after the final live award check.
        var awarded = !verifyAuthoritative || LiveAward();
        if (verifyAuthoritative && awarded)
            verifiedFish = fish;
        return awarded;
        // Arcane-Edit-End
    }

    /// <summary>
    /// Reels the fishing rod back and stops fishing progress if arguments are passed to it.
    /// </summary>
    private void StopFishing(Entity<FishingRodComponent?> ent, EntityUid? fisher)
    {
        if (!_rodQuery.Resolve(ent, ref ent.Comp, false))
            return;

        // Arcane-Start
        var mixed = !_net.IsClient && _activeRodQuery.TryComp(ent.Owner, out var active) &&
                    active.ServerAuthoritativeBite;
        // Arcane-End
        RemComp<ActiveFishingRodComponent>(ent);
        // Arcane-Start
        if (!_net.IsClient)
            RemComp<PendingMixedLegacyFishingComponent>(ent);
        // Arcane-End

        QueueDel(ent.Comp.FishingLure);

        if (_fisherQuery.TryComp(fisher, out var fisherComp))
        {
            RemComp(fisher.Value, fisherComp);

            if (!mixed) // Arcane
                ToggleFishingActions((ent, ent.Comp), fisher.Value, false);
        }

        // Arcane-Start
        // A pre-bite rejection also needs to restore the cast action. Never grant it
        // to an actor who no longer holds the rod.
        if (mixed && !TerminatingOrDeleted(ent.Owner))
        {
            var holder = Transform(ent.Owner).ParentUid;
            if (!TerminatingOrDeleted(holder) && _hands.IsHolding(holder, ent.Owner))
                ToggleFishingActions((ent, ent.Comp), holder, false);
            else
                _actions.RemoveAction(ent.Comp.PullLureActionEntity);
        }
        // Arcane-End

        ent.Comp.FishingLure = null;
        Dirty(ent, ent.Comp);
    }

    #region Terminating Events

    [SubscribeLocalEvent]
    private void OnRodTerminating(Entity<FishingRodComponent> ent, ref EntityTerminatingEvent args)
    {
        StopFishing(ent.AsNullable(), fisher: Transform(ent).ParentUid);
    }

    [SubscribeLocalEvent]
    private void OnLureTerminating(Entity<FishingLureComponent> ent, ref EntityTerminatingEvent args)
    {
        // Arcane-Start: A queued old lure must not end a newer cast.
        if (!_rodQuery.TryComp(ent.Comp.FishingRod, out var rod) || rod.FishingLure != ent.Owner)
            return;

        if (ent.Comp.ExternalCycle)
        {
            EndExternalFishing(ent.Comp.FishingRod, ent.Owner, ent.Comp.Fisher);
            return;
        }

        // Arcane-End
        StopFishing(ent.Comp.FishingRod, ent.Comp.Fisher);
    }

    #endregion

    #region Event Handling

    [SubscribeLocalEvent]
    private void OnThrowFloat(Entity<FishingRodComponent> ent, ref ThrowFishingLureActionEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        if (ent.Comp.FishingLure != null || !_transform.IsValid(args.Target))
            return;

        var player = args.Performer;
        // Arcane-Start
        if (ent.Comp.ExternalCycle)
        {
            TryExternalCast(ent, player, args.Target);
            return;
        }

        // Arcane-End
        SpawnLure(ent, player, args.Target);
        ToggleFishingActions(ent, player, true);
    }

    [SubscribeLocalEvent]
    private void OnPullLure(Entity<FishingRodComponent> ent, ref PullFishingLureActionEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;

        var player = args.Performer;
        var (uid, comp) = ent;

        // Arcane-Start
        if (comp.ExternalCycle)
        {
            if (!_net.IsClient)
            {
                var action = new ExternalFishingRodActionEvent(player, true);
                RaiseLocalEvent(ent, ref action);
            }
            return;
        }

        // Arcane-End
        if (comp.FishingLure == null)
        {
            ToggleFishingActions(ent, player, true);
            return;
        }

        _popup.PopupEntity(Loc.GetString("fishing-rod-remove-lure", ("ent", Name(uid))), uid, uid);

        if (!_lureQuery.TryComp(comp.FishingLure, out var lureComp))
            return;

        if (lureComp.AttachedEntity is { } attachedEnt && Exists(attachedEnt))
        {
            // TODO: so this kinda just lets you pull anything right up to you, it should instead just apply an impulse in your direction modfiied by the weight of the player vs the object
            // Also we need to autoreel/snap the line if the player gets too far away
            // Also we should probably PVS override the lure if the rod is in PVS, and vice versa to stop the joint visuals from popping in/out
            var targetCoords = _transform.GetMapCoordinates(attachedEnt);
            var playerCoords = _transform.GetMapCoordinates(player);
            var rand = SharedRandomExtensions.PredictedRandom(_timing, GetNetEntity(uid));

            // Calculate throw direction
            var direction = (playerCoords.Position - targetCoords.Position) * rand.NextFloat(0.2f, 0.85f);

            // Yeet
            _throwing.TryThrow(attachedEnt, direction, 4f, player);
        }

        StopFishing(ent.AsNullable(), player);
        ToggleFishingActions(ent, player, false);
    }

    [SubscribeLocalEvent]
    private void OnFishingRodInit(Entity<FishingRodComponent> ent, ref MapInitEvent args)
    {
        _actions.AddAction(ent, ref ent.Comp.ThrowLureActionEntity, ent.Comp.ThrowLureActionId);
    }

    [SubscribeLocalEvent]
    private void OnRodParentChanged(Entity<FishingRodComponent> ent, ref EntParentChangedMessage args)
    {
        if (TerminatingOrDeleted(ent) || !Exists(args.Transform.ParentUid))
            return;

        // Arcane-Start: External lifecycle validates the current active hand.
        if (ent.Comp.ExternalCycle)
            return;
        // Arcane-End

        // Anything that is an active fisher should be fine.
        if (!_fisherQuery.HasComp(args.Transform.ParentUid))
        {
            StopFishing(ent.AsNullable(), args.OldParent);
        }
    }

    [SubscribeLocalEvent]
    private void OnGetActions(Entity<FishingRodComponent> ent, ref GetItemActionsEvent args)
    {
        if (ent.Comp.FishingLure == null)
            args.AddAction(ref ent.Comp.ThrowLureActionEntity, ent.Comp.ThrowLureActionId);
        else
            args.AddAction(ref ent.Comp.PullLureActionEntity, ent.Comp.PullLureActionId);
    }

    [SubscribeLocalEvent]
    private void OnRodUseInHand(Entity<FishingRodComponent> ent, ref UseInHandEvent args)
    {
        // Arcane-Start
        if (!args.Handled && ent.Comp.ExternalCycle)
        {
            args.Handled = true;
            args.ApplyDelay = false;
            if (!_net.IsClient)
            {
                var action = new ExternalFishingRodActionEvent(args.User, false);
                RaiseLocalEvent(ent, ref action);
            }
            return;
        }

        // Arcane-End
        if (args.Handled || !_fisherQuery.TryComp(args.User, out var fisherComp))
            return;

        args.Handled = true;
        if (!_timing.IsFirstTimePredicted)
            return;

        // Arcane-Start
        if (_activeRodQuery.TryComp(fisherComp.FishingRod, out var active) && active.ServerAuthoritativeBite &&
            (_net.IsClient || fisherComp.FishingRod != ent.Owner ||
             active.Fisher != args.User ||
             !TryComp<PendingMixedLegacyFishingComponent>(ent.Owner, out var mixedCatch) ||
             mixedCatch.Outcome is null ||
             !IsCurrentLegacyMixedLure(ent.Owner, ent.Comp, args.User, mixedCatch)))
        {
            return;
        }
        // Arcane-End

        fisherComp.TotalProgress += fisherComp.ProgressPerUse * ent.Comp.Efficiency;
        Dirty(args.User, fisherComp);
    }

    [SubscribeLocalEvent]
    private void OnLureCollide(Entity<FishingLureComponent> ent, ref StartCollideEvent args)
    {
        // Arcane-Start: Only a settled position can start an external fishing session.
        if (ent.Comp.ExternalCycle)
            return;

        // Arcane-End
        // TODO: make it so this can collide with any unacnchored objects (items, mobs, etc) but not the player casting it (get parent of rod?)
        // Fishing spot logic
        var attachedEnt = args.OtherEntity;

        if (!_spotQuery.TryComp(attachedEnt, out var spotComp))
        {
            if (args.OtherBody.BodyType == BodyType.Static)
                return;

            Anchor(ent, attachedEnt);
            return;
        }

        // Arcane-Start
        if (spotComp.ZoneWater)
            return;

        if (Transform(attachedEnt).GridUid is { } grid)
        {
            var attempt = new FishingSpotCollisionAttemptEvent();
            RaiseLocalEvent(grid, ref attempt);
            if (attempt.Cancelled)
                return;
        }

        // Arcane-End
        // Anchor fishing float on an entity
        Anchor(ent, attachedEnt);

        StartFishing(ent, spotComp); // Arcane
    }

    // Arcane-Start
    /// <summary>
    /// Start the normal bite and reeling sequence without attaching the lure to an entity.
    /// </summary>
    public bool TryStartZoneFishing(Entity<FishingLureComponent> lure, FishingSpotComponent spot)
        => TryStartZoneFishing(lure, spot, 1f, 0f);

    public bool TryStartZoneFishing(Entity<FishingLureComponent> lure, FishingSpotComponent spot,
        float biteActivity, float linePressure)
    {
        var fisher = lure.Comp.Fisher;
        var rod = lure.Comp.FishingRod;
        if (_net.IsClient || !float.IsFinite(biteActivity) || biteActivity is < 0.05f or > 3f ||
            !float.IsFinite(linePressure) || linePressure is < 0f or > 0.12f ||
            TerminatingOrDeleted(lure) ||
            TerminatingOrDeleted(fisher) ||
            lure.Comp.AttachedEntity is not null ||
            !_rodQuery.TryComp(rod, out var rodComp) ||
            rodComp.FishingLure != lure.Owner ||
            _activeRodQuery.HasComp(rod) ||
            !_hands.IsHolding(fisher, rod))
        {
            return false;
        }

        var lurePos = _transform.GetMapCoordinates(lure.Owner);
        var fisherPos = _transform.GetMapCoordinates(fisher);
        if (lurePos.MapId != fisherPos.MapId ||
            (lurePos.Position - fisherPos.Position).LengthSquared() > rodComp.BreakOnDistance * rodComp.BreakOnDistance)
        {
            return false;
        }

        RemComp<ItemComponent>(lure);
        RemComp<PullableComponent>(lure);
        StartFishing(lure, spot, biteActivity, linePressure);
        return true;
    }

    private void StartFishing(Entity<FishingLureComponent> ent, FishingSpotComponent spotComp,
        float biteActivity = 1f, float linePressure = 0f)
    {
        // Arcane-End
        // Arcane-Edit-Start
        var rod = ent.Comp.FishingRod;
        var active = EnsureComp<ActiveFishingRodComponent>(rod);
        active.ServerAuthoritativeBite = spotComp.ZoneWater && spotComp.MixedCatchTable != null;
        if (active.ServerAuthoritativeBite)
        {
            // The networked component is never a channel for a mixed outcome identity.
            active.Fish = null;
            active.FishDifficulty = FishComponent.DefaultDifficulty;
            if (!_net.IsClient)
            {
                // Defer this policy's only draw until a real, still-valid timed bite.
                var pending = EnsureComp<PendingMixedLegacyFishingComponent>(rod);
                pending.Spot = spotComp;
                pending.Table = spotComp.MixedCatchTable;
                pending.Struggle = 0f;
                pending.LinePressure = linePressure;
                pending.Lure = ent.Owner;
                pending.Outcome = null;
            }
        }
        else
        {
            // No pending mixed outcome can survive into a new ordinary cast.
            if (!_net.IsClient)
                RemComp<PendingMixedLegacyFishingComponent>(rod);

            // Original single fish selection and difficulty on ordinary waters.
            var fish = _table.GetSpawns(spotComp.FishList).First();
            ProtoMan.Index(fish).TryComp<FishComponent>(_fishName, out var fishComp);
            active.Fish = fish;
            // The legacy minigame represents load as resistance per reel step, not a separate tension meter.
            active.FishDifficulty = (fishComp?.FishDifficulty ?? FishComponent.DefaultDifficulty) * (1f + linePressure);
        }
        // Arcane-Edit-End

        // Assign things that depend on the spot
        var rand = SharedRandomExtensions.PredictedRandom(_timing, GetNetEntity(rod));
        var time = spotComp.FishDefaultTimer + rand.NextFloat(-spotComp.FishTimerVariety, spotComp.FishTimerVariety);
        // Arcane-Start
        if (biteActivity != 1f)
            time = Math.Clamp(time / biteActivity, 0.1f, 45f);
        // Arcane-End
        active.FishingStartTime = _timing.CurTime + TimeSpan.FromSeconds(time);
        active.Fisher = ent.Comp.Fisher;
        Dirty(rod, active);
    }

    #endregion

    private void Anchor(Entity<FishingLureComponent> ent, EntityUid attachedEnt)
    {
        var spotPosition = _transform.GetWorldPosition(attachedEnt);
        _transform.SetWorldPosition(ent, spotPosition);
        _transform.SetParent(ent, attachedEnt);
        _physics.SetLinearVelocity(ent, Vector2.Zero);
        _physics.SetAngularVelocity(ent, 0f);
        ent.Comp.AttachedEntity = attachedEnt;
        Dirty(ent);
        RemComp<ItemComponent>(ent);
        RemComp<PullableComponent>(ent);
    }
}
