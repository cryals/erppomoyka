namespace Content.Arcane.Shared.Fishing;

/// <summary>
/// On migrated grids, unprofiled designated water cannot fall back to rectangular fishing zones.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class FishingWaterProfileGridComponent : Component;
