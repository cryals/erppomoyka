using System.Linq;
using Content.Arcane.Server.Fishing.Workbench;
using Content.Goobstation.Common.Lathe;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Lathe;
using Content.Server.Power.Components;
using Content.Server.Power.EntitySystems;
using Content.Server.Research.Systems;
using Content.Shared.Atmos;
using Content.Shared.Lathe;
using Content.Shared.Materials;
using Content.Shared.Materials.OreSilo;
using Content.Shared.Research.Prototypes;
using Content.Shared.Stacks;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Arcane.Fishing;

/// <summary>
/// Exercises the real powered fishing workbench and native silo/research path. The probe observes
/// actual lathe outputs; it does not award or create any fishing items.
/// </summary>
[TestOf(typeof(FishingWorkbenchSystem))]
public sealed class FishingWorkbenchStationProgressionTest : GameTest
{
    private static readonly string[] Starter =
    [
        "ArcaneFishingRig",
        "ArcaneFishingBodyWood",
        "ArcaneFishingTackleReelOpenSpin",
        "ArcaneFishingTackleLineMono",
        "ArcaneFishingTackleHookBarbed",
        "ArcaneFishingTackleFloatPear",
    ];

    [Test]
    public async Task RealPoweredWorkbenchChecksResearchAndPaysSplitStocksExactlyOnce()
    {
        var map = await Pair.CreateTestMap();
        EntityUid bench = default, silo = default, service = default, server = default, actor = default;
        EntityUid? previous = null;
        FishingWorkbenchBoardPrintProbeComponent probe = null!;
        try
        {
            await Server.WaitAssertion(() =>
            {
                var gas = new float[Atmospherics.AdjustedNumberOfGases];
                gas[(int) Gas.Oxygen] = 21.824779f;
                gas[(int) Gas.Nitrogen] = 82.10312f;
                Server.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false,
                    new GasMixture(gas, Atmospherics.T20C));

                var floor = new Tile(Server.ResolveDependency<ITileDefinitionManager>()["Plating"].TileId);
                var tiles = new List<(Vector2i, Tile)>();
                for (var x = -4; x <= 4; x++)
                for (var y = -3; y <= 3; y++)
                    tiles.Add((new Vector2i(x, y), floor));
                Server.System<SharedMapSystem>().SetTiles(map.Grid.Owner, map.Grid.Comp, tiles);

                // Actual charged APC and LV providers. Do not waive NeedsPower or set Powered.
                for (var x = -3; x <= 3; x++)
                    SSpawnAtPosition("CableApcExtension", At(x, 0));
                SSpawnAtPosition("APCHyperCapacity", At(0, 0));
                bench = SSpawnAtPosition("ArcaneFishingWorkbench", At(1, 0));
                silo = SSpawnAtPosition("MachineMaterialSilo", At(-1, 0));
                service = SSpawnAtPosition("ServiceTechFab", At(2, 0));
                actor = SSpawnAtPosition("MobHuman", At(-1, 1));
                previous = ServerSession!.AttachedEntity;
                Server.PlayerMan.SetAttachedEntity(ServerSession, actor);
            });

            await WaitForPower(bench, true);
            await WaitForPower(silo, true);
            await WaitForPower(service, true);
            await Server.WaitAssertion(() =>
            {
                var lathe = Server.System<LatheSystem>();
                Assert.That(lathe.GetAvailableRecipes(bench, SComp<LatheComponent>(bench)), Is.Empty);
                string[] ordinary = ["ArcaneFishingTackleReelFineSpin", "ArcaneFishingTackleLineBraid",
                    "ArcaneFishingBodyFeeder", "ArcaneFishingBodyUltralight", "ArcaneFishingTackleCastingSpoonSilver7g",
                    "ArcaneFishingBodyReinforced", "ArcaneFishingTackleReelLowCast", "ArcaneFishingTackleLineFluorocarbon"];
                string[] managed = ["ArcaneFishingBodyFloatTele", "ArcaneFishingTackleReelRearSpin",
                    "ArcaneFishingTackleLineMono018", "ArcaneFishingTackleFloatPencil"];
                var visible = lathe.GetAvailableRecipes(bench, SComp<LatheComponent>(bench), getUnavailable: true).Select(x => x.Id).ToArray();
                Assert.That(visible, Has.Length.EqualTo(14));
                Assert.That(visible, Is.EquivalentTo(Starter.Concat(ordinary)));
                var capability = lathe.GetAllPossibleRecipes(SComp<LatheComponent>(bench)).Select(x => x.Id).ToArray();
                Assert.That(capability, Has.Length.EqualTo(18));
                Assert.That(capability, Is.EquivalentTo(Starter.Concat(ordinary).Concat(managed)));
                var family = Server.System<FishingResearchLifecycleSystem>();
                Assert.That(family.TryGetConfiguredFirstFamily(out var configured), Is.True);
                Assert.That(configured.RequiredDistinctReceipts, Is.EqualTo(10));
                foreach (var id in managed)
                foreach (var machine in new[] { bench, service })
                {
                    Assert.That(lathe.GetAvailableRecipes(machine, SComp<LatheComponent>(machine)).Select(x => x.Id), Does.Not.Contain(id));
                    Assert.That(lathe.GetAvailableRecipes(machine, SComp<LatheComponent>(machine), getUnavailable: true).Select(x => x.Id), Does.Not.Contain(id));
                    Assert.That(family.FirstFamilyAllowsRecipe(machine, Recipe(id)), Is.False);
                }
                Assert.That(ManagedInServiceCapability(), Is.False);
                bool ManagedInServiceCapability() => lathe.GetAllPossibleRecipes(SComp<LatheComponent>(service)).Any(recipe => managed.Contains(recipe.Id));
                Assert.That(Server.System<ResearchSystem>().TryGetClientServer(bench, out _, out _), Is.False);
                Assert.That(Server.System<FishingWorkbenchSystem>().GetInstalledTier(bench), Is.GreaterThanOrEqualTo(1));
                server = SSpawnAtPosition("ResearchAndDevelopmentServer", At(3, 0));
            });

            await WaitForPower(server, true);
            await Pair.RunTicksSync(16);
            await Server.WaitAssertion(() =>
            {
                var research = Server.System<ResearchSystem>();
                var lathe = Server.System<LatheSystem>();
                Assert.That(research.TryGetClientServer(bench, out var linked, out _), Is.True);
                Assert.That(linked, Is.EqualTo(server));
                Assert.That(research.TryGetClientServer(service, out var serviceServer, out _), Is.True);
                Assert.That(serviceServer, Is.EqualTo(server));

                var available = lathe.GetAvailableRecipes(bench, SComp<LatheComponent>(bench));
                Assert.That(available.Select(x => x.Id), Is.EquivalentTo(Starter));
                var techFab = lathe.GetAvailableRecipes(service, SComp<LatheComponent>(service));
                Assert.That(techFab.Select(x => x.Id), Does.Contain("FishingRod"));
                foreach (var id in Starter)
                {
                    Assert.That(techFab.Select(x => x.Id), Does.Contain(id));
                    var recipe = Server.ProtoMan.Index<LatheRecipePrototype>(id);
                    Assert.That(recipe.Result?.Id, Is.EqualTo(id));
                    Assert.That(recipe.ApplyMaterialDiscount, Is.False);
                }

                Assert.That(available.Select(x => x.Id), Does.Not.Contain("ArcaneFishingBodyFloatTele"));
                Assert.That(available.Select(x => x.Id), Does.Not.Contain("ArcaneFishingTackleFloatPencil"));
                Assert.That(techFab.Select(x => x.Id), Does.Not.Contain("ArcaneFishingTackleFloatPencil"));
                Assert.That(available.Select(x => x.Id), Does.Not.Contain("ArcaneFishingTackleReelFineSpin"));
                Assert.That(techFab.Select(x => x.Id), Does.Not.Contain("ArcaneFishingTackleReelFineSpin"));
                foreach (var advanced in new[] { "ArcaneFishingTackleReelRearSpin", "ArcaneFishingTackleLineMono018", "ArcaneFishingTackleLineBraid", "ArcaneFishingBodyFeeder", "ArcaneFishingBodyUltralight", "ArcaneFishingTackleCastingSpoonSilver7g", "ArcaneFishingBodyReinforced", "ArcaneFishingTackleReelLowCast", "ArcaneFishingTackleLineFluorocarbon" })
                {
                    Assert.That(available.Select(x => x.Id), Does.Not.Contain(advanced));
                    Assert.That(techFab.Select(x => x.Id), Does.Not.Contain(advanced));
                }
                Assert.That(available.Select(x => x.Id), Does.Not.Contain("ArcaneFishingTackleReelLowCast"));

                Insert(silo, "SheetSteel1", 2);
                Insert(silo, "SheetPlastic1", 1);
                Insert(silo, "MaterialWoodPlank1", 1);
                AssertStocks(0, 0, 0, 200, 100, 100);

                ToggleSilo();
                var storage = Server.System<SharedMaterialStorageSystem>();
                Assert.That(storage.GetMaterialAmount(bench, "Wood"), Is.EqualTo(100));
                ToggleSilo();
                Assert.That(storage.GetMaterialAmount(bench, "Wood"), Is.Zero, "A removed physical link contributes nothing.");
                Assert.That(lathe.TryAddToQueue(bench, Recipe(Starter[1]), 1, queuedBy: actor), Is.False);
                AssertStocks(0, 0, 0, 200, 100, 100);
                ToggleSilo();

                Server.System<PowerReceiverSystem>().SetPowerDisabled(silo, true);
            });

            // Physical local input while the real linked silo is offline creates a genuine split.
            await WaitForPower(silo, false);
            await Server.WaitAssertion(() =>
            {
                Insert(bench, "MaterialWoodPlank1", 1);
                Insert(bench, "SheetSteel1", 1);
                AssertStocks(100, 0, 100, 200, 100, 100);
                var lathe = Server.System<LatheSystem>();
                Assert.That(lathe.TryAddToQueue(bench, Recipe(Starter[1]), 1, queuedBy: actor), Is.False);
                AssertStocks(100, 0, 100, 200, 100, 100);
                Server.System<PowerReceiverSystem>().SetPowerDisabled(silo, false);
            });

            await WaitForPower(silo, true);
            await Server.WaitAssertion(() =>
            {
                Assert.That(Server.System<SharedMaterialStorageSystem>().GetMaterialAmount(bench, "Wood"), Is.EqualTo(200));
                Server.System<PowerReceiverSystem>().SetPowerDisabled(bench, true);
            });

            await WaitForPower(bench, false);
            await Server.WaitAssertion(() =>
            {
                Assert.That(Server.System<LatheSystem>().TryAddToQueue(bench, Recipe(Starter[1]), 1, queuedBy: actor), Is.False);
                AssertStocks(100, 0, 100, 200, 100, 100);
                Server.System<PowerReceiverSystem>().SetPowerDisabled(bench, false);
            });

            await WaitForPower(bench, true);
            await Server.WaitAssertion(() =>
            {
                var lathe = Server.System<LatheSystem>();
                var body = Recipe(Starter[1]);
                Assert.That(body.Materials["Wood"], Is.EqualTo(200));
                Assert.That(body.Materials["Steel"], Is.EqualTo(100));
                var transaction = Server.System<SharedOreSiloSystem>();

                var admitted = false;
                Assert.That(transaction.TryDebitClientMaterialsAtomically(bench, new Dictionary<ProtoId<MaterialPrototype>, int>()
                {
                    ["Wood"] = 200,
                    ["Steel"] = 10000,
                }, () => admitted = true), Is.False);
                Assert.That(admitted, Is.False, "An insufficient second material must not commit any debit.");
                AssertStocks(100, 0, 100, 200, 100, 100);

                Assert.Throws<InvalidOperationException>(() => transaction.TryDebitClientMaterialsAtomically(bench,
                    body.Materials, () => throw new InvalidOperationException("fixture refuses admission")));
                AssertStocks(100, 0, 100, 200, 100, 100);

                Assert.That(lathe.TryAddToQueue(bench, body, 2, queuedBy: actor), Is.False);
                AssertStocks(100, 0, 100, 200, 100, 100);
                probe = SEntMan.AddComponent<FishingWorkbenchBoardPrintProbeComponent>(bench);

                Assert.That(lathe.TryAddToQueue(bench, body, 1, queuedBy: actor), Is.True);
                // Two physical wood banks, and steel taken from the silo first.
                AssertStocks(100, 0, 0, 100, 100, 0);
                Assert.That(lathe.TryAddToQueue(bench, body, 1, queuedBy: actor), Is.False);
                AssertStocks(100, 0, 0, 100, 100, 0);
                Assert.That(lathe.TryStartProducing(bench), Is.True);
            });
            await Printed(1, Starter[1]);

            await Server.WaitAssertion(() =>
            {
                var lathe = Server.System<LatheSystem>();
                Assert.That(lathe.TryAddToQueue(bench, Recipe(Starter[0]), 1, queuedBy: actor), Is.True);
                // Both materials can be covered in full by the silo; the bench steel is untouched.
                AssertStocks(100, 0, 0, 0, 0, 0);
                Assert.That(lathe.TryAddToQueue(bench, Recipe(Starter[0]), 1, queuedBy: actor), Is.False);
                Assert.That(lathe.TryStartProducing(bench), Is.True);
                Server.System<PowerReceiverSystem>().SetPowerDisabled(silo, true);
            });
            await Printed(2, Starter[0]);
            await WaitForPower(silo, false);

            await Server.WaitAssertion(() =>
            {
                var lathe = Server.System<LatheSystem>();
                Assert.That(lathe.TryAddToQueue(bench, Recipe(Starter[4]), 1, queuedBy: actor), Is.True);
                // With no remote contribution, a complete local payment remains legitimate.
                AssertStocks(0, 0, 0, 0, 0, 0);
                Assert.That(lathe.TryStartProducing(bench), Is.True);
                Server.System<PowerReceiverSystem>().SetPowerDisabled(silo, false);
            });
            await Printed(3, Starter[4]);
            await WaitForPower(silo, true);
            await Server.WaitAssertion(() =>
            {
                Insert(silo, "SheetSteel1", 11);
                AssertStocks(0, 0, 0, 1100, 0, 0);
                // The native cap is not the workbench's ten-unit limit. This has enough
                // material for all eleven, so the specific machine guard must reject it.
                var lathe = Server.System<LatheSystem>();
                Assert.That(lathe.TryAddToQueue(bench, Recipe(Starter[4]), 11, queuedBy: actor), Is.False);
                AssertStocks(0, 0, 0, 1100, 0, 0);
                Assert.That(probe.Count, Is.EqualTo(3));
                Assert.That(lathe.TryStartProducing(bench), Is.False, "Refused requests do not create a ghost queue.");
            });

            // Paid two-unit batch, real silo then becomes unavailable. Fill the actual
            // local storage by native insertion, not by modifying a capacity field.
            await Server.WaitAssertion(() =>
            {
                var lathe = Server.System<LatheSystem>();
                Assert.That(lathe.TryAddToQueue(bench, Recipe(Starter[4]), 2, queuedBy: actor), Is.True);
                AssertStocks(0, 0, 0, 900, 0, 0);
                Server.System<PowerReceiverSystem>().SetPowerDisabled(silo, true);
            });
            await WaitForPower(silo, false);
            var filledSteel = 0;
            await Server.WaitAssertion(() =>
            {
                var storage = Server.System<SharedMaterialStorageSystem>();
                for (var i = 0; i < 30 && storage.CanTakeVolume(bench, 1000, localOnly: true); i++)
                    Insert(bench, "SheetSteel1", 10);
                for (var i = 0; i < 30 && storage.CanTakeVolume(bench, 100, localOnly: true); i++)
                    Insert(bench, "SheetSteel1", 1);

                Assert.That(storage.CanTakeVolume(bench, 100, localOnly: true), Is.False,
                    "Actual local bank must not fit even one refunded hook's steel.");
                filledSteel = storage.GetMaterialAmount(bench, "Steel", localOnly: true);
                Assert.That(filledSteel, Is.GreaterThanOrEqualTo(10000));
                AssertStocks(filledSteel, 0, 0, 900, 0, 0);

                // Current item and pending item are distinct even though their recipe matches.
                Server.System<SharedTransformSystem>().SetCoordinates(actor, At(1, 1));
                var lathe = Server.System<LatheSystem>();
                Assert.That(lathe.TryStartProducing(bench), Is.True);
                var comp = SComp<LatheComponent>(bench);
                Assert.That(comp.CurrentRecipe?.Id, Is.EqualTo(Starter[4]));
                Assert.That(comp.Queue.Sum(batch => batch.ItemsRequested - batch.ItemsPrinted), Is.EqualTo(1));

                BenchMessage(new LatheDeleteRequestMessage(0));
                BenchMessage(new LatheQueueResetMessage());
                BenchMessage(new LatheAbortFabricationMessage());
                Assert.That(comp.CurrentRecipe?.Id, Is.EqualTo(Starter[4]));
                Assert.That(comp.Queue.Sum(batch => batch.ItemsRequested - batch.ItemsPrinted), Is.EqualTo(1));
                AssertStocks(filledSteel, 0, 0, 900, 0, 0);
                Assert.That(probe.Count, Is.EqualTo(3));

                // Real loss of power while a paid current item and queued item exist must
                // preserve both, rather than spawn or refund anything twice.
                Server.System<PowerReceiverSystem>().SetPowerDisabled(bench, true);
            });
            await WaitForPower(bench, false);
            await Server.WaitAssertion(() =>
            {
                var comp = SComp<LatheComponent>(bench);
                Assert.That(comp.CurrentRecipe, Is.Null);
                Assert.That(comp.Queue.Sum(batch => batch.ItemsRequested - batch.ItemsPrinted), Is.EqualTo(2));
                AssertStocks(filledSteel, 0, 0, 900, 0, 0);
                Server.System<PowerReceiverSystem>().SetPowerDisabled(silo, false);
            });
            await WaitForPower(silo, true);
            await Server.WaitAssertion(() =>
                Server.System<PowerReceiverSystem>().SetPowerDisabled(bench, false));
            await WaitForPower(bench, true);
            await Server.WaitAssertion(() =>
            {
                var comp = SComp<LatheComponent>(bench);
                Assert.That(comp.CurrentRecipe?.Id, Is.EqualTo(Starter[4]));
                Assert.That(comp.Queue.Sum(batch => batch.ItemsRequested - batch.ItemsPrinted), Is.EqualTo(1));
                BenchMessage(new LatheDeleteRequestMessage(0));
                Assert.That(comp.Queue, Is.Empty);
                AssertStocks(filledSteel, 0, 0, 1000, 0, 0);
                BenchMessage(new LatheDeleteRequestMessage(0));
                AssertStocks(filledSteel, 0, 0, 1000, 0, 0);

                // Directly refuse the refund's pure commit callback: exactly the same two
                // physical balances survive and the live queue is not involved.
                var refund = Server.System<SharedOreSiloSystem>();
                Assert.Throws<InvalidOperationException>(() => refund.TryCreditClientMaterialsAtomically(bench,
                    new Dictionary<ProtoId<MaterialPrototype>, int> { ["Steel"] = 100, ["Plastic"] = 100 },
                    () => throw new InvalidOperationException("fixture refuses refund commit")));
                AssertStocks(filledSteel, 0, 0, 1000, 0, 0);

                var latheForReset = Server.System<LatheSystem>();
                Assert.That(latheForReset.TryAddToQueue(bench, Recipe(Starter[4]), 2, queuedBy: actor), Is.True);
                AssertStocks(filledSteel, 0, 0, 800, 0, 0);
                BenchMessage(new LatheQueueResetMessage());
                Assert.That(comp.Queue, Is.Empty);
                AssertStocks(filledSteel, 0, 0, 1000, 0, 0);
                BenchMessage(new LatheQueueResetMessage());
                AssertStocks(filledSteel, 0, 0, 1000, 0, 0);
                BenchMessage(new LatheAbortFabricationMessage());
                Assert.That(comp.CurrentRecipe, Is.Null);
                AssertStocks(filledSteel, 0, 0, 1100, 0, 0);
                BenchMessage(new LatheAbortFabricationMessage());
                AssertStocks(filledSteel, 0, 0, 1100, 0, 0);
                Assert.That(probe.Count, Is.EqualTo(3), "Two paid jobs were refunded once, not printed.");

                // Last/current-only item differs from the case above: loss of power with
                // no pending batch and full local storage must requeue that exact paid job.
                var lathe = Server.System<LatheSystem>();
                Assert.That(lathe.TryAddToQueue(bench, Recipe(Starter[4]), 1, queuedBy: actor), Is.True);
                AssertStocks(filledSteel, 0, 0, 1000, 0, 0);
                Server.System<PowerReceiverSystem>().SetPowerDisabled(silo, true);
            });
            await WaitForPower(silo, false);
            await Server.WaitAssertion(() =>
            {
                Assert.That(Server.System<LatheSystem>().TryStartProducing(bench), Is.True);
                Assert.That(SComp<LatheComponent>(bench).Queue, Is.Empty);
                Server.System<PowerReceiverSystem>().SetPowerDisabled(bench, true);
            });
            await WaitForPower(bench, false);
            await Server.WaitAssertion(() =>
            {
                var comp = SComp<LatheComponent>(bench);
                Assert.That(comp.CurrentRecipe, Is.Null);
                Assert.That(comp.Queue.Sum(batch => batch.ItemsRequested - batch.ItemsPrinted), Is.EqualTo(1));
                AssertStocks(filledSteel, 0, 0, 1000, 0, 0);
                Server.System<PowerReceiverSystem>().SetPowerDisabled(bench, false);
            });
            await WaitForPower(bench, true);
            await Printed(4, Starter[4]);
            await Server.WaitAssertion(() =>
            {
                AssertStocks(filledSteel, 0, 0, 1000, 0, 0);
                Assert.That(SComp<LatheComponent>(bench).Queue, Is.Empty);
                Assert.That(Server.System<LatheSystem>().TryStartProducing(bench), Is.False);
                Assert.That(probe.Count, Is.EqualTo(4), "Power resume prints exactly one already-paid item.");
                Server.System<PowerReceiverSystem>().SetPowerDisabled(silo, false);
            });

            // A refundable last/current-only job is still a paid job, not a cancellation.
            // The previous no-room case cannot prove this branch.
            await WaitForPower(silo, true);
            await Server.WaitAssertion(() =>
            {
                var storage = Server.System<SharedMaterialStorageSystem>();
                Assert.That(storage.CanTakeVolume(silo, 100, localOnly: true), Is.True);
                var lathe = Server.System<LatheSystem>();
                Assert.That(lathe.TryAddToQueue(bench, Recipe(Starter[4]), 1, queuedBy: actor), Is.True);
                AssertStocks(filledSteel, 0, 0, 900, 0, 0);
                Assert.That(lathe.TryStartProducing(bench), Is.True);
                Assert.That(SComp<LatheComponent>(bench).Queue, Is.Empty);
                Server.System<PowerReceiverSystem>().SetPowerDisabled(bench, true);
            });
            await WaitForPower(bench, false);
            await Server.WaitAssertion(() =>
            {
                var comp = SComp<LatheComponent>(bench);
                Assert.That(comp.CurrentRecipe, Is.Null);
                Assert.That(comp.Queue.Sum(batch => batch.ItemsRequested - batch.ItemsPrinted), Is.EqualTo(1));
                Assert.That(comp.Queue.Single().QueuedBy, Is.EqualTo(actor));
                AssertStocks(filledSteel, 0, 0, 900, 0, 0);
                Assert.That(probe.Count, Is.EqualTo(4));
                Server.System<PowerReceiverSystem>().SetPowerDisabled(bench, false);
            });
            await WaitForPower(bench, true);
            await Printed(5, Starter[4]);

            // The next same-recipe request can create a *new*, zero-printed batch while
            // the prior paid unit is current. Do not lose or merge away the earlier unit.
            await Server.WaitAssertion(() =>
            {
                var lathe = Server.System<LatheSystem>();
                Assert.That(lathe.TryAddToQueue(bench, Recipe(Starter[4]), 1, queuedBy: actor), Is.True);
                Assert.That(lathe.TryStartProducing(bench), Is.True);
                var comp = SComp<LatheComponent>(bench);
                Assert.That(comp.Queue, Is.Empty);
                Assert.That(lathe.TryAddToQueue(bench, Recipe(Starter[4]), 1, queuedBy: actor), Is.True);
                Assert.That(comp.Queue.Single().ItemsPrinted, Is.Zero);
                Assert.That(comp.Queue.Single().QueuedBy, Is.EqualTo(actor));
                AssertStocks(filledSteel, 0, 0, 700, 0, 0);
                Server.System<PowerReceiverSystem>().SetPowerDisabled(bench, true);
            });
            await WaitForPower(bench, false);
            await Server.WaitAssertion(() =>
            {
                var comp = SComp<LatheComponent>(bench);
                Assert.That(comp.CurrentRecipe, Is.Null);
                Assert.That(comp.Queue.Sum(batch => batch.ItemsRequested - batch.ItemsPrinted), Is.EqualTo(2));
                Assert.That(comp.Queue.All(batch => batch.QueuedBy == actor), Is.True);
                Assert.That(probe.Count, Is.EqualTo(5));
                AssertStocks(filledSteel, 0, 0, 700, 0, 0);
                Server.System<PowerReceiverSystem>().SetPowerDisabled(bench, false);
            });
            await WaitForPower(bench, true);
            await Printed(7, Starter[4]);
            await Server.WaitAssertion(() =>
            {
                AssertStocks(filledSteel, 0, 0, 700, 0, 0);
                Assert.That(SComp<LatheComponent>(bench).Queue, Is.Empty);
                Assert.That(Server.System<LatheSystem>().TryStartProducing(bench), Is.False);
                Assert.That(probe.Count, Is.EqualTo(7), "Two distinct paid jobs survive one power interruption.");
            });
        }
        finally
        {
            await Server.WaitPost(() =>
            {
                if (ServerSession!.AttachedEntity == actor)
                    Server.PlayerMan.SetAttachedEntity(ServerSession, previous);
            });
        }

