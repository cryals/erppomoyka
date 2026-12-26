using System.Numerics;
using Content.Arcane.Shared.Fishing.Logistics;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Player;

namespace Content.Arcane.Server.Fishing.Logistics;

public sealed partial class FishingDepotSystem
{
    private sealed record RackDeposit(EntityUid Actor, ICommonSession? Session, EntityUid Depot, EntityUid Item,
        FishingDepotKind Kind, ulong Generation, string Hand, BaseContainer Source, BaseContainer Target,
        EntityCoordinates ActorAt, EntityCoordinates DepotAt, MapCoordinates ActorMap, MapCoordinates DepotMap,
        Func<bool>? ViewerCurrent)
    {
        public bool AfterDrop;
        public FishingDepotResult? Refusal;
    }

    private RackDeposit? _rackDeposit;

    private void InitializeRackDeposit()
    {
        SubscribeLocalEvent<FishingRackDepositGuardComponent, ContainerIsRemovingAttemptEvent>(OnDepositHandRemoving);
        SubscribeLocalEvent<FishingRackDepositGuardComponent, ContainerGettingRemovedAttemptEvent>(OnDepositItemRemoving);
        SubscribeLocalEvent<FishingRackDepositGuardComponent, ContainerGettingInsertedAttemptEvent>(OnDepositItemInserting);
    }

    /// <summary>Transfers one actual held part/rig/portion through native hands into the same stock container.</summary>
    public FishingDepotResult TryDeposit(EntityUid actor, EntityUid depot, EntityUid item, Func<bool>? viewerCurrent = null)
    {
        if (_moving || viewerCurrent?.Invoke() == false)
            return FishingDepotResult.Unavailable;
        var session = GetSession(actor);
        if (viewerCurrent != null && session == null)
            return FishingDepotResult.Unavailable;

        // Lock before the first access callback; another player cannot reuse a stale slot
        // or enter a competing deposit/take while this native transfer is in progress.
        _moving = true;
        try
        {
            if (!DepositSessionIsCurrent(actor, session, viewerCurrent) || !CanReach(actor, depot) ||
                !DepositSessionIsCurrent(actor, session, viewerCurrent) || !Alive(depot) ||
                !StationRackAllows(depot, actor) || !Transform(depot).Anchored ||
                !TryComp<FishingTackleDepotComponent>(depot, out var device) ||
                !TryGetStock(depot, out var rods, out var stock))
            {
                return FishingDepotResult.Unavailable;
            }

            if (Classify(item) is not { } kind || !Alive(item) || !StationRackAcceptsItem(depot, item) ||
                !_hands.IsHolding(actor, item, out var hand) ||
                !_containers.TryGetContainer(actor, hand, out var source) ||
                !_containers.TryGetContainingContainer(item, out var actualSource) || !ReferenceEquals(actualSource, source))
            {
                return FishingDepotResult.InvalidItem;
            }

            if (rods.ContainedEntities.Count + stock.ContainedEntities.Count >= device.Capacity)
                return FishingDepotResult.Full;
            if (HasComp<FishingRackDepositGuardComponent>(actor) || HasComp<FishingRackDepositGuardComponent>(item))
                return FishingDepotResult.TransferFailed;

            var target = kind == FishingDepotKind.Rod ? rods : stock;
            var deposit = new RackDeposit(actor, session, depot, item, kind, InventoryGeneration(depot), hand,
                source, target, Transform(actor).Coordinates, Transform(depot).Coordinates,
                _transform.GetMapCoordinates(actor), _transform.GetMapCoordinates(depot), viewerCurrent);
            _rackDeposit = deposit;
            try
            {
                AddComp<FishingRackDepositGuardComponent>(actor);
                AddComp<FishingRackDepositGuardComponent>(item);
                var validation = CheckDeposit(deposit);
                if (validation != FishingDepotResult.Success)
                    return validation;

                // Native target preflight may raise callbacks. Revalidate exact source
                // and current viewer before invoking native hands (keeps HandDeselected,
                // unequip, action blockers and ordinary direct-world intake behavior).
                if (!_containers.CanInsert(item, target))
                    return deposit.Refusal ?? FishingDepotResult.TransferFailed;
                validation = CheckDeposit(deposit);
                if (validation != FishingDepotResult.Success)
                    return validation;

                var dropped = _hands.TryDrop(actor, item, doDropInteraction: false, playSound: false);
                deposit.AfterDrop = true;
                validation = CheckDeposit(deposit);
                if (dropped && validation == FishingDepotResult.Success && CanReach(actor, depot))
                {
                    validation = CheckDeposit(deposit);
                    if (validation == FishingDepotResult.Success && _containers.Insert(item, target) &&
                        target.Contains(item) && _containers.TryGetContainingContainer(item, out var destination) &&
                        ReferenceEquals(destination, target))
                    {
                        return FishingDepotResult.Success;
                    }
                }

                // A failed native drop is not permission to steal back an entity already
                // accepted elsewhere, or hand it to a new session. Restore only this same
                // original loose item still near the unchanged holder, even if its UI closed.
                if (Alive(actor) && Alive(item) && DepositSessionIsCurrent(actor, session, null) &&
                    _transform.GetMapCoordinates(actor) == deposit.ActorMap &&
                    !_containers.TryGetContainingContainer(item, out _) &&
                    _transform.GetMapCoordinates(item).MapId == deposit.ActorMap.MapId &&
                    Vector2.DistanceSquared(_transform.GetMapCoordinates(item).Position, deposit.ActorMap.Position) <= 0.25f)
                {
                    _hands.TryPickupAnyHand(actor, item, animate: false);
                }

                return deposit.Refusal ?? (validation == FishingDepotResult.Success
                    ? FishingDepotResult.TransferFailed : validation);
            }
            finally
            {
                _rackDeposit = null;
                if (!TerminatingOrDeleted(actor) && HasComp<FishingRackDepositGuardComponent>(actor))
                    RemComp<FishingRackDepositGuardComponent>(actor);
                if (!TerminatingOrDeleted(item) && HasComp<FishingRackDepositGuardComponent>(item))
                    RemComp<FishingRackDepositGuardComponent>(item);
            }
        }
        finally
        {
            _moving = false;
        }
    }

