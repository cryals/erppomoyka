#nullable enable
using System.Linq;
using System.Globalization;
using System.Numerics;
using Content.Arcane.Client.Fishing;
using Content.Arcane.Server.Bitrunning.Systems;
using Content.Arcane.Server.Fishing.Weather;
using Content.Arcane.Shared.Bitrunning.Components;
using Content.Arcane.Shared.Bitrunning.Prototypes;
using Content.Arcane.Server.Fishing;
using Content.Goobstation.Shared.Fishing.Components;
using Content.Arcane.Shared.Fishing.Weather;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Power.Components;
using Content.Server.GameTicking;
using Content.Shared.GameTicking;
using Content.Server.Power.EntitySystems;
using Content.Server.Atmos.EntitySystems;
using Content.Shared.Atmos;
using Content.Shared.DeviceLinking;
using Content.Shared.Light.Components;
using Content.Shared.Mind;
using Content.Shared.StatusEffectNew;
using Content.Shared.StatusEffectNew.Components;
using Content.Shared.Weather;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Containers;
using Robust.Shared.Localization;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.UnitTesting.Pool;

namespace Content.IntegrationTests.Tests._Arcane.Fishing;

[TestOf(typeof(FishingMapEnvironmentSystem))]
public sealed class MudwaterStockWeatherVisualTest : GameTest
{
    private const string TestDomain = "MudwaterRiver";
    private const string TestProfile = MudwaterStockWeatherFixture.Profile;
    // The audited stock shared UTC clock: 07:00 local at round zero, 36 actual
    // minutes per local day; this default is asserted by AssertStock, never assigned.
    private const double FirstStockFrontSeconds = 90;
    private const double NextStockFrontSeconds = 450;
    private static readonly Vector2i[] Sheltered = Enumerable.Range(2,7).SelectMany(x => Enumerable.Range(17,10).Select(y => new Vector2i(x,y))).ToArray();
    private static readonly Vector2i[] Outdoor = [new(11,21),new(10,6),new(15,21),new(14,6),new(24,18)];

    public override PoolSettings PoolSettings => new()
    {
        Connected = true, InLobby = true, DummyTicker = false, Destructive = true, Fresh = true,
        Map = PoolManager.TestMap,
    };

