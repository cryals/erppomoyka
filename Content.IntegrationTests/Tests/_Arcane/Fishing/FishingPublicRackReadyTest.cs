#nullable enable
using System.Linq;
using System.Reflection;
using Content.Arcane.Client.Fishing.Logistics;
using Content.Arcane.Client.Fishing.Workbench;
using Content.Arcane.Server.Fishing.Logistics;
using Content.Arcane.Server.Fishing.Workbench;
using Content.Arcane.Shared.Bitrunning.Components;
using Content.Arcane.Shared.Fishing;
using Content.Arcane.Shared.Fishing.Logistics;
using Content.Client.Guidebook.Controls;
using Content.Client.Lathe.UI;
using Content.Client.NetworkConfigurator;
using Content.Client.UserInterface.Controls;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Power.Components;
using Content.Server.Power.EntitySystems;
using Content.Shared.Atmos;
using Content.Shared.DeviceLinking;
using Content.Shared.DeviceNetwork;
using Content.Shared.Hands;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Input;
using Content.Shared.Interaction.Events;
using Content.Shared.Lathe;
using Content.Shared.Materials;
using Content.Shared.Materials.OreSilo;
using Content.Shared.Verbs;
using Robust.Client.Input;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Containers;
using Robust.Shared.ContentPack;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.Input;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.IntegrationTests.Tests._Arcane.Fishing;

/// <summary>
/// Real station prototype IDs on actual powered maps. The Ready opt-in is a private combined
/// acceptance layer: owner capability remains round-local; a serialized item without it stays sealed.
/// </summary>
[TestOf(typeof(FishingDepotSystem))]
public sealed class FishingPublicRackReadyTest : InteractionTest
{
    protected override string PlayerPrototype => "MobHuman";
    private const FishingDepotUiKey Key = FishingDepotUiKey.Workbench;
    private static readonly (FishingRigSlot Slot, string Proto, string Container)[] Parts =
    [
        (FishingRigSlot.Body, "ArcaneFishingBodyWood", "fishing-body"),
        (FishingRigSlot.Reel, "ArcaneFishingTackleReelOpenSpin", "fishing-reel"),
        (FishingRigSlot.Line, "ArcaneFishingTackleLineMono", "fishing-line"),
        (FishingRigSlot.Terminal, "ArcaneFishingTackleHookBarbed", "fishing-terminal"),
        (FishingRigSlot.Float, "ArcaneFishingTackleFloatPear", "fishing-float"),
    ];

    private sealed record Station(EntityUid Map, MapId Id, EntityUid Grid, EntityUid Bench, EntityUid Rack);
    private sealed record Rig(EntityUid Item, string Identity, Dictionary<FishingRigSlot, EntityUid> Parts);
    private FishingDepotSystem Depot => Server.System<FishingDepotSystem>();
    private SharedContainerSystem Containers => Server.System<SharedContainerSystem>();

    [TestCase(false)]
    [TestCase(true)]
    public async Task PhysicalRackKeepsUsefulEmptyStatePaddedTooltipAndKeyboardSelection(bool compact)
    {
        const string name = "Рыболовная удочка с необычайно длинным проверочным названием для проверки отступов и читаемости";
        var oldScale = 0f;
        var oldAuto = true;
        var oldCulture = "";
        Station station = null!;
        NetEntity netRack = default;
        await Client.WaitAssertion(() =>
        {
            oldScale = Client.CfgMan.GetCVar(Robust.Shared.CVars.DisplayUIScale);
            oldAuto = Client.CfgMan.GetCVar(Robust.Shared.CVars.ResAutoScaleEnabled);
            oldCulture = Client.CfgMan.GetCVar(Robust.Shared.CVars.LocCultureName);
        });

        try
        {
            await Client.WaitAssertion(() =>
            {
                var pixels = UiMan.RootControl.Window.RenderTarget.Size;
                Client.CfgMan.SetCVar(Robust.Shared.CVars.ResAutoScaleEnabled, false);
                // Same logical compact viewport used by the existing high-scale workstation test.
                // This headless native layout check is not an operating-system screenshot.
                Client.CfgMan.SetCVar(Robust.Shared.CVars.DisplayUIScale,
                    compact ? Math.Max(pixels.X / 658f, pixels.Y / 354f) : 1f);
                Client.CfgMan.SetCVar(Robust.Shared.CVars.LocCultureName, "ru-RU");
                Assert.That(Client.ResolveDependency<Robust.Shared.Localization.ILocalizationManager>().DefaultCulture!.Name,
                    Is.EqualTo("ru-RU"));
            });
            await RunTicks(8);
            await Server.WaitAssertion(() =>
            {
                station = SpawnStation(MapData.MapUid, MapData.MapId, MapData.Grid);
                netRack = SEntMan.GetNetEntity(station.Rack);
            });
            await WaitForPower(station.Bench);
            await Activate(netRack, awaitDoAfters: false);
            await RunTicks(20);
            await Pair.RunUntilSynced();
            await Server.WaitAssertion(() => Assert.That(SUiSys.IsUiOpen(station.Rack, FishingRackUiKey.Key, SPlayer), Is.True));

            OptionButton category = null!;
            await Client.WaitAssertion(() =>
            {
                var window = GetWindow<FishingRackWindow>();
                Assert.That(window.CurrentSnapshot, Is.Not.Null);
                Assert.That(window.CurrentSnapshot!.Used, Is.Zero);
                var rows = GetControlFromField<BoxContainer>("_rows", window);
                var empty = rows.Children.OfType<RichTextLabel>().Single();
                Assert.That(empty.GetMessage(), Does.Contain(Loc.GetString("arcane-fishing-rack-empty-storage")));
                Assert.That(empty.Margin, Is.EqualTo(new Thickness(6, 4)));

                foreach (var button in new[] { window.CloseWindow, window.PutHeld, window.TakeSelected })
                {
                    Assert.That(button.VisibleInTree, Is.True);
                    Assert.That(button.Size.Y, Is.GreaterThan(0));
                    Assert.That(button.GlobalPosition.Y + button.Height,
                        Is.LessThanOrEqualTo(window.ContentsContainer.GlobalPosition.Y + window.ContentsContainer.Height + 1));
                    CheckNaturalLabel(button.Label);
                }

                category = GetControlFromField<OptionButton>("_category", window);
                category.GrabKeyboardFocus();
            });
            // The longest Russian category is the previous value from All. This is native
            // keyboard filter activation, not mutation of the private filter field.
            await ClickControl(category, EngineKeyFunctions.TextCursorUp);
            await Client.WaitAssertion(() =>
            {
                var label = category.Children.OfType<BoxContainer>().Single().Children.OfType<Label>().Single();
                Assert.That(category.SelectedId, Is.EqualTo(category.ItemCount - 1));
                Assert.That(label.Text, Is.EqualTo(category.Prefix + (category.PrefixMargin ? " " : "") +
                    Loc.GetString("arcane-fishing-rack-accessory")));
                CheckNaturalLabel(label);
            });
            await ClickControl(category, EngineKeyFunctions.TextCursorDown);

            // One real station stock UID. Name it as a player might; no fabricated UI rows.
            await Server.WaitAssertion(() =>
            {
                var rod = SSpawnAtPosition("ArcaneFishingRig", At(station.Grid, 0, 0));
                Server.System<MetaDataSystem>().SetEntityName(rod, name);
                Assert.That(HandSys.TryPickupAnyHand(SPlayer, rod, animate: false), Is.True);
                Assert.That(Depot.TryDeposit(SPlayer, station.Rack, rod), Is.EqualTo(FishingDepotResult.Success));
            });
            await RunTicks(20);
            await Pair.RunUntilSynced();

            ContainerButton row = null!;
            await Client.WaitAssertion(() =>
            {
                var window = GetWindow<FishingRackWindow>();
                Assert.That(window.CurrentSnapshot!.Used, Is.EqualTo(1));
                var search = GetControlFromField<LineEdit>("_search", window);
                search.GrabKeyboardFocus();
                search.InsertAtCursor("нет такого предмета 19327");
                var rows = GetControlFromField<BoxContainer>("_rows", window);
                Assert.That(rows.Children.OfType<RichTextLabel>().Single().GetMessage(),
                    Does.Contain(Loc.GetString("arcane-fishing-rack-empty")));
                search.SetText(name, invokeEvent: true);
                row = rows.Children.OfType<ContainerButton>().Single();
                Assert.That(row.VisibleInTree, Is.True);
                Assert.That(row.ToolTip, Does.Contain(name));
                Assert.That(row.TooltipSupplier, Is.Not.Null);
                var root = row.Root!;
                var tooltip = row.TooltipSupplier!(row);
                Assert.That(tooltip, Is.Not.Null);
                root.PopupRoot.AddChild(tooltip!);
                try
                {
                    Tooltips.PositionTooltip(root.Size, root.Size - new Vector2(1), tooltip!);
                    var text = tooltip!.Children.OfType<RichTextLabel>().Single();
                    Assert.That(text.GetMessage(), Does.Contain(name));
                    Assert.That(text.Margin, Is.EqualTo(new Thickness(8, 6)));
                    Assert.That(tooltip.DesiredSize.X, Is.LessThanOrEqualTo(Math.Min(240f, root.Size.X - 8f)));
                    Assert.That(tooltip.DesiredSize.Y, Is.LessThanOrEqualTo(root.Height));
                    Assert.That(text.DesiredSize.Y, Is.GreaterThan(40), "The complete Russian name must wrap.");
                }
                finally
                {
                    root.PopupRoot.RemoveChild(tooltip!);
                    tooltip!.Dispose();
                }
                row.GrabKeyboardFocus();
            });
            await ClickControl(row, EngineKeyFunctions.TextSubmit);
            await Client.WaitAssertion(() =>
            {
                var window = GetWindow<FishingRackWindow>();
                Assert.That(row.HasKeyboardFocus(), Is.True);
                Assert.That(GetControlFromField<RichTextLabel>("_selection", window).GetMessage(), Does.Contain(name));
                Assert.That(window.TakeSelected.Disabled, Is.False);
            });
            await CloseBui(FishingRackUiKey.Key, netRack);
        }
        finally
        {
            if (station != null)
                await Server.WaitPost(() => SUiSys.CloseUi(station.Rack, FishingRackUiKey.Key, SPlayer));
            await Client.WaitPost(() =>
            {
                Client.CfgMan.SetCVar(Robust.Shared.CVars.DisplayUIScale, oldScale);
                Client.CfgMan.SetCVar(Robust.Shared.CVars.ResAutoScaleEnabled, oldAuto);
                Client.CfgMan.SetCVar(Robust.Shared.CVars.LocCultureName, oldCulture);
            });
        }

        static void CheckNaturalLabel(Label label)
        {
            var allocated = label.Size.X;
            // Native actual arranged width versus natural label measure, not a mockup estimate.
            label.Measure(Vector2Helpers.Infinity);
            Assert.That(allocated + 1, Is.GreaterThanOrEqualTo(label.DesiredSize.X),
                $"Label '{label.Text}' should not be cut off.");
        }
    }

