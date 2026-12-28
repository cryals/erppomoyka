#nullable enable
using System.Linq;
using Content.Arcane.Client.Fishing.Workbench;
using Content.Arcane.Server.Fishing.Logistics;
using Content.Arcane.Server.Fishing.Workbench;
using Content.Arcane.Shared.Fishing;
using Content.Arcane.Shared.Fishing.Logistics;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Power.Components;
using Content.Shared.Atmos;
using Content.Shared.DeviceLinking;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Verbs;
using Robust.Client.Input;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Containers;
using Robust.Shared.Input;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.IntegrationTests.Tests._Arcane.Fishing;

/// <summary>
/// Actual resource loader plus owner-bound powered workbench BUI for the restored
/// selected side profiles. No private drawing reflection, direct UseSnapshot, or
/// claim that the headless renderer captured visible pixels.
/// </summary>
[TestOf(typeof(FishingDepotSystem))]
public sealed class FishingSelectedProfileNativeTest : InteractionTest
{
    protected override string PlayerPrototype => "MobHuman";
    private const FishingDepotUiKey Key = FishingDepotUiKey.Workbench;
    private const string Body = "ArcaneFishingBody";
    private const string Tackle = "ArcaneFishingTackle";
    private const string OpenSpin = "ReelOpenSpin";
    private const string Mono = "LineMono";
    private const string Barbed = "HookBarbed";
    private static readonly string[] SelectedLayers =
    [
        "accessory-feeder-cage-feeder-mono", "accessory-feeder-inline-olive", "accessory-feeder-pyramid-branch",
        "blank-fly-taper", "blank-reinforced", "blank-ultralight",
        "float-night-eye-tele", "float-slip-telescopic",
        "line-fly-tapered-center", "line-reinforced-open-spin-braid", "line-reinforced-open-spin-mono",
        "line-telescopic-slip", "line-ultralight-open-spin-braid", "line-ultralight-open-spin-mono",
        "reel-fly-center", "reel-lowcast-dark-red",
        "spin-terminal-offset", "spin-terminal-treble", "spin-terminal-wide",
        "terminal-fly-dry", "terminal-spoon-willow-ultralight",
    ];

    private static readonly (FishingRigSlot Slot, string Container)[] Slots =
    [
        (FishingRigSlot.Body, "fishing-body"),
        (FishingRigSlot.Reel, "fishing-reel"),
        (FishingRigSlot.Line, "fishing-line"),
        (FishingRigSlot.Terminal, "fishing-terminal"),
        (FishingRigSlot.Float, "fishing-float"),
        (FishingRigSlot.Accessory, "fishing-accessory"),
    ];

    private sealed record Station(EntityUid Grid, EntityUid Bench, EntityUid Rack);
    private sealed record Profile(string Name, string Rod, string Reel, string Line, string Terminal,
        string? Float = null, string? Accessory = null, string Caption = "fishing-depot-select-detail", bool Partial = false);
    private sealed record Fitted(Profile Profile, EntityUid Rod, Dictionary<FishingRigSlot, EntityUid> Parts);

    private FishingDepotSystem Depot => Server.System<FishingDepotSystem>();
    private SharedContainerSystem Containers => Server.System<SharedContainerSystem>();

    [Test]
    public async Task All21SelectedProfileTexturesLoadWithoutFallbackAtNativeDimensions()
    {
        await Client.WaitAssertion(() =>
        {
            var cache = Client.ResolveDependency<IResourceCache>();
            Assert.That(SelectedLayers.Distinct().Count(), Is.EqualTo(21));
            var textures = SelectedLayers.Select(layer => cache.GetResource<TextureResource>(
                $"/Textures/_Arcane/Interface/Fishing/Workbench/Profiles/{layer}.png", useFallback: false).Texture).ToArray();
            Assert.That(textures.Distinct().Count(), Is.EqualTo(21), "No shared fallback or repeated resource.");
            foreach (var texture in textures)
                Assert.That(texture.Size, Is.EqualTo(new Vector2i(384, 144)));
        });
    }

