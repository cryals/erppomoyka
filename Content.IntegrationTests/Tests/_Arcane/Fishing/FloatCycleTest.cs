#nullable enable
using System.Linq;
using System.Numerics;
using Content.Arcane.Client.Fishing;
using Content.Arcane.Server.Fishing;
using Content.Arcane.Shared.Fishing;
using Content.Goobstation.Shared.Fishing.Components;
using Content.Goobstation.Shared.Fishing.Events;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Tests.Helpers;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Item;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Throwing;
using Content.Shared.Timing.Components;
using Content.Shared.Timing.Systems;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._Arcane.Fishing;

[TestOf(typeof(FloatCycleSystem))]
public sealed class FloatCycleTest : GameTest
{
    private sealed class CatchListener : TestListenerSystem<FishCaughtEvent>;

    [TestPrototypes]
    private const string Prototypes = """
- type: entity
  id: TestExternalFloatRod
  parent: FishingRod
  components:
  - type: FishingRod
    externalCycle: true

- type: entity
  id: TestExternalFloatWater
  parent: ArcaneLoneStarCoveFishingWater
  components:
  - type: FishingWaterProfile
    region: fishing-water-region-texas
    sector: fishing-water-sector-brushy-cove
    externalCycle: true
  - type: FishingSpot
    zoneWater: true
    fishList: !type:NestedSelector
      tableId: TestExternalFloatRewards
    fishDefaultTimer: 0.1
    fishTimerVariety: 0

- type: entity
  id: TestExternalFloatRareWater
  parent: TestExternalFloatWater
  components:
  - type: FishingSpot
    fishList: !type:NestedSelector
      tableId: TestExternalFloatRareReward

- type: entity
  id: TestExternalFloatRareFish
  parent: FishBass
  components:
  - type: FloatStrikeFish
    rarity: Rare

- type: entityTable
  id: TestExternalFloatRareReward
  table: !type:GroupSelector
    children:
    - id: TestExternalFloatRareFish

- type: entity
  id: TestExternalFloatBass
  parent: FishBass
  components:
  - type: TestListener

- type: entity
  id: TestExternalFloatCat
  parent: FishCat
  components:
  - type: TestListener

- type: entityTable
  id: TestExternalFloatRewards
  table: !type:GroupSelector
    children:
    - id: TestExternalFloatBass
    - id: TestExternalFloatCat
""";

    private MapId _domain;
    private EntityUid _actor;
    private EntityUid _rod;
    private EntityCoordinates _target;
    private EntityUid? _previousAttachment;

