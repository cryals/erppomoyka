namespace Content.Arcane.Shared.Fishing;

/// <summary>
/// Describes one interchangeable fishing part and its mounted preview.
/// </summary>
[RegisterComponent]
public sealed partial class FishingTackleComponent : Component
{
    /// <summary>
    /// Sole attachment slot used by this part. Hooks and lures share the terminal slot;
    /// weights and feeder cages share the accessory slot. Body is not a tackle slot.
    /// </summary>
    [DataField(required: true)]
    public FishingRigSlot Slot;

    /// <summary>
    /// Techniques that remain viable when this item is fitted.
    /// </summary>
    [DataField(required: true)]
    public HashSet<FishingTechnique> Techniques = [];

    /// <summary>
    /// Positive authored tackle grade. Historical serialized field name is kept;
    /// the numerical grade does not veto an otherwise compatible physical attachment.
    /// </summary>
    [DataField]
    public int MinimumBodyGrade = 1;

    /// <summary>
    /// Explicit source model for a reel with an assigned wiki rating; ignored on other parts.
    /// No default model is assigned to unknown prototypes.
    /// </summary>
    [DataField]
    public FishingWikiReelModel? WikiReelModel;

    /// <summary>
    /// Fishing texture path of the mounted preview, relative to the texture root.
    /// </summary>
    [DataField(required: true)]
    public string MountedSprite = string.Empty;

    /// <summary>
    /// Mounted preview state within <see cref="MountedSprite"/>.
    /// </summary>
    [DataField(required: true)]
    public string MountedState = string.Empty;
}
