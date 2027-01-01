#nullable enable
using System.Linq;
using System.Numerics;
using Content.Arcane.Server.Bitrunning.Systems;
using Content.Arcane.Server.Fishing.Weather;
using Content.Arcane.Shared.Bitrunning.Components;
using Content.Arcane.Shared.Fishing.Weather;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Power.Components;
using Content.Server.Atmos.EntitySystems;
using Content.Shared.Atmos;
using Content.Shared.DeviceLinking;
using Content.Shared.Light.Components;
using Content.Shared.Light.EntitySystems;
using Content.Shared.Maps;
using Content.Shared.Mind;
using Content.Shared.StatusEffectNew;
using Content.Shared.StatusEffectNew.Components;
using Content.Shared.Weather;
using Robust.Shared.Audio;
using Robust.Shared.Containers;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.UnitTesting.Pool;

namespace Content.IntegrationTests.Tests._Arcane.Fishing;

[TestOf(typeof(FishingMapEnvironmentSystem))]
public sealed class FishingMapEnvironmentTest : GameTest
{
    private const string TestDomain = "TestFishingEnvironmentClockDomain";
    private const string TestProfile = "TestFishingEnvironmentClockProfile";
    private const string BadDomain = "TestFishingEnvironmentNonFishingDomain";
    private const string ConflictDomain = "TestFishingEnvironmentConflictDomain";

    public override PoolSettings PoolSettings => new()
    {
        Connected = true, DummyTicker = false, Destructive = true, Fresh = true,
        Map = PoolManager.TestMap,
    };

    private static PoolSettings AcceleratedPoolSettings => new()
    {
        Connected = true, DummyTicker = false, Destructive = true, Fresh = true,
        Map = PoolManager.TestMap, FishingWorldClockCycleMinutes = 1,
    };

    // Accelerated visual-only fixture. The isolated server uses one fast shared clock for all profiles;
    // no individual gameplay waterway has a separate rate or start.
    [TestPrototypes]
    private const string Domains = """
- type: fishingWeather
  id: TestFishingEnvironmentClockProfile
  utcOffsetMinutes: -360
  sunriseMinute: 365
  sunsetMinute: 1160
  weatherWindowMinutes: 30
  weather:
  - kind: Clear
    weight: 1
    dayBite: [1, 1]
    nightBite: [1, 1]
  - kind: Wind
    weight: 1
    dayBite: [1, 1]
    nightBite: [1, 1]
  - kind: Rain
    weight: 1
    dayBite: [1, 1]
    nightBite: [1, 1]

- type: bitrunningVirtualDomain
  id: TestFishingEnvironmentClockDomain
  name: bitrunning-domain-lone-star-lake-name
  description: bitrunning-domain-lone-star-lake-desc
  difficulty: Peaceful
  isFishing: true
  hiddenUntilScanned: false
  mapPath: /Maps/_Arcane/Bitrun/fishing/lone-star-lake.yml
  fishingEnvironmentProfile: TestFishingEnvironmentClockProfile

- type: bitrunningVirtualDomain
  id: TestFishingEnvironmentNonFishingDomain
  name: bitrunning-domain-lone-star-lake-name
  description: bitrunning-domain-lone-star-lake-desc
  hiddenUntilScanned: false
  mapPath: /Maps/_Arcane/Bitrun/fishing/lone-star-lake.yml
  fishingEnvironmentProfile: TestFishingEnvironmentClockProfile

- type: bitrunningVirtualDomain
  id: TestFishingEnvironmentConflictDomain
  name: bitrunning-domain-lone-star-lake-name
  description: bitrunning-domain-lone-star-lake-desc
  difficulty: Peaceful
  isFishing: true
  hiddenUntilScanned: false
  mapPath: /Maps/_Arcane/Bitrun/fishing/lone-star-lake.yml
  fishingLighting: {}
  fishingEnvironmentProfile: TestFishingEnvironmentClockProfile
""";

