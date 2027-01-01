#nullable enable
using System.Linq;
using Content.Arcane.Client.Bitrunning.UI;
using Content.Arcane.Server.Fishing.Workbench;
using Content.Arcane.Shared.Bitrunning;
using Content.Arcane.Shared.Bitrunning.Components;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server.Atmos.EntitySystems;
using Content.Server.GameTicking;
using Content.Server.Power.Components;
using Content.Shared.Atmos;
using Content.Shared.DeviceLinking;
using Content.Shared.GameTicking;
using Content.Shared.Power.EntitySystems;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared;
using Robust.Shared.Input;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.IntegrationTests.Tests._Arcane.Fishing;

/// <summary>Actual powered console, real hit-tested native GUI-control dispatch and server BUI.
/// Controlled scanner/points inputs and native power receiver switch are fixture inputs, not earned upgrades.
/// This is not a physical OS-pointer, rendered frame, authored station or actual catch/receipt-economy test.</summary>
public sealed class FishingConsoleDeployAvailabilityTest : InteractionTest
{
    protected override string PlayerPrototype => "MobHuman";
    public override PoolSettings PoolSettings => new()
    {
        Connected = true, DummyTicker = false, Dirty = true, Destructive = true, Fresh = true,
        // This scenario proves the public catalogue. Exclude global test-only domain fixtures
        // without filtering the actual console state or changing any production prototype.
        NoLoadTestPrototypes = true,
    };

