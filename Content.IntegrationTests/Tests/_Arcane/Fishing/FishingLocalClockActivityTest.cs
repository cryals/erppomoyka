// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using System.Linq;
using Content.Arcane.Server.Bitrunning.Systems;
using Content.Arcane.Server.Fishing.Weather;
using Content.Arcane.Shared.Bitrunning.Components;
using Content.Arcane.Shared.Fishing.Weather;
using Content.IntegrationTests.Fixtures;
using Content.Server.GameTicking;
using Content.Shared.GameTicking;
using Content.Shared.Light.Components;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.UnitTesting.Pool;

namespace Content.IntegrationTests.Tests._Arcane.Fishing;

/// <summary>Actual source profiles, including dormant location clocks; no draft domain is activated.</summary>
public sealed class FishingLocalClockActivityTest : GameTest
{
    public override PoolSettings PoolSettings => new()
    {
        Connected = false, DummyTicker = false, Fresh = true, Destructive = true,
        Map = PoolManager.TestMap,
    };

    private static readonly string[] Regions =
    [
        "LoneStarLake", "LesniVilaFishery", "MudwaterRiver", "RockyLake", "EmeraldLake",
        "NeherrinRiver", "GhentTerneuzenCanal", "CreuseRiver", "FalconLake", "Everglades",
        "TiberRiver", "WhiteMooseLake", "QuanchkinLake", "SaintCroixLake", "SanJoaquinDelta",
        "KaniqCreek", "SanderBaggerseeLake", "DniproRiver", "SelengeRiver", "WeepingWillowFishery",
        "BlueCrabIsland", "MakuMakuLake", "MarronRiver", "AmazonianMaze", "CongoRiver", "KaijiNoRi",
        "SkarlandFjord", "NoomaaKudaAtholhu",
    ];

    [Test]
    public async Task EveryAuthoredClockAndWeatherHasMildContinuousLocalActivity()
    {
        await Server.WaitAssertion(() =>
        {
            var profiles = SProtoMan.EnumeratePrototypes<FishingWeatherPrototype>()
                .Where(p => p.ID != "TestFishingEnvironmentClockProfile").ToArray();
            Assert.That(profiles.Select(p => p.ID), Is.EquivalentTo(Regions));
            Assert.That(profiles.Select(p => (p.CycleMinutes,p.InitialLocalMinute,p.SunriseMinute,p.SunsetMinute)).Distinct().Count(),
                Is.EqualTo(Regions.Length), "Every region has its own in-game local clock tuple.");
            Assert.That(profiles.Where(p => !p.Draft).Select(p => p.ID),
                Is.EquivalentTo(new[] { "LoneStarLake","MudwaterRiver","LesniVilaFishery" }));
            Assert.That(profiles.Where(p => p.ID is "SkarlandFjord" or "NoomaaKudaAtholhu").All(p =>
                p.Draft && p.Weather.Count == 1 && p.Weather[0].Kind == FishingWeather.Clear), Is.True);
            HashSet<string> shapes = [];
            foreach (var p in profiles)
            {
                var schedule = p.CreateSchedule();
                var daylight = p.SunsetMinute-p.SunriseMinute;
                var darkness = 1440-daylight;
                // The actual authored profile and selector remain intact. Seed search chooses
                // the same real weather at each test phase, not a modified weight or fake curve.
                var baseKind = p.Weather.Select(w => w.Kind).OrderBy(k => k)
                    .First(k => k is not (FishingWeather.Wind or FishingWeather.Rain));
                foreach (var rule in p.Weather)
                {
                    var kind = rule.Kind;
                    double At(double minute) => Sample(p,schedule,kind,minute).BiteMultiplier;
                    if (kind is not (FishingWeather.Wind or FishingWeather.Rain))
                    {
                        var morning = At(p.SunriseMinute+daylight*.25);
                        var midday = At(p.SunriseMinute+daylight*.5);
                        var nightMean = Enumerable.Range(1,19)
                            .Select(i => At(p.SunsetMinute+darkness*i/20.0)).Average();
                        Assert.That(morning/midday, Is.InRange(1.08,1.16), $"{p.ID} {kind} morning vs midday");
                        Assert.That(nightMean/midday, Is.InRange(.85,.94), $"{p.ID} {kind} night vs midday");
                        if (kind == baseKind)
                            shapes.Add(FormattableString.Invariant($"{morning:F4}/{midday:F4}/{nightMean:F4}"));
                    }
                    else
                    {
                        var factor = kind == FishingWeather.Rain ? 1.10 : 1;
                        foreach (var minute in new[] { p.SunriseMinute+daylight*.25,p.SunriseMinute+daylight*.5,
                                     p.SunsetMinute+darkness*.5 })
                            Assert.That(At(minute), Is.EqualTo(Sample(p,schedule,baseKind,minute).BiteMultiplier*factor).Within(1e-9),
                                $"{p.ID} {kind} uses the same local-time baseline");
                    }

                    // Compare the same weather on both sides: weather-front changes remain intentional.
                    foreach (var boundary in new[] { (double)p.SunriseMinute,p.SunsetMinute,1440 })
                        Assert.That(At(boundary-.001),Is.EqualTo(At(boundary+.001)).Within(.00001),
                            $"{p.ID} {kind} continuous at {boundary}");
                    Assert.That(Sample(p,schedule,kind,p.SunriseMinute+daylight*.25).LinePressure,
                        Is.EqualTo(rule.LinePressure));
                    Assert.That(Sample(p,schedule,kind,p.SunsetMinute+darkness*.5).LinePressure,
                        Is.EqualTo(rule.LinePressure));
                }

                var t = TimeSpan.FromSeconds(132);
                var a = schedule.GetConditions(t,123);
                _ = p.CreateSchedule().GetConditions(t+TimeSpan.FromHours(2),123);
                Assert.That(p.CreateSchedule().GetConditions(t,123),Is.EqualTo(a), "No map, user or prior query changes the clock.");
            }
            Assert.That(shapes.Count, Is.GreaterThan(10), "Regional silhouettes remain distinct, not one flattened curve.");
        });
    }

