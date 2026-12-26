using Content.Arcane.Shared.Fishing;
using Content.Goobstation.Shared.Fishing.Components;
using Content.Shared.Hands;

namespace Content.Arcane.Server.Fishing;

public sealed partial class FloatCycleSystem
{
    [Dependency] private FishingBaitSlotSystem _baitSlots = default!;

    private void OnReservedRodDeselected(Entity<FishingRodComponent> rod, ref HandDeselectedEvent args)
        => AbortForReservedRodHandBreak(rod.Owner, args.User);

    private void OnReservedRodUnequipped(Entity<FishingRodComponent> rod, ref GotUnequippedHandEvent args)
    {
        if (args.Unequipped == rod.Owner)
            AbortForReservedRodHandBreak(rod.Owner, args.User);
    }

    private void AbortForReservedRodHandBreak(EntityUid rod, EntityUid actor)
    {
        // Deselection is raised before ActiveHandId is changed; do not sample it here.
        // Unequip also covers native hand transfers that do not use a normal drop.
        if (_sessions.TryGetValue(actor, out var session) && session.Rod == rod && session.Bait != null)
            Abort(session);
    }

    private bool TryReserveBait(EntityUid rig, CastPlan plan, out FishingBaitSlotState? bait)
    {
        bait = null;
        if (!HasComp<FishingBaitSlotComponent>(rig))
            return !TerminatingOrDeleted(rig) && !EntityManager.IsQueuedForDeletion(rig) &&
                   MetaData(rig).EntityPrototype?.ID != LoneStarLoanerRuntimeComponent.FittedPrototype;

        if (plan.Gear is not { } gear || !_baitSlots.TryCaptureUsable(rig, out var current) ||
            current.Terminal != gear.Terminal)
        {
            return false;
        }

        bait = current;
        return true;
    }

    private bool IsCurrent(Session session)
        => _sessions.TryGetValue(session.Actor, out var current) &&
           ReferenceEquals(current, session) && current.Nonce == session.Nonce;

    private void EndUntrackedCast(Entity<FishingRodComponent> rod, EntityUid lure, EntityUid actor)
    {
        if (!_sessions.TryGetValue(actor, out var current) || current.Lure != lure)
            _fishing.EndExternalFishing(rod, lure, actor);
    }

    private bool TryDebitBait(Session session, ref float distance)
    {
        if (session.Bait is not { } reservation)
            return true;

        // UpdateSession has just passed the normal live-session checks. No cancellable or mutating
        // container call is allowed between this last exact slot check and synchronous deletion.
        if (session.BaitDebitStarted || !IsCurrent(session) || HasQueuedEndpoint(session) ||
            reservation.Bait is not { } portion || reservation.Terminal is not { } hook ||
            !_baitSlots.MatchesUsable(reservation))
        {
            return false;
        }

        session.BaitDebitStarted = true;
        session.BaitDebitInProgress = true;
        try
        {
            // Native deletion marks the portion terminating before it leaves its slot.
            // Do not eject first, queue the debit, or synthesize a replacement on failure.
            Del(portion);
            if (!Deleted(portion) || !IsCurrent(session) || session.DeferredBaitAbort != null ||
                !StillValid(session, out distance))
            {
                return false;
            }

            // StillValid can invoke interaction callbacks. Verify identities and revisions after it too.
            var expected = reservation with
            {
                Bait = null,
                BaitGeneration = unchecked(reservation.BaitGeneration + 1),
            };
            return IsCurrent(session) && session.DeferredBaitAbort == null &&
                   session.Phase == FloatPhase.Settled && !HasQueuedEndpoint(session) &&
                   !TerminatingOrDeleted(hook) && !EntityManager.IsQueuedForDeletion(hook) &&
                   _baitSlots.TryReadSlotState(session.Rod, out var after) && after == expected;
        }
        finally
        {
            session.BaitDebitInProgress = false;
        }
    }

    private bool HasQueuedEndpoint(Session session)
        => EntityManager.IsQueuedForDeletion(session.Actor) || EntityManager.IsQueuedForDeletion(session.Rod) ||
           EntityManager.IsQueuedForDeletion(session.Lure) || EntityManager.IsQueuedForDeletion(session.Plan.Grid);
}
