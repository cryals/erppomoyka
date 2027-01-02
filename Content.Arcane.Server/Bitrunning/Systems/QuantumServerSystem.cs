using System.Linq;
using System.Numerics;
using Content.Trauma.Common.Effects;
using Content.Server.Mind;
using Content.Server.Radio.EntitySystems;
using Content.Server.Popups;
using Content.Arcane.Server.Bitrunning.Components;
using Content.Arcane.Server.Fishing;
using Content.Arcane.Server.Fishing.Weather;
using Content.Arcane.Server.Fishing.Workbench;
using Content.Server.Actions;
using Content.Server.Antag.Components;
using Content.Server.Chat.Systems;
using Content.Server.Clothing.Systems;
using Content.Server.DeviceNetwork.Components;
using Content.Server.DoAfter;
using Content.Server.Ghost;
using Content.Server.Ghost.Roles.Components;
using Content.Server.Mobs;
using Content.Server.NPC.HTN;
using Content.Server.Polymorph.Components;
using Content.Server.Preferences.Managers;
using Content.Server.Stunnable;
using Content.Lavaland.Common.Mobs;
using Content.Arcane.Common.Bitrunning.Components;
using Content.Arcane.Shared.Bitrunning;
using Content.Arcane.Shared.Bitrunning.Components;
using Content.Arcane.Shared.Bitrunning.Prototypes;
using Content.Arcane.Shared.Bitrunning.Systems;
using Content.Goobstation.Shared.Fishing.Components;
using Content.Medical.Common.Targeting;
using Content.Shared.Chat;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.DeviceLinking;
using Content.Shared.DeviceNetwork.Components;
using Content.Shared.DoAfter;
using Content.Shared.Emag.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Inventory.VirtualItem;
using Content.Shared.Light.Components;
using Content.Shared.Mind.Components;
using Content.Shared.Mind;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Parallax;
using Content.Shared.Polymorph;
using Content.Shared.Popups;
using Content.Shared.Power;
using Content.Shared.Power.EntitySystems;
using Content.Shared.Preferences;
using Content.Shared.StatusEffectNew;
using Robust.Server.GameObjects;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;
using Robust.Shared.Physics.Events;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;
using Content.Shared.Atmos.EntitySystems;
using Content.Shared.Body;
using Content.Shared.Body.Systems;
using Content.Shared.Body.Components;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Prototypes;

namespace Content.Arcane.Server.Bitrunning.Systems;

public sealed partial class QuantumServerSystem : EntitySystem
{
    [Dependency] private BitrunningDomainSystem _domains = default!;
    [Dependency] private FishingMapEnvironmentSystem _fishingEnvironment = default!;
    [Dependency] private LoneStarLoanerAuthoritySystem _loanerAuthority = default!;
    [Dependency] private FishingBaitSlotSystem _fishingBaitSlots = default!;
    [Dependency] private FishingLoanerBaitIssueSystem _loanerBaitIssue = default!;
    [Dependency] private LoneStarFittedGearCustodySystem _loanerGearCustody = default!;
    [Dependency] private MudwaterLoanerCustodySystem _mudwaterLoanerCustody = default!;
    [Dependency] private MudwaterLoanerBaitSystem _mudwaterBait = default!;
    [Dependency] private FishingResearchLifecycleSystem _fishingReceipts = default!;
    [Dependency] private PrivateEmeraldClosedStockLeaseSystem _closedEmeraldLease = default!;
    [Dependency] private PrivateEmeraldE3LeaseSystem _e3 = default!;
    [Dependency] private MapSystem _map = default!;
    [Dependency] private MapLoaderSystem _mapLoader = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private MindSystem _mind = default!;
    [Dependency] private ActionsSystem _actions = default!;
    [Dependency] private NetpodSystem _netpod = default!;
    [Dependency] private MetaDataSystem _metaData = default!;
    [Dependency] private OutfitSystem _outfit = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private StunSystem _stun = default!;
    [Dependency] private StatusEffectsSystem _statusEffects = default!;
    [Dependency] private SharedDeviceLinkSystem _deviceLink = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedPowerReceiverSystem _power = default!;
    [Dependency] private BitrunningPointsSystem _bitrunningPoints = default!;
    [Dependency] private PrivateBaitAdmissionSystem _privateBait = default!;
    [Dependency] private ByteforgeSystem _byteforge = default!;
    [Dependency] private BitrunningDiskSystem _bitrunningDisk = default!;
    [Dependency] private IServerPreferencesManager _preferences = default!;
    [Dependency] private CommonSparksSystem _sparks = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private DeathgaspSystem _deathgasp = default!;
    [Dependency] private DoAfterSystem _doAfter = default!;
    [Dependency] private SharedInternalsSystem _internals = default!;
    [Dependency] private SharedGasTankSystem _gasTank = default!;
    [Dependency] private SharedVisualBodySystem _visualBody = default!;
    [Dependency] private HumanoidProfileSystem _humanoidProfile = default!;

    private static readonly EntProtoId ExitBlindnessStatusEffect = "StatusEffectBitrunningExitBlindness";
    private const string ServerSourcePort = "BitrunningServerSource";

    private static readonly TimeSpan DisconnectActionBlockDuration = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan DisconnectActionDoAfterDuration = TimeSpan.FromSeconds(5);

    public override void Initialize()
    {
        SubscribeLocalEvent<QuantumServerComponent, ComponentInit>(OnServerInit);
        SubscribeLocalEvent<QuantumServerComponent, MapInitEvent>(OnServerMapInit);
        SubscribeLocalEvent<QuantumServerComponent, InteractUsingEvent>(OnServerInteractUsing);
        SubscribeLocalEvent<QuantumServerComponent, EntityTerminatingEvent>(OnServerTerminating);
        SubscribeLocalEvent<QuantumServerComponent, PowerChangedEvent>(OnServerPowerChanged);
        SubscribeLocalEvent<AvatarConnectionComponent, DamageChangedEvent>(OnAvatarDamaged);
        SubscribeLocalEvent<AvatarConnectionComponent, MobStateChangedEvent>(OnAvatarStateChanged);
        SubscribeLocalEvent<AvatarConnectionComponent, BitrunningDisconnectAvatarActionEvent>(OnAvatarDisconnectAction);
        SubscribeLocalEvent<GhostAttemptHandleEvent>(OnGhostAttemptForAvatar);
        SubscribeLocalEvent<AvatarConnectionComponent, BitrunningDisconnectAvatarDoAfterEvent>(OnAvatarDisconnectDoAfter);
        SubscribeLocalEvent<AvatarConnectionComponent, SuicideEvent>(OnAvatarSuicide);
        SubscribeLocalEvent<AvatarConnectionComponent, PolymorphedEvent>(OnAvatarPolymorphed);
        // Before the senders: clearing the channel afterwards would not stop a message already sent.
        SubscribeLocalEvent<AvatarConnectionComponent, EntitySpokeEvent>(OnAvatarSpoke, before: [typeof(HeadsetSystem), typeof(RadioSystem)]);
        SubscribeLocalEvent<AvatarConnectionComponent, GetAntagSelectionBlockerEvent>(OnAvatarGetAntagSelectionBlocker);
        SubscribeLocalEvent<AvatarConnectionComponent, EntityTerminatingEvent>(OnAvatarTerminating);
    }

    private void OnServerInit(Entity<QuantumServerComponent> ent, ref ComponentInit args)
    {
        _deviceLink.EnsureSourcePorts(ent.Owner, ServerSourcePort);
        UpdateServerVisuals(ent);
    }

    private void OnServerMapInit(Entity<QuantumServerComponent> ent, ref MapInitEvent args)
    {
        _byteforge.RefreshLinkedByteforge(ent);
        UpdateServerVisuals(ent);
    }

    private void OnServerTerminating(Entity<QuantumServerComponent> ent, ref EntityTerminatingEvent args)
    {
        StopDomain(ent, true);
    }

    private void OnServerInteractUsing(Entity<QuantumServerComponent> ent, ref InteractUsingEvent args)
    {
        if (ent.Comp.State != BitrunningServerState.Running)
            return;

        args.Handled = true;
        _popup.PopupEntity(Loc.GetString("bitrunning-server-active"), ent, args.User);
    }

    private void OnServerPowerChanged(Entity<QuantumServerComponent> ent, ref PowerChangedEvent args)
    {
        UpdateServerVisuals(ent);

        if (args.Powered || ent.Comp.State != BitrunningServerState.Running)
            return;

        foreach (var connection in ent.Comp.ActiveConnections.ToArray())
        {
            DisconnectAvatar(connection, true);
        }
    }