    [Test, PairConfig(nameof(AcceleratedPoolSettings))]
    public async Task ActualOwnerAndIndependentObserverSeeNativeMapClockWeatherPauseAndRelaunch()
    {
        await Pair.CreateTestMap();
        var quantum = SEntMan.System<QuantumServerSystem>();
        var model = SEntMan.System<FishingWeatherSystem>();
        var mapSystem = SEntMan.System<SharedMapSystem>();
        var minds = SEntMan.System<SharedMindSystem>();
        var containers = SEntMan.System<SharedContainerSystem>();
        var atmosphere = SEntMan.System<AtmosphereSystem>();
        var effects = SEntMan.System<StatusEffectsSystem>();
        await using var observer = await PoolManager.GetServerClient(new PoolSettings { Connected = false, Dirty = true });
        ICommonSession? observerSession = null;
        EntityUid serverUid = default, pod = default, observerAvatar = default, domainMap = default, stationSnow = default;
        Entity<MindComponent>? createdMind = null;
        EntityUid? previousAttachment = null;
        NetEntity netMap = default, netGrid = default;
        MapId mapId = default;
        var seenColors = new HashSet<Color>();
        var seenDay = false;
        var seenNight = false;
        var seenRain = false;
        var seenWind = false;
        var seenClearAfterRain = false;
        FishClockSample last = default;

        async Task TickBoth(int ticks)
        {
            await Pair.RunTicksSync(ticks);
            await observer.Client.WaitRunTicks(ticks);
        }

        FishClockSample Capture()
        {
            var ent = SComp<FishingMapEnvironmentComponent>(domainMap);
            var light = SComp<MapLightComponent>(domainMap).AmbientLightColor;
            Assert.That(SEntMan.HasComponent<LightCycleComponent>(domainMap), Is.False);
            Assert.That(ent.LastSample, Is.GreaterThan(TimeSpan.Zero));
            Assert.That(light, Is.EqualTo(FishingMapEnvironmentSystem.AmbientFor(SProtoMan.Index<FishingWeatherPrototype>(TestProfile), ent.LocalTime)));
            Assert.That(model.TryGetCurrent(TestProfile, out var now), Is.True);
            Assert.That(SEntMan.System<FishingMapEnvironmentSystem>().TryGetConditions(mapId, out var fromMap), Is.True);
            Assert.That(fromMap, Is.EqualTo(now));
            Assert.That(SEntMan.System<FishingMapEnvironmentSystem>().TryGetConditions(TestMap!.MapId, out _), Is.False);
            Assert.That(SComp<FishingSkyComponent>(domainMap).Weather, Is.EqualTo(ent.ModelWeather));
            var current = now.LocalTime.Day * 1440 + now.LocalTime.MinuteOfDay;
            var sample = ent.LocalTime.Day * 1440 + ent.LocalTime.MinuteOfDay;
            Assert.That(current - sample, Is.InRange(0, 25), "One-second visual sample cadence on this accelerated fixture.");
            var windPresent = effects.TryGetStatusEffect(domainMap, "ArcaneFishingWind", out _);
            Assert.That(windPresent, Is.EqualTo(ent.ModelWeather == FishingWeather.Wind));
            EntityUid? rain = null;
            if (effects.TryGetStatusEffect(domainMap, "WeatherRain", out var existing))
                rain = existing;
            Assert.That(rain != null, Is.EqualTo(ent.ModelWeather == FishingWeather.Rain));
            if (rain is { } r)
            {
                Assert.That(ent.ManagedWeather?.Entity, Is.EqualTo(r));
                Assert.That(SEntMan.HasComponent<WeatherStatusEffectComponent>(r), Is.True);
            }
            Assert.That(SEntMan.EntityExists(stationSnow), Is.True);
            Assert.That(effects.TryGetStatusEffect(TestMap!.MapUid, "WeatherSnowfallLight", out var snow) && snow == stationSnow, Is.True);
            Assert.That(SComp<QuantumServerComponent>(serverUid).ObjectivePoints, Is.Zero);
            return new(ent.LocalTime, ent.Daylight, ent.ModelWeather, light, rain is { } uid ? SEntMan.GetNetEntity(uid) : null);
        }

        bool MatchesClient(IEntityManager entities, FishClockSample sample)
        {
            if (!entities.TryGetEntity(netMap, out var clientMap) ||
                !entities.TryGetComponent(clientMap.Value, out MapLightComponent? mapLight) ||
                !mapLight.AmbientLightColor.Equals(sample.Ambient) ||
                !entities.TryGetComponent(clientMap.Value, out FishingSkyComponent? sky) ||
                sky.Weather != sample.Weather || sky.Daylight != sample.Daylight)
                return false;
            if (!entities.TryGetEntity(netGrid, out var viewerGrid) ||
                !entities.TryGetComponent<MapGridComponent>(viewerGrid, out var grid) ||
                !entities.TryGetComponent<RoofComponent>(viewerGrid, out var roof))
                return false;
            var sharedMap = entities.System<SharedMapSystem>();
            var precipitation = entities.System<SharedWeatherSystem>();
            foreach (var cell in new[] { new Vector2i(5, 20), new(11, 20), new(6, 18), new(8, 20), new(10, 22) })
            {
                var tile = sharedMap.GetTileRef(viewerGrid.Value, grid, cell);
                if (tile.Tile.IsEmpty || precipitation.CanWeatherAffect((viewerGrid.Value, grid, roof), tile))
                    return false;
            }
            foreach (var cell in new[] { new Vector2i(7, 12), new(10, 23) })
            {
                var tile = sharedMap.GetTileRef(viewerGrid.Value, grid, cell);
                if (tile.Tile.IsEmpty || !precipitation.CanWeatherAffect((viewerGrid.Value, grid, roof), tile))
                    return false;
            }
            // Match on each connected client's actual replicated grid/roof, not a local mock.
            if (!FishingDockWeatherWitness.Matches(entities, IoCManager.Resolve<ITileDefinitionManager>(),
                    viewerGrid.Value, grid, roof, missouri: false, out _))
                return false;
            var weather = entities.System<StatusEffectsSystem>();
            if (weather.TryGetStatusEffect(clientMap.Value, "WeatherSnowfallLight", out _))
                return false; // Station weather must not be a local status on this domain map.
            if (weather.TryGetStatusEffect(clientMap.Value, "ArcaneFishingWind", out _) !=
                (sample.Weather == FishingWeather.Wind))
                return false;
            if (sample.Rain is not { } expected)
                return !weather.TryGetStatusEffect(clientMap.Value, "WeatherRain", out _);
            return entities.TryGetEntity(expected, out var clientEffect) &&
                   entities.HasComponent<WeatherStatusEffectComponent>(clientEffect.Value) &&
                   entities.TryGetComponent(clientEffect.Value, out StatusEffectComponent? status) &&
                   status.AppliedTo == clientMap &&
                   weather.TryGetStatusEffect(clientMap.Value, "WeatherRain", out var actual) && actual == clientEffect;
        }

        async Task<FishClockSample> ReadObservedSample()
        {
            // Several bounded sync attempts allow native map component/PVS update lag; no manufactured state.
            for (var i = 0; i < 15; i++)
            {
                await TickBoth(3);
                FishClockSample snap = default;
                await Server.WaitAssertion(() => snap = Capture());
                var ownerMatches = false;
                var observerMatches = false;
                await Client.WaitAssertion(() => ownerMatches = MatchesClient(CEntMan, snap));
                await observer.Client.WaitAssertion(() => observerMatches = MatchesClient(observer.Client.EntMan, snap));
                if (ownerMatches && observerMatches)
                    return snap;
            }
            Assert.Fail("Both real independent clients must receive the same native map ambient and scoped weather effect.");
            return default;
        }

        try
        {
            await observer.Client.Connect(Server);
            for (var i = 0; i < 200 && observerSession == null; i++)
            {
                await TickBoth(1);
                await Server.WaitPost(() => observerSession = Server.PlayerMan.Sessions
                    .SingleOrDefault(x => x.UserId != ServerSession!.UserId && x.Status == SessionStatus.InGame));
            }
            Assert.That(observerSession, Is.Not.Null);
            await Server.WaitAssertion(() =>
            {
                var session = ServerSession!;
                previousAttachment = session.AttachedEntity;
                var station = TestMap!.GridCoords;
                SetBreathable(TestMap.MapUid);
                serverUid = SSpawnAtPosition("QuantumServer", station);
                pod = SSpawnAtPosition("Netpod", station.Offset(Vector2.UnitX));
                // Fixture-only power setup. Real cold boot and mind/runner connection, not a power/Netpod UI test.
                SEntMan.RemoveComponent<ApcPowerReceiverComponent>(serverUid);
                SEntMan.RemoveComponent<ApcPowerReceiverComponent>(pod);
                Assert.That(SEntMan.System<SharedWeatherSystem>().TryAddWeather(TestMap.MapUid,
                    "WeatherSnowfallLight", out var snow), Is.True);
                stationSnow = snow!.Value;
                Assert.That(quantum.TryColdBoot(serverUid, TestDomain), Is.True);
                var server = SComp<QuantumServerComponent>(serverUid);
                domainMap = server.DomainMapUid!.Value;
                SetBreathable(domainMap);
                var actualGrid = server.DomainGridUid!.Value;
                Assert.That(SEntMan.HasComponent<ImplicitRoofComponent>(actualGrid), Is.False);
                var roof = SComp<RoofComponent>(actualGrid);
                var grid = SComp<MapGridComponent>(actualGrid);
                var roofs = SEntMan.System<Content.Shared.Light.EntitySystems.SharedRoofSystem>();
                var sheltered = new[] { new Vector2i(5, 20), new(11, 20), new(6, 18), new(8, 20), new(10, 22) };
                var outdoor = new[] { new Vector2i(7, 12), new(10, 23) };
                foreach (var cell in sheltered)
                    Assert.That(roofs.IsRooved((actualGrid, grid, roof), cell), Is.True, $"Sheltered cabin cell {cell}.");
                foreach (var cell in outdoor)
                    Assert.That(roofs.IsRooved((actualGrid, grid, roof), cell), Is.False, $"Outdoor cell {cell}.");
                mapId = SComp<MapComponent>(domainMap).MapId;
                netMap = SEntMan.GetNetEntity(domainMap);
                netGrid = SEntMan.GetNetEntity(actualGrid);
                var precipitation = SEntMan.System<SharedWeatherSystem>();
                // Test the same native predicate used by the client precipitation stencil.
                var defs = Server.ResolveDependency<ITileDefinitionManager>();
                FishingDockWeatherWitness.AssertWoodInherited(defs);
                Assert.That(FishingDockWeatherWitness.Matches(SEntMan, defs, actualGrid, grid, roof,
                    missouri: false, out var dockMismatch), Is.True, dockMismatch);
                foreach (var cell in sheltered)
                {
                    var tile = mapSystem.GetTileRef(actualGrid, grid, cell);
                    Assert.That(tile.Tile.IsEmpty, Is.False);
                    Assert.That(precipitation.CanWeatherAffect((actualGrid, grid, roof), tile), Is.False);
                }
                foreach (var cell in outdoor)
                {
                    var tile = mapSystem.GetTileRef(actualGrid, grid, cell);
                    Assert.That(tile.Tile.IsEmpty, Is.False);
                    Assert.That(precipitation.CanWeatherAffect((actualGrid, grid, roof), tile), Is.True);
                }
                SEntMan.System<SharedDeviceLinkSystem>().SaveLinks(null, serverUid, pod,
                    [("BitrunningServerSource", "BitrunningNetpodSink")]);
                createdMind = minds.CreateMind(session.UserId, "Fishing environment native runner");
                var body = SSpawnAtPosition("MobHuman", station.Offset(Vector2.UnitX));
                minds.TransferTo(createdMind.Value.Owner, body, mind: createdMind.Value.Comp);
                Assert.That(containers.Insert(body, containers.GetContainer(pod, "netpod-body")), Is.True);
                Assert.That(quantum.TryConnectRunner(serverUid, pod, body), Is.True);
                var runner = session.AttachedEntity!.Value;
                Assert.That(SComp<AvatarConnectionComponent>(runner).Server, Is.EqualTo(serverUid));
                Assert.That(server.ActiveConnections, Does.Contain(runner));
                var coordinates = SComp<TransformComponent>(runner).Coordinates;
                observerAvatar = SSpawnAtPosition("MobHuman", coordinates.Offset(Vector2.UnitX));
                Server.PlayerMan.SetAttachedEntity(observerSession!, observerAvatar);
                Assert.That(observerSession!.AttachedEntity, Is.EqualTo(observerAvatar).And.Not.EqualTo(runner));
                Assert.That(SComp<TransformComponent>(observerAvatar).MapUid, Is.EqualTo(domainMap));
            });
            await TickBoth(Pair.SecondsToTicks(1.2f));
            // One full accelerated clock, with actual status-effect transitions rather than forced RNG.
            for (var i = 0; i < 100 && !(seenDay && seenNight && seenWind && seenRain && seenClearAfterRain); i++)
            {
                last = await ReadObservedSample();
                seenColors.Add(last.Ambient);
                seenDay |= last.Daylight;
                seenNight |= !last.Daylight;
                seenWind |= last.Weather == FishingWeather.Wind;
                if (last.Rain != null)
                    seenRain = true;
                else if (seenRain && last.Weather == FishingWeather.Clear)
                    seenClearAfterRain = true;
                await TickBoth(Pair.SecondsToTicks(0.9f));
            }
            Assert.That(seenDay && seenNight && seenWind && seenRain && seenClearAfterRain, Is.True);
            Assert.That(seenColors.Count, Is.GreaterThan(1));

            FishClockSample frozen = default;
            await Server.WaitAssertion(() =>
            {
                frozen = Capture();
                mapSystem.SetPaused(mapId, true);
            });
            await TickBoth(Pair.SecondsToTicks(3));
            await Server.WaitAssertion(() =>
            {
                var env = SComp<FishingMapEnvironmentComponent>(domainMap);
                Assert.That(env.LocalTime, Is.EqualTo(frozen.Local));
                Assert.That(SEntMan.System<FishingMapEnvironmentSystem>().TryGetConditions(mapId, out _), Is.False);
                Assert.That(SComp<MapLightComponent>(domainMap).AmbientLightColor, Is.EqualTo(frozen.Ambient));
                var hasRain = effects.TryGetStatusEffect(domainMap, "WeatherRain", out var existing);
                Assert.That(hasRain, Is.EqualTo(frozen.Rain != null));
                if (existing is { } rain)
                    Assert.That(SEntMan.GetNetEntity(rain), Is.EqualTo(frozen.Rain));
                Assert.That(model.TryGetCurrent(TestProfile, out var actual), Is.True);
                Assert.That(actual.LocalTime, Is.Not.EqualTo(frozen.Local));
                mapSystem.SetPaused(mapId, false);
            });
            last = await ReadObservedSample();
            Assert.That(last.Local, Is.Not.EqualTo(frozen.Local));

            EntityUid newMap = default;
            FishingLocalTime beforeRelaunch = default;
            await Server.WaitAssertion(() =>
            {
                Server.PlayerMan.SetAttachedEntity(observerSession!, null);
                SEntMan.DeleteEntity(observerAvatar);
                observerAvatar = default;
                Assert.That(model.TryGetCurrent(TestProfile, out var current), Is.True);
                beforeRelaunch = current.LocalTime;
                var server = SComp<QuantumServerComponent>(serverUid);
                Assert.That(quantum.StopDomain((serverUid, server), immediate: true), Is.True);
                Assert.That(SEntMan.Deleted(domainMap), Is.True);
                Assert.That(quantum.TryColdBoot(serverUid, TestDomain), Is.True);
                newMap = server.DomainMapUid!.Value;
                Assert.That(newMap, Is.Not.EqualTo(domainMap));
            });
            await TickBoth(Pair.SecondsToTicks(1.2f));
            await Server.WaitAssertion(() =>
            {
                var env = SComp<FishingMapEnvironmentComponent>(newMap);
                var before = beforeRelaunch.Day * 1440 + beforeRelaunch.MinuteOfDay;
                var actual = env.LocalTime.Day * 1440 + env.LocalTime.MinuteOfDay;
                Assert.That(actual, Is.GreaterThanOrEqualTo(before));
                Assert.That(effects.TryGetStatusEffect(TestMap!.MapUid, "WeatherSnowfallLight", out var snow) && snow == stationSnow, Is.True);
            });
        }
        finally
        {
            await Server.WaitAssertion(() =>
            {
                if (observerSession != null && observerAvatar.IsValid() && observerSession.AttachedEntity == observerAvatar)
                    Server.PlayerMan.SetAttachedEntity(observerSession, null);
                if (observerAvatar.IsValid() && !SEntMan.Deleted(observerAvatar))
                    SEntMan.DeleteEntity(observerAvatar);
                if (SEntMan.TryGetComponent<QuantumServerComponent>(serverUid, out var data) && data.DomainMapUid != null)
                    quantum.StopDomain((serverUid, data), immediate: true);
                if (createdMind is { } mind)
                    minds.WipeMind(mind.Owner, mind.Comp);
                if (ServerSession is { } session)
                    Server.PlayerMan.SetAttachedEntity(session, previousAttachment);
            });
            await observer.Client.WaitPost(() => observer.Client.ResolveDependency<IClientNetManager>().ClientDisconnect("fishing environment test complete"));
            await TickBoth(3);
        }

        // Match the native independent-client fixture protocol (JoinQueueNetworkTest):
        // return the observer pair cleanly on success, never convert a failed assertion to a pass.
        var disconnected = false;
        for (var i = 0; i < 30 && !disconnected; i++)
        {
            await Server.WaitPost(() => disconnected = observerSession!.Status == SessionStatus.Disconnected);
            if (!disconnected)
                await TickBoth(1);
        }
        Assert.That(disconnected, Is.True);
        await observer.Client.WaitAssertion(() => Assert.That(observer.Client.Session, Is.Null));
        await observer.Server.WaitAssertion(() => Assert.That(observer.Server.PlayerMan.Sessions, Is.Empty));
        observer.Client.SetConnectTarget(observer.Server);
        await observer.CleanReturnAsync();

        void SetBreathable(EntityUid map)
        {
            var gas = new float[Atmospherics.AdjustedNumberOfGases];
            gas[(int) Gas.Oxygen] = 21.824779f;
            gas[(int) Gas.Nitrogen] = 82.10312f;
            atmosphere.SetMapAtmosphere(map, false, new GasMixture(gas, Atmospherics.T20C));
        }
    }

