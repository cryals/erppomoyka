namespace Content.Arcane.Shared.Fishing;

/// <summary>
/// Marks a rectangular area where a float can start fishing when it settles on designated water.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class FishingZoneComponent : Component
{
    /// <summary>
    /// Bounding rectangle relative to the marker's position and rotation.
    /// </summary>
    [DataField, AutoNetworkedField]
    public Box2 Bounds = new(-0.5f, -0.5f, 0.5f, 0.5f);
}