    public bool TryColdBoot(EntityUid serverUid, string domainId, bool randomized = false)
    {
        if (_publicEmeraldBoots.Contains(serverUid) || !TryComp<QuantumServerComponent>(serverUid, out var server))
            return false;

        if (!_power.IsPowered(serverUid))
            return false;

        if (server.State != BitrunningServerState.Ready)
            return false;

        if (server.CurrentDomain != null)
            return false;

        if (!_domains.TryGetDomain(domainId, out var domain))
            return false;

        // Exact canonical Emerald uses its typed, pre-debit physical stock/marker/forge/weather boot.
        // A shadow ID/path can never fall back to ordinary domain activation.
        if (domainId == PrivateEmeraldE3LeaseSystem.PublicEmeraldDomain ||
            domain.MapPath.CanonPath == PrivateEmeraldE3LeaseSystem.PublicEmeraldMapPath)
            return TryColdBootPublicEmerald(serverUid, server, domain, randomized);

        // The isolated closed-stock E1 prototype is pair-local only. Never accept a shadow or randomized route.
        if (domainId == PrivateEmeraldClosedStockLeaseSystem.Domain && !_closedEmeraldLease.MatchesFixture(domain, randomized))
            return false;
        if ((domainId == PrivateEmeraldE3LeaseSystem.Domain || domain.MapPath.CanonPath == PrivateEmeraldE3LeaseSystem.MapPath) &&
            !_e3.MatchesFixture(domain, randomized))
            return false;

        if (!CanAccessDomain(server, domain))
            return false;

        if (domain.Difficulty == BitrunningDifficulty.Extreme && !HasComp<EmaggedComponent>(serverUid))
            return false;

        if (server.Points < domain.Cost)
            return false;

        var fishingLighting = domain.IsFishing ? domain.FishingLighting : null;
        FishingMapEnvironmentSystem.Prepared? environment = null;
        if (domain.FishingEnvironmentProfile != null)
        {
            // Validate the explicit visual profile before creating the map or debiting deployment.
            if (!_fishingEnvironment.TryPrepare(domain, out var prepared))
                return false;
            environment = prepared;
        }

        var mapEntity = _map.CreateMap(out var mapId, runMapInit: fishingLighting == null && environment == null);
        if (fishingLighting != null)
            InitializeFishingMap(mapEntity, mapId, fishingLighting);
        else if (environment is { } visual && !_fishingEnvironment.TryInitializeMap(serverUid, mapEntity, mapId, domain.ID, visual))
        {
            _map.DeleteMap(mapId);
            return false;
        }

        EnsureComp<BitrunningDomainRuntimeComponent>(mapEntity);
        _metaData.SetEntityName(mapEntity, Loc.GetString(domain.Name));

        var parallax = EnsureComp<ParallaxComponent>(mapEntity);
        parallax.Parallax = HasComp<EmaggedComponent>(serverUid)
            ? "CyberRed"
            : "Cyber";
        Dirty(mapEntity, parallax);

        if (!_mapLoader.TryLoadGrid(mapId, domain.MapPath, out var grid, offset: Vector2.Zero))
        {
            _map.DeleteMap(mapId);
            return false;
        }

        // Cold boot is the only issuer of original loaner authority and finite bait stock.
        // Fail before server activation or deployment debit if native fill is incomplete.
        if (domainId == LoneStarLoanerRuntimeComponent.Domain &&
            (!TryIssueLoneStarLoaners(serverUid, mapEntity, grid.Value.Owner) ||
             !_loanerBaitIssue.TryIssueForRun(serverUid, mapEntity, grid.Value.Owner)))
        {
            _map.DeleteMap(mapId);
            return false;
        }

        // The separate, explicitly registered Mudwater route may issue exactly its two original rods.
        if (domainId == MudwaterLoanerRuntimeComponent.Domain &&
            (domain.MapPath.CanonPath != MudwaterLoanerRuntimeComponent.MapPath ||
             !TryIssueMudwaterLoaners(serverUid, mapEntity, grid.Value.Owner) ||
             !_mudwaterBait.TryIssueForRun(serverUid, mapEntity, grid.Value.Owner)))
        {
            _map.DeleteMap(mapId);
            return false;
        }

        // Bind exactly the native closed V5 stock before Running, never create stock or enable fishing.
        if (domainId == PrivateEmeraldClosedStockLeaseSystem.Domain &&
            !_closedEmeraldLease.TryBindBeforeRun(serverUid, mapEntity, grid.Value.Owner, domain))
        {
            _map.DeleteMap(mapId);
            return false;
        }
        if (domainId == PrivateEmeraldE3LeaseSystem.Domain &&
            !_e3.TryBindBeforeRun(serverUid, mapEntity, grid.Value.Owner, domain))
        {
            _map.DeleteMap(mapId);
            return false;
        }

        var objectiveType = PickObjectiveType(domain);

        server.DomainMapUid = mapEntity;
        server.DomainGridUid = grid.Value;
        server.CurrentDomain = domainId;
        server.State = BitrunningServerState.Running;
        server.DomainStartTime = _timing.CurTime;
        if (domainId == PrivateEmeraldE3LeaseSystem.Domain)
            _e3.OnNativeRunStarted(serverUid);
        server.ObjectivePoints = 0;
        server.NextSatiationProgressTime = _timing.CurTime;
        server.ObjectiveType = objectiveType;
        server.ObjectiveGoal = ResolveObjectiveGoal((serverUid, server), domain, objectiveType);
        server.ObjectiveCompleted = false;
        server.CompletionLootDelivered = false;
        server.Points -= domain.Cost;
        server.CooldownEndTime = TimeSpan.Zero;
        server.AllowDiskModifications = domain.AllowDiskModifications;
        server.AllowProfileLoad = domain.AllowProfileLoad;
        server.WasRandomizedRun = randomized;
        server.GrantedItemDisks.Clear();
        if (environment != null)
            _fishingEnvironment.BindInitializedMap(mapEntity);

        var netpodQuery = EntityQueryEnumerator<NetpodComponent>();
        while (netpodQuery.MoveNext(out var uid, out var pod))
        {
            if (pod.LinkedServer == serverUid)
            {
                pod.DeployedAvatar = false;
                pod.Avatar = null;
            }
        }

        ResolveDomainMarkers((serverUid, server));
        CleanupObjectiveArtifacts((serverUid, server));
        // Conditional TX gate only for a real configured working station venue; no change to ordinary unbound TX.
        EntityManager.System<PrivateStationFloatProjectionSystem>().ObservePublicTexasBoot(serverUid,server);
        _audio.PlayPvs(server.DomainStartSound, serverUid);
        _audio.PlayPvs(server.DomainLoadedSound, serverUid);
        UpdateServerVisuals((serverUid, server));
        Dirty(serverUid, server);
        return true;
    }

    private bool TryIssueLoneStarLoaners(EntityUid server, EntityUid map, EntityUid grid)
    {
        var basic = 0;
        var fitted = 0;
        var loaners = AllEntityQuery<FishingRodComponent, TransformComponent, MetaDataComponent>();
        while (loaners.MoveNext(out var uid, out var rod, out var xform, out var metadata))
        {
            if (xform.MapUid != map || xform.GridUid != grid ||
                !LoneStarLoanerRuntimeComponent.IsLoanerPrototype(metadata.EntityPrototype?.ID))
                continue;

            if (!rod.ExternalCycle || xform.ParentUid != grid ||
                TerminatingOrDeleted(uid) || EntityManager.IsQueuedForDeletion(uid) ||
                HasComp<LoneStarLoanerRuntimeComponent>(uid))
                return false;

            FishingFloatRigSnapshot? gear = null;
            FishingBaitSlotState? baitSlot = null;
            if (metadata.EntityPrototype?.ID == LoneStarLoanerRuntimeComponent.FittedPrototype)
            {
                if (++fitted != 1 || !_loanerAuthority.TryCaptureFittedGear(uid, out var captured) ||
                    !_fishingBaitSlots.TryEnableFittedLoaner(uid, out var marker) ||
                    !_fishingBaitSlots.TryReadSlotState(uid, out var native) ||
                    !ReferenceEquals(marker, native.OptIn) || native.Bait is not null ||
                    native.Terminal != captured.Terminal)
                    return false;

                if (!_loanerGearCustody.TryBindFittedSet(server, map, grid, uid, captured))
                    return false;

                gear = captured;
                baitSlot = native;
            }
            else
            {
                basic++;
            }

            var issued = EnsureComp<LoneStarLoanerRuntimeComponent>(uid);
            issued.Server = server;
            issued.Map = map;
            issued.Grid = grid;
            issued.IssuedGear = gear;
            issued.IssuedBaitSlot = baitSlot;
        }

        return basic == 6 && fitted == 1;
    }

    private bool TryIssueMudwaterLoaners(EntityUid server, EntityUid map, EntityUid grid)
    {
        var originals = new List<EntityUid>();
        var expected = new[] { new Vector2(3.6f, 25.55f), new Vector2(4.52f, 25.53f) };
        var occupied = new HashSet<int>();
        var loaners = AllEntityQuery<FishingRodComponent, TransformComponent, MetaDataComponent>();
        while (loaners.MoveNext(out var uid, out var rod, out var xform, out var metadata))
        {
            if (xform.MapUid != map || metadata.EntityPrototype?.ID != MudwaterLoanerRuntimeComponent.Prototype)
                continue;
            if (xform.GridUid != grid || xform.ParentUid != grid || !rod.ExternalCycle ||
                TerminatingOrDeleted(uid) || EntityManager.IsQueuedForDeletion(uid) ||
                HasComp<MudwaterLoanerRuntimeComponent>(uid))
                return false;

            var position = xform.Coordinates.Position;
            var index = Array.FindIndex(expected, anchor => Vector2.DistanceSquared(anchor, position) < 0.000001f);
            if (index < 0 || !occupied.Add(index))
                return false;

            originals.Add(uid);
        }

        if (originals.Count != expected.Length)
            return false;

        foreach (var uid in originals)
        {
            if (!_mudwaterLoanerCustody.TryBindOriginal(server, map, grid, uid) ||
                !_mudwaterBait.TryBindOriginalSlot(server, map, grid, uid))
                return false;
        }

        return true;
    }

