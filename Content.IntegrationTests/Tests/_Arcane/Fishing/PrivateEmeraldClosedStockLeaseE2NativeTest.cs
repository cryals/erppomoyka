#nullable enable
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Content.Arcane.Client.Bitrunning.UI;
using Content.Arcane.Common.Bitrunning.Components;
using Content.Arcane.Server.Bitrunning.Components;
using Content.Arcane.Server.Bitrunning.Systems;
using Content.Arcane.Server.Fishing;
using Content.Arcane.Server.Fishing.Workbench;
using Content.Arcane.Shared.Bitrunning;
using Content.Arcane.Shared.Bitrunning.Components;
using Content.Arcane.Shared.Bitrunning.Systems;
using Content.Arcane.Shared.Fishing;
using Content.Client.Gameplay;
using Content.Client.Interaction;
using Content.Goobstation.Shared.Fishing.Components;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Pair;
using Content.Server.Atmos.EntitySystems;
using Content.Server.GameTicking;
using Content.Server.Power.Components;
using Content.Server.Power.EntitySystems;
using Content.Server.Station.Systems;
using Content.Shared.Actions;
using Content.Shared.Actions.Components;
using Content.Shared.Bed.Components;
using Content.Shared.Decals;
using Content.Shared.Atmos;
using Content.Shared.DeviceLinking;
using Content.Shared.DoAfter;
using Content.Shared.Doors.Components;
using Content.Shared.GameTicking;
using Content.Shared.Gravity;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Input;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Item;
using Content.Shared.Light.Components;
using Content.Shared.Mind;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Sound.Components;
using Content.Shared.Movement.Components;
using Content.Shared.Power.Components;
using Content.Shared.Storage;
using Content.Shared.Storage.Components;
using Content.Shared.Throwing;
using Content.Shared.Station.Components;
using Content.Shared.Station;
using Content.Shared.Verbs;
using Content.Client.Verbs;
using Content.Arcane.Shared.Bitrunning.Prototypes;
using Robust.Client.Input;
using Robust.Client.State;
using Robust.Client.Timing;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Server.Player;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Components;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.ContentPack;
using Robust.Shared.EntitySerialization.Components;
using Robust.Shared.Enums;
using Robust.Shared.GameObjects;
using Robust.Shared.Input;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Physics.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Spawners;
using Robust.Shared.Utility;
using Robust.UnitTesting;
using Robust.UnitTesting.Pool;
using YamlDotNet.RepresentationModel;

namespace Content.IntegrationTests.Tests._Arcane.Fishing;

/// <summary>Private E2: exact closed V5 stock, two genuine client sessions, serialized original
/// holder race, normal mapped and forced native departure with exact pre-deletion hand removal.
/// No public map, fishing/cast authority, payout, export, harmful or immediate-stop claim.</summary>
[NonParallelizable]
public sealed class PrivateEmeraldClosedStockLeaseE2NativeTest : GameTest
{
    private const string Domain = PrivateEmeraldClosedStockLeaseSystem.Domain;
    private const string ResourceSha = PrivateEmeraldClosedStockLeaseSystem.MapSha;
    // Pair-local fixture only; no [TestPrototypes], public domain, fee, active objective, or fishing flag.
    private const string DomainYaml = """
- type: bitrunningVirtualDomain
  id: TestEmeraldClosedStockOwnerLease
  name: bitrunning-training-instructions-none
  description: bitrunning-training-instructions-none
  difficulty: Peaceful
  isFishing: false
  hiddenUntilScanned: false
  cost: 0
  serverRewardPoints: 0
  bitrunningRewardPoints: 0
  randomServerBonusPoints: 0
  randomBitrunningBonusPoints: 0
  mapPath: /Maps/_Arcane/Bitrun/fishing/emerald-lake-closed-stock-layout-fixture.yml
  objectiveType: None
  objectiveTarget: 0
  spawnRewardCacheOnObjectiveComplete: false
  autoStopOnObjectiveComplete: false
  allowDiskModifications: false
  allowProfileLoad: false
  deleteAvatarOnDisconnect: false
""";
    public override PoolSettings PoolSettings => new()
    {
        Connected = true, InLobby = true, DummyTicker = false, Fresh = true, Destructive = true,
        Map = PoolManager.TestMap,
    };

    private sealed class Runner(RobustIntegrationTest.ClientIntegrationInstance client, ICommonSession session,
        EntityUid body, EntityUid mind, EntityUid card, EntityUid pod, NetEntity netBody)
    {
        internal readonly RobustIntegrationTest.ClientIntegrationInstance Client = client;
        internal readonly ICommonSession Session = session;
        internal readonly EntityUid Body = body, Mind = mind, Card = card, Pod = pod;
        internal readonly NetEntity NetBody = netBody;
        internal EntityUid Avatar;
        internal NetEntity NetAvatar;
        internal PrivateEmeraldClosedLeaseAdmissionSnapshot Admission;
        internal EntityUid Rod, Portion;
        internal bool InDomain;
        internal EntityUid Controlled => InDomain ? Avatar : Body;
        internal NetEntity NetControlled => InDomain ? NetAvatar : NetBody;
    }

