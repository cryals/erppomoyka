// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using System.Linq;
using System.Numerics;
using Content.Arcane.Common.Bitrunning.Components;
using Content.Arcane.Server.Bitrunning.Components;
using Content.Arcane.Server.Fishing.Weather;
using Content.Arcane.Shared.Bitrunning;
using Content.Arcane.Shared.Bitrunning.Components;
using Content.Arcane.Shared.Fishing;
using Content.Goobstation.Shared.Fishing.Components;
using Content.Goobstation.Shared.Fishing.Events;
using Content.Shared.Actions.Components;
using Content.Shared.EntityTable;
using Content.Shared.EntityTable.EntitySelectors;
using Content.Shared.EntityTable.ValueSelector;
using Content.Shared.Item;
using Content.Shared.Verbs;
using Content.Shared.Storage;
using Content.Shared.Storage.Components;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Arcane.Server.Fishing;

internal sealed record PrivateEmeraldE3Water(EntityUid Uid, FishingSpotComponent Spot,
    FishingWaterProfileComponent Profile, TransformComponent Transform, Component Marker,
    EntityPrototype Prototype, FishingWaterProfileComponent PrototypeProfile,
    Vector2i Cell, Vector2 Center, bool Target, EntityTableSelector Selector);

internal sealed record PrivateEmeraldE3CastPlan(PrivateEmeraldE3LeaseScope Scope,
    PrivateEmeraldE3LeaseAdmission Owner, PrivateEmeraldE3LeaseItem Rod, PrivateEmeraldE3LeaseItem Portion,
    ulong RodRevision, ulong PortionRevision, FishingBaitSlotState Slot, PrivateEmeraldE3Water Target,
    Vector2i Stand, FishingFloatRigSnapshot Gear);

internal sealed class PrivateEmeraldE3Cast(PrivateEmeraldE3CastPlan plan, EntityUid lure, uint nonce)
{
    internal readonly PrivateEmeraldE3CastPlan Plan = plan;
    internal readonly EntityUid Lure = lure;
    internal readonly uint Nonce = nonce;
    internal bool Pending;
    internal bool Removed;
    internal bool Spent;
    internal bool Retired;
    internal bool Revoked;
    internal EntProtoId? Selected;
}

internal sealed record PrivateEmeraldE3FinalCatch(Guid Generation, Guid Admission, EntityUid Actor,
    EntityUid Rod, EntityUid Portion, EntityUid Lure, uint Nonce, EntityUid Fish, EntProtoId Species);

[RegisterComponent, UnsavedComponent]
public sealed partial class PrivateEmeraldE3FishComponent : Component
{
    internal PrivateEmeraldE3LeaseScope? Scope;
}

public sealed partial class PrivateEmeraldE3LeaseSystem
{
    internal const string TargetPrototype = "TestEmeraldE3DockTargetWater";
    internal const string TransitPrototype = "TestEmeraldE3DockTransitWater";
    internal const string TableId = "TestEmeraldE3DockFishTable";
    internal const string CachePrototype = "TestEmeraldE3PrivateCache";
    [Dependency] private FishingBaitSlotSystem _slots = default!;
    [Dependency] private SharedFishingWaterSystem _water = default!;
    [Dependency] private SharedMapSystem _map = default!;

    private void InitializeE3()
    {
        SubscribeLocalEvent<PrivateEmeraldE3StockComponent, GetVerbsEvent<InteractionVerb>>(OnBaitVerbs);
        SubscribeLocalEvent<PrivateEmeraldE3FishComponent, MapUidChangedEvent>(OnFishMoved);
        SubscribeLocalEvent<PrivateEmeraldE3FishComponent, GridUidChangedEvent>(OnFishGridMoved);
        SubscribeLocalEvent<PrivateEmeraldE3FishComponent, MetaFlagRemoveAttemptEvent>(OnFishFlags);
        SubscribeLocalEvent<PublicEmeraldObjectiveTokenComponent, MapUidChangedEvent>(OnPublicTokenMapMoved);
        SubscribeLocalEvent<PublicEmeraldObjectiveTokenComponent, GridUidChangedEvent>(OnPublicTokenGridMoved);
        SubscribeLocalEvent<PublicEmeraldObjectiveTokenComponent, MetaFlagRemoveAttemptEvent>(OnPublicTokenFlags);
    }

    // Evidence and authority are deliberately separate. A missing marker or malformed tuple
    // on an E3 map is a denial, never a request for the ordinary station fallback.
    internal bool IsE3Map(EntityUid map)
    {
        if (HasComp<PrivateEmeraldE3LeaseMapComponent>(map))
            return true;
        var query = AllEntityQuery<QuantumServerComponent>();
        while (query.MoveNext(out _, out var run))
            if ((run.CurrentDomain is Domain or PublicEmeraldDomain) && run.DomainMapUid == map)
                return true;
        return false;
    }

    internal bool IsE3Evidence(EntityUid uid)
    {
        if (IsKnownPublicToken(uid)) return true;
        if (!TryComp(uid, out TransformComponent? tx))
            return false;
        var id = MetaData(uid).EntityPrototype?.ID;
        return HasComp<PrivateEmeraldE3StockComponent>(uid) || HasComp<PrivateEmeraldE3LeaseHolderComponent>(uid) ||
            HasComp<PrivateEmeraldE3LeaseMapComponent>(uid) || HasComp<PrivateEmeraldE3TargetComponent>(uid) ||
            HasComp<PrivateEmeraldE3TransitComponent>(uid) || HasComp<PrivateEmeraldE3CacheComponent>(uid) ||
            HasComp<PrivateEmeraldE3FishComponent>(uid) || id is TargetPrototype or TransitPrototype or CachePrototype ||
            id is "ArcaneEmeraldDockLoanerRig" or "ArcaneEmeraldLoanerRack" or "ArcaneEmeraldBaitCrate" or
                "ArcaneEmeraldDockTargetWater" or "ArcaneEmeraldDockTransitWater" or "ArcaneEmeraldLakeDockClosedWater" or
                "ArcaneEmeraldLakeMidlandClosedWater" or "ArcaneEmeraldLakeBasinClosedWater" ||
            tx.MapUid is { } map && IsE3Map(map) ||
            TryComp<AvatarConnectionComponent>(uid, out var connection) && connection.Server is { } server &&
            TryComp<QuantumServerComponent>(server, out var run) && (run.CurrentDomain is Domain or PublicEmeraldDomain);
    }

