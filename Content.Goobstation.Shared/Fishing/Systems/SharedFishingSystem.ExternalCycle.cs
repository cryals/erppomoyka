using Content.Goobstation.Shared.Fishing.Components;
using Content.Goobstation.Shared.Fishing.Events;
using Robust.Shared.Map;

namespace Content.Goobstation.Shared.Fishing.Systems;

public abstract partial class SharedFishingSystem
{
    private void TryExternalCast(Entity<FishingRodComponent> rod, EntityUid actor, EntityCoordinates target)
    {
        if (_net.IsClient)
            return;

        var attempt = new ExternalFishingCastAttemptEvent(actor, target);
        RaiseLocalEvent(rod, ref attempt);
        if (!attempt.Allowed || SpawnLure(rod, actor, target, external: true) is not { } lure)
            return;

        ToggleFishingActions(rod, actor, true);
        var started = new ExternalFishingCastEvent(actor, lure, target);
        RaiseLocalEvent(rod, ref started);
    }

    /// <summary>
    /// Cleans up only the external lure this call belongs to. A replaced lure cannot clear the new cast.
    /// The caller must retire its own session before awarding a fish.
    /// </summary>
    public bool EndExternalFishing(EntityUid rod, EntityUid lure, EntityUid actor, EntProtoId? reward = null)
    // Arcane-Start
        => EndExternalFishingOutcome(rod, lure, actor,
            reward is { } fish ? new FishingCatchOutcome(FishingCatchKind.Fish, fish) : null);

    public bool EndExternalFishing(EntityUid rod, EntityUid lure, EntityUid actor, EntProtoId? reward,
        out EntityUid? verifiedFish)
        => EndExternalFishingOutcome(rod, lure, actor,
            reward is { } fish ? new FishingCatchOutcome(FishingCatchKind.Fish, fish) : null, out verifiedFish);

    /// <summary>
    /// Retires the exact external session's lure before saying what was retrieved.
    /// </summary>
    public bool EndExternalFishingOutcome(EntityUid rod, EntityUid lure, EntityUid actor, FishingCatchOutcome? reward)
        => EndExternalFishingOutcome(rod, lure, actor, reward, out _);

    public bool EndExternalFishingOutcome(EntityUid rod, EntityUid lure, EntityUid actor, FishingCatchOutcome? reward,
        out EntityUid? verifiedFish)
    // Arcane-End
    {
        verifiedFish = null;
        if (_net.IsClient || !_rodQuery.TryComp(rod, out var rodComp) || !rodComp.ExternalCycle ||
            rodComp.FishingLure != lure)
        {
            return false;
        }

        EntityCoordinates? position = null;
        if (reward != null && !TerminatingOrDeleted(lure) && !TerminatingOrDeleted(actor) &&
            _lureQuery.TryComp(lure, out var lureComp) && lureComp.ExternalCycle &&
            lureComp.FishingRod == rod && lureComp.Fisher == actor)
        {
            position = Transform(lure).Coordinates;
        }

        rodComp.FishingLure = null;
        Dirty(rod, rodComp);
        QueueDel(lure);
        if (!TerminatingOrDeleted(rod))
        {
            var holder = Transform(rod).ParentUid;
            // Do not grant the cast action to the former holder of a moved rod.
            if (!TerminatingOrDeleted(holder) && _hands.IsHolding(holder, rod))
                ToggleFishingActions((rod, rodComp), holder, false);
            else
                _actions.RemoveAction(rodComp.PullLureActionEntity);
        }

        // Arcane-Edit-Start
        if (reward is { } outcome && position is { } at)
            return AwardSelectedFishingCatch(outcome, at, actor, out verifiedFish, showJunkPopup: false, verifyPhysicalFish: true);
        // Arcane-Edit-End

        return reward == null || position != null;
    }
}
