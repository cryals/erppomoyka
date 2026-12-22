using System.Linq;
using Content.Arcane.Server.Fishing.Workbench;
using Content.Arcane.Shared.Fishing;
using Content.Arcane.Shared.Fishing.Logistics;
using Content.Arcane.Shared.Fishing.Workbench;
using Content.Goobstation.Shared.Fishing.Components;
using Content.Server.Power.Components;
using Content.Server.Power.EntitySystems;
using Content.Shared.ActionBlocker;
using Content.Shared.DeviceLinking;
using Content.Shared.DeviceLinking.Events;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Item;
using Content.Shared.Materials;
using Content.Shared.Stacks;
using Content.Shared.Wires;
using Robust.Shared.Containers;
using Robust.Shared.Enums;
using Robust.Shared.Player;

namespace Content.Arcane.Server.Fishing.Logistics;

public sealed partial class FishingDepotSystem : EntitySystem
{
    public const string RodsContainer = "fishing-depot-rods";
    public const string StockContainer = "fishing-depot-stock";
    public const string OutputContainer = "fishing-depot-output";
    public const string SourcePort = "FishingTackleDepotRequest";
    public const string SinkPort = "FishingTackleDepotStock";

    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedDeviceLinkSystem _links = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private ActionBlockerSystem _actions = default!;
    [Dependency] private FishingWorkbenchSystem _bench = default!;
    [Dependency] private SharedWiresSystem _wires = default!;
    [Dependency] private PowerReceiverSystem _power = default!;

    // Server simulation is single-threaded, but engine hand/container events may re-enter.
    private bool _moving;
    // Allocator only: a storage change invalidates that depot, not every issued token.
    private ulong _nextInventoryGeneration;
    private ulong _nextDraft;

    public override void Initialize()
    {
        SubscribeLocalEvent<FishingTackleDepotComponent, InteractUsingEvent>(OnIntake);
        SubscribeLocalEvent<FishingDepotBenchComponent, PortDisconnectedEvent>(OnLinkLost);
        SubscribeLocalEvent<FishingDepotBenchComponent, EntityTerminatingEvent>(OnBenchTerminating);
        SubscribeLocalEvent<FishingTackleDepotComponent, EntityTerminatingEvent>(OnDepotTerminating);
        SubscribeLocalEvent<PlayerDetachedEvent>(OnPlayerDetached);
        SubscribeLocalEvent<FishingTackleDepotComponent, EntInsertedIntoContainerMessage>(OnStockInserted);
        SubscribeLocalEvent<FishingTackleDepotComponent, EntRemovedFromContainerMessage>(OnStockRemoved);
        SubscribeLocalEvent<StackComponent, StackCountChangedEvent>(OnStockCountChanged);
    }

    private void OnIntake(Entity<FishingTackleDepotComponent> depot, ref InteractUsingEvent args)
    {
        // Leave the native multitool interaction alone.
        if (!args.Handled && Classify(args.Used) != null)
            args.Handled = TryDeposit(args.User, depot.Owner, args.Used) == FishingDepotResult.Success;
    }

    private void OnStockInserted(Entity<FishingTackleDepotComponent> depot, ref EntInsertedIntoContainerMessage args)
    {
        if (args.Container.ID is RodsContainer or StockContainer)
            TouchInventory(depot.Owner);
    }

    private void OnStockRemoved(Entity<FishingTackleDepotComponent> depot, ref EntRemovedFromContainerMessage args)
    {
        if (args.Container.ID is RodsContainer or StockContainer)
            TouchInventory(depot.Owner);
    }

    private void OnStockCountChanged(EntityUid uid, StackComponent component, StackCountChangedEvent args)
    {
        if (args.OldCount != args.NewCount && _containers.TryGetContainingContainer(uid, out var container) &&
            container.ID is RodsContainer or StockContainer)
        {
            TouchInventory(container.Owner);
        }
    }

    private ulong InventoryGeneration(EntityUid depot)
    {
        var stock = Comp<FishingTackleDepotComponent>(depot);
        if (stock.InventoryGeneration == 0)
            stock.InventoryGeneration = checked(++_nextInventoryGeneration);
        return stock.InventoryGeneration;
    }

    private void TouchInventory(EntityUid depot)
    {
        if (TryComp<FishingTackleDepotComponent>(depot, out var stock))
            stock.InventoryGeneration = checked(++_nextInventoryGeneration);
    }