    [Test]
    public async Task ActualOwnerAndIndependentObserverSeeNativeMapClockWeatherPauseAndRelaunch()
    {
        var ticker = SEntMan.System<ServerGameTicker>();
        await Server.WaitAssertion(() =>
        {
            Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.PreRoundLobby));
            Assert.That(ServerSession!.AttachedEntity, Is.Null);
            ticker.Paused = true;
        });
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
        NetEntity netMap = default, netGrid = default, netStationMap = default;
        MapId mapId = default;
        var seenWind = false;
        int selectedRound = 0;
        FishingWeatherSchedule stock = null!;
        FishClockSample last = default;
        StockWitness originalStock = null!;
        var captionCaches = new Dictionary<string, FloatCycleHudController.CaptionCache>();
        var previousCaptions = new Dictionary<string, string>();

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
            var sky = SComp<FishingSkyComponent>(domainMap);
            Assert.That(sky.Weather, Is.EqualTo(ent.ModelWeather));
            Assert.That(sky.LocalMinute, Is.EqualTo((ushort) Math.Floor(ent.LocalTime.MinuteOfDay)));
            var current = now.LocalTime.Day * 1440 + now.LocalTime.MinuteOfDay;
            var sample = ent.LocalTime.Day * 1440 + ent.LocalTime.MinuteOfDay;
            Assert.That(current - sample, Is.InRange(0, 1), "One-second native sample cadence on the unmodified shared 36-minute UTC clock.");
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
                sky.Weather != sample.Weather || sky.Daylight != sample.Daylight ||
                sky.LocalMinute != (ushort) Math.Floor(sample.Local.MinuteOfDay) ||
                !entities.System<FloatCycleClientSystem>().TryGetLocalFishingTime(out var localWeather, out var localMinute) ||
                localWeather != sample.Weather || localMinute != sky.LocalMinute)
                return false;
            if (!entities.TryGetEntity(netGrid, out var viewerGrid) ||
                !entities.TryGetComponent<MapGridComponent>(viewerGrid, out var grid) ||
                !entities.TryGetComponent<RoofComponent>(viewerGrid, out var roof))
                return false;
            var sharedMap = entities.System<SharedMapSystem>();
            var precipitation = entities.System<SharedWeatherSystem>();
            foreach (var cell in Sheltered)
            {
                var tile = sharedMap.GetTileRef(viewerGrid.Value, grid, cell);
                if (tile.Tile.IsEmpty || precipitation.CanWeatherAffect((viewerGrid.Value, grid, roof), tile))
                    return false;
            }
            foreach (var cell in Outdoor)
            {
                var tile = sharedMap.GetTileRef(viewerGrid.Value, grid, cell);
                if (tile.Tile.IsEmpty || !precipitation.CanWeatherAffect((viewerGrid.Value, grid, roof), tile))
                    return false;
            }
            // Match on each connected client's actual replicated grid/roof, not a local mock.
            if (!FishingDockWeatherWitness.Matches(entities, IoCManager.Resolve<ITileDefinitionManager>(),
                    viewerGrid.Value, grid, roof, missouri: true, out _))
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
            // Ordinary lobby restarts select a genuine DB round ID without spawning a round-start avatar,
            // changing the clock, changing the profile or directly forcing a weather status.
            await Server.WaitAssertion(() => stock = MudwaterStockWeatherFixture.AssertStock(SProtoMan));
            for (var i = 0; i <= 24; i++)
            {
                var ready = false;
                await Server.WaitAssertion(() =>
                {
                    Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.PreRoundLobby));
                    Assert.That(ticker.ReadyPlayerCount(), Is.Zero);
                    Assert.That(ServerSession!.AttachedEntity, Is.Null);
                    Assert.That(observerSession!.AttachedEntity, Is.Null);
                    var id = ticker.RoundId;
                    ready = stock.GetConditions(TimeSpan.Zero, unchecked((uint)id)).Weather == FishingWeather.Rain &&
                        stock.GetConditions(TimeSpan.FromSeconds(FirstStockFrontSeconds), unchecked((uint)id)).Weather == FishingWeather.Wind;
                    if (ready)
                        selectedRound = id;
                    else if (i < 24)
                    {
                        ticker.RestartRound();
                        ticker.Paused = true;
                        Assert.That(ticker.RoundId, Is.GreaterThan(id));
                    }
                });
                if (ready) break;
                await TickBoth(3);
            }
            Assert.That(selectedRound, Is.Positive, "No naturally Rain-to-Wind stock round in 24 actual lobby restarts.");
            TestContext.WriteLine($"Actual stock Missouri weather round ID: {selectedRound}");
            await Server.WaitAssertion(() =>
            {
                Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.PreRoundLobby));
                Assert.That(ticker.ReadyPlayerCount(), Is.Zero);
                Assert.That(ServerSession!.AttachedEntity, Is.Null);
                Assert.That(observerSession!.AttachedEntity, Is.Null);
                ticker.Paused = false;
                ticker.SetGamePreset("sandbox");
                ticker.StartRound(force: true);
                Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.InRound));
                Assert.That(ticker.RoundId, Is.EqualTo(selectedRound));
                Assert.That(ServerSession!.AttachedEntity, Is.Null);
                Assert.That(observerSession!.AttachedEntity, Is.Null);
                ticker.PlayerJoinGame(ServerSession!, silent: true);
                ticker.PlayerJoinGame(observerSession!, silent: true);
            });
            await TickBoth(3);
            await Pair.CreateTestMap();
            // No prototype reload: the actual catalog route is already bound to the stock profile.
            await Server.WaitAssertion(() =>
            {
                var session = ServerSession!;
                Assert.That(session.AttachedEntity, Is.Null);
                Assert.That(observerSession!.AttachedEntity, Is.Null);
                previousAttachment = session.AttachedEntity;
                var station = TestMap!.GridCoords;
                SetBreathable(TestMap.MapUid);
                netStationMap = SEntMan.GetNetEntity(TestMap.MapUid);
                serverUid = SSpawnAtPosition("QuantumServer", station);
                pod = SSpawnAtPosition("Netpod", station.Offset(Vector2.UnitX));
                // Fixture-only power setup. Real cold boot and mind/runner connection, not a power/Netpod UI test.
                SEntMan.RemoveComponent<ApcPowerReceiverComponent>(serverUid);
                SEntMan.RemoveComponent<ApcPowerReceiverComponent>(pod);
                Assert.That(SEntMan.System<SharedWeatherSystem>().TryAddWeather(TestMap.MapUid,
                    "WeatherSnowfallLight", out var snow), Is.True);
                stationSnow = snow!.Value;
                SComp<QuantumServerComponent>(serverUid).Points = 1; // fixture funding only
                Assert.That(quantum.TryColdBoot(serverUid, TestDomain), Is.True);
                var server = SComp<QuantumServerComponent>(serverUid);
                domainMap = server.DomainMapUid!.Value;
                // Same documented native atmosphere fixture as existing Texas visual test;
                // not a claim of production atmosphere proof.
                SetBreathable(domainMap);
                var actualGrid = server.DomainGridUid!.Value;
                var rods = SEntMan.AllEntityQueryEnumerator<MudwaterLoanerRuntimeComponent, TransformComponent>();
                var originals = 0;
                while (rods.MoveNext(out _,out _,out var xform))
                    if (xform.GridUid == actualGrid)
                        originals++;
                Assert.That(originals, Is.EqualTo(2));
                // Actual original rods and the actual closed finite cabin crate are issued
                // by the native cold boot. This environment observer never opens or moves them.
                originalStock = CaptureOriginalStock(domainMap, assertAuthoredAnchors: true);
                Assert.That(SEntMan.HasComponent<ImplicitRoofComponent>(actualGrid), Is.False);
                var roof = SComp<RoofComponent>(actualGrid);
                var grid = SComp<MapGridComponent>(actualGrid);
                var roofs = SEntMan.System<Content.Shared.Light.EntitySystems.SharedRoofSystem>();
                var sheltered = Sheltered;
                var outdoor = Outdoor;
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
                    missouri: true, out var dockMismatch), Is.True, dockMismatch);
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
                var waterQuery = SEntMan.AllEntityQueryEnumerator<FishingSpotComponent,TransformComponent,MetaDataComponent>();
                var waterCount = 0;
                while (waterQuery.MoveNext(out _,out _,out var xform,out var meta))
                {
                    if (xform.GridUid != actualGrid || meta.EntityPrototype?.ID is not
                        ("ArcaneMudwaterSummerBendFishingWater" or "ArcaneMudwaterPikeShoalFishingWater" or "ArcaneMudwaterCatfishPoolFishingWater"))
                        continue;
                    var cell = mapSystem.TileIndicesFor(actualGrid,grid,xform.Coordinates);
                    var tile = mapSystem.GetTileRef(actualGrid,grid,cell);
                    Assert.That(tile.Tile.IsEmpty, Is.False);
                    Assert.That(precipitation.CanWeatherAffect((actualGrid,grid,roof),tile), Is.True);
                    waterCount++;
                }
                Assert.That(waterCount, Is.EqualTo(304));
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
                observerAvatar = SSpawnAtPosition("MobHuman", coordinates.Offset(-Vector2.UnitX));
                Server.PlayerMan.SetAttachedEntity(observerSession!, observerAvatar);
                Assert.That(observerSession!.AttachedEntity, Is.EqualTo(observerAvatar).And.Not.EqualTo(runner));
                Assert.That(SComp<TransformComponent>(observerAvatar).MapUid, Is.EqualTo(domainMap));
            });
            await TickBoth(Pair.SecondsToTicks(1.2f));
            last = await ReadObservedSample();
            Assert.That(last.Weather, Is.EqualTo(FishingWeather.Rain), "Must observe the actual initial stock Rain window on both clients; do not manufacture a missed front.");
            Assert.That(last.Rain, Is.Not.Null);
            Assert.That(last.Daylight, Is.True);
            await CheckCaption(last);
            await Server.WaitAssertion(() =>
            {
                Assert.That(ticker.RoundDuration().TotalSeconds, Is.LessThan(FirstStockFrontSeconds));
                AssertOriginalStockUnchanged(originalStock, domainMap);
            });
            await TickBoth(Pair.SecondsToTicks(1.8f));
            await Server.WaitAssertion(() =>
            {
                var mapGrid = SComp<QuantumServerComponent>(serverUid).DomainGridUid!.Value;
                var query = SEntMan.AllEntityQueryEnumerator<PoweredLightComponent,TransformComponent>();
                var count = 0;
                while (query.MoveNext(out var uid,out var light,out var xform))
                {
                    if (xform.GridUid != mapGrid) continue;
                    Assert.That(SEntMan.System<PowerReceiverSystem>().IsPowered(uid),Is.True);
                    Assert.That(light.CurrentLit,Is.True);
                    count++;
                }
                Assert.That(count,Is.EqualTo(3));
            });
            // The shared UTC clock begins at local 420. The next 240-local-minute
            // weather window starts at local 480, exactly 90 real seconds. Reach the
            // last second of Rain using regular paired native ticks, not a time setter,
            // altered clock CVar, test prototype, forecast or forced weather status.
            for (var i = 0; i < 24; i++)
            {
                double remaining = 0;
                await Server.WaitAssertion(() =>
                    remaining = FirstStockFrontSeconds - 1 - ticker.RoundDuration().TotalSeconds);
                if (remaining <= 0)
                    break;
                await TickBoth(Math.Max(1, Pair.SecondsToTicks((float)Math.Min(5, remaining))));
            }
            await Server.WaitAssertion(() =>
            {
                Assert.That(ticker.RoundDuration().TotalSeconds, Is.GreaterThanOrEqualTo(FirstStockFrontSeconds - 1));
                Assert.That(ticker.RoundDuration().TotalSeconds, Is.LessThan(FirstStockFrontSeconds));
                Assert.That(model.TryGetCurrent(TestProfile, out var actual), Is.True);
                Assert.That(actual.Weather, Is.EqualTo(FishingWeather.Rain));
                Assert.That(actual.LinePressure, Is.EqualTo(.11f));
                Assert.That(Capture().Weather, Is.EqualTo(FishingWeather.Rain));
                AssertOriginalStockUnchanged(originalStock, domainMap);
            });
            for (var i = 0; i < 20 && !seenWind; i++)
            {
                last = await ReadObservedSample();
                seenWind = last.Weather == FishingWeather.Wind;
                if (!seenWind)
                    await TickBoth(Pair.SecondsToTicks(0.5f));
            }
            Assert.That(seenWind, Is.True, "Both actual clients must observe the natural stock Rain-to-Wind front.");
            Assert.That(last.Rain, Is.Null);
            await CheckCaption(last);
            await Server.WaitAssertion(() =>
            {
                Assert.That(ticker.RoundDuration().TotalSeconds, Is.GreaterThanOrEqualTo(FirstStockFrontSeconds));
                Assert.That(ticker.RoundDuration().TotalSeconds, Is.LessThan(NextStockFrontSeconds));
                Assert.That(model.TryGetCurrent(TestProfile, out var actual), Is.True);
                Assert.That(actual.Weather, Is.EqualTo(FishingWeather.Wind));
                Assert.That(actual.LinePressure, Is.EqualTo(.035f));
                AssertOriginalStockUnchanged(originalStock, domainMap);
            });
            // Full day/night movement is separately proven by real accelerated visual test plus
            // exact stock curve below; this short stock transition is not a full cycle.

            FishClockSample frozen = default;
            await Server.WaitAssertion(() =>
            {
                frozen = Capture();
                AssertOriginalStockUnchanged(originalStock, domainMap);
                mapSystem.SetPaused(mapId, true);
            });
            await TickBoth(Pair.SecondsToTicks(3));
            // Actual replicated MapComponent pause, not a local mock or a ticking forecast.
            await Client.WaitAssertion(() => Assert.That(CEntMan.System<FloatCycleClientSystem>()
                .TryGetLocalFishingTime(out _, out _), Is.False));
            await observer.Client.WaitAssertion(() => Assert.That(observer.Client.EntMan.System<FloatCycleClientSystem>()
                .TryGetLocalFishingTime(out _, out _), Is.False));
            await Server.WaitAssertion(() =>
            {
                var env = SComp<FishingMapEnvironmentComponent>(domainMap);
                Assert.That(env.LocalTime, Is.EqualTo(frozen.Local));
                Assert.That(SComp<FishingSkyComponent>(domainMap).LocalMinute, Is.EqualTo((ushort) Math.Floor(frozen.Local.MinuteOfDay)));
                Assert.That(SEntMan.System<FishingMapEnvironmentSystem>().TryGetConditions(mapId, out _), Is.False);
                Assert.That(SComp<MapLightComponent>(domainMap).AmbientLightColor, Is.EqualTo(frozen.Ambient));
                var hasRain = effects.TryGetStatusEffect(domainMap, "WeatherRain", out var existing);
                Assert.That(hasRain, Is.EqualTo(frozen.Rain != null));
                if (existing is { } rain)
                    Assert.That(SEntMan.GetNetEntity(rain), Is.EqualTo(frozen.Rain));
                Assert.That(model.TryGetCurrent(TestProfile, out var actual), Is.True);
                Assert.That(actual.LocalTime, Is.Not.EqualTo(frozen.Local));
                AssertOriginalStockUnchanged(originalStock, domainMap);
                mapSystem.SetPaused(mapId, false);
            });
            last = await ReadObservedSample();
            Assert.That(last.Local, Is.Not.EqualTo(frozen.Local));

            EntityUid newMap = default;
            StockWitness newStock = null!;
            FishingLocalTime beforeRelaunch = default;
            await Server.WaitAssertion(() =>
            {
                Server.PlayerMan.SetAttachedEntity(observerSession!, null);
                SEntMan.DeleteEntity(observerAvatar);
                observerAvatar = default;
                Assert.That(model.TryGetCurrent(TestProfile, out var current), Is.True);
                beforeRelaunch = current.LocalTime;
                var server = SComp<QuantumServerComponent>(serverUid);
                AssertOriginalStockUnchanged(originalStock, domainMap);
                Assert.That(server.ObjectivePoints, Is.Zero);
                Assert.That(quantum.StopDomain((serverUid, server), immediate: true), Is.True);
                Assert.That(SEntMan.Deleted(domainMap), Is.True);
                server.Points = 1; // fixture funding only for relaunch
                Assert.That(quantum.TryColdBoot(serverUid, TestDomain), Is.True);
                newMap = server.DomainMapUid!.Value;
                Assert.That(newMap, Is.Not.EqualTo(domainMap));
                newStock = CaptureOriginalStock(newMap, assertAuthoredAnchors: true);
                Assert.That(newStock.Generation, Is.Not.EqualTo(originalStock.Generation));
                Assert.That(newStock.Issuer, Is.Not.SameAs(originalStock.Issuer));
                Assert.That(newStock.Crate, Is.Not.EqualTo(originalStock.Crate));
                Assert.That(newStock.AllOriginalUids.Intersect(originalStock.AllOriginalUids), Is.Empty);
                Assert.That(server.ObjectivePoints, Is.Zero);
            });
            await TickBoth(Pair.SecondsToTicks(1.2f));
            await Server.WaitAssertion(() =>
            {
                // Let the real map deletion lifecycle run; never delete or reissue any
                // of the old stock from the test. The next cold boot has its own exact UIDs.
                Assert.That(originalStock.AllOriginalUids.All(uid => SEntMan.Deleted(uid)), Is.True);
                AssertOriginalStockUnchanged(newStock, newMap);
                var env = SComp<FishingMapEnvironmentComponent>(newMap);
                var before = beforeRelaunch.Day * 1440 + beforeRelaunch.MinuteOfDay;
                var actual = env.LocalTime.Day * 1440 + env.LocalTime.MinuteOfDay;
                Assert.That(actual, Is.GreaterThanOrEqualTo(before));
                Assert.That(SComp<FishingSkyComponent>(newMap).LocalMinute, Is.EqualTo((ushort) Math.Floor(env.LocalTime.MinuteOfDay)));
                Assert.That(effects.TryGetStatusEffect(TestMap!.MapUid, "WeatherSnowfallLight", out var snow) && snow == stationSnow, Is.True);
            });
            // The old viewer returned to its station body; the new live domain sample
            // is not a forecast available on another map or on a detached observer.
            await Client.WaitAssertion(() =>
            {
                var player = Client.ResolveDependency<Robust.Client.Player.IPlayerManager>();
                Assert.That(player.LocalEntity, Is.Not.Null);
                Assert.That(CEntMan.TryGetEntity(netStationMap, out var station), Is.True);
                Assert.That(CEntMan.GetComponent<TransformComponent>(player.LocalEntity!.Value).MapUid, Is.EqualTo(station));
                Assert.That(CEntMan.System<FloatCycleClientSystem>().TryGetLocalFishingTime(out _, out _), Is.False);
            });
            await observer.Client.WaitAssertion(() => Assert.That(observer.Client.EntMan.System<FloatCycleClientSystem>()
                .TryGetLocalFishingTime(out _, out _), Is.False));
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

        async Task CheckCaption(FishClockSample sample)
        {
            await Client.WaitAssertion(() =>
            {
                var fishing = CEntMan.System<FloatCycleClientSystem>();
                Assert.That(fishing.TryGetLocalFishingTime(out var modelWeather, out var localMinute), Is.True);
                Assert.That(modelWeather, Is.EqualTo(sample.Weather));
                Assert.That(localMinute, Is.EqualTo((ushort) Math.Floor(sample.Local.MinuteOfDay)));
                var locale = Client.ResolveDependency<ILocalizationManager>();
                var previousCulture = locale.DefaultCulture!;
                var ui = Client.ResolveDependency<IUserInterfaceManager>();
                var probe = new Label { ClipText = false, OutlineThicknessOverride = 1.35f };
                ui.PopupRoot.AddChild(probe);
                try
                {
                    foreach (var culture in new[] { "ru-RU", "en-US" })
                    {
                        locale.SetCulture(CultureInfo.GetCultureInfo(culture));
                        var russian = culture == "ru-RU";
                        var name = modelWeather switch
                        {
                            FishingWeather.Clear => russian ? "Штиль" : "Calm",
                            FishingWeather.Wind => russian ? "Ветер" : "Wind",
                            FishingWeather.Rain => russian ? "Дождь" : "Rain",
                            _ => throw new ArgumentOutOfRangeException(nameof(modelWeather)),
                        };
                        var time = $"{localMinute / 60:D2}:{localMinute % 60:D2}";
                        var prefix = russian ? "Условия ловли" : "Fishing conditions";
                        if (!captionCaches.TryGetValue(culture, out var cache))
                            captionCaches[culture] = cache = new FloatCycleHudController.CaptionCache();
                        var text = cache.Resolve("float-fishing-waiting", (modelWeather, localMinute), locale.DefaultCulture);
                        Assert.That(text, Is.EqualTo($"{prefix}: {time} · {name}"));
                        Assert.That(cache.Resolve("float-fishing-waiting", (modelWeather, localMinute), locale.DefaultCulture), Is.SameAs(text));
                        if (previousCaptions.TryGetValue(culture, out var old))
                            Assert.That(text, Is.Not.EqualTo(old), "The same cache sees the actual observed Rain-to-Wind front.");
                        previousCaptions[culture] = text;
                        probe.Text = text!;
                        probe.Measure(new Vector2(float.PositiveInfinity));
                        Assert.That(probe.DesiredSize.X, Is.LessThanOrEqualTo(242f),
                            "Native 246-logical-pixel waiting caption with glyph outline margin.");
                    }
                }
                finally
                {
                    ui.PopupRoot.RemoveChild(probe);
                    probe.Dispose();
                    locale.SetCulture(previousCulture);
                }
            });
        }

        // Observe native originals by runtime identity and authored coordinates, not
        // by the serialized map UIDs (312, 313 and 338). No opening, taking, mounting,
        // fake issue, direct power/clock assignment, attempt to cast or payout here.
        StockWitness CaptureOriginalStock(EntityUid map, bool assertAuthoredAnchors)
        {
            var run = SComp<QuantumServerComponent>(serverUid);
            Assert.That(run.DomainMapUid, Is.EqualTo(map));
            Assert.That(run.DomainGridUid, Is.Not.Null);
            var grid = run.DomainGridUid!.Value;
            var rodQuery = SEntMan.AllEntityQueryEnumerator<MudwaterLoanerRuntimeComponent, TransformComponent>();
            var rodStates = new List<MudwaterBaitSlotState>();
            var rodPositions = new List<Vector2>();
            var baitSystem = SEntMan.System<MudwaterLoanerBaitSystem>();
            while (rodQuery.MoveNext(out var uid, out var origin, out var tx))
            {
                if (tx.MapUid != map)
                    continue;
                Assert.That(tx.GridUid, Is.EqualTo(grid));
                Assert.That(tx.ParentUid, Is.EqualTo(grid));
                Assert.That(origin.Server, Is.EqualTo(serverUid));
                Assert.That(origin.Map, Is.EqualTo(map));
                Assert.That(origin.Grid, Is.EqualTo(grid));
                Assert.That(baitSystem.TryReadSlotState(uid, out var slot), Is.True);
                Assert.That(slot.Rig, Is.EqualTo(uid));
                Assert.That(slot.Origin, Is.SameAs(origin));
                Assert.That(slot.Bait, Is.Null);
                Assert.That(slot.BaitIdentity, Is.Null);
                Assert.That(slot.BaitGeneration, Is.Zero);
                Assert.That(slot.BaitRevision, Is.Zero);
                Assert.That(slot.BaitSlot.ContainedEntities, Is.Empty);
                Assert.That(slot.RodIdentity.FishingLure, Is.Null);
                rodStates.Add(slot);
                rodPositions.Add(tx.Coordinates.Position);
            }
            Assert.That(rodStates, Has.Count.EqualTo(2));
            if (assertAuthoredAnchors)
            {
                // Both original floor positions from the actual merged MO map.
                Assert.That(rodPositions, Is.EquivalentTo(new[] { new Vector2(3.6f, 25.55f), new Vector2(4.52f, 25.53f) }));
            }

            var crateQuery = SEntMan.AllEntityQueryEnumerator<MudwaterBaitIssuerComponent, TransformComponent>();
            EntityUid crate = default;
            MudwaterBaitIssuerComponent? issuer = null;
            while (crateQuery.MoveNext(out var uid, out var marker, out var tx))
            {
                if (tx.MapUid != map)
                    continue;
                Assert.That(crate.IsValid(), Is.False, "Exactly one original Mudwater issuer on this real map.");
                crate = uid;
                issuer = marker;
                Assert.That(tx.GridUid, Is.EqualTo(grid));
                Assert.That(tx.ParentUid, Is.EqualTo(grid));
                Assert.That(tx.Coordinates.Position, Is.EqualTo(new Vector2(5.5f, 25.5f)));
                Assert.That(SComp<MetaDataComponent>(crate).EntityPrototype?.ID, Is.EqualTo("CrateWooden"));
            }
            Assert.That(crate.IsValid() && issuer != null, Is.True);
            var boundIssuer = issuer!;
            Assert.That(boundIssuer.Crate, Is.EqualTo(crate));
            Assert.That(boundIssuer.Generation, Is.Not.EqualTo(Guid.Empty));
            // This canonical existing helper validates closed storage, exact 24 native
            // issued UIDs (12 bread+12 dough), ownership, original generation and parent.
            var portions = MudwaterNativeBaitTestSupport.OriginalCrate(SEntMan, crate, serverUid, map, grid);
            Assert.That(portions.Intersect(rodStates.Select(slot => slot.Rig)), Is.Empty);
            var result = new StockWitness(crate, boundIssuer, boundIssuer.Generation, rodStates.OrderBy(slot => slot.Rig.Id).ToArray(), portions);
            Assert.That(result.AllOriginalUids.Distinct().Count(), Is.EqualTo(27));
            return result;
        }

        void AssertOriginalStockUnchanged(StockWitness expected, EntityUid map)
        {
            var actual = CaptureOriginalStock(map, assertAuthoredAnchors: false);
            Assert.That(actual.Crate, Is.EqualTo(expected.Crate));
            Assert.That(actual.Issuer, Is.SameAs(expected.Issuer));
            Assert.That(actual.Generation, Is.EqualTo(expected.Generation));
            Assert.That(actual.Rods, Is.EqualTo(expected.Rods));
            Assert.That(actual.Portions, Is.EqualTo(expected.Portions));
            Assert.That(SComp<QuantumServerComponent>(serverUid).ObjectivePoints, Is.Zero);
        }

        void SetBreathable(EntityUid map)
        {
            var gas = new float[Atmospherics.AdjustedNumberOfGases];
            gas[(int) Gas.Oxygen] = 21.824779f;
            gas[(int) Gas.Nitrogen] = 82.10312f;
            atmosphere.SetMapAtmosphere(map, false, new GasMixture(gas, Atmospherics.T20C));
        }
    }

    [Test]
    public async Task ProductionProfileKeepsExactClockAndContinuousDaylightCurve()
    {
        await Server.WaitAssertion(() =>
        {
            var model=MudwaterStockWeatherFixture.AssertStock(SProtoMan);
            var p=SProtoMan.Index<FishingWeatherPrototype>(TestProfile);
            var front = TimeSpan.FromSeconds(90);
            var sunset = TimeSpan.FromSeconds(1155);
            var nextSunrise = TimeSpan.FromSeconds(2085);
            var tick = TimeSpan.FromTicks(1);
            // Exact shared UTC arithmetic, with the original real stock profile.
            // These are actual conditions, not the intentionally imperfect forecast.
            Assert.That(model.GetConditions(front - tick, 2).Weather, Is.EqualTo(FishingWeather.Rain));
            Assert.That(model.GetConditions(front, 2).Weather, Is.EqualTo(FishingWeather.Wind));
            Assert.That(model.GetConditions(front - tick, 2).LinePressure, Is.EqualTo(.11f));
            Assert.That(model.GetConditions(front, 2).LinePressure, Is.EqualTo(.035f));
            Assert.That(model.GetConditions(front, 2).LocalTime, Is.EqualTo(new FishingLocalTime(0, 480)));
            Assert.That(model.GetConditions(sunset - tick, 2).Daylight, Is.True);
            Assert.That(model.GetConditions(sunset, 2).Daylight, Is.False);
            Assert.That(model.GetConditions(sunset, 2).LocalTime, Is.EqualTo(new FishingLocalTime(0, 1190)));
            Assert.That(model.GetConditions(nextSunrise - tick, 2).Daylight, Is.False);
            Assert.That(model.GetConditions(nextSunrise, 2).Daylight, Is.True);
            Assert.That(model.GetConditions(nextSunrise, 2).LocalTime, Is.EqualTo(new FishingLocalTime(1, 370)));
            Color At(double minute)=>FishingMapEnvironmentSystem.AmbientFor(p,new(0,minute));
            var day=At((p.SunriseMinute+p.SunsetMinute)/2.0);
            var night=At(((p.SunriseMinute+p.SunsetMinute+1440)/2.0)%1440);
            Assert.That((double)night.GByte/day.GByte,Is.InRange(.50,.70));
            Assert.That(night.BByte,Is.GreaterThan(night.GByte));
            Assert.That(night.GByte,Is.GreaterThan(night.RByte));
            Assert.That(At(p.SunriseMinute-.000001),Is.EqualTo(At(p.SunriseMinute+.000001)));
            Assert.That(At(p.SunsetMinute-.000001),Is.EqualTo(At(p.SunsetMinute+.000001)));
            Assert.That(At(1439.999999),Is.EqualTo(At(0)));
        });
    }

    private readonly record struct FishClockSample(FishingLocalTime Local, bool Daylight, FishingWeather Weather, Color Ambient, NetEntity? Rain);

    private sealed record StockWitness(EntityUid Crate, MudwaterBaitIssuerComponent Issuer, Guid Generation,
        MudwaterBaitSlotState[] Rods, EntityUid[] Portions)
    {
        public IEnumerable<EntityUid> AllOriginalUids => Rods.Select(slot => slot.Rig).Concat(Portions).Append(Crate);
    }
}

