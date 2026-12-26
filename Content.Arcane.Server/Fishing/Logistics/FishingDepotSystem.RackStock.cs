using Content.Arcane.Shared.Fishing.Logistics;
using Content.Shared.Hands;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Player;

namespace Content.Arcane.Server.Fishing.Logistics;

public sealed partial class FishingDepotSystem
{
    /// <summary>A private rack row. Item handles identify original entities; quantities never merge different stacks.</summary>
    public readonly record struct RackStockRow(EntityUid Item, FishingDepotKind Kind, int Count, bool Reserved);
    public readonly record struct RackStockView(FishingDepotResult Status, ulong Generation, RackStockRow[] Rows);

    private sealed record RackTake(
        EntityUid Actor, ICommonSession Session, EntityUid Rack, EntityUid Item, ulong Generation,
        BaseContainer Source, string HandId, BaseContainer Destination,
        EntityCoordinates ActorAt, EntityCoordinates RackAt, MapCoordinates ActorMap, MapCoordinates RackMap,
        Func<bool>? ViewerCurrent)
    {
        public bool CheckingAccess;
        public bool BeforePickup;
        public bool AtBoundary;
        public FishingDepotResult? Refusal;
    }

    private RackTake? _rackTake;

    private void InitializeRackStock()
    {
        SubscribeLocalEvent<FishingRackPickupGuardComponent, BeforeGettingEquippedHandEvent>(OnRackBeforePickup);
        SubscribeLocalEvent<FishingRackPickupGuardComponent, ContainerGettingInsertedAttemptEvent>(OnRackHandInsert);
        SubscribeLocalEvent<FishingRackPickupGuardComponent, ContainerGettingRemovedAttemptEvent>(OnRackSourceRemove);
    }

    /// <summary>
    /// Reads the anchored rack itself, without requiring a linked or powered bench.
    /// The output bin and children of stored rigs are not loose stock.
    /// </summary>
    public RackStockView GetRackStock(EntityUid actor, EntityUid rack)
    {
        if (_moving || GetSession(actor) is not { } session || !CanUseRack(actor, rack) ||
            !ReferenceEquals(GetSession(actor), session) || !TryGetStock(rack, out var rods, out var stock))
        {
            return new(FishingDepotResult.Unavailable, 0, []);
        }

        var rows = new List<RackStockRow>(rods.ContainedEntities.Count + stock.ContainedEntities.Count);
        Add(rods, true);
        Add(stock, false);
        return new(FishingDepotResult.Success, InventoryGeneration(rack), rows.ToArray());

        void Add(BaseContainer container, bool rodMount)
        {
            foreach (var item in container.ContainedEntities)
            {
                if (Classify(item) is not { } kind || (kind == FishingDepotKind.Rod) != rodMount ||
                    !StationRackAcceptsItem(rack, item))
                    continue;

                var count = Count(item);
                if (count > 0)
                    rows.Add(new(item, kind, count, _reservations.ContainsKey(item)));
            }
        }
    }

