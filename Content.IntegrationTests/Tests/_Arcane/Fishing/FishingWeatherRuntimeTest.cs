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
using Content.Shared.Weather;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Arcane.Fishing;

[TestOf(typeof(FishingWeatherSystem))]
public sealed class FishingWeatherRuntimeTest : GameTest
{
    private static readonly ProtoId<FishingWeatherPrototype> Texas = "LoneStarLake";
    private static readonly ProtoId<FishingWeatherPrototype> Czech = "LesniVilaFishery";
    private static readonly ProtoId<FishingWeatherPrototype> Missouri = "MudwaterRiver";
    private static readonly ProtoId<FishingWeatherPrototype> Emerald = "EmeraldLake";
    private static readonly ProtoId<FishingWeatherPrototype> Unknown = "UnknownFishingWaterway";

    public override PoolSettings PoolSettings => new()
    {
        Connected = true,
        DummyTicker = false,
        Destructive = true,
        Fresh = true,
        Map = PoolManager.TestMap,
    };

    [Test]
    public async Task LoadedProfilesShareRoundClockAcrossDomainLifetimeWithoutChangingWorld()
    {
        await Pair.CreateTestMap();
        var weather = SEntMan.System<FishingWeatherSystem>();
        var quantum = SEntMan.System<QuantumServerSystem>();
        var ticker = SEntMan.System<ServerGameTicker>();
        Entity<QuantumServerComponent> first = default;
        EntityUid originalDomain = default;
        FishingLocalTime initialTime = default;

        await Server.WaitAssertion(() =>
        {
            Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.InRound));
            // This separate clock fixture is globally registered by the native test prototype loader.
            var profiles = SProtoMan.EnumeratePrototypes<FishingWeatherPrototype>()
                .Where(p => p.ID != "TestFishingEnvironmentClockProfile").ToArray();
            Assert.That(profiles, Has.Length.EqualTo(28));
            Assert.That(profiles.Where(p => !p.Draft).Select(p => p.ID), Is.EquivalentTo(new[] { Texas.Id, Czech.Id, Missouri.Id, Emerald.Id }));
            Assert.That(FishingSimulationClock.Default.CycleMinutes, Is.EqualTo(36));
            Assert.That(SProtoMan.Index(Texas).UtcOffsetMinutes, Is.EqualTo(-360));
            Assert.That(SProtoMan.Index(Missouri).UtcOffsetMinutes, Is.EqualTo(-360));
            Assert.That(SProtoMan.Index(Czech).UtcOffsetMinutes, Is.EqualTo(60));
            Assert.That(SProtoMan.Index(Emerald).UtcOffsetMinutes, Is.EqualTo(-300));
            Assert.That(profiles.Where(p => p.UtcOffsetMinutes == null).Select(p => p.ID),
                Is.EquivalentTo(new[] { "FalconLake", "SaintCroixLake", "AmazonianMaze" }));
            Assert.That(SProtoMan.Index<Content.Arcane.Shared.Bitrunning.Prototypes.BitrunningVirtualDomainPrototype>("MudwaterRiver")
                .FishingEnvironmentProfile?.Id, Is.EqualTo(Missouri.Id));
            Assert.That(SProtoMan.Index<Content.Arcane.Shared.Bitrunning.Prototypes.BitrunningVirtualDomainPrototype>(Emerald.Id)
                .FishingEnvironmentProfile?.Id, Is.EqualTo(Emerald.Id));
            var world = CaptureWorld();
            foreach (var profile in profiles)
            {
                if (profile.UtcOffsetMinutes.HasValue)
                    Assert.That(profile.CreateSchedule().GetConditions(TimeSpan.Zero, 123).BiteMultiplier, Is.Positive);
                else
                {
                    Assert.That(profile.Draft, Is.True);
                    Assert.That(() => profile.CreateSchedule(), Throws.ArgumentException);
                }
                if (profile.Draft)
                    AssertRejected(new ProtoId<FishingWeatherPrototype>(profile.ID));
            }

            AssertRejected(Unknown);
            var (offlineTexas, offlineCzech) = ReadForecasts();
            var offlineMissouri = Read(Missouri);
            var offlineEmerald = Read(Emerald);
            AssertEmeraldOffset(offlineTexas, offlineEmerald);
            Assert.That(offlineMissouri.Current.LocalTime, Is.EqualTo(offlineTexas.Current.LocalTime));
            Assert.That(offlineCzech.Current.LocalTime.Day * 1440 + offlineCzech.Current.LocalTime.MinuteOfDay -
                (offlineTexas.Current.LocalTime.Day * 1440 + offlineTexas.Current.LocalTime.MinuteOfDay), Is.EqualTo(420).Within(1e-8));
            // Changing server configuration during the round cannot alter its already captured shared clock.
            var cfg = Server.ResolveDependency<Robust.Shared.Configuration.IConfigurationManager>();
            var oldCycle = cfg.GetCVar(Content.Arcane.Common.CCVar.ArcaneCVars.FishingWorldClockCycleMinutes);
            try
            {
                cfg.SetCVar(Content.Arcane.Common.CCVar.ArcaneCVars.FishingWorldClockCycleMinutes, 1);
                AssertEqual(Read(Texas), offlineTexas);
                AssertEqual(Read(Missouri), offlineMissouri);
                AssertEqual(Read(Emerald), offlineEmerald);
            }
            finally { cfg.SetCVar(Content.Arcane.Common.CCVar.ArcaneCVars.FishingWorldClockCycleMinutes, oldCycle); }
            initialTime = offlineTexas.Current.LocalTime;
            AssertUnchanged(world);
            first = CreateServer();
            var second = CreateServer();
            try
            {
                Assert.That(quantum.TryColdBoot(first.Owner, Texas.Id), Is.True);
                originalDomain = first.Comp.DomainMapUid!.Value;
                Assert.That(quantum.TryColdBoot(second.Owner, Texas.Id), Is.True);
                Assert.That(second.Comp.DomainMapUid, Is.Not.EqualTo(originalDomain));

                var activeWorld = CaptureWorld();
                var (onlineTexas, onlineCzech) = ReadForecasts();
                AssertEqual(onlineTexas, offlineTexas);
                AssertEqual(onlineCzech, offlineCzech);
                AssertEqual(Read(Missouri), offlineMissouri);
                AssertEqual(Read(Emerald), offlineEmerald);
                AssertUnchanged(activeWorld);
            }
            finally
            {
                quantum.StopDomain(second, immediate: true);
                quantum.StopDomain(first, immediate: true);
            }
        });

        await Pair.RunTicksSync(60);

        await Server.WaitAssertion(() =>
        {
            Assert.That(first.Comp.DomainMapUid, Is.Null);
            var emptyWorld = CaptureWorld();
            var (whileClosed, _) = ReadForecasts();
            Assert.That(whileClosed.Current.LocalTime, Is.Not.EqualTo(initialTime));
            var emeraldWhileClosed = Read(Emerald);
            AssertEmeraldOffset(whileClosed, emeraldWhileClosed);
            AssertUnchanged(emptyWorld);
            try
            {
                Assert.That(quantum.TryColdBoot(first.Owner, Texas.Id), Is.True);
                Assert.That(first.Comp.DomainMapUid, Is.Not.EqualTo(originalDomain));
                var activeWorld = CaptureWorld();
                var (relaunched, _) = ReadForecasts();
                AssertEqual(relaunched, whileClosed);
                AssertEqual(Read(Emerald), emeraldWhileClosed);
                AssertUnchanged(activeWorld);
            }
            finally
            {
                quantum.StopDomain(first, immediate: true);
            }
        });

        static void AssertEmeraldOffset(FishingForecast texas, FishingForecast emerald)
        {
            var t = texas.Current.LocalTime;
            var e = emerald.Current.LocalTime;
            Assert.That(e.Day * 1440 + e.MinuteOfDay - (t.Day * 1440 + t.MinuteOfDay),
                Is.EqualTo(60).Within(1e-8), "New York and Central time share one round UTC instant.");
        }

        void AssertRejected(ProtoId<FishingWeatherPrototype> id)
        {
            Assert.That(weather.TryGetCurrent(id, out _), Is.False, $"Exposed: {id}");
            Assert.That(weather.TryGetForecast(id, out _), Is.False, $"Exposed: {id}");
        }

        Entity<QuantumServerComponent> CreateServer()
        {
            var owner = SSpawnAtPosition(null, TestMap!.GridCoords);
            return (owner, SEntMan.AddComponent<QuantumServerComponent>(owner));
        }

        (FishingForecast Texas, FishingForecast Czech) ReadForecasts()
        {
            var tx = Read(Texas);
            var cz = Read(Czech);
            Assert.That(tx.Current.LocalTime, Is.Not.EqualTo(cz.Current.LocalTime));
            Assert.That(tx.WeatherWindows[0], Is.Not.EqualTo(cz.WeatherWindows[0]));
            Assert.That(tx.NextPeak, Is.Not.Null);
            Assert.That(cz.NextPeak, Is.Not.Null);
            return (tx, cz);
        }

        FishingForecast Read(ProtoId<FishingWeatherPrototype> id)
        {
            Assert.That(weather.TryGetCurrent(id, out var current), Is.True);
            Assert.That(weather.TryGetForecast(id, out var report), Is.True);
            Assert.That(report!.Current, Is.EqualTo(current));
            var expected = SProtoMan.Index(id).CreateSchedule().GetForecast(ticker.RoundDuration(), unchecked((uint) ticker.RoundId));
            AssertEqual(report, expected);
            return report;
        }
    }

    private static void AssertEqual(FishingForecast actual, FishingForecast expected)
    {
        Assert.That(actual.Current, Is.EqualTo(expected.Current));
        Assert.That(actual.WeatherWindows, Is.EqualTo(expected.WeatherWindows));
        Assert.That(actual.NextPeak, Is.EqualTo(expected.NextPeak));
    }

    private (Dictionary<EntityUid, Color> Ambient, HashSet<EntityUid> Weather) CaptureWorld()
    {
        var ambient = new Dictionary<EntityUid, Color>();
        var colors = SEntMan.AllEntityQueryEnumerator<MapAmbientColorComponent>();
        while (colors.MoveNext(out var uid, out var color))
            ambient.Add(uid, color.Color);

        var weather = new HashSet<EntityUid>();
        var effects = SEntMan.AllEntityQueryEnumerator<WeatherStatusEffectComponent>();
        while (effects.MoveNext(out var uid, out _))
            weather.Add(uid);
        return (ambient, weather);
    }

    private void AssertUnchanged((Dictionary<EntityUid, Color> Ambient, HashSet<EntityUid> Weather) before)
    {
        var after = CaptureWorld();
        Assert.That(after.Ambient, Is.EquivalentTo(before.Ambient));
        Assert.That(after.Weather, Is.EquivalentTo(before.Weather));
    }
}
