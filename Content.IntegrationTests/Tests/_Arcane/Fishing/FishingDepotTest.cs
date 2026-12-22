using System.Linq;
using Content.Arcane.Server.Fishing.Logistics;
using Content.Arcane.Shared.Fishing;
using Content.Arcane.Shared.Fishing.Logistics;
using Content.Server.Power.EntitySystems;
using Content.Shared.DeviceLinking;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Stacks;
using Robust.Shared.Containers;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._Arcane.Fishing;

[TestOf(typeof(FishingDepotSystem))]
public sealed class FishingDepotTest : GameTest
{
    [TestPrototypes]
    private const string Fixtures = """
- type: entity
  id: TestFishingDepotBench
  parent: ArcaneFishingWorkbench
  components:
  - type: FishingDepotBench
  - type: DeviceLinkSource
    ports: [ FishingTackleDepotRequest ]
  - type: ContainerContainer
    containers:
      fishing-depot-output: !type:ContainerSlot

- type: entity
  id: TestFishingDepotPhysical
  parent: BaseMachine
  components:
  - type: Transform
    anchored: true
  - type: FishingTackleDepot
    capacity: 12
  - type: DeviceLinkSink
    ports: [ FishingTackleDepotStock ]
  - type: ContainerContainer
    containers:
      fishing-depot-rods: !type:Container
      fishing-depot-stock: !type:Container

- type: entity
  id: TestFishingDepotBait
  parent: BaseItem
  components:
  - type: FishingDepotIngredient
    kind: Bait
  - type: Stack
    stackType: TestFishingDepotBaitStack
    count: 4

- type: stack
  id: TestFishingDepotBaitStack
  name: test fishing depot bait
  icon: { sprite: /Textures/Objects/Materials/Sheets/metal.rsi, state: steel }
  spawn: TestFishingDepotBait
  maxCount: 10
""";

    private FishingDepotSystem Depot => SEntMan.System<FishingDepotSystem>();
    private SharedHandsSystem Hands => SEntMan.System<SharedHandsSystem>();
    private SharedContainerSystem Containers => SEntMan.System<SharedContainerSystem>();

