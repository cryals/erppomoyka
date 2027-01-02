// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using System.Linq;
using System.Numerics;
using Content.Arcane.Server.Fishing;
using Content.Arcane.Shared.Bitrunning.Systems;
using Content.Client.UserInterface.Controls;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Power.EntitySystems;
using Content.Shared.Access.Systems;
using Content.Shared.Atmos;
using Content.Shared.Input;
using Content.Shared.Inventory;
using Content.Shared.Interaction;
using Content.Shared.VendingMachines;
using Content.Trauma.Client.VendingMachines.UI;
using Content.Trauma.Shared.VendingMachines;
using Robust.Client.Input;
using Robust.Client.UserInterface;
using Robust.Shared.Input;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Arcane.Fishing;

/// <summary>
/// Real connected controlled native refusal only: existing appearance item and its
/// existing actual 100 NP price, no fishing permit SKU, provider, earned balance,
/// edited account, or ordinary-shift claim. A passive probe proves that managed
/// requests never take the ordinary currency route, even with no money present.
/// The separate authored L0 route remains the earned ordinary positive comparator.
/// </summary>
[NonParallelizable]
public sealed class PrivateManagedVendorNoAuthorityNativeTest : InteractionTest
{
    private const string Comparator = "BitrunningExtensionPlayerAppearanceDisk";
    private const string TestPack = "TestManagedVendorNoAuthorityInventory";
    private const string TestVendor = "TestManagedVendorNoAuthority";
    protected override string PlayerPrototype => "MobHuman";
    public override PoolSettings PoolSettings => new()
    {
        Connected = true, Dirty = true, Fresh = true, Destructive = true,
    };

    // Pair-local fixture only: never registered in public Resources. One existing
    // comparator is hidden managed; another remains ordinary with canonical index1.
    private const string Fixture = """
- type: shopInventory
  id: TestManagedVendorNoAuthorityInventory
  listings:
  - id: BitrunningExtensionPlayerAppearanceDisk
    cost: 100
    managedPurchase: true
  - id: BitrunningExtensionPlayerAppearanceDisk
    cost: 100

- type: entity
  id: TestManagedVendorNoAuthority
  parent: VendingMachineBitrunning
  components:
  - type: ShopVendor
    pack: TestManagedVendorNoAuthorityInventory
""";

