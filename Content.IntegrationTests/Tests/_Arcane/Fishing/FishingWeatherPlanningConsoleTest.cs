#nullable enable
using System.Linq;
using System.Numerics;
using Content.Arcane.Client.Bitrunning.UI;
using Content.Arcane.Server.Fishing.Weather;
using Content.Arcane.Shared.Bitrunning;
using Content.Arcane.Shared.Bitrunning.Components;
using Content.Arcane.Shared.Fishing.Weather;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server.Atmos.EntitySystems;
using Content.Server.GameTicking;
using Content.Server.Power.Components;
using Content.Shared.Atmos;
using Content.Shared.DeviceLinking;
using Content.Shared.GameTicking;
using Content.Shared.Light.Components;
using Content.Shared.Weather;
using Robust.Client.Input;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared;
using Robust.Shared.Configuration;
using Robust.Shared.Input;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.IntegrationTests.Tests._Arcane.Fishing;

public sealed class FishingWeatherPlanningConsoleTest : InteractionTest
{
    protected override string PlayerPrototype => "MobHuman";
    public override PoolSettings PoolSettings => new()
    {
        Connected = true, DummyTicker = false, Dirty = true, Destructive = true, Fresh = true,
    };

    [Test]
    public async Task RealConsoleRefreshIsReadOnlyAndScannerRedactsForecastOnActiveMap()
    {
        EntityUid serverUid = default, console = default;
        NetEntity netConsole = default;
        await Server.WaitAssertion(() =>
        {
            Assert.That(Server.System<ServerGameTicker>().RunLevel, Is.EqualTo(GameRunLevel.InRound));
            // Physically powered fixture with native BUI; direct device linking is fixture setup only.
            var gas = new float[Atmospherics.AdjustedNumberOfGases];
            gas[(int) Gas.Oxygen] = 21.824779f;
            gas[(int) Gas.Nitrogen] = 82.10312f;
            Server.System<AtmosphereSystem>().SetMapAtmosphere(MapData.MapUid, false,
                new GasMixture(gas, Atmospherics.T20C));
            var tile = new Tile(TileMan["Plating"].TileId);
            List<(Vector2i, Tile)> tiles = [];
            for (var x = -4; x <= 5; x++)
            for (var y = -3; y <= 3; y++)
                tiles.Add((new Vector2i(x, y), tile));
            MapSystem.SetTiles(MapData.Grid.Owner, MapData.Grid.Comp, tiles);
            var origin = At(1, 1);
            Transform.SetCoordinates(SPlayer, origin);
            PlayerCoords = SEntMan.GetNetCoordinates(origin);
            for (var x = -3; x <= 3; x++)
                SSpawnAtPosition("CableApcExtension", At(x, 0));
            SSpawnAtPosition("APCHyperCapacity", At(-2, 0));
            // Two real finite stock APCs support the console working-load startup transient.
            SSpawnAtPosition("APCHyperCapacity", At(3, 0));
            serverUid = SSpawnAtPosition("QuantumServer", At(2, 0));
            console = SSpawnAtPosition("QuantumConsole", At(1, 0));
            netConsole = SEntMan.GetNetEntity(console);
            Target = netConsole;
            TargetCoords = SEntMan.GetNetCoordinates(At(1, 0));
            SEntMan.System<SharedDeviceLinkSystem>().SaveLinks(null, serverUid, console,
                [("BitrunningServerSource", "BitrunningConsoleSink")]);
            SComp<QuantumServerComponent>(serverUid).ScannerTier = 0;
            SComp<QuantumServerComponent>(serverUid).Points = 1; // enough points must not bypass scanner disclosure
        });
        var powered = false;
        for (var i = 0; i < 40 && !powered; i++)
        {
            await RunTicks(8);
            await Server.WaitAssertion(() => powered = SComp<ApcPowerReceiverComponent>(serverUid).Powered &&
                                                       SComp<ApcPowerReceiverComponent>(console).Powered);
        }
        Assert.That(powered, Is.True);
        // Let normal native supply ramp settle before a real activation raises the console draw.
        await RunTicks(60);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SComp<ApcPowerReceiverComponent>(serverUid).Powered, Is.True);
            Assert.That(SComp<ApcPowerReceiverComponent>(console).Powered, Is.True);
        });
        await Server.WaitAssertion(() =>
        {
            var actor = SEntMan.GetEntity(Player);
            var actorTransform = SComp<TransformComponent>(actor);
            var consoleTransform = SComp<TransformComponent>(console);
            var blockers = SEntMan.System<Content.Shared.ActionBlocker.ActionBlockerSystem>();
            TestContext.Progress.WriteLine($"FORECAST-NATIVE actor={actor} fixture={SPlayer} attached={ServerSession!.AttachedEntity} actorCoords={actorTransform.Coordinates} actorMap={actorTransform.MapUid} consoleCoords={consoleTransform.Coordinates} consoleMap={consoleTransform.MapUid} tier={SComp<QuantumServerComponent>(serverUid).ScannerTier} power={SComp<ApcPowerReceiverComponent>(console).Powered} range={InteractSys.InRangeUnobstructed(actor, console)} accessible={InteractSys.IsAccessible(actor, console)} interact={blockers.CanInteract(actor, console)} complex={blockers.CanComplexInteract(actor)} beforeOpen={SUiSys.IsUiOpen(console, QuantumConsoleUiKey.Key, actor)}");
            Assert.That(actor, Is.EqualTo(SPlayer));
            Assert.That(ServerSession.AttachedEntity, Is.EqualTo(actor));
            var activated = InteractSys.InteractionActivate(actor, console);
            var serverOpen = SUiSys.IsUiOpen(console, QuantumConsoleUiKey.Key, actor);
            TestContext.Progress.WriteLine($"FORECAST-NATIVE activated={activated} serverOpen={serverOpen}");
            Assert.That(activated, Is.True, "Actual in-world console activation must succeed.");
            Assert.That(serverOpen, Is.True, "The native server BUI must be open for the actual actor.");
        });
        var clientOpen = false;
        for (var attempt = 0; attempt < 10 && !clientOpen; attempt++)
        {
            await RunTicks(4);
            await Pair.RunUntilSynced();
            await Client.WaitAssertion(() => clientOpen = CUiSys.IsUiOpen(CEntMan.GetEntity(netConsole), QuantumConsoleUiKey.Key, CEntMan.GetEntity(Player)));
        }
        TestContext.Progress.WriteLine($"FORECAST-NATIVE clientOpen={clientOpen}");
        Assert.That(clientOpen, Is.True, "Real client BUI should arrive after its server opening.");
        await Server.WaitAssertion(() =>
        {
            Assert.That(SComp<ApcPowerReceiverComponent>(serverUid).Powered, Is.True);
            Assert.That(SComp<ApcPowerReceiverComponent>(console).Powered, Is.True);
            Assert.That(SUiSys.IsUiOpen(console, QuantumConsoleUiKey.Key, SPlayer), Is.True);
        });
        Assert.That(TryGetBui(QuantumConsoleUiKey.Key, out var bui, netConsole), Is.True);
        Assert.That(bui, Is.TypeOf<QuantumConsoleBUI>());
        await Client.WaitAssertion(() =>
        {
            var state = State();
            Assert.That(state.Connected, Is.True);
            Assert.That(state.ScannerTier, Is.Zero);
            Assert.That(state.Domains.Single(row => row.Id == "LoneStarLake").Name,
                Is.EqualTo(Loc.GetString("bitrunning-console-redacted")));
            Assert.That(state.Domains.Single(row => row.Id == "MudwaterRiver").Name,
                Is.EqualTo(Loc.GetString("bitrunning-console-redacted")));
            Assert.That(state.Domains.Single(row => row.Id == "EmeraldLake").Name,
                Is.EqualTo(Loc.GetString("bitrunning-console-redacted")));
            Assert.That(state.Domains.All(row => row.WeatherAdvice == null), Is.True);
            Assert.That(UiMan.KeyboardFocused, Is.SameAs(Planning()));
            AssertNoOocHelp();
        });
        // An undisclosed forecast cannot be opened, even by the same keyboard route.
        await Press(EngineKeyFunctions.TextSubmit);
        await Client.WaitAssertion(() => Assert.That(
            Descendants<FishingWeatherAdvicePanel>(GetWindow<QuantumConsoleWindow>()).Any(p => p.VisibleInTree), Is.False));

        // The actual category remains reachable even with no disclosed forecast. The
        // physical keyboard toggles the existing filter on release, never deploys.
        await FocusCategory(previous: false);
        await Client.WaitAssertion(() =>
        {
            AssertCategory(false);
            AssertCategoryAvailability();
            AssertNoOocHelp();
        });
        await ToggleCategory(wasSelected: false);
        await Client.WaitAssertion(() =>
        {
            AssertCategory(true);
            AssertCategoryAvailability();
            AssertNoOocHelp();
            var domains = Descendants<BoxContainer>(GetWindow<QuantumConsoleWindow>())
                .Single(control => control.Name == "DomainList");
            var headers = Descendants<Button>(domains).Where(button => button.VisibleInTree &&
                button.Text?.StartsWith("▸ ", StringComparison.Ordinal) == true).ToArray();
            var state = State();
            var fishing = state.Domains.Where(domain => domain.IsFishing).ToArray();
            string CodeUnits(string? value) => value == null ? "<null>" :
                string.Join(" ", value.Select(character => ((int) character).ToString("X4")));
            TestContext.Progress.WriteLine($"CATEGORY-NATIVE tier={state.ScannerTier} points={state.ServerPoints} " +
                $"rows={string.Join(" | ", fishing.Select(row => $"{row.Id}=[{row.Name}]<{CodeUnits(row.Name)}>"))} " +
                $"headers={string.Join(" | ", headers.Select(button => $"[{button.Text}]<{CodeUnits(button.Text)}>"))}");
            Assert.That(state.ScannerTier, Is.Zero);
            Assert.That(state.ServerPoints, Is.EqualTo(1));
            Assert.That(fishing.Select(row => row.Id).Distinct().Count(), Is.EqualTo(fishing.Length));
            var redacted = Loc.GetString("bitrunning-console-redacted");
            Assert.That(fishing.Single(row => row.Id == "LoneStarLake").Name, Is.EqualTo(redacted));
            Assert.That(fishing.Single(row => row.Id == "MudwaterRiver").Name, Is.EqualTo(redacted));
            Assert.That(fishing.Single(row => row.Id == "EmeraldLake").Name, Is.EqualTo(redacted));
            // The globally loaded FishingMapEnvironmentTest TestPrototypes explicitly
            // declare these two peaceful fishing identities hiddenUntilScanned:false.
            // They are test-only, not additional disclosed public domains. Lighting
            // fixtures omit difficulty (default Easy), so the fishing filter excludes them.
            foreach (var row in fishing)
            {
                if (row.Id is "LoneStarLake" or "MudwaterRiver" or "EmeraldLake")
                    Assert.That(row.Name, Is.EqualTo(redacted));
                else
                {
                    Assert.That(row.Id, Is.AnyOf("TestFishingEnvironmentClockDomain", "TestFishingEnvironmentConflictDomain"));
                    Assert.That(row.Name, Is.EqualTo(Loc.GetString("bitrunning-domain-lone-star-lake-name")));
                }
            }
            Assert.That(headers.Select(button => button.Text), Is.EquivalentTo(fishing.Select(row => $"▸ {row.Name}")));
            Assert.That(state.Domains.All(domain => domain.WeatherAdvice == null), Is.True);
            Assert.That(Descendants<FishingWeatherAdvicePanel>(domains).Any(panel => panel.VisibleInTree), Is.False);
            Assert.That(Descendants<Button>(domains).Any(button => button.CanKeyboardFocus), Is.False,
                "The tier-zero category does not create an undisclosed deploy focus target.");
        });
        await FocusCategory(previous: true);
        await PhysicalTap(Keyboard.Key.Tab);
        await Client.WaitAssertion(() =>
        {
            Assert.That(UiMan.KeyboardFocused, Is.SameAs(Planning()));
            AssertCategory(true);
        });
        await FocusCategory(previous: true);
        await ToggleCategory(wasSelected: true);
        await Server.WaitAssertion(() => Assert.That(SComp<QuantumServerComponent>(serverUid).Points, Is.EqualTo(1)));

        // The normally installed scanner is tier 1. Mutating this fixture input tests the real
        // existing disclosure predicate; it is not a scanner-upgrade interaction test.
        await Server.WaitAssertion(() => SComp<QuantumServerComponent>(serverUid).ScannerTier = 1);
        await Refresh();
        long startingMinute = 0, startingMissouriMinute = 0, startingEmeraldMinute = 0;
        await Client.WaitAssertion(() =>
        {
            var state = State();
            var row = state.Domains.Single(row => row.Id == "LoneStarLake");
            Assert.That(row.Name, Is.EqualTo(Loc.GetString("bitrunning-domain-lone-star-lake-name")));
            Assert.That(state.Domains.Where(row => row.WeatherAdvice != null).Select(row => row.Id),
                Is.EquivalentTo(new[] { "LoneStarLake", "MudwaterRiver", "EmeraldLake" }));
            var missouri = state.Domains.Single(row => row.Id == "MudwaterRiver").WeatherAdvice!;
            var emeraldRow = state.Domains.Single(row => row.Id == "EmeraldLake");
            Assert.That(emeraldRow.Name, Is.EqualTo(Loc.GetString("bitrunning-domain-emerald-lake-name")));
            var emerald = emeraldRow.WeatherAdvice!;
            Assert.That(emerald.Windows, Has.Length.EqualTo(6));
            Assert.That(emerald.Samples, Has.Length.EqualTo(25));
            Assert.That(Absolute(emerald) - Absolute(row.WeatherAdvice!), Is.EqualTo(60));
            Assert.That(row.WeatherAdvice!.Windows, Has.Length.EqualTo(6));
            Assert.That(row.WeatherAdvice.Samples, Has.Length.EqualTo(25));
            Assert.That(missouri.Samples, Has.Length.EqualTo(25));
            Assert.That(missouri.LocalDay, Is.EqualTo(row.WeatherAdvice.LocalDay));
            Assert.That(missouri.LocalMinute, Is.EqualTo(row.WeatherAdvice.LocalMinute));
            startingMinute = Absolute(row.WeatherAdvice);
            startingMissouriMinute = Absolute(missouri);
            startingEmeraldMinute = Absolute(emerald);
        });
        FishingWeatherAdvicePanel panel = null!;
        var priorScale = 0f;
        var priorAutoScale = false;
        await Client.WaitPost(() =>
        {
            var config = Client.ResolveDependency<IConfigurationManager>();
            priorScale = config.GetCVar(CVars.DisplayUIScale);
            priorAutoScale = config.GetCVar(CVars.ResAutoScaleEnabled);
            config.SetCVar(CVars.ResAutoScaleEnabled, false);
        });
        try
        {
            foreach (var scale in new[] { 1f, 1.75f })
            {
                await Client.WaitPost(() => Client.ResolveDependency<IConfigurationManager>().SetCVar(CVars.DisplayUIScale, scale));
                await RunTicks(3);
                await Client.WaitAssertion(() =>
                {
                    var window = GetWindow<QuantumConsoleWindow>();
                    Assert.That(window.UIScale, Is.EqualTo(scale).Within(0.001f));
                    Assert.That(window.Size.X, Is.LessThanOrEqualTo(UiMan.WindowRoot.Size.X + 1f));
                    Assert.That(window.Size.Y, Is.LessThanOrEqualTo(UiMan.WindowRoot.Size.Y + 1f));
                    Assert.That(UiMan.KeyboardFocused, Is.SameAs(Planning()));
                    AssertNoOocHelp();
                    AssertForecastPresentation(false);
                });

                // Direct category entry at both real scales, without opening the forecast.
                // Restore the exact prior filter before the original forecast/deploy regression.
                bool wasFishing = false;
                await Client.WaitAssertion(() => wasFishing = !RandomDomainButton().Visible);
                await FocusCategory(previous: wasFishing);
                await ToggleCategory(wasSelected: wasFishing);
                await Client.WaitAssertion(() =>
                    Assert.That(Descendants<FishingWeatherAdvicePanel>(GetWindow<QuantumConsoleWindow>())
                        .Any(forecast => forecast.VisibleInTree), Is.False));
                await FocusCategory(previous: true);
                await ToggleCategory(wasSelected: !wasFishing);
                await Server.WaitAssertion(() => Assert.That(SComp<QuantumServerComponent>(serverUid).Points, Is.EqualTo(1)));

                await Press(EngineKeyFunctions.TextSubmit);
                await Client.WaitAssertion(() =>
                {
                    var window = GetWindow<QuantumConsoleWindow>();
                    var visible = Descendants<FishingWeatherAdvicePanel>(window).Single(p => p.VisibleInTree);
                    if (panel != null)
                        Assert.That(visible, Is.SameAs(panel));
                    panel = visible;
                    Assert.That(UiMan.KeyboardFocused, Is.SameAs(Planning()));
                    AssertForecastPresentation(true);
                    var texts = Descendants<RichTextLabel>(panel).Select(label => label.Text).ToArray();
                    Assert.That(texts, Has.Length.EqualTo(10));
                    Assert.That(panel.Graph.SampleCount, Is.EqualTo(25));
                    Assert.That(panel.Graph.Size.X, Is.GreaterThan(0));
                    Assert.That(panel.Graph.Size.X, Is.LessThanOrEqualTo(panel.Size.X + 1));
                    Assert.That(texts.All(text => !string.IsNullOrEmpty(text)), Is.True);
                    Assert.That(panel.Graph.ToolTip, Is.EqualTo(Loc.GetString("bitrunning-fishing-advice-chart-tooltip")));
                    AssertNoOocHelp();
                    AssertNowText(texts);
                    Assert.That(Descendants<Button>(window).Any(button => button.VisibleInTree &&
                        button.Text == $"▾ {Loc.GetString("bitrunning-domain-lone-star-lake-name")}"), Is.True);
                });

                await ClickControl(panel.Graph, EngineKeyFunctions.UIClick);
                await Client.WaitAssertion(() =>
                {
                    Assert.That(panel.Graph.SelectedIndex, Is.InRange(1, 23));
                    Assert.That(UiMan.KeyboardFocused, Is.SameAs(Planning()));
                });

                if (scale == 1.75f)
                {
                    // A real native UI instance at the larger scale, not a mouse click or a second window.
                    var before = 0f;
                    var afterDown = 0f;
                    await Client.WaitAssertion(() => before = Planning().VScrollTarget);
                    await Press(EngineKeyFunctions.TextCursorDown);
                    await Client.WaitAssertion(() => afterDown = Planning().VScrollTarget);
                    await Press(EngineKeyFunctions.TextCursorUp);
                    await Client.WaitAssertion(() => Assert.That(afterDown > before || Planning().VScrollTarget < afterDown,
                        Is.True, "Compact forecast can be scrolled with the bound keys"));
                }
                else
                {
                    await Press(EngineKeyFunctions.TextSubmit);
                    await Client.WaitAssertion(() =>
                    {
                        Assert.That(panel.VisibleInTree, Is.False);
                        Assert.That(Descendants<RichTextLabel>(panel).All(label => string.IsNullOrEmpty(label.Text)), Is.True);
                        Assert.That(panel.Graph.SampleCount, Is.Zero);
                        AssertForecastPresentation(false);
                    });
                }
            }
        }
        finally
        {
            await Client.WaitPost(() =>
            {
                var config = Client.ResolveDependency<IConfigurationManager>();
                config.SetCVar(CVars.ResAutoScaleEnabled, priorAutoScale);
                config.SetCVar(CVars.DisplayUIScale, priorScale);
            });
        }
        // An unbound action must not toggle the forecast. Test a new actual physical
        // binding through the native input manager and restore the user's settings;
        // no control-binding instructions belong on the in-character console.
        KeyBindingRegistration[]? originalSubmit = null;
        var originalModified = false;
        try
        {
            await Client.WaitAssertion(() =>
            {
                var input = Client.ResolveDependency<IInputManager>();
                Assert.That(UiMan.KeyboardFocused, Is.SameAs(Planning()));
                Assert.That(panel.VisibleInTree, Is.True);
                Assert.That(input.AllBindings.Any(binding => binding.BaseKey == Keyboard.Key.F13), Is.False);
                originalModified = input.IsKeyFunctionModified(EngineKeyFunctions.TextSubmit);
                originalSubmit = input.GetKeyBindings(EngineKeyFunctions.TextSubmit).Select(SnapshotBinding).ToArray();
                foreach (var binding in input.GetKeyBindings(EngineKeyFunctions.TextSubmit).ToArray())
                    input.RemoveBinding(binding);
            });
            await Refresh();
            await Client.WaitAssertion(() =>
            {
                Assert.That(Client.ResolveDependency<IInputManager>()
                    .TryGetKeyBinding(EngineKeyFunctions.TextSubmit, out _), Is.False);
                AssertNoOocHelp();
                AssertForecastPresentation(true);
            });
            await PhysicalSubmit(wasExpanded: true);
            await Client.WaitAssertion(() => Assert.That(panel.VisibleInTree, Is.True,
                "An unregistered physical key cannot toggle the forecast."));
            await Client.WaitPost(() => Client.ResolveDependency<IInputManager>().RegisterBinding(new KeyBindingRegistration
            {
                Function = EngineKeyFunctions.TextSubmit,
                BaseKey = Keyboard.Key.F13,
                Type = KeyBindingType.State,
            }));
            await Refresh();
            await Client.WaitAssertion(() =>
            {
                var input = Client.ResolveDependency<IInputManager>();
                var binding = input.GetKeyBinding(EngineKeyFunctions.TextSubmit);
                Assert.That(binding.BaseKey, Is.EqualTo(Keyboard.Key.F13));
                Assert.That(input.TryGetKeyBinding(EngineKeyFunctions.TextSubmit, out _), Is.True);
                AssertNoOocHelp();
                AssertForecastPresentation(true);
            });
            await PhysicalSubmit(wasExpanded: true);
            await Client.WaitAssertion(() =>
            {
                Assert.That(panel.VisibleInTree, Is.False);
                AssertForecastPresentation(false);
            });
            await PhysicalSubmit(wasExpanded: false);
            await Client.WaitAssertion(() =>
            {
                Assert.That(panel.VisibleInTree, Is.True);
                AssertForecastPresentation(true);
            });
        }
        finally
        {
            if (originalSubmit != null)
            {
                await Client.WaitPost(() =>
                {
                    var input = Client.ResolveDependency<IInputManager>();
                    input.ReleaseAllKeys();
                    if (!originalModified)
                        input.ResetBindingsFor(EngineKeyFunctions.TextSubmit);
                    else
                    {
                        foreach (var bound in input.GetKeyBindings(EngineKeyFunctions.TextSubmit).ToArray())
                            input.RemoveBinding(bound);
                        foreach (var binding in originalSubmit)
                            input.RegisterBinding(binding);
                    }
                });
            }
        }
        await Refresh();
        await Server.WaitAssertion(() => Assert.That(SComp<QuantumServerComponent>(serverUid).DomainMapUid, Is.Null,
            "Opening or closing a read-only forecast must never deploy a domain"));
        await RunTicks(Pair.SecondsToTicks(4));
        await Refresh();
        await Client.WaitAssertion(() =>
        {
            var advice = State().Domains.Single(row => row.Id == "LoneStarLake").WeatherAdvice!;
            Assert.That(Absolute(advice), Is.GreaterThan(startingMinute));
            Assert.That(panel.VisibleInTree, Is.True);
            Assert.That(Descendants<FishingWeatherAdvicePanel>(GetWindow<QuantumConsoleWindow>())
                .Single(p => p.VisibleInTree), Is.SameAs(panel));
        });

        // Select another disclosed location using actual native keyboard navigation and inspect
        // a graph sample through a real GUI click, then close/reopen and verify independent time.
        await Press(EngineKeyFunctions.TextSubmit);
        await Press(EngineKeyFunctions.TextCursorRight);
        await Press(EngineKeyFunctions.TextSubmit);
        FishingWeatherAdvicePanel missouriPanel = null!;
        await Client.WaitAssertion(() =>
        {
            missouriPanel = Descendants<FishingWeatherAdvicePanel>(GetWindow<QuantumConsoleWindow>())
                .Single(p => p.VisibleInTree);
            Assert.That(missouriPanel, Is.Not.SameAs(panel));
            Assert.That(Descendants<Button>(missouriPanel.Parent!).Any(button => button.VisibleInTree &&
                button.Text == $"▾ {Loc.GetString("bitrunning-domain-mudwater-river-name")}"), Is.True);
            AssertNoOocHelp();
            Assert.That(Absolute(State().Domains.Single(row => row.Id == "MudwaterRiver").WeatherAdvice!),
                Is.GreaterThan(startingMissouriMinute));
        });
        await ClickControl(missouriPanel.Graph, EngineKeyFunctions.UIClick);
        int selected = 0;
        await Client.WaitAssertion(() =>
        {
            selected = missouriPanel.Graph.SelectedIndex;
            Assert.That(selected, Is.InRange(1, 23));
            Assert.That(UiMan.KeyboardFocused, Is.SameAs(Planning()));
        });
        await Press(EngineKeyFunctions.TextCursorRight);
        await Client.WaitAssertion(() => Assert.That(missouriPanel.Graph.SelectedIndex, Is.EqualTo(selected + 1)));
        await Press(EngineKeyFunctions.TextSubmit);
        await Client.WaitAssertion(() =>
        {
            Assert.That(missouriPanel.Graph.SampleCount, Is.Zero);
            Assert.That(missouriPanel.VisibleInTree, Is.False);
        });
        await Press(EngineKeyFunctions.TextSubmit);
        await Client.WaitAssertion(() =>
        {
            Assert.That(missouriPanel.VisibleInTree, Is.True);
            Assert.That(missouriPanel.Graph.SampleCount, Is.EqualTo(25));
        });
        // The new third disclosed location uses the same native keyboard route and independent graph.
        await Press(EngineKeyFunctions.TextSubmit);
        await Press(EngineKeyFunctions.TextCursorRight);
        await Press(EngineKeyFunctions.TextSubmit);
        FishingWeatherAdvicePanel emeraldPanel = null!;
        await Client.WaitAssertion(() =>
        {
            emeraldPanel = Descendants<FishingWeatherAdvicePanel>(GetWindow<QuantumConsoleWindow>())
                .Single(p => p.VisibleInTree);
            Assert.That(emeraldPanel, Is.Not.SameAs(panel));
            Assert.That(emeraldPanel, Is.Not.SameAs(missouriPanel));
            Assert.That(Descendants<Button>(emeraldPanel.Parent!).Any(button => button.VisibleInTree &&
                button.Text == $"▾ {Loc.GetString("bitrunning-domain-emerald-lake-name")}"), Is.True);
            Assert.That(emeraldPanel.Graph.SampleCount, Is.EqualTo(25));
            var state = State();
            var now = state.Domains.Single(row => row.Id == "EmeraldLake").WeatherAdvice!;
            var texasNow = state.Domains.Single(row => row.Id == "LoneStarLake").WeatherAdvice!;
            Assert.That(Absolute(now), Is.GreaterThan(startingEmeraldMinute));
            Assert.That(Absolute(now) - Absolute(texasNow), Is.EqualTo(60));
            AssertNoOocHelp();
        });
        await NoDeployment();
        await Press(EngineKeyFunctions.TextSubmit);
        await Press(EngineKeyFunctions.TextCursorLeft);
        await Press(EngineKeyFunctions.TextSubmit);
        await Client.WaitAssertion(() =>
        {
            Assert.That(missouriPanel.VisibleInTree, Is.True);
            Assert.That(emeraldPanel.VisibleInTree, Is.False);
            Assert.That(emeraldPanel.Graph.SampleCount, Is.Zero);
        });
        // Mouse expands the actually selected Texas row, independent of the previous location.
        Button texasButton = null!;
        await Client.WaitAssertion(() =>
        {
            Assert.That(panel.Parent, Is.Not.Null);
            texasButton = Descendants<Button>(panel.Parent!)
                .Single(button => button.VisibleInTree && button.Text == $"▸ {Loc.GetString("bitrunning-domain-lone-star-lake-name")}");
        });
        await ClickControl(texasButton, EngineKeyFunctions.UIClick);
        await Client.WaitAssertion(() =>
        {
            Assert.That(panel.VisibleInTree, Is.True);
            Assert.That(missouriPanel.Graph.SampleCount, Is.Zero);
            Assert.That(missouriPanel.VisibleInTree, Is.False);
        });
        await Server.WaitAssertion(() =>
        {
            Assert.That(SComp<QuantumServerComponent>(serverUid).DomainMapUid, Is.Null);
            Assert.That(SComp<QuantumServerComponent>(serverUid).Points, Is.EqualTo(1));
        });

        // The real selected deploy control is reachable by the user's mapped physical keys,
        // at both requested scales. Tab always changes focus; Enter on the forecast never deploys.
        Button Deploy(FishingWeatherAdvicePanel selected) => Descendants<Button>(selected.Parent!)
            .Single(button => button.Text == Loc.GetString("bitrunning-ui-button-deploy"));
        var priorDeployScale = 0f;
        var priorDeployAutoScale = false;
        await Client.WaitPost(() =>
        {
            var config = Client.ResolveDependency<IConfigurationManager>();
            priorDeployScale = config.GetCVar(CVars.DisplayUIScale);
            priorDeployAutoScale = config.GetCVar(CVars.ResAutoScaleEnabled);
            config.SetCVar(CVars.ResAutoScaleEnabled, false);
        });
        try
        {
            foreach (var scale in new[] { 1f, 1.75f })
            {
                await Client.WaitPost(() => Client.ResolveDependency<IConfigurationManager>()
                    .SetCVar(CVars.DisplayUIScale, scale));
                await RunTicks(3);
                await Client.WaitAssertion(() =>
                {
                    Assert.That(GetWindow<QuantumConsoleWindow>().UIScale, Is.EqualTo(scale).Within(0.001f));
                    Assert.That(UiMan.KeyboardFocused, Is.SameAs(Planning()));
                    Assert.That(Deploy(panel).CanKeyboardFocus, Is.True);
                });
                await PhysicalTap(Keyboard.Key.Tab);
                await RunTicks(20); // native scroll easing only; no manual positioning
                await Client.WaitAssertion(() =>
                {
                    var button = Deploy(panel);
                    Assert.That(UiMan.KeyboardFocused, Is.SameAs(button));
                    Assert.That(button.VisibleInTree && !button.Disabled, Is.True);
                    var y = button.GlobalPosition.Y - Planning().GlobalPosition.Y;
                    Assert.That(y, Is.GreaterThanOrEqualTo(-1));
                    Assert.That(y + button.Height, Is.LessThanOrEqualTo(Planning().Height + 1));
                });
                await NoDeployment();
                await PhysicalTap(Keyboard.Key.Tab);
                await Client.WaitAssertion(() => Assert.That(UiMan.KeyboardFocused, Is.SameAs(Planning())));
                await NoDeployment();
            }

            // The currently selected Missouri row cannot be keyboard-focused without its
            // existing cost. This does not install a scanner or override server authority.
            await Server.WaitAssertion(() => SComp<QuantumServerComponent>(serverUid).Points = 0);
            await Refresh();
            await Press(EngineKeyFunctions.TextSubmit);
            await Press(EngineKeyFunctions.TextCursorRight);
            await Press(EngineKeyFunctions.TextSubmit);
            await Client.WaitAssertion(() =>
            {
                Assert.That(missouriPanel.VisibleInTree, Is.True);
                Assert.That(Deploy(missouriPanel).Disabled, Is.True);
                Assert.That(Deploy(missouriPanel).CanKeyboardFocus, Is.False);
            });
            // With a disabled selected deploy, forward Tab falls back to the real category,
            // not the unavailable deploy control. Return without changing the existing filter.
            await FocusCategory(previous: false);
            await Client.WaitAssertion(() => AssertCategory(true));
            await PhysicalTap(Keyboard.Key.Tab);
            await Client.WaitAssertion(() => Assert.That(UiMan.KeyboardFocused, Is.SameAs(Planning())));
            await NoDeployment();
            await Press(EngineKeyFunctions.TextSubmit);
            await Press(EngineKeyFunctions.TextCursorLeft);
            await Press(EngineKeyFunctions.TextSubmit);
            await Server.WaitAssertion(() => SComp<QuantumServerComponent>(serverUid).Points = 1);
            await Refresh();
            await Client.WaitAssertion(() => Assert.That(panel.VisibleInTree, Is.True));

            // Close the long forecast at 100% by its real keyboard action so the
            // existing refresh control is visible, without manually changing scroll geometry.
            await Client.WaitPost(() => Client.ResolveDependency<IConfigurationManager>().SetCVar(CVars.DisplayUIScale, 1f));
            await RunTicks(3);
            await Press(EngineKeyFunctions.TextSubmit);
            await RunTicks(20);
            await Client.WaitAssertion(() => Assert.That(panel.VisibleInTree, Is.False));
            await PhysicalTap(Keyboard.Key.Tab);
            await Client.WaitAssertion(() => Assert.That(UiMan.KeyboardFocused, Is.SameAs(Deploy(panel))));
            // The user presses Enter, but deliberately requests a real console refresh
            // before release. A stale arm must not dispatch; a fresh press remains usable.
            await PhysicalKey(Keyboard.Key.Return, true);
            await NoDeployment();
            Button refresh = null!;
            await Client.WaitAssertion(() =>
            {
                refresh = Descendants<Button>(GetWindow<QuantumConsoleWindow>())
                    .Single(button => button.Name == "RefreshButton");
                var center = new ScreenCoordinates(refresh.GlobalPixelPosition + refresh.PixelSize / 2, refresh.Window!.Id);
                Assert.That(UiMan.MouseGetControl(center), Is.SameAs(refresh), "Actual refresh pointer target must be visible.");
            });
            await ClickControl(refresh, EngineKeyFunctions.UIClick);
            await PhysicalKey(Keyboard.Key.Return, false);
            await NoDeployment();
            await Client.WaitAssertion(() => Assert.That(UiMan.KeyboardFocused, Is.SameAs(Planning())));
            await Press(EngineKeyFunctions.TextSubmit);
            await Client.WaitAssertion(() => Assert.That(panel.VisibleInTree, Is.True));
            await PhysicalTap(Keyboard.Key.Tab);
            await Client.WaitAssertion(() => Assert.That(UiMan.KeyboardFocused, Is.SameAs(Deploy(panel))));

            // Normal real keyboard activation: only the release of a fresh mapped key on the
            // same still-selected button may send the native BUI's existing deploy message.
            await PhysicalKey(Keyboard.Key.Return, true);
            await NoDeployment();
            await PhysicalKey(Keyboard.Key.Return, false);
            await RunTicks(3);
            await Pair.RunUntilSynced();
        }
        finally
        {
            await Client.WaitPost(() =>
            {
                Client.ResolveDependency<IInputManager>().ReleaseAllKeys();
                var config = Client.ResolveDependency<IConfigurationManager>();
                config.SetCVar(CVars.ResAutoScaleEnabled, priorDeployAutoScale);
                config.SetCVar(CVars.DisplayUIScale, priorDeployScale);
            });
        }
        var deployed = false;
        for (var attempt = 0; attempt < 30 && !deployed; attempt++)
        {
            await RunTicks(4);
            await Server.WaitAssertion(() => deployed = SComp<QuantumServerComponent>(serverUid).DomainMapUid != null);
        }
        Assert.That(deployed, Is.True, "Actual mapped Tab/Enter must deploy the selected public lake through its native BUI.");
        await Server.WaitAssertion(() =>
        {
            var server = SComp<QuantumServerComponent>(serverUid);
            Assert.That(server.Points, Is.EqualTo(1));
            Assert.That(server.State, Is.EqualTo(BitrunningServerState.Running));
            Assert.That(server.CurrentDomain, Is.EqualTo("LoneStarLake"));
        });

        EntityUid mapUid = default, snowUid = default;
        await Server.WaitAssertion(() =>
        {
            mapUid = SComp<QuantumServerComponent>(serverUid).DomainMapUid!.Value;
            Assert.That(SEntMan.HasComponent<LightCycleComponent>(mapUid), Is.False);
            Assert.That(SEntMan.HasComponent<MapLightComponent>(mapUid), Is.True);
            var mapId = SComp<MapComponent>(mapUid).MapId;
            Assert.That(SEntMan.System<FishingMapEnvironmentSystem>().TryGetConditions(mapId, out var current), Is.True);
            Assert.That(SEntMan.System<FishingWeatherSystem>().TryGetForecast("LoneStarLake", out var forecast), Is.True);
            Assert.That(forecast!.Current, Is.EqualTo(current));
            // Admin/fixture-side real independent map weather, not generated from the forecast.
            Assert.That(SEntMan.System<SharedWeatherSystem>().TryAddWeather(mapUid, "WeatherSnowfallLight", out var snow), Is.True);
            snowUid = snow!.Value;
            Assert.That(SEntMan.HasComponent<WeatherStatusEffectComponent>(snowUid), Is.True);
        });
        await Refresh();
        await Client.WaitAssertion(() =>
        {
            var row = State().Domains.Single(row => row.Id == "LoneStarLake");
            Assert.That(row.WeatherAdvice!.WeatherKey, Is.Not.EqualTo("bitrunning-fishing-advice-snow"));
            Assert.That(Descendants<RichTextLabel>(panel).Count(), Is.EqualTo(10));
            Assert.That(panel.Graph.ToolTip, Is.EqualTo(Loc.GetString("bitrunning-fishing-advice-chart-tooltip")));
            AssertNoOocHelp();
        });
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.EntityExists(snowUid), Is.True);
            Assert.That(SEntMan.HasComponent<WeatherStatusEffectComponent>(snowUid), Is.True);
            Assert.That(SEntMan.HasComponent<LightCycleComponent>(mapUid), Is.False);
            Assert.That(SEntMan.HasComponent<MapLightComponent>(mapUid), Is.True);
            SComp<QuantumServerComponent>(serverUid).ScannerTier = 0;
        });
        await Refresh();
        await Client.WaitAssertion(() =>
        {
            var state = State();
            Assert.That(state.Domains.All(row => row.WeatherAdvice == null), Is.True);
            Assert.That(panel.VisibleInTree, Is.False);
            Assert.That(Descendants<RichTextLabel>(panel).All(label => string.IsNullOrEmpty(label.Text)), Is.True);
            Assert.That(panel.Graph.SampleCount, Is.Zero);
            Assert.That(panel.Graph.SelectedSample, Is.Null);
            Assert.That(missouriPanel.Graph.SampleCount, Is.Zero);
            Assert.That(emeraldPanel.Graph.SampleCount, Is.Zero);
            Assert.That(emeraldPanel.VisibleInTree, Is.False);
            Assert.That(Descendants<RichTextLabel>(emeraldPanel).All(label => string.IsNullOrEmpty(label.Text)), Is.True);
            AssertNoOocHelp();
        });
        await Press(EngineKeyFunctions.TextSubmit);
        await Client.WaitAssertion(() => Assert.That(panel.VisibleInTree, Is.False));
        await SendBui(QuantumConsoleUiKey.Key, new QuantumConsoleStopDomainMessage(), netConsole);
        await CloseBui(QuantumConsoleUiKey.Key, netConsole);

        ScrollContainer Planning() => Descendants<ScrollContainer>(GetWindow<QuantumConsoleWindow>())
            .Single(control => control.Name == "PlanningScroll");
        Button FishingCategoryButton() => Descendants<Button>(GetWindow<QuantumConsoleWindow>())
            .Single(button => button.Name == "FishingButton");
        Button RandomDomainButton() => Descendants<Button>(GetWindow<QuantumConsoleWindow>())
            .Single(button => button.Name == "RandomButton");
        void AssertCategory(bool selected)
        {
            var name = Loc.GetString("bitrunning-ui-category-fishing");
            Assert.That(FishingCategoryButton().VisibleInTree && FishingCategoryButton().CanKeyboardFocus, Is.True);
            Assert.That(FishingCategoryButton().Text, Is.EqualTo(selected
                ? Loc.GetString("bitrunning-ui-difficulty-selected", ("name", name)) : name));
            Assert.That(RandomDomainButton().Visible, Is.EqualTo(!selected));
        }
        void AssertNoOocHelp()
        {
            var window = GetWindow<QuantumConsoleWindow>();
            Assert.That(Descendants<RichTextLabel>(window).Any(label =>
                label.Name == "ForecastKeyHint" || label.Name == "FishingCategoryKeyHint"), Is.False,
                "The in-character console contains no keyboard instruction labels, even when actions are unbound.");
        }
        void AssertCategoryAvailability()
        {
            Assert.That(FishingCategoryButton().VisibleInTree && FishingCategoryButton().CanKeyboardFocus, Is.True);
            AssertNoOocHelp();
        }
        void AssertForecastPresentation(bool expanded)
        {
            AssertCategoryAvailability();
            var visible = Descendants<FishingWeatherAdvicePanel>(GetWindow<QuantumConsoleWindow>())
                .Where(forecast => forecast.VisibleInTree).ToArray();
            Assert.That(visible, Has.Length.EqualTo(expanded ? 1 : 0));
            if (expanded)
            {
                Assert.That(visible[0].Graph.SampleCount, Is.EqualTo(25));
                Assert.That(Descendants<Button>(visible[0].Parent!).Any(button => button.VisibleInTree &&
                    button.Text == $"▾ {Loc.GetString("bitrunning-domain-lone-star-lake-name")}"), Is.True);
            }
        }
        void AssertNowText(string?[] texts)
        {
            var advice = State().Domains.Single(row => row.Id == "LoneStarLake").WeatherAdvice!;
            var minute = advice.LocalMinute;
            Assert.That(texts, Does.Contain(Loc.GetString("bitrunning-fishing-advice-now",
                ("time", $"{minute / 60:D2}:{minute % 60:D2}"),
                ("dayphase", Loc.GetString(advice.Daylight ? "bitrunning-fishing-advice-day" : "bitrunning-fishing-advice-night")),
                ("weather", Loc.GetString(advice.WeatherKey)))));
        }
        async Task Press(BoundKeyFunction function)
        {
            Control focused = null!;
            await Client.WaitAssertion(() =>
            {
                focused = UiMan.KeyboardFocused!;
                Assert.That(focused, Is.SameAs(Planning()));
            });
            // Existing InteractionTest helper dispatches the requested bound GUI down/up to
            // actual focus. No UIClick, pointer activation or direct call to production handler.
            await ClickControl(focused, function);
        }
        async Task PhysicalSubmit(bool wasExpanded)
        {
            KeyEventArgs key = new(Keyboard.Key.F13, false, false, false, false, false, 0);
            await Client.WaitPost(() => Client.ResolveDependency<IInputManager>().KeyDown(key));
            await RunTicks(1);
            await Client.WaitAssertion(() => Assert.That(panel.VisibleInTree, Is.EqualTo(wasExpanded),
                "Forecast toggles on release, never on a repeated key-down."));
            await Client.WaitPost(() => Client.ResolveDependency<IInputManager>().KeyUp(key));
            await RunTicks(3);
        }
        Task NoDeployment() => Server.WaitAssertion(() =>
            Assert.That(SComp<QuantumServerComponent>(serverUid).DomainMapUid, Is.Null));
        async Task PhysicalKey(Keyboard.Key key, bool pressed)
        {
            var evt = new KeyEventArgs(key, false, false, false, false, false, 0);
            await Client.WaitPost(() =>
            {
                var input = Client.ResolveDependency<IInputManager>();
                if (pressed)
                    input.KeyDown(evt);
                else
                    input.KeyUp(evt);
            });
            await RunTicks(pressed ? 1 : 3);
            await Pair.RunUntilSynced();
        }
        async Task PhysicalTap(Keyboard.Key key)
        {
            await PhysicalKey(key, true);
            await NoDeployment();
            await PhysicalKey(key, false);
        }
        async Task FocusCategory(bool previous)
        {
            if (previous)
            {
                var shift = new KeyEventArgs(Keyboard.Key.Shift, false, false, false, true, false, 0);
                var tab = new KeyEventArgs(Keyboard.Key.Tab, false, false, false, true, false, 0);
                await Client.WaitPost(() =>
                {
                    var input = Client.ResolveDependency<IInputManager>();
                    input.KeyDown(shift);
                    input.KeyDown(tab);
                });
                try
                {
                    await RunTicks(1);
                    await NoDeployment();
                }
                finally
                {
                    await Client.WaitPost(() =>
                    {
                        var input = Client.ResolveDependency<IInputManager>();
                        input.KeyUp(tab);
                        input.KeyUp(new KeyEventArgs(Keyboard.Key.Shift, false, false, false, false, false, 0));
                    });
                }
                await RunTicks(3);
                await Pair.RunUntilSynced();
            }
            else
                await PhysicalTap(Keyboard.Key.Tab);
            await RunTicks(20); // native scroll easing only
            await Client.WaitAssertion(() =>
            {
                var category = FishingCategoryButton();
                Assert.That(UiMan.KeyboardFocused, Is.SameAs(category));
                var y = category.GlobalPosition.Y - Planning().GlobalPosition.Y;
                Assert.That(y, Is.GreaterThanOrEqualTo(-1));
                Assert.That(y + category.Height, Is.LessThanOrEqualTo(Planning().Height + 1));
            });
            await NoDeployment();
        }
        async Task ToggleCategory(bool wasSelected)
        {
            await PhysicalKey(Keyboard.Key.Return, true);
            await Client.WaitAssertion(() =>
            {
                Assert.That(UiMan.KeyboardFocused, Is.SameAs(FishingCategoryButton()));
                AssertCategory(wasSelected);
            });
            await NoDeployment();
            await PhysicalKey(Keyboard.Key.Return, false);
            await Client.WaitAssertion(() =>
            {
                Assert.That(UiMan.KeyboardFocused, Is.SameAs(Planning()));
                AssertCategory(!wasSelected);
                AssertCategoryAvailability();
            });
            await NoDeployment();
        }
        Task Refresh() => SendBui(QuantumConsoleUiKey.Key, new QuantumConsoleRefreshMessage(), netConsole);
        QuantumConsoleBoundUiState State()
        {
            Assert.That(CUiSys.TryGetUiState<QuantumConsoleBoundUiState>(CEntMan.GetEntity(netConsole),
                QuantumConsoleUiKey.Key, out var state), Is.True);
            return state!;
        }
        EntityCoordinates At(int x, int y) => new(MapData.Grid.Owner, new Vector2(x + 0.5f, y + 0.5f));
    }

    [Test]
    public async Task ProjectionKeepsExactAuthoredClockAndWeatherWindowBoundariesWithoutOdds()
    {
        // Deterministic reference sampling of the actual public prototype. No long native sleep,
        // random catch, fabricated weather model, ticker mutation or physical weather activation.
        await Server.WaitAssertion(() =>
        {
            var profile = SProtoMan.Index<FishingWeatherPrototype>("LoneStarLake");
            Assert.That(FishingSimulationClock.Default.CycleMinutes, Is.EqualTo(36));
            Assert.That(profile.UtcOffsetMinutes, Is.EqualTo(-360));
            var schedule = profile.CreateSchedule();
            FishingWeatherAdvice At(double elapsed) => FishingWeatherAdviceProjection.FromForecast(
                schedule.GetForecast(TimeSpan.FromSeconds(elapsed), 123));
            var pre = At(809); // 15:59, seed 123: Clear
            var post = At(810); // 16:00, same seed: Wind
            var peak = schedule.GetForecast(TimeSpan.FromSeconds(810), 123).NextPeak?.LocalTime;
            Assert.That(post.PeakDay, Is.EqualTo(peak?.Day));
            Assert.That(post.PeakMinute, Is.EqualTo(peak is { } local ? (int?) Math.Floor(local.MinuteOfDay) : null));
            Assert.That(At(2610).WeatherKey, Is.EqualTo("bitrunning-fishing-advice-rain")); // local day 1, 12:00
            Assert.That(pre.LocalMinute, Is.EqualTo(959));
            Assert.That(post.LocalMinute, Is.EqualTo(960));
            Assert.That(pre.WeatherKey, Is.EqualTo("bitrunning-fishing-advice-clear"));
            Assert.That(post.WeatherKey, Is.EqualTo("bitrunning-fishing-advice-wind"));
            Assert.That(pre.Windows[1].StartMinute, Is.EqualTo(post.Windows[0].StartMinute));
            // A previously predicted category may be corrected upon observing the actual next window.
            Assert.That(post.Windows[0].WeatherKey, Is.EqualTo(post.WeatherKey));
            Assert.That(pre.Windows[0].WeatherKey, Is.EqualTo(pre.WeatherKey));
            Assert.That(At(1109).Daylight, Is.True);
            Assert.That(At(1110).Daylight, Is.False); // 19:20 sunset
            var midnight = At(1530);
            Assert.That(midnight.LocalDay, Is.EqualTo(1));
            Assert.That(midnight.LocalMinute, Is.Zero);
            Assert.That(midnight.Daylight, Is.False);
            Assert.That(At(1529).Windows[0].EndDay, Is.EqualTo(midnight.LocalDay));
            Assert.That(At(2076.5).Daylight, Is.False);
            Assert.That(At(2077.5).Daylight, Is.True); // next 06:05 sunrise
            Assert.That(typeof(FishingWeatherAdvice).GetFields().Select(field => field.Name),
                Is.EquivalentTo(new[] { "LocalDay", "LocalMinute", "Daylight", "WeatherKey", "Windows", "PeakDay", "PeakMinute",
                    "SunriseMinute", "SunsetMinute", "Samples", "PeakActivity" }));
            Assert.That(typeof(FishingWeatherAdviceSample).GetFields().Select(field => field.Name),
                Is.EquivalentTo(new[] { "LocalDay", "LocalMinute", "Daylight", "WeatherKey", "Activity" }));
            foreach (var id in new[] { "LoneStarLake", "MudwaterRiver", "EmeraldLake" })
            {
                var location = SProtoMan.Index<FishingWeatherPrototype>(id);
                var actualSchedule = location.CreateSchedule();
                foreach (var elapsed in new[] { 0d, 810d, 1110d, 1530d, 2077.5d, 2610d })
                {
                    var model = actualSchedule.GetForecast(TimeSpan.FromSeconds(elapsed), 123);
                    var wire = FishingWeatherAdviceProjection.FromForecast(model);
                    Assert.That(wire.SunriseMinute, Is.EqualTo(location.SunriseMinute));
                    Assert.That(wire.SunsetMinute, Is.EqualTo(location.SunsetMinute));
                    Assert.That(wire.Samples, Has.Length.EqualTo(25));
                    Assert.That(wire.PeakActivity, Is.EqualTo(model.NextPeak is { } next ? Index(next.BiteMultiplier) : (byte?) null));
                    long last = -1;
                    for (var i = 0; i < wire.Samples.Length; i++)
                    {
                        var sample = wire.Samples[i];
                        var expected = model.PlanningSamples[i];
                        var absolute = sample.LocalDay * 1440 + sample.LocalMinute;
                        Assert.That(absolute, Is.GreaterThan(last));
                        Assert.That(sample.LocalDay, Is.EqualTo(expected.LocalTime.Day));
                        Assert.That(sample.LocalMinute, Is.EqualTo((int) Math.Floor(expected.LocalTime.MinuteOfDay)));
                        Assert.That(sample.Daylight, Is.EqualTo(expected.Daylight));
                        Assert.That(sample.Activity, Is.EqualTo(Index(expected.BiteMultiplier)));
                        Assert.That(sample.Activity, Is.InRange((byte) 0, (byte) 20));
                        Assert.That(sample.WeatherKey, Is.EqualTo(wire.Windows.Single(window =>
                            absolute >= window.StartDay * 1440 + window.StartMinute &&
                            absolute < window.EndDay * 1440 + window.EndMinute).WeatherKey));
                        last = absolute;
                    }
                    Assert.That(wire.Samples[0].LocalMinute, Is.EqualTo(wire.LocalMinute));
                    Assert.That(last, Is.EqualTo(wire.Windows[^1].EndDay * 1440 + wire.Windows[^1].EndMinute - 1));
                }
            }

            static byte Index(double raw) => (byte) Math.Clamp((int) Math.Round((raw - 0.80) / 0.45 * 20), 0, 20);
            Assert.That(typeof(FishingWeatherAdviceWindow).GetFields().Select(field => field.Name),
                Is.EquivalentTo(new[] { "StartDay", "StartMinute", "EndDay", "EndMinute", "WeatherKey" }));
        });
    }

    private static KeyBindingRegistration SnapshotBinding(IKeyBinding binding)
        => new()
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

    private static long Absolute(FishingWeatherAdvice advice) => advice.LocalDay * 1440 + advice.LocalMinute;

    private static IEnumerable<T> Descendants<T>(Control parent) where T : Control
    {
        foreach (var child in parent.Children)
        {
            if (child is T match)
                yield return match;
            foreach (var matchChild in Descendants<T>(child))
                yield return matchChild;
        }
    }
}