    private static FishingConditions Sample(FishingWeatherPrototype p,FishingWeatherSchedule schedule,FishingWeather kind,double localMinute)
    {
        var absolute = localMinute;
        while (absolute < p.InitialLocalMinute)
            absolute += 1440;
        var elapsed = TimeSpan.FromMinutes((absolute-p.InitialLocalMinute)*p.CycleMinutes/1440.0);
        for (ulong seed=0;seed<4096;seed++)
        {
            var current = schedule.GetConditions(elapsed,seed);
            if (current.Weather == kind)
                return current;
        }
        Assert.Fail($"No matching real schedule weather {p.ID}/{kind} at {localMinute} in deterministic seed scan.");
        return default;
    }

    [Test]
    public async Task TwoOwnerlessLocationsAdvanceIndependentlyThroughUnloadAndRelaunch()
    {
        await Pair.CreateTestMap();
        var quantum = SEntMan.System<QuantumServerSystem>();
        var model = SEntMan.System<FishingWeatherSystem>();
        var runtime = SEntMan.System<FishingMapEnvironmentSystem>();
        var ticker = SEntMan.System<ServerGameTicker>();
        Entity<QuantumServerComponent> texas=default, missouri=default;
        EntityUid texasMap=default, missouriMap=default;
        MapId oldMissouriMapId=default;
        FishingLocalTime firstTexas=default, firstMissouri=default, beforeClose=default, whileUnloaded=default;

        try
        {
            await Server.WaitAssertion(() =>
            {
                Assert.That(Server.PlayerMan.Sessions,Is.Empty);
                Assert.That(ticker.RunLevel,Is.EqualTo(GameRunLevel.InRound));
                texas = CreateServer();
                missouri = CreateServer();
                missouri.Comp.Points = 1; // fixture funding only
                Assert.That(quantum.TryColdBoot(texas.Owner,"LoneStarLake"),Is.True);
                Assert.That(quantum.TryColdBoot(missouri.Owner,"MudwaterRiver"),Is.True);
                texasMap = texas.Comp.DomainMapUid!.Value;
                missouriMap = missouri.Comp.DomainMapUid!.Value;
                Assert.That(missouriMap,Is.Not.EqualTo(texasMap));
                oldMissouriMapId = SComp<MapComponent>(missouriMap).MapId;
                firstTexas = Read(texas, "LoneStarLake").LocalTime;
                firstMissouri = Read(missouri, "MudwaterRiver").LocalTime;
                Assert.That(firstTexas,Is.Not.EqualTo(firstMissouri));
                Assert.That(runtime.TryGetConditions(TestMap!.MapId,out _),Is.False);
            });
            await Pair.RunTicksSync(Pair.SecondsToTicks(2.2f));
            await Server.WaitAssertion(() =>
            {
                Assert.That(Server.PlayerMan.Sessions,Is.Empty);
                var t = Read(texas,"LoneStarLake");
                var m = Read(missouri,"MudwaterRiver");
                Assert.That(Absolute(t.LocalTime),Is.GreaterThan(Absolute(firstTexas)));
                Assert.That(Absolute(m.LocalTime),Is.GreaterThan(Absolute(firstMissouri)));
                Assert.That(Math.Abs((Absolute(t.LocalTime)-Absolute(firstTexas))-(Absolute(m.LocalTime)-Absolute(firstMissouri))),Is.GreaterThan(.001));
                Assert.That(SComp<FishingMapEnvironmentComponent>(texasMap).LastSample,Is.GreaterThan(TimeSpan.Zero));
                Assert.That(SComp<FishingMapEnvironmentComponent>(missouriMap).LastSample,Is.GreaterThan(TimeSpan.Zero));
                Assert.That(SEntMan.HasComponent<FishingSkyComponent>(texasMap),Is.True);
                Assert.That(SEntMan.HasComponent<FishingSkyComponent>(missouriMap),Is.True);
                beforeClose=m.LocalTime;
                Assert.That(quantum.StopDomain(missouri,immediate:true),Is.True);
                Assert.That(SEntMan.Deleted(missouriMap),Is.True);
            });
            await Pair.RunTicksSync(Pair.SecondsToTicks(2.2f));
            await Server.WaitAssertion(() =>
            {
                Assert.That(Server.PlayerMan.Sessions,Is.Empty);
                Assert.That(runtime.TryGetConditions(oldMissouriMapId,out _),Is.False);
                Assert.That(missouri.Comp.DomainMapUid,Is.Null);
                Assert.That(model.TryGetCurrent("MudwaterRiver",out var offline),Is.True);
                whileUnloaded=offline.LocalTime;
                Assert.That(Absolute(whileUnloaded),Is.GreaterThan(Absolute(beforeClose)));
                Assert.That(offline,Is.EqualTo(SProtoMan.Index<FishingWeatherPrototype>("MudwaterRiver").CreateSchedule()
                    .GetConditions(ticker.RoundDuration(),unchecked((uint)ticker.RoundId))));
                Assert.That(Absolute(Read(texas,"LoneStarLake").LocalTime),Is.GreaterThan(Absolute(firstTexas)));
                missouri.Comp.Points=1;
                Assert.That(quantum.TryColdBoot(missouri.Owner,"MudwaterRiver"),Is.True);
                Assert.That(missouri.Comp.DomainMapUid,Is.Not.EqualTo(missouriMap));
                Assert.That(Read(missouri,"MudwaterRiver").LocalTime,Is.EqualTo(whileUnloaded),
                    "The stock clock did not restart on load.");
            });
            await Pair.RunTicksSync(Pair.SecondsToTicks(1.2f));
            await Server.WaitAssertion(() =>
            {
                var actual = Read(missouri,"MudwaterRiver");
                Assert.That(Absolute(actual.LocalTime),Is.GreaterThan(Absolute(whileUnloaded)));
                Assert.That(runtime.TryGetConditions(TestMap!.MapId,out _),Is.False);
                Assert.That(Server.PlayerMan.Sessions,Is.Empty);
            });
        }
        finally
        {
            await Server.WaitAssertion(() =>
            {
                if (missouri.Comp?.DomainMapUid is not null) quantum.StopDomain(missouri,immediate:true);
                if (texas.Comp?.DomainMapUid is not null) quantum.StopDomain(texas,immediate:true);
            });
        }

        Entity<QuantumServerComponent> CreateServer()
        {
            var uid = SSpawnAtPosition(null,TestMap!.GridCoords);
            return (uid,SEntMan.AddComponent<QuantumServerComponent>(uid));
        }

        FishingConditions Read(Entity<QuantumServerComponent> server,string profile)
        {
            Assert.That(server.Comp.ActiveConnections,Is.Empty);
            var map=server.Comp.DomainMapUid!.Value;
            var id=SComp<MapComponent>(map).MapId;
            Assert.That(runtime.TryGetConditions(id,out var actual),Is.True);
            Assert.That(model.TryGetCurrent(profile,out var forecast),Is.True);
            var expected=SProtoMan.Index<FishingWeatherPrototype>(profile).CreateSchedule()
                .GetConditions(ticker.RoundDuration(),unchecked((uint)ticker.RoundId));
            Assert.That(actual,Is.EqualTo(expected));
            Assert.That(forecast,Is.EqualTo(actual));
            Assert.That(SEntMan.HasComponent<LightCycleComponent>(map),Is.False);
            return actual;
        }

        static double Absolute(FishingLocalTime local) => local.Day*1440+local.MinuteOfDay;
    }
}