    [Test]
    public async Task ProductionNonOptInRoutesDoNotInheritThePreviousTexasSession()
    {
        await Pair.CreateTestMap();
        var quantum = SEntMan.System<QuantumServerSystem>();
        var environment = SEntMan.System<FishingMapEnvironmentSystem>();
        EntityUid server = default;
        QuantumServerComponent run = null!;
        try
        {
            await Server.WaitAssertion(() =>
            {
                server = SSpawnAtPosition(null, TestMap!.GridCoords);
                run = SEntMan.AddComponent<QuantumServerComponent>(server);
                run.Points = 1; // normal published Xenomorph deployment cost
                Assert.That(quantum.TryColdBoot(server, "LoneStarLake"), Is.True);
                var texas = run.DomainMapUid!.Value;
                Assert.That(environment.TryGetConditions(SComp<MapComponent>(texas).MapId, out _), Is.True);
                Assert.That(quantum.StopDomain((server, run), immediate: true), Is.True);
            });
            // Same physical machine. First a stock legacy CatchFish objective; then a real combat map.
            foreach (var route in new[] { "BreezeBay", "XenomorphInfestation" })
            {
                await Server.WaitAssertion(() => Assert.That(quantum.TryColdBoot(server, route), Is.True, route));
                await Pair.RunTicksSync(Pair.SecondsToTicks(1.2f));
                await Server.WaitAssertion(() =>
                {
                    Assert.That(run.CurrentDomain, Is.EqualTo(route));
                    var map = run.DomainMapUid!.Value;
                    Assert.That(environment.TryGetConditions(SComp<MapComponent>(map).MapId, out _), Is.False);
                    Assert.That(SEntMan.HasComponent<FishingMapEnvironmentComponent>(map), Is.False);
                    Assert.That(SEntMan.HasComponent<FishingSkyComponent>(map), Is.False);
                    Assert.That(quantum.StopDomain((server, run), immediate: true), Is.True);
                });
            }
        }
        finally
        {
            await Server.WaitPost(() =>
            {
                if (run?.DomainMapUid != null)
                    quantum.StopDomain((server, run), immediate: true);
            });
        }
    }

