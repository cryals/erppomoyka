#nullable enable
using System.Linq;
using Content.Arcane.Server.Fishing.Workbench;
using Content.Client.Lathe.UI;
using Content.Client.UserInterface.Controls;
using Content.IntegrationTests.Tests.Interaction;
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
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared;
using Robust.Shared.Input;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._Arcane.Fishing;

/// <summary>Real connected workbench BUI and physical material banks, not a
/// detached catalogue or direct production shortcut. Quantity/search text are
/// native control fixtures; submission uses the real GUI key and native BUI.</summary>
public sealed class FishingWorkbenchBatchUiTest : InteractionTest
{
    protected override string PlayerPrototype => "MobHuman";
    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true, Fresh = true, Destructive = true };

    [TestCase(1f, "en-US")]
    [TestCase(1.75f, "ru-RU")]
    public async Task NativeRecipeBatchShowsCombinedShortfallAndRejectsInvalidQuantityBeforeSending(float scale, string culture)
    {
        const string hook = "ArcaneFishingTackleHookBarbed";
        EntityUid bench = default, silo = default, researchServer = default;
        NetEntity netBench = default;
        FishingWorkbenchBoardPrintProbeComponent probe = null!;
        var ui = Client.ResolveDependency<IUserInterfaceManager>();
        var cfg = Client.CfgMan;
        float oldScale = 1f;
        bool oldAuto = true;
        string oldCulture = "";
        await Client.WaitAssertion(() =>
        {
            oldScale = cfg.GetCVar(CVars.DisplayUIScale);
            oldAuto = cfg.GetCVar(CVars.ResAutoScaleEnabled);
            oldCulture = cfg.GetCVar(CVars.LocCultureName);
        });

        try
        {
            await Client.WaitAssertion(() =>
            {
                cfg.SetCVar(CVars.ResAutoScaleEnabled, false);
                cfg.SetCVar(CVars.DisplayUIScale, scale);
                cfg.SetCVar(CVars.LocCultureName, culture);
            });
            await RunTicks(8);
            await Server.WaitAssertion(() =>
            {
                var gas = new float[Atmospherics.AdjustedNumberOfGases];
                gas[(int) Gas.Oxygen] = 21.824779f;
                gas[(int) Gas.Nitrogen] = 82.10312f;
                Server.System<AtmosphereSystem>().SetMapAtmosphere(MapData.MapUid, false,
                    new GasMixture(gas, Atmospherics.T20C));
                var floor = new Tile(TileMan["Plating"].TileId);
                var tiles = new List<(Vector2i, Tile)>();
                for (var x = -4; x <= 4; x++)
                for (var y = -3; y <= 3; y++)
                    tiles.Add((new Vector2i(x, y), floor));
                MapSystem.SetTiles(MapData.Grid.Owner, MapData.Grid.Comp, tiles);
                Transform.SetCoordinates(SPlayer, At(0, 0));
                PlayerCoords = SEntMan.GetNetCoordinates(At(0, 0));
                for (var x = -3; x <= 3; x++)
                    SSpawnAtPosition("CableApcExtension", At(x, 0));
                SSpawnAtPosition("APCHyperCapacity", At(-2, 0));
                bench = SSpawnAtPosition("ArcaneFishingWorkbench", At(1, 0));
                silo = SSpawnAtPosition("MachineMaterialSilo", At(-1, 0));
                researchServer = SSpawnAtPosition("ResearchAndDevelopmentServer", At(2, 0));
                netBench = SEntMan.GetNetEntity(bench);
                Assert.That(Server.System<FishingWorkbenchSystem>().GetInstalledTier(bench), Is.GreaterThanOrEqualTo(1));
            });
            await WaitForPower(bench, true);
            await WaitForPower(silo, true);
            await WaitForPower(researchServer, true);
            await RunTicks(16);
            await Server.WaitAssertion(() =>
            {
                Assert.That(Server.System<ResearchSystem>().TryGetClientServer(bench, out var linked, out _), Is.True);
                Assert.That(linked, Is.EqualTo(researchServer));
                Assert.That(Server.System<LatheSystem>().GetAvailableRecipes(bench, SComp<LatheComponent>(bench))
                    .Select(x => x.Id), Does.Contain(hook));
                var recipe = Server.ProtoMan.Index<LatheRecipePrototype>(hook);
                Assert.That(recipe.ApplyMaterialDiscount, Is.False);
                Assert.That(recipe.Materials.Count, Is.EqualTo(1));
                Assert.That(recipe.Materials["Steel"], Is.EqualTo(100));
                Insert(silo, 1);
                // Same actual native silo link command as the existing station
                // progression fixture; no direct modification of storage/link data.
                Assert.That(SUiSys.TryOpenUi(silo, OreSiloUiKey.Key, SPlayer), Is.True);
                SUiSys.RaiseUiMessage(silo, OreSiloUiKey.Key,
                    new ToggleOreSiloClientMessage(netBench) { Actor = SPlayer });
                SUiSys.CloseUi(silo, OreSiloUiKey.Key, SPlayer);
                Assert.That(SComp<OreSiloClientComponent>(bench).Silo, Is.EqualTo(silo));
                Server.System<PowerReceiverSystem>().SetPowerDisabled(silo, true);
            });
            // Offline physical local insertion creates a genuine split bank.
            await WaitForPower(silo, false);
            await Server.WaitAssertion(() =>
            {
                Insert(bench, 1);
                AssertStocks(100, 100);
                Server.System<PowerReceiverSystem>().SetPowerDisabled(silo, false);
                probe = SEntMan.AddComponent<FishingWorkbenchBoardPrintProbeComponent>(bench);
            });
            await WaitForPower(silo, true);
            await Activate(netBench, awaitDoAfters: false);
            await RunTicks(20);
            await Pair.RunUntilSynced();
            await Server.WaitAssertion(() => Assert.That(SUiSys.IsUiOpen(bench, LatheUiKey.Key, SPlayer), Is.True));

            LatheMenu menu = null!;
            LineEdit amount = null!;
            var sends = new List<(string Recipe, int Amount)>();
            await Client.WaitAssertion(() =>
            {
                menu = GetWindow<LatheMenu>();
                Assert.That(menu.Recipes.Any(id => id.Id == hook), Is.True);
                menu.RecipeQueueAction += (recipe, count) => sends.Add((recipe, count));
                amount = menu.FindControl<LineEdit>("AmountLineEdit");
                var search = menu.FindControl<LineEdit>("SearchBar");
                var recipeName = Client.EntMan.System<Content.Client.Lathe.LatheSystem>().GetRecipeName(hook);
                search.SetText(recipeName, invokeEvent: true);
                Assert.That(menu.FindControl<BoxContainer>("RecipeList").Children.OfType<RecipeControl>().Count(),
                    Is.EqualTo(1), "Use the actual native recipe search, not a hidden row.");
                amount.SetText("3", invokeEvent: true);
            });
            await CheckEffective(200, 3, 100, available: false);
            await Server.WaitAssertion(() => AssertStocks(100, 100));

            // The live UI with amount two must change as the same silo goes
            // offline/online; the local bank remains physically present.
            await Client.WaitAssertion(() => amount.SetText("2", invokeEvent: true));
            await CheckEffective(200, 2, 0, available: true);
            await Server.WaitAssertion(() => Server.System<PowerReceiverSystem>().SetPowerDisabled(silo, true));
            await WaitForPower(silo, false);
            await CheckEffective(100, 2, 100, available: false);
            await Server.WaitAssertion(() =>
            {
                AssertStocks(100, 100);
                Assert.That(probe.Count, Is.Zero);
                Server.System<PowerReceiverSystem>().SetPowerDisabled(silo, false);
            });
            await WaitForPower(silo, true);
            await CheckEffective(200, 2, 0, available: true);

            // Actual focused amount -> Tab -> real recipe row -> Enter. The
            // existing BUI sends the only production request for this batch.
            Button craft = null!;
            await Client.WaitAssertion(() =>
            {
                amount.GrabKeyboardFocus();
                craft = HookRow().FishingKeyboardButton;
                Assert.That(ui.KeyboardFocused, Is.SameAs(amount));
            });
            await Key(amount, EngineKeyFunctions.GuiTabNavigateNext);
            await Client.WaitAssertion(() => Assert.That(ui.KeyboardFocused, Is.SameAs(craft)));
            await Key(craft, EngineKeyFunctions.TextSubmit);
            await RunTicks(10);
            await Server.WaitAssertion(() => AssertStocks(0, 0));
            await Client.WaitAssertion(() => Assert.That(sends, Is.EquivalentTo(new[] { (hook, 2) })));

            var produced = false;
            for (var i = 0; i < 40 && !produced; i++)
            {
                await RunTicks(16);
                await Server.WaitAssertion(() => produced = probe.Count >= 2);
            }
            await Server.WaitAssertion(() =>
            {
                Assert.That(probe.Count, Is.EqualTo(2));
                Assert.That(SComp<MetaDataComponent>(probe.Output).EntityPrototype?.ID, Is.EqualTo(hook));
                var physical = new List<EntityUid>();
                var query = SEntMan.AllEntityQueryEnumerator<MetaDataComponent, TransformComponent>();
                while (query.MoveNext(out var uid, out var metadata, out var xform))
                    if (metadata.EntityPrototype?.ID == hook && xform.MapUid == MapData.MapUid &&
                        !SEntMan.IsQueuedForDeletion(uid))
                        physical.Add(uid);
                Assert.That(physical, Has.Count.EqualTo(2));
                Assert.That(SComp<LatheComponent>(bench).Queue, Is.Empty);
                AssertStocks(0, 0);
                // Give enough actual stock to expose the old client/server
                // disagreement at 11 rather than relying on missing materials.
                Insert(silo, 11);
            });
            await CheckEffective(1100, 2, 0, available: true);
            foreach (var invalid in new[] { "11", "0", "-1", "", "oops" })
            {
                Button disabled = null!;
                await Client.WaitAssertion(() =>
                {
                    amount.SetText(invalid, invokeEvent: true);
                    Assert.That(amount.Text, Is.EqualTo(invalid), "Do not silently substitute another batch.");
                    var range = Loc.GetString("fishing-workbench-batch-range",
                        ("maximum", FishingWorkbenchBatchLimits.MaximumQuantity));
                    var status = menu.FindControl<Label>("RecipeCount");
                    Assert.That(status.VisibleInTree && status.Text == range, Is.True);
                    disabled = HookRow().FishingKeyboardButton;
                    Assert.That(disabled.Disabled, Is.True);
                    Assert.That(HookRow().TooltipTextSupplier(), Is.EqualTo(range));
                });
                // A disabled actual native row must not emit a recipe callback,
                // even when an attempted pointer action is dispatched.
                await Key(disabled, EngineKeyFunctions.UIClick);
                await RunTicks(4);
                await Client.WaitAssertion(() => Assert.That(sends, Has.Count.EqualTo(1)));
                await Server.WaitAssertion(() =>
                {
                    AssertStocks(0, 1100);
                    Assert.That(probe.Count, Is.EqualTo(2));
                    Assert.That(SComp<LatheComponent>(bench).Queue, Is.Empty);
                    Assert.That(SComp<LatheComponent>(bench).CurrentRecipe, Is.Null);
                });
            }

            // Both permitted bounds retain ordinary recipe availability.
            await Client.WaitAssertion(() => amount.SetText("10", invokeEvent: true));
            await CheckEffective(1100, 10, 0, available: true);
            await Client.WaitAssertion(() => amount.SetText("1", invokeEvent: true));
            await CheckEffective(1100, 1, 0, available: true);
            await CloseBui(LatheUiKey.Key, netBench);

            RecipeControl HookRow() => menu.FindControl<BoxContainer>("RecipeList").Children
                .OfType<RecipeControl>().Single(row => row.RecipeId.Id == hook);

            async Task CheckEffective(int stock, int count, int missing, bool available)
            {
                var matched = false;
                for (var i = 0; i < 30 && !matched; i++)
                {
                    await RunTicks(4);
                    await Pair.RunUntilSynced();
                    await Client.WaitPost(() =>
                    {
                        var storage = Client.EntMan.System<Content.Client.Materials.MaterialStorageSystem>();
                        var row = HookRow();
                        matched = storage.GetMaterialAmount(menu.Entity, "Steel") == stock &&
                                  row.FishingKeyboardButton.Disabled == !available;
                    });
                }

                await Client.WaitAssertion(() =>
                {
                    var storage = Client.EntMan.System<Content.Client.Materials.MaterialStorageSystem>();
                    var material = Client.ResolveDependency<IPrototypeManager>().Index<MaterialPrototype>("Steel");
                    var volume = storage.GetSheetVolume(material);
                    var requiredSheets = count * 100f / volume;
                    var missingSheets = missing / (float) volume;
                    var unit = Loc.GetString(material.Unit);
                    var name = Loc.GetString(material.Name);
                    var row = HookRow();
                    Assert.That(storage.GetMaterialAmount(menu.Entity, "Steel"), Is.EqualTo(stock));
                    Assert.That(row.FishingKeyboardButton.Disabled, Is.EqualTo(!available));
                    var status = menu.FindControl<Label>("RecipeCount");
                    Assert.That(status.VisibleInTree && status.Text == Loc.GetString("fishing-workbench-batch-recipe-count",
                        ("count", 1), ("maximum", FishingWorkbenchBatchLimits.MaximumQuantity)), Is.True);
                    var expected = missing > 0
                        ? Loc.GetString("lathe-menu-material-amount-missing", ("amount", requiredSheets),
                            ("missingAmount", missingSheets), ("unit", unit), ("material", name))
                        : Loc.GetString("lathe-menu-tooltip-display", ("material", name), ("amount",
                            Loc.GetString("lathe-menu-material-amount", ("amount", requiredSheets), ("unit", unit))));
                    Assert.That(row.TooltipTextSupplier(), Does.Contain(expected),
                        "The recipe deficit must describe the selected batch and the same effective physical stock.");
                    // Actual tooltip supplier creates the normal native control;
                    // a text fixture alone is not the recipe action.
                    using var tooltip = row.FishingKeyboardButton.TooltipSupplier!(row.FishingKeyboardButton);
                    Assert.That(tooltip, Is.TypeOf<RecipeTooltip>());
                    Assert.That(tooltip!.FindControl<RichTextLabel>("RecipeTooltipLabel").Text, Is.Not.Empty);
                });
            }
        }
        finally
        {
            await Client.WaitPost(() =>
            {
                cfg.SetCVar(CVars.DisplayUIScale, oldScale);
                cfg.SetCVar(CVars.ResAutoScaleEnabled, oldAuto);
                cfg.SetCVar(CVars.LocCultureName, oldCulture);
            });
        }

        EntityCoordinates At(int x, int y) => new(MapData.Grid.Owner, new Vector2(x + 0.5f, y + 0.5f));

        void Insert(EntityUid into, int count)
        {
            var item = SSpawnAtPosition("SheetSteel1", At(0, 1));
            if (count != 1)
                Server.System<SharedStackSystem>().SetCount((item, null), count);
            Assert.That(Server.System<SharedMaterialStorageSystem>().TryInsertMaterialEntity(SPlayer, item, into), Is.True);
        }

        void AssertStocks(int local, int linked)
        {
            var storage = Server.System<SharedMaterialStorageSystem>();
            Assert.That(storage.GetMaterialAmount(bench, "Steel", localOnly: true), Is.EqualTo(local));
            Assert.That(storage.GetMaterialAmount(silo, "Steel", localOnly: true), Is.EqualTo(linked));
        }

        async Task WaitForPower(EntityUid machine, bool expected)
        {
            var matched = false;
            for (var i = 0; i < 40 && !matched; i++)
            {
                await RunTicks(8);
                await Server.WaitAssertion(() =>
                {
                    var receiver = SComp<ApcPowerReceiverComponent>(machine);
                    Assert.That(receiver.NeedsPower, Is.True);
                    matched = receiver.Powered == expected;
                });
            }
            await Server.WaitAssertion(() => Assert.That(SComp<ApcPowerReceiverComponent>(machine).Powered,
                Is.EqualTo(expected)));
        }
    }

    private async Task Key(Control control, BoundKeyFunction key)
    {
        await Client.DoGuiEvent(control, new GUIBoundKeyEventArgs(
            key, BoundKeyState.Down, default, default, default, default));
        if (!control.Disposed)
            await Client.DoGuiEvent(control, new GUIBoundKeyEventArgs(
                key, BoundKeyState.Up, default, default, default, default));
    }
}
