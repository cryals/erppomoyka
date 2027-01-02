using Content.Arcane.Server.Fishing.Weather;
using Content.Arcane.Shared.Fishing;
using Content.Goobstation.Shared.Fishing.Components;
using Content.Goobstation.Shared.Fishing.Systems;
using Content.Shared.Throwing;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics.Components;
using Robust.Shared.Timing;

namespace Content.Arcane.Server.Fishing;

/// <summary>
/// Resolves a settled fishing lure against map-authored fishing zones.
/// </summary>
public sealed partial class FishingZoneSystem : EntitySystem
{
    private const float SettledSpeedSquared = 0.01f;
    private static readonly TimeSpan SettlementTimeout = TimeSpan.FromSeconds(8);

    [Dependency] private FishingMapEnvironmentSystem _environment = default!;
    [Dependency] private SharedFishingSystem _fishing = default!;
    [Dependency] private FloatCycleSystem _floatCycle = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedFishingWaterSystem _water = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<FishingLureComponent, StopThrowEvent>(OnLureStopped);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        var pending = EntityQueryEnumerator<PendingFishingZoneLandingComponent, FishingLureComponent, PhysicsComponent>();
        while (pending.MoveNext(out var uid, out var landing, out var lure, out var body))
        {
            if (now >= landing.ExpiresAt)
            {
                RemCompDeferred(uid, landing);
                continue;
            }

            if (HasComp<ThrownItemComponent>(uid) || !IsSettled(body))
                continue;

            RemCompDeferred(uid, landing);
            ResolveSettledLure((uid, lure));
        }
    }

    private void OnLureStopped(Entity<FishingLureComponent> lure, ref StopThrowEvent args)
    {
        if (args.User != lure.Comp.Fisher ||
            !TryComp(lure, out ThrownItemComponent? thrown) ||
            !thrown.Landed ||
            !TryComp(lure, out PhysicsComponent? body))
        {
            return;
        }

        // Stopping a throw ends its airborne phase, but the object can still slide on the ground.
        if (!IsSettled(body))
        {
            EnsureComp<PendingFishingZoneLandingComponent>(lure).ExpiresAt = _timing.CurTime + SettlementTimeout;
            return;
        }

        RemCompDeferred<PendingFishingZoneLandingComponent>(lure);
        ResolveSettledLure(lure);
    }

    private static bool IsSettled(PhysicsComponent body)
    {
        return body.BodyStatus == BodyStatus.OnGround && body.LinearVelocity.LengthSquared() <= SettledSpeedSquared;
    }

    private void ResolveSettledLure(Entity<FishingLureComponent> lure)
    {
        if (lure.Comp.ExternalCycle)
        {
            _floatCycle.OnSettled(lure);
            return;
        }

        // The exact explicit projection test map never falls back to generic legacy
        // settlement after its source is retired. Ordinary TX and station maps are unchanged.
        var projection=EntityManager.System<PrivateStationFloatProjectionSystem>();
        if(projection.InPrivateProjectionMap(lure.Owner)||projection.InPrivateProjectionMap(lure.Comp.Fisher))return;
        var typed=EntityManager.System<PublicTexasProjectionResultSystem>();
        if(typed.IsProtectedEntity(lure.Owner)||typed.IsProtectedEntity(lure.Comp.FishingRod)||typed.IsRunForActor(lure.Comp.Fisher))return;
        var e3 = EntityManager.System<PrivateEmeraldE3LeaseSystem>();
        if (e3.IsE3Evidence(lure.Owner) || e3.IsE3Evidence(lure.Comp.FishingRod) || e3.IsE3Evidence(lure.Comp.Fisher))
            return;
        if (!TryGetZone(lure.Owner, out var zone))
            return;

        if (e3.IsE3Evidence(zone.Owner)) return;

        // Mudwater's explicit loaner pilot may not be bypassed through legacy settlement.
        if (MudwaterLoanerRuntimeComponent.IsPublicWater(MetaData(zone.Owner).EntityPrototype?.ID))
            return;

        if (_environment.TryGetConditions(Transform(lure).MapID, out var conditions))
            _fishing.TryStartZoneFishing(lure, zone.Comp, (float) conditions.BiteMultiplier, conditions.LinePressure);
        else
            _fishing.TryStartZoneFishing(lure, zone.Comp);
    }

    /// <summary>
    /// Finds the containing zone for an entity on a designated water tile.
    /// </summary>
    public bool TryGetZone(EntityUid entity, out Entity<FishingSpotComponent> zone)
    {
        zone = default;
        var xform = Transform(entity);
        if (xform.GridUid is not { } gridUid ||
            !TryComp<MapGridComponent>(gridUid, out var grid))
        {
            return false;
        }

        var tile = _map.TileIndicesFor(gridUid, grid, xform.Coordinates);
        if (!_water.TryGetWater((gridUid, grid), tile, out var water, out var profile))
            return false;

        if (profile is not null)
        {
            if (!TryComp<FishingSpotComponent>(water, out var profiledSpot) || !profiledSpot.ZoneWater)
                return false;

            zone = (water, profiledSpot);
            return true;
        }

        // Old maps can still use their rectangular zones. Clearing a cell on a migrated map
        // must not silently restore either rectangle or collision-based fishing.
        if (HasComp<FishingWaterProfileGridComponent>(gridUid))
            return false;

        var position = _transform.GetWorldPosition(xform);
        var zones = EntityQueryEnumerator<FishingZoneComponent, FishingSpotComponent, TransformComponent>();
        var smallestArea = float.PositiveInfinity;
        while (zones.MoveNext(out var uid, out var area, out var spot, out var marker))
        {
            if (marker.GridUid != gridUid || !marker.Anchored)
                continue;

            var relativePosition = Vector2.Transform(position, _transform.GetInvWorldMatrix(marker));
            if (!area.Bounds.Contains(relativePosition))
                continue;

            var size = area.Bounds.Width * area.Bounds.Height;
            if (size > smallestArea || (size == smallestArea && uid.CompareTo(zone.Owner) >= 0))
                continue;

            smallestArea = size;
            zone = (uid, spot);
        }

        return zone.Owner.IsValid();
    }
}
