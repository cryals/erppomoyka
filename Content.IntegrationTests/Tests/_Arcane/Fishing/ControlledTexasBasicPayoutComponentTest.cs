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
using Content.Arcane.Server.Research;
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
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Dynamics.Joints;
using Robust.Shared.Physics.Events;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;
using Robust.UnitTesting.Pool;
using Content.Server.Lathe;
using Content.Shared.Lathe;
using Content.Shared.Materials;
using Content.Shared.Materials.OreSilo;
using Content.Shared.Research.Components;
using Content.Shared.Research.Prototypes;
using Robust.Client.Timing;
using Robust.Server.Player;
using Robust.Shared.Enums;
using Robust.Shared.Network;
using Robust.UnitTesting;
using Content.Arcane.Server.Fishing.Logistics;
using Content.Arcane.Shared.Fishing.Logistics;
using Content.Server.Research.Systems;
using Content.Client.Lathe.UI;
using Robust.Client.UserInterface.Controls;

namespace Content.IntegrationTests.Tests._Arcane.Fishing;

/// <summary>Controlled earned Texas-to-Mudwater two genuine completed physical catch runs
/// and exactly one station-local immutable completed-run receipt after mapped return.
/// A native initialized station and finite power, actual Texas five original basic-rod catches, cache delivery,
/// mapped return, ordinary cooldown, same-server paid Missouri boot, genuine bounded original cabin bait
/// mounting/debit, five new native MO catches and original physical cache/sensor delivery, same body/card
/// return and Stop retaining both station rewards. New MO stock is a finite local pilot, not Wiki catch odds.
/// Optional F1 branch repeats the same genuine route ten times, then uses exact physical fragments/
/// blueprint and tests a distinct late player paying four original station recipes. No seeded research, balance,
/// authored WonderBox, fitted bait, license/export, or ordinary-shift pacing claim.</summary>
[NonParallelizable]
public sealed class ControlledTexasBasicPayoutComponentTest : GameTest
{
    private const string Domain = "LoneStarLake";
    private const string Profile = "ArcaneLoneStarCoveFishingWater";
    private const string ResourceSha = "E14E9A0177087A5CE77A8DBBA58D2691B7F151CCA4A357181BA841F4C634BEE9";
    private const string MudwaterResourceSha = "02187572C370874D1A18A600624D3600F6F753C3B2A2667148C311359D457B93";
    public override PoolSettings PoolSettings => new()
    {
        Connected = true, InLobby = true, DummyTicker = false, Fresh = true, Destructive = true,
        Map = PoolManager.TestMap,
    };

    [Test]
    public Task EarnedTexasAndNativeMudwaterStationReceiptOnlyAfterMappedReturn()
        => RunEarnedFishingResearch(1, claimFragments: false);

    [Test]
    public Task TenEarnedPaidMudwaterRunsApplyOriginalBlueprintAndLatePlayerCollectsPaidFloatRig()
        => RunEarnedFishingResearch(10, claimFragments: true);

