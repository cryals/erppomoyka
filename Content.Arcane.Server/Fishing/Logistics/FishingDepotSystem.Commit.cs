using System.Linq;
using Content.Arcane.Shared.Fishing.Logistics;
using Robust.Shared.Containers;

namespace Content.Arcane.Server.Fishing.Logistics;

public sealed partial class FishingDepotSystem
{
    private readonly record struct Transfer(EntityUid Item, BaseContainer From, BaseContainer To);

    /// <summary>Moves existing parts and the existing rig. Produces no replacement entities.</summary>
    public FishingDepotResult Commit(EntityUid actor, EntityUid bench, ulong id, uint revision, bool requireOwnerReady = false)
    {
        if (!TryGetDraft(actor, bench, id, revision, out var draft, out var rods, out var stock))
            return FishingDepotResult.Stale;
        if (!Compatible(draft.Proposed, requireComplete: true))
            return FishingDepotResult.Incompatible;
        if (!TryComp<FishingDepotBenchComponent>(bench, out var component) ||
            !TryComp<FishingTackleDepotComponent>(draft.Depot, out var device))
        {
            return FishingDepotResult.Unavailable;
        }

        if (requireOwnerReady && !device.OwnerReadyRecovery)
            return FishingDepotResult.Unavailable;

        ReadyRod? claim = null;
        BaseContainer output;
        var owner = draft.Session.UserId.UserId;
        if (device.OwnerReadyRecovery)
        {
            if (_ready.ContainsKey(owner))
                return FishingDepotResult.OutputOccupied;
            if (!TryGetReadyBin(draft.Depot, out var readyBin))
                return FishingDepotResult.Unavailable;

            // An occupied persisted bin with no round-local receipt is quarantined, not
            // silently assigned to an account. Live claims remain independent per account.
            foreach (var item in readyBin.ContainedEntities)
            {
                if (!_ready.Values.Any(active => active.Depot == draft.Depot && active.Item == item &&
                        ReferenceEquals(active.Bin, readyBin) && ReadyItemIsPresent(active)))
                {
                    return FishingDepotResult.OutputOccupied;
                }
            }

            output = readyBin;
            claim = new ReadyRod(owner, draft.Depot, bench, draft.Rig, readyBin, checked(++_nextReadyTicket));
        }
        else
        {
            if (!TryGetOutput(bench, out var legacy))
                return FishingDepotResult.Unavailable;
            if (legacy.ContainedEntity != null)
                return FishingDepotResult.OutputOccupied;

            output = legacy;
        }

        var plan = new List<Transfer>();
        var resultingEntries = rods.ContainedEntities.Count + stock.ContainedEntities.Count - 1;
        foreach (var slot in Slots)
        {
            var index = (int) slot;
            if (draft.Original[index] == draft.Proposed[index])
                continue;
            if (!TryGetRigSlot(draft.Rig, slot, out var native))
                return FishingDepotResult.Stale;

            if (draft.Original[index] is { } removed)
            {
                plan.Add(new Transfer(removed, native, stock));
                resultingEntries++;
            }
            if (draft.Proposed[index] is { } replacement)
            {
                plan.Add(new Transfer(replacement, stock, native));
                resultingEntries--;
            }
        }

        if (resultingEntries > device.Capacity)
            return FishingDepotResult.Full;

        plan.Add(new Transfer(draft.Rig, rods, output));

        var completed = new List<Transfer>(plan.Count);
        var released = false;
        _moving = true;
        _readyTransfer = claim;
        try
        {
            foreach (var move in plan)
            {
                // Check link and session again after any synchronous container callback.
                if (!CanContinue(draft) || !Move(move))
                    return FishingDepotResult.TransferFailed;
                completed.Add(move);
            }

            if (!CanContinue(draft) || !CurrentContainer(output) || !output.Contains(draft.Rig) ||
                !Compatible(draft.Proposed, true) || claim != null && !ReadyItemIsPresent(claim))
                return FishingDepotResult.TransferFailed;

            foreach (var slot in Slots)
            {
                if (!TryGetRigSlot(draft.Rig, slot, out var current) ||
                    current.ContainedEntity != draft.Proposed[(int) slot])
                {
                    return FishingDepotResult.TransferFailed;
                }
            }

            if (claim != null)
                _ready.Add(owner, claim);
            else
            {
                component.OutputOwner = owner;
                component.OutputItem = draft.Rig;
            }
            released = true;
            return FishingDepotResult.Success;
        }
        finally
        {
            try
            {
                if (!released)
                {
                    _rollingBackReady = true;
                    ReturnCompletedMoves(completed);
                }

                CloseDraft(draft);
            }
            finally
            {
                _rollingBackReady = false;
                _readyTransfer = null;
                _moving = false;
            }
        }
    }