    private static bool UnitSelector(EntityTableSelector selector)
        => selector.Rolls is ConstantNumberSelector rolls && rolls.Value == 1 && selector.Prob == 1f &&
           selector.Weight == 1f && selector.Conditions.Count == 0 && selector.RequireAll;

    private bool TryResolveE3Table(PrivateFishingDockPolicy policy, out EntityTablePrototype table)
    {
        table = default!;
        if (!_protos.TryIndex<EntityTablePrototype>(policy.TableId, out var current) ||
            current.Table is not GroupSelector group || !UnitSelector(group) || group.ConditionsForChildren.Count != 0 || group.Children.Count != policy.Species.Count)
            return false;
        HashSet<string> ids = new(StringComparer.Ordinal);
        foreach (var child in group.Children)
        {
            if (child is not EntSelector leaf || !UnitSelector(leaf) || leaf.Amount is not ConstantNumberSelector amount ||
                amount.Value != 1 || !policy.Species.Contains(leaf.Id.Id) || !ids.Add(leaf.Id.Id) ||
                !_protos.TryIndex<EntityPrototype>(leaf.Id, out var fish) || !fish.TryComp<FishComponent>(out _, Factory) ||
                !fish.TryComp<ItemComponent>(out _, Factory))
                return false;
        }
        if (!ids.SetEquals(policy.Species))
            return false;
        table = current;
        return true;
    }

