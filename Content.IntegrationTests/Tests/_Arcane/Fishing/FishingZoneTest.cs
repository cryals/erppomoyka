#nullable enable
using System.Linq;
using System.Numerics;
using Content.Arcane.Server.Fishing;
using Content.Arcane.Shared.Fishing;
using Content.Goobstation.Shared.Fishing.Components;
using Content.Goobstation.Shared.Fishing.Events;
using Content.IntegrationTests.Fixtures;
using Content.Shared.EntityTable;
using Content.Shared.EntityTable.EntitySelectors;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Throwing;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._Arcane.Fishing;

[TestOf(typeof(FishingZoneSystem))]
public sealed class FishingZoneTest : GameTest
{
    [TestCase(false)]
    [TestCase(true)]
    public async Task SettledFloatUsesTheBreezeBayZoneUnlessTheWaitExpired(bool expired)
    {
        await Pair.CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            var zones = SEntMan.System<FishingZoneSystem>();
            var maps = SEntMan.System<SharedMapSystem>();
            var loader = SEntMan.System<MapLoaderSystem>();
            var physics = SEntMan.System<SharedPhysicsSystem>();
            var hands = SEntMan.System<SharedHandsSystem>();
            var otherMap = maps.CreateMap(out var mapId);

            try
            {
                var path = new ResPath("/Maps/_Arcane/Bitrun/breeze-bay.yml");
                Assert.That(loader.TryLoadGrid(mapId, path, out var loadedGrid), Is.True);
                var grid = loadedGrid!.Value.Owner;
                var center = new EntityCoordinates(grid, new Vector2(7.5f, -11.5f));
                var fisher = SSpawnAtPosition("MobHuman", center.Offset(new Vector2(0f, 1f)));
                var rod = SSpawnAtPosition("FishingRod", center);
                Assert.That(hands.TryPickup(fisher, rod, checkActionBlocker: false, animate: false), Is.True);
                var lure = SSpawnAtPosition("FishingLure", center);
                SComp<FishingRodComponent>(rod).FishingLure = lure;
                var lureComp = SEntMan.EnsureComponent<FishingLureComponent>(lure);
                lureComp.FishingRod = rod;
                lureComp.Fisher = fisher;

                var thrown = SEntMan.EnsureComponent<ThrownItemComponent>(lure);
                thrown.Thrower = fisher;
                var landing = new LandEvent(fisher, false);
                SEntMan.EventBus.RaiseLocalEvent(lure, ref landing);
                var stopped = new StopThrowEvent(fisher);
                SEntMan.EventBus.RaiseLocalEvent(lure, ref stopped);
                Assert.That(SEntMan.HasComponent<ActiveFishingRodComponent>(rod), Is.False,
                    "Passing through water, or stopping before landing, must not start a bite.");

                Assert.That(zones.TryGetZone(lure, out var zone), Is.True);
                Assert.That(zones.TryGetZone(SSpawnAtPosition(null,
                    new EntityCoordinates(grid, new Vector2(12.5f, -11.5f))), out _), Is.False,
                    "The pier inside the rectangle cannot fish.");
                var foreignGrid = TestMap!.Grid;
                maps.SetTile(foreignGrid, foreignGrid.Comp, new Vector2i(7, -12), TestMap.Tile.Tile);
                var foreignPosition = new EntityCoordinates(foreignGrid, center.Position);
                SSpawnAtPosition("ArcaneFishingZoneWater", foreignPosition);
                Assert.That(zones.TryGetZone(SSpawnAtPosition(null, foreignPosition), out _), Is.False,
                    "Identical designated water on another map cannot enter Breeze Bay.");

                var bounds = SComp<FishingZoneComponent>(zone.Owner).Bounds;
                SComp<FishingZoneComponent>(zone.Owner).Bounds = bounds.Translated(new Vector2(50f, 0f));
                Assert.That(zones.TryGetZone(lure, out _), Is.False,
                    "Designated water outside the rectangle cannot fish.");
                SComp<FishingZoneComponent>(zone.Owner).Bounds = bounds;

                thrown.Landed = true;
                physics.SetLinearVelocity(lure, Vector2.UnitX);
                SEntMan.System<ThrownItemSystem>().StopThrow(lure, thrown);
                Assert.That(SEntMan.HasComponent<ActiveFishingRodComponent>(rod), Is.False,
                    "A sliding float has not settled.");
                var pending = SComp<PendingFishingZoneLandingComponent>(lure);
                Assert.That(pending.ExpiresAt, Is.GreaterThan(SGameTiming.CurTime));
                if (expired)
                    pending.ExpiresAt = SGameTiming.CurTime;

                physics.SetLinearVelocity(lure, Vector2.Zero);
                zones.Update(0f);
                if (expired)
                {
                    Assert.That(SEntMan.HasComponent<ActiveFishingRodComponent>(rod), Is.False);
                    return;
                }

                var active = SComp<ActiveFishingRodComponent>(rod);
                Assert.That(active.Fish, Is.Not.Null);
                Assert.That(active.FishingStartTime, Is.Not.Null);
                Assert.That(lureComp.AttachedEntity, Is.Null, "The lure must not attach to an object.");
            }
            finally
            {
                maps.DeleteMap(mapId);
            }
        });
    }

    [TestCase("FloorWaterEntity", true)]
    [TestCase("FishingSpotWater", true)]
    [TestCase("FloorWaterEntity", false)]
    [TestCase("FishingSpotWater", false)]
    public async Task LegacyCollisionOnlyStartsFishingOnUnmigratedGrids(string prototype, bool migrated)
    {
        await Pair.CreateTestMap();
        var domain = MapId.Nullspace;
        var rod = EntityUid.Invalid;
        var water = EntityUid.Invalid;

        try
        {
            await Server.WaitAssertion(() =>
            {
                var maps = SEntMan.System<SharedMapSystem>();
                maps.CreateMap(out domain, runMapInit: true);
                var loader = SEntMan.System<MapLoaderSystem>();
                var path = new ResPath("/Maps/_Arcane/Bitrun/fishing/lone-star-lake.yml");
                Assert.That(loader.TryLoadGrid(domain, path, out var loadedGrid), Is.True);
                var grid = loadedGrid!.Value.Owner;
                if (!migrated)
                    SEntMan.RemoveComponent<FishingWaterProfileGridComponent>(grid);

                var origin = new EntityCoordinates(grid, new Vector2(9.5f, 21.5f));
                var target = origin.Offset(new Vector2(2f, 0f));
                water = SSpawnAtPosition(prototype, target);
                var fisher = SSpawnAtPosition("MobHuman", origin);
                rod = SSpawnAtPosition("FishingRod", origin);
                Assert.That(SEntMan.System<SharedHandsSystem>().TryPickup(
                    fisher, rod, checkActionBlocker: false, animate: false), Is.True);

                var action = new ThrowFishingLureActionEvent { Performer = fisher, Target = target };
                SEntMan.EventBus.RaiseLocalEvent(rod, action);
                var lure = SComp<FishingRodComponent>(rod).FishingLure;
                Assert.That(lure, Is.Not.Null);
                SComp<FishingLureComponent>(lure!.Value).NextUpdate = TimeSpan.MaxValue;
            });

            await Pair.RunTicksSync(240);
            await Server.WaitAssertion(() =>
            {
                var lure = SComp<FishingRodComponent>(rod).FishingLure!.Value;
                var attached = SComp<FishingLureComponent>(lure).AttachedEntity;
                if (migrated)
                {
                    Assert.That(attached, Is.Null);
                    Assert.That(SEntMan.HasComponent<ActiveFishingRodComponent>(rod), Is.False);
                }
                else
                {
                    Assert.That(attached, Is.EqualTo(water));
                    Assert.That(SEntMan.HasComponent<ActiveFishingRodComponent>(rod), Is.True);
                }
            });
        }
        finally
        {
            if (domain != MapId.Nullspace)
                await Server.WaitPost(() => SEntMan.System<SharedMapSystem>().DeleteMap(domain));
        }
    }

    [TestCase("breeze-bay.yml", 6.5f, -11.5f, 2f, null, null)]
    [TestCase("fishing/lone-star-lake.yml", 10.5f, 11.5f, -2f, "ArcaneLoneStarCoveFishingWater", "ArcaneLoneStarCoveFishTable")]
    [TestCase("fishing/lone-star-lake.yml", 29.5f, 13.5f, -3f, "ArcaneLoneStarDamFishingWater", "ArcaneLoneStarDamFishTable")]
    public async Task RodActionDoesNotRequireATargetEntity(
        string map, float x, float y, float offset, string? waterPrototype, string? tablePrototype)
    {
        await Pair.CreateTestMap();
        var domain = MapId.Nullspace;
        var rod = EntityUid.Invalid;

        try
        {
            await Server.WaitAssertion(() =>
            {
                var maps = SEntMan.System<SharedMapSystem>();
                maps.CreateMap(out domain, runMapInit: true);
                var loader = SEntMan.System<MapLoaderSystem>();
                var path = new ResPath($"/Maps/_Arcane/Bitrun/{map}");
                Assert.That(loader.TryLoadGrid(domain, path, out var loadedGrid), Is.True);
                var grid = loadedGrid!.Value.Owner;
                var origin = new EntityCoordinates(grid, new Vector2(x, y));
                var fisher = SSpawnAtPosition("MobHuman", origin);
                rod = SSpawnAtPosition("FishingRod", origin);
                Assert.That(SEntMan.System<SharedHandsSystem>().TryPickup(
                    fisher, rod, checkActionBlocker: false, animate: false), Is.True);

                var action = new ThrowFishingLureActionEvent
                {
                    Performer = fisher,
                    Target = origin.Offset(new Vector2(offset, 0f)),
                };
                SEntMan.EventBus.RaiseLocalEvent(rod, action);
                var lure = SComp<FishingRodComponent>(rod).FishingLure;
                Assert.That(lure, Is.Not.Null);
                Assert.That(SEntMan.HasComponent<ThrownItemComponent>(lure!.Value), Is.True);
                Assert.That(SEntMan.HasComponent<ActiveFishingRodComponent>(rod), Is.False);
                // The simulated cast has no player session. Disable only the unrelated ownership poll.
                SComp<FishingLureComponent>(lure.Value).NextUpdate = TimeSpan.MaxValue;
            });

            await Pair.RunTicksSync(240);
            await Server.WaitAssertion(() =>
            {
                var lure = SComp<FishingRodComponent>(rod).FishingLure!.Value;
                Assert.That(SEntMan.HasComponent<ThrownItemComponent>(lure), Is.False);
                Assert.That(SComp<FishingLureComponent>(lure).AttachedEntity, Is.Null);
                var caught = SComp<ActiveFishingRodComponent>(rod).Fish;
                Assert.That(caught, Is.Not.Null);
                if (waterPrototype is null)
                    return; // Breeze Bay still uses its legacy area selector.

                var zones = SEntMan.System<FishingZoneSystem>();
                Assert.That(zones.TryGetZone(lure, out var zone), Is.True);
                Assert.That(SComp<MetaDataComponent>(zone.Owner).EntityPrototype?.ID, Is.EqualTo(waterPrototype));

                Assert.That(zone.Comp.FishList, Is.TypeOf<NestedSelector>());
                var selector = (NestedSelector) zone.Comp.FishList!;
                Assert.That(selector.TableId.Id, Is.EqualTo(tablePrototype));

                var expectedTable = SProtoMan.Index<EntityTablePrototype>(selector.TableId.Id);
                var tables = SEntMan.System<EntityTableSystem>();
                var possibleFish = tables.ListSpawns(expectedTable.Table).Where(entry => entry.Item2 > 0).Select(entry => entry.spawn.Id);
                Assert.That(possibleFish, Does.Contain(caught!.Value.Id));
            });
        }
        finally
        {
            if (domain != MapId.Nullspace)
                await Server.WaitPost(() => SEntMan.System<SharedMapSystem>().DeleteMap(domain));
        }
    }
}