    [TestCase("feeder")]
    [TestCase("spin")]
    [TestCase("float-and-fly")]
    public async Task RealPoweredWorkbenchSelectsRecoveredMappedPhysicalProfilesWithoutMovingParts(string group)
    {
        var profiles = group switch
        {
            "feeder" => new Profile[]
            {
                new("Feeder cage", "Feeder", OpenSpin, Mono, Barbed, Accessory: "FeederCage",
                    Caption: "fishing-depot-profile-feeder-schematic"),
                new("Feeder olive", "Feeder", OpenSpin, Mono, Barbed, Accessory: "SinkerInlineOlive",
                    Caption: "fishing-depot-profile-inline-weight"),
                new("Feeder pyramid", "Feeder", OpenSpin, Mono, Barbed, Accessory: "SinkerPyramid",
                    Caption: "fishing-depot-profile-pyramid-branch"),
                new("Feeder LowCast cage", "Feeder", "ReelLowCast", Mono, Barbed, Accessory: "FeederCage",
                    Caption: "fishing-depot-profile-feeder-schematic"),
                // Separate unsupported mounted reel remains partial. No new PowerDrum pixels or code
                // are part of this selected-art-only candidate.
                new("Feeder PowerDrum partial", "Feeder", "ReelPowerDrum", Mono, Barbed,
                    Caption: "fishing-depot-profile-partial", Partial: true),
            },
            "spin" => new Profile[]
            {
                new("Ultralight Mono Willow", "Ultralight", OpenSpin, Mono, "SpoonWillow"),
                new("Ultralight Braid Wide", "Ultralight", OpenSpin, "LineBraid", "SpoonWide"),
                new("Reinforced Mono Treble", "Reinforced", OpenSpin, Mono, "HookTreble"),
                new("Reinforced Braid Offset", "Reinforced", OpenSpin, "LineBraid", "HookOffset"),
            },
            "float-and-fly" => new Profile[]
            {
                new("TeleFloat Night", "FloatTele", OpenSpin, Mono, Barbed, Float: "FloatNight",
                    Caption: "fishing-depot-profile-night-eye"),
                new("TeleFloat Slip", "FloatTele", OpenSpin, Mono, Barbed, Float: "FloatSlip",
                    Caption: "fishing-depot-profile-slip-schematic"),
                new("Fly Dry", "FlyTaper", "ReelFlyCenter", "LineFly", "FlyDry"),
            },
            _ => throw new ArgumentOutOfRangeException(nameof(group)),
        };

        Station station = null!;
        var rigs = new List<Fitted>();
        var oldScale = 0f;
        var oldAuto = true;
        await Client.WaitAssertion(() =>
        {
            oldScale = Client.CfgMan.GetCVar(Robust.Shared.CVars.DisplayUIScale);
            oldAuto = Client.CfgMan.GetCVar(Robust.Shared.CVars.ResAutoScaleEnabled);
        });
        try
        {
            await FitScale(1f, compact: false);
            await Server.WaitAssertion(() => station = SpawnStation());
            await WaitForPower(station.Bench);
            // Real native server-side linked-rack assembly fixture. All parts are actual prototype UIDs:
            // deposit via held items, begin, stage, commit, collect ready and deposit the same fitted
            // original back on the linked rack. No recipe, purchase, or direct container injection.
            await Server.WaitAssertion(() =>
            {
                foreach (var profile in profiles)
                    rigs.Add(PrepareFitted(station, profile));
                Assert.That(Containers.GetContainer(station.Rack, FishingDepotSystem.RodsContainer).ContainedEntities,
                    Is.EquivalentTo(rigs.Select(rig => rig.Rod)));
                Assert.That(Containers.GetContainer(station.Rack, FishingDepotSystem.StockContainer).ContainedEntities,
                    Is.Empty);
            });

            foreach (var rig in rigs)
            {
                await OpenActualAssembly(station);
                NetEntity net = default;
                await Server.WaitAssertion(() => net = SEntMan.GetNetEntity(rig.Rod));
                Button row = null!;
                await Client.WaitAssertion(() =>
                {
                    Assert.That(GetWindow<FishingDepotWindow>().UIScale, Is.EqualTo(1f).Within(0.001f));
                    row = ControlsUnder(GetWindow<FishingDepotWindow>()).OfType<FishingDepotBoardButton>()
                        .Single(button => button.VisibleInTree && button.Item == net);
                    Assert.That(row.Disabled, Is.False);
                    row.GrabKeyboardFocus();
                });
                await PressPhysicalReturn(row);
                await Sync();
                await WaitForDraft(station);

                FishingDepotSnapshot baseline = null!;
                await Server.WaitAssertion(() =>
                {
                    baseline = Depot.GetSnapshot(SPlayer, station.Bench);
                    Assert.That(baseline.Status, Is.EqualTo(FishingDepotResult.Success), rig.Profile.Name);
                    Assert.That(baseline.DraftId, Is.Not.Zero, "A real client row selection must begin a draft.");
                    Assert.That(baseline.SelectedRig, Is.EqualTo(net));
                    AssertOriginal(station, rig, baseline);
                });

                await AssertBoard(rig.Profile, compact: false);
                // One real keyboard slot selection, not the stage button, is navigation only.
                Button slotButton = null!;
                await Client.WaitAssertion(() =>
                {
                    slotButton = ControlsUnder(GetWindow<FishingDepotWindow>()).OfType<Button>().Single(button =>
                        button.VisibleInTree && button.CanKeyboardFocus &&
                        button.Text == FishingDepotWindow.SlotName(FishingRigSlot.Reel));
                    Assert.That(slotButton.Disabled, Is.False);
                    Assert.That(slotButton.Pressed, Is.False, "New draft focuses Body before keyboard navigation.");
                    slotButton.GrabKeyboardFocus();
                });
                await PressPhysicalReturn(slotButton);
                await Sync();
                await Client.WaitAssertion(() =>
                {
                    var shortcut = ControlsUnder(GetWindow<FishingDepotWindow>()).OfType<FishingDepotBoardButton>()
                        .Single(button => button.VisibleInTree && button.CanKeyboardFocus &&
                            button.Text == FishingDepotWindow.SlotName(FishingRigSlot.Reel));
                    Assert.That(shortcut.Pressed, Is.True, "Physical Return actually selected the Reel slot.");
                });
                await AssertBoard(rig.Profile, compact: false);
                await Server.WaitAssertion(() => AssertUnchanged(station, rig, baseline));

                // One compact run, same live owner BUI and actual selected physical rig. The
                // existing compact layout deliberately hides the main board rather than claiming
                // a 384px picture at this viewport; keyboard slot shortcuts must still be usable.
                if (rig.Profile.Name == "Fly Dry")
                {
                    await FitScale(1.75f, compact: true);
                    await AssertBoard(rig.Profile, compact: true);
                    await Server.WaitAssertion(() => AssertUnchanged(station, rig, baseline));
                }

                await Server.WaitPost(() => SUiSys.CloseUi(station.Bench, Key, SPlayer));
                await Sync();
                await Server.WaitAssertion(() =>
                {
                    Assert.That(Depot.GetSnapshot(SPlayer, station.Bench).DraftId, Is.Zero);
                    AssertMounted(station, rig);
                });
            }
        }
        finally
        {
            if (station is not null)
                await Server.WaitPost(() => SUiSys.CloseUi(station.Bench, Key, SPlayer));
            await Client.WaitPost(() =>
            {
                Client.ResolveDependency<IInputManager>().ReleaseAllKeys();
                Client.CfgMan.SetCVar(Robust.Shared.CVars.ResAutoScaleEnabled, oldAuto);
                Client.CfgMan.SetCVar(Robust.Shared.CVars.DisplayUIScale, oldScale);
            });
        }
    }