    private bool DepositSessionIsCurrent(EntityUid actor, ICommonSession? session, Func<bool>? viewerCurrent)
        => ReferenceEquals(GetSession(actor), session) &&
           (viewerCurrent == null || session != null && viewerCurrent());

    // No action/interaction callbacks in this check. It runs after the native owner-side
    // insertion/removal attempts, and pins source/target identities and session.
    private FishingDepotResult CheckDeposit(RackDeposit deposit)
    {
        if (!Alive(deposit.Actor) || !Alive(deposit.Depot) ||
            !DepositSessionIsCurrent(deposit.Actor, deposit.Session, deposit.ViewerCurrent) ||
            !StationRackAllows(deposit.Depot, deposit.Actor) || !Transform(deposit.Depot).Anchored ||
            !_actions.CanComplexInteract(deposit.Actor) || Transform(deposit.Actor).Coordinates != deposit.ActorAt ||
            Transform(deposit.Depot).Coordinates != deposit.DepotAt ||
            _transform.GetMapCoordinates(deposit.Actor) != deposit.ActorMap ||
            _transform.GetMapCoordinates(deposit.Depot) != deposit.DepotMap)
        {
            return FishingDepotResult.Unavailable;
        }

        if (!Alive(deposit.Item) || Classify(deposit.Item) != deposit.Kind ||
            !StationRackAcceptsItem(deposit.Depot, deposit.Item))
            return FishingDepotResult.InvalidItem;
        if (!TryComp<FishingTackleDepotComponent>(deposit.Depot, out var device) ||
            !TryGetStock(deposit.Depot, out var rods, out var stock) || InventoryGeneration(deposit.Depot) != deposit.Generation ||
            !ReferenceEquals(deposit.Target, deposit.Kind == FishingDepotKind.Rod ? rods : stock))
        {
            return FishingDepotResult.Stale;
        }
        if (rods.ContainedEntities.Count + stock.ContainedEntities.Count >= device.Capacity)
            return FishingDepotResult.Full;

        if (deposit.AfterDrop)
            return _containers.TryGetContainingContainer(deposit.Item, out _) ? FishingDepotResult.Stale : FishingDepotResult.Success;
        return _hands.IsHolding(deposit.Actor, deposit.Item, out var hand) && hand == deposit.Hand &&
               _containers.TryGetContainer(deposit.Actor, hand, out var source) && ReferenceEquals(source, deposit.Source) &&
               source.Contains(deposit.Item) && _containers.TryGetContainingContainer(deposit.Item, out var actualSource) &&
               ReferenceEquals(actualSource, source) ? FishingDepotResult.Success : FishingDepotResult.Stale;
    }

    private void OnDepositHandRemoving(Entity<FishingRackDepositGuardComponent> actor, ref ContainerIsRemovingAttemptEvent args)
    {
        if (_rackDeposit is not { AfterDrop: false } deposit || deposit.Actor != actor.Owner || args.Cancelled ||
            args.Container.ID != deposit.Hand)
            return;

        // TryDrop re-resolves the current entity in a hand after DropAttempt callbacks.
        // A replacement in that same slot is not the selected original: block removal.
        var result = args.EntityUid != deposit.Item || !ReferenceEquals(args.Container, deposit.Source)
            ? FishingDepotResult.Stale : CheckDeposit(deposit);
        if (result != FishingDepotResult.Success)
        {
            deposit.Refusal = result;
            args.Cancel();
        }
    }

    private void OnDepositItemRemoving(Entity<FishingRackDepositGuardComponent> item, ref ContainerGettingRemovedAttemptEvent args)
    {
        if (_rackDeposit is not { AfterDrop: false } deposit || deposit.Item != item.Owner || args.Cancelled ||
            args.Container.Owner != deposit.Actor || args.Container.ID != deposit.Hand)
            return;

        var result = ReferenceEquals(args.Container, deposit.Source) ? CheckDeposit(deposit) : FishingDepotResult.Stale;
        if (result != FishingDepotResult.Success)
        {
            deposit.Refusal = result;
            args.Cancel();
        }
    }

    private void OnDepositItemInserting(Entity<FishingRackDepositGuardComponent> item, ref ContainerGettingInsertedAttemptEvent args)
    {
        if (_rackDeposit is not { } deposit || deposit.Item != item.Owner || args.Cancelled ||
            args.Container.Owner != deposit.Depot || args.Container.ID is not (RodsContainer or StockContainer))
            return;

        // Native CanInsert raises the target owner event first, then this item event.
        var result = ReferenceEquals(args.Container, deposit.Target) ? CheckDeposit(deposit) : FishingDepotResult.Stale;
        if (result != FishingDepotResult.Success)
        {
            deposit.Refusal = result;
            args.Cancel();
        }
    }
}