    private void OnLinkLost(Entity<FishingDepotBenchComponent> assembly, ref PortDisconnectedEvent args)
    {
        if (args.Port != SourcePort || args.RemovedPortUid is not { } depot)
            return;

        // Invalidate observations of the disconnected depot even if this bench later relinks to it.
        TouchInventory(depot);
        foreach (var draft in _drafts.Values.Where(x => x.Bench == assembly.Owner && x.Depot == depot).ToArray())
            CloseDraft(draft);
    }

    private void OnPlayerDetached(PlayerDetachedEvent args)
    {
        if (_drafts.TryGetValue(args.Entity, out var draft) && ReferenceEquals(draft.Session, args.Player))
            CloseDraft(draft);
    }

    private void OnBenchTerminating(Entity<FishingDepotBenchComponent> assembly, ref EntityTerminatingEvent args)
    {
        foreach (var draft in _drafts.Values.Where(x => x.Bench == assembly.Owner).ToArray())
            CloseDraft(draft);

        SpillBeforeDeletion(assembly.Owner, OutputContainer);
    }

    private void OnDepotTerminating(Entity<FishingTackleDepotComponent> depot, ref EntityTerminatingEvent args)
    {
        foreach (var draft in _drafts.Values.Where(x => x.Depot == depot.Owner).ToArray())
            CloseDraft(draft);

        SpillBeforeDeletion(depot.Owner, RodsContainer);
        SpillBeforeDeletion(depot.Owner, StockContainer);
    }

    // EntityTerminatingEvent runs before its children are recursively flagged. Whole-map
    // deletion intentionally leaves the engine to remove the complete map graph.
    private void SpillBeforeDeletion(EntityUid owner, string slot)
    {
        var at = Transform(owner).Coordinates;
        if (!Alive(at.EntityId) || !_containers.TryGetContainer(owner, slot, out var container))
            return;

        foreach (var item in container.ContainedEntities.ToArray())
        {
            if (Alive(item))
                _containers.Remove(item, container, force: true, destination: at);
        }
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        foreach (var draft in _drafts.Values.ToArray())
        {
            if (!ReferenceEquals(GetSession(draft.Actor), draft.Session) || !CanOperate(draft.Actor, draft.Bench) ||
                ResolveDepot(draft.Bench, out var depot) != FishingDepotResult.Success || depot != draft.Depot ||
                !TryGetStock(draft.Depot, out var rods, out var stock) || !Unchanged(draft, rods, stock))
            {
                CloseDraft(draft);
            }
        }
    }

    /// <summary>Deposits the actual held item. Doesn't digest stacks or accept ordinary silo materials.</summary>
    public FishingDepotResult TryDeposit(EntityUid actor, EntityUid depot, EntityUid item)
    {
        if (_moving || !CanReach(actor, depot) || !Transform(depot).Anchored ||
            !TryComp<FishingTackleDepotComponent>(depot, out var device) ||
            !TryGetStock(depot, out var rods, out var stock))
        {
            return FishingDepotResult.Unavailable;
        }

        if (Classify(item) is not { } kind || !Alive(item) || !_hands.IsHolding(actor, item))
            return FishingDepotResult.InvalidItem;

        if (rods.ContainedEntities.Count + stock.ContainedEntities.Count >= device.Capacity)
            return FishingDepotResult.Full;

        var target = kind == FishingDepotKind.Rod ? rods : stock;
        _moving = true;
        try
        {
            if (!_containers.CanInsert(item, target) || !Alive(depot) || !Alive(item) ||
                !_hands.TryDrop(actor, item, doDropInteraction: false, playSound: false))
            {
                return FishingDepotResult.TransferFailed;
            }

            if (Alive(item) && !_containers.TryGetContainingContainer(item, out _) &&
                Alive(depot) && CanReach(actor, depot) && Transform(depot).Anchored &&
                TryGetStock(depot, out var currentRods, out var currentStock) &&
                ReferenceEquals(target, kind == FishingDepotKind.Rod ? currentRods : currentStock) &&
                _containers.Insert(item, target))
            {
                return FishingDepotResult.Success;
            }

            // Do not reclaim an entity another system already accepted during a hand callback.
            if (Alive(actor) && Alive(item) && !_containers.TryGetContainingContainer(item, out _))
                _hands.TryPickupAnyHand(actor, item, animate: false);

            return FishingDepotResult.TransferFailed;
        }
        finally
        {
            _moving = false;
        }
    }

