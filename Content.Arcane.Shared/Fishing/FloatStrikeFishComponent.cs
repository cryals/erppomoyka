namespace Content.Arcane.Shared.Fishing;

/// <summary>
/// Optional metadata read from the selected fish prototype by the authoritative float strike cycle.
/// </summary>
[RegisterComponent]
public sealed partial class FloatStrikeFishComponent : Component
{
    /// <summary>
    /// Controls strike marker speed, not the size of the strike zone or the odds of selecting this fish.
    /// </summary>
    [DataField]
    public FloatStrikeRarity Rarity = FloatStrikeRarity.Common;
}