        EntityCoordinates At(int x, int y) => new(map.Grid.Owner, new Vector2(x + 0.5f, y + 0.5f));

        LatheRecipePrototype Recipe(string id) => Server.ProtoMan.Index<LatheRecipePrototype>(id);

        void Insert(EntityUid into, string prototype, int count)
        {
            var item = SSpawnAtPosition(prototype, At(-1, 1));
            if (count != 1)
                Server.System<SharedStackSystem>().SetCount((item, null), count);
            Assert.That(Server.System<SharedMaterialStorageSystem>().TryInsertMaterialEntity(actor, item, into),
                Is.True, $"{prototype} x{count}");
        }

        void BenchMessage(BoundUserInterfaceMessage message)
        {
            var ui = Server.System<SharedUserInterfaceSystem>();
            if (!ui.IsUiOpen(bench, LatheUiKey.Key, actor))
                Assert.That(ui.TryOpenUi(bench, LatheUiKey.Key, actor), Is.True);
            message.Actor = actor;
            ui.RaiseUiMessage(bench, LatheUiKey.Key, message);
        }

        void ToggleSilo()
        {
            var ui = Server.System<SharedUserInterfaceSystem>();
            Assert.That(ui.TryOpenUi(silo, OreSiloUiKey.Key, actor), Is.True);
            var message = new ToggleOreSiloClientMessage(SEntMan.GetNetEntity(bench)) { Actor = actor };
            ui.RaiseUiMessage(silo, OreSiloUiKey.Key, message);
            ui.CloseUi(silo, OreSiloUiKey.Key, actor);
        }

