using Content.Goobstation.Shared.Fishing.Components;
using Content.Goobstation.Shared.Fishing.Events;
using Robust.Shared.Map.Components;

namespace Content.Arcane.Shared.Fishing;

/// <summary>
/// Resolves the map's designated water at one non-empty grid cell for fishing and mapping display.
/// </summary>
public sealed partial class SharedFishingWaterSystem : EntitySystem
{
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private IComponentFactory _factory = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<FishingWaterProfileGridComponent, FishingSpotCollisionAttemptEvent>(OnLegacySpotCollision);
    }

    private static void OnLegacySpotCollision(Entity<FishingWaterProfileGridComponent> grid,
        ref FishingSpotCollisionAttemptEvent args)
    {
        args.Cancelled = true;
    }

    /// <summary>
    /// Finds the only designated water in a non-empty grid cell and returns its prototype profile, if any.
    /// </summary>
    public bool TryGetWater(Entity<MapGridComponent> grid, Vector2i tile, out EntityUid water,
        out FishingWaterProfileComponent? profile)
    {
        water = default;
        profile = null;
        if (!_map.TryGetTile(grid.Comp, tile, out var turf) || turf.IsEmpty)
            return false;

        EntityPrototype? prototype = null;
        foreach (var candidate in _map.GetAnchoredEntities(grid, tile))
        {
            if (TerminatingOrDeleted(candidate) ||
                MetaData(candidate).EntityPrototype is not { } found ||
                !found.TryComp<FishingSpotComponent>(out _, _factory) ||
                found.TryComp<FishingZoneComponent>(out _, _factory))
            {
                continue;
            }

            // Do not choose arbitrarily if a mapper stacked two fishing surfaces on one cell.
            if (prototype is not null)
                return false;

            water = candidate;
            prototype = found;
        }

        if (prototype is null ||
            !prototype.TryComp<FishingSpotComponent>(out var spot, _factory) ||
            !spot.ZoneWater)
        {
            return false;
        }

        prototype.TryComp(out profile, _factory);
        return true;
    }
}