    private void InitializeFishingMap(EntityUid mapUid, MapId mapId, BitrunningFishingLighting lighting)
    {
        var tint = lighting.Daylight;
        // A nonzero cycle floor needs a visible base even if a prototype supplies black.
        if (tint.R == 0f && tint.G == 0f && tint.B == 0f)
            tint = BitrunningFishingLighting.DefaultDaylight;

        _map.SetAmbientLight(mapId, Color.FromSrgb(tint.WithAlpha(1f)));

        var cycle = EnsureComp<LightCycleComponent>(mapUid);
        cycle.Duration = TimeSpan.FromSeconds(Math.Clamp(lighting.CycleSeconds, 60, 86400));
        cycle.InitialOffset = false;
        // Use the round clock rather than restarting at noon on every deploy.
        cycle.Offset = cycle.Duration / 2;
        cycle.MinLightLevel = 0.34f;
        cycle.MaxLightLevel = 2.8f;
        cycle.ClipLight = 1.10f;
        cycle.MinLevel = new Color(0.54f, 0.67f, 0.88f);
        cycle.MaxLevel = new Color(1.70f, 1.60f, 2.20f);
        cycle.ClipLevel = new Color(1f, 1.02f, 1.08f);

        // MapInit snapshots the ambient into LightCycle. Start before loading the authored grid.
        _map.InitializeMap(mapId);
    }

    private void UpdateServerVisuals(Entity<QuantumServerComponent> serverEnt)
    {
        var visualState = !_power.IsPowered(serverEnt.Owner)
            ? QuantumServerVisualState.Unpowered
            : serverEnt.Comp.State switch
            {
                BitrunningServerState.Running => QuantumServerVisualState.Running,
                BitrunningServerState.CoolingDown => QuantumServerVisualState.Cooling,
                _ => QuantumServerVisualState.Ready,
            };

        _appearance.SetData(serverEnt, QuantumServerVisuals.QuantumServerState, visualState);
    }

    private void ResolveDomainMarkers(Entity<QuantumServerComponent> serverEnt)
    {
        serverEnt.Comp.ExitCoordinates = null;
        serverEnt.Comp.GoalCoordinates = null;
        serverEnt.Comp.CacheCoordinates = null;
        serverEnt.Comp.HasExplicitCacheMarker = false;
        serverEnt.Comp.SpawnCoordinates = null;

        if (serverEnt.Comp.DomainMapUid is not { } mapUid)
            return;

        var exits = EntityQueryEnumerator<BitrunningExitMarkerComponent, TransformComponent>();
        while (exits.MoveNext(out _, out _, out var xform))
        {
            if (xform.MapUid != mapUid)
                continue;

            serverEnt.Comp.ExitCoordinates ??= xform.Coordinates;
            break;
        }

        var goals = EntityQueryEnumerator<BitrunningGoalMarkerComponent, TransformComponent>();
        while (goals.MoveNext(out _, out _, out var xform))
        {
            if (xform.MapUid != mapUid)
                continue;

            serverEnt.Comp.GoalCoordinates ??= xform.Coordinates;
            break;
        }

        var rewardCacheCoordinates = new List<EntityCoordinates>();
        var rewardCacheMarkers = EntityQueryEnumerator<BitrunningRewardCacheSpawnMarkerComponent, TransformComponent>();
        while (rewardCacheMarkers.MoveNext(out _, out _, out var xform))
        {
            if (xform.MapUid != mapUid)
                continue;

            rewardCacheCoordinates.Add(xform.Coordinates);
        }

        if (rewardCacheCoordinates.Count > 0)
        {
            serverEnt.Comp.CacheCoordinates = rewardCacheCoordinates[0];
            serverEnt.Comp.HasExplicitCacheMarker = true;
        }

        var spawnMarkers = EntityQueryEnumerator<BitrunningAvatarSpawnMarkerComponent, TransformComponent>();
        while (spawnMarkers.MoveNext(out _, out _, out var xform))
        {
            if (xform.MapUid != mapUid)
                continue;

            serverEnt.Comp.SpawnCoordinates ??= xform.Coordinates;
            break;
        }

        if (serverEnt.Comp.ExitCoordinates == null && serverEnt.Comp.DomainGridUid is { } gridUid)
        {
            serverEnt.Comp.ExitCoordinates = TryComp<MapGridComponent>(gridUid, out var gridComp)
                ? new EntityCoordinates(gridUid, gridComp.LocalAABB.Center)
                : new EntityCoordinates(gridUid, Vector2.Zero);
        }

        serverEnt.Comp.GoalCoordinates ??= serverEnt.Comp.ExitCoordinates;
        serverEnt.Comp.CacheCoordinates ??= serverEnt.Comp.GoalCoordinates;
        serverEnt.Comp.SpawnCoordinates ??= serverEnt.Comp.ExitCoordinates;

        if (serverEnt.Comp.GoalCoordinates == null)
            return;

        var hasObjective = HasActiveObjective(serverEnt.Comp);
        if (!hasObjective)
            return;

        var isModular = TryGetCurrentDomain(serverEnt.Comp, out var domain) && domain?.IsModular == true;
        var objectiveTarget = Math.Max(1, serverEnt.Comp.ObjectiveGoal);

        switch (serverEnt.Comp.ObjectiveType)
        {
            case BitrunningObjectiveType.DeliveryCacheCrate:
                SpawnDeliveryObjectiveCaches(serverEnt, isModular, objectiveTarget);
                break;
            case BitrunningObjectiveType.CollectEncryptedCaches:
                SpawnEncryptedObjectiveCaches(serverEnt, isModular, objectiveTarget);
                break;
        }
    }

    private void SpawnDeliveryObjectiveCaches(Entity<QuantumServerComponent> serverEnt, bool isModular, int objectiveTarget)
    {
        var markerCandidates = new List<(EntProtoId Prototype, EntityCoordinates Coordinates)>();
        var markers = EntityQueryEnumerator<BitrunningObjectiveCacheCrateSpawnMarkerComponent, TransformComponent>();
        while (markers.MoveNext(out _, out var marker, out var xform))
        {
            if (xform.MapUid != serverEnt.Comp.DomainMapUid)
                continue;

            markerCandidates.Add((marker.CratePrototype, xform.Coordinates));
        }

        SpawnObjectiveMarkers(markerCandidates, isModular, objectiveTarget);
    }

    private void SpawnEncryptedObjectiveCaches(Entity<QuantumServerComponent> serverEnt, bool isModular, int objectiveTarget)
    {
        var markerCandidates = new List<(EntProtoId Prototype, EntityCoordinates Coordinates)>();
        var markers = EntityQueryEnumerator<BitrunningObjectiveEncryptedCacheSpawnMarkerComponent, TransformComponent>();
        while (markers.MoveNext(out _, out var marker, out var xform))
        {
            if (xform.MapUid != serverEnt.Comp.DomainMapUid)
                continue;

            markerCandidates.Add((marker.CachePrototype, xform.Coordinates));
        }

        SpawnObjectiveMarkers(markerCandidates, isModular, objectiveTarget);
    }

    private void SpawnObjectiveMarkers(List<(EntProtoId Prototype, EntityCoordinates Coordinates)> markerCandidates, bool isModular, int objectiveTarget)
    {
        if (markerCandidates.Count == 0)
            return;

        _random.Shuffle(markerCandidates);

        if (!isModular)
        {
            foreach (var marker in markerCandidates)
            {
                Spawn(marker.Prototype, marker.Coordinates);
                _sparks.DoSparks(marker.Coordinates);
            }

            return;
        }

        for (var i = 0; i < objectiveTarget; i++)
        {
            var marker = markerCandidates[i % markerCandidates.Count];
            Spawn(marker.Prototype, marker.Coordinates);
            _sparks.DoSparks(marker.Coordinates);
        }
    }