    [TestCase(false)]
    [TestCase(true)]
    public async Task SettledCastThenRodUseAwardsOneRealFish(bool longCast)
    {
        await Pair.CreateTestMap();
        try
        {
            await Arrange(longCast);
            var settledActor = Vector2.Zero;
            var settledDistance = 0f;
            uint nonce = 0;
            await Server.WaitAssertion(() =>
            {
                Cast(_target);
                var lure = SComp<FishingRodComponent>(_rod).FishingLure!.Value;
                Assert.That(SEntMan.HasComponent<ThrownItemComponent>(lure), Is.True);
                Assert.That(Cycle.GetState(_actor)?.Phase, Is.EqualTo(FloatPhase.Cast));
                nonce = Cycle.GetState(_actor)!.Value.Nonce;
                Assert.That(Cycle.TryIntent(_actor, nonce, FloatIntent.Strike), Is.False);
                Hands.TryUseItemInHand(_actor);
                Assert.That(Rewards(), Is.Empty);
            });

            await WaitFor(FloatPhase.Nibble);
            await Server.WaitAssertion(() =>
            {
                var lure = SComp<FishingRodComponent>(_rod).FishingLure!.Value;
                Assert.That(SEntMan.HasComponent<ThrownItemComponent>(lure), Is.False);
                Assert.That(SComp<FishingLureComponent>(lure).AttachedEntity, Is.Null);
                Assert.That(SEntMan.HasComponent<ItemComponent>(lure), Is.False);
                Assert.That(SEntMan.HasComponent<PullableComponent>(lure), Is.False);
                var transform = SEntMan.System<SharedTransformSystem>();
                settledActor = transform.GetWorldPosition(_actor);
                settledDistance = Vector2.Distance(settledActor, transform.GetWorldPosition(lure));
                if (longCast)
                    Assert.That(settledDistance, Is.GreaterThan(4f));

                Assert.That(Cycle.TryIntent(_actor, nonce, FloatIntent.Pull), Is.False);
                var state = Cycle.GetState(_actor)!.Value;
                var position = FloatStrikeTiming.Sample(Server.ResolveDependency<IGameTiming>().CurTime,
                    state.NibbleStartedAt, state.NibbleEndsAt).Position;
                Assert.That(FloatStrikeTiming.IsInside(position, state.StrikeZoneMin, state.StrikeZoneMax), Is.False);
                Assert.That(Hands.TryUseItemInHand(_actor), Is.True);
                Assert.That(Cycle.GetState(_actor)?.Phase, Is.EqualTo(FloatPhase.Nibble));
                Assert.That(Rewards(), Is.Empty);
            });
            await UseRodImmediatelyBeforeTargetEntry(returnPass: longCast);
            await Pair.RunTicksSync(1);
            await Server.WaitAssertion(() =>
            {
                var timing = Server.ResolveDependency<IGameTiming>();
                var state = Cycle.GetState(_actor)!.Value;
                var now = FloatStrikeTiming.Sample(timing.CurTime, state.NibbleStartedAt, state.NibbleEndsAt);
                Assert.That(now.MovingRight, Is.EqualTo(!longCast));
                Assert.That(FloatStrikeTiming.IsInside(now.Position, state.StrikeZoneMin, state.StrikeZoneMax), Is.True);
                var before = FloatStrikeTiming.Sample(timing.CurTime - timing.TickPeriod,
                    state.NibbleStartedAt, state.NibbleEndsAt);
                Assert.That(FloatStrikeTiming.IsInside(before.Position, state.StrikeZoneMin, state.StrikeZoneMax),
                    Is.False, "Must use the first valid tick of this pass.");
                Assert.That(Cycle.TryIntent(_actor, nonce, FloatIntent.Strike), Is.False);
                Assert.That(Hands.TryUseItemInHand(_actor), Is.True);
                Assert.That(Cycle.GetState(_actor)?.Phase, Is.EqualTo(FloatPhase.Strike));
                var tensionAfterStrike = Cycle.GetState(_actor)!.Value.Tension;
                Hands.TryUseItemInHand(_actor);
                Assert.That(Cycle.GetState(_actor)!.Value.Tension, Is.EqualTo(tensionAfterStrike));
                Assert.That(Cycle.TryIntent(_actor, nonce, FloatIntent.Pull), Is.True);
            });
            await Pair.RunTicksSync(16);

            var tension = 0f;
            await Server.WaitAssertion(() =>
            {
                var state = Cycle.GetState(_actor)!.Value;
                Assert.That(state.Phase, Is.EqualTo(FloatPhase.Fight));
                tension = state.Tension;
                Assert.That(Cycle.TryIntent(_actor, nonce, FloatIntent.Release), Is.True);
            });
            await Pair.RunTicksSync(12);
            await Server.WaitAssertion(() => Assert.That(Cycle.GetState(_actor)!.Value.Tension, Is.LessThan(tension)));

            var ready = false;
            for (var i = 0; i < 50 && !ready; i++)
            {
                await Server.WaitAssertion(() =>
                {
                    Assert.That(Cycle.GetState(_actor), Is.Not.Null);
                    var state = Cycle.GetState(_actor)!.Value;
                    ready = state.Phase == FloatPhase.Ready;
                    if (!ready)
                    {
                        var input = state.Tension >= 0.65f ? FloatIntent.Release : FloatIntent.Pull;
                        Assert.That(Cycle.TryIntent(_actor, nonce, input), Is.True);
                    }
                });
                if (!ready)
                    await Pair.RunTicksSync(10);
            }

            Assert.That(ready, Is.True);
            await Server.WaitAssertion(() =>
            {
                Assert.That(SEntMan.HasComponent<ActiveFishingRodComponent>(_rod), Is.False);
                Assert.That(SEntMan.HasComponent<ActiveFisherComponent>(_actor), Is.False);
                Assert.That(Rewards(), Is.Empty);

                var transform = SEntMan.System<SharedTransformSystem>();
                var readyLure = SComp<FishingRodComponent>(_rod).FishingLure!.Value;
                var readyActor = transform.GetWorldPosition(_actor);
                Assert.That(Vector2.Distance(readyActor, settledActor), Is.LessThan(0.1f));
                if (longCast)
                {
                    Assert.That(Vector2.Distance(readyActor, transform.GetWorldPosition(readyLure)), Is.LessThanOrEqualTo(3f),
                        "Reeling must move the real lure, not just an internal counter.");
                }

                Assert.That(Hands.TryUseItemInHand(_actor), Is.True);
                Assert.That(Cycle.GetState(_actor), Is.Null);
                var fish = Rewards().Single();
                var events = SEntMan.System<CatchListener>().GetEvents(fish).ToArray();
                Assert.That(events, Is.EqualTo(new[] { new FishCaughtEvent(fish, _actor) }));

                Hands.TryUseItemInHand(_actor);
                Assert.That(Rewards(), Has.Length.EqualTo(1));
                Assert.That(SEntMan.System<CatchListener>().Count(fish), Is.EqualTo(1));
            });
        }
        finally
        {
            await Cleanup();
        }
    }