    [Test, PairConfig(nameof(AcceleratedPoolSettings))]
    public async Task UnrelatedOrPreexistingRainSurvivesModelTransitionsAndLightOverride()
    {
        await Pair.CreateTestMap();
        var quantum = SEntMan.System<QuantumServerSystem>();
        var model = SEntMan.System<FishingWeatherSystem>();
        var effects = SEntMan.System<StatusEffectsSystem>();
        var maps = SEntMan.System<SharedMapSystem>();
        EntityUid server = default, map = default, foreignRain = default;
        TimeSpan? end = null;
        var seenRain = false;
        var seenClear = false;
        try
        {
            await Server.WaitAssertion(() =>
            {
                server = SSpawnAtPosition(null, TestMap!.GridCoords);
                SEntMan.AddComponent<QuantumServerComponent>(server);
                // Contradictory/unsafe explicit opt-ins are rejected before creating a map.
                Assert.That(quantum.TryColdBoot(server, BadDomain), Is.False);
                Assert.That(quantum.TryColdBoot(server, ConflictDomain), Is.False);
                Assert.That(SComp<QuantumServerComponent>(server).DomainMapUid, Is.Null);
                Assert.That(quantum.TryColdBoot(server, TestDomain), Is.True);
                map = SComp<QuantumServerComponent>(server).DomainMapUid!.Value;
                // Existing native weather is foreign ownership, deliberately time-limited, added before first model update.
                Assert.That(SEntMan.System<SharedWeatherSystem>().TryAddWeather(map, "WeatherRain", out var rain,
                    TimeSpan.FromMinutes(3)), Is.True);
                foreignRain = rain!.Value;
                end = SComp<StatusEffectComponent>(foreignRain).EndEffectTime;
            });
            for (var i = 0; i < 90 && !(seenRain && seenClear); i++)
            {
                await Pair.RunTicksSync(Pair.SecondsToTicks(1));
                await Server.WaitAssertion(() =>
                {
                    var env = SComp<FishingMapEnvironmentComponent>(map);
                    Assert.That(env.ManagedWeather?.Prototype.Id, Is.Not.EqualTo("WeatherRain"));
                    Assert.That(effects.TryGetStatusEffect(map, "WeatherRain", out var current) && current == foreignRain, Is.True);
                    Assert.That(SComp<StatusEffectComponent>(foreignRain).EndEffectTime, Is.EqualTo(end));
                    Assert.That(model.TryGetCurrent(TestProfile, out _), Is.True);
                    seenRain |= env.ModelWeather == FishingWeather.Rain;
                    seenClear |= env.ModelWeather == FishingWeather.Clear;
                });
            }
            Assert.That(seenRain && seenClear, Is.True);
            await Server.WaitAssertion(() => maps.SetAmbientLight(SComp<MapComponent>(map).MapId, Color.Red));
            await Pair.RunTicksSync(Pair.SecondsToTicks(2));
            await Server.WaitAssertion(() =>
            {
                Assert.That(SEntMan.HasComponent<FishingMapEnvironmentComponent>(map), Is.False);
                Assert.That(SComp<MapLightComponent>(map).AmbientLightColor, Is.EqualTo(Color.Red));
                Assert.That(effects.TryGetStatusEffect(map, "WeatherRain", out var current) && current == foreignRain, Is.True);
                Assert.That(SComp<StatusEffectComponent>(foreignRain).EndEffectTime, Is.EqualTo(end));
            });
        }
        finally
        {
            await Server.WaitAssertion(() =>
            {
                if (SEntMan.TryGetComponent<QuantumServerComponent>(server, out var data) && data.DomainMapUid != null)
                    quantum.StopDomain((server, data), immediate: true);
            });
        }
    }