    /// <summary>
    /// Takes exactly the selected, unreserved row using native pickup. The observed revision becomes
    /// stale on every stock mutation, including putting the same original item back.
    /// </summary>
    /// <remarks>
    /// Native pickup invokes cancelable hand callbacks before it inserts the original item. A short-lived
    /// guard rechecks its actual source and selected hand at those boundaries. Other pickup operations
    /// never obtain access through this guard, and a legitimate external move is not reversed.
    /// </remarks>
    public FishingDepotResult TakeRackStock(EntityUid actor, EntityUid rack, EntityUid expected, ulong generation,
        Func<bool>? viewerCurrent = null)
    {
        if (_moving || viewerCurrent?.Invoke() == false || GetSession(actor) is not { } session)
            return FishingDepotResult.Unavailable;

        // Lock before the first interaction callback, not just before the hand call.
        _moving = true;
        try
        {
            if (!CanUseRack(actor, rack) || !ReferenceEquals(GetSession(actor), session) || viewerCurrent?.Invoke() == false)
                return FishingDepotResult.Unavailable;

            var validation = CheckRackRow(rack, expected, generation, out var source);
            if (validation != FishingDepotResult.Success)
                return validation;

            if (!_hands.TryGetEmptyHand(actor, out var handId) ||
                !_containers.TryGetContainer(actor, handId, out var destination))
            {
                return FishingDepotResult.NoFreeHand;
            }

            if (!_actions.CanInteract(actor, expected) || !CanUseRack(actor, rack) ||
                !ReferenceEquals(GetSession(actor), session))
            {
                return FishingDepotResult.Unavailable;
            }

            // Capture an exact hand and physical source, never a later same-named replacement container.
            var take = new RackTake(actor, session, rack, expected, generation, source, handId, destination,
                Transform(actor).Coordinates, Transform(rack).Coordinates,
                _transform.GetMapCoordinates(actor), _transform.GetMapCoordinates(rack), viewerCurrent);
            validation = CheckRackTake(take);
            if (validation != FishingDepotResult.Success)
                return validation;

            if (HasComp<FishingRackPickupGuardComponent>(expected))
                return FishingDepotResult.TransferFailed;

            _rackTake = take;
            try
            {
                AddComp<FishingRackPickupGuardComponent>(expected);
                validation = CheckRackTake(take);
                if (validation != FishingDepotResult.Success)
                    return validation;

                // Pin the chosen hand even if a callback changes the actor's active-hand selection.
                if (_hands.TryPickup(actor, expected, handId, animate: false) &&
                    _hands.IsHolding(actor, expected) && destination.Contains(expected) &&
                    _containers.TryGetContainingContainer(expected, out var actualDestination) &&
                    ReferenceEquals(actualDestination, destination) && !source.Contains(expected) &&
                    ReferenceEquals(GetSession(actor), session))
                {
                    return FishingDepotResult.Success;
                }

                validation = CheckRackTake(take);
                return take.Refusal ?? (validation == FishingDepotResult.Success
                    ? FishingDepotResult.TransferFailed
                    : validation);
            }
            finally
            {
                _rackTake = null;
                if (!TerminatingOrDeleted(expected) && HasComp<FishingRackPickupGuardComponent>(expected))
                    RemComp<FishingRackPickupGuardComponent>(expected);
            }
        }
        finally
        {
            _moving = false;
        }
    }

    private FishingDepotResult CheckRackRow(EntityUid rack, EntityUid item, ulong generation, out BaseContainer source)
    {
        source = default!;
        if (generation == 0 || !Alive(item) || !TryGetStock(rack, out var rods, out var stock) ||
            InventoryGeneration(rack) != generation || Classify(item) is not { } kind || Count(item) <= 0 ||
            !StationRackAcceptsItem(rack, item))
        {
            return FishingDepotResult.Stale;
        }

        source = kind == FishingDepotKind.Rod ? rods : stock;
        if (!source.Contains(item) || !_containers.TryGetContainingContainer(item, out var current) ||
            !ReferenceEquals(source, current))
        {
            return FishingDepotResult.Stale;
        }

        return _reservations.ContainsKey(item) ? FishingDepotResult.Reserved : FishingDepotResult.Success;
    }

