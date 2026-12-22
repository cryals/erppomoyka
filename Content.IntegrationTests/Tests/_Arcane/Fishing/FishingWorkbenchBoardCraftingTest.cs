using Content.Server.Lathe;
using Content.Server.Power.EntitySystems;
using Content.Server.Research.Systems;
using Content.Shared.Construction.Components;
using Content.Shared.Lathe;
using Content.Shared.Materials;
using Content.Shared.Research.Prototypes;
using Content.Shared.Stacks;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._Arcane.Fishing;

public sealed class FishingWorkbenchBoardCraftingTest : GameTest
{
    private const string Board = "ArcaneFishingWorkbenchBoard";

    [Test]
    public async Task StartingServiceResearchEnablesPrintedBoardAndChargesNativeMaterials()
    {
        var map = await Pair.CreateTestMap();
        EntityUid service = default, imprinter = default, researchServer = default, actor = default;
        await Server.WaitAssertion(() =>
        {
            var plating = new Tile(Server.ResolveDependency<ITileDefinitionManager>()["Plating"].TileId);
            var tiles = new List<(Vector2i, Tile)>();
            for (var x = -3; x <= 2; x++)
            for (var y = -2; y <= 2; y++)
                tiles.Add((new Vector2i(x, y), plating));
            Server.System<SharedMapSystem>().SetTiles(map.Grid.Owner, map.Grid.Comp, tiles);

            service = SSpawnAtPosition("ServiceTechFab", map.GridCoords);
            imprinter = SSpawnAtPosition("CircuitImprinter", map.GridCoords.Offset(2 * Vector2.UnitX));
            actor = SSpawnAtPosition("MobHuman", map.GridCoords.Offset(-Vector2.UnitX));
            var power = Server.System<PowerReceiverSystem>();
            power.SetNeedsPower(service, false);
            power.SetNeedsPower(imprinter, false);
        });
        await Pair.RunTicksSync(16);

        await Server.WaitAssertion(() =>
        {
            var lathe = Server.System<LatheSystem>();
            var recipe = Server.ProtoMan.Index<LatheRecipePrototype>(Board);
            Assert.That(lathe.GetAvailableRecipes(service, SComp<LatheComponent>(service)).Contains(Board), Is.False);
            Assert.That(lathe.GetAvailableRecipes(imprinter, SComp<LatheComponent>(imprinter)).Contains(Board), Is.False);
            Assert.That(lathe.GetAvailableRecipes(service, SComp<LatheComponent>(service), getUnavailable: true)
                .Contains(Board), Is.True, "The board should be in this machine's dynamic repertoire, not its free static availability.");
            Assert.That(recipe.Result?.Id, Is.EqualTo(Board));
            Assert.That(recipe.Materials.Count, Is.EqualTo(2));
            Assert.That(recipe.Materials["Steel"], Is.EqualTo(100));
            Assert.That(recipe.Materials["Glass"], Is.EqualTo(500));
            Assert.That(recipe.ApplyMaterialDiscount, Is.False);
            Assert.That(lathe.TryAddToQueue(service, recipe, 1, queuedBy: actor), Is.False);

            // Actual same-grid server and normal native client auto-registration; no AddTechnology shortcut.
            researchServer = SSpawnAtPosition("ResearchAndDevelopmentServer", map.GridCoords.Offset(-2 * Vector2.UnitX));
            Assert.That(SComp<TransformComponent>(researchServer).GridUid, Is.EqualTo(map.Grid.Owner));
            Server.System<PowerReceiverSystem>().SetNeedsPower(researchServer, false);
        });
        await Pair.RunTicksSync(16);

        FishingWorkbenchBoardPrintProbeComponent probe = null!;
        EntityUid steel = default, glass = default;
        await Server.WaitAssertion(() =>
        {
            var research = Server.System<ResearchSystem>();
            var lathe = Server.System<LatheSystem>();
            var storage = Server.System<SharedMaterialStorageSystem>();
            var recipe = Server.ProtoMan.Index<LatheRecipePrototype>(Board);
            Assert.That(research.TryGetClientServer(service, out var linkedService, out _), Is.True);
            Assert.That(research.TryGetClientServer(imprinter, out var linkedImprinter, out _), Is.True);
            Assert.That(linkedService, Is.EqualTo(researchServer));
            Assert.That(linkedImprinter, Is.EqualTo(researchServer));
            Assert.That(lathe.GetAvailableRecipes(service, SComp<LatheComponent>(service)).Contains(Board), Is.True);
            Assert.That(lathe.GetAvailableRecipes(imprinter, SComp<LatheComponent>(imprinter)).Contains(Board), Is.True);

            steel = SSpawnAtPosition("SheetSteel1", map.GridCoords.Offset(-Vector2.UnitX));
            glass = SSpawnAtPosition("SheetGlass1", map.GridCoords.Offset(-Vector2.UnitX));
            Server.System<SharedStackSystem>().SetCount((glass, null), 5);
            Assert.That(storage.TryInsertMaterialEntity(actor, steel, service), Is.True);
            Assert.That(lathe.TryAddToQueue(service, recipe, 1, queuedBy: actor), Is.False, "Steel alone must not produce a board.");
            Assert.That(storage.GetMaterialAmount(service, "Steel"), Is.EqualTo(100));
            Assert.That(storage.TryInsertMaterialEntity(actor, glass, service), Is.True);
            Assert.That(storage.GetMaterialAmount(service, "Glass"), Is.EqualTo(500));

            probe = SEntMan.AddComponent<FishingWorkbenchBoardPrintProbeComponent>(service);
            Assert.That(lathe.TryAddToQueue(service, recipe, 1, queuedBy: actor), Is.True);
            Assert.That(lathe.TryAddToQueue(service, recipe, 1, queuedBy: actor), Is.False, "No second board from the same material.");
            Assert.That(storage.GetMaterialAmount(service, "Steel"), Is.Zero);
            Assert.That(storage.GetMaterialAmount(service, "Glass"), Is.Zero);
            // The native UI queue handler explicitly starts production after queuing.
            Assert.That(lathe.TryStartProducing(service), Is.True,
                "The native service lathe must already be powered and anchored.");
            Assert.That(SComp<LatheComponent>(service).CurrentRecipe?.Id, Is.EqualTo(Board));
        });

        var printed = false;
        for (var i = 0; i < 40 && !printed; i++)
        {
            await Pair.RunTicksSync(16);
            await Server.WaitAssertion(() => printed = probe.Count > 0);
        }

        await Server.WaitAssertion(() =>
        {
            Assert.That(probe.Count, Is.EqualTo(1));
            Assert.That(SEntMan.Deleted(steel), Is.True);
            Assert.That(SEntMan.Deleted(glass), Is.True);
            var produced = probe.Output;
            Assert.That(SComp<MetaDataComponent>(produced).EntityPrototype?.ID, Is.EqualTo(Board));
            var board = SComp<MachineBoardComponent>(produced);
            Assert.That(board.Prototype.Id, Is.EqualTo("ArcaneFishingWorkbench"));
            Assert.That(board.PartRequirements.Count, Is.EqualTo(2));
            Assert.That(board.PartRequirements["Servo"], Is.EqualTo(1));
            Assert.That(board.PartRequirements["MatterBin"], Is.EqualTo(1));
        });
    }
}

[RegisterComponent]
public sealed partial class FishingWorkbenchBoardPrintProbeComponent : Component
{
    public int Count;
    public EntityUid Output;
}

public sealed partial class FishingWorkbenchBoardPrintProbeSystem : EntitySystem
{
    public override void Initialize()
    {
        SubscribeLocalEvent<FishingWorkbenchBoardPrintProbeComponent, LatheItemProducedEvent>(OnProduced);
    }

    private static void OnProduced(Entity<FishingWorkbenchBoardPrintProbeComponent> probe, ref LatheItemProducedEvent args)
    {
        probe.Comp.Count++;
        probe.Comp.Output = args.Result;
    }
}