    private FishingDepotKind? Classify(EntityUid item)
    {
        if (!Alive(item) || !HasComp<ItemComponent>(item))
            return null;

        if (HasComp<FishingRigComponent>(item))
            return BusyRod(item) ? null : FishingDepotKind.Rod;

        if (HasComp<FishingRodBodyComponent>(item) || HasComp<FishingTackleComponent>(item))
            return FishingDepotKind.Part;

        // A raw station material already belongs to MaterialStorage / OreSilo, never both.
        if (HasComp<MaterialComponent>(item) || !TryComp<FishingDepotIngredientComponent>(item, out var special))
            return null;

        return special.Kind is FishingDepotKind.Bait or FishingDepotKind.Ingredient ? special.Kind : null;
    }

    private bool Alive(EntityUid entity) => !TerminatingOrDeleted(entity) && !EntityManager.IsQueuedForDeletion(entity);
    private bool BusyRod(EntityUid entity) => TryComp<FishingRodComponent>(entity, out var rod) && rod.FishingLure != null;

    private ICommonSession? GetSession(EntityUid actor)
        => Alive(actor) && TryComp<ActorComponent>(actor, out var owner) &&
           owner.PlayerSession.AttachedEntity == actor &&
           owner.PlayerSession.Status is SessionStatus.Connected or SessionStatus.InGame
            ? owner.PlayerSession
            : null;

    private bool CanReach(EntityUid actor, EntityUid device)
        => Alive(actor) && Alive(device) && _actions.CanInteract(actor, device) &&
           _actions.CanComplexInteract(actor) && _interaction.IsAccessible(actor, device) &&
           _interaction.InRangeUnobstructed(actor, device);

    private bool CanOperate(EntityUid actor, EntityUid bench)
        => CanReach(actor, bench) && GetSession(actor) != null &&
           HasComp<FishingDepotBenchComponent>(bench) && HasComp<FishingWorkbenchComponent>(bench) &&
           Transform(bench).Anchored && TryComp<ApcPowerReceiverComponent>(bench, out var receiver) &&
           _power.IsPowered(bench, receiver) && !_wires.IsPanelOpen(bench) && _bench.GetInstalledTier(bench) >= 1;

    private FishingDepotResult ResolveDepot(EntityUid bench, out EntityUid depot)
    {
        depot = default;
        if (!TryComp<DeviceLinkSourceComponent>(bench, out var source))
            return FishingDepotResult.MissingLink;

        var links = _links.GetLinkedSinks((bench, source), SourcePort);
        if (links.Count != 1)
            return links.Count > 1 ? FishingDepotResult.AmbiguousLink : FishingDepotResult.MissingLink;

        depot = links.Single();
        if (!Alive(depot) || !HasComp<FishingTackleDepotComponent>(depot) || !Transform(depot).Anchored ||
            Transform(bench).GridUid is not { } grid || Transform(depot).GridUid != grid ||
            !float.IsFinite(source.Range) || source.Range <= 0 ||
            !_transform.GetMapCoordinates(bench).InRange(_transform.GetMapCoordinates(depot), source.Range) ||
            !_links.GetLinks(bench, depot, source).Contains((SourcePort, SinkPort)))
        {
            return FishingDepotResult.MissingLink;
        }

        return FishingDepotResult.Success;
    }

    private bool TryGetStock(EntityUid depot, out BaseContainer rods, out BaseContainer stock)
    {
        rods = stock = default!;
        if (!Alive(depot) || !_containers.TryGetContainer(depot, RodsContainer, out var r) ||
            !_containers.TryGetContainer(depot, StockContainer, out var s) || r is not Container || s is not Container)
        {
            return false;
        }

        rods = r;
        stock = s;
        return true;
    }

    private bool TryGetOutput(EntityUid bench, out ContainerSlot output)
    {
        output = default!;
        if (!Alive(bench) || !_containers.TryGetContainer(bench, OutputContainer, out var bin) ||
            bin is not ContainerSlot slot)
        {
            return false;
        }

        output = slot;
        return true;
    }

    private int Count(EntityUid item) => TryComp<StackComponent>(item, out var stack) ? stack.Count : 1;
}