    [TestCase(1f, "en-US")]
    [TestCase(1.75f, "ru-RU")]
    public async Task RackKeyboardTakeLeavesOccupiedActiveHandUnchangedAndConfiguredSwapReturnsSameUid(float scale, string culture)
    {
        const string takenName = "Проверочная удочка из стойки";
        const string blockerName = "Предмет в исходной активной руке";
        Station station = null!;
        EntityUid taken = default, blocker = default;
        NetEntity netRack = default, netTaken = default;
        string? activeHand = null, otherHand = null;
        var oldScale = 0f;
        var oldAuto = true;
        var oldCulture = "";
        var oldModified = false;
        KeyBindingRegistration[]? previousBindings = null;
        try
        {
            await Client.WaitAssertion(() =>
            {
                oldScale = Client.CfgMan.GetCVar(Robust.Shared.CVars.DisplayUIScale);
                oldAuto = Client.CfgMan.GetCVar(Robust.Shared.CVars.ResAutoScaleEnabled);
                oldCulture = Client.CfgMan.GetCVar(Robust.Shared.CVars.LocCultureName);
                Client.CfgMan.SetCVar(Robust.Shared.CVars.ResAutoScaleEnabled, false);
                Client.CfgMan.SetCVar(Robust.Shared.CVars.DisplayUIScale, scale);
                Client.CfgMan.SetCVar(Robust.Shared.CVars.LocCultureName, culture);

                // Exercise a configured nondefault physical key. Restore the exact
                // previous native binding state; do not assume SwapHands is X.
                var input = Client.ResolveDependency<IInputManager>();
                Assert.That(input.AllBindings.Any(binding => binding.BaseKey is Keyboard.Key.F14 or Keyboard.Key.F15), Is.False);
                oldModified = input.IsKeyFunctionModified(ContentKeyFunctions.SwapHands);
                previousBindings = input.GetKeyBindings(ContentKeyFunctions.SwapHands).Select(SaveBinding).ToArray();
                foreach (var binding in input.GetKeyBindings(ContentKeyFunctions.SwapHands).ToArray())
                    input.RemoveBinding(binding);
                input.RegisterBinding(new KeyBindingRegistration
                {
                    Function = ContentKeyFunctions.SwapHands,
                    Type = KeyBindingType.State,
                    BaseKey = Keyboard.Key.F14,
                    CanFocus = false,
                });
                Assert.That(input.TryGetKeyBinding(ContentKeyFunctions.SwapHands, out var swap), Is.True);
                Assert.That(swap!.BaseKey, Is.EqualTo(Keyboard.Key.F14));
                Assert.That(swap.CanFocus, Is.False);
            });
            await RunTicks(8);
            await Server.WaitAssertion(() =>
            {
                station = SpawnStation(MapData.MapUid, MapData.MapId, MapData.Grid);
                netRack = SEntMan.GetNetEntity(station.Rack);
                taken = SSpawnAtPosition("ArcaneFishingRig", At(station.Grid, 0, 0));
                Server.System<MetaDataSystem>().SetEntityName(taken, takenName);
                netTaken = SEntMan.GetNetEntity(taken);
                Assert.That(HandSys.TryPickupAnyHand(SPlayer, taken, animate: false), Is.True);
                Assert.That(Depot.TryDeposit(SPlayer, station.Rack, taken), Is.EqualTo(FishingDepotResult.Success));

                blocker = SSpawnAtPosition("ArcaneFishingBodyWood", At(station.Grid, 0, 0));
                Server.System<MetaDataSystem>().SetEntityName(blocker, blockerName);
                Assert.That(HandSys.TryPickupAnyHand(SPlayer, blocker, animate: false), Is.True);
                Assert.That(HandSys.TryGetActiveItem(SPlayer, out var active) && active == blocker, Is.True);
                Assert.That(HandSys.IsHolding(SPlayer, blocker, out activeHand), Is.True);
                Assert.That(HandSys.TryGetEmptyHand(SPlayer, out otherHand), Is.True);
                Assert.That(otherHand, Is.Not.EqualTo(activeHand));
            });
            await WaitForPower(station.Bench);
            await Activate(netRack, awaitDoAfters: false);
            await Sync();

            ContainerButton row = null!;
            await Client.WaitAssertion(() =>
            {
                var window = GetWindow<FishingRackWindow>();
                Assert.That(window.UIScale, Is.EqualTo(scale).Within(0.001f));
                Assert.That(window.CurrentSnapshot!.Rows.Select(item => item.Item), Is.EqualTo(new[] { netTaken }));
                Assert.That(ControlsUnder(VisibleNamed<ContainerButton>(window, "RackActiveHand")).OfType<RichTextLabel>().Single().GetMessage(), Does.Contain(blockerName));
                Assert.That(UiMan.KeyboardFocused, Is.SameAs(ControlsUnder(window).OfType<LineEdit>().Single(control => control.VisibleInTree)));
                row = VisibleNamed<ContainerButton>(window, "RackStockRow0");
            });

            // Physical Tab/Return through InputManager and normal UI routing,
            // not direct control event dispatch or server TakeRackStock calls.
            await TabTo(() => row);
            await Press(Keyboard.Key.Return);
            await Client.WaitAssertion(() =>
            {
                var window = GetWindow<FishingRackWindow>();
                Assert.That(VisibleNamed<RichTextLabel>(window, "RackSelection").GetMessage(), Does.Contain(takenName));
                Assert.That(window.TakeSelected.Disabled, Is.False);
            });
            await TabTo(() => GetWindow<FishingRackWindow>().TakeSelected);
            await Press(Keyboard.Key.Return);
            await Sync();
            await Server.WaitAssertion(() =>
            {
                Assert.That(HandSys.IsHolding(SPlayer, taken, out var delivered), Is.True);
                Assert.That(delivered, Is.EqualTo(otherHand));
                Assert.That(HandSys.IsHolding(SPlayer, blocker, out var stillHeld), Is.True);
                Assert.That(stillHeld, Is.EqualTo(activeHand));
                Assert.That(HandSys.TryGetActiveItem(SPlayer, out var active) && active == blocker, Is.True);
                Assert.That(Containers.GetContainer(station.Rack, FishingDepotSystem.RodsContainer).ContainedEntities, Is.Empty);
            });
            await Client.WaitAssertion(() =>
            {
                var window = GetWindow<FishingRackWindow>();
                Assert.That(window.LastFeedback, Is.EqualTo(FishingRackUiFeedback.Taken));
                Assert.That(window.CurrentSnapshot!.Used, Is.Zero);
                // The exact receipt names the removed row, its real destination at pickup,
                // and the configured binding. It must not pretend the active hand changed.
                var feedback = VisibleNamed<RichTextLabel>(window, "RackFeedback");
                Assert.That(feedback.GetMessage(), Does.Contain(Loc.GetString("arcane-fishing-rack-taken-other",
                    ("name", takenName), ("key", "F14"))));
                Assert.That(feedback.VisibleInTree && feedback.Width > 0 && feedback.Height > 0, Is.True);
                Assert.That(ControlsUnder(VisibleNamed<ContainerButton>(window, "RackActiveHand")).OfType<RichTextLabel>().Single().GetMessage(), Does.Contain(blockerName));
                Assert.That(window.PutHeld.Disabled, Is.False);
            });

            // Current normal non-CanFocus gameplay binding is suppressed by the
            // native UI manager while a keyboard-focused rack control is active.
            await TabTo(() => GetWindow<FishingRackWindow>().PutHeld);
            await Press(Keyboard.Key.F14);
            await Sync();
            await Server.WaitAssertion(() =>
                Assert.That(HandSys.TryGetActiveItem(SPlayer, out var active) && active == blocker, Is.True));
            await Client.WaitAssertion(() =>
            {
                var window = GetWindow<FishingRackWindow>();
                Assert.That(UiMan.KeyboardFocused, Is.SameAs(window.PutHeld));
                Assert.That(ControlsUnder(VisibleNamed<ContainerButton>(window, "RackActiveHand")).OfType<RichTextLabel>().Single().GetMessage(), Does.Contain(blockerName));
            });

            // The same live receipt follows a rebind, without touching hands or focus.
            await Client.WaitAssertion(() =>
            {
                var input = Client.ResolveDependency<IInputManager>();
                foreach (var binding in input.GetKeyBindings(ContentKeyFunctions.SwapHands).ToArray())
                    input.RemoveBinding(binding);
                var window = GetWindow<FishingRackWindow>();
                Assert.That(VisibleNamed<RichTextLabel>(window, "RackFeedback").GetMessage(),
                    Does.Contain(Loc.GetString("arcane-fishing-rack-taken-other-unbound", ("name", takenName))));
                input.RegisterBinding(new KeyBindingRegistration
                {
                    Function = ContentKeyFunctions.SwapHands, Type = KeyBindingType.State,
                    BaseKey = Keyboard.Key.F15, CanFocus = false,
                });
                Assert.That(VisibleNamed<RichTextLabel>(window, "RackFeedback").GetMessage(),
                    Does.Contain(Loc.GetString("arcane-fishing-rack-taken-other", ("name", takenName), ("key", "F15"))));
                Assert.That(UiMan.KeyboardFocused, Is.SameAs(window.PutHeld));
            });
            await Server.WaitAssertion(() =>
                Assert.That(HandSys.TryGetActiveItem(SPlayer, out var active) && active == blocker, Is.True));

            // Use the advertised keyboard-safe route: explicit close, new physical key,
            // then reopen the native rack. No automatic swaps or special hand command.
            await TabTo(() => GetWindow<FishingRackWindow>().CloseWindow);
            await Press(Keyboard.Key.Return);
            await Sync();
            await Server.WaitAssertion(() => Assert.That(SUiSys.IsUiOpen(station.Rack, FishingRackUiKey.Key, SPlayer), Is.False));
            await Client.WaitAssertion(() =>
            {
                Assert.That(TryFindWindow<FishingRackWindow>(out _), Is.False);
                Assert.That(UiMan.KeyboardFocused, Is.Null);
                Assert.That(UiMan.ControlFocused, Is.Null);
            });

            await Press(Keyboard.Key.F15);
            await Sync();
            await Server.WaitAssertion(() =>
            {
                Assert.That(HandSys.TryGetActiveItem(SPlayer, out var active) && active == taken, Is.True);
                Assert.That(HandSys.IsHolding(SPlayer, blocker, out var held), Is.True);
                Assert.That(held, Is.EqualTo(activeHand));
            });

            // Native world activation is the BUI setup step, not a claim that
            // a blind player can independently target the rack in the world.
            await Activate(netRack, awaitDoAfters: false);
            await Sync();
            await Client.WaitAssertion(() =>
            {
                var window = GetWindow<FishingRackWindow>();
                Assert.That(ControlsUnder(VisibleNamed<ContainerButton>(window, "RackActiveHand")).OfType<RichTextLabel>().Single().GetMessage(), Does.Contain(takenName));
                Assert.That(window.PutHeld.Disabled, Is.False);
            });
            await TabTo(() => GetWindow<FishingRackWindow>().PutHeld);
            await Press(Keyboard.Key.Return);
            await Sync();
            await Server.WaitAssertion(() =>
            {
                Assert.That(Containers.GetContainer(station.Rack, FishingDepotSystem.RodsContainer).ContainedEntities,
                    Is.EqualTo(new[] { taken }));
                Assert.That(Containers.GetContainer(station.Rack, FishingDepotSystem.StockContainer).ContainedEntities, Is.Empty);
                Assert.That(HandSys.IsHolding(SPlayer, taken), Is.False);
                Assert.That(HandSys.IsHolding(SPlayer, blocker, out var held), Is.True);
                Assert.That(held, Is.EqualTo(activeHand));
                Assert.That(CountProto(station.Map, "ArcaneFishingRig"), Is.EqualTo(1));
            });
            await Client.WaitAssertion(() =>
            {
                var window = GetWindow<FishingRackWindow>();
                Assert.That(window.LastFeedback, Is.EqualTo(FishingRackUiFeedback.Deposited));
                Assert.That(window.CurrentSnapshot!.Rows.Select(item => item.Item), Is.EqualTo(new[] { netTaken }));
                Assert.That(window.PutHeld.Disabled, Is.True);
                Assert.That(VisibleNamed<RichTextLabel>(window, "RackFeedback").GetMessage(), Does.Not.Contain(takenName));
                row = VisibleNamed<ContainerButton>(window, "RackStockRow0");
            });

            // With the now active hand empty, the very same row returns there. Prove the
            // separate success destination (and that previous other-hand advice is gone).
            await TabTo(() => row);
            await Press(Keyboard.Key.Return);
            await TabTo(() => GetWindow<FishingRackWindow>().TakeSelected);
            await Press(Keyboard.Key.Return);
            await Sync();
            await Server.WaitAssertion(() =>
            {
                Assert.That(HandSys.GetActiveItem(SPlayer), Is.EqualTo(taken));
                Assert.That(HandSys.IsHolding(SPlayer, taken, out var delivered), Is.True);
                Assert.That(delivered, Is.EqualTo(otherHand));
                Assert.That(HandSys.IsHolding(SPlayer, blocker, out var held), Is.True);
                Assert.That(held, Is.EqualTo(activeHand));
            });
            await Client.WaitAssertion(() =>
            {
                var window = GetWindow<FishingRackWindow>();
                Assert.That(window.LastFeedback, Is.EqualTo(FishingRackUiFeedback.Taken));
                Assert.That(VisibleNamed<RichTextLabel>(window, "RackFeedback").GetMessage(),
                    Does.Contain(Loc.GetString("arcane-fishing-rack-taken-active", ("name", takenName))).And.Not.Contain("F15"));
                Assert.That(ControlsUnder(VisibleNamed<ContainerButton>(window, "RackActiveHand")).OfType<RichTextLabel>().Single().GetMessage(), Does.Contain(takenName));
            });
            await TabTo(() => GetWindow<FishingRackWindow>().PutHeld);
            await Press(Keyboard.Key.Return);
            await Sync();
            await Server.WaitAssertion(() =>
            {
                Assert.That(Containers.GetContainer(station.Rack, FishingDepotSystem.RodsContainer).ContainedEntities,
                    Is.EqualTo(new[] { taken }));
                Assert.That(HandSys.IsHolding(SPlayer, taken), Is.False);
                Assert.That(CountProto(station.Map, "ArcaneFishingRig"), Is.EqualTo(1));
            });
        }
        finally
        {
            if (station != null)
                await Server.WaitPost(() => SUiSys.CloseUi(station.Rack, FishingRackUiKey.Key, SPlayer));
            await Server.WaitPost(() =>
            {
                if (blocker != default && !SEntMan.Deleted(blocker) && HandSys.IsHolding(SPlayer, blocker))
                    HandSys.TryDrop(SPlayer, blocker);
                if (taken != default && !SEntMan.Deleted(taken) && HandSys.IsHolding(SPlayer, taken))
                    HandSys.TryDrop(SPlayer, taken);
            });
            await Client.WaitPost(() =>
            {
                var input = Client.ResolveDependency<IInputManager>();
                input.ReleaseAllKeys();
                if (previousBindings != null)
                {
                    if (!oldModified)
                        input.ResetBindingsFor(ContentKeyFunctions.SwapHands);
                    else
                    {
                        foreach (var binding in input.GetKeyBindings(ContentKeyFunctions.SwapHands).ToArray())
                            input.RemoveBinding(binding);
                        foreach (var binding in previousBindings)
                            input.RegisterBinding(binding);
                    }
                }
                Client.CfgMan.SetCVar(Robust.Shared.CVars.LocCultureName, oldCulture);
                Client.CfgMan.SetCVar(Robust.Shared.CVars.ResAutoScaleEnabled, oldAuto);
                Client.CfgMan.SetCVar(Robust.Shared.CVars.DisplayUIScale, oldScale);
            });
        }

        async Task Sync()
        {
            await RunTicks(20);
            await Pair.RunUntilSynced();
        }

        async Task Press(Keyboard.Key key)
        {
            await Client.WaitPost(() => Client.ResolveDependency<IInputManager>()
                .KeyDown(new KeyEventArgs(key, false, false, false, false, false, 0)));
            await RunTicks(1);
            await Client.WaitPost(() => Client.ResolveDependency<IInputManager>()
                .KeyUp(new KeyEventArgs(key, false, false, false, false, false, 0)));
            await RunTicks(1);
        }

        async Task TabTo(Func<Control> find)
        {
            for (var i = 0; i < 20; i++)
            {
                var matched = false;
                await Client.WaitAssertion(() =>
                {
                    var target = find();
                    Assert.That(target.VisibleInTree && target.CanKeyboardFocus, Is.True);
                    matched = ReferenceEquals(UiMan.KeyboardFocused, target);
                });
                if (matched)
                    return;
                await Press(Keyboard.Key.Tab);
            }
            Assert.Fail("Native Tab navigation did not reach the requested rack control.");
        }

        static KeyBindingRegistration SaveBinding(IKeyBinding binding) => new()
        {
            Function = binding.Function,
            Type = binding.BindingType,
            BaseKey = binding.BaseKey,
            Mod1 = binding.Mod1,
            Mod2 = binding.Mod2,
            Mod3 = binding.Mod3,
            Priority = binding.Priority,
            CanFocus = binding.CanFocus,
            CanRepeat = binding.CanRepeat,
            AllowSubCombs = binding.AllowSubCombs,
            CommandWhenUIFocused = binding.CommandWhenUIFocused,
        };
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task StationHelpOpensTheSameArticleFromAssemblyRecipesAndPhysicalRack(bool compact)
    {
        const string guideId = "ArcaneFishingLoadingRack";
        var oldScale = 0f;
        var oldAuto = true;
        await Client.WaitAssertion(() =>
        {
            oldScale = Client.CfgMan.GetCVar(Robust.Shared.CVars.DisplayUIScale);
            oldAuto = Client.CfgMan.GetCVar(Robust.Shared.CVars.ResAutoScaleEnabled);
        });
        try
        {
            await Client.WaitAssertion(() =>
            {
                var pixels = UiMan.RootControl.Window.RenderTarget.Size;
                Assert.That(pixels.X > 0 && pixels.Y > 0, Is.True);
                Client.CfgMan.SetCVar(Robust.Shared.CVars.ResAutoScaleEnabled, false);
                Client.CfgMan.SetCVar(Robust.Shared.CVars.DisplayUIScale, compact
                    ? Math.Max(pixels.X / 658f, pixels.Y / 354f) : 1f);
            });
            await RunTicks(8);
            Station station = null!;
            NetEntity netBench = default, netRack = default;
            await Server.WaitAssertion(() =>
            {
                station = SpawnStation(MapData.MapUid, MapData.MapId, MapData.Grid);
                netBench = SEntMan.GetNetEntity(station.Bench);
                netRack = SEntMan.GetNetEntity(station.Rack);
            });
            await WaitForPower(station.Bench);
            await OpenActualAssembly(station);

            await KeyboardHelp<FishingDepotWindow>();

            await ClickAssemblyButton("fishing-depot-tab-recipes");
            await ClickAssemblyButton("fishing-depot-open-recipes");
            await RunTicks(20);
            await Pair.RunUntilSynced();
            await Server.WaitAssertion(() => Assert.That(SUiSys.IsUiOpen(station.Bench, LatheUiKey.Key, SPlayer), Is.True));
            await ClickHelp<LatheMenu>();
            await CloseBui(LatheUiKey.Key, netBench);
            await CloseBui(Key, netBench);

            await Activate(netRack, awaitDoAfters: false);
            await RunTicks(20);
            await Pair.RunUntilSynced();
            await Server.WaitAssertion(() => Assert.That(SUiSys.IsUiOpen(station.Rack, FishingRackUiKey.Key, SPlayer), Is.True));
            await KeyboardHelp<FishingRackWindow>();
            await CloseBui(FishingRackUiKey.Key, netRack);

        }
        finally
        {
            await Client.WaitPost(() =>
            {
                Client.CfgMan.SetCVar(Robust.Shared.CVars.DisplayUIScale, oldScale);
                Client.CfgMan.SetCVar(Robust.Shared.CVars.ResAutoScaleEnabled, oldAuto);
            });
        }

        TextureButton ExpectHelp(FancyWindow window)
        {
            Assert.That(window.HelpGuidebookIds?.Select(x => x.Id), Is.EqualTo(new[] { guideId }));
            Assert.That(window.HelpButton.VisibleInTree && !window.HelpButton.Disabled, Is.True);
            Assert.That(TryFindWindow<GuidebookWindow>(out _), Is.False, "Opening a workstation is not a request for help.");
            return window.HelpButton;
        }

        async Task KeyboardHelp<T>() where T : FancyWindow
        {
            // Start from the real window's initial focus, never assign focus to the help target.
            var seen = new HashSet<Control>();
            TextureButton keyboardHelp = null!;
            await Client.WaitAssertion(() => keyboardHelp = ExpectHelp(GetWindow<T>()));
            while (true)
            {
                Control focus = null!;
                await Client.WaitAssertion(() =>
                {
                    focus = UiMan.KeyboardFocused!;
                    Assert.That(focus, Is.Not.Null);
                    Assert.That(focus.VisibleInTree, Is.True);
                    Assert.That(seen.Add(focus), Is.True, "Reverse tab cycled without reaching the real help button.");
                });
                if (focus == keyboardHelp)
                    break;
                await ClickControl(focus, EngineKeyFunctions.GuiTabNavigatePrev);
            }
            await ClickControl(keyboardHelp, EngineKeyFunctions.TextSubmit);
            await CheckArticleAndClose(keyboardHelp);
        }

        async Task ClickHelp<T>() where T : FancyWindow
        {
            TextureButton help = null!;
            await Client.WaitAssertion(() => help = ExpectHelp(GetWindow<T>()));
            await ClickVisible(help);
            await CheckArticleAndClose();
        }

        async Task ClickAssemblyButton(string label)
        {
            Button button = null!;
            await Client.WaitAssertion(() =>
            {
                var text = Loc.GetString(label);
                button = Descend(GetWindow<FishingDepotWindow>()).OfType<Button>().Single(x =>
                    x.VisibleInTree && !x.Disabled && x.Text == text);
            });
            await ClickVisible(button);
        }

        async Task ClickVisible(Control control)
        {
            await Client.WaitAssertion(() =>
            {
                var center = control.GlobalPixelPosition + control.PixelSize / 2;
                Assert.That(control.Window, Is.Not.Null);
                var pixels = control.Window!.RenderTarget.Size;
                Assert.That(center.X >= 0 && center.X < pixels.X && center.Y >= 0 && center.Y < pixels.Y, Is.True);
                var hit = UiMan.MouseGetControl(new ScreenCoordinates(center, control.Window.Id));
                // ClickControl dispatches directly. First prove an actual mouse hit routes to this button.
                for (; hit != null && hit != control; hit = hit.Parent)
                    Assert.That(hit.MouseFilter, Is.Not.EqualTo(Control.MouseFilterMode.Stop),
                        "An unrelated or input-consuming child covered this control.");
                Assert.That(hit, Is.SameAs(control));
            });
            await ClickControl(control);
        }

        async Task CheckArticleAndClose(Control? returnFocus = null)
        {
            await RunTicks(3);
            ScrollContainer scroll = null!;
            TextureButton close = null!;
            await Client.WaitAssertion(() =>
            {
                // Real GuidebookSystem and controller, not a synthetic GuidebookWindow or command.
                var guide = GetWindow<GuidebookWindow>();
                Assert.That(guide.Selected?.Id, Is.EqualTo(guideId));
                Assert.That(guide.FindControl<Control>("WorkspaceToolbar").VisibleInTree, Is.False,
                    "Station leaf help must stay isolated from the full saved guide workspace.");
                var entry = Descend(guide).Single(x => x.Name == "EntryContainer");
                var body = Descend(entry).ToArray();
                Assert.That(body.OfType<GuidebookError>(), Is.Empty);
                Assert.That(body.OfType<Label>().Any(x => x.Text is
                    "Fishing tackle stock" or "Хранилище рыболовных снастей"), Is.True);
                var origin = guide.GlobalPixelPosition;
                var corner = origin + guide.PixelSize;
                var pixels = UiMan.RootControl.Window.RenderTarget.Size;
                Assert.That(origin.X >= 0 && origin.Y >= 0 && corner.X <= pixels.X + 1 && corner.Y <= pixels.Y + 1,
                    Is.True, "The complete context window must fit without moving it manually.");
                scroll = guide.FindControl<ScrollContainer>("Scroll");
                close = guide.FindControl<TextureButton>("CloseButton");
                Assert.That(UiMan.KeyboardFocused, Is.SameAs(scroll));
                Assert.That(scroll.Height, Is.GreaterThan(60f));
            });
            await ClickControl(scroll, EngineKeyFunctions.TextCursorDown);
            await Client.WaitAssertion(() => Assert.That(scroll.VScrollTarget, Is.GreaterThan(0f)));
            if (returnFocus == null)
            {
                await ClickVisible(close);
            }
            else
            {
                await ClickControl(scroll, EngineKeyFunctions.GuiTabNavigateNext);
                await Client.WaitAssertion(() => Assert.That(UiMan.KeyboardFocused, Is.SameAs(close)));
                await ClickControl(close, EngineKeyFunctions.TextSubmit);
            }
            await Client.WaitAssertion(() =>
            {
                Assert.That(TryFindWindow<GuidebookWindow>(out _), Is.False);
                if (returnFocus != null)
                    Assert.That(UiMan.KeyboardFocused, Is.SameAs(returnFocus),
                        "Keyboard close must return to the exact original station help control.");
            });
        }

        static IEnumerable<Control> Descend(Control control)
        {
            foreach (var child in control.Children)
            {
                yield return child;
                foreach (var nested in Descend(child))
                    yield return nested;
            }
        }
    }

    [TestCase(1f, "en-US")]
    [TestCase(1.75f, "ru-RU")]
    public async Task HeldMultitoolSwitchesTwoNamedRacksWithoutChangingLinkedMaterialStock(float scale, string culture)
    {
        const string rackAName = "native tackle rack Alpha";
        const string rackBName = "native tackle rack Bravo";
        Station station = null!;
        EntityUid rackB = default, silo = default, tool = default, rival = default;
        NetEntity netTool = default, netOriginalB = default;
        Rig originalA = null!, originalB = null!;
        var rivalSession = await Server.AddDummySession();
        var oldScale = 0f;
        var oldAuto = true;
        var oldCulture = "";
        await Client.WaitAssertion(() =>
        {
            oldScale = Client.CfgMan.GetCVar(Robust.Shared.CVars.DisplayUIScale);
            oldAuto = Client.CfgMan.GetCVar(Robust.Shared.CVars.ResAutoScaleEnabled);
            oldCulture = Client.CfgMan.GetCVar(Robust.Shared.CVars.LocCultureName);
        });
        try
        {
            await Client.WaitPost(() =>
            {
                Client.CfgMan.SetCVar(Robust.Shared.CVars.ResAutoScaleEnabled, false);
                Client.CfgMan.SetCVar(Robust.Shared.CVars.DisplayUIScale, scale);
                Client.CfgMan.SetCVar(Robust.Shared.CVars.LocCultureName, culture);
            });
            await RunTicks(8);
            await Server.WaitAssertion(() =>
            {
                station = SpawnStation(MapData.MapUid, MapData.MapId, MapData.Grid, linkRack: false);
                rackB = SSpawnAtPosition("ArcaneFishingTackleLoadingRack", At(station.Grid, 0, -1));
                silo = SSpawnAtPosition("MachineMaterialSilo", At(station.Grid, -1, 0));
                var metadata = Server.System<MetaDataSystem>();
                metadata.SetEntityName(station.Rack, rackAName);
                metadata.SetEntityName(rackB, rackBName);
                originalA = DepositOriginal(station, "physical Alpha rig");
                originalB = DepositOriginal(station with { Rack = rackB }, "physical Bravo rig");
                netOriginalB = SEntMan.GetNetEntity(originalB.Item);
                rival = SSpawnAtPosition("MobHuman", At(station.Grid, 1, 1));
                Server.PlayerMan.SetAttachedEntity(rivalSession, rival);
                tool = SSpawnAtPosition("Multitool", At(station.Grid, 0, 0));
                netTool = SEntMan.GetNetEntity(tool);
            });
            await WaitForPower(station.Bench);
            await WaitForPower(silo);
            await Server.WaitAssertion(() =>
            {
                var steel = SSpawnAtPosition("SheetSteel1", At(station.Grid, 0, 0));
                Assert.That(Server.System<SharedMaterialStorageSystem>().TryInsertMaterialEntity(SPlayer, steel, silo), Is.True);
                Assert.That(SUiSys.TryOpenUi(silo, OreSiloUiKey.Key, SPlayer), Is.True);
                SUiSys.RaiseUiMessage(silo, OreSiloUiKey.Key,
                    new ToggleOreSiloClientMessage(SEntMan.GetNetEntity(station.Bench)) { Actor = SPlayer });
                SUiSys.CloseUi(silo, OreSiloUiKey.Key, SPlayer);
            });
            await Pickup(netTool, deleteHeld: false);
            await Observe(FishingDepotResult.MissingLink, null, null);

            await ToggleThroughMultitool(station.Rack);
            await Observe(FishingDepotResult.Success, station.Rack, originalA);
            FishingDepotSnapshot beforeAmbiguity = null!;
            await Server.WaitAssertion(() => beforeAmbiguity = Depot.GetSnapshot(SPlayer, station.Bench));
            await ToggleThroughMultitool(rackB);
            // Exercise the non-dispatching final publish guard with an actual previously
            // authorized snapshot and an actual changed link. This is not a timed race injection.
            await Server.WaitAssertion(() => AssertRedacted(beforeAmbiguity));
            await Observe(FishingDepotResult.AmbiguousLink, null, null);
            await ToggleThroughMultitool(station.Rack);
            await Observe(FishingDepotResult.Success, rackB, originalB);

            // The real workbench row creates the owner's private draft; the rival sees
            // the same communal rod UID but not the owner's draft or selected rig.
            await OpenActualAssembly(station);
            Button row = null!;
            await Client.WaitAssertion(() =>
                row = ControlsUnder(GetWindow<FishingDepotWindow>()).OfType<FishingDepotBoardButton>()
                    .Single(button => button.VisibleInTree && button.Item == netOriginalB));
            await ClickControl(row);
            await WaitForDraft(station);
            await Server.WaitAssertion(() =>
            {
                var owner = Depot.GetSnapshot(SPlayer, station.Bench);
                var other = Depot.GetSnapshot(rival, station.Bench);
                Assert.That(owner.DraftId, Is.Not.Zero);
                Assert.That(owner.SelectedRig, Is.EqualTo(SEntMan.GetNetEntity(originalB.Item)));
                Assert.That(other.DraftId, Is.Zero);
                Assert.That(other.SelectedRig, Is.Null);
                Assert.That(other.Inventory.Single(entry => entry.Item == SEntMan.GetNetEntity(originalB.Item)).Availability,
                    Is.EqualTo(FishingDepotAvailability.ReservedElsewhere));
                AssertMaterials();
            });
            Button cancel = null!;
            await Client.WaitAssertion(() =>
            {
                var window = GetWindow<FishingDepotWindow>();
                Assert.That(VisibleNamed<RichTextLabel>(window, "FishingDepotStatus").GetMessage(), Does.Contain(rackBName));
                cancel = ControlsUnder(window).OfType<Button>().Single(button => button.VisibleInTree &&
                    button.Text == Loc.GetString("fishing-depot-cancel"));
            });
            await ClickControl(cancel);
            await RunTicks(20);
            await Server.WaitAssertion(() =>
            {
                Assert.That(Depot.GetSnapshot(SPlayer, station.Bench).DraftId, Is.Zero);
                SUiSys.CloseUi(station.Bench, Key, SPlayer);
            });
            await RunTicks(20);
            await ToggleThroughMultitool(rackB);
            await Observe(FishingDepotResult.MissingLink, null, null);
        }
        finally
        {
            await Server.WaitPost(() =>
            {
                if (station != null)
                    SUiSys.CloseUi(station.Bench, Key, SPlayer);
                if (tool != default)
                    SUiSys.CloseUi(tool, NetworkConfiguratorUiKey.Link, SPlayer);
                if (rivalSession.AttachedEntity == rival)
                    Server.PlayerMan.SetAttachedEntity(rivalSession, null);
            });
            await Client.WaitPost(() =>
            {
                Client.CfgMan.SetCVar(Robust.Shared.CVars.LocCultureName, oldCulture);
                Client.CfgMan.SetCVar(Robust.Shared.CVars.ResAutoScaleEnabled, oldAuto);
                Client.CfgMan.SetCVar(Robust.Shared.CVars.DisplayUIScale, oldScale);
            });
        }

        async Task ToggleThroughMultitool(EntityUid rack)
        {
            // The native configurator resets both pairing endpoints when its UI closes.
            // Re-select the bench with the actual held item for each operation.
            await RunTicks(40);
            await Server.WaitAssertion(() =>
                Assert.That(HandSys.GetActiveItem(SPlayer), Is.EqualTo(tool)));
            await Interact(station.Bench, At(station.Grid, 1, 0), awaitDoAfters: false);
            await Interact(rack, At(station.Grid, 0, rack == station.Rack ? 1 : -1), awaitDoAfters: false);
            await RunTicks(20);
            await Pair.RunUntilSynced();
            await Server.WaitAssertion(() =>
                Assert.That(SUiSys.IsUiOpen(tool, NetworkConfiguratorUiKey.Link, SPlayer), Is.True));
            Button source = null!, sink = null!, done = null!;
            await Client.WaitAssertion(() =>
            {
                var menu = GetWindow<NetworkConfiguratorLinkMenu>();
                Assert.That(menu.UIScale, Is.EqualTo(scale).Within(0.001f));
                source = ControlsUnder(menu).OfType<Button>()
                    .Single(button => button.VisibleInTree && button.Text == Loc.GetString("signal-port-name-fishing-tackle-depot-request"));
                sink = ControlsUnder(menu).OfType<Button>()
                    .Single(button => button.VisibleInTree && button.Text == Loc.GetString("signal-port-name-fishing-tackle-depot-stock"));
                Assert.That(source.VisibleInTree && !source.Disabled && sink.VisibleInTree && !sink.Disabled, Is.True);
            });
            await ClickControl(source);
            await ClickControl(sink);
            await RunTicks(20);
            await Pair.RunUntilSynced();
            await Client.WaitAssertion(() =>
                done = ControlsUnder(GetWindow<NetworkConfiguratorLinkMenu>()).OfType<Button>()
                    .Single(button => button.VisibleInTree && button.Text == Loc.GetString("signal-port-selector-menu-done")));
            await ClickControl(done);
            await RunTicks(20);
            await Pair.RunUntilSynced();
            await Server.WaitAssertion(() =>
                Assert.That(SUiSys.IsUiOpen(tool, NetworkConfiguratorUiKey.Link, SPlayer), Is.False));
        }

        async Task Observe(FishingDepotResult expected, EntityUid? rack, Rig? current)
        {
            await Server.WaitAssertion(() =>
            {
                AssertMaterials();
                foreach (var actor in new[] { SPlayer, rival })
                {
                    var snapshot = Depot.GetSnapshot(actor, station.Bench);
                    Assert.That(snapshot.Status, Is.EqualTo(expected));
                    Assert.That(snapshot.Depot, Is.EqualTo(rack is { } uid ? SEntMan.GetNetEntity(uid) : (NetEntity?) null));
                    var expectedName = rack == station.Rack ? rackAName : rack == rackB ? rackBName : null;
                    Assert.That(snapshot.DepotLiteralName, Is.EqualTo(expectedName));
                    Assert.That(snapshot.DepotPrototype, Is.EqualTo(rack.HasValue ? "ArcaneFishingTackleLoadingRack" : null));
                    Assert.That(snapshot.DraftId, Is.Zero);
                    Assert.That(snapshot.Inventory.Select(entry => entry.Item), Is.EquivalentTo(current == null
                        ? Array.Empty<NetEntity>()
                        : current.Parts.Values.Append(current.Item).Select(uid => SEntMan.GetNetEntity(uid))));
                }
                Assert.That(Containers.GetContainer(station.Rack, FishingDepotSystem.RodsContainer).ContainedEntities,
                    Is.EqualTo(new[] { originalA.Item }));
                Assert.That(Containers.GetContainer(rackB, FishingDepotSystem.RodsContainer).ContainedEntities,
                    Is.EqualTo(new[] { originalB.Item }));
                Assert.That(Containers.GetContainer(station.Rack, FishingDepotSystem.StockContainer).ContainedEntities,
                    Is.EquivalentTo(originalA.Parts.Values));
                Assert.That(Containers.GetContainer(rackB, FishingDepotSystem.StockContainer).ContainedEntities,
                    Is.EquivalentTo(originalB.Parts.Values));
            });
            await OpenActualAssembly(station);
            await Client.WaitAssertion(() =>
            {
                var window = GetWindow<FishingDepotWindow>();
                Assert.That(window.UIScale, Is.EqualTo(scale).Within(0.001f));
                var status = VisibleNamed<RichTextLabel>(window, "FishingDepotStatus");
                var title = VisibleNamed<RichTextLabel>(window, "FishingDepotStockTitle");
                Assert.That(status.VisibleInTree && status.Width > 0 && status.Height > 0, Is.True);
                if (expected == FishingDepotResult.Success)
                {
                    var name = rack == station.Rack ? rackAName : rackBName;
                    var other = rack == station.Rack ? rackBName : rackAName;
                    var label = Loc.GetString("fishing-depot-linked-stock-name", ("name", name));
                    Assert.That(status.GetMessage(), Does.Contain(label).And.Not.Contain(other));
                    Assert.That(title.GetMessage(), Does.Contain(label).And.Not.Contain(other));
                }
                else
                {
                    var label = expected == FishingDepotResult.AmbiguousLink
                        ? "fishing-depot-ambiguous-link" : "fishing-depot-missing-link";
                    Assert.That(status.GetMessage(), Does.Contain(Loc.GetString(label)));
                    Assert.That(status.GetMessage(), Does.Not.Contain(rackAName).And.Not.Contain(rackBName));
                    Assert.That(title.GetMessage(), Does.Not.Contain(rackAName).And.Not.Contain(rackBName));
                }
            });
            // Real rename while the same BUI is still open, without an inventory generation
            // change. The periodic private snapshot must update the visible name and retain stock.
            if (rack == station.Rack && expected == FishingDepotResult.Success)
            {
                const string renamed = "native tackle rack renamed Alpha";
                FishingDepotSnapshot before = null!;
                await Server.WaitAssertion(() =>
                {
                    before = Depot.GetSnapshot(SPlayer, station.Bench);
                    Server.System<MetaDataSystem>().SetEntityName(station.Rack, renamed);
                    AssertRedacted(before);
                });
                await RunTicks(40);
                await Pair.RunUntilSynced();
                await Client.WaitAssertion(() =>
                {
                    var window = GetWindow<FishingDepotWindow>();
                    Assert.That(VisibleNamed<RichTextLabel>(window, "FishingDepotStatus").GetMessage(),
                        Does.Contain(renamed).And.Not.Contain(rackAName));
                    Assert.That(VisibleNamed<RichTextLabel>(window, "FishingDepotStockTitle").GetMessage(), Does.Contain(renamed));
                    Assert.That(ControlsUnder(window).OfType<FishingDepotBoardButton>().Count(button =>
                        button.VisibleInTree && button.Item != null), Is.EqualTo(1));
                });
                await Server.WaitAssertion(() =>
                {
                    var current = Depot.GetSnapshot(SPlayer, station.Bench);
                    Assert.That(current.InventoryGeneration, Is.EqualTo(before.InventoryGeneration));
                    Assert.That(current.Revision, Is.EqualTo(before.Revision));
                    Assert.That(current.Inventory.Select(entry => entry.Item), Is.EquivalentTo(before.Inventory.Select(entry => entry.Item)));
                    Server.System<MetaDataSystem>().SetEntityName(station.Rack, rackAName);
                    AssertMaterials();
                });
            }
            await Server.WaitAssertion(() => SUiSys.CloseUi(station.Bench, Key, SPlayer));
            await RunTicks(20);
        }

        void AssertRedacted(FishingDepotSnapshot stale)
        {
            Assert.That(stale.Status, Is.EqualTo(FishingDepotResult.Success));
            Assert.That(stale.Depot, Is.Not.Null);
            Assert.That(stale.DepotLiteralName, Is.Not.Null);
            Assert.That(stale.Inventory, Is.Not.Empty);
            var current = Depot.RevalidateSnapshotLink(SPlayer, station.Bench, stale);
            Assert.That(current.Status, Is.EqualTo(FishingDepotResult.Unavailable));
            Assert.That(current.Depot, Is.Null);
            Assert.That(current.DepotPrototype, Is.Null);
            Assert.That(current.DepotLiteralName, Is.Null);
            Assert.That(current.Inventory, Is.Empty);
            Assert.That(current.Slots, Is.Empty);
            AssertMaterials();
        }

        void AssertMaterials()
        {
            var storage = Server.System<SharedMaterialStorageSystem>();
            Assert.That(storage.GetMaterialAmount(silo, "Steel", localOnly: true), Is.EqualTo(100));
            Assert.That(storage.GetMaterialAmount(station.Bench, "Steel", localOnly: true), Is.Zero);
            Assert.That(storage.GetMaterialAmount(station.Bench, "Steel"), Is.EqualTo(100),
                "The independently linked, powered material silo must remain unchanged.");
        }
    }

    /// <summary>
    /// A physical rod must remain findable after switching from a filtered draft back to rack stock.
    /// Uses the actual BUI, search control, native rack link, and owner's real deposited entities.
    /// </summary>
    [Test]
    public async Task WorkbenchCatalogueScopeResetsFilterAndReceiptWhenRackReconnects()
    {
        const string rodName = "scope-rod-search";
        const string bodyName = "separate-blank-search";
        const string reelName = "renamed-stored-reel";
        var expectedNames = new Dictionary<FishingRigSlot, string>
        {
            [FishingRigSlot.Body] = bodyName,
            [FishingRigSlot.Reel] = reelName,
        };
        Station station = null!;
        Rig original = null!;
        NetEntity netRod = default, netBody = default, netReel = default, netFloat = default, netTele = default, netFine = default,
            netBlocked = default;
        EntityUid spareTele = default, spareFine = default, spareBlocked = default;
        ulong draftBeforeDisconnect = 0;
        await Server.WaitAssertion(() =>
        {
            station = SpawnStation(MapData.MapUid, MapData.MapId, MapData.Grid);
        });
        await WaitForPower(station.Bench);
        try
        {
            await Server.WaitAssertion(() =>
            {
                original = DepositOriginal(station, rodName);
                Server.System<MetaDataSystem>().SetEntityName(original.Parts[FishingRigSlot.Body], bodyName);
                netRod = SEntMan.GetNetEntity(original.Item);
                netBody = SEntMan.GetNetEntity(original.Parts[FishingRigSlot.Body]);
                netReel = SEntMan.GetNetEntity(original.Parts[FishingRigSlot.Reel]);
                netFloat = SEntMan.GetNetEntity(original.Parts[FishingRigSlot.Float]);
                spareTele = DepositSpare("ArcaneFishingBodyFloatTele", "scope-longer-blank");
                spareFine = DepositSpare("ArcaneFishingTackleReelFineSpin", "scope-grade-two-reel");
                netTele = SEntMan.GetNetEntity(spareTele);
                netFine = SEntMan.GetNetEntity(spareFine);
                spareBlocked = DepositSpare("ArcaneFishingTackleReelLowCast", "scope-other-technique-reel");
                netBlocked = SEntMan.GetNetEntity(spareBlocked);
            });
            await OpenActualAssembly(station);
            await EnterSearch(rodName);
            await ClickRow(netRod);
            await WaitForDraft(station);
            await SyncView();
            await Client.WaitAssertion(() =>
            {
                var window = GetWindow<FishingDepotWindow>();
                Assert.That(ReadField<FishingDepotSnapshot>(window, "_snapshot").SelectedRig, Is.EqualTo(netRod));
                Assert.That(GetControlFromField<LineEdit>("_search", window).Text, Is.Empty,
                    "The rod search term does not describe the independently named blank.");
                Assert.That(ReadField<FishingRigSlot?>(window, "_focusedSlot"), Is.EqualTo(FishingRigSlot.Body));
                Assert.That(ReadField<object>(window, "_sortBy").ToString(), Is.EqualTo("BlankLength"));
                FindRow(window, netBody);
            });

            // The actual catalogue defaults to blank length descending; both rows are real loose parts.
            await ShowFiltersIfNeeded();
            await AssertVisibleRows(netTele, netBody); // 6.50 m before 4.50 m.
            await ClickVisibleText(() => Loc.GetString("fishing-depot-sort-length") + " ↓");
            await AssertVisibleRows(netBody, netTele); // 4.50 m before 6.50 m, actual ascending button.
            await Server.WaitAssertion(() => Assert.That(Depot.GetSnapshot(SPlayer, station.Bench).Revision, Is.Zero));

            await EnterSearch(bodyName);
            await ClickRow(netBody);
            await SyncView(); // Let the real preview and its viewport arrange; do not scroll it in the test.
            // Measure the actual popup supplied by the actual comparison, through the
            // native tooltip positioning function. This checks wrapping, not a mouse
            // timer, framebuffer capture or a fabricated server snapshot.
            await Client.WaitAssertion(() =>
            {
                var window = GetWindow<FishingDepotWindow>();
                var estimate = GetControlFromField<RichTextLabel>("_estimate", window);
                Assert.That(estimate.VisibleInTree && estimate.TooltipSupplier != null, Is.True);
                Assert.That(estimate.Window, Is.Not.Null);
                var estimateHit = false;
                // The complete aggregate can be taller than the inspector. Use the actual
                // clipped rectangle, not fractions of the offscreen total label height.
                // First prove that the explicit preview itself revealed readable content.
                var pos = estimate.GlobalPixelPosition;
                var left = pos.X + 1;
                var top = pos.Y + 1;
                var right = pos.X + estimate.PixelSize.X - 1;
                var bottom = pos.Y + estimate.PixelSize.Y - 1;
                ScrollContainer? inspector = null;
                for (var parent = estimate.Parent; parent != null; parent = parent.Parent)
                {
                    if (parent is not ScrollContainer { VisibleInTree: true } viewport)
                        continue;
                    inspector ??= viewport;
                    var origin = viewport.GlobalPixelPosition;
                    left = Math.Max(left, origin.X + 1);
                    top = Math.Max(top, origin.Y + 1);
                    right = Math.Min(right, origin.X + viewport.PixelSize.X - 1);
                    bottom = Math.Min(bottom, origin.Y + viewport.PixelSize.Y - 1);
                }
                Assert.That(inspector, Is.Not.Null);
                Assert.That(inspector!.Height, Is.GreaterThanOrEqualTo(80f), "Comparison needs a readable multi-line inspector.");
                Assert.That(right - left, Is.Positive);
                Assert.That(bottom - top, Is.Positive);
                Assert.That(top - pos.Y, Is.LessThanOrEqualTo(2), "Explicit preview must reveal its first line.");
                Assert.That(bottom - top, Is.GreaterThanOrEqualTo(
                    Math.Min(estimate.PixelSize.Y - 2, (int)Math.Ceiling(40 * estimate.UIScale))),
                    "Comparison must expose more than a clipped text sliver.");
                TestContext.Progress.WriteLine($"Actual preview: root={window.Root!.Size}, window={window.Size}, " +
                    $"inspector={inspector.Size}, label={estimate.Size}, visiblePixels={right-left}x{bottom-top}.");
                // Test actual pointer routing; no manual scrollbar or direct tooltip hit.
                for (var i = 1; i <= 3; i++)
                {
                    var point = new Vector2i((left + right) / 2, top + (bottom - top) * i / 4);
                    var hit = UiMan.MouseGetControl(new ScreenCoordinates(point, estimate.Window!.Id));
                    for (; hit != null && hit != estimate; hit = hit.Parent) { }
                    if (hit != estimate)
                        continue;
                    estimateHit = true;
                    break;
                }
                Assert.That(estimateHit, Is.True, "A real pointer must reach the comparison label before tooltip supply.");
                var tooltip = estimate.TooltipSupplier!(estimate);
                Assert.That(tooltip, Is.Not.Null);
                var root = estimate.Root!;
                root.PopupRoot.AddChild(tooltip!);
                try
                {
                    Tooltips.PositionTooltip(root.Size, root.Size - new Vector2(1), tooltip!);
                    var label = tooltip!.Children.OfType<RichTextLabel>().Single();
                    Assert.That(label.GetMessage(), Is.EqualTo(estimate.ToolTip));
                    Assert.That(tooltip.DesiredSize.X, Is.LessThanOrEqualTo(Math.Min(320f, root.Size.X - 8f)));
                    Assert.That(tooltip.DesiredSize.Y, Is.LessThanOrEqualTo(root.Height));
                    Assert.That(label.DesiredSize.Y, Is.GreaterThan(35f), "Comparison help must wrap into multiple lines.");
                }
                finally
                {
                    root.PopupRoot.RemoveChild(tooltip!);
                }
                var info = GetControlFromField<Button>("_comparisonInfo", window);
                Assert.That(info.VisibleInTree && !info.Disabled, Is.True);
                info.GrabKeyboardFocus();
            });
            await ClickControl<FishingDepotWindow>("_comparisonInfo", EngineKeyFunctions.TextSubmit);
            await RunTicks(8);
            await Client.WaitAssertion(() =>
            {
                var window = GetWindow<FishingDepotWindow>();
                var explanation = GetControlFromField<RichTextLabel>("_comparisonExplanation", window);
                Assert.That(explanation.VisibleInTree, Is.True);
                Assert.That(explanation.GetMessage(), Is.EqualTo(GetControlFromField<RichTextLabel>("_estimate", window).ToolTip));
                Assert.That(GetControlFromField<Button>("_comparisonInfo", window).HasKeyboardFocus(), Is.True);
                for (var parent = explanation.Parent; parent != null; parent = parent.Parent)
                {
                    if (parent is not ScrollContainer { VScrollEnabled: true } scroll || explanation.Height > scroll.Height)
                        continue;
                    var top = explanation.GlobalPosition.Y - scroll.GlobalPosition.Y;
                    Assert.That(top, Is.GreaterThanOrEqualTo(-2f));
                    Assert.That(top + explanation.Height, Is.LessThanOrEqualTo(scroll.Height + 2f),
                        "Keyboard activation should bring the expanded explanation into the viewport.");
                }
            });
            await ClickControl<FishingDepotWindow>("_comparisonInfo", EngineKeyFunctions.TextSubmit);
            await Client.WaitAssertion(() =>
            {
                Assert.That(GetControlFromField<RichTextLabel>("_comparisonExplanation",
                    GetWindow<FishingDepotWindow>()).VisibleInTree, Is.False);
                var stage = GetControlFromField<Button>("_stage", GetWindow<FishingDepotWindow>());
                Assert.That(stage.VisibleInTree && !stage.Disabled, Is.True);
                stage.GrabKeyboardFocus();
            });
            await ClickControl<FishingDepotWindow>("_stage", EngineKeyFunctions.TextSubmit);
            await SyncView();

            // Stage the actual float so this Wood rig is a Float rig, not a potential Bottom rig.
            // The rated LowCast reel belongs to Bottom/Spin and is genuinely incompatible;
            // the grade-two FineSpin is now a valid higher-rated alternative on the same grade-one blank.
            await ClickVisibleText(() => FishingDepotWindow.SlotName(FishingRigSlot.Float));
            await ClickRow(netFloat);
            await SyncView();
            await Client.WaitAssertion(() =>
            {
                var stage = GetControlFromField<Button>("_stage", GetWindow<FishingDepotWindow>());
                Assert.That(stage.VisibleInTree && !stage.Disabled, Is.True);
                stage.GrabKeyboardFocus();
            });
            await ClickControl<FishingDepotWindow>("_stage", EngineKeyFunctions.TextSubmit);
            await SyncView();
            await ClickVisibleText(() => FishingDepotWindow.SlotName(FishingRigSlot.Reel));
            await ShowFiltersIfNeeded();
            await Server.WaitAssertion(() =>
            {
                var snapshot = Depot.GetSnapshot(SPlayer, station.Bench);
                Assert.That(snapshot.Inventory.Single(row => row.Item == netReel).StageResult, Is.EqualTo(FishingDepotResult.Success));
                var fine = snapshot.Inventory.Single(row => row.Item == netFine);
                Assert.That(fine.StageResult, Is.EqualTo(FishingDepotResult.Success));
                Assert.That(fine.CandidateStats!.Value.MaxDragKgf, Is.EqualTo(2.2));
                var blocked = snapshot.Inventory.Single(row => row.Item == netBlocked);
                Assert.That(blocked.StageResult, Is.EqualTo(FishingDepotResult.Incompatible));
                Assert.That(blocked.CandidateStats, Is.Null);
                Assert.That(snapshot.Slots.Single(row => row.Slot == FishingRigSlot.Float).Proposed?.Item, Is.EqualTo(netFloat));
            });
            await AssertVisibleRows(netFine, netReel);
            await ClickVisibleText(() => Loc.GetString("fishing-depot-compatible"));
            await AssertVisibleRows(netBlocked, netFine, netReel); // 3.0, 2.20, 1.25; the wrong-technique reel sorts before the compatible ones.
            await Client.WaitAssertion(() =>
            {
                var window = GetWindow<FishingDepotWindow>();
                var incompatible = VisibleRows(window).Single(row => row.Item == netBlocked);
                Assert.That(incompatible.Disabled, Is.True);
                Assert.That(VisibleNamed<FishingDepotComparisonText>(incompatible, "FishingDepotUnavailablePartStatus").GetMessage(),
                    Is.EqualTo($"scope-other-technique-reel\n{Loc.GetString("fishing-depot-incompatible")}"));
                Assert.That(VisibleRows(window).Single(row => row.Item == netFine).Disabled, Is.False);
                Assert.That(VisibleRows(window).Single(row => row.Item == netReel).Disabled, Is.False);
            });
            await ClickVisibleText(() => Loc.GetString("fishing-depot-compatible"));
            await AssertVisibleRows(netFine, netReel);
            await ClickVisibleText(() => FishingDepotWindow.SlotName(FishingRigSlot.Body));
            await EnterSearch(bodyName); // Restore the original search before the existing rename/reconnect witness.
            await Server.WaitAssertion(() =>
            {
                var state = Depot.GetSnapshot(SPlayer, station.Bench);
                draftBeforeDisconnect = state.DraftId;
                Assert.That(draftBeforeDisconnect, Is.Not.Zero);
                Assert.That(state.Revision, Is.EqualTo(2));
                Assert.That(state.Slots.Single(s => s.Slot == FishingRigSlot.Body).Proposed?.Item, Is.EqualTo(netBody));
                Assert.That(state.Slots.Single(s => s.Slot == FishingRigSlot.Float).Proposed?.Item, Is.EqualTo(netFloat));
                Assert.That(Containers.GetContainer(original.Item, "fishing-body").ContainedEntities, Is.Empty);
                // An ordinary snapshot change in the same catalogue must not eat the text.
                Server.System<MetaDataSystem>().SetEntityName(original.Parts[FishingRigSlot.Reel], reelName);
            });
            await SyncView();
            await Client.WaitAssertion(() =>
            {
                var window = GetWindow<FishingDepotWindow>();
                var state = ReadField<FishingDepotSnapshot>(window, "_snapshot");
                Assert.That(state.Inventory.Single(row => row.Item == netReel).Name, Is.EqualTo(reelName));
                Assert.That(GetControlFromField<LineEdit>("_search", window).Text, Is.EqualTo(bodyName));
                Assert.That(ReadField<FishingDepotResult?>(window, "_result"), Is.EqualTo(FishingDepotResult.Success));
                Assert.That(ReadField<FishingDepotCommand?>(window, "_completed"), Is.EqualTo(FishingDepotCommand.Stage));
            });

            // Toggle the exact native DeviceLink route used by the rack connection; no fabricated
            // UI snapshot, private reservation setter or replacement item is injected.
            await Server.WaitAssertion(() =>
            {
                Assert.That(ToggleRack(station), Is.True);
                Assert.That(Depot.GetSnapshot(SPlayer, station.Bench).Status, Is.EqualTo(FishingDepotResult.MissingLink));
                var rack = Depot.GetRackStock(SPlayer, station.Rack);
                Assert.That(rack.Status, Is.EqualTo(FishingDepotResult.Success));
                Assert.That(rack.Rows.Any(row => row.Reserved), Is.False);
                Assert.That(rack.Rows.Select(row => row.Item), Is.EquivalentTo(
                    original.Parts.Values.Append(original.Item).Append(spareTele).Append(spareFine).Append(spareBlocked)));
            });
            await SyncView();
            await Client.WaitAssertion(() =>
            {
                var window = GetWindow<FishingDepotWindow>();
                Assert.That(ReadField<FishingDepotSnapshot>(window, "_snapshot").Status,
                    Is.EqualTo(FishingDepotResult.MissingLink));
                Assert.That(GetControlFromField<LineEdit>("_search", window).Text, Is.Empty);
                Assert.That(GetControlFromField<Button>("_stage", window).VisibleInTree, Is.False);
            });
            await Server.WaitAssertion(() => Assert.That(ToggleRack(station), Is.True));
            await SyncView();
            await Client.WaitAssertion(() =>
            {
                var window = GetWindow<FishingDepotWindow>();
                var state = ReadField<FishingDepotSnapshot>(window, "_snapshot");
                Assert.That(state.Status, Is.EqualTo(FishingDepotResult.Success));
                Assert.That(state.DraftId, Is.Zero);
                Assert.That(ReadField<FishingDepotCommand?>(window, "_completed"), Is.Null,
                    "A new inventory scope must not advertise the cancelled old draft as updated.");
                Assert.That(ReadField<FishingDepotResult?>(window, "_result"), Is.Null);
                Assert.That(FindRow(window, netRod).VisibleInTree, Is.True);
                Assert.That(UiMan.KeyboardFocused?.VisibleInTree, Is.True);
            });
            await ClickRow(netRod);
            await WaitForDraft(station);
            await SyncView();
            await Server.WaitAssertion(() =>
            {
                Assert.That(Depot.GetSnapshot(SPlayer, station.Bench).DraftId, Is.GreaterThan(draftBeforeDisconnect));
                StageAll(station, original, alreadyBegun: true);
            });
            await SyncView();
            await ClickControl<FishingDepotWindow>("_commit");
            await WaitForReady(station, original, expectedNames, [spareTele, spareFine, spareBlocked]);
            await SyncView();
            await ClickControl<FishingDepotWindow>("_collect");
            await SyncView();
            await Server.WaitAssertion(() =>
            {
                Assert.That(HandSys.IsHolding(SPlayer, original.Item), Is.True);
                Assert.That(ReadyBin(station).ContainedEntities, Is.Empty);
                Assert.That(Containers.GetContainer(station.Rack, FishingDepotSystem.StockContainer).ContainedEntities,
                    Is.EquivalentTo(new[] { spareTele, spareFine, spareBlocked }));
                Assert.That(Containers.GetContainer(station.Rack, FishingDepotSystem.RodsContainer).ContainedEntities, Is.Empty);
                AssertMountedOriginal(original, expectedNames);
            });
        }
        finally
        {
            await Server.WaitPost(() => SUiSys.CloseUi(station.Bench, Key, SPlayer));
        }

        EntityUid DepositSpare(string prototype, string name)
        {
            var item = SSpawnAtPosition(prototype, At(station.Grid, 0, 0));
            Server.System<MetaDataSystem>().SetEntityName(item, name);
            Assert.That(HandSys.TryPickupAnyHand(SPlayer, item, animate: false), Is.True);
            Assert.That(Depot.TryDeposit(SPlayer, station.Rack, item), Is.EqualTo(FishingDepotResult.Success));
            Assert.That(HandSys.IsHolding(SPlayer, item), Is.False);
            return item;
        }

        static FishingDepotBoardButton[] VisibleRows(FishingDepotWindow window) =>
            ControlsUnder(window).OfType<FishingDepotBoardButton>().Where(row => row.VisibleInTree && row.Item != null).ToArray();

        async Task AssertVisibleRows(params NetEntity[] expected)
        {
            await Client.WaitAssertion(() =>
            {
                var rows = VisibleRows(GetWindow<FishingDepotWindow>());
                Assert.That(rows.Select(row => row.Item!.Value), Is.EqualTo(expected),
                    "The rendered row order, not an internal sort enum or synthetic snapshot.");
            });
        }

        async Task ShowFiltersIfNeeded()
        {
            var needed = false;
            await Client.WaitAssertion(() =>
            {
                var window = GetWindow<FishingDepotWindow>();
                needed = !ControlsUnder(window).OfType<Button>().Any(button =>
                    button.VisibleInTree && button.Text == Loc.GetString("fishing-depot-compatible"));
            });
            if (needed)
                await ClickVisibleText(() => Loc.GetString("fishing-depot-compact-filters"));
        }

        async Task ClickVisibleText(Func<string> text)
        {
            Button button = null!;
            await Client.WaitAssertion(() =>
            {
                button = ControlsUnder(GetWindow<FishingDepotWindow>()).OfType<Button>().Single(control =>
                    control.VisibleInTree && control.CanKeyboardFocus && !control.Disabled && control.Text == text());
                button.GrabKeyboardFocus();
            });
            await ClickControl(button, EngineKeyFunctions.TextSubmit);
            await SyncView();
        }

        async Task SyncView()
        {
            await RunTicks(20);
            await Pair.RunUntilSynced();
        }

        async Task EnterSearch(string text)
        {
            var showFilters = false;
            await Client.WaitAssertion(() =>
            {
                var window = GetWindow<FishingDepotWindow>();
                var search = GetControlFromField<LineEdit>("_search", window);
                showFilters = !search.VisibleInTree;
                if (showFilters)
                    Assert.That(GetControlFromField<Button>("_filtersDisclosure", window).VisibleInTree, Is.True);
            });
            if (showFilters)
                await ClickControl<FishingDepotWindow>("_filtersDisclosure");
            await Client.WaitAssertion(() =>
            {
                var search = GetControlFromField<LineEdit>("_search", GetWindow<FishingDepotWindow>());
                Assert.That(search.VisibleInTree && search.Editable, Is.True);
                Assert.That(search.Text, Is.Empty);
                search.GrabKeyboardFocus();
                search.InsertAtCursor(text); // Real LineEdit change event, not an assignment to window state.
                Assert.That(search.Text, Is.EqualTo(text));
            });
            await RunTicks(2);
        }

        Button FindRow(FishingDepotWindow window, NetEntity uid)
        {
            var row = GetControlFromField<BoxContainer>("_entries", window).Children.OfType<Button>()
                .Single(button => ReadField<NetEntity?>(button, "Item") == uid);
            Assert.That(row.VisibleInTree && !row.Disabled, Is.True);
            return row;
        }

        async Task ClickRow(NetEntity uid)
        {
            Button row = null!;
            await Client.WaitAssertion(() =>
            {
                row = FindRow(GetWindow<FishingDepotWindow>(), uid);
                row.GrabKeyboardFocus();
                Assert.That(row.HasKeyboardFocus(), Is.True);
            });
            await ClickControl(row, EngineKeyFunctions.TextSubmit);
        }
    }

    private static PoolSettings StarterAssemblyFreshPair => new()
    {
        Connected = true, Dirty = true, Fresh = true, Destructive = true,
    };

    [TestCase(1f, "en-US", false)]
    [TestCase(1.75f, "ru-RU", true)]
    [PairConfig(nameof(StarterAssemblyFreshPair))]
    public async Task ActualStarterAssemblyUsesEveryNativeClientStageAndReturnsOriginalGraph(float scale, string culture, bool floatOnly)
    {
        PreFinalizeHook += () =>
        {
            var result = TestContext.CurrentContext.Result;
            if (result.Outcome.Status != global::NUnit.Framework.Interfaces.TestStatus.Failed)
                return;
            TestContext.Out.WriteLine(result.Message);
            TestContext.Out.WriteLine(result.StackTrace);
        };
        Station station = null!;
        EntityUid original = default;
        NetEntity netRig = default;
        var originalParts = new Dictionary<FishingRigSlot, EntityUid>();
        var netParts = new Dictionary<FishingRigSlot, NetEntity>();
        FishingDepotSnapshot accepted = null!;
        var oldScale = 0f;
        var oldAuto = true;
        var oldCulture = "";
        await Client.WaitAssertion(() =>
        {
            oldScale = Client.CfgMan.GetCVar(Robust.Shared.CVars.DisplayUIScale);
            oldAuto = Client.CfgMan.GetCVar(Robust.Shared.CVars.ResAutoScaleEnabled);
            oldCulture = Client.CfgMan.GetCVar(Robust.Shared.CVars.LocCultureName);
        });
        try
        {
            await Client.WaitPost(() =>
            {
                Client.CfgMan.SetCVar(Robust.Shared.CVars.ResAutoScaleEnabled, false);
                Client.CfgMan.SetCVar(Robust.Shared.CVars.DisplayUIScale, scale);
                Client.CfgMan.SetCVar(Robust.Shared.CVars.LocCultureName, culture);
                Assert.That(Client.ResolveDependency<Robust.Shared.Localization.ILocalizationManager>().DefaultCulture!.Name,
                    Is.EqualTo(culture));
            });
            await RunTicks(8);
            await Server.WaitAssertion(() => station = SpawnStation(MapData.MapUid, MapData.MapId, MapData.Grid));
            await WaitForPower(station.Bench);
            await Server.WaitAssertion(() =>
            {
                original = Deposit("ArcaneFishingRig");
                netRig = SEntMan.GetNetEntity(original);
                foreach (var (slot, proto, _) in Parts)
                {
                    var physical = Deposit(slot == FishingRigSlot.Body && floatOnly ? "ArcaneFishingBodyFloatTele" : proto);
                    originalParts.Add(slot, physical);
                    netParts.Add(slot, SEntMan.GetNetEntity(physical));
                }
                AssertUnmoved();
                Assert.That(Depot.GetSnapshot(SPlayer, station.Bench).DraftComplete, Is.False);
            });
            await OpenActualAssembly(station);
            await Activate(() => Row(netRig));
            await WaitForDraft(station);
            await Sync();
            await ReadDraft(0);
            await CheckClientReadiness(false, FishingRigSlot.Body);
            var slotOrder = Parts.Select(part => part.Slot).ToArray();
            for (var index = 0; index < slotOrder.Length; index++)
            {
                var slot = slotOrder[index];
                // The first slot is selected by Begin; all later slots use their actual existing button.
                if (index != 0)
                    await Activate(() => Shortcut(slot));
                var before = accepted;
                await Activate(() => Row(netParts[slot])); // A real preview is not an accepted stage.
                await Server.WaitAssertion(() =>
                {
                    var current = Depot.GetSnapshot(SPlayer, station.Bench);
                    Assert.That(current.DraftId, Is.EqualTo(before.DraftId));
                    Assert.That(current.Revision, Is.EqualTo(before.Revision));
                    Assert.That(current.InventoryGeneration, Is.EqualTo(before.InventoryGeneration));
                    Assert.That(current.Slots, Is.EqualTo(before.Slots));
                    Assert.That(current.DraftComplete, Is.EqualTo(before.DraftComplete));
                    AssertUnmoved();
                });
                await Client.WaitAssertion(() =>
                {
                    Assert.That(FieldButton("_stage").VisibleInTree && !FieldButton("_stage").Disabled, Is.True);
                    Assert.That(ReadField<FishingDepotEntry?>(GetWindow<FishingDepotWindow>(), "_candidate")?.Item,
                        Is.EqualTo(netParts[slot]));
                    Assert.That(FieldButton("_commit").Disabled, Is.EqualTo(!before.DraftComplete));
                });
                await Activate(() => FieldButton("_stage")); // Native Return on the actual live button; BUI wire Stage only.
                await ReadDraft(index + 1);
                var complete = index == 4 || index == 3 && !floatOnly;
                FishingRigSlot? next = complete ? null : slotOrder[index + 1];
                await CheckClientReadiness(complete, next);
                await Client.WaitAssertion(() =>
                    Assert.That(UiMan.KeyboardFocused, Is.SameAs(complete ? FieldButton("_commit") : Shortcut(next!.Value)),
                        "The real Stage acknowledgement must focus a meaningful next action, not an impossible Commit."));
            }
            // Exactly five BUI Stage acknowledgements precede final Commit. Only now may any item move.
            Assert.That(accepted.Revision, Is.EqualTo(5u));
            await Activate(() => FieldButton("_commit"));
            ulong ticket = 0;
            await Server.WaitAssertion(() =>
            {
                var state = Depot.GetSnapshot(SPlayer, station.Bench);
                ticket = state.ReadyTicket;
                Assert.That(ticket, Is.Not.Zero);
                Assert.That(state.ReadyOutput, Is.EqualTo(netRig));
                Assert.That(state.DraftId, Is.Zero);
                Assert.That(state.DraftComplete, Is.False);
                Assert.That(Containers.GetContainer(station.Rack, FishingDepotSystem.RodsContainer).ContainedEntities, Is.Empty);
                Assert.That(Containers.GetContainer(station.Rack, FishingDepotSystem.StockContainer).ContainedEntities, Is.Empty);
                Assert.That(ReadyBin(station).ContainedEntities, Is.EqualTo(new[] { original }));
                AssertMounted();
            });
            await Client.WaitAssertion(() =>
            {
                var state = ReadField<FishingDepotSnapshot>(GetWindow<FishingDepotWindow>(), "_snapshot");
                Assert.That(state.ReadyTicket, Is.EqualTo(ticket));
                Assert.That(state.ReadyOutput, Is.EqualTo(netRig));
            });
            await Activate(() => FieldButton("_collect"));
            await Server.WaitAssertion(() =>
            {
                Assert.That(HandSys.IsHolding(SPlayer, original), Is.True);
                Assert.That(ReadyBin(station).ContainedEntities, Is.Empty);
                Assert.That(Depot.GetSnapshot(SPlayer, station.Bench).ReadyTicket, Is.Zero);
                Assert.That(Depot.GetSnapshot(SPlayer, station.Bench).ReadyOutput, Is.Null);
                Assert.That(Depot.GetSnapshot(SPlayer, station.Bench).DraftId, Is.Zero);
                AssertMounted();
            });
            TestContext.Progress.WriteLine($"Actual {culture} starter assembly: five real client stages, same rig and five original part UIDs, owner collection; float-only={floatOnly}.");
        }
        finally
        {
            if (station is not null)
                await Server.WaitPost(() => SUiSys.CloseUi(station.Bench, Key, SPlayer));
            await Client.WaitPost(() =>
            {
                Client.ResolveDependency<IInputManager>().ReleaseAllKeys();
                Client.CfgMan.SetCVar(Robust.Shared.CVars.LocCultureName, oldCulture);
                Client.CfgMan.SetCVar(Robust.Shared.CVars.ResAutoScaleEnabled, oldAuto);
                Client.CfgMan.SetCVar(Robust.Shared.CVars.DisplayUIScale, oldScale);
            });
        }

        EntityUid Deposit(string prototype)
        {
            // Fixture supplies only existing public loose objects through the actual hand/depot route.
            var item = SSpawnAtPosition(prototype, At(station.Grid, 0, 0));
            Assert.That(HandSys.TryPickupAnyHand(SPlayer, item, animate: false), Is.True);
            Assert.That(Depot.TryDeposit(SPlayer, station.Rack, item), Is.EqualTo(FishingDepotResult.Success));
            Assert.That(HandSys.IsHolding(SPlayer, item), Is.False);
            return item;
        }

        void AssertUnmoved()
        {
            Assert.That(Containers.GetContainer(station.Rack, FishingDepotSystem.RodsContainer).ContainedEntities,
                Is.EqualTo(new[] { original }));
            Assert.That(Containers.GetContainer(station.Rack, FishingDepotSystem.StockContainer).ContainedEntities,
                Is.EquivalentTo(originalParts.Values));
            Assert.That(ReadyBin(station).ContainedEntities, Is.Empty);
            foreach (var (_, _, container) in Parts)
                Assert.That(Containers.GetContainer(original, container).ContainedEntities, Is.Empty);
            Assert.That(HandSys.IsHolding(SPlayer, original), Is.False);
        }

        void AssertMounted()
        {
            foreach (var (slot, proto, container) in Parts)
            {
                var item = originalParts[slot];
                Assert.That(Containers.GetContainer(original, container).ContainedEntities, Is.EqualTo(new[] { item }));
                Assert.That(SComp<MetaDataComponent>(item).EntityPrototype?.ID,
                    Is.EqualTo(slot == FishingRigSlot.Body && floatOnly ? "ArcaneFishingBodyFloatTele" : proto));
            }
            Assert.That(SComp<MetaDataComponent>(original).EntityPrototype?.ID, Is.EqualTo("ArcaneFishingRig"));
            Assert.That(Containers.GetContainer(original, "fishing-accessory").ContainedEntities, Is.Empty);
        }

        async Task ReadDraft(int count)
        {
            await Server.WaitAssertion(() =>
            {
                var state = Depot.GetSnapshot(SPlayer, station.Bench);
                Assert.That(state.Status, Is.EqualTo(FishingDepotResult.Success));
                Assert.That(state.DraftId, Is.Not.Zero);
                if (accepted != null)
                    Assert.That(state.DraftId, Is.EqualTo(accepted.DraftId));
                Assert.That(state.SelectedRig, Is.EqualTo(netRig));
                Assert.That(state.Revision, Is.EqualTo((uint) count));
                Assert.That(state.ReadyTicket, Is.Zero);
                Assert.That(state.ReadyOutput, Is.Null);
                Assert.That(state.Slots.Count(part => part.Proposed != null), Is.EqualTo(count));
                Assert.That(state.Slots.All(part => part.Installed == null), Is.True);
                foreach (var (slot, _, _) in Parts.Take(count))
                    Assert.That(state.Slots.Single(part => part.Slot == slot).Proposed?.Item, Is.EqualTo(netParts[slot]));
                var complete = count == 5 || count == 4 && !floatOnly;
                Assert.That(state.DraftComplete, Is.EqualTo(complete));
                Assert.That(state.DraftMissingSlot, Is.EqualTo(complete ? (FishingRigSlot?) null : Parts[count].Slot));
                AssertUnmoved();
                accepted = state;
            });
        }

        async Task CheckClientReadiness(bool complete, FishingRigSlot? next)
        {
            await Client.WaitAssertion(() =>
            {
                var window = GetWindow<FishingDepotWindow>();
                var state = ReadField<FishingDepotSnapshot>(window, "_snapshot");
                Assert.That(state.DraftId, Is.EqualTo(accepted.DraftId));
                Assert.That(state.Revision, Is.EqualTo(accepted.Revision));
                Assert.That(state.DraftComplete, Is.EqualTo(complete));
                Assert.That(state.DraftMissingSlot, Is.EqualTo(next));
                Assert.That(FieldButton("_commit").VisibleInTree, Is.True);
                Assert.That(FieldButton("_commit").Disabled, Is.EqualTo(!complete));
                if (next is { } missing)
                {
                    var status = GetControlFromField<RichTextLabel>("_status", window);
                    Assert.That(status.VisibleInTree, Is.True);
                    Assert.That(status.GetMessage(), Does.Contain(Loc.GetString("fishing-depot-draft-missing",
                        ("part", FishingDepotWindow.SlotName(missing)))));
                    Assert.That(Shortcut(missing).VisibleInTree && !Shortcut(missing).Disabled, Is.True);
                }
            });
        }

        Button Row(NetEntity uid)
            => GetControlFromField<BoxContainer>("_entries", GetWindow<FishingDepotWindow>())
                .Children.OfType<FishingDepotBoardButton>().Single(row => row.Item == uid);
        Button FieldButton(string field) => GetControlFromField<Button>(field, GetWindow<FishingDepotWindow>());
        Button Shortcut(FishingRigSlot slot)
            => ReadField<Dictionary<FishingRigSlot, FishingDepotBoardButton>>(GetWindow<FishingDepotWindow>(), "_shortcutButtons")[slot];

        async Task Activate(Func<Button> control)
        {
            await Client.WaitAssertion(() =>
            {
                var button = control();
                Assert.That(button.VisibleInTree && button.CanKeyboardFocus && !button.Disabled, Is.True);
                button.GrabKeyboardFocus();
                Assert.That(UiMan.KeyboardFocused, Is.SameAs(button));
            });
            await Press(Keyboard.Key.Return);
            await Sync();
        }

        async Task Press(Keyboard.Key key)
        {
            await Client.WaitPost(() => Client.ResolveDependency<IInputManager>()
                .KeyDown(new KeyEventArgs(key, false, false, false, false, false, 0)));
            await RunTicks(1);
            await Client.WaitPost(() => Client.ResolveDependency<IInputManager>()
                .KeyUp(new KeyEventArgs(key, false, false, false, false, false, 0)));
            await RunTicks(1);
        }

        async Task Sync()
        {
            await RunTicks(20);
            await Pair.RunUntilSynced();
        }
    }

    [Test]
    public async Task ActualWorkbenchBuiCommitAndCollectSameRigThroughOwnerRecoveryAndViewerClose()
    {
        Station station = null!;
        Rig original = null!;
        NetEntity netBench = default, netRig = default;
        var rivalSession = await Server.AddDummySession();
        EntityUid rival = default;
        ulong ticket = 0;
        try
        {
            await Server.WaitAssertion(() =>
            {
                station = SpawnStation(MapData.MapUid, MapData.MapId, MapData.Grid);
                netBench = SEntMan.GetNetEntity(station.Bench);
                rival = SSpawnAtPosition("MobHuman", At(station.Grid, 1, 1));
                Server.PlayerMan.SetAttachedEntity(rivalSession, rival);
            });
            await WaitForPower(station.Bench);
            await Server.WaitAssertion(() =>
            {
                original = DepositOriginal(station, "owner-ready-first");
                netRig = SEntMan.GetNetEntity(original.Item);
                Assert.That(Depot.GetSnapshot(SPlayer, station.Bench).Inventory.Select(x => x.Item),
                    Is.EquivalentTo(original.Parts.Values.Append(original.Item).Select(uid => SEntMan.GetNetEntity(uid))));
            });
            await OpenActualAssembly(station);
            await Server.WaitAssertion(() => Assert.That(Server.System<FishingDepotUiSystem>()
                .OpenFor(station.Bench, rival), Is.True));
            Button rodRow = null!;
            await Client.WaitAssertion(() =>
            {
                var window = GetWindow<FishingDepotWindow>();
                rodRow = GetControlFromField<BoxContainer>("_entries", window).Children.OfType<Button>().Single();
                Assert.That(rodRow.VisibleInTree && !rodRow.Disabled, Is.True);
            });
            await ClickControl(rodRow); // Actual coherent client sends Begin with its own binding.
            await WaitForDraft(station);
            await Server.WaitAssertion(() => StageAll(station, original, alreadyBegun: true));
            await RunTicks(20);
            await Pair.RunUntilSynced();
            await Client.WaitAssertion(() =>
            {
                var commit = GetControlFromField<Button>("_commit", GetWindow<FishingDepotWindow>());
                Assert.That(commit.VisibleInTree && !commit.Disabled, Is.True);
            });
            await ClickControl<FishingDepotWindow>("_commit"); // Real owner-bound wire Commit, no direct completion shortcut.
            await WaitForReady(station, original);
            await Server.WaitAssertion(() =>
            {
                var own = Depot.GetSnapshot(SPlayer, station.Bench);
                ticket = own.ReadyTicket;
                Assert.That(ticket, Is.Not.Zero);
                Assert.That(own.ReadyOutput, Is.EqualTo(netRig));
                Assert.That(own.DraftId, Is.Zero);
                Assert.That(own.Inventory, Is.Empty);
                AssertReadyGraph(station, original);
                AssertNoForeignClaim(station, original, rival, ticket);
                Assert.That(SUiSys.TryGetUiState<BoundUserInterfaceState>(station.Bench, Key, out _), Is.False,
                    "A receipt must never be broadcast as shared PVS BUI state.");

                // Ready seals the actual graph, including native child slots, not just hiding it from the UI.
                Assert.That(Containers.Remove(original.Item, ReadyBin(station)), Is.False);
                var body = original.Parts[FishingRigSlot.Body];
                Assert.That(Containers.Remove(body, Containers.GetContainer(original.Item, "fishing-body")), Is.False);
                var spare = SSpawnAtPosition("ArcaneFishingTackleSinkerSplitShot", At(station.Grid, 0, 0));
                Assert.That(Containers.Insert(spare, Containers.GetContainer(original.Item, "fishing-accessory")), Is.False);
                Assert.That(Containers.TryGetContainingContainer(spare, out _), Is.False);
                AssertReadyGraph(station, original);

                // Active virtual-domain avatar marker must not authorize station Ready, even for the same account.
                SEntMan.AddComponent<BitrunningDomainRuntimeComponent>(SPlayer);
                try
                {
                    Assert.That(Depot.TryGetReadyOutput(SPlayer, station.Rack, out _, out _), Is.False);
                    Assert.That(Depot.CollectReady(SPlayer, station.Rack, original.Item, ticket), Is.EqualTo(FishingDepotResult.Unavailable));
                    Assert.That(Depot.GetSnapshot(SPlayer, station.Bench).ReadyTicket, Is.Zero);
                }
                finally
                {
                    SEntMan.RemoveComponent<BitrunningDomainRuntimeComponent>(SPlayer);
                }
                Assert.That(Depot.GetSnapshot(SPlayer, station.Bench).ReadyTicket, Is.EqualTo(ticket));
                AssertReadyGraph(station, original);

                // A part marked after sealing is not laundered into communal station stock or a personal hand.
                SEntMan.AddComponent<BitrunningDomainRuntimeComponent>(body);
                try
                {
                    Assert.That(Depot.TryGetReadyOutput(SPlayer, station.Rack, out _, out _), Is.False);
                    Assert.That(Depot.CollectReady(SPlayer, station.Bench, original.Item, ticket), Is.EqualTo(FishingDepotResult.Unavailable));
                }
                finally
                {
                    SEntMan.RemoveComponent<BitrunningDomainRuntimeComponent>(body);
                }
                Assert.That(Depot.GetSnapshot(SPlayer, station.Bench).ReadyTicket, Is.EqualTo(ticket));
                Assert.That(ToggleRack(station), Is.True);
                var unlinked = Depot.GetSnapshot(SPlayer, station.Bench);
                Assert.That(unlinked.Status, Is.EqualTo(FishingDepotResult.MissingLink));
                Assert.That(unlinked.ReadyOutput, Is.Null);
                Assert.That(unlinked.ReadyTicket, Is.Zero);
                Assert.That(unlinked.RecoverAtDepot, Is.True);
                AssertNoForeignClaim(station, original, rival, ticket);
                Assert.That(Depot.CollectReady(SPlayer, station.Bench, original.Item, ticket), Is.EqualTo(FishingDepotResult.Unavailable));
                Assert.That(Depot.TryGetReadyOutput(SPlayer, station.Rack, out var item, out var originalTicket), Is.True);
                Assert.That(item, Is.EqualTo(original.Item));
                Assert.That(originalTicket, Is.EqualTo(ticket));
                Assert.That(GetRecoveryVerbs(station.Rack, SPlayer).Count(), Is.EqualTo(1));
                AssertReadyGraph(station, original);
            });
            await RunTicks(20);
            await Pair.RunUntilSynced();
            await Client.WaitAssertion(() =>
            {
                var window = GetWindow<FishingDepotWindow>();
                Assert.That(GetControlFromField<Button>("_collect", window).VisibleInTree, Is.False);
                Assert.That(GetControlFromField<RichTextLabel>("_status", window).GetMessage(),
                    Does.Contain(Loc.GetString("fishing-depot-recover-origin")));
            });
            await Server.WaitAssertion(() =>
            {
                Assert.That(ToggleRack(station), Is.True);
                Assert.That(Depot.GetSnapshot(SPlayer, station.Bench).ReadyTicket, Is.EqualTo(ticket));
            });
            await CloseBui(Key, netBench);
            // Same account detaches/re-attaches its existing body. This is native session attachment
            // lifecycle and BUI reopen, NOT a claim about a new TCP connection or disk persistence.
            await Server.WaitAssertion(() => Server.PlayerMan.SetAttachedEntity(ServerSession!, null));
            await RunTicks(8);
            await Server.WaitAssertion(() => Server.PlayerMan.SetAttachedEntity(ServerSession!, SPlayer));
            await RunTicks(8);
            await OpenActualAssembly(station);
            await Server.WaitAssertion(() =>
            {
                Assert.That(Depot.GetSnapshot(SPlayer, station.Bench).ReadyTicket, Is.EqualTo(ticket));
                var probe = SEntMan.AddComponent<FishingReadyClosePickupProbeComponent>(SPlayer);
                probe.Bench = station.Bench;
                probe.Item = original.Item;
            });
            // The deliberately closed BUI makes the final native hand Insert fail. The
            // native pickup implementation logs one Error for that expected veto. Accept only
            // that exact message during this raced call; every unrelated error remains fatal.
            var expectedInsertErrors = 0;
            bool JudgeExpectedInsertError(string _, Serilog.Events.LogEvent message)
            {
                if (message.Level != Serilog.Events.LogEventLevel.Error ||
                    !message.RenderMessage().Contains("into users hand container when picking up.", StringComparison.Ordinal))
                    return false;

                expectedInsertErrors++;
                return expectedInsertErrors == 1;
            }

            Pair.ServerLogHandler.JudgeLog += JudgeExpectedInsertError;
            try
            {
                await ClickCollect();
            }
            finally
            {
                Pair.ServerLogHandler.JudgeLog -= JudgeExpectedInsertError;
            }
            Assert.That(expectedInsertErrors, Is.EqualTo(1));
            await Server.WaitAssertion(() =>
            {
                Assert.That(SComp<FishingReadyClosePickupProbeComponent>(SPlayer).Ran, Is.True);
                Assert.That(SUiSys.IsUiOpen(station.Bench, Key, SPlayer), Is.False);
                Assert.That(HandSys.IsHolding(SPlayer, original.Item), Is.False);
                AssertReadyGraph(station, original);
                Assert.That(Depot.GetSnapshot(SPlayer, station.Bench).ReadyTicket, Is.EqualTo(ticket));
            });
            await Client.WaitAssertion(() => Assert.That(TryFindWindow<FishingDepotWindow>(out _), Is.False));
            await OpenActualAssembly(station);
            // Exercise a snapshot/access reentrancy: close and reopen the same actual BUI during
            // access checking. Capture the old authorized view from the live server and client,
            // not an arbitrary fabricated binding or receipt.
            ulong oldBinding = 0;
            uint oldAcknowledged = 0;
            FishingDepotSnapshot oldSnapshot = null!;
            await Server.WaitAssertion(() =>
            {
                oldBinding = ReadServerBinding();
                Assert.That(oldBinding, Is.Not.Zero);
                oldSnapshot = Depot.GetSnapshot(SPlayer, station.Bench);
                Assert.That(oldSnapshot.ReadyTicket, Is.EqualTo(ticket));
            });
            await Client.WaitAssertion(() =>
            {
                var previous = ReadClientBinding(netBench);
                Assert.That(previous.Binding, Is.EqualTo(oldBinding));
                oldAcknowledged = previous.Acknowledged;
            });
            await Server.WaitAssertion(() =>
            {
                var probe = SEntMan.AddComponent<FishingReadyReopenViewProbeComponent>(SPlayer);
                probe.Bench = station.Bench;
                probe.ChecksRemaining = 3;
            });
            await RunTicks(40);
            await Pair.RunUntilSynced();
            ulong reopenedBinding = 0;
            await Server.WaitAssertion(() =>
            {
                var probe = SComp<FishingReadyReopenViewProbeComponent>(SPlayer);
                Assert.That(probe.Ran, Is.True);
                Assert.That(probe.Reopened, Is.True);
                Assert.That(Depot.GetSnapshot(SPlayer, station.Bench).ReadyTicket, Is.EqualTo(ticket));
                reopenedBinding = ReadServerBinding();
                Assert.That(reopenedBinding, Is.GreaterThan(oldBinding));
            });
            await Client.WaitAssertion(() => Assert.That(ReadClientBinding(netBench).Binding,
                Is.EqualTo(reopenedBinding), "Coalesced native reopen must accept the new live server binding."));
            // Replay only the previously authorized owner's actual old snapshot. The new
            // client binding may never regress to this stale server reply.
            await Server.WaitPost(() => SUiSys.ServerSendUiMessage(station.Bench, Key,
                new FishingDepotViewMessage(oldBinding, oldAcknowledged, oldSnapshot, null), SPlayer));
            await RunTicks(12);
            await Pair.RunUntilSynced();
            await Client.WaitAssertion(() => Assert.That(ReadClientBinding(netBench).Binding,
                Is.EqualTo(reopenedBinding), "A delayed old view must not overwrite the replacement binding."));
            TestContext.Out.WriteLine($"Actual Ready rebind: previous={oldBinding}, replacement server/client={reopenedBinding}; stale prior view rejected.");
            await ClickCollect(); // Actual newly bound client window sends owner ticket, not direct API.
            await Server.WaitAssertion(() =>
            {
                Assert.That(HandSys.IsHolding(SPlayer, original.Item), Is.True);
                Assert.That(ReadyBin(station).ContainedEntities, Is.Empty);
                Assert.That(Depot.TryGetReadyOutput(SPlayer, station.Rack, out _, out _), Is.False);
                Assert.That(Depot.CollectReady(SPlayer, station.Bench, original.Item, ticket),
                    Is.EqualTo(FishingDepotResult.Unavailable));
                AssertMountedOriginal(original);

                // Reassemble the same physical original, creating a fresh ticket. The old ticket
                // cannot redeem it again; ordinary disconnected owner recovery is a real world verb.
                Assert.That(Depot.TryDeposit(SPlayer, station.Rack, original.Item), Is.EqualTo(FishingDepotResult.Success));
                var stock = Depot.GetSnapshot(SPlayer, station.Bench);
                Assert.That(Depot.Begin(SPlayer, station.Bench, original.Item, stock.InventoryGeneration), Is.EqualTo(FishingDepotResult.Success));
                var draft = Depot.GetSnapshot(SPlayer, station.Bench);
                Assert.That(Depot.Commit(SPlayer, station.Bench, draft.DraftId, draft.Revision, requireOwnerReady: true), Is.EqualTo(FishingDepotResult.Success));
                var next = Depot.GetSnapshot(SPlayer, station.Bench).ReadyTicket;
                Assert.That(next, Is.Not.Zero.And.Not.EqualTo(ticket));
                Assert.That(Depot.CollectReady(SPlayer, station.Rack, original.Item, ticket), Is.EqualTo(FishingDepotResult.Unavailable));
                Assert.That(ToggleRack(station), Is.True);
                AssertReadyGraph(station, original);
                AssertNoForeignClaim(station, original, rival, next);
                var recovery = GetRecoveryVerbs(station.Rack, SPlayer).Single();
                Server.System<SharedVerbSystem>().ExecuteVerb(recovery, SPlayer, station.Rack);
                Assert.That(HandSys.IsHolding(SPlayer, original.Item), Is.True);
                Assert.That(ReadyBin(station).ContainedEntities, Is.Empty);
                Assert.That(Depot.TryGetReadyOutput(SPlayer, station.Rack, out _, out _), Is.False);
                AssertMountedOriginal(original);
            });
        }
        finally
        {
            await Server.WaitPost(() =>
            {
                if (station != null)
                {
                    SUiSys.CloseUi(station.Bench, Key, SPlayer);
                    if (rival != default)
                        SUiSys.CloseUi(station.Bench, Key, rival);
                }
                if (rivalSession.AttachedEntity == rival)
                    Server.PlayerMan.SetAttachedEntity(rivalSession, null);
                if (ServerSession!.AttachedEntity == null && !SEntMan.Deleted(SPlayer))
                    Server.PlayerMan.SetAttachedEntity(ServerSession, SPlayer);
            });
        }

        async Task ClickCollect()
        {
            await RunTicks(20);
            await Pair.RunUntilSynced();
            await Client.WaitAssertion(() =>
            {
                var button = GetControlFromField<Button>("_collect", GetWindow<FishingDepotWindow>());
                Assert.That(button.VisibleInTree && !button.Disabled, Is.True);
            });
            await ClickControl<FishingDepotWindow>("_collect");
            await RunTicks(20);
            await Pair.RunUntilSynced();
        }
    }

    [Test]
    public async Task ActualReadyRefusesFullHandsThenRecoversSameRodFromUnpoweredBench()
    {
        Station station = null!;
        Rig original = null!;
        EntityUid rival = default, blocker1 = default, blocker2 = default, spare = default;
        var rivalSession = await Server.AddDummySession();
        ulong ticket = 0;
        string? freedHand = null;
        int[] materialsBefore = [];
        var countBefore = 0;
        try
        {
            await Server.WaitAssertion(() =>
            {
                station = SpawnStation(MapData.MapUid, MapData.MapId, MapData.Grid);
                rival = SSpawnAtPosition("MobHuman", At(station.Grid, 1, 1));
                Server.PlayerMan.SetAttachedEntity(rivalSession, rival);
            });
            await WaitForPower(station.Bench);
            await Server.WaitAssertion(() =>
            {
                original = DepositOriginal(station, "full-hands-ready-original");
                materialsBefore = LocalMaterials();
                countBefore = CountProto(station.Map, "ArcaneFishingRig");
            });

            // Actual client Begin and Commit; StageAll retains the existing exact
            // physical part fixture (the separate drag test covers the gestures).
            await OpenActualAssembly(station);
            Button row = null!;
            await Client.WaitAssertion(() =>
            {
                row = GetControlFromField<BoxContainer>("_entries", GetWindow<FishingDepotWindow>())
                    .Children.OfType<Button>().Single();
                Assert.That(row.VisibleInTree && !row.Disabled, Is.True);
            });
            await ClickControl(row);
            await WaitForDraft(station);
            await Server.WaitAssertion(() => StageAll(station, original, alreadyBegun: true));
            await Sync();
            await ClickControl<FishingDepotWindow>("_commit");
            await WaitForReady(station, original);
            await Server.WaitAssertion(() =>
            {
                ticket = Depot.GetSnapshot(SPlayer, station.Bench).ReadyTicket;
                Assert.That(ticket, Is.Not.Zero);

                // Keep a separate physical stock item in the rack to prove that
                // rejected recovery and then real pickup do not touch ordinary stock.
                spare = SSpawnAtPosition("ArcaneFishingTackleLineMono", At(station.Grid, 0, 0));
                Assert.That(HandSys.TryPickupAnyHand(SPlayer, spare, animate: false), Is.True);
                Assert.That(Depot.TryDeposit(SPlayer, station.Rack, spare), Is.EqualTo(FishingDepotResult.Success));

                blocker1 = SSpawnAtPosition("ArcaneFishingBodyWood", At(station.Grid, 0, 0));
                blocker2 = SSpawnAtPosition("ArcaneFishingTackleLineMono", At(station.Grid, 0, 0));
                Assert.That(HandSys.TryPickupAnyHand(SPlayer, blocker1, animate: false), Is.True);
                Assert.That(HandSys.TryPickupAnyHand(SPlayer, blocker2, animate: false), Is.True);
                Assert.That(HandSys.IsHolding(SPlayer, blocker1, out freedHand), Is.True);
                Assert.That(HandSys.IsHolding(SPlayer, blocker2), Is.True);
                Assert.That(HandSys.TryGetEmptyHand(SPlayer, out _), Is.False);
                AssertPreservedReady();
            });

            await Sync();
            await Client.WaitAssertion(() =>
            {
                var collect = GetControlFromField<Button>("_collect", GetWindow<FishingDepotWindow>());
                Assert.That(collect.VisibleInTree && !collect.Disabled, Is.True);
            });
            await ClickControl<FishingDepotWindow>("_collect");
            await Sync();
            await Client.WaitAssertion(() =>
            {
                var window = GetWindow<FishingDepotWindow>();
                Assert.That(GetControlFromField<RichTextLabel>("_status", window).GetMessage(),
                    Does.Contain(Loc.GetString("fishing-depot-no-hand")));
                Assert.That(GetControlFromField<Button>("_collect", window).VisibleInTree, Is.True);
            });
            await Server.WaitAssertion(() =>
            {
                AssertPreservedReady();
                Assert.That(Depot.GetSnapshot(SPlayer, station.Bench).ReadyTicket, Is.EqualTo(ticket));
                Server.System<PowerReceiverSystem>().SetPowerDisabled(station.Bench, true);
            });

            var powered = true;
            for (var i = 0; i < 40 && powered; i++)
            {
                await RunTicks(8);
                await Server.WaitAssertion(() => powered = SComp<ApcPowerReceiverComponent>(station.Bench).Powered);
            }
            Assert.That(powered, Is.False, "Actual powered workbench must lose power before recovery.");
            await Sync();
            await Server.WaitAssertion(() =>
            {
                var snapshot = Depot.GetSnapshot(SPlayer, station.Bench);
                Assert.That(snapshot.Status, Is.EqualTo(FishingDepotResult.Unavailable));
                Assert.That(snapshot.ReadyOutput, Is.Null);
                Assert.That(snapshot.ReadyTicket, Is.Zero);
                Assert.That(snapshot.RecoverAtDepot, Is.True);
                AssertPreservedReady();
            });
            await Client.WaitAssertion(() =>
            {
                var window = GetWindow<FishingDepotWindow>();
                Assert.That(GetControlFromField<Button>("_collect", window).VisibleInTree, Is.False);
                Assert.That(GetControlFromField<RichTextLabel>("_status", window).GetMessage(),
                    Does.Contain(Loc.GetString("fishing-depot-recover-origin")));
            });

            await Server.WaitAssertion(() =>
            {
                // Real world verb, not a second direct API that bypasses pickup.
                var recovery = GetRecoveryVerbs(station.Rack, SPlayer).Single();
                Server.System<SharedVerbSystem>().ExecuteVerb(recovery, SPlayer, station.Rack);
                AssertPreservedReady();

                // Free exactly one existing hand by the native drop path.
                Assert.That(HandSys.TryDrop(SPlayer, blocker1), Is.True);
                Assert.That(HandSys.TryGetEmptyHand(SPlayer, out var actualEmpty), Is.True);
                Assert.That(actualEmpty, Is.EqualTo(freedHand));
                Assert.That(HandSys.IsHolding(SPlayer, blocker2), Is.True);
                Assert.That(SComp<ApcPowerReceiverComponent>(station.Bench).Powered, Is.False);

                var retry = GetRecoveryVerbs(station.Rack, SPlayer).Single();
                Server.System<SharedVerbSystem>().ExecuteVerb(retry, SPlayer, station.Rack);
                Assert.That(HandSys.IsHolding(SPlayer, original.Item, out var deliveredHand), Is.True);
                Assert.That(deliveredHand, Is.EqualTo(freedHand));
                Assert.That(HandSys.IsHolding(SPlayer, blocker1), Is.False);
                Assert.That(HandSys.IsHolding(SPlayer, blocker2), Is.True);
                Assert.That(ReadyBin(station).ContainedEntities, Is.Empty);
                Assert.That(Depot.TryGetReadyOutput(SPlayer, station.Rack, out _, out _), Is.False);
                Assert.That(GetRecoveryVerbs(station.Rack, SPlayer), Is.Empty);
                Assert.That(Depot.CollectReady(SPlayer, station.Rack, original.Item, ticket),
                    Is.EqualTo(FishingDepotResult.Unavailable));
                Assert.That(Depot.CollectReady(rival, station.Rack, original.Item, ticket),
                    Is.EqualTo(FishingDepotResult.Unavailable));
                AssertMountedOriginal(original);
                AssertStockAndMaterials();

                // Restore real power; the spent ticket must remain dead.
                Server.System<PowerReceiverSystem>().SetPowerDisabled(station.Bench, false);
            });

            await WaitForPower(station.Bench);
            await Server.WaitAssertion(() =>
            {
                Assert.That(Depot.GetSnapshot(SPlayer, station.Bench).ReadyTicket, Is.Zero);
                Assert.That(Depot.CollectReady(SPlayer, station.Bench, original.Item, ticket),
                    Is.EqualTo(FishingDepotResult.Unavailable));
                Assert.That(HandSys.IsHolding(SPlayer, original.Item), Is.True);
                AssertStockAndMaterials();
            });
        }
        finally
        {
            await Server.WaitPost(() =>
            {
                if (station != null)
                {
                    SUiSys.CloseUi(station.Bench, Key, SPlayer);
                    if (rival != default)
                        SUiSys.CloseUi(station.Bench, Key, rival);
                    if (!SEntMan.Deleted(station.Bench))
                        Server.System<PowerReceiverSystem>().SetPowerDisabled(station.Bench, false);
                }

                foreach (var held in new[] { blocker1, blocker2, original?.Item ?? default })
                {
                    if (held != default && !SEntMan.Deleted(held) && HandSys.IsHolding(SPlayer, held))
                        HandSys.TryDrop(SPlayer, held);
                }
                if (rivalSession.AttachedEntity == rival)
                    Server.PlayerMan.SetAttachedEntity(rivalSession, null);
            });
        }

        async Task Sync()
        {
            await RunTicks(20);
            await Pair.RunUntilSynced();
        }

        int[] LocalMaterials()
        {
            var storage = Server.System<Content.Shared.Materials.SharedMaterialStorageSystem>();
            return new[] { "Steel", "Plastic", "Wood" }
                .Select(id => storage.GetMaterialAmount(station.Bench, id, localOnly: true)).ToArray();
        }

        void AssertStockAndMaterials()
        {
            Assert.That(Containers.GetContainer(station.Rack, FishingDepotSystem.RodsContainer).ContainedEntities,
                Is.Empty);
            Assert.That(Containers.GetContainer(station.Rack, FishingDepotSystem.StockContainer).ContainedEntities,
                Is.EqualTo(new[] { spare }));
            Assert.That(LocalMaterials(), Is.EqualTo(materialsBefore));
            Assert.That(CountProto(station.Map, "ArcaneFishingRig"), Is.EqualTo(countBefore));
        }

        void AssertPreservedReady()
        {
            AssertReadyGraph(station, original, expectEmptyOrdinaryStock: false);
            AssertStockAndMaterials();
            Assert.That(HandSys.IsHolding(SPlayer, original.Item), Is.False);
            Assert.That(HandSys.IsHolding(SPlayer, blocker1), Is.True);
            Assert.That(HandSys.IsHolding(SPlayer, blocker2), Is.True);
            Assert.That(HandSys.TryGetEmptyHand(SPlayer, out _), Is.False);
            Assert.That(Depot.TryGetReadyOutput(SPlayer, station.Rack, out var item, out var liveTicket), Is.True);
            Assert.That(item, Is.EqualTo(original.Item));
            Assert.That(liveTicket, Is.EqualTo(ticket));
            AssertNoForeignClaim(station, original, rival, ticket);
        }
    }

    [Test]
    public async Task NativeMapSaveUnloadLoadRetainsOneSealedRigButNeverReissuesOwnerReceipt()
    {
        Station before = null!, after = null!;
        Rig original = null!, spare = null!, restored = null!, restoredSpare = null!;
        MapId? savedMap = null, loadedMap = null;
        var returnCoordinates = PlayerCoords;
        var path = new ResPath($"/Maps/Test/fishing-ready-{Guid.NewGuid():N}.yml");
        ulong ticket = 0;
        try
        {
            await Server.WaitAssertion(() =>
            {
                // Independent map, not the InteractionTest's tracked map. Leave no attached
                // avatar inside the saved graph; restore the same account to the loaded map later.
                var map = MapSystem.CreateMap(out var id);
                savedMap = id;
                var grid = MapSystem.CreateGridEntity(id);
                before = SpawnStation(map, id, grid);
            });
            await WaitForPower(before.Bench);
            await Server.WaitAssertion(() =>
            {
                original = DepositOriginal(before, "persisted-ready-original");
                spare = DepositOriginal(before, "persisted-ready-spare");
                StageAll(before, original, alreadyBegun: false);
                var plan = Depot.GetSnapshot(SPlayer, before.Bench);
                Assert.That(Depot.Commit(SPlayer, before.Bench, plan.DraftId, plan.Revision, requireOwnerReady: true),
                    Is.EqualTo(FishingDepotResult.Success));
                ticket = Depot.GetSnapshot(SPlayer, before.Bench).ReadyTicket;
                Assert.That(ticket, Is.Not.Zero);
                AssertReadyGraph(before, original, expectEmptyOrdinaryStock: false);
                Assert.That(Containers.GetContainer(before.Rack, FishingDepotSystem.RodsContainer).ContainedEntities,
                    Is.EqualTo(new[] { spare.Item }));
                Assert.That(Containers.GetContainer(before.Rack, FishingDepotSystem.StockContainer).ContainedEntities,
                    Is.EquivalentTo(spare.Parts.Values));

                Transform.SetCoordinates(SPlayer, SEntMan.GetCoordinates(returnCoordinates));
                PlayerCoords = returnCoordinates;
                var data = Server.ResolveDependency<IResourceManager>().UserData;
                data.CreateDir(path.Directory);
                var loader = Server.System<MapLoaderSystem>();
                Assert.That(loader.TrySaveMap(before.Id, path), Is.True);
                var yaml = data.ReadAllText(path);
                Assert.That(yaml, Does.Contain(FishingDepotSystem.ReadyContainer));
                Assert.That(yaml, Does.Contain(original.Identity));
                foreach (var (slot, _, _) in Parts)
                    Assert.That(yaml, Does.Contain(PartName(original.Identity, slot)));

                MapSystem.DeleteMap(before.Id);
                Assert.That(SEntMan.Deleted(before.Rack), Is.True);
                Assert.That(SEntMan.Deleted(original.Item), Is.True);
                foreach (var id in original.Parts.Values)
                    Assert.That(SEntMan.Deleted(id), Is.True);
            });
            await Server.WaitIdleAsync();
            await Server.WaitAssertion(() =>
            {
                var loader = Server.System<MapLoaderSystem>();
                Assert.That(loader.TryLoadMap(path, out var loaded, out var grids), Is.True);
                loadedMap = loaded!.Value.Comp.MapId;
                var grid = grids!.Single();
                var map = loaded.Value.Owner;
                after = new Station(map, loadedMap.Value, grid.Owner,
                    FindOne(map, "ArcaneFishingWorkbench"), FindOne(map, "ArcaneFishingTackleLoadingRack"));
                // Runtime UIDs change on native deserialization, unlike same-round collection.
                // Names are test-only identity fingerprints, not an authority or a persisted receipt.
                restored = FindRestoredRig(after, original);
                restoredSpare = FindRestoredRig(after, spare);
                Assert.That(restored.Item, Is.Not.EqualTo(original.Item));
                Assert.That(CountProto(map, "ArcaneFishingRig"), Is.EqualTo(2));
                AssertReadyGraph(after, restored, expectEmptyOrdinaryStock: false);
                Assert.That(Containers.GetContainer(after.Rack, FishingDepotSystem.RodsContainer).ContainedEntities,
                    Is.EqualTo(new[] { restoredSpare.Item }));
                Assert.That(Containers.GetContainer(after.Rack, FishingDepotSystem.StockContainer).ContainedEntities,
                    Is.EquivalentTo(restoredSpare.Parts.Values));
                Assert.That(Server.System<SharedDeviceLinkSystem>().GetLinkedSinks(
                    (after.Bench, SComp<DeviceLinkSourceComponent>(after.Bench)), FishingDepotSystem.SourcePort),
                    Is.EqualTo(new[] { after.Rack }));
                Transform.SetCoordinates(SPlayer, At(after.Grid, 0, 0));
                PlayerCoords = SEntMan.GetNetCoordinates(At(after.Grid, 0, 0));
            });
            await WaitForPower(after.Bench);
            await Server.WaitAssertion(() =>
            {
                var observed = Depot.GetSnapshot(SPlayer, after.Bench);
                Assert.That(observed.Status, Is.EqualTo(FishingDepotResult.Success));
                Assert.That(observed.ReadyOutput, Is.Null);
                Assert.That(observed.ReadyTicket, Is.Zero);
                Assert.That(observed.RecoverAtDepot, Is.False);
                Assert.That(Depot.TryGetReadyOutput(SPlayer, after.Rack, out _, out _), Is.False);
                Assert.That(Depot.CollectReady(SPlayer, after.Rack, restored.Item, ticket), Is.EqualTo(FishingDepotResult.Unavailable));
                Assert.That(GetRecoveryVerbs(after.Rack, SPlayer), Is.Empty);
                Assert.That(Depot.GetRackStock(SPlayer, after.Rack).Rows.Select(x => x.Item),
                    Is.EquivalentTo(restoredSpare.Parts.Values.Append(restoredSpare.Item)));
                Assert.That(Containers.Remove(restored.Item, ReadyBin(after)), Is.False);
                Assert.That(Containers.Remove(restored.Parts[FishingRigSlot.Body],
                    Containers.GetContainer(restored.Item, "fishing-body")), Is.False);
                // Native SaveLoad loads the physical graph, not the process's in-memory receipt.
                // A legitimate fresh plan must fail closed instead of assigning the unknown rod or spawning a copy.
                StageAll(after, restoredSpare, alreadyBegun: false);
                var plan = Depot.GetSnapshot(SPlayer, after.Bench);
                Assert.That(Depot.Commit(SPlayer, after.Bench, plan.DraftId, plan.Revision, requireOwnerReady: true),
                    Is.EqualTo(FishingDepotResult.OutputOccupied));
                Assert.That(Depot.GetSnapshot(SPlayer, after.Bench).ReadyTicket, Is.Zero);
                Assert.That(Depot.Cancel(SPlayer, after.Bench, plan.DraftId, plan.Revision), Is.EqualTo(FishingDepotResult.Success));
                Assert.That(CountProto(after.Map, "ArcaneFishingRig"), Is.EqualTo(2));
                AssertReadyGraph(after, restored, expectEmptyOrdinaryStock: false);
                Assert.That(Containers.GetContainer(after.Rack, FishingDepotSystem.RodsContainer).ContainedEntities,
                    Is.EqualTo(new[] { restoredSpare.Item }));
                Assert.That(Containers.GetContainer(after.Rack, FishingDepotSystem.StockContainer).ContainedEntities,
                    Is.EquivalentTo(restoredSpare.Parts.Values));
                Assert.That(HandSys.IsHolding(SPlayer, restored.Item), Is.False);
            });
        }
        finally
        {
            await Server.WaitPost(() =>
            {
                if (!SEntMan.Deleted(SPlayer))
                {
                    Transform.SetCoordinates(SPlayer, SEntMan.GetCoordinates(returnCoordinates));
                    PlayerCoords = returnCoordinates;
                }
                if (savedMap is { } source && MapSystem.MapExists(source))
                    MapSystem.DeleteMap(source);
                if (loadedMap is { } loaded && MapSystem.MapExists(loaded))
                    MapSystem.DeleteMap(loaded);
            });
        }
    }

    private Station SpawnStation(EntityUid map, MapId id, Entity<MapGridComponent> grid, bool linkRack = true)
    {
        var gas = new float[Atmospherics.AdjustedNumberOfGases];
        gas[(int) Gas.Oxygen] = 21.824779f;
        gas[(int) Gas.Nitrogen] = 82.10312f;
        Server.System<AtmosphereSystem>().SetMapAtmosphere(map, false, new GasMixture(gas, Atmospherics.T20C));
        var tile = new Tile(TileMan["Plating"].TileId);
        var tiles = new List<(Vector2i, Tile)>();
        for (var x = -4; x <= 3; x++)
        for (var y = -3; y <= 3; y++)
            tiles.Add((new Vector2i(x, y), tile));
        MapSystem.SetTiles(grid.Owner, grid.Comp, tiles);
        Transform.SetCoordinates(SPlayer, At(grid.Owner, 0, 0));
        PlayerCoords = SEntMan.GetNetCoordinates(At(grid.Owner, 0, 0));
        for (var x = -3; x <= 2; x++)
            SSpawnAtPosition("CableApcExtension", At(grid.Owner, x, 0));
        SSpawnAtPosition("APCHyperCapacity", At(grid.Owner, -2, 0));
        var bench = SSpawnAtPosition("ArcaneFishingWorkbench", At(grid.Owner, 1, 0));
        var rack = SSpawnAtPosition("ArcaneFishingTackleLoadingRack", At(grid.Owner, 0, 1));
        var station = new Station(map, id, grid.Owner, bench, rack);
        Assert.That(SComp<MetaDataComponent>(bench).EntityPrototype?.ID, Is.EqualTo("ArcaneFishingWorkbench"));
        Assert.That(SComp<MetaDataComponent>(rack).EntityPrototype?.ID, Is.EqualTo("ArcaneFishingTackleLoadingRack"));
        Assert.That(SComp<FishingTackleDepotComponent>(rack).OwnerReadyRecovery, Is.True);
        Assert.That(ReadyBin(station), Is.TypeOf<Robust.Shared.Containers.Container>());
        Assert.That(SComp<TransformComponent>(rack).Anchored, Is.True);
        Assert.That(Server.System<FishingWorkbenchSystem>().GetInstalledTier(bench), Is.GreaterThanOrEqualTo(1));
        if (linkRack)
            Assert.That(ToggleRack(station), Is.True);
        return station;
    }

    private Rig DepositOriginal(Station station, string identity)
    {
        var metadata = Server.System<MetaDataSystem>();
        var item = SSpawnAtPosition("ArcaneFishingRig", At(station.Grid, 0, 0));
        metadata.SetEntityName(item, identity);
        Deposit(item);
        var parts = new Dictionary<FishingRigSlot, EntityUid>();
        foreach (var (slot, prototype, _) in Parts)
        {
            var part = SSpawnAtPosition(prototype, At(station.Grid, 0, 0));
            metadata.SetEntityName(part, PartName(identity, slot));
            Deposit(part);
            parts.Add(slot, part);
        }
        return new Rig(item, identity, parts);

        void Deposit(EntityUid uid)
        {
            Assert.That(HandSys.TryPickupAnyHand(SPlayer, uid, animate: false), Is.True);
            Assert.That(Depot.TryDeposit(SPlayer, station.Rack, uid), Is.EqualTo(FishingDepotResult.Success));
            Assert.That(HandSys.IsHolding(SPlayer, uid), Is.False);
        }
    }

    [TestCase(1f, false)]
    [TestCase(1.75f, true)]
    public async Task RearSpinPairUsesExactPortraitsAndHonestPartialBoard(float scale, bool compact)
    {
        const string rear = "ArcaneFishingTackleReelRearSpin";
        const string stronger = "ArcaneFishingTackleLineMono018";
        const string oldReel = "ArcaneFishingTackleReelOpenSpin";
        const string oldLine = "ArcaneFishingTackleLineMono";
        const string oldReelName = "native-pair-old-reel";
        const string oldLineName = "native-pair-old-line";
        const string rearName = "native-pair-rear-reel";
        const string strongName = "native-pair-strong-line";
        Station station = null!;
        Rig original = null!;
        EntityUid rearUid = default, strongUid = default;
        NetEntity netBench = default, netRig = default, netRear = default, netStrong = default, netOldReel = default, netOldLine = default;
        var oldScale = 0f;
        var oldAuto = true;
        var oldCulture = "";
        await Client.WaitAssertion(() =>
        {
            oldScale = Client.CfgMan.GetCVar(Robust.Shared.CVars.DisplayUIScale);
            oldAuto = Client.CfgMan.GetCVar(Robust.Shared.CVars.ResAutoScaleEnabled);
            oldCulture = Client.CfgMan.GetCVar(Robust.Shared.CVars.LocCultureName);
        });
        try
        {
            await Client.WaitPost(() =>
            {
                Client.CfgMan.SetCVar(Robust.Shared.CVars.ResAutoScaleEnabled, false);
                Client.CfgMan.SetCVar(Robust.Shared.CVars.DisplayUIScale, scale);
                Client.CfgMan.SetCVar(Robust.Shared.CVars.LocCultureName, compact ? "ru-RU" : "en-US");
            });
            await RunTicks(8);
            await Client.WaitAssertion(() => Assert.That(
                Client.ResolveDependency<Robust.Shared.Localization.ILocalizationManager>().DefaultCulture!.Name,
                Is.EqualTo(compact ? "ru-RU" : "en-US")));
            await Server.WaitAssertion(() =>
            {
                station = SpawnStation(MapData.MapUid, MapData.MapId, MapData.Grid);
                netBench = SEntMan.GetNetEntity(station.Bench);
            });
            await WaitForPower(station.Bench);
            await Server.WaitAssertion(() =>
            {
                var rig = SSpawnAtPosition("ArcaneFishingRig", At(station.Grid, 0, 0));
                Deposit(rig);
                var parts = new Dictionary<FishingRigSlot, EntityUid>();
                foreach (var (slot, proto, _) in Parts)
                {
                    var item = SSpawnAtPosition(slot == FishingRigSlot.Body ? "ArcaneFishingBodyFloatTele" : proto,
                        At(station.Grid, 0, 0));
                    Server.System<MetaDataSystem>().SetEntityName(item, slot switch
                    {
                        FishingRigSlot.Reel => oldReelName,
                        FishingRigSlot.Line => oldLineName,
                        _ => PartName("native-pair", slot),
                    });
                    Deposit(item);
                    parts.Add(slot, item);
                }
                original = new Rig(rig, "native-pair", parts);
                StageAll(station, original, alreadyBegun: false);
                var plan = Depot.GetSnapshot(SPlayer, station.Bench);
                Assert.That(Depot.Commit(SPlayer, station.Bench, plan.DraftId, plan.Revision, requireOwnerReady: true),
                    Is.EqualTo(FishingDepotResult.Success));
                var ready = Depot.GetSnapshot(SPlayer, station.Bench);
                Assert.That(Depot.CollectReady(SPlayer, station.Rack, rig, ready.ReadyTicket),
                    Is.EqualTo(FishingDepotResult.Success));
                var rigs = Server.System<Content.Arcane.Server.Fishing.FishingRigSystem>();
                Assert.That(rigs.TryCaptureFloatRig(rig, out var baseline), Is.True);
                Assert.That(baseline.Balance.LoadedLineM, Is.EqualTo(65));
                Assert.That(Depot.TryDeposit(SPlayer, station.Rack, rig), Is.EqualTo(FishingDepotResult.Success));
                rearUid = SSpawnAtPosition(rear, At(station.Grid, 0, 0));
                strongUid = SSpawnAtPosition(stronger, At(station.Grid, 0, 0));
                Server.System<MetaDataSystem>().SetEntityName(rearUid, rearName);
                Server.System<MetaDataSystem>().SetEntityName(strongUid, strongName);
                Deposit(rearUid);
                Deposit(strongUid);
                netRig = SEntMan.GetNetEntity(rig);
                netRear = SEntMan.GetNetEntity(rearUid);
                netStrong = SEntMan.GetNetEntity(strongUid);
                netOldReel = SEntMan.GetNetEntity(parts[FishingRigSlot.Reel]);
                netOldLine = SEntMan.GetNetEntity(parts[FishingRigSlot.Line]);
            });

            // Real powered AlternativeVerb -> owner-bound BUI -> actual keyboard row/slot choices.
            await OpenActualAssembly(station);
            await Fit();
            await ChooseRow(netRig);
            await WaitForDraft(station);
            await Sync();
            await ChooseSlot(FishingRigSlot.Terminal);
            await AssertInstalledStats(retail: false, keyboard: false);
            await ChooseSlot(FishingRigSlot.Float);
            await AssertInstalledStats(retail: false, keyboard: false);
            await ChooseSlot(FishingRigSlot.Accessory);
            await AssertInstalledStats(retail: false, keyboard: false);
            await ChooseSlot(FishingRigSlot.Reel);
            await AssertInstalledStats(retail: false, keyboard: true);
            await ChooseSlot(FishingRigSlot.Line);
            await AssertInstalledStats(retail: true, keyboard: false);
            await ChooseSlot(FishingRigSlot.Reel);
            await Client.WaitAssertion(() =>
            {
                var board = Descendants(GetWindow<FishingDepotWindow>()).OfType<FishingDepotBoard>().Single();
                Assert.That(board.HasUsableProfile, Is.True);
                Assert.That(board.HasPartialProfile, Is.False, "Old exact TeleFloat/OpenSpin/Mono diagram stays intact.");
                Assert.That(Row(netRear).Children.SelectMany(Descendants).OfType<TextureRect>()
                    .Single().Texture, Is.SameAs(Portrait("reel", rear)));
            });
            await ChooseRow(netRear);
            await Sync();
            await AssertComparison("reel", oldReel, rear, oldReelName, rearName, capacityChange: false);
            await AssertRearBoard();
            await ClickText("fishing-depot-stage");
            await Sync();
            await Server.WaitAssertion(() =>
            {
                var state = Depot.GetSnapshot(SPlayer, station.Bench);
                Assert.That(state.Slots.Single(s => s.Slot == FishingRigSlot.Reel).Proposed?.Item, Is.EqualTo(netRear));
                Assert.That(state.Slots.Single(s => s.Slot == FishingRigSlot.Line).Proposed?.Item, Is.EqualTo(netOldLine));
                Assert.That(Containers.GetContainer(original.Item, "fishing-reel").ContainedEntities,
                    Is.EqualTo(new[] { original.Parts[FishingRigSlot.Reel] }), "Staging does not replace a mounted UID.");
            });

            await ChooseSlot(FishingRigSlot.Line);
            await Client.WaitAssertion(() => Assert.That(Row(netStrong).Children.SelectMany(Descendants)
                .OfType<TextureRect>().Single().Texture, Is.SameAs(Portrait("line", stronger))));
            await ChooseRow(netStrong);
            await Sync();
            await AssertComparison("line", oldLine, stronger, oldLineName, strongName, capacityChange: true);
            await AssertRearBoard();
            await ClickText("fishing-depot-stage");
            await Sync();
            await ClickText("fishing-depot-commit");
            await Sync();
            await Server.WaitAssertion(() =>
            {
                var state = Depot.GetSnapshot(SPlayer, station.Bench);
                Assert.That(state.ReadyTicket, Is.Not.Zero);
                Assert.That(state.ReadyOutput, Is.EqualTo(netRig));
                Assert.That(ReadyBin(station).ContainedEntities, Is.EqualTo(new[] { original.Item }));
            });
            await ClickText("fishing-depot-collect");
            await Sync();
            await CloseBui(Key, netBench);
            await Sync();
            await Server.WaitAssertion(() =>
            {
                Assert.That(HandSys.IsHolding(SPlayer, original.Item), Is.True);
                var rigs = Server.System<Content.Arcane.Server.Fishing.FishingRigSystem>();
                Assert.That(rigs.TryCaptureFloatRig(original.Item, out var actual), Is.True);
                Assert.That(actual.Reel, Is.EqualTo(rearUid));
                Assert.That(actual.Line, Is.EqualTo(strongUid));
                Assert.That(actual.Float, Is.EqualTo(original.Parts[FishingRigSlot.Float]));
                Assert.That(actual.Balance.LoadedLineM, Is.EqualTo(75));
                Assert.That(Depot.TryDeposit(SPlayer, station.Rack, original.Item), Is.EqualTo(FishingDepotResult.Success));
            });

            await OpenActualAssembly(station);
            await Fit();
            await ChooseRow(netRig);
            await WaitForDraft(station);
            await Sync();
            uint reopenedRevision = 0;
            await Server.WaitAssertion(() => reopenedRevision = Depot.GetSnapshot(SPlayer, station.Bench).Revision);
            await ChooseSlot(FishingRigSlot.Reel);
            await AssertRearBoard();
            // The returned old physical parts must still use their own images. Each mixed preview
            // remains structurally selectable but explicitly denies measured capacity, not fake incompatibility.
            await ChooseRow(netOldReel);
            await Sync();
            await AssertComparison("reel", rear, oldReel, rearName, oldReelName, capacityChange: false);
            await ChooseSlot(FishingRigSlot.Line);
            await ChooseRow(netOldLine);
            await Sync();
            await AssertComparison("line", stronger, oldLine, strongName, oldLineName, capacityChange: false);
            await AssertRearBoard();
            await Server.WaitAssertion(() =>
            {
                var state = Depot.GetSnapshot(SPlayer, station.Bench);
                Assert.That(state.Revision, Is.EqualTo(reopenedRevision), "A preview cannot alter the real draft or physical slots.");
                Assert.That(state.Slots.Single(s => s.Slot == FishingRigSlot.Reel).Installed?.Item, Is.EqualTo(netRear));
                Assert.That(state.Slots.Single(s => s.Slot == FishingRigSlot.Line).Installed?.Item, Is.EqualTo(netStrong));
                Assert.That(Containers.GetContainer(original.Item, "fishing-reel").ContainedEntities, Is.EqualTo(new[] { rearUid }));
                Assert.That(Containers.GetContainer(original.Item, "fishing-line").ContainedEntities, Is.EqualTo(new[] { strongUid }));
            });
        }
        finally
        {
            if (station is not null)
                await Server.WaitPost(() => SUiSys.CloseUi(station.Bench, Key, SPlayer));
            await Client.WaitPost(() =>
            {
                Client.ResolveDependency<IInputManager>().ReleaseAllKeys();
                Client.CfgMan.SetCVar(Robust.Shared.CVars.LocCultureName, oldCulture);
                Client.CfgMan.SetCVar(Robust.Shared.CVars.ResAutoScaleEnabled, oldAuto);
                Client.CfgMan.SetCVar(Robust.Shared.CVars.DisplayUIScale, oldScale);
            });
        }

        void Deposit(EntityUid item)
        {
            Assert.That(HandSys.TryPickupAnyHand(SPlayer, item, animate: false), Is.True);
            Assert.That(Depot.TryDeposit(SPlayer, station.Rack, item), Is.EqualTo(FishingDepotResult.Success));
        }

        async Task Sync()
        {
            await RunTicks(20);
            await Pair.RunUntilSynced();
        }

        async Task Fit()
        {
            if (compact)
                await Client.WaitPost(() =>
                {
                    var window = GetWindow<FishingDepotWindow>();
                    window.SetSize = new Vector2(390, 285);
                    window.FitWindow();
                });
            await RunTicks(8);
            await Client.WaitAssertion(() => Assert.That(GetWindow<FishingDepotWindow>().UIScale,
                Is.EqualTo(scale).Within(0.001f)));
        }

        FishingDepotBoardButton Row(NetEntity uid) => Descendants(GetWindow<FishingDepotWindow>())
            .OfType<FishingDepotBoardButton>().Single(button => button.Item == uid);

        async Task ChooseRow(NetEntity uid)
        {
            Button row = null!;
            await Client.WaitAssertion(() => row = Row(uid));
            await ActivateControl(row);
            await Sync();
        }

        async Task ChooseSlot(FishingRigSlot slot)
        {
            Button button = null!;
            await Client.WaitAssertion(() =>
            {
                // The actual shortcut uses the short terminal label; SlotName is its full tooltip/inspector title.
                var label = slot == FishingRigSlot.Terminal
                    ? Loc.GetString("fishing-depot-slot-terminal-short")
                    : FishingDepotWindow.SlotName(slot);
                button = Descendants(GetWindow<FishingDepotWindow>()).OfType<FishingDepotBoardButton>()
                    .Single(x => x.Item == null && x.VisibleInTree && x.CanKeyboardFocus && x.Text == label);
            });
            await ActivateControl(button);
            await Sync();
        }

        async Task ClickText(string key)
        {
            Button button = null!;
            await Client.WaitAssertion(() => button = Descendants(GetWindow<FishingDepotWindow>()).OfType<Button>()
                .Single(x => x.VisibleInTree && x.CanKeyboardFocus && x.Text == Loc.GetString(key)));
            await ActivateControl(button);
        }

        async Task ActivateControl(Button button)
        {
            await Client.WaitAssertion(() =>
            {
                Assert.That(button.VisibleInTree && !button.Disabled, Is.True);
                button.GrabKeyboardFocus();
            });
            await ClickControl(button, EngineKeyFunctions.TextSubmit);
        }

        Robust.Client.Graphics.Texture Portrait(string category, string proto)
        {
            var cache = Client.ResolveDependency<Robust.Client.ResourceManagement.IResourceCache>();
            var texture = cache.GetResource<Robust.Client.ResourceManagement.TextureResource>(
                $"/Textures/_Arcane/Interface/Fishing/GearPreviews/{category}/{proto}.png", useFallback: false).Texture;
            Assert.That(texture.Size, Is.EqualTo(new Vector2i(128, 128)));
            return texture;
        }

        async Task AssertInstalledStats(bool retail, bool keyboard)
        {
            if (compact)
                await ClickText("fishing-depot-compact-details");
            await Sync();
            RichTextLabel stats = null!;
            ScrollContainer scroll = null!;
            await Client.WaitAssertion(() =>
            {
                var window = GetWindow<FishingDepotWindow>();
                stats = VisibleNamed<RichTextLabel>(window, "FishingDepotCurrentStats");
                Assert.That(stats.CanKeyboardFocus, Is.True);
                Assert.That(stats.Width, Is.Positive);
                Assert.That(stats.Height, Is.Positive);
                var culture = Client.ResolveDependency<Robust.Shared.Localization.ILocalizationManager>().DefaultCulture
                              ?? System.Globalization.CultureInfo.InvariantCulture;
                var text = stats.GetMessage();
                Assert.That(text, Does.Contain(Loc.GetString("fishing-depot-break-known",
                    ("value", 0.9.ToString("G", culture)), ("part", Loc.GetString("fishing-depot-break-line")))));
                Assert.That(text, Does.Contain(Loc.GetString("fishing-depot-rear-pair-capacity", ("length", "65"))));
                Assert.That(text, Does.Contain(Loc.GetString("fishing-depot-base-cast-known",
                    ("tiles", 10.1.ToString("G", culture)), ("metres", 20.2.ToString("G", culture)))));
                Assert.That(text, Does.Contain(Loc.GetString("fishing-depot-rig-support",
                    ("status", Loc.GetString("fishing-depot-float-supported")))));
                Assert.That(text, Does.Contain(Loc.GetString("fishing-depot-rig-value",
                    ("label", Loc.GetString("fishing-depot-rig-retrieve")), ("value", 1.7.ToString("G", culture)))));
                if (retail)
                    Assert.That(text, Does.Contain(Loc.GetString("fishing-depot-line-spool",
                        ("length", 137.16.ToString("G", culture)))));
                for (var parent = stats.Parent; parent != null; parent = parent.Parent)
                {
                    if (parent is not ScrollContainer { VisibleInTree: true, VScrollEnabled: true } viewport ||
                        viewport.Height <= 0)
                        continue;
                    scroll = viewport;
                    break;
                }
                Assert.That(scroll, Is.Not.Null, "Current details must remain inside the actual scrolling inspector.");
                Assert.That(scroll.Height, Is.GreaterThanOrEqualTo(80f), "Current stats require a multi-line viewport at real UI scale.");
                if (compact)
                    Assert.That(window.Height, Is.GreaterThanOrEqualTo(Math.Min(390f, window.Root!.Height - 18f) - 2f));
                TestContext.Progress.WriteLine($"Actual current stats {scale:0.##}: root={window.Root!.Size}, window={window.Size}, inspector={scroll.Size}, stats={stats.Size}.");
                if (keyboard)
                {
                    var help = Descendants(window).OfType<Button>().Single(button => button.VisibleInTree &&
                        button.Text == Loc.GetString("fishing-depot-comparison-info"));
                    help.GrabKeyboardFocus();
                    Assert.That(UiMan.KeyboardFocused, Is.SameAs(help));
                }
            });
            if (keyboard)
            {
                // Real reverse Tab from About stats reaches current assembly metrics even with no candidate.
                await PressStatsKey(Keyboard.Key.Tab, shift: true);
                await Client.WaitAssertion(() =>
                {
                    Assert.That(UiMan.KeyboardFocused, Is.SameAs(stats));
                    var top = stats.GlobalPosition.Y - scroll.GlobalPosition.Y;
                    Assert.That(top, Is.GreaterThanOrEqualTo(-2f));
                    Assert.That(top, Is.LessThan(scroll.Height), "The first line of current stats is in the viewport.");
                });
                for (var i = 0; i < 32; i++)
                {
                    var reached = false;
                    await Client.WaitAssertion(() =>
                    {
                        Assert.That(UiMan.KeyboardFocused, Is.SameAs(stats));
                        reached = stats.GlobalPosition.Y - scroll.GlobalPosition.Y + stats.Height <= scroll.Height + 2f;
                    });
                    if (reached)
                        break;
                    await PressStatsKey(Keyboard.Key.Down);
                }
                await Client.WaitAssertion(() =>
                {
                    Assert.That(UiMan.KeyboardFocused, Is.SameAs(stats));
                    var bottom = stats.GlobalPosition.Y - scroll.GlobalPosition.Y + stats.Height;
                    Assert.That(bottom, Is.Positive);
                    Assert.That(bottom, Is.LessThanOrEqualTo(scroll.Height + 2f),
                        "Every line of current stats is reachable by keyboard.");
                });
            }
            if (compact)
                await ClickText("fishing-depot-compact-details");
        }

        async Task PressStatsKey(Keyboard.Key key, bool shift = false)
        {
            await Client.WaitPost(() =>
            {
                var input = Client.ResolveDependency<IInputManager>();
                if (shift)
                    input.KeyDown(new KeyEventArgs(Keyboard.Key.Shift, false, false, false, true, false, 0));
                input.KeyDown(new KeyEventArgs(key, false, false, false, shift, false, 0));
            });
            await RunTicks(1);
            await Client.WaitPost(() =>
            {
                var input = Client.ResolveDependency<IInputManager>();
                input.KeyUp(new KeyEventArgs(key, false, false, false, shift, false, 0));
                if (shift)
                    input.KeyUp(new KeyEventArgs(Keyboard.Key.Shift, false, false, false, false, false, 0));
            });
            await RunTicks(3);
        }

        async Task AssertComparison(string category, string installed, string proposed, string existingName,
            string nextName, bool capacityChange)
        {
            await Client.WaitAssertion(() =>
            {
                var window = GetWindow<FishingDepotWindow>();
                var controls = Descendants(window).ToArray();
                var currentTexture = Portrait(category, installed);
                var proposedTexture = Portrait(category, proposed);
                Assert.That(currentTexture, Is.Not.SameAs(proposedTexture));
                var comparison = controls.OfType<RichTextLabel>().Single(label => label.VisibleInTree &&
                    label.GetMessage().Contains(existingName, StringComparison.Ordinal) &&
                    label.GetMessage().Contains(nextName, StringComparison.Ordinal) &&
                    label.GetMessage().Contains(capacityChange
                        ? Loc.GetString("fishing-depot-rig-from-unknown", ("value",
                            Loc.GetString("fishing-depot-rear-pair-capacity", ("length", "75"))))
                        : Loc.GetString("fishing-depot-rear-pair-capacity-unknown"), StringComparison.Ordinal));
                var culture = Client.ResolveDependency<Robust.Shared.Localization.ILocalizationManager>().DefaultCulture
                              ?? System.Globalization.CultureInfo.InvariantCulture;
                Assert.That(comparison.GetMessage(), Does.Contain(capacityChange
                    ? Loc.GetString("fishing-depot-base-cast-known", ("tiles", 10.1.ToString("G", culture)),
                        ("metres", 20.2.ToString("G", culture)))
                    : Loc.GetString("fishing-depot-base-cast-unknown")));
                Assert.That(comparison.Parent!.Children.OfType<TextureRect>().Single().Texture,
                    Is.SameAs(proposedTexture), "Actual proposed portrait beside comparison, not row or shortcut.");
                Assert.That(controls.OfType<TextureRect>().Any(icon => icon.VisibleInTree &&
                    ReferenceEquals(icon.Texture, currentTexture) && icon.Parent != null &&
                    Descendants(icon.Parent).OfType<RichTextLabel>().Any(label => label.GetMessage() == existingName)),
                    Is.True, "Actual installed detail portrait must match the installed named item.");
                Assert.That(controls.OfType<RichTextLabel>().Any(label => label.VisibleInTree &&
                    label.GetMessage() == Loc.GetString("fishing-depot-stock-icon-fallback")), Is.False);
            });
        }

        async Task AssertRearBoard()
        {
            await Client.WaitAssertion(() =>
            {
                var board = Descendants(GetWindow<FishingDepotWindow>()).OfType<FishingDepotBoard>().Single();
                Assert.That(board.HasUsableProfile, Is.True);
                Assert.That(board.HasPartialProfile, Is.True);
                Assert.That(Descendants(board).OfType<RichTextLabel>().Single().GetMessage(),
                    Does.Contain(Loc.GetString("fishing-depot-profile-partial")));
                var exactCallout = Descendants(board).OfType<TextureRect>().Single(image =>
                    ReferenceEquals(image.Texture, Portrait("reel", rear)));
                Assert.That(exactCallout.Visible, Is.True, "The board retains the exact 128px reel callout.");
                Assert.That(board.VisibleInTree, Is.EqualTo(!compact),
                    "Compact 175% uses slot/detail portraits instead of claiming the large board is drawn.");
            });
        }

        static IEnumerable<Control> Descendants(Control control)
        {
            foreach (var child in control.Children)
            {
                yield return child;
                foreach (var descendant in Descendants(child))
                    yield return descendant;
            }
        }
    }

    [TestCase(1f, false, "en-US")]
    [TestCase(1.75f, true, "ru-RU")]
    public async Task WorkbenchIncompatiblePartReasonIsKeyboardReadableWithoutStaging(float scale, bool compact, string culture)
    {
        const string longName = "Катушка для телескопической удочки с очень длинным названием: проверка видимости причины " +
                                "несовместимости при прокрутке списка рыболовных принадлежностей от самого начала " +
                                "до последней строки в маленьком окне станка с увеличенным интерфейсом; " +
                                "полное название физической детали в накопителе";
        const string reasonKey = "fishing-depot-incompatible";
        const string readerName = "FishingDepotUnavailablePartStatus";
        Station station = null!;
        Rig original = null!;
        EntityUid spare = default;
        NetEntity netRod = default, netBody = default, netReel = default, netFloat = default, netBlocked = default;
        FishingDepotSnapshot unchanged = null!;
        FishingDepotComparisonText reader = null!;
        ScrollContainer scroll = null!;
        var oldScale = 0f;
        var oldAuto = true;
        var oldCulture = "";
        await Client.WaitAssertion(() =>
        {
            oldScale = Client.CfgMan.GetCVar(Robust.Shared.CVars.DisplayUIScale);
            oldAuto = Client.CfgMan.GetCVar(Robust.Shared.CVars.ResAutoScaleEnabled);
            oldCulture = Client.CfgMan.GetCVar(Robust.Shared.CVars.LocCultureName);
        });

        try
        {
            await Client.WaitAssertion(() =>
            {
                Client.CfgMan.SetCVar(Robust.Shared.CVars.ResAutoScaleEnabled, false);
                Client.CfgMan.SetCVar(Robust.Shared.CVars.DisplayUIScale, scale);
                Client.CfgMan.SetCVar(Robust.Shared.CVars.LocCultureName, culture);
                Assert.That(Client.ResolveDependency<Robust.Shared.Localization.ILocalizationManager>().DefaultCulture!.Name,
                    Is.EqualTo(culture));
            });
            await RunTicks(8);
            await Server.WaitAssertion(() => station = SpawnStation(MapData.MapUid, MapData.MapId, MapData.Grid));
            await WaitForPower(station.Bench);
            await Server.WaitAssertion(() =>
            {
                original = DepositOriginal(station, "incompatible-reader-original");
                netRod = SEntMan.GetNetEntity(original.Item);
                netBody = SEntMan.GetNetEntity(original.Parts[FishingRigSlot.Body]);
                netReel = SEntMan.GetNetEntity(original.Parts[FishingRigSlot.Reel]);
                netFloat = SEntMan.GetNetEntity(original.Parts[FishingRigSlot.Float]);
                spare = SSpawnAtPosition("ArcaneFishingTackleReelLowCast", At(station.Grid, 0, 0));
                Server.System<MetaDataSystem>().SetEntityName(spare, longName);
                Assert.That(HandSys.TryPickupAnyHand(SPlayer, spare, animate: false), Is.True);
                Assert.That(Depot.TryDeposit(SPlayer, station.Rack, spare), Is.EqualTo(FishingDepotResult.Success));
                Assert.That(HandSys.IsHolding(SPlayer, spare), Is.False);
                netBlocked = SEntMan.GetNetEntity(spare);
            });
            await OpenActualAssembly(station);
            if (compact)
            {
                await Client.WaitPost(() =>
                {
                    var window = GetWindow<FishingDepotWindow>();
                    window.SetSize = new Vector2(390, 285);
                    window.FitWindow();
                });
                await RunTicks(8);
            }

            // Stage the actual grade-one Wood and actual Float so the rated Bottom/Spin
            // LowCast is genuinely incompatible by technique, not an arbitrary numerical grade.
            await Activate(() => Row(netRod));
            await WaitForDraft(station);
            await Sync();
            await Activate(() => Row(netBody));
            await Activate(() => FieldButton("_stage"));
            await Sync();
            await Activate(() => (Button) ReadField<System.Collections.IDictionary>(
                GetWindow<FishingDepotWindow>(), "_shortcutButtons")[FishingRigSlot.Float]!);
            await Activate(() => Row(netFloat));
            await Activate(() => FieldButton("_stage"));
            await Sync();
            await Activate(() => (Button) ReadField<System.Collections.IDictionary>(
                GetWindow<FishingDepotWindow>(), "_shortcutButtons")[FishingRigSlot.Reel]!);
            await RunTicks(4);
            await Server.WaitAssertion(() =>
            {
                unchanged = Depot.GetSnapshot(SPlayer, station.Bench);
                Assert.That(unchanged.Status, Is.EqualTo(FishingDepotResult.Success));
                Assert.That(unchanged.DraftId, Is.Not.Zero);
                Assert.That(unchanged.SelectedRig, Is.EqualTo(netRod));
                Assert.That(unchanged.Revision, Is.EqualTo(2));
                Assert.That(unchanged.Slots.Single(slot => slot.Slot == FishingRigSlot.Body).Proposed?.Item, Is.EqualTo(netBody));
                Assert.That(unchanged.Slots.Single(slot => slot.Slot == FishingRigSlot.Float).Proposed?.Item, Is.EqualTo(netFloat));
                Assert.That(unchanged.Slots.Single(slot => slot.Slot == FishingRigSlot.Reel).Proposed, Is.Null);
                Assert.That(unchanged.Inventory.Single(row => row.Item == netBlocked).StageResult, Is.EqualTo(FishingDepotResult.Incompatible));
                Assert.That(unchanged.Inventory.Single(row => row.Item == netReel).StageResult, Is.EqualTo(FishingDepotResult.Success));
                Assert.That(Containers.GetContainer(original.Item, "fishing-body").ContainedEntities, Is.Empty);
                Assert.That(Containers.GetContainer(original.Item, "fishing-reel").ContainedEntities, Is.Empty);
            });
            await Client.WaitAssertion(() =>
            {
                var window = GetWindow<FishingDepotWindow>();
                Assert.That(window.UIScale, Is.EqualTo(scale).Within(.001f));
                Assert.That(ReadField<bool>(window, "_compactCatalogue"), Is.EqualTo(compact));
                Assert.That(Rows().Select(row => row.Item), Is.EqualTo(new NetEntity?[] { netReel }));
            });
            if (compact)
                await Activate(() => FieldButton("_filtersDisclosure"));
            await Activate(() => FieldButton("_compatible"));
            await RunTicks(8);
            await Client.WaitAssertion(() =>
            {
                var window = GetWindow<FishingDepotWindow>();
                // Both rows are visible in the correct max-drag order when the filter is off.
                Assert.That(Rows().Select(row => row.Item), Is.EqualTo(new NetEntity?[] { netBlocked, netReel }));
                var unavailable = Row(netBlocked);
                Assert.That(unavailable.VisibleInTree && unavailable.Disabled, Is.True);
                Assert.That(Row(netReel).Disabled, Is.False);
                reader = VisibleNamed<FishingDepotComparisonText>(unavailable, readerName);
                Assert.That(reader.CanKeyboardFocus, Is.True);
                Assert.That(reader.GetMessage(), Is.EqualTo($"{longName}\n{Loc.GetString(reasonKey)}"));
                for (var parent = reader.Parent; parent != null; parent = parent.Parent)
                {
                    if (parent is not ScrollContainer { VScrollEnabled: true } enabled || enabled.Height <= 0)
                        continue;
                    scroll = enabled;
                    break;
                }
                Assert.That(scroll, Is.Not.Null);
                Assert.That(scroll.Height, Is.GreaterThanOrEqualTo(80f), "A readable multi-line viewport is required, not a one-line sliver.");
                if (compact)
                    Assert.That(window.Height, Is.GreaterThanOrEqualTo(Math.Min(390f, window.Root!.Height - 18f) - 2f));
                if (compact)
                    Assert.That(reader.Height, Is.GreaterThan(scroll.Height + 1f),
                        "The supported minimum at 175% must actually need scrolling for the long part reason.");
                TestContext.Progress.WriteLine($"Actual disabled part {scale:0.##}: root={window.Root!.Size}, window={window.Size}, reader={reader.Size}, inspector={scroll.Size}.");
                // Start on the existing sort control; the reason itself must be reached
                // through physical Tab dispatch, never direct programmatic focus.
                FieldButton("_sort").GrabKeyboardFocus();
            });
            await Press(Keyboard.Key.Tab);
            await RunTicks(4);
            await Client.WaitAssertion(() => Assert.That(UiMan.KeyboardFocused, Is.SameAs(reader)));
            await ReadToEdge(down: true);
            await ReadToEdge(down: false);
            await Press(Keyboard.Key.Return);
            await Press(Keyboard.Key.Space);
            await Sync();
            await Client.WaitAssertion(() =>
            {
                Assert.That(UiMan.KeyboardFocused, Is.SameAs(reader));
                var window = GetWindow<FishingDepotWindow>();
                Assert.That(ReadField<FishingDepotEntry?>(window, "_candidate"), Is.Null);
                Assert.That(FieldButton("_stage").VisibleInTree, Is.False);
            });
            await Press(Keyboard.Key.Tab);
            await Client.WaitAssertion(() => Assert.That(UiMan.KeyboardFocused, Is.SameAs(Row(netReel))));
            await Press(Keyboard.Key.Tab, shift: true);
            await Client.WaitAssertion(() => Assert.That(UiMan.KeyboardFocused, Is.SameAs(reader)));
            await Press(Keyboard.Key.Tab, shift: true);
            await Client.WaitAssertion(() => Assert.That(UiMan.KeyboardFocused, Is.SameAs(FieldButton("_sort"))));
            await Press(Keyboard.Key.Tab, shift: true);
            await Client.WaitAssertion(() => Assert.That(UiMan.KeyboardFocused, Is.SameAs(FieldButton("_compatible"))));
            await Press(Keyboard.Key.Return);
            await RunTicks(4);
            await Client.WaitAssertion(() =>
            {
                Assert.That(Rows().Select(row => row.Item), Is.EqualTo(new NetEntity?[] { netReel }));
                Assert.That(UiMan.KeyboardFocused, Is.SameAs(FieldButton("_compatible")));
            });
            await Server.WaitAssertion(() =>
            {
                var actual = Depot.GetSnapshot(SPlayer, station.Bench);
                Assert.That(actual.DraftId, Is.EqualTo(unchanged.DraftId));
                Assert.That(actual.Revision, Is.EqualTo(unchanged.Revision));
                Assert.That(actual.InventoryGeneration, Is.EqualTo(unchanged.InventoryGeneration));
                Assert.That(actual.SelectedRig, Is.EqualTo(unchanged.SelectedRig));
                Assert.That(actual.Slots, Is.EqualTo(unchanged.Slots));
                Assert.That(actual.Inventory.Select(row => row.Item), Is.EquivalentTo(unchanged.Inventory.Select(row => row.Item)));
                var stock = Containers.GetContainer(station.Rack, FishingDepotSystem.StockContainer).ContainedEntities;
                Assert.That(stock, Is.EquivalentTo(original.Parts.Values.Append(spare)));
                Assert.That(Containers.GetContainer(station.Rack, FishingDepotSystem.RodsContainer).ContainedEntities,
                    Is.EqualTo(new[] { original.Item }));
                Assert.That(Containers.GetContainer(original.Item, "fishing-body").ContainedEntities, Is.Empty);
                Assert.That(Containers.GetContainer(original.Item, "fishing-reel").ContainedEntities, Is.Empty);
            });
        }
        finally
        {
            if (station is not null)
                await Server.WaitPost(() => SUiSys.CloseUi(station.Bench, Key, SPlayer));
            await Client.WaitPost(() =>
            {
                Client.ResolveDependency<IInputManager>().ReleaseAllKeys();
                Client.CfgMan.SetCVar(Robust.Shared.CVars.LocCultureName, oldCulture);
                Client.CfgMan.SetCVar(Robust.Shared.CVars.ResAutoScaleEnabled, oldAuto);
                Client.CfgMan.SetCVar(Robust.Shared.CVars.DisplayUIScale, oldScale);
            });
        }

        FishingDepotBoardButton[] Rows() => GetControlFromField<BoxContainer>("_entries", GetWindow<FishingDepotWindow>())
            .Children.OfType<FishingDepotBoardButton>().ToArray();
        FishingDepotBoardButton Row(NetEntity uid) => Rows().Single(row => row.Item == uid);
        Button FieldButton(string field) => GetControlFromField<Button>(field, GetWindow<FishingDepotWindow>());

        async Task Activate(Func<Button> control)
        {
            await Client.WaitAssertion(() =>
            {
                var button = control();
                Assert.That(button.VisibleInTree && !button.Disabled, Is.True);
                button.GrabKeyboardFocus();
            });
            await Press(Keyboard.Key.Return);
            await Sync();
        }

        async Task Press(Keyboard.Key key, bool shift = false)
        {
            await Client.WaitPost(() =>
            {
                var input = Client.ResolveDependency<IInputManager>();
                if (shift)
                    input.KeyDown(new KeyEventArgs(Keyboard.Key.Shift, false, false, false, true, false, 0));
                input.KeyDown(new KeyEventArgs(key, false, false, false, shift, false, 0));
            });
            await RunTicks(1);
            await Client.WaitPost(() =>
            {
                var input = Client.ResolveDependency<IInputManager>();
                input.KeyUp(new KeyEventArgs(key, false, false, false, shift, false, 0));
                if (shift)
                    input.KeyUp(new KeyEventArgs(Keyboard.Key.Shift, false, false, false, false, false, 0));
            });
            await RunTicks(1);
        }

        async Task Sync()
        {
            await RunTicks(20);
            await Pair.RunUntilSynced();
        }

        async Task ReadToEdge(bool down)
        {
            var reached = false;
            for (var i = 0; i < 100 && !reached; i++)
            {
                var before = 0f;
                await Client.WaitAssertion(() =>
                {
                    Assert.That(UiMan.KeyboardFocused, Is.SameAs(reader));
                    var top = reader.GlobalPosition.Y - scroll.GlobalPosition.Y;
                    var bottom = top + reader.Height;
                    reached = down ? bottom <= scroll.Height + 2f : top >= -2f;
                    before = scroll.VScroll;
                });
                if (reached)
                    break;
                await Press(down ? Keyboard.Key.Down : Keyboard.Key.Up);
                await RunTicks(3);
                await Client.WaitAssertion(() =>
                {
                    Assert.That(UiMan.KeyboardFocused, Is.SameAs(reader));
                    Assert.That(down ? scroll.VScroll - before : before - scroll.VScroll, Is.Positive);
                });
            }
            Assert.That(reached, Is.True, down ? "The final reason must be visible." : "The first line must be visible again.");
        }
    }

    [TestCase(1f, false)]
    [TestCase(1.75f, true)]
    public async Task WorkbenchComparisonReaderAllowsKeyboardToReachEntireRussianExplanation(float scale, bool compact)
    {
        const string longName = "Рыболовный бланк с длинным названием для проверки сравнения и отступов";
        Station station = null!;
        NetEntity netRod = default, netBody = default;
        RichTextLabel reader = null!;
        ScrollContainer scroll = null!;
        var oldScale = 0f;
        var oldAuto = true;
        var oldCulture = "";
        await Client.WaitAssertion(() =>
        {
            oldScale = Client.CfgMan.GetCVar(Robust.Shared.CVars.DisplayUIScale);
            oldAuto = Client.CfgMan.GetCVar(Robust.Shared.CVars.ResAutoScaleEnabled);
            oldCulture = Client.CfgMan.GetCVar(Robust.Shared.CVars.LocCultureName);
        });
        try
        {
            await Client.WaitAssertion(() =>
            {
                Client.CfgMan.SetCVar(Robust.Shared.CVars.ResAutoScaleEnabled, false);
                Client.CfgMan.SetCVar(Robust.Shared.CVars.DisplayUIScale, scale);
                Client.CfgMan.SetCVar(Robust.Shared.CVars.LocCultureName, "ru-RU");
                Assert.That(Client.ResolveDependency<Robust.Shared.Localization.ILocalizationManager>().DefaultCulture!.Name,
                    Is.EqualTo("ru-RU"));
            });
            await RunTicks(8);
            await Server.WaitAssertion(() => station = SpawnStation(MapData.MapUid, MapData.MapId, MapData.Grid));
            await WaitForPower(station.Bench);
            await Server.WaitAssertion(() =>
            {
                var rig = DepositOriginal(station, "keyboard-reader-rod");
                Server.System<MetaDataSystem>().SetEntityName(rig.Parts[FishingRigSlot.Body], longName);
                netRod = SEntMan.GetNetEntity(rig.Item);
                netBody = SEntMan.GetNetEntity(rig.Parts[FishingRigSlot.Body]);
            });
            await OpenActualAssembly(station);
            if (compact)
            {
                // A genuine supported manual window size, not overridden reader geometry.
                await Client.WaitPost(() =>
                {
                    var window = GetWindow<FishingDepotWindow>();
                    window.SetSize = new Vector2(390, 285);
                    window.FitWindow();
                });
                await RunTicks(8);
            }

            await KeyboardRow(netRod);
            await WaitForDraft(station);
            await Sync();
            await KeyboardRow(netBody);
            await Sync();

            Button info = null!;
            FishingDepotSnapshot original = null!;
            ulong draft = 0;
            uint revision = 0;
            await Server.WaitAssertion(() =>
            {
                var state = Depot.GetSnapshot(SPlayer, station.Bench);
                original = state;
                Assert.That(state.SelectedRig, Is.EqualTo(netRod));
                Assert.That(state.Inventory.Single(row => row.Item == netBody).StageResult, Is.EqualTo(FishingDepotResult.Success));
                Assert.That(state.Slots.Single(slot => slot.Slot == FishingRigSlot.Body).Installed, Is.Null);
                Assert.That(state.Slots.Single(slot => slot.Slot == FishingRigSlot.Body).Proposed, Is.Null);
                draft = state.DraftId;
                revision = state.Revision;
                Assert.That(draft, Is.Not.Zero);
            });
            await Client.WaitAssertion(() =>
            {
                var window = GetWindow<FishingDepotWindow>();
                Assert.That(window.UIScale, Is.EqualTo(scale).Within(0.001f));
                Assert.That(ReadField<bool>(window, "_compactCatalogue"), Is.EqualTo(compact));
                info = GetControlFromField<Button>("_comparisonInfo", window);
                reader = GetControlFromField<RichTextLabel>("_comparisonExplanation", window);
                Assert.That(info.VisibleInTree && !info.Disabled, Is.True);
                Assert.That(reader.VisibleInTree, Is.False);
                info.GrabKeyboardFocus();
                Assert.That(UiMan.KeyboardFocused, Is.SameAs(info));
            });
            // The currently selected compatible physical part has a separate before/after
            // paragraph. It must itself be reachable, not merely its generic help button.
            var explanation = reader;
            await Client.WaitAssertion(() =>
            {
                var window = GetWindow<FishingDepotWindow>();
                reader = GetControlFromField<RichTextLabel>("_estimate", window);
                Assert.That(reader.VisibleInTree && reader.CanKeyboardFocus, Is.True);
                Assert.That(reader.GetMessage(), Does.Contain(longName));
                Assert.That(reader.GetMessage(), Does.Contain(Loc.GetString("fishing-depot-break-unknown")));
                Assert.That(reader.GetMessage(), Does.Contain(Loc.GetString("fishing-depot-base-cast-unknown")));
                for (var parent = reader.Parent; parent != null; parent = parent.Parent)
                {
                    if (parent is not ScrollContainer { VScrollEnabled: true } enabled || enabled.Height <= 0)
                        continue;
                    scroll = enabled;
                    break;
                }
                Assert.That(scroll, Is.Not.Null);
                Assert.That(scroll.Height, Is.Positive);
                if (compact)
                    Assert.That(reader.Height, Is.GreaterThan(scroll.Height + 1f),
                        "The actual long selected comparison must require scrolling at the supported minimum.");
            });
            await PressReaderKey(Keyboard.Key.Tab, shift: true);
            await RunTicks(4);
            await Client.WaitAssertion(() => Assert.That(UiMan.KeyboardFocused, Is.SameAs(reader)));
            await ReadToEdge(down: true);
            await ReadToEdge(down: false);
            await PressReaderKey(Keyboard.Key.Tab);
            await Client.WaitAssertion(() => Assert.That(UiMan.KeyboardFocused, Is.SameAs(info)));

            if (!compact)
            {
                // A live scale change hides this same focused paragraph: recover to the
                // existing compact Details/Compare disclosure, not a different slot/action.
                await PressReaderKey(Keyboard.Key.Tab, shift: true);
                await Client.WaitAssertion(() => Assert.That(UiMan.KeyboardFocused, Is.SameAs(reader)));
                Vector2 requested = default;
                await Client.WaitPost(() =>
                {
                    var window = GetWindow<FishingDepotWindow>();
                    requested = window.SetSize;
                    Client.CfgMan.SetCVar(Robust.Shared.CVars.DisplayUIScale, 1.75f);
                    window.SetSize = new Vector2(390, 285);
                    window.FitWindow();
                });
                await RunTicks(12);
                await Client.WaitAssertion(() =>
                {
                    var window = GetWindow<FishingDepotWindow>();
                    var details = GetControlFromField<Button>("_detailsDisclosure", window);
                    Assert.That(ReadField<bool>(window, "_compactCatalogue"), Is.True);
                    Assert.That(reader.VisibleInTree, Is.False);
                    Assert.That(reader.CanKeyboardFocus, Is.False);
                    Assert.That(UiMan.KeyboardFocused, Is.SameAs(details));
                    Assert.That(ReadField<FishingRigSlot?>(window, "_focusedSlot"), Is.EqualTo(FishingRigSlot.Body));
                });
                // Restore the player's prior requested outer-window size, not the
                // child's bounds or scrollbar. The original explanation regression follows.
                await Client.WaitPost(() =>
                {
                    var window = GetWindow<FishingDepotWindow>();
                    Client.CfgMan.SetCVar(Robust.Shared.CVars.DisplayUIScale, scale);
                    window.SetSize = requested;
                    window.FitWindow();
                });
                await RunTicks(12);
                await Client.WaitAssertion(() =>
                {
                    var window = GetWindow<FishingDepotWindow>();
                    Assert.That(window.UIScale, Is.EqualTo(scale).Within(.001f));
                    Assert.That(ReadField<bool>(window, "_compactCatalogue"), Is.False);
                    Assert.That(reader.VisibleInTree && reader.CanKeyboardFocus, Is.True);
                    Assert.That(info.VisibleInTree && !info.Disabled, Is.True);
                    info.GrabKeyboardFocus();
                    Assert.That(UiMan.KeyboardFocused, Is.SameAs(info));
                });
            }

            reader = explanation;
            scroll = null!;
            await PressReaderKey(Keyboard.Key.Return);
            await RunTicks(8);
            await Client.WaitAssertion(() =>
            {
                Assert.That(reader.VisibleInTree && reader.CanKeyboardFocus, Is.True);
                var message = reader.GetMessage();
                Assert.That(message, Is.Not.Null);
                Assert.That(message, Is.EqualTo(Loc.GetString("fishing-depot-comparison-help")));
                Assert.That(message!.Length, Is.GreaterThan(300));
                Assert.That(UiMan.KeyboardFocused, Is.SameAs(info));
                for (var parent = reader.Parent; parent != null; parent = parent.Parent)
                {
                    if (parent is not ScrollContainer { VScrollEnabled: true } enabled || enabled.Height <= 0)
                        continue;
                    scroll = enabled;
                    break;
                }
                Assert.That(scroll, Is.Not.Null);
                Assert.That(scroll.Height, Is.Positive);
                if (compact)
                    Assert.That(reader.Height, Is.GreaterThan(scroll.Height + 1f),
                        "The supported compact 175% layout must actually need scrolling for the Russian explanation.");
                TestContext.Progress.WriteLine($"Actual workbench {scale:0.##}: reader={reader.Size}, inspector={scroll.Size}.");
            });

            // Physical key events through the native input manager and UI
            // routing, rather than direct GUI-event dispatch to the reader.
            await PressReaderKey(Keyboard.Key.Tab);
            await RunTicks(4);
            await Client.WaitAssertion(() => Assert.That(UiMan.KeyboardFocused, Is.SameAs(reader)));
            await ReadToEdge(down: true);
            await ReadToEdge(down: false);
            await PressReaderKey(Keyboard.Key.Tab, shift: true);
            await Client.WaitAssertion(() => Assert.That(UiMan.KeyboardFocused, Is.SameAs(info)));
            await PressReaderKey(Keyboard.Key.Return);
            await RunTicks(4);
            await Client.WaitAssertion(() =>
            {
                Assert.That(reader.VisibleInTree, Is.False);
                Assert.That(UiMan.KeyboardFocused, Is.SameAs(info));
            });

            if (!compact)
            {
                // A live scale/size change while reading must not leave keyboard focus
                // on a now-hidden comparison. The existing compact disclosure is the
                // appropriate place to continue without changing the selected part.
                await PressReaderKey(Keyboard.Key.Return);
                await RunTicks(4);
                await PressReaderKey(Keyboard.Key.Tab);
                await Client.WaitAssertion(() => Assert.That(UiMan.KeyboardFocused, Is.SameAs(reader)));
                await Client.WaitPost(() =>
                {
                    Client.CfgMan.SetCVar(Robust.Shared.CVars.DisplayUIScale, 1.75f);
                    var window = GetWindow<FishingDepotWindow>();
                    window.SetSize = new Vector2(390, 285);
                    window.FitWindow();
                });
                await RunTicks(12);
                await Client.WaitAssertion(() =>
                {
                    var window = GetWindow<FishingDepotWindow>();
                    var details = GetControlFromField<Button>("_detailsDisclosure", window);
                    Assert.That(window.UIScale, Is.EqualTo(1.75f).Within(0.001f));
                    Assert.That(ReadField<bool>(window, "_compactCatalogue"), Is.True);
                    Assert.That(reader.VisibleInTree, Is.False);
                    Assert.That(details.VisibleInTree && !details.Disabled, Is.True);
                    Assert.That(UiMan.KeyboardFocused, Is.SameAs(details));
                    Assert.That(ReadField<FishingRigSlot?>(window, "_focusedSlot"), Is.EqualTo(FishingRigSlot.Body));
                });
            }

            await Server.WaitAssertion(() =>
            {
                var state = Depot.GetSnapshot(SPlayer, station.Bench);
                Assert.That(state.DraftId, Is.EqualTo(draft));
                Assert.That(state.Revision, Is.EqualTo(revision));
                Assert.That(state.SelectedRig, Is.EqualTo(original.SelectedRig));
                Assert.That(state.InventoryGeneration, Is.EqualTo(original.InventoryGeneration));
                Assert.That(state.Slots, Is.EqualTo(original.Slots));
                Assert.That(state.Inventory.Select(row => row.Item), Is.EquivalentTo(original.Inventory.Select(row => row.Item)));
                var actualBody = SEntMan.GetEntity(netBody);
                var actualRod = SEntMan.GetEntity(netRod);
                Assert.That(Containers.GetContainer(station.Rack, FishingDepotSystem.StockContainer).ContainedEntities,
                    Does.Contain(actualBody));
                Assert.That(Containers.GetContainer(actualRod, "fishing-body").ContainedEntities, Is.Empty);
            });
        }
        finally
        {
            if (station is not null)
                await Server.WaitPost(() => SUiSys.CloseUi(station.Bench, Key, SPlayer));
            await Client.WaitPost(() =>
            {
                Client.ResolveDependency<IInputManager>().ReleaseAllKeys();
                Client.CfgMan.SetCVar(Robust.Shared.CVars.LocCultureName, oldCulture);
                Client.CfgMan.SetCVar(Robust.Shared.CVars.ResAutoScaleEnabled, oldAuto);
                Client.CfgMan.SetCVar(Robust.Shared.CVars.DisplayUIScale, oldScale);
            });
        }

        async Task PressReaderKey(Keyboard.Key key, bool shift = false)
        {
            await Client.WaitPost(() =>
            {
                var input = Client.ResolveDependency<IInputManager>();
                if (shift)
                    input.KeyDown(new KeyEventArgs(Keyboard.Key.Shift, false, false, false, true, false, 0));
                input.KeyDown(new KeyEventArgs(key, false, false, false, shift, false, 0));
            });
            await RunTicks(1);
            await Client.WaitPost(() =>
            {
                var input = Client.ResolveDependency<IInputManager>();
                input.KeyUp(new KeyEventArgs(key, false, false, false, shift, false, 0));
                if (shift)
                    input.KeyUp(new KeyEventArgs(Keyboard.Key.Shift, false, false, false, false, false, 0));
            });
            await RunTicks(1);
        }

        async Task Sync()
        {
            await RunTicks(20);
            await Pair.RunUntilSynced();
        }

        async Task KeyboardRow(NetEntity id)
        {
            Button row = null!;
            await Client.WaitAssertion(() =>
            {
                var window = GetWindow<FishingDepotWindow>();
                row = GetControlFromField<BoxContainer>("_entries", window).Children.OfType<Button>()
                    .Single(button => ReadField<NetEntity?>(button, "Item") == id);
                Assert.That(row.VisibleInTree && !row.Disabled, Is.True);
                row.GrabKeyboardFocus();
            });
            await PressReaderKey(Keyboard.Key.Return);
        }

        async Task ReadToEdge(bool down)
        {
            var reached = false;
            for (var i = 0; i < 100 && !reached; i++)
            {
                var before = 0f;
                await Client.WaitAssertion(() =>
                {
                    Assert.That(UiMan.KeyboardFocused, Is.SameAs(reader));
                    var top = reader.GlobalPosition.Y - scroll.GlobalPosition.Y;
                    var bottom = top + reader.Height;
                    reached = down ? bottom <= scroll.Height + 2f : top >= -2f;
                    before = scroll.VScroll;
                });
                if (reached)
                    break;
                await PressReaderKey(down ? Keyboard.Key.Down : Keyboard.Key.Up);
                await RunTicks(3);
                await Client.WaitAssertion(() =>
                {
                    Assert.That(UiMan.KeyboardFocused, Is.SameAs(reader));
                    Assert.That(down ? scroll.VScroll - before : before - scroll.VScroll, Is.Positive,
                        "Each actual reader key must scroll the real inspector toward the requested edge.");
                });
            }
            Assert.That(reached, Is.True, down ? "The final Russian line must be visible." : "The first Russian line must be visible again.");
        }
    }

    [TestCase(1f, "en-US")]
    [TestCase(1.75f, "ru-RU")]
    public async Task WorkbenchRemovedPartRevealsActualReplacementWithoutManualScrollOrMutation(float scale, string culture)
    {
        const string replacementName = "Replacement reel in stock";
        const string originalName = "Original mounted spinning reel with a long descriptive name for the actual comparison";
        var expectedNames = new Dictionary<FishingRigSlot, string> { [FishingRigSlot.Reel] = originalName };
        Station station = null!;
        Rig original = null!;
        EntityUid spare = default;
        NetEntity netRod = default, netSpare = default;
        FishingDepotSnapshot beforeRemove = null!;
        var compact = scale > 1f;
        var oldScale = 0f;
        var oldAuto = true;
        var oldCulture = "";
        await Client.WaitAssertion(() =>
        {
            oldScale = Client.CfgMan.GetCVar(Robust.Shared.CVars.DisplayUIScale);
            oldAuto = Client.CfgMan.GetCVar(Robust.Shared.CVars.ResAutoScaleEnabled);
            oldCulture = Client.CfgMan.GetCVar(Robust.Shared.CVars.LocCultureName);
        });
        try
        {
            await Client.WaitPost(() =>
            {
                Client.CfgMan.SetCVar(Robust.Shared.CVars.ResAutoScaleEnabled, false);
                Client.CfgMan.SetCVar(Robust.Shared.CVars.DisplayUIScale, scale);
                Client.CfgMan.SetCVar(Robust.Shared.CVars.LocCultureName, culture);
            });
            await RunTicks(8);
            await Client.WaitAssertion(() => Assert.That(
                Client.ResolveDependency<Robust.Shared.Localization.ILocalizationManager>().DefaultCulture!.Name,
                Is.EqualTo(culture)));
            await Server.WaitAssertion(() => station = SpawnStation(MapData.MapUid, MapData.MapId, MapData.Grid));
            await WaitForPower(station.Bench);
            await Server.WaitAssertion(() =>
            {
                original = DepositOriginal(station, "reveal-original");
                SEntMan.System<MetaDataSystem>().SetEntityName(original.Parts[FishingRigSlot.Reel], originalName);
                StageAll(station, original, alreadyBegun: false);
                var plan = Depot.GetSnapshot(SPlayer, station.Bench);
                Assert.That(Depot.Commit(SPlayer, station.Bench, plan.DraftId, plan.Revision, requireOwnerReady: true),
                    Is.EqualTo(FishingDepotResult.Success));
                var ready = Depot.GetSnapshot(SPlayer, station.Bench);
                Assert.That(Depot.CollectReady(SPlayer, station.Rack, original.Item, ready.ReadyTicket),
                    Is.EqualTo(FishingDepotResult.Success));
                Assert.That(Depot.TryDeposit(SPlayer, station.Rack, original.Item), Is.EqualTo(FishingDepotResult.Success));
                spare = SSpawnAtPosition("ArcaneFishingTackleReelOpenSpin", At(station.Grid, 0, 0));
                SEntMan.System<MetaDataSystem>().SetEntityName(spare, replacementName);
                Assert.That(HandSys.TryPickupAnyHand(SPlayer, spare, animate: false), Is.True);
                Assert.That(Depot.TryDeposit(SPlayer, station.Rack, spare), Is.EqualTo(FishingDepotResult.Success));
                netRod = SEntMan.GetNetEntity(original.Item);
                netSpare = SEntMan.GetNetEntity(spare);
            });
            await OpenActualAssembly(station);
            if (compact)
                await Client.WaitPost(() =>
                {
                    var window = GetWindow<FishingDepotWindow>();
                    window.SetSize = new Vector2(620, 400);
                    window.FitWindow();
                });
            await Sync();
            await Activate(() => Row(netRod));
            await WaitForDraft(station);
            await Sync();
            await Activate(() => VisibleButton(FishingDepotWindow.SlotName(FishingRigSlot.Reel)));
            await Client.WaitAssertion(() => Assert.That(GetWindow<FishingDepotWindow>().UIScale, Is.EqualTo(scale).Within(.001f)));
            if (compact)
            {
                // In the actual compact inspector the details disclosure hides the
                // stock. Removing from this view must expose the replacement list.
                await Activate(() => VisibleButton(Loc.GetString("fishing-depot-compact-details")));
                await Client.WaitAssertion(() => Assert.That(Row(netSpare).VisibleInTree, Is.False));
            }
            await Client.WaitAssertion(() =>
            {
                var stats = VisibleNamed<RichTextLabel>(GetWindow<FishingDepotWindow>(), "FishingDepotCurrentStats");
                Assert.That(stats.GetMessage(), Does.Contain(Loc.GetString("fishing-depot-rear-pair-capacity", ("length", "65"))));
                Assert.That(stats.GetMessage(), Does.Contain(Loc.GetString("fishing-depot-base-cast-known", ("tiles", "7"), ("metres", "14"))));
            });
            await Server.WaitAssertion(() =>
            {
                beforeRemove = Depot.GetSnapshot(SPlayer, station.Bench);
                Assert.That(beforeRemove.SelectedRig, Is.EqualTo(netRod));
                Assert.That(beforeRemove.DraftId, Is.Not.Zero);
                Assert.That(beforeRemove.Slots.Single(slot => slot.Slot == FishingRigSlot.Reel).Proposed?.Item,
                    Is.EqualTo(SEntMan.GetNetEntity(original.Parts[FishingRigSlot.Reel])));
                Assert.That(beforeRemove.Inventory.Single(row => row.Item == netSpare).StageResult, Is.EqualTo(FishingDepotResult.Success));
                AssertMountedOriginal(original, expectedNames);
            });

            // Physical keyboard Return invokes the actual removal command. Do
            // not force focus on the replacement row, scroll values, coordinates
            // or child bounds afterwards: the real post-removal UI must do it.
            await Activate(() => VisibleButton(Loc.GetString("fishing-depot-remove")));
            var reached = false;
            for (var i = 0; i < 30 && !reached; i++)
            {
                await RunTicks(4);
                await Client.WaitAssertion(() =>
                {
                    var replacement = Row(netSpare);
                    if (!replacement.VisibleInTree || !ReferenceEquals(UiMan.KeyboardFocused, replacement) ||
                        replacement.Window is not { } window || replacement.PixelSize.X <= 0 || replacement.PixelSize.Y <= 0)
                        return;
                    var centre = new ScreenCoordinates(replacement.GlobalPixelPosition + replacement.PixelSize / 2, window.Id);
                    var hits = new[] { 1, 2, 3, 4, 5, 6, 7 }.Count(fraction =>
                        ReferenceEquals(UiMan.MouseGetControl(new ScreenCoordinates(replacement.GlobalPixelPosition +
                            new Vector2i(replacement.PixelSize.X / 2, replacement.PixelSize.Y * fraction / 8),
                            window.Id)), replacement));
                    reached = ReferenceEquals(UiMan.MouseGetControl(centre), replacement) || hits >= 3;
                    if (reached)
                        TestContext.Progress.WriteLine($"Actual selected replacement at {scale:0.##}: bounds={replacement.GlobalPixelPosition}/{replacement.PixelSize}; centre={centre.Position}; native interior={hits}/7.");
                });
            }
            Assert.That(reached, Is.True,
                "The newly arranged physical stock row must receive keyboard focus and a usable native pointer hit without manual scrolling.");
            await Server.WaitAssertion(() => AssertReservedPlan(beforeRemove.Revision + 1, null));

            // Enter on the automatically focused row only previews the same UID;
            // it does not reserve stock or change even the draft. A subsequent
            // explicit native Stage is the only permitted plan mutation.
            await Press(Keyboard.Key.Return);
            await Sync();
            await Server.WaitAssertion(() => AssertReservedPlan(beforeRemove.Revision + 1, null));
            await Activate(() => VisibleButton(Loc.GetString("fishing-depot-stage")));
            await Sync();
            await Server.WaitAssertion(() => AssertReservedPlan(beforeRemove.Revision + 2, netSpare));

            // A second genuine removal is pending when the player presses Tab to
            // move from the slot anchor onto Line. Do not steal that later focus.
            // Both native key events happen before ticking the server reply.
            FishingDepotBoardButton laterFocus = null!;
            await Client.WaitAssertion(() =>
            {
                var remove = VisibleButton(Loc.GetString("fishing-depot-remove"));
                remove.GrabKeyboardFocus();
                var input = Client.ResolveDependency<IInputManager>();
                var enter = new KeyEventArgs(Keyboard.Key.Return, false, false, false, false, false, 0);
                input.KeyDown(enter);
                input.KeyUp(enter);
                Assert.That(UiMan.KeyboardFocused, Is.SameAs(VisibleButton(FishingDepotWindow.SlotName(FishingRigSlot.Reel))));
                var tab = new KeyEventArgs(Keyboard.Key.Tab, false, false, false, false, false, 0);
                input.KeyDown(tab);
                input.KeyUp(tab);
                laterFocus = VisibleButton(FishingDepotWindow.SlotName(FishingRigSlot.Line));
                Assert.That(UiMan.KeyboardFocused, Is.SameAs(laterFocus));
            });
            await Sync();
            await Client.WaitAssertion(() => Assert.That(UiMan.KeyboardFocused, Is.SameAs(laterFocus),
                "A later player focus change must not be overridden by the successful remove reply."));
            await Server.WaitAssertion(() => AssertReservedPlan(beforeRemove.Revision + 3, null));
        }
        finally
        {
            if (station is not null)
                await Server.WaitPost(() => SUiSys.CloseUi(station.Bench, Key, SPlayer));
            await Client.WaitPost(() =>
            {
                Client.ResolveDependency<IInputManager>().ReleaseAllKeys();
                Client.CfgMan.SetCVar(Robust.Shared.CVars.LocCultureName, oldCulture);
                Client.CfgMan.SetCVar(Robust.Shared.CVars.ResAutoScaleEnabled, oldAuto);
                Client.CfgMan.SetCVar(Robust.Shared.CVars.DisplayUIScale, oldScale);
            });
        }

        void AssertReservedPlan(uint revision, NetEntity? proposed)
        {
            var state = Depot.GetSnapshot(SPlayer, station.Bench);
            Assert.That(state.DraftId, Is.EqualTo(beforeRemove.DraftId));
            Assert.That(state.Revision, Is.EqualTo(revision));
            Assert.That(state.SelectedRig, Is.EqualTo(netRod));
            Assert.That(state.Slots.Single(slot => slot.Slot == FishingRigSlot.Reel).Proposed?.Item, Is.EqualTo(proposed));
            Assert.That(state.Inventory.Single(row => row.Item == netSpare).Availability,
                Is.EqualTo(proposed == null ? FishingDepotAvailability.Free : FishingDepotAvailability.OwnDraft));
            AssertMountedOriginal(original, expectedNames);
            Assert.That(Containers.GetContainer(station.Rack, FishingDepotSystem.StockContainer).ContainedEntities,
                Is.EqualTo(new[] { spare }));
            Assert.That(Containers.GetContainer(station.Rack, FishingDepotSystem.RodsContainer).ContainedEntities,
                Is.EqualTo(new[] { original.Item }));
        }

        FishingDepotBoardButton Row(NetEntity uid) => ControlsUnder(GetWindow<FishingDepotWindow>())
            .OfType<FishingDepotBoardButton>().Single(button => button.Item == uid);
        FishingDepotBoardButton VisibleButton(string text) => ControlsUnder(GetWindow<FishingDepotWindow>())
            .OfType<FishingDepotBoardButton>().Single(button =>
                button.VisibleInTree && button.CanKeyboardFocus && !button.Disabled && button.Text == text);

        async Task Sync()
        {
            await RunTicks(20);
            await Pair.RunUntilSynced();
        }

        async Task Activate(Func<Button> control)
        {
            await Client.WaitAssertion(() =>
            {
                var button = control();
                Assert.That(button.VisibleInTree && !button.Disabled, Is.True);
                button.GrabKeyboardFocus();
            });
            await Press(Keyboard.Key.Return);
            await Sync();
        }

        async Task Press(Keyboard.Key key)
        {
            await Client.WaitPost(() => Client.ResolveDependency<IInputManager>().KeyDown(
                new KeyEventArgs(key, false, false, false, false, false, 0)));
            await RunTicks(1);
            await Client.WaitPost(() => Client.ResolveDependency<IInputManager>().KeyUp(
                new KeyEventArgs(key, false, false, false, false, false, 0)));
            await RunTicks(1);
        }
    }

    [TestCase(1f, "en-US")]
    [TestCase(1.75f, "ru-RU")]
    public async Task WorkbenchNativeTwoWayDragKeepsPhysicalUidAndRejectsWrongOrStaleDrop(float scale, string culture)
    {
        Station station = null!;
        Rig original = null!;
        EntityUid spare = default;
        NetEntity netRod = default, netSpare = default;
        uint revision = 0;
        var compact = scale > 1f;
        var oldScale = 0f;
        var oldAuto = true;
        var oldCulture = "";
        await Client.WaitAssertion(() =>
        {
            oldScale = Client.CfgMan.GetCVar(Robust.Shared.CVars.DisplayUIScale);
            oldAuto = Client.CfgMan.GetCVar(Robust.Shared.CVars.ResAutoScaleEnabled);
            oldCulture = Client.CfgMan.GetCVar(Robust.Shared.CVars.LocCultureName);
        });
        try
        {
            await Client.WaitPost(() =>
            {
                Client.CfgMan.SetCVar(Robust.Shared.CVars.ResAutoScaleEnabled, false);
                Client.CfgMan.SetCVar(Robust.Shared.CVars.DisplayUIScale, scale);
                Client.CfgMan.SetCVar(Robust.Shared.CVars.LocCultureName, culture);
            });
            await RunTicks(8);
            await Client.WaitAssertion(() => Assert.That(
                Client.ResolveDependency<Robust.Shared.Localization.ILocalizationManager>().DefaultCulture!.Name,
                Is.EqualTo(culture)));
            await Server.WaitAssertion(() => station = SpawnStation(MapData.MapUid, MapData.MapId, MapData.Grid));
            await WaitForPower(station.Bench);
            await Server.WaitAssertion(() =>
            {
                original = DepositOriginal(station, "drag-original");
                StageAll(station, original, alreadyBegun: false);
                var plan = Depot.GetSnapshot(SPlayer, station.Bench);
                Assert.That(Depot.Commit(SPlayer, station.Bench, plan.DraftId, plan.Revision, requireOwnerReady: true),
                    Is.EqualTo(FishingDepotResult.Success));
                var ready = Depot.GetSnapshot(SPlayer, station.Bench);
                Assert.That(Depot.CollectReady(SPlayer, station.Rack, original.Item, ready.ReadyTicket),
                    Is.EqualTo(FishingDepotResult.Success));
                Assert.That(Depot.TryDeposit(SPlayer, station.Rack, original.Item), Is.EqualTo(FishingDepotResult.Success));
                spare = SSpawnAtPosition("ArcaneFishingTackleReelOpenSpin", At(station.Grid, 0, 0));
                Assert.That(HandSys.TryPickupAnyHand(SPlayer, spare, animate: false), Is.True);
                Assert.That(Depot.TryDeposit(SPlayer, station.Rack, spare), Is.EqualTo(FishingDepotResult.Success));
                netRod = SEntMan.GetNetEntity(original.Item);
                netSpare = SEntMan.GetNetEntity(spare);
            });
            await OpenActualAssembly(station);
            if (compact)
                await Client.WaitPost(() =>
                {
                    // A supported manual compact window, not a forced child layout or fake pointer coordinate.
                    var window = GetWindow<FishingDepotWindow>();
                    window.SetSize = new Vector2(620, 400);
                    window.FitWindow();
                });
            await Sync();
            await Client.WaitAssertion(() =>
            {
                var window = GetWindow<FishingDepotWindow>();
                Assert.That(window.UIScale, Is.EqualTo(scale).Within(0.001f));
                if (compact)
                    Assert.That(window.Width, Is.LessThanOrEqualTo(650f), "Actual 175% compact window.");
            });
            await ClickRow(netRod);
            await WaitForDraft(station);
            await Sync();
            Button reel = null!, line = null!;
            await Client.WaitAssertion(() =>
            {
                reel = Shortcut(FishingRigSlot.Reel);
                line = Shortcut(FishingRigSlot.Line);
                reel.GrabKeyboardFocus();
            });
            await ClickControl(reel, EngineKeyFunctions.TextSubmit);
            await Sync();
            Button? details = null;
            await Client.WaitAssertion(() =>
            {
                details = ControlsUnder(GetWindow<FishingDepotWindow>()).OfType<Button>().SingleOrDefault(button =>
                    button.VisibleInTree && button.Text == Loc.GetString("fishing-depot-compact-details"));
                details?.GrabKeyboardFocus();
            });
            if (compact)
                Assert.That(details, Is.Not.Null, "The compact inspector must expose its real Details disclosure.");
            if (details != null)
            {
                await ClickControl(details, EngineKeyFunctions.TextSubmit);
                await Sync();
            }
            await Client.WaitAssertion(() =>
            {
                var stats = VisibleNamed<RichTextLabel>(GetWindow<FishingDepotWindow>(), "FishingDepotCurrentStats");
                Assert.That(stats.Width, Is.Positive);
                Assert.That(stats.Height, Is.Positive);
                Assert.That(stats.GetMessage(), Does.Contain(Loc.GetString("fishing-depot-rear-pair-capacity", ("length", "65"))));
                Assert.That(stats.GetMessage(), Does.Contain(Loc.GetString("fishing-depot-base-cast-known",
                    ("tiles", "7"), ("metres", "14"))));
            });
            if (details != null)
            {
                await Client.WaitAssertion(() => details.GrabKeyboardFocus());
                await ClickControl(details, EngineKeyFunctions.TextSubmit);
                await Sync();
            }
            await Server.WaitAssertion(() => revision = Depot.GetSnapshot(SPlayer, station.Bench).Revision);

            await Drag(() => Row(netSpare), () => line);
            await Sync();
            await AssertPlan(revision, original.Parts[FishingRigSlot.Reel]);

            // The server's real inventory snapshot replaces the captured catalogue row
            // while the mouse is held; a delayed release must not stage the old item.
            await Drag(() => Row(netSpare), () => reel, async () =>
            {
                await Server.WaitAssertion(() => Server.System<MetaDataSystem>().SetEntityName(spare, "renamed-spare"));
                await Sync();
                await Client.WaitAssertion(() => Assert.That(UiMan.ControlFocused, Is.Null, "A changed snapshot must release the captured old catalogue row."));
            });
            await Sync();
            await AssertPlan(revision, original.Parts[FishingRigSlot.Reel]);

            // Actual mounted UID remains in its slot until Commit, even after reverse gesture.
            await Drag(() => reel, () => GetControlFromField<Button>("_remove", GetWindow<FishingDepotWindow>()));
            await Sync();
            await AssertPlan(++revision, null);
            await ObserveReplacementAfterRemovalAck();
            await Drag(() => Row(netSpare), () => reel);
            await Sync();
            await AssertPlan(++revision, spare);
            await ClickControl<FishingDepotWindow>("_commit");
            await Sync();
            await Server.WaitAssertion(() =>
            {
                Assert.That(ReadyBin(station).ContainedEntities, Is.EqualTo(new[] { original.Item }));
                Assert.That(Containers.GetContainer(original.Item, "fishing-reel").ContainedEntities, Is.EqualTo(new[] { spare }));
                Assert.That(Containers.GetContainer(station.Rack, FishingDepotSystem.StockContainer).ContainedEntities,
                    Is.EqualTo(new[] { original.Parts[FishingRigSlot.Reel] }));
                foreach (var (slot, _, container) in Parts.Where(value => value.Slot != FishingRigSlot.Reel))
                    Assert.That(Containers.GetContainer(original.Item, container).ContainedEntities,
                        Is.EqualTo(new[] { original.Parts[slot] }));
            });
            await ClickControl<FishingDepotWindow>("_collect");
            await Sync();
            await Server.WaitAssertion(() => Assert.That(HandSys.IsHolding(SPlayer, original.Item), Is.True));
        }
        finally
        {
            if (station is not null)
                await Server.WaitPost(() => SUiSys.CloseUi(station.Bench, Key, SPlayer));
            await Client.WaitPost(() =>
            {
                Client.ResolveDependency<IInputManager>().ReleaseAllKeys();
                Client.CfgMan.SetCVar(Robust.Shared.CVars.LocCultureName, oldCulture);
                Client.CfgMan.SetCVar(Robust.Shared.CVars.ResAutoScaleEnabled, oldAuto);
                Client.CfgMan.SetCVar(Robust.Shared.CVars.DisplayUIScale, oldScale);
            });
        }

        async Task Sync()
        {
            await RunTicks(20);
            await Pair.RunUntilSynced();
        }
        Button Shortcut(FishingRigSlot slot) => (Button) ReadField<System.Collections.IDictionary>(
            GetWindow<FishingDepotWindow>(), "_shortcutButtons")[slot]!;
        Button Row(NetEntity uid) => GetControlFromField<BoxContainer>("_entries", GetWindow<FishingDepotWindow>())
            .Children.OfType<Button>().Single(button => ReadField<NetEntity?>(button, "Item") == uid);
        async Task ClickRow(NetEntity uid)
        {
            Button row = null!;
            await Client.WaitAssertion(() =>
            {
                row = Row(uid);
                if (compact)
                    row.GrabKeyboardFocus();
            });
            if (compact)
            {
                await RunTicks(8);
                await ClickControl(row, EngineKeyFunctions.TextSubmit);
            }
            else
                await ClickControl(row);
        }
        async Task AssertPlan(uint expectedRevision, EntityUid? expected)
        {
            await Server.WaitAssertion(() =>
            {
                var plan = Depot.GetSnapshot(SPlayer, station.Bench);
                Assert.That(plan.Revision, Is.EqualTo(expectedRevision));
                Assert.That(plan.Slots.Single(value => value.Slot == FishingRigSlot.Reel).Proposed?.Item,
                    Is.EqualTo(expected is { } uid ? SEntMan.GetNetEntity(uid) : (NetEntity?) null));
                AssertMountedOriginal(original);
                Assert.That(Containers.GetContainer(station.Rack, FishingDepotSystem.StockContainer).ContainedEntities,
                    Is.EqualTo(new[] { spare }));
            });
        }
        // Observe actual laid-out geometry after the native BUI removal acknowledgement,
        // before the existing drag helper is allowed to perform its manual focus-scroll.
        // The old controlled drag fixture is not a physical SDL pointer test. This diagnostic
        // only reads the actual GUI hit, does not move focus, scroll, or send an extra command.
        async Task ObserveReplacementAfterRemovalAck()
        {
            var reached = false;
            for (var i = 0; i < 30 && !reached; i++)
            {
                await RunTicks(4);
                await Client.WaitAssertion(() =>
                {
                    var replacement = Row(netSpare);
                    if (!replacement.VisibleInTree || !ReferenceEquals(UiMan.KeyboardFocused, replacement) ||
                        replacement.Window is not { } nativeWindow || replacement.PixelSize.X <= 0 || replacement.PixelSize.Y <= 0)
                        return;
                    var centre = new ScreenCoordinates(replacement.GlobalPixelPosition + replacement.PixelSize / 2,
                        nativeWindow.Id);
                    var interior = new[] { 1, 2, 3, 4, 5, 6, 7 }.Count(fraction =>
                        ReferenceEquals(UiMan.MouseGetControl(new ScreenCoordinates(replacement.GlobalPixelPosition +
                            new Vector2i(replacement.PixelSize.X / 2, replacement.PixelSize.Y * fraction / 8),
                            nativeWindow.Id)), replacement));
                    reached = ReferenceEquals(UiMan.MouseGetControl(centre), replacement) || interior >= 3;
                    if (reached)
                        TestContext.Progress.WriteLine($"Actual reverse removal ACK: scale={scale:0.##}; bounds={replacement.GlobalPixelPosition}/{replacement.PixelSize}; centre={centre.Position}; native interior={interior}/7.");
                });
            }
            Assert.That(reached, Is.True,
                "The actual replacement row must be revealed after the removal acknowledgement, before any manual focus-scroll.");
        }

        async Task Drag(Func<Button> source, Func<Button> target, Func<Task>? during = null)
        {
            ScreenCoordinates from = default, to = default;
            var initiallyVisible = false;
            if (!compact)
                await Client.WaitAssertion(() =>
                {
                    initiallyVisible = FindActualHit(source()) != null && FindActualHit(target()) != null;
                    if (!initiallyVisible)
                        TestContext.Out.WriteLine($"100% pointer requires native focus-scroll: " +
                            $"source={source().GlobalPixelPosition}/{source().PixelSize}, " +
                            $"target={target().GlobalPixelPosition}/{target().PixelSize}");
                });
            if (compact || !initiallyVisible)
            {
                // Reaching a row in the real scrolling catalogue is legitimate keyboard navigation.
                // No coordinates, child bounds, or scrollbar values are overwritten by the fixture.
                await Client.WaitAssertion(() => source().GrabKeyboardFocus());
                var hitReady = false;
                for (var i = 0; i < 15 && !hitReady; i++)
                {
                    await RunTicks(4);
                    await Client.WaitAssertion(() => hitReady =
                        FindActualHit(source()) != null && FindActualHit(target()) != null);
                }
                Assert.That(hitReady, Is.True,
                    "Both drag endpoints must actually be reachable after native catalogue scrolling.");
            }
            await Client.WaitAssertion(() =>
            {
                var start = source();
                var end = target();
                from = ActualHit(start);
                to = ActualHit(end);
                Assert.That(UiMan.MouseGetControl(from), Is.SameAs(start));
                Assert.That(UiMan.MouseGetControl(to), Is.SameAs(end));
                Assert.That(!start.Disabled && !end.Disabled, Is.True);
                // The native manager is internal, but these are its public input entry points.
                // No private control callback, fabricated draft message, or direct Stage is used.
                object?[] focus = [from, null];
                Assert.That(Input("HandleCanFocusDown", focus), Is.EqualTo(true));
                var down = new BoundKeyEventArgs(EngineKeyFunctions.UIClick, BoundKeyState.Down, from, true);
                Input("KeyBindDown", [down]);
                Assert.That(down.Handled, Is.True);
                Assert.That(UiMan.ControlFocused, Is.SameAs(start));
                Input("MouseMove", [new Robust.Client.Input.MouseMoveEventArgs(to.Position - from.Position, to)]);
            });
            if (during != null)
                await during();
            await Client.WaitAssertion(() =>
            {
                try
                {
                    var up = new BoundKeyEventArgs(EngineKeyFunctions.UIClick, BoundKeyState.Up, to, true);
                    Input("KeyBindUp", [up]);
                }
                finally
                {
                    Input("HandleCanFocusUp", []);
                }
            });
        }
        object? Input(string method, object?[] args) => UiMan.GetType().GetMethod(method,
            BindingFlags.Instance | BindingFlags.Public)!.Invoke(UiMan, args);
        ScreenCoordinates? FindActualHit(Control control)
        {
            if (!control.VisibleInTree || control.PixelSize.X <= 0 || control.PixelSize.Y <= 0 ||
                control.Window is not { } nativeWindow)
                return null;
            // Prefer the actual centre; small compact viewports may clip one end of a
            // scroll row. Use only a real interior point returned as this exact control.
            foreach (var fraction in new[] { 4, 2, 6, 1, 3, 5, 7 })
            {
                var pixels = control.GlobalPixelPosition +
                             new Vector2i(control.PixelSize.X / 2, control.PixelSize.Y * fraction / 8);
                var point = new ScreenCoordinates(pixels, nativeWindow.Id);
                if (ReferenceEquals(UiMan.MouseGetControl(point), control))
                    return point;
            }
            return null;
        }

        ScreenCoordinates ActualHit(Control control)
        {
            var hit = FindActualHit(control);
            if (!compact && control.Window is { } nativeWindow)
            {
                var center = Center(control);
                var centerHit = UiMan.MouseGetControl(center);
                var interiorHits = new[] { 1, 2, 3, 4, 5, 6, 7 }.Count(fraction =>
                    ReferenceEquals(UiMan.MouseGetControl(new ScreenCoordinates(control.GlobalPixelPosition +
                        new Vector2i(control.PixelSize.X / 2, control.PixelSize.Y * fraction / 8),
                        nativeWindow.Id)), control));
                TestContext.Out.WriteLine($"100% pointer witness: {(control as Button)?.Text}; bounds={control.GlobalPixelPosition}/{control.PixelSize}; " +
                    $"centre={center.Position} hit={centerHit?.GetType().Name ?? "none"}; actual={hit?.Position}; interior={interiorHits}/7");
                // Do not turn a single clipped pixel into proof of a usable target.
                Assert.That(ReferenceEquals(centerHit, control) || interiorHits >= 3, Is.True,
                    "The default-scale drag endpoint must have a genuine usable interior, not a clipped sliver.");
            }
            Assert.That(hit, Is.Not.Null, $"No actual pointer hit for {control.Name} within its viewport.");
            return hit!.Value;
        }

        static ScreenCoordinates Center(Control control) => new(control.GlobalPixelPosition + control.PixelSize / 2,
            control.Window!.Id);
    }


    [TestCase(1f, "en-US")]
    [TestCase(1.75f, "ru-RU")]
    public async Task SilverCastingSpoonUsesExactPortraitInBothSelectedInspectors(float scale, string culture)
    {
        const string silver = "ArcaneFishingTackleCastingSpoonSilver7g";
        const string willow = "ArcaneFishingTackleSpoonWillow";
        const string silverName = "native-portrait-silver";
        const string willowName = "native-portrait-willow";
        Station station = null!;
        EntityUid rig = default, mountedWillow = default, looseSilver = default;
        NetEntity netBench = default, netRack = default, netRig = default, netSilver = default, netWillow = default;
        var oldScale = 0f;
        var oldAuto = true;
        var oldCulture = "";
        await Client.WaitAssertion(() =>
        {
            oldScale = Client.CfgMan.GetCVar(Robust.Shared.CVars.DisplayUIScale);
            oldAuto = Client.CfgMan.GetCVar(Robust.Shared.CVars.ResAutoScaleEnabled);
            oldCulture = Client.CfgMan.GetCVar(Robust.Shared.CVars.LocCultureName);
        });

        try
        {
            await Client.WaitPost(() =>
            {
                Client.CfgMan.SetCVar(Robust.Shared.CVars.ResAutoScaleEnabled, false);
                Client.CfgMan.SetCVar(Robust.Shared.CVars.DisplayUIScale, scale);
                Client.CfgMan.SetCVar(Robust.Shared.CVars.LocCultureName, culture);
            });
            await RunTicks(8);
            await Server.WaitAssertion(() =>
            {
                station = SpawnStation(MapData.MapUid, MapData.MapId, MapData.Grid);
                netBench = SEntMan.GetNetEntity(station.Bench);
                netRack = SEntMan.GetNetEntity(station.Rack);
            });
            await WaitForPower(station.Bench);
            await Server.WaitAssertion(() =>
            {
                // Real physical stock; fixture assembles one accepted but non-castable Spin
                // rig through the normal owner-ready transaction, not injected UI rows.
                rig = SSpawnAtPosition("ArcaneFishingRig", At(station.Grid, 0, 0));
                Deposit(rig);
                var parts = new (FishingRigSlot Slot, string Proto)[]
                {
                    (FishingRigSlot.Body, "ArcaneFishingBodyUltralight"),
                    (FishingRigSlot.Reel, "ArcaneFishingTackleReelFineSpin"),
                    (FishingRigSlot.Line, "ArcaneFishingTackleLineBraid"),
                    (FishingRigSlot.Terminal, willow),
                };
                // Deposit all physical parts before opening the draft.
                var fixtureParts = new Dictionary<FishingRigSlot, EntityUid>();
                foreach (var (slot, proto) in parts)
                {
                    var item = SSpawnAtPosition(proto, At(station.Grid, 0, 0));
                    if (slot == FishingRigSlot.Terminal)
                    {
                        mountedWillow = item;
                        Server.System<MetaDataSystem>().SetEntityName(item, willowName);
                    }
                    Deposit(item);
                    fixtureParts.Add(slot, item);
                }
                looseSilver = SSpawnAtPosition(silver, At(station.Grid, 0, 0));
                Server.System<MetaDataSystem>().SetEntityName(looseSilver, silverName);
                Deposit(looseSilver);
                var view = Depot.GetSnapshot(SPlayer, station.Bench);
                Assert.That(Depot.Begin(SPlayer, station.Bench, rig, view.InventoryGeneration),
                    Is.EqualTo(FishingDepotResult.Success));
                foreach (var (slot, item) in fixtureParts)
                {
                    view = Depot.GetSnapshot(SPlayer, station.Bench);
                    Assert.That(Depot.Stage(SPlayer, station.Bench, view.DraftId, view.Revision, slot, item),
                        Is.EqualTo(FishingDepotResult.Success));
                }
                view = Depot.GetSnapshot(SPlayer, station.Bench);
                Assert.That(Depot.Commit(SPlayer, station.Bench, view.DraftId, view.Revision, requireOwnerReady: true),
                    Is.EqualTo(FishingDepotResult.Success));
                var ticket = Depot.GetSnapshot(SPlayer, station.Bench).ReadyTicket;
                Assert.That(ticket, Is.Not.Zero);
                Assert.That(Depot.CollectReady(SPlayer, station.Rack, rig, ticket), Is.EqualTo(FishingDepotResult.Success));
                Assert.That(Depot.TryDeposit(SPlayer, station.Rack, rig), Is.EqualTo(FishingDepotResult.Success));
                Assert.That(Containers.GetContainer(rig, "fishing-terminal").ContainedEntities, Is.EqualTo(new[] { mountedWillow }));
                Assert.That(Containers.GetContainer(station.Rack, FishingDepotSystem.StockContainer).ContainedEntities,
                    Is.EqualTo(new[] { looseSilver }));
                netRig = SEntMan.GetNetEntity(rig);
                netSilver = SEntMan.GetNetEntity(looseSilver);
                netWillow = SEntMan.GetNetEntity(mountedWillow);
            });

            // Ordinary actual rack activation, its real snapshot and actual selected detail.
            await Activate(netRack, awaitDoAfters: false);
            await Sync();
            await Server.WaitAssertion(() => Assert.That(SUiSys.IsUiOpen(station.Rack, FishingRackUiKey.Key, SPlayer), Is.True));
            ContainerButton rackRow = null!;
            await Client.WaitAssertion(() =>
            {
                var window = GetWindow<FishingRackWindow>();
                Assert.That(window.UIScale, Is.EqualTo(scale).Within(.001f));
                Assert.That(window.CurrentSnapshot!.Rows.Single(row => row.Item == netSilver).PrototypeId, Is.EqualTo(silver));
                rackRow = GetControlFromField<BoxContainer>("_rows", window).Children.OfType<ContainerButton>()
                    .Single(row => row.VisibleInTree && row.ToolTip?.Contains(silverName, StringComparison.Ordinal) == true);
            });
            await ActivateFocused(rackRow);
            await Client.WaitAssertion(() =>
            {
                var window = GetWindow<FishingRackWindow>();
                var preview = GetControlFromField<TextureRect>("_preview", window);
                Assert.That(GetControlFromField<RichTextLabel>("_selection", window).GetMessage(), Does.Contain(silverName));
                Assert.That(preview.Texture, Is.SameAs(Portrait(silver)));
                Assert.That(preview.VisibleInTree && preview.Width > 0 && preview.Height > 0, Is.True,
                    "The selected rack inspector, not its small stock row, must show the exact 128 portrait.");
            });
            await CloseBui(FishingRackUiKey.Key, netRack);
            await Sync();

            // Real workbench verb, real owner BUI, actual row and terminal slot, then
            // select the loose Silver by UID. No direct preview/texture or filter assignment.
            await OpenActualAssembly(station);
            await Client.WaitAssertion(() => Assert.That(GetWindow<FishingDepotWindow>().UIScale, Is.EqualTo(scale).Within(.001f)));
            await ChooseRow(netRig);
            await WaitForDraft(station);
            await Sync();
            Button slotButton = null!;
            await Client.WaitAssertion(() => slotButton = ControlsUnder(GetWindow<FishingDepotWindow>())
                .OfType<FishingDepotBoardButton>().Single(button => button.VisibleInTree && button.CanKeyboardFocus &&
                    button.Text == Loc.GetString("fishing-depot-slot-terminal-short")));
            await ActivateFocused(slotButton);
            uint revision = 0;
            await Server.WaitAssertion(() =>
            {
                var view = Depot.GetSnapshot(SPlayer, station.Bench);
                revision = view.Revision;
                Assert.That(view.Slots.Single(slot => slot.Slot == FishingRigSlot.Terminal).Installed?.Item, Is.EqualTo(netWillow));
                Assert.That(view.Inventory.Single(row => row.Item == netSilver).Prototype, Is.EqualTo(silver));
            });
            var silverReference = culture == "ru-RU"
                ? "Справочно: 7 г · 5 см · встроенный крючок № 1/0"
                : "Reference: 7 g · 5 cm · integral hook #1/0";
            await Client.WaitAssertion(() =>
            {
                var window = GetWindow<FishingDepotWindow>();
                var row = ControlsUnder(window).OfType<FishingDepotBoardButton>()
                    .Single(button => button.VisibleInTree && button.Item == netSilver);
                Assert.That(row.Disabled, Is.False);
                Assert.That(ControlsUnder(row).OfType<RichTextLabel>()
                    .Any(label => label.GetMessage().Contains(silverReference, StringComparison.Ordinal)),
                    Is.True, "Actual catalogue row exposes all measured source-reference fields.");
            });
            await ChooseRow(netSilver);
            await Client.WaitAssertion(() =>
            {
                var window = GetWindow<FishingDepotWindow>();
                var proposed = GetControlFromField<TextureRect>("_proposedPortrait", window);
                var installed = GetControlFromField<TextureRect>("_installedPortrait", window);
                var comparison = GetControlFromField<RichTextLabel>("_estimate", window);
                Assert.That(comparison.GetMessage(), Does.Contain(silverName).And.Contain(willowName));
                Assert.That(comparison.VisibleInTree && comparison.Width > 0 && comparison.Height > 0, Is.True);
                Assert.That(Loc.GetString("fishing-depot-silver-spoon-reference"), Is.EqualTo(silverReference));
                Assert.That(comparison.GetMessage(), Does.Contain(silverReference));
                // Willow still has no source-rated terminal fields: do not infer them from Silver.
                Assert.That(comparison.GetMessage(), Does.Contain(Loc.GetString("fishing-depot-no-rating")));
                Assert.That(proposed.Parent, Is.SameAs(comparison.Parent));
                Assert.That(proposed.Texture, Is.SameAs(Portrait(silver)));
                Assert.That(installed.Texture, Is.SameAs(Portrait(willow)));
                Assert.That(proposed.VisibleInTree && proposed.Width > 0 && proposed.Height > 0, Is.True,
                    "The selected proposal inspector must show the exact Silver portrait.");
                Assert.That(installed.VisibleInTree && installed.Width > 0 && installed.Height > 0, Is.True);
                Assert.That(GetControlFromField<RichTextLabel>("_portraitStatus", window).VisibleInTree, Is.False);
            });
            await Server.WaitAssertion(() =>
            {
                var view = Depot.GetSnapshot(SPlayer, station.Bench);
                Assert.That(view.Revision, Is.EqualTo(revision), "Selecting a portrait never stages a physical item.");
                Assert.That(view.Slots.Single(slot => slot.Slot == FishingRigSlot.Terminal).Installed?.Item, Is.EqualTo(netWillow));
                Assert.That(Containers.GetContainer(rig, "fishing-terminal").ContainedEntities, Is.EqualTo(new[] { mountedWillow }));
                Assert.That(Containers.GetContainer(station.Rack, FishingDepotSystem.StockContainer).ContainedEntities,
                    Is.EqualTo(new[] { looseSilver }));
            });
            await CloseBui(Key, netBench);
        }
        finally
        {
            if (station is not null)
                await Server.WaitPost(() =>
                {
                    SUiSys.CloseUi(station.Rack, FishingRackUiKey.Key, SPlayer);
                    SUiSys.CloseUi(station.Bench, Key, SPlayer);
                });
            await Client.WaitPost(() =>
            {
                Client.ResolveDependency<IInputManager>().ReleaseAllKeys();
                Client.CfgMan.SetCVar(Robust.Shared.CVars.LocCultureName, oldCulture);
                Client.CfgMan.SetCVar(Robust.Shared.CVars.ResAutoScaleEnabled, oldAuto);
                Client.CfgMan.SetCVar(Robust.Shared.CVars.DisplayUIScale, oldScale);
            });
        }

        void Deposit(EntityUid item)
        {
            Assert.That(HandSys.TryPickupAnyHand(SPlayer, item, animate: false), Is.True);
            Assert.That(Depot.TryDeposit(SPlayer, station.Rack, item), Is.EqualTo(FishingDepotResult.Success));
        }

        async Task Sync()
        {
            await RunTicks(20);
            await Pair.RunUntilSynced();
        }

        async Task ChooseRow(NetEntity uid)
        {
            FishingDepotBoardButton row = null!;
            await Client.WaitAssertion(() => row = ControlsUnder(GetWindow<FishingDepotWindow>())
                .OfType<FishingDepotBoardButton>().Single(button => button.Item == uid));
            await ActivateFocused(row);
        }

        async Task ActivateFocused(Control control)
        {
            await Client.WaitAssertion(() =>
            {
                Assert.That(control.VisibleInTree && control.CanKeyboardFocus, Is.True);
                control.GrabKeyboardFocus(); // actual native keyboard stop; no direct UI result mutation
                Assert.That(UiMan.KeyboardFocused, Is.SameAs(control));
            });
            var key = new KeyEventArgs(Keyboard.Key.Return, false, false, false, false, false, 0);
            await Client.WaitPost(() => Client.ResolveDependency<IInputManager>().KeyDown(key));
            try { await RunTicks(1); }
            finally { await Client.WaitPost(() => Client.ResolveDependency<IInputManager>().KeyUp(key)); }
            await Sync();
        }

        Robust.Client.Graphics.Texture Portrait(string proto)
        {
            var cache = Client.ResolveDependency<Robust.Client.ResourceManagement.IResourceCache>();
            var texture = cache.GetResource<Robust.Client.ResourceManagement.TextureResource>(
                $"/Textures/_Arcane/Interface/Fishing/GearPreviews/terminal/{proto}.png", useFallback: false).Texture;
            Assert.That(texture.Size, Is.EqualTo(new Vector2i(128, 128)));
            return texture;
        }
    }

    private void StageAll(Station station, Rig rig, bool alreadyBegun)
    {
        var view = Depot.GetSnapshot(SPlayer, station.Bench);
        if (!alreadyBegun)
        {
            Assert.That(Depot.Begin(SPlayer, station.Bench, rig.Item, view.InventoryGeneration), Is.EqualTo(FishingDepotResult.Success));
            view = Depot.GetSnapshot(SPlayer, station.Bench);
        }
        Assert.That(view.SelectedRig, Is.EqualTo(SEntMan.GetNetEntity(rig.Item)));
        foreach (var (slot, _, _) in Parts)
        {
            Assert.That(Depot.Stage(SPlayer, station.Bench, view.DraftId, view.Revision, slot, rig.Parts[slot]),
                Is.EqualTo(FishingDepotResult.Success));
            view = Depot.GetSnapshot(SPlayer, station.Bench);
        }
        Assert.That(view.Slots.Count(slot => slot.Proposed != null), Is.EqualTo(5));
    }

    private void AssertReadyGraph(Station station, Rig rig, bool expectEmptyOrdinaryStock = true,
        IReadOnlyDictionary<FishingRigSlot, string>? expectedNames = null)
    {
        Assert.That(ReadyBin(station).ContainedEntities, Is.EqualTo(new[] { rig.Item }));
        Assert.That(Containers.GetContainer(station.Bench, FishingDepotSystem.OutputContainer).ContainedEntities, Is.Empty);
        if (expectEmptyOrdinaryStock)
        {
            Assert.That(Containers.GetContainer(station.Rack, FishingDepotSystem.RodsContainer).ContainedEntities, Is.Empty);
            Assert.That(Containers.GetContainer(station.Rack, FishingDepotSystem.StockContainer).ContainedEntities, Is.Empty);
        }
        Assert.That(SComp<TransformComponent>(rig.Item).ParentUid, Is.EqualTo(station.Rack));
        AssertMountedOriginal(rig, expectedNames);
    }

    private void AssertMountedOriginal(Rig rig, IReadOnlyDictionary<FishingRigSlot, string>? expectedNames = null)
    {
        foreach (var (slot, prototype, id) in Parts)
        {
            var part = rig.Parts[slot];
            Assert.That(Containers.GetContainer(rig.Item, id).ContainedEntities, Is.EqualTo(new[] { part }));
            Assert.That(SComp<MetaDataComponent>(part).EntityPrototype?.ID, Is.EqualTo(prototype));
            var expectedName = expectedNames != null && expectedNames.TryGetValue(slot, out var customName)
                ? customName : PartName(rig.Identity, slot);
            Assert.That(SComp<MetaDataComponent>(part).EntityName, Is.EqualTo(expectedName));
        }
        Assert.That(SComp<MetaDataComponent>(rig.Item).EntityName, Is.EqualTo(rig.Identity));
    }

    private void AssertNoForeignClaim(Station station, Rig owner, EntityUid rival, ulong ticket)
    {
        var foreign = Depot.GetSnapshot(rival, station.Bench);
        Assert.That(foreign.ReadyOutput, Is.Null);
        Assert.That(foreign.ReadyTicket, Is.Zero);
        Assert.That(foreign.RecoverAtDepot, Is.False);
        Assert.That(Depot.TryGetReadyOutput(rival, station.Rack, out _, out _), Is.False);
        Assert.That(GetRecoveryVerbs(station.Rack, rival), Is.Empty);
        Assert.That(Depot.GetRackStock(rival, station.Rack).Rows.Any(row => row.Item == owner.Item), Is.False);
        Assert.That(Depot.CollectReady(rival, station.Bench, owner.Item, ticket), Is.EqualTo(FishingDepotResult.Unavailable));
        Assert.That(Depot.CollectReady(rival, station.Rack, owner.Item, ticket), Is.EqualTo(FishingDepotResult.Unavailable));
    }

    private Rig FindRestoredRig(Station station, Rig prior)
    {
        var rig = FindOne(station.Map, "ArcaneFishingRig", prior.Identity);
        var parts = new Dictionary<FishingRigSlot, EntityUid>();
        foreach (var (slot, prototype, _) in Parts)
        {
            var part = FindOne(station.Map, prototype, PartName(prior.Identity, slot));
            Assert.That(part, Is.Not.EqualTo(prior.Parts[slot]));
            parts.Add(slot, part);
        }
        return new Rig(rig, prior.Identity, parts);
    }

    private EntityUid FindOne(EntityUid map, string prototype, string? name = null)
    {
        var matches = new List<EntityUid>();
        var query = SEntMan.AllEntityQueryEnumerator<MetaDataComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var meta, out var transform))
        {
            if (transform.MapUid == map && meta.EntityPrototype?.ID == prototype && (name == null || meta.EntityName == name))
                matches.Add(uid);
        }
        Assert.That(matches, Has.Count.EqualTo(1), $"Expected exactly one {prototype} {name} in the loaded map");
        return matches.Single();
    }

    private int CountProto(EntityUid map, string prototype)
    {
        var count = 0;
        var query = SEntMan.AllEntityQueryEnumerator<MetaDataComponent, TransformComponent>();
        while (query.MoveNext(out _, out var meta, out var transform))
            if (transform.MapUid == map && meta.EntityPrototype?.ID == prototype)
                count++;
        return count;
    }

    private IEnumerable<Verb> GetRecoveryVerbs(EntityUid rack, EntityUid actor)
        => Server.System<SharedVerbSystem>().GetLocalVerbs(rack, actor, typeof(InteractionVerb))
            .Where(verb => verb.Text == Loc.GetString("fishing-depot-recover-ready-verb"));

    private static string PartName(string rigName, FishingRigSlot slot) => $"{rigName}-{slot}";
    private static EntityCoordinates At(EntityUid grid, int x, int y) => new(grid, new Vector2(x + 0.5f, y + 0.5f));
    private BaseContainer ReadyBin(Station station) => Containers.GetContainer(station.Rack, FishingDepotSystem.ReadyContainer);
    private bool ToggleRack(Station station) => Server.System<SharedDeviceLinkSystem>().ToggleLink(SPlayer, station.Bench,
        station.Rack, FishingDepotSystem.SourcePort, FishingDepotSystem.SinkPort);

    // Read-only observation of the actual live wire instances in this test, never a
    // setter or a second API that could grant a receipt or change authorization.
    private ulong ReadServerBinding()
    {
        var viewers = ReadField<System.Collections.IDictionary>(Server.System<FishingDepotUiSystem>(), "_viewers");
        var view = viewers[SPlayer];
        Assert.That(view, Is.Not.Null);
        return ReadField<ulong>(view!, "Binding");
    }

    private (ulong Binding, uint Acknowledged) ReadClientBinding(NetEntity bench)
    {
        Assert.That(TryGetBui(Key, out var ui, bench), Is.True);
        Assert.That(ui, Is.TypeOf<FishingDepotBoundUserInterface>());
        return (ReadField<ulong>(ui!, "_binding"), ReadField<uint>(ui!, "_acknowledged"));
    }

    private static IEnumerable<Control> ControlsUnder(Control root)
    {
        foreach (var child in root.Children)
        {
            yield return child;
            foreach (var nested in ControlsUnder(child))
                yield return nested;
        }
    }

    private static T VisibleNamed<T>(Control root, string name) where T : Control
        => ControlsUnder(root).OfType<T>().Single(control => control.VisibleInTree && control.Name == name);

    private static T ReadField<T>(object instance, string name)
    {
        var field = instance.GetType().GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        Assert.That(field, Is.Not.Null, $"Missing actual wire field {name}");
        return (T) field!.GetValue(instance)!;
    }

    private async Task OpenActualAssembly(Station station)
    {
        await Server.WaitAssertion(() =>
        {
            var verbs = Server.System<SharedVerbSystem>();
            var verb = verbs.GetLocalVerbs(station.Bench, SPlayer, typeof(AlternativeVerb))
                .Single(v => v.Text == Loc.GetString("fishing-depot-assembly-verb"));
            verbs.ExecuteVerb(verb, SPlayer, station.Bench);
            Assert.That(SUiSys.IsUiOpen(station.Bench, Key, SPlayer), Is.True);
        });
        await RunTicks(20);
        await Pair.RunUntilSynced();
    }

    private async Task WaitForDraft(Station station)
    {
        var id = 0UL;
        for (var i = 0; i < 10 && id == 0; i++)
        {
            await RunTicks(6);
            await Server.WaitAssertion(() => id = Depot.GetSnapshot(SPlayer, station.Bench).DraftId);
        }
        Assert.That(id, Is.Not.Zero, "Actual client row click must open a draft");
    }

    private async Task WaitForReady(Station station, Rig expected,
        IReadOnlyDictionary<FishingRigSlot, string>? expectedNames = null,
        IReadOnlyCollection<EntityUid>? expectedLooseStock = null)
    {
        ulong ticket = 0;
        for (var i = 0; i < 10 && ticket == 0; i++)
        {
            await RunTicks(6);
            await Server.WaitAssertion(() => ticket = Depot.GetSnapshot(SPlayer, station.Bench).ReadyTicket);
        }
        Assert.That(ticket, Is.Not.Zero, "Actual client Commit must create a real owner receipt");
        await Server.WaitAssertion(() =>
        {
            AssertReadyGraph(station, expected, expectEmptyOrdinaryStock: expectedLooseStock == null,
                expectedNames: expectedNames);
            if (expectedLooseStock != null)
            {
                Assert.That(Containers.GetContainer(station.Rack, FishingDepotSystem.RodsContainer).ContainedEntities, Is.Empty);
                Assert.That(Containers.GetContainer(station.Rack, FishingDepotSystem.StockContainer).ContainedEntities,
                    Is.EquivalentTo(expectedLooseStock));
            }
        });
    }

    private async Task WaitForPower(EntityUid machine)
    {
        var powered = false;
        for (var i = 0; i < 40 && !powered; i++)
        {
            await RunTicks(8);
            await Server.WaitAssertion(() =>
            {
                var receiver = SComp<ApcPowerReceiverComponent>(machine);
                Assert.That(receiver.NeedsPower, Is.True);
                powered = receiver.Powered;
            });
        }
        Assert.That(powered, Is.True, "Actual charged APC must power the workbench, no override");
    }
}

