namespace Content.Arcane.Shared.Fishing;

/// <summary>
/// Identifies a modular rig whose parts are held in dedicated native container slots.
/// Existing rods stay independent; opt-in casting also needs a FishingRod component.
/// </summary>
[RegisterComponent]
public sealed partial class FishingRigComponent : Component;