    [Test]
    public async Task HiddenManagedRequestNeverDebitsOrEjectsWithoutProvider()
    {
        await Pair.LoadPrototypes([Fixture]);
        EntityUid vendor = default, card = default;
        NetEntity netVendor = default;
        ShopVendorComponent vendorComp = null!;
        PrivateManagedVendorRouteProbeComponent probe = null!;
        HashSet<EntityUid> diskBaseline = [];
        TimeSpan originalEject = default;
        var currency = SEntMan.System<BitrunningPointsSystem>();
        var access = SEntMan.System<AccessReaderSystem>();
        var interactions = SEntMan.System<SharedInteractionSystem>();
        var nativeVendor = SEntMan.System<SharedShopVendorSystem>();
        await Server.WaitAssertion(() =>
        {
            var publicPack = SProtoMan.Index<ShopInventoryPrototype>("BitrunningVendorInventory");
            Assert.That(publicPack.Listings.Where(x=>!x.ManagedPurchase).Count(),Is.EqualTo(22));
            Assert.That(publicPack.Listings.Take(22).All(x=>!x.ManagedPurchase),Is.True);
            Assert.That(publicPack.Listings,Has.Count.EqualTo(23));
            Assert.That(publicPack.Listings[22].Id.Id,Is.EqualTo(FishingPersonalPermitSystem.RodPass));
            Assert.That(publicPack.Listings[22].Cost,Is.EqualTo(100u));
            Assert.That(publicPack.Listings[22].ManagedPurchase,Is.True);
            Assert.That(publicPack.Listings[8].Id.Id, Is.EqualTo(Comparator));
            Assert.That(publicPack.Listings[8].Cost, Is.EqualTo(100u));
            var pairPack = SProtoMan.Index<ShopInventoryPrototype>(TestPack);
            Assert.That(pairPack.Listings, Has.Count.EqualTo(2));
            Assert.That(pairPack.Listings[0], Is.EqualTo(publicPack.Listings[8] with { ManagedPurchase = true }));
            Assert.That(pairPack.Listings[1], Is.EqualTo(publicPack.Listings[8]));

            // Genuine existing physical powered network, no receiver or currency
            // setter. Only fixture infrastructure/ID/actor, expressly not a job claim.
            var gas = new float[Atmospherics.AdjustedNumberOfGases];
            gas[(int) Gas.Oxygen] = 21.824779f;
            gas[(int) Gas.Nitrogen] = 82.10312f;
            Server.System<AtmosphereSystem>().SetMapAtmosphere(MapData.MapUid, false, new GasMixture(gas, Atmospherics.T20C));
            var plating = new Tile(Server.ResolveDependency<ITileDefinitionManager>()["Plating"].TileId);
            var cells = new List<(Vector2i, Tile)>();
            for (var x = -2; x <= 2; x++)
            for (var y = -2; y <= 2; y++)
                cells.Add((new Vector2i(x, y), plating));
            Server.System<SharedMapSystem>().SetTiles(MapData.Grid.Owner, MapData.Grid.Comp, cells);
            var origin = MapData.GridCoords.Offset(new Vector2(.5f, .5f));
            Transform.SetCoordinates(SPlayer, origin);
            PlayerCoords = SEntMan.GetNetCoordinates(origin);
            foreach (var coord in new[] { (0, -1), (0, 0), (1, 0) })
                SSpawnAtPosition("CableApcExtension", origin.Offset(new Vector2(coord.Item1, coord.Item2)));
            SSpawnAtPosition("APCHyperCapacity", origin.Offset(-Vector2.UnitY));
            vendor = SSpawnAtPosition(TestVendor, origin.Offset(Vector2.UnitX));
            vendorComp = SComp<ShopVendorComponent>(vendor);
            originalEject = vendorComp.NextEject;
            Assert.That(vendorComp.Pack.Id, Is.EqualTo(TestPack));
            probe = SEntMan.AddComponent<PrivateManagedVendorRouteProbeComponent>(vendor);
            netVendor = SEntMan.GetNetEntity(vendor);

            var uniform = SSpawnAtPosition("ClothingUniformJumpsuitColorGrey", origin);
            card = SSpawnAtPosition("CargoIDCard", origin);
            var inventory = SEntMan.System<InventorySystem>();
            Assert.That(inventory.TryEquip(SPlayer, uniform, "jumpsuit"), Is.True);
            Assert.That(inventory.TryEquip(SPlayer, card, "id"), Is.True);
            Assert.That(currency.GetPointComp(SPlayer)?.Owner, Is.EqualTo(card));
            Assert.That(currency.GetPointComp(SPlayer)?.Comp?.Points ?? 0u, Is.Zero);
            Assert.That(ServerSession!.AttachedEntity, Is.EqualTo(SPlayer));
            diskBaseline = Disks();
        });
        var powered = false;
        for (var i = 0; i < 30 && !powered; i++)
        {
            await RunTicks(30);
            await Server.WaitAssertion(() => powered = Server.System<PowerReceiverSystem>().IsPowered(vendor));
        }
        Assert.That(powered, Is.True, "Actual native cable/APC receiver must become powered.");
        await Pair.RunUntilSynced();
        await Server.WaitAssertion(() =>
        {
            Assert.That(access.IsAllowed(SPlayer, vendor), Is.True);
            Assert.That(interactions.InRangeUnobstructed(SPlayer, vendor), Is.True);
        });

        await NativeActivate(BoundKeyState.Down);
        try { await RunTicks(3); }
        finally { await NativeActivate(BoundKeyState.Up); }
        await RunTicks(20);
        await Pair.RunUntilSynced();
        await Server.WaitAssertion(() => Assert.That(SUiSys.IsUiOpen(vendor, VendingMachineUiKey.Key, SPlayer), Is.True));
        await Client.WaitAssertion(() =>
        {
            var manager = Client.ResolveDependency<IUserInterfaceManager>();
            var window = manager.WindowRoot.Children.OfType<ShopVendorWindow>().Single(w => w.IsOpen);
            var list = Descendants(window).OfType<SearchListContainer>().Single();
            var row = list.Data.OfType<ShopVendorListingData>().Single();
            Assert.That(list.Data, Has.Count.EqualTo(1), "Dormant managed row is not shown to a real client.");
            Assert.That(row.Index, Is.EqualTo(1), "Ordinary row retains canonical server list index.");
            Assert.That(row.ItemId.Id, Is.EqualTo(Comparator));
            Assert.That(row.Cost, Is.EqualTo(100u));
            var cVendor = CEntMan.GetEntity(netVendor);
            var cUi = CEntMan.System<SharedUserInterfaceSystem>();
            Assert.That(cUi.TryGetOpenUi(cVendor, VendingMachineUiKey.Key, out var panel), Is.True);
            Assert.That(panel, Is.TypeOf<ShopVendorBoundUserInterface>());
            Assert.That(CEntMan.System<Content.Trauma.Client.VendingMachines.ShopVendorSystem>().GetBalance(cVendor, CPlayer), Is.Zero);
        });

        // Old index-only and fabricated managed selection through authenticated
        // native BUI. No disclosed actor quote/provider means no purchase event at all.
        await RequestRow(0);
        await AwaitRefusal(managed: 0, ordinary: 0);
        await ClearDeny();
        await Client.WaitPost(() => CEntMan.System<SharedUserInterfaceSystem>().ClientSendUiMessage(
            CEntMan.GetEntity(netVendor), VendingMachineUiKey.Key, new ShopVendorManagedSelectionMessage(1,0,1)));
        await AwaitRefusal(managed: 0, ordinary: 0);
        await Server.WaitAssertion(() =>
        {
            Assert.That(probe.Catalogue,Is.Not.Empty,"The native actor-specific catalogue must have queried the actual configured managed item.");
            Assert.That(probe.CatalogueCurrentWhileDispatched.All(x=>x),Is.True);
            Assert.That(probe.Catalogue.All(x=>x.CatalogueEvidence==null && !nativeVendor.IsManagedCatalogueCurrent(x)),Is.True);
            foreach(var offer in probe.Catalogue)CheckOffer(offer);
        });
        await ClearDeny();

        // Same connected zero-balance actor, same vendor, genuine ordinary row.
        // Old currency event must still execute exactly once and deny normally.
        await RequestRow(1);
        await AwaitRefusal(managed: 0, ordinary: 1);
        await Server.WaitAssertion(() =>
        {
            Assert.That(probe.Ordinary.Single(), Is.EqualTo((SPlayer, 100u)));
            Assert.That(probe.CurrentWhileDispatched, Is.Empty);
            Assert.That(probe.Managed.All(x => !nativeVendor.IsManagedPurchaseCurrent(x)), Is.True);
            CheckNothingVended();
        });
        await ClearDeny();
        await CloseBui(VendingMachineUiKey.Key, netVendor);

        async Task NativeActivate(BoundKeyState state)
        {
            await Client.WaitPost(() =>
            {
                var target = CEntMan.GetEntity(netVendor);
                var inputManager = Client.ResolveDependency<IInputManager>();
                var key = ContentKeyFunctions.ActivateItemInWorld;
                var message = new ClientFullInputCmdMessage(CGameTiming.CurTick, CGameTiming.TickFraction,
                    inputManager.NetworkBindMap.KeyFunctionID(key))
                {
                    State = state, Coordinates = CEntMan.GetComponent<TransformComponent>(target).Coordinates,
                    Uid = target, ScreenCoordinates = default,
                };
                CEntMan.System<Robust.Client.GameObjects.InputSystem>().HandleInputCommand(Client.Session, key, message);
            });
        }

        async Task RequestRow(int index)
        {
            await Client.WaitAssertion(() =>
            {
                var cVendor = CEntMan.GetEntity(netVendor);
                var cUi = CEntMan.System<SharedUserInterfaceSystem>();
                Assert.That(cUi.TryGetOpenUi(cVendor, VendingMachineUiKey.Key, out var panel), Is.True);
                Assert.That(panel, Is.TypeOf<ShopVendorBoundUserInterface>());
                cUi.ClientSendUiMessage(cVendor, VendingMachineUiKey.Key, new ShopVendorPurchaseMessage(index));
            });
        }

        async Task AwaitRefusal(int managed, int ordinary)
        {
            var observed = false;
            for (var i = 0; i < 20 && !observed; i++)
            {
                await RunTicks(1);
                await Server.WaitAssertion(() =>
                {
                    CheckNothingVended();
                    Assert.That(probe.Managed.Count, Is.LessThanOrEqualTo(managed));
                    Assert.That(probe.Ordinary.Count, Is.LessThanOrEqualTo(ordinary));
                    observed = probe.Managed.Count == managed && probe.Ordinary.Count == ordinary && vendorComp.Denying;
                });
            }
            Assert.That(observed, Is.True, "Real authenticated request must reach the native refusal and expected exact route.");
        }

        async Task ClearDeny()
        {
            await Pair.RunTicksSync(Pair.SecondsToTicks(2.2f));
            await Pair.RunUntilSynced();
            await Server.WaitAssertion(() =>
            {
                CheckNothingVended();
                Assert.That(vendorComp.Denying, Is.False);
            });
        }

        void CheckOffer(ShopVendorManagedPurchaseOffer offer)
        {
            Assert.That(offer.Vendor, Is.EqualTo(vendor));
            Assert.That(offer.User, Is.EqualTo(SPlayer));
            Assert.That(offer.Session, Is.SameAs(ServerSession));
            Assert.That(offer.Pack.Id, Is.EqualTo(TestPack));
            Assert.That(offer.Index, Is.Zero);
            Assert.That(offer.Listing.Id.Id, Is.EqualTo(Comparator));
            Assert.That(offer.Listing.Cost, Is.EqualTo(100u));
            Assert.That(offer.Listing.ManagedPurchase, Is.True);
            Assert.That(offer.VendorAt, Is.EqualTo(SComp<TransformComponent>(vendor).Coordinates));
            Assert.That(offer.UserAt, Is.EqualTo(SComp<TransformComponent>(SPlayer).Coordinates));
            Assert.That(nativeVendor.IsManagedPurchaseCurrent(offer), Is.False,
                "The synchronous reference-identity scope must expire even when the vendor remains powered/open.");
        }

        void CheckNothingVended()
        {
            Assert.That(ServerSession!.AttachedEntity, Is.EqualTo(SPlayer));
            Assert.That(SComp<ShopVendorComponent>(vendor), Is.SameAs(vendorComp));
            Assert.That(Server.System<PowerReceiverSystem>().IsPowered(vendor), Is.True);
            Assert.That(access.IsAllowed(SPlayer, vendor), Is.True);
            Assert.That(interactions.InRangeUnobstructed(SPlayer, vendor), Is.True);
            Assert.That(SUiSys.IsUiOpen(vendor, VendingMachineUiKey.Key, SPlayer), Is.True);
            Assert.That(vendorComp.Broken, Is.False);
            Assert.That(vendorComp.Ejecting, Is.Null);
            Assert.That(vendorComp.NextEject, Is.EqualTo(originalEject));
            Assert.That(currency.GetPointComp(SPlayer)?.Owner, Is.EqualTo(card));
            Assert.That(currency.GetPointComp(SPlayer)?.Comp?.Points ?? 0u, Is.Zero);
            Assert.That(Disks(), Is.EquivalentTo(diskBaseline));
        }

        HashSet<EntityUid> Disks()
        {
            HashSet<EntityUid> result = [];
            var query = SEntMan.AllEntityQueryEnumerator<MetaDataComponent>();
            while (query.MoveNext(out var uid, out var meta))
                if (meta.EntityPrototype?.ID == Comparator && !SEntMan.IsQueuedForDeletion(uid))
                    result.Add(uid);
            return result;
        }

        static IEnumerable<Control> Descendants(Control control)
        {
            foreach (var child in control.Children)
            {
                yield return child;
                foreach (var nested in Descendants(child))
                    yield return nested;
            }
        }
    }
}