/// <summary>Test-only real native BeforeEquippingHand callback closes the exact assembly BUI.</summary>
[RegisterComponent]
public sealed partial class FishingReadyClosePickupProbeComponent : Component
{
    public EntityUid Bench;
    public EntityUid Item;
    public bool Ran;
}

public sealed partial class FishingReadyClosePickupProbeSystem : EntitySystem
{
    [Dependency] private SharedUserInterfaceSystem _ui = default!;
    public override void Initialize()
        => SubscribeLocalEvent<FishingReadyClosePickupProbeComponent, BeforeEquippingHandEvent>(OnPickup);

    private void OnPickup(Entity<FishingReadyClosePickupProbeComponent> probe, ref BeforeEquippingHandEvent args)
    {
        if (probe.Comp.Ran || args.Item != probe.Comp.Item)
            return;
        probe.Comp.Ran = true;
        _ui.CloseUi(probe.Comp.Bench, FishingDepotUiKey.Workbench, probe.Owner);
    }
}

/// <summary>Test-only access callback retires/reopens an actual owner BUI while a snapshot is being queried.</summary>
[RegisterComponent]
public sealed partial class FishingReadyReopenViewProbeComponent : Component
{
    public EntityUid Bench;
    public int ChecksRemaining;
    public bool Ran;
    public bool Reopened;
}

public sealed partial class FishingReadyReopenViewProbeSystem : EntitySystem
{
    [Dependency] private SharedUserInterfaceSystem _ui = default!;
    public override void Initialize()
        => SubscribeLocalEvent<FishingReadyReopenViewProbeComponent, InteractionAttemptEvent>(OnAccess);

    private void OnAccess(Entity<FishingReadyReopenViewProbeComponent> probe, ref InteractionAttemptEvent args)
    {
        if (probe.Comp.Ran || args.Target != probe.Comp.Bench || --probe.Comp.ChecksRemaining > 0)
            return;
        probe.Comp.Ran = true;
        _ui.CloseUi(probe.Comp.Bench, FishingDepotUiKey.Workbench, probe.Owner);
        // Test systems are discovered on both sides; resolve the server-only UI
        // system from the server manager when this test-only callback actually runs.
        probe.Comp.Reopened = EntityManager.System<FishingDepotUiSystem>().OpenFor(probe.Comp.Bench, probe.Owner);
    }
}
