// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using Content.Arcane.Client.Fishing;
using Content.Arcane.Common.Bitrunning.Components;
using Content.Arcane.Common.Input;
using Content.Arcane.Server.Bitrunning.Components;
using Content.Arcane.Server.Bitrunning.Systems;
using Content.Arcane.Server.Fishing;
using Content.Arcane.Server.Fishing.Workbench;
using Content.Arcane.Shared.Bitrunning;
using Content.Arcane.Shared.Bitrunning.Components;
using Content.Arcane.Shared.Bitrunning.Prototypes;
using Content.Arcane.Shared.Bitrunning.Systems;
using Content.Arcane.Shared.Fishing;
using Content.Arcane.Shared.Fishing.Workbench;
using Content.Client.Gameplay;
using Content.Client.Interaction;
using Content.Goobstation.Shared.Fishing.Components;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Pair;
using Content.Server.Atmos.EntitySystems;
using Content.Server.GameTicking;
using Content.Server.Movement.Components;
using Content.Server.Power.Components;
using Content.Server.Power.EntitySystems;
using Content.Server.Station.Systems;
using Content.Shared.Actions;
using Content.Shared.Actions.Components;
using Content.Shared.Atmos;
using Content.Shared.DeviceLinking;
using Content.Shared.Doors.Components;
using Content.Shared.Doors.Systems;
using Content.Shared.GameTicking;
using Content.Shared.Gravity;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Input;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Item;
using Content.Shared.Mind;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Power.Components;
using Content.Shared.Storage;
using Content.Shared.Storage.Components;
using Content.Shared.Throwing;
using Content.Shared.Verbs;
using Content.Shared.Station;
using Content.Shared.Station.Components;
using Robust.Client.Input;
using Robust.Client.State;
using Robust.Client.UserInterface;
using Robust.Shared.Containers;
using Robust.Shared.ContentPack;
using Robust.Shared.GameObjects;
using Robust.Shared.Input;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Events;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;
using Robust.UnitTesting.Pool;

namespace Content.IntegrationTests.Tests._Arcane.Fishing;

