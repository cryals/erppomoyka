#nullable enable
using System.Linq;
using System.Numerics;
using Content.Arcane.Client.Fishing;
using Content.Arcane.Server.Fishing;
using Content.Arcane.Shared.Fishing;
using Content.Goobstation.Shared.Fishing.Components;
using Content.Goobstation.Shared.Fishing.Events;
using Content.Shared.EntityTable.EntitySelectors;
using Content.Shared.Item;
using Content.Trauma.Common.Knowledge.Systems;
using Content.Trauma.Shared.Knowledge.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._Arcane.Fishing;

public sealed partial class FloatCycleTest
{
    [TestCase("ArcaneFishSmallmouthBuffalo", true)]
    [TestCase("ArcaneFishBlacktailShiner", true)]
    [TestCase("ArcaneFishSmallmouthBuffalo", false)]
    public async Task NativeBuffaloSustainedPressureOnlyChangesMeasuredFight(string selected, bool measured)
    {
        await Pair.CreateTestMap();
        try
        {
            await Arrange(longCast: true, rodPrototype: measured ? "ArcaneFishingRig" : "TestExternalFloatRod");
            var baseline = new HashSet<EntityUid>();
            var caughtEvents = SEntMan.System<MeasuredBurstCatchObserver>();
            var parts = new Dictionary<FishingRigSlot, EntityUid>();
            EntityUid lure = default;
            uint nonce = 0;
            float expectedWidth = 0;
            var actorPosition = Vector2.Zero;
            void AssertNoAward()
            {
                Assert.That(FishOnFixtureMap(), Is.EquivalentTo(baseline));
                Assert.That(caughtEvents.Events, Is.Empty);
            }
            await Server.WaitAssertion(() =>
            {
                if (measured)
                {
                    AssembleMeasuredFloat("ArcaneFishingTackleReelOpenSpin");
                    var rigs = SEntMan.System<FishingRigSystem>();
                    foreach (var slot in new[] { FishingRigSlot.Body, FishingRigSlot.Reel, FishingRigSlot.Line,
                                 FishingRigSlot.Terminal, FishingRigSlot.Float })
                    {
                        var uid = rigs.GetInstalledPart(_rod, slot);
                        Assert.That(uid, Is.Not.Null);
                        parts.Add(slot, uid!.Value);
                    }
                }
                var knowledge = SEntMan.System<SharedKnowledgeSystem>();
                var skill = !knowledge.SkillsEnabled || knowledge.GetContainer(_actor) == null
                    ? 0f
                    : Math.Clamp((CommonKnowledgeSystem.SkillMultiplier(
                        knowledge.GetKnowledgeLevel(_actor, "ThrowingKnowledge")) - 1f) * 2f, 0f, 1f);
                expectedWidth = 0.35f + 0.098f * skill;
                baseline = FishOnFixtureMap();
                caughtEvents.Arm(_actor);
                SetBuffaloFixtureFish(selected);
                actorPosition = SEntMan.System<SharedTransformSystem>().GetWorldPosition(_actor);
                Cast(_target);
                lure = SComp<FishingRodComponent>(_rod).FishingLure!.Value;
                nonce = Cycle.GetState(_actor)!.Value.Nonce;
            });
            await WaitFor(FloatPhase.Nibble);
            await Server.WaitAssertion(() =>
            {
                var state = Cycle.GetState(_actor)!.Value;
                Assert.That(state.NibbleEndsAt - state.NibbleStartedAt, Is.EqualTo(FloatStrikeTiming.NibbleDuration));
                Assert.That(state.StrikeZoneMax - state.StrikeZoneMin, Is.EqualTo(expectedWidth).Within(0.00001f));
                AssertNoAward();
            });
            await WaitForStrikeWindow();

            float strikeTension = 0, initialTension = 0, initialLine = 0;
            Vector2 initialPosition = default;
            TimeSpan start = default;
            uint startTick = 0;
            int ticks = 0;
            await Server.WaitAssertion(() =>
            {
                Assert.That(Hands.TryUseItemInHand(_actor), Is.True);
                var state = Cycle.GetState(_actor)!.Value;
                Assert.That(state.Phase, Is.EqualTo(FloatPhase.Strike));
                Assert.That(state.Nonce, Is.EqualTo(nonce));
                strikeTension = state.Tension;
                initialLine = state.ReelRemaining;
                initialPosition = SEntMan.System<SharedTransformSystem>().GetWorldPosition(lure);
                AssertNoAward();
            });

            // The first native tick transitions Strike to Fight at the strike's
            // LastStep (zero elapsed pressure). Sample both endpoints only after
            // established Fight updates, so the integration clock's next tick
            // cannot be mistaken for an already processed pressure interval.
            await Pair.RunTicksSync(2);
            await Server.WaitAssertion(() =>
            {
                var state = Cycle.GetState(_actor)!.Value;
                Assert.That(state.Phase, Is.EqualTo(FloatPhase.Fight));
                Assert.That(state.Nonce, Is.EqualTo(nonce));
                Assert.That(SComp<FishingRodComponent>(_rod).FishingLure, Is.EqualTo(lure));
                Assert.That(state.Tension, Is.LessThan(strikeTension));
                Assert.That(state.ReelRemaining, Is.EqualTo(initialLine).Within(0.001f));
                Assert.That(SEntMan.System<SharedTransformSystem>().GetWorldPosition(lure), Is.EqualTo(initialPosition));
                AssertNoAward();
                initialTension = state.Tension;
                var timing = Server.ResolveDependency<IGameTiming>();
                start = timing.CurTime;
                startTick = timing.CurTick.Value;
                ticks = (int) Math.Ceiling(0.20 / timing.TickPeriod.TotalSeconds);
            });
            await Pair.RunTicksSync(ticks);
            await Server.WaitAssertion(() =>
            {
                var state = Cycle.GetState(_actor)!.Value;
                var timing = Server.ResolveDependency<IGameTiming>();
                Assert.That(timing.CurTick.Value - startTick, Is.EqualTo((uint) ticks));
                var interval = timing.CurTime - start;
                Assert.That(interval, Is.EqualTo(TimeSpan.FromTicks(timing.TickPeriod.Ticks * ticks)));
                var elapsed = (float) interval.TotalSeconds;
                Assert.That(state.Phase, Is.EqualTo(FloatPhase.Fight));
                Assert.That(state.Nonce, Is.EqualTo(nonce));
                Assert.That(SComp<FishingRodComponent>(_rod).FishingLure, Is.EqualTo(lure));
                Assert.That(elapsed, Is.InRange(0.19f, 0.25f));
                // No weather authority in this direct private fixture. The steady fish
                // adds .045/s; the measured default and abstract Buffalo keep -.15/s.
                var expectedRate = selected == "ArcaneFishSmallmouthBuffalo" && measured ? -0.105f : -0.15f;
                Assert.That(state.Tension, Is.EqualTo(initialTension + expectedRate * elapsed).Within(0.002f));
                Assert.That(state.ReelRemaining, Is.EqualTo(initialLine).Within(0.001f));
                Assert.That(SEntMan.System<SharedTransformSystem>().GetWorldPosition(lure), Is.EqualTo(initialPosition));
                if (measured)
                {
                    var drag = Cycle.GetMeasuredDragState(_actor)!.Value;
                    Assert.That(drag.Click, Is.EqualTo(5));
                    Assert.That(drag.Load!.Value.Failure, Is.EqualTo(FishingRodFailure.None));
                    Assert.That(drag.Load.Value.SpoolSlips, Is.False);
                    // Same normalized pressure and same gear. The authored strong
                    // Buffalo now demands more force; the small shiner stays calibrated.
                    var scale = selected == "ArcaneFishSmallmouthBuffalo" ? 1.60 : 1.0;
                    var demand = Cycle.GetMeasuredDemandState(_actor)!.Value;
                    Assert.That(demand.Scale, Is.EqualTo(scale).Within(0.000001));
                    Assert.That(drag.Load.Value.LoadKgf, Is.EqualTo(0.90 * state.Tension / 0.95 * scale).Within(0.001));
                }
                else
                    Assert.That(Cycle.GetMeasuredDragState(_actor), Is.Null);
                AssertNoAward();
            });

            // Baseline measured fish proves the unchanged default pressure, not a second award.
            if (selected == "ArcaneFishBlacktailShiner")
                return;

            if (measured)
            {
                // Reach actual clutch slip on this same Buffalo, using owner
                // network direction messages. No added load, position or timer.
                var slipping = false;
                for (var i = 0; i < 12 && !slipping; i++)
                {
                    await Client.WaitPost(() => SendClientInput(nonce, FloatIntent.Pull));
                    await Pair.RunTicksSync(Pair.SecondsToTicks(0.25f));
                    await Server.WaitAssertion(() =>
                    {
                        Assert.That(Cycle.GetState(_actor)?.Phase, Is.EqualTo(FloatPhase.Fight));
                        var drag = Cycle.GetMeasuredDragState(_actor)!.Value;
                        Assert.That(drag.Click, Is.EqualTo(5));
                        Assert.That(drag.Load!.Value.Failure, Is.EqualTo(FishingRodFailure.None));
                        slipping = drag.Load.Value.SpoolSlips;
                        AssertNoAward();
                    });
                }
                Assert.That(slipping, Is.True);

                float slipLine = 0, slipTension = 0;
                TimeSpan slipStart = default;
                uint slipStartTick = 0;
                Vector2 slipPosition = default;
                await Server.WaitAssertion(() =>
                {
                    var transforms = SEntMan.System<SharedTransformSystem>();
                    var state = Cycle.GetState(_actor)!.Value;
                    slipLine = state.ReelRemaining;
                    slipTension = state.Tension;
                    slipPosition = transforms.GetWorldPosition(lure);
                    slipStart = SGameTiming.CurTime;
                    slipStartTick = SGameTiming.CurTick.Value;
                    Assert.That(state.Phase, Is.EqualTo(FloatPhase.Fight));
                    Assert.That(state.Nonce, Is.EqualTo(nonce));
                    Assert.That(Cycle.GetMeasuredDragState(_actor)?.Load?.LoadKgf, Is.EqualTo(0.78125).Within(0.001));
                    Assert.That(slipTension, Is.LessThan(1.1f));
                });
                // Last pull's 600ms lease remains valid after the 250ms
                // cadence. A sustained fish must not gain the Burst side-run.
                await Pair.RunTicksSync(2);
                await Server.WaitAssertion(() =>
                {
                    var transforms = SEntMan.System<SharedTransformSystem>();
                    var state = Cycle.GetState(_actor)!.Value;
                    Assert.That(state.Phase, Is.EqualTo(FloatPhase.Fight));
                    Assert.That(state.Nonce, Is.EqualTo(nonce));
                    Assert.That(SGameTiming.CurTick.Value - slipStartTick, Is.EqualTo(2u));
                    var interval = SGameTiming.CurTime - slipStart;
                    Assert.That(interval, Is.EqualTo(TimeSpan.FromTicks(SGameTiming.TickPeriod.Ticks * 2)));
                    var elapsed = (float) interval.TotalSeconds;
                    Assert.That(Cycle.GetMeasuredDragState(_actor)?.Load?.SpoolSlips, Is.True);
                    Assert.That(state.Tension, Is.EqualTo(slipTension + 0.425f * elapsed).Within(0.002f));
                    Assert.That(state.ReelRemaining, Is.EqualTo(slipLine).Within(0.0001f));
                    Assert.That(transforms.GetWorldPosition(lure), Is.EqualTo(slipPosition));
                    AssertNoAward();
                });

                // An explicit easing motion must instead take a real radial
                // length of line. Sample each accepted simulation tick, not an
                // aggregate across a network reversal that can mask movement.
                await Client.WaitPost(() => SendClientInput(nonce, FloatIntent.Release));
                var released = false;
                for (var i = 0; i < Pair.SecondsToTicks(0.5f) && !released; i++)
                {
                    await Pair.RunTicksSync(1);
                    await Server.WaitAssertion(() =>
                    {
                        var transforms = SEntMan.System<SharedTransformSystem>();
                        var state = Cycle.GetState(_actor)!.Value;
                        Assert.That(state.Phase, Is.EqualTo(FloatPhase.Fight));
                        Assert.That(state.Nonce, Is.EqualTo(nonce));
                        Assert.That(Cycle.GetMeasuredDragState(_actor)?.Load?.Failure, Is.EqualTo(FishingRodFailure.None));
                        Assert.That(Vector2.Distance(transforms.GetWorldPosition(_actor), actorPosition), Is.LessThan(0.001f));
                        var actual = transforms.GetWorldPosition(lure);
                        var paid = state.ReelRemaining - slipLine;
                        if (paid <= 0.0001f)
                        {
                            Assert.That(actual, Is.EqualTo(slipPosition));
                            AssertNoAward();
                            return;
                        }
                        var elapsed = (float) SGameTiming.TickPeriod.TotalSeconds;
                        var radial = Vector2.Normalize(slipPosition - actorPosition);
                        var displacement = actual - slipPosition;
                        var transverse = Math.Abs(displacement.X * radial.Y - displacement.Y * radial.X);
                        var payout = Vector2.Distance(actual, actorPosition) - Vector2.Distance(slipPosition, actorPosition);
                        Assert.That(transverse, Is.LessThan(0.0001f));
                        Assert.That(payout, Is.Positive);
                        Assert.That(paid, Is.EqualTo(payout).Within(0.001f));
                        Assert.That(displacement.Length(), Is.EqualTo(0.15f * elapsed).Within(0.001f));
                        AssertNoAward();
                        released = true;
                        TestContext.Progress.WriteLine($"Buffalo clutch slip: stable position and line under pull; explicit release moved {payout:F4} tiles with equal paid line.");
                    });
                }
                Assert.That(released, Is.True, "Actual explicit release must allow radial physical payout on open water.");
                // Let the same direction lease be safely superseded at the
                // regular cadence before reeling this original fish to shore.
                await Pair.RunTicksSync(Pair.SecondsToTicks(0.20f));
            }

            var ready = false;
            var pulls = 0;
            var releases = 0;
            for (var i = 0; i < 78 && !ready; i++)
            {
                var intent = FloatIntent.Neutral;
                await Server.WaitAssertion(() =>
                {
                    var state = Cycle.GetState(_actor);
                    Assert.That(state, Is.Not.Null);
                    Assert.That(state!.Value.Nonce, Is.EqualTo(nonce));
                    Assert.That(SComp<FishingRodComponent>(_rod).FishingLure, Is.EqualTo(lure));
                    AssertNoAward();
                    ready = state.Value.Phase == FloatPhase.Ready;
                    if (ready)
                        return;
                    Assert.That(state.Value.Phase, Is.EqualTo(FloatPhase.Fight));
                    if (measured)
                    {
                        var drag = Cycle.GetMeasuredDragState(_actor)!.Value;
                        Assert.That(drag.Click, Is.EqualTo(5));
                        Assert.That(drag.Load!.Value.Failure, Is.EqualTo(FishingRodFailure.None));
                    }
                    // The real load bar, rather than a hidden normalized demand,
                    // directs measured easing. Keep the old 0.65 calibration for small fish.
                    var ease = measured
                        ? Cycle.GetMeasuredDragState(_actor)!.Value.Load!.Value.LoadKgf >= 0.90 * 0.65 / 0.95
                        : state.Value.Tension >= 0.65f;
                    intent = ease ? FloatIntent.Release : FloatIntent.Pull;
                    if (intent == FloatIntent.Pull)
                        pulls++;
                    else
                        releases++;
                });
                if (ready)
                    break;
                await Client.WaitPost(() => SendClientInput(nonce, intent));
                await Pair.RunTicksSync(Pair.SecondsToTicks(0.25f));
            }
            Assert.That(ready, Is.True);
            Assert.That(pulls, Is.Positive);
            Assert.That(releases, Is.Positive);
            await Pair.RunTicksSync(6);
            await Client.WaitAssertion(() =>
            {
                var view = CEntMan.System<FloatCycleClientSystem>().CurrentView;
                Assert.That(view?.Nonce, Is.EqualTo(nonce));
                Assert.That(view?.Phase, Is.EqualTo(FloatPhase.Ready));
            });
            EntityUid award = default;
            await Server.WaitAssertion(() =>
            {
                AssertNoAward();
                var transforms = SEntMan.System<SharedTransformSystem>();
                Assert.That(Vector2.Distance(transforms.GetWorldPosition(_actor), actorPosition), Is.LessThan(0.1f));
                Assert.That(Vector2.Distance(transforms.GetWorldPosition(_actor), transforms.GetWorldPosition(lure)),
                    Is.LessThanOrEqualTo(3f));
                Assert.That(Hands.TryUseItemInHand(_actor), Is.True);
                Assert.That(Cycle.GetState(_actor), Is.Null);
                var newFish = FishOnFixtureMap();
                newFish.ExceptWith(baseline);
                Assert.That(newFish, Has.Count.EqualTo(1));
                award = newFish.Single();
                Assert.That(SComp<MetaDataComponent>(award).EntityPrototype?.ID, Is.EqualTo(selected));
                Assert.That(SEntMan.HasComponent<ItemComponent>(award), Is.True);
                Assert.That(caughtEvents.Events, Is.EqualTo(new[] { new FishCaughtEvent(award, _actor) }));
                foreach (var (slot, uid) in parts)
                    Assert.That(SEntMan.System<FishingRigSystem>().GetInstalledPart(_rod, slot), Is.EqualTo(uid));
                Hands.TryUseItemInHand(_actor);
                Assert.That(Cycle.TryIntent(_actor, nonce, FloatIntent.Pull), Is.False);
            });
            await Pair.RunTicksSync(12);
            await Client.WaitAssertion(() =>
            {
                var view = CEntMan.System<FloatCycleClientSystem>();
                Assert.That(view.CurrentView, Is.Null);
                Assert.That(view.LastOutcome, Is.EqualTo(FloatOutcome.Landed));
            });
            await Server.WaitAssertion(() =>
            {
                var newFish = FishOnFixtureMap();
                newFish.ExceptWith(baseline);
                Assert.That(newFish, Is.EquivalentTo(new[] { award }));
                Assert.That(caughtEvents.Events, Is.EqualTo(new[] { new FishCaughtEvent(award, _actor) }));
                Assert.That(SEntMan.Deleted(lure), Is.True);
                Assert.That(SComp<FishingRodComponent>(_rod).FishingLure, Is.Null);
            });
        }
        finally
        {
            await Cleanup();
        }
    }