/// <summary>Passive fixture observer only; never pays, handles or mutates a purchase.</summary>
[RegisterComponent]
public sealed partial class PrivateManagedVendorRouteProbeComponent : Component
{
    public readonly List<ShopVendorManagedPurchaseOffer> Managed = [];
    public readonly List<bool> CurrentWhileDispatched = [];
    public readonly List<ShopVendorManagedPurchaseOffer> Catalogue = [];
    public readonly List<bool> CatalogueCurrentWhileDispatched = [];
    public readonly List<(EntityUid User, uint Cost)> Ordinary = [];
}

public sealed partial class PrivateManagedVendorRouteProbeSystem : EntitySystem
{
    [Dependency] private SharedShopVendorSystem _vendor = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<PrivateManagedVendorRouteProbeComponent, ShopVendorManagedPurchaseEvent>(OnManaged);
        SubscribeLocalEvent<PrivateManagedVendorRouteProbeComponent, ShopVendorManagedCatalogueEvent>(OnCatalogue);
        SubscribeLocalEvent<PrivateManagedVendorRouteProbeComponent, ShopVendorPurchaseEvent>(OnOrdinary);
    }

    private void OnCatalogue(Entity<PrivateManagedVendorRouteProbeComponent> ent,ref ShopVendorManagedCatalogueEvent args)
    {
        ent.Comp.Catalogue.Add(args.Offer);
        ent.Comp.CatalogueCurrentWhileDispatched.Add(_vendor.IsManagedCatalogueCurrent(args.Offer));
    }

    private void OnManaged(Entity<PrivateManagedVendorRouteProbeComponent> ent, ref ShopVendorManagedPurchaseEvent args)
    {
        ent.Comp.Managed.Add(args.Offer);
        ent.Comp.CurrentWhileDispatched.Add(_vendor.IsManagedPurchaseCurrent(args.Offer));
    }

    private static void OnOrdinary(Entity<PrivateManagedVendorRouteProbeComponent> ent, ref ShopVendorPurchaseEvent args)
        => ent.Comp.Ordinary.Add((args.User, args.Cost));
}
