// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using System.Linq;
using Content.Arcane.Client.Fishing;
using Content.Arcane.Server.Fishing;
using Content.Arcane.Shared.Fishing;
using Content.Goobstation.Shared.Fishing.Components;
using Content.Goobstation.Shared.Fishing.Events;
using Content.Shared.Item;
using Content.Shared.Verbs;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._Arcane.Fishing;

public sealed partial class FloatCycleTest
{
    [Test]
    public async Task MeasuredStrongSpeciesMakesRatedLineMatterDuringNativeFight()
    {
        // This is the established isolated native bank fixture, not a public
        // domain or a change to public weighted odds. Select its existing real
        // authored Buffalo in both arms via the fixture's singleton water table.
        const string fish = "ArcaneFishSmallmouthBuffalo";
        await Pair.CreateTestMap();
        try
        {
            await Arrange(longCast: true, rodPrototype: "ArcaneFishingRig");
            var rigs = SEntMan.System<FishingRigSystem>();
            var caught = SEntMan.System<MeasuredBurstCatchObserver>();
            var parts = new Dictionary<FishingRigSlot, EntityUid>();
            EntityUid mono = default, braid = default;
            HashSet<EntityUid> baseline = [];
            EntityCoordinates bank = default;
            await Server.WaitAssertion(() =>
            {
                parts[FishingRigSlot.Body] = InstallFloatPart(FishingRigSlot.Body, "ArcaneFishingBodyFloatTele");
                parts[FishingRigSlot.Reel] = InstallFloatPart(FishingRigSlot.Reel, "ArcaneFishingTackleReelFineSpin");
                mono = InstallFloatPart(FishingRigSlot.Line, "ArcaneFishingTackleLineMono");
                parts[FishingRigSlot.Terminal] = InstallFloatPart(FishingRigSlot.Terminal, "ArcaneFishingTackleHookBarbed");
                parts[FishingRigSlot.Float] = InstallFloatPart(FishingRigSlot.Float, "ArcaneFishingTackleFloatPear");
                Assert.That(rigs.TryCaptureFloatRig(_rod, out var gear), Is.True);
                Assert.That(gear.Balance.FailureLimitKgf, Is.EqualTo(0.90));
                baseline = FishOnFixtureMap();
                caught.Arm(_actor);
                SetMeasuredBehaviorTestFish(fish);
                bank = SComp<TransformComponent>(_actor).Coordinates;
            });

            // Same actual original actor, blank, reel, hook, float, water, fish,
            // cast geometry, load scale and clutch click in the two arms. Change
            // only the physical line by native hand edit after the first escape.
            var cadence = Pair.SecondsToTicks(0.25f);
            var weak = await BeginFight(mono, expectedDefaultClick: 3);
            var lost = false;
            double priorDemand = 0;
            for (var tick = 0; tick < Pair.SecondsToTicks(3) && !lost; tick++)
            {
                if (tick % cadence == 0)
                    await Client.WaitPost(() => SendClientInput(weak.Nonce, FloatIntent.Pull));
                await Pair.RunTicksSync(1);
                await Server.WaitAssertion(() =>
                {
                    if (Cycle.GetState(_actor) is not {} state)
                    {
                        lost = true;
                        Assert.That(priorDemand, Is.InRange(0.83, 0.90));
                        return;
                    }
                    Assert.That(state.Nonce, Is.EqualTo(weak.Nonce));
                    Assert.That(state.Phase, Is.EqualTo(FloatPhase.Fight));
                    var measured = Cycle.GetMeasuredDragState(_actor)!.Value;
                    Assert.That(measured.Click, Is.EqualTo(4));
                    Assert.That(measured.Load!.Value.Failure, Is.EqualTo(FishingRodFailure.None));
                    priorDemand = Cycle.GetMeasuredDemandState(_actor)!.Value.DemandKgf;
                    Assert.That(priorDemand, Is.LessThan(0.90));
                    AssertNoAward();
                });
            }
            Assert.That(lost, Is.True, "Tightened native clutch on the weak original line must lose the strong fish.");
            await Pair.RunTicksSync(6);
            await Client.WaitAssertion(() => Assert.That(CEntMan.System<FloatCycleClientSystem>().LastOutcome, Is.EqualTo(FloatOutcome.Escaped)));
            await Server.WaitAssertion(() =>
            {
                Assert.That(SEntMan.Deleted(weak.Lure), Is.True);
                Assert.That(SComp<FishingRodComponent>(_rod).FishingLure, Is.Null);
                CheckParts(mono);
                AssertNoAward();
                // Native slot replacement, not a changed component/rating.
                braid = InstallFloatPart(FishingRigSlot.Line, "ArcaneFishingTackleLineBraid", mono);
                Assert.That(rigs.TryCaptureFloatRig(_rod, out var gear), Is.True);
                Assert.That(gear.Balance.FailureLimitKgf, Is.EqualTo(1.80));
                Assert.That(SEntMan.Deleted(mono), Is.False);
                CheckParts(braid);
            });
            await Pair.RunTicksSync(Pair.SecondsToTicks(3)); // native recast cooldown, no reset

            var strong = await BeginFight(braid, expectedDefaultClick: 6);
            Assert.That(strong.Nonce, Is.Not.EqualTo(weak.Nonce));
            Assert.That(strong.Lure, Is.Not.EqualTo(weak.Lure));
            Assert.That(strong.StartDemand, Is.EqualTo(weak.StartDemand).Within(0.025));
            var slipped = false;
            for (var tick = 0; tick < Pair.SecondsToTicks(4) && !slipped; tick++)
            {
                if (tick % cadence == 0)
                    await Client.WaitPost(() => SendClientInput(strong.Nonce, FloatIntent.Pull));
                await Pair.RunTicksSync(1);
                await Server.WaitAssertion(() =>
                {
                    var current = Cycle.GetState(_actor)!.Value;
                    Assert.That(current.Nonce, Is.EqualTo(strong.Nonce));
                    Assert.That(current.Phase, Is.EqualTo(FloatPhase.Fight));
                    var measured = Cycle.GetMeasuredDragState(_actor)!.Value;
                    var demand = Cycle.GetMeasuredDemandState(_actor)!.Value;
                    Assert.That(measured.Click, Is.EqualTo(4));
                    Assert.That(measured.Load!.Value.Failure, Is.EqualTo(FishingRodFailure.None));
                    slipped = measured.Load.Value.SpoolSlips;
                    if (slipped)
                    {
                        Assert.That(demand.DemandKgf, Is.GreaterThan(1.10));
                        Assert.That(measured.Load.Value.LoadKgf, Is.EqualTo(1.10).Within(0.0001));
                    }
                    CheckParts(braid);
                    AssertNoAward();
                });
            }
            Assert.That(slipped, Is.True, "The same clutch now slips rather than exceeding the stronger line.");

            // Land the same real fish without increasing drag, time limits, moving
            // the actor/lure, changing selected outcome or refunding a weak line.
            // Use the physical tension bar as feedback and actual owner packets.
            var ready = false;
            for (var i = 0; i < 64 && !ready; i++)
            {
                var intent = FloatIntent.Neutral;
                await Server.WaitAssertion(() =>
                {
                    var state = Cycle.GetState(_actor)!.Value;
                    Assert.That(state.Nonce, Is.EqualTo(strong.Nonce));
                    ready = state.Phase == FloatPhase.Ready;
                    AssertNoAward();
                    if (ready)
                        return;
                    Assert.That(state.Phase, Is.EqualTo(FloatPhase.Fight));
                    var drag = Cycle.GetMeasuredDragState(_actor)!.Value;
                    Assert.That(drag.Click, Is.EqualTo(4));
                    Assert.That(drag.Load!.Value.Failure, Is.EqualTo(FishingRodFailure.None));
                    intent = drag.Load.Value.LoadKgf >= 0.85 ? FloatIntent.Release : FloatIntent.Pull;
                });
                if (!ready)
                {
                    await Client.WaitPost(() => SendClientInput(strong.Nonce, intent));
                    await Pair.RunTicksSync(cadence);
                }
            }
            Assert.That(ready, Is.True, "Real stronger line must remain playable at the same clutch setting.");
            EntityUid reward = default;
            await Server.WaitAssertion(() =>
            {
                AssertNoAward();
                Assert.That(Hands.TryUseItemInHand(_actor), Is.True);
                Assert.That(Cycle.GetState(_actor), Is.Null);
                reward = FishOnFixtureMap().Except(baseline).Single();
                Assert.That(SComp<MetaDataComponent>(reward).EntityPrototype?.ID, Is.EqualTo(fish));
                Assert.That(SComp<FishComponent>(reward).FishDifficulty, Is.EqualTo(0.036f));
                Assert.That(SEntMan.HasComponent<ItemComponent>(reward), Is.True);
                Assert.That(caught.Events, Is.EqualTo(new[]{new FishCaughtEvent(reward,_actor)}));
                CheckParts(braid);
                Assert.That(SEntMan.Deleted(mono), Is.False);
                Assert.That(Cycle.TryIntent(_actor, strong.Nonce, FloatIntent.Pull), Is.False);
            });
            await Pair.RunTicksSync(6);
            await Client.WaitAssertion(() => Assert.That(CEntMan.System<FloatCycleClientSystem>().LastOutcome, Is.EqualTo(FloatOutcome.Landed)));
            await Server.WaitAssertion(() =>
            {
                Assert.That(FishOnFixtureMap().Except(baseline), Is.EquivalentTo(new[]{reward}));
                Assert.That(caught.Events, Has.Count.EqualTo(1));
                CheckParts(braid);
                Assert.That(SEntMan.Deleted(strong.Lure), Is.True);
                Assert.That(SEntMan.Deleted(mono), Is.False);
                TestContext.WriteLine($"Actual strong-fish A/B: same Buffalo, initial demand {weak.StartDemand:F3}/{strong.StartDemand:F3} kgf, same 1.10kgf click; original mono {mono} escaped intact, physical braid {braid} slipped safely and landed one {reward}.");
            });

            async Task<(EntityUid Lure,uint Nonce,double StartDemand)> BeginFight(EntityUid expectedLine, int expectedDefaultClick)
            {
                EntityUid lure = default; uint nonce = 0;
                await Server.WaitAssertion(() =>
                {
                    CheckParts(expectedLine);
                    Assert.That(Cycle.GetState(_actor), Is.Null);
                    Cast(_target);
                    lure = SComp<FishingRodComponent>(_rod).FishingLure!.Value;
                    nonce = Cycle.GetState(_actor)!.Value.Nonce;
                    Assert.That(Cycle.GetMeasuredDragState(_actor)?.Click, Is.EqualTo(expectedDefaultClick));
                    Assert.That(SEntMan.HasComponent<Content.Shared.Throwing.ThrownItemComponent>(lure), Is.True);
                });
                await WaitFor(FloatPhase.Nibble);
                await Server.WaitAssertion(() =>
                {
                    var d = Cycle.GetMeasuredDemandState(_actor)!.Value;
                    Assert.That(d.Difficulty, Is.EqualTo(0.036f));
                    Assert.That(d.Scale, Is.EqualTo(1.60).Within(0.000001));
                    Assert.That(d.MaxDemandKgf, Is.EqualTo(0.90 * 1.2 / 0.95 * 1.60).Within(0.000001));
                    AssertNoAward();
                });
                await WaitForStrikeWindow();
                await Server.WaitAssertion(() =>
                {
                    Assert.That(Hands.TryUseItemInHand(_actor), Is.True);
                    Assert.That(Cycle.GetState(_actor)?.Phase, Is.EqualTo(FloatPhase.Strike));
                });
                await Pair.RunTicksSync(2);
                // Equal elapsed neutral fight time in both arms. Native verbs
                // respect adjustment cadence; no directly assigned drag value.
                for (var step=0; step<2; step++)
                {
                    await Server.WaitAssertion(() =>
                    {
                        Assert.That(Cycle.GetState(_actor)?.Phase, Is.EqualTo(FloatPhase.Fight));
                        var click=Cycle.GetMeasuredDragState(_actor)!.Value.Click;
                        if(click==4)return;
                        var key=click<4?"fishing-drag-increase":"fishing-drag-decrease";
                        var verbs=SEntMan.System<SharedVerbSystem>();
                        var verb=verbs.GetLocalVerbs(_rod,_actor,typeof(Verb)).Single(v=>v.Text==Loc.GetString(key));
                        verbs.ExecuteVerb(verb,_actor,_rod);
                        Assert.That(Cycle.GetMeasuredDragState(_actor)?.Click,Is.EqualTo(click+(click<4?1:-1)));
                    });
                    await Pair.RunTicksSync(cadence);
                }
                double demand=0;
                await Server.WaitAssertion(() =>
                {
                    var actual = Cycle.GetMeasuredDemandState(_actor)!.Value;
                    Assert.That(Cycle.GetMeasuredDragState(_actor)?.Click, Is.EqualTo(4));
                    Assert.That(actual.DragKgf, Is.EqualTo(1.10).Within(0.0001));
                    Assert.That(actual.DemandKgf, Is.LessThan(0.90));
                    demand=actual.DemandKgf;
                });
                return(lure,nonce,demand);
            }

            void CheckParts(EntityUid line)
            {
                Assert.That(SComp<TransformComponent>(_actor).Coordinates, Is.EqualTo(bank));
                foreach(var (slot,uid) in parts)
                    Assert.That(rigs.GetInstalledPart(_rod,slot),Is.EqualTo(uid));
                Assert.That(rigs.GetInstalledPart(_rod,FishingRigSlot.Line),Is.EqualTo(line));
                Assert.That(SEntMan.Deleted(line),Is.False);
            }
            void AssertNoAward()
            {
                Assert.That(FishOnFixtureMap(),Is.EquivalentTo(baseline));
                Assert.That(caught.Events,Is.Empty);
            }
        }
        finally
        {
            await Cleanup();
        }
    }
}