    [Test]
    public async Task RejectedCastAndStaleOrForeignLureCannotAwardFish()
    {
        await Pair.CreateTestMap();
        try
        {
            await Arrange();
            uint staleNonce = 0;
            EntityUid oldLure = default;
            EntityUid replacement = default;
            await Server.WaitAssertion(() =>
            {
                var transform = SEntMan.System<SharedTransformSystem>();
                var original = SComp<TransformComponent>(_actor).Coordinates;
                transform.SetCoordinates(_actor, original.Offset(new Vector2(12f, 0f)));
                Cast(_target);
                Assert.That(Cycle.GetState(_actor), Is.Null, "The same-profile target is beyond the opt-in cast cap.");
                transform.SetCoordinates(_actor, original);
                Assert.That(SComp<FishingRodComponent>(_rod).BreakOnDistance, Is.EqualTo(8f));

                Cast(_target.Offset(new Vector2(0f, 1f)));
                Assert.That(Cycle.GetState(_actor), Is.Null, "Ordinary Texas water does not opt in.");
                Cast(TestMap!.GridCoords);
                Assert.That(Cycle.GetState(_actor), Is.Null, "The target is on another map.");
                Cast(_target);
                staleNonce = Cycle.GetState(_actor)!.Value.Nonce;
                oldLure = SComp<FishingRodComponent>(_rod).FishingLure!.Value;

                var cancel = new PullFishingLureActionEvent { Performer = _actor };
                SEntMan.EventBus.RaiseLocalEvent(_rod, cancel);
                Cast(_target);
                replacement = SComp<FishingRodComponent>(_rod).FishingLure!.Value;
                Assert.That(replacement, Is.Not.EqualTo(oldLure));
            });
            await Pair.RunTicksSync(10);
            await Server.WaitAssertion(() =>
            {
                Assert.That(SEntMan.EntityExists(oldLure), Is.False);
                Assert.That(SComp<FishingRodComponent>(_rod).FishingLure, Is.EqualTo(replacement));
                Assert.That(Cycle.TryIntent(_actor, staleNonce, FloatIntent.Strike), Is.False);
                SEntMan.System<SharedTransformSystem>().SetCoordinates(replacement, TestMap!.GridCoords);
            });
            await Pair.RunTicksSync(10);
            await Server.WaitAssertion(() =>
            {
                Assert.That(Cycle.GetState(_actor), Is.Null);
                Assert.That(SComp<FishingRodComponent>(_rod).FishingLure, Is.Null);
                Assert.That(Rewards(), Is.Empty);
                Cast(_target);
                Assert.That(Cycle.GetState(_actor), Is.Not.Null);
                Server.PlayerMan.SetAttachedEntity(ServerSession!, _previousAttachment);
                Server.PlayerMan.SetAttachedEntity(ServerSession!, _actor);
                Assert.That(Cycle.GetState(_actor), Is.Null, "Even a same-tick detach and reattach retires the cast.");

            });
            await Pair.RunTicksSync(10);
            await Server.WaitAssertion(() =>
            {
                Assert.That(Cycle.GetState(_actor), Is.Null);
                Assert.That(Rewards(), Is.Empty);
            });
        }
        finally
        {
            await Cleanup();
        }
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task SwitchedHandOrExpiredNibbleCancels(bool switchHand)
    {
        await Pair.CreateTestMap();
        try
        {
            await Arrange();
            uint nonce = 0;
            await Server.WaitAssertion(() =>
            {
                Cast(_target);
                nonce = Cycle.GetState(_actor)!.Value.Nonce;
            });
            await WaitFor(FloatPhase.Nibble);

            if (switchHand)
            {
                await Server.WaitAssertion(() =>
                {
                    Assert.That(Hands.TryGetEmptyHand(_actor, out var other), Is.True);
                    Assert.That(Hands.TrySetActiveHand(_actor, other), Is.True);
                    Assert.That(Hands.IsHolding(_actor, _rod), Is.True);
                    Assert.That(Cycle.TryIntent(_actor, nonce, FloatIntent.Strike), Is.False);
                });
            }

            // Advance the actual server clock beyond the bite window, not any internal session timer.
            await Pair.RunTicksSync((int) Math.Ceiling(FloatStrikeTiming.NibbleDuration.TotalSeconds /
                Server.ResolveDependency<IGameTiming>().TickPeriod.TotalSeconds) + 2);
            await Server.WaitAssertion(() =>
            {
                Assert.That(Cycle.GetState(_actor), Is.Null);
                Assert.That(Cycle.TryIntent(_actor, nonce, FloatIntent.Strike), Is.False);
                Assert.That(SComp<FishingRodComponent>(_rod).FishingLure, Is.Null);
                Hands.TryUseItemInHand(_actor);
                Assert.That(Rewards(), Is.Empty);
            });
            if (!switchHand)
            {
                await Client.WaitAssertion(() =>
                {
                    Assert.That(CEntMan.System<FloatCycleClientSystem>().LastOutcome, Is.EqualTo(FloatOutcome.MissedBite));
                });
            }
        }
        finally
        {
            await Cleanup();
        }
    }

    [Test]
    public async Task ObstructedWaterRouteCannotReelThroughAWall()
    {
        await Pair.CreateTestMap();
        try
        {
            await Arrange(longCast: true);
            await Server.WaitAssertion(() => Cast(_target));
            await WaitFor(FloatPhase.Nibble);
            await WaitForStrikeWindow();
            await Server.WaitAssertion(() =>
            {
                var state = Cycle.GetState(_actor)!.Value;
                SSpawnAtPosition("WallSolid", new EntityCoordinates(_target.EntityId, new Vector2(10.5f, 11.5f)));
                Hands.TryUseItemInHand(_actor);
                Assert.That(Cycle.GetState(_actor)?.Phase, Is.EqualTo(FloatPhase.Strike));
                Assert.That(Cycle.TryIntent(_actor, state.Nonce, FloatIntent.Pull), Is.True);
            });
            await Pair.RunTicksSync(16);
            await Server.WaitAssertion(() =>
            {
                Assert.That(Cycle.GetState(_actor), Is.Null);
                Assert.That(SComp<FishingRodComponent>(_rod).FishingLure, Is.Null);
                Hands.TryUseItemInHand(_actor);
                Assert.That(Rewards(), Is.Empty);
            });
        }
        finally
        {
            await Cleanup();
        }
    }

    [Test]
    public async Task NetworkStrikeCannotBypassTheHeldRodTimingGate()
    {
        await Pair.CreateTestMap();
        try
        {
            await Arrange();
            await Pair.RunTicksSync(12);
            await Server.WaitAssertion(() => Cast(_target));
            await WaitFor(FloatPhase.Nibble);
            await Pair.RunTicksSync(6);
            var first = await ReadClientBite();

            await Server.WaitAssertion(() =>
            {
                var cancel = new PullFishingLureActionEvent { Performer = _actor };
                SEntMan.EventBus.RaiseLocalEvent(_rod, cancel);
                Assert.That(Cycle.GetState(_actor), Is.Null);
            });

            await Pair.RunTicksSync(6);
            await Client.WaitAssertion(() =>
            {
                var system = CEntMan.System<FloatCycleClientSystem>();
                Assert.That(system.CurrentView, Is.Null);
                Assert.That(system.LastOutcome, Is.EqualTo(FloatOutcome.Cancelled));
            });

            await Server.WaitAssertion(() => Cast(_target));
            await WaitFor(FloatPhase.Nibble);
            await Pair.RunTicksSync(6);
            var second = await ReadClientBite();
            Assert.That(second, Is.Not.EqualTo(first));

            await Client.WaitPost(() => SendClientInput(first, FloatIntent.Strike));
            await Pair.RunTicksSync(6);
            await Server.WaitAssertion(() => Assert.That(Cycle.GetState(_actor)?.Phase, Is.EqualTo(FloatPhase.Nibble)));
            await WaitForStrikeWindow();
            await Client.WaitPost(() => SendClientInput(second, FloatIntent.Strike));
            await Pair.RunTicksSync(6);
            await Server.WaitAssertion(() =>
            {
                Assert.That(Cycle.GetState(_actor)?.Phase, Is.EqualTo(FloatPhase.Nibble));
                Hands.TryUseItemInHand(_actor);
            });
            await WaitFor(FloatPhase.Fight);

            // Two packets in the same rate window cannot move the float in the older direction.
            await Pair.RunTicksSync(16);
            var lineBefore = 0f;
            var tensionBefore = 0f;
            await Server.WaitAssertion(() =>
            {
                var state = Cycle.GetState(_actor)!.Value;
                lineBefore = state.ReelRemaining;
                tensionBefore = state.Tension;
            });
            await Client.WaitPost(() =>
            {
                SendClientInput(second, FloatIntent.Pull);
                SendClientInput(second, FloatIntent.Release);
            });
            await Pair.RunTicksSync(12);
            await Server.WaitAssertion(() =>
            {
                var state = Cycle.GetState(_actor)!.Value;
                Assert.That(state.ReelRemaining, Is.EqualTo(lineBefore));
                Assert.That(state.Tension, Is.LessThan(tensionBefore));
                Assert.That(Rewards(), Is.Empty);
            });
        }
        finally
        {
            await Cleanup();
        }
    }

    [TestCase(false, 5550)]
    [TestCase(true, 5250)]
    public async Task SelectedFishPaceIsAuthoritativeWithoutChangingTheTarget(bool rare, int expectedMilliseconds)
    {
        await Pair.CreateTestMap();
        try
        {
            await Arrange(rareReward: rare);
            await Server.WaitAssertion(() => Cast(_target));
            await WaitFor(FloatPhase.Nibble);
            var expected = TimeSpan.FromMilliseconds(expectedMilliseconds);
            await Server.WaitAssertion(() =>
            {
                var state = Cycle.GetState(_actor)!.Value;
                Assert.That(state.NibbleEndsAt - state.NibbleStartedAt, Is.EqualTo(expected));
                Assert.That(state.StrikeZoneMin, Is.EqualTo(0.325f));
                Assert.That(state.StrikeZoneMax, Is.EqualTo(0.675f));
            });

            await Pair.RunTicksSync(6);
            await ReadClientBite(expected);
            await WaitForStrikeWindow();
            await Server.WaitAssertion(() => Hands.TryUseItemInHand(_actor));
            await WaitFor(FloatPhase.Fight);
        }
        finally
        {
            await Cleanup();
        }
    }

    private async Task<uint> ReadClientBite(TimeSpan? expectedDuration = null)
    {
        uint nonce = 0;
        await Client.WaitAssertion(() =>
        {
            var view = CEntMan.System<FloatCycleClientSystem>().CurrentView;
            Assert.That(view, Is.Not.Null);
            Assert.That(view!.Phase, Is.EqualTo(FloatPhase.Nibble));
            Assert.That(view.TensionPercent, Is.EqualTo(35));
            Assert.That(view.DistanceTenths, Is.GreaterThan(0));
            Assert.That(view.NibbleEndsAt - view.NibbleStartedAt,
                Is.EqualTo(expectedDuration ?? FloatStrikeTiming.NibbleDuration));
            Assert.That(view.StrikeZoneMin, Is.LessThan(0.5f));
            Assert.That(view.StrikeZoneMax, Is.GreaterThan(0.5f));
            nonce = view.Nonce;
        });
        return nonce;
    }

    private void SendClientInput(uint nonce, FloatIntent intent)
    {
        CEntMan.EntityNetManager.SendSystemNetworkMessage(new FloatCycleInputEvent(nonce, intent));
    }

    private FloatCycleSystem Cycle => SEntMan.System<FloatCycleSystem>();
    private SharedHandsSystem Hands => SEntMan.System<SharedHandsSystem>();

    private Task Arrange(bool longCast = false, bool rareReward = false)
    {
        return Server.WaitAssertion(() =>
        {
            var maps = SEntMan.System<SharedMapSystem>();
            maps.CreateMap(out _domain, runMapInit: true);
            var loader = SEntMan.System<MapLoaderSystem>();
            var path = new ResPath("/Maps/_Arcane/Bitrun/fishing/lone-star-lake.yml");
            Assert.That(loader.TryLoadGrid(_domain, path, out var loadedGrid), Is.True);
            var grid = loadedGrid!.Value.Owner;
            _target = new EntityCoordinates(grid, new Vector2(longCast ? 12.5f : 8.5f, 11.5f));
            var gridComp = SComp<MapGridComponent>(grid);
            var last = longCast ? 12 : 8;
            for (var x = 8; x <= last; x++)
            {
                var existing = maps.GetAnchoredEntities(grid, gridComp, new Vector2i(x, 11));
                EntityUid? old = null;
                foreach (var candidate in existing)
                {
                    if (SEntMan.HasComponent<FishingSpotComponent>(candidate))
                        old = candidate;
                }
                Assert.That(old, Is.Not.Null);
                SEntMan.DeleteEntity(old!.Value);
                SSpawnAtPosition(rareReward ? "TestExternalFloatRareWater" : "TestExternalFloatWater",
                    new EntityCoordinates(grid, new Vector2(x + 0.5f, 11.5f)));
            }
            var origin = new EntityCoordinates(grid, new Vector2(longCast ? 7.5f : 10.5f, 11.5f));
            _actor = SSpawnAtPosition("MobHuman", origin);
            _rod = SSpawnAtPosition("TestExternalFloatRod", origin);
            _previousAttachment = ServerSession!.AttachedEntity;
            Server.PlayerMan.SetAttachedEntity(ServerSession, _actor);
            Assert.That(Hands.TryPickup(_actor, _rod, checkActionBlocker: false, animate: false), Is.True);
        });
    }

    private Task Cleanup()
    {
        return Server.WaitPost(() =>
        {
            if (_actor != default && ServerSession!.AttachedEntity == _actor)
                Server.PlayerMan.SetAttachedEntity(ServerSession, _previousAttachment);
            if (_domain != MapId.Nullspace)
                SEntMan.System<SharedMapSystem>().DeleteMap(_domain);
        });
    }

    private void Cast(EntityCoordinates target)
    {
        var action = new ThrowFishingLureActionEvent { Performer = _actor, Target = target };
        SEntMan.EventBus.RaiseLocalEvent(_rod, action);
    }

    private async Task UseRodImmediatelyBeforeTargetEntry(bool returnPass)
    {
        for (var i = 0; i < 80; i++)
        {
            var attempted = false;
            var advance = 1;
            await Server.WaitAssertion(() =>
            {
                var state = Cycle.GetState(_actor)!.Value;
                var timing = Server.ResolveDependency<IGameTiming>();
                Assert.That(state.Phase, Is.EqualTo(FloatPhase.Nibble));
                Assert.That(timing.CurTime, Is.LessThan(state.NibbleEndsAt));

                var now = FloatStrikeTiming.Sample(timing.CurTime, state.NibbleStartedAt, state.NibbleEndsAt);
                var next = FloatStrikeTiming.Sample(timing.CurTime + timing.TickPeriod,
                    state.NibbleStartedAt, state.NibbleEndsAt);
                if (now.MovingRight == returnPass ||
                    FloatStrikeTiming.IsInside(now.Position, state.StrikeZoneMin, state.StrikeZoneMax) ||
                    !FloatStrikeTiming.IsInside(next.Position, state.StrikeZoneMin, state.StrikeZoneMax))
                {
                    // Advance in wider steps only if the intended target entry is not in this span.
                    var later = FloatStrikeTiming.Sample(timing.CurTime + 8 * timing.TickPeriod,
                        state.NibbleStartedAt, state.NibbleEndsAt);
                    if (later.MovingRight == returnPass ||
                        !FloatStrikeTiming.IsInside(later.Position, state.StrikeZoneMin, state.StrikeZoneMax))
                    {
                        advance = 8;
                    }

                    return;
                }

                Assert.That(SEntMan.HasComponent<UseDelayComponent>(_rod), Is.True,
                    "Use the inherited rod cooldown, not a fixture without one.");
                Assert.That(Hands.TryUseItemInHand(_actor), Is.True);
                Assert.That(Cycle.GetState(_actor)?.Phase, Is.EqualTo(FloatPhase.Nibble));
                Assert.That(SEntMan.System<UseDelaySystem>().IsDelayed(_rod), Is.False,
                    "Out-of-target rod use must not consume the next valid tick.");
                attempted = true;
            });
            if (attempted)
                return;
            await Pair.RunTicksSync(advance);
        }

        Assert.Fail("Never reached the tick immediately before the requested target entry.");
    }

    private async Task WaitForStrikeWindow()
    {
        for (var i = 0; i < 16; i++)
        {
            var inside = false;
            await Server.WaitAssertion(() =>
            {
                var state = Cycle.GetState(_actor)!.Value;
                Assert.That(state.Phase, Is.EqualTo(FloatPhase.Nibble));
                var (position, _) = FloatStrikeTiming.Sample(Server.ResolveDependency<IGameTiming>().CurTime,
                    state.NibbleStartedAt, state.NibbleEndsAt);
                inside = FloatStrikeTiming.IsInside(position, state.StrikeZoneMin, state.StrikeZoneMax);
            });
            if (inside)
                return;
            await Pair.RunTicksSync(8);
        }

        Assert.Fail("Never entered the strike target.");
    }

    private async Task WaitFor(FloatPhase phase)
    {
        for (var i = 0; i < 30; i++)
        {
            var found = false;
            await Server.WaitAssertion(() =>
            {
                var state = Cycle.GetState(_actor);
                Assert.That(state, Is.Not.Null, "The cast must not abort before the expected phase.");
                found = state!.Value.Phase == phase;
            });
            if (found)
                return;
            await Pair.RunTicksSync(16);
        }

        Assert.Fail($"Never reached {phase}.");
    }

    private EntityUid[] Rewards()
    {
        var results = new System.Collections.Generic.List<EntityUid>();
        var entities = SEntMan.AllEntityQueryEnumerator<FishComponent, TestListenerComponent>();
        while (entities.MoveNext(out var uid, out _, out _))
            results.Add(uid);
        return results.ToArray();
    }
}