    private async Task RunEarnedFishingResearch(int requiredRuns, bool claimFragments)
    {
        var tracePath = Path.Combine(TestContext.CurrentContext.WorkDirectory,
            $"fishing-station-run-receipt-{Environment.ProcessId}-{Guid.NewGuid():N}.trace.log");
        using var traceStream = new FileStream(tracePath,FileMode.CreateNew,FileAccess.Write,FileShare.Read);
        using var traceWriter = new StreamWriter(traceStream,new UTF8Encoding(false),1024,leaveOpen:true);
        var traceLines = 0;
        Stage("controlled component method entered; no result yet");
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
        var moDeliveryProbe = SEntMan.System<EarnedMudwaterCacheContactProbeSystem>();
        var moBaitSlots=SEntMan.System<MudwaterLoanerBaitSystem>();
        var clock = Stopwatch.StartNew();
        TimeSpan? lastNativeDirectionReleasedReal = null;
        var nativeDirectionPaceChecks = 0;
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
        // Controlled long-run station storage only; each entry is the exact naturally delivered, unopened original.
        Dictionary<EntityUid,(Vector2i Bay,HashSet<EntityUid> Contents)> parkedRewards=[];
        QuantumServerComponent run = null!;
        StationDataComponent registeredData = null!;
        FishingResearchStationLedgerComponent registeredMarker = null!;
        FishingResearchRegistrationSnapshot registeredStation = default;
        EntityUid moMap = default, moGrid = default;
        HashSet<EntityUid> moOriginals = [];
        Dictionary<EntityUid,MudwaterLoanerRuntimeComponent> moIssues = [];
        EntityUid moBaitCrate=default;
        MudwaterBaitIssuerComponent moBaitIssuer=null!;
        EntityStorageComponent moBaitStorage=null!;
        Guid moBaitIssueGeneration=Guid.Empty;
        Dictionary<EntityUid,MudwaterIssuedBaitRuntimeComponent> moBaitOriginals=[];
        Dictionary<EntityUid,MudwaterBaitSlotState> moOriginalSlots=[];
        HashSet<EntityUid> moSpentBait=[];
        long moVerbRequestId=10000;
        int moLastLoadPriority=0;
        HashSet<Guid> moReceiptIds = [];
        HashSet<EntityUid> moFishIds = [];
        HashSet<uint> moNonces = [];
        EntityUid moFirstReadyCastAction=default;
        ActionCooldown moFirstReadyCastCooldown=default;
        (VerifiedFishingCatch Witness,bool QueryMatches)[] texasWitnessHistory = [];
        EntityUid texasOriginalMap=default,texasOriginalGrid=default,texasOriginalAvatar=default,texasOriginalRod=default;
        EntityUid moAvatar=default,moNorthDoor=default,moDivider=default,moUntouchedRod=default;
        TimeSpan moStartedAt=default;
        EntityUid moCache=default,moSensor=default,moOtherSensor=default,moReward=default;
        HashSet<EntityUid> moRewardContents=[];
        int moEarnedPoints=0;
        uint moEarnedAccount=0;
        Guid moReceiptRunId=Guid.Empty;
        FishingStationRunReceipt? acceptedReceipt=null;
        // Each entry in this list comes only from the actual immutable station receipt
        // after an ordinary mapped return, never from a staged receipt or test seed.
        List<FishingStationRunReceipt> priorMo = [];
        HashSet<EntityUid> allMoMaps = [], allMoGrids = [], allMoBait = [], allMoRods = [], allMoAvatars = [];
        HashSet<EntityUid> allMoFish = [], allMoCrates = [], allMoContents = [];
        HashSet<Guid> allMoCatchIds = [];
        HashSet<uint> allMoNonces = [];
        HashSet<EntityUid> familyFragments = [];
        EntityUid familyBench = default, familySilo = default, familyRack = default, familyResearch = default, familyBlueprint = default;
        var familyUnlocked=false;
        var moBeforePoints = 0;
        uint moBeforeAccount = 0;
        var moStopRequest = TimeSpan.Zero;
        var cooldownEnd = TimeSpan.Zero;
        var chargeBeforeCooldown = 0f;
        var startingCharge = 0f;
        var texasPoints = 0;
        var pulseBefore = 0;
        uint texasAccount = 0;
        try
        {
            // Deliberately small controlled station fixture; only infrastructure/body/card are fixture-created.
            // No authored WonderBox/ordinary-shift timing claim. Native Texas map loads from its public definition.
            await Server.WaitAssertion(() =>
            {
                Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.PreRoundLobby));
                Assert.That(owner.AttachedEntity, Is.Null);
                using var stream = Server.ResolveDependency<IResourceManager>().ContentFileRead(
                    new ResPath("/Maps/_Arcane/Bitrun/fishing/lone-star-lake.yml"));
                Assert.That(Convert.ToHexString(SHA256.HashData(stream)), Is.EqualTo(ResourceSha));
                using var moStream = Server.ResolveDependency<IResourceManager>().ContentFileRead(
                    new ResPath(MudwaterLoanerRuntimeComponent.MapPath));
                Assert.That(Convert.ToHexString(SHA256.HashData(moStream)), Is.EqualTo(MudwaterResourceSha));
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
                if(claimFragments)
                {
                    // A dry storage annexe, built as part of the original controlled fixture. The
                    // public Byteforge emits at one point; eleven unopened dynamic crates need real bays.
                    List<(Vector2i,Tile)> parkingFloor=[];
                    for(var x=-3;x<=3;x++)
                    for(var y=-15;y<=-4;y++)
                        parkingFloor.Add((new Vector2i(x,y),plating));
                    maps.SetTiles(grid,TestMap.Grid.Comp,parkingFloor);
                }
                maps.SetTiles(grid,TestMap.Grid.Comp,
                    Enumerable.Range(claimFragments ? -145 : -25, claimFragments ? 141 : 21).Select(x=>(new Vector2i(x,0),plating)).ToList());
                // Actual late station initialization after round start, matching the native F1 lifecycle test.
                // No manually attached StationData or synthetic StationPostInit event.
                station=stations.InitializeNewStation(new StationConfig
                {
                    StationPrototype="TestStation", StationComponentOverrides=new(),
                }, [grid], "Controlled earned Texas to Mudwater QA");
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
                for(var x=claimFragments ? -145 : -25;x<=3;x++) cables.Add(SSpawnAtPosition("CableApcExtension",AtStation(x,0)));
                for(var x=claimFragments ? -145 : -25;x<=-2;x++) apcs.Add(SSpawnAtPosition("APCHyperCapacity",AtStation(x,0)));
                server=SSpawnAtPosition("QuantumServer",AtStation(2,0));
                console=SSpawnAtPosition("QuantumConsole",AtStation(1,0));
                pod=SSpawnAtPosition("Netpod",AtStation(3,0));
                byteforge=SSpawnAtPosition("Byteforge",AtStation(0,0));
                gravityGenerator=SSpawnAtPosition("GravityGeneratorMini",AtStation(-1,1));
                if (claimFragments)
                {
                    cables.Add(SSpawnAtPosition("CableApcExtension",AtStation(0,1)));
                    cables.Add(SSpawnAtPosition("CableApcExtension",AtStation(0,2)));
                    cables.Add(SSpawnAtPosition("CableApcExtension",AtStation(2,1)));
                    cables.Add(SSpawnAtPosition("CableApcExtension",AtStation(2,2)));
                    cables.Add(SSpawnAtPosition("CableApcExtension",AtStation(0,3)));
                    familyBench=SSpawnAtPosition("ArcaneFishingWorkbench",AtStation(0,2));
                    familySilo=SSpawnAtPosition("MachineMaterialSilo",AtStation(2,2));
                    familyRack=SSpawnAtPosition("ArcaneFishingTackleLoadingRack",AtStation(1,3));
                    var researchSpawnTick=SGameTiming.CurTick;
                    familyResearch=SSpawnAtPosition("ResearchAndDevelopmentServer",AtStation(0,3));
                    // The single controlled long-test R&D fixture must not randomly spawn an
                    // unrelated anomaly that can destroy its station/APCs during ten paid runs.
                    // Keep the genuine normal research server, receiver and all economy/power
                    // checks. This case does not claim ordinary station anomaly survival.
                    var originalResearch=SComp<ResearchServerComponent>(familyResearch);
                    var originalReceiver=SComp<ApcPowerReceiverComponent>(familyResearch);
                    Assert.That(originalReceiver.NeedsPower&&!originalReceiver.PowerDisabled,Is.True);
                    Assert.That(SEntMan.HasComponent<PeriodicAnomalySpawnerComponent>(familyResearch),Is.True);
                    SEntMan.RemoveComponent<PeriodicAnomalySpawnerComponent>(familyResearch);
                    Assert.That(SEntMan.HasComponent<PeriodicAnomalySpawnerComponent>(familyResearch),Is.False);
                    Assert.That(SGameTiming.CurTick,Is.EqualTo(researchSpawnTick));
                    Assert.That(SComp<ResearchServerComponent>(familyResearch),Is.SameAs(originalResearch));
                    Assert.That(SComp<ApcPowerReceiverComponent>(familyResearch),Is.SameAs(originalReceiver));
                    Assert.That(Id(familyResearch),Is.EqualTo("ResearchAndDevelopmentServer"));
                    Assert.That(stations.GetOwningStation(familyResearch),Is.EqualTo(station));
                    Assert.That(SComp<TransformComponent>(familyResearch).GridUid,Is.EqualTo(grid));
                    Assert.That(SComp<TransformComponent>(familyResearch).MapUid,Is.EqualTo(map));
                    Mark($"controlled long fishing fixture only: disabled unrelated periodic anomaly spawner on original R&D UID={familyResearch} at same spawn tick; genuine research and power component retained; ordinary anomaly survival outside this case");
                    Assert.That(lifecycle.TryGetWorkbenchRegistration(familyBench,out var site),Is.True);
                    Assert.That(site.Station,Is.EqualTo(station));
                }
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
            Vector2i[] stationAirTiles=claimFragments ? [new(1,1),new(2,1),new(3,1),new(3,0),new(3,2),new(1,2)] : [new(1,1),new(2,1),new(3,1),new(3,0),new(3,2)];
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
                Assert.That(startingCharge,Is.GreaterThan(claimFragments ? 27_600_000f : 4_600_000f));
                Assert.That(owner.AttachedEntity,Is.Null);
                body=SSpawnAtPosition("MobHuman",AtStation(1,1));
                card=SSpawnAtPosition("PassengerIDCard",AtStation(1,1));
                var uniform=SSpawnAtPosition("ClothingUniformJumpsuitColorGrey",AtStation(1,1));
                Assert.That(inventory.TryEquip(body,uniform,"jumpsuit"),Is.True);
                Assert.That(inventory.TryEquip(body,card,"id"),Is.True);
                Assert.That(accounts.GetPointComp(body)?.Owner,Is.EqualTo(card));
                Assert.That(AccountPoints(),Is.Zero);
                Assert.That(run.Points,Is.Zero);
                var created=minds.CreateMind(owner.UserId,"Controlled Texas basic payout component");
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
                Mark($"actual controlled stock power ready; nameplate {(claimFragments ? "28.8" : "4.8")}MJ, charge={startingCharge:F0}J, body={body} mind={mind} card={card}, original default server/NP zero");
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
                Assert.That(state.Domains.Single(d=>d.Id==MudwaterLoanerRuntimeComponent.Domain).Cost,Is.EqualTo(1));
            });
            // Native denied paid load from the same real zero-point BUI. This is
            // deliberately a denied request, not seeded points or a direct boot.
            await Client.WaitPost(()=>CEntMan.System<SharedUserInterfaceSystem>().ClientSendUiMessage(
                CEntMan.GetEntity(netConsole),QuantumConsoleUiKey.Key,
                new QuantumConsoleLoadDomainMessage(MudwaterLoanerRuntimeComponent.Domain)));
            await Pair.RunTicksSync(20);
            await Pair.RunUntilSynced();
            await Server.WaitAssertion(()=>
            {
                StationOwner();
                Assert.That(run.State,Is.EqualTo(BitrunningServerState.Ready));
                Assert.That(run.CurrentDomain,Is.Null);
                Assert.That(run.DomainMapUid,Is.Null);
                Assert.That(run.Points,Is.Zero);
                Assert.That(AccountPoints(),Is.Zero);
                CheckNoStationReceipt();
                Mark("actual denied zero-point paid MO BUI; no pending station run receipt or history");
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
                Assert.That(run.Points,Is.Zero);
                Assert.That(AccountPoints(),Is.Zero);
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
                Assert.That(texasPoints,Is.EqualTo((int)MathF.Round(multiplier)));
                Assert.That(texasPoints,Is.EqualTo(1));
                Assert.That(texasAccount,Is.EqualTo((uint)MathF.Round(60*multiplier)));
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
            if(claimFragments)await ParkOriginalStationReward(reward,rewardContents,0);
            await OpenConsole();
            await Server.WaitAssertion(()=>
            {
                StationOwner();
                CheckFiveReceipts("before native Stop");
                CheckStationReward();
                Assert.That(run.Cooldown.TotalSeconds,Is.EqualTo(120d));
                Assert.That(run.CooldownEfficiency,Is.EqualTo(1f));
                moStopRequest=SGameTiming.CurTime;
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
                Assert.That(cooldownEnd,Is.GreaterThanOrEqualTo(moStopRequest+TimeSpan.FromSeconds(120)));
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
                    CheckBeforeMudwater();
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
                CheckBeforeMudwater();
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
                    CheckBeforeMudwater();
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
                var listing=state.Domains.Single(d=>d.Id==MudwaterLoanerRuntimeComponent.Domain);
                Assert.That(listing.Cost,Is.EqualTo(1));
                Assert.That(listing.IsFishing,Is.True);
                Assert.That(listing.Difficulty,Is.EqualTo(BitrunningDifficulty.Peaceful));
            });
            await Server.WaitAssertion(()=>
            {
                texasOriginalMap=domainMap;
                texasOriginalGrid=domainGrid;
                texasOriginalAvatar=currentAvatar;
                texasOriginalRod=rod;
                texasWitnessHistory=published.Observed.ToArray();
                Assert.That(texasWitnessHistory,Has.Length.EqualTo(5));
                Assert.That(texasWitnessHistory.All(x=>x.QueryMatches),Is.True);
                Assert.That(texasWitnessHistory.Select(x=>x.Witness.Fish),Is.EquivalentTo(fishIds));
                Assert.That(texasWitnessHistory.Select(x=>x.Witness.ReceiptId),Is.EquivalentTo(receiptIds));
                Assert.That(SEntMan.Deleted(texasOriginalMap),Is.True);
                Assert.That(issuedRods.Keys.Concat(fishIds).All(SEntMan.Deleted),Is.True);
            });

            moBeforePoints=texasPoints;
            moBeforeAccount=texasAccount;
            for(var runIndex=0;runIndex<requiredRuns;runIndex++)
            {
                // Prior successful run's entities have actually been deleted by Stop.
                // Reset only local observations. No game state, point or cooldown is modified.
                moOriginals.Clear();moIssues.Clear();moOriginalSlots.Clear();moBaitOriginals.Clear();moSpentBait.Clear();
                moReceiptIds.Clear();moFishIds.Clear();moNonces.Clear();
                moCache=moSensor=moOtherSensor=moReward=default;
                moRewardContents=[];acceptedReceipt=null;
                moBaitIssueGeneration=Guid.Empty;
                moFirstReadyCastAction=default;moFirstReadyCastCooldown=default;moLastLoadPriority=0;
                moEarnedPoints=0;moEarnedAccount=0;moReceiptRunId=Guid.Empty;
                await Server.WaitAssertion(()=>
                {
                    CheckBeforeMudwater();
                    Assert.That(run.State,Is.EqualTo(BitrunningServerState.Ready));
                    Assert.That(lifecycle.TryGetFirstEligibility(station,out var next),Is.True);
                    Assert.That(next.Phase,Is.EqualTo(FishingFirstEligibilityPhase.Available));
                    Assert.That(moBeforePoints,Is.GreaterThanOrEqualTo(1));
                });
            // Same native BUI actor and actual server, only the newly earned server point pays for this boot.
            await Client.WaitPost(()=>CEntMan.System<SharedUserInterfaceSystem>().ClientSendUiMessage(
                CEntMan.GetEntity(netConsole),QuantumConsoleUiKey.Key,new QuantumConsoleLoadDomainMessage(MudwaterLoanerRuntimeComponent.Domain)));
            await Pair.RunTicksSync(20);
            await Pair.RunUntilSynced();
            await Server.WaitAssertion(()=>
            {
                StationOwner();
                Assert.That(SGameTiming.TimeScale,Is.EqualTo(1f));
                Assert.That(run.State,Is.EqualTo(BitrunningServerState.Running));
                Assert.That(run.CurrentDomain,Is.EqualTo(MudwaterLoanerRuntimeComponent.Domain));
                Assert.That(run.DomainStartTime,Is.GreaterThanOrEqualTo(cooldownEnd));
                Assert.That(run.Points,Is.EqualTo(moBeforePoints-1));
                if(priorMo.Count==0)Assert.That(run.Points,Is.Zero);
                Assert.That(AccountPoints(),Is.EqualTo(moBeforeAccount),"Personal NP must not be a deployment payment.");
                Assert.That(run.ObjectiveType,Is.EqualTo(BitrunningObjectiveType.CatchFish));
                Assert.That(run.ObjectiveGoal,Is.EqualTo(5));
                Assert.That(run.ObjectivePoints,Is.Zero);
                Assert.That(run.ObjectiveCompleted,Is.False);
                Assert.That(run.CompletionLootDelivered,Is.False);
                Assert.That(run.WasRandomizedRun,Is.False);
                moMap=run.DomainMapUid!.Value;
                moGrid=run.DomainGridUid!.Value;
                Assert.That(allMoMaps.Add(moMap),Is.True);
                Assert.That(allMoGrids.Add(moGrid),Is.True);
                Assert.That(moMap,Is.Not.EqualTo(domainMap).And.Not.EqualTo(map));
                Assert.That(moGrid,Is.Not.EqualTo(domainGrid).And.Not.EqualTo(grid));
                Assert.That(DomainMaps(),Is.EquivalentTo(new[]{moMap}));
                Assert.That(SEntMan.Deleted(domainMap),Is.True);
                Assert.That(issuedRods.Keys.Concat(fishIds).All(SEntMan.Deleted),Is.True);
                Assert.That(lifecycle.TryGetStationRegistration(moMap,out _),Is.False);
                Assert.That(SComp<TransformComponent>(moGrid).MapUid,Is.EqualTo(moMap));
                Assert.That(run.SpawnCoordinates,Is.EqualTo(new EntityCoordinates(moGrid,new Vector2(7.5f,24.5f))));
                Assert.That(run.ExitCoordinates,Is.EqualTo(new EntityCoordinates(moGrid,new Vector2(3.5f,18.5f))));
                Assert.That(run.CacheCoordinates,Is.EqualTo(new EntityCoordinates(moGrid,new Vector2(3.5f,22.5f))));
                Assert.That(run.HasExplicitCacheMarker,Is.True);
                CheckMoPositions("BitrunningAvatarSpawnMarker",[new(7.5f,24.5f)]);
                CheckMoPositions("BitrunningExitMarker",[new(3.5f,18.5f)]);
                CheckMoPositions("BitrunningRewardCacheSpawnMarker",[new(3.5f,22.5f)]);
                CheckMoPositions("BitrunningObjectiveCacheDeliveryPointMarker",[new(4.5f,23.5f),new(5.5f,23.5f)]);
                CheckMoPositions("Rack",[new(3.5f,25.5f),new(4.5f,25.5f)]);
                moOriginals=MoEntities(MudwaterLoanerRuntimeComponent.Prototype);
                Assert.That(moOriginals.All(uid=>allMoRods.Add(uid)),Is.True);
                Assert.That(moOriginals,Has.Count.EqualTo(2));
                CheckMoPositions(MudwaterLoanerRuntimeComponent.Prototype,[new(3.6f,25.55f),new(4.52f,25.53f)]);
                foreach(var uid in moOriginals)
                {
                    var issued=SComp<MudwaterLoanerRuntimeComponent>(uid);
                    Assert.That(issued.Server,Is.EqualTo(server));
                    Assert.That(issued.Map,Is.EqualTo(moMap));
                    Assert.That(issued.Grid,Is.EqualTo(moGrid));
                    Assert.That(SComp<TransformComponent>(uid).ParentUid,Is.EqualTo(moGrid));
                    Assert.That(SComp<FishingRodComponent>(uid).ExternalCycle,Is.True);
                    Assert.That(SComp<FishingRodComponent>(uid).FishingLure,Is.Null);
                    Assert.That(SEntMan.HasComponent<FishingBaitSlotComponent>(uid),Is.False);
                    Assert.That((SComp<MetaDataComponent>(uid).Flags & MetaDataFlags.ExtraTransformEvents)!=0,Is.True);
                    Assert.That(moBaitSlots.TryReadSlotState(uid,out var empty),Is.True);
                    Assert.That(empty.Rig,Is.EqualTo(uid));Assert.That(empty.Origin,Is.SameAs(issued));
                    Assert.That(empty.OptIn,Is.SameAs(SComp<MudwaterBaitSlotComponent>(uid)));
                    Assert.That(empty.RodIdentity,Is.SameAs(SComp<FishingRodComponent>(uid)));
                    Assert.That(empty.BaitSlot,Is.SameAs(containers.GetContainer(uid,MudwaterLoanerBaitSystem.BaitContainerId)));
                    Assert.That(empty.Bait,Is.Null);Assert.That(empty.BaitIdentity,Is.Null);
                    Assert.That(empty.BaitGeneration,Is.Zero);Assert.That(empty.BaitRevision,Is.Zero);
                    Assert.That(moOriginalSlots.TryAdd(uid,empty),Is.True);
                }
                Assert.That(moOriginalSlots.Values.Select(x=>x.BaitSlot).Distinct().Count(),Is.EqualTo(2));
                moBaitCrate=MoEntities("CrateWooden").Single();
                Assert.That(SComp<TransformComponent>(moBaitCrate).Coordinates,Is.EqualTo(new EntityCoordinates(moGrid,new Vector2(5.5f,25.5f))));
                moBaitIssuer=SComp<MudwaterBaitIssuerComponent>(moBaitCrate);
                moBaitStorage=SComp<EntityStorageComponent>(moBaitCrate);
                Assert.That(moBaitIssuer.Attempted&&moBaitIssuer.Bound,Is.True);
                Assert.That(moBaitIssuer.Crate,Is.EqualTo(moBaitCrate));Assert.That(moBaitIssuer.Server,Is.EqualTo(server));
                Assert.That(moBaitIssuer.Map,Is.EqualTo(moMap));Assert.That(moBaitIssuer.Grid,Is.EqualTo(moGrid));
                moBaitIssueGeneration=moBaitIssuer.Generation;Assert.That(moBaitIssueGeneration,Is.Not.EqualTo(Guid.Empty));
                Assert.That(moBaitStorage.Open,Is.False);
                Assert.That(moBaitStorage.Contents.ContainedEntities,Is.EquivalentTo(moBaitIssuer.Originals));
                Assert.That(moBaitIssuer.Originals,Has.Count.EqualTo(24));
                foreach(var uid in moBaitIssuer.Originals)
                {
                    var original=SComp<MudwaterIssuedBaitRuntimeComponent>(uid);
                    Assert.That(original.Revision,Is.Positive);
                    Assert.That(containers.TryGetContainingContainer(uid,out var actual)&&ReferenceEquals(actual,moBaitStorage.Contents),Is.True);
                    Assert.That(moBaitOriginals.TryAdd(uid,original),Is.True);
                    Assert.That(allMoBait.Add(uid),Is.True);
                }
                Assert.That(moBaitOriginals.Keys.Count(uid=>Id(uid)=="ArcaneFishingBaitBread"),Is.EqualTo(12));
                Assert.That(moBaitOriginals.Keys.Count(uid=>Id(uid)=="ArcaneFishingBaitDough"),Is.EqualTo(12));
                CheckMoBaitStock(requireClosed:true);
                Mark($"actual paid native MO original cabin crate={moBaitCrate} finite 24 physical portions, 12 Bread+12 Dough, two exact empty basic dedicated slots; no refill or catch odds change");
                CheckMoWater("ArcaneMudwaterSummerBendFishingWater",83,true);
                CheckMoWater("ArcaneMudwaterPikeShoalFishingWater",78,true);
                CheckMoWater("ArcaneMudwaterCatfishPoolFishingWater",143,false);
                Assert.That(FishOnMap(moMap),Is.Empty);
                Assert.That(FishOnMap(map),Is.Empty);
                Assert.That(MoEntities("BitrunningObjectiveCacheStructure"),Is.Empty);
                Assert.That(MoEntities(LoneStarLoanerRuntimeComponent.Prototype),Is.Empty);
                Assert.That(MoEntities(LoneStarLoanerRuntimeComponent.FittedPrototype),Is.Empty);
                CheckStationReward();
                Assert.That(lifecycle.TryGetStationRunReceipts(station,out var history),Is.True);
                Assert.That(history,Is.EqualTo(priorMo));
                Assert.That(lifecycle.TryGetRunReceiptProgress(server,out var pending),Is.True);
                Assert.That(pending.RunId,Is.Not.EqualTo(Guid.Empty));
                Assert.That(pending.Catches,Is.Zero);
                Assert.That(pending.Cargo,Is.Null);
                Assert.That(pending.Reward,Is.Null);
                Assert.That(pending.Denial,Is.EqualTo(FishingRunReceiptDenial.None));
                moReceiptRunId=pending.RunId;
                Assert.That(priorMo.Any(x=>x.RunId==moReceiptRunId),Is.False);
                Assert.That(lifecycle.TryGetFirstEligibility(station,out var eligibleBoot),Is.True);
                Assert.That(eligibleBoot.Phase,Is.EqualTo(FishingFirstEligibilityPhase.Reserved));
                Assert.That(eligibleBoot.RunId,Is.EqualTo(moReceiptRunId));
                Assert.That(lifecycle.TryGetFirstEligibleReceipts(station,out var previouslyEligible),Is.True);
                Assert.That(previouslyEligible,Is.EqualTo(priorMo));
                Mark($"actual earned paid MO boot: same server={server}, station={station}, body={body}, card={card}, server {moBeforePoints}->{moBeforePoints-1}, NP retained={moBeforeAccount}; exact original map={moMap} grid={moGrid} two native rods={string.Join(",",moOriginals)}, no avatar/catch/payout; actual pending run={moReceiptRunId}, prior immutable station history retained");
            });

            // The exact earned-boot gate above remains intact. Preserve its Texas history
            // as observation-only values before the native test event probe is armed for a new avatar.
            // These are local test variables, not a transfer/replay of old receipts or station credits.
            await Server.WaitAssertion(()=>
            {
                StationOwner();
                // Only change the fixture's observation target, never the domain, avatar or station state.
                domainMap=moMap;
                domainGrid=moGrid;
                moStartedAt=run.DomainStartTime;
                moSensor=DomainAt("BitrunningObjectiveCacheDeliveryPointMarker",4.5f,23.5f);
                moOtherSensor=DomainAt("BitrunningObjectiveCacheDeliveryPointMarker",5.5f,23.5f);
                moDeliveryProbe.Arm(moSensor,moOtherSensor);
                foreach(var uid in moOriginals) moIssues.Add(uid,SComp<MudwaterLoanerRuntimeComponent>(uid));
                Assert.That(moIssues,Has.Count.EqualTo(2));
                rod=DomainAt(MudwaterLoanerRuntimeComponent.Prototype,4.52f,25.53f);
                moUntouchedRod=DomainAt(MudwaterLoanerRuntimeComponent.Prototype,3.6f,25.55f);
                Assert.That(rod,Is.Not.EqualTo(moUntouchedRod));
                Assert.That(rod,Is.Not.EqualTo(texasOriginalRod));
                moNorthDoor=DomainAt("WoodDoor",8.5f,23.5f);
                moDivider=DomainAt("WoodDoor",5.5f,21.5f);
                Assert.That(moNorthDoor,Is.Not.EqualTo(moDivider));
                Assert.That(SEntMan.HasComponent<BitrunningExitMarkerComponent>(DomainAt("BitrunningExitMarker",3.5f,18.5f)),Is.True);
                _=DomainAt("ArcaneMudwaterSummerBendFishingWater",16.5f,21.5f);
                foreach(var uid in moOriginals) CheckMoOriginal(uid,onGrid:true);
                Mark($"MO admission target frozen from exact paid original map: selected rod={rod}, untouched={moUntouchedRod}, north={moNorthDoor}, divider={moDivider}, same original body={body} card={card} server={server}");
            });
            await CloseConsole();
            await WalkCells([(2,1),(3,1)]);
            await EnterPod(7,24);
            await Server.WaitAssertion(()=>
            {
                moAvatar=currentAvatar;
                Assert.That(allMoAvatars.Add(moAvatar),Is.True);
                ActiveOwner();
                Assert.That(moAvatar,Is.Not.EqualTo(texasOriginalAvatar).And.Not.EqualTo(body));
                Assert.That(published.Observed,Is.Empty);
                CheckMoIncomplete(0,rodOnGrid:true);
                Mark($"actual MO active typed map={moMap}; complete runtime owners exactly map={moMap} and same connected avatar={moAvatar}; neither is a second map");
                Mark($"actual same original body admitted through native pod to first paid MO avatar={moAvatar}; no receipt replay or prior balance seed");
            });

            // Original authored MO cabin route, not a coordinate staging shortcut.
            await WalkCells([(6,24),(5,24),(4,24)]);
            await Server.WaitAssertion(()=>
            {
                ActiveOwner();
                CheckMoIncomplete(0,rodOnGrid:true);
                Assert.That(interactions.InRangeUnobstructed(moAvatar,rod),Is.True);
            });
            await PressTarget(EngineKeyFunctions.Use,rod);
            await EnsureActive(rod);
            await Server.WaitAssertion(()=>
            {
                ActiveOwner();
                Assert.That(hands.IsHolding(moAvatar,rod),Is.True);
                CheckMoIncomplete(0,rodOnGrid:false);
                Mark($"native original MO second rack rod picked up: {rod}; other original {moUntouchedRod} still in rack");
            });
            await WalkCells([(5,24),(6,24),(7,24),(7,23)]);
            await Door(moNorthDoor,true);
            await WalkCells([(8,23),(9,23)]);
            if(claimFragments)await CloseMoNorthOutboundDoor(0);
            else await Door(moNorthDoor,false);
            await WalkCells([(10,23),(11,23),(12,23),(12,22),(12,21)]);
            await ProveEmptyMoNativeCastDenied();
            // Same exact dry bank/cabin route for initial and subsequent real
            // reload. No pre-seeding, pile teleport, spare bait gear or auto-issue.
            await EnsureMoBaitAtBank();
            await ProveUnspentPreNibbleRecall();

            // Same paid native run and original map, original rod and physical controls;
            // extend 1/5 to five new distinct physical receipts, not an additional run or refill.
            // Observe actual contact on both original sensor UIDs, armed before any MO catch.
            await Server.WaitAssertion(()=>
            {
                ActiveOwner();
                moSensor=DomainAt("BitrunningObjectiveCacheDeliveryPointMarker",4.5f,23.5f);
                moOtherSensor=DomainAt("BitrunningObjectiveCacheDeliveryPointMarker",5.5f,23.5f);
                CheckMoSensors();
                moDeliveryProbe.Arm(moSensor,moOtherSensor);
                Assert.That(moDeliveryProbe.Observed,Is.Empty);
                CheckMoIncomplete(0,rodOnGrid:false);
            });
            var firstMarked=false;
            for(var attempt=1;attempt<=24;attempt++)
            {
                await EnsureMoBaitAtBank();
                await CatchMoAttempt(attempt);
                var complete=false;
                await Server.WaitAssertion(()=>
                {
                    ActiveOwner();
                    complete=moFishIds.Count==5;
                    Assert.That(hands.TryGetActiveItem(moAvatar,out var held) && held==rod,Is.True);
                    if(complete)
                        CheckMoCompleted(rodOnGrid:false,delivered:false);
                    else
                        CheckMoIncomplete(moFishIds.Count,rodOnGrid:false);
                    if(moFishIds.Count==1 && !firstMarked)
                    {
                        firstMarked=true;
                        Mark($"first actual MO physical fish={moFishIds.Single()}, receipt={moReceiptIds.Single()}, owner={moAvatar} body={body} card={card}; exactly 1/5, uncompleted and no MO reward or export");
                    }
                    Mark($"actual MO attempt {attempt}/24; same paid run physical fish={moFishIds.Count}/5");
                });
                if(complete) break;
            }
            await Server.WaitAssertion(()=>
            {
                ActiveOwner();
                Assert.That(firstMarked,Is.True);
                Assert.That(moFishIds,Has.Count.EqualTo(5),"Five genuine MO physical fish were not obtained in bounded ordinary attempts; no second run/retry or fallback.");
                CheckMoCompleted(rodOnGrid:false,delivered:false);
                Mark($"actual new MO five fish={string.Join(",",moFishIds)} unique receipts={string.Join(",",moReceiptIds)}; same owner={moAvatar} body={body} card={card} server={server}, 5/5, exact earned server={moEarnedPoints} cumulative NP={moEarnedAccount}; one original token={moCache}, no MO station crate yet");
            });

            await WalkCells([(12,22),(12,23),(11,23),(10,23),(9,23)]);
            await Door(moNorthDoor,true);
            await WalkCells([(8,23),(7,23)]);
            await CloseMoNorthReturnDoor();
            await WalkCells([(6,23),(5,23),(5,22)]);
            // One extra original dry cabin cell west of (5,22), token one tile west
            // and selected original sensor one tile north. No walking with pulled cargo.
            await WalkCells([(4,22)]);
            await Pair.RunTicksSync(15);
            await Pair.RunUntilSynced();
            string? moPullJoint=null;
            await Server.WaitAssertion(()=>
            {
                CheckMoCompleted(rodOnGrid:false,delivered:false);
                CheckMoCacheStand();
                Assert.That(interactions.InRangeUnobstructed(moAvatar,moCache),Is.True);
                Assert.That(interactions.InRangeUnobstructed(moAvatar,moSensor),Is.True);
                Assert.That(SComp<PullerComponent>(moAvatar).Pulling,Is.Null);
                Assert.That(SComp<PullableComponent>(moCache).Puller,Is.Null);
                Assert.That(moDeliveryProbe.Observed,Is.Empty);
            });
            await PressTarget(ContentKeyFunctions.TryPullObject,moCache);
            await Server.WaitAssertion(()=>
            {
                moPullJoint=SComp<PullableComponent>(moCache).PullJointId;
                Assert.That(moPullJoint,Is.Not.Null);
                CheckMoCachePull(moPullJoint!);
                Mark($"native MO original mapped token pull accepted: cargo={moCache} joint={moPullJoint} actual two sensors={moSensor},{moOtherSensor}");
            });
            await Pair.RunTicksSync(15);
            await Pair.RunUntilSynced();
            await Server.WaitAssertion(()=>
            {
                CheckMoCompleted(rodOnGrid:false,delivered:false);
                CheckMoCachePull(moPullJoint!);
                Assert.That(moDeliveryProbe.Observed,Is.Empty);
                Mark($"native stationary MO cache approach: original token={moCache} pos={SComp<TransformComponent>(moCache).Coordinates}, actual target sensor={moSensor} pos={SComp<TransformComponent>(moSensor).Coordinates}, other sensor={moOtherSensor}, no native cargo collision yet");
            });
            // Exactly one existing native pointer input, not a sensor/cargo event injection,
            // direct delivery, transform or joint edit, second attempt or alternative sensor.
            await PressTarget(ContentKeyFunctions.MovePulledObject,moSensor);
            var moDelivered=false;
            await Server.WaitAssertion(()=>
            {
                moDelivered=SEntMan.Deleted(moCache);
                CheckMoCacheStand();
                if(!moDelivered)
                {
                    CheckMoCachePull(moPullJoint!);
                    var moving=SComp<PullMovingComponent>(moCache);
                    Assert.That(Vector2.DistanceSquared(transform.ToMapCoordinates(moving.MovingTo).Position,
                        transform.GetWorldPosition(moSensor)),Is.LessThan(.000001f));
                    Mark($"native MO MovePulledObject accepted for original token={moCache}, actual target={moving.MovingTo}, original sensor={moSensor}");
                }
                else
                    Mark($"native MO MovePulledObject input reached original target={moSensor}; cargo={moCache} deleted before first observer tick");
            });
            // Same one-input bounded physics window as the previously proved Texas route.
            for(var window=0;!moDelivered && window<20;window++)
            {
                await Pair.RunTicksSync(6);
                await Server.WaitAssertion(()=>
                {
                    CheckMoCacheStand();
                    moDelivered=SEntMan.Deleted(moCache);
                    if(!moDelivered)
                    {
                        CheckMoCachePull(moPullJoint!);
                        Mark($"native stationary MO cache physics window={window+1}: exact original token={moCache}, actual pos={SComp<TransformComponent>(moCache).Coordinates}");
                    }
                });
            }
            await Server.WaitAssertion(()=>
            {
                CheckMoCacheStand();
                Assert.That(moDelivered,Is.True,"Original MO token never collided with the selected actual mapped sensor; no retry or direct delivery fallback.");
                Assert.That(SEntMan.Deleted(moCache),Is.True);
                Assert.That(DomainEntities("BitrunningObjectiveCacheStructure"),Is.Empty);
                Assert.That(SComp<PullerComponent>(moAvatar).Pulling,Is.Null);
                Assert.That(run.CompletionLootDelivered,Is.True);
                // Directed native physics emits both entities' StartCollideEvent. The passive
                // cargo-side probe sees the exact original UID and sensor fixture without
                // duplicating the production delivery-side subscription or mutating state.
                CheckMoDeliveryContact();
                Assert.That(SComp<ByteforgeComponent>(byteforge).VisualPulseSerial,Is.EqualTo(pulseBefore+2+priorMo.Count));
                moReward=StationRewardCrates().Except(stationCrates.Append(reward).Concat(priorMo.Select(x=>x.Reward))).Single();
                Assert.That(Vector2.Distance(transform.GetWorldPosition(moReward),transform.GetWorldPosition(byteforge)),Is.LessThanOrEqualTo(1f));
                moRewardContents=SComp<EntityStorageComponent>(moReward).Contents.ContainedEntities.ToHashSet();
                CheckMoCompleted(rodOnGrid:false,delivered:true);
                Mark($"actual MO collision cargo={moCache} fixture=fix1 sensor={moSensor} fixture=sensor (other original {moOtherSensor} no contact), token deleted; new physical station reward={moReward} contents={string.Join(",",moRewardContents)}, original Texas reward={reward} contents={string.Join(",",rewardContents)} unchanged, actual Byteforge={byteforge} second pulse, earned balances retained");
            });
            await WalkCells([(5,22)]);
            await Door(moDivider,true);
            await WalkCells([(5,21),(5,20)]);
            await Door(moDivider,false);
            await WalkCells([(4,20),(4,19),(3,19)]);
            await Server.WaitAssertion(()=>
            {
                ActiveOwner();
                CheckMoCompleted(rodOnGrid:false,delivered:true);
                Assert.That(hands.TryGetActiveItem(moAvatar,out var held) && held==rod,Is.True);
            });
            await WalkCells([(3,18)]);
            await Server.WaitAssertion(()=>
            {
                ActiveOwner();
                CheckMoCompleted(rodOnGrid:false,delivered:true);
                Assert.That(lifecycle.TryGetRunReceiptProgress(server,out var pending),Is.True);
                Assert.That(pending.RunId,Is.EqualTo(moReceiptRunId));
                Assert.That(pending.PendingMappedExit,Is.True);
                Assert.That(lifecycle.TryGetStationRunReceipts(station,out var history),Is.True);
                Assert.That(history,Is.EqualTo(priorMo));
                Mark("actual cardinal MO reached original mapped exit, stored native DoAfter pending; no station receipt before native return");
            });
            await ObserveVoluntaryExit();
            await Server.WaitAssertion(()=>
            {
                StationOwner();
                CheckMoCompleted(rodOnGrid:true,delivered:true,avatarConnected:false);
                Mark($"actual MO detached shell={moAvatar} remains same map/grid under exact reciprocal pod reference, no actor control; typed map={moMap} only, complete runtime owners exactly map + shell");
                CheckMoBaitStock(requireClosed:true);
                Assert.That(moBaitOriginals.Keys.Where(uid=>!moSpentBait.Contains(uid)).All(uid=>SComp<TransformComponent>(uid).MapUid==moMap),Is.True);
                Mark("native MO mapped voluntary exit returned same original body/card and left exactly five fish, both original loaners and all unspent original domain bait in MO; both physical station crates retained, no export");
            });
            await ReturnToConsole();
            if(claimFragments)await ParkOriginalStationReward(moReward,moRewardContents,runIndex+1);
            await OpenConsole();
            await Server.WaitAssertion(()=>
            {
                StationOwner();
                CheckMoCompleted(rodOnGrid:true,delivered:true,avatarConnected:false);
                Assert.That(run.Cooldown.TotalSeconds,Is.EqualTo(120d));
                Assert.That(run.CooldownEfficiency,Is.EqualTo(1f));
                moStopRequest=SGameTiming.CurTime;
            });
            // Normal Stop retains only the actually earned fifth-catch points and
            // both already delivered physical station crates; no paid entry refund.
            await Client.WaitPost(()=>CEntMan.System<SharedUserInterfaceSystem>().ClientSendUiMessage(
                CEntMan.GetEntity(netConsole),QuantumConsoleUiKey.Key,new QuantumConsoleStopDomainMessage()));
            await Pair.RunTicksSync(20);
            await Pair.RunUntilSynced();
            await Server.WaitAssertion(()=>
            {
                StationOwner();
                Assert.That(run.State,Is.EqualTo(BitrunningServerState.CoolingDown));
                Assert.That(SEntMan.Deleted(moMap),Is.True);
                Assert.That(SEntMan.Deleted(moGrid),Is.True);
                Assert.That(moOriginals.All(SEntMan.Deleted),Is.True);
                Assert.That(moBaitOriginals.Keys.All(SEntMan.Deleted),Is.True);
                Assert.That(SEntMan.Deleted(moBaitCrate),Is.True);
                Assert.That(moSpentBait.Count,Is.InRange(5,24));
                Assert.That(SEntMan.Deleted(moAvatar),Is.True);
                Assert.That(SEntMan.Deleted(moCache),Is.True);
                Assert.That(TypedRuntimeMaps(),Is.Empty);
                Assert.That(moFishIds,Has.Count.EqualTo(5));
                Assert.That(moFishIds.All(SEntMan.Deleted),Is.True);
                Assert.That(issuedRods.Keys.Concat(fishIds).All(SEntMan.Deleted),Is.True);
                Assert.That(SEntMan.Deleted(texasOriginalMap),Is.True);
                CheckMoTexasHistory();
                Assert.That(run.DomainMapUid,Is.Null);
                Assert.That(run.CurrentDomain,Is.Null);
                Assert.That(DomainMaps(),Is.Empty);
                Assert.That(run.Points,Is.EqualTo(moEarnedPoints));
                Assert.That(AccountPoints(),Is.EqualTo(moEarnedAccount));
                Assert.That(FishOnMap(map),Is.Empty);
                CheckMoDeliveryContact();
                CheckMoStationRewards();
                Assert.That(CheckHubPower(),Is.GreaterThan(0f));
                Mark($"actual MO Stop deleted original runtime map={moMap}, grid={moGrid}, disconnected shell={moAvatar}; typed runtime maps and all runtime marker owners empty");
                Assert.That(acceptedReceipt,Is.Not.Null);
                Assert.That(lifecycle.TryGetStationRunReceipts(station,out var history),Is.True);
                Assert.That(history,Is.EqualTo(priorMo.Append(acceptedReceipt!.Value)));
                Assert.That(lifecycle.TryGetRunReceiptProgress(server,out _),Is.False);
                Mark($"normal completed paid MO Stop retired five actual fish, both original rods and all24 original domain bait UIDs ({moSpentBait.Count} spent exactly at actual nibble before Stop), server={moEarnedPoints}, cumulative personal NP={moEarnedAccount}, original Texas and new MO physical station crates retained without refund; exact single shared station receipt retained={acceptedReceipt.Value.RunId}; no export or entitlement");
            });
                await Server.WaitAssertion(()=>
                {
                    var original=acceptedReceipt!.Value;
                    Assert.That(allMoCrates.Add(original.Reward),Is.True);
                    Assert.That(original.RewardContents.All(uid=>allMoContents.Add(uid)),Is.True);
                    Assert.That(original.Catches.All(w=>allMoFish.Add(w.Fish)&&allMoCatchIds.Add(w.ReceiptId)&&allMoNonces.Add(w.Nonce)),Is.True);
                    priorMo.Add(original);
                    Assert.That(lifecycle.TryGetFirstEligibleReceipts(station,out var earned),Is.True);
                    Assert.That(earned,Is.EqualTo(priorMo));
                    Assert.That(lifecycle.TryGetFirstEligibility(station,out var cooling),Is.True);
                    Assert.That(cooling.Phase,Is.EqualTo(FishingFirstEligibilityPhase.CoolingDown));
                    Assert.That(cooling.RunId,Is.EqualTo(original.RunId));
                    cooldownEnd=run.CooldownEndTime;
                    Assert.That(cooldownEnd,Is.GreaterThanOrEqualTo(moStopRequest+TimeSpan.FromSeconds(120)));
                    Assert.That(cooling.NextEligibleAt,Is.EqualTo(cooldownEnd));
                    chargeBeforeCooldown=CheckHubPower();
                    moBeforePoints=moEarnedPoints;moBeforeAccount=moEarnedAccount;
                });
                if(claimFragments)
                {
                    await CloseConsole();
                    await WalkCells([(1,2)]);
                    var claimed=await ExecuteFamilyVerb("fishing-research-claim-verb",expected:true);
                    Assert.That(claimed,Is.True);
                    await Server.WaitAssertion(()=>
                    {
                        var created=FamilyArtifacts(FishingResearchLifecycleSystem.FirstFragmentId).Except(familyFragments).Single();
                        Assert.That(familyFragments.Add(created),Is.True);
                        Assert.That(familyFragments.Count,Is.EqualTo(priorMo.Count));
                        Assert.That(SComp<TransformComponent>(created).ParentUid,Is.EqualTo(grid));
                        Assert.That(containers.TryGetContainingContainer(created,out _),Is.False);
                    });
                    // A replayed index or a second verb request cannot mint the same receipt.
                    Assert.That(await ExecuteFamilyVerb("fishing-research-claim-verb",expected:false),Is.False);
                    if (runIndex==0)
                    {
                        var firstOriginal=familyFragments.Single();
                        await PressTarget(EngineKeyFunctions.Use,firstOriginal);
                        await Pair.RunTicksSync(5);await Pair.RunUntilSynced();
                        await Server.WaitAssertion(()=>Assert.That(hands.GetActiveItem(body),Is.EqualTo(firstOriginal)));
                        await TapBinding(ContentKeyFunctions.Drop);
                        await Pair.RunTicksSync(5);await Pair.RunUntilSynced();
                        await Server.WaitAssertion(()=>
                        {
                            Assert.That(containers.TryGetContainingContainer(firstOriginal,out _),Is.False);
                            Assert.That(SComp<TransformComponent>(firstOriginal).GridUid,Is.EqualTo(grid));
                            Assert.That(FamilyArtifacts(FishingResearchLifecycleSystem.FirstFragmentId),Is.EquivalentTo(familyFragments));
                        });
                    }
                    if (priorMo.Count<10)
                        Assert.That(await ExecuteFamilyVerb("fishing-research-assemble-verb",expected:false),Is.False);
                    await Server.WaitAssertion(AssertFamilyDefinedButNotGranted);
                    await WalkCells([(1,1)]);
                    await OpenConsole();
                }
                if(claimFragments||runIndex+1<requiredRuns)await WaitOrdinaryMoCooldown();
            }
            await Server.WaitAssertion(()=>
            {
                Assert.That(priorMo.Count,Is.EqualTo(requiredRuns));
                Assert.That(priorMo.Select(x=>x.RunId).Distinct().Count(),Is.EqualTo(requiredRuns));
                Assert.That(priorMo.All(x=>x.Body==body&&x.Card==card&&x.Mind==mind&&x.User==owner.UserId&&x.Station==station),Is.True);
                Assert.That(allMoMaps.Count,Is.EqualTo(requiredRuns));Assert.That(allMoGrids.Count,Is.EqualTo(requiredRuns));
                Assert.That(allMoAvatars.Count,Is.EqualTo(requiredRuns));Assert.That(allMoRods.Count,Is.EqualTo(2*requiredRuns));
                Assert.That(allMoBait.Count,Is.EqualTo(24*requiredRuns));Assert.That(allMoFish.Count,Is.EqualTo(5*requiredRuns));
                Assert.That(allMoCatchIds.Count,Is.EqualTo(5*requiredRuns));Assert.That(allMoNonces.Count,Is.EqualTo(5*requiredRuns));
                Assert.That(allMoMaps.Concat(allMoGrids).Concat(allMoAvatars).Concat(allMoRods).Concat(allMoBait).Concat(allMoFish).All(SEntMan.Deleted),Is.True);
                Assert.That(allMoCrates.Count,Is.EqualTo(requiredRuns));
                CheckStationReward();
                if(claimFragments)
                    Assert.That(parkedRewards.Keys,Is.EquivalentTo(allMoCrates.Append(reward)));
                Assert.That(lifecycle.TryGetFirstEligibleReceipts(station,out var allEarned),Is.True);
                Assert.That(allEarned,Is.EqualTo(priorMo));
            });
            if(claimFragments)
            {
                await CloseConsole();await WalkCells([(1,2)]);
                Assert.That(await ExecuteFamilyVerb("fishing-research-assemble-verb",expected:true),Is.True);
                await Pair.RunTicksSync(5);await Pair.RunUntilSynced();
                await Server.WaitAssertion(()=>
                {
                    Assert.That(familyFragments.Count,Is.EqualTo(10));
                    Assert.That(familyFragments.All(SEntMan.Deleted),Is.True);
                    Assert.That(FamilyArtifacts(FishingResearchLifecycleSystem.FirstFragmentId),Is.Empty);
                    familyBlueprint=FamilyArtifacts(FishingResearchLifecycleSystem.FirstBlueprintId).Single();
                    Assert.That(SComp<TransformComponent>(familyBlueprint).ParentUid,Is.EqualTo(grid));
                    Assert.That(containers.TryGetContainingContainer(familyBlueprint,out _),Is.False);
                    AssertFamilyDefinedButNotGranted();
                });
                // The exact full original blueprint exists, but is not yet registered. Observe the
                // actual native recipe catalogue before applying it, not a local preview or registry flag.
                await PressTarget(ContentKeyFunctions.ActivateItemInWorld,familyBench);
                await Pair.RunTicksSync(20);await Pair.RunUntilSynced();
                NetEntity netLockedBench=default;
                await Server.WaitAssertion(()=>
                {
                    netLockedBench=SEntMan.GetNetEntity(familyBench);
                    Assert.That(ui.IsUiOpen(familyBench,LatheUiKey.Key,body),Is.True);
                    AssertFamilyDefinedButNotGranted();
                });
                await Client.WaitAssertion(()=>
                {
                    var clientUi=CEntMan.System<SharedUserInterfaceSystem>();
                    Assert.That(clientUi.TryGetUiState<LatheUpdateState>(CEntMan.GetEntity(netLockedBench),LatheUiKey.Key,out var state),Is.True);
                    Assert.That(state!.Recipes.Any(recipe=>FishingResearchLifecycleSystem.FirstFamilyRecipes.Contains(recipe.Id)),Is.False);
                    var menu=Client.ResolveDependency<IUserInterfaceManager>().WindowRoot.Children.OfType<LatheMenu>().Single(w=>w.IsOpen);
                    var status=CatalogueControls(menu).OfType<RichTextLabel>().Single(label=>label.Name=="FishingMudwaterCatalogue");
                    Assert.That(status.VisibleInTree,Is.True);
                    Assert.That(status.GetMessage(),Is.EqualTo(Loc.GetString("fishing-research-catalogue",("available",0),("total",4))));
                });
                await Client.WaitPost(()=>
                {
                    Assert.That(CEntMan.System<SharedUserInterfaceSystem>().TryGetOpenUi(CEntMan.GetEntity(netLockedBench),LatheUiKey.Key,out var panel),Is.True);
                    panel!.Close();
                });
                await Pair.RunTicksSync(10);await Pair.RunUntilSynced();
                await Server.WaitAssertion(()=>Assert.That(ui.IsUiOpen(familyBench,LatheUiKey.Key,body),Is.False));
                Assert.That(await ExecuteFamilyVerb("fishing-research-assemble-verb",expected:false),Is.False);
                // A raw counterfeit is a negative fixture only. The same prototype and native
                // held-item use must not substitute for the registered original ten-fragment UID.
                EntityUid counterfeit=default;
                await Server.WaitAssertion(()=>counterfeit=SSpawnAtPosition(FishingResearchLifecycleSystem.FirstBlueprintId,AtStation(1,2)));
                await Pair.RunTicksSync(3);await Pair.RunUntilSynced();
                Assert.That(counterfeit,Is.Not.EqualTo(familyBlueprint));
                await PressTarget(EngineKeyFunctions.Use,counterfeit);
                await Pair.RunTicksSync(5);await Pair.RunUntilSynced();
                await Server.WaitAssertion(()=>Assert.That(hands.GetActiveItem(body),Is.EqualTo(counterfeit)));
                await PressTarget(EngineKeyFunctions.Use,familyBench);
                await Pair.RunTicksSync(8);await Pair.RunUntilSynced();
                await Server.WaitAssertion(()=>
                {
                    Assert.That(hands.GetActiveItem(body),Is.EqualTo(counterfeit));
                    Assert.That(SEntMan.Deleted(counterfeit)||SEntMan.Deleted(familyBlueprint),Is.False);
                    Assert.That(containers.TryGetContainingContainer(familyBlueprint,out _),Is.False);
                    foreach(var id in FishingResearchLifecycleSystem.FirstFamilyRecipes)
                        Assert.That(lifecycle.FirstFamilyAllowsRecipe(familyBench,SProtoMan.Index<LatheRecipePrototype>(id)),Is.False,id);
                });
                await TapBinding(ContentKeyFunctions.Drop);
                await Pair.RunTicksSync(5);await Pair.RunUntilSynced();
                await Server.WaitAssertion(()=>
                {
                    Assert.That(containers.TryGetContainingContainer(counterfeit,out _),Is.False);
                    SEntMan.DeleteEntity(counterfeit); // test-created negative fixture only
                    Assert.That(SEntMan.Deleted(counterfeit),Is.True);
                    AssertFamilyDefinedButNotGranted();
                });
                await PressTarget(EngineKeyFunctions.Use,familyBlueprint);
                await Pair.RunTicksSync(5);await Pair.RunUntilSynced();
                await Server.WaitAssertion(()=>Assert.That(hands.GetActiveItem(body),Is.EqualTo(familyBlueprint)));
                // The exact earned original is used via native held-item interaction, not a
                // research API, spoofed disk, fixture registration, or direct station flag.
                await Pair.RunTicksSync(Pair.SecondsToTicks(2));await Pair.RunUntilSynced();
                await PressTarget(EngineKeyFunctions.Use,familyBench);
                await Pair.RunTicksSync(10);await Pair.RunUntilSynced();
                await Server.WaitAssertion(()=>
                {
                    Assert.That(SEntMan.Deleted(familyBlueprint),Is.True);
                    Assert.That(FamilyArtifacts(FishingResearchLifecycleSystem.FirstBlueprintId),Is.Empty);
                    var benchLathe=SEntMan.System<LatheSystem>();
                    foreach(var id in FishingResearchLifecycleSystem.FirstFamilyRecipes)
                    {
                        Assert.That(benchLathe.GetAvailableRecipes(familyBench,SComp<LatheComponent>(familyBench)).Any(x=>x.Id==id),Is.True,id);
                        Assert.That(lifecycle.FirstFamilyAllowsRecipe(familyBench,SProtoMan.Index<LatheRecipePrototype>(id)),Is.True,id);
                    }
                    Assert.That(lifecycle.TryGetFirstEligibleReceipts(station,out var unchanged),Is.True);
                    Assert.That(unchanged,Is.EqualTo(priorMo));
                    familyUnlocked=true;
                });
                await WalkCells([(1,1)]);
                await LateStationPlayerPaysNativeFour();
            }
            // Native RoundRestartCleanup, not clearing a dictionary in the fixture.
            var completedRound=ticker.RoundId;
            await Server.WaitPost(()=>ticker.RestartRound());
            await Pair.RunTicksSync(8);
            await Server.WaitAssertion(()=>
            {
                Assert.That(ticker.RoundId,Is.Not.EqualTo(completedRound));
                Assert.That(lifecycle.TryGetStationRunReceipts(station,out var reset),Is.False);
                Assert.That(reset,Is.Empty);
                Assert.That(lifecycle.TryGetRunReceiptProgress(server,out _),Is.False);
                AssertFamilyDefinedButNotGranted();
                Stage("actual native round cleanup retired old station registration and all receipts; no retained artifact or recipe grant");
            });
        }
        finally
        {
            await Client.WaitPost(()=>Client.ResolveDependency<IInputManager>().ReleaseAllKeys());
            Stage("standard controlled teardown requested (not success marker)");
            if(ticker.RunLevel==GameRunLevel.InRound)
                await Server.WaitPost(()=>ticker.RestartRound());
            Stage("standard teardown returned");
            TestContext.AddTestAttachment(tracePath,"Flushed controlled Texas basic payout stage observations");
        }
        EntityCoordinates AtStation(int x,int y)=>new(grid,new Vector2(x+.5f,y+.5f));
        EntityUid[] HubDevices()=>claimFragments ? [server,console,pod,byteforge,gravityGenerator,familyBench,familySilo,familyResearch] : [server,console,pod,byteforge,gravityGenerator];
        void AssertFamilyDefinedButNotGranted()
        {
            Assert.That(lifecycle.TryGetConfiguredFirstFamily(out var family), Is.True);
            Assert.That(family.RequiredDistinctReceipts, Is.EqualTo(10));
            Assert.That(family.Recipes.Select(x => x.Id), Is.EqualTo(FishingResearchLifecycleSystem.FirstFamilyRecipes));
            Assert.That(SProtoMan.TryIndex<FishingStationResearchFamilyPrototype>(FishingResearchLifecycleSystem.FirstFamilyId, out var authored), Is.True);
            Assert.That(authored, Is.SameAs(family));
            Assert.That(SProtoMan.TryIndex<EntityPrototype>(FishingResearchLifecycleSystem.FirstFragmentId, out _), Is.True);
            Assert.That(SProtoMan.TryIndex<EntityPrototype>(FishingResearchLifecycleSystem.FirstBlueprintId, out _), Is.True);

            // Authored prototypes are not issued originals. No player in these lifecycle/
            // account phases has claimed a fragment or applied an earned blueprint.
            var artifacts = SEntMan.AllEntityQueryEnumerator<MetaDataComponent>();
            HashSet<EntityUid> liveArtifacts = [];
            while (artifacts.MoveNext(out var artifact, out var metadata))
                if ((metadata.EntityPrototype?.ID is FishingResearchLifecycleSystem.FirstFragmentId or FishingResearchLifecycleSystem.FirstBlueprintId) && !SEntMan.IsQueuedForDeletion(artifact))
                    liveArtifacts.Add(artifact);
            var expectedArtifacts=familyFragments.Where(uid=>!SEntMan.Deleted(uid)).ToHashSet();
            if (familyBlueprint.IsValid()&&!SEntMan.Deleted(familyBlueprint)) expectedArtifacts.Add(familyBlueprint);
            Assert.That(liveArtifacts,Is.EquivalentTo(expectedArtifacts),"Only the exact earned original physical UIDs may exist.");

            var lathes = SEntMan.AllEntityQueryEnumerator<LatheComponent>();
            var latheSystem = SEntMan.System<LatheSystem>();
            while (lathes.MoveNext(out var lathe, out var component))
                if (!SEntMan.IsQueuedForDeletion(lathe))
                    Assert.That(latheSystem.GetAvailableRecipes(lathe, component).Any(x => FishingResearchLifecycleSystem.FirstFamilyRecipes.Contains(x.Id)),
                        Is.False, $"F1 recipe available without the original blueprint: {lathe}");
        }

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
            if(!familyUnlocked) AssertFamilyDefinedButNotGranted();
        }
        void CheckNoStationReceipt()
        {
            Assert.That(lifecycle.TryGetStationRunReceipts(station,out var history),Is.True);
            Assert.That(history,Is.Empty);
            Assert.That(lifecycle.TryGetRunReceiptProgress(server,out _),Is.False);
        }
        void CheckBeforeMudwater()
        {
            StationOwner();
            Assert.That(lifecycle.TryGetStationRunReceipts(station,out var receipts),Is.True);
            Assert.That(receipts,Is.EqualTo(priorMo));
            Assert.That(lifecycle.TryGetRunReceiptProgress(server,out _),Is.False);
            Assert.That(SGameTiming.TimeScale,Is.EqualTo(1f));
            Assert.That(run.Points,Is.EqualTo(priorMo.Count==0 ? texasPoints : moBeforePoints));
            Assert.That(texasPoints,Is.EqualTo(1));
            Assert.That(AccountPoints(),Is.EqualTo(priorMo.Count==0 ? texasAccount : moBeforeAccount));
            Assert.That(run.DomainMapUid,Is.Null);
            Assert.That(run.CurrentDomain,Is.Null);
            Assert.That(DomainMaps(),Is.Empty);
            Assert.That(SEntMan.Deleted(domainMap),Is.True);
            CheckStationReward();
        }
        HashSet<EntityUid> FamilyArtifacts(string proto)
        {
            HashSet<EntityUid> found=[];
            var query=SEntMan.AllEntityQueryEnumerator<MetaDataComponent,TransformComponent>();
            while(query.MoveNext(out var uid,out var meta,out var xform))
                if(meta.EntityPrototype?.ID==proto && xform.MapUid==map && xform.GridUid==grid && !SEntMan.IsQueuedForDeletion(uid))
                    found.Add(uid);
            return found;
        }

