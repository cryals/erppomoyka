namespace Content.Arcane.Server.Fishing;

/// <summary>
/// A landed float that has not finished sliding.
/// </summary>
[RegisterComponent]
public sealed partial class PendingFishingZoneLandingComponent : Component
{
    /// <summary>
    /// Time after which a float still in motion is no longer considered for zone fishing.
    /// </summary>
    public TimeSpan ExpiresAt;
}