    // No action/interaction events here. The exact live identities and locations must be checked
    // after any callbacks, without dispatching more callbacks between these checks and insertion.
    private FishingDepotResult CheckRackTake(RackTake take)
    {
        if (take.ViewerCurrent?.Invoke() == false || !ReferenceEquals(GetSession(take.Actor), take.Session) || !Alive(take.Rack) ||
            !HasComp<FishingTackleDepotComponent>(take.Rack) || !StationRackAllows(take.Rack, take.Actor) ||
            !Transform(take.Rack).Anchored ||
            !_actions.CanComplexInteract(take.Actor) ||
            Transform(take.Actor).Coordinates != take.ActorAt || Transform(take.Rack).Coordinates != take.RackAt ||
            _transform.GetMapCoordinates(take.Actor) != take.ActorMap || _transform.GetMapCoordinates(take.Rack) != take.RackMap)
        {
            return FishingDepotResult.Unavailable;
        }

        var validation = CheckRackRow(take.Rack, take.Item, take.Generation, out var source);
        if (validation != FishingDepotResult.Success)
            return validation;
        if (!ReferenceEquals(source, take.Source))
            return FishingDepotResult.Stale;

        if (!_hands.TryGetHand(take.Actor, take.HandId, out _) ||
            !_containers.TryGetContainer(take.Actor, take.HandId, out var target) ||
            !ReferenceEquals(target, take.Destination) || target.ContainedEntities.Count != 0)
        {
            return FishingDepotResult.NoFreeHand;
        }

        return FishingDepotResult.Success;
    }

    private void OnRackBeforePickup(Entity<FishingRackPickupGuardComponent> item, ref BeforeGettingEquippedHandEvent args)
    {
        if (_rackTake is not { } take || take.Item != item.Owner || take.Actor != args.User || args.Cancelled)
            return;

        if (take.CheckingAccess)
        {
            args.Cancelled = true;
            return;
        }

        // The user-side BeforeEquippingHandEvent has already run. Re-evaluate authorization
        // before the actual Native DoPickup, then verify the source after those access callbacks.
        take.CheckingAccess = true;
        try
        {
            var validation = CheckRackTake(take);
            if (validation == FishingDepotResult.Success)
            {
                validation = CanUseRack(take.Actor, take.Rack) && Alive(take.Item) &&
                    _actions.CanInteract(take.Actor, take.Item)
                    ? CheckRackTake(take)
                    : FishingDepotResult.Unavailable;
            }

            if (validation != FishingDepotResult.Success)
            {
                take.Refusal = validation;
                args.Cancelled = true;
                return;
            }

            take.BeforePickup = true;
        }
        finally
        {
            take.CheckingAccess = false;
        }
    }

    private void OnRackHandInsert(Entity<FishingRackPickupGuardComponent> item, ref ContainerGettingInsertedAttemptEvent args)
    {
        if (_rackTake is not { } take || take.Item != item.Owner || args.Container.Owner != take.Actor ||
            args.Container.ID != take.HandId || args.Cancelled)
        {
            return;
        }

        // Native pickup calls CanInsert both during preflight and just before its actual move.
        // Another system may legitimately move the item elsewhere during preflight; don't steal it back.
        var validation = take.CheckingAccess ? FishingDepotResult.Unavailable : CheckRackTake(take);
        if (validation == FishingDepotResult.Success && !ReferenceEquals(args.Container, take.Destination))
            validation = FishingDepotResult.NoFreeHand;
        if (validation != FishingDepotResult.Success)
        {
            take.Refusal = validation;
            args.Cancel();
            return;
        }

        if (take.BeforePickup)
            take.AtBoundary = true;
    }

    private void OnRackSourceRemove(Entity<FishingRackPickupGuardComponent> item, ref ContainerGettingRemovedAttemptEvent args)
    {
        if (_rackTake is not { AtBoundary: true } take || take.Item != item.Owner || args.Cancelled)
            return;

        // For the committed destination insertion, the native container then checks actual
        // removal. The source must still be the same current rack container at this boundary.
        var validation = CheckRackTake(take);
        if (validation == FishingDepotResult.Success && !ReferenceEquals(args.Container, take.Source))
            validation = FishingDepotResult.Stale;
        if (validation != FishingDepotResult.Success)
        {
            take.Refusal = validation;
            args.Cancel();
        }
    }

    private bool CanUseRack(EntityUid actor, EntityUid rack)
        => GetSession(actor) != null && CanReach(actor, rack) &&
           HasComp<FishingTackleDepotComponent>(rack) && StationRackAllows(rack, actor) && Transform(rack).Anchored;
}
