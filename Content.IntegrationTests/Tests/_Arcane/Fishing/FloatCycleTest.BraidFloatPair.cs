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
    public async Task BraidFloatIsExactTeleFineSpinPairThenLandsRealFish(string displayFloat)
    {
        const string fineModel = "ArcaneFishingTackleReelFineSpin", newLine = "ArcaneFishingTackleLineBraid";
        const string fish = "ArcaneFishBluegill";
        await Pair.CreateTestMap();
        try
        {
            await Arrange(longCast: true, rodPrototype: "ArcaneFishingRig");
            EntityUid body = default, fine = default, line = default, hook = default, bobber = default, bait = default;
            uint nonce = 0;
            ContainerSlot baitSlot = null!;
            var baseline = new HashSet<EntityUid>();
            var caught = SEntMan.System<MeasuredBurstCatchObserver>();
            await Server.WaitAssertion(() =>
            {
                var rigs = SEntMan.System<FishingRigSystem>();
                body = InstallFloatPart(FishingRigSlot.Body, "ArcaneFishingBodyFloatTele");
                var open = InstallFloatPart(FishingRigSlot.Reel, "ArcaneFishingTackleReelOpenSpin");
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

                // Ordinary direct hand edit must refuse the nongated reel/line pair, retaining both UIDs.
                line = SSpawnAtPosition(newLine, SComp<TransformComponent>(_actor).Coordinates);
                Assert.That(Hands.TryPickupAnyHand(_actor, line, animate: false), Is.True);
                Assert.That(rigs.CanFit(_rod, FishingRigSlot.Line, line), Is.False);
                Assert.That(rigs.TryInstall(_actor, _rod, FishingRigSlot.Line, line, oldLine), Is.False);
                Assert.That(rigs.GetInstalledPart(_rod, FishingRigSlot.Line), Is.EqualTo(oldLine));
                Assert.That(Hands.IsHolding(_actor, line), Is.True);
                Assert.That(Hands.TryDrop(_actor, line), Is.True);

                // Negative-only malformed assembly fixture: a native container insert bypasses the
                // rig editor. Even then the actual authoritative cast must reject it without bait use.
                Assert.That(rigs.TryRemove(_actor, _rod, FishingRigSlot.Line, oldLine), Is.True);
                if (Hands.IsHolding(_actor, oldLine))
                    Assert.That(Hands.TryDrop(_actor, oldLine), Is.True);
                Assert.That(containers.Insert(line, containers.GetContainer(_rod, "fishing-line")), Is.True);
                Assert.That(rigs.GetInstalledPart(_rod, FishingRigSlot.Line), Is.EqualTo(line));
                Assert.That(rigs.TryCaptureFloatRig(_rod, out _), Is.False);
                Cast(_target);
                Assert.That(Cycle.GetState(_actor), Is.Null);
                Assert.That(SComp<FishingRodComponent>(_rod).FishingLure, Is.Null);
                Assert.That(baitSlot.ContainedEntity, Is.EqualTo(bait));
                Assert.That(SEntMan.Deleted(bait), Is.False);
                Assert.That(rigs.TryRemove(_actor, _rod, FishingRigSlot.Line, line), Is.True);
                if (Hands.IsHolding(_actor, line))
                    Assert.That(Hands.TryDrop(_actor, line), Is.True);
                Assert.That(Hands.TryPickupAnyHand(_actor, oldLine, animate: false), Is.True);
                Assert.That(rigs.TryInstall(_actor, _rod, FishingRigSlot.Line, oldLine, null), Is.True);

                // Rebuild by actual native hand edits; no direct positive slot insertion.
                fine = InstallFloatPart(FishingRigSlot.Reel, fineModel, open);
                Assert.That(Hands.TryPickupAnyHand(_actor, line, animate: false), Is.True);
                Assert.That(rigs.CanFit(_rod, FishingRigSlot.Line, line), Is.True);
                Assert.That(rigs.TryInstall(_actor, _rod, FishingRigSlot.Line, line, oldLine), Is.True);
                if (Hands.IsHolding(_actor, oldLine))
                    Assert.That(Hands.TryDrop(_actor, oldLine), Is.True);
                Assert.That(Hands.TryPickupAnyHand(_actor, open, animate: false), Is.True);
                Assert.That(rigs.TryInstall(_actor, _rod, FishingRigSlot.Reel, open, fine), Is.False,
                    "A supported braid may not carry its Float exception to a different reel.");
                Assert.That(rigs.GetInstalledPart(_rod, FishingRigSlot.Reel), Is.EqualTo(fine));
                Assert.That(Hands.TryDrop(_actor, open), Is.True);

                // A higher-grade blank already declaring Float is still not this exact pair.
                // Use the real ordinary hand edit, not another malformed container fixture.
                var wrongBlank = SSpawnAtPosition("ArcaneFishingBodyBluespace", SComp<TransformComponent>(_actor).Coordinates);
                var otherBody = SComp<FishingRodBodyComponent>(wrongBlank);
                Assert.That(otherBody.Grade, Is.GreaterThanOrEqualTo(2));
                Assert.That(otherBody.Techniques, Does.Contain(FishingTechnique.Float));
                Assert.That(Hands.TryPickupAnyHand(_actor, wrongBlank, animate: false), Is.True);
                Assert.That(rigs.CanFit(_rod, FishingRigSlot.Body, wrongBlank), Is.False);
                Assert.That(rigs.TryInstall(_actor, _rod, FishingRigSlot.Body, wrongBlank, body), Is.False,
                    "A supported braid may not carry its Float exception to a different blank.");
                Assert.That(rigs.GetInstalledPart(_rod, FishingRigSlot.Body), Is.EqualTo(body));
                Assert.That(rigs.GetInstalledPart(_rod, FishingRigSlot.Reel), Is.EqualTo(fine));
                Assert.That(rigs.GetInstalledPart(_rod, FishingRigSlot.Line), Is.EqualTo(line));
                Assert.That(Hands.IsHolding(_actor, wrongBlank), Is.True);
                Assert.That(Cycle.GetState(_actor), Is.Null);
                Assert.That(SComp<FishingRodComponent>(_rod).FishingLure, Is.Null);
                Assert.That(baitSlot.ContainedEntity, Is.EqualTo(bait));
                Assert.That(SEntMan.Deleted(bait), Is.False);
                Assert.That(Hands.TryDrop(_actor, wrongBlank), Is.True);

                Assert.That(rigs.TryCaptureFloatRig(_rod, out var actual), Is.True);
                Assert.That(actual.Body, Is.EqualTo(body));
                Assert.That(actual.Reel, Is.EqualTo(fine));
                Assert.That(actual.Line, Is.EqualTo(line));
                Assert.That(actual.Terminal, Is.EqualTo(hook));
                Assert.That(actual.Float, Is.EqualTo(bobber));
                Assert.That(actual.Balance.LoadedLineM, Is.EqualTo(100));
                Assert.That(actual.Balance.Line.SpoolM, Is.EqualTo(137.16).Within(1e-8));
                Assert.That(actual.Balance.LineOutsideRecommendation, Is.False);
                Assert.That(actual.Balance.FailureLimitKgf, Is.EqualTo(1.80));
                Assert.That(actual.Balance.RetrieveTilesPerSecond, Is.EqualTo(2.04).Within(1e-8));

                baseline = FishOnFixtureMap();
                caught.Arm(_actor);
                SetMeasuredBehaviorTestFish(fish);
                Cast(_target);
                nonce = Cycle.GetState(_actor)!.Value.Nonce;
                Assert.That(Cycle.GetMeasuredDragState(_actor)?.Click, Is.EqualTo(6));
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
                Assert.That(remaining - state.ReelRemaining, Is.EqualTo(2.04f * elapsed).Within(0.005f));
                Assert.That(distance - LureDistance(), Is.EqualTo(2.04f * elapsed).Within(0.005f));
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
                Assert.That(rigs.GetInstalledPart(_rod, FishingRigSlot.Reel), Is.EqualTo(fine));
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