    [Test, PairConfig(nameof(AcceleratedPoolSettings))]
    public async Task SamePrototypeEffectAppearingInNativeAddCallbackIsNotStolenOrRetimed()
    {
        await Pair.CreateTestMap();
        var quantum = SEntMan.System<QuantumServerSystem>();
        var effects = SEntMan.System<StatusEffectsSystem>();
        EntityUid server = default, map = default;
        FishingEnvironmentWeatherRaceProbeComponent probe = default!;
        try
        {
            await Server.WaitAssertion(() =>
            {
                server = SSpawnAtPosition(null, TestMap!.GridCoords);
                SEntMan.AddComponent<QuantumServerComponent>(server);
                Assert.That(quantum.TryColdBoot(server, TestDomain), Is.True);
                map = SComp<QuantumServerComponent>(server).DomainMapUid!.Value;
                probe = SEntMan.AddComponent<FishingEnvironmentWeatherRaceProbeComponent>(map);
            });
            var fired = false;
            for (var i = 0; i < 90 && !fired; i++)
            {
                await Pair.RunTicksSync(Pair.SecondsToTicks(1));
                await Server.WaitAssertion(() => fired = probe.Fired);
            }
            Assert.That(fired, Is.True);
            await Pair.RunTicksSync(3);
            await Server.WaitAssertion(() =>
            {
                var env = SComp<FishingMapEnvironmentComponent>(map);
                Assert.That(env.ManagedWeather?.Prototype.Id, Is.Not.EqualTo("WeatherRain"));
                Assert.That(effects.TryGetStatusEffect(map, "WeatherRain", out var current) && current == probe.Foreign, Is.True);
                Assert.That(effects.TryEffectsWithComp<WeatherStatusEffectComponent>(map, out var all), Is.True);
                Assert.That(all!.Where(effect => SComp<MetaDataComponent>(effect.Owner).EntityPrototype?.ID == "WeatherRain")
                    .Select(effect => effect.Owner), Is.EquivalentTo(new[] { probe.Foreign }));
                Assert.That(SComp<StatusEffectComponent>(probe.Foreign).EndEffectTime, Is.EqualTo(probe.End));
            });
        }
        finally
        {
            await Server.WaitAssertion(() =>
            {
                if (SEntMan.TryGetComponent<QuantumServerComponent>(server, out var data) && data.DomainMapUid != null)
                    quantum.StopDomain((server, data), immediate: true);
            });
        }
    }