    public bool StopDomain(Entity<QuantumServerComponent> serverEnt, bool immediate = false)
    {
        if (!immediate && _publicEmeraldBoots.Contains(serverEnt.Owner)) return false;
        // A second stop (another console, a stale UI) would start a second cooldown timer.
        if (!immediate && serverEnt.Comp.State != BitrunningServerState.Running)
            return false;

        var firstEligibilityStop = _fishingReceipts.PrepareFirstEligibilityStop(serverEnt, immediate);
        _fishingReceipts.StopReceiptTracking(serverEnt.Owner);
        serverEnt.Comp.State = immediate
            ? BitrunningServerState.Ready
            : BitrunningServerState.CoolingDown;

        if (serverEnt.Comp.ActiveConnections.Count > 0)
            _audio.PlayPvs(serverEnt.Comp.DomainAlertSound, serverEnt.Owner);
        else
            _audio.PlayPvs(serverEnt.Comp.DomainStopSound, serverEnt.Owner);

        foreach (var connection in serverEnt.Comp.ActiveConnections.ToArray())
        {
            PlayAvatarLocalSound(connection, serverEnt.Comp.DomainAlertSound);
            DisconnectAvatar(connection, false);
        }

        var netpodQuery = EntityQueryEnumerator<NetpodComponent>();
        while (netpodQuery.MoveNext(out var uid, out var pod))
        {
            if (pod.LinkedServer == serverEnt.Owner)
            {
                pod.DeployedAvatar = false;
            }
        }

        if (serverEnt.Comp.DomainMapUid is { } mapUid)
            _map.DeleteMap(Comp<MapComponent>(mapUid).MapId);

        serverEnt.Comp.DomainMapUid = null;
        serverEnt.Comp.DomainGridUid = null;
        serverEnt.Comp.CurrentDomain = null;
        serverEnt.Comp.ActiveConnections.Clear();
        serverEnt.Comp.ExitCoordinates = null;
        serverEnt.Comp.GoalCoordinates = null;
        serverEnt.Comp.CacheCoordinates = null;
        serverEnt.Comp.HasExplicitCacheMarker = false;
        serverEnt.Comp.SpawnCoordinates = null;
        serverEnt.Comp.ObjectivePoints = 0;
        serverEnt.Comp.ObjectiveCompleted = false;
        serverEnt.Comp.CompletionLootDelivered = false;
        serverEnt.Comp.GrantedItemDisks.Clear();
        serverEnt.Comp.AllowProfileLoad = true;
        serverEnt.Comp.WasRandomizedRun = false;

        if (immediate)
        {
            serverEnt.Comp.CooldownEndTime = TimeSpan.Zero;
        }
        else
        {
            var effectiveEfficiency = Math.Max(serverEnt.Comp.CooldownEfficiency, 0.001f);
            var delay = TimeSpan.FromSeconds(serverEnt.Comp.Cooldown.TotalSeconds / effectiveEfficiency);
            var cooldownStarted = _timing.CurTime;
            var cooldownEnd = cooldownStarted + delay;
            serverEnt.Comp.CooldownEndTime = cooldownEnd;
            _fishingReceipts.ObserveFirstEligibilityCoolingDown(firstEligibilityStop, serverEnt, cooldownStarted, cooldownEnd);
            Timer.Spawn(delay, FinishCooldown);

            void FinishCooldown()
            {
                if (!TryComp(serverEnt.Owner, out QuantumServerComponent? server))
                    return;

                // Only the cooldown this timer was started for may end; a newer run or cooldown owns the state now.
                if (server.State != BitrunningServerState.CoolingDown || server.CooldownEndTime != cooldownEnd)
                    return;

                if (firstEligibilityStop != null)
                {
                    if (!ReferenceEquals(server, serverEnt.Comp))
                        return;

                    // The native float timer can fire a fraction of a tick before the absolute
                    // simulation deadline. Keep the same F1 cooldown and ticket until that deadline.
                    var remaining = cooldownEnd - _timing.CurTime;
                    if (remaining > TimeSpan.Zero)
                    {
                        // TimerManager can update a newly appended timer in this same frame.
                        // Two periods of padding (rounded up to a positive millisecond delay)
                        // keep the rearm from immediately calling itself before time advances.
                        var retry = remaining + _timing.TickPeriod + _timing.TickPeriod;
                        var retryMs = (int)Math.Clamp(Math.Ceiling(retry.TotalMilliseconds), 1d, int.MaxValue);
                        Timer.Spawn(retryMs, FinishCooldown);
                        return;
                    }
                }

                server.State = BitrunningServerState.Ready;
                server.CooldownEndTime = TimeSpan.Zero;
                _fishingReceipts.ObserveFirstEligibilityReady(firstEligibilityStop, (serverEnt.Owner, server), cooldownEnd);
                UpdateServerVisuals((serverEnt.Owner, server));
                Dirty(serverEnt.Owner, server);
            }
        }

        UpdateServerVisuals(serverEnt);
        Dirty(serverEnt);
        return true;
    }

    public bool TryConnectRunner(EntityUid serverUid, EntityUid podUid, EntityUid user)
    {
        if (_publicEmeraldBoots.Contains(serverUid) || !TryComp<QuantumServerComponent>(serverUid, out var server) || !TryComp<NetpodComponent>(podUid, out var pod))
            return false;

        if (!_power.IsPowered(serverUid))
            return false;

        if (server.State != BitrunningServerState.Running)
            return false;

        if (pod.Occupant != null && pod.Occupant != user)
            return false;

        if (server.ExitCoordinates == null)
            return false;

        if (!_mind.TryGetMind(user, out var mindId, out var mind))
            return false;
        var publicEmerald = server.CurrentDomain == PrivateEmeraldE3LeaseSystem.PublicEmeraldDomain;
        if (publicEmerald && !_e3.CanBeginPublicAdmission(serverUid, user, podUid, mindId)) return false;
        var publicTexasProjection=EntityManager.System<PrivateStationFloatProjectionSystem>();
        if(!publicTexasProjection.CanConnectPublicTexas(serverUid,podUid,user))return false;

        if (pod.Avatar != null || pod.DeployedAvatar)
        {
            if (TryReconnectRunner((podUid, pod), (serverUid, server), user))
            {
                _fishingReceipts.InvalidateReceiptRun(serverUid, FishingRunReceiptDenial.OwnerContinuity);
                if(pod.Avatar is {} reconnected&&!publicTexasProjection.ObservePublicTexasAdmission(serverUid,podUid,user,reconnected))
                {DisconnectAvatar(reconnected,false);return false;}
                return true;
            }

            // Public reconnect failure must not harm/clear a foreign kept shell or use generic fallback.
            if (publicEmerald) return false;
            if (pod.DeployedAvatar)
            {
                _popup.PopupEntity(Loc.GetString("bitrunning-netpod-connect-failed"), podUid, user);
                return false;
            }

            if (pod.Avatar is { } oldAvatar && Exists(oldAvatar))
                DisconnectAvatar(oldAvatar, true);

            pod.Avatar = null;
        }

        pod.DeployedAvatar = true;

        // The avatar body and its kit both follow this one profile, resolved once.
        HumanoidCharacterProfile? profile = ShouldLoadProfileAvatar(server, user) && TryGetHumanoidProfile(user, out var selected)
            ? selected
            : null;
        var avatar = SpawnAvatarForRunner(server, profile, server.SpawnCoordinates ?? server.ExitCoordinates.Value);
        EnsureComp<BitrunningDomainRuntimeComponent>(avatar);
        _metaData.SetEntityName(avatar, Name(user));

        var connection = EnsureComp<AvatarConnectionComponent>(avatar);
        connection.OriginalBody = user;
        connection.Server = serverUid;
        connection.Netpod = podUid;
        connection.RunnerMind = mindId;
        connection.NoHit = true;
        connection.DeleteOnDisconnect = GetDeleteOnDisconnect(server);
        _mind.TransferTo(mindId, avatar, mind: mind);
        PlayLocalSound(user, pod.ConnectStasisSound);
        PlayLocalSound(avatar, pod.ConnectAvatarSound);
        TryApplyAvatarOutfit(avatar, profile?.Species, server, podUid);

        if (HasComp<InternalsComponent>(avatar) && _internals.FindBestGasTank(avatar) is { } tank)
            _gasTank.ConnectToInternals(tank, user: avatar);

        _actions.AddAction(avatar, ref connection.DisconnectActionEntity, connection.DisconnectActionPrototype, avatar);
        var objectivePopupText = server.ObjectiveCompleted
            ? Loc.GetString("bitrunning-objective-completed")
            : GetObjectiveInstructions(server);
        _popup.PopupEntity(objectivePopupText, avatar, avatar, PopupType.Large);

        pod.Occupant = user;
        pod.Avatar = avatar;
        pod.LinkedServer = serverUid;

        server.ActiveConnections.Add(avatar);
        if (publicEmerald && !_e3.TryAdmitPublic(serverUid, avatar, user, podUid, mindId))
        {
            DisconnectAvatar(avatar, false);
            return false;
        }

        if(!publicTexasProjection.ObservePublicTexasAdmission(serverUid,podUid,user,avatar))
        {DisconnectAvatar(avatar,false);return false;}
        _netpod.UpdateVisuals((podUid, pod));
        Dirty(serverUid, server);
        _bitrunningDisk.RefreshAvatarEffects(avatar);
        if (server.CurrentDomain == PrivateEmeraldClosedStockLeaseSystem.Domain)
            _closedEmeraldLease.OnFreshAdmission(serverUid, avatar, user, podUid, mindId);
        else if (server.CurrentDomain == PrivateEmeraldE3LeaseSystem.Domain)
            _e3.OnFreshAdmission(serverUid, avatar, user, podUid, mindId);
        return true;
    }

    private bool TryReconnectRunner(Entity<NetpodComponent> pod, Entity<QuantumServerComponent> serverEnt, EntityUid user)
    {
        if (pod.Comp.Avatar is not { } avatarUid || !TryComp<AvatarConnectionComponent>(avatarUid, out var connection))
            return false;

        // A kept avatar only belongs to the run it was made in: after the pod moved to another server, or the
        // server started another domain, it stands on a map this server does not run.
        if (connection.Server != serverEnt.Owner || Transform(avatarUid).MapUid != serverEnt.Comp.DomainMapUid)
            return false;

        if (HasComp<ActorComponent>(avatarUid))
            return false;

        if (TryComp<MobStateComponent>(avatarUid, out var state) && state.CurrentState == MobState.Dead)
            return false;

        if (!_mind.TryGetMind(user, out var mindId, out var mind))
            return false;

        var isOriginalBodyReconnect = connection.OriginalBody == user;
        var isMindOwnerReconnect = connection.RunnerMind == mindId;
        if (!isOriginalBodyReconnect && !isMindOwnerReconnect)
            return false;
        var publicEmerald = serverEnt.Comp.CurrentDomain == PrivateEmeraldE3LeaseSystem.PublicEmeraldDomain;
        if (publicEmerald && (!isOriginalBodyReconnect || !isMindOwnerReconnect ||
            !_e3.CanReconnectPublic(serverEnt.Owner, avatarUid, user, pod.Owner, mindId))) return false;

        _mind.TransferTo(mindId, avatarUid, mind: mind);
        _actions.AddAction(avatarUid, ref connection.DisconnectActionEntity, connection.DisconnectActionPrototype, avatarUid);
        connection.Netpod = pod.Owner;
        connection.OriginalBody = user;

        if (publicEmerald)
        {
            pod.Comp.Occupant = user;
            pod.Comp.Avatar = avatarUid;
            pod.Comp.DeployedAvatar = true;
            pod.Comp.LinkedServer = serverEnt.Owner;
        }
        serverEnt.Comp.ActiveConnections.Add(avatarUid);
        if (publicEmerald)
        {
            if (!_e3.TryAdmitPublic(serverEnt.Owner, avatarUid, user, pod.Owner, mindId))
            {
                DisconnectAvatar(avatarUid, false);
                return false;
            }
            _netpod.UpdateVisuals((pod.Owner, pod.Comp));
        }
        var objectivePopupText = serverEnt.Comp.ObjectiveCompleted
            ? Loc.GetString("bitrunning-objective-completed")
            : GetObjectiveInstructions(serverEnt.Comp);
        _popup.PopupEntity(objectivePopupText, avatarUid, avatarUid, PopupType.Large);
        Dirty(serverEnt);

        _bitrunningDisk.RefreshAvatarEffects(avatarUid);
        return true;
    }

