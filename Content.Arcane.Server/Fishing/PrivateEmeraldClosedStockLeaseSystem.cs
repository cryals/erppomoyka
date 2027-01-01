// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using System.Linq;
using System.Numerics;
using System.Security.Cryptography;
using Content.Arcane.Common.Bitrunning.Components;
using Content.Arcane.Server.Bitrunning.Components;
using Content.Arcane.Shared.Bitrunning;
using Content.Arcane.Shared.Bitrunning.Components;
using Content.Arcane.Shared.Bitrunning.Prototypes;
using Content.Arcane.Shared.Fishing;
using Content.Goobstation.Shared.Fishing.Components;
using Content.Goobstation.Shared.Fishing.Events;
using Content.Shared.ActionBlocker;
using Content.Shared.Actions.Components;
using Content.Shared.EntityTable;
using Content.Shared.Hands;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Item;
using Content.Shared.Mind;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Placeable;
using Content.Shared.Sound.Components;
using Content.Shared.Stacks;
using Content.Shared.Storage.Components;
using Content.Shared.Verbs;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Components;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.ContentPack;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Spawners;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Arcane.Server.Fishing;

// E1 is an isolated no-objective private fixture. No prototype is registered in Resources,
// no fishing permission or new stock is supplied. Unsaved markers only bind native originals.
[RegisterComponent, UnsavedComponent]
public sealed partial class PrivateEmeraldClosedLeaseMapComponent : Component
{
    internal PrivateEmeraldClosedLeaseScope? Scope;
}

[RegisterComponent, UnsavedComponent]
public sealed partial class PrivateEmeraldClosedLeaseHolderComponent : Component
{
    internal PrivateEmeraldClosedLeaseScope? Scope;
    internal Dictionary<string, BaseContainer> Slots = new(StringComparer.Ordinal);
    internal bool OffersStock;
    internal Vector2 Position;
}

[RegisterComponent, UnsavedComponent]
public sealed partial class PrivateEmeraldClosedLeaseStockComponent : Component
{
    internal PrivateEmeraldClosedLeaseScope? Scope;
    internal PrivateEmeraldClosedLeaseItem? Entry;
}

internal enum PrivateEmeraldClosedLeaseState : byte { Available, Held, Retired, ReleasedLocked }
internal enum PrivateEmeraldClosedLeaseKind : byte { Rod, Portion, Part }
internal sealed class PrivateEmeraldClosedLeaseItem(EntityUid uid, PrivateEmeraldClosedLeaseKind kind, BaseContainer home)
{
    internal readonly EntityUid Uid = uid;
    internal readonly PrivateEmeraldClosedLeaseKind Kind = kind;
    internal readonly BaseContainer Home = home;
    internal PrivateEmeraldClosedLeaseStockComponent? Marker;
    internal PrivateEmeraldClosedLeaseState State = PrivateEmeraldClosedLeaseState.Available;
    internal PrivateEmeraldClosedLeaseAdmission? Owner;
    internal ulong Revision = 1;
    internal readonly Dictionary<EntityUid, PrivateEmeraldClosedLeasePickupEffect> PickupEffects = new();
}

internal sealed record PrivateEmeraldClosedLeaseAdmission(Guid Key, EntityUid Actor, ActorComponent ActorComponent,
    ICommonSession Session, EntityUid Mind, MindComponent MindComponent, EntityUid Body, EntityUid Pod,
    NetpodComponent PodComponent, BaseContainer BodySlot, AvatarConnectionComponent Connection);

internal sealed class PrivateEmeraldClosedLeaseTransfer(PrivateEmeraldClosedLeaseItem item,
    PrivateEmeraldClosedLeaseAdmission owner, BaseContainer source, BaseContainer destination, string hand, bool take)
{
    internal readonly PrivateEmeraldClosedLeaseItem Item = item;
    internal readonly PrivateEmeraldClosedLeaseAdmission Owner = owner;
    internal readonly BaseContainer Source = source;
    internal readonly BaseContainer Destination = destination;
    internal readonly string Hand = hand;
    internal readonly bool Take = take;
    internal readonly ulong Revision = item.Revision;
    internal bool Removed;
    internal bool Inserted;
}

// An exact native one-shot effect observed during an already authorized original portion take.
// This is provenance for a single child, not a component/prototype allowlist or a transfer permit.
internal sealed record PrivateEmeraldClosedLeasePickupEffect(Guid Generation, PrivateEmeraldClosedLeaseTransfer Transfer,
    EntityUid Uid, AudioComponent Audio, TimedDespawnComponent Despawn, MetaDataComponent Meta, TransformComponent Transform,
    EmitSoundOnPickupComponent Emitter, string File, AudioParams Params, TimeSpan Started, float FullLifetime);

// Exact retiring admission lives only across the native DisconnectAvatar hand loop.
// One synchronous hand ticket at a time; it cannot grant an insertion or a new owner.
internal sealed class PrivateEmeraldClosedLeaseRetirement(PrivateEmeraldClosedLeaseScope scope,
    PrivateEmeraldClosedLeaseAdmission owner, BitrunningServerState state)
{
    internal readonly PrivateEmeraldClosedLeaseScope Scope = scope;
    internal readonly PrivateEmeraldClosedLeaseAdmission Owner = owner;
    internal readonly BitrunningServerState State = state;
    internal readonly Guid Generation = scope.Generation;
    internal readonly TimeSpan Started = scope.Run.DomainStartTime;
    internal readonly Dictionary<EntityUid, PrivateEmeraldClosedLeaseRetiringItem> Items = new();
    internal PrivateEmeraldClosedLeaseRetiringHand? Hand;
}

internal sealed record PrivateEmeraldClosedLeaseRetiringItem(PrivateEmeraldClosedLeaseItem Item,
    BaseContainer Source, string Hand, ulong HeldRevision);

internal sealed class PrivateEmeraldClosedLeaseRetiringHand(PrivateEmeraldClosedLeaseRetirement retirement,
    PrivateEmeraldClosedLeaseRetiringItem item)
{
    internal readonly PrivateEmeraldClosedLeaseRetirement Retirement = retirement;
    internal readonly PrivateEmeraldClosedLeaseRetiringItem Item = item;
    internal bool Removed;
    internal bool GroundVerified;
}

internal sealed class PrivateEmeraldClosedLeaseScope(EntityUid server, QuantumServerComponent run, EntityUid map,
    MapId mapId, EntityUid grid, BitrunningVirtualDomainPrototype definition)
{
    internal readonly EntityUid Server = server;
    internal readonly QuantumServerComponent Run = run;
    internal readonly EntityUid Map = map;
    internal readonly MapId MapId = mapId;
    internal readonly EntityUid Grid = grid;
    internal readonly BitrunningVirtualDomainPrototype Definition = definition;
    internal readonly Guid Generation = Guid.NewGuid();
    internal readonly Dictionary<EntityUid, PrivateEmeraldClosedLeaseItem> Stock = new();
    internal readonly Dictionary<EntityUid, PrivateEmeraldClosedLeaseHolderComponent> Holders = new();
    internal readonly Dictionary<EntityUid, (EntityUid Uid, ActionComponent Action, BaseContainer Slot)> RodActions = new();
    internal readonly Dictionary<EntityUid, PrivateEmeraldClosedLeaseAdmission> Admissions = new();
    internal PrivateEmeraldClosedLeaseMapComponent? Marker;
    internal PrivateEmeraldClosedLeaseTransfer? Transfer;
    internal PrivateEmeraldClosedLeaseRetirement? Retirement;
    internal bool Bound;
}

internal readonly record struct PrivateEmeraldClosedLeaseAdmissionSnapshot(Guid Generation, Guid Admission, EntityUid Server,
    EntityUid Map, EntityUid Grid, EntityUid Actor, EntityUid Mind, EntityUid Body, EntityUid Pod);
internal readonly record struct PrivateEmeraldClosedLeaseItemSnapshot(Guid Generation, EntityUid Item, EntityUid Holder,
    string Slot, ulong Revision, PrivateEmeraldClosedLeaseState State, EntityUid? Owner, Guid? Admission);
