#nullable enable
using System.Globalization;
using System.Linq;
using System.Numerics;
using Content.Arcane.Server.Bitrunning.Systems;
using Content.Arcane.Server.Fishing;
using Content.Arcane.Server.Fishing.Weather;
using Content.Arcane.Shared.Bitrunning.Components;
using Content.Arcane.Shared.Fishing;
using Content.Arcane.Shared.Fishing.Weather;
using Content.Goobstation.Shared.Fishing.Components;
using Content.Goobstation.Shared.Fishing.Events;
using Content.IntegrationTests.Fixtures;
using Content.Server.GameTicking;
using Content.Shared.EntityTable.EntitySelectors;
using Content.Shared.Hands.EntitySystems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Arcane.Fishing;

/// <summary>
/// A real deployed Texas map and a physical cast onto a fixed test fish. Only the weather draw
/// and test water are controlled; production Texas rules, elapsed clock, tackle and fight are real.
/// </summary>
[TestOf(typeof(FloatCycleSystem))]
public sealed class FishingWeatherCatchTest : GameTest
{
    public override PoolSettings PoolSettings => new()
    {
        Connected = true, DummyTicker = false, Fresh = true, Destructive = true,
        Map = PoolManager.TestMap,
    };

    [TestCase(FishingWeather.Clear, "ArcaneFishingRig", 0f)]
    [TestCase(FishingWeather.Wind, "ArcaneFishingRig", 0.035f)]
    [TestCase(FishingWeather.Rain, "ArcaneFishingRig", 0.11f)]
    [TestCase(FishingWeather.Rain, "TestExternalFloatRod", 0.11f)]
    [TestCase(FishingWeather.Rain, "FishingRod", 0.11f)]
    public async Task SettledBiteAndPlayableFightFollowOneRealMap(FishingWeather kind, string rodId, float pressure)
    {
        const float mean = 3f;
        const string fishId = "TestExternalFloatBass";
        var legacy = rodId == "FishingRod";
        var measured = rodId == "ArcaneFishingRig";
        await Pair.CreateTestMap();
        var quantum = SEntMan.System<QuantumServerSystem>();
        var cycle = SEntMan.System<FloatCycleSystem>();
        var env = SEntMan.System<FishingMapEnvironmentSystem>();
        var hands = SEntMan.System<SharedHandsSystem>();
        var ticker = SEntMan.System<ServerGameTicker>();
        var session = ServerSession!;
        var previous = session.AttachedEntity;
        EntityUid server = default, grid = default, actor = default, rod = default;
        QuantumServerComponent? run = null;
        FloatBiteTimingProbeComponent probe = null!;
        FishingWeatherSchedule model = null!;
        try
        {
            await Server.WaitAssertion(() =>
            {
                var source = SProtoMan.Index<FishingWeatherPrototype>("LoneStarLake");
                var selected = source.Weather.Single(r => r.Kind == kind);
                var calm = source.Weather.Single(r => r.Kind == FishingWeather.Clear);
                Assert.That(selected.LinePressure, Is.EqualTo(pressure));
                Assert.That(selected.DayBite.Count, Is.EqualTo(calm.DayBite.Count));
                Assert.That(selected.NightBite.Count, Is.EqualTo(calm.NightBite.Count));
                var factor = kind == FishingWeather.Rain ? 1.10 : 1;
                foreach (var (a, b) in selected.DayBite.Zip(calm.DayBite).Concat(selected.NightBite.Zip(calm.NightBite)))
                    Assert.That(a, Is.EqualTo(b * factor).Within(1e-10));
                Assert.That(calm.DayBite.Distinct().Count(), Is.GreaterThan(2), "Retain the day and night profile.");
                Assert.That(calm.NightBite.Distinct().Count(), Is.GreaterThan(2));

                // Limit the selection to this one unmodified rule. No fictitious byte, local time,
                // forced catch deadline, edited fish difficulty, or naked environment component.
                var fixedModel = FormattableString.Invariant($"""
                    - type: fishingWeather
                      id: LoneStarLake
                      utcOffsetMinutes: {source.UtcOffsetMinutes}
                      sunriseMinute: {source.SunriseMinute}
                      sunsetMinute: {source.SunsetMinute}
                      weatherWindowMinutes: {source.WeatherWindowMinutes}
                      weather:
                      - kind: {kind}
                        weight: 1
                        linePressure: {selected.LinePressure}
                        dayBite: [{Curve(selected.DayBite)}]
                        nightBite: [{Curve(selected.NightBite)}]
                    """);
                var changed = new Dictionary<Type, HashSet<string>>();
                SProtoMan.LoadString(fixedModel, overwrite: true, changed: changed);
                SProtoMan.ReloadPrototypes(changed);
                model = SProtoMan.Index<FishingWeatherPrototype>("LoneStarLake").CreateSchedule();

                server = SSpawnAtPosition(null, TestMap!.GridCoords);
                run = SEntMan.AddComponent<QuantumServerComponent>(server);
                Assert.That(quantum.TryColdBoot(server, "LoneStarLake"), Is.True);
                grid = run.DomainGridUid!.Value;
                var origin = new EntityCoordinates(grid, new Vector2(7.5f, 11.5f));
                var map = SEntMan.System<SharedMapSystem>();
                var gridComp = SComp<MapGridComponent>(grid);
                for (var x = 8; x <= 12; x++)
                {
                    var existing = map.GetAnchoredEntities(grid, gridComp, new Vector2i(x, 11));
                    EntityUid? old = null;
                    foreach (var uid in existing)
                    {
                        if (SEntMan.HasComponent<FishingSpotComponent>(uid))
                            old = uid;
                    }
                    Assert.That(old, Is.Not.Null);
                    SEntMan.DeleteEntity(old!.Value);
                    var water = SSpawnAtPosition("TestExternalFloatWater",
                        new EntityCoordinates(grid, new Vector2(x + 0.5f, 11.5f)));
                    var spot = SComp<FishingSpotComponent>(water);
                    spot.FishList = new EntSelector { Id = fishId };
                    spot.FishDefaultTimer = mean;
                    spot.FishTimerVariety = 0;
                }

                actor = SSpawnAtPosition("MobHuman", origin);
                Server.PlayerMan.SetAttachedEntity(session, actor);
                rod = SSpawnAtPosition(rodId, origin);
                Assert.That(hands.TryPickup(actor, rod, animate: false), Is.True);
                if (measured)
                {
                    Install(FishingRigSlot.Body, "ArcaneFishingBodyWood");
                    Install(FishingRigSlot.Reel, "ArcaneFishingTackleReelOpenSpin");
                    Install(FishingRigSlot.Line, "ArcaneFishingTackleLineMono");
                    Install(FishingRigSlot.Terminal, "ArcaneFishingTackleHookBarbed");
                    Install(FishingRigSlot.Float, "ArcaneFishingTackleFloatPear");
                }
                probe = SEntMan.AddComponent<FloatBiteTimingProbeComponent>(actor);
                probe.Rod = rod;
                probe.Legacy = legacy;

                void Install(FishingRigSlot slot, string id)
                {
                    var part = SSpawnAtPosition(id, origin);
                    Assert.That(hands.TryPickupAnyHand(actor, part, animate: false), Is.True);
                    Assert.That(SEntMan.System<FishingRigSystem>().TryInstall(actor, rod, slot, part, null), Is.True);
                }
            });
            await Pair.RunTicksSync(3);
            await Server.WaitAssertion(() =>
            {
                Assert.That(env.TryGetConditions(SComp<TransformComponent>(actor).MapID, out var actual), Is.True);
                Assert.That(actual.Weather, Is.EqualTo(kind));
                Assert.That(env.TryGetConditions(SComp<TransformComponent>(server).MapID, out _), Is.False);
                var action = new ThrowFishingLureActionEvent
                {
                    Performer = actor, Target = new EntityCoordinates(grid, new Vector2(12.5f, 11.5f)),
                };
                SEntMan.EventBus.RaiseLocalEvent(rod, action);
                Assert.That(SComp<FishingRodComponent>(rod).FishingLure, Is.Not.Null);
            });

            var settled = false;
            for (var i = 0; i < 80 && !settled; i++)
            {
                await Pair.RunTicksSync(4);
                await Server.WaitAssertion(() => settled = probe.SettledAt.HasValue);
            }
            await Server.WaitAssertion(() =>
            {
                Assert.That(probe.SettledAt, Is.Not.Null, "Actual physical settlement is required.");
                var time = probe.SettledAt!.Value;
                var sampled = model.GetConditions(time - ticker.RoundStartTimeSpan, unchecked((uint) ticker.RoundId));
                var expected = Math.Clamp(mean / (float) sampled.BiteMultiplier, 0.1f, 45f);
                Assert.That((probe.Deadline!.Value - time).TotalSeconds, Is.EqualTo(expected).Within(0.00001));
                if (!legacy)
                    return;
                var active = SComp<ActiveFishingRodComponent>(rod);
                Assert.That(active.Fish?.Id, Is.EqualTo(fishId));
                var fish = SProtoMan.Index<EntityPrototype>(fishId);
                Assert.That(fish.TryComp<FishComponent>(out var baseFish, SEntMan.ComponentFactory), Is.True);
                Assert.That(active.FishDifficulty, Is.EqualTo(baseFish!.FishDifficulty * (1f + pressure)).Within(1e-6));
                Assert.That(cycle.GetState(actor), Is.Null);
            });
            if (legacy)
                return;

            var struck = false;
            for (var i = 0; i < 240 && !struck; i++)
            {
                await Server.WaitAssertion(() =>
                {
                    var state = cycle.GetState(actor)!.Value;
                    if (state.Phase != FloatPhase.Nibble)
                        return;
                    var now = SGameTiming.CurTime;
                    var (pos, _) = FloatStrikeTiming.Sample(now, state.NibbleStartedAt, state.NibbleEndsAt);
                    var (a, b) = FloatStrikeTiming.SampleZone(now, state.NibbleStartedAt, state.StrikeZoneMin, state.StrikeZoneMax);
                    if (!FloatStrikeTiming.IsInside(pos, a, b))
                        return;
                    Assert.That(hands.TryUseItemInHand(actor), Is.True);
                    Assert.That(cycle.GetState(actor)?.Phase, Is.EqualTo(FloatPhase.Strike));
                    struck = true;
                });
                if (!struck)
                    await Pair.RunTicksSync(4);
            }
            Assert.That(struck, Is.True);
            await Pair.RunTicksSync(1);

            float previousLoad = 0;
            TimeSpan start = default;
            await Server.WaitAssertion(() =>
            {
                previousLoad = cycle.GetState(actor)!.Value.Tension;
                start = SGameTiming.CurTime;
            });
            await Pair.RunTicksSync(8);
            await Server.WaitAssertion(() =>
            {
                var actual = cycle.GetState(actor)!.Value;
                Assert.That(actual.Phase, Is.EqualTo(FloatPhase.Fight));
                var elapsed = (SGameTiming.CurTime - start).TotalSeconds;
                Assert.That(actual.Tension, Is.EqualTo(previousLoad + (pressure - 0.15) * elapsed).Within(1e-5));
                if (measured)
                {
                    var load = cycle.GetMeasuredDragState(actor)!.Value.Load!.Value;
                    // The native fixture's Bass inherits the existing BaseFish
                    // difficulty of .029. Weather changes the normalized demand,
                    // while the same authored species strength scales real force.
                    var demand = cycle.GetMeasuredDemandState(actor)!.Value;
                    Assert.That(demand.Difficulty, Is.EqualTo(0.029f));
                    Assert.That(demand.Scale, Is.EqualTo(1.18).Within(0.000001));
                    Assert.That(load.LoadKgf, Is.EqualTo(0.90 * actual.Tension / 0.95 * 1.18).Within(0.0001));
                    Assert.That(load.Failure, Is.EqualTo(FishingRodFailure.None));
                }
            });

            // Show that rain isn't an unavoidable break even on the weakest starter rig. Use the
            // real continuous intent path; do not lower rod difficulty, extend the fight, or move the lure by hand.
            var awarded = false;
            for (var i = 0; i < 150 && !awarded; i++)
            {
                await Server.WaitAssertion(() =>
                {
                    var state = cycle.GetState(actor)!.Value;
                    if (state.Phase == FloatPhase.Ready)
                    {
                        Assert.That(hands.TryUseItemInHand(actor), Is.True);
                        Assert.That(cycle.GetState(actor), Is.Null);
                        awarded = true;
                        return;
                    }
                    Assert.That(state.Phase, Is.EqualTo(FloatPhase.Fight));
                    var pull = measured
                        ? cycle.GetMeasuredDragState(actor)!.Value.Load!.Value.LoadKgf < 0.90 * 0.65 / 0.95
                        : state.Tension < 0.65f;
                    Assert.That(cycle.TryIntent(actor, state.Nonce,
                        pull ? FloatIntent.Pull : FloatIntent.Release), Is.True);
                });
                if (!awarded)
                    await Pair.RunTicksSync(8);
            }
            Assert.That(awarded, Is.True, "Correctly easing the starter tackle must still land the fish.");
            await Server.WaitAssertion(() =>
            {
                var matches = 0;
                var query = SEntMan.AllEntityQueryEnumerator<FishComponent, TransformComponent, MetaDataComponent>();
                while (query.MoveNext(out _, out _, out var xform, out var meta))
                {
                    if (xform.GridUid == grid && meta.EntityPrototype?.ID == fishId)
                        matches++;
                }
                Assert.That(matches, Is.EqualTo(1));
            });
        }
        finally
        {
            await Server.WaitPost(() =>
            {
                if (session.AttachedEntity == actor)
                    Server.PlayerMan.SetAttachedEntity(session, previous);
                if (run?.DomainMapUid is not null)
                    quantum.StopDomain((server, run), immediate: true);
            });
        }

        static string Curve(IEnumerable<double> points) =>
            string.Join(", ", points.Select(p => p.ToString("R", CultureInfo.InvariantCulture)));
    }
}