    [Test, PairConfig(nameof(AcceleratedPoolSettings))]
    public async Task AnotherCallerRetimingTheExactModelEffectTakesOverItsLifetime()
    {
        await Pair.CreateTestMap();
        var quantum = SEntMan.System<QuantumServerSystem>();
        var effects = SEntMan.System<StatusEffectsSystem>();
        EntityUid server = default, map = default, rain = default;
        TimeSpan? end = null;
        try
        {
            await Server.WaitAssertion(() =>
            {
                server = SSpawnAtPosition(null, TestMap!.GridCoords);
                SEntMan.AddComponent<QuantumServerComponent>(server);
                Assert.That(quantum.TryColdBoot(server, TestDomain), Is.True);
                map = SComp<QuantumServerComponent>(server).DomainMapUid!.Value;
            });
            for (var i = 0; i < 90 && !rain.IsValid(); i++)
            {
                await Pair.RunTicksSync(Pair.SecondsToTicks(1));
                await Server.WaitAssertion(() =>
                {
                    var env = SComp<FishingMapEnvironmentComponent>(map);
                    if (env.ManagedWeather is not { } managed || managed.Prototype.Id != "WeatherRain")
                        return;
                    rain = managed.Entity;
                    Assert.That(SComp<StatusEffectComponent>(rain).EndEffectTime, Is.Null);
                    // This is the actual duration-overwriting API used by other weather callers.
                    Assert.That(SEntMan.System<SharedWeatherSystem>().TryAddWeather(map, "WeatherRain", out var same,
                        TimeSpan.FromMinutes(3)), Is.True);
                    Assert.That(same, Is.EqualTo(rain));
                    end = SComp<StatusEffectComponent>(rain).EndEffectTime;
                });
            }
            Assert.That(rain.IsValid(), Is.True);
            var modelClear = false;
            for (var i = 0; i < 90 && !modelClear; i++)
            {
                await Pair.RunTicksSync(Pair.SecondsToTicks(1));
                await Server.WaitAssertion(() =>
                {
                    var env = SComp<FishingMapEnvironmentComponent>(map);
                    Assert.That(env.ManagedWeather?.Prototype.Id, Is.Not.EqualTo("WeatherRain"));
                    Assert.That(effects.TryGetStatusEffect(map, "WeatherRain", out var current) && current == rain, Is.True);
                    Assert.That(SComp<StatusEffectComponent>(rain).EndEffectTime, Is.EqualTo(end));
                    modelClear = env.ModelWeather == FishingWeather.Clear;
                });
            }
            Assert.That(modelClear, Is.True);
        }
        finally
        {
            await Server.WaitAssertion(() =>
            {
                if (SEntMan.TryGetComponent<QuantumServerComponent>(server, out var data) && data.DomainMapUid != null)
                    quantum.StopDomain((server, data), immediate: true);
            });
        }
    }