    [Test]
    public async Task NativeLegacyBuffaloUsesOriginalResistanceAndLandsOneFish()
    {
        const string selected = "ArcaneFishSmallmouthBuffalo";
        await Pair.CreateTestMap();
        try
        {
            await Arrange(longCast: true, rodPrototype: "FishingRod");
            var caughtEvents = SEntMan.System<MeasuredBurstCatchObserver>();
            var baseline = new HashSet<EntityUid>();
            var cadence = Pair.SecondsToTicks(0.095f);
            EntityUid lure = default;
            await Server.WaitAssertion(() =>
            {
                Assert.That(SComp<FishingRodComponent>(_rod).ExternalCycle, Is.False);
                Assert.That(cadence * SGameTiming.TickPeriod.TotalSeconds, Is.InRange(0.095, 0.105));
                baseline = FishOnFixtureMap();
                caughtEvents.Arm(_actor);
                SetBuffaloFixtureFish(selected);
                Cast(_target);
                lure = SComp<FishingRodComponent>(_rod).FishingLure!.Value;
            });
            var started = false;
            for (var elapsed = 0; elapsed < Pair.SecondsToTicks(45) && !started; elapsed += cadence)
            {
                await Pair.RunTicksSync(cadence);
                await Server.WaitAssertion(() =>
                {
                    Assert.That(SComp<FishingRodComponent>(_rod).FishingLure, Is.EqualTo(lure));
                    started = SEntMan.HasComponent<ActiveFisherComponent>(_actor);
                });
            }
            Assert.That(started, Is.True);
            await Server.WaitAssertion(() =>
            {
                var active = SComp<ActiveFishingRodComponent>(_rod);
                Assert.That(active.Fish?.Id, Is.EqualTo(selected));
                Assert.That(active.FishDifficulty, Is.EqualTo(0.036f));
                Assert.That(Cycle.GetState(_actor), Is.Null);
                Assert.That(caughtEvents.Events, Is.Empty);
            });
            var finished = false;
            var pulses = 0;
            for (var elapsed = 0; elapsed < Pair.SecondsToTicks(20) && !finished; elapsed += cadence)
            {
                await Server.WaitAssertion(() =>
                {
                    if (!SEntMan.TryGetComponent<ActiveFisherComponent>(_actor, out var active))
                    {
                        finished = true;
                        return;
                    }
                    var before = active.TotalProgress;
                    Assert.That(Hands.TryUseItemInHand(_actor), Is.True);
                    Assert.That(active.TotalProgress, Is.GreaterThan(before));
                    pulses++;
                });
                if (!finished)
                    await Pair.RunTicksSync(cadence);
            }
            Assert.That(finished, Is.True);
            Assert.That(pulses, Is.Positive);
            await Server.WaitAssertion(() =>
            {
                var newFish = FishOnFixtureMap();
                newFish.ExceptWith(baseline);
                Assert.That(newFish, Has.Count.EqualTo(1));
                var award = newFish.Single();
                Assert.That(SComp<MetaDataComponent>(award).EntityPrototype?.ID, Is.EqualTo(selected));
                Assert.That(caughtEvents.Events, Is.EqualTo(new[] { new FishCaughtEvent(award, _actor) }));
                Assert.That(Cycle.GetState(_actor), Is.Null);
            });
        }
        finally
        {
            await Cleanup();
        }
    }

    private void SetBuffaloFixtureFish(string selected)
    {
        // Only the isolated fixture's actual lane is made deterministic. Production
        // Dam/Cove tables, their timing and weights are not touched.
        var grid = _target.EntityId;
        var gridComp = SComp<MapGridComponent>(grid);
        var map = Server.System<SharedMapSystem>();
        for (var x = 8; x <= 12; x++)
        {
            var count = 0;
            foreach (var uid in map.GetAnchoredEntities(grid, gridComp, new Vector2i(x, 11)))
            {
                if (!SEntMan.TryGetComponent<FishingSpotComponent>(uid, out var spot))
                    continue;
                spot.FishList = new EntSelector { Id = selected };
                count++;
            }
            Assert.That(count, Is.EqualTo(1));
        }
    }
}
