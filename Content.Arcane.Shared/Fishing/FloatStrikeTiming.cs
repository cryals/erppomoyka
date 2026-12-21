namespace Content.Arcane.Shared.Fishing;

/// <summary>
/// Shared horizontal marker motion for the server strike check and the HUD.
/// </summary>
public static class FloatStrikeTiming
{
    private const float NearEdge = 0.08f;
    private const float FarEdge = 0.92f;
    private const double LegSeconds = 3.0;

    public static readonly TimeSpan NibbleDuration = TimeSpan.FromSeconds(5.55);

    /// <summary>
    /// Samples the outbound and return legs on the synchronized simulation clock.
    /// </summary>
    public static (float Position, bool MovingRight) Sample(TimeSpan now, TimeSpan nibbleStartedAt,
        TimeSpan nibbleEndsAt)
    {
        var duration = Math.Max(0, (nibbleEndsAt - nibbleStartedAt).TotalSeconds);
        var elapsed = Math.Clamp((now - nibbleStartedAt).TotalSeconds, 0, Math.Min(duration, 2 * LegSeconds));
        var movingRight = elapsed < LegSeconds;
        var fraction = movingRight ? elapsed / LegSeconds : (2 * LegSeconds - elapsed) / LegSeconds;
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
