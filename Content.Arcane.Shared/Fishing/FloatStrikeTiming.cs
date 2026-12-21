namespace Content.Arcane.Shared.Fishing;

/// <summary>
/// Shared horizontal marker motion for the server strike check and the HUD.
/// </summary>
public static class FloatStrikeTiming
{
    private const float NearEdge = 0.08f;
    private const float FarEdge = 0.92f;
    private const double MarkerTravel = 1.85;

    public static readonly TimeSpan NibbleDuration = TimeSpan.FromSeconds(5.55);

    /// <summary>
    /// Gets the duration for two strikes at the same target width, with unconfigured fish using the original pace.
    /// </summary>
    public static TimeSpan DurationFor(FloatStrikeRarity rarity)
    {
        return rarity switch
        {
            FloatStrikeRarity.Rare => TimeSpan.FromMilliseconds(5250),
            FloatStrikeRarity.Epic => TimeSpan.FromMilliseconds(4950),
            FloatStrikeRarity.Mythic => TimeSpan.FromMilliseconds(4650),
            FloatStrikeRarity.Legendary => TimeSpan.FromMilliseconds(4350),
            _ => NibbleDuration,
        };
    }

    /// <summary>
    /// Samples the outbound and return legs on the synchronized simulation clock.
    /// </summary>
    public static (float Position, bool MovingRight) Sample(TimeSpan now, TimeSpan nibbleStartedAt,
        TimeSpan nibbleEndsAt)
    {
        var duration = (nibbleEndsAt - nibbleStartedAt).Ticks;
        if (duration <= 0)
            return (NearEdge, true);

        // Preserve the original travel (5.55 seconds / 3 seconds per leg) at every pace.
        var elapsed = (now - nibbleStartedAt).Ticks;
        var travel = Math.Clamp((double) elapsed / duration, 0, 1) * MarkerTravel;
        var movingRight = travel < 1;
        var fraction = movingRight ? travel : 2 - travel;
        return (NearEdge + (FarEdge - NearEdge) * (float) fraction, movingRight);
    }

    /// <summary>
    /// Checks the inclusive spatial target boundaries. The caller owns the time limit.
    /// </summary>
    public static bool IsInside(float position, float strikeZoneMin, float strikeZoneMax)
    {
        return position >= strikeZoneMin && position <= strikeZoneMax;
    }
}
