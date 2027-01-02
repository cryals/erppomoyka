#nullable enable
using System.Globalization;
using System.Linq;
using System.Numerics;
using Content.Arcane.Client.Fishing;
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

/// <summary>One controlled native water and weather model, real float replacement and physical catches.
/// No changes to public catch probabilities, species behavior or deadlines.</summary>
[TestOf(typeof(FloatCycleSystem))]
public sealed class FishingWeatherFloatPresentationTest : GameTest
{
    public override PoolSettings PoolSettings => new()
    {
        Connected = true, DummyTicker = false, Fresh = true, Destructive = true,
        Map = PoolManager.TestMap,
    };

    [TestCase(FishingWeather.Clear, true)]
    [TestCase(FishingWeather.Clear, false)]
    [TestCase(FishingWeather.Wind, true)]
    public async Task OriginalPencilChangesOnlyCalmCautiousPresentation(FishingWeather kind, bool mixed)
    {
        const float mean = 3f;
        const string fishId = "ArcaneFishWhiteCrappie";
        await Pair.CreateTestMap();
        var quantum = SEntMan.System<QuantumServerSystem>();
        var cycle = SEntMan.System<FloatCycleSystem>();
        var rigs = SEntMan.System<FishingRigSystem>();
        var env = SEntMan.System<FishingMapEnvironmentSystem>();
        var hands = SEntMan.System<SharedHandsSystem>();
        var ticker = SEntMan.System<ServerGameTicker>();
        var session = ServerSession!;
        var previous = session.AttachedEntity;
        EntityUid server = default, grid = default, actor = default, rod = default;
        EntityUid pear = default, pencil = default;
        EntityCoordinates origin = default;
        FishingFloatRigSnapshot original = default;
        FishingWeatherSchedule model = null!;
        QuantumServerComponent? run = null;
        FloatBiteTimingProbeComponent probe = null!;
        var waterOriginals = new List<EntityUid>();
        try
        {
            await Server.WaitAssertion(() =>
            {
                var source = SProtoMan.Index<FishingWeatherPrototype>("LoneStarLake");
                var selected = source.Weather.Single(r => r.Kind == kind);
                Assert.That(selected.LinePressure, Is.EqualTo(kind == FishingWeather.Clear ? 0f : 0.035f));
                // Select a real authored weather rule, retaining the actual curves and clock.
                // The test-only singleton table determines species without replacing the runtime draw.
                var fixture = FormattableString.Invariant($"""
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
                    - type: entityTable
                      id: TestFloatShapeWhiteCrappie
                      table: !type:GroupSelector
                        children:
                        - id: ArcaneFishWhiteCrappie
                    """);
                var changed = new Dictionary<Type, HashSet<string>>();
                SProtoMan.LoadString(fixture, overwrite: true, changed: changed);
                SProtoMan.ReloadPrototypes(changed);
                model = SProtoMan.Index<FishingWeatherPrototype>("LoneStarLake").CreateSchedule();
                var fish = SProtoMan.Index<EntityPrototype>(fishId);
                Assert.That(fish.TryComp<MeasuredFloatFishBehaviorComponent>(out var behavior, SEntMan.ComponentFactory), Is.True);
                Assert.That(behavior!.CautiousBite, Is.True);

                server = SSpawnAtPosition(null, TestMap!.GridCoords);
                run = SEntMan.AddComponent<QuantumServerComponent>(server);
                Assert.That(quantum.TryColdBoot(server, "LoneStarLake"), Is.True);
                grid = run.DomainGridUid!.Value;
                origin = new EntityCoordinates(grid, new Vector2(7.5f, 11.5f));
                var map = SEntMan.System<SharedMapSystem>();
                var gridComp = SComp<MapGridComponent>(grid);
                for (var x = 8; x <= 12; x++)
                {
                    var existing = map.GetAnchoredEntities(grid, gridComp, new Vector2i(x, 11));
                    EntityUid? old = null;
                    foreach (var uid in existing)
                    {
                        if (SEntMan.HasComponent<FishingSpotComponent>(uid))
                        {
                            Assert.That(old, Is.Null);
                            old = uid;
                        }
                    }
                    Assert.That(old, Is.Not.Null);
                    SEntMan.DeleteEntity(old!.Value);
                    var water = SSpawnAtPosition("TestExternalFloatWater",
                        new EntityCoordinates(grid, new Vector2(x + 0.5f, 11.5f)));
                    waterOriginals.Add(water);
                    var spot = SComp<FishingSpotComponent>(water);
                    spot.FishList = new EntSelector { Id = fishId };
                    if (mixed)
                        spot.MixedCatchTable = "TestFloatShapeWhiteCrappie";
                    else
                        spot.MixedCatchTable = null;
                    spot.FishDefaultTimer = mean;
                    spot.FishTimerVariety = 0;
                }

                actor = SSpawnAtPosition("MobHuman", origin);
                Server.PlayerMan.SetAttachedEntity(session, actor);
                rod = SSpawnAtPosition("ArcaneFishingRig", origin);
                Assert.That(hands.TryPickup(actor, rod, animate: false), Is.True);
                Install(FishingRigSlot.Body, "ArcaneFishingBodyWood");
                Install(FishingRigSlot.Reel, "ArcaneFishingTackleReelOpenSpin");
                Install(FishingRigSlot.Line, "ArcaneFishingTackleLineMono");
                Install(FishingRigSlot.Terminal, "ArcaneFishingTackleHookBarbed");
                pear = Install(FishingRigSlot.Float, "ArcaneFishingTackleFloatPear");
                // The second original exists before either cast; no item is generated by a swap.
                pencil = SSpawnAtPosition("ArcaneFishingTackleFloatPencil", origin);
                Assert.That(rigs.TryCaptureFloatRig(rod, out original), Is.True);
                Assert.That(original.Float, Is.EqualTo(pear));
                probe = SEntMan.AddComponent<FloatBiteTimingProbeComponent>(actor);
                probe.Rod = rod;
            });

            await Pair.RunTicksSync(3);
            var expectedPencilPause = kind == FishingWeather.Clear ? 0f : 0.6f;
            var first = await Catch(pear, 0.6f);
            await Server.WaitAssertion(() =>
            {
                Assert.That(hands.TryPickupAnyHand(actor, pencil, animate: false), Is.True);
                Assert.That(rigs.TryInstall(actor, rod, FishingRigSlot.Float, pencil, pear), Is.True);
                if (hands.IsHolding(actor, pear))
                    Assert.That(hands.TryDrop(actor, pear), Is.True);
                CheckParts(pencil);
                Assert.That(SEntMan.Deleted(pear), Is.False);
            });
            await Pair.RunTicksSync(Pair.SecondsToTicks(3)); // normal native recast cooldown
            var second = await Catch(pencil, expectedPencilPause);

            await Server.WaitAssertion(() =>
            {
                Assert.That(second.Fish, Is.Not.EqualTo(first.Fish));
                Assert.That(second.Lure, Is.Not.EqualTo(first.Lure));
                Assert.That(second.Nonce, Is.Not.EqualTo(first.Nonce));
                Assert.That(SEntMan.Deleted(first.Lure), Is.True);
                Assert.That(SEntMan.Deleted(second.Lure), Is.True);
                Assert.That(FishOnGrid(), Does.Contain(first.Fish).And.Contain(second.Fish));
                Assert.That(first.Extra - second.Extra, Is.EqualTo(0.6f - expectedPencilPause)
                    .Within(2 * SGameTiming.TickPeriod.TotalSeconds));
                CheckParts(pencil);
                TestContext.WriteLine($"Actual {kind}/{mixed} float A/B: same rod {rod}, same four original parts, " +
                    $"Pear {pear} extra={first.Extra:F3}s, Pencil {pencil} extra={second.Extra:F3}s; physical Crappie {first.Fish}/{second.Fish}.");
            });

            EntityUid Install(FishingRigSlot slot, string id)
            {
                var part = SSpawnAtPosition(id, origin);
                Assert.That(hands.TryPickupAnyHand(actor, part, animate: false), Is.True);
                Assert.That(rigs.TryInstall(actor, rod, slot, part, null), Is.True);
                return part;
            }

            void CheckParts(EntityUid expectedFloat)
            {
                Assert.That(hands.TryGetActiveItem(actor, out var active) && active == rod, Is.True);
                Assert.That(SComp<TransformComponent>(actor).Coordinates, Is.EqualTo(origin));
                Assert.That(rigs.TryCaptureFloatRig(rod, out var current), Is.True);
                Assert.That(current, Is.EqualTo(original with { Float = expectedFloat }));
                Assert.That(SEntMan.Deleted(pear) || SEntMan.Deleted(pencil), Is.False);
                Assert.That(waterOriginals.All(uid => !SEntMan.Deleted(uid)), Is.True);
            }

            HashSet<EntityUid> FishOnGrid()
            {
                var result = new HashSet<EntityUid>();
                var query = SEntMan.AllEntityQueryEnumerator<FishComponent, TransformComponent, MetaDataComponent>();
                while (query.MoveNext(out var uid, out _, out var xform, out var meta))
                    if (xform.GridUid == grid && meta.EntityPrototype?.ID == fishId)
                        result.Add(uid);
                return result;
            }

            async Task<(EntityUid Fish, EntityUid Lure, uint Nonce, double Extra)> Catch(EntityUid expectedFloat, float expectedPause)
            {
                HashSet<EntityUid> baseline = null!;
                EntityUid lure = default;
                uint nonce = 0;
                double expectedBase = 0;
                double actualExtra = 0;
                await Server.WaitAssertion(() =>
                {
                    CheckParts(expectedFloat);
                    Assert.That(cycle.GetState(actor), Is.Null);
                    Assert.That(env.TryGetConditions(SComp<TransformComponent>(actor).MapID, out var actual), Is.True);
                    Assert.That(actual.Weather, Is.EqualTo(kind));
                    baseline = FishOnGrid();
                    probe.SettledAt = null;
                    probe.Deadline = null;
                    var action = new ThrowFishingLureActionEvent
                    {
                        Performer = actor, Target = new EntityCoordinates(grid, new Vector2(12.5f, 11.5f)),
                    };
                    SEntMan.EventBus.RaiseLocalEvent(rod, action);
                    lure = SComp<FishingRodComponent>(rod).FishingLure!.Value;
                    nonce = cycle.GetState(actor)!.Value.Nonce;
                    Assert.That(cycle.GetState(actor)?.Phase, Is.EqualTo(FloatPhase.Cast));
                });
                var struck = false;
                for (var i = 0; i < Pair.SecondsToTicks(20) && !struck; i++)
                {
                    await Pair.RunTicksSync(1);
                    await Server.WaitAssertion(() =>
                    {
                        var state = cycle.GetState(actor)!.Value;
                        Assert.That(state.Nonce, Is.EqualTo(nonce));
                        Assert.That(FishOnGrid(), Is.EquivalentTo(baseline));
                        if (state.Phase != FloatPhase.Nibble)
                            return;
                        Assert.That(probe.SettledAt, Is.Not.Null);
                        Assert.That(probe.Deadline, Is.Not.Null);
                        var sampled = model.GetConditions(probe.SettledAt!.Value - ticker.RoundStartTimeSpan,
                            unchecked((uint)ticker.RoundId));
                        Assert.That(sampled.Weather, Is.EqualTo(kind));
                        expectedBase = Math.Clamp(mean / (float)sampled.BiteMultiplier, 0.1f, 45f);
                        Assert.That((probe.Deadline!.Value - probe.SettledAt.Value).TotalSeconds,
                            Is.EqualTo(expectedBase + (mixed ? 0f : expectedPause)).Within(0.00001));
                        actualExtra = (state.NibbleStartedAt - probe.SettledAt.Value).TotalSeconds - expectedBase;
                        Assert.That(actualExtra, Is.EqualTo(expectedPause).Within(SGameTiming.TickPeriod.TotalSeconds + 0.00001));
                        Assert.That(state.NibbleEndsAt - state.NibbleStartedAt, Is.EqualTo(FloatStrikeTiming.NibbleDuration));
                        var now = SGameTiming.CurTime;
                        var (pos, _) = FloatStrikeTiming.Sample(now, state.NibbleStartedAt, state.NibbleEndsAt);
                        var (a, b) = FloatStrikeTiming.SampleZone(now, state.NibbleStartedAt, state.StrikeZoneMin, state.StrikeZoneMax);
                        if (!FloatStrikeTiming.IsInside(pos, a, b))
                            return;
                        Assert.That(hands.TryUseItemInHand(actor), Is.True);
                        Assert.That(cycle.GetState(actor)?.Phase, Is.EqualTo(FloatPhase.Strike));
                        struck = true;
                    });
                }
                Assert.That(struck, Is.True);
                await Pair.RunTicksSync(1);
                var ready = false;
                for (var i = 0; i < 80 && !ready; i++)
                {
                    var intent = FloatIntent.Neutral;
                    await Server.WaitAssertion(() =>
                    {
                        var state = cycle.GetState(actor)!.Value;
                        Assert.That(state.Nonce, Is.EqualTo(nonce));
                        Assert.That(FishOnGrid(), Is.EquivalentTo(baseline));
                        ready = state.Phase == FloatPhase.Ready;
                        if (ready)
                            return;
                        Assert.That(state.Phase, Is.EqualTo(FloatPhase.Fight));
                        intent = state.Tension < 0.65f ? FloatIntent.Pull : FloatIntent.Release;
                    });
                    if (!ready)
                    {
                        await Client.WaitPost(() => CEntMan.EntityNetManager.SendSystemNetworkMessage(new FloatCycleInputEvent(nonce, intent)));
                        await Pair.RunTicksSync(8);
                    }
                }
                Assert.That(ready, Is.True);
                EntityUid fish = default;
                await Server.WaitAssertion(() =>
                {
                    Assert.That(hands.TryUseItemInHand(actor), Is.True);
                    fish = FishOnGrid().Except(baseline).Single();
                    Assert.That(SEntMan.Deleted(fish), Is.False);
                    Assert.That(cycle.GetState(actor), Is.Null);
                    Assert.That(cycle.TryIntent(actor, nonce, FloatIntent.Pull), Is.False);
                    CheckParts(expectedFloat);
                });
                await Pair.RunTicksSync(6);
                await Client.WaitAssertion(() => Assert.That(CEntMan.System<FloatCycleClientSystem>().LastOutcome, Is.EqualTo(FloatOutcome.Landed)));
                await Server.WaitAssertion(() =>
                {
                    Assert.That(FishOnGrid().Except(baseline), Is.EquivalentTo(new[] { fish }));
                    Assert.That(SEntMan.Deleted(lure), Is.True);
                });
                return (fish, lure, nonce, actualExtra);
            }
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
