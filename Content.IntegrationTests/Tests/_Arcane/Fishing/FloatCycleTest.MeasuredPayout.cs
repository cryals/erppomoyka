#nullable enable
using System.Numerics;
using Content.Arcane.Shared.Fishing;
using Content.Goobstation.Shared.Fishing.Components;
using Content.Shared.Interaction;
using Robust.Shared.Map;
using Robust.Shared.GameObjects;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._Arcane.Fishing;

public sealed partial class FloatCycleTest
{
    [TestCase("open")]
    [TestCase("profile-edge")]
    [TestCase("coincident")]
    [TestCase("callback-wall")]
    public async Task MeasuredReleasePaysOutOnlyWhenTheLureCanMove(string geometry)
    {
        await Pair.CreateTestMap();
        try
        {
            await Arrange(longCast: true, rodPrototype: "ArcaneFishingRig");
            await Server.WaitAssertion(() =>
            {
                AssembleMeasuredFloat("ArcaneFishingTackleReelOpenSpin");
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

            EntityUid lure = default;
            Vector2 original = default;
            float line = 0f, tension = 0f;
            uint nonce = default;
            TimeSpan start = default;
            MeasuredPayoutMoveProbeComponent? probe = null;
            await Server.WaitAssertion(() =>
            {
                lure = SComp<FishingRodComponent>(_rod).FishingLure!.Value;
                var transforms = SEntMan.System<SharedTransformSystem>();

                // Arrange creates the current profile only on x=8..12. Place the lure just
                // inside its last tile, so a genuine outward step crosses into a different profile.
                if (geometry == "profile-edge")
                    transforms.SetCoordinates(lure, _target.Offset(new Vector2(0.49975f, 0f)));
                else if (geometry == "coincident")
                    transforms.SetCoordinates(_actor, SComp<TransformComponent>(lure).Coordinates);

                if (geometry == "callback-wall")
                {
                    probe = SEntMan.AddComponent<MeasuredPayoutMoveProbeComponent>(lure);
                    probe.Actor = _actor;
                    probe.WallPosition = _target.Offset(new Vector2(-2f, 0f));
                }

                original = transforms.GetWorldPosition(lure);
                var state = Cycle.GetState(_actor)!.Value;
                nonce = state.Nonce;
                line = state.ReelRemaining;
                tension = state.Tension;
                start = Server.ResolveDependency<IGameTiming>().CurTime;
                Assert.That(Cycle.TryIntent(_actor, state.Nonce, FloatIntent.Release), Is.True);
                Assert.That(SComp<FishingRodComponent>(_rod).FishingLure, Is.EqualTo(lure));
            });

            EntityUid replacement = default;
            uint replacementNonce = default;
            // One ordinary gameplay tick, within the intent lease and without arbitrary sleeps.
            await Pair.RunTicksSync(1);
            await Server.WaitAssertion(() =>
            {
                if (geometry == "callback-wall")
                {
                    Assert.That(probe!.Fired, Is.True, "The outward move must invoke the callback.");
                    Assert.That(probe.BlockedLine, Is.True, "The callback must obstruct the actual fishing line.");
                    Assert.That(Cycle.GetState(_actor), Is.Null);
                    Assert.That(SComp<FishingRodComponent>(_rod).FishingLure, Is.Null);
                    Assert.That(Rewards(), Is.Empty);

                    // Clear the fixture obstruction, then prove no old cleanup touches a fresh cast.
                    SEntMan.DeleteEntity(probe.Wall);
                    Cast(_target);
                    var next = Cycle.GetState(_actor);
                    Assert.That(next, Is.Not.Null);
                    replacementNonce = next!.Value.Nonce;
                    Assert.That(replacementNonce, Is.Not.EqualTo(nonce));
                    replacement = SComp<FishingRodComponent>(_rod).FishingLure!.Value;
                    Assert.That(replacement, Is.Not.EqualTo(lure));
                    Assert.That(Cycle.TryIntent(_actor, nonce, FloatIntent.Release), Is.False);
                    return;
                }

                var state = Cycle.GetState(_actor)!.Value;
                var transforms = SEntMan.System<SharedTransformSystem>();
                var current = transforms.GetWorldPosition(lure);
                var actor = transforms.GetWorldPosition(_actor);
                var elapsed = (float) Math.Clamp(
                    (Server.ResolveDependency<IGameTiming>().CurTime - start).TotalSeconds, 0, 0.15);
                Assert.That(elapsed, Is.GreaterThan(0f));
                Assert.That(state.Phase, Is.EqualTo(FloatPhase.Fight));
                Assert.That(state.Tension, Is.EqualTo(tension - 0.5f * elapsed).Within(0.002f));
                Assert.That(SComp<FishingRodComponent>(_rod).FishingLure, Is.EqualTo(lure));
                Assert.That(Rewards(), Is.Empty);

                if (geometry == "open")
                {
                    var displacement = Vector2.Distance(actor, current) - Vector2.Distance(actor, original);
                    Assert.That(displacement, Is.GreaterThan(0f));
                    Assert.That(displacement, Is.EqualTo(0.15f * elapsed).Within(0.001f));
                    Assert.That(state.ReelRemaining - line, Is.EqualTo(displacement).Within(0.001f));
                    return;
                }

                Assert.That(Vector2.Distance(original, current), Is.EqualTo(0f).Within(0.0001f));
                Assert.That(state.ReelRemaining, Is.EqualTo(line).Within(0.0001f));
            });

            if (geometry == "callback-wall")
            {
                await Pair.RunTicksSync(1);
                await Server.WaitAssertion(() =>
                {
                    Assert.That(SEntMan.EntityExists(lure), Is.False);
                    Assert.That(SEntMan.EntityExists(replacement), Is.True);
                    Assert.That(SComp<FishingRodComponent>(_rod).FishingLure, Is.EqualTo(replacement));
                    Assert.That(Cycle.GetState(_actor)?.Nonce, Is.EqualTo(replacementNonce));
                    Assert.That(Rewards(), Is.Empty);
                });
            }
        }
        finally
        {
            await Cleanup();
        }
    }
}

[RegisterComponent]
public sealed partial class MeasuredPayoutMoveProbeComponent : Component
{
    public EntityUid Actor;
    public EntityCoordinates WallPosition;
    public EntityUid Wall;
    public bool Fired;
    public bool BlockedLine;
}

public sealed partial class MeasuredPayoutMoveProbeSystem : EntitySystem
{
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<MeasuredPayoutMoveProbeComponent, MoveEvent>(OnMoved);
    }

    private void OnMoved(Entity<MeasuredPayoutMoveProbeComponent> probe, ref MoveEvent args)
    {
        if (probe.Comp.Fired || args.OnlyRotation)
            return;

        probe.Comp.Fired = true;
        probe.Comp.Wall = Spawn("WallSolid", probe.Comp.WallPosition);
        var actor = probe.Comp.Actor;
        probe.Comp.BlockedLine = !_interaction.InRangeUnobstructed(_transform.GetMapCoordinates(actor),
            _transform.GetMapCoordinates(probe.Owner), 15f, predicate: uid => uid == actor || uid == probe.Owner);
    }
}
