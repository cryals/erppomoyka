#nullable enable

using System.Linq;
using Content.Goobstation.Shared.Fishing.Components;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Cargo.Components;
using Content.Server.Cargo.Systems;
using Content.Server.Power.Components;
using Content.Server.Station.Systems;
using Content.Shared.Access.Systems;
using Content.Shared.Atmos;
using Content.Shared.Cargo;
using Content.Shared.Cargo.BUI;
using Content.Shared.Cargo.Components;
using Content.Shared.Cargo.Events;
using Content.Shared.Cargo.Prototypes;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Station;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Arcane.Fishing;

/// <summary>
/// Private economy parity of the new physical-only specimen and the existing African sharptooth catfish comparator.
/// Server-native BUI dispatch, actual pallet sale and normal knife refinement; no natural catch,
/// client click, Wiki-currency conversion, regional admission or new progression permissions.
/// </summary>
public sealed class RedtailCatfishCargoParityTest : GameTest
{
    private const string Candidate = "ArcaneFishRedtailCatfish";
    private const string Comparator = "ArcaneFishAfricanSharptoothCatfish";
    private const string Station = "TestSouthAmericanFloodplainCargoParityStation";

    [TestPrototypes]
    private const string StationFixture = """
- type: entity
  id: TestSouthAmericanFloodplainCargoParityStation
  parent: [BaseStation, BaseStationCargo]
  components:
  - type: StationBankAccount
    increasePerSecond: 0
""";

