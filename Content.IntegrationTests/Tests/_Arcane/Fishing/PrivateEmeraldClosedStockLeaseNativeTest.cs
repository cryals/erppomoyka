#nullable enable
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Content.Arcane.Common.Bitrunning.Components;
using Content.Arcane.Server.Bitrunning.Components;
using Content.Arcane.Server.Bitrunning.Systems;
using Content.Arcane.Server.Fishing;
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
using Robust.Client.UserInterface;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Components;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.ContentPack;
using Robust.Shared.EntitySerialization.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Input;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Spawners;
using Robust.Shared.Utility;
using Robust.UnitTesting.Pool;
using YamlDotNet.RepresentationModel;

namespace Content.IntegrationTests.Tests._Arcane.Fishing;

/// <summary>Private E1 controlled finite-powered station, actual zero-objective closed V5 native
/// coldboot, actual fresh native pod admission and original holder take/return. No cast, fishing
/// authority, public map, payout, export, two-runner isolation, or held-exit proof.</summary>
[NonParallelizable]
public sealed class PrivateEmeraldClosedStockLeaseNativeTest : GameTest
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

    [Test]
    public async Task OriginalClosedV5StockNativeOwnerTakesReturnsAndStaleVerbDenied()
    {
        var tracePath = Path.Combine(TestContext.CurrentContext.WorkDirectory,
            $"fishing-emerald-closed-v5-lease-e1-{Environment.ProcessId}-{Guid.NewGuid():N}.trace.log");
        using var traceStream = new FileStream(tracePath,FileMode.CreateNew,FileAccess.Write,FileShare.Read);
        using var traceWriter = new StreamWriter(traceStream,new UTF8Encoding(false),1024,leaveOpen:true);
        var traceLines = 0;
        Stage("controlled Emerald E1 method entered; no result yet");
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
        var clock = Stopwatch.StartNew();
        var owner = ServerSession!;
        EntityUid body = default, mind = default, card = default, station = default, grid = default, map = default;
        EntityUid console = default, server = default, byteforge = default, pod = default, gravityGenerator = default;
        EntityUid controlled = default, movementGrid = default, movementMap = default;
        EntityUid currentAvatar = default, domainMap = default, domainGrid = default, eastRack = default, westRack = default, baitBox = default;
        EntityUid rod = default, portion = default, divider = default;
        NetEntity netBody = default, netConsole = default, netServer = default, netControlled = default;
        List<EntityUid> apcs = [], cables = [];
        HashSet<EntityUid> stationCrates = [], technicalActions = [], coldbootOnMap = [];
        HashSet<EntityUid> capturedColdboot = [], bootTransientSounds = [];
        var bootSoundSettleTicks = 0;
        TimeSpan bootStartTime = default;
        Dictionary<EntityUid, PrivateEmeraldClosedLeaseItemSnapshot> originals = new();
        QuantumServerComponent run = null!;
        PrivateEmeraldClosedLeaseAdmissionSnapshot admission = default;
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
                station=stations.InitializeNewStation(new StationConfig
                {
                    StationPrototype="TestStation", StationComponentOverrides=new(),
                }, [grid], "Controlled closed Emerald E1 QA");
                Assert.That(stations.GetLargestGrid(station),Is.EqualTo(grid));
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
                var created=minds.CreateMind(owner.UserId,"Controlled closed Emerald E1");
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
            // Real client console request, not direct TryColdBoot.
            await Client.WaitPost(()=>CEntMan.System<SharedUserInterfaceSystem>().ClientSendUiMessage(
                CEntMan.GetEntity(netConsole),QuantumConsoleUiKey.Key,new QuantumConsoleLoadDomainMessage(Domain)));
            await Pair.RunTicksSync(20);
            await Pair.RunUntilSynced();
            await Server.WaitAssertion(()=>
            {
                StationOwner();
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
                await Pair.RunTicksSync(1);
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
                foreach(var rig in roster.Rods)
                    Assert.That(technicalActions.Add(SComp<FishingRodComponent>(rig).ThrowLureActionEntity!.Value),Is.True);
                Assert.That(technicalActions,Has.Count.EqualTo(6));
                Assert.That(coldbootOnMap.IsSupersetOf(originals.Keys.Concat(technicalActions)),Is.True);
                CheckOriginalStock();CheckNoReward();
                Mark($"native Quantum closed V5 coldboot: all1006 actual originals, 48 exact stock and six technical actions, selected native east rod={rod} and bait={portion}, no actors");
            });
            await CloseConsole();
            await WalkCells([(2,1),(3,1)]);
            await EnterPod(7,29);
            await Server.WaitAssertion(()=>
            {
                ActiveOwner();
                Assert.That(lease.TryReadAdmission(currentAvatar,out admission),Is.True);
                Assert.That(admission.Actor,Is.EqualTo(currentAvatar));
                Assert.That(admission.Body,Is.EqualTo(body));
                Assert.That(admission.Mind,Is.EqualTo(mind));
                Assert.That(admission.Pod,Is.EqualTo(pod));
                Assert.That(admission.Server,Is.EqualTo(server));
                Assert.That(admission.Map,Is.EqualTo(domainMap));
                Assert.That(admission.Grid,Is.EqualTo(domainGrid));
                Assert.That(admission.Admission,Is.Not.EqualTo(Guid.Empty));
                Assert.That(admission.Generation,Is.EqualTo(originals[rod].Generation));
                Assert.That(lease.TryReadAdmission(body,out _),Is.False);
                Assert.That(coldbootOnMap.IsSubsetOf(AllOnDomain()),Is.True);
                CheckOriginalStock();CheckNoReward();
                Mark($"exact real owner admission actor={currentAvatar} original body={body} mind={mind} pod={pod} account={owner.UserId}");
            });
            await TakeReturn(eastRack,rod,containersForForeignRod: true);
            // Dry aisle avoids the original chair at (4,29). The original bait holder remains in (3,27).
            await WalkCells([(6,29),(5,29),(5,28),(4,28),(3,28)]);
            await TakeReturn(baitBox,portion,containersForForeignRod: false);
            await WalkCells([(4,28),(5,28),(5,29),(5,30)]);
            await Server.WaitAssertion(()=>
            {
                ActiveOwner();
                Assert.That(hands.EnumerateHeld(currentAvatar),Is.Empty);
                Assert.That(roster.Rods.All(uid=>originals[uid].State==PrivateEmeraldClosedLeaseState.Available),Is.True);
                Assert.That(roster.Portions.All(uid=>originals[uid].State==PrivateEmeraldClosedLeaseState.Available),Is.True);
                CheckOriginalStock();CheckNoReward();
            });
            await Door(divider,true);
            await WalkCells([(5,31),(5,32)]);
            await Door(divider,false);
            await WalkCells([(5,33),(5,34)]);
            await ObserveVoluntaryExit();
            await Server.WaitAssertion(()=>
            {
                Assert.That(lease.TryReadAdmission(currentAvatar,out _),Is.False);
                Assert.That(coldbootOnMap.IsSubsetOf(AllOnDomain()),Is.True);
                CheckOriginalStock();CheckNoReward();
                Mark("normal native mapped exit revoked exact admission after all stock returned; same original station body/card, no export");
            });
            await ReturnToConsole();
            await OpenConsole();
            await Client.WaitPost(()=>CEntMan.System<SharedUserInterfaceSystem>().ClientSendUiMessage(
                CEntMan.GetEntity(netConsole),QuantumConsoleUiKey.Key,new QuantumConsoleStopDomainMessage()));
            await Pair.RunTicksSync(20);
            await Pair.RunUntilSynced();
            await Server.WaitAssertion(()=>
            {
                StationOwner();
                Assert.That(run.State,Is.EqualTo(BitrunningServerState.CoolingDown));
                Assert.That(run.CurrentDomain,Is.Null);
                Assert.That(run.DomainMapUid,Is.Null);
                Assert.That(DomainMaps(),Is.Empty);
                Assert.That(SEntMan.Deleted(domainMap),Is.True);
                Assert.That(coldbootOnMap.All(SEntMan.Deleted),Is.True);
                Assert.That(originals.Keys.Concat(technicalActions).All(SEntMan.Deleted),Is.True);
                CheckNoReward();
                Assert.That(CheckHubPower(),Is.LessThan(startingCharge));
                Mark("normal real Stop deleted exact 1006 original map entities, all stock/action identities; zero server/NP, no fish or cache");
            });
        }
        finally
        {
            await Client.WaitPost(()=>Client.ResolveDependency<IInputManager>().ReleaseAllKeys());
            Stage("standard controlled teardown requested (not success marker)");
            if(ticker.RunLevel==GameRunLevel.InRound)
                await Server.WaitPost(()=>ticker.RestartRound());
            Stage("standard teardown returned");
            TestContext.AddTestAttachment(tracePath,"Flushed closed Emerald E1 native owner lease observations");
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
        void CheckNoReward()
        {
            Assert.That(run.Points,Is.Zero);
            Assert.That(AccountPoints(),Is.Zero);
            Assert.That(run.ObjectivePoints,Is.Zero);
            Assert.That(run.ObjectiveCompleted,Is.False);
            Assert.That(run.CompletionLootDelivered,Is.False);
            Assert.That(FishOnMap(map),Is.Empty);
            Assert.That(FishOnMap(domainMap),Is.Empty);
            Assert.That(DomainEntities("BitrunningObjectiveCacheStructure"),Is.Empty);
            Assert.That(StationRewardCrates(),Is.EquivalentTo(stationCrates));
            Assert.That(SComp<ByteforgeComponent>(byteforge).VisualPulseSerial,Is.EqualTo(pulseBefore));
        }
        void CheckOriginalStock()
        {
            foreach(var (uid,expected) in originals)
            {
                Assert.That(lease.TryReadItem(uid,out var actual),Is.True);
                Assert.That(actual,Is.EqualTo(expected));
                var t=SComp<TransformComponent>(uid);
                Assert.That(t.MapUid,Is.EqualTo(domainMap));
                Assert.That(t.GridUid,Is.EqualTo(domainGrid));
                if(expected.State==PrivateEmeraldClosedLeaseState.Available)
                {
                    var original=containers.GetContainer(expected.Holder,expected.Slot);
                    Assert.That(original.Contains(uid),Is.True);
                    Assert.That(t.ParentUid,Is.EqualTo(expected.Holder));
                    Assert.That(containers.TryGetContainingContainer(uid,out var actualContainer),Is.True);
                    Assert.That(actualContainer,Is.SameAs(original));
                }
                else
                {
                    Assert.That(expected.State,Is.EqualTo(PrivateEmeraldClosedLeaseState.Held));
                    Assert.That(expected.Owner,Is.EqualTo(currentAvatar));
                    Assert.That(expected.Admission,Is.EqualTo(admission.Admission));
                    Assert.That(hands.IsHolding(currentAvatar,uid),Is.True);
                }
            }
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
        }
        async Task<InteractionVerb> Offered(EntityUid holder,EntityUid item,bool take)
        {
            NetEntity target=default, netItem=default;
            await Server.WaitAssertion(()=>
            {
                ActiveOwner();
                Assert.That(interactions.InRangeUnobstructed(currentAvatar,holder),Is.True);
                target=SEntMan.GetNetEntity(holder);netItem=SEntMan.GetNetEntity(item);
            });
            await Pair.RunUntilSynced();
            var id=++requestId;
            VerbsResponseEvent? response=null;
            void Handler(VerbsResponseEvent value)
            {
                if(value.RequestId==id && value.Entity==target) response=value;
            }
            try
            {
                await Client.WaitPost(()=>
                {
                    var system=CEntMan.System<VerbSystem>();
                    system.OnVerbsResponse+=Handler;
                    _=system.GetVerbs(target,CEntMan.GetEntity(netControlled),[typeof(InteractionVerb)],out _,force:false,requestId:id);
                });
                var received=false;
                for(var i=0;i<50 && !received;i++)
                {
                    await Pair.RunTicksSync(2);
                    await Client.WaitAssertion(()=>received=response!=null);
                }
                Assert.That(received,Is.True);
                InteractionVerb offered=null!;
                await Client.WaitAssertion(()=>
                {
                    Assert.That(response,Is.Not.Null);
                    offered=response!.Verbs!.OfType<InteractionVerb>().Single(v=>v.IconEntity==netItem && v.Text.StartsWith(take?"Take ":"Return ",StringComparison.Ordinal));
                    Assert.That(offered.Disabled || offered.ClientExclusive,Is.False);
                    Assert.That(offered.Act,Is.Null);
                });
                return offered;
            }
            finally { await Client.WaitPost(()=>CEntMan.System<VerbSystem>().OnVerbsResponse-=Handler); }
        }
        async Task Execute(EntityUid holder,InteractionVerb offered)
        {
            NetEntity target=default;
            await Server.WaitAssertion(()=>target=SEntMan.GetNetEntity(holder));
            await Client.WaitPost(()=>CEntMan.System<VerbSystem>().ExecuteVerb(target,offered));
            await Pair.RunTicksSync(8);
            await Pair.RunUntilSynced();
        }
        HashSet<EntityUid> LivePortionChildren(EntityUid item)
        {
            HashSet<EntityUid> result=[];
            using var children=SComp<TransformComponent>(item).ChildEnumerator;
            while(children.MoveNext(out var child))
                Assert.That(result.Add(child),Is.True);
            return result;
        }
        PrivateEmeraldClosedLeasePickupEffectSnapshot ObserveActualPortionSound(EntityUid item,EntityUid holder,
            PrivateEmeraldClosedLeaseItemSnapshot initial,TimeSpan earliest)
        {
            var children=LivePortionChildren(item);
            // Always retain the actual child metadata before asserting the recognized live witness.
            foreach(var uid in children)
            {
                var meta=SComp<MetaDataComponent>(uid);
                var tx=SComp<TransformComponent>(uid);
                var audio=SEntMan.TryGetComponent<AudioComponent>(uid,out var a)?a:null;
                var timed=SEntMan.TryGetComponent<TimedDespawnComponent>(uid,out var d)?d:null;
                Mark($"actual native portion={item} child={uid} proto={meta.EntityPrototype?.ID} parent={tx.ParentUid} local={tx.Coordinates} map={tx.MapUid} grid={tx.GridUid} flags={meta.Flags} parts={string.Join(',',SEntMan.GetComponents(uid).Select(c=>c.GetType().Name))} path={audio?.FileName} actorExclusion={audio?.ExcludedEntity} audioStart={audio?.AudioStart} remaining={timed?.Lifetime} volume={audio?.Params.Volume}");
            }
            Assert.That(children,Has.Count.EqualTo(1),"This real ordinary pickup must produce exactly one actual native child, not a silent fixture.");
            Assert.That(lease.TryReadPickupEffects(item,out var effects),Is.True);
            Assert.That(effects,Has.Length.EqualTo(1));
            var e=effects.Single();
            Assert.That(children,Is.EquivalentTo(new[]{e.Uid}));
            Assert.That(e.Generation,Is.EqualTo(initial.Generation));
            Assert.That(e.Admission,Is.EqualTo(admission.Admission));
            Assert.That(e.TransferRevision,Is.EqualTo(initial.Revision));
            Assert.That(e.Item,Is.EqualTo(item));
            Assert.That(e.Actor,Is.EqualTo(currentAvatar));
            Assert.That(e.Holder,Is.EqualTo(holder));
            Assert.That(e.Slot,Is.EqualTo(initial.Slot));
            Assert.That(hands.IsHolding(currentAvatar,item,out var actualHand) && e.Hand==actualHand,Is.True);
            Assert.That(e.Started,Is.GreaterThanOrEqualTo(earliest).And.LessThanOrEqualTo(SGameTiming.CurTime));
            var allowedFiles=new Dictionary<string,int>(StringComparer.Ordinal)
            {
                ["/Audio/_Goobstation/Items/handling/generic_pickup1.ogg"]=14054,
                ["/Audio/_Goobstation/Items/handling/generic_pickup2.ogg"]=24285,
                ["/Audio/_Goobstation/Items/handling/generic_pickup3.ogg"]=19698,
            };
            Assert.That(allowedFiles.ContainsKey(e.File),Is.True);
            var emitter=SComp<EmitSoundOnPickupComponent>(item);
            Assert.That(emitter.Positional,Is.False);
            Assert.That(emitter.Sound,Is.TypeOf<SoundCollectionSpecifier>());
            var source=(SoundCollectionSpecifier)emitter.Sound!;
            Assert.That(source.Collection?.Id,Is.EqualTo("GenericPickup"));
            Assert.That(source.Params,Is.EqualTo(AudioParams.Default.WithVolume(-7f)));
            Assert.That(e.Params,Is.EqualTo(source.Params));
            var childMeta=SComp<MetaDataComponent>(e.Uid);
            var childTx=SComp<TransformComponent>(e.Uid);
            var childAudio=SComp<AudioComponent>(e.Uid);
            var childDespawn=SComp<TimedDespawnComponent>(e.Uid);
            Assert.That(childMeta.EntityPrototype?.ID,Is.EqualTo("Audio"));
            Assert.That(childMeta.EntityName,Is.EqualTo($"Audio ({e.File})"));
            Assert.That(childMeta.Flags,Is.EqualTo(MetaDataFlags.SessionSpecific));
            Assert.That(childMeta.EntityPaused,Is.False);
            Assert.That(SEntMan.GetComponents(e.Uid).Select(c=>c.GetType().Name),Is.EquivalentTo(new[]{"MetaDataComponent","TransformComponent","AudioComponent","TimedDespawnComponent"}));
            Assert.That(childTx.ParentUid,Is.EqualTo(item));
            Assert.That(childTx.Coordinates,Is.EqualTo(new EntityCoordinates(item,Vector2.Zero)));
            Assert.That(childTx.MapUid,Is.EqualTo(domainMap));
            Assert.That(childTx.GridUid,Is.EqualTo(domainGrid));
            Assert.That(childTx.LocalRotation.Theta,Is.Zero);
            Assert.That(childTx.Anchored || childTx.ChildCount!=0,Is.False);
            Assert.That(containers.TryGetContainingContainer(e.Uid,out _),Is.False);
            Assert.That(childAudio.ExcludedEntity,Is.EqualTo(currentAvatar));
            Assert.That(childAudio.IncludedEntities,Is.Null);
            Assert.That(childAudio.SessionSpecific,Is.True);
            Assert.That(childAudio.Global || childAudio.Params.Loop,Is.False);
            Assert.That(childAudio.FileName,Is.EqualTo(e.File));
            Assert.That(childAudio.Params,Is.EqualTo(e.Params));
            Assert.That(childAudio.AudioStart,Is.EqualTo(e.Started));
            Assert.That(childAudio.PauseTime,Is.Null);
            Assert.That(childAudio.Auxiliary,Is.Null);
            var length=SEntMan.System<SharedAudioSystem>().GetAudioLength(new ResolvedPathSpecifier(e.File));
            Assert.That(length.TotalSeconds,Is.EqualTo(allowedFiles[e.File]/44100d).Within(.000001d));
            Assert.That(e.FullLifetime,Is.EqualTo((float)length.TotalSeconds+SharedAudioSystem.AudioDespawnBuffer));
            Assert.That(e.Remaining,Is.EqualTo(childDespawn.Lifetime));
            Assert.That(float.IsFinite(e.Remaining) && e.Remaining>0f && e.Remaining<=e.FullLifetime,Is.True);
            Mark($"exact normal authorized original portion pickup produced registered native Audio={e.Uid} item={item} actor={e.Actor} admission={e.Admission} generation={e.Generation} revision={e.TransferRevision} source={e.File} started={e.Started} remaining={e.Remaining:F6}s full={e.FullLifetime:F6}s volume={e.Params.Volume}");
            return e;
        }
        float OriginalPortionSoundStillExact(EntityUid item,PrivateEmeraldClosedLeasePickupEffectSnapshot original)
        {
            Assert.That(lease.TryReadPickupEffects(item,out var effects),Is.True);
            Assert.That(effects,Has.Length.EqualTo(1));
            var current=effects.Single();
            Assert.That(current with {Remaining=original.Remaining},Is.EqualTo(original));
            Assert.That(LivePortionChildren(item),Is.EquivalentTo(new[]{original.Uid}));
            Assert.That(SEntMan.Deleted(original.Uid),Is.False);
            Assert.That(SComp<TransformComponent>(original.Uid).ParentUid,Is.EqualTo(item));
            Assert.That(float.IsFinite(current.Remaining) && current.Remaining>0f && current.Remaining<=original.Remaining,Is.True);
            return current.Remaining;
        }
        async Task SettleReturnedPortionSound(EntityUid item,PrivateEmeraldClosedLeasePickupEffectSnapshot original)
        {
            var bound=0;
            await Server.WaitAssertion(()=>
            {
                ActiveOwner();
                var remaining=OriginalPortionSoundStillExact(item,original);
                bound=Pair.SecondsToTicks(remaining)+2;
                Assert.That(bound,Is.GreaterThan(0).And.LessThanOrEqualTo(Pair.SecondsToTicks(original.FullLifetime)+2));
            });
            for(var step=0;step<bound;step++)
            {
                await Pair.RunTicksSync(1);
                var expired=false;
                await Server.WaitAssertion(()=>
                {
                    ActiveOwner();
                    Assert.That(SGameTiming.TimeScale,Is.EqualTo(1f));
                    expired=SEntMan.Deleted(original.Uid);
                    if(!expired) _=OriginalPortionSoundStillExact(item,original);
                    CheckOriginalStock();CheckNoReward();
                });
                if(expired) break;
            }
            // Immediate bounded native result; never allow unchecked RunUntilSynced ticks to extend it.
            await Server.WaitAssertion(()=>
            {
                ActiveOwner();
                Assert.That(SEntMan.Deleted(original.Uid),Is.True);
                Assert.That(LivePortionChildren(item),Is.Empty);
                Assert.That(lease.TryReadPickupEffects(item,out var remainingEffects),Is.True);
                Assert.That(remainingEffects,Is.Empty);
                Assert.That(lease.TryReadItem(item,out var unchanged),Is.True);
                Assert.That(unchanged,Is.EqualTo(originals[item]));
                CheckOriginalStock();CheckNoReward();
                Mark($"native original portion Audio={original.Uid} naturally deleted, no replacement or unknown child, exact original returned portion={item} unchanged after bounded ordinary ticks");
            });
        }
        async Task TakeReturn(EntityUid holder,EntityUid item,bool containersForForeignRod)
        {
            var initial=originals[item];
            Assert.That(initial.Holder,Is.EqualTo(holder));
            await Server.WaitAssertion(()=>
            {
                ActiveOwner();
                // Negative native guard diagnostic only: a raw pickup without an owner operation lease is denied.
                Assert.That(hands.TryPickup(currentAvatar,item,animate:false),Is.False);
                CheckOriginalStock();
            });
            var stale=await Offered(holder,item,true);
            TimeSpan earliest=default;
            PrivateEmeraldClosedLeasePickupEffectSnapshot? pickupEffect=null;
            if(!containersForForeignRod)
                await Server.WaitAssertion(()=>
                {
                    Assert.That(LivePortionChildren(item),Is.Empty);
                    Assert.That(lease.TryReadPickupEffects(item,out var effects),Is.True);
                    Assert.That(effects,Is.Empty);
                    earliest=SGameTiming.CurTime;
                });
            await Execute(holder,stale);
            await Server.WaitAssertion(()=>
            {
                ActiveOwner();
                Assert.That(lease.TryReadItem(item,out var held),Is.True);
                originals[item]=initial with { State=PrivateEmeraldClosedLeaseState.Held,Owner=currentAvatar,Admission=admission.Admission,Revision=initial.Revision+1 };
                if(!containersForForeignRod) pickupEffect=ObserveActualPortionSound(item,holder,initial,earliest);
                Assert.That(held,Is.EqualTo(originals[item]));
                Assert.That(hands.IsHolding(currentAvatar,item),Is.True);
                Assert.That(containers.GetContainer(holder,initial.Slot).Contains(item),Is.False);
                CheckOriginalStock();CheckNoReward();
                Mark($"native server-offered holder verb physically took exact UID={item}, home={holder}/{initial.Slot}, revision={held.Revision}");
            });
            await EnsureActive(item);
            await TapBinding(ContentKeyFunctions.Drop);
            await Server.WaitAssertion(()=>
            {
                Assert.That(hands.IsHolding(currentAvatar,item),Is.True,"Actual generic drop key must deny the exact stock item.");
                // Native negative guard diagnostics use real wrong original containers, including an empty bait slot.
                var foreign=containersForForeignRod ? containers.GetContainer(westRack,"emerald-rod-1") : containers.GetContainer(rod,"fishing-bait");
                Assert.That(containers.CanInsert(item,foreign,assumeEmpty:true),Is.False);
                CheckOriginalStock();CheckNoReward();
                Mark($"actual generic drop and native foreign-container preflight denied exact UID={item}");
            });
            var back=await Offered(holder,item,false);
            await Execute(holder,back);
            await Server.WaitAssertion(()=>
            {
                originals[item]=initial with { Revision=initial.Revision+2 };
                Assert.That(lease.TryReadItem(item,out var returned),Is.True);
                Assert.That(returned,Is.EqualTo(originals[item]));
                Assert.That(hands.IsHolding(currentAvatar,item),Is.False);
                CheckOriginalStock();CheckNoReward();
                Mark($"native actual holder return restored exact UID={item}, same container={holder}/{initial.Slot}; new revision={returned.Revision}");
                if(pickupEffect is { } effect)
                {
                    _=OriginalPortionSoundStillExact(item,effect);
                    Mark($"same registered native Audio={effect.Uid} remains live on exact home-returned original portion={item}; no new child or permission");
                }
            });
            if(!containersForForeignRod)
            {
                Assert.That(pickupEffect,Is.Not.Null);
                await SettleReturnedPortionSound(item,pickupEffect!.Value);
            }
            // Replay old actual returned server verb after the same UID returns home. Re-query must refuse old revision.
            await Execute(holder,stale);
            await Server.WaitAssertion(()=>
            {
                Assert.That(hands.IsHolding(currentAvatar,item),Is.False);
                Assert.That(lease.TryReadItem(item,out var unchanged),Is.True);
                Assert.That(unchanged,Is.EqualTo(originals[item]));
                CheckOriginalStock();CheckNoReward();
                Mark($"old actual server verb replay denied for exact returned UID={item}, no substitution or revision/profile change");
            });
        }
        EntityCoordinates AtStation(int x,int y)=>new(grid,new Vector2(x+.5f,y+.5f));
        EntityUid[] HubDevices()=>[server,console,pod,byteforge,gravityGenerator];
        float CheckHubPower()
        {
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

        async Task WalkCells((int X,int Y)[] cells)
        {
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
                    await WalkAxis(dx>dy?goal.X:goal.Y,dx>dy);
                    CheckAt(await Position(),c.X,c.Y);
                }
            }
            finally { await Key(EngineKeyFunctions.Walk,BoundKeyState.Up); }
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
                foreach(var item in originals.Keys)
                    Assert.That(SComp<TransformComponent>(item).MapUid,Is.EqualTo(domainMap));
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
        void Stage(string observation)
        {
            lock(traceWriter)
            {
                Assert.That(++traceLines,Is.LessThanOrEqualTo(512),"Bounded closed Emerald E1 trace overflow.");
                var line=$"{DateTimeOffset.UtcNow:O} | {traceLines:D3} | {observation}";
                traceWriter.WriteLine(line);
                traceWriter.Flush();
                traceStream.Flush(flushToDisk:true);
                TestContext.Progress.WriteLine(line);
                TestContext.WriteLine(line);
            }
        }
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
