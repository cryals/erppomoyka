using Robust.Shared.GameObjects;

namespace Content.Goobstation.Shared.Fishing.Events;

/// <summary>
/// Raised on the spot's grid before a legacy fishing spot can attach a lure.
/// </summary>
[ByRefEvent]
public record struct FishingSpotCollisionAttemptEvent(bool Cancelled = false);