    [Test]
    public async Task ProductionTexasUsesOneClockAndAsymmetricPhaseIsContinuous()
    {
        await Server.WaitAssertion(() =>
        {
            var profile = SProtoMan.Index<FishingWeatherPrototype>("LoneStarLake");
            Assert.That(SProtoMan.Index<Content.Arcane.Shared.Bitrunning.Prototypes.BitrunningVirtualDomainPrototype>("LoneStarLake")
                .FishingEnvironmentProfile?.Id, Is.EqualTo("LoneStarLake"));
            Color At(double minute) => FishingMapEnvironmentSystem.AmbientFor(profile, new(0, minute));
            var daylight = At((profile.SunriseMinute + profile.SunsetMinute) / 2.0);
            var night = At(((profile.SunsetMinute + profile.SunriseMinute + 1440) / 2.0) % 1440);
            Assert.That(daylight.RByte, Is.GreaterThan(night.RByte));
            // Ambient bytes are *linear light*, not a rendered screenshot. Protect the relative
            // blue moonlight floor in addition to the separate visual comparison at the water's edge.
            Assert.That((double) night.GByte / daylight.GByte, Is.InRange(0.50, 0.70));
            Assert.That(night.BByte, Is.GreaterThan(night.GByte));
            Assert.That(night.GByte, Is.GreaterThan(night.RByte));
            Assert.That(At(profile.SunriseMinute - 0.000001), Is.EqualTo(At(profile.SunriseMinute + 0.000001)));
            Assert.That(At(profile.SunsetMinute - 0.000001), Is.EqualTo(At(profile.SunsetMinute + 0.000001)));
            Assert.That(At(1439.999999), Is.EqualTo(At(0)));
            Assert.That(FishingMapEnvironmentSystem.VisualWeather(FishingWeather.Clear), Is.Null);
            Assert.That(FishingMapEnvironmentSystem.VisualWeather(FishingWeather.Wind)?.Id, Is.EqualTo("ArcaneFishingWind"));
            Assert.That(FishingMapEnvironmentSystem.VisualWeather(FishingWeather.PartlyCloudy), Is.Null);
            Assert.That(FishingMapEnvironmentSystem.VisualWeather(FishingWeather.Overcast), Is.Null);
            Assert.That(FishingMapEnvironmentSystem.VisualWeather(FishingWeather.Rain)?.Id, Is.EqualTo("WeatherRain"));
            Assert.That(FishingMapEnvironmentSystem.VisualWeather(FishingWeather.Snow)?.Id, Is.EqualTo("WeatherSnowfallLight"));
        });
    }

    private readonly record struct FishClockSample(FishingLocalTime Local, bool Daylight, FishingWeather Weather, Color Ambient, NetEntity? Rain);
}


[RegisterComponent]
public sealed partial class FishingEnvironmentWeatherRaceProbeComponent : Component
{
    public bool Fired;
    public EntityUid Foreign;
    public TimeSpan? End;
}

public sealed partial class FishingEnvironmentWeatherRaceProbeSystem : EntitySystem
{
    [Dependency] private StatusEffectsSystem _effects = default!;
    public override void Initialize()
        => SubscribeLocalEvent<FishingEnvironmentWeatherRaceProbeComponent, BeforeStatusEffectAddedEvent>(OnAdd);

    private void OnAdd(Entity<FishingEnvironmentWeatherRaceProbeComponent> probe, ref BeforeStatusEffectAddedEvent args)
    {
        if (probe.Comp.Fired || args.Effect.Id != "WeatherRain")
            return;
        probe.Comp.Fired = true;
        // Synchronous other caller inserts exactly the same prototype between model's absence check and native spawn.
        Assert.That(_effects.TryAddStatusEffect(probe.Owner, args.Effect, out var foreign, TimeSpan.FromMinutes(3)), Is.True);
        probe.Comp.Foreign = foreign!.Value;
        probe.Comp.End = Comp<StatusEffectComponent>(probe.Comp.Foreign).EndEffectTime;
    }
}

