#nullable enable

using System.Linq;
using Content.Goobstation.Shared.Fishing.Components;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Power.EntitySystems;
using Content.Server.Research.Systems;
using Content.Server.Station.Systems;
using Content.Shared.Atmos;
using Content.Shared.Inventory;
using Content.Shared.Research.Components;
using Content.Shared.Station;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._Arcane.Fishing;

/// <summary>
/// A private physical specimen matches the same existing AnyFish and RareFish scans as the public comparator.
/// Uses a real stock research console and linked station R&D server, not a direct scan,
/// point grant, forced experiment completion, catch receipt or recipe unlock.
/// </summary>
public sealed class RedtailCatfishResearchParityTest : InteractionTest
{
    private const string Candidate = "ArcaneFishRedtailCatfish";
    private const string Comparator = "ArcaneFishAfricanSharptoothCatfish";
    private const string Ordinary = "ScanningFish";
    private const string Rare = "ScanningFishSecond";

    protected override string PlayerPrototype => "MobHuman";

    [Test]
    public async Task ActualResearchConsoleCountsBothExistingExperimentsOnceAndNeverCountsFilletsOrRepeats()
    {
        EntityUid server = default, console = default, station = default;
        var accepted = new List<NetEntity>();
        var initialGeneral = 0;
        var initialExperimental = 0;
        NetEntity consoleNet = default;
        NetCoordinates consoleCoords = default;
        try
        {
            await Server.WaitAssertion(() =>
            {
                var gas = new float[Atmospherics.AdjustedNumberOfGases];
                gas[(int) Gas.Oxygen] = 21.824779f;
                gas[(int) Gas.Nitrogen] = 82.10312f;
                Server.System<AtmosphereSystem>().SetMapAtmosphere(MapData.MapUid, false,
                    new GasMixture(gas, Atmospherics.T20C));
                var plating = new Tile(Server.ResolveDependency<ITileDefinitionManager>()["Plating"].TileId);
                var cells = new List<(Vector2i, Tile)>();
                for (var x = -2; x <= 2; x++)
                for (var y = -2; y <= 2; y++)
                    cells.Add((new Vector2i(x, y), plating));
                Server.System<SharedMapSystem>().SetTiles(MapData.Grid.Owner, MapData.Grid.Comp, cells);
                station = Server.System<ServerStationSystem>().InitializeNewStation(new StationConfig
                {
                    StationPrototype = "TestStation", StationComponentOverrides = new(),
                }, [MapData.Grid.Owner], "Private Redtail catfish research QA");
                var origin = MapData.GridCoords.Offset(new Vector2(0.5f, 0.5f));
                Transform.SetCoordinates(SPlayer, origin);
                PlayerCoords = SEntMan.GetNetCoordinates(origin);
                foreach (var coord in new[] { (-2, 0), (-1, 0), (0, 0), (1, 0), (0, -1) })
                    SSpawnAtPosition("CableApcExtension", origin.Offset(new Vector2(coord.Item1, coord.Item2)));
                SSpawnAtPosition("APCHyperCapacity", origin.Offset(-Vector2.UnitY));
                server = SSpawnAtPosition("ResearchAndDevelopmentServer", origin.Offset(-2 * Vector2.UnitX));
                var card = SSpawnAtPosition("RDIDCard", origin);
                Assert.That(Server.System<InventorySystem>().TryEquip(SPlayer, card, "id", force: true));
            });
            consoleNet = await SpawnTarget("ComputerResearchAndDevelopment");
            console = SGetEntity(consoleNet);
            consoleCoords = TargetCoords;
            await RunTicks(32);
            await Server.WaitAssertion(() =>
            {
                var research = Server.System<ResearchSystem>();
                Assert.That(Server.System<ServerStationSystem>().GetOwningStation(server), Is.EqualTo(station));
                Assert.That(Server.System<ServerStationSystem>().GetOwningStation(console), Is.EqualTo(station));
                Assert.That(Server.System<PowerReceiverSystem>().IsPowered(server), Is.True);
                Assert.That(Server.System<PowerReceiverSystem>().IsPowered(console), Is.True);
                Assert.That(research.TryGetClientServer(console, out var linked, out _), Is.True);
                Assert.That(linked, Is.EqualTo(server));
                var db = SComp<TechnologyDatabaseComponent>(server);
                Assert.That(db.ActiveExperiments, Does.Contain(Ordinary).And.Contain(Rare));
                Assert.That(db.CompletedExperiments, Does.Not.Contain(Ordinary).And.Not.Contain(Rare));

                // Disable only passive generation to measure real rewards; no points or experiments are seeded.
                SEntMan.EnsureComponent<ResearchServerControlStatusComponent>(server).GenerationEnabled = false;
                Assert.That(research.GetPointGenerationPerSecond(server), Is.Empty);
                initialGeneral = Balance("General");
                initialExperimental = Balance("Experimental");
            });
            await AssertProgress();

            // First actual candidate, then the same original in hand a second time.
            var first = await PlaceInHands(Candidate);
            await ScanNew(first, Candidate);
            await Interact();
            await AssertProgress();
            await Drop();

            // Ordinary knife interaction consumes that real previously scanned fish.
            // None of its three actual fillets is an additional whole or rare research sample.
            HashSet<EntityUid> before = [];
            await Server.WaitAssertion(() =>
            {
                before = FindFillets();
                Assert.That(SEntMan.Deleted(ToServer(first)), Is.False);
                TargetCoords = SEntMan.GetNetCoordinates(SComp<TransformComponent>(ToServer(first)).Coordinates);
            });
            Target = first;
            await InteractUsing("KitchenKnife");
            AssertDeleted(first);
            NetEntity[] fillets = [];
            await Server.WaitAssertion(() =>
            {
                var outputs = FindFillets().Except(before).ToArray();
                Assert.That(outputs.Length, Is.EqualTo(3));
                Assert.That(outputs.Distinct().Count(), Is.EqualTo(3));
                foreach (var output in outputs)
                {
                    Assert.That(Meta(output).EntityPrototype?.ID, Is.EqualTo("FoodMeatFish"));
                    Assert.That(SEntMan.HasComponent<FishComponent>(output), Is.False);
                }
                fillets = outputs.Select(uid => SEntMan.GetNetEntity(uid)).ToArray();
            });
            await Drop();
            foreach (var fillet in fillets)
            {
                await Pickup(fillet, deleteHeld: false);
                Target = consoleNet;
                TargetCoords = consoleCoords;
                await Interact();
                await AssertProgress();
                await Drop();
            }

            // The existing public comparator is the second qualifying whole fish: it completes
            // RareFish, while AnyFish remains 2/3. A different original RedtailCatfish UID completes AnyFish only.
            var second = await PlaceInHands(Comparator);
            await ScanNew(second, Comparator);
            await Drop();
            var third = await PlaceInHands(Candidate);
            await ScanNew(third, Candidate);
            await Interact();
            await AssertProgress();
            await Drop();

            // Even another distinct qualifying specimen cannot finish either completed experiment twice.
            var fourth = await PlaceInHands(Candidate);
            await Server.WaitAssertion(() =>
            {
                Assert.That(accepted, Does.Not.Contain(fourth));
                Assert.That(fillets, Does.Not.Contain(fourth));
                Assert.That(accepted.Distinct().Count(), Is.EqualTo(3));
                Assert.That(SEntMan.Deleted(ToServer(second)), Is.False);
                Assert.That(SEntMan.Deleted(ToServer(third)), Is.False);
                Assert.That(Meta(ToServer(fourth)).EntityPrototype?.ID, Is.EqualTo(Candidate));
            });
            Target = consoleNet;
            TargetCoords = consoleCoords;
            await Interact();
            await AssertProgress();
            await Drop();
        }
        finally
        {
            await Server.WaitPost(() =>
            {
                if (station.IsValid() && !SEntMan.Deleted(station))
                    Server.System<ServerStationSystem>().DeleteStation(station);
            });
        }

        int Balance(string type)
            => SComp<ResearchServerComponent>(server).PointBalances
                .Where(balance => balance.Type == type).Sum(balance => balance.Amount);

        HashSet<EntityUid> FindFillets()
        {
            HashSet<EntityUid> result = [];
            var query = SEntMan.AllEntityQueryEnumerator<MetaDataComponent, TransformComponent>();
            while (query.MoveNext(out var uid, out var metadata, out var transform))
                if (metadata.EntityPrototype?.ID == "FoodMeatFish" && transform.MapUid == MapData.MapUid)
                    result.Add(uid);
            return result;
        }

        async Task ScanNew(NetEntity original, string prototype)
        {
            await Server.WaitAssertion(() =>
            {
                var uid = ToServer(original);
                Assert.That(HandSys.GetActiveItem((SPlayer, Hands)), Is.EqualTo(uid));
                Assert.That(SEntMan.Deleted(uid), Is.False);
                Assert.That(Meta(uid).EntityPrototype?.ID, Is.EqualTo(prototype));
                Assert.That(SComp<FishComponent>(uid).FishDifficulty, Is.EqualTo(0.036f).Within(0.000001f));
                Assert.That(accepted, Does.Not.Contain(original));
                accepted.Add(original);
            });
            Target = consoleNet;
            TargetCoords = consoleCoords;
            await Interact();
            await AssertProgress();
        }

        async Task AssertProgress()
        {
            await Server.WaitAssertion(() =>
            {
                var db = SComp<TechnologyDatabaseComponent>(server);
                var ordinary = db.ExperimentProgress.Single(p => p.ExperimentId == Ordinary);
                var rare = db.ExperimentProgress.Single(p => p.ExperimentId == Rare);
                Assert.That(ordinary.Target, Is.EqualTo(3));
                Assert.That(ordinary.Progress, Is.EqualTo(accepted.Count));
                Assert.That(ordinary.ScannedEntities, Is.EquivalentTo(accepted));
                Assert.That(rare.Target, Is.EqualTo(2));
                // The actual existing threshold is 0.035. This 0.036 local tuple qualifies for both,
                // and the completed RareFish experiment retains exactly the first two original UIDs.
                Assert.That(rare.Progress, Is.EqualTo(Math.Min(accepted.Count, 2)));
                Assert.That(rare.ScannedEntities, Is.EquivalentTo(accepted.Take(2)));
                Assert.That(db.CompletedExperiments.Count(id => id == Rare),
                    Is.EqualTo(accepted.Count >= 2 ? 1 : 0));
                if (accepted.Count < 2)
                    Assert.That(db.ActiveExperiments, Does.Contain(Rare));
                else
                    Assert.That(db.ActiveExperiments, Does.Not.Contain(Rare));
                Assert.That(db.CompletedExperiments.Count(id => id == Ordinary),
                    Is.EqualTo(accepted.Count == 3 ? 1 : 0));
                if (accepted.Count < 3)
                    Assert.That(db.ActiveExperiments, Does.Contain(Ordinary));
                else
                    Assert.That(db.ActiveExperiments, Does.Not.Contain(Ordinary));
                var completed = (accepted.Count >= 2 ? 1 : 0) + (accepted.Count == 3 ? 1 : 0);
                Assert.That(Balance("General") - initialGeneral, Is.EqualTo(500 * completed));
                Assert.That(Balance("Experimental") - initialExperimental, Is.EqualTo(150 * completed));
                Assert.That(SComp<ResearchServerComponent>(server).Points, Is.EqualTo(Balance("General")));
            });
        }
    }
}