    [Test]
    public async Task ReservesWithoutMovingThenRebuildsOneOwnedPhysicalRod()
    {
        var map = await CreateDepotTestMap();
        var second = await Server.AddDummySession();
        EntityUid actor = default, rival = default, bench = default, depot = default, rig = default, originalBlank = default, bait = default;
        EntityUid? previous = null;
        try
        {
            await Server.WaitAssertion(() =>
            {
                var origin = map.GridCoords;
                actor = SSpawnAtPosition("MobHuman", origin.Offset(-Vector2.UnitX));
                rival = SSpawnAtPosition("MobHuman", origin.Offset(Vector2.UnitY));
                bench = SSpawnAtPosition("TestFishingDepotBench", origin);
                depot = SSpawnAtPosition("TestFishingDepotPhysical", origin.Offset(-2 * Vector2.UnitX));
                AssertFixtureGrid(map, [bench, depot], [actor, rival]);
                previous = ServerSession!.AttachedEntity;
                Server.PlayerMan.SetAttachedEntity(ServerSession, actor);
                Server.PlayerMan.SetAttachedEntity(second, rival);
                SEntMan.System<PowerReceiverSystem>().SetNeedsPower(bench, false);
                Assert.That(Link(bench, depot), Is.True);

                rig = Held(actor, "ArcaneFishingRig");
                var offer = new InteractUsingEvent(actor, rig, depot, SComp<TransformComponent>(depot).Coordinates);
                SEntMan.EventBus.RaiseLocalEvent(depot, offer);
                Assert.That(offer.Handled, Is.True);
                Assert.That(Containers.GetContainer(depot, FishingDepotSystem.RodsContainer).Contains(rig), Is.True);

                var sheet = Held(actor, "SheetSteel1");
                Assert.That(Depot.TryDeposit(actor, depot, sheet), Is.EqualTo(FishingDepotResult.InvalidItem));
                Assert.That(Hands.TryDrop(actor, sheet), Is.True);
                bait = Deposit(actor, depot, "TestFishingDepotBait");
                originalBlank = Deposit(actor, depot, "ArcaneFishingBodyWood");
                Assert.That(originalBlank, Is.Not.EqualTo(bait));
                Deposit(actor, depot, "ArcaneFishingTackleReelOpenSpin");
                Deposit(actor, depot, "ArcaneFishingTackleLineMono");
                Deposit(actor, depot, "ArcaneFishingTackleHookBarbed");
                Deposit(actor, depot, "ArcaneFishingTackleFloatPear");
            });

            await Pair.RunTicksSync(16);
            await Server.WaitAssertion(() =>
            {
                var available = Depot.GetSnapshot(actor, bench);
                Assert.That(available.Status, Is.EqualTo(FishingDepotResult.Success));
                var baitRow = available.Inventory.Single(x => x.Kind == FishingDepotKind.Bait);
                Assert.That(baitRow.Item, Is.EqualTo(SEntMan.GetNetEntity(bait)));
                Assert.That(baitRow.Count, Is.EqualTo(4));
                Assert.That(Depot.Begin(actor, bench, rig, available.InventoryGeneration),
                    Is.EqualTo(FishingDepotResult.Success));

                var rivalView = Depot.GetSnapshot(rival, bench);
                Assert.That(rivalView.Inventory.Single(x => x.Item == SEntMan.GetNetEntity(rig)).Availability,
                    Is.EqualTo(FishingDepotAvailability.ReservedElsewhere));
                Assert.That(Depot.Begin(rival, bench, rig, rivalView.InventoryGeneration),
                    Is.EqualTo(FishingDepotResult.Reserved));

                var stock = Containers.GetContainer(depot, FishingDepotSystem.StockContainer);
                foreach (var part in stock.ContainedEntities.ToArray())
                {
                    var mine = Depot.GetSnapshot(actor, bench);
                    var row = mine.Inventory.Single(x => x.Item == SEntMan.GetNetEntity(part));
                    if (row.FitSlot is not { } slot)
                        continue;

                    Assert.That(Depot.Stage(actor, bench, mine.DraftId, mine.Revision, slot, part),
                        Is.EqualTo(FishingDepotResult.Success));
                    Assert.That(stock.Contains(part), Is.True, "Preview never moves an item.");
                    Assert.That(Depot.Stage(actor, bench, mine.DraftId, mine.Revision, slot, null),
                        Is.EqualTo(FishingDepotResult.Stale));
                }

                var completed = Depot.GetSnapshot(actor, bench);
                Assert.That(Depot.Commit(actor, bench, completed.DraftId, completed.Revision),
                    Is.EqualTo(FishingDepotResult.Success));
                Assert.That(stock.ContainedEntities, Is.EqualTo(new[] { bait }), "Bait remains the original entity.");
                Assert.That(SComp<StackComponent>(bait).Count, Is.EqualTo(4), "No debit during a rod rebuild.");

                // A finished item belongs to the output, not the current link or another user.
                Assert.That(Link(bench, depot), Is.True);
                Assert.That(Depot.Collect(rival, bench, rig), Is.EqualTo(FishingDepotResult.Unavailable));
                var blocker1 = Held(actor, "ArcaneFishingBodyWood");
                Held(actor, "ArcaneFishingTackleLineMono");
                Assert.That(Depot.Collect(actor, bench, rig), Is.EqualTo(FishingDepotResult.NoFreeHand));
                Assert.That(Containers.GetContainer(bench, FishingDepotSystem.OutputContainer).Contains(rig), Is.True);
                Assert.That(Hands.TryDrop(actor, blocker1), Is.True);
                Assert.That(Depot.Collect(actor, bench, rig), Is.EqualTo(FishingDepotResult.Success));
                Assert.That(Hands.IsHolding(actor, rig), Is.True);
                Assert.That(Depot.Collect(actor, bench, rig), Is.EqualTo(FishingDepotResult.Unavailable));

                // Rebuild the same rod a second time and return its actual previous blank to stock.
                Assert.That(Link(bench, depot), Is.True);
                Assert.That(Depot.TryDeposit(actor, depot, rig), Is.EqualTo(FishingDepotResult.Success));
                var telescopic = Deposit(actor, depot, "ArcaneFishingBodyFloatTele");
                var again = Depot.GetSnapshot(actor, bench);
                Assert.That(Depot.Begin(actor, bench, rig, again.InventoryGeneration), Is.EqualTo(FishingDepotResult.Success));
                again = Depot.GetSnapshot(actor, bench);
                Assert.That(Depot.Stage(actor, bench, again.DraftId, again.Revision, FishingRigSlot.Body, telescopic),
                    Is.EqualTo(FishingDepotResult.Success));
                Assert.That(Containers.GetContainer(rig, "fishing-body").Contains(originalBlank), Is.True);
                again = Depot.GetSnapshot(actor, bench);
                var veto = SEntMan.AddComponent<FishingDepotOutputProbeComponent>(bench);
                veto.Rig = rig;
                veto.ExpectedMounted = telescopic;
                veto.Deny = true;
                Assert.That(Depot.Commit(actor, bench, again.DraftId, again.Revision),
                    Is.EqualTo(FishingDepotResult.TransferFailed));
                Assert.That(veto.ObservedNewBlank, Is.True, "Veto must run after the physical replacement.");
                Assert.That(Containers.GetContainer(rig, "fishing-body").Contains(originalBlank), Is.True);
                Assert.That(stock.Contains(telescopic), Is.True);
                Assert.That(stock.Contains(originalBlank), Is.False);
                Assert.That(Containers.GetContainer(depot, FishingDepotSystem.RodsContainer).Contains(rig), Is.True);
                Assert.That(Containers.GetContainer(bench, FishingDepotSystem.OutputContainer).ContainedEntities, Is.Empty);

                veto.Deny = false;
                again = Depot.GetSnapshot(actor, bench);
                Assert.That(Depot.Begin(actor, bench, rig, again.InventoryGeneration), Is.EqualTo(FishingDepotResult.Success));
                again = Depot.GetSnapshot(actor, bench);
                Assert.That(Depot.Stage(actor, bench, again.DraftId, again.Revision, FishingRigSlot.Body, telescopic),
                    Is.EqualTo(FishingDepotResult.Success));
                again = Depot.GetSnapshot(actor, bench);
                Assert.That(Depot.Commit(actor, bench, again.DraftId, again.Revision), Is.EqualTo(FishingDepotResult.Success));
                Assert.That(Containers.GetContainer(rig, "fishing-body").Contains(telescopic), Is.True);
                Assert.That(stock.Contains(originalBlank), Is.True);
                Assert.That(stock.Contains(telescopic), Is.False);
                Assert.That(Containers.GetContainer(bench, FishingDepotSystem.OutputContainer).Contains(rig), Is.True);
            });
        }
        finally
        {
            await Server.WaitPost(() =>
            {
                if (ServerSession!.AttachedEntity == actor)
                    Server.PlayerMan.SetAttachedEntity(ServerSession, previous);
                if (second.AttachedEntity == rival)
                    Server.PlayerMan.SetAttachedEntity(second, null);
            });
        }
    }