    private bool GetDeleteOnDisconnect(QuantumServerComponent server)
    {
        if (server.CurrentDomain == null || !_domains.TryGetDomain(server.CurrentDomain, out var domain))
            return false;

        return domain.DeleteAvatarOnDisconnect;
    }

    private void TryApplyAvatarOutfit(EntityUid avatar, ProtoId<SpeciesPrototype>? avatarSpecies, QuantumServerComponent server, EntityUid podUid)
    {
        if (!TryResolveLoadout(avatarSpecies, server, podUid, out var loadoutId))
            return;

        _outfit.SetOutfit(avatar, loadoutId);
    }

    private bool TryResolveLoadout(ProtoId<SpeciesPrototype>? avatarSpecies, QuantumServerComponent server, EntityUid podUid, out string loadout)
    {
        loadout = string.Empty;

        if (server.CurrentDomain != null &&
            _domains.TryGetDomain(server.CurrentDomain, out var domain) &&
            _domains.GetResolvedForcedLoadout(domain, avatarSpecies) is { } forcedLoadout)
        {
            loadout = forcedLoadout;
            return true;
        }

        if (TryComp<NetpodLoadoutComponent>(podUid, out var loadoutComp) && _netpod.GetResolvedPreferredLoadout(loadoutComp, avatarSpecies) is { } preferredLoadout)
        {
            loadout = preferredLoadout;
            return true;
        }

        return false;
    }

    public void DisconnectAvatar(EntityUid avatarUid, bool harmful)
        => DisconnectAvatar(avatarUid, harmful, null);

    private void DisconnectAvatar(EntityUid avatarUid, bool harmful, FishingResearchLifecycleSystem.MappedReceiptExit? receiptExit)
    {
        if (!TryComp<AvatarConnectionComponent>(avatarUid, out var connection) || connection.Disconnecting)
            return;

        connection.Disconnecting = true;
        harmful |= IsAvatarInCriticalState(avatarUid);
        _fishingReceipts.ObserveReceiptDisconnect(avatarUid, connection, harmful, receiptExit);

        // Revoke normal private holder rights before the native hand loop. The scoped
        // retiring token can authorize only this exact healthy hand removal; public unchanged.
        var retirement = _closedEmeraldLease.RevokeForDisconnect(avatarUid, connection.Server, harmful);
        var e3retirement = _e3.RevokeForDisconnect(avatarUid, connection.Server, harmful);
        try
        {
            ReleaseAvatarHands(avatarUid, retirement, e3retirement);
        }
        finally
        {
            _closedEmeraldLease.EndRetirement(retirement);
            _e3.EndRetirement(e3retirement);
        }

        var originalBody = connection.OriginalBody;
        var serverUid = connection.Server;
        var podUid = connection.Netpod;
        var canRedirectToBitrunner = CanRedirectToBitrunnerBody(connection, originalBody);

        // The link is no longer active: killing the avatar or ejecting the body below must not act on it again.
        connection.Netpod = null;
        _bitrunningDisk.UnregisterAvatar(avatarUid);

        if (originalBody is { } bodyUid && podUid is { } netpodUid && TryComp<NetpodComponent>(netpodUid, out var podComp))
            PlayLocalSound(bodyUid, podComp.DisconnectSound);

        if (originalBody is { } bodyToTransfer && TryResolveRunnerMind((avatarUid, connection), out var mindId))
            _mind.TransferTo(mindId, bodyToTransfer);

        if (connection.DeleteOnDisconnect)
            connection.OriginalBody = null;

        if (harmful && canRedirectToBitrunner && originalBody is { } redirectedBody && !IsAvatarInCriticalState(redirectedBody))
            TransferAvatarDamageToBitrunner((avatarUid, connection), redirectedBody, true);

        if (harmful && IsAvatarInCriticalState(avatarUid))
            KillAvatar(avatarUid);

        if (podUid != null && TryComp<NetpodComponent>(podUid.Value, out var pod))
        {
            pod.Occupant = TryComp<NetpodContainerComponent>(podUid.Value, out var containerComp)
                ? containerComp.BodyContainer.ContainedEntity
                : null;

            if (connection.DeleteOnDisconnect || _mobState.IsDead(avatarUid) || IsAvatarInCriticalState(avatarUid))
                pod.Avatar = null;

            _netpod.UpdateVisuals((podUid.Value, pod));

            _netpod.EjectOccupant(podUid.Value);
        }

        if (canRedirectToBitrunner)
            ApplyBitrunningExitEffects(originalBody, serverUid);

        if (serverUid != null && TryComp<QuantumServerComponent>(serverUid.Value, out var server))
        {
            server.ActiveConnections.Remove(avatarUid);
            Dirty(serverUid.Value, server);
        }

        if (connection.DeleteOnDisconnect)
            QueueDel(avatarUid);

        if (!HasComp<ActorComponent>(avatarUid))
        {
            _actions.RemoveAction(connection.DisconnectActionEntity);
            connection.DisconnectActionEntity = null;
        }

        connection.Disconnecting = false;
    }

    /// <summary>
    /// Whether the objective is done, or adding these points would finish it.
    /// </summary>
    public bool IsObjectiveDoneWith(QuantumServerComponent server, int points)
    {
        return server.ObjectiveCompleted
               || server.State == BitrunningServerState.Running
               && HasActiveObjective(server)
               && server.ObjectivePoints + points >= server.ObjectiveGoal;
    }

    public void AddObjectiveProgress(EntityUid serverUid, int points)
    {
        if (!TryComp<QuantumServerComponent>(serverUid, out var server) ||
            server.CurrentDomain == PrivateEmeraldE3LeaseSystem.PublicEmeraldDomain || server.CurrentDomain == PrivateEmeraldE3LeaseSystem.Domain ||
            server.DomainMapUid is { } e3map && _e3.IsE3Map(e3map))
            return;

        var typedTexas=EntityManager.System<PublicTexasProjectionResultSystem>();
        if(typedTexas.IsProtectedRun(server)&&!typedTexas.TryEnterNativeAdvance(serverUid,server,points))return;
        if (server.State != BitrunningServerState.Running)
            return;

        if (server.ObjectiveCompleted)
            return;

        if (!HasActiveObjective(server))
            return;

        server.ObjectivePoints += points;
        if (server.ObjectivePoints >= server.ObjectiveGoal)
            CompleteObjective((serverUid, server));

        Dirty(serverUid, server);
    }

    public bool TryGetServerByDomainMap(EntityUid mapUid, out EntityUid serverUid, out QuantumServerComponent server)
    {
        var query = EntityQueryEnumerator<QuantumServerComponent>();
        while (query.MoveNext(out var foundUid, out var foundServer))
        {
            if (foundServer.DomainMapUid != mapUid)
                continue;

            serverUid = foundUid;
            server = foundServer;
            return true;
        }

        serverUid = default;
        server = default!;
        return false;
    }

    private string GetObjectiveInstructions(QuantumServerComponent server)
    {
        var target = server.ObjectiveGoal.ToString();
        return server.ObjectiveType switch
        {
            BitrunningObjectiveType.None => Loc.GetString("bitrunning-training-instructions-none"),
            BitrunningObjectiveType.CollectEncryptedCaches => Loc.GetString("bitrunning-training-instructions-collect", ("target", target)),
            BitrunningObjectiveType.DeliveryCacheCrate => Loc.GetString("bitrunning-training-instructions-delivery", ("target", target)),
            BitrunningObjectiveType.EliminateEnemies => Loc.GetString("bitrunning-training-instructions-eliminate", ("target", target)),
            BitrunningObjectiveType.CatchFish => Loc.GetString("bitrunning-training-instructions-catch-fish", ("target", target)),
            BitrunningObjectiveType.FillStomach => Loc.GetString("bitrunning-training-instructions-fill-stomach", ("target", target)),
            BitrunningObjectiveType.OverhydrateStomach => Loc.GetString("bitrunning-training-instructions-overhydrate-stomach", ("target", target)),
            _ => Loc.GetString("bitrunning-training-instructions-none"),
        };
    }

