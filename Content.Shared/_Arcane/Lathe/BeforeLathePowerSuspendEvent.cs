using Robust.Shared.GameObjects;

namespace Content.Shared.Lathe;

/// <summary>
/// Server-local opt-in to preserve the already-paid current unit through a temporary
/// power interruption. Does not affect explicit abort/refund operations.
/// </summary>
[ByRefEvent]
public record struct BeforeLathePowerSuspendEvent
{
    public bool RetainPaidCurrent;
}
