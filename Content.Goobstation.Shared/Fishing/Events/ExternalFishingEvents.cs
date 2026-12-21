using Robust.Shared.Map;

namespace Content.Goobstation.Shared.Fishing.Events;

/// <summary>
/// Server validation for a cast with an externally controlled rod. Unhandled requests reject the cast.
/// </summary>
[ByRefEvent]
public record struct ExternalFishingCastAttemptEvent(EntityUid Actor, EntityCoordinates Target, bool Allowed = false);

/// <summary>
/// Supplies the exact server-thrown lure to the system responsible for its lifecycle.
/// </summary>
[ByRefEvent]
public readonly record struct ExternalFishingCastEvent(EntityUid Actor, EntityUid Lure, EntityCoordinates Target);

/// <summary>
/// Routes the existing use-in-hand or cancel action to the external cycle owner.
/// </summary>
[ByRefEvent]
public readonly record struct ExternalFishingRodActionEvent(EntityUid Actor, bool Cancel);