    private void CompleteObjective(Entity<QuantumServerComponent> serverEnt)
    {
        if (serverEnt.Comp.CurrentDomain == PrivateEmeraldE3LeaseSystem.PublicEmeraldDomain ||
            serverEnt.Comp.CurrentDomain == PrivateEmeraldE3LeaseSystem.Domain ||
            serverEnt.Comp.DomainMapUid is { } e3map && _e3.IsE3Map(e3map) || serverEnt.Comp.ObjectiveCompleted)
            return;

        var publicTexas=EntityManager.System<PublicTexasProjectionResultSystem>();
        var typedTexas=publicTexas.IsProtectedRun(serverEnt.Comp);
        // Bound Texas: exact accepted fifth fish must create one native original cache before any points.
        if(typedTexas&&(!publicTexas.TryStageNativeCompletion(serverEnt.Owner,serverEnt.Comp)||!publicTexas.CanAwardNativeCompletion(serverEnt.Owner,serverEnt.Comp)))return;
        serverEnt.Comp.ObjectiveCompleted = true;
        var rewardMultiplier = CalculateBaseRewardMultiplier(serverEnt.Comp);

        // A cache spawned on the domain map is gone with it when the domain stops right away.
        var autoStop = ShouldAutoStopOnObjectiveComplete(serverEnt.Comp);
        if (autoStop && ShouldSpawnCompletionRewardCache(serverEnt.Comp))
            Log.Error($"Domain {serverEnt.Comp.CurrentDomain} both spawns a reward cache and stops on completion; the cache is skipped.");

        if (!typedTexas && !autoStop && ShouldSpawnCompletionRewardCache(serverEnt.Comp) && serverEnt.Comp.ObjectiveType != BitrunningObjectiveType.DeliveryCacheCrate)
        {
            if (serverEnt.Comp is { HasExplicitCacheMarker: true, CacheCoordinates: { } markerCoordinates })
                SpawnRewardCache(serverEnt, markerCoordinates);
            else
            {
                var spawnedNearAvatar = false;
                foreach (var avatar in serverEnt.Comp.ActiveConnections)
                {
                    if (!TryComp(avatar, out TransformComponent? xform))
                        continue;

                    SpawnRewardCache(serverEnt, xform.Coordinates);
                    spawnedNearAvatar = true;
                    break;
                }

                if (!spawnedNearAvatar && serverEnt.Comp.CacheCoordinates is { } fallbackCoordinates)
                    SpawnRewardCache(serverEnt, fallbackCoordinates);
            }
        }

        var baseServerReward = 0;
        var baseBitrunningReward = 0;
        var randomServerBonus = 0;
        var randomBitrunningBonus = 0;
        if (TryGetCurrentDomain(serverEnt.Comp, out var domain) && domain != null)
        {
            baseServerReward = domain.ServerRewardPoints;
            baseBitrunningReward = domain.BitrunningRewardPoints;
            randomServerBonus = domain.RandomServerBonusPoints;
            randomBitrunningBonus = domain.RandomBitrunningBonusPoints;
        }

        // Reward multipliers intentionally share the same base scaling rules.
        var serverReward = Math.Max(0, (int) MathF.Round(baseServerReward * rewardMultiplier));
        var bitrunningReward = Math.Max(0, (int) MathF.Round(baseBitrunningReward * rewardMultiplier));

        if (serverEnt.Comp.WasRandomizedRun)
        {
            // Bonuses are data and may be negative; the totals never go below zero.
            serverReward = Math.Max(0, serverReward + randomServerBonus);
            bitrunningReward = Math.Max(0, bitrunningReward + randomBitrunningBonus);
        }

        if(typedTexas&&!publicTexas.PrepareNativeScoring(serverEnt.Owner,serverEnt.Comp,serverReward,(uint)bitrunningReward))return;
        if (serverReward > 0)
            serverEnt.Comp.Points += serverReward;

        Dictionary<EntityUid,uint> creditedByBody;
        if(typedTexas)
        {
            if(!publicTexas.TryAwardNativeParticipants(serverEnt.Owner,serverEnt.Comp,(uint)bitrunningReward,out creditedByBody)||
               !publicTexas.ObserveNativeCompletion(serverEnt.Owner,serverEnt.Comp))return;
        }
        else creditedByBody=AwardParticipants(serverEnt.Comp,(uint)bitrunningReward);

        foreach (var avatar in serverEnt.Comp.ActiveConnections)
        {
            if (!Exists(avatar))
                continue;

            var credited = TryComp<AvatarConnectionComponent>(avatar, out var connection)
                && connection.OriginalBody is { } body
                && creditedByBody.TryGetValue(body, out var amount)
                ? amount
                : 0u;
            var objectiveCompletedText = credited > 0
                ? Loc.GetString("bitrunning-objective-completed-rewards",
                    ("server", serverReward), ("np", credited))
                : Loc.GetString("bitrunning-objective-completed-server-only", ("server", serverReward));

            _popup.PopupEntity(objectiveCompletedText, avatar, avatar, PopupType.LargeCaution);
        }

        _audio.PlayPvs(serverEnt.Comp.ObjectiveRewardSound, serverEnt.Owner);

        if (autoStop)
            StopDomain(serverEnt);

        Dirty(serverEnt);
    }

    private Dictionary<EntityUid, uint> AwardParticipants(QuantumServerComponent server, uint reward)
    {
        var creditedByBody = new Dictionary<EntityUid, uint>();
        if (reward == 0)
            return creditedByBody;

        var rewarded = new HashSet<EntityUid>();

        foreach (var avatarUid in server.ActiveConnections)
        {
            if (!TryComp<AvatarConnectionComponent>(avatarUid, out var connection))
                continue;

            if (connection.OriginalBody is not { } bodyUid)
                continue;

            if (!rewarded.Add(bodyUid))
                continue;

            if (_bitrunningPoints.GetPointComp(bodyUid) is not { } account)
                continue;

            var before = account.Comp?.Points ?? 0u;
            _bitrunningPoints.AddPoints(account, reward);
            if (TryComp<BitrunningPointsComponent>(account.Owner, out var points) && points.Points >= before)
                creditedByBody[bodyUid] = points.Points - before;
        }

        return creditedByBody;
    }

    private bool TryGetCurrentDomain(QuantumServerComponent server, out BitrunningVirtualDomainPrototype? domain)
    {
        domain = null;
        return server.CurrentDomain != null &&
               _domains.TryGetDomain(server.CurrentDomain, out domain);
    }

    private bool ShouldAutoStopOnObjectiveComplete(QuantumServerComponent server)
    {
        if (server.CurrentDomain == null || !_domains.TryGetDomain(server.CurrentDomain, out var domain))
            return false;

        return domain.AutoStopOnObjectiveComplete;
    }

    private void PlayAvatarLocalSound(EntityUid avatarUid, SoundSpecifier sound)
    {
        if (!TryComp<AvatarConnectionComponent>(avatarUid, out var connection) || connection.OriginalBody is not { } bodyUid)
            return;

        PlayLocalSound(bodyUid, sound);
    }

    private void PlayLocalSound(EntityUid listenerUid, SoundSpecifier sound)
    {
        if (!TryComp<ActorComponent>(listenerUid, out var actor))
            return;

        _audio.PlayEntity(sound, actor.PlayerSession, listenerUid);
    }

    private bool ShouldSpawnCompletionRewardCache(QuantumServerComponent server)
    {
        if (server.CurrentDomain == null || !_domains.TryGetDomain(server.CurrentDomain, out var domain))
            return true;

        return domain.SpawnRewardCacheOnObjectiveComplete;
    }

    private static bool HasActiveObjective(QuantumServerComponent server)
    {
        return server.ObjectiveType != BitrunningObjectiveType.None && server.ObjectiveGoal > 0;
    }

    private float CalculateBaseRewardMultiplier(QuantumServerComponent server)
    {
        var noHitCount = 0;
        foreach (var uid in server.ActiveConnections)
        {
            if (CompOrNull<AvatarConnectionComponent>(uid)?.NoHit == true)
                noHitCount++;
        }

        var total = 1f;
        total += server.QualityBonus;
        total += Math.Max(0, server.ActiveConnections.Count - 1) * 0.5f;
        total += noHitCount * 0.4f;
        return Math.Max(1f, total);
    }

    private void SpawnRewardCache(Entity<QuantumServerComponent> server, EntityCoordinates coordinates)
    {
        if (server.Comp.CurrentDomain == PrivateEmeraldE3LeaseSystem.PublicEmeraldDomain ||
            server.Comp.CurrentDomain == PrivateEmeraldE3LeaseSystem.Domain || server.Comp.DomainMapUid is { } e3map && _e3.IsE3Map(e3map))
            return;
        if(EntityManager.System<PublicTexasProjectionResultSystem>().IsProtectedRun(server.Comp))return;
        var cache = Spawn(server.Comp.CompletionRewardCachePrototype, coordinates);
        _byteforge.TryFillRewardCacheWithLoot(cache, server.Comp);
        _sparks.DoSparks(coordinates);
        _fishingReceipts.ObserveReceiptToken(server.Owner, server.Comp, cache, coordinates);
    }

    private void ApplyBitrunningExitEffects(EntityUid? originalBody, EntityUid? serverUid)
    {
        if (originalBody is not { } bodyUid || !Exists(bodyUid))
            return;

        if (serverUid is not { } currentServerUid || !TryComp<QuantumServerComponent>(currentServerUid, out var currentServer))
            return;

        _stun.TryAddParalyzeDuration(bodyUid, currentServer.ExitParalyzeTime);
        _statusEffects.TryUpdateStatusEffectDuration(bodyUid, ExitBlindnessStatusEffect, currentServer.ExitBlindnessTime);
    }

    private void OnAvatarDamaged(Entity<AvatarConnectionComponent> ent, ref DamageChangedEvent args)
    {
        if (args.DamageDelta == null || !args.DamageIncreased)
            return;

        ent.Comp.NoHit = false;
        ent.Comp.DisconnectBlockedUntil = _timing.CurTime + DisconnectActionBlockDuration;

        if (ent.Comp.DisconnectActionEntity is { } disconnectAction)
            _actions.SetCooldown(disconnectAction, _timing.CurTime, ent.Comp.DisconnectBlockedUntil);
    }

