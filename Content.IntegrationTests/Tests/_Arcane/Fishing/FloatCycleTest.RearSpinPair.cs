#nullable enable
using System.Linq;
using Content.Arcane.Server.Fishing;
using Content.Arcane.Shared.Fishing;
using Content.Goobstation.Shared.Fishing.Components;
using Content.Goobstation.Shared.Fishing.Events;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._Arcane.Fishing;

public sealed partial class FloatCycleTest
{
    [TestCase("ArcaneFishingTackleFloatPear")]
    [TestCase("ArcaneFishingTackleFloatPencil")]
    public async Task RearSpinPairRequiresKnownCapacityThenLandsRealFish(string displayFloat)
    {
        const string rearModel = "ArcaneFishingTackleReelRearSpin", newLine = "ArcaneFishingTackleLineMono018";
        const string fish = "ArcaneFishBluegill";
        await Pair.CreateTestMap();
        try
        {
            await Arrange(longCast: true, rodPrototype: "ArcaneFishingRig");
            EntityUid body = default, rear = default, line = default, hook = default, bobber = default, bait = default;
            uint nonce = 0;
            ContainerSlot baitSlot = null!;
            var baseline = new HashSet<EntityUid>();
            var caught = SEntMan.System<MeasuredBurstCatchObserver>();
            await Server.WaitAssertion(() =>
            {
                var rigs = SEntMan.System<FishingRigSystem>();
                body = InstallFloatPart(FishingRigSlot.Body, "ArcaneFishingBodyFloatTele");
                rear = InstallFloatPart(FishingRigSlot.Reel, rearModel);
                var oldLine = InstallFloatPart(FishingRigSlot.Line, "ArcaneFishingTackleLineMono");
                hook = InstallFloatPart(FishingRigSlot.Terminal, "ArcaneFishingTackleHookBarbed");
                bobber = InstallFloatPart(FishingRigSlot.Float, displayFloat);

                // Explicit isolated bait-slot fixture, as in the existing measured debit test.
                // This does not change public station admission or imply all station rigs require bait.
                SEntMan.EnsureComponent<FishingBaitSlotComponent>(_rod);
                var containers = SEntMan.System<SharedContainerSystem>();
                baitSlot = containers.EnsureContainer<ContainerSlot>(_rod, "fishing-bait");
                bait = SSpawnAtPosition("ArcaneFishingBaitDough", SComp<TransformComponent>(_actor).Coordinates);
                Assert.That(containers.Insert(bait, baitSlot), Is.True);

                Assert.That(rigs.TryCaptureFloatRig(_rod, out _), Is.False);
                Cast(_target);
                Assert.That(Cycle.GetState(_actor), Is.Null);
                Assert.That(SComp<FishingRodComponent>(_rod).FishingLure, Is.Null);
                Assert.That(baitSlot.ContainedEntity, Is.EqualTo(bait));
                Assert.That(SEntMan.Deleted(bait), Is.False);

                line = InstallFloatPart(FishingRigSlot.Line, newLine, oldLine);
                var oldReel = InstallFloatPart(FishingRigSlot.Reel, "ArcaneFishingTackleReelOpenSpin", rear);
                Assert.That(rigs.TryCaptureFloatRig(_rod, out _), Is.False);
                Cast(_target);
                Assert.That(Cycle.GetState(_actor), Is.Null);
                Assert.That(SComp<FishingRodComponent>(_rod).FishingLure, Is.Null);
                Assert.That(baitSlot.ContainedEntity, Is.EqualTo(bait));
                Assert.That(SEntMan.Deleted(bait), Is.False);
                // Refit the exact rear-drag UID returned by the real slot edit.
                Assert.That(Hands.TryPickupAnyHand(_actor, rear, animate: false), Is.True);
                Assert.That(rigs.TryInstall(_actor, _rod, FishingRigSlot.Reel, rear, oldReel), Is.True);
                if (Hands.IsHolding(_actor, oldReel))
                    Assert.That(Hands.TryDrop(_actor, oldReel), Is.True);
                Assert.That(rigs.TryCaptureFloatRig(_rod, out var actual), Is.True);
                Assert.That(actual.Body, Is.EqualTo(body));
                Assert.That(actual.Reel, Is.EqualTo(rear));
                Assert.That(actual.Line, Is.EqualTo(line));
                Assert.That(actual.Terminal, Is.EqualTo(hook));
                Assert.That(actual.Float, Is.EqualTo(bobber));
                Assert.That(actual.Balance.LoadedLineM, Is.EqualTo(75));
                Assert.That(actual.Balance.FailureLimitKgf, Is.EqualTo(1.40));
                Assert.That(actual.Balance.RetrieveTilesPerSecond, Is.EqualTo(2.38).Within(1e-8));

                baseline = FishOnFixtureMap();
                caught.Arm(_actor);
                SetMeasuredBehaviorTestFish(fish);
                Cast(_target);
                nonce = Cycle.GetState(_actor)!.Value.Nonce;
                Assert.That(Cycle.GetMeasuredDragState(_actor)?.Click, Is.EqualTo(5));
                Assert.That(baitSlot.ContainedEntity, Is.EqualTo(bait));
            });

            await WaitFor(FloatPhase.Nibble);
            await Server.WaitAssertion(() =>
            {
                Assert.That(baitSlot.ContainedEntity, Is.Null);
                Assert.That(SEntMan.Deleted(bait), Is.True);
                Assert.That(FishOnFixtureMap(), Is.EquivalentTo(baseline));
                Assert.That(caught.Events, Is.Empty);
            });
            await WaitForStrikeWindow();

            float remaining = 0f, distance = 0f;
            TimeSpan start = default;
            await Server.WaitAssertion(() =>
            {
                Assert.That(Hands.TryUseItemInHand(_actor), Is.True);
                Assert.That(Cycle.GetState(_actor)?.Phase, Is.EqualTo(FloatPhase.Strike));
                Assert.That(Cycle.TryIntent(_actor, nonce, FloatIntent.Pull), Is.True);
            });
            await Pair.RunTicksSync(1);
            await Server.WaitAssertion(() =>
            {
                var state = Cycle.GetState(_actor)!.Value;
                Assert.That(state.Phase, Is.EqualTo(FloatPhase.Fight));
                remaining = state.ReelRemaining;
                distance = LureDistance();
                start = Server.ResolveDependency<IGameTiming>().CurTime;
            });
            await Pair.RunTicksSync(10);
            await Server.WaitAssertion(() =>
            {
                var state = Cycle.GetState(_actor)!.Value;
                var elapsed = (float) (Server.ResolveDependency<IGameTiming>().CurTime - start).TotalSeconds;
                Assert.That(state.Phase, Is.EqualTo(FloatPhase.Fight));
                Assert.That(remaining - state.ReelRemaining, Is.EqualTo(2.38f * elapsed).Within(0.005f));
                Assert.That(distance - LureDistance(), Is.EqualTo(2.38f * elapsed).Within(0.005f));
            });

            var ready = false;
            for (var i = 0; i < 80 && !ready; i++)
            {
                await Server.WaitAssertion(() =>
                {
                    var current = Cycle.GetState(_actor);
                    Assert.That(current, Is.Not.Null);
                    Assert.That(current!.Value.Nonce, Is.EqualTo(nonce));
                    Assert.That(FishOnFixtureMap(), Is.EquivalentTo(baseline));
                    ready = current.Value.Phase == FloatPhase.Ready;
                    if (ready)
                        return;
                    Assert.That(current.Value.Phase, Is.EqualTo(FloatPhase.Fight));
                    Assert.That(Cycle.TryIntent(_actor, nonce,
                        current.Value.Tension >= 0.65f ? FloatIntent.Release : FloatIntent.Pull), Is.True);
                });
                if (!ready)
                    await Pair.RunTicksSync(Pair.SecondsToTicks(0.25f));
            }

            Assert.That(ready, Is.True);
            await Server.WaitAssertion(() =>
            {
                Assert.That(Hands.TryUseItemInHand(_actor), Is.True);
                Assert.That(Cycle.GetState(_actor), Is.Null);
                var result = FishOnFixtureMap();
                result.ExceptWith(baseline);
                Assert.That(result, Has.Count.EqualTo(1));
                var landed = result.Single();
                Assert.That(SComp<MetaDataComponent>(landed).EntityPrototype?.ID, Is.EqualTo(fish));
                Assert.That(caught.Events, Is.EqualTo(new[] { new FishCaughtEvent(landed, _actor) }));
                var rigs = SEntMan.System<FishingRigSystem>();
                Assert.That(rigs.GetInstalledPart(_rod, FishingRigSlot.Body), Is.EqualTo(body));
                Assert.That(rigs.GetInstalledPart(_rod, FishingRigSlot.Reel), Is.EqualTo(rear));
                Assert.That(rigs.GetInstalledPart(_rod, FishingRigSlot.Line), Is.EqualTo(line));
                Assert.That(rigs.GetInstalledPart(_rod, FishingRigSlot.Terminal), Is.EqualTo(hook));
                Assert.That(rigs.GetInstalledPart(_rod, FishingRigSlot.Float), Is.EqualTo(bobber));
                Hands.TryUseItemInHand(_actor);
                Assert.That(Cycle.TryIntent(_actor, nonce, FloatIntent.Pull), Is.False);
                Assert.That(caught.Events, Has.Count.EqualTo(1));
            });
        }
        finally
        {
            await Cleanup();
        }
    }
}
