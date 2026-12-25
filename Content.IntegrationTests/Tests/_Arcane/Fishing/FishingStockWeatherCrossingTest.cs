// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Linq;
using System.Globalization;
using Content.Arcane.Server.Fishing.Weather;
using Content.Arcane.Shared.Fishing.Weather;
using Content.Server.GameTicking;
using Robust.Shared.Prototypes;
using System.Numerics;
using Content.Arcane.Server.Bitrunning.Systems;
using Content.Arcane.Server.Fishing;
using Content.Arcane.Shared.Bitrunning.Components;
using Content.Goobstation.Shared.Fishing.Components;
using Content.Goobstation.Shared.Fishing.Events;
using Content.IntegrationTests.Fixtures;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Throwing;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.UnitTesting.Pool;

namespace Content.IntegrationTests.Tests._Arcane.Fishing;

[TestOf(typeof(FishingZoneSystem))]
public sealed class FishingStockWeatherCrossingTest : GameTest
{
    // Fixture-local seed for stock table selection, not a forced species, and no
    // change to the stock per-tick struggle logic.
    public override PoolSettings PoolSettings => new() { Connected = true, DummyTicker = false, Fresh = true, Destructive = true, ServerSeed = 47301, Map = PoolManager.TestMap };

    [TestCase("LoneStarLake", "ArcaneLoneStarCoveFishingWater", 7.5f, 11.5f, 11.5f)]
    [TestCase("LoneStarLake", "ArcaneLoneStarDamFishingWater", 28.5f, 13.5f, 24.5f)]
    public async Task StockBankKeepsOneRealCatchAcrossAnActualWeatherFront(
        string domain, string expectedWater, float originX, float originY, float aimX)
    {
        await Pair.CreateTestMap();
        var quantum = SEntMan.System<QuantumServerSystem>();
        var hands = SEntMan.System<SharedHandsSystem>();
        var zones = SEntMan.System<FishingZoneSystem>();
        var session = ServerSession!;
        EntityUid server = default;
        EntityUid grid = default;
        EntityUid fisher = default;
        EntityUid rod = default;
        EntityUid lure = default;
        EntityUid? previousAttachment = null;
        QuantumServerComponent? run = null;
        HashSet<EntityUid> baseline = [];
        string? selected = null;
        var env = SEntMan.System<FishingMapEnvironmentSystem>();
        var ticker = SEntMan.System<ServerGameTicker>();
        FloatBiteTimingProbeComponent probe = null!;
        FishingWeatherSchedule model = null!;
        FishingConditions? atSettlement = null;
        FishingWeather? changedTo = null;
        var pulses = 0;
        var cadence = Pair.SecondsToTicks(0.095f);

        try
        {
            await Server.WaitAssertion(() =>
            {
                Assert.That(cadence * SGameTiming.TickPeriod.TotalSeconds, Is.InRange(0.095, 0.105));
                var profile = SProtoMan.Index<FishingWeatherPrototype>(domain);
                // Only advance the clock faster for this isolated in-round server.
                // All public weights, day/night bite curves and line loads remain unchanged.
                var rules = string.Join("\n", profile.Weather.Select(rule => FormattableString.Invariant($"""
                    - kind: {rule.Kind}
                      weight: {rule.Weight}
                      linePressure: {rule.LinePressure}
                      dayBite: [{Curve(rule.DayBite)}]
                      nightBite: [{Curve(rule.NightBite)}]
                    """)));
                var definition = FormattableString.Invariant($"""
                    - type: fishingWeather
                      id: {domain}
                      cycleMinutes: 1
                      initialLocalMinute: {profile.InitialLocalMinute}
                      sunriseMinute: {profile.SunriseMinute}
                      sunsetMinute: {profile.SunsetMinute}
                      weatherWindowMinutes: 30
                      weather:
                    """) + "\n  " + rules.Replace("\n", "\n  ");
                var changed = new Dictionary<Type, HashSet<string>>();
                SProtoMan.LoadString(definition, overwrite: true, changed: changed);
                SProtoMan.ReloadPrototypes(changed);
                model = SProtoMan.Index<FishingWeatherPrototype>(domain).CreateSchedule();
                server = SSpawnAtPosition(null, TestMap!.GridCoords);
                run = SEntMan.AddComponent<QuantumServerComponent>(server);
                Assert.That(quantum.TryColdBoot(server, domain), Is.True);
                Assert.That(run.ObjectivePoints, Is.Zero);
                grid = run.DomainGridUid!.Value;
                var origin = new EntityCoordinates(grid, new Vector2(originX, originY));

                // The fixture stages an ordinary connected avatar at the bank.
                // Its membership lets the genuine directed catch event increment
                // the existing Bitrun objective, without also testing netpod login.
                fisher = SSpawnAtPosition("MobHuman", origin);
                previousAttachment = session.AttachedEntity;
                Server.PlayerMan.SetAttachedEntity(session, fisher);
                SEntMan.AddComponent<AvatarConnectionComponent>(fisher).Server = server;
                run.ActiveConnections.Add(fisher);

                // Reuse a rod actually supplied by the loaded domain; move it into
                // pickup range for setup only, without modifying its components.
                var rods = SEntMan.AllEntityQueryEnumerator<FishingRodComponent, TransformComponent, MetaDataComponent>();
                while (rods.MoveNext(out var candidate, out _, out var xform, out var metadata))
                {
                    if (xform.GridUid != grid || metadata.EntityPrototype?.ID != "FishingRod")
                        continue;

                    rod = candidate;
                    break;
                }

                Assert.That(rod, Is.Not.EqualTo(default(EntityUid)), "The domain should supply an ordinary rod.");
                SEntMan.System<SharedTransformSystem>().SetCoordinates(rod, origin);
                Assert.That(hands.TryPickup(fisher, rod, animate: false), Is.True);
                Assert.That(SComp<FishingRodComponent>(rod).ExternalCycle, Is.False);
                Assert.That(zones.TryGetZone(fisher, out _), Is.False, "The fixture starts on the bank, not in fishing water.");
                baseline = FishOnMap(grid);
                probe = SEntMan.AddComponent<FloatBiteTimingProbeComponent>(fisher);
                probe.Rod = rod;
                probe.Legacy = true;

                var action = new ThrowFishingLureActionEvent
                {
                    Performer = fisher,
                    Target = new EntityCoordinates(grid, new Vector2(aimX, originY)),
                };
                SEntMan.EventBus.RaiseLocalEvent(rod, action);
                Assert.That(SComp<FishingRodComponent>(rod).FishingLure, Is.Not.Null);
                lure = SComp<FishingRodComponent>(rod).FishingLure!.Value;
                Assert.That(SEntMan.HasComponent<ThrownItemComponent>(lure), Is.True, "The stock action must create a physical throw.");
                Assert.That(SEntMan.HasComponent<ActiveFisherComponent>(fisher), Is.False);
            });

            // Poll the real server ticks through the untouched 5–35s bite delay.
            var reeling = false;
            for (var elapsed = 0; elapsed < Pair.SecondsToTicks(55) && !reeling; elapsed += cadence)
            {
                await Pair.RunTicksSync(cadence);
                await Server.WaitAssertion(() =>
                {
                    Assert.That(SComp<FishingRodComponent>(rod).FishingLure, Is.EqualTo(lure), "Cast was cancelled before a bite.");
                    reeling = SEntMan.HasComponent<ActiveFisherComponent>(fisher);
                    ObserveTheSameCatch();
                });
            }

            Assert.That(reeling, Is.True, "No ordinary bite after allowing time for landing and the full stock bite interval.");
            await Server.WaitAssertion(() =>
            {
                Assert.That(SEntMan.HasComponent<ThrownItemComponent>(lure), Is.False);
                Assert.That(zones.TryGetZone(lure, out var zone), Is.True);
                Assert.That(SComp<MetaDataComponent>(zone.Owner).EntityPrototype?.ID, Is.EqualTo(expectedWater));
                var active = SComp<ActiveFishingRodComponent>(rod);
                Assert.That(active.Reeling, Is.True);
                Assert.That(active.Fisher, Is.EqualTo(fisher));
                selected = active.Fish?.Id;
                Assert.That(Allowed(expectedWater), Does.Contain(selected));
                Assert.That(run!.ObjectivePoints, Is.Zero);
                Assert.That(FishOnMap(grid), Is.EquivalentTo(baseline));
            });

            var finished = false;
            for (var elapsed = 0; elapsed < Pair.SecondsToTicks(20) && !finished; elapsed += cadence)
            {
                await Server.WaitAssertion(() =>
                {
                    ObserveTheSameCatch();
                    if (!SEntMan.TryGetComponent<ActiveFisherComponent>(fisher, out var active))
                    {
                        finished = true;
                        return;
                    }

                    var before = active.TotalProgress;
                    Assert.That(hands.TryUseItemInHand(fisher), Is.True);
                    // UseInHandInteraction can return true on cooldown. Insist on
                    // actual progress from this input, before another server tick.
                    Assert.That(active.TotalProgress, Is.GreaterThan(before),
                        $"Pulse {pulses + 1} was reported handled but gave no progress.");
                    pulses++;
                });
                if (!finished)
                    await Pair.RunTicksSync(cadence);
            }

            Assert.That(atSettlement, Is.Not.Null);
            Assert.That(changedTo, Is.Not.Null, "A real visible front must cross during the actual cast; an unchanged run is inconclusive.");
            await Server.WaitAssertion(AssertCatch);
            await Pair.RunTicksSync(Pair.SecondsToTicks(1));
            await Server.WaitAssertion(AssertCatch);
            TestContext.Out.WriteLine($"{domain}/{expectedWater}: {atSettlement!.Value.Weather} → {changedTo}; {selected}; {pulses} accepted stock inputs at {cadence} ticks each.");
        }
        finally
        {
            await Server.WaitPost(() =>
            {
                if (fisher != default && session.AttachedEntity == fisher)
                    Server.PlayerMan.SetAttachedEntity(session, previousAttachment);
                if (run?.DomainMapUid is not null)
                {
                    run.ActiveConnections.Remove(fisher);
                    quantum.StopDomain((server, run), immediate: true);
                }
            });
        }

        static string Curve(IEnumerable<double> points) => string.Join(", ",
            points.Select(p => p.ToString("R", CultureInfo.InvariantCulture)));

        void ObserveTheSameCatch()
        {
            if (probe.SettledAt is not {} settled || probe.Deadline is not {} deadline ||
                !SEntMan.TryGetComponent<ActiveFishingRodComponent>(rod, out var active))
                return;
            Assert.That(zones.TryGetZone(lure, out var zone), Is.True);
            Assert.That(SComp<MetaDataComponent>(zone.Owner).EntityPrototype?.ID, Is.EqualTo(expectedWater));
            var mapId = SComp<TransformComponent>(lure).MapID;
            Assert.That(env.TryGetConditions(mapId, out var current), Is.True);
            atSettlement ??= model.GetConditions(settled - ticker.RoundStartTimeSpan, unchecked((uint)ticker.RoundId));
            var before = atSettlement.Value;
            var raw = zone.Comp.FishDefaultTimer + (probe.Draw * 2f - 1f) * zone.Comp.FishTimerVariety;
            var wait = before.BiteMultiplier == 1d ? raw : Math.Clamp(raw / (float)before.BiteMultiplier, 0.1f, 45f);
            Assert.That((deadline - settled).TotalSeconds, Is.EqualTo(wait).Within(0.00002));
            if (!active.Reeling)
                Assert.That(active.FishingStartTime, Is.EqualTo(deadline), "A weather front may not restart this bite.");
            var id = active.Fish!.Value.Id;
            if (selected == null)
                selected = id;
            Assert.That(id, Is.EqualTo(selected), "A weather front may not redraw this fish.");
            var fish = SProtoMan.Index<EntityPrototype>(id);
            Assert.That(fish.TryComp<FishComponent>(out var baseFish, SEntMan.ComponentFactory), Is.True);
            Assert.That(active.FishDifficulty, Is.EqualTo(baseFish!.FishDifficulty * (1f + before.LinePressure)).Within(1e-6));
            var map = SComp<TransformComponent>(lure).MapUid!.Value;
            if (current.Weather != before.Weather && SEntMan.TryGetComponent<FishingSkyComponent>(map, out var sky) &&
                sky.Weather == current.Weather)
                changedTo = current.Weather;
        }

        void AssertCatch()
        {
            Assert.That(pulses, Is.Positive);
            Assert.That(SEntMan.HasComponent<ActiveFisherComponent>(fisher), Is.False);
            Assert.That(SEntMan.HasComponent<ActiveFishingRodComponent>(rod), Is.False);
            Assert.That(SComp<FishingRodComponent>(rod).FishingLure, Is.Null);
            Assert.That(SEntMan.Deleted(lure), Is.True);
            Assert.That(hands.IsHolding(fisher, rod), Is.True);
            Assert.That(run!.ObjectivePoints, Is.EqualTo(1), "Exactly one genuine directed catch event should count.");
            var catches = FishOnMap(grid);
            catches.ExceptWith(baseline);
            Assert.That(catches, Has.Count.EqualTo(1));
            Assert.That(SComp<MetaDataComponent>(catches.Single()).EntityPrototype?.ID, Is.EqualTo(selected));
        }
    }

