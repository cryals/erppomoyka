// SPDX-License-Identifier: AGPL-3.0-or-later

namespace Content.Trauma.Common.MouseWheel;

public abstract class CommonMouseWheelSystem : EntitySystem
{
    // Arcane-Edit: report a world claim without changing explicit camera modifier behavior.
    public abstract bool HandleMouseWheel(Vector2 delta, bool allowWorldClaim);
}

// Arcane-Start
/// <summary>
/// Offers an ordinary wheel movement over the primary gameplay surface to an optional feature.
/// </summary>
[ByRefEvent]
public record struct UnmodifiedWorldWheelEvent(Vector2 Delta)
{
    public bool Claimed;
}
// Arcane-End

// Arcane-Start
/// <summary>
/// Allows a local feature to suppress wheel camera zoom without capturing scrolling.
/// </summary>
[ByRefEvent]
public record struct WheelZoomAttemptEvent(EntityUid Actor)
{
    public bool Cancelled;
}
// Arcane-End
