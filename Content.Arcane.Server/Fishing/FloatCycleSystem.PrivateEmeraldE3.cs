// SPDX-License-Identifier: AGPL-3.0-or-later
using Content.Arcane.Shared.Fishing;
using Content.Goobstation.Shared.Fishing.Components;
using Content.Goobstation.Shared.Fishing.Systems;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;

namespace Content.Arcane.Server.Fishing;

public sealed partial class FloatCycleSystem
{
    internal void AbortE3ForDisconnect(EntityUid actor)
    {
        if (_sessions.TryGetValue(actor, out var session) && session.Plan.E3 != null)
            Abort(session);
    }

    private bool TryDebitE3(Session session, PrivateEmeraldE3CastPlan plan, ref float distance)
    {
        if (session.BaitDebitStarted || !IsCurrent(session) || HasQueuedEndpoint(session) ||
            session.Bait is not { } reservation || reservation.Basic != null ||
            reservation.Fitted is not { } native || native != plan.Slot || native.Bait is not { } portion ||
            session.MixedOutcome is not { Kind: FishingCatchKind.Fish } fish ||
            !StillValid(session, out distance) || !IsCurrent(session) ||
            !_e3.BeginDebit(plan, session.Lure, session.Nonce, fish.Prototype)) return false;
        session.BaitDebitStarted = true;
        session.BaitDebitInProgress = true;
        try
        {
            // Exactly one original, deleted by the normal native bite transition. No refill/ejection.
            Del(portion);
            if (!Deleted(portion) || !IsCurrent(session) || session.DeferredBaitAbort != null ||
                !StillValid(session, out distance, e3PendingDeleted: true) || !IsCurrent(session) ||
                session.DeferredBaitAbort != null || session.Phase != FloatPhase.Settled || HasQueuedEndpoint(session))
                return false;
            return _e3.ConfirmDebit(plan, session.Lure, session.Nonce);
        }
        finally
        {
            session.BaitDebitInProgress = false;
        }
    }

    private void LandE3(Session session, PrivateEmeraldE3CastPlan p, EntProtoId fish, Vector2i tile,
        Entity<FishingSpotComponent> originalWater)
    {
        var actorAt = _transform.GetMapCoordinates(session.Actor);
        bool Authorized()
            => !_sessions.ContainsKey(session.Actor) && _e3.MayFinalize(p, session.Lure, session.Nonce, fish) &&
               _transform.GetMapCoordinates(session.Actor) == actorAt && TryComp<MapGridComponent>(session.Plan.Grid, out var grid) &&
               TryGetProfile((session.Plan.Grid, grid), tile, out var current) && current.Owner == originalWater.Owner &&
               ReferenceEquals(current.Comp, originalWater.Comp) &&
               _e3.CastWater(p, session.Lure, session.Nonce, tile, current.Owner, current.Comp, false);
        try
        {
            var awarded = _fishing.EndExternalFishingPrivateFish(session.Rod, session.Lure, session.Actor, fish, Authorized,
                physical => Authorized() && _e3.CommitFinal(p, session.Lure, session.Nonce, fish, physical), out var actual);
            PublishEnd(session, awarded && actual != null ? FloatOutcome.Landed : FloatOutcome.Cancelled);
            if (awarded && actual != null)
                _e3.CompleteAfterPhysicalFinal(p, actual.Value);
        }
        finally
        {
            _e3.RetireCast(p, session.Lure, session.Nonce);
            if (!_sessions.ContainsKey(session.Actor) && TryComp<FishingRodComponent>(session.Rod, out var rod) &&
                rod.FishingLure == session.Lure)
                _fishing.EndExternalFishing(session.Rod, session.Lure, session.Actor);
        }
    }
}
