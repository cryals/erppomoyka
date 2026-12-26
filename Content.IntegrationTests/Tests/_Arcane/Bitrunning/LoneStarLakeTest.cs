#nullable enable
using System.Linq;
using System.Numerics;
using Content.Arcane.Server.Bitrunning.Systems;
using Content.Arcane.Server.Fishing;
using Content.Arcane.Shared.Bitrunning;
using Content.Arcane.Shared.Bitrunning.Components;
using Content.Arcane.Shared.Bitrunning.Prototypes;
using Content.Arcane.Shared.Fishing;
using Content.Goobstation.Shared.Fishing.Components;
using Content.IntegrationTests.Fixtures;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Power.Components;
using Content.Server.Power.EntitySystems;
using Content.Shared.Atmos;
using Content.Shared.EntityTable;
using Content.Shared.Gravity;
using Content.Shared.Light.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Arcane.Bitrunning;

[TestOf(typeof(QuantumServerSystem))]
public sealed class LoneStarLakeTest : GameTest
{
    private static readonly ProtoId<BitrunningVirtualDomainPrototype> LoneStar = "LoneStarLake";

    [Test]
    public async Task FreeDomainLoadsBothFishingBanksAndResolvesDryReturnMarkers()
    {
        await Pair.CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            var texas = SProtoMan.Index(LoneStar);
            Assert.That(texas.Difficulty, Is.EqualTo(BitrunningDifficulty.Peaceful));
            Assert.That(texas.Cost, Is.Zero);
            Assert.That(texas.IsFishing, Is.True);
            Assert.That(SProtoMan.Index<BitrunningVirtualDomainPrototype>("BreezeBay").IsFishing, Is.False);

            var quantum = SEntMan.System<QuantumServerSystem>();
            var server = SSpawnAtPosition(null, TestMap!.GridCoords);
            var connection = SEntMan.AddComponent<QuantumServerComponent>(server);
            Assert.That(quantum.TryColdBoot(server, texas.ID), Is.True);

            try
            {
                Assert.That(connection.Points, Is.Zero);
                Assert.That(connection.ObjectiveType, Is.EqualTo(BitrunningObjectiveType.CatchFish));
                Assert.That(connection.ObjectiveGoal, Is.EqualTo(5));

                var grid = connection.DomainGridUid!.Value;
                Assert.That(connection.SpawnCoordinates, Is.EqualTo(At(grid, 5.5f, 19.5f)));
                Assert.That(connection.ExitCoordinates, Is.EqualTo(At(grid, 11.5f, 21.5f)));
                Assert.That(connection.CacheCoordinates, Is.EqualTo(At(grid, 7.5f, 19.5f)));
                Assert.That(connection.HasExplicitCacheMarker, Is.True);

                var deliveries = SEntMan.AllEntityQueryEnumerator<BitrunningObjectiveDeliveryPointComponent, TransformComponent>();
                var deliveryPositions = new List<EntityCoordinates>();
                while (deliveries.MoveNext(out _, out _, out var delivery))
                {
                    if (delivery.GridUid == grid)
                        deliveryPositions.Add(delivery.Coordinates);
                }
                Assert.That(deliveryPositions, Is.EquivalentTo(new[] { At(grid, 5.5f, 21.5f), At(grid, 6.5f, 21.5f) }));

                quantum.AddObjectiveProgress(server, 5);
                Assert.That(connection.ObjectiveCompleted, Is.True);
                var entities = SEntMan.AllEntityQueryEnumerator<MetaDataComponent, TransformComponent>();
                var rewards = new List<EntityCoordinates>();
                while (entities.MoveNext(out _, out var metadata, out var entity))
                {
                    if (entity.GridUid == grid && metadata.EntityPrototype?.ID == connection.CompletionRewardCachePrototype.Id)
                        rewards.Add(entity.Coordinates);
                }
                Assert.That(rewards, Is.EqualTo(new[] { At(grid, 7.5f, 19.5f) }));

                var atmos = SEntMan.System<AtmosphereSystem>();
                Assert.That(SComp<GravityComponent>(grid).Enabled, Is.True);
                foreach (var tile in new[] { (10.5f, 21.5f), (10.5f, 13.5f), (28.5f, 13.5f), (6.5f, 18.5f), (8.5f, 20.5f), (5.5f, 19.5f), (10.5f, 23.5f), (11.5f, 21.5f), (7.5f, 19.5f), (10.5f, 22.5f), (11.5f, 20.5f) })
                {
                    var air = atmos.GetTileMixture(Probe(tile.Item1, tile.Item2));
                    Assert.That(air, Is.Not.Null);
                    Assert.That(air!.Pressure, Is.InRange(90f, 110f));
                    Assert.That(air.GetMoles(Gas.Oxygen), Is.GreaterThan(20f));
                }

                var zones = SEntMan.System<FishingZoneSystem>();
                var profileWater = SEntMan.System<SharedFishingWaterSystem>();
                Assert.That(SEntMan.HasComponent<FishingWaterProfileGridComponent>(grid), Is.True);
                var gridComp = SComp<MapGridComponent>(grid);
                var tiles = SEntMan.System<SharedMapSystem>()
                    .GetLocalTilesIntersecting(grid, gridComp, new Box2(0, 0, 41, 28));
                var coveCount = 0;
                var damCount = 0;
                var plainCount = 0;
                while (tiles.MoveNext(out var tile))
                {
                    if (!profileWater.TryGetWater((grid, gridComp), tile.GridIndices, out var water, out var profile))
                        continue;

                    Assert.That(SComp<FishingSpotComponent>(water).ZoneWater, Is.True,
                        "Designated water cannot start collision-based fishing.");
                    if (profile is null)
                    {
                        plainCount++;
                        continue;
                    }

                    switch (profile.Sector.Id)
                    {
                        case "fishing-water-sector-brushy-cove":
                            coveCount++;
                            break;
                        case "fishing-water-sector-earthen-dam":
                            damCount++;
                            break;
                        default:
                            Assert.Fail($"Unexpected sector {profile.Sector}.");
                            break;
                    }
                }
                Assert.That((coveCount, damCount, plainCount), Is.EqualTo((89, 176, 1)));

                var cove = AssertBank(8.5f, 11.5f, "ArcaneLoneStarCoveFishingWater");
                var dam = AssertBank(26.5f, 13.5f, "ArcaneLoneStarDamFishingWater");
                AssertCatchTable(cove,
                    ("BlacktailShiner", 26), ("Bluegill", 24), ("GoldenShiner", 18), ("GrassPickerel", 7),
                    ("GreenSunfish", 14), ("RedearSunfish", 10), ("SpottedBass", 6), ("WhiteCrappie", 10));
                AssertCatchTable(dam,
                    ("BlacktailShiner", 16), ("Bluegill", 19), ("ChannelCatfish", 14), ("GreenSunfish", 10),
                    ("RedearSunfish", 12), ("SmallmouthBuffalo", 9), ("WhiteCrappie", 20));

                Assert.That(zones.TryGetZone(Probe(10.5f, 13.5f), out _), Is.False, "The wooden pier is dry.");
                Assert.That(zones.TryGetZone(Probe(29.5f, 13.5f), out _), Is.False, "The dam is dry.");
                var unmarked = Probe(15.5f, 3.5f);
                SSpawnAtPosition("ArcaneBreezeBayFishingZone", At(grid, 15.5f, 3.5f));
                Assert.That(zones.TryGetZone(unmarked, out _), Is.False,
                    "Unmarked water on a migrated grid cannot use even an overlapping legacy zone.");

                var duplicate = SSpawnAtPosition("ArcaneLoneStarDamFishingWater", At(grid, 8.5f, 11.5f));
                Assert.That(zones.TryGetZone(Probe(8.5f, 11.5f), out _), Is.False, "Stacked water is ambiguous.");
                SEntMan.DeleteEntity(duplicate);


                var transform = SEntMan.System<SharedTransformSystem>();
                transform.SetLocalRotation(grid, Angle.FromDegrees(90));
                AssertBank(8.5f, 11.5f, "ArcaneLoneStarCoveFishingWater");
                AssertBank(26.5f, 13.5f, "ArcaneLoneStarDamFishingWater");

                EntityUid Probe(float x, float y) => SSpawnAtPosition(null, At(grid, x, y));

                EntityUid AssertBank(float x, float y, string expected)
                {
                    Assert.That(zones.TryGetZone(Probe(x, y), out var zone), Is.True);
                    Assert.That(SComp<MetaDataComponent>(zone.Owner).EntityPrototype?.ID, Is.EqualTo(expected));
                    return zone.Owner;
                }

                void AssertCatchTable(EntityUid water, params (string Species, int Weight)[] expected)
                {
                    var spot = SComp<FishingSpotComponent>(water);
                    var table = SEntMan.System<EntityTableSystem>().ListSpawns(spot.FishList)
                        .ToDictionary(entry => entry.spawn, entry => entry.Item2);
                    var total = expected.Sum(entry => entry.Weight);
                    Assert.That(table, Has.Count.EqualTo(expected.Length));

                    foreach (var (species, weight) in expected)
                    {
                        EntProtoId id = "ArcaneFish" + species;
                        Assert.That(table.TryGetValue(id, out var probability), Is.True, id.Id);
                        Assert.That(probability, Is.EqualTo((double) weight / total).Within(1e-6), id.Id);
                        var fish = SSpawnAtPosition(id.Id, At(grid, 10.5f, 21.5f));
                        Assert.That(SEntMan.HasComponent<FishComponent>(fish), Is.True, id.Id);
                        SEntMan.DeleteEntity(fish);
                    }
                }
            }
            finally
            {
                quantum.StopDomain((server, connection), immediate: true);
            }
        });
    }

    [Test]
    public async Task DebugApcPowersAllThreeCabinLightsAfterColdBoot()
    {
        await Pair.CreateTestMap();
        var quantum = SEntMan.System<QuantumServerSystem>();
        EntityUid server = default;
        QuantumServerComponent? connection = null;

        try
        {
            await Server.WaitAssertion(() =>
            {
                server = SSpawnAtPosition(null, TestMap!.GridCoords);
                connection = SEntMan.AddComponent<QuantumServerComponent>(server);
                Assert.That(quantum.TryColdBoot(server, LoneStar.Id), Is.True);
            });
            await Pair.RunTicksSync(180);

            await Server.WaitAssertion(() =>
            {
                var grid = connection!.DomainGridUid!.Value;
                var power = SEntMan.System<PowerReceiverSystem>();
                ApcPowerProviderComponent? provider = null;
                var providers = SEntMan.AllEntityQueryEnumerator<ApcPowerProviderComponent, TransformComponent, MetaDataComponent>();
                while (providers.MoveNext(out _, out var candidate, out var xform, out var metadata))
                {
                    if (xform.GridUid != grid || metadata.EntityPrototype?.ID != "DebugAPCRecharging")
                        continue;

                    Assert.That(provider, Is.Null);
                    Assert.That(xform.Coordinates, Is.EqualTo(At(grid, 6.5f, 26.5f)));
                    provider = candidate;
                }
                Assert.That(provider?.Net, Is.Not.Null);

                var lamps = SEntMan.AllEntityQueryEnumerator<PoweredLightComponent, TransformComponent>();
                var lampPositions = new List<EntityCoordinates>();
                while (lamps.MoveNext(out var uid, out var lamp, out var xform))
                {
                    if (xform.GridUid != grid)
                        continue;

                    var receiver = SComp<ApcPowerReceiverComponent>(uid);
                    Assert.That(receiver.NeedsPower, Is.True);
                    Assert.That(receiver.Provider?.Net, Is.SameAs(provider!.Net));
                    Assert.That(receiver.PowerReceived, Is.GreaterThan(0));
                    Assert.That(power.IsPowered(uid, receiver), Is.True);
                    Assert.That(lamp.CurrentLit, Is.True);
                    lampPositions.Add(xform.Coordinates);
                }

                Assert.That(lampPositions, Is.EquivalentTo(new[] { At(grid, 5.5f, 21.5f), At(grid, 6.5f, 21.5f), At(grid, 10.5f, 21.5f) }));
            });
        }
        finally
        {
            if (connection is not null)
                await Server.WaitPost(() => quantum.StopDomain((server, connection), immediate: true));
        }
    }

    private static EntityCoordinates At(EntityUid grid, float x, float y) => new(grid, new Vector2(x, y));
}