    private static EntityCoordinates At(EntityUid grid, int x, int y) => new(grid, new Vector2(x + 0.5f, y + 0.5f));

    private Station SpawnStation()
    {
        var gas = new float[Atmospherics.AdjustedNumberOfGases];
        gas[(int) Gas.Oxygen] = 21.824779f;
        gas[(int) Gas.Nitrogen] = 82.10312f;
        Server.System<AtmosphereSystem>().SetMapAtmosphere(MapData.MapUid, false, new GasMixture(gas, Atmospherics.T20C));
        var grid = MapData.Grid;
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
        Assert.That(SComp<FishingTackleDepotComponent>(rack).OwnerReadyRecovery, Is.True);
        Assert.That(SComp<TransformComponent>(rack).Anchored, Is.True);
        Assert.That(Server.System<FishingWorkbenchSystem>().GetInstalledTier(bench), Is.GreaterThanOrEqualTo(1));
        Assert.That(Server.System<SharedDeviceLinkSystem>().ToggleLink(SPlayer, bench, rack,
            FishingDepotSystem.SourcePort, FishingDepotSystem.SinkPort), Is.True);
        return new Station(grid.Owner, bench, rack);
    }

    private Fitted PrepareFitted(Station station, Profile profile)
    {
        var rod = SSpawnAtPosition("ArcaneFishingRig", At(station.Grid, 0, 0));
        Server.System<MetaDataSystem>().SetEntityName(rod, $"profile-test:{profile.Name}");
        Deposit(rod);
        var parts = new Dictionary<FishingRigSlot, EntityUid>();
        var ids = new (FishingRigSlot Slot, string? Prototype)[]
        {
            (FishingRigSlot.Body, Body + profile.Rod),
            (FishingRigSlot.Reel, Tackle + profile.Reel),
            (FishingRigSlot.Line, Tackle + profile.Line),
            (FishingRigSlot.Terminal, Tackle + profile.Terminal),
            (FishingRigSlot.Float, profile.Float == null ? null : Tackle + profile.Float),
            (FishingRigSlot.Accessory, profile.Accessory == null ? null : Tackle + profile.Accessory),
        };
        foreach (var (slot, prototype) in ids)
        {
            if (prototype == null)
                continue;
            var part = SSpawnAtPosition(prototype, At(station.Grid, 0, 0));
            Deposit(part);
            parts.Add(slot, part);
        }
        var view = Depot.GetSnapshot(SPlayer, station.Bench);
        Assert.That(Depot.Begin(SPlayer, station.Bench, rod, view.InventoryGeneration), Is.EqualTo(FishingDepotResult.Success));
        foreach (var (slot, _) in Slots)
        {
            if (!parts.TryGetValue(slot, out var item))
                continue;
            view = Depot.GetSnapshot(SPlayer, station.Bench);
            Assert.That(Depot.Stage(SPlayer, station.Bench, view.DraftId, view.Revision, slot, item),
                Is.EqualTo(FishingDepotResult.Success), $"{profile.Name} / {slot}: actual native compatibility");
        }
        view = Depot.GetSnapshot(SPlayer, station.Bench);
        Assert.That(Depot.Commit(SPlayer, station.Bench, view.DraftId, view.Revision, requireOwnerReady: true),
            Is.EqualTo(FishingDepotResult.Success), profile.Name);
        var ready = Depot.GetSnapshot(SPlayer, station.Bench);
        Assert.That(ready.ReadyTicket, Is.Not.Zero);
        Assert.That(Depot.CollectReady(SPlayer, station.Rack, rod, ready.ReadyTicket), Is.EqualTo(FishingDepotResult.Success));
        Assert.That(HandSys.IsHolding(SPlayer, rod), Is.True);
        Assert.That(Depot.TryDeposit(SPlayer, station.Rack, rod), Is.EqualTo(FishingDepotResult.Success));
        var fitted = new Fitted(profile, rod, parts);
        AssertMounted(station, fitted);
        return fitted;

        void Deposit(EntityUid item)
        {
            Assert.That(HandSys.TryPickupAnyHand(SPlayer, item, animate: false), Is.True);
            Assert.That(Depot.TryDeposit(SPlayer, station.Rack, item), Is.EqualTo(FishingDepotResult.Success));
            Assert.That(HandSys.IsHolding(SPlayer, item), Is.False);
        }
    }

