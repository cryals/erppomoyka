#nullable enable
using System.Linq;
using System.Numerics;
using Content.Arcane.Client.Fishing;
using Content.Arcane.Shared.Fishing;
using Content.Goobstation.Shared.Fishing.Components;
using Content.Goobstation.Shared.Fishing.Events;
using Content.Shared.Interaction;
using Content.Shared.Item;
using Content.Shared.Physics;
using Robust.Shared.Map;
using Robust.Shared.GameObjects;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._Arcane.Fishing;

public sealed partial class FloatCycleTest
{
    [TestCase("open")]
    [TestCase("profile-edge")]
    [TestCase("callback-wall")]
    public async Task MeasuredBurstRunsLaterallyOnlyWhereRealLineCanPayOut(string geometry)
    {
        await Pair.CreateTestMap();
        try
        {
            await Arrange(longCast: true, rodPrototype: "ArcaneFishingRig");
            var baseline = new HashSet<EntityUid>();
            var selected = geometry == "open" ? "ArcaneFishGrassPickerel" : "ArcaneFishChainPickerel";
            var caughtEvents = SEntMan.System<MeasuredBurstCatchObserver>();
            void AssertNoAward()
            {
                Assert.That(FishOnFixtureMap(), Is.EquivalentTo(baseline));
                Assert.That(caughtEvents.Events, Is.Empty);
            }
            await Server.WaitAssertion(() =>
            {
                AssembleMeasuredFloat("ArcaneFishingTackleReelOpenSpin");
                baseline = FishOnFixtureMap();
                caughtEvents.Arm(_actor);
                // Only the established isolated target's real fishing table is deterministic.
                // Open exercises the newly authored Grass pattern all the way to landing;
                // the older Chain pattern remains the independent edge/callback witness.
                SetMeasuredBehaviorTestFish(selected);
                Cast(_target);
            });
            await WaitFor(FloatPhase.Nibble);
            await WaitForStrikeWindow();
            await Server.WaitAssertion(() => Assert.That(Hands.TryUseItemInHand(_actor), Is.True));
            await WaitFor(FloatPhase.Fight);

            var slip = false;
            for (var i = 0; i < 60 && !slip; i++)
            {
                await Server.WaitAssertion(() =>
                {
                    var state = Cycle.GetState(_actor)!.Value;
                    Assert.That(state.Phase, Is.EqualTo(FloatPhase.Fight));
                    slip = Cycle.GetMeasuredDragState(_actor)?.Load?.SpoolSlips == true;
                    if (!slip)
                        Assert.That(Cycle.TryIntent(_actor, state.Nonce, FloatIntent.Pull), Is.True);
                });
                if (!slip)
                    await Pair.RunTicksSync(3);
            }
            Assert.That(slip, Is.True, "Actual starter safe clutch must reach the slip condition.");

            EntityUid lure = default;
            NetEntity netLure = default, netRod = default;
            uint oldNonce = 0;
            var original = Vector2.Zero;
            var actorPosition = Vector2.Zero;
            float originalLine = 0;
            TimeSpan start = default;
            MeasuredPayoutMoveProbeComponent? probe = null;
            await Server.WaitAssertion(() =>
            {
                lure = SComp<FishingRodComponent>(_rod).FishingLure!.Value;
                var transforms = SEntMan.System<SharedTransformSystem>();
                if (geometry == "profile-edge")
                    transforms.SetCoordinates(lure, _target.Offset(new Vector2(0.49975f, 0f)));
                else if (geometry == "callback-wall")
                {
                    probe = SEntMan.AddComponent<MeasuredPayoutMoveProbeComponent>(lure);
                    probe.Actor = _actor;
                    var local = SComp<TransformComponent>(_actor).Coordinates.Position;
                    var lureLocal = SComp<TransformComponent>(lure).Coordinates.Position;
                    probe.WallPosition = new EntityCoordinates(_target.EntityId, (local + lureLocal) / 2f);
                }
                original = transforms.GetWorldPosition(lure);
                actorPosition = transforms.GetWorldPosition(_actor);
                var state = Cycle.GetState(_actor)!.Value;
                originalLine = state.ReelRemaining;
                oldNonce = state.Nonce;
                start = Server.ResolveDependency<IGameTiming>().CurTime;
                netLure = SEntMan.GetNetEntity(lure);
                netRod = SEntMan.GetNetEntity(_rod);
                Assert.That(SComp<JointVisualsComponent>(lure).Target, Is.EqualTo(_rod));
                Assert.That(Cycle.TryIntent(_actor, oldNonce, FloatIntent.Pull), Is.True);
            });

            var freshLure = EntityUid.Invalid;
            await Pair.RunTicksSync(1);
            await Server.WaitAssertion(() =>
            {
                if (geometry == "callback-wall")
                {
                    Assert.That(probe!.Fired && probe.BlockedLine, Is.True);
                    Assert.That(Cycle.GetState(_actor), Is.Null);
                    Assert.That(SComp<FishingRodComponent>(_rod).FishingLure, Is.Null);
                    AssertNoAward();
                    SEntMan.DeleteEntity(probe.Wall);
                    Cast(_target);
                    Assert.That(Cycle.GetState(_actor)?.Nonce, Is.Not.EqualTo(oldNonce));
                    freshLure = SComp<FishingRodComponent>(_rod).FishingLure!.Value;
                    Assert.That(Cycle.TryIntent(_actor, oldNonce, FloatIntent.Pull), Is.False);
                    return;
                }

                var state = Cycle.GetState(_actor)!.Value;
                var actual = SEntMan.System<SharedTransformSystem>().GetWorldPosition(lure);
                var elapsed = (float) Math.Clamp((Server.ResolveDependency<IGameTiming>().CurTime - start).TotalSeconds, 0, 0.15);
                Assert.That(Cycle.GetMeasuredDragState(_actor)?.Load?.SpoolSlips, Is.True);
                Assert.That(state.Phase, Is.EqualTo(FloatPhase.Fight));
                Assert.That(SComp<FishingRodComponent>(_rod).FishingLure, Is.EqualTo(lure));
                AssertNoAward();
                if (geometry == "profile-edge")
                {
                    Assert.That(Vector2.Distance(actual, original), Is.EqualTo(0f).Within(0.0001f));
                    Assert.That(state.ReelRemaining, Is.EqualTo(originalLine).Within(0.0001f));
                    return;
                }
                var displacement = actual - original;
                var radial = Vector2.Normalize(original - actorPosition);
                var transverse = Math.Abs(displacement.X * radial.Y - displacement.Y * radial.X);
                Assert.That(transverse, Is.GreaterThan(0.0001f), "Physical transverse lure movement, not a sprite offset.");
                Assert.That(displacement.Length(), Is.EqualTo(0.15f * elapsed).Within(0.001f));
                var payout = Vector2.Distance(actual, actorPosition) - Vector2.Distance(original, actorPosition);
                Assert.That(payout, Is.Positive);
                Assert.That(state.ReelRemaining - originalLine, Is.EqualTo(payout).Within(0.001f));
            });

            if (geometry == "callback-wall")
            {
                await Pair.RunTicksSync(1);
                await Server.WaitAssertion(() =>
                {
                    Assert.That(SEntMan.EntityExists(lure), Is.False);
                    Assert.That(SEntMan.EntityExists(freshLure), Is.True);
                    Assert.That(SComp<FishingRodComponent>(_rod).FishingLure, Is.EqualTo(freshLure));
                    AssertNoAward();
                });
                return;
            }
            if (geometry != "open")
                return;

            // Real networked line endpoint: the native overlay consumes these transforms
            // and JointVisuals.Target. This is not a fabricated pixel screenshot.
            var observed = false;
            for (var i = 0; i < 4 && !observed; i++)
            {
                await Pair.RunTicksSync(3);
                Vector2 serverPosition = default;
                await Server.WaitAssertion(() => serverPosition = SEntMan.System<SharedTransformSystem>().GetWorldPosition(lure));
                await Client.WaitAssertion(() =>
                {
                    if (!CEntMan.TryGetEntity(netLure, out var clientLure) ||
                        !CEntMan.TryGetEntity(netRod, out var clientRod) ||
                        !CEntMan.TryGetComponent(clientLure.Value, out JointVisualsComponent? line) ||
                        line.Target != clientRod)
                        return;
                    var clientPosition = CEntMan.System<SharedTransformSystem>().GetWorldPosition(clientLure.Value);
                    observed = Vector2.Distance(clientPosition, original) > 0.0001f &&
                        Vector2.Distance(clientPosition, serverPosition) < 0.05f;
                });
            }
            Assert.That(observed, Is.True, "Actual owner client receives moved physical lure and matching rod line target.");

            // Continue this same physical measured session after the proven lateral payout.
            // No respawn, teleport, changed line/tension/drag, forced outcome or direct award.
            // Send real connected-owner directional packets at the existing tested cadence.
            var ready = false;
            var pulls = 0;
            var releases = 0;
            for (var i = 0; i < 80 && !ready; i++)
            {
                var intent = FloatIntent.Neutral;
                await Server.WaitAssertion(() =>
                {
                    var state = Cycle.GetState(_actor);
                    Assert.That(state, Is.Not.Null, "The same burst fight must remain playable after lateral payout.");
                    Assert.That(state!.Value.Nonce, Is.EqualTo(oldNonce));
                    Assert.That(SComp<FishingRodComponent>(_rod).FishingLure, Is.EqualTo(lure));
                    AssertNoAward();
                    var drag = Cycle.GetMeasuredDragState(_actor);
                    Assert.That(drag, Is.Not.Null);
                    Assert.That(drag!.Value.Click, Is.EqualTo(5), "Keep the original safe clutch.");
                    Assert.That(drag.Value.Load!.Value.Failure, Is.EqualTo(FishingRodFailure.None));
                    ready = state.Value.Phase == FloatPhase.Ready;
                    if (ready)
                        return;
                    Assert.That(state.Value.Phase, Is.EqualTo(FloatPhase.Fight));
                    // Same physical load-bar easing threshold, including the authored fish scale.
                    intent = drag.Value.Load!.Value.LoadKgf >= 0.90 * 0.65 / 0.95
                        ? FloatIntent.Release : FloatIntent.Pull;
                    if (intent == FloatIntent.Pull)
                        pulls++;
                    else
                        releases++;
                });
                if (ready)
                    break;
                await Client.WaitPost(() => SendClientInput(oldNonce, intent));
                await Pair.RunTicksSync(Pair.SecondsToTicks(0.25f));
            }
            Assert.That(ready, Is.True, "Measured Grass Pickerel must reach the actual landing window within its normal fight deadline.");
            Assert.That(pulls, Is.Positive);
            Assert.That(releases, Is.Positive);
            await Pair.RunTicksSync(6);
            await Client.WaitAssertion(() =>
            {
                var view = CEntMan.System<FloatCycleClientSystem>().CurrentView;
                Assert.That(view?.Nonce, Is.EqualTo(oldNonce));
                Assert.That(view?.Phase, Is.EqualTo(FloatPhase.Ready));
            });

            EntityUid awarded = default;
            await Server.WaitAssertion(() =>
            {
                AssertNoAward();
                var transforms = SEntMan.System<SharedTransformSystem>();
                var currentActor = transforms.GetWorldPosition(_actor);
                Assert.That(Vector2.Distance(currentActor, actorPosition), Is.LessThan(0.1f));
                Assert.That(Vector2.Distance(currentActor, transforms.GetWorldPosition(lure)), Is.LessThanOrEqualTo(3f));
                Assert.That(Hands.TryUseItemInHand(_actor), Is.True);
                Assert.That(Cycle.GetState(_actor), Is.Null);
                var newFish = FishOnFixtureMap();
                newFish.ExceptWith(baseline);
                Assert.That(newFish, Has.Count.EqualTo(1));
                awarded = newFish.Single();
                Assert.That(SComp<MetaDataComponent>(awarded).EntityPrototype?.ID, Is.EqualTo(selected));
                Assert.That(SEntMan.HasComponent<ItemComponent>(awarded), Is.True);
                Assert.That(SEntMan.IsQueuedForDeletion(awarded), Is.False);
                Assert.That(caughtEvents.Events, Is.EqualTo(new[] { new FishCaughtEvent(awarded, _actor) }));
                // Repeat the normal hand action and replay the stale intent; neither may award again.
                Hands.TryUseItemInHand(_actor);
                Assert.That(Cycle.TryIntent(_actor, oldNonce, FloatIntent.Pull), Is.False);
            });
            await Pair.RunTicksSync(12);
            await Client.WaitAssertion(() =>
            {
                var presentation = CEntMan.System<FloatCycleClientSystem>();
                Assert.That(presentation.CurrentView, Is.Null);
                Assert.That(presentation.LastOutcome, Is.EqualTo(FloatOutcome.Landed));
            });
            await Server.WaitAssertion(() =>
            {
                var newFish = FishOnFixtureMap();
                newFish.ExceptWith(baseline);
                Assert.That(newFish, Is.EquivalentTo(new[] { awarded }));
                Assert.That(caughtEvents.Events, Is.EqualTo(new[] { new FishCaughtEvent(awarded, _actor) }));
                Assert.That(SEntMan.Deleted(lure), Is.True);
                Assert.That(SComp<FishingRodComponent>(_rod).FishingLure, Is.Null);
                TestContext.Progress.WriteLine($"Measured burst lateral then landed {selected}: original nonce={oldNonce}, physical fish={awarded}, pulls={pulls}, releases={releases}, FishCaughtEvent=1.");
            });
        }
        finally
        {
            await Cleanup();
        }
    }

    private HashSet<EntityUid> FishOnFixtureMap()
    {
        var mapUid = SComp<TransformComponent>(_target.EntityId).MapUid;
        HashSet<EntityUid> result = [];
        var query = SEntMan.AllEntityQueryEnumerator<FishComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.MapUid == mapUid)
                result.Add(uid);
        }
        return result;
    }

    // Real species are not test-listener prototypes. Observe the actual directed
    // event for the fixture actor (as in TexasMixedCatchAuthorityTest), without
    // editing the species or injecting an event before/after award.
    private sealed class MeasuredBurstCatchObserver : EntitySystem
    {
        private EntityUid? _actor;
        public List<FishCaughtEvent> Events { get; } = [];

        public override void Initialize()
        {
            SubscribeLocalEvent<FishComponent, FishCaughtEvent>(OnCaught);
        }

        public void Arm(EntityUid actor)
        {
            _actor = actor;
            Events.Clear();
        }

        private void OnCaught(Entity<FishComponent> item, ref FishCaughtEvent args)
        {
            if (_actor is not null && _actor == args.User)
                Events.Add(args);
        }
    }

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
