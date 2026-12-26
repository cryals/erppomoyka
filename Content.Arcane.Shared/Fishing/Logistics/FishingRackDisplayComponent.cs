namespace Content.Arcane.Shared.Fishing.Logistics;

/// <summary>
/// Opts a physical fishing depot into the open loading-rack display.
/// Its appearance exposes only whether the two visible mounts are occupied.
/// </summary>
[RegisterComponent]
public sealed partial class FishingRackDisplayComponent : Component;

[Serializable, NetSerializable]
public enum FishingRackVisuals : byte
{
    MountedRod,
    StockedTray,
}