    private void AssertMounted(Station station, Fitted rig)
    {
        Assert.That(Containers.GetContainer(station.Rack, FishingDepotSystem.RodsContainer).ContainedEntities,
            Does.Contain(rig.Rod));
        foreach (var (slot, container) in Slots)
        {
            var items = Containers.GetContainer(rig.Rod, container).ContainedEntities;
            Assert.That(items, Is.EqualTo(rig.Parts.TryGetValue(slot, out var part) ? new[] { part } : Array.Empty<EntityUid>()),
                $"{rig.Profile.Name} / {slot}: same real mounted UID");
        }
    }

    private void AssertOriginal(Station station, Fitted rig, FishingDepotSnapshot snapshot)
    {
        Assert.That(snapshot.SelectedRig, Is.EqualTo(SEntMan.GetNetEntity(rig.Rod)));
        Assert.That(snapshot.Slots.Length, Is.EqualTo(6));
        foreach (var (slot, _) in Slots)
        {
            var part = rig.Parts.TryGetValue(slot, out var uid) ? SEntMan.GetNetEntity(uid) : (NetEntity?) null;
            var entry = snapshot.Slots.Single(state => state.Slot == slot);
            Assert.That(entry.Installed?.Item, Is.EqualTo(part));
            Assert.That(entry.Proposed?.Item, Is.EqualTo(part));
        }
        AssertMounted(station, rig);
    }

    private void AssertUnchanged(Station station, Fitted rig, FishingDepotSnapshot baseline)
    {
        var current = Depot.GetSnapshot(SPlayer, station.Bench);
        Assert.That(current.DraftId, Is.EqualTo(baseline.DraftId));
        Assert.That(current.Revision, Is.EqualTo(baseline.Revision));
        Assert.That(current.InventoryGeneration, Is.EqualTo(baseline.InventoryGeneration));
        Assert.That(current.Slots, Is.EqualTo(baseline.Slots));
        AssertOriginal(station, rig, current);
    }

