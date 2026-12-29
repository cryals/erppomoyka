#nullable enable
using System.Linq;
using Content.Arcane.Client.Fishing.Workbench;
using Content.Arcane.Server.Fishing.Logistics;
using Content.Arcane.Shared.Fishing;
using Content.Arcane.Shared.Fishing.Logistics;
using Content.Client.Gameplay;
using Content.IntegrationTests.Fixtures;
using Content.Server.Atmos.EntitySystems;
using Content.Server.GameTicking;
using Content.Server.Power.EntitySystems;
using Content.Server.Station.Systems;
using Content.Shared.Atmos;
using Content.Shared.DeviceLinking;
using Content.Shared.GameTicking;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Mind;
using Content.Shared.Mobs.Systems;
using Content.Shared.Station;
using Content.Shared.Verbs;
using Robust.Client.Input;
using Robust.Client.State;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Server.Player;
using Robust.Shared;
using Robust.Shared.Containers;
using Robust.Shared.Enums;
using Robust.Shared.Input;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.UnitTesting.Pool;

namespace Content.IntegrationTests.Tests._Arcane.Fishing;

/// <summary>Two real connected accounts on the same station and linked rack.
/// The second can read a reserved rod's status without becoming its editor.</summary>
[NonParallelizable]
public sealed class FishingDepotReservedRodNativeTest : GameTest
{
    private const FishingDepotUiKey Key = FishingDepotUiKey.Workbench;
    private const string RodName = "Original shared rod";
    private const string Status = "FishingDepotReservedRodStatus";
    private const string PartStatus = "FishingDepotUnavailablePartStatus";
    private const string PartName = "Original shared blank — длинное название бланка, занятого другой сборкой";
    public override PoolSettings PoolSettings => new()
    {
        Connected = true, InLobby = true, DummyTicker = false, Fresh = true, Destructive = true,
        Map = PoolManager.TestMap,
    };

    [TestCase(1f, "en-US")]
    [TestCase(1.75f, "ru-RU")]
    public Task ActualReservedRodShowsKeyboardReadableReasonAndRestoresSelection(float scale, string culture)
        => SharedReservation(scale, culture, reservePart: false);

    [TestCase(1f, "en-US")]
    [TestCase(1.75f, "ru-RU")]
    public Task ActualReservedPartShowsKeyboardReadableReasonAndRestoresSamePhysicalPart(float scale, string culture)
        => SharedReservation(scale, culture, reservePart: true);

