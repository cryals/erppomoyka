using Content.Arcane.Server.Fishing;
using Content.Arcane.Shared.Fishing;
using Content.Server.Lathe;
using Content.Server.Power.EntitySystems;
using Content.Server.Research.Systems;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Lathe;
using Content.Shared.Materials;
using Content.Shared.Research.Prototypes;
using Content.Shared.Stacks;
using Robust.Shared.Containers;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._Arcane.Fishing;

public sealed class FishingStarterTackleCraftingTest : GameTest
{
    private const string Chassis = "ArcaneFishingRig";
    private const string Body = "ArcaneFishingBodyWood";
    private const string Reel = "ArcaneFishingTackleReelOpenSpin";
    private const string Line = "ArcaneFishingTackleLineMono";
    private const string Hook = "ArcaneFishingTackleHookBarbed";
    private const string Pear = "ArcaneFishingTackleFloatPear";
    private const string Legacy = "FishingRod";

    [Test]
    public async Task StartingServiceResearchPrintsEmptyChassisWoodBodyAndPearFloat()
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
            var available = lathe.GetAvailableRecipes(service, SComp<LatheComponent>(service));
            var catalog = lathe.GetAvailableRecipes(service, SComp<LatheComponent>(service), getUnavailable: true);
            foreach (var id in new[] { Chassis, Body, Reel, Line, Hook, Pear })
            {
                Assert.That(available.Contains(id), Is.False, id);
                Assert.That(catalog.Contains(id), Is.True, id);
            }