    private async Task AssertBoard(Profile profile, bool compact)
    {
        await Client.WaitAssertion(() =>
        {
            var window = GetWindow<FishingDepotWindow>();
            var board = ControlsUnder(window).OfType<FishingDepotBoard>().Single();
            Assert.That(board.HasUsableProfile, Is.True, profile.Name);
            Assert.That(board.HasPartialProfile, Is.EqualTo(profile.Partial), profile.Name);
            var message = ControlsUnder(board).OfType<RichTextLabel>().Single().GetMessage();
            Assert.That(message, Does.Contain(Loc.GetString(profile.Caption)), profile.Name);
            if (profile.Rod is "Ultralight" or "Reinforced")
                Assert.That(message, Does.Contain(Loc.GetString("fishing-depot-profile-ultralight-scale")));
            if (profile.Rod == "FlyTaper")
                Assert.That(message, Does.Contain(Loc.GetString("fishing-depot-profile-fly-scale")));
            Assert.That(board.VisibleInTree, Is.EqualTo(!compact));
            foreach (var (slot, _) in Slots)
            {
                var shortcutText = slot == FishingRigSlot.Terminal
                    ? Loc.GetString("fishing-depot-slot-terminal-short")
                    : FishingDepotWindow.SlotName(slot);
                var shortcut = ControlsUnder(window).OfType<FishingDepotBoardButton>().Single(button =>
                    button.VisibleInTree && button.CanKeyboardFocus && button.Text == shortcutText);
                Assert.That(shortcut.Disabled, Is.False, $"Keyboard shortcut {slot} / {profile.Name}");
                if (compact)
                    continue;
                // The actual mouse pin is a real board child with a slot tooltip and native hit
                // rectangle. Label callouts reserve space, pins do not; no private pin coordinate access.
                var pin = board.Children.OfType<FishingDepotBoardButton>().Single(button =>
                    !button.ReservesSpace && button.VisibleInTree && button.ToolTip == FishingDepotWindow.SlotName(slot));
                Assert.That(pin.PixelSize.X, Is.GreaterThan(0));
                Assert.That(pin.PixelSize.Y, Is.GreaterThan(0));
                Assert.That(board.SlotAt(pin), Is.EqualTo(slot));
                var center = new ScreenCoordinates(pin.GlobalPixelPosition + pin.PixelSize / 2, pin.Window!.Id);
                Assert.That(board.SlotAt(UiMan.MouseGetControl(center)), Is.EqualTo(slot),
                    $"Actual native hit target for {profile.Name} / {slot}");
            }
        });
    }

    private async Task PressPhysicalReturn(Button button)
    {
        var input = Client.ResolveDependency<IInputManager>();
        await Client.WaitAssertion(() =>
        {
            Assert.That(button.VisibleInTree && button.CanKeyboardFocus && !button.Disabled, Is.True);
            button.GrabKeyboardFocus();
            Assert.That(UiMan.KeyboardFocused, Is.SameAs(button));
        });
        // Use the existing registered Return binding through IInputManager instead
        // of a GUI event sent directly to the target control.
        try
        {
            await Client.WaitPost(() => input.KeyDown(new KeyEventArgs(Keyboard.Key.Return,
                false, false, false, false, false, 0)));
            await Client.WaitPost(() => input.KeyUp(new KeyEventArgs(Keyboard.Key.Return,
                false, false, false, false, false, 0)));
        }
        finally
        {
            await Client.WaitPost(() => input.ReleaseAllKeys());
        }
    }

    private async Task FitScale(float scale, bool compact)
    {
        await Client.WaitPost(() =>
        {
            Client.CfgMan.SetCVar(Robust.Shared.CVars.ResAutoScaleEnabled, false);
            Client.CfgMan.SetCVar(Robust.Shared.CVars.DisplayUIScale, scale);
            if (compact)
            {
                var window = GetWindow<FishingDepotWindow>();
                window.SetSize = new Vector2(390, 285);
                window.FitWindow();
            }
        });
        await RunTicks(8);
        if (compact)
            await Client.WaitAssertion(() => Assert.That(GetWindow<FishingDepotWindow>().UIScale,
                Is.EqualTo(scale).Within(0.001f)));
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
        await Sync();
    }

    private async Task WaitForDraft(Station station)
    {
        ulong id = 0;
        for (var i = 0; i < 10 && id == 0; i++)
        {
            await RunTicks(6);
            await Server.WaitAssertion(() => id = Depot.GetSnapshot(SPlayer, station.Bench).DraftId);
        }
        Assert.That(id, Is.Not.Zero, "A real client row selection must open a draft.");
    }

    private async Task Sync()
    {
        await RunTicks(20);
        await Pair.RunUntilSynced();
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
        Assert.That(powered, Is.True, "Actual charged APC must power the workbench, no override.");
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
}