        async Task<bool> ExecuteFamilyVerb(string key,bool expected)
        {
            NetEntity netBench=default;string text=string.Empty;
            await Server.WaitAssertion(()=>
            {
                Assert.That(interactions.InRangeUnobstructed(body,familyBench),Is.True);
                Assert.That(lifecycle.TryGetWorkbenchRegistration(familyBench,out var site),Is.True);
                Assert.That(site.Station,Is.EqualTo(station));
                netBench=SEntMan.GetNetEntity(familyBench);text=Loc.GetString(key);
            });
            Verb? offer=null;bool responseSeen=false;
            var requestId=++moVerbRequestId;
            Action<VerbsResponseEvent> handler=message=>
            {
                if(message.Entity!=netBench||message.RequestId!=requestId)return;
                responseSeen=true;
                offer=message.Verbs?.Where(v=>v is AlternativeVerb&&!v.Disabled&&!v.ClientExclusive&&v.Text==text).SingleOrDefault();
            };
            await Client.WaitPost(()=>
            {
                var system=CEntMan.System<Content.Client.Verbs.VerbSystem>();
                system.OnVerbsResponse+=handler;
                system.GetVerbs(netBench,Client.AttachedEntity!.Value,[typeof(AlternativeVerb)],out _,requestId:requestId);
            });
            try
            {
                for(var i=0;i<30;i++)
                {
                    await Pair.RunTicksSync(1);var received=false;
                    await Client.WaitPost(()=>received=responseSeen);
                    if(received)break;
                }
                await Client.WaitAssertion(()=>
                {
                    Assert.That(responseSeen,Is.True,"Actual correlated family verb response absent.");
                    Assert.That(offer!=null,Is.EqualTo(expected));
                });
                if(offer==null)return false;
                await Client.WaitPost(()=>CEntMan.System<Content.Client.Verbs.VerbSystem>().ExecuteVerb(netBench,offer!));
                await Pair.RunTicksSync(10);await Pair.RunUntilSynced();
                return true;
            }
            finally { await Client.WaitPost(()=>CEntMan.System<Content.Client.Verbs.VerbSystem>().OnVerbsResponse-=handler); }
        }

        async Task WaitOrdinaryMoCooldown()
        {
            var ready=false;var beforeBoundary=false;
            for(var batch=0;batch<24&&!ready;batch++)
            {
                var ticks=1;
                await Server.WaitAssertion(()=>
                {
                    CheckBeforeMudwater();
                    var remain=cooldownEnd-SGameTiming.CurTime;
                    if(remain>TimeSpan.Zero)
                    {
                        Assert.That(run.State,Is.EqualTo(BitrunningServerState.CoolingDown));
                        Assert.That(run.CooldownEndTime,Is.EqualTo(cooldownEnd));
                        var remainingTicks=(int)Math.Ceiling(remain.TotalSeconds/SGameTiming.TickPeriod.TotalSeconds);
                        if(remainingTicks>3)ticks=Math.Min(Pair.SecondsToTicks(10),remainingTicks-2);
                        else { beforeBoundary=true;ticks=3; }
                    }
                    else if(run.State==BitrunningServerState.Ready)
                    {
                        Assert.That(run.CooldownEndTime,Is.EqualTo(TimeSpan.Zero));ready=true;
                        Assert.That(lifecycle.TryGetFirstEligibility(station,out var released),Is.True);
                        Assert.That(released.Phase,Is.EqualTo(FishingFirstEligibilityPhase.Available));
                        Assert.That(released.LastNativeReadyAt,Is.GreaterThanOrEqualTo(cooldownEnd));
                    }
                    else
                    {
                        Assert.That(run.State,Is.EqualTo(BitrunningServerState.CoolingDown));
                        Assert.That(SGameTiming.CurTime-cooldownEnd,Is.LessThanOrEqualTo(TimeSpan.FromSeconds(1)));
                    }
                });
                if(!ready)await Pair.RunTicksSync(ticks);
            }
            Assert.That(beforeBoundary,Is.True);Assert.That(ready,Is.True);
            await Pair.RunUntilSynced();
            var uiReady=false;
            for(var sample=0;sample<=8&&!uiReady;sample++)
            {
                await Client.WaitAssertion(()=>
                {
                    var cUi=CEntMan.System<SharedUserInterfaceSystem>();
                    Assert.That(cUi.TryGetUiState<QuantumConsoleBoundUiState>(CEntMan.GetEntity(netConsole),QuantumConsoleUiKey.Key,out var state),Is.True);
                    Assert.That(state!.Server,Is.EqualTo(netServer));Assert.That(state.ServerPoints,Is.EqualTo(moBeforePoints));
                    uiReady=state.State==BitrunningServerState.Ready;
                });
                if(!uiReady){await Pair.RunTicksSync(Pair.SecondsToTicks(.25f));await Pair.RunUntilSynced();}
            }
            Assert.That(uiReady,Is.True);
        }

