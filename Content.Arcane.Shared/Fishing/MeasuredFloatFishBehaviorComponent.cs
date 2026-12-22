namespace Content.Arcane.Shared.Fishing;

/// <summary>
/// Authored behavior of a caught species for measured float tackle only.
/// This is independent of rarity, catch weight and the reward table.
/// </summary>
[RegisterComponent]
public sealed partial class MeasuredFloatFishBehaviorComponent : Component
{
    [DataField]
    public bool CautiousBite;

    [DataField]
    public MeasuredFloatFightPattern FightPattern;
}

public enum MeasuredFloatFightPattern : byte
{
    Default,
    Sustained,
    Burst,
}

public static class MeasuredFloatFightPressure
{
    /// <summary>
    /// Integrates over accepted fight simulation time, never an omitted wall-clock interval.
    /// The caller already bounds each step; large skipped ticks therefore cannot skip every pulse.
    /// </summary>
    public static float Advance(MeasuredFloatFightPattern pattern, ref double elapsed, float step)
    {
        if (step <= 0f)
            return 0f;

        var start = elapsed;
        elapsed += step;
        return pattern switch
        {
            MeasuredFloatFightPattern.Sustained => (float) (0.045 * (elapsed - start)),
            MeasuredFloatFightPattern.Burst => (float) (0.18 * (BurstTime(elapsed) - BurstTime(start))),
            _ => 0f,
        };
    }

    private static double BurstTime(double seconds)
    {
        var whole = Math.Floor(seconds);
        return whole * 0.25 + Math.Min(seconds - whole, 0.25);
    }
}