/// <summary>
/// Actual mapped dock IDs, original cabin examples and the stencil's native
/// weather eligibility predicate. Does not assert a rendered rain screenshot.
/// </summary>
internal static class FishingDockWeatherWitness
{
    private const string Large = "ArcaneFishingExposedDockPlanks";
    private const string Small = "ArcaneFishingExposedDockBoards";
    private static readonly Vector2i[] TexasLarge =
    [
        new(4, 13), new(4, 14), new(5, 13), new(5, 14), new(6, 13), new(6, 14),
        new(7, 13), new(7, 14), new(8, 13), new(8, 14), new(9, 13), new(9, 14),
        new(10, 12), new(10, 13), new(10, 14), new(11, 12), new(11, 13), new(11, 14),
    ];
    private static readonly Vector2i[] MissouriLarge =
    [
        new(17, 13), new(17, 14), new(18, 13), new(18, 14), new(19, 14), new(20, 13),
        new(20, 14), new(21, 13), new(21, 14), new(22, 13), new(22, 14), new(23, 13),
        new(23, 14), new(24, 13), new(25, 13), new(25, 14), new(26, 13), new(26, 14),
        new(26, 19), new(27, 13), new(27, 14), new(28, 14), new(28, 19), new(29, 13),
        new(29, 14), new(29, 19), new(30, 13), new(30, 14), new(31, 13), new(31, 14),
    ];
    private static readonly Vector2i[] MissouriSmall =
    [
        new(19, 13), new(24, 14), new(27, 19), new(28, 13),
    ];

    internal static void AssertWoodInherited(ITileDefinitionManager defs)
    {
        foreach (var (stockId, exposedId) in new[] { ("FloorWoodLarge", Large), ("FloorWood", Small) })
        {
            var stock = (ContentTileDefinition) defs[stockId];
            var exposed = (ContentTileDefinition) defs[exposedId];
            Assert.That(stock.Weather, Is.False);
            Assert.That(exposed.Weather, Is.True);
            Assert.That(exposed.Name, Is.EqualTo(stock.Name));
            Assert.That(exposed.Sprite, Is.EqualTo(stock.Sprite));
            Assert.That(exposed.Variants, Is.EqualTo(stock.Variants));
            Assert.That(exposed.ItemDropPrototypeName, Is.EqualTo(stock.ItemDropPrototypeName));
            Assert.That(exposed.BaseTurf, Is.EqualTo(stock.BaseTurf));
            Assert.That(exposed.CanCrowbar, Is.EqualTo(stock.CanCrowbar));
            Assert.That(exposed.Friction, Is.EqualTo(stock.Friction));
            Assert.That(exposed.Mass, Is.EqualTo(stock.Mass));
            Assert.That(exposed.MapAtmosphere, Is.EqualTo(stock.MapAtmosphere));
            Assert.That(exposed.Sturdy, Is.EqualTo(stock.Sturdy));
            Assert.That(exposed.HeatCapacity, Is.EqualTo(stock.HeatCapacity));
            Assert.That(exposed.ThermalConductivity, Is.EqualTo(stock.ThermalConductivity));
            Assert.That(exposed.FootstepSounds, Is.TypeOf<SoundCollectionSpecifier>());
            Assert.That(((SoundCollectionSpecifier) exposed.FootstepSounds!).Collection,
                Is.EqualTo(((SoundCollectionSpecifier) stock.FootstepSounds!).Collection));
            Assert.That(exposed.BarestepSounds, Is.TypeOf<SoundCollectionSpecifier>());
            Assert.That(((SoundCollectionSpecifier) exposed.BarestepSounds!).Collection,
                Is.EqualTo(((SoundCollectionSpecifier) stock.BarestepSounds!).Collection));
        }
    }

    internal static bool Matches(IEntityManager entities, ITileDefinitionManager defs, EntityUid gridId,
        MapGridComponent grid, RoofComponent roof, bool missouri, out string mismatch)
    {
        var map = entities.System<SharedMapSystem>();
        var roofs = entities.System<SharedRoofSystem>();
        var weather = entities.System<SharedWeatherSystem>();

        bool Check(Vector2i cell, string tileId, bool sheltered)
        {
            var tile = map.GetTileRef(gridId, grid, cell);
            return !tile.Tile.IsEmpty && defs[tile.Tile.TypeId].ID == tileId &&
                   roofs.IsRooved((gridId, grid, roof), cell) == sheltered &&
                   weather.CanWeatherAffect((gridId, grid, roof), tile) == !sheltered;
        }

        foreach (var cell in missouri ? MissouriLarge : TexasLarge)
        {
            if (Check(cell, Large, false))
                continue;
            mismatch = $"Exposed large dock plank {cell}";
            return false;
        }
        if (missouri)
        {
            foreach (var cell in MissouriSmall)
            {
                if (Check(cell, Small, false))
                    continue;
                mismatch = $"Exposed narrow dock board {cell}";
                return false;
            }
        }

        // Interior wood examples must remain the original tile IDs, and
        // physical roof and stencil must agree independently of that ID.
        (Vector2i Cell, string Stock)[] cabin = missouri
            ? [(new(3, 21), "FloorWood"), (new(2, 17), "FloorWoodDark"), (new(3, 19), "FloorWoodLight")]
            : [(new(3, 18), "FloorWood"), (new(9, 20), "FloorWoodLarge"),
                (new(10, 20), "FloorWoodLarge"), (new(11, 20), "FloorWoodLarge")];
        foreach (var (cell, stock) in cabin)
        {
            if (Check(cell, stock, true))
                continue;
            mismatch = $"Original sheltered cabin floor {cell} ({stock})";
            return false;
        }
        mismatch = string.Empty;
        return true;
    }
}