    [Test]
    public async Task LinkOrActorLossNeverMovesTheDraftOrDebitsStock()
    {
        var map = await CreateDepotTestMap();
        EntityUid actor = default, bench = default, depot = default, rig = default, body = default;
        EntityUid? previous = null;
        try
        {
            await Server.WaitAssertion(() =>
            {
                var origin = map.GridCoords;
                actor = SSpawnAtPosition("MobHuman", origin.Offset(-Vector2.UnitX));
                bench = SSpawnAtPosition("TestFishingDepotBench", origin);
                depot = SSpawnAtPosition("TestFishingDepotPhysical", origin.Offset(-2 * Vector2.UnitX));
                AssertFixtureGrid(map, [bench, depot], [actor]);
                previous = ServerSession!.AttachedEntity;
                Server.PlayerMan.SetAttachedEntity(ServerSession, actor);
                SEntMan.System<PowerReceiverSystem>().SetNeedsPower(bench, false);
                Assert.That(Link(bench, depot), Is.True);
                rig = Deposit(actor, depot, "ArcaneFishingRig");
                body = Deposit(actor, depot, "ArcaneFishingBodyWood");
            });

            await Pair.RunTicksSync(16);
            await Server.WaitAssertion(() =>
            {
                var state = Depot.GetSnapshot(actor, bench);
                Assert.That(Depot.Begin(actor, bench, rig, state.InventoryGeneration),
                    Is.EqualTo(FishingDepotResult.Success));

                state = Depot.GetSnapshot(actor, bench);
                Assert.That(Depot.Stage(actor, bench, state.DraftId, state.Revision, FishingRigSlot.Body, body),
                    Is.EqualTo(FishingDepotResult.Success));
                state = Depot.GetSnapshot(actor, bench);
                Assert.That(Depot.Cancel(actor, bench, state.DraftId, state.Revision),
                    Is.EqualTo(FishingDepotResult.Success));

                state = Depot.GetSnapshot(actor, bench);
                Assert.That(Depot.Begin(actor, bench, rig, state.InventoryGeneration),
                    Is.EqualTo(FishingDepotResult.Success));
                state = Depot.GetSnapshot(actor, bench);
                Assert.That(Link(bench, depot), Is.True);
                Assert.That(Depot.Commit(actor, bench, state.DraftId, state.Revision),
                    Is.EqualTo(FishingDepotResult.Stale));

                Assert.That(Containers.GetContainer(depot, FishingDepotSystem.RodsContainer).Contains(rig), Is.True);
                Assert.That(Containers.GetContainer(depot, FishingDepotSystem.StockContainer).Contains(body), Is.True);
                Assert.That(Containers.GetContainer(rig, "fishing-body").ContainedEntities, Is.Empty);

                Assert.That(Link(bench, depot), Is.True);
                state = Depot.GetSnapshot(actor, bench);
                Assert.That(Depot.Begin(actor, bench, rig, state.InventoryGeneration),
                    Is.EqualTo(FishingDepotResult.Success));

                state = Depot.GetSnapshot(actor, bench);
                Server.PlayerMan.SetAttachedEntity(ServerSession!, previous);
                Server.PlayerMan.SetAttachedEntity(ServerSession!, actor);
                Assert.That(Depot.Commit(actor, bench, state.DraftId, state.Revision),
                    Is.EqualTo(FishingDepotResult.Stale));

                // Out-of-reach access should neither reveal the stock nor permit a new reservation.
                SEntMan.System<SharedTransformSystem>().SetCoordinates(actor, map.GridCoords.Offset(new Vector2(30, 0)));
                Assert.That(Depot.GetSnapshot(actor, bench).Inventory, Is.Empty);
                Assert.That(Depot.Begin(actor, bench, rig, state.InventoryGeneration),
                    Is.EqualTo(FishingDepotResult.Unavailable));

                SEntMan.System<SharedTransformSystem>().SetCoordinates(actor, map.GridCoords.Offset(-Vector2.UnitX));
                state = Depot.GetSnapshot(actor, bench);
                Assert.That(Depot.Begin(actor, bench, rig, state.InventoryGeneration),
                    Is.EqualTo(FishingDepotResult.Success));
                SEntMan.System<PowerReceiverSystem>().SetNeedsPower(bench, true);
            });
            await Pair.RunTicksSync(16);
            await Server.WaitAssertion(() =>
            {
                Assert.That(Depot.GetSnapshot(actor, bench).Status, Is.EqualTo(FishingDepotResult.Unavailable));
                Assert.That(Containers.GetContainer(depot, FishingDepotSystem.RodsContainer).Contains(rig), Is.True);
                Assert.That(Containers.GetContainer(depot, FishingDepotSystem.StockContainer).Contains(body), Is.True);
                SEntMan.System<PowerReceiverSystem>().SetNeedsPower(bench, false);
            });
            await Pair.RunTicksSync(16);
            await Server.WaitAssertion(() => Assert.That(Depot.GetSnapshot(actor, bench).DraftId, Is.Zero));
        }
        finally
        {
            await Server.WaitPost(() =>
            {
                if (ServerSession!.AttachedEntity == actor)
                    Server.PlayerMan.SetAttachedEntity(ServerSession, previous);
            });
        }
    }

