#nullable enable
using System.Linq;
using System.Reflection;
using Content.Arcane.Client.Fishing.Workbench;
using Content.Arcane.Server.Fishing.Logistics;
using Content.Arcane.Shared.Fishing;
using Content.Arcane.Shared.Fishing.Logistics;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Power.Components;
using Content.Shared.Atmos;
using Content.Shared.DeviceLinking;
using Content.Shared.Verbs;
using Robust.Client.Graphics;
using Robust.Client.Input;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Containers;
using Robust.Shared.Input;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.IntegrationTests.Tests._Arcane.Fishing;

/// <summary>Actual selected workbench art for an existing physical Bottom rig; not a cast or screenshot test.</summary>
public sealed class FishingPowerDrumMountedArtNativeTest : InteractionTest
{
    protected override string PlayerPrototype => "MobHuman";
    private const FishingDepotUiKey Key = FishingDepotUiKey.Workbench;
    private const string PowerDrum = "ArcaneFishingTackleReelPowerDrum";
    private const string Feeder = "ArcaneFishingBodyFeeder";
    private const string OpenSpin = "ArcaneFishingTackleReelOpenSpin";
    private const string Surf = "ArcaneFishingBodySurf";

    [Test]
    public async Task ActualFeederPowerDrumUsesExactMountedArtWithoutBorrowedLead()
    {
        EntityUid bench = default, rack = default, rig = default, drum = default;
        EntityUid feeder = default, mono = default, barbed = default, open = default, surf = default;
        NetEntity netBench = default, netRig = default, netOpen = default, netSurf = default;
        var depot = Server.System<FishingDepotSystem>();
        var containers = Server.System<SharedContainerSystem>();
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
                Client.CfgMan.SetCVar(Robust.Shared.CVars.DisplayUIScale, 1f);
                Client.CfgMan.SetCVar(Robust.Shared.CVars.LocCultureName, "en-US");
            });
            await RunTicks(8);
            await Server.WaitAssertion(() =>
            {
                // Real breathable stock-powered station fixture, same existing native workbench setup.
                var gas = new float[Atmospherics.AdjustedNumberOfGases];
                gas[(int) Gas.Oxygen] = 21.824779f;
                gas[(int) Gas.Nitrogen] = 82.10312f;
                Server.System<AtmosphereSystem>().SetMapAtmosphere(MapData.MapUid, false,
                    new GasMixture(gas, Atmospherics.T20C));
                var tile = new Tile(TileMan["Plating"].TileId);
                var tiles = new List<(Vector2i, Tile)>();
                for (var x = -4; x <= 3; x++)
                for (var y = -3; y <= 3; y++)
                    tiles.Add((new Vector2i(x, y), tile));
                MapSystem.SetTiles(MapData.Grid.Owner, MapData.Grid.Comp, tiles);
                Transform.SetCoordinates(SPlayer, At(0, 0));
                PlayerCoords = SEntMan.GetNetCoordinates(At(0, 0));
                for (var x = -3; x <= 2; x++)
                    SSpawnAtPosition("CableApcExtension", At(x, 0));
                SSpawnAtPosition("APCHyperCapacity", At(-2, 0));
                bench = SSpawnAtPosition("ArcaneFishingWorkbench", At(1, 0));
                rack = SSpawnAtPosition("ArcaneFishingTackleLoadingRack", At(0, 1));
                netBench = SEntMan.GetNetEntity(bench);
                Assert.That(Server.System<SharedDeviceLinkSystem>().ToggleLink(SPlayer, bench, rack,
                    FishingDepotSystem.SourcePort, FishingDepotSystem.SinkPort), Is.True);
            });
            var powered = false;
            for (var i = 0; i < 40 && !powered; i++)
            {
                await RunTicks(8);
                await Server.WaitAssertion(() =>
                {
                    var receiver = SComp<ApcPowerReceiverComponent>(bench);
                    Assert.That(receiver.NeedsPower, Is.True);
                    powered = receiver.Powered;
                });
            }
            Assert.That(powered, Is.True);
            await Server.WaitAssertion(() =>
            {
                // Assemble ordinary existing physical stock through the real owner-ready transaction.
                // This is fixture setup, not an assertion that the Bottom cycle is active.
                rig = Stock("ArcaneFishingRig");
                feeder = Stock(Feeder);
                drum = Stock(PowerDrum);
                mono = Stock("ArcaneFishingTackleLineMono");
                barbed = Stock("ArcaneFishingTackleHookBarbed");
                open = Stock(OpenSpin);
                surf = Stock(Surf);
                var parts = new (FishingRigSlot Slot, EntityUid Part)[]
                {
                    (FishingRigSlot.Body, feeder),
                    (FishingRigSlot.Reel, drum),
                    (FishingRigSlot.Line, mono),
                    (FishingRigSlot.Terminal, barbed),
                };
                var view = depot.GetSnapshot(SPlayer, bench);
                Assert.That(depot.Begin(SPlayer, bench, rig, view.InventoryGeneration), Is.EqualTo(FishingDepotResult.Success));
                foreach (var (slot, part) in parts)
                {
                    view = depot.GetSnapshot(SPlayer, bench);
                    Assert.That(depot.Stage(SPlayer, bench, view.DraftId, view.Revision, slot, part),
                        Is.EqualTo(FishingDepotResult.Success));
                }
                view = depot.GetSnapshot(SPlayer, bench);
                Assert.That(depot.Commit(SPlayer, bench, view.DraftId, view.Revision, requireOwnerReady: true),
                    Is.EqualTo(FishingDepotResult.Success));
                var ticket = depot.GetSnapshot(SPlayer, bench).ReadyTicket;
                Assert.That(ticket, Is.Not.Zero);
                Assert.That(depot.CollectReady(SPlayer, rack, rig, ticket), Is.EqualTo(FishingDepotResult.Success));
                Assert.That(depot.TryDeposit(SPlayer, rack, rig), Is.EqualTo(FishingDepotResult.Success));
                netRig = SEntMan.GetNetEntity(rig);
                netOpen = SEntMan.GetNetEntity(open);
                netSurf = SEntMan.GetNetEntity(surf);
                AssertOriginals();
            });

            // Native world alternative verb and actual owner-bound workbench BUI.
            await Server.WaitAssertion(() =>
            {
                var verbs = Server.System<SharedVerbSystem>();
                var verb = verbs.GetLocalVerbs(bench, SPlayer, typeof(AlternativeVerb))
                    .Single(v => v.Text == Loc.GetString("fishing-depot-assembly-verb"));
                verbs.ExecuteVerb(verb, SPlayer, bench);
                Assert.That(SUiSys.IsUiOpen(bench, Key, SPlayer), Is.True);
            });
            await Sync();
            await ChooseRow(netRig);
            var draft = 0UL;
            for (var attempt = 0; attempt < 10 && draft == 0; attempt++)
            {
                await RunTicks(6);
                await Server.WaitAssertion(() => draft = depot.GetSnapshot(SPlayer, bench).DraftId);
            }
            Assert.That(draft, Is.Not.Zero);
            await ChooseSlot(FishingRigSlot.Reel);
            uint revision = 0;
            await Server.WaitAssertion(() =>
            {
                revision = depot.GetSnapshot(SPlayer, bench).Revision;
                AssertOriginals();
            });

            // Observe the actual selected board and its exact cached native art references.
            // These are read-only field observations, never a fake UseSnapshot/Draw call.
            await Client.WaitAssertion(() =>
            {
                var window = GetWindow<FishingDepotWindow>();
                Assert.That(window.UIScale, Is.EqualTo(1f).Within(.001f));
                Assert.That(Client.ResolveDependency<Robust.Shared.Localization.ILocalizationManager>().DefaultCulture!.Name,
                    Is.EqualTo("en-US"));
                var board = Board();
                Assert.That(board.VisibleInTree && board.Width > 0 && board.Height > 0, Is.True);
                Assert.That(board.HasUsableProfile, Is.True);
                Assert.That(board.HasPartialProfile, Is.True);
                Assert.That(Actual<Texture>(board, "_blank"), Is.SameAs(Profile("blank-feeder", 384, 144)));
                Assert.That(Actual<Texture>(board, "_reel"), Is.SameAs(Profile("reel-power-drum-feeder", 384, 144)));
                Assert.That(Actual<Texture?>(board, "_line"), Is.Null);
                Assert.That(Actual<Texture?>(board, "_hook"), Is.Null);
                Assert.That(Actual<Texture?>(board, "_float"), Is.Null);
                Assert.That(Actual<Texture?>(board, "_accessory"), Is.Null);
                Assert.That(Actual<bool>(board, "_detailedFeeder"), Is.False);
                Assert.That(ControlsUnder(board).OfType<RichTextLabel>().Single().GetMessage(),
                    Does.Contain(Loc.GetString("fishing-depot-profile-partial")));

                var art = Actual<UIBox2>(board, "_artBox");
                var ratio = (art.Right - art.Left) / 384f;
                Assert.That(ratio, Is.Positive);
                Assert.That((art.Bottom - art.Top) / ratio, Is.EqualTo(144f).Within(.001f));
                var pin = Actual<Dictionary<FishingRigSlot, Vector2>>(board, "_positions")[FishingRigSlot.Reel];
                var expected = new Vector2(art.Left, art.Top) + new Vector2(101, 91) * ratio;
                Assert.That(Vector2.Distance(pin, expected), Is.LessThan(.01f));
                var anchor = Actual<Dictionary<FishingRigSlot, FishingDepotBoardButton>>(board, "_anchors")[FishingRigSlot.Reel];
                var hit = UiMan.MouseGetControl(new ScreenCoordinates(anchor.GlobalPixelPosition + anchor.PixelSize / 2,
                    anchor.Window!.Id));
                Assert.That(board.SlotAt(hit), Is.EqualTo(FishingRigSlot.Reel), "The existing mounted reel pin must be a real pointer target.");

                var portrait = GetControlFromField<TextureRect>("_installedPortrait", window);
                Assert.That(portrait.Texture, Is.SameAs(TextureAt(
                    "/Textures/_Arcane/Interface/Fishing/GearPreviews/reel/" + PowerDrum + ".png", 128, 128)));
                Assert.That(portrait.VisibleInTree && portrait.Width > 0 && portrait.Height > 0, Is.True);
            });

            // Existing OpenSpin alternative retains its actual fully illustrated 384 route.
            // The dormant 576 resources are absent in this tree; do not claim that path.
            // This is a genuine loose stock preview, not staged into the physical rig.
            await ChooseRow(netOpen);
            await Client.WaitAssertion(() =>
            {
                var board = Board();
                Assert.That(board.HasUsableProfile, Is.True);
                Assert.That(board.HasPartialProfile, Is.False);
                Assert.That(Actual<bool>(board, "_detailedFeeder"), Is.False);
                Assert.That(Actual<Texture>(board, "_blank"), Is.SameAs(Profile("blank-feeder", 384, 144)));
                Assert.That(Actual<Texture>(board, "_reel"), Is.SameAs(Profile("reel-open-spin", 384, 144)));
                Assert.That(Actual<Texture>(board, "_line"), Is.SameAs(Profile("line-feeder-open-spin", 384, 144)));
                Assert.That(Actual<Texture>(board, "_hook"), Is.SameAs(Profile("hook-steel", 384, 144)));
            });

            // A compatible actual Surf blank has no verified central mounting; do not borrow Feeder geometry.
            await ChooseSlot(FishingRigSlot.Body);
            await ChooseRow(netSurf);
            await Client.WaitAssertion(() =>
            {
                var board = Board();
                Assert.That(board.HasUsableProfile, Is.False);
                Assert.That(Actual<Texture?>(board, "_reel"), Is.Null);
                Assert.That(Actual<Texture?>(board, "_line"), Is.Null);
                Assert.That(Actual<Texture?>(board, "_hook"), Is.Null);
            });

            await Server.WaitAssertion(() =>
            {
                Assert.That(depot.GetSnapshot(SPlayer, bench).Revision, Is.EqualTo(revision));
                AssertOriginals();
            });
            await CloseBui(Key, netBench);
        }
        finally
        {
            if (bench.IsValid())
                await Server.WaitPost(() => SUiSys.CloseUi(bench, Key, SPlayer));
            await Client.WaitPost(() =>
            {
                Client.ResolveDependency<IInputManager>().ReleaseAllKeys();
                Client.CfgMan.SetCVar(Robust.Shared.CVars.LocCultureName, oldCulture);
                Client.CfgMan.SetCVar(Robust.Shared.CVars.ResAutoScaleEnabled, oldAuto);
                Client.CfgMan.SetCVar(Robust.Shared.CVars.DisplayUIScale, oldScale);
            });
        }

        EntityCoordinates At(int x, int y) => new(MapData.Grid.Owner, new Vector2(x + .5f, y + .5f));

        EntityUid Stock(string prototype)
        {
            var item = SSpawnAtPosition(prototype, At(0, 0));
            Assert.That(HandSys.TryPickupAnyHand(SPlayer, item, animate: false), Is.True);
            Assert.That(depot.TryDeposit(SPlayer, rack, item), Is.EqualTo(FishingDepotResult.Success));
            return item;
        }

        void AssertOriginals()
        {
            Assert.That(containers.GetContainer(rig, "fishing-body").ContainedEntities, Is.EqualTo(new[] { feeder }));
            Assert.That(containers.GetContainer(rig, "fishing-reel").ContainedEntities, Is.EqualTo(new[] { drum }));
            Assert.That(containers.GetContainer(rig, "fishing-line").ContainedEntities, Is.EqualTo(new[] { mono }));
            Assert.That(containers.GetContainer(rig, "fishing-terminal").ContainedEntities, Is.EqualTo(new[] { barbed }));
            Assert.That(containers.GetContainer(rack, FishingDepotSystem.StockContainer).ContainedEntities,
                Is.EquivalentTo(new[] { open, surf }));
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

        async Task ChooseSlot(FishingRigSlot slot)
        {
            FishingDepotBoardButton button = null!;
            await Client.WaitAssertion(() => button = ControlsUnder(GetWindow<FishingDepotWindow>())
                .OfType<FishingDepotBoardButton>().Single(control => control.VisibleInTree &&
                    control.CanKeyboardFocus && control.Text == FishingDepotWindow.SlotName(slot)));
            await ActivateFocused(button);
        }

        async Task ActivateFocused(FishingDepotBoardButton button)
        {
            await Client.WaitAssertion(() =>
            {
                Assert.That(button.VisibleInTree && !button.Disabled && button.CanKeyboardFocus, Is.True);
                button.GrabKeyboardFocus();
                Assert.That(UiMan.KeyboardFocused, Is.SameAs(button));
            });
            var key = new KeyEventArgs(Keyboard.Key.Return, false, false, false, false, false, 0);
            await Client.WaitPost(() => Client.ResolveDependency<IInputManager>().KeyDown(key));
            try { await RunTicks(1); }
            finally { await Client.WaitPost(() => Client.ResolveDependency<IInputManager>().KeyUp(key)); }
            await Sync();
        }

        FishingDepotBoard Board() => ControlsUnder(GetWindow<FishingDepotWindow>()).OfType<FishingDepotBoard>().Single();

        Texture Profile(string state, int width, int height)
            => TextureAt("/Textures/_Arcane/Interface/Fishing/Workbench/Profiles/" + state + ".png", width, height);

        Texture TextureAt(string path, int width, int height)
        {
            var texture = Client.ResolveDependency<IResourceCache>().GetResource<TextureResource>(path, useFallback: false).Texture;
            Assert.That(texture.Size, Is.EqualTo(new Vector2i(width, height)));
            return texture;
        }
    }

    private static T Actual<T>(object instance, string name)
    {
        var field = instance.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.That(field, Is.Not.Null);
        return (T) field!.GetValue(instance)!;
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