    [Test]
    public async Task TwoNativeOwnersRaceOriginalStockThenMappedAndForcedHealthyExitReleaseBeforeDeletion()
    {
        var tracePath = Path.Combine(TestContext.CurrentContext.WorkDirectory,
            $"fishing-emerald-closed-v5-lease-e2-{Environment.ProcessId}-{Guid.NewGuid():N}.trace.log");
        using var traceStream = new FileStream(tracePath,FileMode.CreateNew,FileAccess.Write,FileShare.Read);
        using var traceWriter = new StreamWriter(traceStream,new UTF8Encoding(false),1024,leaveOpen:true);
        var traceLines = 0;
        Stage("controlled Emerald E2 method entered; no result yet");
        var ticker = SEntMan.System<ServerGameTicker>();
        var maps = SEntMan.System<SharedMapSystem>();
        var stations = SEntMan.System<ServerStationSystem>();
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
        var lease = SEntMan.System<PrivateEmeraldClosedStockLeaseSystem>();
        var probe = SEntMan.System<PrivateEmeraldE2DepartureProbeSystem>();
        var clock = Stopwatch.StartNew();
        var owner = ServerSession!;
        await using var other = await PoolManager.GetServerClient(new PoolSettings
            { Connected=false, Fresh=true, Destructive=true, Map=PoolManager.TestMap });
        ICommonSession? otherSession=null;
        EntityUid otherMind=default;
        var otherConnected=false;
        Runner first=null!, second=null!;
        EntityUid otherPod=default;
        EntityUid body = default, mind = default, card = default, station = default, grid = default, map = default;
        EntityUid console = default, server = default, byteforge = default, pod = default, gravityGenerator = default;
        EntityUid domainMap = default, domainGrid = default, eastRack = default, westRack = default, baitBox = default;
        EntityUid rod = default, portion = default, divider = default;
        NetEntity netBody = default, netConsole = default, netServer = default;
        List<EntityUid> apcs = [], cables = [];
        HashSet<EntityUid> stationCrates = [], technicalActions = [], coldbootOnMap = [];
        HashSet<EntityUid> capturedColdboot = [], bootTransientSounds = [];
        var bootSoundSettleTicks = 0;
        TimeSpan bootStartTime = default;
        Dictionary<EntityUid, PrivateEmeraldClosedLeaseItemSnapshot> originals = new();
        // Exact seven native stock prototypes in the closed authored fixture (six fitted rigs,
        // five original installed parts per rig, twelve physical bait portions). The baseline is
        // captured on the real server before coldboot, not assumed empty or seeded.
        Dictionary<string,int> stockPrototypeCounts = new(StringComparer.Ordinal)
        {
            ["TestEmeraldDockPrivateFittedRod"]=6,
            ["ArcaneFishingBodyFloatTele"]=6,
            ["ArcaneFishingTackleReelRearSpin"]=6,
            ["ArcaneFishingTackleLineMono018"]=6,
            ["ArcaneFishingTackleHookOctopus1"]=6,
            ["ArcaneFishingTackleFloatPear"]=6,
            ["ArcaneFishingBaitSmallMinnows"]=12,
        };
        Dictionary<string,HashSet<EntityUid>> offDomainStockBaseline = new(StringComparer.Ordinal);
        Dictionary<string,HashSet<EntityUid>> originalStockByPrototype = new(StringComparer.Ordinal);
        QuantumServerComponent run = null!;
        PrivateEmeraldClosedStockResources.ReadOnlyRoster roster = null!;
        var startingCharge = 0f;
        var pulseBefore = 0;
        long requestId = 0;
        try
        {
            await Server.WaitAssertion(() =>
            {
                Assert.That(SProtoMan.TryIndex<BitrunningVirtualDomainPrototype>(Domain, out _), Is.False);
                PrivateEmeraldClosedStockResources.AssertMapResource(Server.ResolveDependency<IResourceManager>(), ResourceSha);
            });
            await Client.WaitAssertion(() => Assert.That(CProtoMan.TryIndex<BitrunningVirtualDomainPrototype>(Domain, out _), Is.False));
            await PrivateEmeraldClosedStockResources.LoadFreshPair(Pair);
            await Pair.LoadPrototypes([DomainYaml]);
            await PrivateEmeraldClosedStockResources.LoadFreshPair(other);
            await other.LoadPrototypes([DomainYaml]);
            await other.Client.WaitAssertion(()=>Assert.That(other.Client.ResolveDependency<IPrototypeManager>()
                .TryIndex<BitrunningVirtualDomainPrototype>(Domain,out _),Is.True));
            await Server.WaitAssertion(() => Assert.That(lease.MatchesFixture(SProtoMan.Index<BitrunningVirtualDomainPrototype>(Domain), false), Is.True));
            await Client.WaitAssertion(() => Assert.That(CProtoMan.TryIndex<BitrunningVirtualDomainPrototype>(Domain, out _), Is.True));
            // Deliberately small controlled station fixture; only infrastructure/body/card are fixture-created.
            // No authored WonderBox/ordinary-shift timing claim. Private closed V5 map loads through genuine native Quantum from the pair-local definition.
            await Server.WaitAssertion(() =>
            {
                Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.PreRoundLobby));
                Assert.That(owner.AttachedEntity, Is.Null);
                PrivateEmeraldClosedStockResources.AssertMapResource(Server.ResolveDependency<IResourceManager>(), ResourceSha);
                ticker.Paused = false;
                ticker.SetGamePreset("sandbox");
                ticker.StartRound(force:true);
                Assert.That(ticker.RunLevel,Is.EqualTo(GameRunLevel.InRound));
                Assert.That(owner.AttachedEntity,Is.Null);
                ticker.PlayerJoinGame(owner,silent:true);
            });
            await Pump(3);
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
                station=stations.InitializeNewStation(new StationConfig
                {
                    StationPrototype="TestStation", StationComponentOverrides=new(),
                }, [grid], "Controlled closed Emerald E2 QA");
                Assert.That(stations.GetLargestGrid(station),Is.EqualTo(grid));
                for(var x=-25;x<=3;x++) cables.Add(SSpawnAtPosition("CableApcExtension",AtStation(x,0)));
                for(var x=-25;x<=-2;x++) apcs.Add(SSpawnAtPosition("APCHyperCapacity",AtStation(x,0)));
                server=SSpawnAtPosition("QuantumServer",AtStation(2,0));
                console=SSpawnAtPosition("QuantumConsole",AtStation(1,0));
                pod=SSpawnAtPosition("Netpod",AtStation(3,0));
                otherPod=SSpawnAtPosition("Netpod",AtStation(0,2));
                cables.Add(SSpawnAtPosition("CableApcExtension",AtStation(0,1)));
                cables.Add(SSpawnAtPosition("CableApcExtension",AtStation(0,2)));
                byteforge=SSpawnAtPosition("Byteforge",AtStation(0,0));
                gravityGenerator=SSpawnAtPosition("GravityGeneratorMini",AtStation(-1,1));
                links.SaveLinks(null,server,console,[("BitrunningServerSource","BitrunningConsoleSink")]);
                links.SaveLinks(null,server,pod,[("BitrunningServerSource","BitrunningNetpodSink")]);
                links.SaveLinks(null,server,otherPod,[("BitrunningServerSource","BitrunningNetpodSink")]);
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
                Assert.That(SComp<NetpodComponent>(otherPod).LinkedServer,Is.EqualTo(server));
                Assert.That(links.GetLinks(server,otherPod),Does.Contain((new ProtoId<SourcePortPrototype>("BitrunningServerSource"),new ProtoId<SinkPortPrototype>("BitrunningNetpodSink"))));
                Assert.That(SEntMan.System<ByteforgeSystem>().HasLinkedByteforge(server,run),Is.True);
                Assert.That(links.GetLinks(server,console),Does.Contain((new ProtoId<SourcePortPrototype>("BitrunningServerSource"),new ProtoId<SinkPortPrototype>("BitrunningConsoleSink"))));
                Assert.That(links.GetLinks(server,pod),Does.Contain((new ProtoId<SourcePortPrototype>("BitrunningServerSource"),new ProtoId<SinkPortPrototype>("BitrunningNetpodSink"))));
                Assert.That(links.GetLinks(server,byteforge),Does.Contain((new ProtoId<SourcePortPrototype>("BitrunningServerSource"),new ProtoId<SinkPortPrototype>("BitrunningByteforgeSink"))));
                pulseBefore=SComp<ByteforgeComponent>(byteforge).VisualPulseSerial;
                Assert.That(pulseBefore,Is.Zero);
            });
            // Same finite-power/actual native atmosphere comparator as the previously measured small C fixture.
            // No living runner exists while the fixture's air and stock gravity stabilize.
            Vector2i[] stationAirTiles=[new(1,1),new(2,1),new(3,1),new(3,0),new(3,2),new(0,1),new(0,2),new(1,2)];
            Vector3[]? priorAir=null;
            var stableAir=0;
            await Pump(Pair.SecondsToTicks(3));
            for(var i=0;i<24 && stableAir<3;i++)
            {
                await Pump(Pair.SecondsToTicks(1));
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
                await Pump(Pair.SecondsToTicks(1));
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
                var created=minds.CreateMind(owner.UserId,"Controlled closed Emerald E1");
                mind=created.Owner;
                minds.TransferTo(mind,body,mind:created.Comp);
                Assert.That(owner.AttachedEntity,Is.EqualTo(body));
                netBody=SEntMan.GetNetEntity(body);
                first=new Runner(Client,owner,body,mind,card,pod,netBody);
                stationCrates=StationRewardCrates();
                Assert.That(stationCrates,Is.Empty);
                Assert.That(FishOnMap(map),Is.Empty);
                StationOwner();
                Assert.That(run.ActiveConnections,Is.Empty);
                if(second!=null) StationOwner(second);
                Assert.That(run.State,Is.EqualTo(BitrunningServerState.Ready));
                Mark($"actual controlled stock power ready; nameplate 4.8MJ, charge={startingCharge:F0}J, body={body} mind={mind} card={card}, original default server/NP zero");
            });
            await Client.WaitPost(()=>Client.ResolveDependency<IStateManager>().RequestStateChange<GameplayState>());
            await Pair.ReallyBeIdle(5);
            await Pump(10);
            await Pair.RunUntilSynced();
            await Client.WaitAssertion(()=>Assert.That(Client.AttachedEntity,Is.EqualTo(CEntMan.GetEntity(netBody))));
            // Actual independent late client transport, not another fake server-side body alone.
            await other.Client.Connect(Server);
            otherConnected=true;
            await PumpServerUntil(()=>
            {
                otherSession=Server.ResolveDependency<IPlayerManager>().Sessions.SingleOrDefault(player=>
                    player.UserId!=owner.UserId && player.Status==SessionStatus.InGame);
                return otherSession!=null;
            },"second actual account connects");
            await Server.WaitAssertion(()=>
            {
                Assert.That(otherSession!.UserId,Is.Not.EqualTo(owner.UserId));
                Assert.That(otherSession.AttachedEntity,Is.Null);
                ticker.PlayerJoinGame(otherSession,silent:true);
            });
            await Pump(4);
            await Server.WaitAssertion(()=>
            {
                Assert.That(otherSession!.AttachedEntity,Is.Null);
                var bBody=SSpawnAtPosition("MobHuman",AtStation(0,1));
                var bCard=SSpawnAtPosition("PassengerIDCard",AtStation(0,1));
                var bUniform=SSpawnAtPosition("ClothingUniformJumpsuitColorGrey",AtStation(0,1));
                Assert.That(inventory.TryEquip(bBody,bUniform,"jumpsuit"),Is.True);
                Assert.That(inventory.TryEquip(bBody,bCard,"id"),Is.True);
                var created=minds.CreateMind(otherSession.UserId,"Controlled closed Emerald E2 second");
                otherMind=created.Owner;
                minds.TransferTo(otherMind,bBody,mind:created.Comp);
                second=new Runner(other.Client,otherSession,bBody,otherMind,bCard,otherPod,SEntMan.GetNetEntity(bBody));
                StationOwner(first);StationOwner(second);
                Assert.That(first.Body,Is.Not.EqualTo(second.Body));
                Assert.That(first.Card,Is.Not.EqualTo(second.Card));
                Assert.That(first.Mind,Is.Not.EqualTo(second.Mind));
                Assert.That(first.Pod,Is.Not.EqualTo(second.Pod));
                CheckNoReward();
            });
            await other.Client.WaitPost(()=>other.Client.ResolveDependency<IStateManager>().RequestStateChange<GameplayState>());
            await WaitClient(second,()=>Entities(second).TryGetEntity(second.NetBody,out var local) && second.Client.AttachedEntity==local,"second original body replicates");
            await Server.WaitAssertion(()=>Assert.That(run.ActiveConnections,Is.Empty));
            await OpenConsole(first);
            await Client.WaitAssertion(()=>
            {
                var cUi=CEntMan.System<SharedUserInterfaceSystem>();
                Assert.That(cUi.TryGetUiState<QuantumConsoleBoundUiState>(CEntMan.GetEntity(netConsole),QuantumConsoleUiKey.Key,out var state),Is.True);
                Assert.That(state!.Connected,Is.True);
                Assert.That(state.Server,Is.EqualTo(netServer));
                Assert.That(state.ServerPoints,Is.Zero);
                Assert.That(state.Domains.Single(d=>d.Id==Domain).Cost,Is.Zero);
                Assert.That(state.Domains.Single(d=>d.Id==Domain).IsFishing,Is.False);
            });
            await Server.WaitAssertion(()=>
            {
                Assert.That(DomainMaps(),Is.Empty);
                CheckPrivateLeaseMarkers(false);
                offDomainStockBaseline=NativeStockPrototypeIds();
                Assert.That(offDomainStockBaseline.Keys,Is.EquivalentTo(stockPrototypeCounts.Keys));
                Mark($"pre-coldboot actual off-domain stock baseline: {string.Join("; ",offDomainStockBaseline.Select(kv=>$"{kv.Key}=[{string.Join(",",kv.Value.OrderBy(id=>id.Id))}]"))}");
            });
            // Real client console request, not direct TryColdBoot.
            await Client.WaitPost(()=>CEntMan.System<SharedUserInterfaceSystem>().ClientSendUiMessage(
                CEntMan.GetEntity(netConsole),QuantumConsoleUiKey.Key,new QuantumConsoleLoadDomainMessage(Domain)));
            await Pump(20);
            await Pair.RunUntilSynced();
            await Server.WaitAssertion(()=>
            {
                StationOwner();
                Assert.That(run.ActiveConnections,Is.Empty);
                if(second!=null) StationOwner(second);
                Assert.That(run.State,Is.EqualTo(BitrunningServerState.Running));
                Assert.That(run.CurrentDomain,Is.EqualTo(Domain));
                Assert.That(run.ObjectiveType,Is.EqualTo(BitrunningObjectiveType.None));
                Assert.That(run.ObjectiveGoal,Is.Zero);
                Assert.That(run.WasRandomizedRun,Is.False);
                domainMap=run.DomainMapUid!.Value;domainGrid=run.DomainGridUid!.Value;
                Assert.That(DomainMaps(),Is.EquivalentTo(new[]{domainMap}));
                coldbootOnMap = AllOnDomain();
                // The exact V5 1006 native identity reconciliation is a separate prior PASS. This native
                // Quantum wrapper has StoreYamlUids=false; verify the same resource and exact native stock,
                // not invented YamlUid metadata. Keep all original live UIDs for this run.
                // Preserve the complete wrapper coldboot identity set before any time advances.
                // Diagnostic inverse remains observation only; it never grants an identity exemption.
                if (coldbootOnMap.Count != 1006)
                    CaptureColdbootDiagnostic(coldbootOnMap);
                capturedColdboot = new HashSet<EntityUid>(coldbootOnMap);
                bootStartTime = run.DomainStartTime;
                if (capturedColdboot.Count == 1008)
                    bootSoundSettleTicks = IdentifyExactBootLampSounds(capturedColdboot, bootTransientSounds);
                else
                    Assert.That(coldbootOnMap,Has.Count.EqualTo(1006));
            });
            // V3b observed exactly two genuine one-shot startup sounds from the two authored lamps.
            // Do not filter them out of AllOnDomain or accept 1008. Let only their native timed
            // lifecycle settle, with a bound derived from the exact observed remaining lifetime.
            for(var step=0;step<bootSoundSettleTicks;step++)
            {
                await Pump(1);
                var expired=false;
                await Server.WaitAssertion(()=>
                {
                    var actual = AllOnDomain();
                    if(!capturedColdboot.IsSupersetOf(actual) || !actual.IsSupersetOf(capturedColdboot.Except(bootTransientSounds)))
                        CaptureColdbootDiagnostic(actual,$"settle-{step}");
                    Assert.That(actual.Except(capturedColdboot),Is.Empty,"No late entity may appear during native lamp sound expiry.");
                    Assert.That(actual.IsSupersetOf(capturedColdboot.Except(bootTransientSounds)),Is.True,"No original identity may disappear during native lamp sound expiry.");
                    Assert.That(SGameTiming.TimeScale,Is.EqualTo(1f));
                    Assert.That(run.State,Is.EqualTo(BitrunningServerState.Running));
                    Assert.That(run.CurrentDomain,Is.EqualTo(Domain));
                    Assert.That(run.DomainStartTime,Is.EqualTo(bootStartTime));
                    Assert.That(run.DomainMapUid,Is.EqualTo(domainMap));
                    Assert.That(run.DomainGridUid,Is.EqualTo(domainGrid));
                    Assert.That(run.ActiveConnections,Is.Empty);
                    Assert.That(owner.AttachedEntity,Is.EqualTo(body));
                    expired=bootTransientSounds.All(SEntMan.Deleted);
                });
                if(expired) break;
            }
            // RunTicksSync(1) already advances one paired native tick. Assert expiry immediately
            // at this bound: RunUntilSynced may advance unchecked extra ticks and is not allowed here.
            await Server.WaitAssertion(()=>
            {
                StationOwner();
                Assert.That(run.ActiveConnections,Is.Empty);
                if(second!=null) StationOwner(second);
                Assert.That(run.State,Is.EqualTo(BitrunningServerState.Running));
                Assert.That(run.CurrentDomain,Is.EqualTo(Domain));
                Assert.That(run.DomainStartTime,Is.EqualTo(bootStartTime));
                Assert.That(run.DomainMapUid,Is.EqualTo(domainMap));
                Assert.That(run.DomainGridUid,Is.EqualTo(domainGrid));
                Assert.That(DomainMaps(),Is.EquivalentTo(new[]{domainMap}));
                coldbootOnMap=AllOnDomain();
                if(coldbootOnMap.Count!=1006 || !bootTransientSounds.All(SEntMan.Deleted) ||
                    !coldbootOnMap.SetEquals(capturedColdboot.Except(bootTransientSounds)))
                    CaptureColdbootDiagnostic(coldbootOnMap,"settled");
                Assert.That(bootTransientSounds.All(SEntMan.Deleted),Is.True,"Both identified native one-shot sound UIDs must really be deleted by the engine.");
                Assert.That(coldbootOnMap,Is.EquivalentTo(capturedColdboot.Except(bootTransientSounds)),"Preserve every captured original native ID; no replacement, late entity, or count-only acceptance.");
                Assert.That(coldbootOnMap,Has.Count.EqualTo(1006));
                if(bootSoundSettleTicks!=0)
                    Mark($"exact native lamp startup sounds {string.Join(",",bootTransientSounds)} naturally deleted; all original 1006 UIDs retained after bounded ordinary ticks");
                roster = PrivateEmeraldClosedStockResources.Inspect(SEntMan,domainMap,domainGrid);
                westRack=roster.Racks[0];eastRack=roster.Racks[1];baitBox=roster.BaitBox;
                rod=containers.GetContainer(eastRack,"emerald-rod-1").ContainedEntities.Single();
                portion=roster.Portions.OrderBy(uid=>uid.Id).First();
                divider=DomainAt("WoodDoor",5.5f,31.5f);
                Assert.That(run.SpawnCoordinates,Is.EqualTo(new EntityCoordinates(domainGrid,new Vector2(7.5f,29.5f))));
                Assert.That(run.ExitCoordinates,Is.EqualTo(new EntityCoordinates(domainGrid,new Vector2(5.5f,34.5f))));
                Assert.That(SEntMan.HasComponent<BitrunningExitMarkerComponent>(DomainAt("BitrunningExitMarker",5.5f,34.5f)),Is.True);
                Assert.That(lease.TryReadAdmission(body,out _),Is.False);
                foreach (var item in roster.Rods.Concat(roster.Parts).Concat(roster.Portions))
                {
                    Assert.That(lease.TryReadItem(item,out var frozen),Is.True);
                    Assert.That(frozen.State,Is.EqualTo(PrivateEmeraldClosedLeaseState.Available));
                    Assert.That(frozen.Owner,Is.Null);
                    Assert.That(frozen.Revision,Is.EqualTo(1UL));
                    Assert.That(originals.TryAdd(item,frozen),Is.True);
                }
                Assert.That(originals,Has.Count.EqualTo(48));
                foreach(var (prototype,expectedCount) in stockPrototypeCounts)
                {
                    var originalIds=originals.Keys.Where(uid=>SComp<MetaDataComponent>(uid).EntityPrototype?.ID==prototype).ToHashSet();
                    Assert.That(originalIds,Has.Count.EqualTo(expectedCount),prototype);
                    Assert.That(originalStockByPrototype.TryAdd(prototype,originalIds),Is.True);
                }
                Assert.That(originalStockByPrototype.Values.SelectMany(ids=>ids),Is.EquivalentTo(originals.Keys));
                foreach(var rig in roster.Rods)
                    Assert.That(technicalActions.Add(SComp<FishingRodComponent>(rig).ThrowLureActionEntity!.Value),Is.True);
                Assert.That(technicalActions,Has.Count.EqualTo(6));
                Assert.That(coldbootOnMap.IsSupersetOf(originals.Keys.Concat(technicalActions)),Is.True);
                CheckOriginalStock();CheckNoReward();
                Mark($"native Quantum closed V5 coldboot: all1006 actual originals, 48 exact stock and six technical actions, selected native east rod={rod} and bait={portion}, no actors");
            });
            await CloseConsole(first);
            await WalkCells(first,[(2,1),(3,1)]);
            await EnterPod(first);
            // Move first actual avatar off the shared spawn before second genuine fresh admission.
            await WalkCells(first,[(6,29)]);
            await EnterPod(second);
            await Server.WaitAssertion(()=>
            {
                ActiveOwner(first);ActiveOwner(second);
                Assert.That(run.ActiveConnections,Is.EquivalentTo(new[]{first.Avatar,second.Avatar}));
                Assert.That(first.Admission.Generation,Is.EqualTo(second.Admission.Generation));
                Assert.That(first.Admission.Admission,Is.Not.EqualTo(second.Admission.Admission));
                Assert.That(first.Avatar,Is.Not.EqualTo(second.Avatar));
                Assert.That(coldbootOnMap.IsSubsetOf(AllOnDomain()),Is.True);
                CheckOriginalStock();CheckNoReward();
                Mark($"two actual native owners first={first.Avatar}/{first.Admission.Admission} second={second.Avatar}/{second.Admission.Admission} same generation={first.Admission.Generation}");
            });

            // Both actual distinct client responses for same original slot/revision while available.
            var offerA=await Offered(first,eastRack,rod,true);
            var offerB=await Offered(second,eastRack,rod,true);
            Assert.That(offerA.Text,Is.Not.EqualTo(offerB.Text));
            var raceTick=default(uint);
            await Server.WaitAssertion(()=>
            {
                raceTick=SGameTiming.CurTick.Value;
                Assert.That(originals[rod].Revision,Is.EqualTo(1UL));
                Assert.That(lease.TryReadItem(rod,out var available) && available==originals[rod],Is.True);
                Assert.That(hands.EnumerateHeld(first.Avatar),Is.Empty);
                Assert.That(hands.EnumerateHeld(second.Avatar),Is.Empty);
            });
            await SendVerb(first,eastRack,offerA);
            await SendVerb(second,eastRack,offerB);
            await Server.WaitAssertion(()=>
            {
                Assert.That(SGameTiming.CurTick.Value,Is.EqualTo(raceTick),"Both actual client execute requests precede the next native server tick.");
                Assert.That(lease.TryReadItem(rod,out var available) && available==originals[rod],Is.True);
                Assert.That(hands.EnumerateHeld(first.Avatar),Is.Empty);
                Assert.That(hands.EnumerateHeld(second.Avatar),Is.Empty);
            });
            await Pump(12);
            Runner winner=null!, loser=null!;
            await Server.WaitAssertion(()=>
            {
                bool a=hands.IsHolding(first.Avatar,rod), b=hands.IsHolding(second.Avatar,rod);
                Assert.That(a ^ b,Is.True,"Exactly one native claimant of the same original rod must win.");
                winner=a?first:second;loser=a?second:first;
                SetHeld(winner,rod);
                Assert.That(originals[rod].Revision,Is.EqualTo(2UL));
                Assert.That(hands.EnumerateHeld(loser.Avatar),Is.Empty);
                CheckOriginalStock();CheckNoReward();
                Mark($"actual same-revision two-client race: exact original rod={rod} winner={winner.Avatar} loser={loser.Avatar}, revision=2");
            });
            var winningTake=winner==first?offerA:offerB;
            var losingTake=winner==first?offerB:offerA;
            var winningReturn=await Offered(winner,eastRack,rod,false);
            var foreignOffers=await QueryVerbs(loser,eastRack,rod);
            Assert.That(foreignOffers,Is.Empty,"Foreign actor must not receive the held original's Return or Take.");
            await SendVerb(loser,eastRack,winningReturn);
            await SendVerb(loser,eastRack,winningTake);
            await SendVerb(loser,eastRack,losingTake);
            await Pump(12);
            await Server.WaitAssertion(()=>
            {
                Assert.That(hands.EnumerateHeld(loser.Avatar),Is.Empty);
                Assert.That(hands.TryGetEmptyHand(loser.Avatar,out _),Is.True);
                Assert.That(hands.TryPickup(loser.Avatar,rod,animate:false),Is.False);
                CheckOriginalStock();CheckNoReward();
            });
            await Execute(winner,eastRack,winningReturn);
            await Server.WaitAssertion(()=>{SetReturned(winner,rod);CheckOriginalStock();});
            await SendVerb(winner,eastRack,winningTake);await SendVerb(winner,eastRack,winningReturn);await Pump(10);
            await Server.WaitAssertion(CheckOriginalStock);
            await Take(loser,eastRack,rod);
            loser.Rod=rod;
            var secondRod=EntityUid.Invalid;
            await Server.WaitAssertion(()=>secondRod=containers.GetContainer(eastRack,"emerald-rod-2").ContainedEntities.Single());
            Assert.That(secondRod,Is.Not.EqualTo(rod));
            await Take(winner,eastRack,secondRod);
            winner.Rod=secondRod;

            // Both clients use the actual dry route to the original bait container, parking
            // the first collector away from the single-cell route before the second walks.
            await MoveToBait(first);
            await Take(first,baitBox,portion);
            first.Portion=portion;
            await SettleHeldPickup(first);
            await Return(first,baitBox,first.Portion);
            await Take(first,baitBox,first.Portion);
            await WalkCells(first,[(3,29)]); // original dry north side cell; clear the shared bait interaction path
            await MoveToBait(second);
            var otherPortion=EntityUid.Invalid;
            await Server.WaitAssertion(()=>otherPortion=containers.GetContainer(baitBox,"emerald-bait-stock").ContainedEntities.OrderBy(x=>x.Id).First());
            Assert.That(otherPortion,Is.Not.EqualTo(portion));
            await Take(second,baitBox,otherPortion);
            second.Portion=otherPortion;
            await SettleHeldPickup(first);await SettleHeldPickup(second);
            await NegativeHeld(first);await NegativeHeld(second);
            await Server.WaitAssertion(()=>
            {
                Assert.That(originals.Where(kv=>kv.Value.Revision!=1).Select(kv=>kv.Key),
                    Is.EquivalentTo(new[]{first.Rod,first.Portion,second.Rod,second.Portion}));
                Assert.That(originals.Count(kv=>kv.Value.Revision==1),Is.EqualTo(44));
                Assert.That(hands.EnumerateHeld(first.Avatar),Is.EquivalentTo(new[]{first.Rod,first.Portion}));
                Assert.That(hands.EnumerateHeld(second.Avatar),Is.EquivalentTo(new[]{second.Rod,second.Portion}));
                ArmDeparture(second,BitrunningServerState.Running);
                CheckOriginalStock();CheckNoReward();
            });

            // Second actual client walks the real original divider and exit while holding its
            // two originals. First remains admitted, both of its physical originals unchanged.
            await WalkCells(second,[(4,28),(5,28),(5,29),(5,30)]);
            await Door(second,divider,true);
            await WalkCells(second,[(5,31),(5,32)]);
            await Door(second,divider,false);
            await WalkCells(second,[(5,33),(5,34)]);
            await ObserveVoluntaryExit(second);
            await Server.WaitAssertion(()=>
            {
                AssertDeparture(second,BitrunningServerState.Running);
                SetReleased(second);
                StationOwner(second);ActiveOwner(first);
                Assert.That(run.ActiveConnections,Is.EquivalentTo(new[]{first.Avatar}));
                Assert.That(hands.EnumerateHeld(first.Avatar),Is.EquivalentTo(new[]{first.Rod,first.Portion}));
                Assert.That(hands.EnumerateHeld(second.Avatar),Is.Empty);
                CheckOriginalStock();CheckNoReward();
                Mark($"actual healthy mapped held exit: second={second.Avatar} native original rod={second.Rod} and portion={second.Portion} ReleasedLocked, first original hands unchanged");
            });
            await SettleLockedDrop(second);

            // Meaningful real foreign pickup denial, not a full-hands shortcut. First returns only
            // its own original portion, frees the active hand, then approaches the released originals.
            await WalkCells(first,[(3,28)]);
            await Return(first,baitBox,first.Portion);
            await EnsureEmptyActive(first);
            await WalkCells(first,[(4,28),(5,28),(5,29),(5,30)]);
            await Door(first,divider,true);
            await WalkCells(first,[(5,31),(5,32)]);
            await Door(first,divider,false);
            await WalkCells(first,[(5,33)]);
            await Server.WaitAssertion(()=>
            {
                ActiveOwner(first);
                Assert.That(hands.TryGetActiveItem(first.Avatar,out _),Is.False);
                Assert.That(interactions.InRangeUnobstructed(first.Avatar,second.Rod),Is.True);
                Assert.That(interactions.InRangeUnobstructed(first.Avatar,second.Portion),Is.True);
                AssertNoExitDoAfter(first);
            });
            await PressTarget(first,EngineKeyFunctions.Use,second.Rod);
            await PressTarget(first,EngineKeyFunctions.Use,second.Portion);
            await Server.WaitAssertion(()=>
            {
                ActiveOwner(first);AssertNoExitDoAfter(first);
                Assert.That(hands.TryGetActiveItem(first.Avatar,out _),Is.False);
                Assert.That(hands.TryPickup(first.Avatar,second.Rod,animate:false),Is.False);
                Assert.That(hands.TryPickup(first.Avatar,second.Portion,animate:false),Is.False);
                CheckOriginalStock();CheckNoReward();
                Mark("actual world pickup of both exact released originals denied with first client's genuinely active empty hand and real native access");
            });
            await WalkCells(first,[(5,32)]);
            await Door(first,divider,true);
            await WalkCells(first,[(5,31),(5,30)]);
            await Door(first,divider,false);
            await WalkCells(first,[(5,29),(5,28),(4,28),(3,28)]);
            Assert.That(await QueryVerbs(first,baitBox,second.Portion),Is.Empty);
            await Take(first,baitBox,first.Portion);
            await SettleHeldPickup(first);
            await Server.WaitAssertion(()=>
            {
                ActiveOwner(first);
                Assert.That(hands.EnumerateHeld(first.Avatar),Is.EquivalentTo(new[]{first.Rod,first.Portion}));
                ArmDeparture(first,BitrunningServerState.CoolingDown);
                Assert.That(originals.Count(kv=>kv.Value.Revision==1),Is.EqualTo(44));
                CheckOriginalStock();CheckNoReward();
            });

            // Actual B station body operates real rendered console Stop; no direct server helper,
            // no immediate Stop, no synthetic event, no removal inferred from map deletion.
            await ReturnSecondToConsole(second);
            await OpenConsole(second);
            await ClickActualStop(second);
            await Pump(20);
            await Server.WaitAssertion(()=>
            {
                Assert.That(run.State,Is.EqualTo(BitrunningServerState.CoolingDown));
                Assert.That(run.CurrentDomain,Is.Null);
                Assert.That(run.DomainMapUid,Is.Null);
                Assert.That(run.DomainGridUid,Is.Null);
                Assert.That(run.ActiveConnections,Is.Empty);
                StationOwner(first);StationOwner(second);
                Assert.That(containers.GetContainer(first.Pod,"netpod-body").ContainedEntities,Is.Empty);
                Assert.That(containers.GetContainer(second.Pod,"netpod-body").ContainedEntities,Is.Empty);
                Assert.That(SComp<NetpodComponent>(first.Pod).Occupant,Is.Null);
                Assert.That(SComp<NetpodComponent>(second.Pod).Occupant,Is.Null);
                AssertDeparture(first,BitrunningServerState.CoolingDown);
                Assert.That(probe.Removals,Has.Count.EqualTo(4));
                Assert.That(probe.Returns,Has.Count.EqualTo(2));
                Assert.That(DomainMaps(),Is.Empty);
                Assert.That(SEntMan.Deleted(domainMap) && SEntMan.Deleted(domainGrid),Is.True);
                Assert.That(SEntMan.Deleted(first.Avatar) && SEntMan.Deleted(second.Avatar),Is.True);
                Assert.That(coldbootOnMap.All(SEntMan.Deleted),Is.True);
                Assert.That(originals.Keys.Concat(technicalActions).All(SEntMan.Deleted),Is.True);
                CheckNativeStockPrototypeIds(false);
                CheckPrivateLeaseMarkers(false);
                CheckNoReward();
                Assert.That(CheckHubPower(),Is.LessThan(startingCharge));
                Mark("actual normal console Stop: first exact two native removals and body reattachment observed before map deletion, all exact 1006/48 stock and both shells deleted, no export or rewards");
            });
        }
        finally
        {
            await Client.WaitPost(()=>Client.ResolveDependency<IInputManager>().ReleaseAllKeys());
            if(otherConnected)
            {
                await other.Client.WaitPost(()=>
                {
                    other.Client.ResolveDependency<IInputManager>().ReleaseAllKeys();
                    var net=other.Client.ResolveDependency<IClientNetManager>();
                    if(net.ServerChannel is {IsConnected:true}) net.ClientDisconnect("Emerald E2 native cleanup");
                });
                if(otherSession!=null)
                    await PumpServerUntil(()=>otherSession.Status==SessionStatus.Disconnected,"second actual client disconnects");
                await Server.WaitPost(()=>
                {
                    if(otherMind.IsValid() && SEntMan.EntityExists(otherMind)) minds.WipeMind(otherMind,SComp<MindComponent>(otherMind));
                });
                await other.Client.WaitAssertion(()=>Assert.That(other.Client.Session,Is.Null));
                await other.Server.WaitAssertion(()=>Assert.That(other.Server.ResolveDependency<IPlayerManager>().Sessions,Is.Empty));
                other.Client.SetConnectTarget(other.Server);
                otherConnected=false;
            }
            await other.CleanReturnAsync();
            Stage("standard controlled teardown requested (not success marker)");
            if(ticker.RunLevel==GameRunLevel.InRound) await Server.WaitPost(()=>ticker.RestartRound());
            Stage("standard teardown returned");
            TestContext.AddTestAttachment(tracePath,"Flushed closed Emerald E2 native two-owner and hand-release evidence");
        }
        int IdentifyExactBootLampSounds(HashSet<EntityUid> captured,HashSet<EntityUid> transients)
        {
            const string soundPath = "/Audio/Machines/light_tube_on.ogg";
            const string soundSha = "172E96A5BDD1F538B19456687806E08DF47E048C1D95E0304C325258A79537B4";
            Assert.That(captured,Has.Count.EqualTo(1008));
            Assert.That(transients,Is.Empty);
            using(var sound=Server.ResolveDependency<IResourceManager>().ContentFileRead(new ResPath(soundPath)))
                Assert.That(Convert.ToHexString(SHA256.HashData(sound)),Is.EqualTo(soundSha));
            var length=SEntMan.System<SharedAudioSystem>().GetAudioLength(new ResolvedPathSpecifier(soundPath));
            Assert.That(length.TotalSeconds,Is.EqualTo(35264d/44100d).Within(.000001d));
            var fullLifetime=(float)length.TotalSeconds+SharedAudioSystem.AudioDespawnBuffer;
            Assert.That(fullLifetime,Is.GreaterThan(0f).And.LessThan(2f));
            var maxRemaining=0f;
            // These are the exact authored source YAML 863 and 864 at their original coordinates,
            // never historical runtime UID literals. Their startup sound is not persistent stock.
            foreach(var (proto,pos,bulbProto) in new (string,Vector2,string)[]
                {("PoweredSmallLight",new Vector2(6.5f,34.5f),"LightBulb"),("Poweredlight",new Vector2(6.5f,30.5f),"LightTube")})
            {
                var lamp=DomainAt(proto,pos.X,pos.Y);
                var lampTx=SComp<TransformComponent>(lamp);
                Assert.That(captured.Contains(lamp),Is.True);
                Assert.That(lampTx.Coordinates,Is.EqualTo(new EntityCoordinates(domainGrid,pos)));
                Assert.That(lampTx.Anchored,Is.True);
                var light=SComp<PoweredLightComponent>(lamp);
                var power=SComp<ApcPowerReceiverComponent>(lamp);
                Assert.That(power.Powered && power.NeedsPower && light.On && light.CurrentLit,Is.True);
                Assert.That(light.TurnOnSound,Is.TypeOf<SoundPathSpecifier>());
                var turnOn=(SoundPathSpecifier)light.TurnOnSound;
                Assert.That(turnOn.Path.ToString(),Is.EqualTo(soundPath));
                Assert.That(turnOn.Params.Loop,Is.False);
                var bulb=light.LightBulbContainer.ContainedEntities.Single();
                Assert.That(captured.Contains(bulb),Is.True);
                Assert.That(SComp<MetaDataComponent>(bulb).EntityPrototype?.ID,Is.EqualTo(bulbProto));
                Assert.That(SComp<LightBulbComponent>(bulb).State,Is.EqualTo(LightBulbState.Normal));
                Assert.That(SComp<TransformComponent>(bulb).ParentUid,Is.EqualTo(lamp));
                Assert.That(containers.TryGetContainingContainer(bulb,out var bulbContainer) && ReferenceEquals(bulbContainer,light.LightBulbContainer),Is.True);
                var children=captured.Where(uid=>SComp<TransformComponent>(uid).ParentUid==lamp &&
                    SEntMan.HasComponent<AudioComponent>(uid)).ToArray();
                Assert.That(children,Has.Length.EqualTo(1),"Each exact authored lit lamp must own exactly one startup Audio.");
                var uid=children.Single();
                var meta=SComp<MetaDataComponent>(uid);
                var tx=SComp<TransformComponent>(uid);
                var audio=SComp<AudioComponent>(uid);
                var despawn=SComp<TimedDespawnComponent>(uid);
                Assert.That(meta.EntityPrototype?.ID,Is.EqualTo("Audio"));
                Assert.That(meta.EntityName,Is.EqualTo($"Audio ({soundPath})"));
                Assert.That(meta.EntityLifeStage.ToString(),Is.EqualTo("MapInitialized"));
                Assert.That(meta.Flags,Is.EqualTo(MetaDataFlags.SessionSpecific));
                Assert.That(SEntMan.GetComponents(uid).Select(comp=>comp.GetType().Name),Is.EquivalentTo(new[]
                    {"AudioComponent","MetaDataComponent","TimedDespawnComponent","TransformComponent"}));
                Assert.That(tx.ParentUid,Is.EqualTo(lamp));
                Assert.That(tx.MapUid,Is.EqualTo(domainMap));
                Assert.That(tx.GridUid,Is.EqualTo(domainGrid));
                Assert.That(tx.Coordinates,Is.EqualTo(new EntityCoordinates(lamp,Vector2.Zero)));
                Assert.That(tx.LocalRotation.Theta,Is.Zero);
                Assert.That(tx.Anchored,Is.False);
                Assert.That(containers.TryGetContainingContainer(uid,out _),Is.False);
                Assert.That(SEntMan.IsQueuedForDeletion(uid),Is.False);
                Assert.That(audio.FileName,Is.EqualTo(soundPath));
                Assert.That(audio.Params,Is.EqualTo(turnOn.Params.AddVolume(-6f)));
                Assert.That(audio.Params.Loop || audio.Global,Is.False);
                Assert.That(audio.SessionSpecific,Is.True);
                Assert.That(audio.ExcludedEntity,Is.Null);
                Assert.That(audio.IncludedEntities,Is.Null);
                Assert.That(audio.AudioStart,Is.EqualTo(light.LastThunk));
                Assert.That(audio.AudioStart,Is.LessThanOrEqualTo(SGameTiming.CurTime));
                Assert.That(float.IsFinite(despawn.Lifetime) && despawn.Lifetime>0f && despawn.Lifetime<=fullLifetime,Is.True);
                Assert.That(transients.Add(uid),Is.True);
                maxRemaining=MathF.Max(maxRemaining,despawn.Lifetime);
                Mark($"actual authored lamp={lamp} {proto} at={pos}, original normal bulb={bulb}, exact startup Audio={uid}, source={soundPath}, audioStart={audio.AudioStart}, remaining={despawn.Lifetime:F6}s full={fullLifetime:F6}s");
            }
            Assert.That(transients,Has.Count.EqualTo(2));
            Assert.That(captured.Where(uid=>SEntMan.HasComponent<AudioComponent>(uid)),Is.EquivalentTo(transients),
                "No other Audio component or unrelated transient is accepted.");
            Assert.That(captured.Count-transients.Count,Is.EqualTo(1006));
            // Ceil actual remaining lifetime to native ticks, plus one final queue/delete tick and
            // one scheduling tick. This is bounded by the pinned actual sound length plus engine buffer.
            var ticks=Pair.SecondsToTicks(maxRemaining)+2;
            Assert.That(ticks,Is.GreaterThan(0).And.LessThanOrEqualTo(Pair.SecondsToTicks(fullLifetime)+2));
            return ticks;
        }

        HashSet<EntityUid> AllOnDomain()
        {
            HashSet<EntityUid> found=[];
            var query=SEntMan.AllEntityQueryEnumerator<MetaDataComponent,TransformComponent>();
            while(query.MoveNext(out var uid,out _,out var tx))
                if(uid!=domainMap && tx.MapUid==domainMap && !SEntMan.IsQueuedForDeletion(uid)) found.Add(uid);
            return found;
        }
        // Mismatch-only, read-only snapshot of the exact native Quantum run and exact authored source.
        // Never mutate live entities, containers, input, claims, loading options or acceptance sets.
        // A position/role candidate is diagnostic evidence, not an accepted UID or authority.
        // A second mismatch during settling gets its own immutable attachment; initial V3b format stays unchanged.
        void CaptureColdbootDiagnostic(HashSet<EntityUid> actual,string? phase=null)
        {
            try { DumpColdbootMismatch(actual,phase); }
            catch (Exception error) { TestContext.Progress.WriteLine($"Emerald E1 roster diagnostic failed: {error}"); }
        }
        void DumpColdbootMismatch(HashSet<EntityUid> actual,string? phase=null)
        {
            var path = tracePath.Replace(".trace.log",phase==null?".roster.jsonl":$".{phase}.roster.jsonl",StringComparison.Ordinal);
            using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read);
            using var writer = new StreamWriter(stream, new UTF8Encoding(false), 4096, leaveOpen:true);
            var jsonOptions=new JsonSerializerOptions
            {
                NumberHandling=System.Text.Json.Serialization.JsonNumberHandling.AllowNamedFloatingPointLiterals,
            };
            void Write(object value) => writer.WriteLine(JsonSerializer.Serialize(value,jsonOptions));
            void Flush() { writer.Flush(); stream.Flush(flushToDisk:true); }
            var ordered = actual.OrderBy(uid => uid.Id).ToArray();
            var rows = new Dictionary<EntityUid,(string? Proto, EntityUid Parent, Vector2 Position, double Rotation)>();
            var sourceInverse = new Dictionary<EntityUid,List<int>>();
            var originInverse = new Dictionary<EntityUid,List<string>>();
            var sourceOwners = new Dictionary<int,EntityUid>();
            var expected = new Dictionary<string,int>(StringComparer.Ordinal);
            var ordinal = 0;
            Write(new { kind="header", expectedCount=1006, actualCount=actual.Count, map=domainMap.Id, grid=domainGrid.Id,
                server=server.Id, state=run.State.ToString(), domain=run.CurrentDomain, actors=run.ActiveConnections.Count,
                scope="diagnostic only; all native IDs below are actual, source ordinals are serialized only" });
            Write(new {kind="mapRootExcludedFromCount",uid=domainMap.Id,
                components=SEntMan.GetComponents(domainMap).Select(comp=>comp.GetType().Name).OrderBy(n=>n,StringComparer.Ordinal).ToArray()});
            foreach(var uid in ordered)
            {
                var meta = SComp<MetaDataComponent>(uid);
                var tx = SComp<TransformComponent>(uid);
                var proto = meta.EntityPrototype?.ID;
                var position = tx.Coordinates.Position;
                var rotation = tx.LocalRotation.Theta;
                var parentProto = SEntMan.TryGetComponent<MetaDataComponent>(tx.ParentUid,out var pm) ? pm.EntityPrototype?.ID : null;
                rows.Add(uid,(proto,tx.ParentUid,position,rotation));
                var hasHolder = containers.TryGetContainingContainer(uid,out var holder);
                var yaml = SEntMan.TryGetComponent<YamlUidComponent>(uid,out var yamlUid) ? (int?)yamlUid.Uid : null;
                Write(new { kind="native", ordinal=++ordinal, uid=uid.Id, proto, name=meta.EntityName, parent=tx.ParentUid.Id,
                    parentProto, map=tx.MapUid?.Id, grid=tx.GridUid?.Id, x=position.X,y=position.Y,rotation,
                    anchored=tx.Anchored, life=meta.EntityLifeStage.ToString(), flags=meta.Flags.ToString(),
                    yaml, queued=SEntMan.IsQueuedForDeletion(uid), hasHolder, holder=holder?.Owner.Id, slot=holder?.ID,
                    components=SEntMan.GetComponents(uid).Select(comp=>comp.GetType().Name).OrderBy(n=>n,StringComparer.Ordinal).ToArray() });
                if (SEntMan.TryGetComponent<ContainerManagerComponent>(uid,out var manager))
                    foreach(var (slot,container) in manager.Containers.OrderBy(x=>x.Key,StringComparer.Ordinal))
                        Write(new { kind="nativeContainer", owner=uid.Id, slot, containerType=container.GetType().Name,
                            actualOwner=container.Owner.Id, items=container.ContainedEntities.Select(item=>item.Id).ToArray() });
                if (SEntMan.TryGetComponent<ActionComponent>(uid,out var action))
                    Write(new { kind="nativeAction", uid=uid.Id, container=action.Container?.Id, attached=action.AttachedEntity?.Id });
                if (SEntMan.TryGetComponent<FishingRodComponent>(uid,out var fishing))
                    Write(new { kind="nativeRod", uid=uid.Id, start=fishing.ThrowLureActionEntity?.Id,
                        pull=fishing.PullLureActionEntity?.Id, lure=fishing.FishingLure?.Id, external=fishing.ExternalCycle });
                if (SEntMan.TryGetComponent<HealOnBuckleComponent>(uid,out var heal))
                    Write(new { kind="nativeBed", uid=uid.Id, sleep=heal.SleepAction?.Id });
                if (SEntMan.TryGetComponent<DecalComponent>(uid,out var decal) && decal.Data is { } data)
                    Write(new { kind="nativeDecal", uid=uid.Id, dataOwner=data.Ent.Owner.Id, chunkX=decal.Chunk.X,chunkY=decal.Chunk.Y,
                        id=data.Id,x=data.Coordinates.X,y=data.Coordinates.Y,color=data.Color?.ToHex(),angle=data.Angle.Theta,
                        z=data.ZIndex,cleanable=data.Cleanable });
            }
            Flush(); // native identities survive even if source decoding subsequently encounters an error.
            var resources=Server.ResolveDependency<IResourceManager>();
            using var sourceStream=resources.ContentFileRead(PrivateEmeraldClosedStockResources.Resource);
            using var sourceBytes=new MemoryStream();
            sourceStream.CopyTo(sourceBytes);
            var bytes=sourceBytes.ToArray();
            var sourceHash=Convert.ToHexString(SHA256.HashData(bytes));
            Write(new { kind="sourceHeader", resource=PrivateEmeraldClosedStockResources.Resource.CanonPath, sourceHash, expectedHash=ResourceSha });
            if (!sourceHash.Equals(ResourceSha,StringComparison.OrdinalIgnoreCase))
            {
                Flush();
                return; // still fails the original count; do not reconcile against nonexact input.
            }
            var source=new YamlStream();
            using var reader=new StringReader(Encoding.UTF8.GetString(bytes));
            source.Load(reader);
            var sourceRoot=(YamlMappingNode) source.Documents.Single().RootNode;
            string? Scalar(YamlMappingNode node,string key)
                => node.Children.TryGetValue(new YamlScalarNode(key),out var entry) ? (entry as YamlScalarNode)?.Value : null;
            Vector2 ParsePosition(string? position)
            {
                if(position==null) return Vector2.Zero;
                var fields=position.Split(',');
                return new Vector2(float.Parse(fields[0],CultureInfo.InvariantCulture),float.Parse(fields[1],CultureInfo.InvariantCulture));
            }
            void Count(string? proto,int n) => expected[proto??"<none>"]=expected.GetValueOrDefault(proto??"<none>")+n;
            void ObserveOrigin(EntityUid uid,string origin)
            {
                if (!actual.Contains(uid)) return;
                if (!originInverse.TryGetValue(uid,out var list)) originInverse.Add(uid,list=[]);
                list.Add(origin);
            }
            var authoredOrdinal=0;
            var expectedDecalRecords=new List<(int Ordinal,string? Id,Vector2 Position,string? Color)>();
            foreach(var group in ((YamlSequenceNode)sourceRoot["entities"]).Children.Cast<YamlMappingNode>())
            {
                var proto=Scalar(group,"proto");
                if(string.IsNullOrEmpty(proto)) proto=null;
                foreach(var entity in ((YamlSequenceNode)group["entities"]).Children.Cast<YamlMappingNode>())
                {
                    var yamlId=int.Parse(Scalar(entity,"uid")!,CultureInfo.InvariantCulture);
                    var components=((YamlSequenceNode)entity["components"]).Children.Cast<YamlMappingNode>().ToArray();
                    var tx=components.Single(comp=>Scalar(comp,"type")=="Transform");
                    var parent=Scalar(tx,"parent");
                    var pos=ParsePosition(Scalar(tx,"pos"));
                    var savedAngle=Scalar(tx,"rot");
                    var angle=savedAngle==null?0d:double.Parse(savedAngle.EndsWith(" rad",StringComparison.Ordinal)
                        ? savedAngle[..^4] : savedAngle,CultureInfo.InvariantCulture);
                    // The Quantum wrapper does not retain YAML UID tags; these are exact structural candidates only.
                    var positionCandidates=rows.Where(pair=>pair.Value.Proto==proto &&
                        (yamlId==1 ? pair.Key==domainGrid && pair.Value.Parent==domainMap : parent=="1" && pair.Value.Parent==domainGrid) &&
                        pair.Value.Position==pos).Select(pair=>pair.Key).OrderBy(id=>id.Id).ToArray();
                    var candidates=positionCandidates.Where(uid=>rows[uid].Rotation==angle).ToArray();
                    Count(proto,1);
                    Write(new { kind="sourceAuthored", ordinal=++authoredOrdinal,yaml=yamlId,proto,parent,x=pos.X,y=pos.Y,angle,
                        components=components.Select(comp=>Scalar(comp,"type")).ToArray(),
                        exactCandidates=candidates.Select(id=>id.Id).ToArray(), positionCandidates=positionCandidates.Select(id=>id.Id).ToArray() });
                    foreach(var uid in candidates)
                    {
                        if(!sourceInverse.TryGetValue(uid,out var list)) sourceInverse.Add(uid,list=[]);
                        list.Add(yamlId);
                    }
                    if(candidates.Length==1) sourceOwners.Add(yamlId,candidates[0]);
                    foreach(var gridDecals in components.Where(comp=>Scalar(comp,"type")=="DecalGrid"))
                    foreach(var entry in ((YamlSequenceNode)((YamlMappingNode)gridDecals["chunkCollection"])["nodes"]).Children.Cast<YamlMappingNode>())
                    {
                        var node=(YamlMappingNode)entry["node"];
                        foreach(var value in ((YamlSequenceNode)entry["decals"]).Children.Cast<YamlScalarNode>())
                            expectedDecalRecords.Add((expectedDecalRecords.Count+1,Scalar(node,"id"),ParsePosition(value.Value),Scalar(node,"color")));
                    }
                }
            }
            // The original native V5 proof established these exact generated roles, not a class exemption.
            // Histograms and candidate edges are diagnostic only; the strict E1 count is unchanged below.
            foreach(var (proto,n) in new (string,int)[]
            {
                ("TestEmeraldDockPrivateFittedRod",6),("ArcaneFishingBodyFloatTele",6),
                ("ArcaneFishingTackleReelRearSpin",6),("ArcaneFishingTackleLineMono018",6),
                ("ArcaneFishingTackleHookOctopus1",6),("ArcaneFishingTackleFloatPear",6),
                ("ArcaneFishingBaitSmallMinnows",12),("ActionStartFishing",6),
                ("LightBulb",1),("LightTube",1),("WallmountSubstationElectronics",1),
                ("MicroServoStockPart",1),("PowerCellSmall",1),("SolutionRiggable",1),("Decal",56),("ActionSleep",1),
            }) Count(proto,n);
            var actualCounts=rows.GroupBy(x=>x.Value.Proto??"<none>",StringComparer.Ordinal)
                .ToDictionary(g=>g.Key,g=>g.Select(row=>row.Key.Id).Order().ToArray(),StringComparer.Ordinal);
            foreach(var proto in expected.Keys.Union(actualCounts.Keys,StringComparer.Ordinal).Order(StringComparer.Ordinal))
                Write(new { kind="prototypeTotals",proto,expected=expected.GetValueOrDefault(proto),
                    actual=actualCounts.GetValueOrDefault(proto)?.Length??0,actualUids=actualCounts.GetValueOrDefault(proto)??[] });
            EntityUid[] ObserveSlot(EntityUid owner,string slot,string proto,int count,string role)
            {
                if (!containers.TryGetContainer(owner,slot,out var container))
                {
                    Write(new { kind="expectedNativeSlot",role,owner=owner.Id,slot,proto,count,missing=true });
                    return [];
                }
                var matched=container.ContainedEntities.Where(uid=>actual.Contains(uid) && rows[uid].Proto==proto && rows[uid].Parent==owner &&
                    containers.TryGetContainingContainer(uid,out var reverse) && ReferenceEquals(reverse,container)).ToArray();
                Write(new { kind="expectedNativeSlot",role,owner=owner.Id,slot,proto,count,
                    actualOwner=container.Owner.Id,all=container.ContainedEntities.Select(uid=>uid.Id).ToArray(),matching=matched.Select(uid=>uid.Id).ToArray() });
                if(container.Owner==owner && container.ContainedEntities.Count==count && matched.Length==count)
                    foreach(var uid in matched) ObserveOrigin(uid,role);
                return matched;
            }
            EntityUid[] SourceSlot(int yaml,string slot,string proto,int count)
            {
                if(sourceOwners.TryGetValue(yaml,out var owner)) return ObserveSlot(owner,slot,proto,count,$"yaml{yaml}/{slot}");
                Write(new { kind="missingSourceOwner", yaml,slot,proto,count });
                return [];
            }
            foreach(var yaml in new[] {854,855})
            foreach(var slot in new[] {"emerald-rod-1","emerald-rod-2","emerald-rod-3"})
            foreach(var originalRod in SourceSlot(yaml,slot,"TestEmeraldDockPrivateFittedRod",1))
            {
                foreach(var (partSlot,proto) in new (string,string)[] {("fishing-body","ArcaneFishingBodyFloatTele"),
                    ("fishing-reel","ArcaneFishingTackleReelRearSpin"),("fishing-line","ArcaneFishingTackleLineMono018"),
                    ("fishing-terminal","ArcaneFishingTackleHookOctopus1"),("fishing-float","ArcaneFishingTackleFloatPear")})
                    ObserveSlot(originalRod,partSlot,proto,1,$"yaml{yaml}/{slot}/{partSlot}");
                if(SEntMan.TryGetComponent<FishingRodComponent>(originalRod,out var fishing) && fishing.ThrowLureActionEntity is {} start)
                    Write(new {kind="expectedNativeActionPointer", role=$"yaml{yaml}/{slot}", owner=originalRod.Id, uid=start.Id,
                        candidates=ObserveSlot(originalRod,ActionsContainerComponent.ContainerId,"ActionStartFishing",1,$"yaml{yaml}/{slot}/rodAction").Select(uid=>uid.Id).ToArray()});
            }
            SourceSlot(858,"emerald-bait-stock","ArcaneFishingBaitSmallMinnows",12);
            SourceSlot(863,"light_bulb","LightBulb",1);
            SourceSlot(864,"light_bulb","LightTube",1);
            SourceSlot(877,"board","WallmountSubstationElectronics",1);
            SourceSlot(877,"servo","MicroServoStockPart",1);
            foreach(var cell in SourceSlot(877,"powercell","PowerCellSmall",1))
                ObserveSlot(cell,"solutions","SolutionRiggable",1,"yaml877/powercell/solutions candidate");
            if(sourceOwners.TryGetValue(859,out var bed) && SEntMan.TryGetComponent<HealOnBuckleComponent>(bed,out var healBed) && healBed.SleepAction is {} sleep)
                Write(new {kind="expectedNativeActionPointer",role="yaml859",owner=bed.Id,uid=sleep.Id,
                    candidates=ObserveSlot(bed,ActionsContainerComponent.ContainerId,"ActionSleep",1,"yaml859/bedAction").Select(uid=>uid.Id).ToArray()});
            // Exact source decal position, identifier and colour, plus actual reciprocal grid record.
            if(SEntMan.TryGetComponent<DecalGridComponent>(domainGrid,out var gridDecal))
            {
                var records=new List<(EntityUid Owner, string Id,Vector2 Position,string? Color,bool Reciprocal,int X,int Y)>();
                foreach(var (chunk,entries) in gridDecal.ChunkCollection.ChunkCollection)
                foreach(var record in entries)
                {
                    var owner=record.Ent.Owner;
                    var reciprocal=SEntMan.TryGetComponent<DecalComponent>(owner,out var dc) && ReferenceEquals(dc,record.Ent.Comp) &&
                        ReferenceEquals(dc.Data,record) && dc.Chunk==chunk;
                    var color=record.Color?.ToHex();
                    records.Add((owner,record.Id,record.Coordinates,color,reciprocal,chunk.X,chunk.Y));
                    Write(new {kind="nativeGridDecal",owner=owner.Id,id=record.Id,x=record.Coordinates.X,y=record.Coordinates.Y,
                        color,chunkX=chunk.X,chunkY=chunk.Y,reciprocal,angle=record.Angle.Theta,z=record.ZIndex,cleanable=record.Cleanable});
                }
                foreach(var (sourceOrdinal,id,position,color) in expectedDecalRecords)
                {
                    // Authored opaque RGB literals omit the alpha suffix which native Color.ToHex() emits.
                    var canonicalColor=color is {Length:7} && color[0]=='#' ? color+"FF" : color;
                    var matching=records.Where(rec=>rec.Id==id && rec.Position==position && rec.Color==canonicalColor && rec.Reciprocal &&
                        actual.Contains(rec.Owner) && rows[rec.Owner].Proto=="Decal" && rows[rec.Owner].Parent==domainGrid).ToArray();
                    Write(new {kind="sourceDecal",ordinal=sourceOrdinal,id,x=position.X,y=position.Y,color,canonicalColor,
                        candidates=matching.Select(rec=>rec.Owner.Id).ToArray()});
                    if(matching.Length==1) ObserveOrigin(matching[0].Owner,$"decal source ordinal{sourceOrdinal}");
                }
            }
            foreach(var uid in ordered)
            {
                var sourceCandidates=sourceInverse.GetValueOrDefault(uid);
                var generatedCandidates=originInverse.GetValueOrDefault(uid);
                Write(new {kind="nativeInverse",uid=uid.Id,proto=rows[uid].Proto,parent=rows[uid].Parent.Id,
                    sourceCandidates=sourceCandidates?.ToArray()??[],generatedCandidates=generatedCandidates?.ToArray()??[],
                    noCandidate=sourceCandidates==null && generatedCandidates==null});
            }
            Write(new {kind="summary",authoredSource=authoredOrdinal,sourceDecals=expectedDecalRecords.Count,
                expectedTotal=expected.Values.Sum(),actualTotal=actual.Count,uniqueAuthoredCandidates=sourceOwners.Count,
                noCandidate=ordered.Where(uid=>!sourceInverse.ContainsKey(uid)&&!originInverse.ContainsKey(uid)).Select(uid=>uid.Id).ToArray(),
                note="diagnostic only; do not treat these candidates as acceptance or authority" });
            Flush();
            TestContext.Progress.WriteLine($"Emerald E1 strict coldboot mismatch: actual={actual.Count}, expected=1006, full native and source topology saved in {Path.GetFileName(path)}");
            TestContext.AddTestAttachment(path,"Exact coldboot mismatch source/native candidate inverse, observational only");
        }
        // E2-specific helpers below. The entire native strict1006 source reconciliation
        // above is inherited from the proven V6 E1 gate, no assertion/exemption weakened.
        void CheckNoReward()
        {
            var receiptLifecycle=SEntMan.System<FishingResearchLifecycleSystem>();
            Assert.That(receiptLifecycle.TryGetStationRunReceipts(station,out var stationReceipts),Is.True,"Actual initialized station must have its live F1 ledger, not an absent substitute.");
            Assert.That(stationReceipts,Is.Empty,"Private closed Emerald must never publish a station run receipt.");
            Assert.That(receiptLifecycle.TryGetRunReceiptProgress(server,out _),Is.False,"Private closed Emerald must never create a F1 run receipt candidate.");
            Assert.That(run.Points,Is.Zero);
            if(first!=null) Assert.That(AccountPoints(first),Is.Zero);
            if(second!=null) Assert.That(AccountPoints(second),Is.Zero);
            Assert.That(run.ObjectivePoints,Is.Zero);
            Assert.That(run.ObjectiveCompleted,Is.False);
            Assert.That(run.CompletionLootDelivered,Is.False);
            Assert.That(FishOnMap(map),Is.Empty);
            Assert.That(FishOnMap(domainMap),Is.Empty);
            Assert.That(DomainEntities("BitrunningObjectiveCacheStructure"),Is.Empty);
            Assert.That(StationRewardCrates(),Is.EquivalentTo(stationCrates));
            Assert.That(SComp<ByteforgeComponent>(byteforge).VisualPulseSerial,Is.EqualTo(pulseBefore));
        }
        // Query all actual live metadata, including other grids/maps, contained items and any
        // entry awaiting deletion. No count-only acceptance, no class or off-domain exemption.
        Dictionary<string,HashSet<EntityUid>> NativeStockPrototypeIds()
        {
            var actual=stockPrototypeCounts.Keys.ToDictionary(id=>id,_=>new HashSet<EntityUid>(),StringComparer.Ordinal);
            var query=SEntMan.AllEntityQueryEnumerator<MetaDataComponent>();
            while(query.MoveNext(out var uid,out var meta))
                if(meta.EntityPrototype?.ID is {} id && actual.TryGetValue(id,out var ids))
                {
                    Assert.That(SEntMan.HasComponent<TransformComponent>(uid),Is.True,"A matching native stock entity must have a transform, even outside the domain.");
                    Assert.That(ids.Add(uid),Is.True);
                }
            return actual;
        }
        void CheckNativeStockPrototypeIds(bool active)
        {
            Assert.That(offDomainStockBaseline.Keys,Is.EquivalentTo(stockPrototypeCounts.Keys));
            Assert.That(originalStockByPrototype.Keys,Is.EquivalentTo(stockPrototypeCounts.Keys));
            Assert.That(originalStockByPrototype.Values.SelectMany(ids=>ids),Is.EquivalentTo(originals.Keys));
            var actual=NativeStockPrototypeIds();
            foreach(var (prototype,expectedCount) in stockPrototypeCounts)
            {
                var expected=originalStockByPrototype[prototype];
                var baseline=offDomainStockBaseline[prototype];
                Assert.That(expected,Has.Count.EqualTo(expectedCount),prototype);
                Assert.That(expected.Overlaps(baseline),Is.False,prototype);
                if(active)
                {
                    var inDomain=actual[prototype].Where(uid=>SComp<TransformComponent>(uid).MapUid==domainMap).ToHashSet();
                    Assert.That(inDomain,Is.EquivalentTo(expected),$"{prototype}: original native domain identities only, no cloned stock.");
                    Assert.That(actual[prototype].Except(inDomain),Is.EquivalentTo(baseline),$"{prototype}: no new matching stock on any other map/grid or in nullspace.");
                }
                else
                    Assert.That(actual[prototype],Is.EquivalentTo(baseline),$"{prototype}: after actual Stop all matching native identities must be exactly the frozen off-domain baseline.");
            }
        }
        void CheckPrivateLeaseMarkers(bool active)
        {
            HashSet<EntityUid> mapMarkers=[],holderMarkers=[],stockMarkers=[];
            var mapQuery=SEntMan.AllEntityQueryEnumerator<PrivateEmeraldClosedLeaseMapComponent>();
            while(mapQuery.MoveNext(out var uid,out _)) mapMarkers.Add(uid);
            var holderQuery=SEntMan.AllEntityQueryEnumerator<PrivateEmeraldClosedLeaseHolderComponent>();
            while(holderQuery.MoveNext(out var uid,out _)) holderMarkers.Add(uid);
            var stockQuery=SEntMan.AllEntityQueryEnumerator<PrivateEmeraldClosedLeaseStockComponent>();
            while(stockQuery.MoveNext(out var uid,out _)) stockMarkers.Add(uid);
            if(active)
            {
                Assert.That(mapMarkers,Is.EquivalentTo(new[]{domainMap}));
                Assert.That(holderMarkers,Is.EquivalentTo(roster.Rods.Concat(new[]{westRack,eastRack,baitBox})));
                Assert.That(stockMarkers,Is.EquivalentTo(originals.Keys));
            }
            else
            {
                Assert.That(mapMarkers,Is.Empty);
                Assert.That(holderMarkers,Is.Empty);
                Assert.That(stockMarkers,Is.Empty);
            }
        }
        void CheckOriginalStock()
        {
            CheckNativeStockPrototypeIds(true);
            CheckPrivateLeaseMarkers(true);
            foreach(var (uid,expected) in originals)
            {
                Assert.That(lease.TryReadItem(uid,out var actual),Is.True);
                Assert.That(actual,Is.EqualTo(expected));
                var tx=SComp<TransformComponent>(uid);
                Assert.That(tx.MapUid,Is.EqualTo(domainMap));
                Assert.That(tx.GridUid,Is.EqualTo(domainGrid));
                if(expected.State==PrivateEmeraldClosedLeaseState.Available)
                {
                    var home=containers.GetContainer(expected.Holder,expected.Slot);
                    Assert.That(home.Contains(uid),Is.True);
                    Assert.That(tx.ParentUid,Is.EqualTo(expected.Holder));
                    Assert.That(containers.TryGetContainingContainer(uid,out var actualContainer) && ReferenceEquals(home,actualContainer),Is.True);
                }
                else if(expected.State==PrivateEmeraldClosedLeaseState.Held)
                {
                    var runner=expected.Owner==first.Avatar?first:second;
                    Assert.That(expected.Owner,Is.EqualTo(runner.Avatar));
                    Assert.That(expected.Admission,Is.EqualTo(runner.Admission.Admission));
                    Assert.That(hands.IsHolding(runner.Avatar,uid),Is.True);
                    Assert.That(tx.ParentUid,Is.EqualTo(runner.Avatar));
                }
                else
                {
                    Assert.That(expected.State,Is.EqualTo(PrivateEmeraldClosedLeaseState.ReleasedLocked));
                    Assert.That(expected.Owner,Is.Null);
                    Assert.That(expected.Admission,Is.Null);
                    Assert.That(lease.TryReadReleasedLockedItem(uid,out var locked) && locked==expected,Is.True);
                    Assert.That(tx.ParentUid,Is.EqualTo(domainGrid));
                    Assert.That(containers.TryGetContainingContainer(uid,out _),Is.False);
                }
            }
            Assert.That(originals,Has.Count.EqualTo(48));
            foreach(var rig in roster.Rods)
            {
                var fishing=SComp<FishingRodComponent>(rig);
                Assert.That(fishing.ExternalCycle,Is.True);
                Assert.That(fishing.FishingLure,Is.Null);
                Assert.That(fishing.PullLureActionEntity,Is.Null);
                Assert.That(technicalActions,Does.Contain(fishing.ThrowLureActionEntity!.Value));
                Assert.That(SComp<TransformComponent>(fishing.ThrowLureActionEntity.Value).ParentUid,Is.EqualTo(rig));
                Assert.That(SEntMan.HasComponent<FishingBaitSlotComponent>(rig),Is.False);
            }
            Assert.That(coldbootOnMap.IsSubsetOf(AllOnDomain()),Is.True);
        }
        void SetHeld(Runner r,EntityUid item)
        {
            var initial=originals[item];
            Assert.That(initial.State,Is.EqualTo(PrivateEmeraldClosedLeaseState.Available));
            Assert.That(lease.TryReadItem(item,out var actual),Is.True);
            var expected=initial with {State=PrivateEmeraldClosedLeaseState.Held,Owner=r.Avatar,Admission=r.Admission.Admission,Revision=initial.Revision+1};
            Assert.That(actual,Is.EqualTo(expected));
            Assert.That(hands.IsHolding(r.Avatar,item),Is.True);
            Assert.That(containers.GetContainer(initial.Holder,initial.Slot).Contains(item),Is.False);
            originals[item]=expected;
        }
        void SetReturned(Runner r,EntityUid item)
        {
            var initial=originals[item];
            Assert.That(initial.State,Is.EqualTo(PrivateEmeraldClosedLeaseState.Held));
            Assert.That(initial.Owner,Is.EqualTo(r.Avatar));
            var expected=initial with {State=PrivateEmeraldClosedLeaseState.Available,Owner=null,Admission=null,Revision=initial.Revision+1};
            Assert.That(lease.TryReadItem(item,out var actual) && actual==expected,Is.True);
            Assert.That(hands.IsHolding(r.Avatar,item),Is.False);
            Assert.That(containers.GetContainer(initial.Holder,initial.Slot).Contains(item),Is.True);
            originals[item]=expected;
        }
        void SetReleased(Runner r)
        {
            foreach(var item in new[]{r.Rod,r.Portion})
            {
                var initial=originals[item];
                var expected=initial with {State=PrivateEmeraldClosedLeaseState.ReleasedLocked,Owner=null,Admission=null,Revision=initial.Revision+1};
                Assert.That(lease.TryReadReleasedLockedItem(item,out var actual) && actual==expected,Is.True);
                originals[item]=expected;
            }
        }
        async Task<InteractionVerb[]> QueryVerbs(Runner r,EntityUid holder,EntityUid item)
        {
            NetEntity target=default, netItem=default;
            await Server.WaitAssertion(()=>
            {
                ActiveOwner(r);Assert.That(interactions.InRangeUnobstructed(r.Avatar,holder),Is.True);
                target=SEntMan.GetNetEntity(holder);netItem=SEntMan.GetNetEntity(item);
            });
            await Pump(4);
            var id=++requestId;
            VerbsResponseEvent? response=null;
            void Handler(VerbsResponseEvent value)
            {
                if(value.RequestId==id && value.Entity==target) response=value;
            }
            try
            {
                await r.Client.WaitPost(()=>
                {
                    var system=Entities(r).System<VerbSystem>();
                    system.OnVerbsResponse+=Handler;
                    _=system.GetVerbs(target,Entities(r).GetEntity(r.NetAvatar),[typeof(InteractionVerb)],out _,force:false,requestId:id);
                });
                var received=false;
                for(var i=0;i<50 && !received;i++)
                {
                    await Pump(2);
                    await r.Client.WaitAssertion(()=>received=response!=null);
                }
                Assert.That(received,Is.True);
                InteractionVerb[] offered=[];
                await r.Client.WaitAssertion(()=>
                {
                    Assert.That(response,Is.Not.Null);
                    offered=response!.Verbs!.OfType<InteractionVerb>().Where(v=>v.IconEntity==netItem &&
                        (v.Text.StartsWith("Take ",StringComparison.Ordinal) || v.Text.StartsWith("Return ",StringComparison.Ordinal))).ToArray();
                    Assert.That(offered.All(v=>!v.Disabled && !v.ClientExclusive && v.Act==null),Is.True);
                });
                return offered;
            }
            finally { await r.Client.WaitPost(()=>Entities(r).System<VerbSystem>().OnVerbsResponse-=Handler); }
        }
        async Task<InteractionVerb> Offered(Runner r,EntityUid holder,EntityUid item,bool take)
        {
            var offers=await QueryVerbs(r,holder,item);
            Assert.That(offers,Has.Length.EqualTo(1));
            var offer=offers.Single();
            Assert.That(offer.Text,Does.StartWith(take?"Take ":"Return "));
            Assert.That(offer.Text,Does.Contain($"[{r.Admission.Admission:N}:{originals[item].Revision}]"));
            return offer;
        }
        async Task SendVerb(Runner r,EntityUid holder,InteractionVerb offer)
        {
            NetEntity target=default;
            await Server.WaitAssertion(()=>target=SEntMan.GetNetEntity(holder));
            await r.Client.WaitPost(()=>Entities(r).System<VerbSystem>().ExecuteVerb(target,offer));
        }
        async Task Execute(Runner r,EntityUid holder,InteractionVerb offer)
        {
            await SendVerb(r,holder,offer);
            await Pump(10);
        }
        async Task Take(Runner r,EntityUid holder,EntityUid item)
        {
            await Execute(r,holder,await Offered(r,holder,item,true));
            await Server.WaitAssertion(()=>
            {
                ActiveOwner(r);SetHeld(r,item);
                if(roster.Portions.Contains(item))
                {
                    Assert.That(lease.TryReadPickupEffects(item,out var effects),Is.True);
                    Assert.That(effects,Has.Length.EqualTo(1));
                    var effect=effects.Single();
                    Assert.That(effect.Actor,Is.EqualTo(r.Avatar));
                    Assert.That(effect.Admission,Is.EqualTo(r.Admission.Admission));
                    Assert.That(effect.Generation,Is.EqualTo(r.Admission.Generation));
                    Assert.That(effect.Item,Is.EqualTo(item));
                    Assert.That(effect.TransferRevision+1,Is.EqualTo(originals[item].Revision));
                    Assert.That(DirectChildren(item),Is.EquivalentTo(new[]{effect.Uid}));
                    Mark($"actual native V6 recognized pickup sound actor={r.Avatar} original portion={item} Audio={effect.Uid} file={effect.File} remaining={effect.Remaining:F6}");
                }
                CheckOriginalStock();CheckNoReward();
            });
        }
        async Task Return(Runner r,EntityUid holder,EntityUid item)
        {
            await Execute(r,holder,await Offered(r,holder,item,false));
            await Server.WaitAssertion(()=>{ActiveOwner(r);SetReturned(r,item);CheckOriginalStock();CheckNoReward();});
        }
        HashSet<EntityUid> DirectChildren(EntityUid uid)
        {
            HashSet<EntityUid> result=[];
            using var children=SComp<TransformComponent>(uid).ChildEnumerator;
            while(children.MoveNext(out var child)) Assert.That(result.Add(child),Is.True);
            return result;
        }
        HashSet<EntityUid> OriginalRodChildren(EntityUid rod)
        {
            HashSet<EntityUid> expected=originals.Where(p=>p.Value.Holder==rod).Select(p=>p.Key).ToHashSet();
            Assert.That(expected,Has.Count.EqualTo(5));
            Assert.That(expected.Add(SComp<FishingRodComponent>(rod).ThrowLureActionEntity!.Value),Is.True);
            return expected;
        }
        async Task SettleHeldPickup(Runner r)
        {
            // Exact source GenericPickup longest file .550680s + native buffer1s.
            // No E2 release while any unrelated rod direct child remains.
            var bound=Pair.SecondsToTicks(1.550681f)+2;
            var done=false;
            for(var i=0;i<bound;i++)
            {
                await Server.WaitAssertion(()=>
                {
                    ActiveOwner(r);
                    Assert.That(lease.TryReadPickupEffects(r.Portion,out var effects),Is.True);
                    done=effects.Length==0 && DirectChildren(r.Portion).Count==0 && DirectChildren(r.Rod).SetEquals(OriginalRodChildren(r.Rod));
                    CheckOriginalStock();
                });
                if(done) break;
                await Pump(1);
            }
            Assert.That(done,Is.True,"Actual normal pickup audio must naturally expire before E2 exact departure hardware.");
        }
        async Task NegativeHeld(Runner r)
        {
            await EnsureActive(r,r.Rod);await TapBinding(r,ContentKeyFunctions.Drop);
            await Server.WaitAssertion(()=>
            {
                Assert.That(hands.IsHolding(r.Avatar,r.Rod),Is.True);
                Assert.That(containers.CanInsert(r.Rod,containers.GetContainer(westRack,"emerald-rod-1"),assumeEmpty:true),Is.False);
            });
            await EnsureActive(r,r.Portion);await TapBinding(r,ContentKeyFunctions.Drop);
            await Server.WaitAssertion(()=>
            {
                Assert.That(hands.IsHolding(r.Avatar,r.Portion),Is.True);
                Assert.That(containers.CanInsert(r.Portion,containers.GetContainer(r.Rod,"fishing-bait"),assumeEmpty:true),Is.False);
                CheckOriginalStock();CheckNoReward();
            });
        }
        void ArmDeparture(Runner r,BitrunningServerState state)
        {
            ActiveOwner(r);
            Assert.That(hands.EnumerateHeld(r.Avatar),Is.EquivalentTo(new[]{r.Rod,r.Portion}));
            Assert.That(DirectChildren(r.Rod),Is.EquivalentTo(OriginalRodChildren(r.Rod)));
            Assert.That(DirectChildren(r.Portion),Is.Empty);
            Assert.That(lease.TryReadPickupEffects(r.Portion,out var effects) && effects.Length==0,Is.True);
            foreach(var uid in new[]{r.Rod,r.Portion})
            {
                Assert.That(hands.IsHolding(r.Avatar,uid,out var hand) && hand!=null,Is.True);
                var source=containers.GetContainer(r.Avatar,hand!);
                var old=originals[uid];
                Assert.That(old.Owner,Is.EqualTo(r.Avatar));
                Assert.That(old.Admission,Is.EqualTo(r.Admission.Admission));
                probe.WatchItem(uid,new PrivateEmeraldE2ExpectedRemoval(r.Avatar,r.Body,r.Mind,r.Card,r.Pod,r.Session,r.Admission,old,source,state,server,domainMap,domainGrid));
            }
            probe.WatchBody(r.Body,r.Avatar,r.Mind,r.Card,r.Session,server,domainMap,domainGrid,state,[r.Rod,r.Portion]);
        }
        void AssertDeparture(Runner r,BitrunningServerState state)
        {
            var records=probe.Removals.Where(x=>x.Expected.Actor==r.Avatar).ToArray();
            Assert.That(records,Has.Length.EqualTo(2));
            Assert.That(records.Select(x=>x.Uid),Is.EquivalentTo(new[]{r.Rod,r.Portion}));
            foreach(var row in records)
            {
                Assert.That(row.Valid,Is.True,$"Actual native pre-deletion removal invalid: {row}");
                Assert.That(row.Snapshot.State,Is.EqualTo(state));
                Assert.That(row.Snapshot.Generation,Is.EqualTo(r.Admission.Generation));
                Assert.That(row.Snapshot.Admission,Is.EqualTo(r.Admission.Admission));
                Assert.That(row.Snapshot.HeldRevision,Is.EqualTo(row.Expected.Old.Revision));
                Assert.That(row.Snapshot.RetiredRevision,Is.EqualTo(row.Expected.Old.Revision+1));
                Mark($"actual native removal item={row.Uid} actor={r.Avatar} source={row.Expected.Source.ID} state={state} old={row.Snapshot.HeldRevision} retired={row.Snapshot.RetiredRevision}, physical ground before map deletion");
            }
            var returned=probe.Returns.Where(x=>x.Body==r.Body).ToArray();
            Assert.That(returned,Has.Length.EqualTo(1));
            var locked=returned.Single();
            Assert.That(locked.Valid,Is.True,$"Actual pre-delete body return observation invalid: {locked}");
            Assert.That(locked.State,Is.EqualTo(state));
            Assert.That(locked.Items.Select(x=>x.Item),Is.EquivalentTo(new[]{r.Rod,r.Portion}));
            foreach(var item in locked.Items)
            {
                var old=records.Single(x=>x.Uid==item.Item).Expected.Old;
                Assert.That(item,Is.EqualTo(old with {State=PrivateEmeraldClosedLeaseState.ReleasedLocked,Owner=null,Admission=null,Revision=old.Revision+1}));
            }
            Mark($"actual MindAdded original body={r.Body} card={r.Card} state={state} both exact ReleasedLocked UIDs live before ejection/map deletion");
        }
        async Task SettleLockedDrop(Runner r)
        {
            EntityUid audioUid=default;
            var max=0;
            await Server.WaitAssertion(()=>
            {
                var children=DirectChildren(r.Portion);
                Assert.That(children,Has.Count.EqualTo(1),"Real normal healthy native drop must emit its own distinct one-shot GenericDrop child.");
                audioUid=children.Single();
                var audio=SComp<AudioComponent>(audioUid);
                var tx=SComp<TransformComponent>(audioUid);
                var lifetime=SComp<TimedDespawnComponent>(audioUid);
                Assert.That(SComp<MetaDataComponent>(audioUid).EntityPrototype?.ID,Is.EqualTo("Audio"));
                Assert.That(SEntMan.GetComponents(audioUid).Select(c=>c.GetType().Name),Is.EquivalentTo(new[]{"AudioComponent","TimedDespawnComponent","MetaDataComponent","TransformComponent"}));
                var files=new Dictionary<string,int>(StringComparer.Ordinal)
                {
                    ["/Audio/_Goobstation/Items/handling/generic_drop1.ogg"]=19934,
                    ["/Audio/_Goobstation/Items/handling/generic_drop2.ogg"]=15818,
                    ["/Audio/_Goobstation/Items/handling/generic_drop3.ogg"]=14054,
                    ["/Audio/_Goobstation/Items/handling/generic_drop4.ogg"]=24285,
                    ["/Audio/_Goobstation/Items/handling/generic_drop5.ogg"]=19698,
                };
                Assert.That(files.ContainsKey(audio.FileName),Is.True);
                var source=SEntMan.System<SharedAudioSystem>().GetAudioLength(new ResolvedPathSpecifier(audio.FileName));
                Assert.That(source.TotalSeconds,Is.EqualTo(files[audio.FileName]/44100d).Within(.000001d));
                Assert.That(audio.Params,Is.EqualTo(AudioParams.Default.WithVolume(-7f)));
                Assert.That(audio.Params.Loop || audio.Global,Is.False);
                Assert.That(audio.ExcludedEntity,Is.EqualTo(r.Avatar));
                Assert.That(audio.SessionSpecific,Is.True);
                Assert.That(tx.ParentUid,Is.EqualTo(r.Portion));
                Assert.That(tx.Coordinates,Is.EqualTo(new EntityCoordinates(r.Portion,Vector2.Zero)));
                Assert.That(tx.MapUid,Is.EqualTo(domainMap));
                Assert.That(tx.GridUid,Is.EqualTo(domainGrid));
                Assert.That(tx.ChildCount,Is.Zero);
                Assert.That(containers.TryGetContainingContainer(audioUid,out _),Is.False);
                var full=(float)source.TotalSeconds+SharedAudioSystem.AudioDespawnBuffer;
                Assert.That(float.IsFinite(lifetime.Lifetime) && lifetime.Lifetime>0 && lifetime.Lifetime<=full,Is.True);
                max=Pair.SecondsToTicks(lifetime.Lifetime)+2;
                Assert.That(max,Is.LessThanOrEqualTo(Pair.SecondsToTicks(full)+2));
                Mark($"actual normal locked-only drop effect={audioUid} portion={r.Portion} source={audio.FileName}; never a PickupEffects permission");
                CheckOriginalStock();CheckNoReward();
            });
            for(var i=0;i<max;i++)
            {
                await Pump(1);
                var expired=false;
                await Server.WaitAssertion(()=>
                {
                    expired=SEntMan.Deleted(audioUid);
                    if(!expired) Assert.That(DirectChildren(r.Portion),Is.EquivalentTo(new[]{audioUid}));
                    CheckOriginalStock();CheckNoReward();
                });
                if(expired)break;
            }
            await Server.WaitAssertion(()=>
            {
                Assert.That(SEntMan.Deleted(audioUid),Is.True);
                Assert.That(DirectChildren(r.Portion),Is.Empty);
                CheckOriginalStock();CheckNoReward();
                Mark("actual locked-only original portion drop sound naturally expired; no child or permission remains");
            });
        }
        async Task MoveToBait(Runner r)
        {
            var pos=await Position(r);
            if(pos.X>7f) await WalkCells(r,[(6,29)]);
            await WalkCells(r,[(5,29),(5,28),(4,28),(3,28)]);
        }
        EntityCoordinates AtStation(int x,int y)=>new(grid,new Vector2(x+.5f,y+.5f));
        EntityUid[] HubDevices()=>[server,console,pod,otherPod,byteforge,gravityGenerator];
        float CheckHubPower()
        {
            Assert.That(apcs,Has.Count.EqualTo(24));
            Assert.That(cables,Has.Count.EqualTo(31));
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
        HashSet<EntityUid> FishOnMap(EntityUid where)
        {
            HashSet<EntityUid> result=[];
            var q=SEntMan.AllEntityQueryEnumerator<FishComponent,TransformComponent>();
            while(q.MoveNext(out var uid,out _,out var tx))
                if(tx.MapUid==where && !SEntMan.IsQueuedForDeletion(uid)) result.Add(uid);
            return result;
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
        uint AccountPoints(Runner? r=null)
        {
            var target=r?.Body??body;
            var id=r?.Card??card;
            Assert.That(accounts.GetPointComp(target)?.Owner,Is.EqualTo(id));
            return accounts.GetPointComp(target)!.Value.Comp?.Points ?? 0u;
        }
        void StationOwner(Runner? selected=null)
        {
            var r=selected??first;
            Assert.That(r.Session.AttachedEntity,Is.EqualTo(r.Body));
            Assert.That(mobState.IsAlive(r.Body),Is.True);
            Assert.That(minds.TryGetMind(r.Body,out var actualMind,out var live),Is.True);
            Assert.That(actualMind,Is.EqualTo(r.Mind));
            Assert.That(live!.OwnedEntity,Is.EqualTo(r.Body));
            Assert.That(live.CurrentEntity,Is.EqualTo(r.Body));
            Assert.That(live.IsVisitingEntity,Is.False);
            Assert.That(stations.GetOwningStation(r.Body),Is.EqualTo(station));
            Assert.That(SComp<TransformComponent>(r.Body).GridUid,Is.EqualTo(grid));
            Assert.That(SComp<TransformComponent>(r.Body).MapUid,Is.EqualTo(map));
            Assert.That(accounts.TryFindIdCard(r.Body)?.Owner,Is.EqualTo(r.Card));
            Assert.That(inventory.TryGetSlotEntity(r.Body,"id",out var worn) && worn==r.Card,Is.True);
            _=AccountPoints(r);
            CheckHubPower();
        }
        void ActiveOwner(Runner r)
        {
            Assert.That(r.Session.AttachedEntity,Is.EqualTo(r.Avatar));
            Assert.That(mobState.IsAlive(r.Avatar) && mobState.IsAlive(r.Body),Is.True);
            Assert.That(run.ActiveConnections,Does.Contain(r.Avatar));
            Assert.That(run.DomainMapUid,Is.EqualTo(domainMap));
            Assert.That(run.DomainGridUid,Is.EqualTo(domainGrid));
            var connection=SComp<AvatarConnectionComponent>(r.Avatar);
            Assert.That(connection.OriginalBody,Is.EqualTo(r.Body));
            Assert.That(connection.RunnerMind,Is.EqualTo(r.Mind));
            Assert.That(connection.Netpod,Is.EqualTo(r.Pod));
            Assert.That(connection.Server,Is.EqualTo(server));
            Assert.That(connection.Disconnecting,Is.False);
            Assert.That(containers.GetContainer(r.Pod,"netpod-body").ContainedEntities,Is.EquivalentTo(new[]{r.Body}));
            Assert.That(SComp<TransformComponent>(r.Avatar).GridUid,Is.EqualTo(domainGrid));
            Assert.That(SComp<TransformComponent>(r.Avatar).MapUid,Is.EqualTo(domainMap));
            Assert.That(SEntMan.System<SharedGravitySystem>().IsWeightless(r.Avatar),Is.False);
            Assert.That(minds.TryGetMind(r.Avatar,out var actualMind,out _) && actualMind==r.Mind,Is.True);
            Assert.That(lease.TryReadAdmission(r.Avatar,out var a),Is.True);
            Assert.That(a.Actor,Is.EqualTo(r.Avatar));
            Assert.That(a.Body,Is.EqualTo(r.Body));
            Assert.That(a.Mind,Is.EqualTo(r.Mind));
            Assert.That(a.Pod,Is.EqualTo(r.Pod));
            Assert.That(a.Server,Is.EqualTo(server));
            Assert.That(a.Map,Is.EqualTo(domainMap));
            Assert.That(a.Grid,Is.EqualTo(domainGrid));
            Assert.That(a.Admission,Is.Not.EqualTo(Guid.Empty));
            Assert.That(a.Generation,Is.EqualTo(originals[rod].Generation));
            Assert.That(lease.TryReadAdmission(r.Body,out _),Is.False);
            if(r.Admission.Admission!=Guid.Empty) Assert.That(a,Is.EqualTo(r.Admission));
            CheckHubPower();
            _=AccountPoints(r);
        }
        void AssertNoExitDoAfter(Runner r)
        {
            if(!SEntMan.TryGetComponent<DoAfterComponent>(r.Avatar,out var comp)) return;
            var pending=comp.DoAfters;
            Assert.That(pending.Values.Any(a=>!a.Completed && !a.Cancelled && a.Args.Event is BitrunningDisconnectAvatarDoAfterEvent),Is.False);
        }
        async Task CloseConsole(Runner r)
        {
            await r.Client.WaitPost(()=>
            {
                Assert.That(Entities(r).System<SharedUserInterfaceSystem>().TryGetOpenUi(Entities(r).GetEntity(netConsole),
                    QuantumConsoleUiKey.Key,out var panel),Is.True);
                panel!.Close();
            });
            await Pump(10);
            await Server.WaitAssertion(()=>Assert.That(ui.IsUiOpen(console,QuantumConsoleUiKey.Key,r.Body),Is.False));
        }
        async Task OpenConsole(Runner r)
        {
            await PressTarget(r,ContentKeyFunctions.ActivateItemInWorld,console);
            await Pump(20);
            await WaitClient(r,()=>Entities(r).TryGetEntity(netConsole,out var local) && Entities(r).System<SharedUserInterfaceSystem>().TryGetOpenUi(local.Value,QuantumConsoleUiKey.Key,out _),
                "actual real console BUI open");
            await Server.WaitAssertion(()=>{StationOwner(r);Assert.That(ui.IsUiOpen(console,QuantumConsoleUiKey.Key,r.Body),Is.True);});
        }
        async Task EnterPod(Runner r)
        {
            await Server.WaitAssertion(()=>
            {
                StationOwner(r);Assert.That(run.CurrentDomain,Is.Not.Null);
                Assert.That(interactions.InRangeUnobstructed(r.Body,r.Pod),Is.True);
                Assert.That(SComp<NetpodComponent>(r.Pod).Occupant,Is.Null);
            });
            float sx=0;
            await r.Client.WaitAssertion(()=>sx=Entities(r).System<DragDropSystem>().Deadzone+1f);
            NetEntity net=default;
            await Server.WaitAssertion(()=>net=SEntMan.GetNetEntity(r.Pod));
            await Key(r,EngineKeyFunctions.Use,BoundKeyState.Down,r.NetBody,new ScreenCoordinates(sx,0f,WindowId.Main));
            try { await Pump(3); }
            finally { await Key(r,EngineKeyFunctions.Use,BoundKeyState.Up,net,new ScreenCoordinates(0f,0f,WindowId.Main)); }
            for(var i=0;i<60 && r.Avatar==default;i++)
            {
                await Pump(8);
                await Server.WaitAssertion(()=>{if(r.Session.AttachedEntity is {} a && a!=r.Body) r.Avatar=a;});
            }
            Assert.That(r.Avatar.IsValid(),Is.True,"Actual native pod admission did not create an avatar; no fallback.");
            await Server.WaitAssertion(()=>
            {
                r.InDomain=true;r.NetAvatar=SEntMan.GetNetEntity(r.Avatar);
                Assert.That(lease.TryReadAdmission(r.Avatar,out r.Admission),Is.True);
                ActiveOwner(r);
                Assert.That(hands.EnumerateHeld(r.Avatar),Is.Empty);
                Mark($"ordinary real native pod admission actor={r.Avatar} body={r.Body} card={r.Card}");
            });
            await WaitClient(r,()=>Entities(r).TryGetEntity(r.NetAvatar,out var local) && r.Client.AttachedEntity==local,"actual new avatar client attached");
            bool mobile=false;
            for(var i=0;i<10 && !mobile;i++)
            {
                await Pump(Pair.SecondsToTicks(1));
                await Server.WaitAssertion(()=>mobile=SComp<InputMoverComponent>(r.Avatar).CanMove);
            }
            Assert.That(mobile,Is.True);
            CheckAt(await Position(r),7,29);
        }
        async Task ClickActualStop(Runner r)
        {
            string activeName=string.Empty;
            await Server.WaitAssertion(()=>
            {
                Assert.That(run.ActiveConnections,Is.EquivalentTo(new[]{first.Avatar}));
                ActiveOwner(first); StationOwner(r);
                activeName=SComp<MetaDataComponent>(first.Avatar).EntityName;
            });
            Button button=null!;
            IUserInterfaceManager uiManager=null!;
            ScreenCoordinates point=default;
            GUIBoundKeyEventArgs down=null!,up=null!;
            BaseButton.ButtonEventArgs? observedDown=null,observedUp=null,observedPressed=null;
            var downCount=0;var upCount=0;var pressedCount=0;
            void SawDown(BaseButton.ButtonEventArgs ev){downCount++;observedDown=ev;}
            void SawUp(BaseButton.ButtonEventArgs ev){upCount++;observedUp=ev;}
            void SawPressed(BaseButton.ButtonEventArgs ev){pressedCount++;observedPressed=ev;}
            await r.Client.WaitAssertion(()=>
            {
                var em=Entities(r);
                var bui=em.System<SharedUserInterfaceSystem>();
                Assert.That(bui.TryGetUiState<QuantumConsoleBoundUiState>(em.GetEntity(netConsole),QuantumConsoleUiKey.Key,out var state),Is.True);
                Assert.That(state!.Connected,Is.True);
                Assert.That(state.Server,Is.EqualTo(netServer));
                Assert.That(state.State,Is.EqualTo(BitrunningServerState.Running));
                Assert.That(state.CurrentDomain,Is.EqualTo(Domain));
                Assert.That(state.Occupants,Is.EqualTo(1));
                Assert.That(state.ConnectedPods,Is.EqualTo(2));
                Assert.That(state.ConnectedAvatars.Select(a=>a.Name),Is.EquivalentTo(new[]{activeName}));
                uiManager=r.Client.ResolveDependency<IUserInterfaceManager>();
                var window=uiManager.WindowRoot.Children.OfType<QuantumConsoleWindow>().Single(w=>w.IsOpen);
                button=Descendants(window).OfType<Button>().Single(b=>b.Name=="StopButton");
                Assert.That(button.VisibleInTree && !button.Disabled && button.PixelSize.X>0 && button.PixelSize.Y>0,Is.True);
                point=new ScreenCoordinates(button.GlobalPixelPosition+button.PixelSize/2,button.Window!.Id);
                Assert.That(uiManager.MouseGetControl(point),Is.SameAs(button));
                Assert.That(button.Mode,Is.EqualTo(BaseButton.ActionMode.Release));
                Assert.That(button.ToggleMode,Is.False);
                Assert.That(uiManager.ControlFocused,Is.Null);
                // Match the native UI manager's own coordinate conversion. The supported test
                // API dispatches the same control handlers, not an OS/global pointer route.
                var relative=point.Position/button.UIScale-button.GlobalPosition;
                var relativePixels=point.Position-button.GlobalPixelPosition;
                down=new GUIBoundKeyEventArgs(EngineKeyFunctions.UIClick,BoundKeyState.Down,point,true,relative,relativePixels);
                up=new GUIBoundKeyEventArgs(EngineKeyFunctions.UIClick,BoundKeyState.Up,point,true,relative,relativePixels);
                button.OnButtonDown+=SawDown;button.OnButtonUp+=SawUp;button.OnPressed+=SawPressed;
            });
            try
            {
                await r.Client.DoGuiEvent(button,down);
                await r.Client.WaitAssertion(()=>
                {
                    Assert.That(downCount,Is.EqualTo(1));
                    Assert.That(observedDown?.Button,Is.SameAs(button));
                    Assert.That(observedDown?.Event,Is.SameAs(down));
                    Assert.That(upCount,Is.Zero);
                    Assert.That(pressedCount,Is.Zero,"Release-mode Stop must not fire on key-down.");
                    Assert.That(uiManager.ControlFocused,Is.SameAs(button));
                    Assert.That(button.VisibleInTree && !button.Disabled,Is.True);
                    Assert.That(uiManager.MouseGetControl(point),Is.SameAs(button));
                });
                await r.Client.DoGuiEvent(button,up);
                await r.Client.WaitAssertion(()=>
                {
                    Assert.That(downCount,Is.EqualTo(1));
                    Assert.That(upCount,Is.EqualTo(1));
                    Assert.That(observedUp?.Button,Is.SameAs(button));
                    Assert.That(observedUp?.Event,Is.SameAs(up));
                    Assert.That(pressedCount,Is.EqualTo(1));
                    Assert.That(observedPressed?.Button,Is.SameAs(button));
                    Assert.That(observedPressed?.Event,Is.SameAs(up));
                    Assert.That(uiManager.ControlFocused,Is.Null,"Actual BaseButton release must clear native control focus, without forced test cleanup.");
                });
                await Server.WaitAssertion(()=>Mark("actual rendered Stop control center hit-test, supported GUI down/up and one normal OnPressed, focus released; no OS pointer claim"));
            }
            finally
            {
                await r.Client.WaitPost(()=>
                {
                    button.OnButtonDown-=SawDown;button.OnButtonUp-=SawUp;button.OnPressed-=SawPressed;
                });
            }
        }
        static IEnumerable<Control> Descendants(Control root)
        {
            foreach(var child in root.Children)
            {
                yield return child;
                foreach(var nested in Descendants(child)) yield return nested;
            }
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
        EntityUid DomainAt(string proto,float x,float y)=>DomainEntities(proto).Single(uid=>
            SComp<TransformComponent>(uid).Coordinates.EntityId==domainGrid &&
            Vector2.DistanceSquared(SComp<TransformComponent>(uid).Coordinates.Position,new Vector2(x,y))<.000001f);
        async Task TapBinding(Runner r,BoundKeyFunction key)
        {
            await Key(r,key,BoundKeyState.Down);
            try { await Pump(3); }
            finally { await Key(r,key,BoundKeyState.Up); }
            await Pump(3);
        }
        async Task EnsureActive(Runner r,EntityUid wanted)
        {
            bool active=false;
            await Server.WaitAssertion(()=>
            {
                Assert.That(hands.IsHolding(r.Avatar,wanted),Is.True);
                active=hands.TryGetActiveItem(r.Avatar,out var held) && held==wanted;
            });
            if(!active) await TapBinding(r,ContentKeyFunctions.SwapHands);
            await Server.WaitAssertion(()=>Assert.That(hands.TryGetActiveItem(r.Avatar,out var held) && held==wanted,Is.True));
        }
        async Task EnsureEmptyActive(Runner r)
        {
            var empty=false;
            await Server.WaitAssertion(()=>
            {
                Assert.That(hands.TryGetEmptyHand(r.Avatar,out _),Is.True);
                empty=hands.ActiveHandIsEmpty(r.Avatar);
            });
            if(!empty) await TapBinding(r,ContentKeyFunctions.SwapHands);
            await Server.WaitAssertion(()=>
            {
                Assert.That(hands.GetActiveHand(r.Avatar),Is.Not.Null);
                Assert.That(hands.ActiveHandIsEmpty(r.Avatar),Is.True);
            });
        }
        async Task WalkCells(Runner r,(int X,int Y)[] cells)
        {
            await Key(r,EngineKeyFunctions.Walk,BoundKeyState.Down);
            try
            {
                foreach(var c in cells)
                {
                    var from=await Position(r);
                    var goal=new Vector2(c.X+.5f,c.Y+.5f);
                    var dx=MathF.Abs(goal.X-from.X);var dy=MathF.Abs(goal.Y-from.Y);
                    Assert.That(dx<.22f || dy<.22f,Is.True,$"Non-cardinal native route {from} -> {goal}");
                    await WalkAxis(r,dx>dy?goal.X:goal.Y,dx>dy);
                    CheckAt(await Position(r),c.X,c.Y);
                }
            }
            finally { await Key(r,EngineKeyFunctions.Walk,BoundKeyState.Up); }
        }
        async Task Door(Runner r,EntityUid door,bool open)
        {
            await Server.WaitAssertion(()=>Assert.That(SComp<DoorComponent>(door).State,Is.EqualTo(open?DoorState.Closed:DoorState.Open)));
            await PressTarget(r,ContentKeyFunctions.ActivateItemInWorld,door);
            await Pump(Pair.SecondsToTicks(.8f));
            await Server.WaitAssertion(()=>
            {
                Assert.That(SComp<DoorComponent>(door).State,Is.EqualTo(open?DoorState.Open:DoorState.Closed));
                Assert.That(SComp<PhysicsComponent>(door).CanCollide,Is.EqualTo(!open));
            });
        }
        async Task ObserveVoluntaryExit(Runner r)
        {
            var exited=false;
            for(var i=0;i<Pair.SecondsToTicks(12) && !exited;i+=3)
            {
                await Pump(3);
                await Server.WaitAssertion(()=>exited=r.Session.AttachedEntity==r.Body);
            }
            await Server.WaitAssertion(()=>
            {
                Assert.That(exited,Is.True,"Actual original mapped exit must transfer body after ordinary DoAfter.");
                r.InDomain=false;
                StationOwner(r);
                Assert.That(SComp<NetpodComponent>(r.Pod).Occupant,Is.Null);
                Assert.That(containers.GetContainer(r.Pod,"netpod-body").ContainedEntities,Is.Empty);
                Assert.That(run.DomainMapUid,Is.EqualTo(domainMap));
                Assert.That(lease.TryReadAdmission(r.Avatar,out _),Is.False);
                Assert.That(SEntMan.HasComponent<ActorComponent>(r.Avatar),Is.False);
                Assert.That(SComp<AvatarConnectionComponent>(r.Avatar).Netpod,Is.Null);
                Assert.That(SComp<TransformComponent>(r.Avatar).MapUid,Is.EqualTo(domainMap));
                Mark("actual mapped voluntary exit returned same original body/card");
            });
        }
        async Task ReturnSecondToConsole(Runner r)
        {
            var movable=false;
            for(var i=0;i<12 && !movable;i++)
            {
                await Pump(Pair.SecondsToTicks(1));
                await Server.WaitAssertion(()=>movable=SComp<InputMoverComponent>(r.Body).CanMove);
            }
            Assert.That(movable,Is.True);
            await WaitClient(r,()=>Entities(r).TryGetEntity(r.NetBody,out var local) && r.Client.AttachedEntity==local,"actual returned second native body");
            var pos=await Position(r);
            Assert.That(pos.X,Is.EqualTo(.5f).Within(.22f));
            Assert.That(pos.Y,Is.InRange(.9f,3.9f));
            await Key(r,EngineKeyFunctions.Walk,BoundKeyState.Down);
            try
            {
                if(MathF.Abs(pos.Y-1.5f)>.13f) await WalkAxis(r,1.5f,false);
            }
            finally { await Key(r,EngineKeyFunctions.Walk,BoundKeyState.Up); }
            await WalkCells(r,[(1,1)]);
        }
        void Mark(string label)
        {
            Assert.That(SGameTiming.TimeScale, Is.EqualTo(1f));
            Stage($"{label}: round={ticker.RoundId} elapsed={ticker.RoundDuration().TotalSeconds:F2}s CurTime={SGameTiming.CurTime} tick={SGameTiming.CurTick} scale={SGameTiming.TimeScale} wall={clock.Elapsed.TotalSeconds:F2}s.");
        }
        void Stage(string observation)
        {
            lock(traceWriter)
            {
                Assert.That(++traceLines,Is.LessThanOrEqualTo(512),"Bounded closed Emerald E2 trace overflow.");
                var line=$"{DateTimeOffset.UtcNow:O} | {traceLines:D3} | {observation}";
                traceWriter.WriteLine(line);traceWriter.Flush();traceStream.Flush(flushToDisk:true);
                TestContext.Progress.WriteLine(line);TestContext.WriteLine(line);
            }
        }
        HashSet<EntityUid> DomainMaps()
        {
            HashSet<EntityUid> result=[];
            var query=SEntMan.AllEntityQueryEnumerator<BitrunningDomainRuntimeComponent>();
            while(query.MoveNext(out var uid,out _)) result.Add(uid);
            return result;
        }
        IEntityManager Entities(Runner r)=>r.Client.ResolveDependency<IEntityManager>();
        async Task Pump(int count)
        {
            if(!otherConnected)
            {
                await Pair.RunTicksSync(count);
                return;
            }
            for(var i=0;i<count;i++)
            {
                await Pair.RunTicksSync(1);
                await other.Client.WaitRunTicks(1);
                await other.Client.WaitIdleAsync();
            }
        }
        async Task PumpServerUntil(Func<bool> predicate,string reason)
        {
            for(var i=0;i<240;i++)
            {
                await Pump(2);
                var done=false;
                await Server.WaitPost(()=>done=predicate());
                if(done)return;
            }
            Assert.Fail(reason);
        }
        async Task WaitClient(Runner r,Func<bool> predicate,string reason)
        {
            for(var i=0;i<120;i++)
            {
                await Pump(2);
                var done=false;
                await r.Client.WaitPost(()=>done=predicate());
                if(done)return;
            }
            Assert.Fail(reason);
        }
        async Task Key(Runner r,BoundKeyFunction key,BoundKeyState state,NetEntity? target=null,ScreenCoordinates screen=default)
        {
            await r.Client.WaitPost(()=>
            {
                var em=Entities(r);
                var actor=em.GetEntity(r.NetControlled);
                var inputManager=r.Client.ResolveDependency<IInputManager>();
                var input=em.System<Robust.Client.GameObjects.InputSystem>();
                var cursor=target is {} net?em.GetEntity(net):EntityUid.Invalid;
                var coords=em.GetComponent<TransformComponent>(target is null?actor:cursor).Coordinates;
                var timing=r.Client.ResolveDependency<IClientGameTiming>();
                var message=new ClientFullInputCmdMessage(timing.CurTick,timing.TickFraction,inputManager.NetworkBindMap.KeyFunctionID(key))
                {State=state,Coordinates=coords,Uid=cursor,ScreenCoordinates=screen};
                input.HandleInputCommand(r.Client.Session,key,message);
            });
        }
        async Task PressTarget(Runner r,BoundKeyFunction key,EntityUid target)
        {
            NetEntity net=default;
            await Server.WaitAssertion(()=>
            {
                Assert.That(interactions.InRangeUnobstructed(r.Controlled,target),Is.True);
                net=SEntMan.GetNetEntity(target);
            });
            await WaitClient(r,()=>Entities(r).TryGetEntity(net,out _),"actual targeted world entity replicates");
            await Pump(3);
            await Key(r,key,BoundKeyState.Down,net);
            try { await Pump(3); }
            finally { await Key(r,key,BoundKeyState.Up,net); }
            await Pump(3);
        }
        async Task<Vector2> Position(Runner r)
        {
            Vector2 actual=default;
            await Server.WaitAssertion(()=>
            {
                Assert.That(r.Session.AttachedEntity,Is.EqualTo(r.Controlled));
                Assert.That(mobState.IsAlive(r.Controlled),Is.True);
                var tx=SComp<TransformComponent>(r.Controlled);
                Assert.That(tx.MapUid,Is.EqualTo(r.InDomain?domainMap:map));
                Assert.That(tx.Coordinates.EntityId,Is.EqualTo(r.InDomain?domainGrid:grid));
                Assert.That(SComp<InputMoverComponent>(r.Controlled).CanMove,Is.True);
                actual=tx.Coordinates.Position;
            });
            return actual;
        }
        static void CheckAt(Vector2 actual,int x,int y)
        {
            Assert.That(actual.X,Is.EqualTo(x+.5f).Within(.13f));
            Assert.That(actual.Y,Is.EqualTo(y+.5f).Within(.13f));
        }
        async Task WalkAxis(Runner r,float goal,bool horizontal)
        {
            var pos=await Position(r);
            var lateral=horizontal?pos.Y:pos.X;
            for(var attempt=0;attempt<64;attempt++)
            {
                pos=await Position(r);
                var delta=goal-(horizontal?pos.X:pos.Y);
                if(MathF.Abs(delta)<=.13f)
                {
                    Assert.That(horizontal?pos.Y:pos.X,Is.EqualTo(lateral).Within(.20f));
                    return;
                }
                BoundKeyFunction key=horizontal?(delta>0?EngineKeyFunctions.MoveRight:EngineKeyFunctions.MoveLeft):
                    (delta>0?EngineKeyFunctions.MoveUp:EngineKeyFunctions.MoveDown);
                await Key(r,key,BoundKeyState.Down);
                try { await Pump(MathF.Abs(delta)>.40f?5:1); }
                finally { await Key(r,key,BoundKeyState.Up); }
                await Pump(5);
            }
            Assert.Fail($"Native authored station walking did not reach coordinate {goal} (horizontal={horizontal}); last {pos}.");
        }
    }
}

// Distinct test-only directed observation pairs. No fake raised event, mutation of stock,
// native owner or map, no duplicate subscriptions to production stock/MindContainer.
[RegisterComponent, UnsavedComponent]
public sealed partial class PrivateEmeraldE2StockObservationComponent : Component;
[RegisterComponent, UnsavedComponent]
public sealed partial class PrivateEmeraldE2BodyObservationComponent : Component;
internal sealed record PrivateEmeraldE2ExpectedRemoval(EntityUid Actor,EntityUid Body,EntityUid Mind,EntityUid Card,EntityUid Pod,
    ICommonSession Session,PrivateEmeraldClosedLeaseAdmissionSnapshot Admission,PrivateEmeraldClosedLeaseItemSnapshot Old,
    BaseContainer Source,BitrunningServerState State,EntityUid Server,EntityUid Map,EntityUid Grid);
internal sealed record PrivateEmeraldE2RemovalObservation(EntityUid Uid,PrivateEmeraldE2ExpectedRemoval Expected,
    PrivateEmeraldClosedLeaseRetiringSnapshot Snapshot,bool Valid);
internal sealed record PrivateEmeraldE2BodyExpected(EntityUid Body,EntityUid Avatar,EntityUid Mind,EntityUid Card,
    ICommonSession Session,EntityUid Server,EntityUid Map,EntityUid Grid,BitrunningServerState State,EntityUid[] Items);
internal sealed record PrivateEmeraldE2ReturnObservation(EntityUid Body,BitrunningServerState State,
    PrivateEmeraldClosedLeaseItemSnapshot[] Items,bool Valid);

public sealed partial class PrivateEmeraldE2DepartureProbeSystem : EntitySystem
{
    private PrivateEmeraldClosedStockLeaseSystem _lease => EntityManager.System<PrivateEmeraldClosedStockLeaseSystem>();
    [Dependency] private SharedContainerSystem _containers=default!;
    [Dependency] private SharedHandsSystem _hands=default!;
    private BitrunningPointsSystem _accounts => EntityManager.System<BitrunningPointsSystem>();
    private readonly Dictionary<EntityUid,PrivateEmeraldE2ExpectedRemoval> _items=new();
    private readonly Dictionary<EntityUid,PrivateEmeraldE2BodyExpected> _bodies=new();
    internal readonly List<PrivateEmeraldE2RemovalObservation> Removals=[];
    internal readonly List<PrivateEmeraldE2ReturnObservation> Returns=[];

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PrivateEmeraldE2StockObservationComponent,EntGotRemovedFromContainerMessage>(OnRemoved);
        SubscribeLocalEvent<PrivateEmeraldE2BodyObservationComponent,MindAddedMessage>(OnMindAdded);
    }

    internal void WatchItem(EntityUid uid,PrivateEmeraldE2ExpectedRemoval expected)
    {
        Assert.That(_items.TryAdd(uid,expected),Is.True);
        AddComp<PrivateEmeraldE2StockObservationComponent>(uid);
    }

    internal void WatchBody(EntityUid body,EntityUid avatar,EntityUid mind,EntityUid card,ICommonSession session,
        EntityUid server,EntityUid map,EntityUid grid,BitrunningServerState state,EntityUid[] items)
    {
        Assert.That(_bodies.TryAdd(body,new(body,avatar,mind,card,session,server,map,grid,state,items.ToArray())),Is.True);
        AddComp<PrivateEmeraldE2BodyObservationComponent>(body);
    }

    private void OnRemoved(Entity<PrivateEmeraldE2StockObservationComponent> ent,ref EntGotRemovedFromContainerMessage args)
    {
        if(!_items.TryGetValue(ent.Owner,out var expected) || !ReferenceEquals(args.Container,expected.Source))
            return;
        // Only armed exact old native source during actual healthy departure. This still records a
        // failed/invalid snapshot as false; ordinary unrelated return and later map deletion do not pass.
        var uid=ent.Owner;
        var valid=_lease.TryReadRetiringHand(uid,out var snapshot) &&
            snapshot.Actor==expected.Actor && snapshot.Body==expected.Body && snapshot.Mind==expected.Mind &&
            snapshot.Pod==expected.Pod && snapshot.Item==uid && snapshot.Hand==expected.Source.ID &&
            snapshot.Generation==expected.Admission.Generation && snapshot.Admission==expected.Admission.Admission &&
            snapshot.State==expected.State && snapshot.HeldRevision==expected.Old.Revision &&
            snapshot.RetiredRevision==expected.Old.Revision+1 &&
            expected.Session.AttachedEntity==expected.Actor &&
            TryComp<ActorComponent>(expected.Actor,out var actor) && ReferenceEquals(actor.PlayerSession,expected.Session) &&
            TryComp<AvatarConnectionComponent>(expected.Actor,out var connection) && connection.Disconnecting &&
            connection.Server==expected.Server && connection.OriginalBody==expected.Body && connection.RunnerMind==expected.Mind &&
            connection.Netpod==expected.Pod && TryComp<QuantumServerComponent>(expected.Server,out var run) &&
            run.State==expected.State && run.DomainMapUid==expected.Map && run.DomainGridUid==expected.Grid &&
            !expected.Source.Contains(uid) && expected.Source.ContainedEntities.Count==0 && !_hands.IsHolding(expected.Actor,uid) &&
            Transform(uid).ParentUid==expected.Grid && Transform(uid).MapUid==expected.Map && Transform(uid).GridUid==expected.Grid &&
            !_containers.TryGetContainingContainer(uid,out _) && !EntityManager.Deleted(uid);
        Removals.Add(new(uid,expected,snapshot,valid));
    }

    private void OnMindAdded(Entity<PrivateEmeraldE2BodyObservationComponent> ent,ref MindAddedMessage args)
    {
        if(!_bodies.TryGetValue(ent.Owner,out var expected) || args.TransferEntity!=expected.Avatar)
            return;
        var observed=new List<PrivateEmeraldClosedLeaseItemSnapshot>();
        var valid=args.Mind.Owner==expected.Mind && args.Mind.Comp.OwnedEntity==expected.Body &&
            expected.Session.AttachedEntity==expected.Body &&
            TryComp<ActorComponent>(expected.Body,out var actor) && ReferenceEquals(actor.PlayerSession,expected.Session) &&
            !HasComp<ActorComponent>(expected.Avatar) && _accounts.GetPointComp(expected.Body)?.Owner==expected.Card &&
            _accounts.TryFindIdCard(expected.Body)?.Owner==expected.Card &&
            TryComp<AvatarConnectionComponent>(expected.Avatar,out var connection) && connection.Disconnecting && connection.Netpod==null &&
            connection.Server==expected.Server && connection.OriginalBody==expected.Body && connection.RunnerMind==expected.Mind &&
            TryComp<QuantumServerComponent>(expected.Server,out var run) && run.State==expected.State &&
            run.DomainMapUid==expected.Map && run.DomainGridUid==expected.Grid && !EntityManager.Deleted(expected.Map) &&
            !_lease.TryReadAdmission(expected.Avatar,out _) && _hands.EnumerateHeld(expected.Avatar).Count()==0;
        foreach(var uid in expected.Items)
        {
            if(!_lease.TryReadReleasedLockedItem(uid,out var item) || item.State!=PrivateEmeraldClosedLeaseState.ReleasedLocked ||
                item.Owner!=null || item.Admission!=null || Transform(uid).ParentUid!=expected.Grid ||
                Transform(uid).MapUid!=expected.Map || _containers.TryGetContainingContainer(uid,out _))
                valid=false;
            else observed.Add(item);
        }
        Returns.Add(new(expected.Body,expected.State,observed.ToArray(),valid));
    }
}
