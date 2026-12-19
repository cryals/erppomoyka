using System.Linq;
using Content.Arcane.Common.Ghost;
using Content.Arcane.Shared.Ghost;
using Content.Lavaland.Common.Mobs;
using Content.Server.Clothing.Systems;
using Content.Server.Ghost;
using Content.Shared.Body;
using Content.Shared.Ghost.Components;
using Content.Shared.GameTicking;
using Content.Shared.Humanoid;
using Content.Shared.Inventory;
using Content.Shared.Mind;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Roles.Jobs;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Silicons.StationAi;
using Content.Shared.SSDIndicator;
using Prometheus;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Arcane.Server.Ghost;

/// <summary>
/// Answers a ghost's warp request with who each player is and which entities are public antagonists (Orion #107, #121).
/// </summary>
public sealed partial class GhostWarpDetailsSystem : EntitySystem
{
    private const int MaxTargets = 384;
    private const int MaxOrgans = 24;
    private const int MaxMarkingsPerOrgan = 24;
    private const int MaxMarkingColors = 8;
    private static readonly TimeSpan SnapshotLifetime = TimeSpan.FromSeconds(1);
    private static readonly Histogram SnapshotDuration = Metrics.CreateHistogram(
        "arcane_ghost_warp_snapshot_seconds", "Time spent building a ghost warp snapshot.");
    private static readonly Counter SnapshotRows = Metrics.CreateCounter(
        "arcane_ghost_warp_query_rows_total", "Entity query rows visited while building ghost warp snapshots, including repeat visits.");
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private BodySystem _body = default!;
    [Dependency] private ChameleonClothingSystem _chameleon = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedJobSystem _jobs = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private EntityQuery<MindComponent> _mindQuery = default!;

