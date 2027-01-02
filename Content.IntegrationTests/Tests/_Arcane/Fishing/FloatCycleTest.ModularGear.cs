#nullable enable
using System.Numerics;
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
    [Test]
    public async Task ModularCastRejectsUnresolvedGearAndUsesMeasuredBlankLimit()
    {
        await Pair.CreateTestMap();
        try
        {
            await Arrange(rodPrototype: "ArcaneFishingRig");
            await Server.WaitAssertion(() =>
            {
                var rod = SComp<FishingRodComponent>(_rod);
                Assert.That(rod.ExternalCycle, Is.True);
                Cast(_target);
                Assert.That(rod.FishingLure, Is.Null, "An empty frame does not cast an implicit legacy rig.");

                var ash = InstallFloatPart(FishingRigSlot.Body, "ArcaneFishingBodyWood");
                InstallFloatPart(FishingRigSlot.Reel, "ArcaneFishingTackleReelOpenSpin");
                var mono = InstallFloatPart(FishingRigSlot.Line, "ArcaneFishingTackleLineMono");
                InstallFloatPart(FishingRigSlot.Terminal, "ArcaneFishingTackleHookBarbed");
                InstallFloatPart(FishingRigSlot.Float, "ArcaneFishingTackleFloatPear");

                var transform = SEntMan.System<SharedTransformSystem>();
                // 10 tiles exceeds the 9-tile skilled maximum of the ash blank.
                transform.SetCoordinates(_actor, _target.Offset(new Vector2(10f, 0f)));
                Cast(_target);
                Assert.That(rod.FishingLure, Is.Null);

                // Compare the longer blank before testing a physically fitting line with unknown spool capacity.
                InstallFloatPart(FishingRigSlot.Body, "ArcaneFishingBodyFloatTele", ash);
                var unknownCapacity = InstallFloatPart(FishingRigSlot.Line, "ArcaneFishingTackleLineFluorocarbon", mono);
                Cast(_target);
                Assert.That(rod.FishingLure, Is.Null, "Fluorocarbon fits mechanically; its spool capacity is unknown.");
                InstallFloatPart(FishingRigSlot.Line, "ArcaneFishingTackleLineMono", unknownCapacity);
                Cast(_target);
                Assert.That(rod.FishingLure, Is.Not.Null, "The same target lies within the longer measured Float cast.");
                Assert.That(Cycle.GetState(_actor)?.Phase, Is.EqualTo(FloatPhase.Cast));
            });
        }
        finally
        {
            await Cleanup();
        }
    }

    [Test]
    public async Task ActiveCastRejectsEditsAndRetiresOnForeignSlotReplacement()
    {
        await Pair.CreateTestMap();
        try
        {
            await Arrange(rodPrototype: "ArcaneFishingRig");
            uint nonce = 0;
            await Server.WaitAssertion(() =>
            {
                var line = AssembleMeasuredFloat("ArcaneFishingTackleReelOpenSpin");
                Cast(_target);
                var lure = SComp<FishingRodComponent>(_rod).FishingLure!.Value;
                var state = Cycle.GetState(_actor)!.Value;
                nonce = state.Nonce;

                // These are trusted server-only callbacks, intentionally replayed for regression testing.
                var foreign = SSpawnAtPosition("MobHuman", _target);
                var spoofed = new ExternalFishingCastEvent(foreign, lure, _target);
                var duplicate = new ExternalFishingCastEvent(_actor, lure, _target);
                SEntMan.EventBus.RaiseLocalEvent(_rod, ref spoofed);
                SEntMan.EventBus.RaiseLocalEvent(_rod, ref duplicate);
                Assert.That(Cycle.GetState(_actor)?.Nonce, Is.EqualTo(nonce));
                Assert.That(SComp<FishingRodComponent>(_rod).FishingLure, Is.EqualTo(lure));

                var position = SComp<TransformComponent>(_actor).Coordinates;
                var replacement = SSpawnAtPosition("ArcaneFishingTackleLineMono", position);
                Assert.That(Hands.TryPickupAnyHand(_actor, replacement, animate: false), Is.True);
                var rigs = SEntMan.System<FishingRigSystem>();
                Assert.That(rigs.TryRemove(_actor, _rod, FishingRigSlot.Line, line), Is.False);
                Assert.That(rigs.TryInstall(_actor, _rod, FishingRigSlot.Line, replacement, line), Is.False);
                Assert.That(Hands.IsHolding(_actor, replacement), Is.True);

                // Bypass the workshop to simulate a native-container mutation by another server system.
                // Replacing with the same prototype must still invalidate the session.
                var containers = SEntMan.System<SharedContainerSystem>();
                var slot = containers.GetContainer(_rod, "fishing-line");
                Assert.That(containers.Remove(line, slot, destination: position), Is.True);
                Assert.That(Hands.TryDrop(_actor, replacement), Is.True);
                Assert.That(containers.Insert(replacement, slot), Is.True);
            });
            await Pair.RunTicksSync(3);
            await Server.WaitAssertion(() =>
            {
                Assert.That(Cycle.GetState(_actor), Is.Null);
                Assert.That(SComp<FishingRodComponent>(_rod).FishingLure, Is.Null);
                Assert.That(Cycle.TryIntent(_actor, nonce, FloatIntent.Pull), Is.False);
                Assert.That(Rewards(), Is.Empty);
                Cast(_target);
                Assert.That(Cycle.GetState(_actor), Is.Not.Null);
                Assert.That(Cycle.GetState(_actor)!.Value.Nonce, Is.Not.EqualTo(nonce));
            });
        }
        finally
        {
            await Cleanup();
        }
    }

    [TestCase("ArcaneFishingTackleReelOpenSpin", 1.7f)]
    [TestCase("TestMeasuredFloatReel", 2.04f)]
    public async Task MeasuredRetrieveMovesProgressAndLureAtSameSpeed(string reel, float expectedSpeed)
    {
        await Pair.CreateTestMap();
        try
        {
            await Arrange(longCast: true, rodPrototype: "ArcaneFishingRig");
            await Server.WaitAssertion(() =>
            {
                AssembleMeasuredFloat(reel);
                Cast(_target);
            });
            await WaitFor(FloatPhase.Nibble);
            await WaitForStrikeWindow();
            var initialRemaining = 0f;
            var initialDistance = 0f;
            TimeSpan start = default;
            await Server.WaitAssertion(() =>
            {
                var state = Cycle.GetState(_actor)!.Value;
                Assert.That(Hands.TryUseItemInHand(_actor), Is.True);
                Assert.That(Cycle.GetState(_actor)?.Phase, Is.EqualTo(FloatPhase.Strike));
                Assert.That(Cycle.TryIntent(_actor, state.Nonce, FloatIntent.Pull), Is.True);
                initialRemaining = state.ReelRemaining;
                initialDistance = LureDistance();
                Assert.That(initialDistance, Is.GreaterThan(4f));
            });
            // The first update turns Strike into Fight at the same simulation time.
            // Measure steady-state displacement between two equivalent tick boundaries.
            await Pair.RunTicksSync(1);
            await Server.WaitAssertion(() =>
            {
                var state = Cycle.GetState(_actor)!.Value;
                Assert.That(state.Phase, Is.EqualTo(FloatPhase.Fight));
                Assert.That(state.ReelRemaining, Is.EqualTo(initialRemaining).Within(0.005f));
                Assert.That(LureDistance(), Is.EqualTo(initialDistance).Within(0.005f));
                initialRemaining = state.ReelRemaining;
                initialDistance = LureDistance();
                start = Server.ResolveDependency<IGameTiming>().CurTime;
            });
            await Pair.RunTicksSync(10);
            await Server.WaitAssertion(() =>
            {
                var current = Cycle.GetState(_actor)!.Value;
                var elapsed = (float) (Server.ResolveDependency<IGameTiming>().CurTime - start).TotalSeconds;
                var travelled = initialDistance - LureDistance();
                var progress = initialRemaining - current.ReelRemaining;
                Assert.That(current.Phase, Is.EqualTo(FloatPhase.Fight));
                Assert.That(travelled, Is.GreaterThan(0f));
                Assert.That(progress, Is.EqualTo(travelled).Within(0.005f));
                Assert.That(travelled, Is.EqualTo(expectedSpeed * elapsed).Within(0.005f));
            });
        }
        finally
        {
            await Cleanup();
        }
    }

    private EntityUid AssembleMeasuredFloat(string reel)
    {
        InstallFloatPart(FishingRigSlot.Body, "ArcaneFishingBodyWood");
        InstallFloatPart(FishingRigSlot.Reel, reel);
        var line = InstallFloatPart(FishingRigSlot.Line, "ArcaneFishingTackleLineMono");
        InstallFloatPart(FishingRigSlot.Terminal, "ArcaneFishingTackleHookBarbed");
        InstallFloatPart(FishingRigSlot.Float, "ArcaneFishingTackleFloatPear");
        return line;
    }

    private EntityUid InstallFloatPart(FishingRigSlot slot, string prototype, EntityUid? previous = null)
    {
        var part = SSpawnAtPosition(prototype, SComp<TransformComponent>(_actor).Coordinates);
        Assert.That(Hands.TryPickupAnyHand(_actor, part, animate: false), Is.True);
        Assert.That(SEntMan.System<FishingRigSystem>().TryInstall(_actor, _rod, slot, part, previous), Is.True);
        // A replaced part should be returned to the user. Clear the off-hand for setup.
        if (previous is { } replaced && Hands.IsHolding(_actor, replaced))
            Assert.That(Hands.TryDrop(_actor, replaced), Is.True);
        return part;
    }

    private float LureDistance()
    {
        var lure = SComp<FishingRodComponent>(_rod).FishingLure!.Value;
        var transform = SEntMan.System<SharedTransformSystem>();
        return Vector2.Distance(transform.GetWorldPosition(_actor), transform.GetWorldPosition(lure));
    }
}