    private bool CaptureCacheAnchor(PrivateEmeraldE3LeaseScope s)
    {
        var query = AllEntityQuery<BitrunningRewardCacheSpawnMarkerComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var marker, out var tx))
        {
            if (tx.MapUid != s.Map) continue;
            if (s.CacheAnchor != null || !Prototype(uid, "BitrunningRewardCacheSpawnMarker", s) ||
                tx.Coordinates != new EntityCoordinates(s.Grid, s.Policy.CacheCenter)) return false;
            s.CacheAnchor = (uid, marker, tx);
        }
        return CurrentCacheAnchor(s);
    }

    private bool CurrentCacheAnchor(PrivateEmeraldE3LeaseScope s)
        => s.CacheAnchor is { } anchor && Prototype(anchor.Uid, "BitrunningRewardCacheSpawnMarker", s) &&
           TryComp<BitrunningRewardCacheSpawnMarkerComponent>(anchor.Uid, out var marker) && ReferenceEquals(marker, anchor.Marker) &&
           TryComp(anchor.Uid, out TransformComponent? tx) && ReferenceEquals(tx, anchor.Transform) &&
           tx.Coordinates == new EntityCoordinates(s.Grid, s.Policy.CacheCenter);

    private bool CurrentTable(PrivateEmeraldE3LeaseScope s) => s.Table != null &&
        TryResolveE3Table(s.Policy, out var table) && ReferenceEquals(table, s.Table) &&
        ReferenceEquals(table.Table, s.TableRoot) && table.Table is GroupSelector group &&
        group.Children.Count == s.TableChildren.Length && group.Children.Select((child, i) => ReferenceEquals(child, s.TableChildren[i])).All(v => v);

    private bool TryCaptureE3Water(PrivateEmeraldE3LeaseScope s, EntityUid uid, string id, FishingSpotComponent spot)
    {
        if (!Here(uid, s) || !TryComp<FishingWaterProfileComponent>(uid, out var profile) || !profile.ExternalCycle ||
            !TryComp(uid, out TransformComponent? tx) || !tx.Anchored || tx.ParentUid != s.Grid ||
            tx.Coordinates.EntityId != s.Grid || !spot.ZoneWater || !CurrentTable(s))
            return false;
        var target = id == s.Policy.TargetPrototype;
        var center = tx.Coordinates.Position;
        var cell = new Vector2i(target ? s.Policy.TargetX : s.Policy.TransitX,
            center.Y == s.Policy.FirstRow + .5f ? s.Policy.FirstRow : s.Policy.SecondRow);
        if (center != new Vector2(cell.X + .5f, cell.Y + .5f) ||
            (center.Y != s.Policy.FirstRow + .5f && center.Y != s.Policy.SecondRow + .5f))
            return false;
        Component marker;
        if (target)
        {
            if (!TryComp<PrivateEmeraldE3TargetComponent>(uid, out var targetMarker) || HasComp<PrivateEmeraldE3TransitComponent>(uid) ||
                spot.MixedCatchTable?.Id != s.Policy.TableId || spot.FishList is not NestedSelector nested ||
                nested.TableId.Id != s.Policy.TableId || nested.ConditionsForChildren.Count != 0 || !UnitSelector(nested))
                return false;
            marker = targetMarker;
        }
        else
        {
            if (!TryComp<PrivateEmeraldE3TransitComponent>(uid, out var transitMarker) || HasComp<PrivateEmeraldE3TargetComponent>(uid) ||
                spot.MixedCatchTable != null || _tables.ListSpawns(spot.FishList).Any())
                return false;
            marker = transitMarker;
        }
        if (MetaData(uid).EntityPrototype is not { } prototype ||
            !TryComp<MapGridComponent>(s.Grid, out var grid) ||
            !_water.TryGetWater((s.Grid, grid), cell, out var native, out var prototypeProfile) ||
            native != uid || prototypeProfile?.ExternalCycle != true) return false;
        var original = new PrivateEmeraldE3Water(uid, spot, profile, tx, marker, prototype, prototypeProfile,
            cell, center, target, spot.FishList);
        return CurrentWater(s, original) && s.Waters.TryAdd(cell, original);
    }

    private bool CurrentWater(PrivateEmeraldE3LeaseScope s, PrivateEmeraldE3Water w)
    {
        if (!Here(w.Uid, s) || !CurrentTable(s) || !TryComp(w.Uid, out TransformComponent? tx) ||
            !ReferenceEquals(w.Transform, tx) || tx.ParentUid != s.Grid || !tx.Anchored ||
            tx.Coordinates != new EntityCoordinates(s.Grid, w.Center) || !ReferenceEquals(MetaData(w.Uid).EntityPrototype, w.Prototype) ||
            !TryComp<FishingSpotComponent>(w.Uid, out var spot) || !ReferenceEquals(w.Spot, spot) ||
            !spot.ZoneWater || !ReferenceEquals(spot.FishList, w.Selector) ||
            !TryComp<FishingWaterProfileComponent>(w.Uid, out var p) || !ReferenceEquals(p, w.Profile) || !p.ExternalCycle ||
            !TryComp<MapGridComponent>(s.Grid, out var grid) ||
            !_water.TryGetWater((s.Grid, grid), w.Cell, out var live, out var prototypeProfile) || live != w.Uid ||
            prototypeProfile?.ExternalCycle != true || !ReferenceEquals(prototypeProfile, w.PrototypeProfile))
            return false;
        if (w.Target)
            return MetaData(w.Uid).EntityPrototype?.ID == s.Policy.TargetPrototype &&
                TryComp<PrivateEmeraldE3TargetComponent>(w.Uid, out var marker) && ReferenceEquals(marker, w.Marker) &&
                !HasComp<PrivateEmeraldE3TransitComponent>(w.Uid) && spot.MixedCatchTable?.Id == s.Policy.TableId &&
                spot.FishList is NestedSelector n && n.TableId.Id == s.Policy.TableId && n.ConditionsForChildren.Count == 0 && UnitSelector(n);
        return MetaData(w.Uid).EntityPrototype?.ID == s.Policy.TransitPrototype &&
               TryComp<PrivateEmeraldE3TransitComponent>(w.Uid, out var transit) && ReferenceEquals(transit, w.Marker) &&
               !HasComp<PrivateEmeraldE3TargetComponent>(w.Uid) && spot.MixedCatchTable == null &&
               !_tables.ListSpawns(spot.FishList).Any();
    }

    internal bool IsE3OriginalHook(EntityUid rig, EntityUid hook)
        => TryComp<PrivateEmeraldE3StockComponent>(rig, out var marker) && marker.Scope is { } s &&
           marker.Entry is { Kind: PrivateEmeraldE3LeaseKind.Rod } rod && Original(s, rod) &&
           s.Holders.TryGetValue(rig, out var holder) && holder.Slots.TryGetValue("fishing-terminal", out var slot) &&
           s.Stock.TryGetValue(hook, out var part) && part.Kind == PrivateEmeraldE3LeaseKind.Part &&
           ReferenceEquals(part.Home, slot) && Original(s, part) && InSlot(hook, slot, s) &&
           Prototype(hook, "ArcaneFishingTackleHookOctopus1", s);

    internal bool IsE3OriginalPortion(EntityUid rig, EntityUid portion)
        => TryComp<PrivateEmeraldE3StockComponent>(rig, out var marker) && marker.Scope is { } s &&
           marker.Entry is { Kind: PrivateEmeraldE3LeaseKind.Rod } rod && Original(s, rod) &&
           s.Stock.TryGetValue(portion, out var item) && item.Kind == PrivateEmeraldE3LeaseKind.Portion &&
           Original(s, item) && Prototype(portion, Portion, s) && HardwareIntact(s, item) &&
           (item.State == PrivateEmeraldE3LeaseState.Mounted && rod.Owner != null && ReferenceEquals(item.Owner, rod.Owner) ||
            s.Transfer is { MountRod: { } mount, Take: false } transfer && mount == rig && ReferenceEquals(transfer.Item, item) &&
            MountPreflight(s, transfer));

    private bool ExactHardware(PrivateEmeraldE3LeaseScope s, PrivateEmeraldE3LeaseItem item,
        bool allowActive, bool allowMounted, bool retiring = false, bool pendingDeleted = false)
    {
        if (!Original(s, item) || item.Kind != PrivateEmeraldE3LeaseKind.Rod ||
            !s.Holders.TryGetValue(item.Uid, out var guard) || !TryComp<PrivateEmeraldE3LeaseHolderComponent>(item.Uid, out var live) ||
            !ReferenceEquals(guard, live) || !ReferenceEquals(live.Scope, s) || !s.RodActions.TryGetValue(item.Uid, out var action) ||
            !TryComp<FishingRodComponent>(item.Uid, out var fishing) || !fishing.ExternalCycle ||
            fishing.ThrowLureActionId.Id != "ActionStartFishing" || fishing.PullLureActionId.Id != "ActionStopFishing" ||
            fishing.ThrowLureActionEntity != action.Uid || !TryComp<ActionComponent>(action.Uid, out var actualAction) ||
            !ReferenceEquals(actualAction, action.Action) || actualAction.Container != item.Uid || !InSlot(action.Uid, action.Slot, s) ||
            !TryComp<WorldTargetActionComponent>(action.Uid, out var worldAction) || !ReferenceEquals(worldAction, action.World) ||
            !ReferenceEquals(worldAction.Event, action.Event))
            return false;
        var actions = new HashSet<EntityUid> { action.Uid };
        if (fishing.PullLureActionEntity is { } pull)
        {
            if (!s.PullActions.TryGetValue(item.Uid, out var originalPull) || originalPull.Uid != pull ||
                !TryComp<ActionComponent>(pull, out var pullAction) || !ReferenceEquals(originalPull.Action, pullAction) ||
                pullAction.Container != item.Uid || !InSlot(pull, action.Slot, s) || !actions.Add(pull) ||
                !TryComp<InstantActionComponent>(pull, out var instant) || !ReferenceEquals(instant, originalPull.Instant) ||
                !ReferenceEquals(instant.Event, originalPull.Event))
                return false;
        }
        else if (s.PullActions.ContainsKey(item.Uid))
            return false;
        if (!actions.SetEquals(action.Slot.ContainedEntities) || (!allowActive && fishing.FishingLure != null))
            return false;
        foreach (var (slotId, proto) in Parts)
        {
            if (!guard.Slots.TryGetValue(slotId, out var slot) || !NativeSlot(item.Uid, slot) || slot.ContainedEntities.Count != 1)
                return false;
            var uid = slot.ContainedEntities.Single();
            if (!s.Stock.TryGetValue(uid, out var part) || part.Kind != PrivateEmeraldE3LeaseKind.Part ||
                !ReferenceEquals(part.Home, slot) || !Original(s, part) || !Prototype(uid, proto, s) || !InSlot(uid, slot, s))
                return false;
        }
        if (!guard.Slots.TryGetValue("fishing-accessory", out var accessory) || !NativeSlot(item.Uid, accessory) ||
            accessory.ContainedEntities.Count != 0 || !s.BaitSlots.TryGetValue(item.Uid, out var expected) ||
            !_slots.TryReadSlotState(item.Uid, out var current))
            return false;
        if (pendingDeleted)
        {
            if (current != (expected with { Bait = null, BaitGeneration = unchecked(expected.BaitGeneration + 1) }))
                return false;
        }
        else if (current != expected)
            return false;
        if (current.Bait is not { } bait)
            return true;
        return allowMounted && s.Stock.TryGetValue(bait, out var portion) && portion.Kind == PrivateEmeraldE3LeaseKind.Portion &&
               Original(s, portion) && HardwareIntact(s, portion) && InSlot(bait, current.BaitSlot, s) &&
               (portion.State == PrivateEmeraldE3LeaseState.Mounted && item.Owner != null && ReferenceEquals(portion.Owner, item.Owner) ||
                retiring && portion.State == PrivateEmeraldE3LeaseState.Retired && portion.Owner == null);
    }

    private bool HeldForE3(PrivateEmeraldE3LeaseScope s, PrivateEmeraldE3LeaseAdmission a, PrivateEmeraldE3LeaseItem rod)
        => CurrentOwner(s, a) && rod.State == PrivateEmeraldE3LeaseState.Held && ReferenceEquals(rod.Owner, a) &&
           Original(s, rod) && HomeValid(s, rod) && _hands.IsHolding(a.Actor, rod.Uid) &&
           _hands.TryGetActiveItem(a.Actor, out var active) && active == rod.Uid;

    private bool MountPreflight(PrivateEmeraldE3LeaseScope s, PrivateEmeraldE3LeaseTransfer t)
    {
        if (!ReferenceEquals(s.Transfer, t) || t.MountRod is not { } rig || t.MountBefore is not { } old ||
            s.Casts.ContainsKey(t.Owner.Actor) || !s.Stock.TryGetValue(rig, out var rod) || !HeldForE3(s, t.Owner, rod) ||
            !ExactHardware(s, rod, false, true) || !_slots.TryReadSlotState(rig, out var current) || current != old ||
            !Original(s, t.Item) || !HomeValid(s, t.Item) || !HardwareIntact(s, t.Item) ||
            t.Item.Kind != PrivateEmeraldE3LeaseKind.Portion || !ReferenceEquals(t.Item.Owner, t.Owner) ||
            t.Item.Revision != t.Revision || t.Revision == ulong.MaxValue || !InSlot(t.Item.Uid, t.Source, s) ||
            !NativeSlot(t.Destination.Owner, t.Destination) || t.Destination.ContainedEntities.Count != 0)
            return false;
        return t.Take
            ? t.Item.State == PrivateEmeraldE3LeaseState.Mounted && old.Bait == t.Item.Uid && ReferenceEquals(t.Source, old.BaitSlot) &&
                t.Destination.Owner == t.Owner.Actor && t.Destination.ID == t.Hand
            : t.Item.State == PrivateEmeraldE3LeaseState.Held && old.Bait == null && ReferenceEquals(t.Destination, old.BaitSlot) &&
                t.Source.Owner == t.Owner.Actor && t.Source.ID == t.Hand;
    }

    // Native Verb.CompareTo serializes text/icon identity, not the action closure. Private fixture only:
    // bind the displayed offer to its exact admission, original rod/portion and both actual slot revisions.
    // A replay of an old client verb must not match a newly regenerated action for the same physical UID.
    private static string BaitVerbIdentity(string text, PrivateEmeraldE3LeaseAdmission a, ulong rodRevision,
        ulong portionRevision, FishingBaitSlotState slot)
        => $"{text} [{a.Key:N}:{rodRevision}:{portionRevision}:{slot.BaitGeneration}:{slot.TerminalGeneration}]";

    private void OnBaitVerbs(Entity<PrivateEmeraldE3StockComponent> ent, ref GetVerbsEvent<InteractionVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || ent.Comp.Scope is not { } s ||
            ent.Comp.Entry is not { Kind: PrivateEmeraldE3LeaseKind.Rod } rod || s.Transfer != null ||
            !s.Admissions.TryGetValue(args.User, out var a) || s.Casts.ContainsKey(args.User) ||
            !HeldForE3(s, a, rod) || !ExactHardware(s, rod, false, true) || !_slots.TryReadSlotState(rod.Uid, out var slot))
            return;
        var rodRevision = rod.Revision;
        if (slot.Bait is { } bait && s.Stock.TryGetValue(bait, out var mounted) && _hands.TryGetEmptyHand(a.Actor, out _))
        {
            var revision = mounted.Revision;
            if (!TryPublicOffer(s, a, rod.Uid, bait, 4, revision, rodRevision, slot, out var offer)) return;
            var text = Loc.GetString("fishing-loaner-bait-unload");
            args.Verbs.Add(new InteractionVerb { Text = offer == null ? BaitVerbIdentity(text, a, rodRevision, revision, slot) : text,
                Priority = offer?.Priority ?? 0, IconEntity = GetNetEntity(bait),
                Icon = new SpriteSpecifier.Rsi(new ResPath("/Textures/_Arcane/Objects/Specific/Fishing/small_minnows.rsi"), "portion"),
                DoContactInteraction = false, Act = () => { if (CurrentPublicOffer(s, a, offer)) Mount(s, a, rod, mounted, rodRevision, revision, slot, true); } });
        }
        else if (slot.Bait == null)
        {
            foreach (var uid in _hands.EnumerateHeld(a.Actor))
            {
                if (!s.Stock.TryGetValue(uid, out var portion) || portion.Kind != PrivateEmeraldE3LeaseKind.Portion ||
                    portion.State != PrivateEmeraldE3LeaseState.Held || !ReferenceEquals(portion.Owner, a)) continue;
                var revision = portion.Revision;
                if (!TryPublicOffer(s, a, rod.Uid, uid, 3, revision, rodRevision, slot, out var offer)) continue;
                var text = Loc.GetString("fishing-loaner-bait-load");
                args.Verbs.Add(new InteractionVerb { Text = offer == null ? BaitVerbIdentity(text, a, rodRevision, revision, slot) : text,
                    Priority = offer?.Priority ?? 0, IconEntity = GetNetEntity(uid),
                    Icon = new SpriteSpecifier.Rsi(new ResPath("/Textures/_Arcane/Objects/Specific/Fishing/small_minnows.rsi"), "portion"),
                    DoContactInteraction = false, Act = () => { if (CurrentPublicOffer(s, a, offer)) Mount(s, a, rod, portion, rodRevision, revision, slot, false); } });
            }
        }
    }

    private void Mount(PrivateEmeraldE3LeaseScope s, PrivateEmeraldE3LeaseAdmission a, PrivateEmeraldE3LeaseItem rod,
        PrivateEmeraldE3LeaseItem portion, ulong rodRevision, ulong revision, FishingBaitSlotState slot, bool unload)
    {
        if (s.Transfer != null || rod.Revision != rodRevision || portion.Revision != revision || revision == ulong.MaxValue) return;
        string? hand;
        if (unload ? !_hands.TryGetEmptyHand(a.Actor, out hand) : !_hands.IsHolding(a.Actor, portion.Uid, out hand)) return;
        if (hand == null || !_containers.TryGetContainer(a.Actor, hand, out var handSlot) || handSlot is not ContainerSlot) return;
        var t = new PrivateEmeraldE3LeaseTransfer(portion, a, unload ? slot.BaitSlot : handSlot,
            unload ? handSlot : slot.BaitSlot, hand, unload) { MountRod = rod.Uid, MountBefore = slot };
        s.Transfer = t;
        var committed = false;
        try
        {
            if (!MountPreflight(s, t) || !_blocker.CanInteract(a.Actor, rod.Uid) ||
                (!unload && !_hands.CanDrop(a.Actor, portion.Uid)) || !MountPreflight(s, t)) return;
            var children = unload ? PortionChildren(portion) : null;
            var prior = unload ? EntityManager.GetEntities().ToHashSet() : null;
            var started = _timing.CurTime;
            var success = unload ? _hands.TryPickup(a.Actor, portion.Uid, hand, animate: false) :
                _containers.Insert(portion.Uid, slot.BaitSlot);
            var after = slot with { Bait = unload ? null : portion.Uid, BaitGeneration = unchecked(slot.BaitGeneration + 1) };
            if (!success || !t.Removed || !t.Inserted || !HeldForE3(s, a, rod) || !Original(s, portion) ||
                !InSlot(portion.Uid, t.Destination, s) || t.Source.Contains(portion.Uid) ||
                !_slots.TryReadSlotState(rod.Uid, out var actual) || actual != after ||
                (unload && !ObservePortionPickup(s, t, children!, prior!, started))) return;
            portion.Revision++;
            portion.State = unload ? PrivateEmeraldE3LeaseState.Held : PrivateEmeraldE3LeaseState.Mounted;
            s.BaitSlots[rod.Uid] = after;
            committed = true;
        }
        finally
        {
            if (!committed && (t.Removed || t.Inserted || !InSlot(portion.Uid, t.Source, s))) Retire(portion);
            s.Transfer = null;
        }
    }

    private bool CapturePull(PrivateEmeraldE3LeaseScope s, PrivateEmeraldE3LeaseItem rod, EntityUid actor, EntityUid lure)
    {
        if (!TryComp<FishingRodComponent>(rod.Uid, out var fishing) || fishing.FishingLure != lure ||
            fishing.PullLureActionId.Id != "ActionStopFishing" || fishing.PullLureActionEntity is not { } pull ||
            !Prototype(pull, "ActionStopFishing", s) || !TryComp<ActionComponent>(pull, out var action) || action.Container != rod.Uid ||
            action.AttachedEntity != actor || !TryComp<InstantActionComponent>(pull, out var instant) || instant.Event is not PullFishingLureActionEvent pullEvent ||
            !s.RodActions.TryGetValue(rod.Uid, out var original) || !InSlot(pull, original.Slot, s)) return false;
        return s.PullActions.TryGetValue(rod.Uid, out var known) ? known.Uid == pull && ReferenceEquals(known.Action, action) &&
            ReferenceEquals(known.Instant, instant) && ReferenceEquals(known.Event, pullEvent) :
            s.PullActions.TryAdd(rod.Uid, (pull, action, instant, pullEvent));
    }

    internal bool TryPlanCast(EntityUid actor, EntityUid rig, EntityUid target, FishingFloatRigSnapshot gear,
        out PrivateEmeraldE3CastPlan plan)
    {
        plan = default!;
        if (!TryComp<PrivateEmeraldE3StockComponent>(rig, out var marker) || marker.Scope is not { } s ||
            marker.Entry is not { Kind: PrivateEmeraldE3LeaseKind.Rod } rod || !s.Admissions.TryGetValue(actor, out var a) ||
            s.Transfer != null || !HeldForE3(s, a, rod) || !_slots.TryReadSlotState(rig, out var slot) ||
            slot.Bait is not { } bait || !s.Stock.TryGetValue(bait, out var portion) ||
            portion.State != PrivateEmeraldE3LeaseState.Mounted || !ReferenceEquals(portion.Owner, a) ||
            slot.Terminal != gear.Terminal || !IsE3OriginalHook(rig, gear.Terminal) ||
            !EntityManager.System<FishingRigSystem>().MatchesFloatRig(rig, gear) || !TryComp<FishingRodComponent>(rig, out var fishing) ||
            !TryComp<MapGridComponent>(s.Grid, out var grid) ||
            !s.Waters.Values.Any(w => w.Target && w.Uid == target && CurrentWater(s, w))) return false;
        if (ReferenceEquals(s.Policy, PublicEmeraldPolicy) &&
            (!_publicReceiptGates.TryGetValue(s, out var publicGate) || !RegisteredPublicGate(publicGate) || publicGate.FinalFailed ||
             publicGate.DeliveryPhase == PublicDeliveryPhase.Failed || !EntityManager.System<FishingMapEnvironmentSystem>().TryGetConditions(s.MapId, out _))) return false;
        var w = s.Waters.Values.Single(x => x.Uid == target);
        var stand = _map.TileIndicesFor(s.Grid, grid, Transform(actor).Coordinates);
        if (stand != new Vector2i(s.Policy.StandX, w.Cell.Y) || !CurrentWater(s, w)) return false;
        if (fishing.FishingLure is { } lure && !CapturePull(s, rod, actor, lure)) return false;
        if (!ExactHardware(s, rod, true, true) || !_slots.MatchesUsable(slot) ||
            !HeldForE3(s, a, rod) || !CurrentWater(s, w)) return false;
        plan = new PrivateEmeraldE3CastPlan(s, a, rod, portion, rod.Revision, portion.Revision, slot, w, stand, gear);
        return true;
    }

    internal bool BindCast(PrivateEmeraldE3CastPlan plan, EntityUid lure, uint nonce)
    {
        var s = plan.Scope;
        if (nonce == 0 || s.Casts.ContainsKey(plan.Owner.Actor) || !Here(lure, s) ||
            !TryPlanCast(plan.Owner.Actor, plan.Rod.Uid, plan.Target.Uid, plan.Gear, out var live) || live != plan ||
            !TryComp<FishingLureComponent>(lure, out var component) || !component.ExternalCycle || component.FishingRod != plan.Rod.Uid ||
            component.Fisher != plan.Owner.Actor || !TryComp<FishingRodComponent>(plan.Rod.Uid, out var rod) || rod.FishingLure != lure)
            return false;
        return s.Casts.TryAdd(plan.Owner.Actor, new PrivateEmeraldE3Cast(plan, lure, nonce));
    }

    private bool CurrentCast(PrivateEmeraldE3CastPlan plan, EntityUid lure, uint nonce, out PrivateEmeraldE3Cast cast)
    {
        cast = default!;
        var s = plan.Scope;
        if (!s.Casts.TryGetValue(plan.Owner.Actor, out var c) || c.Plan != plan || c.Lure != lure || c.Nonce != nonce || c.Revoked ||
            !HeldForE3(s, plan.Owner, plan.Rod) || !TryComp<MapGridComponent>(s.Grid, out var grid) ||
            _map.TileIndicesFor(s.Grid, grid, Transform(plan.Owner.Actor).Coordinates) != plan.Stand ||
            plan.Rod.Revision != plan.RodRevision || !CurrentWater(s, plan.Target)) return false;
        cast = c;
        return true;
    }

    private bool CurrentActions(PrivateEmeraldE3CastPlan p, EntityUid? lure)
    {
        if (!TryComp<FishingRodComponent>(p.Rod.Uid, out var rod) || rod.FishingLure != lure ||
            !p.Scope.RodActions.TryGetValue(p.Rod.Uid, out var castAction) ||
            !p.Scope.PullActions.TryGetValue(p.Rod.Uid, out var pull)) return false;
        return lure != null ? castAction.Action.AttachedEntity == null && pull.Action.AttachedEntity == p.Owner.Actor :
            castAction.Action.AttachedEntity == p.Owner.Actor && pull.Action.AttachedEntity == null;
    }

    internal bool CastLive(PrivateEmeraldE3CastPlan plan, EntityUid lure, uint nonce, bool pendingDeleted = false)
    {
        if (!CurrentCast(plan, lure, nonce, out var c) || c.Retired || !Here(lure, plan.Scope) ||
            !ExactHardware(plan.Scope, plan.Rod, true, true, pendingDeleted: pendingDeleted) || !CurrentActions(plan, lure) ||
            !TryComp<FishingRodComponent>(plan.Rod.Uid, out var rod) || rod.FishingLure != lure ||
            !TryComp<FishingLureComponent>(lure, out var actual) || actual.Fisher != plan.Owner.Actor ||
            actual.FishingRod != plan.Rod.Uid || actual.AttachedEntity != null || !actual.ExternalCycle) return false;
        if (pendingDeleted)
            return c.Pending && c.Removed && Deleted(plan.Portion.Uid) && plan.Portion.State == PrivateEmeraldE3LeaseState.SpendPending &&
                plan.Portion.Revision == plan.PortionRevision && ReferenceEquals(plan.Portion.Owner, plan.Owner);
        if (c.Spent)
            return Deleted(plan.Portion.Uid) && plan.Portion.State == PrivateEmeraldE3LeaseState.Spent &&
                plan.Portion.Revision == plan.PortionRevision + 1;
        return !c.Pending && plan.Portion.State == PrivateEmeraldE3LeaseState.Mounted && plan.Portion.Revision == plan.PortionRevision &&
            Original(plan.Scope, plan.Portion) && _slots.MatchesUsable(plan.Slot);
    }

    internal bool CastWater(PrivateEmeraldE3CastPlan plan, EntityUid lure, uint nonce, Vector2i cell,
        EntityUid water, FishingSpotComponent spot, bool settlement)
    {
        if (!CurrentCast(plan, lure, nonce, out var c) || !plan.Scope.Waters.TryGetValue(cell, out var original) ||
            original.Uid != water || !ReferenceEquals(original.Spot, spot) || !CurrentWater(plan.Scope, original)) return false;
        return settlement || !c.Spent ? ReferenceEquals(original, plan.Target) : true;
    }

    internal bool BeginDebit(PrivateEmeraldE3CastPlan plan, EntityUid lure, uint nonce, EntProtoId selected)
    {
        if (!plan.Scope.Policy.Species.Contains(selected.Id) || !CastLive(plan, lure, nonce) || !CurrentCast(plan, lure, nonce, out var c) ||
            c.Pending || c.Spent || c.Selected != null || plan.Portion.Revision == ulong.MaxValue) return false;
        c.Selected = selected;
        c.Pending = true;
        plan.Portion.State = PrivateEmeraldE3LeaseState.SpendPending;
        return true;
    }

    private bool PermitsSpendRemoval(PrivateEmeraldE3LeaseScope? s, EntityUid uid, BaseContainer source)
        => s != null && s.Casts.Values.Any(c => c.Pending && !c.Removed && !c.Revoked && c.Plan.Portion.Uid == uid &&
            ReferenceEquals(c.Plan.Slot.BaitSlot, source) && c.Plan.Portion.State == PrivateEmeraldE3LeaseState.SpendPending &&
            TerminatingOrDeleted(uid) && !Deleted(uid));

    private bool ObserveSpendRemoval(PrivateEmeraldE3LeaseScope s, EntityUid uid, BaseContainer source)
    {
        var c = s.Casts.Values.FirstOrDefault(c => c.Pending && !c.Removed && c.Plan.Portion.Uid == uid &&
            ReferenceEquals(c.Plan.Slot.BaitSlot, source));
        if (c == null || !TerminatingOrDeleted(uid)) return false;
        c.Removed = true;
        return true;
    }

    internal bool ConfirmDebit(PrivateEmeraldE3CastPlan p, EntityUid lure, uint nonce)
    {
        if (!CastLive(p, lure, nonce, pendingDeleted: true) || !CurrentCast(p, lure, nonce, out var c) ||
            !_slots.TryReadSlotState(p.Rod.Uid, out var actual) || actual != (p.Slot with { Bait = null, BaitGeneration = unchecked(p.Slot.BaitGeneration + 1) })) return false;
        p.Scope.BaitSlots[p.Rod.Uid] = actual;
        p.Portion.State = PrivateEmeraldE3LeaseState.Spent;
        p.Portion.Revision++;
        c.Pending = false;
        c.Spent = true;
        return true;
    }

    internal void RetireCast(PrivateEmeraldE3CastPlan p, EntityUid lure, uint nonce)
    {
        if (!p.Scope.Casts.TryGetValue(p.Owner.Actor, out var c) || c.Plan != p || c.Lure != lure || c.Nonce != nonce) return;
        p.Scope.Casts.Remove(p.Owner.Actor);
        if (c.Pending)
        {
            // No rollback or clone. A failed native debit removes this original from usable stock.
            if (Deleted(p.Portion.Uid))
            {
                p.Portion.State = PrivateEmeraldE3LeaseState.Spent;
                if (p.Portion.Revision < ulong.MaxValue) p.Portion.Revision++;
            }
            else Retire(p.Portion);
        }
        c.Revoked = true;
    }

    internal bool RetireForLanding(PrivateEmeraldE3CastPlan p, EntityUid lure, uint nonce, EntProtoId fish)
    {
        if (!CastLive(p, lure, nonce) || !CurrentCast(p, lure, nonce, out var c) || c.Pending || !c.Spent || c.Selected != fish) return false;
        c.Retired = true;
        return true;
    }

    internal bool MayFinalize(PrivateEmeraldE3CastPlan p, EntityUid lure, uint nonce, EntProtoId fish)
        => CurrentCast(p, lure, nonce, out var c) && c.Retired && !c.Pending && c.Spent && c.Selected == fish &&
           p.Scope.Policy.Species.Contains(fish.Id) && Deleted(p.Portion.Uid) && p.Portion.State == PrivateEmeraldE3LeaseState.Spent &&
           p.Portion.Revision == p.PortionRevision + 1 && ExactHardware(p.Scope, p.Rod, true, false) &&
           EntityManager.System<FishingRigSystem>().MatchesFloatRig(p.Rod.Uid, p.Gear) &&
           TryComp<FishingRodComponent>(p.Rod.Uid, out var rod) && (rod.FishingLure == lure || rod.FishingLure == null) && CurrentActions(p, rod.FishingLure);

    internal bool CommitFinal(PrivateEmeraldE3CastPlan p, EntityUid lure, uint nonce, EntProtoId species, EntityUid fish)
    {
        var s = p.Scope;
        if (!MayFinalize(p, lure, nonce, species) || !TryComp<FishingRodComponent>(p.Rod.Uid, out var rod) || rod.FishingLure != null ||
            !Here(fish, s) || !Prototype(fish, species.Id, s) || !HasComp<FishComponent>(fish) || !HasComp<ItemComponent>(fish) ||
            _containers.TryGetContainingContainer(fish, out _) || HasComp<PrivateEmeraldE3FishComponent>(fish) ||
            s.Final.ContainsKey(fish) || s.Final.Values.Any(f => f.Portion == p.Portion.Uid || f.Lure == lure || f.Nonce == nonce)) return false;
        var marker = AddComp<PrivateEmeraldE3FishComponent>(fish);
        marker.Scope = s;
        _meta.AddFlag(fish, MetaDataFlags.ExtraTransformEvents);
        if (!MayFinalize(p, lure, nonce, species) || !Here(fish, s) || !Prototype(fish, species.Id, s) ||
            !HasComp<FishComponent>(fish) || !HasComp<ItemComponent>(fish) || !TryComp<PrivateEmeraldE3FishComponent>(fish, out var actual) ||
            !ReferenceEquals(marker, actual) || !ReferenceEquals(actual.Scope, s) || _containers.TryGetContainingContainer(fish, out _) ||
            !s.Final.TryAdd(fish, new PrivateEmeraldE3FinalCatch(s.Generation, p.Owner.Key, p.Owner.Actor, p.Rod.Uid,
                p.Portion.Uid, lure, nonce, fish, species))) return false;
        return true;
    }

    internal void CompletePrivateCache(PrivateEmeraldE3CastPlan p)
    {
        var s = p.Scope;
        // Separate checkpoint after the exact physical final receipt. No generic reward or retry.
        if (s.Final.Count != 5 || s.CacheAttempted) return;
        s.CacheAttempted = true;
        s.CacheFailed = true;
        if (!Running(s) || !CurrentOwner(s, p.Owner) || !CurrentCacheAnchor(s)) return;
        try
        {
            s.Cache = Spawn(s.Policy.CachePrototype, new EntityCoordinates(s.Grid, s.Policy.CacheCenter));
            s.CacheFailed = s.Cache is not { } cache || !Running(s) || !Here(cache, s) || !CurrentCacheAnchor(s) ||
                !HasComp<PrivateEmeraldE3CacheComponent>(cache) || !Transform(cache).Anchored ||
                Transform(cache).Coordinates != new EntityCoordinates(s.Grid, s.Policy.CacheCenter) ||
                HasComp<ItemComponent>(cache) || HasComp<StorageComponent>(cache) || HasComp<EntityStorageComponent>(cache) ||
                HasComp<BitrunningObjectiveCargoComponent>(cache) || HasComp<ContainerManagerComponent>(cache) ||
                HasComp<Content.Shared.Construction.Components.AnchorableComponent>(cache) ||
                HasComp<Content.Server.Construction.Components.ConstructionComponent>(cache);
        }
        catch (Exception ex)
        {
            // A cache is a separate private proof, never a reason to refund or replay a final fish.
            Log.Error($"Private E3 cache failed after final catch: {ex}");
            s.CacheFailed = true;
        }
        finally
        {
            if (s.CacheFailed && s.Cache is { } invalid && Live(invalid)) QueueDel(invalid);
        }
    }

    private void OnFishMoved(Entity<PrivateEmeraldE3FishComponent> ent, ref MapUidChangedEvent args)
    {
        if (ent.Comp.Scope is { } s && args.OldMap == s.Map && args.NewMap != s.Map) QueueDel(ent.Owner);
    }
    private void OnFishGridMoved(Entity<PrivateEmeraldE3FishComponent> ent, ref GridUidChangedEvent args)
    {
        if (ent.Comp.Scope is { } s && args.OldGrid == s.Grid && args.NewGrid != s.Grid) QueueDel(ent.Owner);
    }
    private void OnFishFlags(Entity<PrivateEmeraldE3FishComponent> ent, ref MetaFlagRemoveAttemptEvent args)
    {
        if ((args.ToRemove & MetaDataFlags.ExtraTransformEvents) != 0 && ent.Comp.LifeStage <= ComponentLifeStage.Running)
            args.ToRemove &= ~MetaDataFlags.ExtraTransformEvents;
    }

    // Observation only: no caller can manufacture a receipt or change finite stock through this API.
    internal bool TryReadE3Progress(EntityUid server, out int caught, out int spent, out EntityUid? cache, out bool cacheFailed)
    {
        caught = spent = 0; cache = null; cacheFailed = false;
        if (!_scopes.TryGetValue(server, out var s) || !Running(s)) return false;
        caught = Math.Min(5, s.Final.Count);
        spent = s.Stock.Values.Count(p => p.Kind == PrivateEmeraldE3LeaseKind.Portion && p.State == PrivateEmeraldE3LeaseState.Spent);
        cache = s.Cache; cacheFailed = s.CacheFailed || s.CacheAttempted && (cache is not { } native || !Here(native, s));
        return true;
    }

    internal bool TryReadE3Final(EntityUid server, out PrivateEmeraldE3FinalCatch[] final)
    {
        final = [];
        if (!_scopes.TryGetValue(server, out var s) || !Running(s)) return false;
        final = s.Final.Values.ToArray();
        return true;
    }

    internal bool TryReadE3PortionLedger(EntityUid server, out PrivateEmeraldE3LeaseItemSnapshot[] portions)
    {
        portions = [];
        if (!_scopes.TryGetValue(server, out var s) || !Running(s)) return false;
        portions = s.Stock.Values.Where(v => v.Kind == PrivateEmeraldE3LeaseKind.Portion)
            .Select(v => new PrivateEmeraldE3LeaseItemSnapshot(s.Generation, v.Uid, v.Home.Owner, v.Home.ID,
                v.Revision, v.State, v.Owner?.Actor, v.Owner?.Key)).ToArray();
        return portions.Length == 12;
    }
}
