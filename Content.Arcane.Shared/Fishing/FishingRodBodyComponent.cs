namespace Content.Arcane.Shared.Fishing;

/// <summary>
/// Defines the techniques and authored progression grade of a replaceable rod body.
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
    /// Positive authored progression grade; not a mount restriction.
    /// </summary>
    [DataField]
    public int Grade = 1;

    /// <summary>
    /// Fallback assembled preview state in the body's world sprite RSI.
    /// </summary>
    [DataField(required: true)]
    public string AssembledState = string.Empty;
}