    [Test]
    public async Task InventoryGenerationTracksOnlyTheChangedDepotAndRejectsRetargetedTokens()
    {
        var map = await CreateDepotTestMap();
        var second = await Server.AddDummySession();
        EntityUid actor = default, rival = default, bench = default, benchB = default, a = default, b = default;
        EntityUid rodA = default, rivalRodA = default, rodB = default, baitA = default;
        EntityUid? previous = null;
        try
        {
            await Server.WaitAssertion(() =>
            {
                var origin = map.GridCoords;
                actor = SSpawnAtPosition("MobHuman", origin.Offset(-Vector2.UnitX));
                rival = SSpawnAtPosition("MobHuman", origin.Offset(new Vector2(-1, 1)));
                bench = SSpawnAtPosition("TestFishingDepotBench", origin);
                a = SSpawnAtPosition("TestFishingDepotPhysical", origin.Offset(new Vector2(-2, 0)));
                b = SSpawnAtPosition("TestFishingDepotPhysical", origin.Offset(new Vector2(-2, 2)));
                benchB = SSpawnAtPosition("TestFishingDepotBench", origin.Offset(new Vector2(0, 2)));
                AssertFixtureGrid(map, [bench, benchB, a, b], [actor, rival]);
                previous = ServerSession!.AttachedEntity;
                Server.PlayerMan.SetAttachedEntity(ServerSession, actor);
                Server.PlayerMan.SetAttachedEntity(second, rival);
                SEntMan.System<PowerReceiverSystem>().SetNeedsPower(bench, false);
                SEntMan.System<PowerReceiverSystem>().SetNeedsPower(benchB, false);
                Assert.That(Link(bench, a), Is.True);
                rodA = Deposit(actor, a, "ArcaneFishingRig");
                rivalRodA = Deposit(actor, a, "ArcaneFishingRig");
                baitA = Deposit(actor, a, "TestFishingDepotBait");
            });

            await Pair.RunTicksSync(16);
            await Server.WaitAssertion(() =>
            {
                var firstA = Depot.GetSnapshot(actor, bench);
                Assert.That(firstA.Status, Is.EqualTo(FishingDepotResult.Success));
                Assert.That(firstA.InventoryGeneration, Is.Not.Zero);

                rodB = Deposit(rival, b, "ArcaneFishingRig");
                Assert.That(Depot.GetSnapshot(actor, bench).InventoryGeneration, Is.EqualTo(firstA.InventoryGeneration));
                Assert.That(Depot.Begin(actor, bench, rodA, firstA.InventoryGeneration), Is.EqualTo(FishingDepotResult.Success));
                var draftA = Depot.GetSnapshot(actor, bench);
                Assert.That(draftA.InventoryGeneration, Is.Not.EqualTo(firstA.InventoryGeneration));
                Assert.That(Depot.Cancel(actor, bench, draftA.DraftId, draftA.Revision), Is.EqualTo(FishingDepotResult.Success));
                var beforeReservation = Depot.GetSnapshot(actor, bench);
                Assert.That(beforeReservation.InventoryGeneration, Is.Not.EqualTo(draftA.InventoryGeneration));

                Assert.That(Depot.Begin(rival, bench, rivalRodA, beforeReservation.InventoryGeneration),
                    Is.EqualTo(FishingDepotResult.Success));
                Assert.That(Depot.Begin(actor, bench, rodA, beforeReservation.InventoryGeneration),
                    Is.EqualTo(FishingDepotResult.Stale));
                var rivalDraft = Depot.GetSnapshot(rival, bench);
                Assert.That(Depot.Cancel(rival, bench, rivalDraft.DraftId, rivalDraft.Revision),
                    Is.EqualTo(FishingDepotResult.Success));

                var beforeUidChange = Depot.GetSnapshot(actor, bench);
                Deposit(actor, a, "ArcaneFishingTackleReelOpenSpin");
                Assert.That(Depot.Begin(actor, bench, rodA, beforeUidChange.InventoryGeneration),
                    Is.EqualTo(FishingDepotResult.Stale));

                var beforeStackChange = Depot.GetSnapshot(actor, bench);
                var baitNet = SEntMan.GetNetEntity(baitA);
                Assert.That(beforeStackChange.Inventory.Single(x => x.Item == baitNet).Count, Is.EqualTo(4));
                SEntMan.System<SharedStackSystem>().SetCount((baitA, null), 3);
                var afterStackChange = Depot.GetSnapshot(actor, bench);
                Assert.That(afterStackChange.Inventory.Single(x => x.Item == baitNet).Count, Is.EqualTo(3));
                Assert.That(Depot.Begin(actor, bench, rodA, beforeStackChange.InventoryGeneration),
                    Is.EqualTo(FishingDepotResult.Stale));

                var beforeRetarget = Depot.GetSnapshot(actor, bench);
                Assert.That(Link(bench, a), Is.True);
                Assert.That(Link(bench, b), Is.True);
                var atB = Depot.GetSnapshot(actor, bench);
                Assert.That(atB.Status, Is.EqualTo(FishingDepotResult.Success));
                Assert.That(atB.Depot, Is.EqualTo(SEntMan.GetNetEntity(b)));
                Assert.That(atB.InventoryGeneration, Is.Not.Zero.And.Not.EqualTo(beforeRetarget.InventoryGeneration));
                Assert.That(Depot.Begin(actor, bench, rodB, beforeRetarget.InventoryGeneration),
                    Is.EqualTo(FishingDepotResult.Stale));
                Assert.That(Depot.Begin(actor, bench, rodB, atB.InventoryGeneration),
                    Is.EqualTo(FishingDepotResult.Success));
                var draftB = Depot.GetSnapshot(actor, bench);
                Assert.That(Depot.Cancel(actor, bench, draftB.DraftId, draftB.Revision),
                    Is.EqualTo(FishingDepotResult.Success));
                Assert.That(Link(bench, b), Is.True);
                Assert.That(Link(bench, a), Is.True);
                var backAtA = Depot.GetSnapshot(actor, bench);
                Assert.That(backAtA.Status, Is.EqualTo(FishingDepotResult.Success));
                Assert.That(backAtA.Depot, Is.EqualTo(SEntMan.GetNetEntity(a)));
                Assert.That(backAtA.InventoryGeneration, Is.Not.Zero.And.Not.EqualTo(beforeRetarget.InventoryGeneration));
                Assert.That(Depot.Begin(actor, bench, rodA, beforeRetarget.InventoryGeneration),
                    Is.EqualTo(FishingDepotResult.Stale));

                Assert.That(Link(benchB, b), Is.True);
                Assert.That(Depot.Begin(rival, bench, rivalRodA, backAtA.InventoryGeneration),
                    Is.EqualTo(FishingDepotResult.Success));
                var movedDraft = Depot.GetSnapshot(rival, bench);
                var rodsB = Containers.GetContainer(b, FishingDepotSystem.RodsContainer);
                Assert.That(Containers.Insert(rivalRodA, rodsB), Is.True);
                Assert.That(Containers.GetContainer(a, FishingDepotSystem.RodsContainer).Contains(rivalRodA), Is.False);
                var movedNet = SEntMan.GetNetEntity(rivalRodA);
                SEntMan.System<SharedTransformSystem>().SetCoordinates(actor, map.GridCoords.Offset(new Vector2(-1, 2)));
                var whileReservedAtB = Depot.GetSnapshot(actor, benchB);
                Assert.That(whileReservedAtB.Status, Is.EqualTo(FishingDepotResult.Success));
                Assert.That(whileReservedAtB.Depot, Is.EqualTo(SEntMan.GetNetEntity(b)));
                Assert.That(whileReservedAtB.Inventory.Single(x => x.Item == movedNet).Availability,
                    Is.EqualTo(FishingDepotAvailability.ReservedElsewhere));

                Assert.That(Depot.Cancel(rival, bench, movedDraft.DraftId, movedDraft.Revision),
                    Is.EqualTo(FishingDepotResult.Success));
                var releasedAtB = Depot.GetSnapshot(actor, benchB);
                Assert.That(releasedAtB.InventoryGeneration, Is.Not.EqualTo(whileReservedAtB.InventoryGeneration));
                Assert.That(releasedAtB.Inventory.Single(x => x.Item == movedNet).Availability,
                    Is.EqualTo(FishingDepotAvailability.Free));
                Assert.That(rodsB.Contains(rivalRodA), Is.True);
            });
        }
        finally
        {
            await Server.WaitPost(() =>
            {
                if (ServerSession!.AttachedEntity == actor)
                    Server.PlayerMan.SetAttachedEntity(ServerSession, previous);
                Server.PlayerMan.SetAttachedEntity(second, null);
            });
        }
    }