internal readonly record struct PrivateEmeraldClosedLeasePickupEffectSnapshot(Guid Generation, Guid Admission, ulong TransferRevision,
    EntityUid Item, EntityUid Actor, EntityUid Holder, string Slot, string Hand, EntityUid Uid,
    string File, AudioParams Params, TimeSpan Started, float FullLifetime, float Remaining);
internal readonly record struct PrivateEmeraldClosedLeaseRetiringSnapshot(Guid Generation, Guid Admission,
    EntityUid Actor, EntityUid Body, EntityUid Mind, EntityUid Pod, EntityUid Item, string Hand,
    ulong HeldRevision, ulong RetiredRevision, BitrunningServerState State);

/// <summary>Exact pair-local Emerald closed fixture E1 only. Native fresh admission and ordinary holder verbs
/// may transfer a native original to an owner's actual empty hand and back to the same original holder.
/// No claim while disconnected, no generic drop/part/bait-slot transfer, no cast or payout authority.</summary>
public sealed partial class PrivateEmeraldClosedStockLeaseSystem : EntitySystem
{
    internal const string Domain = "TestEmeraldClosedStockOwnerLease";
    internal const string MapPath = "/Maps/_Arcane/Bitrun/fishing/emerald-lake-closed-stock-layout-fixture.yml";
    internal const string MapSha = "6F6CB2D1F82268C3FF77DA732C72740F403FEB36078AF37AA76DB1544E7C7ED8";
    internal const string Rack = "TestEmeraldClosedStockRack";
    internal const string Box = "TestEmeraldClosedStockBaitCrate";
    internal const string Rod = "TestEmeraldDockPrivateFittedRod";
    internal const string Portion = "ArcaneFishingBaitSmallMinnows";
    internal const string BaitContainer = "emerald-bait-stock";
    private const string PickupCollection = "GenericPickup";
    private static readonly string[] PickupFiles =
    [
        "/Audio/_Goobstation/Items/handling/generic_pickup1.ogg",
        "/Audio/_Goobstation/Items/handling/generic_pickup2.ogg",
        "/Audio/_Goobstation/Items/handling/generic_pickup3.ogg",
    ];
    private static readonly string[] RackSlots = ["emerald-rod-1", "emerald-rod-2", "emerald-rod-3"];
    private static readonly (string Slot, string Id)[] Parts =
    [
        ("fishing-body", "ArcaneFishingBodyFloatTele"), ("fishing-reel", "ArcaneFishingTackleReelRearSpin"),
        ("fishing-line", "ArcaneFishingTackleLineMono018"), ("fishing-terminal", "ArcaneFishingTackleHookOctopus1"),
        ("fishing-float", "ArcaneFishingTackleFloatPear"),
    ];
    private static readonly Dictionary<string, int> ClosedWater = new(StringComparer.Ordinal)
    {
        ["ArcaneEmeraldLakeDockStagedWater"] = 70, ["ArcaneEmeraldLakeMidlandStagedWater"] = 104,
        ["ArcaneEmeraldLakeBasinStagedWater"] = 433,
    };
    [Dependency] private IPrototypeManager _protos = default!;
    [Dependency] private IResourceManager _resources = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedMindSystem _minds = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private EntityTableSystem _tables = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    private readonly Dictionary<EntityUid, PrivateEmeraldClosedLeaseScope> _scopes = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PrivateEmeraldClosedLeaseMapComponent, EntityTerminatingEvent>(OnMapTerminating);
        SubscribeLocalEvent<PrivateEmeraldClosedLeaseHolderComponent, GetVerbsEvent<InteractionVerb>>(OnHolderVerbs);
        SubscribeLocalEvent<PrivateEmeraldClosedLeaseHolderComponent, ContainerIsInsertingAttemptEvent>(OnHolderInsert);
        SubscribeLocalEvent<PrivateEmeraldClosedLeaseHolderComponent, ContainerIsRemovingAttemptEvent>(OnHolderRemove);
        SubscribeLocalEvent<PrivateEmeraldClosedLeaseStockComponent, ContainerGettingInsertedAttemptEvent>(OnStockInsert);
        SubscribeLocalEvent<PrivateEmeraldClosedLeaseStockComponent, ContainerGettingRemovedAttemptEvent>(OnStockRemove);
        SubscribeLocalEvent<PrivateEmeraldClosedLeaseStockComponent, BeforeGettingEquippedHandEvent>(OnBeforePickup);
        SubscribeLocalEvent<PrivateEmeraldClosedLeaseStockComponent, EntGotInsertedIntoContainerMessage>(OnInserted);
        SubscribeLocalEvent<PrivateEmeraldClosedLeaseStockComponent, EntGotRemovedFromContainerMessage>(OnRemoved);
        SubscribeLocalEvent<PrivateEmeraldClosedLeaseStockComponent, MapUidChangedEvent>(OnMapMoved);
        SubscribeLocalEvent<PrivateEmeraldClosedLeaseStockComponent, GridUidChangedEvent>(OnGridMoved);
        SubscribeLocalEvent<PrivateEmeraldClosedLeaseStockComponent, MetaFlagRemoveAttemptEvent>(OnFlags);
    }

    internal bool MatchesFixture(BitrunningVirtualDomainPrototype definition, bool randomized)
    {
        if (randomized || definition.ID != Domain || definition.MapPath.CanonPath != MapPath ||
            definition.Difficulty != BitrunningDifficulty.Peaceful || definition.IsFishing ||
            definition.FishingEnvironmentProfile != null || definition.FishingLighting != null ||
            definition.Cost != 0 || definition.ServerRewardPoints != 0 || definition.BitrunningRewardPoints != 0 ||
            definition.RandomServerBonusPoints != 0 || definition.RandomBitrunningBonusPoints != 0 ||
            definition.ObjectiveType != BitrunningObjectiveType.None || definition.ObjectiveTarget != 0 ||
            definition.ObjectiveTypePool.Length != 0 || definition.ObjectiveTargetByType.Count != 0 ||
            definition.SpawnRewardCacheOnObjectiveComplete || definition.AutoStopOnObjectiveComplete ||
            definition.AllowDiskModifications || definition.AllowProfileLoad || definition.DeleteAvatarOnDisconnect ||
            definition.IsModular || definition.HasSecondaryObjectives || definition.CompletionLoot.Count != 0 ||
            definition.RewardLootDifficulty != null || !_protos.TryIndex<BitrunningVirtualDomainPrototype>(Domain, out var current) ||
            !ReferenceEquals(current, definition) || _resources.UserData.Exists(definition.MapPath) ||
            !_resources.TryContentFileRead(definition.MapPath, out var stream))
            return false;
        using (stream)
            return Convert.ToHexString(SHA256.HashData(stream)) == MapSha;
    }

    private bool Live(EntityUid uid) => uid.IsValid() && !TerminatingOrDeleted(uid) && !EntityManager.IsQueuedForDeletion(uid);
    private bool Here(EntityUid uid, PrivateEmeraldClosedLeaseScope s) => Live(uid) &&
        Transform(uid).MapUid == s.Map && Transform(uid).GridUid == s.Grid;
    private bool NativeSlot(EntityUid owner, BaseContainer slot) => Live(owner) && slot.Owner == owner &&
        _containers.TryGetContainer(owner, slot.ID, out var current) && ReferenceEquals(current, slot);
    private bool InSlot(EntityUid uid, BaseContainer slot, PrivateEmeraldClosedLeaseScope s) => Here(uid, s) &&
        NativeSlot(slot.Owner, slot) && slot.Contains(uid) && Transform(uid).ParentUid == slot.Owner &&
        _containers.TryGetContainingContainer(uid, out var actual) && ReferenceEquals(actual, slot);
    private bool Prototype(EntityUid uid, string id, PrivateEmeraldClosedLeaseScope s) => Here(uid, s) &&
        MetaData(uid).EntityPrototype?.ID == id;

    /// <summary>Only native Quantum ColdBoot calls this after loading the exact closed V5 resource, before Running/debit.
    /// Capture all actual native slots/stock and technical action identities first. Never spawn or repair anything.</summary>
    internal bool TryBindBeforeRun(EntityUid server, EntityUid map, EntityUid grid, BitrunningVirtualDomainPrototype definition)
    {
        if (_scopes.ContainsKey(server) || !Live(server) || !Live(map) || !Live(grid) || !MatchesFixture(definition, false) ||
            !TryComp<QuantumServerComponent>(server, out var run) || run.State != BitrunningServerState.Ready ||
            run.CurrentDomain != null || run.DomainMapUid != null || run.DomainGridUid != null ||
            !TryComp<MapComponent>(map, out var mapComp) || !HasComp<BitrunningDomainRuntimeComponent>(map) ||
            Transform(grid).MapUid != map || !HasComp<MapGridComponent>(grid) || !HasComp<FishingWaterProfileGridComponent>(grid))
            return false;
        var scope = new PrivateEmeraldClosedLeaseScope(server, run, map, mapComp.MapId, grid, definition);
        Dictionary<string, List<EntityUid>> onMap = new(StringComparer.Ordinal);
        Dictionary<string, int> water = new(StringComparer.Ordinal);
        var query = AllEntityQuery<MetaDataComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var meta, out var tx))
        {
            if (tx.MapUid != map || meta.EntityPrototype?.ID is not { } id)
                continue;
            if (!onMap.TryGetValue(id, out var entities))
                onMap.Add(id, entities = []);
            entities.Add(uid);
            if (!TryComp<FishingSpotComponent>(uid, out var spot))
                continue;
            if (!ClosedWater.ContainsKey(id) || !Here(uid, scope) || spot.ZoneWater || spot.MixedCatchTable != null ||
                _tables.ListSpawns(spot.FishList).Any() || !TryComp<FishingWaterProfileComponent>(uid, out var profile) || profile.ExternalCycle)
                return false;
            water[id] = water.GetValueOrDefault(id) + 1;
        }
        if (water.Count != ClosedWater.Count || ClosedWater.Any(kv => water.GetValueOrDefault(kv.Key) != kv.Value))
            return false;
        List<EntityUid> Find(string id) => onMap.TryGetValue(id, out var result) ? result : [];
        EntityUid? HolderAt(string id, Vector2 center)
        {
            var matches = Find(id).Where(uid => Prototype(uid, id, scope) && Transform(uid).Coordinates.EntityId == grid &&
                Transform(uid).Coordinates.Position == center && Transform(uid).Anchored && !HasComp<PlaceableSurfaceComponent>(uid) &&
                !HasComp<EntityStorageComponent>(uid)).ToArray();
            return matches.Length == 1 ? matches[0] : null;
        }
        var west = HolderAt(Rack, new(3.5f, 30.5f));
        var east = HolderAt(Rack, new(7.5f, 30.5f));
        var box = HolderAt(Box, new(3.5f, 27.5f));
        if (west == null || east == null || box == null || west == east || Find(Rack).Count != 2 || Find(Box).Count != 1)
            return false;
        Dictionary<EntityUid, (Dictionary<string, BaseContainer> Slots, bool Offers)> plans = new();
        bool Stock(EntityUid uid, string id, BaseContainer home, PrivateEmeraldClosedLeaseKind kind)
        {
            return Prototype(uid, id, scope) && InSlot(uid, home, scope) && HasComp<ItemComponent>(uid) &&
                !HasComp<PrivateEmeraldClosedLeaseStockComponent>(uid) &&
                scope.Stock.TryAdd(uid, new PrivateEmeraldClosedLeaseItem(uid, kind, home));
        }
        foreach (var rack in new[] { west.Value, east.Value })
        {
            Dictionary<string, BaseContainer> rackSlots = new(StringComparer.Ordinal);
            foreach (var slotId in RackSlots)
            {
                if (!_containers.TryGetContainer(rack, slotId, out var rackSlot) || rackSlot is not ContainerSlot ||
                    rackSlot.ContainedEntities.Count != 1)
                    return false;
                rackSlots.Add(slotId, rackSlot);
                var rod = rackSlot.ContainedEntities.Single();
                if (!Stock(rod, Rod, rackSlot, PrivateEmeraldClosedLeaseKind.Rod) ||
                    !TryComp<FishingRodComponent>(rod, out var fishing) || !fishing.ExternalCycle ||
                    fishing.FishingLure != null || fishing.PullLureActionEntity != null || fishing.ThrowLureActionId.Id != "ActionStartFishing" ||
                    HasComp<FishingBaitSlotComponent>(rod) || fishing.ThrowLureActionEntity is not { } action ||
                    !Prototype(action, "ActionStartFishing", scope) || !TryComp<ActionComponent>(action, out var act) ||
                    act.Container != rod || act.AttachedEntity != rod || !TryComp<WorldTargetActionComponent>(action, out var worldAction) ||
                    worldAction.Event is not ThrowFishingLureActionEvent || !TryComp<ActionsContainerComponent>(rod, out var actions) ||
                    !InSlot(action, actions.Container, scope) || actions.Container.ContainedEntities.Count != 1 ||
                    scope.RodActions.Values.Any(x => x.Uid == action))
                    return false;
                scope.RodActions.Add(rod, (action, act, actions.Container));
                Dictionary<string, BaseContainer> gear = new(StringComparer.Ordinal);
                foreach (var (partId, proto) in Parts)
                {
                    if (!_containers.TryGetContainer(rod, partId, out var partSlot) || partSlot is not ContainerSlot ||
                        partSlot.ContainedEntities.Count != 1 || !Stock(partSlot.ContainedEntities.Single(), proto, partSlot, PrivateEmeraldClosedLeaseKind.Part))
                        return false;
                    gear.Add(partId, partSlot);
                }
                foreach (var empty in new[] { "fishing-accessory", "fishing-bait" })
                {
                    if (!_containers.TryGetContainer(rod, empty, out var slot) || slot is not ContainerSlot || slot.ContainedEntities.Count != 0)
                        return false;
                    gear.Add(empty, slot);
                }
                plans.Add(rod, (gear, false));
            }
            plans.Add(rack, (rackSlots, true));
        }
        if (!_containers.TryGetContainer(box.Value, BaitContainer, out var bait) || bait is not Container || bait.ContainedEntities.Count != 12)
            return false;
        foreach (var item in bait.ContainedEntities)
            if (!Stock(item, Portion, bait, PrivateEmeraldClosedLeaseKind.Portion) || HasComp<StackComponent>(item) ||
                HasComp<ContainerManagerComponent>(item) || Transform(item).ChildCount != 0)
                return false;
        plans.Add(box.Value, (new Dictionary<string, BaseContainer>(StringComparer.Ordinal) { [BaitContainer] = bait }, true));
        if (scope.Stock.Count != 48 || scope.RodActions.Count != 6 || !Find(Rod).ToHashSet().SetEquals(scope.Stock.Values.Where(x => x.Kind == PrivateEmeraldClosedLeaseKind.Rod).Select(x => x.Uid)) ||
            !Find(Portion).ToHashSet().SetEquals(scope.Stock.Values.Where(x => x.Kind == PrivateEmeraldClosedLeaseKind.Portion).Select(x => x.Uid)) ||
            Parts.Any(part => !Find(part.Id).ToHashSet().SetEquals(scope.Stock.Values.Where(x => MetaData(x.Uid).EntityPrototype?.ID == part.Id).Select(x => x.Uid))) ||
            plans.Keys.Any(uid => HasComp<PrivateEmeraldClosedLeaseHolderComponent>(uid)) || HasComp<PrivateEmeraldClosedLeaseMapComponent>(map))
            return false;
        // Bind markers only after the complete exact physical tuple has passed. Failure is closed and the native caller deletes this map.
        // Reserve the exact server synchronously before marker/component callbacks. Bound remains
        // false until all original identity checks finish, so no operation can run during capture.
        if (!_scopes.TryAdd(server, scope))
            return false;
        scope.Marker = AddComp<PrivateEmeraldClosedLeaseMapComponent>(map);
        scope.Marker.Scope = scope;
        foreach (var (uid, plan) in plans)
        {
            var marker = AddComp<PrivateEmeraldClosedLeaseHolderComponent>(uid);
            marker.Scope = scope;
            marker.Slots = plan.Slots;
            marker.OffersStock = plan.Offers;
            marker.Position = Transform(uid).Coordinates.Position;
            scope.Holders.Add(uid, marker);
        }
        foreach (var item in scope.Stock.Values)
        {
            item.Marker = AddComp<PrivateEmeraldClosedLeaseStockComponent>(item.Uid);
            item.Marker.Scope = scope;
            item.Marker.Entry = item;
            _meta.AddFlag(item.Uid, MetaDataFlags.ExtraTransformEvents);
        }
        if (!scope.Stock.Values.All(item => Original(scope, item) && InSlot(item.Uid, item.Home, scope)))
            return false;
        scope.Bound = true;
        return true;
    }

    private bool Running(PrivateEmeraldClosedLeaseScope s) => s.Bound && Live(s.Server) && Live(s.Map) && Live(s.Grid) &&
        _scopes.TryGetValue(s.Server, out var current) && ReferenceEquals(current, s) &&
        TryComp<PrivateEmeraldClosedLeaseMapComponent>(s.Map, out var marker) && ReferenceEquals(marker, s.Marker) && ReferenceEquals(marker.Scope, s) &&
        TryComp<QuantumServerComponent>(s.Server, out var run) && ReferenceEquals(run, s.Run) && run.State == BitrunningServerState.Running &&
        run.CurrentDomain == Domain && run.DomainMapUid == s.Map && run.DomainGridUid == s.Grid &&
        TryComp<MapComponent>(s.Map, out var map) && map.MapId == s.MapId && Transform(s.Grid).MapUid == s.Map &&
        _protos.TryIndex<BitrunningVirtualDomainPrototype>(Domain, out var definition) && ReferenceEquals(definition, s.Definition);
    private bool Original(PrivateEmeraldClosedLeaseScope s, PrivateEmeraldClosedLeaseItem item) => Here(item.Uid, s) &&
        s.Stock.TryGetValue(item.Uid, out var actual) && ReferenceEquals(actual, item) && TryComp<PrivateEmeraldClosedLeaseStockComponent>(item.Uid, out var marker) &&
        ReferenceEquals(marker, item.Marker) && ReferenceEquals(marker.Scope, s) && ReferenceEquals(marker.Entry, item) &&
        (MetaData(item.Uid).Flags & MetaDataFlags.ExtraTransformEvents) != 0;

    private bool HomeValid(PrivateEmeraldClosedLeaseScope s, PrivateEmeraldClosedLeaseItem item)
        => s.Holders.TryGetValue(item.Home.Owner, out var holder) && holder.OffersStock &&
           TryComp<PrivateEmeraldClosedLeaseHolderComponent>(item.Home.Owner, out var live) && ReferenceEquals(live, holder) &&
           ReferenceEquals(holder.Scope, s) && Here(item.Home.Owner, s) && Transform(item.Home.Owner).Anchored &&
           Transform(item.Home.Owner).Coordinates.EntityId == s.Grid && Transform(item.Home.Owner).Coordinates.Position == holder.Position &&
           holder.Slots.TryGetValue(item.Home.ID, out var home) && ReferenceEquals(home, item.Home) && NativeSlot(item.Home.Owner, home);

    private HashSet<EntityUid> PortionChildren(PrivateEmeraldClosedLeaseItem item)
    {
        HashSet<EntityUid> result = new();
        using var children = Transform(item.Uid).ChildEnumerator;
        while (children.MoveNext(out var child))
            result.Add(child);
        return result;
    }

    private bool PickupEmitter(PrivateEmeraldClosedLeaseItem item, EmitSoundOnPickupComponent emitter, string file, AudioParams parameters)
        => TryComp<EmitSoundOnPickupComponent>(item.Uid, out var current) && ReferenceEquals(current, emitter) &&
           !emitter.Positional && emitter.Sound is SoundCollectionSpecifier sound && sound.Collection?.Id == PickupCollection &&
           sound.Params.Equals(AudioParams.Default.WithVolume(-7f)) && parameters.Equals(sound.Params) &&
           _protos.TryIndex<SoundCollectionPrototype>(PickupCollection, out var collection) &&
           collection.PickFiles.Count == PickupFiles.Length &&
           PickupFiles.ToHashSet(StringComparer.Ordinal).SetEquals(collection.PickFiles.Select(path => path.ToString())) &&
           PickupFiles.Contains(file, StringComparer.Ordinal);

    private bool ExactLivePickupEffect(PrivateEmeraldClosedLeaseScope s, PrivateEmeraldClosedLeaseItem item, PrivateEmeraldClosedLeasePickupEffect e)
    {
        var t = e.Transfer;
        if (e.Generation != s.Generation || !ReferenceEquals(t.Item, item) || !t.Take || !t.Removed || !t.Inserted ||
            !ReferenceEquals(t.Source, item.Home) || t.Destination.Owner != t.Owner.Actor || t.Destination.ID != t.Hand ||
            t.Owner.Key == Guid.Empty || t.Revision == ulong.MaxValue || item.Revision < t.Revision ||
            (item.Revision == t.Revision && !ReferenceEquals(s.Transfer, t)) ||
            !Here(e.Uid, s) || !TryComp<AudioComponent>(e.Uid, out var audio) || !ReferenceEquals(audio, e.Audio) ||
            !TryComp<TimedDespawnComponent>(e.Uid, out var despawn) || !ReferenceEquals(despawn, e.Despawn) ||
            !TryComp(e.Uid, out MetaDataComponent? meta) || !ReferenceEquals(meta, e.Meta) ||
            !TryComp(e.Uid, out TransformComponent? tx) || !ReferenceEquals(tx, e.Transform) ||
            !PickupEmitter(item, e.Emitter, e.File, e.Params) || meta.EntityPrototype?.ID != "Audio" ||
            meta.EntityName != $"Audio ({e.File})" || meta.Flags != MetaDataFlags.SessionSpecific || meta.EntityPaused ||
            AllComps(e.Uid).Count() != 4 ||
            tx.ParentUid != item.Uid || tx.Coordinates != new EntityCoordinates(item.Uid, Vector2.Zero) ||
            tx.LocalRotation.Theta != 0 || tx.Anchored || tx.ChildCount != 0 ||
            _containers.TryGetContainingContainer(e.Uid, out _) || HasComp<ItemComponent>(e.Uid) ||
            HasComp<ContainerManagerComponent>(e.Uid) || HasComp<PrivateEmeraldClosedLeaseStockComponent>(e.Uid) ||
            audio.FileName != e.File || !e.Params.Equals(audio.Params) || audio.Params.Loop || audio.Global ||
            !audio.SessionSpecific || audio.ExcludedEntity != t.Owner.Actor || audio.IncludedEntities != null ||
            audio.AudioStart != e.Started || audio.PauseTime != null || audio.Auxiliary != null ||
            _timing.CurTime < e.Started || !float.IsFinite(e.FullLifetime) || e.FullLifetime <= 0f ||
            !float.IsFinite(despawn.Lifetime) || despawn.Lifetime <= 0f || despawn.Lifetime > e.FullLifetime)
            return false;
        // A live recorded sound can never turn into permanent storage. The normal native timed
        // despawn owns deletion; do not extend or delete it here. One tick is scheduling tolerance only.
        return (_timing.CurTime - e.Started).TotalSeconds <= e.FullLifetime + _timing.TickPeriod.TotalSeconds;
    }

    private bool PortionChildrenIntact(PrivateEmeraldClosedLeaseScope s, PrivateEmeraldClosedLeaseItem item, HashSet<EntityUid> actual)
    {
        // Forget only truly deleted native effects. A live moved/replaced/altered effect, or any
        // unrecorded child, is not allowed, including an otherwise identical Audio entity.
        foreach (var (uid, effect) in item.PickupEffects.ToArray())
        {
            if (EntityManager.Deleted(uid))
                item.PickupEffects.Remove(uid);
            else if (!actual.Contains(uid) || !ExactLivePickupEffect(s, item, effect))
                return false;
        }
        return actual.SetEquals(item.PickupEffects.Keys);
    }

    private bool ObservePortionPickup(PrivateEmeraldClosedLeaseScope s, PrivateEmeraldClosedLeaseTransfer t,
        HashSet<EntityUid> before, HashSet<EntityUid> existingEntities, TimeSpan started)
    {
        var item = t.Item;
        if (!ReferenceEquals(s.Transfer, t) || !t.Take || !t.Removed || !t.Inserted || t.Revision != item.Revision ||
            item.Kind != PrivateEmeraldClosedLeaseKind.Portion || !CurrentOwner(s, t.Owner) || !Original(s, item) ||
            !HomeValid(s, item) || !InSlot(item.Uid, t.Destination, s) || t.Source.Contains(item.Uid) ||
            _timing.CurTime != started ||
            !before.SetEquals(item.PickupEffects.Keys))
            return false;
        var actual = PortionChildren(item);
        if (!before.IsSubsetOf(actual) || !PortionChildrenIntact(s, item, before))
            return false;
        var added = actual.Except(before).ToArray();
        if (added.Length == 0)
            return true; // Native silent pickup is legal, but no unknown child is accepted.
        if (added.Length != 1 || existingEntities.Contains(added[0]))
            return false;
        var uid = added[0];
        if (!TryComp<EmitSoundOnPickupComponent>(item.Uid, out var emitter) ||
            !TryComp<AudioComponent>(uid, out var audio) || !TryComp<TimedDespawnComponent>(uid, out var despawn) ||
            !TryComp(uid, out MetaDataComponent? meta) || !TryComp(uid, out TransformComponent? tx) ||
            !PickupEmitter(item, emitter, audio.FileName, audio.Params))
            return false;
        var fullLifetime = (float) _audio.GetAudioLength(new ResolvedPathSpecifier(audio.FileName)).TotalSeconds + SharedAudioSystem.AudioDespawnBuffer;
        if (!float.IsFinite(fullLifetime) || fullLifetime <= SharedAudioSystem.AudioDespawnBuffer || audio.AudioStart != started)
            return false;
        var effect = new PrivateEmeraldClosedLeasePickupEffect(s.Generation, t, uid, audio, despawn, meta, tx, emitter,
            audio.FileName, audio.Params, started, fullLifetime);
        return ExactLivePickupEffect(s, item, effect) && item.PickupEffects.TryAdd(uid, effect);
    }

    private bool HardwareIntact(PrivateEmeraldClosedLeaseScope s, PrivateEmeraldClosedLeaseItem item)
    {
        if (item.Kind != PrivateEmeraldClosedLeaseKind.Rod)
            return item.Kind == PrivateEmeraldClosedLeaseKind.Portion && !HasComp<StackComponent>(item.Uid) &&
                   !HasComp<ContainerManagerComponent>(item.Uid) && PortionChildrenIntact(s, item, PortionChildren(item));
        if (!s.Holders.TryGetValue(item.Uid, out var guard) || !TryComp<PrivateEmeraldClosedLeaseHolderComponent>(item.Uid, out var live) ||
            !ReferenceEquals(guard, live) || !ReferenceEquals(live.Scope, s) || !s.RodActions.TryGetValue(item.Uid, out var action) ||
            !TryComp<FishingRodComponent>(item.Uid, out var fishing) || !fishing.ExternalCycle || fishing.FishingLure != null ||
            fishing.ThrowLureActionEntity != action.Uid || fishing.PullLureActionEntity != null || HasComp<FishingBaitSlotComponent>(item.Uid) ||
            !TryComp<ActionComponent>(action.Uid, out var actualAction) || !ReferenceEquals(actualAction, action.Action) ||
            actualAction.Container != item.Uid || !InSlot(action.Uid, action.Slot, s) || action.Slot.ContainedEntities.Count != 1)
            return false;
        foreach (var (slotId, proto) in Parts)
        {
            if (!guard.Slots.TryGetValue(slotId, out var slot) || !NativeSlot(item.Uid, slot) || slot.ContainedEntities.Count != 1)
                return false;
            var uid = slot.ContainedEntities.Single();
            if (!s.Stock.TryGetValue(uid, out var part) || part.Kind != PrivateEmeraldClosedLeaseKind.Part ||
                !ReferenceEquals(part.Home, slot) || !Original(s, part) || !Prototype(uid, proto, s) || !InSlot(uid, slot, s))
                return false;
        }
        foreach (var name in new[] { "fishing-accessory", "fishing-bait" })
            if (!guard.Slots.TryGetValue(name, out var slot) || !NativeSlot(item.Uid, slot) || slot.ContainedEntities.Count != 0)
                return false;
        return true;
    }

    /// <summary>Called only by the actual fresh-pod branch (never TryReconnectRunner). No lease if any live tuple differs.</summary>
    internal void OnFreshAdmission(EntityUid server, EntityUid avatar, EntityUid body, EntityUid pod, EntityUid mind)
    {
        if (!_scopes.TryGetValue(server, out var s) || !Running(s) || s.Admissions.ContainsKey(avatar) ||
            !TryComp<ActorComponent>(avatar, out var actor) || !TryComp<AvatarConnectionComponent>(avatar, out var connection) ||
            !TryComp<MindComponent>(mind, out var mindComp) || !TryComp<NetpodComponent>(pod, out var podComp) ||
            !TryComp<NetpodContainerComponent>(pod, out var podSlot))
            return;
        var admission = new PrivateEmeraldClosedLeaseAdmission(Guid.NewGuid(), avatar, actor, actor.PlayerSession, mind, mindComp, body, pod, podComp, podSlot.BodyContainer, connection);
        if (OwnerTuple(s, admission))
            s.Admissions.Add(avatar, admission);
    }

    private bool OwnerTuple(PrivateEmeraldClosedLeaseScope s, PrivateEmeraldClosedLeaseAdmission a) => Running(s) &&
        Here(a.Actor, s) && Live(a.Body) && Live(a.Pod) && s.Run.ActiveConnections.Contains(a.Actor) &&
        TryComp<ActorComponent>(a.Actor, out var actor) && ReferenceEquals(actor, a.ActorComponent) && ReferenceEquals(actor.PlayerSession, a.Session) &&
        a.Session.AttachedEntity == a.Actor && a.Session.Status is (SessionStatus.Connected or SessionStatus.InGame) &&
        TryComp<AvatarConnectionComponent>(a.Actor, out var connection) && ReferenceEquals(connection, a.Connection) && !connection.Disconnecting &&
        connection.Server == s.Server && connection.OriginalBody == a.Body && connection.RunnerMind == a.Mind && connection.Netpod == a.Pod &&
        TryComp<NetpodComponent>(a.Pod, out var pod) && ReferenceEquals(pod, a.PodComponent) && pod.LinkedServer == s.Server && pod.Occupant == a.Body && pod.Avatar == a.Actor && pod.DeployedAvatar &&
        TryComp<NetpodContainerComponent>(a.Pod, out var slot) && ReferenceEquals(slot.BodyContainer, a.BodySlot) && NativeSlot(a.Pod, a.BodySlot) && a.BodySlot.Contains(a.Body) &&
        _containers.TryGetContainingContainer(a.Body, out var actualBody) && ReferenceEquals(actualBody, a.BodySlot) && Transform(a.Body).ParentUid == a.Pod &&
        _minds.TryGetMind(a.Actor, out var actorMind, out var actorMindComp) && actorMind == a.Mind && ReferenceEquals(actorMindComp, a.MindComponent) &&
        _minds.TryGetMind(a.Session.UserId, out var accountMind, out var accountMindComp) && accountMind == a.Mind && ReferenceEquals(accountMindComp, a.MindComponent) &&
        a.MindComponent.OwnedEntity == a.Actor && !a.MindComponent.IsVisitingEntity;
    private bool CurrentOwner(PrivateEmeraldClosedLeaseScope s, PrivateEmeraldClosedLeaseAdmission a) =>
        s.Admissions.TryGetValue(a.Actor, out var current) && ReferenceEquals(current, a) && OwnerTuple(s, a);

    // Keep normal Running/OwnerTuple/CurrentOwner exactly unchanged. Only the private native
    // DisconnectAvatar call can hold one retiring context, after it has set Disconnecting.
    private bool DepartureScope(PrivateEmeraldClosedLeaseScope s) => s.Bound && Live(s.Server) && Live(s.Map) && Live(s.Grid) &&
        _scopes.TryGetValue(s.Server, out var current) && ReferenceEquals(current, s) &&
        TryComp<PrivateEmeraldClosedLeaseMapComponent>(s.Map, out var marker) && ReferenceEquals(marker, s.Marker) && ReferenceEquals(marker.Scope, s) &&
        TryComp<QuantumServerComponent>(s.Server, out var run) && ReferenceEquals(run, s.Run) &&
        run.State is (BitrunningServerState.Running or BitrunningServerState.CoolingDown) &&
        run.CurrentDomain == Domain && run.DomainMapUid == s.Map && run.DomainGridUid == s.Grid &&
        TryComp<MapComponent>(s.Map, out var map) && map.MapId == s.MapId && Transform(s.Grid).MapUid == s.Map &&
        _protos.TryIndex<BitrunningVirtualDomainPrototype>(Domain, out var definition) && ReferenceEquals(definition, s.Definition);

    private bool DepartureOwner(PrivateEmeraldClosedLeaseRetirement r)
    {
        var s = r.Scope;
        var a = r.Owner;
        return r.Generation == s.Generation && s.Transfer == null && DepartureScope(s) && s.Run.State == r.State &&
            s.Run.DomainStartTime == r.Started && Here(a.Actor, s) && Live(a.Body) && Live(a.Pod) &&
            _mobState.IsAlive(a.Actor) && _mobState.IsAlive(a.Body) && s.Run.ActiveConnections.Contains(a.Actor) &&
            TryComp<ActorComponent>(a.Actor, out var actor) && ReferenceEquals(actor, a.ActorComponent) && ReferenceEquals(actor.PlayerSession, a.Session) &&
            a.Session.AttachedEntity == a.Actor && a.Session.Status is (SessionStatus.Connected or SessionStatus.InGame) &&
            TryComp<AvatarConnectionComponent>(a.Actor, out var connection) && ReferenceEquals(connection, a.Connection) && connection.Disconnecting &&
            connection.Server == s.Server && connection.OriginalBody == a.Body && connection.RunnerMind == a.Mind && connection.Netpod == a.Pod &&
            TryComp<NetpodComponent>(a.Pod, out var pod) && ReferenceEquals(pod, a.PodComponent) && pod.LinkedServer == s.Server && pod.Occupant == a.Body && pod.Avatar == a.Actor && pod.DeployedAvatar &&
            TryComp<NetpodContainerComponent>(a.Pod, out var slot) && ReferenceEquals(slot.BodyContainer, a.BodySlot) && NativeSlot(a.Pod, a.BodySlot) && a.BodySlot.Contains(a.Body) &&
            _containers.TryGetContainingContainer(a.Body, out var actualBody) && ReferenceEquals(actualBody, a.BodySlot) && Transform(a.Body).ParentUid == a.Pod &&
            _minds.TryGetMind(a.Actor, out var actorMind, out var actorMindComp) && actorMind == a.Mind && ReferenceEquals(actorMindComp, a.MindComponent) &&
            _minds.TryGetMind(a.Session.UserId, out var accountMind, out var accountMindComp) && accountMind == a.Mind && ReferenceEquals(accountMindComp, a.MindComponent) &&
            a.MindComponent.OwnedEntity == a.Actor && !a.MindComponent.IsVisitingEntity;
    }

    private bool DepartureHardware(PrivateEmeraldClosedLeaseScope s, PrivateEmeraldClosedLeaseItem item)
    {
        if (!HardwareIntact(s, item))
            return false;
        if (item.Kind != PrivateEmeraldClosedLeaseKind.Rod)
            return item.Kind == PrivateEmeraldClosedLeaseKind.Portion;
        // E2 exact child set applies only to release. Ordinary E1 rod behavior is untouched.
        // Natural pickup sound must already have expired, and no unrelated child may move.
        if (!s.RodActions.TryGetValue(item.Uid, out var action))
            return false;
        var parts = s.Stock.Values.Where(p => p.Kind == PrivateEmeraldClosedLeaseKind.Part && p.Home.Owner == item.Uid)
            .Select(p => p.Uid).ToHashSet();
        return parts.Count == Parts.Length && parts.Add(action.Uid) && PortionChildren(item).SetEquals(parts);
    }

    internal PrivateEmeraldClosedLeaseRetirement? RevokeForDisconnect(EntityUid avatar, EntityUid? server, bool harmful)
    {
        if (server is not { } id || !_scopes.TryGetValue(id, out var s) || !s.Admissions.TryGetValue(avatar, out var owner))
            return null;

        PrivateEmeraldClosedLeaseRetirement? retiring = null;
        if (!harmful && s.Retirement == null && s.Transfer == null &&
            s.Run.State is (BitrunningServerState.Running or BitrunningServerState.CoolingDown))
        {
            var candidate = new PrivateEmeraldClosedLeaseRetirement(s, owner, s.Run.State);
            if (DepartureOwner(candidate))
            {
                foreach (var item in s.Stock.Values)
                {
                    if (item.State != PrivateEmeraldClosedLeaseState.Held || !ReferenceEquals(item.Owner, owner) ||
                        item.Revision == ulong.MaxValue || item.Kind == PrivateEmeraldClosedLeaseKind.Part ||
                        !Original(s, item) || !HomeValid(s, item) || !DepartureHardware(s, item) ||
                        !_hands.IsHolding(avatar, item.Uid, out var hand) || hand == null ||
                        !_containers.TryGetContainer(avatar, hand, out var source) || source is not ContainerSlot ||
                        source.Owner != avatar || source.ID != hand || source.ContainedEntities.Count != 1 || !InSlot(item.Uid, source, s))
                        continue;
                    candidate.Items.Add(item.Uid, new PrivateEmeraldClosedLeaseRetiringItem(item, source, hand, item.Revision));
                }
                if (candidate.Items.Count != 0)
                    retiring = candidate;
            }
        }

        // Revoke ordinary authority before any native release. A failed operation stays Retired,
        // never becomes Available. Increment exactly once here, not again on exact hand removal.
        if (!s.Admissions.Remove(avatar, out var removed) || !ReferenceEquals(removed, owner))
            return null;
        foreach (var item in s.Stock.Values)
            if (ReferenceEquals(item.Owner, owner))
                Retire(item);
        if (retiring != null)
            s.Retirement = retiring;
        return retiring;
    }

    private bool CurrentRetirement(PrivateEmeraldClosedLeaseRetirement r) =>
        ReferenceEquals(r.Scope.Retirement, r) && !r.Scope.Admissions.ContainsKey(r.Owner.Actor) && DepartureOwner(r);

    private bool RetiringOriginal(PrivateEmeraldClosedLeaseRetirement r, PrivateEmeraldClosedLeaseRetiringItem t) =>
        CurrentRetirement(r) && r.Items.TryGetValue(t.Item.Uid, out var old) && ReferenceEquals(old, t) &&
        t.HeldRevision < ulong.MaxValue && t.Item.Revision == t.HeldRevision + 1 &&
        t.Item.State == PrivateEmeraldClosedLeaseState.Retired && t.Item.Owner == null &&
        Original(r.Scope, t.Item) && HomeValid(r.Scope, t.Item) && t.Item.Kind != PrivateEmeraldClosedLeaseKind.Part &&
        t.Source.Owner == r.Owner.Actor && t.Source.ID == t.Hand && NativeSlot(r.Owner.Actor, t.Source);

    internal PrivateEmeraldClosedLeaseRetiringHand? BeginRetiringHand(PrivateEmeraldClosedLeaseRetirement? r,
        EntityUid actor, string hand, EntityUid uid)
    {
        if (r == null || r.Hand != null || r.Owner.Actor != actor ||
            !r.Items.TryGetValue(uid, out var item) || item.Hand != hand ||
            !RetiringOriginal(r, item) || !InSlot(uid, item.Source, r.Scope) ||
            item.Source.ContainedEntities.Count != 1 || !DepartureHardware(r.Scope, item.Item))
            return null;
        var ticket = new PrivateEmeraldClosedLeaseRetiringHand(r, item);
        r.Hand = ticket;
        return ticket;
    }

    private bool PermitsRetiringRemoval(PrivateEmeraldClosedLeaseScope? s, EntityUid uid, BaseContainer source)
        => s?.Retirement is { Hand: { } h } r && !h.Removed && ReferenceEquals(h.Retirement, r) &&
           h.Item.Item.Uid == uid && ReferenceEquals(h.Item.Source, source) &&
           RetiringOriginal(r, h.Item) && source.ContainedEntities.Count == 1 &&
           InSlot(uid, source, s) && DepartureHardware(s, h.Item.Item);

    private bool OnOriginalGround(PrivateEmeraldClosedLeaseScope s, PrivateEmeraldClosedLeaseItem item)
        => Original(s, item) && Transform(item.Uid).ParentUid == s.Grid &&
           Transform(item.Uid).Coordinates.EntityId == s.Grid && !Transform(item.Uid).Anchored &&
           !_containers.TryGetContainingContainer(item.Uid, out _);

    internal void EndRetiringHand(PrivateEmeraldClosedLeaseRetiringHand? h, bool dropped)
    {
        if (h == null)
            return;
        var r = h.Retirement;
        try
        {
            // TryDrop may report success without a native removal. Only the exact native
            // post-reparent event plus actual ground/empty hand proves physical release.
            // Any normal GenericDrop sound occurs AFTER that event. It does not enter
            // PickupEffects and never confers authority; ReleasedLocked is never usable stock.
            if (ReferenceEquals(r.Hand, h) && dropped && h.Removed && h.GroundVerified &&
                RetiringOriginal(r, h.Item) && !h.Item.Source.Contains(h.Item.Item.Uid) &&
                h.Item.Source.ContainedEntities.Count == 0 && OnOriginalGround(r.Scope, h.Item.Item))
                h.Item.Item.State = PrivateEmeraldClosedLeaseState.ReleasedLocked;
        }
        finally
        {
            if (ReferenceEquals(r.Hand, h))
                r.Hand = null;
        }
    }

    internal void EndRetirement(PrivateEmeraldClosedLeaseRetirement? r)
    {
        if (r == null)
            return;
        r.Hand = null;
        if (ReferenceEquals(r.Scope.Retirement, r))
            r.Scope.Retirement = null;
    }
    private void OnMapTerminating(Entity<PrivateEmeraldClosedLeaseMapComponent> ent, ref EntityTerminatingEvent args)
    {
        if (ent.Comp.Scope is not { } s)
            return;
        s.Bound = false;
        s.Admissions.Clear();
        EndRetirement(s.Retirement);
        if (_scopes.TryGetValue(s.Server, out var same) && ReferenceEquals(same, s))
            _scopes.Remove(s.Server);
    }

    internal bool TryReadAdmission(EntityUid actor, out PrivateEmeraldClosedLeaseAdmissionSnapshot snapshot)
    {
        snapshot = default;
        foreach (var s in _scopes.Values)
        {
            if (!s.Admissions.TryGetValue(actor, out var a) || !CurrentOwner(s, a))
                continue;
            snapshot = new(s.Generation, a.Key, s.Server, s.Map, s.Grid, a.Actor, a.Mind, a.Body, a.Pod);
            return true;
        }
        return false;
    }
    internal bool TryReadItem(EntityUid uid, out PrivateEmeraldClosedLeaseItemSnapshot snapshot)
    {
        snapshot = default;
        if (!TryComp<PrivateEmeraldClosedLeaseStockComponent>(uid, out var marker) || marker.Scope is not { } s || marker.Entry is not { } item ||
            !Running(s) || !Original(s, item))
            return false;
        snapshot = new(s.Generation, uid, item.Home.Owner, item.Home.ID, item.Revision, item.State, item.Owner?.Actor, item.Owner?.Key);
        return true;
    }

    // Observations only. This cannot permit a transfer: the old admission is revoked.
    internal bool TryReadRetiringHand(EntityUid uid, out PrivateEmeraldClosedLeaseRetiringSnapshot snapshot)
    {
        snapshot = default;
        if (!TryComp<PrivateEmeraldClosedLeaseStockComponent>(uid, out var marker) ||
            marker.Scope?.Retirement is not { Hand: { } h } r || h.Item.Item.Uid != uid ||
            !RetiringOriginal(r, h.Item))
            return false;
        var a = r.Owner;
        snapshot = new(r.Generation, a.Key, a.Actor, a.Body, a.Mind, a.Pod, uid, h.Item.Hand,
            h.Item.HeldRevision, h.Item.Item.Revision, r.State);
        return true;
    }

    internal bool TryReadReleasedLockedItem(EntityUid uid, out PrivateEmeraldClosedLeaseItemSnapshot snapshot)
    {
        snapshot = default;
        if (!TryComp<PrivateEmeraldClosedLeaseStockComponent>(uid, out var marker) || marker.Scope is not { } s ||
            marker.Entry is not { State: PrivateEmeraldClosedLeaseState.ReleasedLocked, Owner: null } item ||
            !DepartureScope(s) || !OnOriginalGround(s, item))
            return false;
        snapshot = new(s.Generation, uid, item.Home.Owner, item.Home.ID, item.Revision, item.State, null, null);
        return true;
    }

    // QA observation only: the exact live native effect and its immutable private transaction provenance.
    internal bool TryReadPickupEffects(EntityUid uid, out PrivateEmeraldClosedLeasePickupEffectSnapshot[] effects)
    {
        effects = [];
        if (!TryComp<PrivateEmeraldClosedLeaseStockComponent>(uid, out var marker) || marker.Scope is not { } s || marker.Entry is not { } item ||
            item.Kind != PrivateEmeraldClosedLeaseKind.Portion || !Running(s) || !Original(s, item) || !HardwareIntact(s, item))
            return false;
        effects = item.PickupEffects.Values.Select(e => new PrivateEmeraldClosedLeasePickupEffectSnapshot(e.Generation,
            e.Transfer.Owner.Key, e.Transfer.Revision, uid, e.Transfer.Owner.Actor, e.Transfer.Source.Owner, e.Transfer.Source.ID,
            e.Transfer.Hand, e.Uid, e.File, e.Params, e.Started, e.FullLifetime, e.Despawn.Lifetime)).ToArray();
        return true;
    }

    private void OnHolderVerbs(Entity<PrivateEmeraldClosedLeaseHolderComponent> ent, ref GetVerbsEvent<InteractionVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || !ent.Comp.OffersStock || ent.Comp.Scope is not { } s || s.Transfer != null ||
            !s.Holders.TryGetValue(ent.Owner, out var holder) || !ReferenceEquals(holder, ent.Comp) ||
            !s.Admissions.TryGetValue(args.User, out var a) || !CurrentOwner(s, a) || !Here(ent.Owner, s))
            return;
        foreach (var item in s.Stock.Values)
        {
            if (item.Home.Owner != ent.Owner || item.Kind == PrivateEmeraldClosedLeaseKind.Part || !Original(s, item) || !HomeValid(s, item) ||
                !HardwareIntact(s, item) || item.Revision == ulong.MaxValue)
                continue;
            var take = item.State == PrivateEmeraldClosedLeaseState.Available && item.Owner == null && InSlot(item.Uid, item.Home, s) && _hands.TryGetEmptyHand(a.Actor, out _);
            var giveBack = item.State == PrivateEmeraldClosedLeaseState.Held && ReferenceEquals(item.Owner, a) && _hands.IsHolding(a.Actor, item.Uid);
            if (!take && !giveBack)
                continue;
            var revision = item.Revision;
            // Explicit texture icon avoids resolving a hidden container entity in the client menu. IconEntity still
            // preserves the actual original net identity in Verb.CompareTo, and the text preserves the revision/admission.
            args.Verbs.Add(new InteractionVerb
            {
                Text = $"{(take ? "Take" : "Return")} {item.Home.ID} {item.Uid.Id} [{a.Key:N}:{revision}]",
                IconEntity = GetNetEntity(item.Uid),
                Icon = item.Kind == PrivateEmeraldClosedLeaseKind.Rod
                    ? new SpriteSpecifier.Rsi(new ResPath("/Textures/_Arcane/Objects/Specific/Fishing/modular_rod_bases.rsi"), "float_tele_assembled")
                    : new SpriteSpecifier.Rsi(new ResPath("/Textures/_Arcane/Objects/Specific/Fishing/small_minnows.rsi"), "portion"),
                DoContactInteraction = false,
                Act = () => Transfer(s, a, item, revision, take),
            });
        }
    }
    private bool Preflight(PrivateEmeraldClosedLeaseScope s, PrivateEmeraldClosedLeaseTransfer t) => ReferenceEquals(s.Transfer, t) &&
        CurrentOwner(s, t.Owner) && Original(s, t.Item) && HomeValid(s, t.Item) && HardwareIntact(s, t.Item) && t.Item.Revision == t.Revision && t.Revision < ulong.MaxValue &&
        t.Item.Kind != PrivateEmeraldClosedLeaseKind.Part && InSlot(t.Item.Uid, t.Source, s) && Here(t.Destination.Owner, s) &&
        NativeSlot(t.Destination.Owner, t.Destination) &&
        (t.Take ? t.Item.State == PrivateEmeraldClosedLeaseState.Available && t.Item.Owner == null && ReferenceEquals(t.Source, t.Item.Home) &&
            t.Destination.Owner == t.Owner.Actor && t.Destination.ID == t.Hand && t.Destination.ContainedEntities.Count == 0
        : t.Item.State == PrivateEmeraldClosedLeaseState.Held && ReferenceEquals(t.Item.Owner, t.Owner) &&
            t.Source.Owner == t.Owner.Actor && t.Source.ID == t.Hand && ReferenceEquals(t.Destination, t.Item.Home));
    private void Transfer(PrivateEmeraldClosedLeaseScope s, PrivateEmeraldClosedLeaseAdmission a, PrivateEmeraldClosedLeaseItem item, ulong revision, bool take)
    {
        if (s.Transfer != null || !CurrentOwner(s, a) || !Original(s, item) || item.Revision != revision || revision == ulong.MaxValue)
            return;
        string? hand;
        if (take)
        {
            if (!_hands.TryGetEmptyHand(a.Actor, out hand))
                return;
        }
        else if (!_hands.IsHolding(a.Actor, item.Uid, out hand))
            return;
        if (hand == null || !_containers.TryGetContainer(a.Actor, hand, out var handSlot) || handSlot is not ContainerSlot)
            return;
        var t = new PrivateEmeraldClosedLeaseTransfer(item, a, take ? item.Home : handSlot, take ? handSlot : item.Home, hand, take);
        s.Transfer = t;
        var committed = false;
        try
        {
            if (!Preflight(s, t) || !_blocker.CanInteract(a.Actor, item.Home.Owner) || !_interaction.InRangeUnobstructed(a.Actor, item.Home.Owner) || !Preflight(s, t))
                return;
            // Capture only an already valid original portion transaction, immediately before native pickup.
            // The complete preexisting native UID set rules out a reparented preexisting entity.
            var observe = take && item.Kind == PrivateEmeraldClosedLeaseKind.Portion;
            var childrenBefore = observe ? PortionChildren(item) : null;
            var entitiesBefore = observe ? EntityManager.GetEntities().ToHashSet() : null;
            var started = _timing.CurTime;
            var success = take ? _hands.TryPickup(a.Actor, item.Uid, hand, animate: false)
                : _hands.CanDrop(a.Actor, item.Uid) && Preflight(s, t) && _containers.Insert(item.Uid, item.Home);
            if (success && t.Removed && t.Inserted && CurrentOwner(s, a) && Original(s, item) && HomeValid(s, item) &&
                InSlot(item.Uid, t.Destination, s) && !t.Source.Contains(item.Uid) &&
                (!observe || ObservePortionPickup(s, t, childrenBefore!, entitiesBefore!, started)) && HardwareIntact(s, item))
            {
                item.Revision++;
                item.State = take ? PrivateEmeraldClosedLeaseState.Held : PrivateEmeraldClosedLeaseState.Available;
                item.Owner = take ? a : null;
                committed = true;
            }
        }
        finally
        {
            if (!committed && (t.Removed || t.Inserted || !InSlot(item.Uid, t.Source, s)))
                Retire(item);
            s.Transfer = null;
        }
    }
    private static void Retire(PrivateEmeraldClosedLeaseItem item)
    {
        item.State = PrivateEmeraldClosedLeaseState.Retired;
        item.Owner = null;
        if (item.Revision < ulong.MaxValue)
            item.Revision++;
    }
    private bool Permits(PrivateEmeraldClosedLeaseScope? s, EntityUid item, BaseContainer slot, bool insert) =>
        s?.Transfer is { } t && t.Item.Uid == item && ReferenceEquals(insert ? t.Destination : t.Source, slot) && Preflight(s, t);
    private void OnHolderInsert(Entity<PrivateEmeraldClosedLeaseHolderComponent> ent, ref ContainerIsInsertingAttemptEvent args)
    {
        if (ent.Comp.Slots.ContainsKey(args.Container.ID) && !Permits(ent.Comp.Scope, args.EntityUid, args.Container, true))
            args.Cancel();
    }
    private void OnHolderRemove(Entity<PrivateEmeraldClosedLeaseHolderComponent> ent, ref ContainerIsRemovingAttemptEvent args)
    {
        if (ent.Comp.Slots.ContainsKey(args.Container.ID) && !Permits(ent.Comp.Scope, args.EntityUid, args.Container, false))
            args.Cancel();
    }
    private void OnStockInsert(Entity<PrivateEmeraldClosedLeaseStockComponent> ent, ref ContainerGettingInsertedAttemptEvent args)
    {
        if (!Permits(ent.Comp.Scope, ent.Owner, args.Container, true)) args.Cancel();
    }
    private void OnStockRemove(Entity<PrivateEmeraldClosedLeaseStockComponent> ent, ref ContainerGettingRemovedAttemptEvent args)
    {
        if (!Permits(ent.Comp.Scope, ent.Owner, args.Container, false) && !PermitsRetiringRemoval(ent.Comp.Scope, ent.Owner, args.Container)) args.Cancel();
    }
    private void OnBeforePickup(Entity<PrivateEmeraldClosedLeaseStockComponent> ent, ref BeforeGettingEquippedHandEvent args)
    {
        if (ent.Comp.Scope is not { } s || s.Transfer is not { Take: true } t || t.Item.Uid != ent.Owner || t.Owner.Actor != args.User || !Preflight(s, t))
            args.Cancelled = true;
    }
    private void OnRemoved(Entity<PrivateEmeraldClosedLeaseStockComponent> ent, ref EntGotRemovedFromContainerMessage args)
    {
        if (ent.Comp.Scope?.Transfer is { } t && t.Item.Uid == ent.Owner && ReferenceEquals(t.Source, args.Container)) t.Removed = true;
        else if (ent.Comp.Scope?.Retirement is { Hand: { } h } r && ReferenceEquals(h.Retirement, r) &&
                 !h.Removed && h.Item.Item.Uid == ent.Owner && ReferenceEquals(h.Item.Source, args.Container))
        {
            h.Removed = true;
            // Native Container.Remove reparents before this directed callback; native DroppedEvent
            // and its GenericDrop sound have not occurred. Require exact old hardware HERE.
            h.GroundVerified = RetiringOriginal(r, h.Item) && !h.Item.Source.Contains(ent.Owner) &&
                h.Item.Source.ContainedEntities.Count == 0 && OnOriginalGround(r.Scope, h.Item.Item) &&
                DepartureHardware(r.Scope, h.Item.Item);
        }
        else if (ent.Comp.Entry is { } item && Live(ent.Owner)) Retire(item);
    }
    private void OnInserted(Entity<PrivateEmeraldClosedLeaseStockComponent> ent, ref EntGotInsertedIntoContainerMessage args)
    {
        if (ent.Comp.Scope?.Transfer is { } t && t.Item.Uid == ent.Owner && t.Removed && ReferenceEquals(t.Destination, args.Container)) t.Inserted = true;
        else if (ent.Comp.Entry is { } item && Live(ent.Owner)) Retire(item);
    }
    private void OnMapMoved(Entity<PrivateEmeraldClosedLeaseStockComponent> ent, ref MapUidChangedEvent args)
    {
        if (ent.Comp.Scope is { } s && args.OldMap == s.Map && args.NewMap != s.Map) QueueDel(ent.Owner);
    }
    private void OnGridMoved(Entity<PrivateEmeraldClosedLeaseStockComponent> ent, ref GridUidChangedEvent args)
    {
        if (ent.Comp.Scope is { } s && args.OldGrid == s.Grid && args.NewGrid != s.Grid) QueueDel(ent.Owner);
    }
    private void OnFlags(Entity<PrivateEmeraldClosedLeaseStockComponent> ent, ref MetaFlagRemoveAttemptEvent args)
    {
        if ((args.ToRemove & MetaDataFlags.ExtraTransformEvents) != 0 && ent.Comp.LifeStage <= ComponentLifeStage.Running)
            args.ToRemove &= ~MetaDataFlags.ExtraTransformEvents;
    }
}
