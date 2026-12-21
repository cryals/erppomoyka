using Content.Arcane.Shared.Fishing;
using Content.Client.Markers;
using Robust.Shared.Enums;

namespace Content.Arcane.Client.Fishing;

public sealed partial class FishingZoneOverlay(
    IEntityManager entities,
    MarkerSystem markers,
    SharedTransformSystem transform) : Overlay
{
    public override OverlaySpace Space => OverlaySpace.WorldSpace;

    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        return markers.MarkersVisible;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        var handle = args.WorldHandle;
        // Mappers can inspect zones before the map has been initialized or unpaused.
        var zones = entities.AllEntityQueryEnumerator<FishingZoneComponent, TransformComponent>();
        while (zones.MoveNext(out _, out var zone, out var xform))
        {
            if (xform.MapID != args.MapId || !xform.Anchored)
                continue;

            var matrix = transform.GetWorldMatrix(xform);
            var bounds = zone.Bounds;
            if (!matrix.TransformBox(bounds).Intersects(args.WorldAABB))
                continue;

            var lowerLeft = Vector2.Transform(new Vector2(bounds.Left, bounds.Bottom), matrix);
            var lowerRight = Vector2.Transform(new Vector2(bounds.Right, bounds.Bottom), matrix);
            var upperLeft = Vector2.Transform(new Vector2(bounds.Left, bounds.Top), matrix);
            var upperRight = Vector2.Transform(new Vector2(bounds.Right, bounds.Top), matrix);
            handle.DrawLine(lowerLeft, lowerRight, Color.Cyan);
            handle.DrawLine(lowerRight, upperRight, Color.Cyan);
            handle.DrawLine(upperRight, upperLeft, Color.Cyan);
            handle.DrawLine(upperLeft, lowerLeft, Color.Cyan);
        }
    }
}
