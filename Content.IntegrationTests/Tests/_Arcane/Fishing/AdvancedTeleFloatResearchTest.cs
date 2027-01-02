using System.Linq;
using Content.Arcane.Server.Fishing;
using Content.Arcane.Server.Fishing.Logistics;
using Content.Arcane.Server.Fishing.Workbench;
using Content.Arcane.Shared.Fishing;
using Content.Arcane.Shared.Fishing.Logistics;
using Content.Client.Lathe.UI;
using Content.Goobstation.Shared.Fishing.Components;
using Content.Goobstation.Shared.Fishing.Events;
using Content.Shared.DeviceLinking;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server.Atmos.EntitySystems;
using Content.Shared.Atmos;
using Content.Server.Lathe;
using Content.Server.Power.EntitySystems;
using Content.Server.Research.Systems;
using Content.Shared.Inventory;
using Content.Shared.Lathe;
using Content.Shared.Materials;
using Content.Shared.Research.Components;
using Content.Shared.Research.Prototypes;
using Robust.Client.ResourceManagement;
using Robust.Client.Input;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared;
using Robust.Shared.Input;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._Arcane.Fishing;

/// <summary>
/// Exercise the player-facing research gate and material-to-item route using actual powered machines.
/// This test does not enable fishing on any water prototype or imply that modular bait can be consumed there.
/// </summary>
public sealed class AdvancedTeleFloatResearchTest : InteractionTest
{
    private const string Recipe = "ArcaneFishingBodyFloatTele";
    private const string Pencil = "ArcaneFishingTackleFloatPencil";
    private const string FineSpin = "ArcaneFishingTackleReelFineSpin";
    private const string RearSpin = "ArcaneFishingTackleReelRearSpin";
    private const string Mono018 = "ArcaneFishingTackleLineMono018";
    private const string Braid = "ArcaneFishingTackleLineBraid";
    private const string Feeder = "ArcaneFishingBodyFeeder";
    private const string Ultralight = "ArcaneFishingBodyUltralight";
    private const string CastingSpoon = "ArcaneFishingTackleCastingSpoonSilver7g";
    private const string Tech = "FishingEquipAdv";
    private const string Experiment = "ScanningFish";
    private const string Ash = "ArcaneFishingBodyWood";
    private const string Pear = "ArcaneFishingTackleFloatPear";
    private static readonly string[] Managed = [Recipe, RearSpin, Mono018, Pencil];
    private static readonly string[] OrdinaryAdvanced =
    [
        FineSpin, Braid, Feeder, Ultralight, CastingSpoon, "ArcaneFishingBodyReinforced",
        "ArcaneFishingTackleReelLowCast", "ArcaneFishingTackleLineFluorocarbon",
    ];
    protected override string PlayerPrototype => "MobHuman";

    // One empty, test-only fishing surface. The actual preceding Float cast is
    // a positive control for the same actor, held rig and target before Spin.
    [TestPrototypes]
    private const string SpinRecipeWater = """
- type: entity
  parent: ArcaneFishingZoneWater
  id: TestStationSpinRecipeWater
  components:
  - type: FishingWaterProfile
    region: fishing-water-region-texas
    sector: fishing-water-sector-brushy-cove
    externalCycle: true
  - type: FishingSpot
    zoneWater: true
    fishList: !type:AllSelector
      children: []
""";

