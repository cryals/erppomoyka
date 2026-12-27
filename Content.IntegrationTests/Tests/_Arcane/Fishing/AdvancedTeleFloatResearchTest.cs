using System.Linq;
using Content.Arcane.Server.Fishing;
using Content.Arcane.Server.Fishing.Logistics;
using Content.Arcane.Shared.Fishing;
using Content.Arcane.Shared.Fishing.Logistics;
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
    private const string Tech = "FishingEquipAdv";
    private const string Experiment = "ScanningFish";
    protected override string PlayerPrototype => "MobHuman";

    [Test]
    public async Task ResearchByScanningUnlocksPaidTeleFloatAndPencilAndCollectsSameRod()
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
            foreach (var machine in new[] { service, bench })
                Assert.That(lathe.GetAvailableRecipes(machine, SComp<LatheComponent>(machine), getUnavailable: true)
                    .Select(x => x.Id), Does.Contain(Pencil).And.Contain(FineSpin).And.Contain(RearSpin).And.Contain(Mono018));
            Assert.That(lathe.GetAvailableRecipes(service, SComp<LatheComponent>(service), getUnavailable: true)
                .Select(x => x.Id), Does.Not.Contain(Braid), "Braid is exclusive to the dedicated fishing workbench pack.");
            Assert.That(lathe.GetAvailableRecipes(bench, SComp<LatheComponent>(bench), getUnavailable: true)
                .Select(x => x.Id), Does.Contain(Braid));
            var storage = Server.System<SharedMaterialStorageSystem>();
            foreach (var sheet in new[] { "SheetSteel1", "SheetGlass1", "SheetPlastic1" })
            {
                var material = SSpawnAtPosition(sheet, MapData.GridCoords);
                Assert.That(storage.TryInsertMaterialEntity(SPlayer, material, service), Is.True, sheet);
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

        Target = SEntMan.GetNetEntity(service);
        await Activate(Target);
        Assert.That(IsUiOpen(LatheUiKey.Key));
        await SendBui(LatheUiKey.Key, new LatheQueueRecipeMessage(Recipe, 1), Target);
        await SendBui(LatheUiKey.Key, new LatheQueueRecipeMessage(Recipe, 1), Target);
        await RunTicks(360);
        await Server.WaitAssertion(() =>
        {
            Assert.That(output.Count, Is.EqualTo(1));
            Assert.That(SComp<MetaDataComponent>(output.Output).EntityPrototype?.ID, Is.EqualTo(Recipe));
            foreach (var mat in new[] { "Steel", "Glass", "Plastic" })
                Assert.That(Server.System<SharedMaterialStorageSystem>().GetMaterialAmount(service, mat), Is.Zero, mat);
        });

        await CloseBui(LatheUiKey.Key, Target);
        // Fabricate the whole usable layout, not just a body entity. No finished gear is spawned by the fixture.
        var build = new (FishingRigSlot? Slot, string Id)[]
        {
            (null, "ArcaneFishingRig"), (FishingRigSlot.Body, Recipe),
            (FishingRigSlot.Reel, "ArcaneFishingTackleReelOpenSpin"), (FishingRigSlot.Line, "ArcaneFishingTackleLineMono"),
            (FishingRigSlot.Terminal, "ArcaneFishingTackleHookBarbed"), (FishingRigSlot.Float, "ArcaneFishingTackleFloatPear"),
        };
        var parts = new Dictionary<FishingRigSlot, EntityUid>();
        var produced = new HashSet<EntityUid>();
        EntityUid rig = default;
        await Server.WaitAssertion(() =>
        {
            HandSys.DropAll(SPlayer); // Last scanned fish is not part of this outfit.
            var storage = Server.System<SharedMaterialStorageSystem>();
            foreach (var (item, count) in new[] { ("SheetSteel1", 4), ("SheetGlass1", 1), ("SheetPlastic1", 5) })
                for (var i = 0; i < count; i++)
                    Assert.That(storage.TryInsertMaterialEntity(SPlayer, SSpawnAtPosition(item, MapData.GridCoords), bench), Is.True);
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
        await SendBui(LatheUiKey.Key, new LatheQueueRecipeMessage(Recipe, 1), Target);
        await RunTicks(360);
        await CloseBui(LatheUiKey.Key, Target);
        await Server.WaitAssertion(() =>
        {
            Assert.That(benchOutput.Count, Is.EqualTo(6), "Unfunded second blank must not print.");
            foreach (var mat in new[] { "Steel", "Glass", "Plastic" })
                Assert.That(Server.System<SharedMaterialStorageSystem>().GetMaterialAmount(bench, mat), Is.Zero, mat);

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

            // Keep the paid original rig and every installed part; only the float will change.
            Assert.That(depot.TryDeposit(SPlayer, rack, rig), Is.EqualTo(FishingDepotResult.Success));
            var storage = Server.System<SharedMaterialStorageSystem>();
            Assert.That(storage.TryInsertMaterialEntity(SPlayer, SSpawnAtPosition("SheetPlastic1", MapData.GridCoords), bench), Is.True);
            Assert.That(storage.GetMaterialAmount(bench, "Plastic"), Is.EqualTo(100));
        });

        await Activate(Target);
        Assert.That(IsUiOpen(LatheUiKey.Key));
        await SendBui(LatheUiKey.Key, new LatheQueueRecipeMessage(Pencil, 1), Target);
        await SendBui(LatheUiKey.Key, new LatheQueueRecipeMessage(Pencil, 1), Target);
        await RunTicks(360);
        await CloseBui(LatheUiKey.Key, Target);
        await Server.WaitAssertion(() =>
        {
            // One paid print, no second output from the same sheet.
            Assert.That(benchOutput.Count, Is.EqualTo(7));
            var pencil = benchOutput.Output;
            Assert.That(SComp<MetaDataComponent>(pencil).EntityPrototype?.ID, Is.EqualTo(Pencil));
            Assert.That(produced.Add(pencil), Is.True);
            Assert.That(Server.System<SharedMaterialStorageSystem>().GetMaterialAmount(bench, "Plastic"), Is.Zero);
            Assert.That(HandSys.TryPickupAnyHand(SPlayer, pencil, animate: false), Is.True);
            var depot = Server.System<FishingDepotSystem>();
            Assert.That(depot.TryDeposit(SPlayer, rack, pencil), Is.EqualTo(FishingDepotResult.Success));
            var view = depot.GetSnapshot(SPlayer, bench);
            Assert.That(depot.Begin(SPlayer, bench, rig, view.InventoryGeneration), Is.EqualTo(FishingDepotResult.Success));
            view = depot.GetSnapshot(SPlayer, bench);
            Assert.That(depot.Stage(SPlayer, bench, view.DraftId, view.Revision,
                FishingRigSlot.Float, pencil), Is.EqualTo(FishingDepotResult.Success));
            view = depot.GetSnapshot(SPlayer, bench);
            Assert.That(depot.Commit(SPlayer, bench, view.DraftId, view.Revision, requireOwnerReady: true), Is.EqualTo(FishingDepotResult.Success));
            var ticket = depot.GetSnapshot(SPlayer, bench).ReadyTicket;
            Assert.That(ticket, Is.Not.Zero);
            Assert.That(depot.CollectReady(SPlayer, bench, rig, ticket), Is.EqualTo(FishingDepotResult.Success));
            Assert.That(HandSys.IsHolding(SPlayer, rig, out _), Is.True);
            foreach (var (slot, part) in parts)
                Assert.That(Server.System<FishingRigSystem>().GetInstalledPart(rig, slot),
                    Is.EqualTo(slot == FishingRigSlot.Float ? pencil : part));

            // The real displaced Pear returns to the rack rather than duplicating or disappearing.
            view = depot.GetSnapshot(SPlayer, bench);
            var pearNet = SEntMan.GetNetEntity(parts[FishingRigSlot.Float]);
            Assert.That(view.Inventory.Count(row => row.Item == pearNet), Is.EqualTo(1));
            Assert.That(view.Inventory.Select(row => row.Item), Does.Not.Contain(SEntMan.GetNetEntity(pencil)));
            Assert.That(view.ReadyTicket, Is.Zero);
        });

        // The advanced reel is a physical replacement, not a reskin or a new research payment.
        await Server.WaitAssertion(() =>
        {
            var storage = Server.System<SharedMaterialStorageSystem>();
            var depot = Server.System<FishingDepotSystem>();
            Assert.That(depot.TryDeposit(SPlayer, rack, rig), Is.EqualTo(FishingDepotResult.Success));
            var costs = Server.ProtoMan.Index<LatheRecipePrototype>(FineSpin);
            Assert.That(costs.Result?.Id, Is.EqualTo(FineSpin));
            Assert.That(costs.ApplyMaterialDiscount, Is.False);
            Assert.That(costs.CompleteTime.TotalSeconds, Is.EqualTo(4));
            Assert.That(costs.Materials.Count, Is.EqualTo(2));
            foreach (var (material, sheet) in new[] { ("Steel", "SheetSteel1"), ("Plastic", "SheetPlastic1") })
            {
                Assert.That(costs.Materials[material], Is.EqualTo(100));
                foreach (var machine in new[] { bench, service })
                {
                    Assert.That(storage.GetMaterialAmount(machine, material), Is.Zero);
                    Assert.That(storage.TryInsertMaterialEntity(SPlayer, SSpawnAtPosition(sheet, MapData.GridCoords), machine), Is.True);
                    Assert.That(storage.GetMaterialAmount(machine, material), Is.EqualTo(100));
                }
            }
        });
        await Activate(Target);
        Assert.That(IsUiOpen(LatheUiKey.Key));
        await SendBui(LatheUiKey.Key, new LatheQueueRecipeMessage(FineSpin, 1), Target);
        await SendBui(LatheUiKey.Key, new LatheQueueRecipeMessage(FineSpin, 1), Target);
        await RunTicks(360);
        await CloseBui(LatheUiKey.Key, Target);
        EntityUid replacement = default, priorFloat = default;
        await Server.WaitAssertion(() =>
        {
            Assert.That(benchOutput.Count, Is.EqualTo(8));
            replacement = benchOutput.Output;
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
            var view = depot.GetSnapshot(SPlayer, bench);
            Assert.That(depot.Begin(SPlayer, bench, rig, view.InventoryGeneration), Is.EqualTo(FishingDepotResult.Success));
            view = depot.GetSnapshot(SPlayer, bench);
            Assert.That(depot.Stage(SPlayer, bench, view.DraftId, view.Revision,
                FishingRigSlot.Reel, replacement), Is.EqualTo(FishingDepotResult.Success));
            view = depot.GetSnapshot(SPlayer, bench);
            Assert.That(depot.Commit(SPlayer, bench, view.DraftId, view.Revision, requireOwnerReady: true), Is.EqualTo(FishingDepotResult.Success));
            var ticket = depot.GetSnapshot(SPlayer, bench).ReadyTicket;
            Assert.That(ticket, Is.Not.Zero);
            Assert.That(depot.CollectReady(SPlayer, bench, rig, ticket), Is.EqualTo(FishingDepotResult.Success));
            Assert.That(HandSys.IsHolding(SPlayer, rig, out _), Is.True);
            var rigs = Server.System<FishingRigSystem>();
            Assert.That(rigs.GetInstalledPart(rig, FishingRigSlot.Reel), Is.EqualTo(replacement));
            Assert.That(rigs.TryCaptureFloatRig(rig, out var measured), Is.True);
            Assert.That(measured.Reel, Is.EqualTo(replacement));
            priorFloat = measured.Float;
            Assert.That(SComp<MetaDataComponent>(priorFloat).EntityPrototype?.ID, Is.EqualTo(Pencil));
            Assert.That(measured.Balance.Reel.MaxDragKgf, Is.EqualTo(2.20));
            Assert.That(measured.Balance.Reel.PickupCm, Is.EqualTo(60));
            Assert.That(measured.Balance.Reel.GearRatio, Is.EqualTo(5.3));
            Assert.That(measured.Balance.LoadedLineM, Is.EqualTo(100));
            Assert.That(measured.Balance.FailureLimitKgf, Is.EqualTo(0.90));
            Assert.That(measured.Balance.LineOutsideRecommendation, Is.True);
            Assert.That(FishingGearWikiRatings.Resolve(Recipe, FineSpin, "ArcaneFishingTackleLineMono"),
                Is.EqualTo(measured.Balance), "Shared inspector must match the authoritative actual mounted reel.");
            view = depot.GetSnapshot(SPlayer, bench);
            Assert.That(view.Inventory.Count(row => row.Item == SEntMan.GetNetEntity(parts[FishingRigSlot.Reel])), Is.EqualTo(1));
            Assert.That(view.Inventory.Select(row => row.Item), Does.Not.Contain(SEntMan.GetNetEntity(replacement)));
            Assert.That(view.ReadyTicket, Is.Zero);
        });
        Target = SEntMan.GetNetEntity(service);
        await Activate(Target);
        Assert.That(IsUiOpen(LatheUiKey.Key));
        await SendBui(LatheUiKey.Key, new LatheQueueRecipeMessage(FineSpin, 1), Target);
        await SendBui(LatheUiKey.Key, new LatheQueueRecipeMessage(FineSpin, 1), Target);
        await RunTicks(360);
        await CloseBui(LatheUiKey.Key, Target);
        await Server.WaitAssertion(() =>
        {
            Assert.That(output.Count, Is.EqualTo(2));
            Assert.That(output.Output, Is.Not.EqualTo(replacement));
            Assert.That(SComp<MetaDataComponent>(output.Output).EntityPrototype?.ID, Is.EqualTo(FineSpin));
            var storage = Server.System<SharedMaterialStorageSystem>();
            Assert.That(storage.GetMaterialAmount(service, "Steel"), Is.Zero);
            Assert.That(storage.GetMaterialAmount(service, "Plastic"), Is.Zero);
        });

        // The paired advance is still the same paid research, not a second technology.
        // Each physical result comes from a distinct powered machine; second queue without stock is denied.
        EntityUid rear = default, strongerLine = default;
        await Server.WaitAssertion(() =>
        {
            var storage = Server.System<SharedMaterialStorageSystem>();
            var depot = Server.System<FishingDepotSystem>();
            Assert.That(depot.TryDeposit(SPlayer, rack, rig), Is.EqualTo(FishingDepotResult.Success));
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
            Assert.That(storage.TryInsertMaterialEntity(SPlayer, SSpawnAtPosition("SheetSteel1", MapData.GridCoords), bench), Is.True);
            Assert.That(storage.TryInsertMaterialEntity(SPlayer, SSpawnAtPosition("SheetPlastic1", MapData.GridCoords), bench), Is.True);
            Assert.That(storage.TryInsertMaterialEntity(SPlayer, SSpawnAtPosition("SheetPlastic1", MapData.GridCoords), service), Is.True);
            Assert.That(storage.GetMaterialAmount(bench, "Steel"), Is.EqualTo(100));
            Assert.That(storage.GetMaterialAmount(bench, "Plastic"), Is.EqualTo(100));
            Assert.That(storage.GetMaterialAmount(service, "Plastic"), Is.EqualTo(100));
        });
        Target = SEntMan.GetNetEntity(bench);
        await Activate(Target);
        Assert.That(IsUiOpen(LatheUiKey.Key));
        await SendBui(LatheUiKey.Key, new LatheQueueRecipeMessage(RearSpin, 1), Target);
        await SendBui(LatheUiKey.Key, new LatheQueueRecipeMessage(RearSpin, 1), Target);
        await RunTicks(360);
        await CloseBui(LatheUiKey.Key, Target);
        await Server.WaitAssertion(() =>
        {
            Assert.That(benchOutput.Count, Is.EqualTo(9));
            rear = benchOutput.Output;
            Assert.That(SComp<MetaDataComponent>(rear).EntityPrototype?.ID, Is.EqualTo(RearSpin));
            Assert.That(produced.Add(rear), Is.True);
            Assert.That(Server.System<SharedMaterialStorageSystem>().GetMaterialAmount(bench, "Steel"), Is.Zero);
            Assert.That(Server.System<SharedMaterialStorageSystem>().GetMaterialAmount(bench, "Plastic"), Is.Zero);
            var tackle = SComp<FishingTackleComponent>(rear);
            Assert.That(tackle.WikiReelModel, Is.EqualTo(FishingWikiReelModel.CallistoXsr1400));
            Assert.That(tackle.Slot, Is.EqualTo(FishingRigSlot.Reel));
            Assert.That(tackle.MinimumBodyGrade, Is.EqualTo(2));
            Assert.That(tackle.Techniques, Is.EquivalentTo(new[] { FishingTechnique.Float }));
            Assert.That(tackle.MountedSprite, Is.EqualTo("_Arcane/Objects/Specific/Fishing/rearspin.rsi"));
            Assert.That(tackle.MountedState, Is.EqualTo("attach_reel_rear_spin"));
            Assert.That(HandSys.TryPickupAnyHand(SPlayer, rear, animate: false), Is.True);
            var depot = Server.System<FishingDepotSystem>();
            Assert.That(depot.TryDeposit(SPlayer, rack, rear), Is.EqualTo(FishingDepotResult.Success));
            StageCollect(depot, FishingRigSlot.Reel, rear);
            var rigs = Server.System<FishingRigSystem>();
            Assert.That(rigs.GetInstalledPart(rig, FishingRigSlot.Reel), Is.EqualTo(rear));
            Assert.That(rigs.GetInstalledPart(rig, FishingRigSlot.Line), Is.EqualTo(parts[FishingRigSlot.Line]));
            Assert.That(rigs.TryCaptureFloatRig(rig, out _), Is.False,
                "A physically fitting 0.12 mm line cannot inherit the new reel's unverified capacity.");
            Assert.That(depot.TryDeposit(SPlayer, rack, rig), Is.EqualTo(FishingDepotResult.Success));
        });
        Target = SEntMan.GetNetEntity(service);
        await Activate(Target);
        Assert.That(IsUiOpen(LatheUiKey.Key));
        await SendBui(LatheUiKey.Key, new LatheQueueRecipeMessage(Mono018, 1), Target);
        await SendBui(LatheUiKey.Key, new LatheQueueRecipeMessage(Mono018, 1), Target);
        await RunTicks(360);
        await CloseBui(LatheUiKey.Key, Target);
        await Server.WaitAssertion(() =>
        {
            Assert.That(output.Count, Is.EqualTo(3));
            strongerLine = output.Output;
            Assert.That(SComp<MetaDataComponent>(strongerLine).EntityPrototype?.ID, Is.EqualTo(Mono018));
            Assert.That(produced.Add(strongerLine), Is.True);
            Assert.That(Server.System<SharedMaterialStorageSystem>().GetMaterialAmount(service, "Plastic"), Is.Zero);
            var tackle = SComp<FishingTackleComponent>(strongerLine);
            Assert.That(tackle.Slot, Is.EqualTo(FishingRigSlot.Line));
            Assert.That(tackle.MinimumBodyGrade, Is.EqualTo(2));
            Assert.That(tackle.Techniques, Is.EquivalentTo(new[] { FishingTechnique.Float }));
            Assert.That(tackle.MountedSprite, Is.EqualTo("_Arcane/Objects/Specific/Fishing/mono018.rsi"));
            Assert.That(tackle.MountedState, Is.EqualTo("attach_line_mono018"));
            Assert.That(HandSys.TryPickupAnyHand(SPlayer, strongerLine, animate: false), Is.True);
            var depot = Server.System<FishingDepotSystem>();
            Assert.That(depot.TryDeposit(SPlayer, rack, strongerLine), Is.EqualTo(FishingDepotResult.Success));
            StageCollect(depot, FishingRigSlot.Line, strongerLine);
            var rigs = Server.System<FishingRigSystem>();
            Assert.That(rigs.TryCaptureFloatRig(rig, out var actual), Is.True);
            Assert.That(actual.Body, Is.EqualTo(parts[FishingRigSlot.Body]));
            Assert.That(actual.Reel, Is.EqualTo(rear));
            Assert.That(actual.Line, Is.EqualTo(strongerLine));
            Assert.That(actual.Terminal, Is.EqualTo(parts[FishingRigSlot.Terminal]));
            Assert.That(actual.Float, Is.EqualTo(priorFloat));
            Assert.That(actual.Balance, Is.EqualTo(FishingGearWikiRatings.Resolve(Recipe, RearSpin, Mono018)));
            Assert.That(actual.Balance.LoadedLineM, Is.EqualTo(75));
            Assert.That(actual.Balance.FailureLimitKgf, Is.EqualTo(1.40));
            Assert.That(actual.Balance.LineOutsideRecommendation, Is.False);
            Assert.That(actual.Balance.RetrieveTilesPerSecond, Is.EqualTo(2.38).Within(1e-8));
            var view = depot.GetSnapshot(SPlayer, bench);
            Assert.That(view.Inventory.Count(row => row.Item == SEntMan.GetNetEntity(replacement)), Is.EqualTo(1));
            Assert.That(view.Inventory.Count(row => row.Item == SEntMan.GetNetEntity(parts[FishingRigSlot.Line])), Is.EqualTo(1));
            Assert.That(view.Inventory.Select(row => row.Item), Does.Not.Contain(SEntMan.GetNetEntity(rear)));
            Assert.That(view.Inventory.Select(row => row.Item), Does.Not.Contain(SEntMan.GetNetEntity(strongerLine)));
            Assert.That(view.ReadyTicket, Is.Zero);
        });

        // The narrow float braid adaptation uses the same actually paid research,
        // real station output and original rig. Missing cloth rejects the native queue.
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
            Assert.That(benchOutput.Count, Is.EqualTo(9));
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
            Assert.That(benchOutput.Count, Is.EqualTo(10));
            var braid = benchOutput.Output;
            Assert.That(SComp<MetaDataComponent>(braid).EntityPrototype?.ID, Is.EqualTo(Braid));
            Assert.That(produced.Add(braid), Is.True);
            var storage = Server.System<SharedMaterialStorageSystem>();
            Assert.That(storage.GetMaterialAmount(bench, "Plastic"), Is.Zero);
            Assert.That(storage.GetMaterialAmount(bench, "Cloth"), Is.Zero);
            var tackle = SComp<FishingTackleComponent>(braid);
            Assert.That(tackle.Techniques, Is.EquivalentTo(new[] { FishingTechnique.Bottom, FishingTechnique.Spin }),
                "No global Float technique grant.");
            Assert.That(HandSys.TryPickupAnyHand(SPlayer, braid, animate: false), Is.True);
            var depot = Server.System<FishingDepotSystem>();
            Assert.That(depot.TryDeposit(SPlayer, rack, braid), Is.EqualTo(FishingDepotResult.Success));
            var rigs = Server.System<FishingRigSystem>();
            var view = depot.GetSnapshot(SPlayer, bench);
            Assert.That(depot.Begin(SPlayer, bench, rig, view.InventoryGeneration), Is.EqualTo(FishingDepotResult.Success));
            view = depot.GetSnapshot(SPlayer, bench);
            var refusedRevision = view.Revision;
            Assert.That(depot.Stage(SPlayer, bench, view.DraftId, view.Revision, FishingRigSlot.Line, braid),
                Is.EqualTo(FishingDepotResult.Incompatible), "XSR has no supported Braid0.12 Float pair.");
            view = depot.GetSnapshot(SPlayer, bench);
            Assert.That(view.Revision, Is.EqualTo(refusedRevision));
            Assert.That(rigs.GetInstalledPart(rig, FishingRigSlot.Reel), Is.EqualTo(rear));
            Assert.That(rigs.GetInstalledPart(rig, FishingRigSlot.Line), Is.EqualTo(strongerLine));
            Assert.That(view.Inventory.Count(row => row.Item == SEntMan.GetNetEntity(braid)), Is.EqualTo(1));
            Assert.That(depot.Stage(SPlayer, bench, view.DraftId, view.Revision, FishingRigSlot.Reel, replacement),
                Is.EqualTo(FishingDepotResult.Success));
            view = depot.GetSnapshot(SPlayer, bench);
            Assert.That(depot.Stage(SPlayer, bench, view.DraftId, view.Revision, FishingRigSlot.Line, braid),
                Is.EqualTo(FishingDepotResult.Success));
            view = depot.GetSnapshot(SPlayer, bench);
            Assert.That(depot.Commit(SPlayer, bench, view.DraftId, view.Revision, requireOwnerReady: true), Is.EqualTo(FishingDepotResult.Success));
            var ticket = depot.GetSnapshot(SPlayer, bench).ReadyTicket;
            Assert.That(ticket, Is.Not.Zero);
            Assert.That(depot.CollectReady(SPlayer, bench, rig, ticket), Is.EqualTo(FishingDepotResult.Success));
            Assert.That(HandSys.IsHolding(SPlayer, rig, out _), Is.True);
            Assert.That(rigs.TryCaptureFloatRig(rig, out var actual), Is.True);
            Assert.That(actual.Body, Is.EqualTo(parts[FishingRigSlot.Body]));
            Assert.That(actual.Reel, Is.EqualTo(replacement));
            Assert.That(actual.Line, Is.EqualTo(braid));
            Assert.That(actual.Terminal, Is.EqualTo(parts[FishingRigSlot.Terminal]));
            Assert.That(actual.Float, Is.EqualTo(priorFloat));
            Assert.That(actual.Balance, Is.EqualTo(FishingGearWikiRatings.Resolve(Recipe, FineSpin, Braid)));
            Assert.That(actual.Balance.LoadedLineM, Is.EqualTo(100));
            Assert.That(actual.Balance.Line.SpoolM, Is.EqualTo(137.16).Within(1e-8));
            Assert.That(actual.Balance.FailureLimitKgf, Is.EqualTo(1.80));
            Assert.That(actual.Balance.LineOutsideRecommendation, Is.False);
            Assert.That(actual.Balance.RetrieveTilesPerSecond, Is.EqualTo(2.04).Within(1e-8));
            view = depot.GetSnapshot(SPlayer, bench);
            Assert.That(view.Inventory.Count(row => row.Item == SEntMan.GetNetEntity(rear)), Is.EqualTo(1));
            Assert.That(view.Inventory.Count(row => row.Item == SEntMan.GetNetEntity(strongerLine)), Is.EqualTo(1));
            Assert.That(view.Inventory.Select(row => row.Item), Does.Not.Contain(SEntMan.GetNetEntity(braid)));
            Assert.That(view.ReadyTicket, Is.Zero);
        });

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
            var onService = serviceRecipes.Any(x => x.Id == Recipe);
            Assert.That(stationRecipes.Any(x => x.Id == Recipe), Is.EqualTo(onService),
                "Both real research clients must honor the same TeleFloat gate.");
            Assert.That(serviceRecipes.Any(x => x.Id == Pencil), Is.EqualTo(onService),
                "Pencil must share the same research, not a second payment.");
            Assert.That(stationRecipes.Any(x => x.Id == Pencil), Is.EqualTo(onService),
                "Pencil must be available at the same linked workbench.");
            Assert.That(serviceRecipes.Any(x => x.Id == FineSpin), Is.EqualTo(onService));
            Assert.That(stationRecipes.Any(x => x.Id == FineSpin), Is.EqualTo(onService));
            foreach (var paired in new[] { RearSpin, Mono018 })
            {
                Assert.That(serviceRecipes.Any(x => x.Id == paired), Is.EqualTo(onService));
                Assert.That(stationRecipes.Any(x => x.Id == paired), Is.EqualTo(onService));
            }
            Assert.That(serviceRecipes.Any(x => x.Id == Braid), Is.False);
            Assert.That(stationRecipes.Any(x => x.Id == Braid), Is.EqualTo(onService),
                "Dedicated workbench braid must honor the same paid advanced research.");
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
