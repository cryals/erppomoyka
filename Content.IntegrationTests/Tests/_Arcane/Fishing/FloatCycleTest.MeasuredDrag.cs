#nullable enable
using System.Linq;
using Content.Arcane.Server.Fishing;
using Content.Arcane.Shared.Fishing;
using Content.Goobstation.Shared.Fishing.Components;
using Content.Shared.Verbs;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._Arcane.Fishing;

public sealed partial class FloatCycleTest
{
    [TestCase(false)]
    [TestCase(true)]
    public async Task MeasuredDragClutchSlipsOrLosesWithoutDeletingStarterLine(bool tighten)
    {
        await Pair.CreateTestMap();
        try
        {
            await Arrange(longCast: true, rodPrototype: "ArcaneFishingRig");
            EntityUid line = default, lure = default;
            uint nonce = 0;
            Verb increase = null!;
            await Server.WaitAssertion(() =>
            {
                line = AssembleMeasuredFloat("ArcaneFishingTackleReelOpenSpin");
                Cast(_target);
            });
            await WaitFor(FloatPhase.Nibble);
            await WaitForStrikeWindow();
            await Server.WaitAssertion(() =>
            {
                Assert.That(Hands.TryUseItemInHand(_actor), Is.True);
                Assert.That(Cycle.GetState(_actor)?.Phase, Is.EqualTo(FloatPhase.Strike));
            });
            await WaitFor(FloatPhase.Fight);

            await Server.WaitAssertion(() =>
            {
                nonce = Cycle.GetState(_actor)!.Value.Nonce;
                lure = SComp<FishingRodComponent>(_rod).FishingLure!.Value;
                Assert.That(Cycle.GetMeasuredDragState(_actor)?.Click, Is.EqualTo(5));

                var verbs = SEntMan.System<SharedVerbSystem>();
                var text = Loc.GetString("fishing-drag-increase");
                var other = SSpawnAtPosition("MobHuman", SComp<TransformComponent>(_actor).Coordinates);
                Assert.That(verbs.GetLocalVerbs(_rod, other, typeof(Verb)).Any(v => v.Text == text), Is.False);
                increase = verbs.GetLocalVerbs(_rod, _actor, typeof(Verb)).Single(v => v.Text == text);
                if (tighten)
                {
                    verbs.ExecuteVerb(increase, _actor, _rod);
                    Assert.That(Cycle.GetMeasuredDragState(_actor)?.Click, Is.EqualTo(6));
                    increase.Act!.Invoke(); // A previously issued action must not apply twice.
                    Assert.That(Cycle.GetMeasuredDragState(_actor)?.Click, Is.EqualTo(6));
                }
            });

            var finished = false;
            for (var i = 0; i < 60 && !finished; i++)
            {
                await Server.WaitAssertion(() =>
                {
                    var drag = Cycle.GetMeasuredDragState(_actor);
                    finished = Cycle.GetState(_actor) == null || drag?.Load?.SpoolSlips == true;
                    if (!finished)
                        Assert.That(Cycle.TryIntent(_actor, nonce, FloatIntent.Pull), Is.True);
                });
                if (!finished)
                    await Pair.RunTicksSync(3);
            }
            Assert.That(finished, Is.True, "The same sustained pull must enter slip or overload.");

            float progress = 0f, lureDistance = 0f;
            await Server.WaitAssertion(() =>
            {
                Assert.That(SEntMan.EntityExists(line), Is.True);
                Assert.That(SEntMan.System<FishingRigSystem>()
                    .GetInstalledPart(_rod, FishingRigSlot.Line), Is.EqualTo(line));
                Assert.That(Rewards(), Is.Empty);
                if (tighten)
                {
                    Assert.That(Cycle.GetState(_actor), Is.Null);
                    Assert.That(SComp<FishingRodComponent>(_rod).FishingLure, Is.Null);
                    increase.Act!.Invoke();
                    Assert.That(Cycle.TryIntent(_actor, nonce, FloatIntent.Pull), Is.False);
                    return;
                }

                var state = Cycle.GetState(_actor)!.Value;
                var load = Cycle.GetMeasuredDragState(_actor)!.Value.Load!.Value;
                Assert.That(state.Phase, Is.EqualTo(FloatPhase.Fight));
                Assert.That(load.Failure, Is.EqualTo(FishingRodFailure.None));
                Assert.That(load.LoadKgf, Is.EqualTo(0.78125).Within(0.001));
                Assert.That(load.SpoolSlips, Is.True);
                Assert.That(SComp<FishingRodComponent>(_rod).FishingLure, Is.EqualTo(lure));
                progress = state.ReelRemaining;
                lureDistance = LureDistance();
                Assert.That(Cycle.TryIntent(_actor, nonce, FloatIntent.Pull), Is.True);
            });
            if (tighten)
                return;

            await Pair.RunTicksSync(2);
            await Server.WaitAssertion(() =>
            {
                Assert.That(Cycle.GetMeasuredDragState(_actor)?.Load?.SpoolSlips, Is.True);
                Assert.That(Cycle.GetState(_actor)?.ReelRemaining, Is.EqualTo(progress).Within(0.001f));
                Assert.That(LureDistance(), Is.EqualTo(lureDistance).Within(0.001f));
            });
        }
        finally
        {
            await Cleanup();
        }
    }

    [Test]
    public void StarterMeasuredDragHasStrictWeakLinkBoundary()
    {
        var balance = FishingGearWikiRatings.Resolve("ArcaneFishingBodyWood", "ArcaneFishingTackleReelOpenSpin",
            "ArcaneFishingTackleLineMono")!.Value;
        Assert.That(balance.FailureLimitKgf, Is.EqualTo(0.90));
        Assert.That(balance.HighestSafeDragClick(8), Is.EqualTo(5));
        Assert.That(balance.ApplyDrag(0.90, 5, 8).SpoolSlips, Is.True);
        Assert.That(balance.ApplyDrag(0.899, 6, 8).Failure, Is.EqualTo(FishingRodFailure.None));
        Assert.That(balance.ApplyDrag(0.90, 6, 8).Failure, Is.EqualTo(FishingRodFailure.Line));
    }
}