            researchServer = SSpawnAtPosition("ResearchAndDevelopmentServer", map.GridCoords.Offset(-2 * Vector2.UnitX));
            Assert.That(SComp<TransformComponent>(researchServer).GridUid, Is.EqualTo(map.Grid.Owner));
            Server.System<PowerReceiverSystem>().SetNeedsPower(researchServer, false);
        });
        await Pair.RunTicksSync(16);

        FishingWorkbenchBoardPrintProbeComponent probe = null!;
        EntityUid steel = default, plastic = default, wood = default, floatPlastic = default;
        await Server.WaitAssertion(() =>
        {
            var research = Server.System<ResearchSystem>();
            var lathe = Server.System<LatheSystem>();
            var storage = Server.System<SharedMaterialStorageSystem>();
            var stacks = Server.System<SharedStackSystem>();
            var available = lathe.GetAvailableRecipes(service, SComp<LatheComponent>(service));
            var wrongLathe = lathe.GetAvailableRecipes(imprinter, SComp<LatheComponent>(imprinter));
            Assert.That(research.TryGetClientServer(service, out var linked, out _), Is.True);
            Assert.That(linked, Is.EqualTo(researchServer));
            Assert.That(research.TryGetClientServer(imprinter, out var linkedImprinter, out _), Is.True);
            Assert.That(linkedImprinter, Is.EqualTo(researchServer));
            Assert.That(available.Contains(Legacy), Is.True);
            Assert.That(available.Contains("ArcaneFishingBodyFloatTele"), Is.False);
            Assert.That(available.Contains("ArcaneFishingTackleReelLowCast"), Is.False);

            CheckRecipe(Chassis, new[] { ("Steel", 100), ("Plastic", 100) }, 4);
            CheckRecipe(Body, new[] { ("Wood", 200), ("Steel", 100) }, 4);
            CheckRecipe(Reel, new[] { ("Steel", 100), ("Plastic", 100) }, 4);
            CheckRecipe(Line, new[] { ("Plastic", 100) }, 2);
            CheckRecipe(Hook, new[] { ("Steel", 100) }, 2);
            CheckRecipe(Pear, new[] { ("Plastic", 100) }, 2);

            steel = SSpawnAtPosition("SheetSteel1", map.GridCoords.Offset(-Vector2.UnitX));
            plastic = SSpawnAtPosition("SheetPlastic1", map.GridCoords.Offset(-Vector2.UnitX));
            wood = SSpawnAtPosition("MaterialWoodPlank1", map.GridCoords.Offset(-Vector2.UnitX));
            stacks.SetCount((steel, null), 2);
            stacks.SetCount((wood, null), 2);
            Assert.That(storage.TryInsertMaterialEntity(actor, steel, service), Is.True);
            Assert.That(storage.TryInsertMaterialEntity(actor, plastic, service), Is.True);

            var bodyRecipe = Server.ProtoMan.Index<LatheRecipePrototype>(Body);
            var chassisRecipe = Server.ProtoMan.Index<LatheRecipePrototype>(Chassis);
            Assert.That(lathe.TryAddToQueue(service, bodyRecipe, 1, queuedBy: actor), Is.False, "No wood yet.");
            probe = SEntMan.AddComponent<FishingWorkbenchBoardPrintProbeComponent>(service);
            Assert.That(lathe.TryAddToQueue(service, chassisRecipe, 1, queuedBy: actor), Is.True);
            Assert.That(storage.GetMaterialAmount(service, "Steel"), Is.EqualTo(100));
            Assert.That(storage.GetMaterialAmount(service, "Plastic"), Is.Zero);
            Assert.That(lathe.TryAddToQueue(service, chassisRecipe, 1, queuedBy: actor), Is.False);
            Assert.That(lathe.TryStartProducing(service), Is.True);

            void CheckRecipe(string id, (string Material, int Amount)[] materials, int seconds)
            {
                Assert.That(available.Contains(id), Is.True, id);
                Assert.That(wrongLathe.Contains(id), Is.False, id);
                var recipe = Server.ProtoMan.Index<LatheRecipePrototype>(id);
                Assert.That(recipe.Result?.Id, Is.EqualTo(id));
                Assert.That(recipe.ApplyMaterialDiscount, Is.False);
                Assert.That(recipe.CompleteTime.TotalSeconds, Is.EqualTo(seconds));
                Assert.That(recipe.Materials.Count, Is.EqualTo(materials.Length));
                foreach (var (material, amount) in materials)
                    Assert.That(recipe.Materials[material], Is.EqualTo(amount), id);
            }
        });

        await WaitForPrint(1);
        EntityUid chassis = default;
        await Server.WaitAssertion(() =>
        {
            chassis = probe.Output;
            Assert.That(SComp<MetaDataComponent>(chassis).EntityPrototype?.ID, Is.EqualTo(Chassis));
            Assert.That(SEntMan.Deleted(steel), Is.True);
            Assert.That(SEntMan.Deleted(plastic), Is.True);

            var containers = Server.System<SharedContainerSystem>();
            var rigs = Server.System<FishingRigSystem>();
            foreach (var id in new[] { "fishing-body", "fishing-reel", "fishing-line", "fishing-terminal", "fishing-float", "fishing-accessory" })
            {
                Assert.That(containers.TryGetContainer(chassis, id, out var slot), Is.True, id);
                Assert.That(slot, Is.TypeOf<ContainerSlot>(), id);
                Assert.That(slot!.ContainedEntities, Is.Empty, id);
            }
            foreach (var slot in Enum.GetValues<FishingRigSlot>())
                Assert.That(rigs.GetInstalledPart(chassis, slot), Is.Null, slot.ToString());

            var storage = Server.System<SharedMaterialStorageSystem>();
            var lathe = Server.System<LatheSystem>();
            var recipe = Server.ProtoMan.Index<LatheRecipePrototype>(Body);
            Assert.That(storage.TryInsertMaterialEntity(actor, wood, service), Is.True);
            Assert.That(storage.GetMaterialAmount(service, "Wood"), Is.EqualTo(200));
            Assert.That(lathe.TryAddToQueue(service, recipe, 1, queuedBy: actor), Is.True);
            Assert.That(storage.GetMaterialAmount(service, "Wood"), Is.Zero);
            Assert.That(storage.GetMaterialAmount(service, "Steel"), Is.Zero);
            Assert.That(lathe.TryAddToQueue(service, recipe, 1, queuedBy: actor), Is.False);
            Assert.That(lathe.TryStartProducing(service), Is.True);
        });

        await WaitForPrint(2);
        await Server.WaitAssertion(() =>
        {
            var body = probe.Output;
            Assert.That(SComp<MetaDataComponent>(body).EntityPrototype?.ID, Is.EqualTo(Body));
            Assert.That(SEntMan.Deleted(wood), Is.True);
            var rigs = Server.System<FishingRigSystem>();
            var hands = Server.System<SharedHandsSystem>();
            var reel = SSpawnAtPosition(Reel, map.GridCoords.Offset(-Vector2.UnitX));
            var line = SSpawnAtPosition(Line, map.GridCoords.Offset(-Vector2.UnitX));
            var hook = SSpawnAtPosition(Hook, map.GridCoords.Offset(-Vector2.UnitX));

            Assert.That(rigs.CanFit(chassis, FishingRigSlot.Reel, reel), Is.False, "Body must be installed first.");
            Assert.That(hands.TryPickupAnyHand(actor, chassis, animate: false), Is.True);
            Install(FishingRigSlot.Body, body);
            Install(FishingRigSlot.Reel, reel);
            Install(FishingRigSlot.Line, line);
            Install(FishingRigSlot.Terminal, hook);
            Assert.That(rigs.GetInstalledPart(chassis, FishingRigSlot.Float), Is.Null);
            Assert.That(rigs.GetInstalledPart(chassis, FishingRigSlot.Accessory), Is.Null);

            var storage = Server.System<SharedMaterialStorageSystem>();
            var lathe = Server.System<LatheSystem>();
            var recipe = Server.ProtoMan.Index<LatheRecipePrototype>(Pear);
            Assert.That(lathe.TryAddToQueue(service, recipe, 1, queuedBy: actor), Is.False);
            floatPlastic = SSpawnAtPosition("SheetPlastic1", map.GridCoords.Offset(-Vector2.UnitX));
            Assert.That(storage.TryInsertMaterialEntity(actor, floatPlastic, service), Is.True);
            Assert.That(storage.GetMaterialAmount(service, "Plastic"), Is.EqualTo(100));
            Assert.That(lathe.TryAddToQueue(service, recipe, 1, queuedBy: actor), Is.True);
            Assert.That(storage.GetMaterialAmount(service, "Plastic"), Is.Zero);
            Assert.That(lathe.TryAddToQueue(service, recipe, 1, queuedBy: actor), Is.False);
            Assert.That(lathe.TryStartProducing(service), Is.True);

            void Install(FishingRigSlot slot, EntityUid item)
            {
                Assert.That(rigs.CanFit(chassis, slot, item), Is.True, slot.ToString());
                Assert.That(hands.TryPickupAnyHand(actor, item, animate: false), Is.True, slot.ToString());
                Assert.That(rigs.TryInstall(actor, chassis, slot, item, null), Is.True, slot.ToString());
                Assert.That(rigs.GetInstalledPart(chassis, slot), Is.EqualTo(item), slot.ToString());
            }
        });

        await WaitForPrint(3);
        await Server.WaitAssertion(() =>
        {
            var pear = probe.Output;
            Assert.That(SComp<MetaDataComponent>(pear).EntityPrototype?.ID, Is.EqualTo(Pear));
            Assert.That(SEntMan.Deleted(floatPlastic), Is.True);
            var rigs = Server.System<FishingRigSystem>();
            var hands = Server.System<SharedHandsSystem>();
            Assert.That(rigs.GetInstalledPart(chassis, FishingRigSlot.Float), Is.Null);
            Assert.That(hands.TryPickupAnyHand(actor, pear, animate: false), Is.True);
            Assert.That(rigs.TryInstall(actor, chassis, FishingRigSlot.Float, pear, null), Is.True);
            Assert.That(rigs.GetInstalledPart(chassis, FishingRigSlot.Float), Is.EqualTo(pear));
        });

        async Task WaitForPrint(int expected)
        {
            var complete = false;
            for (var i = 0; i < 40 && !complete; i++)
            {
                await Pair.RunTicksSync(16);
                await Server.WaitAssertion(() => complete = probe.Count >= expected);
            }
            await Server.WaitAssertion(() => Assert.That(probe.Count, Is.EqualTo(expected)));
        }
    }
}