// Same connected server, station, body, original ID and game round throughout. Only infrastructure
// and the ordinary actor are fixture-created. No point seeding, direct boot or pre-unlocked license.
public sealed partial class PublicEmeraldDockNativeTest : GameTest
{
    private sealed record FundedStation(EntityUid Body, EntityUid Mind, EntityUid Card, EntityUid Station,
        EntityUid Grid, EntityUid Map, EntityUid Console, EntityUid Server, EntityUid Byteforge, EntityUid Pod,
        EntityUid Gravity, NetEntity NetBody, NetEntity NetConsole, NetEntity NetServer, EntityUid[] Apcs,
        EntityUid[] Cables, uint Balance, int ServerPoints, int ForgePulse, Dictionary<EntityUid,HashSet<EntityUid>> TexasCrates);
    private async Task<FundedStation> EarnTwoTexasRuns()
    {
        const string Domain="LoneStarLake", Profile="ArcaneLoneStarCoveFishingWater";
        const string ResourceSha="E14E9A0177087A5CE77A8DBBA58D2691B7F151CCA4A357181BA841F4C634BEE9";
        var ticker = SEntMan.System<ServerGameTicker>();
        var maps = SEntMan.System<SharedMapSystem>();
        var stations = SEntMan.System<ServerStationSystem>();
        var lifecycle = SEntMan.System<FishingResearchLifecycleSystem>();
        var minds = SEntMan.System<SharedMindSystem>();
        var accounts = SEntMan.System<BitrunningPointsSystem>();
        var inventory = SEntMan.System<InventorySystem>();
        var atmosphere = SEntMan.System<AtmosphereSystem>();
        var batteries = SEntMan.System<BatterySystem>();
        var mobState = SEntMan.System<MobStateSystem>();
        var interactions = SEntMan.System<SharedInteractionSystem>();
        var links = SEntMan.System<SharedDeviceLinkSystem>();
        var ui = SEntMan.System<SharedUserInterfaceSystem>();
        var hands = SEntMan.System<SharedHandsSystem>();
        var containers = SEntMan.System<SharedContainerSystem>();
        var cycle = SEntMan.System<FloatCycleSystem>();
        var zones = SEntMan.System<FishingZoneSystem>();
        var transform = SEntMan.System<SharedTransformSystem>();
        var published = SEntMan.System<VerifiedCatchPublicationProbeSystem>();
        var clock = Stopwatch.StartNew();
        var owner = ServerSession!;
        EntityUid body = default, mind = default, card = default, station = default, grid = default, map = default;
        EntityUid console = default, server = default, byteforge = default, pod = default, gravityGenerator = default;
        EntityUid controlled = default, movementGrid = default, movementMap = default;
        EntityUid currentAvatar = default, domainMap = default, domainGrid = default, rod = default;
        EntityUid south = default, divider = default, texasRack = default, cache = default, reward = default;
        NetEntity netBody = default, netConsole = default, netServer = default, netControlled = default;
        List<EntityUid> apcs = [], cables = [];
        var issuedRods = new Dictionary<EntityUid,LoneStarLoanerRuntimeComponent>();
        LoneStarLoanerRuntimeComponent? originalIssue = null;
        HashSet<Guid> receiptIds = [];
        HashSet<EntityUid> fishIds = [];
        HashSet<uint> nonces = [];
        HashSet<EntityUid> stationCrates = [], rewardContents = [], initialFish = [];
        QuantumServerComponent run = null!;
        StationDataComponent registeredData = null!;
        FishingResearchStationLedgerComponent registeredMarker = null!;
        FishingResearchRegistrationSnapshot registeredStation = default;
        var stopRequest = TimeSpan.Zero;
        var cooldownEnd = TimeSpan.Zero;
        var chargeBeforeCooldown = 0f;
        var startingCharge = 0f;
        var texasPoints = 0;
        var pulseBefore = 0;
        uint texasAccount = 0;
        int entryPoints=0; uint entryNp=0;
        Dictionary<EntityUid,HashSet<EntityUid>> history=new();
        HashSet<EntityUid> priorFish=[]; HashSet<Guid> priorReceipts=[];
            // Deliberately small controlled station fixture; only infrastructure/body/card are fixture-created.
            // No authored WonderBox/ordinary-shift timing claim. Native Texas map loads from its public definition.
            await Server.WaitAssertion(() =>
            {
                Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.PreRoundLobby));
                Assert.That(owner.AttachedEntity, Is.Null);
                using var stream = Server.ResolveDependency<IResourceManager>().ContentFileRead(
                    new ResPath("/Maps/_Arcane/Bitrun/fishing/lone-star-lake.yml"));
                Assert.That(Convert.ToHexString(SHA256.HashData(stream)), Is.EqualTo(ResourceSha));
                ticker.Paused = false;
                ticker.SetGamePreset("sandbox");
                ticker.StartRound(force:true);
                Assert.That(ticker.RunLevel,Is.EqualTo(GameRunLevel.InRound));
                Assert.That(owner.AttachedEntity,Is.Null);
                ticker.PlayerJoinGame(owner,silent:true);
            });
            await Pair.RunTicksSync(3);
            await Pair.CreateTestMap();
            await Server.WaitAssertion(() =>
            {
                Assert.That(owner.AttachedEntity,Is.Null);
                map=TestMap!.MapUid;
                grid=TestMap.Grid.Owner;
                var gas=new float[Atmospherics.AdjustedNumberOfGases];
                gas[(int)Gas.Oxygen]=21.824779f;
                gas[(int)Gas.Nitrogen]=82.10312f;
                atmosphere.SetMapAtmosphere(map,false,new GasMixture(gas,Atmospherics.T20C));
                var plating=new Tile(Server.ResolveDependency<ITileDefinitionManager>()["Plating"].TileId);
                List<(Vector2i,Tile)> tiles=[];
                for(var x=-4;x<=5;x++)
                for(var y=-3;y<=3;y++)
                    tiles.Add((new Vector2i(x,y),plating));
                maps.SetTiles(grid,TestMap.Grid.Comp,tiles);
                maps.SetTiles(grid,TestMap.Grid.Comp,
                    Enumerable.Range(-25,21).Select(x=>(new Vector2i(x,0),plating)).ToList());
                // Actual late station initialization after round start, matching the native F1 lifecycle test.
                // No manually attached StationData or synthetic StationPostInit event.
                station=stations.InitializeNewStation(new StationConfig
                {
                    StationPrototype="TestStation", StationComponentOverrides=new(),
                }, [grid], "Public Emerald earned-entry QA");
                Assert.That(stations.GetLargestGrid(station),Is.EqualTo(grid));
                Assert.That(lifecycle.TryGetStationRegistration(station,out registeredStation),Is.True);
                Assert.That(registeredStation.Station,Is.EqualTo(station));
                Assert.That(registeredStation.RoundId,Is.EqualTo(ticker.RoundId));
                Assert.That(registeredStation.Revision,Is.EqualTo(1));
                registeredData=SComp<StationDataComponent>(station);
                registeredMarker=SComp<FishingResearchStationLedgerComponent>(station);
                CheckStationAuthority();
                Assert.That(lifecycle.TryGetStationRunReceipts(station,out var initialReceipts),Is.True);
                Assert.That(initialReceipts,Is.Empty);
                for(var x=-25;x<=3;x++) cables.Add(SSpawnAtPosition("CableApcExtension",AtStation(x,0)));
                for(var x=-25;x<=-2;x++) apcs.Add(SSpawnAtPosition("APCHyperCapacity",AtStation(x,0)));
                server=SSpawnAtPosition("QuantumServer",AtStation(2,0));
                console=SSpawnAtPosition("QuantumConsole",AtStation(1,0));
                pod=SSpawnAtPosition("Netpod",AtStation(3,0));
                byteforge=SSpawnAtPosition("Byteforge",AtStation(0,0));
                gravityGenerator=SSpawnAtPosition("GravityGeneratorMini",AtStation(-1,1));
                links.SaveLinks(null,server,console,[("BitrunningServerSource","BitrunningConsoleSink")]);
                links.SaveLinks(null,server,pod,[("BitrunningServerSource","BitrunningNetpodSink")]);
                links.SaveLinks(null,server,byteforge,[("BitrunningServerSource","BitrunningByteforgeSink")]);
                run=SComp<QuantumServerComponent>(server);
                Assert.That(run.Points,Is.Zero);
                Assert.That(run.ScannerTier,Is.EqualTo(1));
                Assert.That(run.QualityBonus,Is.Zero);
                Assert.That(run.DomainMapUid,Is.Null);
                Assert.That(run.ActiveConnections,Is.Empty);
                Assert.That(DomainMaps(),Is.Empty);
                netConsole=SEntMan.GetNetEntity(console);
                netServer=SEntMan.GetNetEntity(server);
                Assert.That(SComp<NetpodComponent>(pod).LinkedServer,Is.EqualTo(server));
                Assert.That(SEntMan.System<ByteforgeSystem>().HasLinkedByteforge(server,run),Is.True);
                Assert.That(links.GetLinks(server,console),Does.Contain((new ProtoId<SourcePortPrototype>("BitrunningServerSource"),new ProtoId<SinkPortPrototype>("BitrunningConsoleSink"))));
                Assert.That(links.GetLinks(server,pod),Does.Contain((new ProtoId<SourcePortPrototype>("BitrunningServerSource"),new ProtoId<SinkPortPrototype>("BitrunningNetpodSink"))));
                Assert.That(links.GetLinks(server,byteforge),Does.Contain((new ProtoId<SourcePortPrototype>("BitrunningServerSource"),new ProtoId<SinkPortPrototype>("BitrunningByteforgeSink"))));
                pulseBefore=SComp<ByteforgeComponent>(byteforge).VisualPulseSerial;
                Assert.That(pulseBefore,Is.Zero);
            });
            // Same finite-power/actual native atmosphere comparator as the previously measured small C fixture.
            // No living runner exists while the fixture's air and stock gravity stabilize.
            Vector2i[] stationAirTiles=[new(1,1),new(2,1),new(3,1),new(3,0),new(3,2)];
            Vector3[]? priorAir=null;
            var stableAir=0;
            await Pair.RunTicksSync(Pair.SecondsToTicks(3));
            for(var i=0;i<24 && stableAir<3;i++)
            {
                await Pair.RunTicksSync(Pair.SecondsToTicks(1));
                await Server.WaitAssertion(()=>
                {
                    Assert.That(owner.AttachedEntity,Is.Null);
                    var air=stationAirTiles.Select(tile=>
                    {
                        var mix=atmosphere.GetTileMixture(grid,null,tile,excite:false);
                        Assert.That(mix,Is.Not.Null);
                        return new Vector3(mix!.Pressure,mix.GetMoles(Gas.Oxygen),mix.Temperature);
                    }).ToArray();
                    var normal=air.All(a=>a.X is >=95f and <=105f && a.Y is >=20f and <=24f && a.Z is >=290f and <=297f);
                    var unchanged=priorAir!=null && air.Zip(priorAir).All(pair=>
                        MathF.Abs(pair.First.X-pair.Second.X)<=1f && MathF.Abs(pair.First.Y-pair.Second.Y)<=.25f &&
                        MathF.Abs(pair.First.Z-pair.Second.Z)<=.5f);
                    stableAir=normal && unchanged ? stableAir+1 : 0;
                    priorAir=air;
                });
            }
            Assert.That(stableAir,Is.EqualTo(3),"Actual stable station air must precede the fixture body's creation.");
            var powered=false;
            for(var i=0;i<30 && !powered;i++)
            {
                await Pair.RunTicksSync(Pair.SecondsToTicks(1));
                await Server.WaitAssertion(()=>powered=HubDevices().All(uid=>SComp<ApcPowerReceiverComponent>(uid).Powered) &&
                    SComp<GravityGeneratorComponent>(gravityGenerator).GravityActive && SComp<GravityComponent>(grid).Enabled);
            }
            Assert.That(powered,Is.True,"Actual finite station network never became healthy; no receiver bypass.");
            await Server.WaitAssertion(()=>
            {
                startingCharge=CheckHubPower();
                Assert.That(startingCharge,Is.GreaterThan(4_600_000f));
                Assert.That(owner.AttachedEntity,Is.Null);
                body=SSpawnAtPosition("MobHuman",AtStation(1,1));
                card=SSpawnAtPosition("PassengerIDCard",AtStation(1,1));
                var uniform=SSpawnAtPosition("ClothingUniformJumpsuitColorGrey",AtStation(1,1));
                Assert.That(inventory.TryEquip(body,uniform,"jumpsuit"),Is.True);
                Assert.That(inventory.TryEquip(body,card,"id"),Is.True);
                Assert.That(accounts.GetPointComp(body)?.Owner,Is.EqualTo(card));
                Assert.That(AccountPoints(),Is.Zero);
                Assert.That(run.Points,Is.Zero);
                var created=minds.CreateMind(owner.UserId,"Public Emerald tester");
                mind=created.Owner;
                minds.TransferTo(mind,body,mind:created.Comp);
                Assert.That(owner.AttachedEntity,Is.EqualTo(body));
                controlled=body;movementGrid=grid;movementMap=map;
                netControlled=netBody=SEntMan.GetNetEntity(body);
                stationCrates=StationRewardCrates();
                Assert.That(stationCrates,Is.Empty);
                Assert.That(FishOnMap(map),Is.Empty);
                StationOwner();
                Assert.That(run.State,Is.EqualTo(BitrunningServerState.Ready));
                Mark($"actual controlled stock power ready; nameplate 4.8MJ, charge={startingCharge:F0}J, body={body} mind={mind} card={card}, original default server/NP zero");
            });
            await Client.WaitPost(()=>Client.ResolveDependency<IStateManager>().RequestStateChange<GameplayState>());
            await Pair.ReallyBeIdle(5);
            await Pair.RunTicksSync(10);
            await Pair.RunUntilSynced();
            await Client.WaitAssertion(()=>Assert.That(Client.AttachedEntity,Is.EqualTo(CEntMan.GetEntity(netBody))));
            await OpenConsole();
        for (int expedition=0;expedition<2;expedition++)
        {
            await Server.WaitAssertion(()=>
            {
                entryPoints=run.Points; entryNp=AccountPoints();
                Assert.That(entryPoints,Is.EqualTo(expedition));
                Assert.That(run.ScannerTier, Is.EqualTo(1));
                stationCrates=StationRewardCrates();
                Assert.That(stationCrates,Is.EquivalentTo(history.Keys));
                foreach(var (orig,contents) in history)
                    Assert.That(SComp<EntityStorageComponent>(orig).Contents.ContainedEntities,Is.EquivalentTo(contents));
                pulseBefore=SComp<ByteforgeComponent>(byteforge).VisualPulseSerial;
                issuedRods.Clear(); fishIds.Clear(); receiptIds.Clear(); nonces.Clear();
            });
            await Client.WaitAssertion(()=>
            {
                var cUi=CEntMan.System<SharedUserInterfaceSystem>();
                Assert.That(cUi.TryGetUiState<QuantumConsoleBoundUiState>(CEntMan.GetEntity(netConsole),QuantumConsoleUiKey.Key,out var state),Is.True);
                Assert.That(state!.Connected,Is.True);
                Assert.That(state.Server,Is.EqualTo(netServer));
                Assert.That(state.ServerPoints,Is.EqualTo(entryPoints));
                Assert.That(state.Domains.Single(d=>d.Id==Domain).Cost,Is.Zero);
                var fundingGate=state.Domains.Single(d=>d.Id==PublicDomain);
                Assert.That(fundingGate.Cost,Is.EqualTo(2));
                Assert.That(fundingGate.DeployAvailability,Is.EqualTo(QuantumDeployAvailability.InsufficientPoints));
            });
            // Native denied paid load from the same real underfunded BUI. This is
            // deliberately a denied request, not seeded points or a direct boot.
            await Client.WaitPost(()=>CEntMan.System<SharedUserInterfaceSystem>().ClientSendUiMessage(
                CEntMan.GetEntity(netConsole),QuantumConsoleUiKey.Key,
                new QuantumConsoleLoadDomainMessage(PublicDomain)));
            await Pair.RunTicksSync(20);
            await Pair.RunUntilSynced();
            await Server.WaitAssertion(()=>
            {
                StationOwner();
                Assert.That(run.State,Is.EqualTo(BitrunningServerState.Ready));
                Assert.That(run.CurrentDomain,Is.Null);
                Assert.That(run.DomainMapUid,Is.Null);
                Assert.That(run.Points,Is.EqualTo(entryPoints));
                Assert.That(AccountPoints(),Is.EqualTo(entryNp));
                CheckNoStationReceipt();
                Mark("actual underfunded paid Emerald BUI; no pending station run receipt or history");
            });
            // Native actual client request, not TryColdBoot or a domain-loading helper call.
            await Client.WaitPost(()=>CEntMan.System<SharedUserInterfaceSystem>().ClientSendUiMessage(
                CEntMan.GetEntity(netConsole),QuantumConsoleUiKey.Key,new QuantumConsoleLoadDomainMessage(Domain)));
            await Pair.RunTicksSync(20);
            await Pair.RunUntilSynced();
            await Server.WaitAssertion(()=>
            {
                StationOwner();
                Assert.That(run.State,Is.EqualTo(BitrunningServerState.Running));
                Assert.That(run.CurrentDomain,Is.EqualTo(Domain));
                Assert.That(run.Points,Is.EqualTo(entryPoints));
                Assert.That(AccountPoints(),Is.EqualTo(entryNp));
                Assert.That(run.ObjectiveType,Is.EqualTo(BitrunningObjectiveType.CatchFish));
                Assert.That(run.ObjectiveGoal,Is.EqualTo(5));
                Assert.That(run.ObjectivePoints,Is.Zero);
                Assert.That(run.ObjectiveCompleted,Is.False);
                Assert.That(run.WasRandomizedRun,Is.False);
                domainMap=run.DomainMapUid!.Value;domainGrid=run.DomainGridUid!.Value;
                Assert.That(DomainMaps(),Is.EquivalentTo(new[]{domainMap}));
                initialFish=FishOnMap(domainMap);
                Assert.That(initialFish,Is.Empty);
                texasRack=DomainAt("Rack",7.5f,21.5f);
                // Freeze all six actual keyed original basic identities at cold boot, prior to admission.
                // Choose one by measured native position nearest the authored rack-side approach,
                // with a stable UID tie break; never search for an alternate after admission.
                foreach(var uid in DomainEntities(LoneStarLoanerRuntimeComponent.Prototype))
                {
                    var issue=SComp<LoneStarLoanerRuntimeComponent>(uid);
                    issuedRods.Add(uid,issue);
                    CheckBasicOriginal(uid,issue,onGrid:true);
                    Mark($"coldboot basic issue uid={uid}, actual coordinate={SComp<TransformComponent>(uid).Coordinates}");
                }
                Assert.That(issuedRods,Has.Count.EqualTo(6));
                rod=issuedRods.Keys.OrderBy(uid=>Vector2.DistanceSquared(SComp<TransformComponent>(uid).Coordinates.Position,new Vector2(6.5f,21.5f)))
                    .ThenBy(uid=>uid.Id).First();
                originalIssue=issuedRods[rod];
                south=DomainAt("WoodDoor",6.5f,18.5f);
                divider=DomainAt("WoodDoor",8.5f,20.5f);
                Assert.That(run.HasExplicitCacheMarker,Is.True);
                Assert.That(run.CacheCoordinates,Is.EqualTo(new EntityCoordinates(domainGrid,new Vector2(7.5f,19.5f))));
                Assert.That(run.SpawnCoordinates,Is.EqualTo(new EntityCoordinates(domainGrid,new Vector2(5.5f,19.5f))));
                Assert.That(run.ExitCoordinates,Is.EqualTo(new EntityCoordinates(domainGrid,new Vector2(11.5f,21.5f))));
                Assert.That(SEntMan.HasComponent<BitrunningExitMarkerComponent>(DomainAt("BitrunningExitMarker",11.5f,21.5f)),Is.True);
                Assert.That(SEntMan.HasComponent<BitrunningObjectiveDeliveryPointComponent>(DomainAt("BitrunningObjectiveCacheDeliveryPointMarker",5.5f,21.5f)),Is.True);
                Assert.That(SEntMan.HasComponent<BitrunningObjectiveDeliveryPointComponent>(DomainAt("BitrunningObjectiveCacheDeliveryPointMarker",6.5f,21.5f)),Is.True);
                CheckIncomplete();
                Mark($"actual native zero-cost Texas loaded, frozen original basic={rod}, no fitted use or replenishment");
            });
            await CloseConsole();
            await WalkCells([(2,1),(3,1)]);
            await EnterPod(5,19);
            await Server.WaitAssertion(()=>
            {
                Assert.That(DomainEntities(LoneStarLoanerRuntimeComponent.Prototype),Is.EquivalentTo(issuedRods.Keys));
                foreach(var (uid,issue) in issuedRods) CheckBasicOriginal(uid,issue,onGrid:true);
            });
            await WalkCells([(6,19),(6,20),(6,21)]);
            await Server.WaitAssertion(()=>
            {
                ActiveOwner();
                CheckBasicOriginal(rod,originalIssue!,onGrid:true);
                Assert.That(interactions.InRangeUnobstructed(currentAvatar,texasRack),Is.True);
                Assert.That(interactions.InRangeUnobstructed(currentAvatar,rod),Is.True,"Same coldboot selected original must be reachable; no relocation/alternate.");
            });
            await PressTarget(EngineKeyFunctions.Use,rod);
            await Server.WaitAssertion(()=>
            {
                Assert.That(hands.IsHolding(currentAvatar,rod),Is.True);
                CheckBasicOriginal(rod,originalIssue!,onGrid:false);
                Assert.That(SEntMan.System<LoneStarLoanerAuthoritySystem>().CanUse(currentAvatar,rod),Is.True);
                Mark($"same original basic rod={rod} held by actual avatar={currentAvatar}");
            });
            // Single rack-to-bank walk, no repeated fitted bait trips. Same live run/cast producer.
            await WalkCells([(6,20),(6,19)]);
            await Door(south,true);
            await WalkCells([(6,18),(6,17)]);
            await Door(south,false);
            await WalkCells([(6,16),(6,15),(6,14),(6,13),(6,12),(6,11),(7,11)]);
            for(var attempt=1;attempt<=24;attempt++)
            {
                await CatchAttempt(Domain,Profile,11.5f,11.5f,attempt);
                var completed=false;
                await Server.WaitAssertion(()=>
                {
                    ActiveOwner();
                    Assert.That(FishOnMap(domainMap),Is.EquivalentTo(initialFish.Concat(fishIds)));
                    Assert.That(run.ObjectivePoints,Is.EqualTo(fishIds.Count));
                    Assert.That(published.Observed.Count,Is.EqualTo(fishIds.Count));
                    completed=run.ObjectiveCompleted;
                    Assert.That(completed,Is.EqualTo(fishIds.Count==5));
                    if(!completed) CheckIncomplete();
                    Mark($"actual basic attempt {attempt}/24; same-run credited physical fish {fishIds.Count}/5");
                });
                if(completed) break;
            }
            await Server.WaitAssertion(()=>
            {
                ActiveOwner();
                Assert.That(run.ObjectiveCompleted,Is.True,"Five genuine physical catches not reached in bounded 24 native attempts; no seed, replay or refill.");
                texasPoints=run.Points;texasAccount=AccountPoints();
                var multiplier=1f+run.QualityBonus+(SComp<AvatarConnectionComponent>(currentAvatar).NoHit ? .4f : 0f);
                Assert.That(texasPoints-entryPoints,Is.EqualTo((int)MathF.Round(multiplier)));
                Assert.That(texasPoints-entryPoints,Is.EqualTo(1));
                Assert.That(texasAccount-entryNp,Is.EqualTo((uint)MathF.Round(60*multiplier)));
                CheckFiveReceipts("fifth real basic catch on the bank");
                Assert.That(StationRewardCrates(),Is.EquivalentTo(stationCrates));
                cache=DomainEntities("BitrunningObjectiveCacheStructure").Single();
                Assert.That(SEntMan.HasComponent<BitrunningObjectiveCargoComponent>(cache),Is.True);
                Assert.That(SEntMan.HasComponent<BitrunningDeliveredObjectiveCargoComponent>(cache),Is.False);
                Assert.That(SEntMan.HasComponent<EntityStorageComponent>(cache),Is.False);
                Assert.That(SEntMan.HasComponent<StorageComponent>(cache),Is.False);
                var cachePos=SComp<TransformComponent>(cache).Coordinates.Position;
                Assert.That(((int)MathF.Floor(cachePos.X),(int)MathF.Floor(cachePos.Y)),Is.EqualTo((7,19)));
                Assert.That(run.CompletionLootDelivered,Is.False);
                Assert.That(SComp<ByteforgeComponent>(byteforge).VisualPulseSerial,Is.EqualTo(pulseBefore));
                Mark($"fifth real basic catch: earned server={texasPoints}, original station ID NP={texasAccount}, virtual token={cache} actual pose={cachePos}, no station cargo before delivery");
            });
            await WalkCells([(6,11),(6,12),(6,13),(6,14),(6,15),(6,16),(6,17)]);
            await Door(south,true);
            await WalkCells([(6,18),(6,19)]);
            await Door(south,false);
            // Same actual original token at the authored cache cell. Native target pull
            // input, not a direct system call; the only movement is the original walker.
            await Server.WaitAssertion(() =>
            {
                ActiveOwner();
                Assert.That(DomainEntities("BitrunningObjectiveCacheStructure"),Is.EquivalentTo(new[]{cache}));
                Assert.That(interactions.InRangeUnobstructed(currentAvatar,cache),Is.True);
                Assert.That(SComp<PullerComponent>(currentAvatar).Pulling,Is.Null);
            });
            await Pair.RunUntilSynced();
            await PressTarget(ContentKeyFunctions.TryPullObject,cache);
            await Server.WaitAssertion(() =>
            {
                Assert.That(SComp<PullerComponent>(currentAvatar).Pulling,Is.EqualTo(cache));
                Assert.That(SComp<PullableComponent>(cache).Puller,Is.EqualTo(currentAvatar));
                Assert.That(SComp<PullableComponent>(cache).PullJointId,Is.Not.Null);
                Mark($"native mapped cache pull input accepted, original UID={cache}");
            });
            // Native walking alone leaves enough distance-joint slack for the crate to stay
            // below the two authored sensors. Approach the free floor cell, stop walking,
            // then use the existing remappable MovePulledObject pointer binding on the actual
            // original sensor. The normal server PullController moves the existing crate
            // by physics; no relocation, joint edit, collision injection or delivery API.
            var at=(X:5,Y:20);
            await WalkCells([(5,19),at],recenterPulledCache:true);
            await Pair.RunTicksSync(15);
            await Pair.RunUntilSynced();
            EntityUid deliverySensor=default;
            var delivered=false;
            await Server.WaitAssertion(() =>
            {
                CheckHubPower();
                Assert.That(DomainEntities("BitrunningObjectiveCacheDeliveryPointMarker").Count,Is.EqualTo(2));
                deliverySensor=DomainAt("BitrunningObjectiveCacheDeliveryPointMarker",5.5f,21.5f);
                Assert.That(DomainAt("BitrunningObjectiveCacheDeliveryPointMarker",6.5f,21.5f),Is.Not.EqualTo(deliverySensor));
                Assert.That(DomainEntities("BitrunningObjectiveCacheStructure"),Is.EquivalentTo(new[]{cache}));
                Assert.That(SComp<PullerComponent>(currentAvatar).Pulling,Is.EqualTo(cache));
                Assert.That(SComp<PullableComponent>(cache).Puller,Is.EqualTo(currentAvatar));
                Assert.That(SComp<PullableComponent>(cache).PullJointId,Is.Not.Null);
                CheckAt(SComp<TransformComponent>(currentAvatar).Coordinates.Position,at.X,at.Y);
                Assert.That(SComp<PhysicsComponent>(currentAvatar).LinearVelocity.Length(),Is.LessThan(.05f));
                Mark($"native stationary cache approach: original token={cache} pos={SComp<TransformComponent>(cache).Coordinates}, original sensor={deliverySensor} pos={SComp<TransformComponent>(deliverySensor).Coordinates}");
            });
            await PressTarget(ContentKeyFunctions.MovePulledObject,deliverySensor);
            await Server.WaitAssertion(() =>
            {
                delivered=SEntMan.Deleted(cache);
                if(!delivered)
                {
                    Assert.That(SComp<PullerComponent>(currentAvatar).Pulling,Is.EqualTo(cache));
                    Assert.That(SComp<PullableComponent>(cache).Puller,Is.EqualTo(currentAvatar));
                    var moving=SComp<PullMovingComponent>(cache);
                    Assert.That(Vector2.DistanceSquared(transform.ToMapCoordinates(moving.MovingTo).Position,
                        transform.GetWorldPosition(deliverySensor)),Is.LessThan(.000001f));
                    Mark($"native MovePulledObject accepted for original token={cache}, actual target={moving.MovingTo}, sensor={deliverySensor}");
                }
                else
                    Mark($"native MovePulledObject input reached original sensor={deliverySensor}; token={cache} deleted before the first observer tick");
            });
            // A single real pointer input only. Give physics a bounded settle window while
            // the actor stays within that same tile; never reissue an input or move the crate.
            for(var window=0;!delivered && window<20;window++)
            {
                await Pair.RunTicksSync(6);
                await Server.WaitAssertion(() =>
                {
                    CheckHubPower();
                    delivered=SEntMan.Deleted(cache);
                    if(!delivered)
                    {
                        Assert.That(SComp<PullerComponent>(currentAvatar).Pulling,Is.EqualTo(cache));
                        Assert.That(SComp<PullableComponent>(cache).Puller,Is.EqualTo(currentAvatar));
                        Assert.That(SComp<PullableComponent>(cache).PullJointId,Is.Not.Null);
                        CheckAt(SComp<TransformComponent>(currentAvatar).Coordinates.Position,at.X,at.Y);
                        Mark($"native stationary cache physics window={window+1}: exact original token={cache}, actual pos={SComp<TransformComponent>(cache).Coordinates}");
                    }
                });
            }
            await Server.WaitAssertion(() =>
            {
                CheckHubPower();
                Assert.That(delivered,Is.True,"Original virtual token never collided with the actual mapped delivery sensor. No direct delivery or relocation fallback.");
                Assert.That(DomainEntities("BitrunningObjectiveCacheStructure"),Is.Empty);
                Assert.That(run.CompletionLootDelivered,Is.True);
                Assert.That(SComp<ByteforgeComponent>(byteforge).VisualPulseSerial,Is.EqualTo(pulseBefore+1));
                Assert.That(SComp<PullerComponent>(currentAvatar).Pulling,Is.Null);
                var added=StationRewardCrates();
                added.ExceptWith(stationCrates);
                reward=added.Single();
                Assert.That(Vector2.Distance(transform.GetWorldPosition(reward),transform.GetWorldPosition(byteforge)),Is.LessThanOrEqualTo(1f));
                rewardContents=SComp<EntityStorageComponent>(reward).Contents.ContainedEntities.ToHashSet();
                Assert.That(rewardContents,Is.Not.Empty);
                CheckFiveReceipts("physical cache delivered through native sensor and actual Byteforge");
                Mark($"exact native token={cache} deleted; new physical station reward={reward} through actual Byteforge={byteforge} and nonempty original contents={string.Join(",",rewardContents)}");
            });
            // Return to the exact previously passed cabin exit approach, independent of
            // which natural sensor accepted the pull. No direct avatar/cargo relocation.
            if(at.X==5) await WalkCells([(6,at.Y)]);
            if(at.Y!=20) await WalkCells([(6,20)]);
            await WalkCells([(7,20)]);
            await Door(divider,true);
            await WalkCells([(8,20),(9,20)]);
            await Door(divider,false);
            await WalkCells([(10,20),(11,20),(11,21)]);
            await Server.WaitAssertion(()=>Mark("actual cardinal path reached original mapped exit tile"));
            await ObserveVoluntaryExit();
            await Server.WaitAssertion(()=>
            {
                Assert.That(DomainEntities(LoneStarLoanerRuntimeComponent.Prototype),Is.EquivalentTo(issuedRods.Keys));
                Assert.That(SComp<LoneStarLoanerRuntimeComponent>(rod),Is.SameAs(originalIssue));
                Assert.That(SComp<TransformComponent>(rod).MapUid,Is.EqualTo(domainMap));
                Assert.That(SComp<TransformComponent>(rod).ParentUid,Is.EqualTo(domainGrid));
                Assert.That(FishOnMap(domainMap),Is.EquivalentTo(fishIds));
                Assert.That(FishOnMap(map),Is.Empty);
                CheckFiveReceipts("mapped voluntary exit; all five actual fish remain in domain");
                CheckStationReward();
            });
            await ReturnToConsole();
            await OpenConsole();
            await Server.WaitAssertion(()=>
            {
                StationOwner();
                CheckFiveReceipts("before native Stop");
                CheckStationReward();
                Assert.That(run.Cooldown.TotalSeconds,Is.EqualTo(120d));
                Assert.That(run.CooldownEfficiency,Is.EqualTo(1f));
                stopRequest=SGameTiming.CurTime;
            });
            await Client.WaitPost(()=>CEntMan.System<SharedUserInterfaceSystem>().ClientSendUiMessage(
                CEntMan.GetEntity(netConsole),QuantumConsoleUiKey.Key,new QuantumConsoleStopDomainMessage()));
            await Pair.RunTicksSync(20);
            await Pair.RunUntilSynced();
            await Server.WaitAssertion(()=>
            {
                StationOwner();
                Assert.That(run.State,Is.EqualTo(BitrunningServerState.CoolingDown));
                Assert.That(SEntMan.Deleted(domainMap),Is.True);
                Assert.That(run.DomainMapUid,Is.Null);
                Assert.That(DomainMaps(),Is.Empty);
                Assert.That(run.Points,Is.EqualTo(texasPoints));
                Assert.That(AccountPoints(),Is.EqualTo(texasAccount));
                Assert.That(issuedRods.Keys.Concat(fishIds).All(SEntMan.Deleted),Is.True);
                Assert.That(SEntMan.Deleted(cache),Is.True);
                Assert.That(FishOnMap(map),Is.Empty);
                CheckStationReward();
                var remaining=CheckHubPower();
                Assert.That(remaining,Is.GreaterThan(0f).And.LessThan(startingCharge));
                chargeBeforeCooldown=remaining;
                cooldownEnd=run.CooldownEndTime;
                Assert.That(cooldownEnd,Is.GreaterThanOrEqualTo(stopRequest+TimeSpan.FromSeconds(120)));
                Assert.That(cooldownEnd,Is.LessThanOrEqualTo(SGameTiming.CurTime+TimeSpan.FromSeconds(120)));
                Assert.That(SGameTiming.CurTime,Is.LessThan(cooldownEnd));
                Mark($"actual same body/card and earned balances retained through normal Stop; station reward={reward}; finite real charge={remaining:F0}J; native cooldown end={cooldownEnd}; no fresh/fitted or export-licence proof");
            });
            await Client.WaitAssertion(()=>
            {
                var cUi=CEntMan.System<SharedUserInterfaceSystem>();
                Assert.That(cUi.TryGetUiState<QuantumConsoleBoundUiState>(CEntMan.GetEntity(netConsole),QuantumConsoleUiKey.Key,out var state),Is.True);
                Assert.That(state!.State,Is.EqualTo(BitrunningServerState.CoolingDown));
                Assert.That(state.Server,Is.EqualTo(netServer));
                Assert.That(state.ServerPoints,Is.EqualTo(texasPoints));
                Assert.That(state.CooldownTotalSeconds,Is.EqualTo(120f));
                Assert.That(state.CooldownRemainingSeconds,Is.GreaterThan(0f));
            });

            // Wait normal live simulation at scale 1, keeping the exact station device, card, crate and power.
            // Approach within two ticks of the recorded native deadline, then cross it; no clock/cooldown override.
            var ready=false;
            var sawBeforeBoundary=false;
            for(var batch=0;batch<24 && !ready;batch++)
            {
                var ticks=1;
                await Server.WaitAssertion(()=>
                {
                    CheckBeforeNextPaidBoot();
                    var remaining=cooldownEnd-SGameTiming.CurTime;
                    if(remaining>TimeSpan.Zero)
                    {
                        Assert.That(run.State,Is.EqualTo(BitrunningServerState.CoolingDown));
                        Assert.That(run.CooldownEndTime,Is.EqualTo(cooldownEnd));
                        var remainingTicks=(int)Math.Ceiling(remaining.TotalSeconds/SGameTiming.TickPeriod.TotalSeconds);
                        if(remainingTicks>3)
                            ticks=Math.Min(Pair.SecondsToTicks(10),remainingTicks-2);
                        else
                        {
                            sawBeforeBoundary=true;
                            ticks=3;
                            Mark("actual native server still cooling immediately before its recorded deadline");
                        }
                    }
                    else if(run.State==BitrunningServerState.Ready)
                    {
                        Assert.That(run.CooldownEndTime,Is.EqualTo(TimeSpan.Zero));
                        ready=true;
                        Mark("actual normal120s cooldown reached Ready with same earned server/card and untouched original crate");
                    }
                    else
                    {
                        Assert.That(run.State,Is.EqualTo(BitrunningServerState.CoolingDown));
                        Assert.That(SGameTiming.CurTime-cooldownEnd,Is.LessThanOrEqualTo(TimeSpan.FromSeconds(1)));
                    }
                });
                if(!ready) await Pair.RunTicksSync(ticks);
            }
            Assert.That(sawBeforeBoundary,Is.True);
            Assert.That(ready,Is.True,"Wait for the real deadline, never a stop-immediate or timer override.");
            await Pair.RunUntilSynced();
            await Server.WaitAssertion(()=>
            {
                CheckBeforeNextPaidBoot();
                Assert.That(run.State,Is.EqualTo(BitrunningServerState.Ready));
                Assert.That(CheckHubPower(),Is.LessThan(chargeBeforeCooldown));
                Assert.That(ui.IsUiOpen(console,QuantumConsoleUiKey.Key,body),Is.True);
            });
            // The cooldown callback dirties the server, while the open console publishes its BUI state
            // on its independent one-second refresh. Wait only for that real update using bounded normal ticks.
            // Retain the native near-boundary assertions above and never manually refresh or advance the clock.
            var clientReady=false;
            for(var sample=0;sample<=8 && !clientReady;sample++)
            {
                await Client.WaitAssertion(()=>
                {
                    var cUi=CEntMan.System<SharedUserInterfaceSystem>();
                    Assert.That(cUi.TryGetUiState<QuantumConsoleBoundUiState>(CEntMan.GetEntity(netConsole),QuantumConsoleUiKey.Key,out var state),Is.True);
                    Assert.That(state!.Connected,Is.True);
                    Assert.That(state.Server,Is.EqualTo(netServer));
                    Assert.That(state.ServerPoints,Is.EqualTo(texasPoints));
                    Assert.That(state.State,Is.EqualTo(BitrunningServerState.CoolingDown).Or.EqualTo(BitrunningServerState.Ready));
                    clientReady=state.State==BitrunningServerState.Ready;
                });
                if(clientReady || sample==8) break;
                await Pair.RunTicksSync(Pair.SecondsToTicks(.25f));
                await Pair.RunUntilSynced();
                await Server.WaitAssertion(()=>
                {
                    CheckBeforeNextPaidBoot();
                    Assert.That(run.State,Is.EqualTo(BitrunningServerState.Ready));
                    Assert.That(run.CooldownEndTime,Is.EqualTo(TimeSpan.Zero));
                    Assert.That(CheckHubPower(),Is.LessThan(chargeBeforeCooldown));
                    Assert.That(ui.IsUiOpen(console,QuantumConsoleUiKey.Key,body),Is.True);
                });
            }
            Assert.That(clientReady,Is.True,"The open native console never published Ready after the real server cooldown. No manual refresh or timer override.");
            await Server.WaitAssertion(()=>Mark("actual periodic console BUI Ready observed after true server cooldown, same earned server/card and untouched reward"));
            await Client.WaitAssertion(()=>
            {
                var cUi=CEntMan.System<SharedUserInterfaceSystem>();
                Assert.That(cUi.TryGetUiState<QuantumConsoleBoundUiState>(CEntMan.GetEntity(netConsole),QuantumConsoleUiKey.Key,out var state),Is.True);
                Assert.That(state!.Connected,Is.True);
                Assert.That(state.State,Is.EqualTo(BitrunningServerState.Ready));
                Assert.That(state.Server,Is.EqualTo(netServer));
                Assert.That(state.ServerPoints,Is.EqualTo(texasPoints));
                Assert.That(state.CooldownRemainingSeconds,Is.Zero);
                var listing=state.Domains.Single(d=>d.Id==PublicDomain);
                Assert.That(listing.Cost,Is.EqualTo(2));
                Assert.That(listing.IsFishing,Is.True);
                Assert.That(listing.Difficulty,Is.EqualTo(BitrunningDifficulty.Peaceful));
            });
            await Server.WaitAssertion(()=>
            {
                Assert.That(priorFish.Overlaps(fishIds),Is.False);
                Assert.That(priorReceipts.Overlaps(receiptIds),Is.False);
                priorFish.UnionWith(fishIds); priorReceipts.UnionWith(receiptIds);
                history.Add(reward,new HashSet<EntityUid>(rewardContents));
                CheckNoStationReceipt();
            });
        }
        Assert.That(priorFish,Has.Count.EqualTo(10));
        Assert.That(priorReceipts,Has.Count.EqualTo(10));
        Assert.That(history,Has.Count.EqualTo(2));
        Assert.That(texasPoints,Is.EqualTo(2));
        return new(body,mind,card,station,grid,map,console,server,byteforge,pod,gravityGenerator,
            netBody,netConsole,netServer,apcs.ToArray(),cables.ToArray(),texasAccount,texasPoints,pulseBefore+1,history);
        EntityCoordinates AtStation(int x,int y)=>new(grid,new Vector2(x+.5f,y+.5f));
        EntityUid[] HubDevices()=>[server,console,pod,byteforge,gravityGenerator];
        void CheckStationAuthority()
        {
            Assert.That(ticker.RunLevel,Is.EqualTo(GameRunLevel.InRound));
            Assert.That(ticker.RoundId,Is.EqualTo(registeredStation.RoundId));
            Assert.That(lifecycle.TryGetStationRegistration(station,out var current),Is.True);
            Assert.That(current,Is.EqualTo(registeredStation));
            Assert.That(SComp<StationDataComponent>(station),Is.SameAs(registeredData));
            Assert.That(SComp<FishingResearchStationLedgerComponent>(station),Is.SameAs(registeredMarker));
            Assert.That(registeredData.Grids,Does.Contain(grid));
            Assert.That(registeredData.OwnedGrids,Does.Contain(grid));
            Assert.That(SComp<StationMemberComponent>(grid).Station,Is.EqualTo(station));
            Assert.That(stations.GetOwningStation(grid),Is.EqualTo(station));
            Assert.That(SComp<TransformComponent>(grid).MapUid,Is.EqualTo(map));
        }
        void CheckNoStationReceipt()
        {
            Assert.That(lifecycle.TryGetStationRunReceipts(station,out var history),Is.True);
            Assert.That(history,Is.Empty);
            Assert.That(lifecycle.TryGetRunReceiptProgress(server,out _),Is.False);
        }
        void CheckBeforeNextPaidBoot()
        {
            StationOwner();
            CheckNoStationReceipt();
            Assert.That(SGameTiming.TimeScale,Is.EqualTo(1f));
            Assert.That(run.Points,Is.EqualTo(texasPoints));
            Assert.That(texasPoints-entryPoints,Is.EqualTo(1));
            Assert.That(AccountPoints(),Is.EqualTo(texasAccount));
            Assert.That(run.DomainMapUid,Is.Null);
            Assert.That(run.CurrentDomain,Is.Null);
            Assert.That(DomainMaps(),Is.Empty);
            Assert.That(SEntMan.Deleted(domainMap),Is.True);
            CheckStationReward();
        }
        float CheckHubPower()
        {
            CheckStationAuthority();
            Assert.That(SComp<QuantumServerComponent>(server),Is.SameAs(run));
            Assert.That(apcs,Has.Count.EqualTo(24));
            Assert.That(cables,Has.Count.EqualTo(29));
            var net=SComp<ApcPowerProviderComponent>(apcs[0]).Net;
            Assert.That(net,Is.Not.Null);
            foreach(var uid in apcs.Concat(cables))
            {
                Assert.That(SComp<ApcPowerProviderComponent>(uid).Net,Is.SameAs(net));
                Assert.That(SComp<TransformComponent>(uid).GridUid,Is.EqualTo(grid));
            }
            foreach(var uid in HubDevices())
            {
                Assert.That(stations.GetOwningStation(uid),Is.EqualTo(station));
                var receiver=SComp<ApcPowerReceiverComponent>(uid);
                Assert.That(receiver.Powered,Is.True);
                Assert.That(receiver.Provider?.Net,Is.SameAs(net));
                Assert.That(receiver.PowerReceived,Is.GreaterThan(0f));
            }
            Assert.That(SComp<GravityGeneratorComponent>(gravityGenerator).GravityActive,Is.True);
            Assert.That(SComp<GravityComponent>(grid).Inherent,Is.False);
            Assert.That(SComp<GravityComponent>(grid).Enabled,Is.True);
            Assert.That(SComp<ApcPowerReceiverComponent>(gravityGenerator).Load,Is.EqualTo(500f));
            Assert.That(SEntMan.System<ByteforgeSystem>().HasLinkedByteforge(server,run),Is.True);
            var charges=apcs.Select(uid=>batteries.GetCharge(uid)).ToArray();
            Assert.That(charges.Sum(c=>c.MaxCharge),Is.EqualTo(4_800_000f));
            var total=charges.Sum(c=>c.Charge);
            Assert.That(total,Is.GreaterThan(0f));
            return total;
        }
        void CheckBasicOriginal(EntityUid uid,LoneStarLoanerRuntimeComponent issue,bool onGrid)
        {
            Assert.That(SEntMan.Deleted(uid),Is.False);
            Assert.That(SEntMan.IsQueuedForDeletion(uid),Is.False);
            Assert.That(Id(uid),Is.EqualTo(LoneStarLoanerRuntimeComponent.Prototype));
            Assert.That(SComp<LoneStarLoanerRuntimeComponent>(uid),Is.SameAs(issue));
            Assert.That(issue.Server,Is.EqualTo(server));
            Assert.That(issue.Map,Is.EqualTo(domainMap));
            Assert.That(issue.Grid,Is.EqualTo(domainGrid));
            Assert.That(issue.IssuedGear,Is.Null);
            Assert.That(issue.IssuedBaitSlot,Is.Null);
            Assert.That(SEntMan.HasComponent<FishingBaitSlotComponent>(uid),Is.False);
            Assert.That(SComp<FishingRodComponent>(uid).ExternalCycle,Is.True);
            var tx=SComp<TransformComponent>(uid);
            Assert.That(tx.MapUid,Is.EqualTo(domainMap));
            Assert.That(tx.GridUid,Is.EqualTo(domainGrid));
            if(onGrid) Assert.That(tx.ParentUid,Is.EqualTo(domainGrid));
        }
        HashSet<EntityUid> FishOnMap(EntityUid where)
        {
            HashSet<EntityUid> result=[];
            var q=SEntMan.AllEntityQueryEnumerator<FishComponent,TransformComponent>();
            while(q.MoveNext(out var uid,out _,out var tx))
                if(tx.MapUid==where && !SEntMan.IsQueuedForDeletion(uid)) result.Add(uid);
            return result;
        }
        void CheckIncomplete()
        {
            CheckNoStationReceipt();
            Assert.That(run.ObjectivePoints,Is.InRange(0,4));
            Assert.That(run.ObjectiveCompleted,Is.False);
            Assert.That(run.Points,Is.EqualTo(entryPoints));
            Assert.That(AccountPoints(),Is.EqualTo(entryNp));
            Assert.That(DomainEntities("BitrunningObjectiveCacheStructure"),Is.Empty);
            Assert.That(run.CompletionLootDelivered,Is.False);
            Assert.That(StationRewardCrates(),Is.EquivalentTo(stationCrates));
            Assert.That(SComp<ByteforgeComponent>(byteforge).VisualPulseSerial,Is.EqualTo(pulseBefore));
        }
        HashSet<EntityUid> StationRewardCrates()
        {
            HashSet<EntityUid> found=[];
            var query=SEntMan.AllEntityQueryEnumerator<MetaDataComponent,TransformComponent>();
            while(query.MoveNext(out var uid,out var meta,out var tx))
                if(meta.EntityPrototype?.ID=="CrateBitrunSecureReward" && tx.MapUid==map && tx.GridUid==grid && !SEntMan.IsQueuedForDeletion(uid))
                    found.Add(uid);
            return found;
        }

        void CheckStationReward()
        {
            Assert.That(reward.IsValid(),Is.True);
            Assert.That(SComp<ByteforgeComponent>(byteforge).VisualPulseSerial,Is.EqualTo(pulseBefore+1));
            Assert.That(SEntMan.Deleted(reward),Is.False);
            Assert.That(StationRewardCrates(),Is.EquivalentTo(stationCrates.Append(reward)));
            Assert.That(SComp<TransformComponent>(reward).MapUid,Is.EqualTo(map));
            Assert.That(SComp<EntityStorageComponent>(reward).Contents.ContainedEntities,Is.EquivalentTo(rewardContents));
        }

        void CheckFiveReceipts(string stage)
        {
            CheckNoStationReceipt();
            Assert.That(run.ObjectivePoints,Is.EqualTo(5));
            Assert.That(run.ObjectiveGoal,Is.EqualTo(5));
            Assert.That(run.ObjectiveCompleted,Is.True);
            Assert.That(run.Points,Is.EqualTo(texasPoints));
            Assert.That(AccountPoints(),Is.EqualTo(texasAccount));
            Assert.That(published.Observed,Has.Count.EqualTo(5));
            Assert.That(fishIds,Has.Count.EqualTo(5));
            Assert.That(receiptIds,Has.Count.EqualTo(5));
            Assert.That(published.Observed.Select(x=>x.Item1.Fish),Is.EquivalentTo(fishIds));
            Assert.That(published.Observed.Select(x=>x.Item1.ReceiptId),Is.EquivalentTo(receiptIds));
            Assert.That(published.Observed.Select(x=>x.Item1.Nonce).Distinct().Count(),Is.EqualTo(5));
            foreach(var (witness,match) in published.Observed)
            {
                var caught=witness.Fish;
                Assert.That(match,Is.True);
                Assert.That(witness.Actor,Is.EqualTo(currentAvatar));
                Assert.That(witness.Rod,Is.EqualTo(rod));
                Assert.That(witness.Server,Is.EqualTo(server));
                Assert.That(witness.MapUid,Is.EqualTo(domainMap));
                Assert.That(witness.Grid,Is.EqualTo(domainGrid));
                Assert.That(witness.Domain,Is.EqualTo("LoneStarLake"));
                Assert.That(witness.Profile,Is.EqualTo("ArcaneLoneStarCoveFishingWater"));
                Assert.That(witness.User,Is.EqualTo(owner.UserId));
                Assert.That(witness.Mind,Is.EqualTo(mind));
                Assert.That(cycle.TryGetVerifiedCatch(caught,out var current) && current==witness,Is.True);
                Assert.That(SEntMan.HasComponent<FishComponent>(caught),Is.True);
                Assert.That(witness.Prototype.Id,Is.EqualTo(Id(caught)));
                Assert.That(SEntMan.HasComponent<ItemComponent>(caught),Is.True);
                Assert.That(SEntMan.HasComponent<BitrunningFishObjectiveCreditedComponent>(caught),Is.True);
                Assert.That(SComp<TransformComponent>(caught).MapUid,Is.EqualTo(domainMap));
                Assert.That(SComp<TransformComponent>(caught).GridUid,Is.EqualTo(domainGrid));
            }
            Mark($"{stage}: actual five fish={string.Join(",",fishIds)} unique receipts={string.Join(",",receiptIds)} body={body} card={card} mind={mind}, completed 5/5, server={texasPoints}, NP={texasAccount}");
        }

        string? Id(EntityUid uid) => SComp<MetaDataComponent>(uid).EntityPrototype?.ID;

        uint AccountPoints()
        {
            Assert.That(accounts.GetPointComp(body)?.Owner,Is.EqualTo(card));
            return accounts.GetPointComp(body)!.Value.Comp?.Points ?? 0u;
        }

        void StationOwner()
        {
            Assert.That(ServerSession,Is.SameAs(owner));
            Assert.That(ServerSession!.AttachedEntity,Is.EqualTo(body));
            Assert.That(mobState.IsAlive(body),Is.True);
            Assert.That(minds.TryGetMind(body,out var actualMind,out var live),Is.True);
            Assert.That(actualMind,Is.EqualTo(mind));
            Assert.That(live!.OwnedEntity,Is.EqualTo(body));
            Assert.That(live.CurrentEntity,Is.EqualTo(body));
            Assert.That(live.IsVisitingEntity,Is.False);
            Assert.That(stations.GetOwningStation(body),Is.EqualTo(station));
            Assert.That(SComp<TransformComponent>(body).GridUid,Is.EqualTo(grid));
            Assert.That(SComp<TransformComponent>(body).MapUid,Is.EqualTo(map));
            Assert.That(accounts.TryFindIdCard(body)?.Owner,Is.EqualTo(card));
            Assert.That(inventory.TryGetSlotEntity(body,"id",out var worn) && worn==card,Is.True);
            _=AccountPoints();
            Assert.That(run.ActiveConnections,Is.Empty);
            CheckHubPower();
        }

        void ActiveOwner()
        {
            Assert.That(ServerSession,Is.SameAs(owner));
            Assert.That(owner.AttachedEntity,Is.EqualTo(currentAvatar));
            Assert.That(mobState.IsAlive(currentAvatar),Is.True);
            Assert.That(mobState.IsAlive(body),Is.True);
            Assert.That(run.ActiveConnections,Is.EquivalentTo(new[]{currentAvatar}));
            Assert.That(run.DomainMapUid,Is.EqualTo(domainMap));
            Assert.That(run.DomainGridUid,Is.EqualTo(domainGrid));
            var connection=SComp<AvatarConnectionComponent>(currentAvatar);
            Assert.That(connection.OriginalBody,Is.EqualTo(body));
            Assert.That(connection.RunnerMind,Is.EqualTo(mind));
            Assert.That(connection.Netpod,Is.EqualTo(pod));
            Assert.That(connection.Server,Is.EqualTo(server));
            Assert.That(containers.GetContainer(pod,"netpod-body").ContainedEntities,Is.EquivalentTo(new[]{body}));
            Assert.That(SComp<TransformComponent>(currentAvatar).GridUid,Is.EqualTo(domainGrid));
            Assert.That(SComp<TransformComponent>(currentAvatar).MapUid,Is.EqualTo(domainMap));
            Assert.That(SEntMan.System<SharedGravitySystem>().IsWeightless(currentAvatar),Is.False);
            Assert.That(minds.TryGetMind(currentAvatar,out var actualMind,out _) && actualMind==mind,Is.True);
            CheckHubPower();
            _=AccountPoints();
        }

        async Task CloseConsole()
        {
            await Client.WaitPost(()=>
            {
                Assert.That(CEntMan.System<SharedUserInterfaceSystem>().TryGetOpenUi(CEntMan.GetEntity(netConsole),
                    QuantumConsoleUiKey.Key,out var panel),Is.True);
                panel!.Close();
            });
            await Pair.RunTicksSync(10);
            await Server.WaitAssertion(()=>Assert.That(ui.IsUiOpen(console,QuantumConsoleUiKey.Key,body),Is.False));
        }

        async Task OpenConsole()
        {
            await PressTarget(ContentKeyFunctions.ActivateItemInWorld,console);
            await Pair.RunTicksSync(20);
            await Pair.RunUntilSynced();
            await Server.WaitAssertion(()=>
            {
                StationOwner();
                Assert.That(ui.IsUiOpen(console,QuantumConsoleUiKey.Key,body),Is.True);
            });
        }

        async Task EnterPod(int x,int y)
        {
            currentAvatar=default;
            await Server.WaitAssertion(()=>
            {
                StationOwner();
                Assert.That(run.CurrentDomain,Is.Not.Null);
                Assert.That(interactions.InRangeUnobstructed(body,pod),Is.True);
                Assert.That(SComp<NetpodComponent>(pod).Occupant,Is.Null);
            });
            float sx=0;
            await Client.WaitAssertion(()=>sx=CEntMan.System<DragDropSystem>().Deadzone+1f);
            NetEntity net=default;
            await Server.WaitAssertion(()=>net=SEntMan.GetNetEntity(pod));
            await Key(EngineKeyFunctions.Use,BoundKeyState.Down,netBody,new ScreenCoordinates(sx,0f,WindowId.Main));
            try { await Pair.RunTicksSync(3); }
            finally { await Key(EngineKeyFunctions.Use,BoundKeyState.Up,net,new ScreenCoordinates(0f,0f,WindowId.Main)); }
            for(var i=0;i<60 && currentAvatar==default;i++)
            {
                await Pair.RunTicksSync(8);
                await Server.WaitAssertion(()=>
                {
                    if(owner.AttachedEntity is {} a && a!=body) currentAvatar=a;
                });
            }
            Assert.That(currentAvatar.IsValid(),Is.True,"Actual native pod admission did not create an avatar; no fallback.");
            await Server.WaitAssertion(()=>
            {
                controlled=currentAvatar;
                movementGrid=domainGrid;
                movementMap=domainMap;
                netControlled=SEntMan.GetNetEntity(currentAvatar);
                ActiveOwner();
                Assert.That(hands.EnumerateHeld(currentAvatar),Is.Empty,"Original avatar must have the ordinary empty hands, not a fixture kit.");
                published.Arm(currentAvatar);
                Mark("ordinary native pod admission of this original station body");
            });
            await Pair.RunUntilSynced();
            await Client.WaitAssertion(()=>Assert.That(Client.AttachedEntity,Is.EqualTo(CEntMan.GetEntity(netControlled))));
            bool mobile=false;
            for(var i=0;i<10 && !mobile;i++)
            {
                await Pair.RunTicksSync(Pair.SecondsToTicks(1));
                await Server.WaitAssertion(()=>mobile=SComp<InputMoverComponent>(currentAvatar).CanMove);
            }
            Assert.That(mobile,Is.True,"Actual avatar never became mobile.");
            CheckAt(await Position(),x,y);
            await Client.WaitAssertion(()=>
            {
                var input=Client.ResolveDependency<IInputManager>();
                Assert.That(input.TryGetKeyBinding(ContentKeyFunctions.UseItemInHand,out var z),Is.True);
                Assert.That(z!.BaseKey,Is.EqualTo(Keyboard.Key.Z));
                Assert.That(input.TryGetKeyBinding(ArcaneKeyFunctions.FishingPull,out var up),Is.True);
                Assert.That(up!.BaseKey,Is.EqualTo(Keyboard.Key.PageUp));
                Assert.That(up.Mod1,Is.EqualTo(Keyboard.Key.Control));
                Assert.That(input.TryGetKeyBinding(ArcaneKeyFunctions.FishingRelease,out var down),Is.True);
                Assert.That(down!.BaseKey,Is.EqualTo(Keyboard.Key.PageDown));
                Assert.That(down.Mod1,Is.EqualTo(Keyboard.Key.Control));
            });
        }

        HashSet<EntityUid> DomainEntities(string proto)
        {
            HashSet<EntityUid> result=[];
            var q=SEntMan.AllEntityQueryEnumerator<MetaDataComponent,TransformComponent>();
            while(q.MoveNext(out var uid,out var meta,out var tx))
                if(meta.EntityPrototype?.ID==proto && tx.MapUid==domainMap && tx.GridUid==domainGrid &&
                    !SEntMan.IsQueuedForDeletion(uid)) result.Add(uid);
            return result;
        }

        EntityUid DomainAt(string proto,float x,float y) =>
            DomainEntities(proto).Single(uid=>
                SComp<TransformComponent>(uid).Coordinates.EntityId==domainGrid &&
                Vector2.DistanceSquared(SComp<TransformComponent>(uid).Coordinates.Position,new Vector2(x,y))<.000001f);

        async Task TapBinding(BoundKeyFunction key)
        {
            await Key(key,BoundKeyState.Down);
            try { await Pair.RunTicksSync(3); }
            finally { await Key(key,BoundKeyState.Up); }
            await Pair.RunTicksSync(3);
        }

        async Task EnsureActive(EntityUid wanted)
        {
            bool active=false;
            await Server.WaitAssertion(()=>
            {
                Assert.That(hands.IsHolding(currentAvatar,wanted),Is.True);
                active=hands.TryGetActiveItem(currentAvatar,out var held) && held==wanted;
            });
            if(!active) await TapBinding(ContentKeyFunctions.SwapHands);
            await Server.WaitAssertion(()=>Assert.That(hands.TryGetActiveItem(currentAvatar,out var held) && held==wanted,Is.True));
        }

        async Task ClearOtherHeld()
        {
            EntityUid[] extras=[];
            await Server.WaitAssertion(()=>extras=hands.EnumerateHeld(currentAvatar).Where(x=>x!=rod).ToArray());
            foreach(var held in extras)
            {
                // Drop through the actual bound world input at the active body coordinate.
                await EnsureActive(held);
                await TapBinding(ContentKeyFunctions.Drop);
                await Server.WaitAssertion(()=>
                {
                    Assert.That(hands.IsHolding(currentAvatar,held),Is.False);
                    Assert.That(SComp<TransformComponent>(held).MapUid,Is.EqualTo(domainMap));
                });
            }
            await EnsureActive(rod);
        }

        async Task SendZ()
        {
            await Client.WaitPost(()=>Client.ResolveDependency<IInputManager>().KeyDown(
                new KeyEventArgs(Keyboard.Key.Z,false,false,false,false,false,0)));
            try { await Pair.RunTicksSync(3); }
            finally
            {
                await Client.WaitPost(()=>Client.ResolveDependency<IInputManager>().KeyUp(
                    new KeyEventArgs(Keyboard.Key.Z,false,false,false,false,false,0)));
            }
            await Pair.RunTicksSync(3);
        }

        async Task NativeDirection(bool pull)
        {
            // Client input throttling uses genuine wall RealTime, not accelerated test game ticks.
            // Wait through the full real limiter interval after the preceding physical KeyUp, without
            // ticking either game, changing clock/limiter state or replacing the native input route.
            var interval=TimeSpan.FromMilliseconds(250);
            var previousReleased=_lastNativeDirectionReleasedReal;
            var wait=Stopwatch.StartNew();
            if(previousReleased is {} previous)
            {
                TimeSpan now=default;
                await Client.WaitAssertion(()=>now=CGameTiming.RealTime);
                while(now-previous<interval && wait.Elapsed<TimeSpan.FromSeconds(2))
                {
                    var remaining=interval-(now-previous);
                    await Task.Delay(TimeSpan.FromMilliseconds(Math.Max(1,Math.Ceiling(remaining.TotalMilliseconds))));
                    await Client.WaitAssertion(()=>now=CGameTiming.RealTime);
                }
                Assert.That(now-previous,Is.GreaterThanOrEqualTo(interval),"Native physical direction pacing must respect actual client RealTime; no limiter reset or fallback.");
            }
            var waited=wait.Elapsed;
            TimeSpan keyDownAt=default;
            var physical=pull?Keyboard.Key.PageUp:Keyboard.Key.PageDown;
            await Client.WaitPost(()=>
            {
                keyDownAt=CGameTiming.RealTime;
                var input=Client.ResolveDependency<IInputManager>();
                input.KeyDown(new KeyEventArgs(Keyboard.Key.Control,false,false,true,false,false,0));
                input.KeyDown(new KeyEventArgs(physical,false,false,true,false,false,0));
            });
            try { await Pair.RunTicksSync(Pair.SecondsToTicks(.25f)); }
            finally
            {
                await Client.WaitPost(()=>
                {
                    var input=Client.ResolveDependency<IInputManager>();
                    input.KeyUp(new KeyEventArgs(physical,false,false,true,false,false,0));
                    input.KeyUp(new KeyEventArgs(Keyboard.Key.Control,false,false,false,false,false,0));
                    _lastNativeDirectionReleasedReal=CGameTiming.RealTime;
                });
            }
            await Pair.RunTicksSync(2);
            if(previousReleased is {} previousKeyUp)
            {
                var elapsed=keyDownAt-previousKeyUp;
                Assert.That(elapsed,Is.GreaterThanOrEqualTo(interval),"Actual next physical KeyDown must follow the prior KeyUp by at least the native client limiter interval.");
                var observation=$"physical direction pace #{++_nativeDirectionPaceChecks}: prior client KeyUp={previousKeyUp}, next client KeyDown={keyDownAt}, elapsed={elapsed.TotalMilliseconds:F3}ms, wall wait={waited.TotalMilliseconds:F3}ms";
                // Preserve per-direction raw evidence without overflowing the original bounded 512-line stage trace.
                TestContext.WriteLine(observation);
                if(_nativeDirectionPaceChecks==1)
                    await Server.WaitAssertion(()=>Mark(observation));
            }
        }

        async Task CatchAttempt(string domain,string profile,float x,float y,int count)
        {
            await EnsureActive(rod);
            TimeSpan clientRealStart=default;
            await Client.WaitAssertion(()=>clientRealStart=CGameTiming.RealTime);
            EntityUid lure=default;
            uint nonce=0;
            NetEntity startAction=default;
            NetCoordinates target=default;
            int before=0, eventsBefore=0, pointsBefore=0;
            uint accountBefore=0;
            bool noHit=false;
            await Server.WaitAssertion(()=>
            {
                ActiveOwner();
                before=run.ObjectivePoints;
                eventsBefore=published.Observed.Count;
                pointsBefore=run.Points;
                accountBefore=AccountPoints();
                noHit=SComp<AvatarConnectionComponent>(currentAvatar).NoHit;
                Assert.That(cycle.GetState(currentAvatar),Is.Null);
                Assert.That(SComp<FishingRodComponent>(rod).FishingLure,Is.Null);
                Assert.That(domain,Is.EqualTo("LoneStarLake"));
                Assert.That(before,Is.InRange(0,4));
                Assert.That(eventsBefore,Is.EqualTo(before));
                Assert.That(run.ObjectiveCompleted,Is.False);
                Assert.That(run.WasRandomizedRun,Is.False);
                Assert.That(run.ActiveConnections,Is.EquivalentTo(new[]{currentAvatar}));
                Assert.That(pointsBefore,Is.EqualTo(entryPoints));
                Assert.That(accountBefore,Is.EqualTo(entryNp));
                CheckBasicOriginal(rod,originalIssue!,onGrid:false);
                Assert.That(SEntMan.System<LoneStarLoanerAuthoritySystem>().CanUse(currentAvatar,rod),Is.True);
                _=DomainAt(profile,x,y);
                var action=SComp<FishingRodComponent>(rod).ThrowLureActionEntity!.Value;
                Assert.That(SComp<ActionComponent>(action).AttachedEntity,Is.EqualTo(currentAvatar));
                startAction=SEntMan.GetNetEntity(action);
                target=SEntMan.GetNetCoordinates(new EntityCoordinates(domainGrid,new Vector2(x,y)));
                Mark($"{domain} attempt {count} start: clientRealTime={clientRealStart}");
            });
            // Actual native action transport from connected client; no direct event or fake lore/catch.
            await Client.WaitPost(()=>CEntMan.EntityNetManager.SendSystemNetworkMessage(new RequestPerformActionEvent(startAction,target)));
            for(var i=0;i<20 && !lure.IsValid();i++)
            {
                await Pair.RunTicksSync(1);
                await Server.WaitAssertion(()=>
                {
                    if(SComp<FishingRodComponent>(rod).FishingLure is not {} actual) return;
                    lure=actual;
                    Assert.That(SEntMan.HasComponent<ThrownItemComponent>(lure),Is.True);
                    var state=cycle.GetState(currentAvatar)!.Value;
                    Assert.That(state.Phase,Is.EqualTo(FloatPhase.Cast));
                    nonce=state.Nonce;
                    Assert.That(nonces.Add(nonce),Is.True);
                    Mark($"actual native Cast observed: rod={rod} lure={lure} nonce={nonce} original basic");
                });
            }
            Assert.That(lure.IsValid(),Is.True,"Actual native cast action refused; no direct cast fallback.");
            var nibble=false;
            var retired=false;
            var settled=false;
            for(var i=0;i<Pair.SecondsToTicks(48) && !nibble && !retired;i+=3)
            {
                await Pair.RunTicksSync(3);
                await Server.WaitAssertion(()=>
                {
                    var current=cycle.GetState(currentAvatar);
                    retired=current is null;
                    if(retired) return;
                    Assert.That(current!.Value.Nonce,Is.EqualTo(nonce));
                    Assert.That(SComp<FishingRodComponent>(rod).FishingLure,Is.EqualTo(lure));
                    if(!settled && current.Value.Phase==FloatPhase.Settled)
                    {
                        settled=true;
                        Mark($"actual native Settled observed: lure={lure} nonce={nonce}");
                    }
                    nibble=current.Value.Phase==FloatPhase.Nibble;
                });
            }
            if(!nibble)
            {
                if(!retired) await Recall();
                await NoObjectiveChange("pre-bite timeout/retirement");
                return;
            }
            await Server.WaitAssertion(()=>
            {
                Assert.That(settled,Is.True);
                Assert.That(zones.TryGetZone(lure,out var water),Is.True);
                Assert.That(Id(water.Owner),Is.EqualTo(profile));
                Assert.That(SEntMan.HasComponent<ThrownItemComponent>(lure),Is.False);
                CheckBasicOriginal(rod,originalIssue!,onGrid:false);
                Mark($"actual native basic Nibble observed: lure={lure} nonce={nonce}");
            });
            await Pair.RunTicksSync(3);
            var pressed=false;
            for(var i=0;i<Pair.SecondsToTicks(5.55f) && !pressed && !retired;i++)
            {
                bool inside=false;
                await Server.WaitAssertion(()=>
                {
                    var current=cycle.GetState(currentAvatar);
                    retired=current is null;
                    if(retired) return;
                    Assert.That(current!.Value.Nonce,Is.EqualTo(nonce));
                    Assert.That(current.Value.Phase,Is.EqualTo(FloatPhase.Nibble));
                    var s=current.Value;
                    // Require a genuine window stable across a small ordinary input latency.
                    inside=Inside(SGameTiming.CurTime,s) &&
                        Inside(SGameTiming.CurTime+TimeSpan.FromSeconds(.10),s);
                });
                if(inside)
                {
                    await Client.WaitAssertion(()=>
                    {
                        var view=CEntMan.System<FloatCycleClientSystem>().CurrentView;
                        Assert.That(view?.Nonce,Is.EqualTo(nonce));
                        Assert.That(view?.Phase,Is.EqualTo(FloatPhase.Nibble));
                    });
                    await SendZ();
                    pressed=true;
                }
                else if(!retired) await Pair.RunTicksSync(1);
            }
            var accepted=false;
            await Server.WaitAssertion(()=>
            {
                var current=cycle.GetState(currentAvatar);
                accepted=current is {} s && s.Nonce==nonce && (s.Phase is FloatPhase.Strike or FloatPhase.Fight);
                retired=current is null;
            });
            if(!accepted)
            {
                if(!retired) await Recall();
                await NoObjectiveChange("actual missed Z or expired moving sector");
                return;
            }
            await Pair.RunTicksSync(3);
            await Client.WaitAssertion(()=>Assert.That(CEntMan.System<FloatCycleClientSystem>().StrikeAcceptedAt,Is.Not.Null));
            await Server.WaitAssertion(()=>Mark($"actual physical Z accepted and client received strike cue, nonce={nonce}"));
            var ready=false;
            var pulls=0;
            var releases=0;
            var hadProgress=false;
            for(var i=0;i<180 && !ready && !retired;i++)
            {
                bool pull=false;
                float remaining=0,distance=0;
                await Server.WaitAssertion(()=>
                {
                    var current=cycle.GetState(currentAvatar);
                    retired=current is null;
                    if(retired) return;
                    var s=current!.Value;
                    Assert.That(s.Nonce,Is.EqualTo(nonce));
                    ready=s.Phase==FloatPhase.Ready;
                    if(ready) return;
                    Assert.That(s.Phase,Is.EqualTo(FloatPhase.Strike).Or.EqualTo(FloatPhase.Fight));
                    pull=s.Tension<.65f;
                    remaining=s.ReelRemaining;
                    distance=Vector2.Distance(transform.GetWorldPosition(currentAvatar),transform.GetWorldPosition(lure));
                });
                if(retired || ready) break;
                await Client.WaitAssertion(()=>
                {
                    var view=CEntMan.System<FloatCycleClientSystem>().CurrentView;
                    Assert.That(view?.Nonce,Is.EqualTo(nonce));
                    var uiManager=Client.ResolveDependency<IUserInterfaceManager>();
                    Assert.That(uiManager.KeyboardFocused,Is.Null);
                    Assert.That(uiManager.ControlFocused,Is.Null);
                });
                if(pull) pulls++; else releases++;
                // Physical Ctrl+PageUp/Down; normal client 250ms limiter and native server lease.
                // Never reset RealTime/limiter or send a direct FloatCycleInputEvent fallback.
                await NativeDirection(pull);
                await Server.WaitAssertion(()=>
                {
                    var current=cycle.GetState(currentAvatar);
                    // Passive junk pulls the actual lure without changing abstract ReelRemaining.
                    if(!hadProgress && current is {} after && after.Nonce==nonce &&
                        (after.ReelRemaining<remaining-.001f ||
                         Vector2.Distance(transform.GetWorldPosition(currentAvatar),transform.GetWorldPosition(lure))<distance-.001f))
                    {
                        hadProgress=true;
                        Mark($"actual physical Ctrl+PgUp/Dn progress observed, nonce={nonce}, beforeRemaining={remaining:F4}, afterRemaining={after.ReelRemaining:F4}, pulls={pulls}, releases={releases}");
                    }
                });
            }
            if(!ready)
            {
                if(!retired) await Recall();
                await NoObjectiveChange($"fight timeout/escape; pulls={pulls} releases={releases} actualReelProgress={hadProgress}");
                return;
            }
            Assert.That(pulls,Is.Positive);
            Assert.That(hadProgress,Is.True,"Physical client controls did not move the actual reel; no transport fallback.");
            await Pair.RunTicksSync(3);
            await Client.WaitAssertion(()=>Assert.That(CEntMan.System<FloatCycleClientSystem>().CurrentView?.Phase,Is.EqualTo(FloatPhase.Ready)));
            await Server.WaitAssertion(()=>Mark($"actual client Ready observed before physical Z retrieval, nonce={nonce}, pulls={pulls}, releases={releases}"));
            await SendZ();
            TimeSpan clientRealEnd=default;
            await Client.WaitAssertion(()=>clientRealEnd=CGameTiming.RealTime);
            await Server.WaitAssertion(()=>
            {
                Assert.That(cycle.GetState(currentAvatar),Is.Null);
                Assert.That(SComp<FishingRodComponent>(rod).FishingLure,Is.Null);
                Assert.That(SEntMan.Deleted(lure),Is.True);
                var newEvents=published.Observed.Skip(eventsBefore).ToArray();
                var delta=run.ObjectivePoints-before;
                if(delta==0)
                {
                    Assert.That(newEvents,Is.Empty); // legitimate non-fish or failed award
                    Assert.That(run.Points,Is.EqualTo(pointsBefore));
                    Assert.That(AccountPoints(),Is.EqualTo(accountBefore));
                    Mark($"{domain} attempt {count}: genuine non-fish/no objective");
                    return;
                }
                Assert.That(delta,Is.EqualTo(1));
                Assert.That(newEvents,Has.Length.EqualTo(1));
                var (witness,match)=newEvents.Single();
                Assert.That(match,Is.True);
                Assert.That(receiptIds.Add(witness.ReceiptId) && witness.ReceiptId!=Guid.Empty,Is.True);
                Assert.That(fishIds.Add(witness.Fish),Is.True);
                Assert.That(witness.Actor,Is.EqualTo(currentAvatar));
                Assert.That(witness.Rod,Is.EqualTo(rod));
                Assert.That(witness.Lure,Is.EqualTo(lure));
                Assert.That(witness.Nonce,Is.EqualTo(nonce));
                Assert.That(witness.User,Is.EqualTo(owner.UserId));
                Assert.That(witness.Mind,Is.EqualTo(mind));
                Assert.That(witness.Server,Is.EqualTo(server));
                Assert.That(witness.MapUid,Is.EqualTo(domainMap));
                Assert.That(witness.Grid,Is.EqualTo(domainGrid));
                Assert.That(witness.Map,Is.EqualTo(transform.GetMapCoordinates(currentAvatar).MapId));
                Assert.That(witness.Profile,Is.EqualTo(profile));
                Assert.That(witness.Domain,Is.EqualTo(domain));
                Assert.That(SEntMan.HasComponent<FishComponent>(witness.Fish),Is.True);
                Assert.That(SEntMan.HasComponent<ItemComponent>(witness.Fish),Is.True);
                Assert.That(SEntMan.HasComponent<BitrunningFishObjectiveCreditedComponent>(witness.Fish),Is.True);
                Assert.That(cycle.TryGetVerifiedCatch(witness.Fish,out var actual) && actual==witness,Is.True);
                if(before<4)
                {
                    Assert.That(run.Points,Is.EqualTo(pointsBefore));
                    Assert.That(AccountPoints(),Is.EqualTo(accountBefore));
                    Assert.That(run.ObjectiveCompleted,Is.False);
                }
                else
                {
                    // Same actual ordinary payout arithmetic as the original full-chain V3.
                    var multiplier=1f+run.QualityBonus+(SComp<AvatarConnectionComponent>(currentAvatar).NoHit ? .4f : 0f);
                    Assert.That(run.ObjectiveCompleted,Is.True);
                    Assert.That(run.Points-pointsBefore,Is.EqualTo((int)MathF.Round(multiplier)));
                    Assert.That(AccountPoints()-accountBefore,Is.EqualTo((uint)MathF.Round(60*multiplier)));
                }
                Mark($"{domain} physical fish={witness.Fish}, receipt={witness.ReceiptId}, nonce={nonce}, noHitBefore={noHit}, pulls={pulls}, releases={releases}, clientRealElapsed={clientRealEnd-clientRealStart}");
            });
            await ClearOtherHeld();

            bool Inside(TimeSpan now,FloatCycleSnapshot snap)
            {
                var marker=FloatStrikeTiming.Sample(now,snap.NibbleStartedAt,snap.NibbleEndsAt);
                var sector=FloatStrikeTiming.SampleZone(now,snap.NibbleStartedAt,snap.StrikeZoneMin,snap.StrikeZoneMax);
                return FloatStrikeTiming.IsInside(marker.Position,sector.Min,sector.Max);
            }

            async Task Recall()
            {
                NetEntity action=default;
                await Server.WaitAssertion(()=>
                {
                    var a=SComp<FishingRodComponent>(rod).PullLureActionEntity!.Value;
                    Assert.That(SComp<ActionComponent>(a).AttachedEntity,Is.EqualTo(currentAvatar));
                    action=SEntMan.GetNetEntity(a);
                });
                await Client.WaitPost(()=>CEntMan.EntityNetManager.SendSystemNetworkMessage(new RequestPerformActionEvent(action)));
                await Pair.RunTicksSync(10);
            }

            async Task NoObjectiveChange(string reason)
            {
                TimeSpan failedRealEnd=default;
                await Client.WaitAssertion(()=>failedRealEnd=CGameTiming.RealTime);
                await Server.WaitAssertion(()=>
                {
                    Assert.That(cycle.GetState(currentAvatar),Is.Null);
                    Assert.That(SComp<FishingRodComponent>(rod).FishingLure,Is.Null);
                    Assert.That(published.Observed.Count,Is.EqualTo(eventsBefore));
                    Assert.That(run.ObjectivePoints,Is.EqualTo(before));
                    Assert.That(run.Points,Is.EqualTo(pointsBefore));
                    Assert.That(AccountPoints(),Is.EqualTo(accountBefore));
                    Mark($"{domain} attempt {count}: {reason}, clientRealElapsed={failedRealEnd-clientRealStart}");
                });
                await ClearOtherHeld();
            }
        }
        async Task WalkCells((int X,int Y)[] cells,bool recenterPulledCache=false)
        {
            // Only the two original cache-approach cells may consume one lateral
            // correction opportunity. All other routes use the unchanged strict walker.
            var usedPullRecenter=false;
            string? originalPullJoint=null;
            if(recenterPulledCache)
                await Server.WaitAssertion(()=>
                {
                    Assert.That(cells,Is.EqualTo(new[]{(5,19),(5,20)}));
                    originalPullJoint=SComp<PullableComponent>(cache).PullJointId;
                    Assert.That(originalPullJoint,Is.Not.Null);
                    CheckLiveOriginalPull();
                });
            await Key(EngineKeyFunctions.Walk,BoundKeyState.Down);
            try
            {
                foreach(var c in cells)
                {
                    var from=await Position();
                    var goal=new Vector2(c.X+.5f,c.Y+.5f);
                    var dx=MathF.Abs(goal.X-from.X);
                    var dy=MathF.Abs(goal.Y-from.Y);
                    Assert.That(dx<.22f || dy<.22f,Is.True,$"Non-cardinal native route {from} -> {goal}");
                    var horizontal=dx>dy;
                    await WalkAxis(horizontal?goal.X:goal.Y,horizontal);
                    if(recenterPulledCache)
                    {
                        var observed=await Position();
                        var lateralOffset=horizontal?observed.Y-goal.Y:observed.X-goal.X;
                        if(MathF.Abs(lateralOffset)>.13f)
                        {
                            Assert.That(usedPullRecenter,Is.False,"A repeated cache approach correction is not permitted.");
                            usedPullRecenter=true;
                            await Server.WaitAssertion(()=>
                            {
                                CheckLiveOriginalPull();
                                CheckCorrectionBounds(observed);
                                Mark($"native pulled cache approach lateral drift at {c}: actual={observed}; settle before one normal lateral correction");
                            });
                            // Release from the original WalkAxis has already been sent.
                            // Observe natural settle, not a velocity or transform adjustment.
                            await Pair.RunTicksSync(15);
                            await Pair.RunUntilSynced();
                            Vector2 settled=default;
                            await Server.WaitAssertion(()=>
                            {
                                CheckLiveOriginalPull();
                                settled=SComp<TransformComponent>(currentAvatar).Coordinates.Position;
                                CheckCorrectionBounds(settled);
                                Assert.That(SComp<PhysicsComponent>(currentAvatar).LinearVelocity.Length(),Is.LessThan(.05f));
                                Mark($"native pulled cache approach settled at {settled}; same cell and original live pull");
                            });
                            if(MathF.Abs(horizontal?settled.Y-goal.Y:settled.X-goal.X)>.13f)
                            {
                                // One bounded invocation of the existing normal key walker
                                // on the lateral axis. No extra route, retries or second correction.
                                await WalkAxis(horizontal?goal.Y:goal.X,!horizontal);
                                await Pair.RunTicksSync(15);
                                await Pair.RunUntilSynced();
                            }
                            await Server.WaitAssertion(()=>
                            {
                                CheckLiveOriginalPull();
                                var final=SComp<TransformComponent>(currentAvatar).Coordinates.Position;
                                CheckAt(final,c.X,c.Y);
                                Assert.That(SComp<PhysicsComponent>(currentAvatar).LinearVelocity.Length(),Is.LessThan(.05f));
                                CheckFiveReceipts("strict stationary same-cell cache approach after bounded native lateral correction opportunity");
                                Mark($"native cache approach strict stationary cell {c}: actual={final}; original cache remains undelivered");
                            });
                        }
                    }
                    CheckAt(await Position(),c.X,c.Y);

                    void CheckCorrectionBounds(Vector2 actual)
                    {
                        // This is eligibility to correct inside the same authored cell,
                        // not an acceptance radius. The final CheckAt still requires .13 on both axes.
                        Assert.That(((int)MathF.Floor(actual.X),(int)MathF.Floor(actual.Y)),Is.EqualTo(c));
                        Assert.That(horizontal?actual.X:actual.Y,Is.EqualTo(horizontal?goal.X:goal.Y).Within(.13f));
                        Assert.That(horizontal?actual.Y:actual.X,Is.EqualTo(horizontal?goal.Y:goal.X).Within(.20f));
                    }
                }
            }
            finally { await Key(EngineKeyFunctions.Walk,BoundKeyState.Up); }

            void CheckLiveOriginalPull()
            {
                ActiveOwner();
                Assert.That(controlled,Is.EqualTo(currentAvatar));
                Assert.That(DomainEntities("BitrunningObjectiveCacheStructure"),Is.EquivalentTo(new[]{cache}));
                Assert.That(SComp<PullerComponent>(currentAvatar).Pulling,Is.EqualTo(cache));
                Assert.That(SComp<PullableComponent>(cache).Puller,Is.EqualTo(currentAvatar));
                Assert.That(SComp<PullableComponent>(cache).PullJointId,Is.EqualTo(originalPullJoint));
                Assert.That(run.CompletionLootDelivered,Is.False);
                Assert.That(SComp<ByteforgeComponent>(byteforge).VisualPulseSerial,Is.EqualTo(pulseBefore));
                Assert.That(StationRewardCrates(),Is.EquivalentTo(stationCrates));
                Assert.That(run.Points,Is.EqualTo(texasPoints));
                Assert.That(AccountPoints(),Is.EqualTo(texasAccount));
            }
        }
        async Task Door(EntityUid door,bool open)
        {
            await Server.WaitAssertion(()=>Assert.That(SComp<DoorComponent>(door).State,Is.EqualTo(open?DoorState.Closed:DoorState.Open)));
            await PressTarget(ContentKeyFunctions.ActivateItemInWorld,door);
            await Pair.RunTicksSync(Pair.SecondsToTicks(.8f));
            await Server.WaitAssertion(()=>
            {
                Assert.That(SComp<DoorComponent>(door).State,Is.EqualTo(open?DoorState.Open:DoorState.Closed));
                Assert.That(SComp<PhysicsComponent>(door).CanCollide,Is.EqualTo(!open));
            });
        }

        async Task ObserveVoluntaryExit()
        {
            // Movement into the original mapped marker starts the actual engine DoAfter.
            var exited=false;
            for(var i=0;i<12 && !exited;i++)
            {
                await Pair.RunTicksSync(Pair.SecondsToTicks(1));
                await Server.WaitAssertion(()=>exited=owner.AttachedEntity==body);
            }
            await Server.WaitAssertion(()=>
            {
                StationOwner();
                Assert.That(SComp<NetpodComponent>(pod).Occupant,Is.Null);
                Assert.That(containers.GetContainer(pod,"netpod-body").ContainedEntities,Is.Empty);
                Assert.That(run.DomainMapUid,Is.EqualTo(domainMap));
                controlled=body;
                movementGrid=grid;
                movementMap=map;
                netControlled=netBody;
                // No loaner prototype may be exported to the actual station map.
            var originals=SEntMan.AllEntityQueryEnumerator<MetaDataComponent, TransformComponent>();
            while(originals.MoveNext(out _,out var meta,out var tx))
                if(meta.EntityPrototype?.ID is ("ArcaneLoneStarLoanerRod" or "ArcaneLoneStarFittedLoanerRod" or "ArcaneMudwaterLoanerRod"))
                    Assert.That(tx.MapUid,Is.Not.EqualTo(map));
            Mark("native mapped voluntary exit returned same original body and card");
            });
            await Pair.RunUntilSynced();
            await Client.WaitAssertion(()=>Assert.That(Client.AttachedEntity,Is.EqualTo(CEntMan.GetEntity(netBody))));
        }

        async Task ReturnToConsole()
        {
            var movable=false;
            for(var i=0;i<12 && !movable;i++)
            {
                await Pair.RunTicksSync(Pair.SecondsToTicks(1));
                await Server.WaitAssertion(()=>movable=SComp<InputMoverComponent>(body).CanMove);
            }
            Assert.That(movable,Is.True,"Actual normal exit paralysis did not clear.");
            var pos=await Position();
            // Prior measured small station pod exit corridor, no coordinate setter.
            Assert.That(pos.X,Is.EqualTo(3.5f).Within(.22f));
            await Key(EngineKeyFunctions.Walk,BoundKeyState.Down);
            try
            {
                if(MathF.Abs(pos.Y-1.5f)>.13f)
                {
                    Assert.That(pos.Y,Is.InRange(-.1f,1.9f));
                    await WalkAxis(1.5f,false);
                }
            }
            finally { await Key(EngineKeyFunctions.Walk,BoundKeyState.Up); }
            await WalkCells([(2,1),(1,1)]);
        }
        void Mark(string label)
        {
            Assert.That(SGameTiming.TimeScale, Is.EqualTo(1f));
            Stage($"{label}: round={ticker.RoundId} elapsed={ticker.RoundDuration().TotalSeconds:F2}s CurTime={SGameTiming.CurTime} tick={SGameTiming.CurTick} scale={SGameTiming.TimeScale} wall={clock.Elapsed.TotalSeconds:F2}s.");
        }
        void Stage(string observation)=>TestContext.Progress.WriteLine(observation);
        HashSet<EntityUid> DomainMaps()
        {
            HashSet<EntityUid> result=[];
            var query=SEntMan.AllEntityQueryEnumerator<BitrunningDomainRuntimeComponent>();
            while(query.MoveNext(out var uid,out _)) result.Add(uid);
            return result;
        }
        async Task Key(BoundKeyFunction key,BoundKeyState state,NetEntity? target=null,ScreenCoordinates screen=default)
        {
            await Client.WaitPost(()=>
            {
                var actor=CEntMan.GetEntity(netControlled);
                var inputManager=Client.ResolveDependency<IInputManager>();
                var input=CEntMan.System<Robust.Client.GameObjects.InputSystem>();
                var cursor=target is { } net?CEntMan.GetEntity(net):EntityUid.Invalid;
                var coords=CEntMan.GetComponent<TransformComponent>(target is null?actor:cursor).Coordinates;
                var message=new ClientFullInputCmdMessage(CGameTiming.CurTick,CGameTiming.TickFraction,inputManager.NetworkBindMap.KeyFunctionID(key))
                {State=state,Coordinates=coords,Uid=cursor,ScreenCoordinates=screen};
                input.HandleInputCommand(Client.Session,key,message);
            });
        }
        async Task PressTarget(BoundKeyFunction key,EntityUid target)
        {
            NetEntity net=default;
            await Server.WaitAssertion(()=>
            {
                Assert.That(interactions.InRangeUnobstructed(controlled,target),Is.True);
                net=SEntMan.GetNetEntity(target);
            });
            await Pair.RunTicksSync(3);
            await Key(key,BoundKeyState.Down,net);
            try { await Pair.RunTicksSync(3); }
            finally { await Key(key,BoundKeyState.Up,net); }
            await Pair.RunTicksSync(3);
        }
        async Task<Vector2> Position()
        {
            Vector2 actual=default;
            await Server.WaitAssertion(()=>
            {
                Assert.That(ServerSession!.AttachedEntity,Is.EqualTo(controlled));
                Assert.That(mobState.IsAlive(controlled),Is.True);
                var tx=SComp<TransformComponent>(controlled);
                Assert.That(tx.MapUid,Is.EqualTo(movementMap));
                Assert.That(tx.Coordinates.EntityId,Is.EqualTo(movementGrid));
                Assert.That(SComp<InputMoverComponent>(controlled).CanMove,Is.True);
                actual=tx.Coordinates.Position;
            });
            return actual;
        }
        static void CheckAt(Vector2 actual,int x,int y)
        {
            Assert.That(actual.X,Is.EqualTo(x+.5f).Within(.13f));
            Assert.That(actual.Y,Is.EqualTo(y+.5f).Within(.13f));
        }
        async Task WalkAxis(float goal,bool horizontal)
        {
            var pos=await Position();
            var lateral=horizontal?pos.Y:pos.X;
            for(var attempt=0;attempt<64;attempt++)
            {
                pos=await Position();
                var delta=goal-(horizontal?pos.X:pos.Y);
                if(MathF.Abs(delta)<=.13f)
                {
                    Assert.That(horizontal?pos.Y:pos.X,Is.EqualTo(lateral).Within(.20f));
                    return;
                }
                BoundKeyFunction key=horizontal?(delta>0?EngineKeyFunctions.MoveRight:EngineKeyFunctions.MoveLeft):
                    (delta>0?EngineKeyFunctions.MoveUp:EngineKeyFunctions.MoveDown);
                await Key(key,BoundKeyState.Down);
                try { await Pair.RunTicksSync(MathF.Abs(delta)>.40f?5:1); }
                finally { await Key(key,BoundKeyState.Up); }
                await Pair.RunTicksSync(5);
            }
            Assert.Fail($"Native authored station walking did not reach coordinate {goal} (horizontal={horizontal}); last {pos}.");
        }
    }
}

