using System.Linq;
using Content.Arcane.Server.Fishing;
using Content.Arcane.Server.Fishing.Logistics;
using Content.Arcane.Shared.Fishing;
using Content.Arcane.Shared.Fishing.Logistics;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Lathe;
using Content.Server.Power.EntitySystems;
using Content.Server.Research.Systems;
using Content.Shared.Atmos;
using Content.Shared.DeviceLinking;
using Content.Shared.Inventory;
using Content.Shared.Lathe;
using Content.Shared.Materials;
using Content.Shared.Research.Components;
using Content.Shared.Research.Prototypes;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._Arcane.Fishing;

/// <summary>Actual native paid advanced stock. No new fishing cycle or source catch rights.</summary>
public sealed class FishingRatedThreeCraftingTest : InteractionTest
{
    private const string Body = "ArcaneFishingBodyReinforced";
    private const string Reel = "ArcaneFishingTackleReelLowCast";
    private const string Line = "ArcaneFishingTackleLineFluorocarbon";
    private const string Tech = "FishingEquipAdv";
    private const string Experiment = "ScanningFish";
    protected override string PlayerPrototype => "MobHuman";

    [Test]
    public async Task PaidAdvancedWorkbenchPrintsThreeRatedOriginalsAndKeepsFluorocarbonCapacityUnknown()
    {
        EntityUid service = default, bench = default, rack = default, server = default, console = default;
        FishingWorkbenchBoardPrintProbeComponent output = null!;
        FishingWorkbenchBoardPrintProbeComponent serviceOutput = null!;
        string[] materials = ["Steel", "Glass", "Plastic"];
        string[] recipes = [Body, Reel, Line];
        await Server.WaitAssertion(() =>
        {
            var gas = new float[Atmospherics.AdjustedNumberOfGases];
            gas[(int) Gas.Oxygen] = 21.824779f;
            gas[(int) Gas.Nitrogen] = 82.10312f;
            Server.System<AtmosphereSystem>().SetMapAtmosphere(MapData.MapUid, false, new GasMixture(gas, Atmospherics.T20C));
            var plating = new Tile(Server.ResolveDependency<ITileDefinitionManager>()["Plating"].TileId);
            var cells = new List<(Vector2i, Tile)>();
            for (var x = -2; x <= 2; x++)
            for (var y = -2; y <= 2; y++)
                cells.Add((new Vector2i(x, y), plating));
            Server.System<SharedMapSystem>().SetTiles(MapData.Grid.Owner, MapData.Grid.Comp, cells);
            var origin = MapData.GridCoords.Offset(new Vector2(0.5f, 0.5f));
            Transform.SetCoordinates(SPlayer, origin);
            PlayerCoords = SEntMan.GetNetCoordinates(origin);
            foreach (var coord in new[] { (-2, 0), (-2, 1), (-1, 0), (0, 0), (1, 0), (0, 1), (0, -1) })
                SSpawnAtPosition("CableApcExtension", origin.Offset(new Vector2(coord.Item1, coord.Item2)));
            // Stock native finite power; no disabled receivers or generator overrides.
            SSpawnAtPosition("APCHyperCapacity", origin.Offset(-Vector2.UnitY));
            SSpawnAtPosition("APCHyperCapacity", origin.Offset(new Vector2(-2, 1)));
            service = SSpawnAtPosition("ServiceTechFab", origin.Offset(Vector2.UnitY));
            server = SSpawnAtPosition("ResearchAndDevelopmentServer", origin.Offset(-2 * Vector2.UnitX));
            bench = SSpawnAtPosition("ArcaneFishingWorkbench", origin.Offset(-Vector2.UnitX));
            rack = SSpawnAtPosition("ArcaneFishingTackleLoadingRack", origin.Offset(new Vector2(-1, 1)));
            Assert.That(Server.System<SharedDeviceLinkSystem>().ToggleLink(SPlayer, bench, rack,
                FishingDepotSystem.SourcePort, FishingDepotSystem.SinkPort), Is.True);
            output = SEntMan.AddComponent<FishingWorkbenchBoardPrintProbeComponent>(bench);
            serviceOutput = SEntMan.AddComponent<FishingWorkbenchBoardPrintProbeComponent>(service);
            var card = SSpawnAtPosition("RDIDCard", origin);
            Assert.That(Server.System<InventorySystem>().TryEquip(SPlayer, card, "id", force: true));
        });
        var consoleNet = await SpawnTarget("ComputerResearchAndDevelopment");
        console = SGetEntity(consoleNet);
        await RunTicks(32);
        await Server.WaitAssertion(() =>
        {
            VerifyPowered();
            var research = Server.System<ResearchSystem>();
            foreach (var machine in new[] { service, bench, console })
            {
                Assert.That(research.TryGetClientServer(machine, out var linked, out _), Is.True);
                Assert.That(linked, Is.EqualTo(server));
            }
            var db = SComp<TechnologyDatabaseComponent>(server);
            Assert.That(db.ResearchedTechnologies.Any(x => x.Id == "FishingEquip"), Is.True);
            Assert.That(db.ResearchedTechnologies.Any(x => x.Id == Tech), Is.False);
            Assert.That(db.ActiveExperiments, Does.Contain(Experiment));
            AssertAvailable(false);
            CheckRecipe(Body, [100, 100, 200], 4);
            CheckRecipe(Reel, [100, 0, 100], 4);
            CheckRecipe(Line, [0, 0, 100], 2);
            Insert(bench, "SheetSteel1", 1);
            Insert(bench, "SheetGlass1", 1);
            Insert(bench, "SheetPlastic1", 2);
            AssertStocks(bench, [100, 100, 200]);
            // Same actual research path as the existing TeleFloat test.
            SEntMan.EnsureComponent<ResearchServerControlStatusComponent>(server).GenerationEnabled = false;
            Assert.That(research.GetPointGenerationPerSecond(server), Is.Empty);
            research.AddServerPointsByType(server, "General", 5000);
        });

        Target = SEntMan.GetNetEntity(bench);
        await Activate(Target);
        Assert.That(IsUiOpen(LatheUiKey.Key));
        await SendBui(LatheUiKey.Key, new LatheQueueRecipeMessage(Body, 1), Target);
        await RunTicks(32);
        await Server.WaitAssertion(() =>
        {
            Assert.That(output.Count, Is.Zero);
            AssertStocks(bench, [100, 100, 200]);
        });
        await CloseBui(LatheUiKey.Key, Target);

        Target = consoleNet;
        await Activate(consoleNet);
        Assert.That(IsUiOpen(ResearchConsoleUiKey.Key));
        await SendBui(ResearchConsoleUiKey.Key, new ConsoleUnlockTechnologyMessage(Tech), consoleNet);
        await Server.WaitAssertion(() => AssertAvailable(false));
        await CloseBui(ResearchConsoleUiKey.Key, consoleNet);
        await InteractUsing("ArcaneFishBluegill");
        await ExpectProgress(1);
        await Interact();
        await ExpectProgress(1);
        await InteractUsing("ArcaneFishGreenSunfish");
        await ExpectProgress(2);
        await InteractUsing("ArcaneFishBluegill");
        await Server.WaitAssertion(() =>
        {
            Assert.That(SComp<TechnologyDatabaseComponent>(server).CompletedExperiments, Does.Contain(Experiment));
            AssertAvailable(false);
        });
        await Activate(consoleNet);
        Assert.That(IsUiOpen(ResearchConsoleUiKey.Key));
        var before = 0;
        await Server.WaitAssertion(() => before = SComp<ResearchServerComponent>(server).Points);
        await SendBui(ResearchConsoleUiKey.Key, new ConsoleUnlockTechnologyMessage(Tech), consoleNet);
        await Server.WaitAssertion(() =>
        {
            Assert.That(before - SComp<ResearchServerComponent>(server).Points, Is.EqualTo(5000));
            AssertAvailable(true);
            HandSys.DropAll(SPlayer);
            Insert(service, "SheetSteel1", 1);
            Insert(service, "SheetGlass1", 1);
            Insert(service, "SheetPlastic1", 2);
        });
        await CloseBui(ResearchConsoleUiKey.Key, consoleNet);

        // Wrong machine with sufficient materials cannot print the dedicated designs.
        Target = SEntMan.GetNetEntity(service);
        await Activate(Target);
        Assert.That(IsUiOpen(LatheUiKey.Key));
        foreach (var id in recipes)
            await SendBui(LatheUiKey.Key, new LatheQueueRecipeMessage(id, 1), Target);
        await RunTicks(32);
        await Server.WaitAssertion(() =>
        {
            Assert.That(serviceOutput.Count, Is.Zero);
            AssertStocks(service, [100, 100, 200]);
        });
        await CloseBui(LatheUiKey.Key, Target);

        Target = SEntMan.GetNetEntity(bench);
        await Activate(Target);
        Assert.That(IsUiOpen(LatheUiKey.Key));
        var originals = new Dictionary<string, EntityUid>();
        var ordinal = 0;
        foreach (var id in recipes)
        {
            ordinal++;
            if (id == Reel)
                await Server.WaitAssertion(() =>
                {
                    Insert(bench, "SheetSteel1", 1);
                    AssertStocks(bench, [100, 0, 0]);
                });
            if (id == Reel)
            {
                // Missing plastic must not consume steel or generate a partial reel.
                await SendBui(LatheUiKey.Key, new LatheQueueRecipeMessage(id, 1), Target);
                await RunTicks(32);
                await Server.WaitAssertion(() =>
                {
                    Assert.That(output.Count, Is.EqualTo(ordinal - 1));
                    AssertStocks(bench, [100, 0, 0]);
                    Insert(bench, "SheetPlastic1", 1);
                });
            }
            if (id == Line)
                await Server.WaitAssertion(() => Insert(bench, "SheetPlastic1", 1));
            await SendBui(LatheUiKey.Key, new LatheQueueRecipeMessage(id, 1), Target);
            await SendBui(LatheUiKey.Key, new LatheQueueRecipeMessage(id, 1), Target);
            var ready = false;
            for (var i = 0; i < 40 && !ready; i++)
            {
                await RunTicks(16);
                await Server.WaitAssertion(() => ready = output.Count >= ordinal);
            }
            await Server.WaitAssertion(() =>
            {
                Assert.That(output.Count, Is.EqualTo(ordinal), "Exactly one paid original per funded design.");
                var part = output.Output;
                Assert.That(SComp<MetaDataComponent>(part).EntityPrototype?.ID, Is.EqualTo(id));
                Assert.That(originals.Values, Does.Not.Contain(part));
                originals.Add(id, part);
                AssertStocks(bench, [0, 0, 0]);
                Assert.That(HandSys.TryPickupAnyHand(SPlayer, part, animate: false), Is.True);
                Assert.That(Server.System<FishingDepotSystem>().TryDeposit(SPlayer, rack, part),
                    Is.EqualTo(FishingDepotResult.Success));
            });
        }
        await CloseBui(LatheUiKey.Key, Target);
        await Server.WaitAssertion(() =>
        {
            VerifyPowered();
            AssertStocks(service, [100, 100, 200]);
            var actualBody = SComp<FishingRodBodyComponent>(originals[Body]);
            Assert.That(actualBody.Grade, Is.EqualTo(2));
            Assert.That(actualBody.Techniques, Is.EquivalentTo(new[] { FishingTechnique.Spin }));
            var actualReel = SComp<FishingTackleComponent>(originals[Reel]);
            Assert.That(actualReel.Slot, Is.EqualTo(FishingRigSlot.Reel));
            Assert.That(actualReel.Techniques, Is.EquivalentTo(new[] { FishingTechnique.Bottom, FishingTechnique.Spin }));
            var actualLine = SComp<FishingTackleComponent>(originals[Line]);
            Assert.That(actualLine.Slot, Is.EqualTo(FishingRigSlot.Line));
            Assert.That(actualLine.Techniques, Is.EquivalentTo(new[] { FishingTechnique.Float, FishingTechnique.Bottom, FishingTechnique.Spin }));
            Assert.That(FishingGearWikiRatings.Rod(Body), Is.EqualTo(new FishingRodRating(2.6, 1.5, 3.5, 7, 21)));
            Assert.That(FishingGearWikiRatings.Reel(Reel), Is.EqualTo(new FishingReelRating(3, 60, 7.4)));
            Assert.That(FishingGearWikiRatings.Line(Line), Is.EqualTo(new FishingLineRating(FishingLineMaterial.Fluorocarbon, 0.20, 2.70, 150 * 0.9144)));
            Assert.That(FishingGearWikiRatings.Resolve(Body, Reel, Line)!.Value.LoadedLineM, Is.Null);
            Assert.That(FishingGearWikiRatings.Resolve(Body, Reel, "ArcaneFishingTackleLineBraid")!.Value.LoadedLineM, Is.EqualTo(100));
            var view = Server.System<FishingDepotSystem>().GetSnapshot(SPlayer, bench);
            foreach (var original in originals.Values)
                Assert.That(view.Inventory.Count(row => row.Item == SEntMan.GetNetEntity(original)), Is.EqualTo(1));
        });

        void VerifyPowered()
        {
            foreach (var machine in new[] { service, bench, server, console })
                Assert.That(Server.System<PowerReceiverSystem>().IsPowered(machine), Is.True, machine.ToString());
        }

        void AssertAvailable(bool expected)
        {
            var lathe = Server.System<LatheSystem>();
            foreach (var id in recipes)
            {
                Assert.That(lathe.GetAvailableRecipes(bench, SComp<LatheComponent>(bench), getUnavailable: true).Any(r => r.Id == id), Is.True);
                Assert.That(lathe.GetAvailableRecipes(bench, SComp<LatheComponent>(bench)).Any(r => r.Id == id), Is.EqualTo(expected));
                Assert.That(lathe.GetAvailableRecipes(service, SComp<LatheComponent>(service), getUnavailable: true).Any(r => r.Id == id), Is.False);
                Assert.That(lathe.GetAvailableRecipes(service, SComp<LatheComponent>(service)).Any(r => r.Id == id), Is.False);
            }
        }

        void CheckRecipe(string id, int[] costs, int seconds)
        {
            var recipe = Server.ProtoMan.Index<LatheRecipePrototype>(id);
            Assert.That(recipe.Result?.Id, Is.EqualTo(id));
            Assert.That(recipe.ApplyMaterialDiscount, Is.False);
            Assert.That(recipe.CompleteTime.TotalSeconds, Is.EqualTo(seconds));
            Assert.That(recipe.Materials.Count, Is.EqualTo(costs.Count(c => c > 0)));
            for (var i = 0; i < costs.Length; i++)
                if (costs[i] > 0)
                    Assert.That(recipe.Materials[materials[i]], Is.EqualTo(costs[i]));
        }

        void Insert(EntityUid machine, string sheet, int count)
        {
            var storage = Server.System<SharedMaterialStorageSystem>();
            for (var i = 0; i < count; i++)
                Assert.That(storage.TryInsertMaterialEntity(SPlayer, SSpawnAtPosition(sheet, MapData.GridCoords), machine), Is.True);
        }

        void AssertStocks(EntityUid machine, int[] expected)
        {
            var storage = Server.System<SharedMaterialStorageSystem>();
            for (var i = 0; i < materials.Length; i++)
                Assert.That(storage.GetMaterialAmount(machine, materials[i]), Is.EqualTo(expected[i]), materials[i]);
        }

        async Task ExpectProgress(int expected)
            => await Server.WaitAssertion(() =>
            {
                Assert.That(SComp<TechnologyDatabaseComponent>(server).ExperimentProgress.Single(x => x.ExperimentId == Experiment).Progress, Is.EqualTo(expected));
                AssertAvailable(false);
            });
    }
}
