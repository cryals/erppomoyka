namespace Content.Arcane.Shared.Bitrunning.Prototypes;

/// <summary>
/// Authoring settings for a fishing domain's outdoor light cycle.
/// </summary>
[DataDefinition]
public sealed partial class BitrunningFishingLighting
{
    public static readonly Color DefaultDaylight = Color.FromHex("#D5E4E2");

    /// <summary>
    /// Base daylight tint in sRGB. Converted once on the map entity at deployment.
    /// </summary>
    [DataField]
    public Color Daylight { get; private set; } = DefaultDaylight;

    /// <summary>
    /// Real seconds in one visual cycle. Independent of fishing weather and bite times.
    /// </summary>
    [DataField]
    public int CycleSeconds { get; private set; } = 1920;
}