    private HashSet<EntityUid> FishOnMap(EntityUid grid)
    {
        var mapUid = SComp<TransformComponent>(grid).MapUid;
        HashSet<EntityUid> result = [];
        var query = SEntMan.AllEntityQueryEnumerator<FishComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.MapUid == mapUid)
                result.Add(uid);
        }

        return result;
    }

    private static string[] Allowed(string zone) => zone switch
    {
        "ArcaneLoneStarCoveFishingWater" =>
        [
            "ArcaneFishBlacktailShiner", "ArcaneFishBluegill", "ArcaneFishGoldenShiner", "ArcaneFishGrassPickerel",
            "ArcaneFishGreenSunfish", "ArcaneFishRedearSunfish", "ArcaneFishSpottedBass", "ArcaneFishWhiteCrappie",
        ],
        "ArcaneLoneStarDamFishingWater" =>
        [
            "ArcaneFishBlacktailShiner", "ArcaneFishBluegill", "ArcaneFishChannelCatfish", "ArcaneFishGreenSunfish",
            "ArcaneFishRedearSunfish", "ArcaneFishSmallmouthBuffalo", "ArcaneFishWhiteCrappie",
        ],
        "ArcaneBreezeBayFishingZone" => ["FishBass", "FishBlueFintuna", "FishCat", "FishSilver", "FishTropical"],
        _ => throw new ArgumentOutOfRangeException(nameof(zone)),
    };
}
