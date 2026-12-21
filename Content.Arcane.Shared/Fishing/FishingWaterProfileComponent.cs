namespace Content.Arcane.Shared.Fishing;

/// <summary>
/// Immutable-by-prototype identification and display data for one fishing water cell.
/// Clients read this from the entity prototype referenced by metadata; no component state is sent.
/// </summary>
[RegisterComponent]
public sealed partial class FishingWaterProfileComponent : Component
{
    [DataField(required: true), ViewVariables]
    public LocId Region { get; private set; }

    [DataField(required: true), ViewVariables]
    public LocId Sector { get; private set; }

    [DataField]
    public Color RimColor { get; private set; } = Color.FromHex("#37946E");

    /// <summary>
    /// Test-only opt-in until the external float cycle has an in-game input adapter.
    /// </summary>
    [DataField]
    public bool ExternalCycle { get; private set; }
}
