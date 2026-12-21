using Content.Arcane.Shared.Fishing;
using Content.Client.Markers;
using Robust.Shared.Enums;
using Robust.Shared.Map.Components;

namespace Content.Arcane.Client.Fishing;

public sealed partial class FishingZoneOverlay(
    IEntityManager entities,
    MarkerSystem markers,
    SharedTransformSystem transform,
    SharedMapSystem maps,
    SharedFishingWaterSystem water,
    Texture badge,
    Texture rim) : Overlay
{
    private readonly List<Entity<MapGridComponent>> _grids = new();

    public override OverlaySpace Space => OverlaySpace.WorldSpace;

    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        return markers.MarkersVisible;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        DrawProfileCells(args);
        DrawLegacyZones(args);
    }

    private void DrawProfileCells(in OverlayDrawArgs args)
    {
        _grids.Clear();
        var grids = _grids;
        maps.FindGridsIntersecting(args.MapId, args.WorldAABB, ref grids);
        var handle = args.WorldHandle;

        foreach (var grid in grids)
        {
            var cells = maps.GetTilesIntersecting(grid.Owner, grid.Comp, args.WorldAABB);
            handle.SetTransform(transform.GetWorldMatrix(grid.Owner));
            while (cells.MoveNext(out var cell))
            {
                if (!water.TryGetWater(grid, cell.GridIndices, out _, out var profile) || profile is null)
                    continue;

                var size = new Vector2(grid.Comp.TileSize);
                var rect = Box2.FromDimensions((Vector2) cell.GridIndices * size, size);
                handle.DrawTextureRect(badge, rect);
                handle.DrawTextureRect(rim, rect, profile.RimColor);
            }
        }

        handle.SetTransform(Matrix3x2.Identity);
    }

    private void DrawLegacyZones(in OverlayDrawArgs args)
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