    /// <summary>Retrieves only this station's ready rod; no power or live depot link is needed after commit.</summary>
    public FishingDepotResult Collect(EntityUid actor, EntityUid bench, EntityUid expected)
    {
        if (_moving || !CanReach(actor, bench) || GetSession(actor) is not { } session ||
            !TryComp<FishingDepotBenchComponent>(bench, out var component) ||
            component.OutputOwner != session.UserId.UserId || component.OutputItem != expected ||
            !TryGetOutput(bench, out var output) || output.ContainedEntity != expected || !Alive(expected))
        {
            return FishingDepotResult.Unavailable;
        }

        _moving = true;
        try
        {
            if (!_hands.CanPickupAnyHand(actor, expected))
                return FishingDepotResult.NoFreeHand;

            if (!Alive(bench) || output.ContainedEntity != expected ||
                !_hands.TryPickupAnyHand(actor, expected, animate: false))
            {
                return FishingDepotResult.TransferFailed;
            }

            component.OutputOwner = null;
            component.OutputItem = null;
            return FishingDepotResult.Success;
        }
        finally
        {
            _moving = false;
        }
    }

    private bool CanContinue(Draft draft)
        => _drafts.TryGetValue(draft.Actor, out var active) && active == draft &&
           ReferenceEquals(GetSession(draft.Actor), draft.Session) && CanOperate(draft.Actor, draft.Bench) &&
           ResolveDepot(draft.Bench, out var depot) == FishingDepotResult.Success && depot == draft.Depot &&
           StationRackAllowsDraft(draft);

    private bool CurrentContainer(BaseContainer container)
        => Alive(container.Owner) && _containers.TryGetContainer(container.Owner, container.ID, out var current) &&
           ReferenceEquals(current, container);

    private bool Move(Transfer move)
    {
        if (!Alive(move.Item) || !CurrentContainer(move.From) || !CurrentContainer(move.To) ||
            !move.From.Contains(move.Item) || !_containers.CanInsert(move.Item, move.To) ||
            !Alive(move.Item) || !CurrentContainer(move.From) || !CurrentContainer(move.To) ||
            !move.From.Contains(move.Item))
        {
            return false;
        }

        return _containers.Insert(move.Item, move.To);
    }

    private void ReturnCompletedMoves(List<Transfer> completed)
    {
        for (var index = completed.Count - 1; index >= 0; index--)
        {
            var move = completed[index];
            if (!Alive(move.Item) || !CurrentContainer(move.To) || !move.To.Contains(move.Item))
                continue; // An external owner already received it; do not steal or recreate it.

            if (Move(new Transfer(move.Item, move.To, move.From)))
                continue;

            // Unexpected native veto during rollback: free the real item from the *verified*
            // destination and restore the original or leave it at that location for recovery.
            // No deletion, spawn or hand-throw. This cannot recover an externally deleted item.
            if (!Alive(move.Item) || !CurrentContainer(move.To) || !move.To.Contains(move.Item))
                continue;

            var at = Transform(move.To.Owner).Coordinates;
            if (!Alive(at.EntityId) || !_containers.Remove(move.Item, move.To, force: true, destination: at))
                continue;

            if (Alive(move.Item) && !_containers.TryGetContainingContainer(move.Item, out _) &&
                CurrentContainer(move.From) && StationRackAllowsRestore(move.From, move.Item) &&
                (move.From is not ContainerSlot slot || slot.ContainedEntity is null))
            {
                _containers.Insert(move.Item, move.From, force: true);
            }
        }
    }
}
