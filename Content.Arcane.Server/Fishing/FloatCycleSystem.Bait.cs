using Content.Arcane.Shared.Fishing;
using Content.Goobstation.Shared.Fishing.Components;
using Content.Shared.Hands;

namespace Content.Arcane.Server.Fishing;

public sealed partial class FloatCycleSystem
{
    [Dependency] private FishingBaitSlotSystem _baitSlots = default!;
    [Dependency] private MudwaterLoanerBaitSystem _mudwaterBait = default!;

    private readonly record struct PhysicalBaitReservation(FishingBaitSlotState? Fitted, MudwaterBaitSlotState? Basic);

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
        if (_sessions.TryGetValue(actor, out var session) && session.Rod == rod && (session.Bait != null || session.Plan.Projection != null))
            Abort(session);
    }

    private bool TryReserveBait(EntityUid rig, CastPlan plan, out PhysicalBaitReservation? bait)
    {
        bait = null;
        if (plan.Projection is { } projected)
        {
            // Private virtual carrier has no physical bait slot: original prepared station
            // portion is pinned by the exact projection observation, never a generic fallback.
            return plan.E3==null&&plan.Gear==null&&projected.Carrier==rig&&
                MetaData(rig).EntityPrototype?.ID==LoneStarLoanerRuntimeComponent.Prototype&&
                !HasComp<FishingBaitSlotComponent>(rig)&&!TerminatingOrDeleted(rig)&&!EntityManager.IsQueuedForDeletion(rig);
        }
        if (plan.E3 is { } privatePlan)
        {
            if (plan.Gear is not { } privateGear || !_baitSlots.TryCaptureUsable(rig, out var exact) ||
                exact.Terminal != privateGear.Terminal || exact != privatePlan.Slot)
                return false;
            bait = new PhysicalBaitReservation(exact, null);
            return true;
        }

        // Only the two exact original Mudwater basic loaners take this integral-hook path.
        // Missing or empty native slot can never turn back into the implicit legacy route.
        if (MetaData(rig).EntityPrototype?.ID == MudwaterLoanerRuntimeComponent.Prototype)
        {
            if (plan.Gear != null || !_mudwaterBait.TryCaptureUsable(rig, out var basic))
                return false;
            bait = new PhysicalBaitReservation(null, basic);
            return true;
        }

        if (!HasComp<FishingBaitSlotComponent>(rig))
            return plan.E3 == null && !TerminatingOrDeleted(rig) && !EntityManager.IsQueuedForDeletion(rig) &&
                   MetaData(rig).EntityPrototype?.ID != LoneStarLoanerRuntimeComponent.FittedPrototype;

        if (plan.Gear is not { } gear || !_baitSlots.TryCaptureUsable(rig, out var current) ||
            current.Terminal != gear.Terminal)
        {
            return false;
        }

        bait = new PhysicalBaitReservation(current, null);
        return true;
    }

    private bool MatchesBait(in PhysicalBaitReservation reservation)
        => reservation.Basic is { } basic ? reservation.Fitted == null && _mudwaterBait.MatchesUsable(basic) :
            reservation.Fitted is { } fitted && _baitSlots.MatchesUsable(fitted);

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
        if (session.Plan.E3 is { } e3)
            return TryDebitE3(session, e3, ref distance);
        if (session.Plan.Projection is { } projected)
            return TryDebitStationProjection(session,projected,ref distance);
        if (session.Bait is not { } reservation)
            return !MudwaterLoanerRuntimeComponent.IsPublicWater(session.Plan.Profile);

        if (reservation.Basic is { } basic)
            return reservation.Fitted == null && TryDebitMudwaterBait(session, basic, ref distance);
        if (reservation.Fitted is not { } fitted)
            return false;

        // UpdateSession has just passed the normal live-session checks. No cancellable or mutating
        // container call is allowed between this last exact slot check and synchronous deletion.
        if (session.BaitDebitStarted || !IsCurrent(session) || HasQueuedEndpoint(session) ||
            fitted.Bait is not { } portion || fitted.Terminal is not { } hook ||
            !_baitSlots.MatchesUsable(fitted))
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
            var expected = fitted with
            {
                Bait = null,
                BaitGeneration = unchecked(fitted.BaitGeneration + 1),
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

    private bool TryDebitStationProjection(Session session,in StationFloatProjectionObservation observation,ref float distance)
    {
        if(session.Bait!=null||session.BaitDebitStarted||!IsCurrent(session)||HasQueuedEndpoint(session)||
            !_projection.CastLive(observation,session.Lure,session.Nonce))return false;
        if(observation.Portion is not {} portion)return true; // explicit private TX rod-only trial
        if(!_projection.BeginDebit(observation,session.Lure,session.Nonce))return false;
        session.BaitDebitStarted=true;session.BaitDebitInProgress=true;
        try
        {
            // Actual prepared original remains in its station pouch until the real bite.
            // No phantom bait object, drop, queue/fallback, or replacement in either map.
            Del(portion);
            return Deleted(portion)&&IsCurrent(session)&&session.DeferredBaitAbort==null&&StillValid(session,out distance)&&
                IsCurrent(session)&&session.DeferredBaitAbort==null&&session.Phase==FloatPhase.Settled&&!HasQueuedEndpoint(session)&&
                _projection.CommitDebit(observation,session.Lure,session.Nonce);
        }
        finally{_projection.FinishDebitAttempt(observation,session.Lure,session.Nonce);session.BaitDebitInProgress=false;}
    }

    private bool TryDebitMudwaterBait(Session session, in MudwaterBaitSlotState reservation, ref float distance)
    {
        if (session.BaitDebitStarted || !IsCurrent(session) || HasQueuedEndpoint(session) ||
            reservation.Rig != session.Rod || reservation.Bait is not { } portion ||
            reservation.BaitGeneration == ulong.MaxValue || !_mudwaterBait.MatchesUsable(reservation))
            return false;

        session.BaitDebitStarted = true;
        session.BaitDebitInProgress = true;
        try
        {
            // Exactly one native issued original is deleted at a real valid Nibble.
            // The integral rod/slot identity remains authoritative while that slot is empty.
            Del(portion);
            if (!Deleted(portion) || !IsCurrent(session) || session.DeferredBaitAbort != null ||
                !StillValid(session, out distance))
                return false;

            var expected = reservation with { Bait = null, BaitIdentity = null,
                BaitGeneration = reservation.BaitGeneration + 1, BaitRevision = 0 };
            return IsCurrent(session) && session.DeferredBaitAbort == null && session.Phase == FloatPhase.Settled &&
                   !HasQueuedEndpoint(session) && _mudwaterBait.TryReadSlotState(session.Rod, out var after) && after == expected;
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