    private async Task<TestMapData> CreateDepotTestMap()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var plating = new Tile(Server.ResolveDependency<ITileDefinitionManager>()["Plating"].TileId);
            var tiles = new List<(Vector2i, Tile)>();
            for (var x = -3; x <= 2; x++)
            for (var y = -2; y <= 3; y++)
                tiles.Add((new Vector2i(x, y), plating));
            Server.System<SharedMapSystem>().SetTiles(map.Grid.Owner, map.Grid.Comp, tiles);
        });
        return map;
    }

    private void AssertFixtureGrid(TestMapData map, EntityUid[] fixtures, EntityUid[] actors)
    {
        foreach (var fixture in fixtures)
        {
            var xform = SComp<TransformComponent>(fixture);
            Assert.That(xform.Anchored, Is.True, $"Fixture {fixture} must be anchored");
            Assert.That(xform.GridUid, Is.EqualTo(map.Grid.Owner));
        }

        foreach (var actor in actors)
            Assert.That(SComp<TransformComponent>(actor).GridUid, Is.EqualTo(map.Grid.Owner));
    }

    private EntityUid Held(EntityUid actor, string prototype)
    {
        var item = SSpawnAtPosition(prototype, SComp<TransformComponent>(actor).Coordinates);
        Assert.That(Hands.TryPickupAnyHand(actor, item, animate: false), Is.True);
        return item;
    }

    private EntityUid Deposit(EntityUid actor, EntityUid storage, string prototype)
    {
        var item = Held(actor, prototype);
        Assert.That(Depot.TryDeposit(actor, storage, item), Is.EqualTo(FishingDepotResult.Success));
        return item;
    }

    private bool Link(EntityUid bench, EntityUid depot)
        => SEntMan.System<SharedDeviceLinkSystem>().ToggleLink(null, bench, depot,
            FishingDepotSystem.SourcePort, FishingDepotSystem.SinkPort);
}


[RegisterComponent]
public sealed partial class FishingDepotOutputProbeComponent : Component
{
    public EntityUid Rig;
    public EntityUid ExpectedMounted;
    public bool Deny;
    public bool ObservedNewBlank;
}

public sealed partial class FishingDepotOutputProbeSystem : EntitySystem
{
    [Dependency] private SharedContainerSystem _containers = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<FishingDepotOutputProbeComponent, ContainerIsInsertingAttemptEvent>(OnInsertAttempt);
    }

    private void OnInsertAttempt(
        Entity<FishingDepotOutputProbeComponent> probe, ref ContainerIsInsertingAttemptEvent args)
    {
        if (!probe.Comp.Deny || args.EntityUid != probe.Comp.Rig ||
            args.Container.ID != FishingDepotSystem.OutputContainer)
        {
            return;
        }

        probe.Comp.ObservedNewBlank = _containers.GetContainer(probe.Comp.Rig, "fishing-body")
            .Contains(probe.Comp.ExpectedMounted);
        args.Cancel();
    }
}