    private void OnAvatarStateChanged(Entity<AvatarConnectionComponent> ent, ref MobStateChangedEvent args)
    {
        if (args.NewMobState != MobState.Dead)
            return;

        DisconnectAvatar(ent, true);
    }

    private bool IsAvatarInCriticalState(EntityUid avatarUid)
    {
        return TryComp<MobStateComponent>(avatarUid, out var mobState)
               && mobState.CurrentState is MobState.SoftCrit or MobState.Critical;
    }

    private void TransferAvatarDamageToBitrunner(Entity<AvatarConnectionComponent> avatar, EntityUid bodyUid, bool fatal)
    {
        if (!TryComp<DamageableComponent>(avatar, out _))
            return;

        var damageEnt = new Entity<DamageableComponent?>(avatar.Owner, null);
        var totalDamage = _damageable.GetTotalDamage(damageEnt);
        var scaledDamage = totalDamage > 0
            ? _damageable.GetAllDamage(damageEnt) * 0.20f
            : new DamageSpecifier
            {
                DamageDict =
                {
                    ["Blunt"] = fatal
                        ? 20f
                        : 10f,
                    ["Cellular"] = fatal // No brain damage, lol 🥹
                        ? 2f
                        : 1f,
                },
            };

        _damageable.TryChangeDamage(bodyUid, scaledDamage, ignoreResistances: true, targetPart: TargetBodyPart.Head);
    }

    private void KillAvatar(EntityUid avatarUid)
    {
        if (_mobState.IsDead(avatarUid))
            return;

        _mobState.ChangeMobState(avatarUid, MobState.Dead);
        _deathgasp.Deathgasp(avatarUid);
    }

    private void OnAvatarDisconnectAction(Entity<AvatarConnectionComponent> ent, ref BitrunningDisconnectAvatarActionEvent args)
    {
        if (args.Handled)
            return;

        var user = args.Performer == EntityUid.Invalid ? ent.Owner : args.Performer;
        args.Handled = TryRequestDisconnectAvatar(ent.Owner, user, true);
    }

    private void OnAvatarDisconnectDoAfter(Entity<AvatarConnectionComponent> ent, ref BitrunningDisconnectAvatarDoAfterEvent args)
    {
        // Consume only the exact stored mapped-origin attempt, including a cancelled attempt.
        var receiptExit = _fishingReceipts.TakeMappedReceiptExit(ent.Owner, args);
        if (args.Cancelled)
            return;

        if (ent.Comp.DisconnectBlockedUntil > _timing.CurTime)
        {
            _fishingReceipts.DiscardConsumedReceiptExit(receiptExit);
            return;
        }

        args.Handled = true;
        if (!_privateBait.TryReturnBeforeVoluntaryExit(ent.Owner, ent.Comp.Server))
        {
            _fishingReceipts.DiscardConsumedReceiptExit(receiptExit);
            return;
        }

        if (receiptExit == null || !_fishingReceipts.BeginMappedReceiptReturn(receiptExit))
        {
            DisconnectAvatar(ent.Owner, false);
            return;
        }

        try
        {
            DisconnectAvatar(ent.Owner, false, receiptExit);
            _fishingReceipts.ObserveMappedReceiptReturn(receiptExit);
        }
        finally
        {
            _fishingReceipts.EndMappedReceiptReturn(receiptExit);
        }
    }

    public bool TryRequestDisconnectAvatar(EntityUid avatarUid, EntityUid userUid, bool showPopup)
        => TryRequestDisconnectAvatar(avatarUid, userUid, showPopup, null);

    // Called only by the actual exit-marker collision handler; generic action keeps
    // the same native DoAfter without the receipt-only origin.
    internal bool TryRequestMappedDisconnectAvatar(EntityUid avatarUid, EntityUid marker, StartCollideEvent collision)
        => TryRequestDisconnectAvatar(avatarUid, avatarUid, true,
            collision.OurEntity == marker && collision.OtherEntity == avatarUid && collision.OurFixtureId == "sensor" ? marker : null);

    private bool TryRequestDisconnectAvatar(EntityUid avatarUid, EntityUid userUid, bool showPopup, EntityUid? mappedMarker)
    {
        if (!TryComp<AvatarConnectionComponent>(avatarUid, out var connection))
            return false;

        var now = _timing.CurTime;
        if (connection.DisconnectBlockedUntil > now)
        {
            if (showPopup)
            {
                var remainingSeconds = Math.Max(1, (int) Math.Ceiling((connection.DisconnectBlockedUntil - now).TotalSeconds));
                _popup.PopupEntity(Loc.GetString("bitrunning-avatar-disconnect-blocked", ("seconds", remainingSeconds)), avatarUid, userUid);
            }

            return true;
        }

        var doAfter = new DoAfterArgs(EntityManager, userUid, DisconnectActionDoAfterDuration, new BitrunningDisconnectAvatarDoAfterEvent(), avatarUid, target: avatarUid)
        {
            BreakOnDamage = true,
            BreakOnMove = true,
            CancelDuplicate = true,
            NeedHand = false,
            MovementThreshold = 1.0f,
        };

        var started = _doAfter.TryStartDoAfter(doAfter, out var id);
        // The instant and rejected paths have no stored normal DoAfter object.
        if (started && mappedMarker is { } marker && id is { } action &&
            TryComp<DoAfterComponent>(userUid, out var component) &&
            _doAfter.TryGetDoAfter(component, action.Index, out var actual))
            _fishingReceipts.TrackMappedReceiptExit(avatarUid, marker, actual, doAfter.Event);
        return started;
    }

    private void OnGhostAttemptForAvatar(GhostAttemptHandleEvent ev)
    {
        if (ev.Handled)
            return;

        var currentEntity = ev.Mind.CurrentEntity;
        if (currentEntity == null || !HasComp<AvatarConnectionComponent>(currentEntity.Value))
            return;

        ev.Handled = true;
        ev.Result = true;
        DisconnectAvatar(currentEntity.Value, true);
    }

    private void OnAvatarTerminating(Entity<AvatarConnectionComponent> ent, ref EntityTerminatingEvent args)
    {
        _fishingReceipts.InvalidateReceiptAvatar(ent.Owner);
        // Protection if avatar un-polymorphing
        if (HasComp<PolymorphedEntityComponent>(ent))
            return;

        if (ent.Comp.Server is { } serverUid && TryComp<QuantumServerComponent>(serverUid, out var server))
        {
            server.ActiveConnections.Remove(ent.Owner);
            Dirty(serverUid, server);
        }

        if (ent.Comp.Netpod is { } podUid && TryComp<NetpodComponent>(podUid, out var pod))
        {
            if (pod.Avatar == ent.Owner)
                pod.Avatar = null;

            pod.Occupant = TryComp<NetpodContainerComponent>(podUid, out var containerComp)
                ? containerComp.BodyContainer.ContainedEntity
                : null;

            _netpod.UpdateVisuals((podUid, pod));
        }

        if (ent.Comp.OriginalBody is not { } bodyUid || TerminatingOrDeleted(bodyUid))
            return;

        if (CanRedirectToBitrunnerBody(ent.Comp, bodyUid))
            TransferAvatarDamageToBitrunner(ent, bodyUid, true);

        if (!TryResolveRunnerMind(ent, out var mindId))
            return;

        _mind.TransferTo(mindId, bodyUid);
    }

    private void OnAvatarSuicide(Entity<AvatarConnectionComponent> ent, ref SuicideEvent args)
    {
        if (args.Handled)
            return;

        DisconnectAvatar(ent, true);
        args.Handled = true;
    }

    private void OnAvatarPolymorphed(Entity<AvatarConnectionComponent> ent, ref PolymorphedEvent args)
    {
        if (args.OldEntity != ent.Owner)
            return;

        _fishingReceipts.InvalidateReceiptAvatar(ent.Owner);
        var newAvatarUid = args.NewEntity;
        if (newAvatarUid == EntityUid.Invalid || Deleted(newAvatarUid))
            return;

        var newConnection = EnsureComp<AvatarConnectionComponent>(newAvatarUid);
        newConnection.OriginalBody = ent.Comp.OriginalBody;
        newConnection.Server = ent.Comp.Server;
        newConnection.Netpod = ent.Comp.Netpod;
        newConnection.RunnerMind = ent.Comp.RunnerMind;
        newConnection.NoHit = ent.Comp.NoHit;
        newConnection.DisconnectActionPrototype = ent.Comp.DisconnectActionPrototype;
        newConnection.DeleteOnDisconnect = ent.Comp.DeleteOnDisconnect;
        newConnection.DisconnectBlockedUntil = ent.Comp.DisconnectBlockedUntil;

        _actions.RemoveAction(ent.Comp.DisconnectActionEntity);
        ent.Comp.DisconnectActionEntity = null;
        _actions.AddAction(newAvatarUid, ref newConnection.DisconnectActionEntity, newConnection.DisconnectActionPrototype, newAvatarUid);
        StripNonAvatarPolymorphComponents(newAvatarUid);
        if (newConnection.Server is { } serverUid && TryComp<QuantumServerComponent>(serverUid, out var server))
        {
            server.ActiveConnections.Remove(ent.Owner);
            server.ActiveConnections.Add(newAvatarUid);
            Dirty(serverUid, server);
        }

        if (newConnection.Netpod is { } podUid && TryComp<NetpodComponent>(podUid, out var pod))
        {
            if (pod.Avatar == ent.Owner)
                pod.Avatar = newAvatarUid;

            _netpod.UpdateVisuals((podUid, pod));
        }

        RemCompDeferred<AvatarConnectionComponent>(ent);
        _bitrunningDisk.RefreshAvatarEffects(newAvatarUid);
    }