    [TestCase(1f, "en-US")]
    [TestCase(1.75f, "ru-RU")]
    public async Task ActualFishingDeployButtonsExplainDenialsAndRejectStalePress(float scale, string culture)
    {
        const string texas = "LoneStarLake", missouri = "MudwaterRiver", emerald = "EmeraldLake";
        EntityUid serverUid = default, console = default, activeMap = default, activeGrid = default;
        NetEntity netConsole = default;
        string expectedPopup = null!;
        string expectedRedactedName = null!, expectedRedactedDescription = null!;
        string expectedBeachBarName = null!, expectedBeachBarDescription = null!;
        float oldScale = 1;
        bool oldAuto = true;
        string oldCulture = "";
        await Client.WaitAssertion(() =>
        {
            oldScale = Client.CfgMan.GetCVar(CVars.DisplayUIScale);
            oldAuto = Client.CfgMan.GetCVar(CVars.ResAutoScaleEnabled);
            oldCulture = Client.CfgMan.GetCVar(CVars.LocCultureName);
        });
        try
        {
            await Client.WaitPost(() =>
            {
                Client.CfgMan.SetCVar(CVars.ResAutoScaleEnabled, false);
                Client.CfgMan.SetCVar(CVars.DisplayUIScale, scale);
                Client.CfgMan.SetCVar(CVars.LocCultureName, culture);
            });
            await RunTicks(8);
            // Same accepted native physical fixture as the console forecast test.
            await Server.WaitAssertion(() =>
            {
                Assert.That(Server.System<ServerGameTicker>().RunLevel, Is.EqualTo(GameRunLevel.InRound));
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
                SSpawnAtPosition("APCHyperCapacity", At(3, 0));
                serverUid = SSpawnAtPosition("QuantumServer", At(2, 0));
                console = SSpawnAtPosition("QuantumConsole", At(1, 0));
                netConsole = SEntMan.GetNetEntity(console);
                Target = netConsole;
                TargetCoords = SEntMan.GetNetCoordinates(At(1, 0));
                SEntMan.System<SharedDeviceLinkSystem>().SaveLinks(null, serverUid, console,
                    [("BitrunningServerSource", "BitrunningConsoleSink")]);
                // Scanner denial even with enough server points (controlled fixture, not funding proof).
                SComp<QuantumServerComponent>(serverUid).ScannerTier = 0;
                SComp<QuantumServerComponent>(serverUid).Points = 1;
                expectedPopup = Loc.GetString("bitrunning-ui-deploy-refused");
                // The server formats listing strings in its own content culture. The client
                // locale is only for native local controls and their availability reasons.
                Assert.That(Server.ResolveDependency<ILocalizationManager>().DefaultCulture!.Name, Is.EqualTo("ru-RU"));
                expectedRedactedName = Loc.GetString("bitrunning-console-redacted");
                expectedRedactedDescription = Loc.GetString("bitrunning-console-redacted-desc");
                expectedBeachBarName = Loc.GetString("bitrunning-domain-beach-bar-name");
                expectedBeachBarDescription = Loc.GetString("bitrunning-domain-beach-bar-desc");
                Assert.That(expectedRedactedName, Is.EqualTo("???"));
                Assert.That(expectedRedactedDescription, Is.EqualTo("Сведения о домене скрыты."));
            });
            await WaitPower(true);
            await RunTicks(60);
            await Server.WaitAssertion(() =>
            {
                Assert.That(SComp<ApcPowerReceiverComponent>(serverUid).Powered && SComp<ApcPowerReceiverComponent>(console).Powered, Is.True);
                Assert.That(ServerSession!.AttachedEntity, Is.EqualTo(SPlayer));
                Assert.That(InteractSys.InteractionActivate(SPlayer, console), Is.True);
                Assert.That(SUiSys.IsUiOpen(console, QuantumConsoleUiKey.Key, SPlayer), Is.True);
            });
            var clientOpen = false;
            for (var i = 0; i < 10 && !clientOpen; i++)
            {
                await Sync(4);
                await Client.WaitAssertion(() => clientOpen = CUiSys.IsUiOpen(CEntMan.GetEntity(netConsole), QuantumConsoleUiKey.Key, CEntMan.GetEntity(Player)));
            }
            Assert.That(clientOpen, Is.True);
            await Client.WaitAssertion(() =>
            {
                Assert.That(Window().UIScale, Is.EqualTo(scale).Within(.001f));
                Assert.That(Client.ResolveDependency<ILocalizationManager>().DefaultCulture!.Name, Is.EqualTo(culture));
                Assert.That(State().Connected && State().ServerPoints == 1 && State().ScannerTier == 0, Is.True);
                Assert.That(State().Domains.Where(row => row.IsFishing).Select(row => row.Id), Is.EquivalentTo(new[] { texas, missouri, emerald }));
                Assert.That(State().Domains.Any(row => row.Difficulty == BitrunningDifficulty.Extreme), Is.False);
            });
            await Client.WaitPost(() => CEntMan.System<MudwaterNoIdPayoutPopupProbeSystem>().Arm(netConsole));
            Button[] redactedDeployButtons = [];
            // Ordinary category pointer, not a local view replacement or invoking OnPressed manually.
            await Click(() => NamedButton("FishingButton"));
            await Client.WaitAssertion(() =>
            {
                Assert.That(NamedButton("RandomButton").VisibleInTree, Is.False);
                var state = State();
                Assert.That(state.Connected && state.ServerPoints == 1 && state.ScannerTier == 0, Is.True);
                var fishing = state.Domains.Where(row => row.IsFishing).ToArray();
                Assert.That(fishing.Select(row => row.Id), Is.EquivalentTo(new[] { texas, missouri, emerald }));
                foreach (var listing in fishing)
                {
                    Assert.That(listing.Name, Is.EqualTo(expectedRedactedName), listing.Id);
                    Assert.That(listing.Description, Is.EqualTo(expectedRedactedDescription), listing.Id);
                    Assert.That(listing.WeatherAdvice, Is.Null, listing.Id);
                    Assert.That(listing.DeployAvailability, Is.EqualTo(QuantumDeployAvailability.ScannerRequired), listing.Id);
                }
                Assert.That(Loc.GetString("bitrunning-ui-cannot-deploy-scanner"), Is.EqualTo(culture == "en-US"
                    ? "The scanner cannot access this domain." : "Сканер не обеспечивает доступ к домену."));
                Assert.That(Rows(), Has.Length.EqualTo(3));
                foreach (var row in Rows())
                {
                    AssertReason(row, "bitrunning-ui-cannot-deploy-scanner");
                    Assert.That(Domain(row).Text, Is.EqualTo($"▸ {expectedRedactedName}"));
                }
                // All redacted names are identical. Capture all three actual controls rather
                // than identify a hidden domain by a guessed catalogue index.
                redactedDeployButtons = Rows().Select(Deploy).ToArray();
            });
            Assert.That(redactedDeployButtons, Has.Length.EqualTo(3));
            foreach (var redactedDeploy in redactedDeployButtons)
            {
                await Click(() => redactedDeploy, enabled: false);
                await AssertNoBoot(1);
            }
            await Client.WaitAssertion(() => Assert.That(CEntMan.System<MudwaterNoIdPayoutPopupProbeSystem>().Messages, Is.Empty));

            await Server.WaitAssertion(() => SComp<QuantumServerComponent>(serverUid).ScannerTier = 1);
            await WaitAvailability(missouri, QuantumDeployAvailability.Available);
            await WaitAvailability(emerald, QuantumDeployAvailability.InsufficientPoints);
            await Client.WaitAssertion(() =>
            {
                AssertReason(Row(texas), null);
                AssertReason(Row(missouri), null);
                AssertReason(Row(emerald), "bitrunning-ui-cannot-deploy-not-enough-server-points");
                var listing = State().Domains.Single(row => row.Id == emerald);
                Assert.That(listing.Name, Is.Not.EqualTo(expectedRedactedName));
                Assert.That(listing.Description, Is.Not.EqualTo(expectedRedactedDescription));
                Assert.That(listing.WeatherAdvice, Is.Not.Null);
                Assert.That(listing.Cost, Is.EqualTo(2));
            });
            await Click(() => Deploy(Row(emerald)), enabled: false);
            await AssertNoBoot(1);
            await Client.WaitAssertion(() => Assert.That(CEntMan.System<MudwaterNoIdPayoutPopupProbeSystem>().Messages, Is.Empty));

            // Controlled display fixture only. Actual earned funding and real Emerald deployment
            // belong to the separate canonical gameplay scenario; do not make a synthetic award.
            await Server.WaitAssertion(() => SComp<QuantumServerComponent>(serverUid).Points = 2);
            await WaitAvailability(emerald, QuantumDeployAvailability.Available);
            await Client.WaitAssertion(() => AssertReason(Row(emerald), null));
            await AssertNoBoot(2);
            await Server.WaitAssertion(() => SComp<QuantumServerComponent>(serverUid).Points = 1);
            await WaitAvailability(emerald, QuantumDeployAvailability.InsufficientPoints);
            await Client.WaitAssertion(() => AssertReason(Row(emerald), "bitrunning-ui-cannot-deploy-not-enough-server-points"));

            // User opens and closes an actual row: details/forecast still work and do not deploy.
            await Click(() => Domain(Row(texas)));
            await Client.WaitAssertion(() => Assert.That(Row(texas).Children.OfType<FishingWeatherAdvicePanel>().Single().VisibleInTree, Is.True));
            await Click(() => Domain(Row(texas)));
            await AssertNoBoot(1);

            // Real stale pointer request: the old client is still enabled when an actual
            // authoritative scanner prerequisite changes between native Down and Up.
            // No direct BUI call; the original QuantumConsoleBUI sends the real request.
            var refusedPress = await Down(() => Deploy(Row(missouri)), enabled: true);
            await Server.WaitAssertion(() => SComp<QuantumServerComponent>(serverUid).ScannerTier = 0);
            await Client.WaitAssertion(() =>
            {
                Assert.That(!refusedPress.Button.Disabled && UiMan.ControlFocused == refusedPress.Button, Is.True);
                Assert.That(State().Domains.Single(row => row.Id == missouri).DeployAvailability, Is.EqualTo(QuantumDeployAvailability.Available));
            });
            await Up(refusedPress);
            await WaitAvailability(missouri, QuantumDeployAvailability.ScannerRequired);
            await AssertNoBoot(1);
            await Client.WaitAssertion(() =>
            {
                Assert.That(CEntMan.System<MudwaterNoIdPayoutPopupProbeSystem>().Messages,
                    Is.EqualTo(new[] { (netConsole, expectedPopup) }), "The actual refused request reports one targeted IC failure and no hidden name/cost.");
                Assert.That(UiMan.ControlFocused, Is.Null);
            });
            await Client.WaitPost(() => CEntMan.System<MudwaterNoIdPayoutPopupProbeSystem>().Arm(netConsole));

            // If actual updated availability reaches the BUI before release, cancel this
            // known stale native pointer press. It must not be re-used when power/stock returns.
            await Server.WaitAssertion(() => SComp<QuantumServerComponent>(serverUid).ScannerTier = 1);
            await WaitAvailability(missouri, QuantumDeployAvailability.Available);
            var cancelled = await Down(() => Deploy(Row(missouri)), enabled: true);
            await Server.WaitAssertion(() => SComp<QuantumServerComponent>(serverUid).Points = 0);
            await WaitAvailability(missouri, QuantumDeployAvailability.InsufficientPoints);
            await Client.WaitAssertion(() =>
            {
                Assert.That(UiMan.ControlFocused, Is.Null);
                Assert.That(Deploy(Row(missouri)), Is.SameAs(cancelled.Button));
                AssertReason(Row(missouri), "bitrunning-ui-cannot-deploy-not-enough-server-points");
                AssertReason(Row(emerald), "bitrunning-ui-cannot-deploy-not-enough-server-points");
            });
            await Up(cancelled); // real release of its original control; no new press or activation
            await Sync(8);
            await AssertNoBoot(0);
            await Client.WaitAssertion(() => Assert.That(CEntMan.System<MudwaterNoIdPayoutPopupProbeSystem>().Messages, Is.Empty));
            await Click(() => Deploy(Row(missouri)), enabled: false);
            await AssertNoBoot(0);

            // Generic category remains on its original path and layout. Its actual free
            // ordinary domain has the same truthful prerequisites; no generic command is changed.
            await Click(() => Descendants<Button>(Window()).Single(button =>
                button.Text == Loc.GetString("bitrunning-ui-difficulty-peaceful")));
            await Client.WaitAssertion(() =>
            {
                Assert.That(NamedButton("RandomButton").VisibleInTree && !NamedButton("RandomButton").Disabled, Is.True);
                var beachBar = State().Domains.Single(row => row.Id == "BeachBar");
                Assert.That(beachBar.Name, Is.EqualTo(expectedBeachBarName));
                Assert.That(beachBar.Description, Is.EqualTo(expectedBeachBarDescription));
                var generic = Rows().Single(row => Domain(row).Text == $"▸ {expectedBeachBarName}");
                Assert.That(!Deploy(generic).Disabled && !Reason(generic).VisibleInTree, Is.True);
                Assert.That(beachBar.DeployAvailability, Is.EqualTo(QuantumDeployAvailability.Available));
            });
            await Click(() => NamedButton("FishingButton"));
            await AssertNoBoot(0);

            // Real native receiver power switch, not assignment to Powered and not a fake BUI.
            await Server.WaitPost(() => SEntMan.System<SharedPowerReceiverSystem>().SetPowerDisabled(serverUid, true));
            await WaitPower(false);
            await WaitAvailability(texas, QuantumDeployAvailability.NoServerPower);
            await Client.WaitAssertion(() =>
            {
                Assert.That(State().Connected && State().State == BitrunningServerState.Ready, Is.True);
                AssertReason(Row(texas), "bitrunning-ui-cannot-deploy-no-power");
                AssertReason(Row(missouri), "bitrunning-ui-cannot-deploy-no-power");
                AssertReason(Row(emerald), "bitrunning-ui-cannot-deploy-no-power");
            });
            await Click(() => Deploy(Row(texas)), enabled: false);
            await AssertNoBoot(0);
            await Server.WaitPost(() => SEntMan.System<SharedPowerReceiverSystem>().SetPowerDisabled(serverUid, false));
            await WaitPower(true);
            await WaitAvailability(texas, QuantumDeployAvailability.Available);
            await Client.WaitAssertion(() => AssertReason(Row(texas), null));
            // The identical genuinely enabled hit-tested TX button now actually boots its real original map.
            await Click(() => Deploy(Row(texas)));
            await WaitAvailability(texas, QuantumDeployAvailability.ServerBusy);
            await Server.WaitAssertion(() =>
            {
                var server = SComp<QuantumServerComponent>(serverUid);
                Assert.That(server.State, Is.EqualTo(BitrunningServerState.Running));
                Assert.That(server.CurrentDomain, Is.EqualTo(texas));
                Assert.That(server.DomainMapUid, Is.Not.Null);
                Assert.That(server.DomainGridUid, Is.Not.Null);
                activeMap = server.DomainMapUid!.Value;
                activeGrid = server.DomainGridUid!.Value;
                Assert.That(SEntMan.HasComponent<BitrunningDomainRuntimeComponent>(activeMap), Is.True);
                Assert.That(SComp<TransformComponent>(activeGrid).MapUid, Is.EqualTo(activeMap));
                Assert.That(RuntimeMaps(), Is.EquivalentTo(new[] { activeMap }));
                Assert.That(server.Points, Is.Zero); // actually free TX, no debit/reward fabricated
                Assert.That(server.ObjectivePoints, Is.Zero);
                Assert.That(server.ActiveConnections, Is.Empty);
                Assert.That(SEntMan.System<FishingResearchLifecycleSystem>().TryGetRunReceiptProgress(serverUid, out _), Is.False);
            });
            await Client.WaitAssertion(() =>
            {
                Assert.That(Deploy(Row(texas)).Text, Is.EqualTo(Loc.GetString("bitrunning-ui-button-deployed")));
                Assert.That(Deploy(Row(texas)).Disabled, Is.True);
                AssertReason(Row(missouri), "bitrunning-ui-cannot-deploy-server-busy");
                AssertReason(Row(emerald), "bitrunning-ui-cannot-deploy-server-busy");
                Assert.That(CEntMan.System<MudwaterNoIdPayoutPopupProbeSystem>().Messages, Is.Empty);
            });
            TimeSpan stopAt = default;
            await Server.WaitAssertion(() => stopAt = SGameTiming.CurTime);
            await Click(() => NamedButton("StopButton"));
            await Sync(20);
            await Server.WaitAssertion(() =>
            {
                var server = SComp<QuantumServerComponent>(serverUid);
                Assert.That(server.State, Is.EqualTo(BitrunningServerState.CoolingDown));
                Assert.That(server.CurrentDomain, Is.Null);
                Assert.That(server.DomainMapUid, Is.Null);
                Assert.That(server.DomainGridUid, Is.Null);
                Assert.That(SEntMan.Deleted(activeMap) && SEntMan.Deleted(activeGrid), Is.True);
                Assert.That(RuntimeMaps(), Is.Empty);
                Assert.That(server.Cooldown.TotalSeconds, Is.EqualTo(120d));
                Assert.That(server.CooldownEndTime, Is.GreaterThanOrEqualTo(stopAt + server.Cooldown));
                Assert.That(server.Points, Is.Zero);
                Assert.That(SEntMan.System<FishingResearchLifecycleSystem>().TryGetRunReceiptProgress(serverUid, out _), Is.False);
            });
            await Client.WaitAssertion(() =>
            {
                Assert.That(State().State, Is.EqualTo(BitrunningServerState.CoolingDown));
                Assert.That(NamedButton("StopButton").Disabled, Is.True);
                AssertReason(Row(texas), "bitrunning-ui-cannot-deploy-server-busy");
                AssertReason(Row(missouri), "bitrunning-ui-cannot-deploy-server-busy");
                AssertReason(Row(emerald), "bitrunning-ui-cannot-deploy-server-busy");
            });
            await CloseBui(QuantumConsoleUiKey.Key, netConsole);
        }
        finally
        {
            await Client.WaitPost(() =>
            {
                CEntMan.System<MudwaterNoIdPayoutPopupProbeSystem>().Disarm();
                Client.CfgMan.SetCVar(CVars.DisplayUIScale, oldScale);
                Client.CfgMan.SetCVar(CVars.ResAutoScaleEnabled, oldAuto);
                Client.CfgMan.SetCVar(CVars.LocCultureName, oldCulture);
            });
        }

        QuantumConsoleWindow Window() => GetWindow<QuantumConsoleWindow>();
        Button NamedButton(string name) => Descendants<Button>(Window()).Single(button => button.Name == name);
        BoxContainer[] Rows() => Descendants<BoxContainer>(Window()).Single(box => box.Name == "DomainList").Children.OfType<BoxContainer>().ToArray();
        BoxContainer Row(string id)
        {
            var name = State().Domains.Single(domain => domain.Id == id).Name;
            return Rows().Single(row => Domain(row).Text == $"▸ {name}" || Domain(row).Text == $"▾ {name}");
        }
        Button Domain(BoxContainer row) => Descendants<Button>(row).Single(button => button is not FishingConsoleActionButton &&
            button.Text != null && (button.Text.StartsWith("▸ ", StringComparison.Ordinal) || button.Text.StartsWith("▾ ", StringComparison.Ordinal)));
        Button Deploy(BoxContainer row) => Descendants<FishingConsoleActionButton>(row).Single();
        RichTextLabel Reason(BoxContainer row) => Descendants<RichTextLabel>(row).Single(label => label.Name == "DomainDeployAvailability");
        void AssertReason(BoxContainer row, string? key)
        {
            var reason = key == null ? null : Loc.GetString(key);
            Assert.That(Deploy(row).Disabled, Is.EqualTo(key != null));
            Assert.That(Deploy(row).ToolTip, Is.EqualTo(reason));
            Assert.That(Reason(row).VisibleInTree, Is.EqualTo(key != null));
            Assert.That(Reason(row).Text, Is.EqualTo(reason));
            if (key != null)
            {
                Assert.That(Deploy(row).CanKeyboardFocus, Is.False);
                // Actual arranged reason geometry at the requested live scale. Margins are
                // included in DesiredSize. No fake hover or rendered-frame claim.
                var label = Reason(row);
                Assert.That(label.Parent, Is.SameAs(row));
                Assert.That(label.IsMeasureValid && label.IsArrangeValid, Is.True);
                Assert.That(label.Width, Is.Positive);
                Assert.That(label.Height, Is.Positive);
                Assert.That(label.Width + label.Margin.SumHorizontal, Is.GreaterThanOrEqualTo(label.DesiredSize.X - 1f));
                Assert.That(label.Height + label.Margin.SumVertical, Is.GreaterThanOrEqualTo(label.DesiredSize.Y - 1f));
                Assert.That(label.GlobalPosition.X, Is.GreaterThanOrEqualTo(row.GlobalPosition.X - 1f));
                Assert.That(label.GlobalPosition.X + label.Width, Is.LessThanOrEqualTo(row.GlobalPosition.X + row.Width + 1f));
                Assert.That(label.GlobalPosition.Y, Is.GreaterThanOrEqualTo(Deploy(row).GlobalPosition.Y + Deploy(row).Height - 1f));
                Assert.That(label.GlobalPosition.Y + label.Height, Is.LessThanOrEqualTo(row.GlobalPosition.Y + row.Height + 1f));
            }
        }
        QuantumConsoleBoundUiState State()
        {
            Assert.That(CUiSys.TryGetUiState<QuantumConsoleBoundUiState>(CEntMan.GetEntity(netConsole), QuantumConsoleUiKey.Key, out var state), Is.True);
            return state!;
        }
        HashSet<EntityUid> RuntimeMaps()
        {
            HashSet<EntityUid> result = [];
            var query = SEntMan.AllEntityQueryEnumerator<BitrunningDomainRuntimeComponent>();
            while (query.MoveNext(out var uid, out _))
                result.Add(uid);
            return result;
        }
        Task AssertNoBoot(int points) => Server.WaitAssertion(() =>
        {
            var server = SComp<QuantumServerComponent>(serverUid);
            Assert.That(server.State, Is.EqualTo(BitrunningServerState.Ready));
            Assert.That(server.CurrentDomain, Is.Null);
            Assert.That(server.DomainMapUid, Is.Null);
            Assert.That(server.DomainGridUid, Is.Null);
            Assert.That(server.Points, Is.EqualTo(points));
            Assert.That(server.ActiveConnections, Is.Empty);
            Assert.That(RuntimeMaps(), Is.Empty);
            // Fixture has no full registered station ledger; this is only an actual absence of a pending run.
            Assert.That(SEntMan.System<FishingResearchLifecycleSystem>().TryGetRunReceiptProgress(serverUid, out _), Is.False);
        });
        async Task Sync(int ticks = 4)
        {
            await RunTicks(ticks);
            await Pair.RunUntilSynced();
        }
        async Task WaitPower(bool expected)
        {
            var matched = false;
            for (var i = 0; i < 40 && !matched; i++)
            {
                await RunTicks(8);
                await Server.WaitAssertion(() => matched = SComp<ApcPowerReceiverComponent>(serverUid).Powered == expected &&
                    SComp<ApcPowerReceiverComponent>(console).Powered);
            }
            Assert.That(matched, Is.True, "Native receiver and separate console power must agree with controlled switch.");
        }
        async Task WaitAvailability(string id, QuantumDeployAvailability expected)
        {
            var matched = false;
            for (var i = 0; i < 24 && !matched; i++)
            {
                await Sync(5);
                await Client.WaitAssertion(() => matched = State().Domains.Single(row => row.Id == id).DeployAvailability == expected);
            }
            Assert.That(matched, Is.True, "Actual periodic live BUI did not publish the expected availability.");
            // Let the actual client layout pass arrange the changed label, without setting its size.
            await Sync(3);
        }
        async Task<(Button Button, ScreenCoordinates Point, Vector2 Relative, Vector2 RelativePixels)> Down(Func<Button> get, bool enabled)
        {
            Button button = null!;
            ScreenCoordinates point = default;
            Vector2 rel = default, pixels = default;
            await Client.WaitAssertion(() =>
            {
                button = get();
                Assert.That(button.VisibleInTree && button.PixelSize.X > 0 && button.PixelSize.Y > 0, Is.True);
                Assert.That(button.Disabled, Is.EqualTo(!enabled));
                Assert.That(button.Mode, Is.EqualTo(BaseButton.ActionMode.Release));
                Assert.That(UiMan.ControlFocused, Is.Null);
                point = new ScreenCoordinates(button.GlobalPixelPosition + button.PixelSize / 2, button.Window!.Id);
                Assert.That(UiMan.MouseGetControl(point), Is.SameAs(button), "The hit-tested actual native button must own its centre.");
                rel = point.Position / button.UIScale - button.GlobalPosition;
                pixels = point.Position - button.GlobalPixelPosition;
            });
            await Client.DoGuiEvent(button, new GUIBoundKeyEventArgs(EngineKeyFunctions.UIClick,
                BoundKeyState.Down, point, true, rel, pixels));
            await Client.WaitAssertion(() =>
            {
                if (enabled) Assert.That(UiMan.ControlFocused, Is.SameAs(button));
                else Assert.That(UiMan.ControlFocused, Is.Null);
            });
            return (button, point, rel, pixels);
        }
        async Task Up((Button Button, ScreenCoordinates Point, Vector2 Relative, Vector2 RelativePixels) press)
        {
            await Client.DoGuiEvent(press.Button, new GUIBoundKeyEventArgs(EngineKeyFunctions.UIClick,
                BoundKeyState.Up, press.Point, true, press.Relative, press.RelativePixels));
            await Client.WaitAssertion(() => Assert.That(UiMan.ControlFocused, Is.Null));
        }
        async Task Click(Func<Button> get, bool enabled = true)
        {
            var press = await Down(get, enabled);
            await Up(press);
            await Sync(6);
        }
        EntityCoordinates At(int x, int y) => new(MapData.Grid.Owner, new Vector2(x + .5f, y + .5f));
    }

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