    private async Task SharedReservation(float scale, string culture, bool reservePart)
    {
        var ticker = SEntMan.System<ServerGameTicker>();
        var stationSystem = SEntMan.System<ServerStationSystem>();
        var maps = SEntMan.System<SharedMapSystem>();
        var atmosphere = SEntMan.System<AtmosphereSystem>();
        var depot = SEntMan.System<FishingDepotSystem>();
        var verbs = SEntMan.System<SharedVerbSystem>();
        var links = SEntMan.System<SharedDeviceLinkSystem>();
        var power = SEntMan.System<PowerReceiverSystem>();
        var ui = SEntMan.System<SharedUserInterfaceSystem>();
        var minds = SEntMan.System<SharedMindSystem>();
        var containers = SEntMan.System<SharedContainerSystem>();
        var firstGui = Client.ResolveDependency<IUserInterfaceManager>();
        EntityUid station = default, map = default, grid = default, bench = default, rack = default;
        EntityUid owner = default, rod = default, secondRod = default, part = default;
        NetEntity netBench = default, netRod = default, netSecondRod = default, netPart = default;
        MapId mapId = default;
        Entity<MindComponent>? mind = null;
        var oldScale = 1f;
        var oldAuto = true;
        var oldCulture = "";
        try
        {
            await Client.WaitAssertion(() =>
            {
                oldScale = Client.CfgMan.GetCVar(CVars.DisplayUIScale);
                oldAuto = Client.CfgMan.GetCVar(CVars.ResAutoScaleEnabled);
                oldCulture = Client.CfgMan.GetCVar(CVars.LocCultureName);
                Client.CfgMan.SetCVar(CVars.ResAutoScaleEnabled, false);
                Client.CfgMan.SetCVar(CVars.DisplayUIScale, scale);
                Client.CfgMan.SetCVar(CVars.LocCultureName, culture);
            });
            await Server.WaitAssertion(() =>
            {
                Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.PreRoundLobby));
                Assert.That(ticker.ReadyPlayerCount(), Is.Zero);
                ticker.Paused = false;
                ticker.SetGamePreset("sandbox");
                ticker.StartRound(force: true);
                Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.InRound));
                Assert.That(ServerSession!.AttachedEntity, Is.Null);
                ticker.PlayerJoinGame(ServerSession, silent: true);
            });
            await Pair.RunTicksSync(3);
            await Server.WaitAssertion(() =>
            {
                map = maps.CreateMap(out mapId, runMapInit: true);
                var actualGrid = maps.CreateGridEntity(mapId);
                grid = actualGrid.Owner;
                var gas = new float[Atmospherics.AdjustedNumberOfGases];
                gas[(int) Gas.Oxygen] = 21.824779f;
                gas[(int) Gas.Nitrogen] = 82.10312f;
                atmosphere.SetMapAtmosphere(map, false, new GasMixture(gas, Atmospherics.T20C));
                var tile = new Tile(Server.ResolveDependency<ITileDefinitionManager>()["Plating"].TileId);
                var cells = new List<(Vector2i, Tile)>();
                for (var x = -4; x <= 4; x++)
                for (var y = -3; y <= 3; y++)
                    cells.Add((new Vector2i(x, y), tile));
                maps.SetTiles(grid, actualGrid.Comp, cells);
                station = stationSystem.InitializeNewStation(new StationConfig
                {
                    StationPrototype = "TestStation", StationComponentOverrides = new(),
                }, [grid], "Shared fishing stock test");
                for (var x = -3; x <= 2; x++)
                    SSpawnAtPosition("CableApcExtension", At(x, 0));
                SSpawnAtPosition("APCHyperCapacity", At(-3, 0));
                SSpawnAtPosition("APCHyperCapacity", At(-2, 0));
                bench = SSpawnAtPosition("ArcaneFishingWorkbench", At(1, 0));
                rack = SSpawnAtPosition("ArcaneFishingTackleLoadingRack", At(-1, 1));
                netBench = SEntMan.GetNetEntity(bench);
            });
            var stable = 0;
            for (var i = 0; i < 32 && stable < 3; i++)
            {
                await Pair.RunTicksSync(Pair.SecondsToTicks(1));
                await Server.WaitAssertion(() =>
                {
                    var ready = new[] { new Vector2i(0, 1), new Vector2i(2, 1) }.All(cell =>
                    {
                        var mix = atmosphere.GetTileMixture(grid, null, cell, excite: false);
                        return mix != null && mix.Pressure is >= 95 and <= 105 &&
                            mix.GetMoles(Gas.Oxygen) is >= 20 and <= 24 && mix.Temperature is >= 290 and <= 297;
                    }) && power.IsPowered(bench);
                    stable = ready ? stable + 1 : 0;
                });
            }
            Assert.That(stable, Is.EqualTo(3));
            await Server.WaitAssertion(() =>
            {
                owner = SSpawnAtPosition("MobHuman", At(0, 1));
                var created = minds.CreateMind(ServerSession!.UserId, "Shared rod owner");
                mind = created;
                minds.TransferTo(created.Owner, owner, mind: created.Comp);
                Assert.That(ServerSession.AttachedEntity, Is.EqualTo(owner));
                Assert.That(SEntMan.System<MobStateSystem>().IsAlive(owner), Is.True);
                Assert.That(links.ToggleLink(owner, bench, rack, FishingDepotSystem.SourcePort, FishingDepotSystem.SinkPort), Is.True);
                rod = SSpawnAtPosition("ArcaneFishingRig", At(0, 1));
                SEntMan.System<MetaDataSystem>().SetEntityName(rod, RodName);
                Assert.That(SEntMan.System<SharedHandsSystem>().TryPickupAnyHand(owner, rod, animate: false), Is.True);
                Assert.That(depot.TryDeposit(owner, rack, rod), Is.EqualTo(FishingDepotResult.Success));
                netRod = SEntMan.GetNetEntity(rod);
                if (reservePart)
                {
                    secondRod = SSpawnAtPosition("ArcaneFishingRig", At(0, 1));
                    SEntMan.System<MetaDataSystem>().SetEntityName(secondRod, "Separate late viewer rig");
                    Deposit(secondRod);
                    netSecondRod = SEntMan.GetNetEntity(secondRod);
                    part = SSpawnAtPosition("ArcaneFishingBodyWood", At(0, 1));
                    SEntMan.System<MetaDataSystem>().SetEntityName(part, PartName);
                    Deposit(part);
                    netPart = SEntMan.GetNetEntity(part);
                    Assert.That(secondRod, Is.Not.EqualTo(rod));
                }
                AssertStock();
            });
            await Client.WaitPost(() => Client.ResolveDependency<IStateManager>().RequestStateChange<GameplayState>());
            await Pair.ReallyBeIdle(5);
            await Server.WaitAssertion(() => Open(owner));
            await Pair.RunTicksSync(20);
            await Pair.RunUntilSynced();
            await FirstFocus(() => RodRow(firstGui));
            await Client.WaitAssertion(() =>
            {
                Assert.That(RodRow(firstGui).Disabled, Is.False);
                Assert.That(Descendants(RodRow(firstGui)).Any(c => c.Name == Status), Is.False);
            });
            await FirstKey(Keyboard.Key.Return);
            await WaitFirstDraft();
            ulong ownerDraftId = 0;
            await Server.WaitAssertion(() =>
            {
                var state = depot.GetSnapshot(owner, bench);
                ownerDraftId = state.DraftId;
                Assert.That(ownerDraftId, Is.Not.Zero);
                Assert.That(state.SelectedRig, Is.EqualTo(netRod));
                AssertStock();
            });

            uint ownerRevision = 0;
            if (reservePart)
            {
                // Both rods are genuinely empty. The first owner reserves the sole
                // physical loose Wood blank by using the existing native Preview and Stage.
                await Pair.RunTicksSync(16);
                await Pair.RunUntilSynced();
                await FirstFocus(() => Row(firstGui, netPart));
                await FirstKey(Keyboard.Key.Return);
                await Pair.RunTicksSync(4);
                await FirstFocus(() => NamedButton(firstGui, "fishing-depot-stage"));
                await FirstKey(Keyboard.Key.Return);
                for (var i = 0; i < 60 && ownerRevision == 0; i++)
                {
                    await Pair.RunTicksSync(4);
                    await Server.WaitAssertion(() => ownerRevision = depot.GetSnapshot(owner, bench).Revision);
                }
                await Server.WaitAssertion(() =>
                {
                    var first = depot.GetSnapshot(owner, bench);
                    Assert.That(ownerRevision, Is.EqualTo(1));
                    Assert.That(first.DraftId, Is.EqualTo(ownerDraftId));
                    Assert.That(first.Slots.Single(slot => slot.Slot == FishingRigSlot.Body).Proposed?.Item, Is.EqualTo(netPart));
                    Assert.That(first.Inventory.Single(row => row.Item == netPart).Availability, Is.EqualTo(FishingDepotAvailability.OwnDraft));
                    AssertStock();
                });
            }

            // Independently connected late viewer, with actual native recipient state.
            await using var other = await PoolManager.GetServerClient(new PoolSettings
            {
                Connected = false, Fresh = true, Destructive = true, Map = PoolManager.TestMap,
            });
            ICommonSession? session = null;
            Entity<MindComponent>? otherMind = null;
            EntityUid body = default;
            NetEntity netBody = default;
            var otherOpened = false;
            FishingDepotSnapshot? lateBaseline = null;
            FishingDepotSnapshot? firstBaseline = null;
            try
            {
                await other.Client.WaitPost(() =>
                {
                    other.Client.CfgMan.SetCVar(CVars.ResAutoScaleEnabled, false);
                    other.Client.CfgMan.SetCVar(CVars.DisplayUIScale, scale);
                    other.Client.CfgMan.SetCVar(CVars.LocCultureName, culture);
                });
                await other.Client.Connect(Server);
                await PumpServerUntil(() =>
                {
                    session = Server.ResolveDependency<IPlayerManager>().Sessions.SingleOrDefault(player =>
                        player.UserId != ServerSession!.UserId && player.Status == SessionStatus.InGame);
                    return session != null;
                }, "second actual account connects");
                await Server.WaitAssertion(() =>
                {
                    Assert.That(session!.UserId, Is.Not.EqualTo(ServerSession!.UserId));
                    Assert.That(session.AttachedEntity, Is.Null);
                    ticker.PlayerJoinGame(session, silent: true);
                });
                await Pump(4);
                await Server.WaitAssertion(() =>
                {
                    body = SSpawnAtPosition("MobHuman", At(2, 1));
                    var created = minds.CreateMind(session!.UserId, "Late shared-rod viewer");
                    otherMind = created;
                    minds.TransferTo(created.Owner, body, mind: created.Comp);
                    Assert.That(session.AttachedEntity, Is.EqualTo(body));
                    Assert.That(ServerSession!.AttachedEntity, Is.EqualTo(owner));
                    Assert.That(SEntMan.System<MobStateSystem>().IsAlive(body), Is.True);
                    netBody = SEntMan.GetNetEntity(body);
                    AssertReserved();
                });
                await other.Client.WaitPost(() => other.Client.ResolveDependency<IStateManager>().RequestStateChange<GameplayState>());
                await PumpClientUntil(() =>
                {
                    var em = other.Client.ResolveDependency<IEntityManager>();
                    return em.TryGetEntity(netBody, out var local) && em.TryGetEntity(netBench, out _) &&
                        other.Client.ResolveDependency<Robust.Client.Player.IPlayerManager>().LocalEntity == local;
                }, "late original actor and bench replicate");
                await Server.WaitAssertion(() =>
                {
                    Open(body);
                    otherOpened = true;
                });
                var lateGui = other.Client.ResolveDependency<IUserInterfaceManager>();
                await PumpClientUntil(() => Window(lateGui) is { } w &&
                    Descendants(w).OfType<FishingDepotBoardButton>().Any(row => row.Item == netRod &&
                        row.Disabled && Descendants(row).Any(c => c.Name == Status)), "native reserved row arrives");
                if (reservePart)
                {
                    await other.Client.WaitAssertion(() =>
                    {
                        if (scale > 1f)
                        {
                            var window = Window(lateGui)!;
                            window.SetSize = new Vector2(390, 285);
                            window.FitWindow();
                        }
                    });
                    await Pump(12);
                    await LateFocus(() => Row(lateGui, netSecondRod));
                    await LateKey(Keyboard.Key.Return);
                    await PumpServerUntil(() => depot.GetSnapshot(body, bench).DraftId != 0,
                        "late viewer opens separate original rod draft");
                    await PumpClientUntil(() => Window(lateGui) is { } w &&
                        Descendants(w).OfType<FishingDepotBoardButton>().Any(button =>
                            button.VisibleInTree && button.CanKeyboardFocus && button.Pressed &&
                            button.Text == FishingDepotWindow.SlotName(FishingRigSlot.Body)),
                        "the second client's actual selected Body catalogue opens");
                    await Server.WaitAssertion(() =>
                    {
                        firstBaseline = depot.GetSnapshot(owner, bench);
                        lateBaseline = depot.GetSnapshot(body, bench);
                        Assert.That(lateBaseline.SelectedRig, Is.EqualTo(netSecondRod));
                        Assert.That(lateBaseline.DraftId, Is.Not.EqualTo(ownerDraftId));
                        Assert.That(lateBaseline.Revision, Is.Zero);
                        AssertReserved();
                    });
                    bool discloseFilters = false;
                    await other.Client.WaitAssertion(() =>
                    {
                        Assert.That(Descendants(Window(lateGui)!).OfType<FishingDepotBoardButton>()
                            .Any(row => row.Item == netPart && row.VisibleInTree), Is.False);
                        discloseFilters = !Descendants(Window(lateGui)!).OfType<FishingDepotBoardButton>()
                            .Any(button => button.VisibleInTree && button.Text == Loc.GetString("fishing-depot-compatible"));
                    });
                    if (discloseFilters)
                    {
                        await LateFocus(() => NamedButton(lateGui, "fishing-depot-compact-filters"));
                        await LateKey(Keyboard.Key.Return);
                        await Pump(8);
                    }
                    await LateFocus(() => NamedButton(lateGui, "fishing-depot-compatible"));
                    await LateKey(Keyboard.Key.Return);
                    await PumpClientUntil(() => Window(lateGui) is { } w &&
                        Descendants(w).OfType<FishingDepotBoardButton>().Any(row => row.Item == netPart &&
                            row.VisibleInTree && row.Disabled && Descendants(row).Any(c => c.Name == PartStatus)),
                        "native reserved part appears only with compatible filter off");
                }

                var target = reservePart ? netPart : netRod;
                var statusName = reservePart ? PartStatus : Status;
                FishingDepotComparisonText Reason() => Descendants(Row(lateGui, target)).OfType<FishingDepotComparisonText>()
                    .Single(c => c.Name == statusName);
                await other.Client.WaitAssertion(() =>
                {
                    var row = Row(lateGui, target);
                    var reason = Reason();
                    Assert.That(row.Disabled && row.VisibleInTree, Is.True);
                    Assert.That(reason.VisibleInTree && reason.CanKeyboardFocus, Is.True);
                    Assert.That(reason.GetMessage(), Is.EqualTo(reservePart
                        ? $"{PartName}\n{Loc.GetString("fishing-depot-reserved")}"
                        : Loc.GetString("fishing-depot-rod-reserved", ("name", RodName))));
                });

                // Only real mapped Tab navigation; no focus forcing or geometry changes.
                await LateFocus(Reason);
                if (reservePart)
                {
                    await LateKey(Keyboard.Key.Tab, shift: true);
                    await other.Client.WaitAssertion(() => Assert.That(lateGui.KeyboardFocused,
                        Is.SameAs(NamedButton(lateGui, "fishing-depot-sort-length", suffix: " ↓"))));
                    await LateKey(Keyboard.Key.Tab);
                    await other.Client.WaitAssertion(() => Assert.That(lateGui.KeyboardFocused, Is.SameAs(Reason())));
                }
                await other.Client.WaitAssertion(() =>
                {
                    var reason = Reason();
                    Assert.That(lateGui.KeyboardFocused, Is.SameAs(reason));
                    Assert.That(reason.PixelSize.X, Is.GreaterThan(0));
                    Assert.That(reason.PixelSize.Y, Is.GreaterThan(0));
                    var scroll = Ancestors(reason).OfType<ScrollContainer>().First(s => s.VScrollEnabled);
                    Assert.That(reason.GlobalPixelRect.Top, Is.LessThan(scroll.GlobalPixelRect.Bottom));
                    Assert.That(reason.GlobalPixelRect.Bottom, Is.GreaterThan(scroll.GlobalPixelRect.Top));
                });
                // A wrapped status at compact scale can be read using ordinary Down,
                // without activating the disabled parent or widening the window.
                if (reservePart)
                {
                    await ReadPartEdge(down: true);
                }
                else
                {
                    for (var i = 0; i < 4; i++)
                        await LateKey(Keyboard.Key.Down);
                }
                await other.Client.WaitAssertion(() =>
                {
                    var reason = Reason();
                    Assert.That(lateGui.KeyboardFocused, Is.SameAs(reason));
                    var scroll = Ancestors(reason).OfType<ScrollContainer>().First(s => s.VScrollEnabled);
                    Assert.That(reason.GlobalPixelRect.Bottom, Is.LessThanOrEqualTo(scroll.GlobalPixelRect.Bottom + 2));
                    Assert.That(reason.GlobalPixelRect.Bottom, Is.LessThanOrEqualTo(Window(lateGui)!.GlobalPixelRect.Bottom + 2));
                });
                if (reservePart)
                    await ReadPartEdge(down: false);
                await LateKey(Keyboard.Key.Return);
                if (reservePart)
                {
                    await LateKey(Keyboard.Key.Space);
                    await other.Client.WaitAssertion(() => Assert.That(lateGui.KeyboardFocused, Is.SameAs(Reason())));
                }
                await Pump(20);
                await Server.WaitAssertion(AssertReserved);

                // Owner cancels using the ordinary native mapped command; real BUI
                // updates the late viewer's same physical row from reserved to free.
                await FirstFocus(() => Descendants(Window(firstGui)!).OfType<FishingDepotBoardButton>()
                    .Single(button => button.VisibleInTree && button.Text == Loc.GetString("fishing-depot-cancel")));
                await FirstKey(Keyboard.Key.Return);
                await PumpServerUntil(() => depot.GetSnapshot(owner, bench).DraftId == 0, "native owner cancel");
                await PumpClientUntil(() => Window(lateGui) is { } w &&
                    Descendants(w).OfType<FishingDepotBoardButton>().Any(row => row.Item == target &&
                        row.VisibleInTree && !row.Disabled && !Descendants(row).Any(c => c.Name == statusName)),
                    "same physical row becomes available");
                await Server.WaitAssertion(() =>
                {
                    var state = depot.GetSnapshot(body, bench);
                    var released = state.Inventory.Single(entry => entry.Item == target);
                    Assert.That(released.Availability, Is.EqualTo(FishingDepotAvailability.Free));
                    if (reservePart)
                    {
                        var baseline = lateBaseline!;
                        Assert.That(state.DraftId, Is.EqualTo(baseline.DraftId));
                        Assert.That(state.Revision, Is.EqualTo(baseline.Revision));
                        Assert.That(state.Slots, Is.EqualTo(baseline.Slots));
                        Assert.That(state.InventoryGeneration, Is.Not.EqualTo(baseline.InventoryGeneration));
                        Assert.That(released.StageResult, Is.EqualTo(FishingDepotResult.Success));
                    }
                    else
                        Assert.That(state.DraftId, Is.Zero);
                    AssertStock();
                });
                await LateFocus(() => Row(lateGui, target));
                await LateKey(Keyboard.Key.Return);
                if (reservePart)
                {
                    await Pump(8);
                    // Preview itself does not move or reserve the released part.
                    await Server.WaitAssertion(() =>
                    {
                        var state = depot.GetSnapshot(body, bench);
                        Assert.That(state.Revision, Is.EqualTo(lateBaseline!.Revision));
                        Assert.That(state.Inventory.Single(entry => entry.Item == netPart).Availability,
                            Is.EqualTo(FishingDepotAvailability.Free));
                        AssertStock();
                    });
                    await LateFocus(() => NamedButton(lateGui, "fishing-depot-stage"));
                    await LateKey(Keyboard.Key.Return);
                    await PumpServerUntil(() => depot.GetSnapshot(body, bench).Revision == lateBaseline!.Revision + 1,
                        "late viewer stages the same released part");
                }
                else
                {
                    await PumpServerUntil(() => depot.GetSnapshot(body, bench).DraftId != 0, "late viewer selects released rod");
                }
                await Server.WaitAssertion(() =>
                {
                    var state = depot.GetSnapshot(body, bench);
                    Assert.That(state.SelectedRig, Is.EqualTo(reservePart ? netSecondRod : netRod));
                    if (reservePart)
                    {
                        Assert.That(state.DraftId, Is.EqualTo(lateBaseline!.DraftId));
                        Assert.That(state.Slots.Single(slot => slot.Slot == FishingRigSlot.Body).Proposed?.Item, Is.EqualTo(netPart));
                        Assert.That(state.Inventory.Single(entry => entry.Item == netPart).Availability,
                            Is.EqualTo(FishingDepotAvailability.OwnDraft));
                    }
                    Assert.That(depot.GetSnapshot(owner, bench).DraftId, Is.Zero);
                    AssertStock();
                });

                void AssertReserved()
                {
                    Assert.That(ServerSession!.AttachedEntity, Is.EqualTo(owner));
                    Assert.That(session!.AttachedEntity, Is.EqualTo(body));
                    var first = depot.GetSnapshot(owner, bench);
                    Assert.That(first.DraftId, Is.EqualTo(ownerDraftId));
                    var state = depot.GetSnapshot(body, bench);
                    if (reservePart && lateBaseline is not null)
                    {
                        Assert.That(first.Revision, Is.EqualTo(ownerRevision));
                        var firstWitness = firstBaseline!;
                        Assert.That(first.Slots, Is.EqualTo(firstWitness.Slots));
                        Assert.That(first.InventoryGeneration, Is.EqualTo(firstWitness.InventoryGeneration));
                        Assert.That(state.DraftId, Is.EqualTo(lateBaseline.DraftId));
                        Assert.That(state.Revision, Is.EqualTo(lateBaseline.Revision));
                        Assert.That(state.Slots, Is.EqualTo(lateBaseline.Slots));
                        Assert.That(state.InventoryGeneration, Is.EqualTo(lateBaseline.InventoryGeneration));
                        Assert.That(state.SelectedRig, Is.EqualTo(netSecondRod));
                        var reserved = state.Inventory.Single(entry => entry.Item == netPart);
                        Assert.That(reserved.Availability, Is.EqualTo(FishingDepotAvailability.ReservedElsewhere));
                        Assert.That(reserved.StageResult, Is.EqualTo(FishingDepotResult.Reserved));
                    }
                    else
                    {
                        Assert.That(state.DraftId, Is.Zero);
                        Assert.That(state.SelectedRig, Is.Null);
                    }
                    Assert.That(state.Inventory.Single(entry => entry.Item == netRod).Availability,
                        Is.EqualTo(FishingDepotAvailability.ReservedElsewhere));
                    AssertStock();
                }

                async Task ReadPartEdge(bool down)
                {
                    var reached = false;
                    for (var i = 0; i < 100 && !reached; i++)
                    {
                        var beforeScroll = 0f;
                        await other.Client.WaitAssertion(() =>
                        {
                            var reader = Reason();
                            Assert.That(lateGui.KeyboardFocused, Is.SameAs(reader));
                            var scroll = Ancestors(reader).OfType<ScrollContainer>().First(s => s.VScrollEnabled);
                            var top = reader.GlobalPosition.Y - scroll.GlobalPosition.Y;
                            reached = down ? top + reader.Height <= scroll.Height + 2f : top >= -2f;
                            beforeScroll = scroll.VScroll;
                        });
                        if (reached)
                            break;
                        await LateKey(down ? Keyboard.Key.Down : Keyboard.Key.Up);
                        await Pump(3);
                        await other.Client.WaitAssertion(() =>
                        {
                            var reader = Reason();
                            Assert.That(lateGui.KeyboardFocused, Is.SameAs(reader));
                            var scroll = Ancestors(reader).OfType<ScrollContainer>().First(s => s.VScrollEnabled);
                            Assert.That(down ? scroll.VScroll - beforeScroll : beforeScroll - scroll.VScroll, Is.Positive);
                        });
                    }
                    Assert.That(reached, Is.True);
                }

                async Task LateFocus(Func<Control> target)
                {
                    for (var i = 0; i < (reservePart ? 48 : 16); i++)
                    {
                        var focused = false;
                        await other.Client.WaitAssertion(() => focused = lateGui.KeyboardFocused == target());
                        if (focused)
                            return;
                        await LateKey(Keyboard.Key.Tab);
                    }
                    Assert.Fail("Native Tab traversal did not reach the late viewer's actual status/rod.");
                }
            }
            finally
            {
                if (otherOpened && session is { Status: SessionStatus.InGame })
                {
                    await Server.WaitAssertion(() => ui.CloseUi(bench, Key, body));
                    await PumpClientUntil(() => Window(other.Client.ResolveDependency<IUserInterfaceManager>()) == null,
                        "late viewer consumes native closure");
                }
                await other.Client.WaitPost(() =>
                {
                    other.Client.ResolveDependency<IInputManager>().ReleaseAllKeys();
                    var net = other.Client.ResolveDependency<Robust.Shared.Network.IClientNetManager>();
                    if (net.ServerChannel is { IsConnected: true })
                        net.ClientDisconnect("Shared rod native test cleanup");
                });
                if (session != null)
                    await PumpServerUntil(() => session.Status == SessionStatus.Disconnected, "second client disconnects");
                await Server.WaitPost(() =>
                {
                    if (otherMind is { } current && SEntMan.EntityExists(current.Owner))
                        minds.WipeMind(current.Owner, current.Comp);
                });
                await other.Client.WaitAssertion(() => Assert.That(other.Client.Session, Is.Null));
                await other.Server.WaitAssertion(() => Assert.That(other.Server.ResolveDependency<IPlayerManager>().Sessions, Is.Empty));
                other.Client.SetConnectTarget(other.Server);
                await other.CleanReturnAsync();
            }

            async Task LateKey(Keyboard.Key key, bool shift = false)
            {
                var args = new KeyEventArgs(key, false, false, false, shift, false, 0);
                await other.Client.WaitPost(() =>
                {
                    var input = other.Client.ResolveDependency<IInputManager>();
                    if (shift)
                        input.KeyDown(new KeyEventArgs(Keyboard.Key.Shift, false, false, false, true, false, 0));
                    input.KeyDown(args);
                });
                try { await Pump(1); }
                finally
                {
                    await other.Client.WaitPost(() =>
                    {
                        var input = other.Client.ResolveDependency<IInputManager>();
                        input.KeyUp(args);
                        if (shift)
                            input.KeyUp(new KeyEventArgs(Keyboard.Key.Shift, false, false, false, false, false, 0));
                    });
                }
                await Pump(1);
            }

            async Task Pump(int count)
            {
                for (var i = 0; i < count; i++)
                {
                    await Pair.RunTicksSync(1);
                    await other.Client.WaitRunTicks(1);
                    await other.Client.WaitIdleAsync();
                }
            }

            async Task PumpServerUntil(Func<bool> predicate, string reason)
            {
                for (var i = 0; i < 240; i++)
                {
                    await Pump(2);
                    var done = false;
                    await Server.WaitPost(() => done = predicate());
                    if (done)
                        return;
                }
                Assert.Fail(reason);
            }

            async Task PumpClientUntil(Func<bool> predicate, string reason)
            {
                for (var i = 0; i < 120; i++)
                {
                    await Pump(2);
                    var done = false;
                    await other.Client.WaitPost(() => done = predicate());
                    if (done)
                        return;
                }
                Assert.Fail(reason);
            }
        }
        finally
        {
            await Server.WaitPost(() =>
            {
                if (bench.IsValid() && SEntMan.EntityExists(bench))
                    ui.CloseUi(bench, Key);
            });
            await Pair.ReallyBeIdle(3);
            await Pair.RunUntilSynced();
            await Client.WaitAssertion(() => Assert.That(Window(firstGui), Is.Null));
            await Server.WaitPost(() =>
            {
                if (mind is { } current && SEntMan.EntityExists(current.Owner))
                    minds.WipeMind(current.Owner, current.Comp);
                if (station.IsValid() && SEntMan.EntityExists(station))
                    SEntMan.DeleteEntity(station);
                if (map.IsValid() && SEntMan.EntityExists(map))
                    maps.DeleteMap(mapId);
            });
            await Pair.ReallyBeIdle(3);
            await Pair.RunUntilSynced();
            await Client.WaitPost(() =>
            {
                Client.ResolveDependency<IInputManager>().ReleaseAllKeys();
                Client.CfgMan.SetCVar(CVars.LocCultureName, oldCulture);
                Client.CfgMan.SetCVar(CVars.ResAutoScaleEnabled, oldAuto);
                Client.CfgMan.SetCVar(CVars.DisplayUIScale, oldScale);
            });
        }

        EntityCoordinates At(int x, int y) => new(grid, new Vector2(x + .5f, y + .5f));
        void Deposit(EntityUid item)
        {
            Assert.That(SEntMan.System<SharedHandsSystem>().TryPickupAnyHand(owner, item, animate: false), Is.True);
            Assert.That(depot.TryDeposit(owner, rack, item), Is.EqualTo(FishingDepotResult.Success));
            Assert.That(SEntMan.System<SharedHandsSystem>().IsHolding(owner, item), Is.False);
        }

        void AssertStock()
        {
            var rods = containers.GetContainer(rack, FishingDepotSystem.RodsContainer).ContainedEntities;
            if (!reservePart)
            {
                Assert.That(rods, Is.EqualTo(new[] { rod }));
                return;
            }
            Assert.That(rods, Is.EquivalentTo(new[] { rod, secondRod }));
            Assert.That(containers.GetContainer(rack, FishingDepotSystem.StockContainer).ContainedEntities,
                Is.EqualTo(new[] { part }));
            foreach (var original in new[] { rod, secondRod })
                Assert.That(containers.GetContainer(original, "fishing-body").ContainedEntities, Is.Empty);
        }

        void Open(EntityUid actor)
        {
            var verb = verbs.GetLocalVerbs(bench, actor, typeof(AlternativeVerb))
                .Single(v => v.Text == Loc.GetString("fishing-depot-assembly-verb"));
            verbs.ExecuteVerb(verb, actor, bench);
            Assert.That(ui.IsUiOpen(bench, Key, actor), Is.True);
        }

        async Task FirstFocus(Func<Control> target)
        {
            for (var i = 0; i < (reservePart ? 48 : 24); i++)
            {
                var focused = false;
                await Client.WaitAssertion(() => focused = firstGui.KeyboardFocused == target());
                if (focused)
                    return;
                await FirstKey(Keyboard.Key.Tab);
            }
            Assert.Fail("Native owner Tab traversal did not reach the actual control.");
        }

        async Task FirstKey(Keyboard.Key key)
        {
            var args = new KeyEventArgs(key, false, false, false, false, false, 0);
            await Client.WaitPost(() => Client.ResolveDependency<IInputManager>().KeyDown(args));
            try { await Pair.RunTicksSync(1); }
            finally { await Client.WaitPost(() => Client.ResolveDependency<IInputManager>().KeyUp(args)); }
            await Pair.RunTicksSync(1);
        }

        async Task WaitFirstDraft()
        {
            for (var i = 0; i < 60; i++)
            {
                await Pair.RunTicksSync(4);
                var ready = false;
                await Server.WaitPost(() => ready = depot.GetSnapshot(owner, bench).DraftId != 0);
                if (ready)
                    return;
            }
            Assert.Fail("Owner's actual native BUI did not begin a draft.");
        }

        FishingDepotBoardButton RodRow(IUserInterfaceManager gui) => Row(gui, netRod);

        FishingDepotBoardButton Row(IUserInterfaceManager gui, NetEntity uid) =>
            Descendants(Window(gui)!).OfType<FishingDepotBoardButton>().Single(button => button.Item == uid);

        FishingDepotBoardButton NamedButton(IUserInterfaceManager gui, string key, string suffix = "") =>
            Descendants(Window(gui)!).OfType<FishingDepotBoardButton>().Single(button =>
                button.VisibleInTree && button.CanKeyboardFocus && !button.Disabled && button.Text == Loc.GetString(key) + suffix);
    }

    private static FishingDepotWindow? Window(IUserInterfaceManager gui) =>
        gui.WindowRoot.Children.OfType<FishingDepotWindow>().SingleOrDefault(w => w.IsOpen);

    private static IEnumerable<Control> Descendants(Control root)
    {
        foreach (var child in root.Children)
        {
            yield return child;
            foreach (var nested in Descendants(child))
                yield return nested;
        }
    }

    private static IEnumerable<Control> Ancestors(Control control)
    {
        for (var parent = control.Parent; parent != null; parent = parent.Parent)
            yield return parent;
    }
}