    private static void OnAvatarGetAntagSelectionBlocker(Entity<AvatarConnectionComponent> ent, ref GetAntagSelectionBlockerEvent args)
    {
        args.Blocked = true;
    }

    private static void OnAvatarSpoke(Entity<AvatarConnectionComponent> ent, ref EntitySpokeEvent args)
    {
        if (args.Channel != null)
            args.Channel = null;
    }

    private EntityUid SpawnAvatarForRunner(QuantumServerComponent server, HumanoidCharacterProfile? profile, EntityCoordinates coordinates)
    {
        var avatar = profile == null
            ? Spawn(server.AvatarPrototype, coordinates)
            : SpawnProfileAvatar(profile, coordinates);

        EnsureComp<AntagImmuneComponent>(avatar);
        return avatar;
    }

    private EntityUid SpawnProfileAvatar(HumanoidCharacterProfile profile, EntityCoordinates coordinates)
    {
        var species = ProtoMan.Index<SpeciesPrototype>(profile.Species);
        var entity = Spawn(species.Prototype, coordinates);
        _visualBody.ApplyProfileTo(entity, profile);
        _humanoidProfile.ApplyProfileTo(entity, profile);
        _metaData.SetEntityName(entity, profile.Name);
        return entity;
    }

    private bool TryGetHumanoidProfile(EntityUid user, out HumanoidCharacterProfile profile)
    {
        profile = default!;

        if (!TryComp<ActorComponent>(user, out var actor))
            return false;

        if (_preferences.GetPreferences(actor.PlayerSession.UserId).SelectedCharacter is not HumanoidCharacterProfile selected)
            return false;

        profile = selected;
        return true;
    }

    /// <summary>
    /// Species of the avatar <paramref name="user"/> would get from this server: their selected profile's when a
    /// profile disk loads it, otherwise null for the server's generic avatar.
    /// </summary>
    public ProtoId<SpeciesPrototype>? ResolveAvatarSpecies(QuantumServerComponent? server, EntityUid user)
    {
        if (server != null && !ShouldLoadProfileAvatar(server, user))
            return null;

        if (server == null && !HasCompInContainerTree<BitrunningProfileDiskComponent>(user))
            return null;

        return TryGetHumanoidProfile(user, out var profile) ? profile.Species : (ProtoId<SpeciesPrototype>?) null;
    }

    private bool ShouldLoadProfileAvatar(QuantumServerComponent server, EntityUid user)
    {
        return server.AllowProfileLoad && HasCompInContainerTree<BitrunningProfileDiskComponent>(user);
    }

    private bool HasCompInContainerTree<T>(EntityUid root) where T : Component
    {
        var queue = new Queue<EntityUid>();
        var visited = new HashSet<EntityUid>();
        queue.Enqueue(root);

        while (queue.TryDequeue(out var current))
        {
            if (!visited.Add(current))
                continue;

            if (HasComp<T>(current))
                return true;

            if (!TryComp<ContainerManagerComponent>(current, out var manager))
                continue;

            foreach (var container in manager.Containers.Values)
            {
                foreach (var contained in container.ContainedEntities)
                {
                    queue.Enqueue(contained);
                }
            }
        }

        return false;
    }

    private void StripNonAvatarPolymorphComponents(EntityUid avatar)
    {
        RemComp<GhostRoleComponent>(avatar);
        RemComp<GhostTakeoverAvailableComponent>(avatar);
        RemComp<HTNComponent>(avatar);
        RemComp<FaunaComponent>(avatar);
    }

    private bool TryResolveRunnerMind(Entity<AvatarConnectionComponent> avatar, out EntityUid mindId)
    {
        // After a disconnect the runner may be in their body or in another avatar; a kept avatar dying or
        // getting deleted later must not pull them out of there.
        if (avatar.Comp.RunnerMind is { } storedMind && TryComp<MindComponent>(storedMind, out var storedMindComp) &&
            storedMindComp.OwnedEntity == avatar.Owner)
        {
            mindId = storedMind;
            return true;
        }

        if (TryComp<MindContainerComponent>(avatar, out var container) && container.Mind is { } avatarMind)
        {
            mindId = avatarMind;
            return true;
        }

        mindId = default;
        return false;
    }

    private bool CanRedirectToBitrunnerBody(AvatarConnectionComponent connection, EntityUid? originalBody)
    {
        if (originalBody is not { } bodyUid || connection.Netpod is not { } podUid)
            return false;

        if (!TryComp<NetpodContainerComponent>(podUid, out var containerComp))
            return false;

        return containerComp.BodyContainer.ContainedEntity == bodyUid;
    }

    public string? GetRandomDomainId(EntityUid serverUid)
    {
        var allowed = GetRandomDomainCandidates(serverUid);
        return allowed.Count == 0
            ? null
            : _random.Pick(allowed);
    }

    /// <summary>
    /// Builds the ordinary random-domain pool. Fishing destinations are deliberately selected
    /// through the explicit Fishing view, never through an ordinary random draw.
    /// </summary>
    internal List<string> GetRandomDomainCandidates(EntityUid serverUid)
    {
        if (!TryComp<QuantumServerComponent>(serverUid, out var server))
            return [];

        var emagged = HasComp<EmaggedComponent>(serverUid);
        return _domains.GetAllDomains()
            .Where(d => !d.IsFishing)
            .Where(d => d.Cost <= server.Points)
            .Where(d => CanAccessDomain(server, d))
            .Where(d => emagged || d.Difficulty != BitrunningDifficulty.Extreme)
            .Select(d => d.ID)
            .ToList();
    }

    private static bool CanAccessDomain(QuantumServerComponent server, BitrunningVirtualDomainPrototype domain)
    {
        if (!domain.HiddenUntilScanned)
            return true;

        return server.ScannerTier >= domain.RequiredScannerTier;
    }

    private BitrunningObjectiveType PickObjectiveType(BitrunningVirtualDomainPrototype domain)
    {
        if (domain.ObjectiveTypePool.Length == 0)
            return domain.ObjectiveType;

        return _random.Pick(domain.ObjectiveTypePool);
    }

    private int ResolveObjectiveGoal(Entity<QuantumServerComponent> serverEnt, BitrunningVirtualDomainPrototype domain, BitrunningObjectiveType objectiveType)
    {
        var explicitTarget = domain.ObjectiveTargetByType.TryGetValue(objectiveType, out var byTypeTarget)
            ? Math.Max(byTypeTarget, 0)
            : Math.Max(domain.ObjectiveTarget, 0);

        // Stomach objectives are met or not: progress stops after the first point, so a bigger target never completes.
        if (objectiveType is BitrunningObjectiveType.FillStomach or BitrunningObjectiveType.OverhydrateStomach && explicitTarget > 1)
        {
            Log.Error($"Domain {domain.ID} sets target {explicitTarget} for {objectiveType}, which only supports 1.");
            explicitTarget = 1;
        }
        if (explicitTarget > 0 || objectiveType != BitrunningObjectiveType.EliminateEnemies)
            return explicitTarget;

        if (serverEnt.Comp.DomainMapUid is not { } mapUid)
            return 0;

        var target = 0;
        var enemies = EntityQueryEnumerator<BitrunningDomainEnemyObjectiveComponent, TransformComponent>();
        while (enemies.MoveNext(out _, out _, out var xform))
        {
            if (xform.MapUid != mapUid)
                continue;

            target++;
        }

        return target;
    }

    private void CleanupObjectiveArtifacts(Entity<QuantumServerComponent> serverEnt)
    {
        if (serverEnt.Comp.DomainMapUid is not { } mapUid)
            return;

        var keepEncryptedCaches = serverEnt.Comp.ObjectiveType == BitrunningObjectiveType.CollectEncryptedCaches;
        var keepDeliveryCaches = serverEnt.Comp.ObjectiveType == BitrunningObjectiveType.DeliveryCacheCrate;

        var objectivePoints = EntityQueryEnumerator<BitrunningObjectivePointComponent, TransformComponent>();
        while (objectivePoints.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.MapUid != mapUid || keepEncryptedCaches)
                continue;

            QueueDel(uid);
        }

        var deliveryObjectives = EntityQueryEnumerator<BitrunningObjectiveCargoComponent, TransformComponent>();
        while (deliveryObjectives.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.MapUid != mapUid || keepDeliveryCaches)
                continue;

            QueueDel(uid);
        }
    }

    private void ReleaseAvatarHands(EntityUid avatarUid, PrivateEmeraldClosedLeaseRetirement? retirement,
        PrivateEmeraldE3LeaseRetirement? e3retirement)
    {
        foreach (var hand in _hands.EnumerateHands(avatarUid).ToArray())
        {
            if (!_hands.TryGetHeldItem(avatarUid, hand, out var held))
                continue;

            if (TryComp<VirtualItemComponent>(held, out _))
            {
                QueueDel(held.Value);
                continue;
            }

            var ticket = _closedEmeraldLease.BeginRetiringHand(retirement, avatarUid, hand, held.Value);
            var e3ticket = _e3.BeginRetiringHand(e3retirement, avatarUid, hand, held.Value);
            var dropped = false;
            try
            {
                dropped = _hands.TryDrop(avatarUid, hand);
            }
            finally
            {
                _closedEmeraldLease.EndRetiringHand(ticket, dropped);
                _e3.EndRetiringHand(e3ticket, dropped);
            }
        }
    }
}
