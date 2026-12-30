#nullable enable
using System.Linq;
using Content.Arcane.Client.Fishing.Workbench;
using Content.Arcane.Server.Fishing.Logistics;
using Content.Arcane.Shared.Fishing.Logistics;
using Content.Client.Guidebook.Controls;
using Content.Client.Lathe.UI;
using Content.Client.UserInterface.Controls;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Lathe;
using Content.Server.Research.Systems;
using Content.Server.Power.Components;
using Content.Server.Power.EntitySystems;
using Content.Shared.Atmos;
using Content.Shared.DeviceLinking;
using Content.Shared.Lathe;
using Content.Shared.Materials;
using Content.Arcane.Shared.Fishing;
using Robust.Shared.Containers;
using Content.Shared.Verbs;
using Robust.Client.Input;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared;
using Robust.Shared.Input;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._Arcane.Fishing;

/// <summary>Actual assembly portal and native recipe windows attached to the
/// connected character, including a different bench and forced power close.
/// No private control reflection, draft edits or physical item grants.</summary>
public sealed class FishingWorkbenchRecipeReturnTest : InteractionTest
{
    protected override string PlayerPrototype => "MobHuman";
    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true, Fresh = true, Destructive = true };

    [TestCase(1f, "en-US")]
    [TestCase(1.75f, "ru-RU")]
    public async Task IntentionalSameBenchRecipeCloseReturnsFocusWithoutStaleOrForcedHandoffs(float scale, string culture)
    {
        const FishingDepotUiKey assemblyKey = FishingDepotUiKey.Workbench;
        var ui = Client.ResolveDependency<IUserInterfaceManager>();
        var cfg = Client.CfgMan;
        float oldScale = 1f;
        bool oldAuto = true;
        string oldCulture = "";
        EntityUid bench = default, otherBench = default, rack = default, researchServer = default;
        NetEntity netBench = default, netOther = default;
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
                otherBench = SSpawnAtPosition("ArcaneFishingWorkbench", At(-1, 0));
                rack = SSpawnAtPosition("ArcaneFishingTackleLoadingRack", At(0, 1));
                researchServer = SSpawnAtPosition("ResearchAndDevelopmentServer", At(2, 0));
                netBench = SEntMan.GetNetEntity(bench);
                netOther = SEntMan.GetNetEntity(otherBench);
                Assert.That(Server.System<SharedDeviceLinkSystem>().ToggleLink(SPlayer, bench,
                    rack, FishingDepotSystem.SourcePort, FishingDepotSystem.SinkPort), Is.True);
            });
            await WaitForPower(bench, true);
            await WaitForPower(otherBench, true);
            await WaitForPower(researchServer, true);
            await RunTicks(16);
            await Server.WaitAssertion(() =>
            {
                var research = Server.System<ResearchSystem>();
                Assert.That(research.TryGetClientServer(bench, out var linked, out _), Is.True);
                Assert.That(linked, Is.EqualTo(researchServer));
                Assert.That(Server.System<LatheSystem>().GetAvailableRecipes(bench, SComp<LatheComponent>(bench))
                    .Select(x => x.Id), Does.Contain("ArcaneFishingTackleHookBarbed"));
            });

            await ExerciseCatalogueEntrance();
            await ExerciseExistingEditorDenials();
            await OpenAssembly();
            FishingDepotWindow assembly = null!;
            Button assemblyTab = null!, recipesTab = null!;
            await Client.WaitAssertion(() =>
            {
                assembly = GetWindow<FishingDepotWindow>();
                assemblyTab = FindButton(assembly, "fishing-depot-tab-assembly");
                recipesTab = FindButton(assembly, "fishing-depot-tab-recipes");
                Assert.That(assemblyTab.Pressed, Is.True);
                Assert.That(ui.KeyboardFocused, Is.SameAs(assemblyTab));
            });

            // Intentional exact-bench portal. Native key Enter returns to the
            // original, still-open assembly (no reopening or new draft).
            await OpenFromAssembly(assembly, assemblyTab, recipesTab);
            var first = await ActualLathe(netBench);
            await CloseByKeyboard(first, physicalReturn: true);
            // No simulation tick has applied the actual server close yet. The
            // original bug returned focus immediately, only for a predicted
            // native reopen to steal it on the next state reconciliation.
            await Client.WaitAssertion(() =>
            {
                Assert.That(first.IsOpen, Is.False);
                Assert.That(assemblyTab.Pressed, Is.False);
                Assert.That(recipesTab.Pressed, Is.True);
                Assert.That(ui.KeyboardFocused, Is.Not.SameAs(assemblyTab));
            });
            await RunTicks(16);
            await Pair.RunUntilSynced();
            await Server.WaitAssertion(() =>
            {
                Assert.That(SUiSys.IsUiOpen(bench, LatheUiKey.Key, SPlayer), Is.False);
                Assert.That(SUiSys.IsUiOpen(bench, assemblyKey, SPlayer), Is.True);
                Assert.That(Server.System<FishingDepotSystem>().GetSnapshot(SPlayer, bench).DraftId, Is.Zero);
            });
            await Client.WaitAssertion(() =>
            {
                Assert.That(GetWindow<FishingDepotWindow>(), Is.SameAs(assembly));
                Assert.That(assemblyTab.Pressed, Is.True);
                Assert.That(recipesTab.Pressed, Is.False);
                Assert.That(ui.KeyboardFocused, Is.SameAs(assemblyTab));
            });

            // Opening and intentionally closing a different bench's native
            // window cannot fulfil this assembly's return or switch its tab.
            await OpenFromAssembly(assembly, assemblyTab, recipesTab);
            var trackedRecipe = await ActualLathe(netBench);
            await Activate(netOther, awaitDoAfters: false);
            await RunTicks(20);
            await Pair.RunUntilSynced();
            var otherRecipe = await ActualLathe(netOther);
            Assert.That(otherRecipe, Is.Not.SameAs(trackedRecipe));
            await CloseByKeyboard(otherRecipe);
            await RunTicks(16);
            await Pair.RunUntilSynced();
            await Server.WaitAssertion(() =>
            {
                Assert.That(SUiSys.IsUiOpen(otherBench, LatheUiKey.Key, SPlayer), Is.False);
                Assert.That(SUiSys.IsUiOpen(bench, LatheUiKey.Key, SPlayer), Is.True);
            });
            await Client.WaitAssertion(() =>
            {
                Assert.That(trackedRecipe.IsOpen, Is.True);
                Assert.That(recipesTab.Pressed, Is.True);
                Assert.That(ui.KeyboardFocused, Is.Not.SameAs(assemblyTab));
            });

            // Open the existing real contextual help from the recipe window,
            // then lose actual machine power. The guide's focus must not be
            // disturbed by native forced disposal of the recipe window.
            TextureButton help = null!;
            await Client.WaitAssertion(() =>
            {
                trackedRecipe.MoveToFront();
                help = trackedRecipe.HelpButton;
                Assert.That(help.VisibleInTree && !help.Disabled, Is.True);
                // Fixture entry focus; actual station help navigation is
                // separately covered by StationHelpOpensTheSameArticle...
                help.GrabKeyboardFocus();
            });
            await Key(help, EngineKeyFunctions.TextSubmit);
            await RunTicks(8);
            GuidebookWindow guide = null!;
            ScrollContainer guideScroll = null!;
            await Client.WaitAssertion(() =>
            {
                guide = GetWindow<GuidebookWindow>();
                Assert.That(guide.Selected?.Id, Is.EqualTo("ArcaneFishingLoadingRack"));
                guideScroll = guide.FindControl<ScrollContainer>("Scroll");
                Assert.That(ui.KeyboardFocused, Is.SameAs(guideScroll));
            });
            await Server.WaitAssertion(() => Server.System<PowerReceiverSystem>().SetPowerDisabled(bench, true));
            await WaitForPower(bench, false);
            await RunTicks(16);
            await Pair.RunUntilSynced();
            await Server.WaitAssertion(() =>
            {
                Assert.That(SUiSys.IsUiOpen(bench, LatheUiKey.Key, SPlayer), Is.False);
                Assert.That(SUiSys.IsUiOpen(bench, assemblyKey, SPlayer), Is.True);
                Assert.That(Server.System<FishingDepotSystem>().GetSnapshot(SPlayer, bench).Status,
                    Is.EqualTo(FishingDepotResult.Unavailable));
            });
            await Client.WaitAssertion(() =>
            {
                Assert.That(trackedRecipe.IsOpen, Is.False);
                Assert.That(trackedRecipe.Disposed, Is.True,
                    "Loss of actual bench power closes the native BUI and disposes its window.");
                Assert.That(recipesTab.Pressed, Is.True, "Forced disposal is not an intentional return.");
                Assert.That(guide.IsOpen, Is.True);
                Assert.That(ui.KeyboardFocused, Is.SameAs(guideScroll));
            });
            await Server.WaitAssertion(() => Server.System<PowerReceiverSystem>().SetPowerDisabled(bench, false));
            await WaitForPower(bench, true);
            await Key(guideScroll, EngineKeyFunctions.GuiTabNavigateNext);
            var guideClose = guide.FindControl<TextureButton>("CloseButton");
            await Client.WaitAssertion(() => Assert.That(ui.KeyboardFocused, Is.SameAs(guideClose)));
            await Key(guideClose, EngineKeyFunctions.TextSubmit);
            await RunTicks(8);
            await Client.WaitAssertion(() =>
            {
                Assert.That(recipesTab.Pressed, Is.True);
                assembly.MoveToFront();
                recipesTab.GrabKeyboardFocus();
            });

            // Cancel the handoff by closing the owning assembly's BUI while
            // its native recipe window is still open; reopen the same entity
            // with a new BUI and prove the prior closure cannot act on it.
            await OpenRecipeFromTab(assembly, recipesTab);
            var abandonedRecipe = await ActualLathe(netBench);
            await CloseBui(assemblyKey, netBench);
            await RunTicks(16);
            await Pair.RunUntilSynced();
            await Server.WaitAssertion(() =>
            {
                Assert.That(SUiSys.IsUiOpen(bench, assemblyKey, SPlayer), Is.False);
                Assert.That(SUiSys.IsUiOpen(bench, LatheUiKey.Key, SPlayer), Is.True);
            });
            await OpenAssembly();
            FishingDepotWindow reopened = null!;
            Button reopenedAssembly = null!, reopenedRecipes = null!;
            await Client.WaitAssertion(() =>
            {
                reopened = GetWindow<FishingDepotWindow>();
                Assert.That(reopened, Is.Not.SameAs(assembly));
                reopenedAssembly = FindButton(reopened, "fishing-depot-tab-assembly");
                reopenedRecipes = FindButton(reopened, "fishing-depot-tab-recipes");
                Assert.That(ui.KeyboardFocused, Is.SameAs(reopenedAssembly));
            });
            await Key(reopenedAssembly, EngineKeyFunctions.GuiTabNavigateNext);
            await Client.WaitAssertion(() => Assert.That(ui.KeyboardFocused, Is.SameAs(reopenedRecipes)));
            await Key(reopenedRecipes, EngineKeyFunctions.TextSubmit);
            await Client.WaitAssertion(() =>
            {
                Assert.That(reopenedRecipes.Pressed, Is.True);
                abandonedRecipe.MoveToFront();
                abandonedRecipe.FindControl<TextureButton>("CloseButton").GrabKeyboardFocus();
            });
            await CloseByKeyboard(abandonedRecipe);
            await RunTicks(16);
            await Pair.RunUntilSynced();
            await Server.WaitAssertion(() =>
            {
                Assert.That(SUiSys.IsUiOpen(bench, LatheUiKey.Key, SPlayer), Is.False);
                Assert.That(SUiSys.IsUiOpen(bench, assemblyKey, SPlayer), Is.True);
                Assert.That(Server.System<FishingDepotSystem>().GetSnapshot(SPlayer, bench).DraftId, Is.Zero);
            });
            await Client.WaitAssertion(() =>
            {
                Assert.That(GetWindow<FishingDepotWindow>(), Is.SameAs(reopened));
                Assert.That(reopenedRecipes.Pressed, Is.True,
                    "The cancelled generation must not switch a newly opened assembly.");
                Assert.That(ui.KeyboardFocused, Is.Not.SameAs(reopenedAssembly));
            });
            await CloseBui(assemblyKey, netBench);

            async Task ExerciseCatalogueEntrance()
            {
                FishingAssemblyEntranceProbeComponent probe = null!, clientProbe = null!;
                ulong stockRevision = 0;
                await Server.WaitAssertion(() =>
                {
                    probe = SEntMan.AddComponent<FishingAssemblyEntranceProbeComponent>(bench);
                    var before = Server.System<FishingDepotSystem>().GetSnapshot(SPlayer, bench);
                    stockRevision = before.InventoryGeneration;
                    Assert.That(before.DraftId, Is.Zero);
                    Assert.That(SComp<MaterialStorageComponent>(bench).Storage, Is.Empty);
                    Assert.That(SComp<LatheComponent>(bench).Queue, Is.Empty);
                });

                await Client.WaitAssertion(() => clientProbe =
                    CEntMan.AddComponent<FishingAssemblyEntranceProbeComponent>(CEntMan.GetEntity(netBench)));

                // Stock world activation on a real powered bench. No direct server verb or assembly-open helper.
                await Activate(netBench, awaitDoAfters: false);
                await RunTicks(20);
                await Pair.RunUntilSynced();
                var catalog = await ActualLathe(netBench);
                await EnterFromCatalog(catalog);
                FishingDepotWindow opened = null!;
                Button from = null!, recipes = null!;
                long firstToken = 0;
                await Client.WaitAssertion(() =>
                {
                    Assert.That(catalog.IsOpen, Is.False);
                    opened = GetWindow<FishingDepotWindow>();
                    from = FindButton(opened, "fishing-depot-tab-assembly");
                    recipes = FindButton(opened, "fishing-depot-tab-recipes");
                    Assert.That(ui.KeyboardFocused, Is.SameAs(from));
                });
                await Server.WaitAssertion(() =>
                {
                    Assert.That(probe.Requests, Is.EqualTo(1));
                    firstToken = probe.LastToken;
                    Assert.That(firstToken, Is.Not.Zero);
                    Assert.That(SUiSys.IsUiOpen(bench, assemblyKey, SPlayer), Is.True);
                    Assert.That(SUiSys.IsUiOpen(bench, LatheUiKey.Key, SPlayer), Is.False);
                });
                await Client.WaitAssertion(() =>
                {
                    Assert.That(clientProbe.Grants, Is.EqualTo(1));
                    Assert.That(clientProbe.LastGrantToken, Is.EqualTo(firstToken));
                });

                // Existing assembly→recipes portal. The new action must close normally and
                // preserve the same assembly and focus after the real server closure tick.
                await OpenFromAssembly(opened, from, recipes);
                catalog = await ActualLathe(netBench);
                await EnterFromCatalog(catalog);
                await Client.WaitAssertion(() =>
                {
                    Assert.That(catalog.IsOpen, Is.False);
                    Assert.That(GetWindow<FishingDepotWindow>(), Is.SameAs(opened));
                    Assert.That(from.Pressed && !recipes.Pressed, Is.True);
                    Assert.That(ui.KeyboardFocused, Is.SameAs(from));
                    Assert.That(clientProbe.Grants, Is.EqualTo(2));
                });
                await CloseBui(assemblyKey, netBench);
                await RunTicks(16);
                await Pair.RunUntilSynced();

                // Controlled refusal of the real native assembly open; not a direct call
                // to the handler. Withhold permission, then deliver a delayed OLD grant
                // while a new real button request is pending on another catalogue instance.
                await Server.WaitAssertion(() => probe.DenyAssemblyOpen = true);
                await Activate(netBench, awaitDoAfters: false);
                await RunTicks(20);
                await Pair.RunUntilSynced();
                var denied = await ActualLathe(netBench);
                await EnterFromCatalog(denied);
                await Server.WaitAssertion(() =>
                {
                    Assert.That(probe.Requests, Is.EqualTo(3));
                    Assert.That(probe.LastToken, Is.Not.EqualTo(firstToken));
                    Assert.That(probe.Denials, Is.GreaterThanOrEqualTo(1));
                    Assert.That(SUiSys.IsUiOpen(bench, assemblyKey, SPlayer), Is.False);
                    Assert.That(SUiSys.IsUiOpen(bench, LatheUiKey.Key, SPlayer), Is.True);
                    SUiSys.ServerSendUiMessage(bench, LatheUiKey.Key, new FishingAssemblyGrantedMessage(firstToken), SPlayer);
                });
                await RunTicks(18);
                await Pair.RunUntilSynced();
                await Client.WaitAssertion(() =>
                {
                    Assert.That(denied.IsOpen, Is.True);
                    Assert.That(ui.KeyboardFocused, Is.SameAs(FindButton(denied, "fishing-depot-assembly-verb")));
                    // The client-side directed-event probe sees actual grants, even a stale
                    // grant deliberately injected by this regression. It is not a closure proxy.
                    Assert.That(clientProbe.Grants, Is.EqualTo(3));
                    Assert.That(clientProbe.LastGrantToken, Is.EqualTo(firstToken));
                });
                await Server.WaitAssertion(() =>
                {
                    Assert.That(SUiSys.IsUiOpen(bench, LatheUiKey.Key, SPlayer), Is.True);
                    var after = Server.System<FishingDepotSystem>().GetSnapshot(SPlayer, bench);
                    Assert.That(after.DraftId, Is.Zero);
                    Assert.That(after.InventoryGeneration, Is.EqualTo(stockRevision));
                    Assert.That(SComp<MaterialStorageComponent>(bench).Storage, Is.Empty);
                    Assert.That(SComp<LatheComponent>(bench).Queue, Is.Empty);
                    probe.DenyAssemblyOpen = false;
                });
                await CloseByKeyboard(denied);
                await RunTicks(16);
                await Pair.RunUntilSynced();

                EntityUid generic = default;
                NetEntity netGeneric = default;
                await Server.WaitAssertion(() =>
                {
                    generic = SSpawnAtPosition("Autolathe", At(0, -1));
                    netGeneric = SEntMan.GetNetEntity(generic);
                });
                await WaitForPower(generic, true);
                await Activate(netGeneric, awaitDoAfters: false);
                await RunTicks(20);
                await Pair.RunUntilSynced();
                await Client.WaitAssertion(() =>
                {
                    var ordinary = ui.WindowRoot.Children.OfType<LatheMenu>().Single(menu =>
                        menu.IsOpen && menu.Entity == CEntMan.GetEntity(netGeneric));
                    Assert.That(Descendants(ordinary).OfType<Button>()
                        .Any(b => b.Name == "FishingAssemblyButton"), Is.False);
                });
                await CloseBui(LatheUiKey.Key, netGeneric);
                await RunTicks(12);
                await Pair.RunUntilSynced();
            }

            async Task EnterFromCatalog(LatheMenu window)
            {
                var input = Client.ResolveDependency<IInputManager>();
                await Client.WaitAssertion(() =>
                {
                    Assert.That(ui.KeyboardFocused, Is.SameAs(window.FindControl<LineEdit>("SearchBar")));
                    input.KeyDown(new KeyEventArgs(Keyboard.Key.Shift, false, false, false, true, false, 0));
                    input.KeyDown(new KeyEventArgs(Keyboard.Key.Tab, false, false, false, true, false, 0));
                    input.KeyUp(new KeyEventArgs(Keyboard.Key.Tab, false, false, false, true, false, 0));
                    input.KeyUp(new KeyEventArgs(Keyboard.Key.Shift, false, false, false, false, false, 0));
                    var button = FindButton(window, "fishing-depot-assembly-verb");
                    Assert.That(button.VisibleInTree && button.CanKeyboardFocus && !button.Disabled, Is.True);
                    Assert.That(ui.KeyboardFocused, Is.SameAs(button));
                    Assert.That(button.Window, Is.Not.Null);
                    var center = button.GlobalPixelPosition + button.PixelSize / 2;
                    var size = button.Window!.RenderTarget.Size;
                    Assert.That(center.X >= 0 && center.X < size.X && center.Y >= 0 && center.Y < size.Y, Is.True);
                    var hit = ui.MouseGetControl(new ScreenCoordinates(center, button.Window.Id));
                    while (hit != null && hit != button)
                        hit = hit.Parent;
                    Assert.That(hit, Is.SameAs(button), "The native keyboard target must also be hit-testable.");
                    input.KeyDown(new KeyEventArgs(Keyboard.Key.Return, false, false, false, false, false, 0));
                    input.KeyUp(new KeyEventArgs(Keyboard.Key.Return, false, false, false, false, false, 0));
                });
                await RunTicks(24);
                await Pair.RunUntilSynced();
            }

            async Task ExerciseExistingEditorDenials()
            {
                EntityUid rod = default, body = default;
                NetEntity netRod = default, netBody = default;
                FishingAssemblyEntranceProbeComponent otherProbe = null!, sameProbe = null!;
                FishingAssemblyEntranceProbeComponent otherClientProbe = null!, sameClientProbe = null!;
                int sameRequests = 0, sameGrants = 0;
                await Server.WaitAssertion(() =>
                {
                    var depot = Server.System<FishingDepotSystem>();
                    sameProbe = SComp<FishingAssemblyEntranceProbeComponent>(bench);
                    sameRequests = sameProbe.Requests;
                    otherProbe = SEntMan.AddComponent<FishingAssemblyEntranceProbeComponent>(otherBench);
                    rod = SSpawnAtPosition("ArcaneFishingRig", At(0, 0));
                    body = SSpawnAtPosition("ArcaneFishingBodyWood", At(0, 0));
                    foreach (var item in new[] { rod, body })
                    {
                        Assert.That(HandSys.TryPickupAnyHand(SPlayer, item, animate: false), Is.True);
                        Assert.That(depot.TryDeposit(SPlayer, rack, item), Is.EqualTo(FishingDepotResult.Success));
                        Assert.That(HandSys.IsHolding(SPlayer, item), Is.False);
                    }
                    netRod = SEntMan.GetNetEntity(rod);
                    netBody = SEntMan.GetNetEntity(body);
                });
                await Client.WaitAssertion(() =>
                {
                    sameClientProbe = CComp<FishingAssemblyEntranceProbeComponent>(CEntMan.GetEntity(netBench));
                    sameGrants = sameClientProbe.Grants;
                    otherClientProbe = CEntMan.AddComponent<FishingAssemblyEntranceProbeComponent>(CEntMan.GetEntity(netOther));
                });
                await OpenAssembly();
                FishingDepotWindow original = null!;
                FishingDepotSnapshot initial = null!;
                await Client.WaitAssertion(() => original = GetWindow<FishingDepotWindow>());
                await Server.WaitAssertion(() =>
                {
                    initial = Server.System<FishingDepotSystem>().GetSnapshot(SPlayer, bench);
                    Assert.That(initial.DraftId, Is.Zero);
                    AssertStockIdentity();
                });

                // Same owner, same bench, but the separate native activation has not used
                // the accepted Assembly -> Recipes portal. It must not be granted.
                await Activate(netBench, awaitDoAfters: false);
                await RunTicks(20);
                await Pair.RunUntilSynced();
                var duplicate = await ActualLathe(netBench);
                await EnterFromCatalog(duplicate);
                await Client.WaitAssertion(() =>
                {
                    Assert.That(duplicate.IsOpen, Is.True);
                    Assert.That(original.IsOpen, Is.True);
                    Assert.That(sameClientProbe.Grants, Is.EqualTo(sameGrants));
                    Assert.That(ui.KeyboardFocused, Is.SameAs(FindButton(duplicate, "fishing-depot-assembly-verb")));
                });
                await Server.WaitAssertion(() =>
                {
                    Assert.That(sameProbe.Requests, Is.EqualTo(sameRequests + 1));
                    Assert.That(sameProbe.LastToken, Is.Not.Zero);
                    Assert.That(SUiSys.IsUiOpen(bench, LatheUiKey.Key, SPlayer), Is.True);
                    Assert.That(SUiSys.IsUiOpen(bench, assemblyKey, SPlayer), Is.True);
                    AssertUnchanged(initial);
                });
                await CloseByKeyboard(duplicate);
                await RunTicks(16);
                await Pair.RunUntilSynced();

                // Use the actual assembly catalogue and native bound key to reserve the
                // physical rod; preview and stage its physical blank via the genuine draft.
                await SelectStock(netRod);
                await Server.WaitAssertion(() =>
                {
                    var draft = Server.System<FishingDepotSystem>().GetSnapshot(SPlayer, bench);
                    Assert.That(draft.SelectedRig, Is.EqualTo(netRod));
                    Assert.That(draft.DraftId, Is.Not.Zero);
                    Assert.That(draft.Inventory.Single(row => row.Item == netRod).Availability,
                        Is.EqualTo(FishingDepotAvailability.OwnDraft));
                });
                await SelectStock(netBody);
                Button stage = null!;
                await Client.WaitAssertion(() =>
                {
                    stage = FindButton(original, "fishing-depot-stage");
                    Assert.That(stage.VisibleInTree && !stage.Disabled && stage.CanKeyboardFocus, Is.True);
                    stage.GrabKeyboardFocus();
                    Assert.That(ui.KeyboardFocused, Is.SameAs(stage));
                });
                await Key(stage, EngineKeyFunctions.TextSubmit);
                await RunTicks(20);
                await Pair.RunUntilSynced();
                FishingDepotSnapshot reserved = null!;
                await Server.WaitAssertion(() =>
                {
                    reserved = Server.System<FishingDepotSystem>().GetSnapshot(SPlayer, bench);
                    Assert.That(reserved.DraftId, Is.Not.Zero);
                    Assert.That(reserved.Revision, Is.EqualTo(1));
                    Assert.That(reserved.InventoryGeneration, Is.GreaterThan(initial.InventoryGeneration));
                    Assert.That(reserved.SelectedRig, Is.EqualTo(netRod));
                    Assert.That(reserved.Inventory.Single(row => row.Item == netBody).Availability,
                        Is.EqualTo(FishingDepotAvailability.OwnDraft));
                    Assert.That(reserved.Slots.Single(slot => slot.Slot == FishingRigSlot.Body).Proposed?.Item,
                        Is.EqualTo(netBody));
                    AssertStockIdentity();
                });

                // A request from a DIFFERENT powered fishing bench must never retire
                // the original view or release either reservation, even while reachable.
                await Activate(netOther, awaitDoAfters: false);
                await RunTicks(20);
                await Pair.RunUntilSynced();
                var refused = await ActualLathe(netOther);
                await EnterFromCatalog(refused);
                await Client.WaitAssertion(() =>
                {
                    Assert.That(refused.IsOpen, Is.True);
                    Assert.That(original.IsOpen, Is.True);
                    Assert.That(GetWindow<FishingDepotWindow>(), Is.SameAs(original));
                    Assert.That(otherClientProbe.Grants, Is.Zero);
                    Assert.That(ui.KeyboardFocused, Is.SameAs(FindButton(refused, "fishing-depot-assembly-verb")));
                });
                await Server.WaitAssertion(() =>
                {
                    Assert.That(otherProbe.Requests, Is.EqualTo(1));
                    Assert.That(otherProbe.LastToken, Is.Not.Zero);
                    Assert.That(SUiSys.IsUiOpen(otherBench, LatheUiKey.Key, SPlayer), Is.True);
                    Assert.That(SUiSys.IsUiOpen(otherBench, assemblyKey, SPlayer), Is.False);
                    Assert.That(SUiSys.IsUiOpen(bench, assemblyKey, SPlayer), Is.True);
                    AssertUnchanged(reserved);
                });
                await CloseByKeyboard(refused);
                await RunTicks(16);
                await Pair.RunUntilSynced();
                await Server.WaitAssertion(() => AssertUnchanged(reserved));

                // Explicit native original assembly closure, not the refused shortcut,
                // finally releases the real reservations and only then advances the stock revision.
                await CloseBui(assemblyKey, netBench);
                await RunTicks(16);
                await Pair.RunUntilSynced();
                await Server.WaitAssertion(() =>
                {
                    var released = Server.System<FishingDepotSystem>().GetSnapshot(SPlayer, bench);
                    Assert.That(released.DraftId, Is.Zero);
                    Assert.That(released.InventoryGeneration, Is.GreaterThan(reserved.InventoryGeneration));
                    Assert.That(released.Inventory.All(row => row.Availability == FishingDepotAvailability.Free), Is.True);
                    AssertStockIdentity();
                });

                async Task SelectStock(NetEntity item)
                {
                    FishingDepotBoardButton row = null!;
                    await Client.WaitAssertion(() =>
                    {
                        original.MoveToFront();
                        row = Descendants(original).OfType<FishingDepotBoardButton>().Single(button => button.Item == item);
                        Assert.That(row.VisibleInTree && !row.Disabled && row.CanKeyboardFocus, Is.True);
                        row.GrabKeyboardFocus(); // fixture entry focus, genuine bound action below
                        Assert.That(ui.KeyboardFocused, Is.SameAs(row));
                    });
                    await Key(row, EngineKeyFunctions.TextSubmit);
                    await RunTicks(20);
                    await Pair.RunUntilSynced();
                }

                void AssertStockIdentity()
                {
                    var containers = Server.System<SharedContainerSystem>();
                    Assert.That(containers.GetContainer(rack, FishingDepotSystem.RodsContainer).ContainedEntities,
                        Is.EquivalentTo(new[] { rod }));
                    Assert.That(containers.GetContainer(rack, FishingDepotSystem.StockContainer).ContainedEntities,
                        Is.EquivalentTo(new[] { body }));
                    Assert.That(containers.GetContainer(rod, "fishing-body").ContainedEntities, Is.Empty);
                    Assert.That(SComp<MaterialStorageComponent>(bench).Storage, Is.Empty);
                    Assert.That(SComp<MaterialStorageComponent>(otherBench).Storage, Is.Empty);
                    Assert.That(SComp<LatheComponent>(bench).Queue, Is.Empty);
                    Assert.That(SComp<LatheComponent>(otherBench).Queue, Is.Empty);
                }

                void AssertUnchanged(FishingDepotSnapshot before)
                {
                    var after = Server.System<FishingDepotSystem>().GetSnapshot(SPlayer, bench);
                    Assert.That(after.Status, Is.EqualTo(before.Status));
                    Assert.That(after.Depot, Is.EqualTo(before.Depot));
                    Assert.That(after.DraftId, Is.EqualTo(before.DraftId));
                    Assert.That(after.SelectedRig, Is.EqualTo(before.SelectedRig));
                    Assert.That(after.InventoryGeneration, Is.EqualTo(before.InventoryGeneration));
                    Assert.That(after.Revision, Is.EqualTo(before.Revision));
                    Assert.That(after.Inventory.SequenceEqual(before.Inventory), Is.True);
                    Assert.That(after.Slots.SequenceEqual(before.Slots), Is.True);
                    AssertStockIdentity();
                }
            }

            async Task OpenAssembly()
            {
                await Server.WaitAssertion(() =>
                {
                    var verbs = Server.System<SharedVerbSystem>();
                    var verb = verbs.GetLocalVerbs(bench, SPlayer, typeof(AlternativeVerb))
                        .Single(v => v.Text == Loc.GetString("fishing-depot-assembly-verb"));
                    verbs.ExecuteVerb(verb, SPlayer, bench);
                    Assert.That(SUiSys.IsUiOpen(bench, assemblyKey, SPlayer), Is.True);
                });
                await RunTicks(20);
                await Pair.RunUntilSynced();
            }

            async Task OpenFromAssembly(FishingDepotWindow window, Button from, Button to)
            {
                await Client.WaitAssertion(() => Assert.That(ui.KeyboardFocused, Is.SameAs(from)));
                await Key(from, EngineKeyFunctions.GuiTabNavigateNext);
                await Client.WaitAssertion(() => Assert.That(ui.KeyboardFocused, Is.SameAs(to)));
                await Key(to, EngineKeyFunctions.TextSubmit);
                await OpenRecipeFromTab(window, to);
            }

            async Task OpenRecipeFromTab(FishingDepotWindow window, Button from)
            {
                Button opener = null!;
                var enabled = false;
                for (var i = 0; i < 20 && !enabled; i++)
                {
                    await RunTicks(6);
                    await Client.WaitPost(() =>
                    {
                        opener = FindButton(window, "fishing-depot-open-recipes");
                        enabled = !opener.Disabled;
                    });
                }
                await Client.WaitAssertion(() =>
                {
                    Assert.That(from.Pressed, Is.True);
                    Assert.That(opener.Disabled, Is.False);
                    Assert.That(ui.KeyboardFocused, Is.SameAs(from));
                });
                await Key(from, EngineKeyFunctions.GuiTabNavigateNext);
                await Client.WaitAssertion(() => Assert.That(ui.KeyboardFocused, Is.SameAs(opener)));
                await Key(opener, EngineKeyFunctions.TextSubmit);
                await RunTicks(20);
                await Pair.RunUntilSynced();
                await Server.WaitAssertion(() =>
                {
                    Assert.That(SUiSys.IsUiOpen(bench, LatheUiKey.Key, SPlayer), Is.True);
                    Assert.That(SUiSys.IsUiOpen(bench, assemblyKey, SPlayer), Is.True);
                });
                // Ensure a real frame has observed the native recipe open as
                // well as the acknowledged portal, before testing its close.
                await RunTicks(8);
            }

            async Task<LatheMenu> ActualLathe(NetEntity owner)
            {
                LatheMenu window = null!;
                await Client.WaitAssertion(() =>
                {
                    var entity = CEntMan.GetEntity(owner);
                    window = ui.WindowRoot.Children.OfType<LatheMenu>().Single(menu =>
                        menu.IsOpen && menu.Entity == entity);
                    Assert.That(window.Entity, Is.EqualTo(entity));
                    Assert.That(window.Recipes.Any(id => id.Id == "ArcaneFishingTackleHookBarbed"), Is.True,
                        "Use the actual research-linked native catalogue, not an empty mock.");
                });
                return window;
            }

            async Task CloseByKeyboard(LatheMenu window, bool physicalReturn = false)
            {
                var close = window.FindControl<TextureButton>("CloseButton");
                var steps = 0;
                while (true)
                {
                    Control focused = null!;
                    await Client.WaitAssertion(() =>
                    {
                        focused = ui.KeyboardFocused!;
                        Assert.That(focused, Is.Not.Null);
                        Assert.That(focused.VisibleInTree, Is.True);
                    });
                    if (focused == close)
                        break;
                    Assert.That(++steps, Is.LessThan(32), "Actual native close must be reachable by reverse Tab.");
                    await Key(focused, EngineKeyFunctions.GuiTabNavigatePrev);
                }
                if (!physicalReturn)
                {
                    await Key(close, EngineKeyFunctions.TextSubmit);
                    return;
                }

                // Use the actual registered Return key for the first closure:
                // UIManager.OnKeyBindDown must not cancel the initiating close.
                var input = Client.ResolveDependency<IInputManager>();
                await Client.WaitPost(() => input.KeyDown(new KeyEventArgs(Keyboard.Key.Return,
                    false, false, false, false, false, 0)));
                await Client.WaitPost(() => input.KeyUp(new KeyEventArgs(Keyboard.Key.Return,
                    false, false, false, false, false, 0)));
            }
        }
        finally
        {
            await Client.WaitPost(() =>
            {
                Client.ResolveDependency<IInputManager>().ReleaseAllKeys();
                cfg.SetCVar(CVars.DisplayUIScale, oldScale);
                cfg.SetCVar(CVars.ResAutoScaleEnabled, oldAuto);
                cfg.SetCVar(CVars.LocCultureName, oldCulture);
            });
        }

        EntityCoordinates At(int x, int y) => new(MapData.Grid.Owner, new Vector2(x + 0.5f, y + 0.5f));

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

    private static Button FindButton(Control control, string key) =>
        Descendants(control).OfType<Button>().Single(button =>
            button.VisibleInTree && button.Text == Loc.GetString(key));

    private static IEnumerable<Control> Descendants(Control root)
    {
        foreach (var child in root.Children)
        {
            yield return child;
            foreach (var nested in Descendants(child))
                yield return nested;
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