    [Test]
    public async Task ResearchByScanningUnlocksOrdinaryGearButNotStationFamilyAndCollectsSameRod()
    {
        EntityUid service = default, bench = default, rack = default, server = default, console = default;
        FishingWorkbenchBoardPrintProbeComponent benchOutput = null!;
        FishingWorkbenchBoardPrintProbeComponent output = null!;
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
            foreach (var coord in new[] { (-2, 0), (-1, 0), (0, 0), (1, 0), (0, 1), (0, -1) })
                SSpawnAtPosition("CableApcExtension", origin.Offset(new Vector2(coord.Item1, coord.Item2)));
            SSpawnAtPosition("APCHyperCapacity", origin.Offset(-Vector2.UnitY));
            service = SSpawnAtPosition("ServiceTechFab", origin.Offset(Vector2.UnitY));
            server = SSpawnAtPosition("ResearchAndDevelopmentServer", origin.Offset(-2 * Vector2.UnitX));
            bench = SSpawnAtPosition("ArcaneFishingWorkbench", origin.Offset(-Vector2.UnitX));
            rack = SSpawnAtPosition("ArcaneFishingTackleLoadingRack", origin.Offset(new Vector2(-1, 1)));
            Assert.That(Server.System<SharedDeviceLinkSystem>().ToggleLink(SPlayer, bench, rack,
                FishingDepotSystem.SourcePort, FishingDepotSystem.SinkPort), Is.True);
            benchOutput = SEntMan.AddComponent<FishingWorkbenchBoardPrintProbeComponent>(bench);
            var card = SSpawnAtPosition("RDIDCard", origin);
            Assert.That(Server.System<InventorySystem>().TryEquip(SPlayer, card, "id", force: true));
            output = SEntMan.AddComponent<FishingWorkbenchBoardPrintProbeComponent>(service);
        });
        var consoleNet = await SpawnTarget("ComputerResearchAndDevelopment");
        console = SGetEntity(consoleNet);
        await RunTicks(32);
        await Server.WaitAssertion(() =>
        {
            var research = Server.System<ResearchSystem>();
            foreach (var machine in new[] { service, bench, server, console })
                Assert.That(Server.System<PowerReceiverSystem>().IsPowered(machine), Is.True, machine.ToString());
            foreach (var machine in new[] { service, bench, console })
            {
                Assert.That(research.TryGetClientServer(machine, out var linked, out _), Is.True);
                Assert.That(linked, Is.EqualTo(server));
            }
            var db = SComp<TechnologyDatabaseComponent>(server);
            Assert.That(db.ResearchedTechnologies.Any(x => x.Id == "FishingEquip"));
            Assert.That(db.ResearchedTechnologies.Any(x => x.Id == Tech), Is.False);
            Assert.That(db.ActiveExperiments, Does.Contain(Experiment));
            Assert.That(IsAvailable(), Is.False);
            var lathe = Server.System<LatheSystem>();
            var family = Server.System<FishingResearchLifecycleSystem>();
            Assert.That(family.TryGetConfiguredFirstFamily(out var configured), Is.True);
            Assert.That(configured.RequiredDistinctReceipts, Is.EqualTo(10));
            Assert.That(configured.Recipes.Select(x => x.Id), Is.EquivalentTo(Managed));
            var possible = lathe.GetAllPossibleRecipes(SComp<LatheComponent>(bench)).Select(x => x.Id).ToArray();
            Assert.That(possible, Has.Length.EqualTo(18));
            Assert.That(Managed.All(possible.Contains), Is.True);
            Assert.That(OrdinaryAdvanced.All(possible.Contains), Is.True);
            Assert.That(lathe.GetAvailableRecipes(bench, SComp<LatheComponent>(bench), getUnavailable: true), Has.Count.EqualTo(14));
            foreach (var machine in new[] { service, bench })
            {
                var visible = lathe.GetAvailableRecipes(machine, SComp<LatheComponent>(machine), getUnavailable: true).Select(x => x.Id).ToArray();
                Assert.That(visible, Does.Contain(FineSpin));
                foreach (var id in Managed)
                {
                    Assert.That(visible, Does.Not.Contain(id));
                    Assert.That(family.FirstFamilyAllowsRecipe(machine, Server.ProtoMan.Index<LatheRecipePrototype>(id)), Is.False);
                }
            }
            Assert.That(Managed.Any(id => lathe.GetAllPossibleRecipes(SComp<LatheComponent>(service)).Any(x => x.Id == id)), Is.False);
            foreach (var dedicated in OrdinaryAdvanced.Except(new[] { FineSpin }))
            {
                Assert.That(lathe.GetAvailableRecipes(service, SComp<LatheComponent>(service), getUnavailable: true).Select(x => x.Id), Does.Not.Contain(dedicated));
                Assert.That(lathe.GetAvailableRecipes(bench, SComp<LatheComponent>(bench), getUnavailable: true).Select(x => x.Id), Does.Contain(dedicated));
            }
            var storage = Server.System<SharedMaterialStorageSystem>();
            foreach (var sheet in new[] { "SheetSteel1", "SheetGlass1", "SheetPlastic1" })
            {
                foreach (var machine in new[] { service, bench })
                {
                    var material = SSpawnAtPosition(sheet, MapData.GridCoords);
                    Assert.That(storage.TryInsertMaterialEntity(SPlayer, material, machine), Is.True, sheet);
                }
            }
            var pencilCosts = Server.ProtoMan.Index<LatheRecipePrototype>(Pencil);
            Assert.That(pencilCosts.Result?.Id, Is.EqualTo(Pencil));
            Assert.That(pencilCosts.ApplyMaterialDiscount, Is.False);
            Assert.That(pencilCosts.Materials.Count, Is.EqualTo(1));
            Assert.That(pencilCosts.Materials["Plastic"], Is.EqualTo(100));
            Assert.That(pencilCosts.CompleteTime.TotalSeconds, Is.EqualTo(2));
            var costs = Server.ProtoMan.Index<LatheRecipePrototype>(Recipe);
            Assert.That(costs.ApplyMaterialDiscount, Is.False);
            Assert.That(costs.Result?.Id, Is.EqualTo(Recipe));
            Assert.That(costs.Materials.Count, Is.EqualTo(3));
            foreach (var mat in new[] { "Steel", "Glass", "Plastic" })
            {
                Assert.That(costs.Materials[mat], Is.EqualTo(100));
                Assert.That(storage.GetMaterialAmount(service, mat), Is.EqualTo(100));
            }

            var rearCosts = Server.ProtoMan.Index<LatheRecipePrototype>(RearSpin);
            var lineCosts = Server.ProtoMan.Index<LatheRecipePrototype>(Mono018);
            Assert.That(rearCosts.Result?.Id, Is.EqualTo(RearSpin));
            Assert.That(rearCosts.CompleteTime.TotalSeconds, Is.EqualTo(4));
            Assert.That(rearCosts.ApplyMaterialDiscount, Is.False);
            Assert.That(rearCosts.Materials.Count, Is.EqualTo(2));
            Assert.That(rearCosts.Materials["Steel"], Is.EqualTo(100));
            Assert.That(rearCosts.Materials["Plastic"], Is.EqualTo(100));
            Assert.That(lineCosts.Result?.Id, Is.EqualTo(Mono018));
            Assert.That(lineCosts.CompleteTime.TotalSeconds, Is.EqualTo(2));
            Assert.That(lineCosts.ApplyMaterialDiscount, Is.False);
            Assert.That(lineCosts.Materials.Count, Is.EqualTo(1));
            Assert.That(lineCosts.Materials["Plastic"], Is.EqualTo(100));

            // Disable only passive generation in this fixture so the actual research purchase has
            // an exact auditable debit. Keep every machine powered and all research gates intact.
            SEntMan.EnsureComponent<ResearchServerControlStatusComponent>(server).GenerationEnabled = false;
            Assert.That(research.GetPointGenerationPerSecond(server), Is.Empty);
            // Only seed currency. Never grant the experiment, research node, recipes, finished item or power.
            // Having enough funds must not bypass the missing scans.
            research.AddServerPointsByType(server, "General", 5000);
        });

        await Activate(consoleNet);
        Assert.That(IsUiOpen(ResearchConsoleUiKey.Key));
        await SendBui(ResearchConsoleUiKey.Key, new ConsoleUnlockTechnologyMessage(Tech), consoleNet);
        await Server.WaitAssertion(() => Assert.That(IsAvailable(), Is.False));
        await CloseBui(ResearchConsoleUiKey.Key, consoleNet);

        await InteractUsing("ScrapPAI");
        await ExpectProgress(0);
        await InteractUsing("ArcaneFishBluegill");
        await ExpectProgress(1);
        await Interact(); // Same physical UID still in the active hand is not another sample.
        await ExpectProgress(1);
        await InteractUsing("ArcaneFishGreenSunfish");
        await ExpectProgress(2);
        // Same named species is allowed; it is a separate fish, not the previous UID.
        await InteractUsing("ArcaneFishBluegill");
        await Server.WaitAssertion(() =>
        {
            Assert.That(SComp<TechnologyDatabaseComponent>(server).CompletedExperiments, Does.Contain(Experiment));
            Assert.That(IsAvailable(), Is.False, "Completing the experiment is not yet a purchase.");
        });
        await Activate(consoleNet);
        Assert.That(IsUiOpen(ResearchConsoleUiKey.Key));
        var before = 0;
        await Server.WaitAssertion(() => before = SComp<ResearchServerComponent>(server).Points);
        await SendBui(ResearchConsoleUiKey.Key, new ConsoleUnlockTechnologyMessage(Tech), consoleNet);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SComp<TechnologyDatabaseComponent>(server).ResearchedTechnologies.Any(x => x.Id == Tech));
            Assert.That(before - SComp<ResearchServerComponent>(server).Points, Is.EqualTo(5000));
            Assert.That(IsAvailable());
        });
        await CloseBui(ResearchConsoleUiKey.Key, consoleNet);

        // A real ordinary paid R&D unlock must not open the four station-family recipes.
        // Both actual powered machines are fully funded for each exact original recipe.
        // Send the same native BUI used by regular players, and additionally verify the
        // final server guard: no queue, no output, no material or research-point debit.
        foreach (var machine in new[] { service, bench })
        {
            Target = SEntMan.GetNetEntity(machine);
            await Activate(Target);
            Assert.That(IsUiOpen(LatheUiKey.Key));
            foreach (var id in Managed)
            {
                await Server.WaitAssertion(() =>
                {
                    var recipe = Server.ProtoMan.Index<LatheRecipePrototype>(id);
                    var storage = Server.System<SharedMaterialStorageSystem>();
                    foreach (var (material, cost) in recipe.Materials)
                        Assert.That(storage.GetMaterialAmount(machine, material), Is.GreaterThanOrEqualTo(cost), id);
                    Assert.That(Server.System<PowerReceiverSystem>().IsPowered(machine), Is.True);
                });
                await SendBui(LatheUiKey.Key, new LatheQueueRecipeMessage(id, 1), Target);
                await RunTicks(32);
                await Server.WaitAssertion(() =>
                {
                    var component = SComp<LatheComponent>(machine);
                    var lathe = Server.System<LatheSystem>();
                    var recipe = Server.ProtoMan.Index<LatheRecipePrototype>(id);
                    Assert.That(Server.System<FishingResearchLifecycleSystem>().FirstFamilyAllowsRecipe(machine, recipe), Is.False);
                    Assert.That(lathe.TryAddToQueue(machine, recipe, 1, queuedBy: SPlayer), Is.False);
                    Assert.That(component.Queue, Is.Empty);
                    Assert.That(component.CurrentRecipe, Is.Null);
                    Assert.That(output.Count, Is.Zero);
                    Assert.That(benchOutput.Count, Is.Zero);
                    var storage = Server.System<SharedMaterialStorageSystem>();
                    foreach (var material in new[] { "Steel", "Glass", "Plastic" })
                        Assert.That(storage.GetMaterialAmount(machine, material), Is.EqualTo(100), id);
                    Assert.That(SComp<ResearchServerComponent>(server).Points, Is.EqualTo(before - 5000));
                    Assert.That(IsAvailable(), Is.True);
                });
            }
            await CloseBui(LatheUiKey.Key, Target);
        }

        // Real ordinary FineSpin remains printable through the actual ServiceTechFab.
        // Its cost is Steel+Plastic, preserving the denied family's unused Glass.
        Target = SEntMan.GetNetEntity(service);
        await Activate(Target);
        Assert.That(IsUiOpen(LatheUiKey.Key));
        await SendBui(LatheUiKey.Key, new LatheQueueRecipeMessage(FineSpin, 1), Target);
        await SendBui(LatheUiKey.Key, new LatheQueueRecipeMessage(FineSpin, 1), Target);
        await RunTicks(360);
        EntityUid serviceFine = default;
        await Server.WaitAssertion(() =>
        {
            Assert.That(output.Count, Is.EqualTo(1));
            serviceFine = output.Output;
            Assert.That(SComp<MetaDataComponent>(serviceFine).EntityPrototype?.ID, Is.EqualTo(FineSpin));
            var storage = Server.System<SharedMaterialStorageSystem>();
            Assert.That(storage.GetMaterialAmount(service, "Steel"), Is.Zero);
            Assert.That(storage.GetMaterialAmount(service, "Plastic"), Is.Zero);
            Assert.That(storage.GetMaterialAmount(service, "Glass"), Is.EqualTo(100));
        });
        await CloseBui(LatheUiKey.Key, Target);

        // A complete real starter Float rig uses only paid ordinary parts. A
        // Tele blank cannot be substituted here: the actual ten-receipt family
        // native acceptance must own its paid physical positive route.
        var build = new (FishingRigSlot? Slot, string Id)[]
        {
            (null, "ArcaneFishingRig"), (FishingRigSlot.Body, Ash),
            (FishingRigSlot.Reel, "ArcaneFishingTackleReelOpenSpin"), (FishingRigSlot.Line, "ArcaneFishingTackleLineMono"),
            (FishingRigSlot.Terminal, "ArcaneFishingTackleHookBarbed"), (FishingRigSlot.Float, Pear),
        };
        var parts = new Dictionary<FishingRigSlot, EntityUid>();
        var produced = new HashSet<EntityUid> { serviceFine };
        EntityUid rig = default;
        await Server.WaitAssertion(() =>
        {
            HandSys.DropAll(SPlayer);
            var storage = Server.System<SharedMaterialStorageSystem>();
            foreach (var (item, count) in new[] { ("SheetSteel1", 3), ("SheetPlastic1", 3), ("MaterialWoodPlank1", 2) })
                for (var i = 0; i < count; i++)
                    Assert.That(storage.TryInsertMaterialEntity(SPlayer, SSpawnAtPosition(item, MapData.GridCoords), bench), Is.True);
            Assert.That(storage.GetMaterialAmount(bench, "Steel"), Is.EqualTo(400));
            Assert.That(storage.GetMaterialAmount(bench, "Plastic"), Is.EqualTo(400));
            Assert.That(storage.GetMaterialAmount(bench, "Wood"), Is.EqualTo(200));
            Assert.That(storage.GetMaterialAmount(bench, "Glass"), Is.EqualTo(100));
        });
        Target = SEntMan.GetNetEntity(bench);
        await Activate(Target);
        Assert.That(IsUiOpen(LatheUiKey.Key));
        var n = 0;
        foreach (var (slot, id) in build)
        {
            n++;
            await SendBui(LatheUiKey.Key, new LatheQueueRecipeMessage(id, 1), Target);
            var ready = false;
            for (var tick = 0; tick < 40 && !ready; tick++)
            {
                await RunTicks(16);
                await Server.WaitAssertion(() => ready = benchOutput.Count >= n);
            }
            await Server.WaitAssertion(() =>
            {
                Assert.That(benchOutput.Count, Is.EqualTo(n), id);
                var part = benchOutput.Output;
                Assert.That(SComp<MetaDataComponent>(part).EntityPrototype?.ID, Is.EqualTo(id));
                Assert.That(produced.Add(part), Is.True, "One original UID per paid print.");
                Assert.That(HandSys.TryPickupAnyHand(SPlayer, part, animate: false), Is.True);
                Assert.That(Server.System<FishingDepotSystem>().TryDeposit(SPlayer, rack, part), Is.EqualTo(FishingDepotResult.Success));
                if (slot is {} mount)
                    parts.Add(mount, part);
                else
                    rig = part;
            });
        }
        await SendBui(LatheUiKey.Key, new LatheQueueRecipeMessage(Ash, 1), Target);
        await RunTicks(360);
        await CloseBui(LatheUiKey.Key, Target);
        await Server.WaitAssertion(() =>
        {
            Assert.That(benchOutput.Count, Is.EqualTo(6), "Unfunded second blank must not print.");
            foreach (var mat in new[] { "Steel", "Wood", "Plastic" })
                Assert.That(Server.System<SharedMaterialStorageSystem>().GetMaterialAmount(bench, mat), Is.Zero, mat);
            Assert.That(Server.System<SharedMaterialStorageSystem>().GetMaterialAmount(bench, "Glass"), Is.EqualTo(100));

            var depot = Server.System<FishingDepotSystem>();
            var view = depot.GetSnapshot(SPlayer, bench);
            Assert.That(depot.Begin(SPlayer, bench, rig, view.InventoryGeneration), Is.EqualTo(FishingDepotResult.Success));
            foreach (var (slot, part) in parts)
            {
                view = depot.GetSnapshot(SPlayer, bench);
                Assert.That(depot.Stage(SPlayer, bench, view.DraftId, view.Revision, slot, part), Is.EqualTo(FishingDepotResult.Success));
            }
            view = depot.GetSnapshot(SPlayer, bench);
            Assert.That(depot.Commit(SPlayer, bench, view.DraftId, view.Revision, requireOwnerReady: true), Is.EqualTo(FishingDepotResult.Success));
            var ticket = depot.GetSnapshot(SPlayer, bench).ReadyTicket;
            Assert.That(ticket, Is.Not.Zero);
            Assert.That(depot.CollectReady(SPlayer, bench, rig, ticket), Is.EqualTo(FishingDepotResult.Success));
            Assert.That(HandSys.IsHolding(SPlayer, rig, out var hand), Is.True);
            HandSys.TrySetActiveHand(SPlayer, hand);
            Assert.That(HandSys.TryGetActiveItem(SPlayer, out var held) && held == rig, Is.True);
            foreach (var (slot, part) in parts)
                Assert.That(Server.System<FishingRigSystem>().GetInstalledPart(rig, slot), Is.EqualTo(part));
            Assert.That(depot.TryDeposit(SPlayer, rack, rig), Is.EqualTo(FishingDepotResult.Success));
            var storage = Server.System<SharedMaterialStorageSystem>();
            Assert.That(storage.TryInsertMaterialEntity(SPlayer, SSpawnAtPosition("SheetPlastic1", MapData.GridCoords), bench), Is.True);
            Assert.That(storage.GetMaterialAmount(bench, "Plastic"), Is.EqualTo(100));
        });

        // A second physically paid Pear, rather than a locked Pencil, proves a
        // genuine same-prototype replacement and original displaced UID custody.
        await Activate(Target);
        Assert.That(IsUiOpen(LatheUiKey.Key));
        await SendBui(LatheUiKey.Key, new LatheQueueRecipeMessage(Pear, 1), Target);
        await SendBui(LatheUiKey.Key, new LatheQueueRecipeMessage(Pear, 1), Target);
        await RunTicks(360);
        await CloseBui(LatheUiKey.Key, Target);
        EntityUid priorFloat = default;
        await Server.WaitAssertion(() =>
        {
            Assert.That(benchOutput.Count, Is.EqualTo(7));
            priorFloat = benchOutput.Output;
            Assert.That(SComp<MetaDataComponent>(priorFloat).EntityPrototype?.ID, Is.EqualTo(Pear));
            Assert.That(produced.Add(priorFloat), Is.True);
            Assert.That(Server.System<SharedMaterialStorageSystem>().GetMaterialAmount(bench, "Plastic"), Is.Zero);
            Assert.That(HandSys.TryPickupAnyHand(SPlayer, priorFloat, animate: false), Is.True);
            var depot = Server.System<FishingDepotSystem>();
            Assert.That(depot.TryDeposit(SPlayer, rack, priorFloat), Is.EqualTo(FishingDepotResult.Success));
            StageCollect(depot, FishingRigSlot.Float, priorFloat);
            foreach (var (slot, part) in parts)
                Assert.That(Server.System<FishingRigSystem>().GetInstalledPart(rig, slot),
                    Is.EqualTo(slot == FishingRigSlot.Float ? priorFloat : part));
            var view = depot.GetSnapshot(SPlayer, bench);
            Assert.That(view.Inventory.Count(row => row.Item == SEntMan.GetNetEntity(parts[FishingRigSlot.Float])), Is.EqualTo(1));
            Assert.That(view.Inventory.Select(row => row.Item), Does.Not.Contain(SEntMan.GetNetEntity(priorFloat)));
            Assert.That(view.ReadyTicket, Is.Zero);
        });

        // The same actually researched FineSpin is printed at the dedicated bench.
        // Its higher authored class does not prevent a compatible Float fit on ash.
        // Reserve it in a real draft, cancel without moving any original, and retain
        // that exact reel for the later paid Spin assembly.
        EntityUid replacement = default;
        FishingFloatRigSnapshot starterFloat = default;
        await Server.WaitAssertion(() =>
        {
            var storage = Server.System<SharedMaterialStorageSystem>();
            var depot = Server.System<FishingDepotSystem>();
            Assert.That(Server.System<FishingRigSystem>().TryCaptureFloatRig(rig, out starterFloat), Is.True);
            Assert.That(starterFloat.Balance, Is.EqualTo(FishingGearWikiRatings.Resolve(Ash, "ArcaneFishingTackleReelOpenSpin", "ArcaneFishingTackleLineMono")));
            Assert.That(starterFloat.Balance.LoadedLineM, Is.EqualTo(65));
            Assert.That(starterFloat.Balance.FailureLimitKgf, Is.EqualTo(0.90));
            Assert.That(depot.TryDeposit(SPlayer, rack, rig), Is.EqualTo(FishingDepotResult.Success));
            var costs = Server.ProtoMan.Index<LatheRecipePrototype>(FineSpin);
            Assert.That(costs.Result?.Id, Is.EqualTo(FineSpin));
            Assert.That(costs.ApplyMaterialDiscount, Is.False);
            Assert.That(costs.CompleteTime.TotalSeconds, Is.EqualTo(4));
            Assert.That(costs.Materials.Count, Is.EqualTo(2));
            foreach (var (material, sheet) in new[] { ("Steel", "SheetSteel1"), ("Plastic", "SheetPlastic1") })
            {
                Assert.That(costs.Materials[material], Is.EqualTo(100));
                Assert.That(storage.GetMaterialAmount(bench, material), Is.Zero);
                Assert.That(storage.TryInsertMaterialEntity(SPlayer, SSpawnAtPosition(sheet, MapData.GridCoords), bench), Is.True);
                Assert.That(storage.GetMaterialAmount(bench, material), Is.EqualTo(100));
            }
        });
        await Activate(Target);
        Assert.That(IsUiOpen(LatheUiKey.Key));
        await SendBui(LatheUiKey.Key, new LatheQueueRecipeMessage(FineSpin, 1), Target);
        await SendBui(LatheUiKey.Key, new LatheQueueRecipeMessage(FineSpin, 1), Target);
        await RunTicks(360);
        await CloseBui(LatheUiKey.Key, Target);
        await Server.WaitAssertion(() =>
        {
            Assert.That(benchOutput.Count, Is.EqualTo(8));
            replacement = benchOutput.Output;
            Assert.That(replacement, Is.Not.EqualTo(serviceFine));
            Assert.That(SComp<MetaDataComponent>(replacement).EntityPrototype?.ID, Is.EqualTo(FineSpin));
            Assert.That(produced.Add(replacement), Is.True);
            var tackle = SComp<FishingTackleComponent>(replacement);
            Assert.That(tackle.WikiReelModel, Is.EqualTo(FishingWikiReelModel.CallistoXs1000));
            Assert.That(tackle.Slot, Is.EqualTo(FishingRigSlot.Reel));
            Assert.That(tackle.MinimumBodyGrade, Is.EqualTo(2));
            Assert.That(tackle.Techniques, Is.EquivalentTo(new[] { FishingTechnique.Float, FishingTechnique.Spin }));
            Assert.That(tackle.MountedSprite, Is.EqualTo("_Arcane/Objects/Specific/Fishing/finespin.rsi"));
            Assert.That(tackle.MountedState, Is.EqualTo("attach_reel_fine_spin"));
            var storage = Server.System<SharedMaterialStorageSystem>();
            Assert.That(storage.GetMaterialAmount(bench, "Steel"), Is.Zero);
            Assert.That(storage.GetMaterialAmount(bench, "Plastic"), Is.Zero);
            Assert.That(HandSys.TryPickupAnyHand(SPlayer, replacement, animate: false), Is.True);
            var depot = Server.System<FishingDepotSystem>();
            Assert.That(depot.TryDeposit(SPlayer, rack, replacement), Is.EqualTo(FishingDepotResult.Success));
            var rigs = Server.System<FishingRigSystem>();
            Assert.That(SComp<FishingRodBodyComponent>(starterFloat.Body).Grade, Is.EqualTo(1));
            Assert.That(rigs.CanFit(rig, FishingRigSlot.Reel, replacement), Is.True);
            var view = depot.GetSnapshot(SPlayer, bench);
            Assert.That(depot.Begin(SPlayer, bench, rig, view.InventoryGeneration), Is.EqualTo(FishingDepotResult.Success));
            view = depot.GetSnapshot(SPlayer, bench);
            var revision = view.Revision;
            var replacementNet = SEntMan.GetNetEntity(replacement);
            Assert.That(view.Inventory.Single(row => row.Item == replacementNet).StageResult, Is.EqualTo(FishingDepotResult.Success));
            Assert.That(depot.Stage(SPlayer, bench, view.DraftId, revision, FishingRigSlot.Reel, replacement),
                Is.EqualTo(FishingDepotResult.Success));
            view = depot.GetSnapshot(SPlayer, bench);
            Assert.That(view.Revision, Is.EqualTo(revision + 1));
            Assert.That(view.DraftComplete, Is.True);
            var preview = view.Slots.Single(slot => slot.Slot == FishingRigSlot.Reel);
            Assert.That(preview.Installed?.Item, Is.EqualTo(SEntMan.GetNetEntity(starterFloat.Reel)));
            Assert.That(preview.Proposed?.Item, Is.EqualTo(replacementNet));
            Assert.That(view.Inventory.Single(row => row.Item == replacementNet).Availability,
                Is.EqualTo(FishingDepotAvailability.OwnDraft));
            Assert.That(rigs.MatchesFloatRig(rig, starterFloat), Is.True, "Staging does not move the paid part.");
            Assert.That(depot.Cancel(SPlayer, bench, view.DraftId, view.Revision), Is.EqualTo(FishingDepotResult.Success));

            view = depot.GetSnapshot(SPlayer, bench);
            Assert.That(view.DraftId, Is.Zero);
            Assert.That(view.ReadyTicket, Is.Zero);
            Assert.That(view.Inventory.Single(row => row.Item == replacementNet).Availability, Is.EqualTo(FishingDepotAvailability.Free));
            Assert.That(rigs.MatchesFloatRig(rig, starterFloat), Is.True);
            Assert.That(depot.Begin(SPlayer, bench, rig, view.InventoryGeneration), Is.EqualTo(FishingDepotResult.Success));
            view = depot.GetSnapshot(SPlayer, bench);
            Assert.That(depot.Commit(SPlayer, bench, view.DraftId, view.Revision, requireOwnerReady: true), Is.EqualTo(FishingDepotResult.Success));
            var ticket = depot.GetSnapshot(SPlayer, bench).ReadyTicket;
            Assert.That(ticket, Is.Not.Zero);
            Assert.That(depot.CollectReady(SPlayer, bench, rig, ticket), Is.EqualTo(FishingDepotResult.Success));
            Assert.That(HandSys.IsHolding(SPlayer, rig, out _), Is.True);
            Assert.That(rigs.MatchesFloatRig(rig, starterFloat), Is.True);
            view = depot.GetSnapshot(SPlayer, bench);
            Assert.That(view.ReadyTicket, Is.Zero);
            Assert.That(view.Inventory.Single(row => row.Item == replacementNet).Availability, Is.EqualTo(FishingDepotAvailability.Free));
        });

        // Preserve the actual ordinary Braid missing-Cloth refusal and exact debit.
        // This Bottom/Spin line still cannot fit the ash Float assembly: the exact
        // supported braid exception needs the measured Tele and Fine pair.
        EntityUid paidBraid = default;
        await Server.WaitAssertion(() =>
        {
            var depot = Server.System<FishingDepotSystem>();
            Assert.That(depot.TryDeposit(SPlayer, rack, rig), Is.EqualTo(FishingDepotResult.Success));
            var costs = Server.ProtoMan.Index<LatheRecipePrototype>(Braid);
            Assert.That(costs.Result?.Id, Is.EqualTo(Braid));
            Assert.That(costs.ApplyMaterialDiscount, Is.False);
            Assert.That(costs.CompleteTime.TotalSeconds, Is.EqualTo(4));
            Assert.That(costs.Materials.Count, Is.EqualTo(2));
            Assert.That(costs.Materials["Plastic"], Is.EqualTo(100));
            Assert.That(costs.Materials["Cloth"], Is.EqualTo(100));
            var storage = Server.System<SharedMaterialStorageSystem>();
            Assert.That(storage.GetMaterialAmount(bench, "Cloth"), Is.Zero);
            Assert.That(storage.TryInsertMaterialEntity(SPlayer, SSpawnAtPosition("SheetPlastic1", MapData.GridCoords), bench), Is.True);
        });
        Target = SEntMan.GetNetEntity(bench);
        await Activate(Target);
        Assert.That(IsUiOpen(LatheUiKey.Key));
        await SendBui(LatheUiKey.Key, new LatheQueueRecipeMessage(Braid, 1), Target);
        await RunTicks(32);
        await Server.WaitAssertion(() =>
        {
            var storage = Server.System<SharedMaterialStorageSystem>();
            Assert.That(benchOutput.Count, Is.EqualTo(8));
            Assert.That(storage.GetMaterialAmount(bench, "Plastic"), Is.EqualTo(100));
            Assert.That(storage.GetMaterialAmount(bench, "Cloth"), Is.Zero);
            Assert.That(storage.TryInsertMaterialEntity(SPlayer, SSpawnAtPosition("MaterialCloth1", MapData.GridCoords), bench), Is.True);
            Assert.That(storage.GetMaterialAmount(bench, "Cloth"), Is.EqualTo(100));
        });
        await SendBui(LatheUiKey.Key, new LatheQueueRecipeMessage(Braid, 1), Target);
        await SendBui(LatheUiKey.Key, new LatheQueueRecipeMessage(Braid, 1), Target);
        await RunTicks(360);
        await CloseBui(LatheUiKey.Key, Target);
        await Server.WaitAssertion(() =>
        {
            Assert.That(benchOutput.Count, Is.EqualTo(9));
            paidBraid = benchOutput.Output;
            Assert.That(SComp<MetaDataComponent>(paidBraid).EntityPrototype?.ID, Is.EqualTo(Braid));
            Assert.That(produced.Add(paidBraid), Is.True);
            var storage = Server.System<SharedMaterialStorageSystem>();
            Assert.That(storage.GetMaterialAmount(bench, "Plastic"), Is.Zero);
            Assert.That(storage.GetMaterialAmount(bench, "Cloth"), Is.Zero);
            var tackle = SComp<FishingTackleComponent>(paidBraid);
            Assert.That(tackle.Techniques, Is.EquivalentTo(new[] { FishingTechnique.Bottom, FishingTechnique.Spin }),
                "No global Float technique grant.");
            Assert.That(HandSys.TryPickupAnyHand(SPlayer, paidBraid, animate: false), Is.True);
            var depot = Server.System<FishingDepotSystem>();
            Assert.That(depot.TryDeposit(SPlayer, rack, paidBraid), Is.EqualTo(FishingDepotResult.Success));
            RejectAndCollect(depot, FishingRigSlot.Line, paidBraid, starterFloat);
        });

        // The measured feeder blank is physical new progression, not a bottom cast unlock.
        // Pay the actual dedicated workbench recipe and deny an incompatible Float draft.
        FishingFloatRigSnapshot originalFloat = default;
        EntityUid paidFeeder = default;
        await Server.WaitAssertion(() =>
        {
            var rigs = Server.System<FishingRigSystem>();
            Assert.That(rigs.TryCaptureFloatRig(rig, out originalFloat), Is.True);
            var depot = Server.System<FishingDepotSystem>();
            Assert.That(depot.TryDeposit(SPlayer, rack, rig), Is.EqualTo(FishingDepotResult.Success));
            var costs = Server.ProtoMan.Index<LatheRecipePrototype>(Feeder);
            Assert.That(costs.Result?.Id, Is.EqualTo(Feeder));
            Assert.That(costs.ApplyMaterialDiscount, Is.False);
            Assert.That(costs.CompleteTime.TotalSeconds, Is.EqualTo(6));
            Assert.That(costs.Materials.Count, Is.EqualTo(3));
            Assert.That(costs.Materials["Steel"], Is.EqualTo(100));
            Assert.That(costs.Materials["Glass"], Is.EqualTo(200));
            Assert.That(costs.Materials["Plastic"], Is.EqualTo(100));
            var storage = Server.System<SharedMaterialStorageSystem>();
            foreach (var (material, sheet) in new[] { ("Steel", "SheetSteel1"), ("Glass", "SheetGlass1"), ("Plastic", "SheetPlastic1") })
            {
                // The exact Glass from the earlier denied F1 request is still here.
                if (material == "Glass")
                    Assert.That(storage.GetMaterialAmount(bench, material), Is.EqualTo(100));
                else
                {
                    Assert.That(storage.GetMaterialAmount(bench, material), Is.Zero);
                    Assert.That(storage.TryInsertMaterialEntity(SPlayer, SSpawnAtPosition(sheet, MapData.GridCoords), bench), Is.True);
                }
                Assert.That(storage.GetMaterialAmount(bench, material), Is.EqualTo(100));
            }
        });
        Target = SEntMan.GetNetEntity(bench);
        await Activate(Target);
        Assert.That(IsUiOpen(LatheUiKey.Key));
        await SendBui(LatheUiKey.Key, new LatheQueueRecipeMessage(Feeder, 1), Target);
        await RunTicks(32);
        await Server.WaitAssertion(() =>
        {
            Assert.That(benchOutput.Count, Is.EqualTo(9));
            var storage = Server.System<SharedMaterialStorageSystem>();
            foreach (var material in new[] { "Steel", "Glass", "Plastic" })
                Assert.That(storage.GetMaterialAmount(bench, material), Is.EqualTo(100), "Insufficient glass must not debit the other materials.");
            Assert.That(storage.TryInsertMaterialEntity(SPlayer, SSpawnAtPosition("SheetGlass1", MapData.GridCoords), bench), Is.True);
            Assert.That(storage.GetMaterialAmount(bench, "Glass"), Is.EqualTo(200));
        });
        await SendBui(LatheUiKey.Key, new LatheQueueRecipeMessage(Feeder, 1), Target);
        await SendBui(LatheUiKey.Key, new LatheQueueRecipeMessage(Feeder, 1), Target);
        await RunTicks(480);
        await CloseBui(LatheUiKey.Key, Target);
        await Server.WaitAssertion(() =>
        {
            Assert.That(benchOutput.Count, Is.EqualTo(10));
            var feeder = paidFeeder = benchOutput.Output;
            Assert.That(SComp<MetaDataComponent>(feeder).EntityPrototype?.ID, Is.EqualTo(Feeder));
            Assert.That(produced.Add(feeder), Is.True);
            var storage = Server.System<SharedMaterialStorageSystem>();
            foreach (var material in new[] { "Steel", "Glass", "Plastic" })
                Assert.That(storage.GetMaterialAmount(bench, material), Is.Zero);
            var body = SComp<FishingRodBodyComponent>(feeder);
            Assert.That(body.Grade, Is.EqualTo(2));
            Assert.That(body.Techniques, Is.EquivalentTo(new[] { FishingTechnique.Bottom }));
            Assert.That(FishingGearWikiRatings.Rod(Feeder), Is.EqualTo(new FishingRodRating(3.30, 1.50, 4.00, 20, 70)));
            Assert.That(HandSys.TryPickupAnyHand(SPlayer, feeder, animate: false), Is.True);
            var depot = Server.System<FishingDepotSystem>();
            Assert.That(depot.TryDeposit(SPlayer, rack, feeder), Is.EqualTo(FishingDepotResult.Success));
            var rigs = Server.System<FishingRigSystem>();
            var view = depot.GetSnapshot(SPlayer, bench);
            Assert.That(depot.Begin(SPlayer, bench, rig, view.InventoryGeneration), Is.EqualTo(FishingDepotResult.Success));
            view = depot.GetSnapshot(SPlayer, bench);
            var refusedRevision = view.Revision;
            Assert.That(depot.Stage(SPlayer, bench, view.DraftId, view.Revision, FishingRigSlot.Body, feeder),
                Is.EqualTo(FishingDepotResult.Incompatible), "Bottom-only feeder blank cannot replace the complete Float layout.");
            view = depot.GetSnapshot(SPlayer, bench);
            Assert.That(view.Revision, Is.EqualTo(refusedRevision));
            Assert.That(rigs.CanFit(rig, FishingRigSlot.Body, feeder), Is.False);
            Assert.That(rigs.TryCaptureFloatRig(rig, out var unchanged), Is.True);
            Assert.That(unchanged, Is.EqualTo(originalFloat));
            Assert.That(view.Inventory.Count(row => row.Item == SEntMan.GetNetEntity(feeder)), Is.EqualTo(1));
            // Return the unchanged, valid original via the real assembly/owner-ready path.
            Assert.That(depot.Commit(SPlayer, bench, view.DraftId, view.Revision, requireOwnerReady: true), Is.EqualTo(FishingDepotResult.Success));
            var ticket = depot.GetSnapshot(SPlayer, bench).ReadyTicket;
            Assert.That(ticket, Is.Not.Zero);
            Assert.That(depot.CollectReady(SPlayer, bench, rig, ticket), Is.EqualTo(FishingDepotResult.Success));
            Assert.That(HandSys.IsHolding(SPlayer, rig, out _), Is.True);
            Assert.That(rigs.TryCaptureFloatRig(rig, out var collected), Is.True);
            Assert.That(collected, Is.EqualTo(originalFloat));
            view = depot.GetSnapshot(SPlayer, bench);
            Assert.That(view.Inventory.Count(row => row.Item == SEntMan.GetNetEntity(feeder)), Is.EqualTo(1));
            Assert.That(view.ReadyTicket, Is.Zero);
        });

        // The same actually purchased research exposes two physical Spin designs
        // only at the dedicated bench. First prove the original Float rig can really
        // cast on this exact test surface, so subsequent Spin denial is not a map gate.
        FishingFloatRigSnapshot beforeSpin = default;
        EntityUid water = default;
        EntityCoordinates aim = default;
        await Server.WaitAssertion(() =>
        {
            var rigs = Server.System<FishingRigSystem>();
            Assert.That(rigs.TryCaptureFloatRig(rig, out beforeSpin), Is.True);
            Assert.That(beforeSpin, Is.EqualTo(originalFloat));
            var origin = MapData.GridCoords.Offset(new Vector2(0.5f, 0.5f));
            Transform.SetCoordinates(SPlayer, origin);
            aim = MapData.GridCoords.Offset(new Vector2(2.5f, -1.5f));
            water = SSpawnAtPosition("TestStationSpinRecipeWater", aim);
            Assert.That(SComp<TransformComponent>(water).Anchored, Is.True);
            var maps = Server.System<SharedMapSystem>();
            var tile = maps.TileIndicesFor(MapData.Grid.Owner, MapData.Grid.Comp, aim);
            Assert.That(Server.System<SharedFishingWaterSystem>().TryGetWater(MapData.Grid, tile,
                out var actualWater, out var profile), Is.True);
            Assert.That(actualWater, Is.EqualTo(water));
            Assert.That(profile!.ExternalCycle, Is.True);
            Assert.That(HandSys.IsHolding(SPlayer, rig, out var hand), Is.True);
            HandSys.TrySetActiveHand(SPlayer, hand);
            Assert.That(HandSys.TryGetActiveItem(SPlayer, out var held) && held == rig, Is.True);
            var cycle = Server.System<FloatCycleSystem>();
            SEntMan.EventBus.RaiseLocalEvent(rig, new ThrowFishingLureActionEvent { Performer = SPlayer, Target = aim });
            Assert.That(cycle.GetState(SPlayer)?.Phase, Is.EqualTo(FloatPhase.Cast));
            var originalLure = SComp<FishingRodComponent>(rig).FishingLure;
            Assert.That(originalLure, Is.Not.Null);
            Assert.That(SComp<FishingLureComponent>(originalLure!.Value).FishingRod, Is.EqualTo(rig));
            SEntMan.EventBus.RaiseLocalEvent(rig, new PullFishingLureActionEvent { Performer = SPlayer });
            Assert.That(cycle.GetState(SPlayer), Is.Null);
            Assert.That(SComp<FishingRodComponent>(rig).FishingLure, Is.Null);
            Assert.That(Server.System<FishingDepotSystem>().TryDeposit(SPlayer, rack, rig),
                Is.EqualTo(FishingDepotResult.Success));

            var bodyCosts = Server.ProtoMan.Index<LatheRecipePrototype>(Ultralight);
            Assert.That(bodyCosts.Result?.Id, Is.EqualTo(Ultralight));
            Assert.That(bodyCosts.ApplyMaterialDiscount, Is.False);
            Assert.That(bodyCosts.CompleteTime.TotalSeconds, Is.EqualTo(4));
            Assert.That(bodyCosts.Materials.Count, Is.EqualTo(3));
            foreach (var material in new[] { "Steel", "Glass", "Plastic" })
                Assert.That(bodyCosts.Materials[material], Is.EqualTo(100));
            var spoonCosts = Server.ProtoMan.Index<LatheRecipePrototype>(CastingSpoon);
            Assert.That(spoonCosts.Result?.Id, Is.EqualTo(CastingSpoon));
            Assert.That(spoonCosts.ApplyMaterialDiscount, Is.False);
            Assert.That(spoonCosts.CompleteTime.TotalSeconds, Is.EqualTo(2));
            Assert.That(spoonCosts.Materials.Count, Is.EqualTo(1));
            Assert.That(spoonCosts.Materials["Steel"], Is.EqualTo(100));
            var storage = Server.System<SharedMaterialStorageSystem>();
            Assert.That(storage.GetMaterialAmount(bench, "Plastic"), Is.Zero);
            Assert.That(storage.TryInsertMaterialEntity(SPlayer, SSpawnAtPosition("SheetSteel1", MapData.GridCoords), bench), Is.True);
            Assert.That(storage.TryInsertMaterialEntity(SPlayer, SSpawnAtPosition("SheetGlass1", MapData.GridCoords), bench), Is.True);
        });
        Target = SEntMan.GetNetEntity(bench);
        await Activate(Target);
        Assert.That(IsUiOpen(LatheUiKey.Key));
        await SendBui(LatheUiKey.Key, new LatheQueueRecipeMessage(Ultralight, 1), Target);
        await RunTicks(32);
        await Server.WaitAssertion(() =>
        {
            var storage = Server.System<SharedMaterialStorageSystem>();
            Assert.That(benchOutput.Count, Is.EqualTo(10), "Missing plastic refuses the actual print.");
            Assert.That(storage.GetMaterialAmount(bench, "Steel"), Is.EqualTo(100));
            Assert.That(storage.GetMaterialAmount(bench, "Glass"), Is.EqualTo(100));
            Assert.That(storage.GetMaterialAmount(bench, "Plastic"), Is.Zero);
            Assert.That(storage.TryInsertMaterialEntity(SPlayer, SSpawnAtPosition("SheetPlastic1", MapData.GridCoords), bench), Is.True);
        });
        await SendBui(LatheUiKey.Key, new LatheQueueRecipeMessage(Ultralight, 1), Target);
        await SendBui(LatheUiKey.Key, new LatheQueueRecipeMessage(Ultralight, 1), Target);
        await RunTicks(360);
        EntityUid spinBody = default;
        await Server.WaitAssertion(() =>
        {
            Assert.That(benchOutput.Count, Is.EqualTo(11));
            spinBody = benchOutput.Output;
            Assert.That(SComp<MetaDataComponent>(spinBody).EntityPrototype?.ID, Is.EqualTo(Ultralight));
            Assert.That(produced.Add(spinBody), Is.True);
            var body = SComp<FishingRodBodyComponent>(spinBody);
            Assert.That(body.Grade, Is.EqualTo(2));
            Assert.That(body.Techniques, Is.EquivalentTo(new[] { FishingTechnique.Spin }));
            Assert.That(FishingGearWikiRatings.Rod(Ultralight), Is.EqualTo(new FishingRodRating(2, 1.5, 3.2, 2, 9)));
            var storage = Server.System<SharedMaterialStorageSystem>();
            foreach (var material in new[] { "Steel", "Glass", "Plastic" })
                Assert.That(storage.GetMaterialAmount(bench, material), Is.Zero);
            Assert.That(HandSys.TryPickupAnyHand(SPlayer, spinBody, animate: false), Is.True);
            Assert.That(Server.System<FishingDepotSystem>().TryDeposit(SPlayer, rack, spinBody),
                Is.EqualTo(FishingDepotResult.Success));
            Assert.That(storage.TryInsertMaterialEntity(SPlayer, SSpawnAtPosition("SheetSteel1", MapData.GridCoords), bench), Is.True);
        });
        await SendBui(LatheUiKey.Key, new LatheQueueRecipeMessage(CastingSpoon, 1), Target);
        await SendBui(LatheUiKey.Key, new LatheQueueRecipeMessage(CastingSpoon, 1), Target);
        await RunTicks(360);
        await CloseBui(LatheUiKey.Key, Target);
        await Server.WaitAssertion(() =>
        {
            Assert.That(benchOutput.Count, Is.EqualTo(12), "Exactly one original paid spoon.");
            var spoon = benchOutput.Output;
            Assert.That(SComp<MetaDataComponent>(spoon).EntityPrototype?.ID, Is.EqualTo(CastingSpoon));
            Assert.That(produced.Add(spoon), Is.True);
            Assert.That(Server.System<SharedMaterialStorageSystem>().GetMaterialAmount(bench, "Steel"), Is.Zero);
            var tackle = SComp<FishingTackleComponent>(spoon);
            Assert.That(tackle.Slot, Is.EqualTo(FishingRigSlot.Terminal));
            Assert.That(tackle.MinimumBodyGrade, Is.EqualTo(2));
            Assert.That(tackle.Techniques, Is.EquivalentTo(new[] { FishingTechnique.Spin }));
            Assert.That(tackle.MountedSprite, Is.EqualTo("_Arcane/Objects/Specific/Fishing/casting_spoon_silver_7g.rsi"));
            Assert.That(tackle.MountedState, Is.EqualTo("attach_casting_spoon_silver_7g"));
            var depot = Server.System<FishingDepotSystem>();
            var rigs = Server.System<FishingRigSystem>();
            Assert.That(HandSys.TryPickupAnyHand(SPlayer, spoon, animate: false), Is.True);
            Assert.That(depot.TryDeposit(SPlayer, rack, spoon), Is.EqualTo(FishingDepotResult.Success));
            Assert.That(rigs.CanFit(rig, FishingRigSlot.Body, spinBody), Is.False);
            Assert.That(rigs.CanFit(rig, FishingRigSlot.Terminal, spoon), Is.False);
            var view = depot.GetSnapshot(SPlayer, bench);
            Assert.That(depot.Begin(SPlayer, bench, rig, view.InventoryGeneration), Is.EqualTo(FishingDepotResult.Success));
            view = depot.GetSnapshot(SPlayer, bench);
            var refusedRevision = view.Revision;
            Assert.That(depot.Stage(SPlayer, bench, view.DraftId, view.Revision, FishingRigSlot.Body, spinBody),
                Is.EqualTo(FishingDepotResult.Incompatible));
            Assert.That(depot.Stage(SPlayer, bench, view.DraftId, view.Revision, FishingRigSlot.Terminal, spoon),
                Is.EqualTo(FishingDepotResult.Incompatible));
            view = depot.GetSnapshot(SPlayer, bench);
            Assert.That(view.Revision, Is.EqualTo(refusedRevision));
            Assert.That(rigs.MatchesFloatRig(rig, beforeSpin), Is.True);
            Assert.That(view.Inventory.Count(row => row.Item == SEntMan.GetNetEntity(spinBody)), Is.EqualTo(1));
            Assert.That(view.Inventory.Count(row => row.Item == SEntMan.GetNetEntity(spoon)), Is.EqualTo(1));

            // Transition the same paid original rig from starter Float to physical Spin.
            // Replace the actual starter reel and line with our paid advanced originals
            // after the draft has the compatible Spin body and no Float-only parts.
            foreach (var (slot, part) in new (FishingRigSlot, EntityUid?)[]
                     {
                         (FishingRigSlot.Float, null), (FishingRigSlot.Terminal, null),
                         (FishingRigSlot.Body, spinBody), (FishingRigSlot.Reel, replacement),
                         (FishingRigSlot.Line, paidBraid), (FishingRigSlot.Terminal, spoon),
                     })
            {
                view = depot.GetSnapshot(SPlayer, bench);
                Assert.That(depot.Stage(SPlayer, bench, view.DraftId, view.Revision, slot, part),
                    Is.EqualTo(FishingDepotResult.Success));
            }
            view = depot.GetSnapshot(SPlayer, bench);
            Assert.That(rigs.MatchesFloatRig(rig, beforeSpin), Is.True, "Until commit, nothing has moved.");
            Assert.That(depot.Commit(SPlayer, bench, view.DraftId, view.Revision, requireOwnerReady: true),
                Is.EqualTo(FishingDepotResult.Success));
            var ticket = depot.GetSnapshot(SPlayer, bench).ReadyTicket;
            Assert.That(ticket, Is.Not.Zero);
            Assert.That(depot.CollectReady(SPlayer, bench, rig, ticket), Is.EqualTo(FishingDepotResult.Success));
            Assert.That(HandSys.IsHolding(SPlayer, rig, out var hand), Is.True);
            HandSys.TrySetActiveHand(SPlayer, hand);
            Assert.That(HandSys.TryGetActiveItem(SPlayer, out var held) && held == rig, Is.True);
            Assert.That(rigs.GetInstalledPart(rig, FishingRigSlot.Body), Is.EqualTo(spinBody));
            Assert.That(rigs.GetInstalledPart(rig, FishingRigSlot.Reel), Is.EqualTo(replacement));
            Assert.That(rigs.GetInstalledPart(rig, FishingRigSlot.Line), Is.EqualTo(paidBraid));
            Assert.That(rigs.GetInstalledPart(rig, FishingRigSlot.Terminal), Is.EqualTo(spoon));
            Assert.That(rigs.GetInstalledPart(rig, FishingRigSlot.Float), Is.Null);
            Assert.That(rigs.GetInstalledPart(rig, FishingRigSlot.Accessory), Is.Null);
            Assert.That(rigs.TryCaptureFloatRig(rig, out _), Is.False);
            var measured = FishingGearWikiRatings.Resolve(Ultralight, FineSpin, Braid)!.Value;
            Assert.That(measured.LoadedLineM, Is.EqualTo(100));
            Assert.That(measured.FailureLimitKgf, Is.EqualTo(1.80));
            Assert.That(measured.CheckCastLoad(7), Is.EqualTo(FishingCastLoad.Rated), "Source weight is within the reference blank rating, not a dynamic cast promise.");
            view = depot.GetSnapshot(SPlayer, bench);
            var feederNet = view.Inventory.Single(row => row.Prototype == Feeder).Item;
            Assert.That(feederNet, Is.EqualTo(SEntMan.GetNetEntity(paidFeeder)), "Feeder remains the same physical rack item after the independent Spin transition.");
            foreach (var displaced in new[] { beforeSpin.Body, beforeSpin.Terminal, beforeSpin.Float, beforeSpin.Reel, beforeSpin.Line })
                Assert.That(view.Inventory.Count(row => row.Item == SEntMan.GetNetEntity(displaced)), Is.EqualTo(1));
            Assert.That(view.Inventory.Select(row => row.Item), Does.Not.Contain(SEntMan.GetNetEntity(spinBody)));
            Assert.That(view.Inventory.Select(row => row.Item), Does.Not.Contain(SEntMan.GetNetEntity(spoon)));
            Assert.That(view.Inventory.Select(row => row.Item), Does.Not.Contain(SEntMan.GetNetEntity(replacement)));
            Assert.That(view.Inventory.Select(row => row.Item), Does.Not.Contain(SEntMan.GetNetEntity(paidBraid)));

            // Source recipe does not activate Spin. The same genuine water and actor
            // used by the positive Float control must reject the complete Spin rig.
            Transform.SetCoordinates(SPlayer, MapData.GridCoords.Offset(new Vector2(0.5f, 0.5f)));
            Assert.That(SEntMan.EntityExists(water), Is.True);
            Assert.That(Server.System<SharedFishingWaterSystem>().TryGetWater(MapData.Grid,
                Server.System<SharedMapSystem>().TileIndicesFor(MapData.Grid.Owner, MapData.Grid.Comp, aim),
                out var actualWater, out _), Is.True);
            Assert.That(actualWater, Is.EqualTo(water));
            var action = new ThrowFishingLureActionEvent { Performer = SPlayer, Target = aim };
            SEntMan.EventBus.RaiseLocalEvent(rig, action);
            Assert.That(action.Handled, Is.True);
            Assert.That(Server.System<FloatCycleSystem>().GetState(SPlayer), Is.Null);
            Assert.That(SComp<FishingRodComponent>(rig).FishingLure, Is.Null);
            Assert.That(SEntMan.EntityQuery<FishingLureComponent>().Any(l => l.FishingRod == rig), Is.False);
            Assert.That(HandSys.TryGetActiveItem(SPlayer, out held) && held == rig, Is.True);
            Assert.That(rigs.GetInstalledPart(rig, FishingRigSlot.Terminal), Is.EqualTo(spoon));
        });

        await Client.WaitAssertion(() =>
        {
            var cache = Client.ResolveDependency<IResourceCache>();
            var portrait = cache.GetResource<TextureResource>(
                "/Textures/_Arcane/Interface/Fishing/GearPreviews/terminal/ArcaneFishingTackleCastingSpoonSilver7g.png",
                useFallback: false).Texture;
            Assert.That(portrait.Size, Is.EqualTo(new Vector2i(128, 128)));
            var rsi = cache.GetResource<RSIResource>(
                "/Textures/_Arcane/Objects/Specific/Fishing/casting_spoon_silver_7g.rsi", useFallback: false).RSI;
            Assert.That(rsi.Size, Is.EqualTo(new Vector2i(32, 32)));
            foreach (var stateName in new[] { "part_casting_spoon_silver_7g", "attach_casting_spoon_silver_7g" })
            {
                Assert.That(rsi.TryGetState(stateName, out var state), Is.True);
                Assert.That(state!.Frame0.Size, Is.EqualTo(new Vector2i(32, 32)));
            }
        });

        // The real paid advanced research and all prior physical results are
        // already proven above. Extend that same route once with an actual
        // long Russian queued recipe, not a detached/mock layout or fake grant.
        await CheckCompactFineSpinQueue();

        async Task CheckCompactFineSpinQueue()
        {
            var cfg = Client.CfgMan;
            var gui = Client.ResolveDependency<IUserInterfaceManager>();
            var oldScale = 1f;
            var oldAuto = true;
            var oldCulture = "";
            var outputBefore = 0;
            var opened = false;
            var sends = new List<int>();
            var benchNet = SEntMan.GetNetEntity(bench);
            await Client.WaitAssertion(() =>
            {
                oldScale = cfg.GetCVar(CVars.DisplayUIScale);
                oldAuto = cfg.GetCVar(CVars.ResAutoScaleEnabled);
                oldCulture = cfg.GetCVar(CVars.LocCultureName);
                cfg.SetCVar(CVars.ResAutoScaleEnabled, false);
                cfg.SetCVar(CVars.DisplayUIScale, 1.75f);
                cfg.SetCVar(CVars.LocCultureName, "ru-RU");
            });
            try
            {
                await RunTicks(8);
                await Server.WaitAssertion(() =>
                {
                    Assert.That(IsAvailable(), Is.True);
                    var lathe = SComp<LatheComponent>(bench);
                    Assert.That(lathe.Queue, Is.Empty);
                    Assert.That(lathe.CurrentRecipe, Is.Null);
                    outputBefore = benchOutput.Count;
                    var storage = Server.System<SharedMaterialStorageSystem>();
                    foreach (var sheet in new[] { "SheetSteel1", "SheetPlastic1" })
                        for (var i = 0; i < 10; i++)
                            Assert.That(storage.TryInsertMaterialEntity(SPlayer, SSpawnAtPosition(sheet, MapData.GridCoords), bench), Is.True);
                    Assert.That(storage.GetMaterialAmount(bench, "Steel"), Is.EqualTo(1000));
                    Assert.That(storage.GetMaterialAmount(bench, "Plastic"), Is.EqualTo(1000));
                });
                Target = benchNet;
                await Activate(Target);
                Assert.That(IsUiOpen(LatheUiKey.Key));
                opened = true;
                LatheMenu menu = null!;
                Button queueTab = null!;
                await Client.WaitAssertion(() =>
                {
                    menu = GetWindow<LatheMenu>();
                    // Same supported native window size request as the existing
                    // workbench resize tests. Use minimum compact width, leave
                    // enough viewport height; never change a child's geometry.
                    menu.SetSize = new Vector2(350, 330);
                    menu.QueueDeleteAction += index => sends.Add(index);
                });
                await RunTicks(12);
                await Client.WaitAssertion(() =>
                {
                    Assert.That(menu.Width, Is.EqualTo(350f).Within(2f));
                    Assert.That(menu.Height, Is.LessThanOrEqualTo(332f));
                    var familyStatus = All(menu).OfType<RichTextLabel>().Single(label => label.Name == "FishingMudwaterCatalogue");
                    Assert.That(familyStatus.VisibleInTree, Is.True);
                    Assert.That(familyStatus.GetMessage(), Is.EqualTo(Loc.GetString("fishing-research-catalogue",
                        ("available", 0), ("total", 4))));
                    Assert.That(familyStatus.Width, Is.GreaterThan(0f).And.LessThanOrEqualTo(menu.Width));
                    queueTab = All(menu).OfType<Button>().Single(button => button.VisibleInTree &&
                        button.Text == Loc.GetString("fishing-workbench-native-tab-queue"));
                });
                await FocusNative(queueTab);
                await PressNative(Keyboard.Key.Return);
                await Client.WaitAssertion(() =>
                {
                    Assert.That(queueTab.Pressed, Is.True);
                    Assert.That(menu.FindControl<BoxContainer>("QueueList").VisibleInTree, Is.True);
                });

                // Real funded batch (10); ordinary current first item is removed
                // from the pending count by the server, not a fake queue fixture.
                await SendBui(LatheUiKey.Key, new LatheQueueRecipeMessage(FineSpin, 10), benchNet);
                var queued = false;
                for (var i = 0; i < 20 && !queued; i++)
                {
                    await RunTicks(2);
                    await Client.WaitPost(() => queued = menu.FindControl<BoxContainer>("QueueList").Children
                        .OfType<QueuedRecipeControl>().Count() == 1);
                }
                Assert.That(queued, Is.True);
                await Server.WaitAssertion(() =>
                {
                    var lathe = SComp<LatheComponent>(bench);
                    Assert.That(lathe.CurrentRecipe?.Id, Is.EqualTo(FineSpin));
                    var batch = lathe.Queue.Single();
                    Assert.That(batch.Recipe.Id, Is.EqualTo(FineSpin));
                    Assert.That(batch.ItemsRequested, Is.EqualTo(10));
                    Assert.That(batch.ItemsPrinted, Is.EqualTo(1));
                    var storage = Server.System<SharedMaterialStorageSystem>();
                    Assert.That(storage.GetMaterialAmount(bench, "Steel"), Is.Zero);
                    Assert.That(storage.GetMaterialAmount(bench, "Plastic"), Is.Zero);
                });
                QueuedRecipeControl row = null!;
                RichTextLabel caption = null!;
                BaseButton[] actions = [];
                ScrollContainer scroll = null!;
                await Client.WaitAssertion(() =>
                {
                    row = menu.FindControl<BoxContainer>("QueueList").Children.OfType<QueuedRecipeControl>().Single();
                    caption = All(row).OfType<RichTextLabel>().Single(label => label.Name == "FishingQueueWrappedName");
                    var name = Client.EntMan.System<Content.Client.Lathe.LatheSystem>().GetRecipeName(FineSpin);
                    Assert.That(name, Is.EqualTo("точная безынерционная катушка"));
                    Assert.That(caption.GetMessage(), Is.EqualTo(Loc.GetString("lathe-menu-item-batch",
                        ("index", 1), ("name", name), ("printed", 1), ("total", 10))));
                    Assert.That(caption.VisibleInTree, Is.True);
                    Assert.That(caption.PixelSize.Y, Is.GreaterThanOrEqualTo(42),
                        "The long full caption must occupy at least two real lines at 175%, not a single clipped label.");
                    scroll = Parents(row).OfType<ScrollContainer>().First(control => control.VScrollEnabled);
                    Assert.That(scroll.HScrollEnabled, Is.False);
                    AssertHorizontal(caption, scroll);
                    Assert.That(caption.GlobalPixelRect.Top, Is.GreaterThanOrEqualTo(scroll.GlobalPixelRect.Top - 2));
                    Assert.That(caption.GlobalPixelRect.Bottom, Is.LessThanOrEqualTo(scroll.GlobalPixelRect.Bottom + 2));
                    actions = row.FishingKeyboardButtons.ToArray();
                    Assert.That(actions, Has.Length.EqualTo(3));
                    Assert.That(actions[0].Disabled && actions[1].Disabled && !actions[2].Disabled, Is.True);
                    Assert.That(actions.All(button => button.VisibleInTree && button.CanKeyboardFocus), Is.True);
                    foreach (var button in actions)
                    {
                        AssertHorizontal(button, scroll);
                        Assert.That(button.GlobalPixelRect.Top, Is.GreaterThanOrEqualTo(caption.GlobalPixelRect.Bottom - 2));
                    }
                });
                // Actual mapped keyboard focus scrolls the original Delete
                // button into view. No new action, callback, or direct queue API.
                await FocusNative(actions[2]);
                await RunTicks(5);
                await Client.WaitAssertion(() =>
                {
                    Assert.That(gui.KeyboardFocused, Is.SameAs(actions[2]));
                    foreach (var button in actions)
                    {
                        AssertHorizontal(button, scroll);
                        Assert.That(button.GlobalPixelRect.Top, Is.GreaterThanOrEqualTo(scroll.GlobalPixelRect.Top - 2));
                        Assert.That(button.GlobalPixelRect.Bottom, Is.LessThanOrEqualTo(scroll.GlobalPixelRect.Bottom + 2));
                    }
                    var delete = actions[2];
                    var center = new ScreenCoordinates(delete.GlobalPixelPosition + delete.PixelSize / 2, delete.Window!.Id);
                    Assert.That(gui.MouseGetControl(center), Is.SameAs(delete), "Native Delete center must be usable.");
                });
                await PressNative(Keyboard.Key.Return);
                await RunTicks(12);
                await Server.WaitAssertion(() =>
                {
                    var lathe = SComp<LatheComponent>(bench);
                    Assert.That(lathe.Queue, Is.Empty);
                    Assert.That(lathe.CurrentRecipe?.Id, Is.EqualTo(FineSpin));
                    var storage = Server.System<SharedMaterialStorageSystem>();
                    // One current piece remains paid; nine genuinely queued
                    // pieces are refunded by the existing native delete path.
                    Assert.That(storage.GetMaterialAmount(bench, "Steel"), Is.EqualTo(900));
                    Assert.That(storage.GetMaterialAmount(bench, "Plastic"), Is.EqualTo(900));
                });
                await Client.WaitAssertion(() => Assert.That(sends, Is.EqualTo(new[] { 0 })));
                await RunTicks(360);
                await Server.WaitAssertion(() =>
                {
                    Assert.That(benchOutput.Count, Is.EqualTo(outputBefore + 1));
                    Assert.That(SComp<MetaDataComponent>(benchOutput.Output).EntityPrototype?.ID, Is.EqualTo(FineSpin));
                    Assert.That(produced.Add(benchOutput.Output), Is.True);
                    Assert.That(SComp<LatheComponent>(bench).Queue, Is.Empty);
                    Assert.That(SComp<LatheComponent>(bench).CurrentRecipe, Is.Null);
                });
            }
            finally
            {
                try
                {
                    if (opened)
                        await CloseBui(LatheUiKey.Key, benchNet);
                }
                finally
                {
                    await Client.WaitPost(() =>
                    {
                        Client.ResolveDependency<IInputManager>().ReleaseAllKeys();
                        cfg.SetCVar(CVars.LocCultureName, oldCulture);
                        cfg.SetCVar(CVars.ResAutoScaleEnabled, oldAuto);
                        cfg.SetCVar(CVars.DisplayUIScale, oldScale);
                    });
                }
            }

            async Task FocusNative(Control control)
            {
                for (var i = 0; i < 64; i++)
                {
                    var focused = false;
                    await Client.WaitAssertion(() => focused = gui.KeyboardFocused == control);
                    if (focused)
                        return;
                    await PressNative(Keyboard.Key.Tab);
                }
                Assert.Fail("Native mapped Tab did not reach the existing queue control.");
            }

            async Task PressNative(Keyboard.Key key)
            {
                var args = new KeyEventArgs(key, false, false, false, false, false, 0);
                await Client.WaitPost(() => Client.ResolveDependency<IInputManager>().KeyDown(args));
                try { await RunTicks(1); }
                finally { await Client.WaitPost(() => Client.ResolveDependency<IInputManager>().KeyUp(args)); }
                await RunTicks(1);
            }

            static void AssertHorizontal(Control control, ScrollContainer scroll)
            {
                Assert.That(control.PixelSize.X, Is.GreaterThan(0));
                Assert.That(control.GlobalPixelRect.Left, Is.GreaterThanOrEqualTo(scroll.GlobalPixelRect.Left - 2));
                Assert.That(control.GlobalPixelRect.Right, Is.LessThanOrEqualTo(scroll.GlobalPixelRect.Right + 2));
            }

            static IEnumerable<Control> All(Control root)
            {
                foreach (var child in root.Children)
                {
                    yield return child;
                    foreach (var nested in All(child))
                        yield return nested;
                }
            }

            static IEnumerable<Control> Parents(Control child)
            {
                for (var parent = child.Parent; parent != null; parent = parent.Parent)
                    yield return parent;
            }
        }

        void RejectAndCollect(FishingDepotSystem depot, FishingRigSlot slot, EntityUid part, FishingFloatRigSnapshot expected)
        {
            var rigs = Server.System<FishingRigSystem>();
            var view = depot.GetSnapshot(SPlayer, bench);
            Assert.That(depot.Begin(SPlayer, bench, rig, view.InventoryGeneration), Is.EqualTo(FishingDepotResult.Success));
            view = depot.GetSnapshot(SPlayer, bench);
            var revision = view.Revision;
            Assert.That(depot.Stage(SPlayer, bench, view.DraftId, view.Revision, slot, part), Is.EqualTo(FishingDepotResult.Incompatible));
            view = depot.GetSnapshot(SPlayer, bench);
            Assert.That(view.Revision, Is.EqualTo(revision));
            Assert.That(rigs.CanFit(rig, slot, part), Is.False);
            Assert.That(rigs.MatchesFloatRig(rig, expected), Is.True);
            Assert.That(view.Inventory.Count(row => row.Item == SEntMan.GetNetEntity(part)), Is.EqualTo(1));
            Assert.That(depot.Commit(SPlayer, bench, view.DraftId, view.Revision, requireOwnerReady: true), Is.EqualTo(FishingDepotResult.Success));
            var ticket = depot.GetSnapshot(SPlayer, bench).ReadyTicket;
            Assert.That(ticket, Is.Not.Zero);
            Assert.That(depot.CollectReady(SPlayer, bench, rig, ticket), Is.EqualTo(FishingDepotResult.Success));
            Assert.That(HandSys.IsHolding(SPlayer, rig, out _), Is.True);
            Assert.That(rigs.MatchesFloatRig(rig, expected), Is.True);
            view = depot.GetSnapshot(SPlayer, bench);
            Assert.That(view.ReadyTicket, Is.Zero);
            Assert.That(view.Inventory.Count(row => row.Item == SEntMan.GetNetEntity(part)), Is.EqualTo(1));
        }

        void StageCollect(FishingDepotSystem depot, FishingRigSlot slot, EntityUid part)
        {
            var view = depot.GetSnapshot(SPlayer, bench);
            Assert.That(depot.Begin(SPlayer, bench, rig, view.InventoryGeneration), Is.EqualTo(FishingDepotResult.Success));
            view = depot.GetSnapshot(SPlayer, bench);
            Assert.That(depot.Stage(SPlayer, bench, view.DraftId, view.Revision, slot, part), Is.EqualTo(FishingDepotResult.Success));
            view = depot.GetSnapshot(SPlayer, bench);
            Assert.That(depot.Commit(SPlayer, bench, view.DraftId, view.Revision, requireOwnerReady: true), Is.EqualTo(FishingDepotResult.Success));
            var ticket = depot.GetSnapshot(SPlayer, bench).ReadyTicket;
            Assert.That(ticket, Is.Not.Zero);
            Assert.That(depot.CollectReady(SPlayer, bench, rig, ticket), Is.EqualTo(FishingDepotResult.Success));
            Assert.That(HandSys.IsHolding(SPlayer, rig, out _), Is.True);
        }

        bool IsAvailable()
        {
            var lathe = Server.System<LatheSystem>();
            var serviceRecipes = lathe.GetAvailableRecipes(service, SComp<LatheComponent>(service));
            var stationRecipes = lathe.GetAvailableRecipes(bench, SComp<LatheComponent>(bench));
            var onService = serviceRecipes.Any(x => x.Id == FineSpin);
            Assert.That(stationRecipes.Any(x => x.Id == FineSpin), Is.EqualTo(onService));
            foreach (var managed in Managed)
            {
                Assert.That(serviceRecipes.Any(x => x.Id == managed), Is.False);
                Assert.That(stationRecipes.Any(x => x.Id == managed), Is.False);
            }
            foreach (var dedicated in OrdinaryAdvanced.Except(new[] { FineSpin }))
            {
                Assert.That(serviceRecipes.Any(x => x.Id == dedicated), Is.False);
                Assert.That(stationRecipes.Any(x => x.Id == dedicated), Is.EqualTo(onService),
                    "Dedicated ordinary workbench designs must honor the same paid advanced research.");
            }
            return onService;
        }

        async Task ExpectProgress(int expected)
            => await Server.WaitAssertion(() =>
            {
                var db = SComp<TechnologyDatabaseComponent>(server);
                Assert.That(db.ExperimentProgress.Single(x => x.ExperimentId == Experiment).Progress, Is.EqualTo(expected));
                Assert.That(IsAvailable(), Is.False);
            });
    }
}
