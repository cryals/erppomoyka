using Content.Arcane.Common.Medical.Skills;
using Content.Shared.Body.Components;
using Content.Shared.FixedPoint;

namespace Content.Shared.Medical.Healing;

public sealed partial class HealingSystem
{
    private TimeSpan GetHealingDelay(Entity<HealingComponent> healing, EntityUid target, EntityUid user)
    {
        // a multiplier of 0 is the healing toolbox, which has no self heal penalty
        var delay = user != target || healing.Comp.SelfHealPenaltyMultiplier == 0f
            ? healing.Comp.Delay
            : healing.Comp.Delay * GetScaledHealingPenalty(target, healing.Comp.SelfHealPenaltyMultiplier);

        return delay * GetSkillTimeMultiplier(user);
    }

    private float GetSkillTimeMultiplier(EntityUid user)
    {
        var ev = new GetHealingTimeMultiplierEvent(1f);
        RaiseLocalEvent(user, ref ev);
        return ev.Multiplier;
    }

    private FixedPoint2 GetBloodVolume(EntityUid target, BloodstreamComponent? bloodstream)
    {
        if (bloodstream == null ||
            !_solutionContainerSystem.ResolveSolution(target, bloodstream.BloodSolutionName, ref bloodstream.BloodSolution, out var blood))
            return FixedPoint2.Zero;

        return blood.Volume;
    }

    private void RaiseAppliedHealing(EntityUid user)
    {
        var ev = new UserAppliedHealingEvent();
        RaiseLocalEvent(user, ref ev);
    }
}
