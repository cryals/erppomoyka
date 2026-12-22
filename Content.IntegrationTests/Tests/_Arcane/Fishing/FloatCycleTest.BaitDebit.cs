#nullable enable
using Content.Arcane.Client.Fishing;
using Content.Arcane.Server.Fishing;
using Content.Arcane.Shared.Fishing;
using Content.Goobstation.Shared.Fishing.Components;
using Content.Goobstation.Shared.Fishing.Events;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Arcane.Fishing;

public sealed partial class FloatCycleTest
{
    [TestPrototypes]
    private const string BaitDebitPrototypes = """
- type: entity
  id: TestMeasuredBaitDebitWater
  parent: TestExternalFloatWater
  components:
  - type: FishingSpot
    zoneWater: true
    fishList: !type:NestedSelector
      tableId: TestExternalFloatRewards
    fishDefaultTimer: 2
    fishTimerVariety: 0
""";

    [TestCase("ArcaneFishingBaitBread")]
    [TestCase("ArcaneFishingBaitDough")]
    public async Task MeasuredBaitDebitsExactlyOnceOnFirstNibble(string baitPrototype)
    {
        await Pair.CreateTestMap();
        var first = EntityUid.Invalid;
        var reserve = EntityUid.Invalid;
        var hook = EntityUid.Invalid;
        ContainerSlot baitSlot = null!;
        ContainerSlot reserveSlot = null!;
        ContainerSlot terminal = null!;
        BaitDebitProbeComponent rigProbe = null!;
        BaitDebitProbeComponent firstProbe = null!;
        BaitDebitProbeComponent reserveProbe = null!;
        BaitDebitProbeComponent holderProbe = null!;
        uint cancelledNonce = 0;
        uint paidNonce = 0;

        void CheckBeforeDebit()
        {
            Assert.That(baitSlot.ContainedEntity, Is.EqualTo(first));
            Assert.That(terminal.ContainedEntity, Is.EqualTo(hook));
            Assert.That(rigProbe.Removals, Is.Zero);
            Assert.That(firstProbe.Terminations, Is.Zero);
            CheckReserve();
        }

        void CheckReserve()
        {
            Assert.That(reserveSlot.ContainedEntity, Is.EqualTo(reserve));
            Assert.That(holderProbe.Removals, Is.Zero);
            Assert.That(reserveProbe.Terminations, Is.Zero);
            Assert.That(SEntMan.Deleted(reserve), Is.False);
        }

        void CheckPaid()
        {
            Assert.That(baitSlot.ContainedEntity, Is.Null);
            Assert.That(terminal.ContainedEntity, Is.EqualTo(hook));
            Assert.That(rigProbe.Removals, Is.EqualTo(1));
            Assert.That(firstProbe.Terminations, Is.EqualTo(1));
            Assert.That(SEntMan.Deleted(first), Is.True);
            CheckReserve();
        }

        async Task AwaitPhase(FloatPhase phase, uint nonce)
        {
            for (var tick = 0; tick < 480; tick++)
            {
                var reached = false;
                await Server.WaitAssertion(() =>
                {
                    var state = Cycle.GetState(_actor);
                    Assert.That(state, Is.Not.Null, $"Cast {nonce} retired before {phase}.");
                    Assert.That(state!.Value.Nonce, Is.EqualTo(nonce));
                    reached = state.Value.Phase == phase;
                });
                if (reached)
                    return;
                await Pair.RunTicksSync(1);
            }
            Assert.Fail($"Cast {nonce} never reached {phase}.");
        }

        try
        {
            await Arrange(rodPrototype: "ArcaneFishingRig");
            await Server.WaitAssertion(() =>
            {
                var maps = SEntMan.System<SharedMapSystem>();
                var grid = _target.EntityId;
                EntityUid water = EntityUid.Invalid;
                foreach (var e in maps.GetAnchoredEntities(grid, SComp<MapGridComponent>(grid), new Vector2i(8, 11)))
                {
                    if (!SEntMan.HasComponent<FishingSpotComponent>(e))
                        continue;
                    Assert.That(water.IsValid(), Is.False, "Exactly one original water on the measured target.");
                    water = e;
                }
                Assert.That(water.IsValid(), Is.True);
                SEntMan.DeleteEntity(water);
                SSpawnAtPosition("TestMeasuredBaitDebitWater", _target);
                AssembleMeasuredFloat("ArcaneFishingTackleReelOpenSpin");

                var containers = SEntMan.System<SharedContainerSystem>();
                terminal = (ContainerSlot) containers.GetContainer(_rod, "fishing-terminal");
                Assert.That(terminal.ContainedEntity, Is.Not.Null);
                hook = terminal.ContainedEntity!.Value;
                Assert.That(SComp<MetaDataComponent>(hook).EntityPrototype?.ID, Is.EqualTo("ArcaneFishingTackleHookBarbed"));
                SEntMan.EnsureComponent<FishingBaitSlotComponent>(_rod);
                baitSlot = containers.EnsureContainer<ContainerSlot>(_rod, "fishing-bait");
                var origin = SComp<TransformComponent>(_actor).Coordinates;
                first = SSpawnAtPosition(baitPrototype, origin);
                reserve = SSpawnAtPosition(baitPrototype, origin);
                var holder = SSpawnAtPosition(null, origin);
                reserveSlot = containers.EnsureContainer<ContainerSlot>(holder, "test-bait-reserve");
                Assert.That(containers.Insert(first, baitSlot), Is.True);
                Assert.That(containers.Insert(reserve, reserveSlot), Is.True);
                rigProbe = SEntMan.EnsureComponent<BaitDebitProbeComponent>(_rod);
                rigProbe.RemovalSlot = baitSlot;
                rigProbe.RemovalItem = first;
                holderProbe = SEntMan.EnsureComponent<BaitDebitProbeComponent>(holder);
                holderProbe.RemovalSlot = reserveSlot;
                holderProbe.RemovalItem = reserve;
                firstProbe = SEntMan.EnsureComponent<BaitDebitProbeComponent>(first);
                reserveProbe = SEntMan.EnsureComponent<BaitDebitProbeComponent>(reserve);
                CheckBeforeDebit();
                Cast(_target);
                cancelledNonce = Cycle.GetState(_actor)!.Value.Nonce;
            });
            await AwaitPhase(FloatPhase.Settled, cancelledNonce);
            await Server.WaitAssertion(() =>
            {
                Assert.That(Cycle.GetState(_actor)?.Phase, Is.EqualTo(FloatPhase.Settled));
                CheckBeforeDebit();
                SEntMan.EventBus.RaiseLocalEvent(_rod, new PullFishingLureActionEvent { Performer = _actor });
                Assert.That(Cycle.GetState(_actor), Is.Null);
                Assert.That(SComp<FishingRodComponent>(_rod).FishingLure, Is.Null);
                CheckBeforeDebit();
                Assert.That(Rewards(), Is.Empty);
            });
            await Pair.RunTicksSync(6);
            await Server.WaitAssertion(() =>
            {
                CheckBeforeDebit();
                Cast(_target);
                paidNonce = Cycle.GetState(_actor)!.Value.Nonce;
                Assert.That(paidNonce, Is.Not.EqualTo(cancelledNonce));
            });
            await AwaitPhase(FloatPhase.Settled, paidNonce);
            await Server.WaitAssertion(() =>
            {
                Assert.That(Cycle.GetState(_actor)?.Phase, Is.EqualTo(FloatPhase.Settled));
                CheckBeforeDebit();
            });
            await AwaitPhase(FloatPhase.Nibble, paidNonce);
            await Server.WaitAssertion(CheckPaid);
            await Pair.RunTicksSync(6);
            await Client.WaitAssertion(() =>
            {
                var view = CEntMan.System<FloatCycleClientSystem>().CurrentView;
                Assert.That(view?.Nonce, Is.EqualTo(paidNonce));
                Assert.That(view?.Phase, Is.EqualTo(FloatPhase.Nibble));
            });
            for (var tick = 0; tick < 480; tick++)
            {
                var ended = false;
                await Server.WaitAssertion(() =>
                {
                    CheckPaid();
                    ended = Cycle.GetState(_actor) == null;
                });
                if (ended)
                    break;
                await Pair.RunTicksSync(1);
            }
            await Pair.RunTicksSync(6);
            await Server.WaitAssertion(() =>
            {
                Assert.That(Cycle.GetState(_actor), Is.Null);
                Assert.That(SComp<FishingRodComponent>(_rod).FishingLure, Is.Null);
                CheckPaid();
                Assert.That(Rewards(), Is.Empty);
            });
            await Client.WaitAssertion(() => Assert.That(CEntMan.System<FloatCycleClientSystem>().LastOutcome, Is.EqualTo(FloatOutcome.MissedBite)));
        }
        finally
        {
            await Cleanup();
        }
    }
}

[RegisterComponent]
public sealed partial class BaitDebitProbeComponent : Component
{
    public BaseContainer? RemovalSlot;
    public EntityUid RemovalItem;
    public int Removals;
    public int Terminations;
}

public sealed partial class BaitDebitProbeSystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<BaitDebitProbeComponent, EntRemovedFromContainerMessage>(OnRemoved);
        SubscribeLocalEvent<BaitDebitProbeComponent, EntityTerminatingEvent>(OnTerminating);
    }

    private static void OnRemoved(Entity<BaitDebitProbeComponent> probe, ref EntRemovedFromContainerMessage ev)
    {
        if (ReferenceEquals(probe.Comp.RemovalSlot, ev.Container) && probe.Comp.RemovalItem == ev.Entity)
            probe.Comp.Removals++;
    }

    private static void OnTerminating(Entity<BaitDebitProbeComponent> probe, ref EntityTerminatingEvent ev)
        => probe.Comp.Terminations++;
}