        void AssertStocks(int localSteel, int localPlastic, int localWood,
            int siloSteel, int siloPlastic, int siloWood)
        {
            var storage = Server.System<SharedMaterialStorageSystem>();
            Assert.That(storage.GetMaterialAmount(bench, "Steel", localOnly: true), Is.EqualTo(localSteel), "bench steel");
            Assert.That(storage.GetMaterialAmount(bench, "Plastic", localOnly: true), Is.EqualTo(localPlastic), "bench plastic");
            Assert.That(storage.GetMaterialAmount(bench, "Wood", localOnly: true), Is.EqualTo(localWood), "bench wood");
            Assert.That(storage.GetMaterialAmount(silo, "Steel", localOnly: true), Is.EqualTo(siloSteel), "silo steel");
            Assert.That(storage.GetMaterialAmount(silo, "Plastic", localOnly: true), Is.EqualTo(siloPlastic), "silo plastic");
            Assert.That(storage.GetMaterialAmount(silo, "Wood", localOnly: true), Is.EqualTo(siloWood), "silo wood");
        }

        async Task WaitForPower(EntityUid machine, bool expected)
        {
            var matched = false;
            for (var i = 0; i < 40 && !matched; i++)
            {
                await Pair.RunTicksSync(8);
                await Server.WaitAssertion(() =>
                {
                    var receiver = SComp<ApcPowerReceiverComponent>(machine);
                    Assert.That(receiver.NeedsPower, Is.True, "Native power requirement must stay enabled.");
                    matched = receiver.Powered == expected;
                });
            }

            await Server.WaitAssertion(() => Assert.That(SComp<ApcPowerReceiverComponent>(machine).Powered,
                Is.EqualTo(expected), $"Real power state for {machine}"));
        }

        async Task Printed(int count, string prototype)
        {
            var done = false;
            for (var i = 0; i < 40 && !done; i++)
            {
                await Pair.RunTicksSync(16);
                await Server.WaitAssertion(() => done = probe.Count >= count);
            }

            await Server.WaitAssertion(() =>
            {
                Assert.That(probe.Count, Is.EqualTo(count));
                Assert.That(SComp<MetaDataComponent>(probe.Output).EntityPrototype?.ID, Is.EqualTo(prototype));
                Assert.That(SComp<LatheComponent>(bench).CurrentRecipe, Is.Null);
            });
        }
    }
}