    [Test]
    public async Task WholeAndNativeCutActualCargoSaleMatchesPublicAfricanSharptoothCatfishWithoutReplayCredit()
    {
        var map = await Pair.CreateTestMap();
        EntityUid station = default, console = default, pallet = default, actor = default;
        EntityUid card = default;
        EntityUid? previous = null;
        var attached = false;
        RedtailCatfishSaleObserverSystem? observer = null;
        Dictionary<ProtoId<CargoAccountPrototype>, int> candidateWhole = [], comparatorWhole = [],
            candidateCut = [], comparatorCut = [];

        EntityCoordinates At(int x, int y) => new(map.Grid.Owner, new Vector2(x + 0.5f, y + 0.5f));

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
                for (var y = -2; y <= 3; y++)
                    tiles.Add((new Vector2i(x, y), floor));
                Server.System<SharedMapSystem>().SetTiles(map.Grid.Owner, map.Grid.Comp, tiles);
                station = Server.System<ServerStationSystem>().InitializeNewStation(new StationConfig
                {
                    StationPrototype = Station,
                    StationComponentOverrides = new ComponentRegistry()
                }, [map.Grid.Owner], "Private Redtail catfish Cargo QA");

                for (var x = -3; x <= 3; x++)
                    SSpawnAtPosition("CableApcExtension", At(x, 0));
                SSpawnAtPosition("APCHyperCapacity", At(-2, 0));
                console = SSpawnAtPosition("ComputerPalletConsole", At(0, 0));
                pallet = SSpawnAtPosition("CargoPalletSell", At(1, 1));
                actor = SSpawnAtPosition("MobHuman", At(0, 1));
                card = SSpawnAtPosition("QuartermasterIDCard", At(0, 1));
                Assert.That(SEntMan.System<SharedHandsSystem>().TryPickupAnyHand(actor, card, animate: false), Is.True);
                previous = ServerSession!.AttachedEntity;
                Server.PlayerMan.SetAttachedEntity(ServerSession, actor);
                attached = true;
            });

            for (var tick = 0; tick < 40; tick++)
            {
                var powered = false;
                await Pair.RunTicksSync(8);
                await Server.WaitAssertion(() => powered = SComp<ApcPowerReceiverComponent>(console).Powered);
                if (powered)
                    break;
            }

            await Server.WaitAssertion(() =>
            {
                var stations = Server.System<ServerStationSystem>();
                Assert.That(stations.GetOwningStation(console), Is.EqualTo(station));
                Assert.That(stations.GetOwningStation(pallet), Is.EqualTo(station));
                Assert.That(SComp<ApcPowerReceiverComponent>(console).NeedsPower, Is.True);
                Assert.That(SComp<ApcPowerReceiverComponent>(console).Powered, Is.True);
                Assert.That(SComp<TransformComponent>(pallet).Anchored, Is.True);
                Assert.That(SComp<TransformComponent>(pallet).ParentUid, Is.EqualTo(map.Grid.Owner));
                Assert.That(SEntMan.HasComponent<CargoPalletComponent>(pallet), Is.True);
                Assert.That(SEntMan.System<AccessReaderSystem>().UserHasAccess(actor, "Cargo"), Is.True);
                Assert.That(SEntMan.System<SharedHandsSystem>().IsHolding(actor, card), Is.True);
                observer = SEntMan.System<RedtailCatfishSaleObserverSystem>();
                observer.Arm(station);
                Open();
                AssertAppraisal(0, 0);

                // Two separately sold whole physical entities. Neither is represented by a price table row.
                var candidate = SSpawnAtPosition(Candidate, At(1, 1));
                AssertWhole(candidate, Candidate);
                candidateWhole = SellExact([candidate]);
                var comparator = SSpawnAtPosition(Comparator, At(1, 1));
                AssertWhole(comparator, Comparator);
                comparatorWhole = SellExact([comparator]);
                Assert.That(candidateWhole, Is.EquivalentTo(comparatorWhole));
            });

            candidateCut = await CutAndSell(Candidate);
            comparatorCut = await CutAndSell(Comparator);
            await Server.WaitAssertion(() =>
            {
                Assert.That(candidateCut, Is.EquivalentTo(comparatorCut));
                // No new whole-to-processed margin over the actual existing comparator.
                foreach (var account in candidateWhole.Keys)
                    Assert.That(candidateCut[account] - candidateWhole[account],
                        Is.EqualTo(comparatorCut[account] - comparatorWhole[account]), account.Id);
                TestContext.WriteLine("Whole local bank deltas: " +
                    string.Join(", ", candidateWhole.Select(pair => $"{pair.Key.Id}={pair.Value}")));
                TestContext.WriteLine("Cut local bank deltas: " +
                    string.Join(", ", candidateCut.Select(pair => $"{pair.Key.Id}={pair.Value}")));
                Assert.That(observer!.Sales.Count, Is.EqualTo(4),
                    "Exactly two whole and two three-fillet transactions through the native sale handler.");
                Assert.That(observer.Sales.SelectMany(x => x).Distinct().Count(), Is.EqualTo(8));
                AssertAppraisal(0, 0);
            });
        }
        finally
        {
            await Server.WaitPost(() =>
            {
                observer?.Disarm();
                if (attached && ServerSession!.AttachedEntity == actor)
                    Server.PlayerMan.SetAttachedEntity(ServerSession, previous);
                if (station.IsValid() && !SEntMan.Deleted(station))
                    Server.System<ServerStationSystem>().DeleteStation(station);
            });
        }

        void AssertWhole(EntityUid item, string prototype)
        {
            Assert.That(SComp<MetaDataComponent>(item).EntityPrototype?.ID, Is.EqualTo(prototype));
            Assert.That(SEntMan.Deleted(item), Is.False);
            Assert.That(SComp<FishComponent>(item).FishDifficulty, Is.EqualTo(0.036f).Within(0.000001f));
            Assert.That(SComp<StaticPriceComponent>(item).Price, Is.EqualTo(245),
                "Existing local comparator value only, not a Wiki price conversion or margin premium.");
            Assert.That(SEntMan.HasComponent<OverrideSellComponent>(item), Is.False);
            Assert.That(Server.System<PricingSystem>().GetPrice(item), Is.EqualTo(245).Within(0.001));
        }

        void Open()
        {
            var ui = Server.System<SharedUserInterfaceSystem>();
            if (!ui.IsUiOpen(console, CargoPalletConsoleUiKey.Sale, actor))
                Assert.That(ui.TryOpenUi(console, CargoPalletConsoleUiKey.Sale, actor), Is.True);
        }

        void Send(BoundUserInterfaceMessage message)
        {
            message.Actor = actor;
            Server.System<SharedUserInterfaceSystem>().RaiseUiMessage(console, CargoPalletConsoleUiKey.Sale, message);
        }

        void AssertAppraisal(int count, int value)
        {
            Send(new CargoPalletAppraiseMessage());
            var ui = Server.System<SharedUserInterfaceSystem>();
            Assert.That(ui.TryGetUiState<CargoPalletConsoleInterfaceState>(console, CargoPalletConsoleUiKey.Sale, out var state), Is.True);
            Assert.That(state, Is.Not.Null);
            Assert.That(state!.Enabled, Is.True);
            Assert.That(state.Count, Is.EqualTo(count));
            Assert.That(state.Appraisal, Is.EqualTo(value));
        }

        Dictionary<ProtoId<CargoAccountPrototype>, int> ReadBank()
            => Server.System<CargoSystem>().GetAccounts(station).ToDictionary(x => x.Key, x => x.Value);

        Dictionary<ProtoId<CargoAccountPrototype>, int> SellExact(EntityUid[] items)
        {
            Assert.That(items.Distinct().Count(), Is.EqualTo(items.Length));
            Assert.That(items.All(item => !SEntMan.Deleted(item)), Is.True);
            Assert.That(items.All(item => !SEntMan.HasComponent<OverrideSellComponent>(item)), Is.True);
            var pricing = Server.System<PricingSystem>();
            var prices = items.Select(item => pricing.GetPrice(item)).ToArray();
            Assert.That(prices.All(value => value > 0), Is.True);
            AssertAppraisal(items.Length, (int) prices.Sum());
            var before = ReadBank();
            var cargo = Server.System<CargoSystem>();
            var distribution = cargo.CreateAccountDistribution((station, SComp<StationBankAccountComponent>(station)));
            var priorSaleCount = observer!.Sales.Count;
            Send(new CargoPalletSellMessage());
            Assert.That(observer.Sales.Count, Is.EqualTo(priorSaleCount + 1));
            Assert.That(observer.Sales.Last(), Is.EquivalentTo(items));
            Assert.That(items.All(item => SEntMan.Deleted(item)), Is.True);

            var after = ReadBank();
            Assert.That(after.Keys, Is.EquivalentTo(before.Keys));
            var delta = after.ToDictionary(x => x.Key, x => x.Value - before[x.Key]);
            foreach (var (account, gain) in delta)
            {
                var cut = distribution.GetValueOrDefault(account);
                // Current native handler rounds each item, then each account's distribution.
                var expected = prices.Sum(value => (int) Math.Round((int) Math.Round(value) * cut));
                Assert.That(gain, Is.EqualTo(expected), account.Id);
            }
            Assert.That(delta.Values.Sum(), Is.GreaterThan(0));
            AssertAppraisal(0, 0);
            Send(new CargoPalletSellMessage());
            Assert.That(observer.Sales.Count, Is.EqualTo(priorSaleCount + 1), "Empty replay may not produce a sale event.");
            Assert.That(ReadBank(), Is.EquivalentTo(after), "Empty replay may not grant any second credit.");
            return delta;
        }

        HashSet<EntityUid> FindFillets()
        {
            HashSet<EntityUid> result = [];
            var query = SEntMan.AllEntityQueryEnumerator<MetaDataComponent, TransformComponent>();
            while (query.MoveNext(out var uid, out var metadata, out var transform))
                if (metadata.EntityPrototype?.ID == "FoodMeatFish" && transform.MapUid == map.MapUid)
                    result.Add(uid);
            return result;
        }

        async Task<Dictionary<ProtoId<CargoAccountPrototype>, int>> CutAndSell(string prototype)
        {
            EntityUid whole = default, knife = default;
            HashSet<EntityUid> before = [];
            await Server.WaitAssertion(() =>
            {
                AssertAppraisal(0, 0);
                whole = SSpawnAtPosition(prototype, At(-1, 1));
                AssertWhole(whole, prototype);
                before = FindFillets();
                knife = SSpawnAtPosition("KitchenKnife", At(0, 1));
                var hands = SEntMan.System<SharedHandsSystem>();
                Assert.That(hands.TryPickupAnyHand(actor, knife, animate: false), Is.True);
                var knifeHand = hands.EnumerateHands(actor).Single(hand => hands.GetHeldItem(actor, hand) == knife);
                if (hands.GetActiveHand(actor) != knifeHand)
                    Assert.That(hands.TrySetActiveHand(actor, knifeHand), Is.True);
                Assert.That(hands.TryGetActiveItem(actor, out var active), Is.True);
                Assert.That(active, Is.EqualTo(knife));
                var interaction = SEntMan.System<SharedInteractionSystem>();
                Assert.That(interaction.InRangeUnobstructed(actor, whole), Is.True);
                // Run the same normal interaction dispatch as using a held kitchen knife on the fish.
                interaction.UserInteraction(actor, SComp<TransformComponent>(whole).Coordinates, whole);
            });

            var cut = false;
            for (var tick = 0; tick < Pair.SecondsToTicks(10); tick++)
            {
                await Pair.RunTicksSync(1);
                await Server.WaitAssertion(() => cut = SEntMan.Deleted(whole));
                if (cut)
                    break;
            }

            Dictionary<ProtoId<CargoAccountPrototype>, int> delta = [];
            await Server.WaitAssertion(() =>
            {
                Assert.That(cut, Is.True, "Native tool interaction must delete the original whole fish.");
                Assert.That(SEntMan.Deleted(whole), Is.True);
                var fillets = FindFillets().Except(before).ToArray();
                Assert.That(fillets.Length, Is.EqualTo(3));
                Assert.That(fillets, Does.Not.Contain(whole));
                var hands = SEntMan.System<SharedHandsSystem>();
                Assert.That(hands.TryDrop(actor, knife), Is.True);
                foreach (var fillet in fillets)
                {
                    Assert.That(SComp<MetaDataComponent>(fillet).EntityPrototype?.ID, Is.EqualTo("FoodMeatFish"));
                    Assert.That(SEntMan.Deleted(fillet), Is.False);
                    Assert.That(hands.TryPickupAnyHand(actor, fillet, animate: false), Is.True);
                    // Real pickup/drop into reach of the actual selling pallet; no clone/forced inventory.
                    Assert.That(hands.TryDrop(actor, fillet, At(1, 1)), Is.True);
                    Assert.That(hands.IsHolding(actor, fillet), Is.False);
                    Assert.That(SComp<TransformComponent>(fillet).GridUid, Is.EqualTo(map.Grid.Owner));
                }
                Assert.That(SEntMan.System<AccessReaderSystem>().UserHasAccess(actor, "Cargo"), Is.True);
                delta = SellExact(fillets);
                Assert.That(SEntMan.Deleted(whole), Is.True);
                Assert.That(FindFillets(), Is.EquivalentTo(before));
            });
            return delta;
        }
    }
}

/// <summary>
/// Observes the real Cargo event; no control of sale or mutation of the sold entity set.
/// </summary>
public sealed partial class RedtailCatfishSaleObserverSystem : EntitySystem
{
    private EntityUid? _station;
    public List<HashSet<EntityUid>> Sales { get; } = [];

    public override void Initialize()
    {
        SubscribeLocalEvent<EntitySoldEvent>(OnSold);
    }

    public void Arm(EntityUid station)
    {
        _station = station;
        Sales.Clear();
    }

    public void Disarm()
    {
        _station = null;
        Sales.Clear();
    }

    private void OnSold(ref EntitySoldEvent args)
    {
        if (_station == args.Station)
            Sales.Add(new HashSet<EntityUid>(args.Sold));
    }
}
