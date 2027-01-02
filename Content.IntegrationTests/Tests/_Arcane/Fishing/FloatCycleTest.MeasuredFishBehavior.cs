#nullable enable
using Content.Arcane.Shared.Fishing;
using Content.Goobstation.Shared.Fishing.Components;
using Content.Shared.EntityTable.EntitySelectors;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._Arcane.Fishing;

public sealed partial class FloatCycleTest
{
    [Test]
    public async Task MeasuredCrappieWaitsLongerBeforeTheSameStrikeWindow()
    {
        await Pair.CreateTestMap();
        try
        {
            await Arrange(longCast: true, rodPrototype: "ArcaneFishingRig");
            await Server.WaitAssertion(() =>
            {
                AssembleMeasuredFloat("ArcaneFishingTackleReelOpenSpin");
                SetMeasuredBehaviorTestFish("ArcaneFishWhiteCrappie");
                Cast(_target);
            });

            TimeSpan? settled = null;
            var sawBite = false;
            for (var i = 0; i < 300 && !sawBite; i++)
            {
                await Server.WaitAssertion(() =>
                {
                    var state = Cycle.GetState(_actor);
                    Assert.That(state, Is.Not.Null);
                    var current = state!.Value;
                    var timing = Server.ResolveDependency<IGameTiming>();
                    if (current.Phase == FloatPhase.Settled)
                        settled ??= timing.CurTime;
                    if (current.Phase != FloatPhase.Nibble)
                        return;

                    Assert.That(settled, Is.Not.Null);
                    var duration = current.NibbleStartedAt - settled!.Value;
                    Assert.That(duration.TotalSeconds, Is.GreaterThanOrEqualTo(0.69));
                    Assert.That(duration.TotalSeconds, Is.LessThanOrEqualTo(0.71 + timing.TickPeriod.TotalSeconds));
                    Assert.That(current.NibbleEndsAt - current.NibbleStartedAt, Is.EqualTo(FloatStrikeTiming.NibbleDuration));
                    sawBite = true;
                });
                if (!sawBite)
                    await Pair.RunTicksSync(1);
            }
            Assert.That(sawBite, Is.True);
        }
        finally
        {
            await Cleanup();
        }
    }

    [TestCase("ArcaneFishLargemouthBass", false)]
    [TestCase("ArcaneFishChainPickerel", true)]
    [TestCase("ArcaneFishGrassPickerel", true)]
    public async Task MeasuredSpeciesHaveDistinctInitialFightPressure(string fish, bool burst)
    {
        await Pair.CreateTestMap();
        try
        {
            await Arrange(longCast: true, rodPrototype: "ArcaneFishingRig");
            await Server.WaitAssertion(() =>
            {
                AssembleMeasuredFloat("ArcaneFishingTackleReelOpenSpin");
                SetMeasuredBehaviorTestFish(fish);
                Cast(_target);
            });
            await WaitFor(FloatPhase.Nibble);
            await WaitForStrikeWindow();

            float originalDemand = 0f, originalLine = 0f;
            EntityCoordinates originalLure = default;
            EntityUid lure = default;
            TimeSpan start = default;
            int ticks = 0;
            await Server.WaitAssertion(() =>
            {
                Assert.That(Hands.TryUseItemInHand(_actor), Is.True);
                var state = Cycle.GetState(_actor)!.Value;
                Assert.That(state.Phase, Is.EqualTo(FloatPhase.Strike));
                originalDemand = state.Tension;
                originalLine = state.ReelRemaining;
                lure = SComp<FishingRodComponent>(_rod).FishingLure!.Value;
                originalLure = SComp<TransformComponent>(lure).Coordinates;
                var timing = Server.ResolveDependency<IGameTiming>();
                start = timing.CurTime;
                ticks = (int) Math.Ceiling(0.16 / timing.TickPeriod.TotalSeconds);
            });
            await Pair.RunTicksSync(ticks);
            await Server.WaitAssertion(() =>
            {
                var state = Cycle.GetState(_actor)!.Value;
                var elapsed = (Server.ResolveDependency<IGameTiming>().CurTime - start).TotalSeconds;
                Assert.That(elapsed, Is.InRange(0.15, 0.25));
                Assert.That(state.Phase, Is.EqualTo(FloatPhase.Fight));
                // No input. Neutral trims .15/s; the first burst adds .18/s, steady .045/s.
                if (burst)
                    Assert.That(state.Tension, Is.GreaterThan(originalDemand + 0.002f));
                else
                    Assert.That(state.Tension, Is.LessThan(originalDemand - 0.010f));
                Assert.That(state.ReelRemaining, Is.EqualTo(originalLine).Within(0.001f));
                Assert.That(Rewards(), Is.Empty);
                if (fish == "ArcaneFishGrassPickerel")
                {
                    // A real selected Texas species with the existing measured rig. This
                    // adds pressure, not invented autonomous lure movement or early reward.
                    Assert.That(SComp<FishingRodComponent>(_rod).FishingLure, Is.EqualTo(lure));
                    Assert.That(SComp<TransformComponent>(lure).Coordinates, Is.EqualTo(originalLure));
                    var drag = Cycle.GetMeasuredDragState(_actor)!.Value;
                    Assert.That(drag.Click, Is.EqualTo(5));
                    Assert.That(drag.Load, Is.Not.Null);
                    var load = drag.Load!.Value;
                    Assert.That(load.Failure, Is.EqualTo(FishingRodFailure.None));
                    Assert.That(load.SpoolSlips, Is.False);
                    var demand = Cycle.GetMeasuredDemandState(_actor)!.Value;
                    Assert.That(demand.Difficulty, Is.EqualTo(0.031f));
                    Assert.That(demand.Scale, Is.EqualTo(1.30).Within(0.000001));
                    Assert.That(load.LoadKgf, Is.EqualTo(0.90 * state.Tension / 0.95 * 1.30).Within(0.001));
                    Assert.That(state.NibbleEndsAt - state.NibbleStartedAt, Is.EqualTo(FloatStrikeTiming.NibbleDuration));
                }
            });
        }
        finally
        {
            await Cleanup();
        }
    }

    private void SetMeasuredBehaviorTestFish(string fish)
    {
        // The real game still selects through the table and real settlement; make only this
        // fixture's exact target cell deterministic, without exposing the selected fish to clients.
        var grid = _target.EntityId;
        var gridComp = SComp<MapGridComponent>(grid);
        var map = Server.System<SharedMapSystem>();
        EntityUid? spot = null;
        foreach (var uid in map.GetAnchoredEntities(grid, gridComp, new Vector2i(12, 11)))
        {
            if (!SEntMan.HasComponent<FishingSpotComponent>(uid))
                continue;
            Assert.That(spot, Is.Null, "Only one native fishing profile may be anchored at the target.");
            spot = uid;
        }

        Assert.That(spot, Is.Not.Null);
        SComp<FishingSpotComponent>(spot!.Value).FishList = new EntSelector { Id = fish };
    }
}
