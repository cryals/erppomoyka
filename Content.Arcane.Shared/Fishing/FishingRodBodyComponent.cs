namespace Content.Arcane.Shared.Fishing;

/// <summary>
/// Defines which fishing techniques and grades a replaceable rod body can support.
/// </summary>
[RegisterComponent]
public sealed partial class FishingRodBodyComponent : Component
{
    /// <summary>
    /// Techniques the installed rig may use with this body and compatible tackle.
    /// </summary>
    [DataField(required: true)]
    public HashSet<FishingTechnique> Techniques = [];

    /// <summary>
    /// Highest minimum body grade permitted for an installed tackle item.
    /// </summary>
    [DataField]
    public int Grade = 1;

    /// <summary>
    /// Fallback assembled preview state in the body's world sprite RSI.
    /// </summary>
    [DataField(required: true)]
    public string AssembledState = string.Empty;
}
