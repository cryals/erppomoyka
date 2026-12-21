using System.Numerics;

namespace Content.Client.Physics;

/// <summary>
/// A client-only displacement for endpoint A, in the same space as its NoRotation sprite offset.
/// </summary>
[RegisterComponent]
public sealed partial class JointVisualsRenderOffsetComponent : Component
{
    public Vector2 SpriteDisplacement;
}
