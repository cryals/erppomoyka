using Content.Arcane.Shared.Bitrunning.Components;
using Content.Shared.Construction;
using Content.Shared.Construction.Conditions;
using Content.Shared.Construction.EntitySystems;
using Content.Shared.Maps;
using Content.Shared.Physics;
using JetBrains.Annotations;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.Arcane.Shared.Fishing.Logistics;

/// <summary>
/// One machine-sized rack occupies one sturdy, unobstructed tile. Recheck after the native
/// construction delay so another machine or a removed floor cannot create an overlapping rack.
/// </summary>
[UsedImplicitly, DataDefinition]
public sealed partial class FishingRackBuildSpace : IConstructionCondition
{
    public bool RecheckOnCompletion => true;

    public bool Condition(EntityUid user, EntityCoordinates location, Direction direction)
    {
        var entities = IoCManager.Resolve<IEntityManager>();
        if (!entities.TrySystem<TurfSystem>(out var turf) ||
            !entities.TrySystem<AnchorableSystem>(out var anchors) ||
            turf.GetTileRef(location) is not { } tile ||
            !entities.TryGetComponent<MapGridComponent>(tile.GridUid, out var grid) ||
            !entities.TryGetComponent(tile.GridUid, out TransformComponent? gridTransform) ||
            gridTransform.MapUid is not { } map)
        {
            return false;
        }

        // The current public policy is non-domain stock, not a universal StationMember test.
        // This marker is server-owned; the client may show a preview that the server refuses.
        if (entities.HasComponent<BitrunningDomainRuntimeComponent>(map) ||
            entities.HasComponent<BitrunningDomainRuntimeComponent>(user))
        {
            return false;
        }

        return anchors.TileFree((tile.GridUid, grid), tile.GridIndices,
                   (int) CollisionGroup.MachineLayer, (int) CollisionGroup.MachineMask) &&
               turf.IsSturdyFloorClear(location, CollisionGroup.MachineMask);
    }

    public ConstructionGuideEntry GenerateGuideEntry() => new()
    {
        Localization = "fishing-rack-build-floor",
    };
}
