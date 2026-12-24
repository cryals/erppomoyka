#nullable enable
using Content.Arcane.Server.Fishing;
using Content.Arcane.Shared.Fishing;
using Content.Goobstation.Shared.Fishing.Components;
using Content.Shared.EntityTable.EntitySelectors;
using Content.Shared.Random.Helpers;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._Arcane.Fishing;

public sealed partial class FloatCycleTest
{
    [TestCase(0.8f, 0.5f, false, 0f, 0.3f)]
    [TestCase(0.8f, 0.5f, true, 1f, 1.9f)]
    [TestCase(0.1f, 0f, true, 0f, 0.7f)]
    [TestCase(0.2f, -1f, false, 0f, 0.2f)]
    [TestCase(float.NaN, float.PositiveInfinity, false, 1f, 0.1f)]
    [TestCase(0.2f, float.MaxValue, false, 0f, 0.1f)]
    [TestCase(44.9f, float.MaxValue, true, 1f, 45f)]
    public void MeasuredBiteDelayClampsMalformedDataAndPreservesCautiousWait(
        float mean, float spread, bool cautious, float sample, float expected)
    {
        Assert.That(FloatCycleSystem.GetMeasuredBiteDelay(mean, spread, cautious, sample),
            Is.EqualTo(expected).Within(0.00001f));
    }

    [TestCase("legacy", false)]
    [TestCase("B2", false)]
    [TestCase("measured", false)]
    [TestCase("measured", true)]
    public async Task NativeSettlementUsesTheExpectedTimerAndPreservesTheStrikeWindow(string mode, bool cautious)
    {
        var measured = mode == "measured";
        var legacy = mode == "legacy";
        const float mean = 0.8f;
        const float spread = 0.5f;
        await Pair.CreateTestMap();
        try
        {
            await Arrange(longCast: true, rodPrototype: measured ? "ArcaneFishingRig" : legacy ? "FishingRod" : "TestExternalFloatRod");
            FloatBiteTimingProbeComponent probe = null!;
            await Server.WaitAssertion(() =>
            {
                if (measured)
                    AssembleMeasuredFloat("ArcaneFishingTackleReelOpenSpin");

                var grid = _target.EntityId;
                var gridComp = SComp<MapGridComponent>(grid);
                var maps = SEntMan.System<SharedMapSystem>();
                // The normal cast can settle anywhere in the final cells of this test profile.
                for (var x = 8; x <= 12; x++)
                foreach (var uid in maps.GetAnchoredEntities(grid, gridComp, new Vector2i(x, 11)))
                {
                    if (!SEntMan.TryGetComponent(uid, out FishingSpotComponent? spot))
                        continue;
                    spot.FishDefaultTimer = mean;
                    spot.FishTimerVariety = spread;
                    spot.FishList = new EntSelector { Id = cautious ? "ArcaneFishWhiteCrappie" : "TestExternalFloatBass" };
                }

                probe = SEntMan.AddComponent<FloatBiteTimingProbeComponent>(_actor);
                probe.Rod = _rod;
                probe.Legacy = legacy;
                Cast(_target);
            });
            if (legacy)
            {
                var ready = false;
                for (var i = 0; i < 30 && !ready; i++)
                {
                    await Pair.RunTicksSync(16);
                    await Server.WaitAssertion(() => ready = probe.SettledAt.HasValue);
                }

                await Server.WaitAssertion(() =>
                {
                    Assert.That(probe.SettledAt, Is.Not.Null);
                    Assert.That(probe.Deadline, Is.Not.Null);
                    var expected = TimeSpan.FromSeconds(mean + (2f * probe.Draw - 1f) * spread);
                    Assert.That((probe.Deadline!.Value - probe.SettledAt!.Value).TotalSeconds,
                        Is.EqualTo(expected.TotalSeconds).Within(0.00001));
                    Assert.That(Cycle.GetState(_actor), Is.Null, "Legacy cast must not enter the external cycle.");
                });
                return;
            }

            await WaitFor(FloatPhase.Nibble);
            await Server.WaitAssertion(() =>
            {
                Assert.That(probe.SettledAt, Is.Not.Null, "The probe must observe actual physical settlement.");
                var timing = Server.ResolveDependency<IGameTiming>();
                var state = Cycle.GetState(_actor)!.Value;
                var expected = measured
                    ? Math.Clamp(mean + (2f * probe.Draw - 1f) * spread, 0.1f, 45f) + (cautious ? 0.6f : 0f)
                    : mean;
                Assert.That(probe.Deadline, Is.Not.Null);
                Assert.That((probe.Deadline!.Value - probe.SettledAt!.Value).TotalSeconds,
                    Is.EqualTo(expected).Within(0.00001));
                var actual = (state.NibbleStartedAt - probe.SettledAt!.Value).TotalSeconds;
                Assert.That(actual, Is.InRange(expected - 0.00001, expected + timing.TickPeriod.TotalSeconds + 0.00001));
                Assert.That(state.NibbleEndsAt - state.NibbleStartedAt, Is.EqualTo(FloatStrikeTiming.NibbleDuration));
                Assert.That(Rewards(), Is.Empty);
            });
        }
        finally
        {
            await Cleanup();
        }
    }
}

[RegisterComponent]
public sealed partial class FloatBiteTimingProbeComponent : Component
{
    public EntityUid Rod;
    public bool Legacy;
    public TimeSpan? SettledAt;
    public TimeSpan? Deadline;
    public float Draw;
}

/// <summary>
/// Observes the same simulation tick as normal physics/zone settlement, not a second fake cast.
/// </summary>
public sealed partial class FloatBiteTimingProbeSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;

    public override void Initialize()
    {
        UpdatesAfter.Add(typeof(SharedPhysicsSystem));
        if (EntityManager.TrySystem<FishingZoneSystem>(out _))
            UpdatesAfter.Add(typeof(FishingZoneSystem));
    }

    public override void Update(float frameTime)
    {
        var query = EntityQueryEnumerator<FloatBiteTimingProbeComponent>();
        while (query.MoveNext(out var actor, out var probe))
        {
            if (probe.SettledAt != null || !TryComp<FishingRodComponent>(probe.Rod, out var rod) ||
                rod.FishingLure is not { } lure)
                continue;

            if (probe.Legacy)
            {
                if (!TryComp<ActiveFishingRodComponent>(probe.Rod, out var active) ||
                    active.Fisher != actor || active.FishingStartTime is not { } deadline)
                    continue;

                probe.SettledAt = _timing.CurTime;
                probe.Deadline = deadline;
                probe.Draw = SharedRandomExtensions.PredictedRandom(_timing, GetNetEntity(probe.Rod)).NextFloat();
                continue;
            }

            if (!EntityManager.TrySystem<FloatCycleSystem>(out var cycle) ||
                cycle.GetSettledBiteDeadline(actor) is not { } externalDeadline)
                continue;

            probe.Deadline = externalDeadline;
            probe.SettledAt = _timing.CurTime;
            probe.Draw = SharedRandomExtensions.PredictedRandom(_timing, GetNetEntity(probe.Rod), GetNetEntity(lure)).NextFloat();
        }
    }
}