    // Prototype data only changes on reload: the antagonist list with its component types resolved, and which
    // antagonists each entity prototype matches through itself or its parents. Mind and role state is read live.
    private List<(GlobalAntagonistPrototype Antag, List<Type> Components)>? _antagonists;
    private readonly Dictionary<string, HashSet<GlobalAntagonistPrototype>> _antagonistsByPrototype = new();
    private readonly Dictionary<string, GhostWarpTargetKind> _kindsByPrototype = new();
    private GhostWarpDetailsEvent? _snapshot;
    private TimeSpan _refreshSnapshotAt;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<PrototypesReloadedEventArgs>(OnPrototypesReloaded);
        SubscribeLocalEvent<GhostWarpSnapshotRequestedEvent>(OnWarpsRequest);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => _snapshot = null);
        SubscribeLocalEvent<MindContainerComponent, MindRemovedMessage>(OnMindRemoved);
    }

    private void OnMindRemoved(EntityUid uid, MindContainerComponent comp, MindRemovedMessage args)
    {
        if (TerminatingOrDeleted(uid))
            return;

        EnsureComp<LastMindComponent>(uid).Mind = args.Mind.Owner;
    }

    private void OnPrototypesReloaded(PrototypesReloadedEventArgs args)
    {
        if (!args.WasModified<EntityPrototype>() && !args.WasModified<GlobalAntagonistPrototype>())
            return;

        _antagonists = null;
        _antagonistsByPrototype.Clear();
        _kindsByPrototype.Clear();
        _snapshot = null;
    }

    private List<(GlobalAntagonistPrototype Antag, List<Type> Components)> GetAntagonists()
    {
        if (_antagonists != null)
            return _antagonists;

        _antagonists = new();
        foreach (var antag in _proto.EnumeratePrototypes<GlobalAntagonistPrototype>())
        {
            var components = new List<Type>();
            foreach (var name in antag.Components)
            {
                if (EntityManager.ComponentFactory.TryGetRegistration(name, out var reg))
                    components.Add(reg.Type);
            }

            _antagonists.Add((antag, components));
        }

        return _antagonists;
    }

    private HashSet<GlobalAntagonistPrototype> GetPrototypeAntagonists(EntityPrototype proto)
    {
        if (_antagonistsByPrototype.TryGetValue(proto.ID, out var matches))
            return matches;

        matches = new HashSet<GlobalAntagonistPrototype>();
        foreach (var (antag, _) in GetAntagonists())
        {
            if (antag.Entities.Count == 0)
                continue;

            if (antag.Entities.Contains(proto.ID) ||
                _proto.EnumerateAllParents<EntityPrototype>(proto.ID).Any(parent => antag.Entities.Contains(parent.id)))
                matches.Add(antag);
        }

        _antagonistsByPrototype[proto.ID] = matches;
        return matches;
    }

    private void OnWarpsRequest(GhostWarpSnapshotRequestedEvent args)
    {
        // Reopening, or multiple observers opening at once, doesn't rescan the map for every request.
        var now = _timing.RealTime;
        if (_snapshot == null || now >= _refreshSnapshotAt)
        {
            _snapshot = BuildSnapshot();
            _refreshSnapshotAt = now + SnapshotLifetime;
        }
        RaiseNetworkEvent(_snapshot, args.Session.Channel);
    }

    private GhostWarpDetailsEvent BuildSnapshot()
    {
        using var timer = SnapshotDuration.NewTimer();
        var rows = 0;
        var players = new List<GhostWarpPlayerDetail>();
        var antagonists = new List<GhostWarpAntagonist>();
        var globalAntagonists = GetAntagonists();

        var visited = new HashSet<EntityUid>();
        var minds = EntityQueryEnumerator<MindContainerComponent>();
        while (players.Count + antagonists.Count < MaxTargets && minds.MoveNext(out var uid, out var container))
        {
            rows++;
            // Prioritize current and former players before ordinary fauna.
            if (container.Mind != null || HasComp<LastMindComponent>(uid) || HasComp<ActorComponent>(uid))
                AddTarget(uid);
        }

        var mobs = EntityQueryEnumerator<MobStateComponent>();
        while (players.Count + antagonists.Count < MaxTargets && mobs.MoveNext(out var uid, out _))
        {
            rows++;
            AddTarget(uid);
        }

        minds = EntityQueryEnumerator<MindContainerComponent>();
        while (players.Count + antagonists.Count < MaxTargets && minds.MoveNext(out var uid, out _))
        {
            rows++;
            AddTarget(uid);
        }

        SnapshotRows.Inc(rows);
        return new GhostWarpDetailsEvent(players, antagonists);

        void AddTarget(EntityUid uid)
        {
            if (!visited.Add(uid) || TerminatingOrDeleted(uid))
                return;

            var meta = MetaData(uid);
            var mind = CompOrNull<MindContainerComponent>(uid)?.Mind ?? CompOrNull<LastMindComponent>(uid)?.Mind;
            var kind = GetKind(uid, meta);
            if (FindAntagonist(uid, meta, mind, globalAntagonists) is { } antag)
            {
                antagonists.Add(new GhostWarpAntagonist(GetNetEntity(uid), meta.EntityName, Loc.GetString(antag.Name),
                    Loc.GetString(antag.Description), antag.Weight, kind, GetPortrait(uid, meta), _mobState.IsDead(uid)));
                return;
            }

            var hasPlayer = HasComp<ActorComponent>(uid);
            if (mind == null && !hasPlayer && kind is not (GhostWarpTargetKind.Fauna or GhostWarpTargetKind.Synthetic or GhostWarpTargetKind.Ghost))
                return;

            var jobName = Loc.GetString("generic-unknown-title");
            string? department = null;
            string? jobId = null;
            string? jobIcon = null;
            if (_jobs.MindTryGetJob(mind, out var job))
            {
                jobName = Loc.GetString(job.Name);
                jobId = job.ID;
                jobIcon = job.Icon.Id;
                if (_jobs.TryGetPrimaryDepartment(job.ID, out var dept) || _jobs.TryGetDepartment(job.ID, out dept))
                    department = dept.ID;
            }

            var state = GhostWarpPlayerState.Alive;
            if (kind == GhostWarpTargetKind.Ghost)
                state = GhostWarpPlayerState.Ghost;
            else if (_mobState.IsDead(uid))
                state = GhostWarpPlayerState.Dead;
            else if ((mind != null || hasPlayer) &&
                     (!hasPlayer || TryComp<SSDIndicatorComponent>(uid, out var ssd) && ssd.IsSSD))
                state = GhostWarpPlayerState.Left;

            players.Add(new GhostWarpPlayerDetail(GetNetEntity(uid), meta.EntityName, jobName, jobId, department, state, kind, jobIcon, GetPortrait(uid, meta)));
        }

    }

    private GhostWarpTargetKind GetKind(EntityUid uid, MetaDataComponent meta)
    {
        if (HasComp<GhostComponent>(uid))
            return GhostWarpTargetKind.Ghost;

        if (HasComp<BorgChassisComponent>(uid) || HasComp<BorgBrainComponent>(uid) ||
            HasComp<StationAiCoreComponent>(uid) || HasComp<StationAiHeldComponent>(uid))
            return GhostWarpTargetKind.Synthetic;

        var humanoid = CompOrNull<HumanoidProfileComponent>(uid);
        if (humanoid?.Species.Id == "IPC")
            return GhostWarpTargetKind.Synthetic;

        if (HasComp<FaunaComponent>(uid))
            return GhostWarpTargetKind.Fauna;

        // Monkeys and kobolds can have a humanoid appearance without being crew.
        if (meta.EntityPrototype is { } proto)
        {
            var kind = GetPrototypeKind(proto);
            if (kind != GhostWarpTargetKind.Other)
                return kind;
        }

        return humanoid != null ? GhostWarpTargetKind.Crew : GhostWarpTargetKind.Other;
    }

    private GhostWarpTargetKind GetPrototypeKind(EntityPrototype proto)
    {
        if (_kindsByPrototype.TryGetValue(proto.ID, out var cached))
            return cached;

        var kind = GhostWarpTargetKind.Other;
        foreach (var (id, _) in _proto.EnumerateAllParents<EntityPrototype>(proto.ID, includeSelf: true))
        {
            if (id == "MobSiliconBase")
            {
                kind = GhostWarpTargetKind.Synthetic;
                break;
            }

            if (id is "SimpleMobBase" or "MobSpiderBase" or "BaseAnimalGhostRole" or "MobBaseKobold" or "MobMonkey")
                kind = GhostWarpTargetKind.Fauna;
        }

        return _kindsByPrototype[proto.ID] = kind;
    }

    private GhostWarpPortrait GetPortrait(EntityUid uid, MetaDataComponent meta)
    {
        if (!TryComp<HumanoidProfileComponent>(uid, out var profile) ||
            !TryComp<VisualBodyComponent>(uid, out var visualBody))
            return new GhostWarpPortrait(meta.EntityPrototype?.ID, null);

        var organs = new List<GhostWarpOrganPortrait>();
        var hasCompleteOrganList = true;
        foreach (var organ in _body.GetOrgans<VisualOrganComponent>(uid))
        {
            if (_body.GetCategory(organ.Owner) is not { } category)
                continue;

            if (organs.Count >= MaxOrgans)
            {
                hasCompleteOrganList = false;
                break;
            }

            var markings = new List<GhostWarpMarkingPortrait>();
            if (TryComp<VisualOrganMarkingsComponent>(organ.Owner, out var visualMarkings))
            {
                foreach (var (layer, values) in visualMarkings.Markings)
                {
                    foreach (var marking in values)
                    {
                        if (markings.Count >= MaxMarkingsPerOrgan)
                            break;
                        markings.Add(new GhostWarpMarkingPortrait((byte) layer, marking.MarkingId.Id,
                            marking.MarkingColors.Take(MaxMarkingColors).ToList(), marking.IsChildMarking));
                    }
                }
            }

            var organProfile = organ.Comp.Profile;
            var data = organ.Comp.Data;
            SpriteSpecifier? sprite = data.RsiPath is { Length: > 0 } rsi && data.State is { Length: > 0 } state
                ? new SpriteSpecifier.Rsi(new ResPath(rsi), state)
                : data.TexturePath is { Length: > 0 } texture
                    ? new SpriteSpecifier.Texture(new ResPath(texture))
                    : null;
            organs.Add(new GhostWarpOrganPortrait(category.Id, (byte) organProfile.Sex, organProfile.SkinColor,
                organProfile.EyeColor, markings, sprite, data.Color));
        }

        const SlotFlags visibleClothing = SlotFlags.HEAD | SlotFlags.EYES | SlotFlags.EARS | SlotFlags.EARSRIGHT |
            SlotFlags.MASK | SlotFlags.OUTERCLOTHING | SlotFlags.INNERCLOTHING | SlotFlags.NECK | SlotFlags.BACK |
            SlotFlags.BELT | SlotFlags.GLOVES | SlotFlags.LEGS | SlotFlags.FEET | SlotFlags.WRISTS;
        var clothing = new Dictionary<string, string>();
        var slots = _inventory.GetSlotEnumerator(uid, visibleClothing);
        while (slots.MoveNext(out var container, out var slot))
        {
            if (container.ContainedEntity is not { } item)
                continue;

            var displayedPrototype = _chameleon.GetDisplayedPrototypeId(item) ?? MetaData(item).EntityPrototype?.ID;
            if (displayedPrototype != null)
                clothing[slot.Name] = displayedPrototype;
        }

        return new GhostWarpPortrait(meta.EntityPrototype?.ID,
            new GhostWarpHumanoidPortrait(profile.Species.Id, (byte) profile.Sex, visualBody.EarsAboveHair, hasCompleteOrganList, organs, clothing));
    }

    private GlobalAntagonistPrototype? FindAntagonist(EntityUid uid,
        MetaDataComponent meta,
        EntityUid? mind,
        List<(GlobalAntagonistPrototype Antag, List<Type> Components)> antagonists)
    {
        var byPrototype = meta.EntityPrototype is { } proto ? GetPrototypeAntagonists(proto) : null;
        foreach (var (antag, components) in antagonists)
        {
            if (byPrototype != null && byPrototype.Contains(antag))
                return antag;

            foreach (var type in components)
            {
                if (HasComp(uid, type))
                    return antag;
            }

            if (antag.MindRoles.Count > 0 && _mindQuery.TryComp(mind, out var mindComp))
            {
                foreach (var role in mindComp.MindRoleContainer.ContainedEntities)
                {
                    if (MetaData(role).EntityPrototype is { } roleProto && antag.MindRoles.Contains(roleProto.ID))
                        return antag;
                }
            }
        }

        return null;
    }
}