        async Task LateStationPlayerPaysNativeFour()
        {
            var connected=false;ICommonSession? lateSession=null;
            EntityUid lateBody=default,lateMind=default,lateCard=default;
            NetEntity netLateBody=default,netBench=default,netSilo=default;
            FishingWorkbenchBoardPrintProbeComponent output=null!;
            HashSet<EntityUid> produced=[];
            Dictionary<string,EntityUid> paidParts=[];
            HashSet<EntityUid> splitSheetInputs=[];
            await using var other=await PoolManager.GetServerClient(new PoolSettings
            {
                Connected=false,Fresh=true,Destructive=true,Map=PoolManager.TestMap,
            });
            IEntityManager LateEntities()=>other.Client.ResolveDependency<IEntityManager>();
            async Task Pump(int count)
            {
                for(var i=0;i<count;i++)
                {
                    await Pair.RunTicksSync(1);
                    if(connected){await other.Client.WaitRunTicks(1);await other.Client.WaitIdleAsync();}
                }
            }
            async Task Sync()
            {
                var start=Server.Timing.CurTick;
                var timing=(IClientGameTiming)other.Client.Timing;
                for(var i=0;i<240&&timing.LastRealTick<start;i++)await Pump(1);
                Assert.That(timing.LastRealTick,Is.GreaterThanOrEqualTo(start));
            }
            async Task WaitServer(Func<bool> predicate,string reason)
            {
                for(var i=0;i<240;i++)
                {
                    await Pump(2);var done=false;await Server.WaitPost(()=>done=predicate());if(done)return;
                }
                Assert.Fail(reason);
            }
            async Task LateTarget(BoundKeyFunction key,NetEntity target)
            {
                async Task Send(BoundKeyState state)
                {
                    await other.Client.WaitPost(()=>
                    {
                        var cEnt=LateEntities();
                        var cursor=cEnt.GetEntity(target);
                        var actor=cEnt.GetEntity(netLateBody);
                        Assert.That(other.Client.AttachedEntity,Is.EqualTo(actor));
                        var input= cEnt.System<Robust.Client.GameObjects.InputSystem>();
                        var manager=other.Client.ResolveDependency<IInputManager>();
                        var timing=(IClientGameTiming)other.Client.Timing;
                        var message=new ClientFullInputCmdMessage(timing.CurTick,timing.TickFraction,manager.NetworkBindMap.KeyFunctionID(key))
                        {State=state,Coordinates=cEnt.GetComponent<TransformComponent>(cursor).Coordinates,Uid=cursor};
                        input.HandleInputCommand(other.Client.Session,key,message);
                    });
                }
                await Pump(3);await Send(BoundKeyState.Down);
                try{await Pump(3);}finally{await Send(BoundKeyState.Up);}
                await Pump(15);await Sync();
            }
            void LateAuthority()
            {
                Assert.That(lateSession!.UserId,Is.Not.EqualTo(owner.UserId));
                Assert.That(lateSession.AttachedEntity,Is.EqualTo(lateBody));
                Assert.That(mobState.IsAlive(lateBody),Is.True);
                Assert.That(minds.TryGetMind(lateBody,out var actual,out var m),Is.True);
                Assert.That(actual,Is.EqualTo(lateMind));Assert.That(m!.OwnedEntity,Is.EqualTo(lateBody));
                Assert.That(m.CurrentEntity,Is.EqualTo(lateBody));Assert.That(m.IsVisitingEntity,Is.False);
                Assert.That(stations.GetOwningStation(lateBody),Is.EqualTo(station));
                Assert.That(accounts.GetPointComp(lateBody)?.Owner,Is.EqualTo(lateCard));
                Assert.That(accounts.GetPointComp(lateBody)!.Value.Comp?.Points??0u,Is.Zero);
                Assert.That(lifecycle.TryGetFirstEligibleReceipts(station,out var unchanged),Is.True);
                Assert.That(unchanged,Is.EqualTo(priorMo));
                Assert.That(unchanged.All(x=>x.User!=lateSession.UserId),Is.True);
            }
            int Amount(EntityUid machine,string id)=>SEntMan.System<SharedMaterialStorageSystem>().GetMaterialAmount(machine,id,localOnly:true);
            void Stock(int ls,int lg,int lp,int ss,int sg,int sp)
            {
                Assert.That(Amount(familyBench,"Steel"),Is.EqualTo(ls));Assert.That(Amount(familyBench,"Glass"),Is.EqualTo(lg));Assert.That(Amount(familyBench,"Plastic"),Is.EqualTo(lp));
                Assert.That(Amount(familySilo,"Steel"),Is.EqualTo(ss));Assert.That(Amount(familySilo,"Glass"),Is.EqualTo(sg));Assert.That(Amount(familySilo,"Plastic"),Is.EqualTo(sp));
            }
            // This is the existing controlled physical-sheet fixture, not a claim that the late
            // player's normal job obtained these resources or toggled a player-facing silo switch.
            void InsertSplitFixtureSheets(params (EntityUid Machine,string Name,int Count)[] lots)
            {
                var storage=SEntMan.System<SharedMaterialStorageSystem>();
                foreach(var (machine,name,count) in lots)
                    for(var i=0;i<count;i++)
                    {
                        var sheet=SSpawnAtPosition(name,AtStation(1,2));
                        Assert.That(splitSheetInputs.Add(sheet),Is.True);
                        Assert.That(SComp<ApcPowerReceiverComponent>(machine).Powered,Is.True);
                        Assert.That(storage.TryInsertMaterialEntity(lateBody,sheet,machine),Is.True);
                        Assert.That(SEntMan.IsQueuedForDeletion(sheet),Is.True);
                    }
            }
            void CheckNativeSplitLink(bool powered)
            {
                var siloPower=SComp<ApcPowerReceiverComponent>(familySilo);
                var benchPower=SComp<ApcPowerReceiverComponent>(familyBench);
                Assert.That(siloPower.NeedsPower&&benchPower.NeedsPower,Is.True);
                Assert.That(siloPower.PowerDisabled,Is.EqualTo(!powered));
                Assert.That(siloPower.Powered,Is.EqualTo(powered));
                Assert.That(benchPower.Powered&&!benchPower.PowerDisabled,Is.True);
                Assert.That(SComp<OreSiloClientComponent>(familyBench).Silo,Is.EqualTo(familySilo));
                Assert.That(SComp<OreSiloComponent>(familySilo).Clients,Does.Contain(familyBench));
                Assert.That(SEntMan.System<SharedOreSiloSystem>().CanTransmitMaterials(familySilo,familyBench),Is.EqualTo(powered));
            }
            async Task LateAssemblyWithObservedWire(EntityUid rig,NetEntity netRig,Dictionary<FishingRigSlot,EntityUid> mounts)
            {
                var depot=SEntMan.System<FishingDepotSystem>();
                var rigs=SEntMan.System<FishingRigSystem>();
                F1NativeDepotViewProbeComponent probe=null!;
                Verb? offer=null;var response=false;var requestId=++moVerbRequestId;
                string expectedVerb=string.Empty;
                await Server.WaitAssertion(()=>expectedVerb=Loc.GetString("fishing-depot-assembly-verb"));
                Action<VerbsResponseEvent> handler=message=>
                {
                    if(message.Entity!=netBench||message.RequestId!=requestId)return;
                    response=true;
                    offer=message.Verbs?.Where(v=>v is AlternativeVerb&&!v.Disabled&&!v.ClientExclusive&&v.Text==expectedVerb).SingleOrDefault();
                };
                await other.Client.WaitPost(()=>
                {
                    probe=LateEntities().AddComponent<F1NativeDepotViewProbeComponent>(LateEntities().GetEntity(netBench));
                    var verbs=LateEntities().System<Content.Client.Verbs.VerbSystem>();
                    verbs.OnVerbsResponse+=handler;
                    verbs.GetVerbs(netBench,other.Client.AttachedEntity!.Value,[typeof(AlternativeVerb)],out _,requestId:requestId);
                });
                try
                {
                    for(var i=0;i<30;i++)
                    {
                        await Pump(1);var seen=false;await other.Client.WaitPost(()=>seen=response);if(seen)break;
                    }
                    await other.Client.WaitAssertion(()=>{Assert.That(response,Is.True);Assert.That(offer,Is.Not.Null);});
                    await other.Client.WaitPost(()=>LateEntities().System<Content.Client.Verbs.VerbSystem>().ExecuteVerb(netBench,offer!));
                    await Pump(10);await Sync();
                }
                finally{await other.Client.WaitPost(()=>LateEntities().System<Content.Client.Verbs.VerbSystem>().OnVerbsResponse-=handler);}
                await Server.WaitAssertion(()=>Assert.That(ui.IsUiOpen(familyBench,FishingDepotUiKey.Workbench,lateBody),Is.True));

                async Task<FishingDepotViewMessage> AwaitView(ulong binding,uint ack,bool operation)
                {
                    FishingDepotViewMessage? confirmed=null;
                    for(var i=0;i<60&&confirmed==null;i++)
                    {
                        await Pump(2);
                        await other.Client.WaitPost(()=>
                        {
                            var actual=operation?probe.LastOperation:probe.Last;
                            if(actual is {Binding:>0}&&(binding==0||actual.Binding==binding)&&actual.Acknowledged==ack)
                                confirmed=actual;
                        });
                    }
                    Assert.That(confirmed,Is.Not.Null,"Actual owner-specific native depot view/ack did not arrive.");
                    if(operation)Assert.That(confirmed!.OperationResult,Is.EqualTo(FishingDepotResult.Success));
                    return confirmed!;
                }
                var view=await AwaitView(0,0,false);
                Assert.That(view.Snapshot.Status,Is.EqualTo(FishingDepotResult.Success));
                async Task Send(FishingDepotCommand kind,NetEntity? item=null,FishingRigSlot? slot=null)
                {
                    var before=view;var sequence=before.Acknowledged+1;
                    await other.Client.WaitPost(()=>LateEntities().System<SharedUserInterfaceSystem>().ClientSendUiMessage(
                        LateEntities().GetEntity(netBench),FishingDepotUiKey.Workbench,
                        new FishingDepotCommandMessage(before.Binding,sequence,kind,item,slot,
                            before.Snapshot.InventoryGeneration,before.Snapshot.DraftId,before.Snapshot.Revision,before.Snapshot.ReadyTicket)));
                    view=await AwaitView(before.Binding,sequence,true);
                    await Server.WaitAssertion(()=>
                    {
                        var read=depot.GetSnapshot(lateBody,familyBench);
                        Assert.That(view.Snapshot.DraftId,Is.EqualTo(read.DraftId));Assert.That(view.Snapshot.Revision,Is.EqualTo(read.Revision));
                        Assert.That(view.Snapshot.ReadyTicket,Is.EqualTo(read.ReadyTicket));Assert.That(view.Snapshot.SelectedRig,Is.EqualTo(read.SelectedRig));
                        Assert.That(view.Snapshot.Status,Is.EqualTo(read.Status));
                    });
                }
                void AssertDraftUnmoved()
                {
                    Assert.That(containers.GetContainer(familyRack,FishingDepotSystem.RodsContainer).ContainedEntities,Is.EquivalentTo(new[]{rig}));
                    Assert.That(containers.GetContainer(familyRack,FishingDepotSystem.StockContainer).ContainedEntities,Is.EquivalentTo(mounts.Values));
                    Assert.That(containers.GetContainer(familyRack,FishingDepotSystem.ReadyContainer).ContainedEntities,Is.Empty);
                    foreach(var slot in mounts.Keys)Assert.That(rigs.GetInstalledPart(rig,slot),Is.Null);
                }
                await Send(FishingDepotCommand.Begin,netRig);
                await Server.WaitAssertion(AssertDraftUnmoved);
                Assert.That(view.Snapshot.DraftId,Is.Not.Zero);Assert.That(view.Snapshot.SelectedRig,Is.EqualTo(netRig));
                var stage=0u;
                foreach(var slot in new[]{FishingRigSlot.Body,FishingRigSlot.Reel,FishingRigSlot.Line,FishingRigSlot.Terminal,FishingRigSlot.Float})
                {
                    NetEntity part=default;await Server.WaitAssertion(()=>part=SEntMan.GetNetEntity(mounts[slot]));
                    await Send(FishingDepotCommand.Stage,part,slot);
                    Assert.That(view.Snapshot.Revision,Is.EqualTo(++stage));
                    Assert.That(view.Snapshot.DraftComplete,Is.EqualTo(stage==5));
                    await Server.WaitAssertion(AssertDraftUnmoved);
                }
                await Send(FishingDepotCommand.Commit);
                Assert.That(view.Snapshot.ReadyOutput,Is.EqualTo(netRig));Assert.That(view.Snapshot.ReadyTicket,Is.Not.Zero);
                await Server.WaitAssertion(()=>
                {
                    Assert.That(containers.GetContainer(familyRack,FishingDepotSystem.RodsContainer).ContainedEntities,Is.Empty);
                    Assert.That(containers.GetContainer(familyRack,FishingDepotSystem.StockContainer).ContainedEntities,Is.Empty);
                    Assert.That(containers.GetContainer(familyRack,FishingDepotSystem.ReadyContainer).ContainedEntities,Is.EquivalentTo(new[]{rig}));
                    foreach(var (slot,item) in mounts)Assert.That(rigs.GetInstalledPart(rig,slot),Is.EqualTo(item));
                });
                await Send(FishingDepotCommand.Collect,netRig);
                Assert.That(view.Snapshot.ReadyTicket,Is.Zero);Assert.That(view.Snapshot.ReadyOutput,Is.Null);
                await Server.WaitAssertion(()=>
                {
                    Assert.That(hands.IsHolding(lateBody,rig),Is.True);
                    foreach(var (slot,item) in mounts)Assert.That(rigs.GetInstalledPart(rig,slot),Is.EqualTo(item));
                    Assert.That(containers.GetContainer(familyRack,FishingDepotSystem.ReadyContainer).ContainedEntities,Is.Empty);
                });
                await other.Client.WaitPost(()=>
                {
                    Assert.That(LateEntities().System<SharedUserInterfaceSystem>().TryGetOpenUi(LateEntities().GetEntity(netBench),FishingDepotUiKey.Workbench,out var panel),Is.True);
                    panel!.Close();
                });
                await Pump(8);await Sync();
            }
            try
            {
                // Connect after the real original blueprint has already unlocked shared knowledge.
                await other.Client.Connect(Server);connected=true;
                await WaitServer(()=>
                {
                    lateSession=Server.ResolveDependency<IPlayerManager>().Sessions.SingleOrDefault(p=>p.UserId!=owner.UserId&&p.Status==SessionStatus.InGame);
                    return lateSession!=null;
                },"Distinct real late network client did not connect.");
                await Server.WaitAssertion(()=>
                {
                    Assert.That(lateSession!.AttachedEntity,Is.Null);
                    ticker.PlayerJoinGame(lateSession,silent:true);
                });
                await Pump(4);
                await Server.WaitAssertion(()=>
                {
                    Assert.That(lateSession!.AttachedEntity,Is.Null);
                    lateBody=SSpawnAtPosition("MobHuman",AtStation(1,2));
                    lateCard=SSpawnAtPosition("PassengerIDCard",AtStation(1,2));
                    var uniform=SSpawnAtPosition("ClothingUniformJumpsuitColorGrey",AtStation(1,2));
                    Assert.That(inventory.TryEquip(lateBody,uniform,"jumpsuit"),Is.True);
                    Assert.That(inventory.TryEquip(lateBody,lateCard,"id"),Is.True);
                    var created=minds.CreateMind(lateSession.UserId,"Late F1 payer");lateMind=created.Owner;
                    minds.TransferTo(lateMind,lateBody,mind:created.Comp);
                    netLateBody=SEntMan.GetNetEntity(lateBody);netBench=SEntMan.GetNetEntity(familyBench);netSilo=SEntMan.GetNetEntity(familySilo);
                    LateAuthority();
                    Stock(0,0,0,0,0,0);
                    // The native link migrates all existing local material balances into the silo.
                    // Begin with only remote original inputs, then actually link via the late BUI.
                    Assert.That(SComp<OreSiloClientComponent>(familyBench).Silo,Is.Null);
                    InsertSplitFixtureSheets((familySilo,"SheetSteel1",1),(familySilo,"SheetPlastic1",2));
                    Stock(0,0,0,100,0,200);
                    Assert.That(splitSheetInputs.Count,Is.EqualTo(3));
                    output=SEntMan.AddComponent<FishingWorkbenchBoardPrintProbeComponent>(familyBench);
                    Assert.That(output.Count,Is.Zero);
                });
                await other.Client.WaitPost(()=>other.Client.ResolveDependency<IStateManager>().RequestStateChange<GameplayState>());
                await Pump(12);await Sync();
                await other.Client.WaitAssertion(()=>Assert.That(other.Client.AttachedEntity,Is.EqualTo(LateEntities().GetEntity(netLateBody))));
                await LateTarget(ContentKeyFunctions.ActivateItemInWorld,netSilo);
                await Server.WaitAssertion(()=>Assert.That(ui.IsUiOpen(familySilo,OreSiloUiKey.Key,lateBody),Is.True));
                await other.Client.WaitPost(()=>LateEntities().System<SharedUserInterfaceSystem>().ClientSendUiMessage(
                    LateEntities().GetEntity(netSilo),OreSiloUiKey.Key,new ToggleOreSiloClientMessage(netBench)));
                await Pump(10);await Sync();
                await Server.WaitAssertion(()=>
                {
                    LateAuthority();CheckNativeSplitLink(powered:true);
                    Stock(0,0,0,100,0,200);
                    Assert.That(splitSheetInputs.All(SEntMan.Deleted),Is.True);
                    var storage=SEntMan.System<SharedMaterialStorageSystem>();
                    Assert.That(storage.GetMaterialAmount(familyBench,"Steel"),Is.EqualTo(100));
                    Assert.That(storage.GetMaterialAmount(familyBench,"Glass"),Is.Zero);
                    Assert.That(storage.GetMaterialAmount(familyBench,"Plastic"),Is.EqualTo(200));
                    Mark($"distinct late body={lateBody} actual silo BUI link accepted; zero local stock, three original physical silo sheets retired; remote steel100/glass0/plastic200");
                });
                await other.Client.WaitPost(()=>
                {
                    Assert.That(LateEntities().System<SharedUserInterfaceSystem>().TryGetOpenUi(LateEntities().GetEntity(netSilo),OreSiloUiKey.Key,out var panel),Is.True);panel!.Close();
                });
                await Pump(10);await Sync();
                // Same actual receiver-off comparator as FishingWorkbenchStationProgressionTest.
                // A material silo has no ordinary PowerSwitch verb. This controlled power seam is
                // not a player action or a material seed. Keep the actual link, powered bench and
                // original finite net; let normal simulation report the receiver state.
                await Server.WaitAssertion(()=>
                {
                    Assert.That(ui.IsUiOpen(familySilo,OreSiloUiKey.Key,lateBody),Is.False);
                    CheckNativeSplitLink(powered:true);
                    SEntMan.System<PowerReceiverSystem>().SetPowerDisabled(familySilo,true);
                });
                await WaitServer(()=>!SComp<ApcPowerReceiverComponent>(familySilo).Powered,
                    "Actual linked silo receiver did not go offline for the controlled physical local insertion.");
                await Server.WaitAssertion(()=>
                {
                    LateAuthority();CheckNativeSplitLink(powered:false);
                    Stock(0,0,0,100,0,200);
                    InsertSplitFixtureSheets((familyBench,"SheetSteel1",1),(familyBench,"SheetGlass1",1),(familyBench,"SheetPlastic1",2));
                    Stock(100,100,200,100,0,200);
                    Assert.That(splitSheetInputs.Count,Is.EqualTo(7));
                    var storage=SEntMan.System<SharedMaterialStorageSystem>();
                    Assert.That(storage.GetMaterialAmount(familyBench,"Steel"),Is.EqualTo(100));
                    Assert.That(storage.GetMaterialAmount(familyBench,"Glass"),Is.EqualTo(100));
                    Assert.That(storage.GetMaterialAmount(familyBench,"Plastic"),Is.EqualTo(200));
                    Mark($"actual linked silo offline, bench powered; four original physical local sheets accepted; local S100/G100/P200, remote S100/G0/P200; restoring actual receiver");
                    SEntMan.System<PowerReceiverSystem>().SetPowerDisabled(familySilo,false);
                });
                await WaitServer(()=>SComp<ApcPowerReceiverComponent>(familySilo).Powered,
                    "Actual linked silo receiver did not restore power after physical local insertion.");
                await Sync();
                await Server.WaitAssertion(()=>
                {
                    LateAuthority();Stock(100,100,200,100,0,200);
                    CheckNativeSplitLink(powered:true);
                    Assert.That(splitSheetInputs.All(SEntMan.Deleted),Is.True);
                    Assert.That(splitSheetInputs.Count,Is.EqualTo(7));
                    var storage=SEntMan.System<SharedMaterialStorageSystem>();
                    Assert.That(storage.GetMaterialAmount(familyBench,"Steel"),Is.EqualTo(200));
                    Assert.That(storage.GetMaterialAmount(familyBench,"Glass"),Is.EqualTo(100));
                    Assert.That(storage.GetMaterialAmount(familyBench,"Plastic"),Is.EqualTo(400));
                    Assert.That(CheckHubPower(),Is.GreaterThan(0f));
                    Assert.That(output.Count,Is.Zero);
                    Mark("actual powered original silo restored, same native link; seven original physical sheets consumed, exact split S100/G100/P200 + S100/G0/P200, no output, no extra grant; proceed actual late paid queue");
                });
                await LateTarget(ContentKeyFunctions.ActivateItemInWorld,netBench);
                await Server.WaitAssertion(()=>Assert.That(ui.IsUiOpen(familyBench,LatheUiKey.Key,lateBody),Is.True));
                await other.Client.WaitAssertion(()=>
                {
                    var cUi=LateEntities().System<SharedUserInterfaceSystem>();
                    Assert.That(cUi.TryGetUiState<LatheUpdateState>(LateEntities().GetEntity(netBench),LatheUiKey.Key,out var state),Is.True);
                    foreach(var id in FishingResearchLifecycleSystem.FirstFamilyRecipes)
                        Assert.That(state!.Recipes.Any(x=>x.Id==id),Is.True,id);
                    var menu=other.Client.ResolveDependency<IUserInterfaceManager>().WindowRoot.Children.OfType<LatheMenu>().Single(w=>w.IsOpen);
                    var status=CatalogueControls(menu).OfType<RichTextLabel>().Single(label=>label.Name=="FishingMudwaterCatalogue");
                    Assert.That(status.VisibleInTree,Is.True);
                    Assert.That(status.GetMessage(),Is.EqualTo(Loc.GetString("fishing-research-catalogue",("available",4),("total",4))));
                });
                // Actual paid native queue, remote first: Tele consumes remote steel/plastic + local glass;
                // Rear consumes local steel + remote plastic; line/pencil consume the remaining local plastics.
                var expected=new[]{(100,0,200,0,0,100),(0,0,200,0,0,0),(0,0,100,0,0,0),(0,0,0,0,0,0)};
                var index=0;
                foreach(var id in FishingResearchLifecycleSystem.FirstFamilyRecipes)
                {
                    await other.Client.WaitPost(()=>LateEntities().System<SharedUserInterfaceSystem>().ClientSendUiMessage(
                        LateEntities().GetEntity(netBench),LatheUiKey.Key,new LatheQueueRecipeMessage(id,1)));
                    await WaitServer(()=>SComp<LatheComponent>(familyBench).CurrentRecipe?.Id==id&&SComp<LatheComponent>(familyBench).CurrentRecipeActor==lateBody,
                        "Native queue never admitted the distinct late player's paid recipe: "+id);
                    var target=++index;
                    await Server.WaitAssertion(()=>
                    {
                        var (ls,lg,lp,ss,sg,sp)=expected[target-1];Stock(ls,lg,lp,ss,sg,sp);
                        LateAuthority();
                    });
                    await WaitServer(()=>output.Count==target,"Actual paid physical output never appeared: "+id);
                    await Server.WaitAssertion(()=>
                    {
                        Assert.That(output.Count,Is.EqualTo(target));Assert.That(produced.Add(output.Output),Is.True);
                        Assert.That(Id(output.Output),Is.EqualTo(id));Assert.That(SComp<TransformComponent>(output.Output).GridUid,Is.EqualTo(grid));
                        Assert.That(paidParts.TryAdd(id,output.Output),Is.True);
                    });
                }
                await other.Client.WaitPost(()=>LateEntities().System<SharedUserInterfaceSystem>().ClientSendUiMessage(
                    LateEntities().GetEntity(netBench),LatheUiKey.Key,new LatheQueueRecipeMessage(FishingResearchLifecycleSystem.FirstFamilyRecipes[0],1)));
                await Pump(Pair.SecondsToTicks(5));await Sync();
                await Server.WaitAssertion(()=>
                {
                    Stock(0,0,0,0,0,0);LateAuthority();Assert.That(output.Count,Is.EqualTo(4));
                    Assert.That(produced.Count,Is.EqualTo(4));Assert.That(produced.Any(SEntMan.Deleted),Is.False);
                    Assert.That(SComp<LatheComponent>(familyBench).Queue,Is.Empty);Assert.That(SComp<LatheComponent>(familyBench).CurrentRecipe,Is.Null);
                    Assert.That(familyFragments.All(SEntMan.Deleted),Is.True);Assert.That(SEntMan.Deleted(familyBlueprint),Is.True);
                    Assert.That(lifecycle.TryGetFirstEligibleReceipts(station,out var retained),Is.True);Assert.That(retained,Is.EqualTo(priorMo));
                });

                // Starter chassis and Barbed hook are ordinary station starting research, not a
                // new F1 grant. Same distinct late actor pays their real existing costs as well.
                await Server.WaitAssertion(()=>
                {
                    var research=SEntMan.System<ResearchSystem>();
                    Assert.That(research.TryGetClientServer(familyBench,out var linked,out _),Is.True);
                    Assert.That(linked,Is.EqualTo(familyResearch));
                    var lathe=SEntMan.System<LatheSystem>();
                    foreach(var id in new[]{"ArcaneFishingRig","ArcaneFishingTackleHookBarbed"})
                        Assert.That(lathe.GetAvailableRecipes(familyBench,SComp<LatheComponent>(familyBench)).Any(x=>x.Id==id),Is.True,id);
                    var storage=SEntMan.System<SharedMaterialStorageSystem>();
                    foreach(var material in new[]{"SheetSteel1","SheetSteel1","SheetPlastic1"})
                    {
                        var physical=SSpawnAtPosition(material,AtStation(1,2));
                        Assert.That(storage.TryInsertMaterialEntity(lateBody,physical,familySilo),Is.True);
                    }
                    Stock(0,0,0,200,0,100);
                });
                foreach(var recipe in new[]{"ArcaneFishingRig","ArcaneFishingTackleHookBarbed"})
                {
                    await other.Client.WaitPost(()=>LateEntities().System<SharedUserInterfaceSystem>().ClientSendUiMessage(
                        LateEntities().GetEntity(netBench),LatheUiKey.Key,new LatheQueueRecipeMessage(recipe,1)));
                    await WaitServer(()=>SComp<LatheComponent>(familyBench).CurrentRecipe?.Id==recipe&&SComp<LatheComponent>(familyBench).CurrentRecipeActor==lateBody,
                        "Starter recipe did not admit genuine late actor payment: "+recipe);
                    await Server.WaitAssertion(()=>
                    {
                        if(recipe=="ArcaneFishingRig")Stock(0,0,0,100,0,0);else Stock(0,0,0,0,0,0);
                        LateAuthority();
                    });
                    var target=++index;
                    await WaitServer(()=>output.Count==target,"Actual paid starter item not produced: "+recipe);
                    await Server.WaitAssertion(()=>
                    {
                        Assert.That(Id(output.Output),Is.EqualTo(recipe));Assert.That(produced.Add(output.Output),Is.True);
                        Assert.That(paidParts.TryAdd(recipe,output.Output),Is.True);
                        Assert.That(SComp<TransformComponent>(output.Output).GridUid,Is.EqualTo(grid));
                    });
                }
                await other.Client.WaitPost(()=>
                {
                    Assert.That(LateEntities().System<SharedUserInterfaceSystem>().TryGetOpenUi(LateEntities().GetEntity(netBench),LatheUiKey.Key,out var panel),Is.True);
                    panel!.Close();
                });
                await Pump(10);await Sync();
                await Server.WaitAssertion(()=>
                {
                    Assert.That(output.Count,Is.EqualTo(6));Assert.That(produced.Count,Is.EqualTo(6));
                    Assert.That(produced.Any(SEntMan.Deleted),Is.False);Stock(0,0,0,0,0,0);
                    Assert.That(links.ToggleLink(lateBody,familyBench,familyRack,FishingDepotSystem.SourcePort,FishingDepotSystem.SinkPort),Is.True);
                    Assert.That(links.GetLinkedSinks((familyBench,SComp<DeviceLinkSourceComponent>(familyBench)),FishingDepotSystem.SourcePort),Does.Contain(familyRack));
                });
                var rig=paidParts["ArcaneFishingRig"];
                var mounts=new Dictionary<FishingRigSlot,EntityUid>
                {
                    [FishingRigSlot.Body]=paidParts["ArcaneFishingBodyFloatTele"],
                    [FishingRigSlot.Reel]=paidParts["ArcaneFishingTackleReelRearSpin"],
                    [FishingRigSlot.Line]=paidParts["ArcaneFishingTackleLineMono018"],
                    [FishingRigSlot.Terminal]=paidParts["ArcaneFishingTackleHookBarbed"],
                    [FishingRigSlot.Float]=paidParts["ArcaneFishingTackleFloatPencil"],
                };
                NetEntity netRack=default,netRig=default;
                await Server.WaitAssertion(()=>{netRack=SEntMan.GetNetEntity(familyRack);netRig=SEntMan.GetNetEntity(rig);});
                // Actual late client pickup and held-item use on the linked physical rack; never
                // spawn, clone, insert a test part, or alter the production containers directly.
                foreach(var item in mounts.Values.Prepend(rig))
                {
                    NetEntity netItem=default;
                    await Server.WaitAssertion(()=>
                    {
                        Assert.That(hands.GetActiveItem(lateBody),Is.Null);
                        Assert.That(interactions.InRangeUnobstructed(lateBody,item),Is.True);
                        netItem=SEntMan.GetNetEntity(item);
                    });
                    await LateTarget(EngineKeyFunctions.Use,netItem);
                    await Server.WaitAssertion(()=>Assert.That(hands.GetActiveItem(lateBody),Is.EqualTo(item)));
                    await LateTarget(EngineKeyFunctions.Use,netRack);
                    await Server.WaitAssertion(()=>
                    {
                        Assert.That(hands.IsHolding(lateBody,item),Is.False);
                        var bin=containers.GetContainer(familyRack,item==rig?FishingDepotSystem.RodsContainer:FishingDepotSystem.StockContainer);
                        Assert.That(bin.ContainedEntities,Does.Contain(item));
                        Assert.That(containers.TryGetContainingContainer(item,out var actual)&&ReferenceEquals(bin,actual),Is.True);
                    });
                }
                await LateAssemblyWithObservedWire(rig,netRig,mounts);
                await Server.WaitAssertion(()=>
                {
                    LateAuthority();Stock(0,0,0,0,0,0);
                    Assert.That(output.Count,Is.EqualTo(6));Assert.That(produced.Count,Is.EqualTo(6));
                    Assert.That(produced.Any(SEntMan.Deleted),Is.False);
                    Assert.That(hands.IsHolding(lateBody,rig),Is.True);
                    var rigs=SEntMan.System<FishingRigSystem>();
                    Assert.That(rigs.TryCaptureFloatRig(rig,out var actual),Is.True);
                    Assert.That(actual.Body,Is.EqualTo(mounts[FishingRigSlot.Body]));
                    Assert.That(actual.Reel,Is.EqualTo(mounts[FishingRigSlot.Reel]));
                    Assert.That(actual.Line,Is.EqualTo(mounts[FishingRigSlot.Line]));
                    Assert.That(actual.Terminal,Is.EqualTo(mounts[FishingRigSlot.Terminal]));
                    Assert.That(actual.Float,Is.EqualTo(mounts[FishingRigSlot.Float]));
                    Assert.That(rigs.GetInstalledPart(rig,FishingRigSlot.Accessory),Is.Null);
                    Assert.That(actual.Balance,Is.EqualTo(FishingGearWikiRatings.Resolve("ArcaneFishingBodyFloatTele","ArcaneFishingTackleReelRearSpin","ArcaneFishingTackleLineMono018")));
                    Assert.That(actual.Balance.LoadedLineM,Is.EqualTo(75));
                    Assert.That(actual.Balance.FailureLimitKgf,Is.EqualTo(1.40));
                    Assert.That(actual.Balance.LineOutsideRecommendation,Is.False);
                    Assert.That(actual.Balance.RetrieveTilesPerSecond,Is.EqualTo(2.38).Within(1e-8));
                    Assert.That(SEntMan.System<FishingDepotSystem>().GetSnapshot(lateBody,familyBench).ReadyTicket,Is.Zero);
                });
                // This captures a physically supported Float rig and its exact mounted parts. A
                // subsequent personal Bitrun entry/cast, and RU175 large-batch refund, are independent gates.
            }
            finally
            {
                if(connected)
                {
                    await other.Client.WaitPost(()=>
                    {
                        other.Client.ResolveDependency<IInputManager>().ReleaseAllKeys();
                        var net=other.Client.ResolveDependency<IClientNetManager>();
                        if(net.ServerChannel is {IsConnected:true})net.ClientDisconnect("F1 late native payer cleanup");
                    });
                    if(lateSession!=null)await WaitServer(()=>lateSession.Status==SessionStatus.Disconnected,"Late client did not disconnect.");
                    await other.Client.WaitAssertion(()=>Assert.That(other.Client.Session,Is.Null));
                    await other.Server.WaitAssertion(()=>Assert.That(other.Server.ResolveDependency<IPlayerManager>().Sessions,Is.Empty));
                    other.Client.SetConnectTarget(other.Server);connected=false;
                }
                await other.CleanReturnAsync();
            }
        }

