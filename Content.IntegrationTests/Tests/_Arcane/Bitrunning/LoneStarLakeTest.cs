#nullable enable
using System.Numerics;
using Content.Arcane.Server.Bitrunning.Systems;
using Content.Arcane.Server.Fishing;
using Content.Arcane.Shared.Bitrunning;
using Content.Arcane.Shared.Bitrunning.Components;
using Content.Arcane.Shared.Bitrunning.Prototypes;
using Content.IntegrationTests.Fixtures;
using Content.Server.Atmos.EntitySystems;
using Content.Shared.Atmos;
using Content.Shared.Gravity;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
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
                Assert.That(connection.SpawnCoordinates, Is.EqualTo(At(grid, 10.5f, 21.5f)));
                Assert.That(connection.ExitCoordinates, Is.EqualTo(At(grid, 10.5f, 23.5f)));
                Assert.That(connection.CacheCoordinates, Is.EqualTo(At(grid, 12.5f, 22.5f)));
                Assert.That(connection.HasExplicitCacheMarker, Is.True);

                var atmos = SEntMan.System<AtmosphereSystem>();
                Assert.That(SComp<GravityComponent>(grid).Enabled, Is.True);
                foreach (var tile in new[] { (10.5f, 21.5f), (10.5f, 13.5f), (28.5f, 13.5f), (10.5f, 23.5f) })
                {
                    var air = atmos.GetTileMixture(Probe(tile.Item1, tile.Item2));
                    Assert.That(air, Is.Not.Null);
                    Assert.That(air!.Pressure, Is.InRange(90f, 110f));
                    Assert.That(air.GetMoles(Gas.Oxygen), Is.GreaterThan(20f));
                }

                var zones = SEntMan.System<FishingZoneSystem>();
                AssertBank(8.5f, 11.5f, "ArcaneLoneStarCoveFishingZone");
                AssertBank(26.5f, 13.5f, "ArcaneLoneStarDamFishingZone");

                Assert.That(zones.TryGetZone(Probe(10.5f, 13.5f), out _), Is.False, "The wooden pier is dry.");
                Assert.That(zones.TryGetZone(Probe(29.5f, 13.5f), out _), Is.False, "The dam is dry.");
                Assert.That(zones.TryGetZone(Probe(15.5f, 3.5f), out _), Is.False, "Water outside the cove bounds has no catch.");

                var transform = SEntMan.System<SharedTransformSystem>();
                transform.SetLocalRotation(grid, Angle.FromDegrees(90));
                AssertBank(8.5f, 11.5f, "ArcaneLoneStarCoveFishingZone");
                AssertBank(26.5f, 13.5f, "ArcaneLoneStarDamFishingZone");

                EntityUid Probe(float x, float y) => SSpawnAtPosition(null, At(grid, x, y));

                void AssertBank(float x, float y, string expected)
                {
                    Assert.That(zones.TryGetZone(Probe(x, y), out var zone), Is.True);
                    Assert.That(SComp<MetaDataComponent>(zone.Owner).EntityPrototype?.ID, Is.EqualTo(expected));
                }
            }
            finally
            {
                quantum.StopDomain((server, connection), immediate: true);
            }
        });
    }

    private static EntityCoordinates At(EntityUid grid, float x, float y) => new(grid, new Vector2(x, y));
}