internal static class MudwaterStockWeatherFixture
{
    internal const string Profile = "MudwaterRiver";
    internal static FishingWeatherSchedule AssertStock(IPrototypeManager manager)
    {
        var p = manager.Index<FishingWeatherPrototype>(Profile);
        Assert.That(p.Draft,Is.False);
        Assert.That(p.UtcOffsetMinutes,Is.EqualTo(-360));
        Assert.That(FishingSimulationClock.Default.CycleMinutes,Is.EqualTo(36));
        Assert.That(FishingSimulationClock.ToLocal(FishingSimulationClock.Default.AbsoluteLocalMinute(TimeSpan.Zero,p.UtcOffsetMinutes!.Value)).MinuteOfDay,Is.EqualTo(420));
        Assert.That(p.SunriseMinute,Is.EqualTo(370));
        Assert.That(p.SunsetMinute,Is.EqualTo(1190));
        Assert.That(p.WeatherWindowMinutes,Is.EqualTo(240));
        Assert.That(p.Weather.Select(r=>r.Kind),Is.EquivalentTo(new[] { FishingWeather.Clear,FishingWeather.Wind,FishingWeather.Rain }));
        var calm = p.Weather.Single(r=>r.Kind == FishingWeather.Clear);
        Assert.That(calm.DayBite,Is.EqualTo(new[] {.84,1.01,1.31,.84,1.12,1.34,.95}));
        Assert.That(calm.NightBite,Is.EqualTo(new[] {.89,.63,.40,.55,.80}));
        foreach (var r in p.Weather)
        {
            var rain = r.Kind == FishingWeather.Rain;
            var wind = r.Kind == FishingWeather.Wind;
            Assert.That(r.Weight,Is.EqualTo(rain ? 10 : wind ? 35 : 55));
            Assert.That(r.LinePressure,Is.EqualTo(rain ? .11f : wind ? .035f : 0f));
            Assert.That(r.DayBite.Count,Is.EqualTo(calm.DayBite.Count));
            Assert.That(r.NightBite.Count,Is.EqualTo(calm.NightBite.Count));
            foreach (var (a,b) in r.DayBite.Zip(calm.DayBite).Concat(r.NightBite.Zip(calm.NightBite)))
                Assert.That(a,Is.EqualTo(b*(rain ? 1.1 : 1)).Within(1e-10));
        }
        Assert.That(manager.Index<BitrunningVirtualDomainPrototype>("MudwaterRiver").FishingEnvironmentProfile?.Id,Is.EqualTo(Profile));
        Assert.That(manager.Index<BitrunningVirtualDomainPrototype>("LoneStarLake").FishingEnvironmentProfile?.Id,Is.EqualTo("LoneStarLake"));
        return p.CreateSchedule();
    }
}