        HashSet<EntityUid> MoEntities(string proto)
        {
            HashSet<EntityUid> found=[];
            var query=SEntMan.AllEntityQueryEnumerator<MetaDataComponent,TransformComponent>();
            while(query.MoveNext(out var uid,out var meta,out var tx))
                if(meta.EntityPrototype?.ID==proto && tx.MapUid==moMap && tx.GridUid==moGrid && !SEntMan.IsQueuedForDeletion(uid))
                    found.Add(uid);
            return found;
        }
        void CheckMoPositions(string proto,Vector2[] expected)
        {
            var actual=MoEntities(proto);
            Assert.That(actual,Has.Count.EqualTo(expected.Length),proto);
            foreach(var pos in expected)
                Assert.That(actual.Count(uid=>Vector2.DistanceSquared(SComp<TransformComponent>(uid).Coordinates.Position,pos)<.000001f),Is.EqualTo(1),proto);
        }
        void CheckMoWater(string proto,int count,bool active)
        {
            var found=MoEntities(proto);
            Assert.That(found,Has.Count.EqualTo(count),proto);
            foreach(var uid in found)
                Assert.That(SComp<FishingSpotComponent>(uid).ZoneWater,Is.EqualTo(active),proto);
        }
        float CheckHubPower()
        {
            CheckStationAuthority();
            Assert.That(SComp<QuantumServerComponent>(server),Is.SameAs(run));
            Assert.That(apcs,Has.Count.EqualTo(claimFragments ? 144 : 24));
            Assert.That(cables,Has.Count.EqualTo(claimFragments ? 154 : 29));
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
            Assert.That(charges.Sum(c=>c.MaxCharge),Is.EqualTo(claimFragments ? 28_800_000f : 4_800_000f));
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
            Assert.That(run.Points,Is.Zero);
            Assert.That(AccountPoints(),Is.Zero);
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

        // Observe an inconsistent expected set before the unchanged exact assertion, not after it.
        // The old failure had no transform/queued readback. Do not forgive missing, displaced or deleted UIDs.
        void ObserveStationRewardSet(IEnumerable<EntityUid> expected)
        {
            var wanted=expected.ToHashSet();var current=StationRewardCrates();
            if(wanted.SetEquals(current))return;
            foreach(var uid in wanted.Union(current).OrderBy(x=>x.Id))
            {
                if(SEntMan.Deleted(uid))
                {
                    Mark($"station reward set mismatch: uid={uid} expected={wanted.Contains(uid)} deleted=true queued={SEntMan.IsQueuedForDeletion(uid)}");
                    continue;
                }
                var tx=SComp<TransformComponent>(uid);
                var p=SComp<PhysicsComponent>(uid);
                Mark($"station reward set mismatch: uid={uid} expected={wanted.Contains(uid)} proto={Id(uid)} pos={tx.Coordinates} parent={tx.ParentUid} grid={tx.GridUid} map={tx.MapUid} queued={SEntMan.IsQueuedForDeletion(uid)} velocity={p.LinearVelocity} angular={p.AngularVelocity}");
            }
        }

        void CheckLiveStationReward(EntityUid crate,HashSet<EntityUid> originals)
        {
            Assert.That(SEntMan.Deleted(crate)||SEntMan.IsQueuedForDeletion(crate),Is.False);
            Assert.That(Id(crate),Is.EqualTo("CrateBitrunSecureReward"));
            var tx=SComp<TransformComponent>(crate);
            Assert.That(tx.ParentUid,Is.EqualTo(grid));
            Assert.That(tx.GridUid,Is.EqualTo(grid));
            Assert.That(tx.MapUid,Is.EqualTo(map));
            Assert.That(tx.Anchored,Is.False);
            Assert.That(containers.TryGetContainingContainer(crate,out _),Is.False);
            Assert.That(maps.TryGetTileRef(grid,SComp<MapGridComponent>(grid),tx.Coordinates,out var floor)&&!floor.Tile.IsEmpty,Is.True);
            var storage=SComp<EntityStorageComponent>(crate).Contents;
            Assert.That(originals,Is.Not.Empty);
            Assert.That(storage.ContainedEntities,Is.EquivalentTo(originals));
            Assert.That(originals.All(uid=>!SEntMan.Deleted(uid)&&!SEntMan.IsQueuedForDeletion(uid)&&
                containers.TryGetContainingContainer(uid,out var actual)&&ReferenceEquals(actual,storage)),Is.True);
        }

        void CheckParkedStationRewards()
        {
            foreach(var (crate,parked) in parkedRewards)
            {
                CheckLiveStationReward(crate,parked.Contents);
                var tx=SComp<TransformComponent>(crate);
                Assert.That(maps.TileIndicesFor(grid,SComp<MapGridComponent>(grid),tx.Coordinates),Is.EqualTo(parked.Bay));
                Assert.That(Vector2.Distance(tx.Coordinates.Position,AtStation(parked.Bay.X,parked.Bay.Y).Position),Is.LessThanOrEqualTo(.25f));
                Assert.That(SComp<PullableComponent>(crate).Puller,Is.Null);
                Assert.That(SComp<PullableComponent>(crate).PullJointId,Is.Null);
                Assert.That(SEntMan.HasComponent<PullMovingComponent>(crate),Is.False);
                Assert.That(SComp<PhysicsComponent>(crate).LinearVelocity.Length(),Is.LessThan(.05f));
                Assert.That(MathF.Abs(SComp<PhysicsComponent>(crate).AngularVelocity),Is.LessThan(.05f));
            }
        }

        async Task ParkOriginalStationReward(EntityUid crate,HashSet<EntityUid> originals,int index)
        {
            Assert.That(claimFragments,Is.True);
            Assert.That(index,Is.InRange(0,10));
            // Eleven bays, each with a separate approach cell; a clear central drag aisle and
            // 2-tile row spacing avoid collision with prior rewards. No item/transform placement.
            var side=index%2==0?-1:1;
            var bay=new Vector2i(side*2,-4-2*(index/2));
            var stand=new Vector2i(side,bay.Y);
            NetEntity netGrid=default;
            string? dragJoint=null;
            var powerAndHistoryBefore=0;
            uint accountBefore=0;
            int pulseBeforeParking=0;
            FishingStationRunReceipt[] historyBefore=[];
            await Server.WaitAssertion(()=>
            {
                StationOwner();
                Assert.That(parkedRewards.Count,Is.EqualTo(index));
                Assert.That(parkedRewards.ContainsKey(crate),Is.False);
                Assert.That(parkedRewards.Values.Select(x=>x.Bay),Does.Not.Contain(bay));
                CheckParkedStationRewards();
                CheckLiveStationReward(crate,originals);
                Assert.That(Vector2.Distance(transform.GetWorldPosition(crate),transform.GetWorldPosition(byteforge)),Is.LessThanOrEqualTo(1f));
                Assert.That(SComp<PullerComponent>(body).Pulling,Is.Null);
                Assert.That(SComp<PullableComponent>(crate).Puller,Is.Null);
                Assert.That(SComp<InputMoverComponent>(body).CanMove,Is.True);
                Assert.That(SEntMan.System<SharedGravitySystem>().IsWeightless(body),Is.False);
                Assert.That(maps.TryGetTileRef(grid,SComp<MapGridComponent>(grid),bay,out var tile)&&!tile.Tile.IsEmpty,Is.True);
                Assert.That(lifecycle.TryGetStationRunReceipts(station,out var received),Is.True);
                historyBefore=received.ToArray();
                if(index>0)
                {
                    Assert.That(acceptedReceipt,Is.Not.Null);
                    Assert.That(historyBefore.Last(),Is.EqualTo(acceptedReceipt!.Value));
                    Assert.That(acceptedReceipt.Value.Reward,Is.EqualTo(crate));
                    Assert.That(acceptedReceipt.Value.RewardContents,Is.EquivalentTo(originals));
                }
                else Assert.That(historyBefore,Is.Empty);
                powerAndHistoryBefore=run.Points;accountBefore=AccountPoints();pulseBeforeParking=SComp<ByteforgeComponent>(byteforge).VisualPulseSerial;
                netGrid=SEntMan.GetNetEntity(grid);
                Mark($"same original body={body} prepares ordinary station parking crate={crate} at {SComp<TransformComponent>(crate).Coordinates}; exact unopened originals={string.Join(",",originals)} destination={bay}");
            });
            await WalkCells([(0,1)]);
            await PressTarget(ContentKeyFunctions.TryPullObject,crate);
            await Server.WaitAssertion(()=>
            {
                CheckLiveStationReward(crate,originals);
                Assert.That(SComp<PullerComponent>(body).Pulling,Is.EqualTo(crate));
                Assert.That(SComp<PullableComponent>(crate).Puller,Is.EqualTo(body));
                dragJoint=SComp<PullableComponent>(crate).PullJointId;
                Assert.That(dragJoint,Is.Not.Null);
            });
            var south=Enumerable.Range(bay.Y,-bay.Y+1).Reverse().Select(y=>(0,y)).Append((stand.X,stand.Y)).ToArray();
            await WalkParkingCells(south,pulling:true);
            // Move a small distance inside the adjacent approach cell so the actual pointer is
            // within the original pull joint's max length. Normal held movement only, no coordinate write.
            await Key(EngineKeyFunctions.Walk,BoundKeyState.Down);
            try{await WalkAxis(AtStation(stand.X,stand.Y).Position.X+side*.25f,true);}
            finally{await Key(EngineKeyFunctions.Walk,BoundKeyState.Up);}
            await Pair.RunTicksSync(15);await Pair.RunUntilSynced();
            await Server.WaitAssertion(()=>
            {
                CheckDrag();
                var tx=SComp<TransformComponent>(body);
                Assert.That(maps.TileIndicesFor(grid,SComp<MapGridComponent>(grid),tx.Coordinates),Is.EqualTo(stand));
                Assert.That(SComp<PhysicsComponent>(body).LinearVelocity.Length(),Is.LessThan(.05f));
                var target=AtStation(bay.X,bay.Y);
                var targetDistance=Vector2.Distance(tx.Coordinates.Position,target.Position);
                Assert.That(targetDistance,Is.LessThan(1f));
                var joints=SComp<JointComponent>(body).GetJoints;
                Assert.That(joints.TryGetValue(dragJoint!,out var actualJoint),Is.True);
                Assert.That(actualJoint,Is.TypeOf<DistanceJoint>());
                Assert.That(((DistanceJoint)actualJoint!).MaxLength,Is.GreaterThan(targetDistance));
                Assert.That(Vector2.Distance(SComp<TransformComponent>(crate).Coordinates.Position,target.Position),Is.GreaterThan(.3f));
            });
            // One ordinary client pointer input on the actual replicated dry grid position. The
            // native PullController chooses the physical motion; no direct event or server teleport.
            await Pair.RunTicksSync(3);
            await SendParkingPointer(BoundKeyState.Down);
            try
            {
                await Pair.RunTicksSync(3);
                await Server.WaitAssertion(()=>
                {
                    CheckDrag();
                    var motion=SComp<PullMovingComponent>(crate);
                    Assert.That(Vector2.DistanceSquared(transform.ToMapCoordinates(motion.MovingTo).Position,
                        transform.ToMapCoordinates(AtStation(bay.X,bay.Y)).Position),Is.LessThan(.000001f));
                    Mark($"native station crate pointer accepted original={crate} same joint={dragJoint} destination={motion.MovingTo}");
                });
            }
            finally{await SendParkingPointer(BoundKeyState.Up);}
            var settled=false;
            for(var window=0;!settled&&window<20;window++)
            {
                await Pair.RunTicksSync(15);await Pair.RunUntilSynced();
                await Server.WaitAssertion(()=>
                {
                    CheckDrag();
                    var tx=SComp<TransformComponent>(crate);
                    settled=!SEntMan.HasComponent<PullMovingComponent>(crate)&&
                        Vector2.Distance(tx.Coordinates.Position,AtStation(bay.X,bay.Y).Position)<=.25f&&
                        maps.TileIndicesFor(grid,SComp<MapGridComponent>(grid),tx.Coordinates)==bay&&
                        SComp<PhysicsComponent>(crate).LinearVelocity.Length()<.05f&&
                        MathF.Abs(SComp<PhysicsComponent>(crate).AngularVelocity)<.05f;
                });
            }
            Assert.That(settled,Is.True,"Original station reward failed to settle within its distinct dry bay through one native pointer input.");
            await PressTarget(ContentKeyFunctions.TryPullObject,crate);
            await Pair.RunTicksSync(15);await Pair.RunUntilSynced();
            await Server.WaitAssertion(()=>
            {
                StationOwner();
                Assert.That(SComp<PullerComponent>(body).Pulling,Is.Null);
                Assert.That(parkedRewards.TryAdd(crate,(bay,originals.ToHashSet())),Is.True);
                CheckParkedStationRewards();
                Mark($"ordinary native station reward parked original={crate} at {SComp<TransformComponent>(crate).Coordinates}; bay={bay} released, same unopened contents and stable physical grid");
            });
            // Return to the same console approach, through the clear aisle, not through any bay.
            await WalkParkingCells(new[]{(0,bay.Y)}.Concat(Enumerable.Range(bay.Y+1,1-bay.Y).Select(y=>(0,y))).Append((1,1)).ToArray(),pulling:false);
            await Server.WaitAssertion(()=>
            {
                StationOwner();CheckParkedStationRewards();
                CheckAt(SComp<TransformComponent>(body).Coordinates.Position,1,1);
                Assert.That(SComp<PullerComponent>(body).Pulling,Is.Null);
                Assert.That(interactions.InRangeUnobstructed(body,console),Is.True);
                Assert.That(SComp<PhysicsComponent>(body).LinearVelocity.Length(),Is.LessThan(.05f));
                Assert.That(lifecycle.TryGetStationRunReceipts(station,out var after),Is.True);
                Assert.That(after,Is.EqualTo(historyBefore));
                Assert.That(run.Points,Is.EqualTo(powerAndHistoryBefore));
                Assert.That(AccountPoints(),Is.EqualTo(accountBefore));
                Assert.That(SComp<ByteforgeComponent>(byteforge).VisualPulseSerial,Is.EqualTo(pulseBeforeParking));
                if(index==0)CheckStationReward();else CheckMoStationRewards();
            });

            // The original generic and two-cell Texas cache walkers are deliberately unchanged.
            // Both native parking paths use one same-cell settle/perpendicular correction at most per
            // exact intended station aisle cell. The loaded branch keeps its original joint gates.
            // The unladen branch begins in the proved adjacent approach tile (intentional .25 offset)
            // and requires the same original actor with no pull and every physical crate parked.
            async Task WalkParkingCells((int X,int Y)[] cells,bool pulling)
            {
                if(pulling)
                {
                    Assert.That(cells,Is.EqualTo(Enumerable.Range(bay.Y,-bay.Y+1).Reverse()
                        .Select(y=>(0,y)).Append((stand.X,stand.Y)).ToArray()));
                    Assert.That(cells.Length,Is.InRange(6,16));
                }
                else
                {
                    Assert.That(cells,Is.EqualTo(new[]{(0,bay.Y)}.Concat(Enumerable.Range(bay.Y+1,1-bay.Y).Select(y=>(0,y))).Append((1,1)).ToArray()));
                    Assert.That(cells.Length,Is.InRange(7,17));
                }
                var previous=pulling?(X:0,Y:1):(X:stand.X,Y:stand.Y);
                var first=true;
                await Server.WaitAssertion(()=>
                {
                    CheckRouteCustody();
                    if(pulling)
                        CheckAt(SComp<TransformComponent>(body).Coordinates.Position,previous.X,previous.Y);
                    else CheckUnladenStart();
                });
                await Key(EngineKeyFunctions.Walk,BoundKeyState.Down);
                try
                {
                    foreach(var c in cells)
                    {
                        Assert.That(Math.Abs(c.X-previous.X)+Math.Abs(c.Y-previous.Y),Is.EqualTo(1));
                        await Server.WaitAssertion(()=>
                        {
                            CheckRouteCustody();
                            var actual=SComp<TransformComponent>(body).Coordinates.Position;
                            if(pulling||!first)CheckAt(actual,previous.X,previous.Y);
                            else CheckUnladenStart();
                            Assert.That(maps.TryGetTileRef(grid,SComp<MapGridComponent>(grid),new Vector2i(c.X,c.Y),out var floor)&&!floor.Tile.IsEmpty,Is.True);
                        });
                        var goal=new Vector2(c.X+.5f,c.Y+.5f);
                        var horizontal=c.X!=previous.X;
                        await WalkAxis(horizontal?goal.X:goal.Y,horizontal);
                        var observed=await Position();
                        var lateralOffset=horizontal?observed.Y-goal.Y:observed.X-goal.X;
                        if(MathF.Abs(lateralOffset)>.13f)
                        {
                            await Server.WaitAssertion(()=>
                            {
                                CheckRouteCustody();
                                CheckCorrectionBounds(observed);
                                if(pulling)
                                    Mark($"native station crate={crate} same joint={dragJoint} lateral drift at intended cell {c}: actual={observed}; natural settle before one normal correction");
                                else
                                    Mark($"native station unladen body={body} parked original={crate} lateral drift at intended cell {c}: actual={observed}; natural settle before one normal correction");
                            });
                            await Pair.RunTicksSync(15);await Pair.RunUntilSynced();
                            Vector2 settled=default;
                            await Server.WaitAssertion(()=>
                            {
                                CheckRouteCustody();
                                settled=SComp<TransformComponent>(body).Coordinates.Position;
                                CheckCorrectionBounds(settled);
                                Assert.That(SComp<PhysicsComponent>(body).LinearVelocity.Length(),Is.LessThan(.05f));
                            });
                            if(MathF.Abs(horizontal?settled.Y-goal.Y:settled.X-goal.X)>.13f)
                            {
                                await WalkAxis(horizontal?goal.Y:goal.X,!horizontal);
                                await Pair.RunTicksSync(15);await Pair.RunUntilSynced();
                            }
                            await Server.WaitAssertion(()=>
                            {
                                CheckRouteCustody();
                                var final=SComp<TransformComponent>(body).Coordinates.Position;
                                CheckAt(final,c.X,c.Y);
                                Assert.That(SComp<PhysicsComponent>(body).LinearVelocity.Length(),Is.LessThan(.05f));
                                if(pulling)
                                    Mark($"native station crate={crate} same joint={dragJoint} strict stationary same-cell correction at {c}: actual={final}");
                                else
                                    Mark($"native station unladen body={body} parked original={crate} strict stationary same-cell correction at {c}: actual={final}");
                            });
                        }
                        await Server.WaitAssertion(()=>
                        {
                            CheckRouteCustody();
                            CheckAt(SComp<TransformComponent>(body).Coordinates.Position,c.X,c.Y);
                        });
                        previous=c;first=false;

                        void CheckCorrectionBounds(Vector2 actual)
                        {
                            // .20 is an eligibility boundary for a normal correction, not a
                            // wider accepted position. The traveled axis and final both use .13.
                            Assert.That(((int)MathF.Floor(actual.X),(int)MathF.Floor(actual.Y)),Is.EqualTo(c));
                            Assert.That(horizontal?actual.X:actual.Y,Is.EqualTo(horizontal?goal.X:goal.Y).Within(.13f));
                            Assert.That(horizontal?actual.Y:actual.X,Is.EqualTo(horizontal?goal.Y:goal.X).Within(.20f));
                        }
                    }
                }
                finally{await Key(EngineKeyFunctions.Walk,BoundKeyState.Up);}
                if(!pulling)
                {
                    await Pair.RunTicksSync(15);await Pair.RunUntilSynced();
                    await Server.WaitAssertion(()=>
                    {
                        CheckRouteCustody();
                        CheckAt(SComp<TransformComponent>(body).Coordinates.Position,1,1);
                        Assert.That(SComp<PhysicsComponent>(body).LinearVelocity.Length(),Is.LessThan(.05f));
                        Assert.That(interactions.InRangeUnobstructed(body,console),Is.True);
                        Mark($"native original unladen body={body} returned to strict console stand; parked original={crate} and all prior contents stable");
                    });
                }

                void CheckRouteCustody()
                {
                    if(pulling){CheckDrag();return;}
                    StationOwner();CheckLiveStationReward(crate,originals);CheckParkedStationRewards();
                    Assert.That(SComp<PullerComponent>(body).Pulling,Is.Null);
                    Assert.That(parkedRewards.Count,Is.EqualTo(index+1));
                    Assert.That(parkedRewards.TryGetValue(crate,out var parking),Is.True);
                    Assert.That(parking.Bay,Is.EqualTo(bay));
                    Assert.That(parking.Contents,Is.EquivalentTo(originals));
                }
                void CheckUnladenStart()
                {
                    var tx=SComp<TransformComponent>(body);
                    Assert.That(tx.ParentUid,Is.EqualTo(grid));
                    Assert.That(maps.TileIndicesFor(grid,SComp<MapGridComponent>(grid),tx.Coordinates),Is.EqualTo(stand));
                    Assert.That(maps.TryGetTileRef(grid,SComp<MapGridComponent>(grid),stand,out var floor)&&!floor.Tile.IsEmpty,Is.True);
                    Assert.That(SComp<PhysicsComponent>(body).LinearVelocity.Length(),Is.LessThan(.05f));
                }
            }

            void CheckDrag()
            {
                StationOwner();CheckLiveStationReward(crate,originals);CheckParkedStationRewards();
                Assert.That(SComp<PullerComponent>(body).Pulling,Is.EqualTo(crate));
                Assert.That(SComp<PullableComponent>(crate).Puller,Is.EqualTo(body));
                Assert.That(SComp<PullableComponent>(crate).PullJointId,Is.EqualTo(dragJoint));
            }
            async Task SendParkingPointer(BoundKeyState state)
            {
                await Client.WaitPost(()=>
                {
                    Assert.That(Client.AttachedEntity,Is.EqualTo(CEntMan.GetEntity(netBody)));
                    var manager=Client.ResolveDependency<IInputManager>();
                    var input=CEntMan.System<Robust.Client.GameObjects.InputSystem>();
                    var key=ContentKeyFunctions.MovePulledObject;
                    var message=new ClientFullInputCmdMessage(CGameTiming.CurTick,CGameTiming.TickFraction,manager.NetworkBindMap.KeyFunctionID(key))
                    {State=state,Coordinates=new EntityCoordinates(CEntMan.GetEntity(netGrid),AtStation(bay.X,bay.Y).Position),Uid=EntityUid.Invalid};
                    input.HandleInputCommand(Client.Session,key,message);
                });
            }
        }

        void CheckStationReward()
        {
            Assert.That(reward.IsValid(),Is.True);
            Assert.That(SComp<ByteforgeComponent>(byteforge).VisualPulseSerial,Is.EqualTo(pulseBefore+1+priorMo.Count));
            ObserveStationRewardSet(stationCrates.Append(reward).Concat(priorMo.Select(x=>x.Reward)));
            Assert.That(SEntMan.Deleted(reward),Is.False);
            Assert.That(StationRewardCrates(),Is.EquivalentTo(stationCrates.Append(reward).Concat(priorMo.Select(x=>x.Reward))));
            CheckParkedStationRewards();
            foreach(var completed in priorMo)
            {
                Assert.That(SEntMan.Deleted(completed.Reward),Is.False);
                Assert.That(SComp<TransformComponent>(completed.Reward).MapUid,Is.EqualTo(map));
                Assert.That(SComp<TransformComponent>(completed.Reward).GridUid,Is.EqualTo(grid));
                Assert.That(SComp<EntityStorageComponent>(completed.Reward).Contents.ContainedEntities,Is.EquivalentTo(completed.RewardContents));
                Assert.That(completed.RewardContents.Any(SEntMan.Deleted),Is.False);
            }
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

        static IEnumerable<Control> CatalogueControls(Control root)
        {
            foreach(var child in root.Children)
            {
                yield return child;
                foreach(var nested in CatalogueControls(child))yield return nested;
            }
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
            var previousReleased=lastNativeDirectionReleasedReal;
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
                    lastNativeDirectionReleasedReal=CGameTiming.RealTime;
                });
            }
            await Pair.RunTicksSync(2);
            if(previousReleased is {} previousKeyUp)
            {
                var elapsed=keyDownAt-previousKeyUp;
                Assert.That(elapsed,Is.GreaterThanOrEqualTo(interval),"Actual next physical KeyDown must follow the prior KeyUp by at least the native client limiter interval.");
                var observation=$"physical direction pace #{++nativeDirectionPaceChecks}: prior client KeyUp={previousKeyUp}, next client KeyDown={keyDownAt}, elapsed={elapsed.TotalMilliseconds:F3}ms, wall wait={waited.TotalMilliseconds:F3}ms";
                // Preserve per-direction raw evidence without overflowing the original bounded 512-line stage trace.
                TestContext.WriteLine(observation);
                if(nativeDirectionPaceChecks==1)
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
                Assert.That(pointsBefore,Is.Zero);
                Assert.That(accountBefore,Is.Zero);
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

        void CheckMoOriginal(EntityUid uid,bool onGrid)
        {
            Assert.That(moOriginals,Does.Contain(uid));
            Assert.That(SEntMan.Deleted(uid),Is.False);
            Assert.That(SEntMan.IsQueuedForDeletion(uid),Is.False);
            Assert.That(Id(uid),Is.EqualTo(MudwaterLoanerRuntimeComponent.Prototype));
            var issue=SComp<MudwaterLoanerRuntimeComponent>(uid);
            Assert.That(issue,Is.SameAs(moIssues[uid]));
            Assert.That(issue.Server,Is.EqualTo(server));
            Assert.That(issue.Map,Is.EqualTo(moMap));
            Assert.That(issue.Grid,Is.EqualTo(moGrid));
            Assert.That(SEntMan.HasComponent<FishingBaitSlotComponent>(uid),Is.False);
            Assert.That(moBaitSlots.TryReadSlotState(uid,out var slot),Is.True);
            var initial=moOriginalSlots[uid];
            Assert.That(slot.Rig,Is.EqualTo(uid));Assert.That(slot.OptIn,Is.SameAs(initial.OptIn));
            Assert.That(slot.Origin,Is.SameAs(initial.Origin));Assert.That(slot.RodIdentity,Is.SameAs(initial.RodIdentity));
            Assert.That(slot.BaitSlot,Is.SameAs(initial.BaitSlot));
            if(uid!=rod)Assert.That(slot,Is.EqualTo(initial));
            Assert.That(SComp<FishingRodComponent>(uid).ExternalCycle,Is.True);
            Assert.That((SComp<MetaDataComponent>(uid).Flags & MetaDataFlags.ExtraTransformEvents)!=0,Is.True);
            var tx=SComp<TransformComponent>(uid);
            Assert.That(tx.MapUid,Is.EqualTo(moMap));
            Assert.That(tx.GridUid,Is.EqualTo(moGrid));
            if(onGrid) Assert.That(tx.ParentUid,Is.EqualTo(moGrid));
        }

        void CheckMoTexasHistory()
        {
            // Never re-arm old actor or reconstruct/re-publish prior catches.
            // The read-only snapshot may be compared after deletion, but it is not an entitlement.
            Assert.That(texasOriginalMap,Is.Not.EqualTo(moMap).And.Not.EqualTo(map));
            Assert.That(texasOriginalGrid,Is.Not.EqualTo(moGrid).And.Not.EqualTo(grid));
            Assert.That(texasWitnessHistory,Has.Length.EqualTo(5));
            Assert.That(fishIds,Has.Count.EqualTo(5));
            Assert.That(receiptIds,Has.Count.EqualTo(5));
            Assert.That(texasWitnessHistory.Select(x=>x.Witness.Fish),Is.EquivalentTo(fishIds));
            Assert.That(texasWitnessHistory.Select(x=>x.Witness.ReceiptId),Is.EquivalentTo(receiptIds));
            Assert.That(texasWitnessHistory.Select(x=>x.Witness.Nonce).Distinct().Count(),Is.EqualTo(5));
            Assert.That(texasWitnessHistory.All(x=>x.QueryMatches &&
                x.Witness.Actor==texasOriginalAvatar && x.Witness.Rod==texasOriginalRod &&
                x.Witness.MapUid==texasOriginalMap && x.Witness.Grid==texasOriginalGrid &&
                x.Witness.Server==server && x.Witness.User==owner.UserId && x.Witness.Mind==mind &&
                x.Witness.Domain==Domain && x.Witness.Profile==Profile && nonces.Contains(x.Witness.Nonce)),Is.True);
            Assert.That(moFishIds.Overlaps(fishIds),Is.False);
            Assert.That(moReceiptIds.Overlaps(receiptIds),Is.False);
            Assert.That(moNonces.Overlaps(nonces),Is.False);
            Assert.That(moFishIds.Overlaps(allMoFish),Is.False);
            Assert.That(moReceiptIds.Overlaps(allMoCatchIds),Is.False);
            Assert.That(moNonces.Overlaps(allMoNonces),Is.False);
        }

        // The preexisting DomainMaps helper actually returns all runtime markers.
        // Leave that exact old set oracle intact for the proven earned route. The
        // actual producer marks both the map at ColdBoot and the deployed avatar.
        HashSet<EntityUid> TypedRuntimeMaps()
        {
            HashSet<EntityUid> result=[];
            var query=SEntMan.AllEntityQueryEnumerator<BitrunningDomainRuntimeComponent,MapComponent>();
            while(query.MoveNext(out var uid,out _,out _)) result.Add(uid);
            return result;
        }

        void CheckMoRuntimeOwners(bool avatarConnected)
        {
            // No marker exclusion or count-only acceptance: prove the full runtime
            // population AND the actual typed map population on each MO stage.
            Assert.That(TypedRuntimeMaps(),Is.EquivalentTo(new[]{moMap}));
            Assert.That(DomainMaps(),Is.EquivalentTo(new[]{moMap,moAvatar}));
            Assert.That(moAvatar.IsValid(),Is.True);
            Assert.That(moAvatar,Is.EqualTo(currentAvatar));
            Assert.That(moAvatar,Is.Not.EqualTo(moMap).And.Not.EqualTo(body).And.Not.EqualTo(texasOriginalAvatar));
            Assert.That(SEntMan.HasComponent<MapComponent>(moMap),Is.True);
            Assert.That(SEntMan.HasComponent<MapComponent>(moAvatar),Is.False);
            Assert.That(SEntMan.HasComponent<BitrunningDomainRuntimeComponent>(moMap),Is.True);
            Assert.That(SEntMan.HasComponent<BitrunningDomainRuntimeComponent>(moAvatar),Is.True);
            Assert.That(SEntMan.Deleted(moAvatar),Is.False);
            Assert.That(SEntMan.IsQueuedForDeletion(moAvatar),Is.False);
            Assert.That(mobState.IsAlive(moAvatar),Is.True);
            Assert.That(SComp<TransformComponent>(moAvatar).MapUid,Is.EqualTo(moMap));
            Assert.That(SComp<TransformComponent>(moAvatar).GridUid,Is.EqualTo(moGrid));
            Assert.That(SComp<TransformComponent>(moGrid).MapUid,Is.EqualTo(moMap));
            var connection=SComp<AvatarConnectionComponent>(moAvatar);
            Assert.That(connection.OriginalBody,Is.EqualTo(body));
            Assert.That(connection.RunnerMind,Is.EqualTo(mind));
            Assert.That(connection.Server,Is.EqualTo(server));
            Assert.That(connection.DeleteOnDisconnect,Is.False);
            Assert.That(connection.Disconnecting,Is.False);
            var linkedPod=SComp<NetpodComponent>(pod);
            Assert.That(linkedPod.Avatar,Is.EqualTo(moAvatar));
            Assert.That(linkedPod.LinkedServer,Is.EqualTo(server));
            Assert.That(linkedPod.DeployedAvatar,Is.True);
            // The authored peaceful domain does not opt into DeleteAvatarOnDisconnect.
            // Healthy voluntary return detaches, but keeps this exact shell in the
            // run for genuine reconnection. Stop must delete it with the map.
            if(avatarConnected)
            {
                ActiveOwner();
                Assert.That(connection.Netpod,Is.EqualTo(pod));
                Assert.That(SComp<ActorComponent>(moAvatar).PlayerSession,Is.SameAs(owner));
                Assert.That(linkedPod.Occupant,Is.EqualTo(body));
            }
            else
            {
                StationOwner();
                Assert.That(connection.Netpod,Is.Null);
                Assert.That(SEntMan.HasComponent<ActorComponent>(moAvatar),Is.False);
                Assert.That(linkedPod.Occupant,Is.Null);
                Assert.That(containers.GetContainer(pod,"netpod-body").ContainedEntities,Is.Empty);
                Assert.That(hands.EnumerateHeld(moAvatar),Is.Empty);
            }
        }

        void CheckMoIncomplete(int expected,bool rodOnGrid,bool avatarConnected=true)
        {
            Assert.That(expected,Is.InRange(0,4));
            CheckMoProgress(expected,rodOnGrid,avatarConnected,delivered:false);
        }

        void CheckMoCompleted(bool rodOnGrid,bool delivered,bool avatarConnected=true)
            => CheckMoProgress(5,rodOnGrid,avatarConnected,delivered);

        void CheckMoProgress(int expected,bool rodOnGrid,bool avatarConnected,bool delivered)
        {
            Assert.That(expected,Is.InRange(0,5));
            Assert.That(SGameTiming.TimeScale,Is.EqualTo(1f));
            Assert.That(run.State,Is.EqualTo(BitrunningServerState.Running));
            Assert.That(run.CurrentDomain,Is.EqualTo(MudwaterLoanerRuntimeComponent.Domain));
            Assert.That(run.DomainStartTime,Is.EqualTo(moStartedAt));
            Assert.That(run.DomainMapUid,Is.EqualTo(moMap));
            Assert.That(run.DomainGridUid,Is.EqualTo(moGrid));
            CheckMoRuntimeOwners(avatarConnected);
            Assert.That(run.ObjectiveType,Is.EqualTo(BitrunningObjectiveType.CatchFish));
            Assert.That(run.ObjectiveGoal,Is.EqualTo(5));
            Assert.That(run.ObjectivePoints,Is.EqualTo(expected));
            Assert.That(run.ObjectiveCompleted,Is.EqualTo(expected==5));
            Assert.That(run.CompletionLootDelivered,Is.EqualTo(delivered));
            Assert.That(run.WasRandomizedRun,Is.False);
            if(expected<5)
            {
                Assert.That(delivered,Is.False);
                Assert.That(run.Points,Is.EqualTo(moBeforePoints-1));
                Assert.That(AccountPoints(),Is.EqualTo(moBeforeAccount));
                Assert.That(MoEntities("BitrunningObjectiveCacheStructure"),Is.Empty);
                Assert.That(moCache.IsValid(),Is.False);
                Assert.That(moDeliveryProbe.Observed,Is.Empty);
            }
            else
            {
                Assert.That(moEarnedPoints,Is.Positive);
                Assert.That(moEarnedAccount,Is.GreaterThan(moBeforeAccount));
                Assert.That(run.Points,Is.EqualTo(moEarnedPoints));
                Assert.That(AccountPoints(),Is.EqualTo(moEarnedAccount));
                Assert.That(moCache.IsValid(),Is.True);
                CheckMoSensors();
                if(delivered)
                {
                    Assert.That(SEntMan.Deleted(moCache),Is.True);
                    Assert.That(MoEntities("BitrunningObjectiveCacheStructure"),Is.Empty);
                    CheckMoDeliveryContact();
                }
                else
                {
                    Assert.That(SEntMan.Deleted(moCache),Is.False);
                    Assert.That(SEntMan.IsQueuedForDeletion(moCache),Is.False);
                    Assert.That(MoEntities("BitrunningObjectiveCacheStructure"),Is.EquivalentTo(new[]{moCache}));
                    Assert.That(SEntMan.HasComponent<BitrunningObjectiveCargoComponent>(moCache),Is.True);
                    Assert.That(SEntMan.HasComponent<BitrunningDeliveredObjectiveCargoComponent>(moCache),Is.False);
                    Assert.That(SEntMan.HasComponent<EntityStorageComponent>(moCache),Is.False);
                    Assert.That(SEntMan.HasComponent<StorageComponent>(moCache),Is.False);
                    Assert.That(moDeliveryProbe.Observed,Is.Empty);
                }
            }
            Assert.That(MoEntities(MudwaterLoanerRuntimeComponent.Prototype),Is.EquivalentTo(moOriginals));
            Assert.That(MoEntities(LoneStarLoanerRuntimeComponent.Prototype),Is.Empty);
            Assert.That(MoEntities(LoneStarLoanerRuntimeComponent.FittedPrototype),Is.Empty);
            CheckMoOriginal(rod,onGrid:rodOnGrid);
            CheckMoOriginal(moUntouchedRod,onGrid:true);
            Assert.That(SComp<TransformComponent>(moUntouchedRod).Coordinates,Is.EqualTo(new EntityCoordinates(moGrid,new Vector2(3.6f,25.55f))));
            Assert.That(SComp<FishingRodComponent>(rod).FishingLure,Is.Null);
            Assert.That(SComp<FishingRodComponent>(moUntouchedRod).FishingLure,Is.Null);
            Assert.That(FishOnMap(moMap),Is.EquivalentTo(moFishIds));
            Assert.That(FishOnMap(map),Is.Empty);
            Assert.That(moFishIds,Has.Count.EqualTo(expected));
            Assert.That(moReceiptIds,Has.Count.EqualTo(expected));
            Assert.That(published.Observed,Has.Count.EqualTo(expected));
            Assert.That(published.Observed.Select(x=>x.Witness.Fish),Is.EquivalentTo(moFishIds));
            Assert.That(published.Observed.Select(x=>x.Witness.ReceiptId),Is.EquivalentTo(moReceiptIds));
            Assert.That(published.Observed.Select(x=>x.Witness.Nonce).Distinct().Count(),Is.EqualTo(expected));
            foreach(var (witness,match) in published.Observed)
            {
                Assert.That(match,Is.True);
                Assert.That(witness.Actor,Is.EqualTo(moAvatar));
                Assert.That(witness.Rod,Is.EqualTo(rod));
                Assert.That(witness.Server,Is.EqualTo(server));
                Assert.That(witness.MapUid,Is.EqualTo(moMap));
                Assert.That(witness.Grid,Is.EqualTo(moGrid));
                Assert.That(witness.User,Is.EqualTo(owner.UserId));
                Assert.That(witness.Mind,Is.EqualTo(mind));
                Assert.That(witness.Domain,Is.EqualTo(MudwaterLoanerRuntimeComponent.Domain));
                Assert.That(witness.Profile,Is.EqualTo("ArcaneMudwaterSummerBendFishingWater"));
                Assert.That(moNonces,Does.Contain(witness.Nonce));
                Assert.That(witness.Prototype.Id,Is.EqualTo(Id(witness.Fish)));
                Assert.That(witness.Prototype.Id,Is.AnyOf("ArcaneFishLargemouthBass","ArcaneFishWhiteCrappie","ArcaneFishGrassPickerel"));
                Assert.That(SEntMan.HasComponent<FishComponent>(witness.Fish),Is.True);
                Assert.That(SEntMan.HasComponent<ItemComponent>(witness.Fish),Is.True);
                Assert.That(SEntMan.HasComponent<BitrunningFishObjectiveCreditedComponent>(witness.Fish),Is.True);
                Assert.That(cycle.TryGetVerifiedCatch(witness.Fish,out var actual) && actual==witness,Is.True);
                Assert.That(SComp<TransformComponent>(witness.Fish).MapUid,Is.EqualTo(moMap));
                Assert.That(SComp<TransformComponent>(witness.Fish).GridUid,Is.EqualTo(moGrid));
            }
            CheckMoTexasHistory();
            if(delivered) CheckMoStationRewards(); else CheckStationReward();
            CheckStationRunReceipt(expected,delivered,avatarConnected);
            CheckMoBaitStock(requireClosed:true);
            Assert.That(CheckHubPower(),Is.GreaterThan(0f));
        }

        void CheckStationRunReceipt(int expected,bool delivered,bool avatarConnected)
        {
            Assert.That(lifecycle.TryGetStationRunReceipts(station,out var history),Is.True);
            if(avatarConnected)
            {
                Assert.That(history,Is.EqualTo(priorMo));
                Assert.That(lifecycle.TryGetRunReceiptProgress(server,out var pending),Is.True);
                Assert.That(pending.RunId,Is.EqualTo(moReceiptRunId));
                Assert.That(pending.Denial,Is.EqualTo(FishingRunReceiptDenial.None));
                Assert.That(pending.Catches,Is.EqualTo(expected));
                Assert.That(pending.Cargo,Is.EqualTo(expected==5?(EntityUid?)moCache:null));
                Assert.That(pending.Reward,Is.EqualTo(delivered?(EntityUid?)moReward:null));
                return;
            }

            Assert.That(expected,Is.EqualTo(5));
            Assert.That(delivered,Is.True);
            Assert.That(history,Has.Length.EqualTo(priorMo.Count+1));
            Assert.That(lifecycle.TryGetRunReceiptProgress(server,out _),Is.False);
            var receipt=history.Single(x=>x.RunId==moReceiptRunId);
            Assert.That(history.Where(x=>x.RunId!=moReceiptRunId),Is.EqualTo(priorMo));
            Assert.That(receipt.RunId,Is.EqualTo(moReceiptRunId));
            Assert.That(receipt.Station,Is.EqualTo(station));
            Assert.That(receipt.Round,Is.EqualTo(ticker.RoundId));
            Assert.That(receipt.Server,Is.EqualTo(server));
            Assert.That(receipt.DomainMap,Is.EqualTo(moMap));
            Assert.That(receipt.DomainGrid,Is.EqualTo(moGrid));
            Assert.That(receipt.Started,Is.EqualTo(moStartedAt));
            Assert.That(receipt.User,Is.EqualTo(owner.UserId));
            Assert.That(receipt.Avatar,Is.EqualTo(moAvatar));
            Assert.That(receipt.Body,Is.EqualTo(body));
            Assert.That(receipt.Card,Is.EqualTo(card));
            Assert.That(receipt.Mind,Is.EqualTo(mind));
            Assert.That(receipt.Pod,Is.EqualTo(pod));
            Assert.That(receipt.Catches,Is.EqualTo(published.Observed.Select(x=>x.Witness).ToArray()));
            Assert.That(receipt.Cargo,Is.EqualTo(moCache));
            Assert.That(receipt.Sensor,Is.EqualTo(moSensor));
            Assert.That(receipt.Byteforge,Is.EqualTo(byteforge));
            Assert.That(receipt.Reward,Is.EqualTo(moReward));
            Assert.That(receipt.PulseBefore,Is.EqualTo(pulseBefore+1+priorMo.Count));
            Assert.That(receipt.PulseAfter,Is.EqualTo(pulseBefore+2+priorMo.Count));
            Assert.That(receipt.RewardContents,Is.EquivalentTo(moRewardContents));
            Assert.That(receipt.TokenAt,Is.GreaterThan(moStartedAt));
            Assert.That(receipt.DeliveredAt,Is.GreaterThan(receipt.TokenAt));
            Assert.That(receipt.MappedExitStartedAt,Is.GreaterThan(receipt.DeliveredAt));
            Assert.That(receipt.ReturnedAt,Is.GreaterThan(receipt.MappedExitStartedAt));
            Assert.That(receipt.Exit,Is.EqualTo(DomainAt("BitrunningExitMarker",3.5f,18.5f)));
            Assert.That(receipt.ReturnedAt,Is.GreaterThan(moStartedAt).And.LessThanOrEqualTo(SGameTiming.CurTime));
            Assert.That(lifecycle.TryGetFirstEligibleReceipts(station,out var eligible),Is.True);
            Assert.That(eligible,Is.EqualTo(priorMo.Append(receipt)));
            if(acceptedReceipt is {} prior)
                Assert.That(receipt,Is.EqualTo(prior));
            else
            {
                acceptedReceipt=receipt;
                Mark($"actual immutable station receipt only after native mapped return: run={receipt.RunId}, station={receipt.Station}, five exact physical receipt GUIDs={string.Join(",",receipt.Catches.Select(x=>x.ReceiptId))}, cargo={receipt.Cargo}, sensor={receipt.Sensor}, original body={receipt.Body} card={receipt.Card}, no fragment or grant");
            }
        }

        void CheckMoSensors()
        {
            Assert.That(moSensor.IsValid() && moOtherSensor.IsValid(),Is.True);
            Assert.That(moSensor,Is.Not.EqualTo(moOtherSensor));
            Assert.That(MoEntities("BitrunningObjectiveCacheDeliveryPointMarker"),Is.EquivalentTo(new[]{moSensor,moOtherSensor}));
            Assert.That(DomainAt("BitrunningObjectiveCacheDeliveryPointMarker",4.5f,23.5f),Is.EqualTo(moSensor));
            Assert.That(DomainAt("BitrunningObjectiveCacheDeliveryPointMarker",5.5f,23.5f),Is.EqualTo(moOtherSensor));
            Assert.That(SEntMan.HasComponent<BitrunningObjectiveDeliveryPointComponent>(moSensor),Is.True);
            Assert.That(SEntMan.HasComponent<BitrunningObjectiveDeliveryPointComponent>(moOtherSensor),Is.True);
        }

        void CheckMoDeliveryContact()
        {
            Assert.That(moDeliveryProbe.Observed,Is.EquivalentTo(new[]{(moCache,moSensor,"fix1","sensor")}));
            Assert.That(moDeliveryProbe.Observed.Any(x=>x.Sensor==moOtherSensor),Is.False);
        }

        void CheckMoCacheStand()
        {
            ActiveOwner();
            CheckMoRuntimeOwners(avatarConnected:true);
            CheckMoSensors();
            var pose=SComp<TransformComponent>(moAvatar).Coordinates;
            Assert.That(pose.EntityId,Is.EqualTo(moGrid));
            CheckAt(pose.Position,4,22);
            Assert.That(((int)MathF.Floor(pose.Position.X),(int)MathF.Floor(pose.Position.Y)),Is.EqualTo((4,22)));
            Assert.That(SComp<PhysicsComponent>(moAvatar).LinearVelocity.Length(),Is.LessThan(.05f));
            Assert.That(hands.TryGetActiveItem(moAvatar,out var held) && held==rod,Is.True);
            CheckHubPower();
        }

        void CheckMoCachePull(string joint)
        {
            CheckMoCacheStand();
            Assert.That(SComp<PullerComponent>(moAvatar).Pulling,Is.EqualTo(moCache));
            Assert.That(SComp<PullableComponent>(moCache).Puller,Is.EqualTo(moAvatar));
            Assert.That(SComp<PullableComponent>(moCache).PullJointId,Is.EqualTo(joint));
            Assert.That(SComp<TransformComponent>(moCache).MapUid,Is.EqualTo(moMap));
            Assert.That(SComp<TransformComponent>(moCache).GridUid,Is.EqualTo(moGrid));
        }

        void CheckMoStationRewards()
        {
            Assert.That(reward.IsValid() && moReward.IsValid(),Is.True);
            Assert.That(moReward,Is.Not.EqualTo(reward));
            Assert.That(SComp<ByteforgeComponent>(byteforge).VisualPulseSerial,Is.EqualTo(pulseBefore+2+priorMo.Count));
            ObserveStationRewardSet(stationCrates.Append(reward).Concat(priorMo.Select(x=>x.Reward)).Append(moReward));
            Assert.That(SEntMan.Deleted(reward) || SEntMan.Deleted(moReward),Is.False);
            Assert.That(StationRewardCrates(),Is.EquivalentTo(stationCrates.Append(reward).Concat(priorMo.Select(x=>x.Reward)).Append(moReward)));
            CheckParkedStationRewards();
            Assert.That(rewardContents,Is.Not.Empty);
            Assert.That(moRewardContents,Is.Not.Empty);
            Assert.That(moRewardContents.Overlaps(rewardContents),Is.False);
            foreach(var completed in priorMo)
            {
                Assert.That(completed.Reward,Is.Not.EqualTo(moReward));
                Assert.That(SComp<EntityStorageComponent>(completed.Reward).Contents.ContainedEntities,Is.EquivalentTo(completed.RewardContents));
                Assert.That(moRewardContents.Overlaps(completed.RewardContents),Is.False);
                Assert.That(completed.RewardContents.Any(SEntMan.Deleted),Is.False);
            }
            Assert.That(rewardContents.Concat(moRewardContents).Any(SEntMan.Deleted),Is.False);
            foreach(var crate in new[]{reward,moReward})
            {
                Assert.That(SComp<TransformComponent>(crate).MapUid,Is.EqualTo(map));
                Assert.That(SComp<TransformComponent>(crate).GridUid,Is.EqualTo(grid));
            }
            Assert.That(SComp<EntityStorageComponent>(reward).Contents.ContainedEntities,Is.EquivalentTo(rewardContents));
            Assert.That(SComp<EntityStorageComponent>(moReward).Contents.ContainedEntities,Is.EquivalentTo(moRewardContents));
        }

        void CheckMoBaitStock(bool requireClosed)
        {
            Assert.That(moBaitIssuer,Is.SameAs(SComp<MudwaterBaitIssuerComponent>(moBaitCrate)));
            Assert.That(moBaitIssuer.Attempted&&moBaitIssuer.Bound,Is.True);
            Assert.That(moBaitIssuer.Crate,Is.EqualTo(moBaitCrate));Assert.That(moBaitIssuer.Server,Is.EqualTo(server));
            Assert.That(moBaitIssuer.Map,Is.EqualTo(moMap));Assert.That(moBaitIssuer.Grid,Is.EqualTo(moGrid));
            Assert.That(moBaitIssuer.Generation,Is.EqualTo(moBaitIssueGeneration));
            Assert.That(moBaitIssuer.Originals,Is.EquivalentTo(moBaitOriginals.Keys));
            Assert.That(moBaitOriginals,Has.Count.EqualTo(24));
            Assert.That(moBaitStorage,Is.SameAs(SComp<EntityStorageComponent>(moBaitCrate)));
            Assert.That(moBaitStorage.Contents,Is.SameAs(containers.GetContainer(moBaitCrate,"entity_storage")));
            Assert.That(SComp<TransformComponent>(moBaitCrate).Coordinates,Is.EqualTo(new EntityCoordinates(moGrid,new Vector2(5.5f,25.5f))));
            Assert.That(moSpentBait.IsSubsetOf(moBaitOriginals.Keys),Is.True);
            var current=new HashSet<EntityUid>();
            var q=SEntMan.AllEntityQueryEnumerator<MudwaterIssuedBaitRuntimeComponent,TransformComponent>();
            while(q.MoveNext(out var uid,out var issue,out var tx))
            {
                // This controlled fixture has exactly one paid MO runtime.
                // No domain/source filter may hide an extra or displaced bait UID.
                Assert.That(issue.Server,Is.EqualTo(server));Assert.That(issue.Map,Is.EqualTo(moMap));Assert.That(issue.Grid,Is.EqualTo(moGrid));
                Assert.That(tx.MapUid,Is.EqualTo(moMap));Assert.That(tx.GridUid,Is.EqualTo(moGrid));
                Assert.That(moBaitOriginals.TryGetValue(uid,out var original)&&ReferenceEquals(issue,original),Is.True);
                Assert.That(issue.Issuer,Is.SameAs(moBaitIssuer));Assert.That(issue.Generation,Is.EqualTo(moBaitIssueGeneration));
                Assert.That((SComp<MetaDataComponent>(uid).Flags&MetaDataFlags.ExtraTransformEvents)!=0,Is.True);
                Assert.That(current.Add(uid),Is.True);
            }
            var live=moBaitOriginals.Keys.Except(moSpentBait).ToHashSet();
            Assert.That(current,Is.EquivalentTo(live));
            Assert.That(moSpentBait.All(SEntMan.Deleted),Is.True);
            Assert.That(live.Any(SEntMan.Deleted),Is.False);
            if(!requireClosed)return;
            Assert.That(moBaitStorage.Open,Is.False);
            // Every unspent portion is either in original crate or one exact
            // original mounted slot; no fabricated loose/refilled extra stock.
            var mounted=new HashSet<EntityUid>();
            foreach(var issuedRod in moOriginalSlots.Keys)
            {
                Assert.That(moBaitSlots.TryReadSlotState(issuedRod,out var slot),Is.True);
                if(slot.Bait is {} portion)Assert.That(mounted.Add(portion),Is.True);
            }
            Assert.That(mounted.IsSubsetOf(live),Is.True);
            Assert.That(moBaitStorage.Contents.ContainedEntities,Is.EquivalentTo(live.Except(mounted)));
            foreach(var portion in mounted)
                Assert.That(containers.TryGetContainingContainer(portion,out var slot)&&moOriginalSlots.Values.Any(x=>ReferenceEquals(x.BaitSlot,slot)),Is.True);
        }

        void CheckMoUnspent(MudwaterBaitSlotState reserved)
        {
            Assert.That(reserved.Bait,Is.Not.Null);
            var portion=reserved.Bait!.Value;
            Assert.That(moBaitSlots.TryCaptureUsable(rod,out var actual),Is.True);
            Assert.That(actual,Is.EqualTo(reserved));
            Assert.That(moSpentBait.Contains(portion),Is.False);Assert.That(SEntMan.Deleted(portion),Is.False);
            Assert.That(reserved.BaitIdentity,Is.SameAs(moBaitOriginals[portion]));
            CheckMoBaitStock(requireClosed:true);
        }

        void CheckMoDebited(MudwaterBaitSlotState reserved)
        {
            var portion=reserved.Bait!.Value;
            Assert.That(moSpentBait.Contains(portion),Is.True);
            Assert.That(SEntMan.Deleted(portion),Is.True);
            Assert.That(moBaitSlots.TryReadSlotState(rod,out var after),Is.True);
            Assert.That(after,Is.EqualTo(reserved with {Bait=null,BaitIdentity=null,BaitGeneration=unchecked(reserved.BaitGeneration+1),BaitRevision=0}));
            CheckMoBaitStock(requireClosed:true);
        }

        async Task ProveEmptyMoNativeCastDenied()
        {
            NetEntity start=default;NetCoordinates target=default;MudwaterBaitSlotState empty=default;
            await Server.WaitAssertion(()=>
            {
                ActiveOwner();CheckMoIncomplete(0,rodOnGrid:false);
                Assert.That(moBaitSlots.TryReadSlotState(rod,out empty),Is.True);
                Assert.That(empty,Is.EqualTo(moOriginalSlots[rod]));
                Assert.That(moBaitSlots.TryCaptureUsable(rod,out _),Is.False);
                Assert.That(moSpentBait,Is.Empty);Assert.That(moBaitStorage.Contents.ContainedEntities,Has.Count.EqualTo(24));
                _=DomainAt("ArcaneMudwaterSummerBendFishingWater",16.5f,21.5f);
                var action=SComp<FishingRodComponent>(rod).ThrowLureActionEntity!.Value;
                Assert.That(SComp<ActionComponent>(action).AttachedEntity,Is.EqualTo(moAvatar));
                start=SEntMan.GetNetEntity(action);
                target=SEntMan.GetNetCoordinates(new EntityCoordinates(moGrid,new Vector2(16.5f,21.5f)));
            });
            await Client.WaitPost(()=>CEntMan.EntityNetManager.SendSystemNetworkMessage(new RequestPerformActionEvent(start,target)));
            for(var i=0;i<20;i++)
            {
                await Pair.RunTicksSync(1);
                await Server.WaitAssertion(()=>
                {
                    Assert.That(cycle.GetState(moAvatar),Is.Null);
                    Assert.That(SComp<FishingRodComponent>(rod).FishingLure,Is.Null);
                    Assert.That(MoEntities("FishingLure"),Is.Empty);
                });
            }
            await Pair.RunUntilSynced();
            await Server.WaitAssertion(()=>
            {
                ActiveOwner();
                Assert.That(cycle.GetState(moAvatar),Is.Null);
                Assert.That(SComp<FishingRodComponent>(rod).FishingLure,Is.Null);
                Assert.That(SComp<FishingRodComponent>(rod).ThrowLureActionEntity,Is.Not.Null);
                Assert.That(moBaitSlots.TryReadSlotState(rod,out var actual),Is.True);Assert.That(actual,Is.EqualTo(empty));
                Assert.That(published.Observed,Is.Empty);Assert.That(run.Points,Is.EqualTo(moBeforePoints-1));Assert.That(AccountPoints(),Is.EqualTo(moBeforeAccount));
                CheckMoIncomplete(0,rodOnGrid:false);CheckMoBaitStock(requireClosed:true);
                Mark("actual native empty original MO basic rod cast on original active water denied; no lure/cycle, objective, debit or free fallback; all24 originals intact");
            });
        }

        async Task EnsureMoBaitAtBank()
        {
            bool loaded=false;int currentCatches=0;
            await Server.WaitAssertion(()=>
            {
                ActiveOwner();currentCatches=moFishIds.Count;
                CheckMoIncomplete(currentCatches,rodOnGrid:false);
                Assert.That(cycle.GetState(moAvatar),Is.Null);
                Assert.That(SComp<FishingRodComponent>(rod).FishingLure,Is.Null);
                Assert.That(moBaitSlots.TryReadSlotState(rod,out var current),Is.True);
                loaded=current.Bait!=null;
                if(loaded)CheckMoUnspent(current);
            });
            if(loaded)return; // pre-bite recall/timeout genuinely kept same portion
            // Walk only the exact existing dry bank/cabin corridor and original
            // real doors. A reload is ordinary physical player movement, never
            // direct position change or a new/newly issued bait/rod.
            await WalkCells([(12,22),(12,23),(11,23),(10,23),(9,23)]);
            await Door(moNorthDoor,true);
            await WalkCells([(8,23),(7,23)]);
            await CloseMoNorthReturnDoor(currentCatches);
            await WalkCells([(7,24),(6,24),(5,24)]);
            await LoadNativeCabinPortion(currentCatches);
            await WalkCells([(6,24),(7,24),(7,23)]);
            await Door(moNorthDoor,true);
            await WalkCells([(8,23),(9,23)]);
            if(claimFragments)await CloseMoNorthOutboundDoor(currentCatches);
            else await Door(moNorthDoor,false);
            await WalkCells([(10,23),(11,23),(12,23),(12,22),(12,21)]);
            await Server.WaitAssertion(()=>
            {
                CheckMoIncomplete(currentCatches,rodOnGrid:false);
                Assert.That(moBaitSlots.TryCaptureUsable(rod,out var actual),Is.True);CheckMoUnspent(actual);
                Mark($"actual dry cabin reload returned to original Summer Bend stand, same held rod={rod}, original portion={actual.Bait}, objective unchanged {currentCatches}/5");
            });
        }

        async Task LoadNativeCabinPortion(int expectedCatches)
        {
            EntityUid chosen=default;NetEntity netChosen=default,netRod=default;
            MudwaterBaitSlotState empty=default;ulong heldRevision=0;
            string expectedText=string.Empty;
            await Server.WaitAssertion(()=>
            {
                ActiveOwner();CheckMoIncomplete(expectedCatches,rodOnGrid:false);
                Assert.That(moBaitSlots.TryReadSlotState(rod,out empty),Is.True);Assert.That(empty.Bait,Is.Null);
                Assert.That(hands.EnumerateHeld(moAvatar),Is.EquivalentTo(new[]{rod}));
                Assert.That(interactions.InRangeUnobstructed(moAvatar,moBaitCrate),Is.True);
                // Freeze the exact original UID before opening. Dough first when
                // available, then Bread. This is a local pilot stock choice, not
                // source odds or a fish preference filter. Never spawn a new one.
                chosen=moBaitStorage.Contents.ContainedEntities.Where(uid=>moBaitOriginals.ContainsKey(uid)&&!moSpentBait.Contains(uid))
                    .OrderBy(uid=>Id(uid)=="ArcaneFishingBaitDough"?0:1).ThenBy(uid=>uid.Id).FirstOrDefault();
                Assert.That(chosen.IsValid(),Is.True,"Original finite authored cabin stock exhausted; no refill or alternate rig fallback.");
                netChosen=SEntMan.GetNetEntity(chosen);netRod=SEntMan.GetNetEntity(rod);
                expectedText=Loc.GetString("fishing-loaner-bait-load");
            });
            await PressTarget(ContentKeyFunctions.ActivateItemInWorld,moBaitCrate);
            await Pair.RunTicksSync(10);await Pair.RunUntilSynced();
            await Server.WaitAssertion(()=>
            {
                ActiveOwner();Assert.That(moBaitStorage.Open,Is.True);
                Assert.That(moBaitStorage.Contents.ContainedEntities,Is.Empty);
                Assert.That(containers.TryGetContainingContainer(chosen,out _),Is.False);
                Assert.That(interactions.InRangeUnobstructed(moAvatar,chosen),Is.True);
                CheckMoBaitStock(requireClosed:false);
            });
            // Real swap to empty hand so Use on the actual original exposed
            // bait UID is native pickup, not an attack with the held rod.
            await EnsureActive(rod);
            await TapBinding(ContentKeyFunctions.SwapHands);
            await Server.WaitAssertion(()=>Assert.That(hands.GetActiveItem(moAvatar),Is.Null));
            await PressTarget(EngineKeyFunctions.Use,chosen);
            await Pair.RunTicksSync(5);await Pair.RunUntilSynced();
            await Server.WaitAssertion(()=>
            {
                ActiveOwner();Assert.That(hands.EnumerateHeld(moAvatar),Is.EquivalentTo(new[]{rod,chosen}));
                Assert.That(hands.TryGetActiveItem(moAvatar,out var active)&&active==chosen,Is.True);
                Assert.That(moBaitSlots.TryReadSlotState(rod,out var current),Is.True);Assert.That(current,Is.EqualTo(empty));
                heldRevision=moBaitOriginals[chosen].Revision;
                CheckMoBaitStock(requireClosed:false);
            });
            // Actual client requests server-authored verbs of the held original
            // rod. Capture the correlated response and execute only the returned
            // real enabled native verb for this exact held portion; server
            // rebuilds/revalidates its offer/priority/holder/slot revisions.
            Verb? offer=null;bool responseSeen=false;
            var requestId=++moVerbRequestId;
            Action<VerbsResponseEvent> handler=message=>
            {
                if(message.Entity!=netRod||message.RequestId!=requestId)return;
                responseSeen=true;
                offer=message.Verbs?.Where(v=>v is InteractionVerb&&!v.Disabled&&!v.ClientExclusive&&v.Text==expectedText&&v.IconEntity==netChosen).SingleOrDefault();
            };
            await Client.WaitPost(()=>
            {
                var system=CEntMan.System<Content.Client.Verbs.VerbSystem>();
                system.OnVerbsResponse+=handler;
                system.GetVerbs(netRod,Client.AttachedEntity!.Value,[typeof(InteractionVerb)],out _,requestId:requestId);
            });
            try
            {
                for(var i=0;i<30;i++)
                {
                    await Pair.RunTicksSync(1);
                    var received=false;
                    await Client.WaitPost(()=>received=responseSeen);
                    if(received)break;
                }
                await Client.WaitAssertion(()=>
                {
                    Assert.That(responseSeen,Is.True,"Actual correlated server-authored load verb response absent.");
                    Assert.That(offer,Is.Not.Null,"Actual original bait load verb not available for current held portion/rod.");
                    Assert.That(offer!.Priority,Is.GreaterThan(moLastLoadPriority));
                    moLastLoadPriority=offer.Priority;
                });
                await Client.WaitPost(()=>CEntMan.System<Content.Client.Verbs.VerbSystem>().ExecuteVerb(netRod,offer!));
                await Pair.RunTicksSync(10);await Pair.RunUntilSynced();
            }
            finally { await Client.WaitPost(()=>CEntMan.System<Content.Client.Verbs.VerbSystem>().OnVerbsResponse-=handler); }
            await Server.WaitAssertion(()=>
            {
                ActiveOwner();Assert.That(moBaitSlots.TryCaptureUsable(rod,out var mounted),Is.True);
                Assert.That(mounted,Is.EqualTo(empty with {Bait=chosen,BaitIdentity=moBaitOriginals[chosen],BaitGeneration=unchecked(empty.BaitGeneration+1),BaitRevision=heldRevision+2}));
                Assert.That(moBaitOriginals[chosen].Revision,Is.EqualTo(heldRevision+2));
                Assert.That(containers.TryGetContainingContainer(chosen,out var slot)&&ReferenceEquals(slot,mounted.BaitSlot),Is.True);
                Assert.That(hands.IsHolding(moAvatar,chosen),Is.False);Assert.That(hands.EnumerateHeld(moAvatar),Is.EquivalentTo(new[]{rod}));
                Assert.That(SEntMan.Deleted(chosen),Is.False);
                CheckMoBaitStock(requireClosed:false);
                Mark($"actual correlated native server load verb accepted original physical bait={chosen} into original held rod={rod}, exact generation/revision advance, no deletion/duplicate");
            });
            await PressTarget(ContentKeyFunctions.ActivateItemInWorld,moBaitCrate);
            await Pair.RunTicksSync(10);await Pair.RunUntilSynced();
            await EnsureActive(rod);
            await Server.WaitAssertion(()=>
            {
                Assert.That(moBaitStorage.Open,Is.False);
                Assert.That(moBaitSlots.TryCaptureUsable(rod,out var actual),Is.True);Assert.That(actual.Bait,Is.EqualTo(chosen));
                CheckMoUnspent(actual);CheckMoIncomplete(expectedCatches,rodOnGrid:false);
            });
        }

        async Task ProveUnspentPreNibbleRecall()
        {
            NetEntity action=default;NetCoordinates target=default;EntityUid lure=default;
            MudwaterBaitSlotState reserved=default;uint nonce=0;
            EntityUid originalStartUid=default;NetEntity originalStartNet=default,netOriginalRod=default;
            ActionComponent originalStart=null!;ActionCooldown originalCooldown=default;
            await Server.WaitAssertion(()=>
            {
                ActiveOwner();CheckMoIncomplete(0,rodOnGrid:false);
                Assert.That(moBaitSlots.TryCaptureUsable(rod,out reserved),Is.True);CheckMoUnspent(reserved);
                var start=SComp<FishingRodComponent>(rod).ThrowLureActionEntity!.Value;
                Assert.That(SComp<ActionComponent>(start).AttachedEntity,Is.EqualTo(moAvatar));action=SEntMan.GetNetEntity(start);
                originalStartUid=start;originalStartNet=action;netOriginalRod=SEntMan.GetNetEntity(rod);
                originalStart=SComp<ActionComponent>(start);
                Assert.That(originalStart.Enabled,Is.True);
                Assert.That(originalStart.UseDelay,Is.EqualTo(TimeSpan.FromSeconds(2.5)));
                Assert.That(SEntMan.System<SharedActionsSystem>().IsCooldownActive(originalStart),Is.False);
                target=SEntMan.GetNetCoordinates(new EntityCoordinates(moGrid,new Vector2(16.5f,21.5f)));
            });
            await Client.WaitPost(()=>CEntMan.EntityNetManager.SendSystemNetworkMessage(new RequestPerformActionEvent(action,target)));
            for(var i=0;i<20&&!lure.IsValid();i++)
            {
                await Pair.RunTicksSync(1);
                await Server.WaitAssertion(()=>
                {
                    if(SComp<FishingRodComponent>(rod).FishingLure is not {} actual)return;
                    lure=actual;
                    var view=cycle.GetState(moAvatar)!.Value;
                    Assert.That(view.Phase,Is.EqualTo(FloatPhase.Cast));nonce=view.Nonce;
                    Assert.That(moNonces.Add(nonce)&&!nonces.Contains(nonce),Is.True);
                    CheckMoUnspent(reserved);
                    Assert.That(SComp<ActionComponent>(originalStartUid),Is.SameAs(originalStart));
                    Assert.That(originalStart.Cooldown.HasValue,Is.True);
                    originalCooldown=originalStart.Cooldown!.Value;
                    Assert.That(originalCooldown.End-originalCooldown.Start,Is.EqualTo(originalStart.UseDelay));
                    Assert.That(SEntMan.System<SharedActionsSystem>().IsCooldownActive(originalStart),Is.True);
                    var pull=SComp<FishingRodComponent>(rod).PullLureActionEntity!.Value;
                    Assert.That(SComp<ActionComponent>(pull).AttachedEntity,Is.EqualTo(moAvatar));
                    action=SEntMan.GetNetEntity(pull);
                });
            }
            Assert.That(lure.IsValid(),Is.True,"The actual loaded original rod must cast before testing native early recall.");
            await Pair.RunUntilSynced();
            await Server.WaitAssertion(()=>
            {
                Assert.That(cycle.GetState(moAvatar)!.Value.Nonce,Is.EqualTo(nonce));
                Assert.That(cycle.GetState(moAvatar)!.Value.Phase,Is.EqualTo(FloatPhase.Cast).Or.EqualTo(FloatPhase.Settled));
                CheckMoUnspent(reserved);
            });
            await Client.WaitPost(()=>CEntMan.EntityNetManager.SendSystemNetworkMessage(new RequestPerformActionEvent(action)));
            await Pair.RunTicksSync(10);await Pair.RunUntilSynced();
            await Server.WaitAssertion(()=>
            {
                Assert.That(cycle.GetState(moAvatar),Is.Null);Assert.That(SComp<FishingRodComponent>(rod).FishingLure,Is.Null);
                Assert.That(SEntMan.Deleted(lure),Is.True);Assert.That(moSpentBait,Is.Empty);
                CheckMoUnspent(reserved);CheckMoIncomplete(0,rodOnGrid:false);
                Mark($"actual native pre-Nibble recall of original loaded MO rod nonce={nonce}, exact original physical bait={reserved.Bait} remains mounted and all24 originals survive; no objective/reward");
                CheckRestoredCastUnspent();
                Assert.That(SEntMan.System<SharedActionsSystem>().IsCooldownActive(originalStart),Is.True);
            });

            // The restored ActionStartFishing is the original action, not a new one.
            // Its native useDelay remains after even a proper pre-bite recall.
            // Send one real immediate recast through the attached client, while
            // the unchanged recorded deadline is still in the future. No reset.
            await Client.WaitAssertion(()=>CheckReplicatedCast(expectCooling:true));
            await Client.WaitPost(()=>CEntMan.EntityNetManager.SendSystemNetworkMessage(new RequestPerformActionEvent(originalStartNet,target)));
            for(var i=0;i<20;i++)
            {
                await Pair.RunTicksSync(1);
                await Server.WaitAssertion(()=>
                {
                    Assert.That(SEntMan.System<SharedActionsSystem>().IsCooldownActive(originalStart),Is.True);
                    Assert.That(cycle.GetState(moAvatar),Is.Null);
                    Assert.That(SComp<FishingRodComponent>(rod).FishingLure,Is.Null);
                    Assert.That(MoEntities("FishingLure"),Is.Empty);
                });
            }
            await Pair.RunUntilSynced();
            int waitBudget=0;
            await Server.WaitAssertion(()=>
            {
                CheckRestoredCastUnspent();
                Assert.That(SEntMan.System<SharedActionsSystem>().IsCooldownActive(originalStart),Is.True);
                var remaining=originalCooldown.End-SGameTiming.CurTime;
                Assert.That(remaining,Is.GreaterThan(TimeSpan.Zero));
                waitBudget=(int)Math.Ceiling(remaining.TotalSeconds/SGameTiming.TickPeriod.TotalSeconds)+2;
                Assert.That(waitBudget,Is.InRange(1,(int)Math.Ceiling(originalStart.UseDelay!.Value.TotalSeconds/SGameTiming.TickPeriod.TotalSeconds)+2));
                Mark($"actual immediate native MO recast denied before retained action={originalStartUid} cooldown end={originalCooldown.End}; same mounted original={reserved.Bait}, all24 originals, no lure/cycle/receipt/reward");
            });

            // Advance ordinary ticks only, bounded by the actual server deadline
            // and its tick period; not an invented sleep, time scale or cooldown setter.
            bool ready=false;
            for(var i=0;i<waitBudget&&!ready;i++)
            {
                await Pair.RunTicksSync(1);
                await Server.WaitAssertion(()=>
                {
                    Assert.That(SComp<ActionComponent>(originalStartUid),Is.SameAs(originalStart));
                    Assert.That(originalStart.Cooldown,Is.EqualTo(originalCooldown));
                    Assert.That(cycle.GetState(moAvatar),Is.Null);
                    ready=SGameTiming.CurTime>=originalCooldown.End;
                });
            }
            Assert.That(ready,Is.True,"Wait for the exact native restored action deadline, never clear it or retry a refused real cast.");
            await Server.WaitAssertion(()=>
            {
                CheckRestoredCastUnspent();
                Assert.That(SGameTiming.CurTime,Is.GreaterThanOrEqualTo(originalCooldown.End));
                Assert.That(SGameTiming.CurTime-originalCooldown.End,Is.LessThanOrEqualTo(SGameTiming.TickPeriod+SGameTiming.TickPeriod));
                Assert.That(SEntMan.System<SharedActionsSystem>().IsCooldownActive(originalStart),Is.False);
            });
            await Pair.RunUntilSynced();
            await Client.WaitAssertion(()=>CheckReplicatedCast(expectCooling:false));
            await Server.WaitAssertion(()=>
            {
                CheckRestoredCastUnspent();
                Assert.That(SEntMan.System<SharedActionsSystem>().IsCooldownActive(originalStart),Is.False);
                moFirstReadyCastAction=originalStartUid;moFirstReadyCastCooldown=originalCooldown;
                Mark($"actual same native MO cast action={originalStartUid} ready after retained deadline={originalCooldown.End}, actual client synced; next genuine cast must succeed with same original={reserved.Bait}");
            });

            void CheckRestoredCastUnspent()
            {
                ActiveOwner();
                Assert.That(SComp<FishingRodComponent>(rod).ThrowLureActionEntity,Is.EqualTo(originalStartUid));
                Assert.That(SComp<ActionComponent>(originalStartUid),Is.SameAs(originalStart));
                Assert.That(originalStart.AttachedEntity,Is.EqualTo(moAvatar));
                Assert.That(originalStart.Enabled,Is.True);
                Assert.That(originalStart.Cooldown,Is.EqualTo(originalCooldown));
                Assert.That(SEntMan.System<SharedActionsSystem>().GetActions(moAvatar).Any(a=>a.Owner==originalStartUid),Is.True);
                Assert.That(hands.TryGetActiveItem(moAvatar,out var held)&&held==rod,Is.True);
                Assert.That(cycle.GetState(moAvatar),Is.Null);
                Assert.That(SComp<FishingRodComponent>(rod).FishingLure,Is.Null);
                Assert.That(MoEntities("FishingLure"),Is.Empty);
                Assert.That(moSpentBait,Is.Empty);Assert.That(moBaitOriginals.Count,Is.EqualTo(24));
                Assert.That(published.Observed,Is.Empty);Assert.That(moNonces,Is.EquivalentTo(new[]{nonce}));
                CheckMoUnspent(reserved);CheckMoIncomplete(0,rodOnGrid:false);
            }

            void CheckReplicatedCast(bool expectCooling)
            {
                Assert.That(Client.AttachedEntity,Is.Not.Null);
                var localRod=CEntMan.GetEntity(netOriginalRod);var localStart=CEntMan.GetEntity(originalStartNet);
                var localRodState=CEntMan.GetComponent<FishingRodComponent>(localRod);
                var localAction=CEntMan.GetComponent<ActionComponent>(localStart);
                Assert.That(localRodState.ThrowLureActionEntity,Is.EqualTo(localStart));
                Assert.That(localRodState.FishingLure,Is.Null);
                Assert.That(localAction.AttachedEntity,Is.EqualTo(Client.AttachedEntity));
                Assert.That(localAction.Enabled,Is.True);
                Assert.That(localAction.Cooldown,Is.EqualTo(originalCooldown));
                var actions=CEntMan.System<SharedActionsSystem>();
                Assert.That(actions.GetActions(Client.AttachedEntity!.Value).Any(a=>a.Owner==localStart),Is.True);
                Assert.That(actions.IsCooldownActive(localAction,CGameTiming.CurTime),Is.EqualTo(expectCooling));
            }
        }

        async Task CatchMoAttempt(int count)
        {
            // Same genuine connected-client cast/Z/Ctrl+PgUp/Dn sequence as the
            // independently executed first MO catch, with a five-receipt ledger oracle.
            const string domain=MudwaterLoanerRuntimeComponent.Domain;
            const string profile="ArcaneMudwaterSummerBendFishingWater";
            const float x=16.5f,y=21.5f;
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
            MudwaterBaitSlotState reserved=default;
            EntityUid spentCandidate=default;
            bool debited=false;
            bool rewardNoHit=false;
            float rewardQuality=0f;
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
                Assert.That(run.CurrentDomain,Is.EqualTo(domain));
                Assert.That(domainMap,Is.EqualTo(moMap));
                Assert.That(currentAvatar,Is.EqualTo(moAvatar));
                Assert.That(before,Is.InRange(0,4));
                Assert.That(eventsBefore,Is.EqualTo(before));
                Assert.That(run.ObjectiveCompleted,Is.False);
                Assert.That(run.WasRandomizedRun,Is.False);
                Assert.That(run.ActiveConnections,Is.EquivalentTo(new[]{currentAvatar}));
                Assert.That(pointsBefore,Is.EqualTo(moBeforePoints-1));
                Assert.That(accountBefore,Is.EqualTo(moBeforeAccount));
                CheckMoIncomplete(before,rodOnGrid:false);
                CheckMoOriginal(rod,onGrid:false);
                Assert.That(hands.TryGetActiveItem(currentAvatar,out var held) && held==rod,Is.True);
                Assert.That(moBaitSlots.TryCaptureUsable(rod,out reserved),Is.True);
                spentCandidate=reserved.Bait!.Value;
                Assert.That(moBaitOriginals.ContainsKey(spentCandidate),Is.True);
                Assert.That(moSpentBait.Contains(spentCandidate),Is.False);
                CheckMoUnspent(reserved);
                _=DomainAt(profile,x,y);
                var action=SComp<FishingRodComponent>(rod).ThrowLureActionEntity!.Value;
                Assert.That(SComp<ActionComponent>(action).AttachedEntity,Is.EqualTo(currentAvatar));
                if(count==1)
                {
                    Assert.That(moFirstReadyCastAction.IsValid(),Is.True);
                    Assert.That(action,Is.EqualTo(moFirstReadyCastAction));
                    Assert.That(SComp<ActionComponent>(action).Cooldown,Is.EqualTo(moFirstReadyCastCooldown));
                    Assert.That(SEntMan.System<SharedActionsSystem>().IsCooldownActive(SComp<ActionComponent>(action)),Is.False);
                }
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
                    Assert.That(moNonces.Add(nonce) && !nonces.Contains(nonce),Is.True);
                    CheckMoUnspent(reserved);
                    Mark($"actual native MO Cast observed: rod={rod} lure={lure} nonce={nonce} original basic, reserved original unspent portion={spentCandidate}");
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
                    if(!nibble)CheckMoUnspent(reserved);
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
                // The actual first server Nibble could only follow one native
                // synchronous deletion of this exact reserved original portion.
                Assert.That(moSpentBait.Add(spentCandidate),Is.True);
                debited=true;CheckMoDebited(reserved);
                Assert.That(zones.TryGetZone(lure,out var water),Is.True);
                Assert.That(Id(water.Owner),Is.EqualTo(profile));
                Assert.That(SEntMan.HasComponent<ThrownItemComponent>(lure),Is.False);
                CheckMoOriginal(rod,onGrid:false);
                Mark($"actual native MO basic Nibble observed: lure={lure} nonce={nonce}; exact physical portion={spentCandidate} deleted once, slot generation+1, all other original finite stock unchanged/live");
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
            await Server.WaitAssertion(()=>
            {
                Mark($"actual client Ready observed before physical Z retrieval, nonce={nonce}, pulls={pulls}, releases={releases}");
                CheckMoDebited(reserved);
                CheckMoOriginal(rod,onGrid:false);
                Assert.That(run.ActiveConnections,Is.EquivalentTo(new[]{moAvatar}));
                rewardNoHit=SComp<AvatarConnectionComponent>(moAvatar).NoHit;
                rewardQuality=run.QualityBonus;
            });
            await SendZ();
            TimeSpan clientRealEnd=default;
            await Client.WaitAssertion(()=>clientRealEnd=CGameTiming.RealTime);
            await Server.WaitAssertion(()=>
            {
                Assert.That(cycle.GetState(currentAvatar),Is.Null);
                Assert.That(SComp<FishingRodComponent>(rod).FishingLure,Is.Null);
                Assert.That(SEntMan.Deleted(lure),Is.True);
                Assert.That(debited,Is.True);CheckMoDebited(reserved);
                var newEvents=published.Observed.Skip(eventsBefore).ToArray();
                var delta=run.ObjectivePoints-before;
                if(delta==0)
                {
                    Assert.That(newEvents,Is.Empty); // legitimate non-fish or failed award
                    Assert.That(run.Points,Is.EqualTo(pointsBefore));
                    Assert.That(AccountPoints(),Is.EqualTo(accountBefore));
                    CheckMoIncomplete(before,rodOnGrid:false);
                    Mark($"{domain} attempt {count}: genuine non-fish/no objective");
                    return;
                }
                Assert.That(delta,Is.EqualTo(1));
                Assert.That(newEvents,Has.Length.EqualTo(1));
                var (witness,match)=newEvents.Single();
                Assert.That(match,Is.True);
                Assert.That(moReceiptIds.Add(witness.ReceiptId) && witness.ReceiptId!=Guid.Empty && !receiptIds.Contains(witness.ReceiptId),Is.True);
                Assert.That(moFishIds.Add(witness.Fish) && !fishIds.Contains(witness.Fish),Is.True);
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
                Assert.That(witness.Prototype.Id,Is.EqualTo(Id(witness.Fish)));
                Assert.That(witness.Prototype.Id,Is.AnyOf("ArcaneFishLargemouthBass","ArcaneFishWhiteCrappie","ArcaneFishGrassPickerel"));
                Assert.That(SComp<TransformComponent>(witness.Fish).MapUid,Is.EqualTo(moMap));
                Assert.That(SComp<TransformComponent>(witness.Fish).GridUid,Is.EqualTo(moGrid));
                Assert.That(SEntMan.HasComponent<FishComponent>(witness.Fish),Is.True);
                Assert.That(SEntMan.HasComponent<ItemComponent>(witness.Fish),Is.True);
                Assert.That(SEntMan.HasComponent<BitrunningFishObjectiveCreditedComponent>(witness.Fish),Is.True);
                Assert.That(cycle.TryGetVerifiedCatch(witness.Fish,out var actual) && actual==witness,Is.True);
                Assert.That(run.ObjectivePoints,Is.EqualTo(before+1));
                if(before<4)
                {
                    Assert.That(run.Points,Is.EqualTo(pointsBefore));
                    Assert.That(AccountPoints(),Is.EqualTo(accountBefore));
                    Assert.That(run.ObjectiveCompleted,Is.False);
                    CheckMoIncomplete(before+1,rodOnGrid:false);
                }
                else
                {
                    // Same actual loaded nonrandom domain, and exactly one connected
                    // original body. Mirror the live production reward formula, never grant.
                    Assert.That(run.ActiveConnections,Is.EquivalentTo(new[]{moAvatar}));
                    Assert.That(SComp<AvatarConnectionComponent>(moAvatar).NoHit,Is.EqualTo(rewardNoHit));
                    Assert.That(run.QualityBonus,Is.EqualTo(rewardQuality));
                    var source=SProtoMan.Index<BitrunningVirtualDomainPrototype>(domain);
                    Assert.That(source.ID,Is.EqualTo(run.CurrentDomain));
                    Assert.That(source.Cost,Is.EqualTo(1));
                    Assert.That(source.IsFishing,Is.True);
                    Assert.That(source.Difficulty,Is.EqualTo(BitrunningDifficulty.Peaceful));
                    Assert.That(source.ObjectiveType,Is.EqualTo(BitrunningObjectiveType.CatchFish));
                    Assert.That(source.ObjectiveTarget,Is.EqualTo(5));
                    Assert.That(source.ServerRewardPoints,Is.EqualTo(1));
                    Assert.That(source.BitrunningRewardPoints,Is.EqualTo(60));
                    Assert.That(run.WasRandomizedRun,Is.False);
                    var multiplier=Math.Max(1f,1f+rewardQuality+(rewardNoHit ? .4f : 0f));
                    moEarnedPoints=pointsBefore+Math.Max(0,(int)MathF.Round(source.ServerRewardPoints*multiplier));
                    moEarnedAccount=accountBefore+(uint)Math.Max(0,(int)MathF.Round(source.BitrunningRewardPoints*multiplier));
                    Assert.That(run.ObjectiveCompleted,Is.True);
                    Assert.That(run.Points,Is.EqualTo(moEarnedPoints));
                    Assert.That(AccountPoints(),Is.EqualTo(moEarnedAccount));
                    Assert.That(run.HasExplicitCacheMarker,Is.True);
                    Assert.That(run.CacheCoordinates,Is.EqualTo(new EntityCoordinates(moGrid,new Vector2(3.5f,22.5f))));
                    Assert.That(DomainAt("BitrunningRewardCacheSpawnMarker",3.5f,22.5f).IsValid(),Is.True);
                    moCache=MoEntities("BitrunningObjectiveCacheStructure").Single();
                    var cachePose=SComp<TransformComponent>(moCache).Coordinates;
                    Assert.That(cachePose.EntityId,Is.EqualTo(moGrid));
                    CheckAt(cachePose.Position,3,22);
                    CheckMoCompleted(rodOnGrid:false,delivered:false);
                    Mark($"MO fifth physical catch awarded actual loaded base={source.ServerRewardPoints}/{source.BitrunningRewardPoints}, live NoHit={rewardNoHit} QualityBonus={rewardQuality:F4} multiplier={multiplier:F4}, server {pointsBefore}->{moEarnedPoints} and original card NP {accountBefore}->{moEarnedAccount}; freshly spawned original token={moCache} pose={cachePose}, zero extra station payout before delivery");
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
                    if(debited)CheckMoDebited(reserved);else CheckMoUnspent(reserved);
                    CheckMoIncomplete(before,rodOnGrid:false);
                    Mark($"{domain} attempt {count}: {reason}, actual committed bait debit={debited}, clientRealElapsed={failedRealEnd-clientRealStart}");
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

        async Task CloseMoNorthReturnDoor(int expectedCatches=5)
        {
            // Previous actual MO route: at this exact return cell (7,23), the
            // north door occasionally sees the original avatar as its sole native
            // blocker. Use its own read-only occupancy query, not CanClose (which
            // raises a mutable event). No other door or actor may use this path.
            var clearanceUsed=false;
            const float westGoal=7.37f; // Inside the original cell's strict .13 radius.
            Vector2 start=default;
            await Server.WaitAssertion(()=>
            {
                CheckOwnedReturnDoor(DoorState.Open);
                start=SComp<TransformComponent>(moAvatar).Coordinates.Position;
                var blockers=CurrentBlockers();
                if(blockers.Length==0)
                {
                    Mark($"MO north return door clearance not used; exact actor={moAvatar} at {start}, native blockers empty");
                    return;
                }
                Assert.That(blockers,Is.EquivalentTo(new[]{moAvatar}),"Non-actor, additional, or wrong native blocker; no clearance attempt.");
                // The proved historical x7.62 -> x7.46 case lies on this normal
                // westward axis. A smaller/ambiguous displacement cannot use
                // the existing WalkAxis's strict .13 stopping condition.
                Assert.That(start.X-westGoal,Is.GreaterThan(.13f).And.LessThanOrEqualTo(.26f));
                clearanceUsed=true;
                Mark($"MO north return door sole native actor blocker: original door={moNorthDoor}, actor={moAvatar} at {start}; one bounded west key-walk toward {westGoal:F2}");
            });
            if(clearanceUsed)
            {
                // One invocation of the existing bounded normal cardinal native
                // key walker. No transform/velocity edits, no wider acceptance,
                // no second click or correction, and release all pressed keys.
                await Key(EngineKeyFunctions.Walk,BoundKeyState.Down);
                try { await WalkAxis(westGoal,true); }
                finally { await Key(EngineKeyFunctions.Walk,BoundKeyState.Up); }
                await Pair.RunTicksSync(15);
                await Pair.RunUntilSynced();
                await Server.WaitAssertion(()=>
                {
                    CheckOwnedReturnDoor(DoorState.Open);
                    var final=SComp<TransformComponent>(moAvatar).Coordinates.Position;
                    Assert.That(final.X,Is.LessThan(start.X));
                    Assert.That(SComp<PhysicsComponent>(moAvatar).LinearVelocity.Length(),Is.LessThan(.05f));
                    Assert.That(CurrentBlockers(),Is.Empty,"One bounded ordinary west clearance did not clear the exact native north door; no retry.");
                    Mark($"MO north return door clearance used once: actual strict stationary pose {final}, native blockers empty");
                });
            }
            // Exactly one original actual door input/normal closure; never force
            // collision flags and never attempt a second click on a blocked door.
            await Door(moNorthDoor,false);
            await Server.WaitAssertion(()=>
            {
                CheckOwnedReturnDoor(DoorState.Closed);
                Assert.That(CurrentBlockers(),Is.Empty);
                Mark($"MO native north return door actual strict closure, clearanceUsed={clearanceUsed}");
            });

            EntityUid[] CurrentBlockers()
            {
                var door=SComp<DoorComponent>(moNorthDoor);
                return SEntMan.System<SharedDoorSystem>().GetColliding(moNorthDoor,
                    checkFixtureCollision:door.CheckFixtureCollision,allowMachineLayer:door.PerformCollisionCheck).ToArray();
            }

            void CheckOwnedReturnDoor(DoorState expected)
            {
                ActiveOwner();
                Assert.That(currentAvatar,Is.EqualTo(moAvatar));
                Assert.That(controlled,Is.EqualTo(moAvatar));
                Assert.That(movementMap,Is.EqualTo(moMap));
                Assert.That(movementGrid,Is.EqualTo(moGrid));
                Assert.That(moNorthDoor,Is.EqualTo(DomainAt("WoodDoor",8.5f,23.5f)));
                Assert.That(moNorthDoor,Is.Not.EqualTo(moDivider));
                var door=SComp<DoorComponent>(moNorthDoor);
                Assert.That(door.State,Is.EqualTo(expected));
                Assert.That(door.PerformCollisionCheck,Is.True);
                Assert.That(SComp<PhysicsComponent>(moNorthDoor).CanCollide,Is.EqualTo(expected==DoorState.Closed));
                var pose=SComp<TransformComponent>(moAvatar).Coordinates;
                Assert.That(pose.EntityId,Is.EqualTo(moGrid));
                CheckAt(pose.Position,7,23);
                Assert.That(((int)MathF.Floor(pose.Position.X),(int)MathF.Floor(pose.Position.Y)),Is.EqualTo((7,23)));
                Assert.That(interactions.InRangeUnobstructed(moAvatar,moNorthDoor),Is.True);
                Assert.That(hands.TryGetActiveItem(moAvatar,out var held) && held==rod,Is.True);
                Assert.That(moFishIds.Count,Is.EqualTo(expectedCatches));
                if(expectedCatches==5) CheckMoCompleted(rodOnGrid:false,delivered:false);
                else CheckMoIncomplete(expectedCatches,rodOnGrid:false);
            }
        }

        async Task CloseMoNorthOutboundDoor(int expectedCatches)
        {
            // Mirror the existing west return clearance, only for the two original east
            // outbound cells in this controlled long test. The prior failure did not capture
            // blocker identities. Read the actual native collision set before any door input;
            // only the sole original avatar may receive one ordinary same-cell east movement.
            Assert.That(claimFragments,Is.True);
            Assert.That(expectedCatches,Is.InRange(0,4));
            var clearanceUsed=false;
            const float eastGoal=9.63f; // Inside the original (9,23) cell's strict .13 oracle.
            Vector2 start=default;
            MudwaterBaitSlotState originalSlot=default;
            await Pair.RunTicksSync(15);await Pair.RunUntilSynced();
            await Server.WaitAssertion(()=>
            {
                Assert.That(moBaitSlots.TryReadSlotState(rod,out originalSlot),Is.True);
                CheckOwnedOutboundDoor(DoorState.Open);
                start=SComp<TransformComponent>(moAvatar).Coordinates.Position;
                Assert.That(SComp<PhysicsComponent>(moAvatar).LinearVelocity.Length(),Is.LessThan(.05f));
                var blockers=CurrentBlockers();
                if(blockers.Length==0)
                {
                    Mark($"MO north outbound door clearance not used; exact actor={moAvatar} at {start}, native blockers empty, current catches={expectedCatches}");
                    return;
                }
                Assert.That(blockers,Is.EquivalentTo(new[]{moAvatar}),"Non-actor, additional, or wrong native east blocker; no clearance attempt.");
                // The old strict center check already bounds X >= 9.37. The one east target at
                // 9.63 cannot authorize a different cell; reject a no-op/smaller ambiguous move.
                Assert.That(start.X,Is.LessThan(9.5f));
                Assert.That(eastGoal-start.X,Is.GreaterThan(.13f));
                clearanceUsed=true;
                Mark($"MO north outbound door sole native actor blocker: original door={moNorthDoor}, actor={moAvatar} at {start}; one bounded east key-walk toward {eastGoal:F2}, current catches={expectedCatches}");
            });
            if(clearanceUsed)
            {
                await Key(EngineKeyFunctions.Walk,BoundKeyState.Down);
                try { await WalkAxis(eastGoal,true); }
                finally { await Key(EngineKeyFunctions.Walk,BoundKeyState.Up); }
                await Pair.RunTicksSync(15);await Pair.RunUntilSynced();
                await Server.WaitAssertion(()=>
                {
                    CheckOwnedOutboundDoor(DoorState.Open);
                    var final=SComp<TransformComponent>(moAvatar).Coordinates.Position;
                    Assert.That(final.X,Is.GreaterThan(start.X));
                    Assert.That(SComp<PhysicsComponent>(moAvatar).LinearVelocity.Length(),Is.LessThan(.05f));
                    Assert.That(CurrentBlockers(),Is.Empty,"One bounded ordinary east clearance did not clear the exact native north door; no retry.");
                    Mark($"MO north outbound door clearance used once: actual strict stationary pose {final}, native blockers empty");
                });
            }
            // Exactly one original actual door input. No alternate door, forced close, second
            // click, fixture/transform/velocity edits, or changed ownership/slot/receipt.
            await Door(moNorthDoor,false);
            await Server.WaitAssertion(()=>
            {
                CheckOwnedOutboundDoor(DoorState.Closed);
                Assert.That(CurrentBlockers(),Is.Empty);
                Mark($"MO native north outbound door actual strict closure, clearanceUsed={clearanceUsed}, same current catches={expectedCatches}, same slot={originalSlot.Bait}");
            });

            EntityUid[] CurrentBlockers()
            {
                var door=SComp<DoorComponent>(moNorthDoor);
                return SEntMan.System<SharedDoorSystem>().GetColliding(moNorthDoor,
                    checkFixtureCollision:door.CheckFixtureCollision,allowMachineLayer:door.PerformCollisionCheck).ToArray();
            }

            void CheckOwnedOutboundDoor(DoorState expected)
            {
                ActiveOwner();
                Assert.That(currentAvatar,Is.EqualTo(moAvatar));
                Assert.That(controlled,Is.EqualTo(moAvatar));
                Assert.That(movementMap,Is.EqualTo(moMap));
                Assert.That(movementGrid,Is.EqualTo(moGrid));
                Assert.That(moNorthDoor,Is.EqualTo(DomainAt("WoodDoor",8.5f,23.5f)));
                Assert.That(moNorthDoor,Is.Not.EqualTo(moDivider));
                var door=SComp<DoorComponent>(moNorthDoor);
                Assert.That(door.State,Is.EqualTo(expected));
                Assert.That(door.PerformCollisionCheck,Is.True);
                Assert.That(SComp<PhysicsComponent>(moNorthDoor).CanCollide,Is.EqualTo(expected==DoorState.Closed));
                var pose=SComp<TransformComponent>(moAvatar).Coordinates;
                Assert.That(pose.EntityId,Is.EqualTo(moGrid));
                CheckAt(pose.Position,9,23);
                Assert.That(((int)MathF.Floor(pose.Position.X),(int)MathF.Floor(pose.Position.Y)),Is.EqualTo((9,23)));
                Assert.That(interactions.InRangeUnobstructed(moAvatar,moNorthDoor),Is.True);
                Assert.That(hands.TryGetActiveItem(moAvatar,out var held) && held==rod,Is.True);
                Assert.That(moFishIds.Count,Is.EqualTo(expectedCatches));
                Assert.That(cycle.GetState(moAvatar),Is.Null);
                CheckMoIncomplete(expectedCatches,rodOnGrid:false);
                Assert.That(moBaitSlots.TryReadSlotState(rod,out var slot),Is.True);
                Assert.That(slot,Is.EqualTo(originalSlot));
                if(originalSlot.Bait!=null)CheckMoUnspent(originalSlot);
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
        void Stage(string observation)
        {
            lock(traceWriter)
            {
                Assert.That(++traceLines,Is.LessThanOrEqualTo(claimFragments?6000:512),"Bounded controlled basic payout trace overflow.");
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


// The native engine emits a separate directed StartCollideEvent for each contact
// participant. Subscribe to original cargo-side (no production cargo-side handler),
// not the production sensor-side component/event pair. Record only actual contacts
// from cargo with either frozen original sensor; no event raising or mutation.
public sealed class EarnedMudwaterCacheContactProbeSystem : EntitySystem
{
    private EntityUid? _target;
    private EntityUid? _other;
    internal readonly List<(EntityUid Cargo,EntityUid Sensor,string CargoFixture,string SensorFixture)> Observed=[];

    public override void Initialize()
    {
        SubscribeLocalEvent<BitrunningObjectiveCargoComponent,StartCollideEvent>(OnCargoContact);
    }

    internal void Arm(EntityUid target,EntityUid other)
    {
        _target=target;
        _other=other;
        Observed.Clear();
    }

    private void OnCargoContact(Entity<BitrunningObjectiveCargoComponent> ent,ref StartCollideEvent args)
    {
        if(args.OurEntity!=ent.Owner || (args.OtherEntity!=_target && args.OtherEntity!=_other))
            return;
        Observed.Add((args.OurEntity,args.OtherEntity,args.OurFixtureId,args.OtherFixtureId));
    }
}

/// <summary>Passive client-side observer of the genuine owner-specific depot BUI messages.</summary>
[RegisterComponent]
public sealed partial class F1NativeDepotViewProbeComponent : Component
{
    public FishingDepotViewMessage? Last;
    public FishingDepotViewMessage? LastOperation;
}

public sealed partial class F1NativeDepotViewProbeSystem : EntitySystem
{
    public override void Initialize()
        => SubscribeLocalEvent<F1NativeDepotViewProbeComponent,FishingDepotViewMessage>(OnView);

    private static void OnView(Entity<F1NativeDepotViewProbeComponent> probe,ref FishingDepotViewMessage message)
    {
        if (probe.Comp.Last is {} prior && (message.Binding<prior.Binding ||
            message.Binding==prior.Binding && message.Acknowledged<prior.Acknowledged))
            return;
        if (probe.Comp.Last?.Binding!=message.Binding)probe.Comp.LastOperation=null;
        probe.Comp.Last=message;
        if (message.OperationResult.HasValue)probe.Comp.LastOperation=message;
    }
}
