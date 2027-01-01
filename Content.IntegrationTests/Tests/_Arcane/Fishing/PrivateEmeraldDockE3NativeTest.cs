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
using Content.Arcane.Client.Fishing;
using Content.Arcane.Common.Input;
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
using Content.Server.Construction.Components;
using Content.Shared.Construction.Components;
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

/// <summary>Conditional E3 private proof: after actual E2 native PASS and complete source peer.
/// Controlled station infrastructure/body only; all domain gear, bait and fish are original native
/// physical entities. The connected ordinary player's real console/pod, movement, native verbs,
/// cast action, Z and Ctrl+PgUp/Dn are the only way to play. No forced fish, public points, license,
/// generic completion or export. Equal fixture weights are not Wiki rates or public balance.</summary>
[NonParallelizable]
public sealed class PrivateEmeraldDockE3NativeTest : GameTest
{
    private const string Domain=PrivateEmeraldDockE3Resources.Domain;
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
        internal PrivateEmeraldE3LeaseAdmissionSnapshot Admission;
        internal bool InDomain;
        internal EntityUid Controlled => InDomain ? Avatar : Body;
        internal NetEntity NetControlled => InDomain ? NetAvatar : NetBody;
    }
    [Test]
    public async Task OriginalFiniteStockNativeCastLandFiveAndReturnWithoutPublicRewards()
    {
        var ticker=SEntMan.System<ServerGameTicker>();
        var maps=SEntMan.System<SharedMapSystem>();
        var stations=SEntMan.System<ServerStationSystem>();
        var minds=SEntMan.System<SharedMindSystem>();
        var accounts=SEntMan.System<BitrunningPointsSystem>();
        var inventory=SEntMan.System<InventorySystem>();
        var atmosphere=SEntMan.System<AtmosphereSystem>();
        var batteries=SEntMan.System<BatterySystem>();
        var mobState=SEntMan.System<MobStateSystem>();
        var interactions=SEntMan.System<SharedInteractionSystem>();
        var links=SEntMan.System<SharedDeviceLinkSystem>();
        var ui=SEntMan.System<SharedUserInterfaceSystem>();
        var hands=SEntMan.System<SharedHandsSystem>();
        var containers=SEntMan.System<SharedContainerSystem>();
        var transform=SEntMan.System<SharedTransformSystem>();
        var cycle=SEntMan.System<FloatCycleSystem>();
        var baitSlots=SEntMan.System<FishingBaitSlotSystem>();
        var waters=SEntMan.System<SharedFishingWaterSystem>();
        var lease=SEntMan.System<PrivateEmeraldE3LeaseSystem>();
        var owner=ServerSession!;
        Runner first=null!;
        EntityUid otherPod=default;
        EntityUid body=default,mind=default,card=default,station=default,grid=default,map=default;
        EntityUid console=default,server=default,byteforge=default,pod=default,gravityGenerator=default;
        EntityUid domainMap=default,domainGrid=default,eastRack=default,baitBox=default,rod=default;
        EntityUid south=default,east=default,divider=default;
        EntityUid originalStartUid=default;
        ActionComponent originalStart=null!;
        NetEntity originalStartNet=default;
        NetEntity netBody=default,netConsole=default,netServer=default;
        List<EntityUid> apcs=[],cables=[];
        HashSet<EntityUid> stationCrates=[],allFinalFish=[],allSpent=[];
        HashSet<uint> nonces=[];
        Dictionary<EntityUid,PrivateEmeraldE3LeaseItemSnapshot> originals=new();
        QuantumServerComponent run=null!;
        PrivateEmeraldDockE3Resources.ReadOnlyRoster roster=null!;
        var startingCharge=0f;
        var pulseBefore=0;
        long requestId=0;
        await Server.WaitAssertion(()=>PrivateEmeraldDockE3Resources.AssertMapResource(Server.ResolveDependency<IResourceManager>()));
        await PrivateEmeraldDockE3Resources.LoadFreshPair(Pair);
            // Deliberately small controlled station fixture; only infrastructure/body/card are fixture-created.
            // No authored WonderBox/ordinary-shift timing claim. Private closed V5 map loads through genuine native Quantum from the pair-local definition.
            await Server.WaitAssertion(() =>
            {
                Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.PreRoundLobby));
                Assert.That(owner.AttachedEntity, Is.Null);
                PrivateEmeraldDockE3Resources.AssertMapResource(Server.ResolveDependency<IResourceManager>());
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
                }, [grid], "Controlled private Emerald E3 QA");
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
                var created=minds.CreateMind(owner.UserId,"Controlled private Emerald E3");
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
                Assert.That(run.State,Is.EqualTo(BitrunningServerState.Ready));
                Mark($"actual controlled stock power ready; nameplate 4.8MJ, charge={startingCharge:F0}J, body={body} mind={mind} card={card}, original default server/NP zero");
            });
            await Client.WaitPost(()=>Client.ResolveDependency<IStateManager>().RequestStateChange<GameplayState>());
            await Pair.ReallyBeIdle(5);
            await Pump(10);
            await Pair.RunUntilSynced();
            await Client.WaitAssertion(()=>Assert.That(Client.AttachedEntity,Is.EqualTo(CEntMan.GetEntity(netBody))));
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
        // Real BUI deployment message; no direct server TryColdBoot.
        await Client.WaitPost(()=>CEntMan.System<SharedUserInterfaceSystem>().ClientSendUiMessage(
            CEntMan.GetEntity(netConsole),QuantumConsoleUiKey.Key,new QuantumConsoleLoadDomainMessage(Domain)));
        await Pump(20);
        await Pair.RunUntilSynced();
        await Server.WaitAssertion(()=>
        {
            StationOwner();
            Assert.That(run.State,Is.EqualTo(BitrunningServerState.Running));
            Assert.That(run.CurrentDomain,Is.EqualTo(Domain));
            Assert.That(run.ActiveConnections,Is.Empty);
            Assert.That(run.WasRandomizedRun,Is.False);
            domainMap=run.DomainMapUid!.Value;domainGrid=run.DomainGridUid!.Value;
            Assert.That(DomainMaps(),Is.EquivalentTo(new[]{domainMap}));
            roster=PrivateEmeraldDockE3Resources.Inspect(SEntMan,domainMap,domainGrid);
            foreach(var item in roster.Rods.Concat(roster.Parts).Concat(roster.Portions))
            {
                Assert.That(lease.TryReadItem(item,out var snapshot),Is.True);
                Assert.That(snapshot.Item,Is.EqualTo(item));
                Assert.That(snapshot.State,Is.EqualTo(PrivateEmeraldE3LeaseState.Available));
                Assert.That(snapshot.Owner,Is.Null);
                Assert.That(snapshot.Admission,Is.Null);
                originals.Add(item,snapshot);
            }
            Assert.That(originals,Has.Count.EqualTo(48));
            Assert.That(originals.Values.Select(x=>x.Generation).Distinct().Count(),Is.EqualTo(1));
            eastRack=roster.Racks[1];baitBox=roster.BaitBox;
            rod=containers.GetContainer(eastRack,"emerald-rod-1").ContainedEntities.Single();
            Assert.That(roster.Rods,Does.Contain(rod));
            originalStartUid=SComp<FishingRodComponent>(rod).ThrowLureActionEntity!.Value;
            originalStart=SComp<ActionComponent>(originalStartUid);
            originalStartNet=SEntMan.GetNetEntity(originalStartUid);
            Assert.That(SComp<MetaDataComponent>(originalStartUid).EntityPrototype?.ID,Is.EqualTo("ActionStartFishing"));
            Assert.That(originalStart.UseDelay,Is.EqualTo(TimeSpan.FromSeconds(2.5)));
            south=DomainAt("WoodDoor",5.5f,26.5f);
            east=DomainAt("WoodDoor",8.5f,29.5f);
            divider=DomainAt("WoodDoor",5.5f,31.5f);
            Assert.That(FishOnMap(domainMap),Is.Empty);
            CheckNoPublicReward();
            ReadProgress(0,0);
            Mark($"native private E3 ColdBoot: 48 physical stock, 603 closed cells, 2 targets+2 transit, rod={rod}, no fish or cache");
        });
        await CloseConsole(first);
        await WalkCells(first,[(2,1),(3,1)]);
        await EnterPod(first);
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
        await Take(eastRack,rod);
        await WalkCells(first,[(6,29),(5,29),(5,28),(4,28),(3,28)]);
        EntityUid portion=default;
        EntityUid? firstCache=null;
        int caught=0,spent=0,landed=0;
        // Each miss/escape is real. No replacement bait, no artificial selection, no guarantee.
        for(var attempt=0;attempt<24 && caught<5;attempt++)
        {
            if(!portion.IsValid())
            {
                await Server.WaitAssertion(()=>portion=roster.Portions.FirstOrDefault(x=>!allSpent.Contains(x)));
                if(!portion.IsValid())break;
                await Take(baitBox,portion);
                await EnsureActive(first,rod);
                if(attempt==0)
                {
                    // Same exact original UID, real native transfer both ways. A stale network
                    // offer must no longer match the regenerated verb after native revisions change.
                    var staleLoad=await Mount(portion,true);
                    var staleUnload=await Mount(portion,false);
                    await RejectOldMountOffer(portion,true,staleLoad);
                    await Mount(portion,true);
                    await RejectOldMountOffer(portion,false,staleUnload);
                }
                else await Mount(portion,true);
                await GoToStand();
            }
            // Every rejected transport leaves the exact original bait in the same slot.
            if(attempt==0)
            {
                await RejectCast(17.5f,25.5f,portion,"post-bite transit is not a cast target");
                await RejectCast(18.5f,26.5f,portion,"unchanged closed water is not a cast target");
                FishingBaitSlotState beforeRecall=default;
                PrivateEmeraldE3LeaseItemSnapshot originalBeforeRecall=default;
                await Server.WaitAssertion(()=>
                {
                    Assert.That(baitSlots.TryReadSlotState(rod,out beforeRecall),Is.True);
                    Assert.That(lease.TryReadItem(portion,out originalBeforeRecall),Is.True);
                });
                var before=await Cast(18.5f,25.5f);
                ActionCooldown retained=default;
                await Server.WaitAssertion(()=>retained=originalStart.Cooldown!.Value);
                await Recall();
                await Server.WaitAssertion(()=>
                {
                    Assert.That(SEntMan.Deleted(before.Lure),Is.True);
                    AssertMounted(portion);
                    Assert.That(baitSlots.TryReadSlotState(rod,out var afterRecall) && afterRecall==beforeRecall,Is.True);
                    Assert.That(lease.TryReadItem(portion,out var afterStock) && afterStock==originalBeforeRecall,Is.True);
                    ReadProgress(0,0);
                    Assert.That(FishOnMap(domainMap),Is.Empty);
                    Mark("actual early recall left initial original bait unconsumed");
                });
                await RejectImmediateRecastAfterRecall(portion,retained);
            }
            var result=await CatchAttempt(portion);
            if(result.Consumed)
            {
                spent++;
                Assert.That(allSpent.Add(portion),Is.True);
                await Server.WaitAssertion(()=>Assert.That(SEntMan.Deleted(portion),Is.True));
                portion=default;
            }
            if(result.Fish is {} fish)
            {
                landed++;
                caught++;
                Assert.That(allFinalFish.Add(fish),Is.True);
            }
            await Server.WaitAssertion(()=>
            {
                var cache=ReadProgress(caught,spent);
                CheckNoPublicReward();
                Assert.That(FishOnMap(domainMap),Is.EquivalentTo(allFinalFish));
                Assert.That(roster.Portions.Where(x=>SEntMan.Deleted(x)),Is.EquivalentTo(allSpent));
                if(caught==5) firstCache=cache;
                Mark($"physical attempts={attempt+1}, landed={landed}, spent={spent}, remaining originals={12-spent}, fish={result.Fish}, cache={cache}");
            });
            if(caught==5)break;
            if(!portion.IsValid())
            {
                await RejectEmptyHook();
                await BackToCrate();
            }
        }
        Assert.That(caught,Is.EqualTo(5),$"INCOMPLETE actual native E3: landed={landed}, spent={spent}/12, no forced fish or replenishment.");
        Assert.That(firstCache,Is.Not.Null,"Five genuine final fish are not enough unless the exact private cache exists.");
        // A sixth actual catch when stock remained at completion must not create another token.
        // Bounded natural retry on that same original if it retired before a nibble. No refill.
        var hadBaitForSixth=spent<12;
        if(hadBaitForSixth)
        {
            await BackToCrate();
            for(var attempt=0;attempt<24 && spent<12 && landed==5;attempt++)
            {
                if(!portion.IsValid())
                {
                    await Server.WaitAssertion(()=>portion=roster.Portions.First(x=>!allSpent.Contains(x)));
                    await Take(baitBox,portion);
                    await EnsureActive(first,rod);
                    await Mount(portion,true);
                    await GoToStand();
                }
                var result=await CatchAttempt(portion);
                if(!result.Consumed)
                {
                    await Server.WaitAssertion(()=>AssertMounted(portion));
                    continue;
                }
                spent++;
                Assert.That(allSpent.Add(portion),Is.True);
                portion=default;
                if(result.Fish is {} extra)
                {
                    landed++;
                    Assert.That(allFinalFish.Add(extra),Is.True);
                }
                await Server.WaitAssertion(()=>
                {
                    Assert.That(ReadProgress(5,spent),Is.EqualTo(firstCache));
                    Assert.That(FishOnMap(domainMap),Is.EquivalentTo(allFinalFish));
                    CheckNoPublicReward();
                });
                if(landed==5)await BackToCrate();
            }
            if(portion.IsValid())
            {
                await BackToCrate();
                await Mount(portion,false);
                await Return(baitBox,portion);
                portion=default;
            }
            Assert.That(landed,Is.EqualTo(6),"INCOMPLETE sixth-catch no-duplicate proof: actual remaining original bait did not produce another final fish in the bounded attempts.");
        }
        else
        {
            Mark("All twelve originals consumed to reach five; sixth requires another actual run, not a refill.");
        }
        await Server.WaitAssertion(()=>
        {
            Assert.That(ReadProgress(5,spent),Is.EqualTo(firstCache));
            Assert.That(landed,Is.InRange(5,6));
            Assert.That(FishOnMap(domainMap),Is.EquivalentTo(allFinalFish));
            CheckNoPublicReward();
        });
        // Preserve the actual consumed original ledger and final witnesses across native departure.
        // Available/Held material may retire; a physically consumed original cannot lose its historical owner,
        // admission, revision, or be counted again simply because the same body returns to station.
        PrivateEmeraldE3LeaseItemSnapshot[] spentBeforeExit=[];
        PrivateEmeraldE3FinalCatch[] finalBeforeExit=[];
        await Server.WaitAssertion(()=>
        {
            Assert.That(lease.TryReadE3PortionLedger(server,out var ledger),Is.True);
            spentBeforeExit=ledger.Where(x=>x.State==PrivateEmeraldE3LeaseState.Spent).ToArray();
            Assert.That(spentBeforeExit.Select(x=>x.Item),Is.EquivalentTo(allSpent));
            Assert.That(lease.TryReadE3Final(server,out finalBeforeExit),Is.True);
            Assert.That(finalBeforeExit.Select(x=>x.Fish),Is.EquivalentTo(allFinalFish));
            Assert.That(ReadProgress(5,spent),Is.EqualTo(firstCache));
        });
        // Actual route from current dry position to the native exit; no teleport or direct disconnect.
        var pos=await Position(first);
        if(MathF.Abs(pos.X-14.5f)<.2f)
        {
            await WalkCells(first,[(13,25),(12,25),(11,25),(10,25),(10,26),(10,27),(9,27),(9,28),(9,29)]);
            await OpenDoor(east);
            await WalkCells(first,[(8,29),(7,29),(6,29),(5,29),(5,30)]);
        }
        else
        {
            CheckAt(pos,3,28);
            await WalkCells(first,[(4,28),(5,28),(5,29),(5,30)]);
        }
        await OpenDoor(divider);
        await WalkCells(first,[(5,31),(5,32),(5,33),(5,34)]);
        await ObserveVoluntaryExit(first);
        await Server.WaitAssertion(()=>
        {
            CheckNoPublicReward();
            Assert.That(run.ActiveConnections,Is.Empty);
            Assert.That(lease.TryReadE3PortionLedger(server,out var afterLedger),Is.True);
            Assert.That(afterLedger.Where(x=>x.State==PrivateEmeraldE3LeaseState.Spent),Is.EquivalentTo(spentBeforeExit));
            Assert.That(lease.TryReadE3Final(server,out var afterFinal),Is.True);
            Assert.That(afterFinal,Is.EquivalentTo(finalBeforeExit));
            Assert.That(ReadProgress(5,spent),Is.EqualTo(firstCache));
            Assert.That(hands.IsHolding(body,rod),Is.False);
            Assert.That(roster.Portions.Any(uid=>hands.IsHolding(body,uid)),Is.False);
            Assert.That(allFinalFish.Any(uid=>hands.IsHolding(body,uid)),Is.False);
            Assert.That(SComp<TransformComponent>(rod).MapUid,Is.EqualTo(domainMap));
            Assert.That(lease.TryReadAdmission(first.Avatar,out _),Is.False);
            Mark($"actual E3 same station body/card return; landed={landed}, spent={spent}, cache={firstCache}, no public payout");
        });

        void CheckNoPublicReward()
        {
            Assert.That(run.Points,Is.Zero);
            Assert.That(AccountPoints(),Is.Zero);
            Assert.That(run.ObjectiveType,Is.EqualTo(BitrunningObjectiveType.None));
            Assert.That(run.ObjectiveGoal,Is.Zero);
            Assert.That(run.ObjectivePoints,Is.Zero);
            Assert.That(run.ObjectiveCompleted,Is.False);
            Assert.That(StationRewardCrates(),Is.EquivalentTo(stationCrates));
            if(domainMap.IsValid())Assert.That(DomainEntities("CrateBitrunSecureReward"),Is.Empty);
            Assert.That(SComp<ByteforgeComponent>(byteforge).VisualPulseSerial,Is.EqualTo(pulseBefore));
        }
        EntityUid? ReadProgress(int expectedCaught,int expectedSpent)
        {
            Assert.That(lease.TryReadE3Progress(server,out var actualCaught,out var actualSpent,out var cache,out var failed),Is.True);
            Assert.That(actualCaught,Is.EqualTo(expectedCaught));
            Assert.That(actualSpent,Is.EqualTo(expectedSpent));
            Assert.That(failed,Is.False);
            Assert.That(lease.TryReadE3PortionLedger(server,out var ledger),Is.True);
            Assert.That(ledger.Select(x=>x.Item),Is.EquivalentTo(roster.Portions));
            Assert.That(ledger.Where(x=>x.State==PrivateEmeraldE3LeaseState.Spent).Select(x=>x.Item),Is.EquivalentTo(allSpent));
            Assert.That(lease.TryReadE3Final(server,out var final),Is.True);
            Assert.That(final.Select(x=>x.Fish),Is.EquivalentTo(allFinalFish));
            Assert.That(final.Select(x=>x.Portion).Distinct().Count(),Is.EqualTo(final.Length));
            if(expectedCaught<5)
            {
                Assert.That(cache,Is.Null);
                Assert.That(DomainEntities(PrivateEmeraldDockE3Resources.Cache),Is.Empty);
                return null;
            }
            Assert.That(cache,Is.Not.Null);
            var actual=cache!.Value;
            Assert.That(DomainEntities(PrivateEmeraldDockE3Resources.Cache),Is.EquivalentTo(new[]{actual}));
            Assert.That(SEntMan.HasComponent<PrivateEmeraldE3CacheComponent>(actual),Is.True);
            Assert.That(SEntMan.HasComponent<ItemComponent>(actual),Is.False);
            Assert.That(SEntMan.HasComponent<StorageComponent>(actual),Is.False);
            Assert.That(SEntMan.HasComponent<EntityStorageComponent>(actual),Is.False);
            Assert.That(SEntMan.HasComponent<ContainerManagerComponent>(actual),Is.False);
            Assert.That(SEntMan.HasComponent<BitrunningObjectiveCargoComponent>(actual),Is.False);
            Assert.That(SEntMan.HasComponent<AnchorableComponent>(actual),Is.False);
            Assert.That(SEntMan.HasComponent<ConstructionComponent>(actual),Is.False);
            var tx=SComp<TransformComponent>(actual);
            Assert.That(tx.Anchored,Is.True);
            Assert.That(tx.ParentUid,Is.EqualTo(domainGrid));
            Assert.That(tx.Coordinates,Is.EqualTo(SComp<TransformComponent>(roster.CacheAnchor).Coordinates));
            return actual;
        }
        async Task<InteractionVerb[]> QueryVerbs(EntityUid holder,EntityUid item)
        {
            NetEntity target=default, netItem=default;
            await Server.WaitAssertion(()=>
            {
                ActiveOwner(first);Assert.That(interactions.InRangeUnobstructed(first.Avatar,holder),Is.True);
                target=SEntMan.GetNetEntity(holder);netItem=SEntMan.GetNetEntity(item);
            });
            await Pump(4);
            var id=++requestId;
            VerbsResponseEvent? response=null;
            void Handler(VerbsResponseEvent value)
            {
                if(value.RequestId==id && value.Entity==target)response=value;
            }
            try
            {
                await Client.WaitPost(()=>
                {
                    var system=CEntMan.System<VerbSystem>();system.OnVerbsResponse+=Handler;
                    _=system.GetVerbs(target,CEntMan.GetEntity(first.NetAvatar),[typeof(InteractionVerb)],out _,force:false,requestId:id);
                });
                await WaitClient(first,()=>response!=null,"native non-forced verb response");
                InteractionVerb[] offers=[];
                await Client.WaitAssertion(()=>offers=response!.Verbs!.OfType<InteractionVerb>().Where(v=>v.IconEntity==netItem).ToArray());
                return offers;
            }
            finally { await Client.WaitPost(()=>CEntMan.System<VerbSystem>().OnVerbsResponse-=Handler); }
        }
        async Task Execute(EntityUid holder,InteractionVerb offer)
        {
            Assert.That(offer.Disabled || offer.ClientExclusive || offer.Act!=null,Is.False);
            NetEntity target=default;
            await Server.WaitAssertion(()=>target=SEntMan.GetNetEntity(holder));
            await Client.WaitPost(()=>CEntMan.System<VerbSystem>().ExecuteVerb(target,offer));
            await Pump(10);
        }
        async Task Take(EntityUid holder,EntityUid item)
        {
            PrivateEmeraldE3LeaseItemSnapshot before=default;
            await Server.WaitAssertion(()=>
            {
                Assert.That(lease.TryReadItem(item,out before),Is.True);
                Assert.That(before.State,Is.EqualTo(PrivateEmeraldE3LeaseState.Available));
                Assert.That(before.Owner,Is.Null);
                Assert.That(before.Holder,Is.EqualTo(holder));
                Assert.That(containers.GetContainer(holder,before.Slot).Contains(item),Is.True);
            });
            var offer=(await QueryVerbs(holder,item)).Single(x=>x.Text.StartsWith("Take ",StringComparison.Ordinal));
            Assert.That(offer.Text,Does.Contain($"[{first.Admission.Admission:N}:{before.Revision}]"));
            await Execute(holder,offer);
            await Server.WaitAssertion(()=>
            {
                Assert.That(hands.IsHolding(first.Avatar,item),Is.True);
                Assert.That(lease.TryReadItem(item,out var after),Is.True);
                Assert.That(after.State,Is.EqualTo(PrivateEmeraldE3LeaseState.Held));
                Assert.That(after.Owner,Is.EqualTo(first.Avatar));
                Assert.That(after.Admission,Is.EqualTo(first.Admission.Admission));
                Assert.That(after.Revision,Is.EqualTo(before.Revision+1));
                Assert.That(after.Generation,Is.EqualTo(before.Generation));
                Assert.That(containers.GetContainer(holder,before.Slot).Contains(item),Is.False);
            });
        }
        async Task Return(EntityUid holder,EntityUid item)
        {
            PrivateEmeraldE3LeaseItemSnapshot before=default;
            await Server.WaitAssertion(()=>Assert.That(lease.TryReadItem(item,out before),Is.True));
            var offer=(await QueryVerbs(holder,item)).Single(x=>x.Text.StartsWith("Return ",StringComparison.Ordinal));
            Assert.That(offer.Text,Does.Contain($"[{first.Admission.Admission:N}:{before.Revision}]"));
            await Execute(holder,offer);
            await Server.WaitAssertion(()=>
            {
                Assert.That(hands.IsHolding(first.Avatar,item),Is.False);
                Assert.That(lease.TryReadItem(item,out var after),Is.True);
                Assert.That(after.State,Is.EqualTo(PrivateEmeraldE3LeaseState.Available));
                Assert.That(after.Owner,Is.Null);
                Assert.That(after.Admission,Is.Null);
                Assert.That(containers.GetContainer(holder,before.Slot).Contains(item),Is.True);
            });
        }
        ContainerSlot BaitSlot()=> (ContainerSlot)containers.GetContainer(rod,"fishing-bait");
        void AssertMounted(EntityUid original)
        {
            Assert.That(SEntMan.Deleted(original),Is.False);
            Assert.That(BaitSlot().ContainedEntity,Is.EqualTo(original));
            Assert.That(SComp<TransformComponent>(original).ParentUid,Is.EqualTo(rod));
            Assert.That(containers.TryGetContainingContainer(original,out var actual),Is.True);
            Assert.That(actual,Is.SameAs(BaitSlot()));
            Assert.That(hands.IsHolding(first.Avatar,original),Is.False);
            Assert.That(lease.TryReadItem(original,out var stock),Is.True);
            Assert.That(stock.State,Is.EqualTo(PrivateEmeraldE3LeaseState.Mounted));
            Assert.That(stock.Owner,Is.EqualTo(first.Avatar));
            Assert.That(stock.Admission,Is.EqualTo(first.Admission.Admission));
        }
        async Task<(FishingBaitSlotState Slot,PrivateEmeraldE3LeaseItemSnapshot Rod,PrivateEmeraldE3LeaseItemSnapshot Portion)> MountState(EntityUid original,bool loading)
        {
            await EnsureActive(first,rod);
            FishingBaitSlotState slot=default;
            PrivateEmeraldE3LeaseItemSnapshot rodStock=default,portionStock=default;
            await Server.WaitAssertion(()=>
            {
                Assert.That(baitSlots.TryReadSlotState(rod,out slot),Is.True);
                Assert.That(lease.TryReadItem(rod,out rodStock),Is.True);
                Assert.That(lease.TryReadItem(original,out portionStock),Is.True);
                Assert.That(rodStock.State,Is.EqualTo(PrivateEmeraldE3LeaseState.Held));
                Assert.That(rodStock.Owner,Is.EqualTo(first.Avatar));
                Assert.That(portionStock.State,Is.EqualTo(loading?PrivateEmeraldE3LeaseState.Held:PrivateEmeraldE3LeaseState.Mounted));
                Assert.That(portionStock.Owner,Is.EqualTo(first.Avatar));
                Assert.That(portionStock.Admission,Is.EqualTo(first.Admission.Admission));
                if(loading)
                {
                    Assert.That(hands.IsHolding(first.Avatar,original),Is.True);
                    Assert.That(BaitSlot().ContainedEntity,Is.Null);
                }
                else AssertMounted(original);
            });
            return (slot,rodStock,portionStock);
        }
        async Task<InteractionVerb> CurrentMountOffer(EntityUid original,bool loading,
            FishingBaitSlotState slot,PrivateEmeraldE3LeaseItemSnapshot rodStock,PrivateEmeraldE3LeaseItemSnapshot portionStock)
        {
            var offers=await QueryVerbs(rod,original);
            InteractionVerb? offer=null;
            await Client.WaitAssertion(()=>
            {
                var label=Loc.GetString(loading?"fishing-loaner-bait-load":"fishing-loaner-bait-unload");
                offer=offers.Single(x=>x.Text.StartsWith(label+" [",StringComparison.Ordinal));
                var stamp=$" [{first.Admission.Admission:N}:{rodStock.Revision}:{portionStock.Revision}:{slot.BaitGeneration}:{slot.TerminalGeneration}]";
                Assert.That(offer.Text,Is.EqualTo(label+stamp));
                // Actual server-provided RSI and client resource resolution, same branch as
                // VerbMenuElement; never require a hidden mounted bait net entity to render icon.
                Assert.That(offer.Icon,Is.TypeOf<SpriteSpecifier.Rsi>());
                var icon=(SpriteSpecifier.Rsi)offer.Icon!;
                Assert.That(icon.RsiPath,Is.EqualTo(new ResPath("/Textures/_Arcane/Objects/Specific/Fishing/small_minnows.rsi")));
                Assert.That(icon.RsiState,Is.EqualTo("portion"));
                var sprites=CEntMan.System<Robust.Client.GameObjects.SpriteSystem>();
                var actualState=sprites.GetState(icon);
                Assert.That(actualState,Is.Not.SameAs(sprites.GetFallbackState()),"Actual existing RSI state, never the nonnull fallback error sprite.");
                Assert.That(sprites.Frame0(icon),Is.SameAs(actualState.Frame0));
            });
            return offer!;
        }
        async Task<InteractionVerb> Mount(EntityUid original,bool loading)
        {
            var (before,priorRod,priorStock)=await MountState(original,loading);
            var offer=await CurrentMountOffer(original,loading,before,priorRod,priorStock);
            await Execute(rod,offer);
            await Server.WaitAssertion(()=>
            {
                Assert.That(baitSlots.TryReadSlotState(rod,out var after),Is.True);
                Assert.That(after,Is.EqualTo(before with { Bait=loading?original:(EntityUid?)null, BaitGeneration=unchecked(before.BaitGeneration+1) }));
                Assert.That(lease.TryReadItem(rod,out var afterRod) && afterRod==priorRod,Is.True);
                Assert.That(lease.TryReadItem(original,out var afterStock),Is.True);
                Assert.That(afterStock.Revision,Is.EqualTo(priorStock.Revision+1));
                if(loading)AssertMounted(original);
                else
                {
                    Assert.That(BaitSlot().ContainedEntity,Is.Null);
                    Assert.That(hands.IsHolding(first.Avatar,original),Is.True);
                    Assert.That(afterStock.State,Is.EqualTo(PrivateEmeraldE3LeaseState.Held));
                }
            });
            return offer;
        }
        async Task RejectOldMountOffer(EntityUid original,bool loading,InteractionVerb stale)
        {
            var (slot,rodStock,portionStock)=await MountState(original,loading);
            var fresh=await CurrentMountOffer(original,loading,slot,rodStock,portionStock);
            Assert.That(stale.IconEntity,Is.EqualTo(fresh.IconEntity),"Same physical original, not a different bait decoy.");
            Assert.That(stale.Text,Is.Not.EqualTo(fresh.Text),"Native verb identity must change with the actual slot/portion revisions.");
            // Actual serialized client VerbSystem.ExecuteVerb, not a direct server action/closure.
            // An old verb whose Text and IconEntity previously matched cannot consume this new offer.
            await Execute(rod,stale);
            await Server.WaitAssertion(()=>
            {
                Assert.That(baitSlots.TryReadSlotState(rod,out var after) && after==slot,Is.True);
                Assert.That(lease.TryReadItem(rod,out var afterRod) && afterRod==rodStock,Is.True);
                Assert.That(lease.TryReadItem(original,out var afterStock) && afterStock==portionStock,Is.True);
                if(loading)
                {
                    Assert.That(BaitSlot().ContainedEntity,Is.Null);
                    Assert.That(hands.IsHolding(first.Avatar,original),Is.True);
                }
                else AssertMounted(original);
                Assert.That(cycle.GetState(first.Avatar),Is.Null);
                CheckNoPublicReward();
                ReadProgress(0,0);
                Mark($"actual stale native {(loading?"mount":"unmount")} denied for same original {original} after real transition; rod/portion/slot exact unchanged");
            });
        }
        async Task OpenDoor(EntityUid door)
        {
            DoorState state=default;
            await Server.WaitAssertion(()=>state=SComp<DoorComponent>(door).State);
            if(state==DoorState.Closed)await Door(first,door,true);
            else Assert.That(state,Is.EqualTo(DoorState.Open));
        }
        async Task GoToStand()
        {
            CheckAt(await Position(first),3,28);
            await WalkCells(first,[(4,28),(5,28),(5,27)]);
            await OpenDoor(south);
            await WalkCells(first,[(5,26),(5,25),(6,25),(7,25),(8,25),(9,25),(10,25),(11,25),(12,25),(13,25),(14,25)]);
        }
        async Task BackToCrate()
        {
            CheckAt(await Position(first),14,25);
            await WalkCells(first,[(13,25),(12,25),(11,25),(10,25),(9,25),(8,25),(7,25),(6,25),(5,25)]);
            await OpenDoor(south);
            await WalkCells(first,[(5,26),(5,27),(5,28),(4,28),(3,28)]);
        }
        void CheckOriginalStart(bool attached)
        {
            Assert.That(SComp<FishingRodComponent>(rod).ThrowLureActionEntity,Is.EqualTo(originalStartUid));
            Assert.That(SComp<ActionComponent>(originalStartUid),Is.SameAs(originalStart));
            Assert.That(SEntMan.GetNetEntity(originalStartUid),Is.EqualTo(originalStartNet));
            Assert.That(originalStart.UseDelay,Is.EqualTo(TimeSpan.FromSeconds(2.5)));
            if(attached)
                Assert.That(originalStart.AttachedEntity,Is.EqualTo(first.Avatar));
        }
        async Task WaitOriginalCastReady()
        {
            ActionCooldown? retained=null;
            var budget=0;
            await Server.WaitAssertion(()=>
            {
                ActiveOwner(first);
                CheckOriginalStart(true);
                Assert.That(cycle.GetState(first.Avatar),Is.Null);
                Assert.That(SComp<FishingRodComponent>(rod).FishingLure,Is.Null);
                retained=originalStart.Cooldown;
                if(!SEntMan.System<SharedActionsSystem>().IsCooldownActive(originalStart))return;
                var remaining=retained!.Value.End-SGameTiming.CurTime;
                Assert.That(remaining,Is.GreaterThan(TimeSpan.Zero));
                budget=(int)Math.Ceiling(remaining.TotalSeconds/SGameTiming.TickPeriod.TotalSeconds)+2;
                Assert.That(budget,Is.InRange(1,(int)Math.Ceiling(originalStart.UseDelay!.Value.TotalSeconds/SGameTiming.TickPeriod.TotalSeconds)+2));
            });
            var ready=budget==0;
            for(var i=0;i<budget&&!ready;i++)
            {
                await Pump(1);
                await Server.WaitAssertion(()=>
                {
                    CheckOriginalStart(true);
                    Assert.That(originalStart.Cooldown,Is.EqualTo(retained));
                    Assert.That(cycle.GetState(first.Avatar),Is.Null);
                    Assert.That(SComp<FishingRodComponent>(rod).FishingLure,Is.Null);
                    ready=!SEntMan.System<SharedActionsSystem>().IsCooldownActive(originalStart);
                });
            }
            Assert.That(ready,Is.True,"Wait through the same actual native cast deadline; no cooldown clear or fabricated time.");
            await Server.WaitAssertion(()=>
            {
                CheckOriginalStart(true);
                Assert.That(originalStart.Cooldown,Is.EqualTo(retained));
                Assert.That(SEntMan.System<SharedActionsSystem>().IsCooldownActive(originalStart),Is.False);
            });
        }
        void AssertNativeCastDispatched(ActionCooldown? previous)
        {
            CheckOriginalStart(false);
            Assert.That(originalStart.Cooldown,Is.Not.Null,"The genuine action must dispatch, never be masked by a previous cooldown.");
            var actual=originalStart.Cooldown!.Value;
            if(previous is {} old)Assert.That(actual.End,Is.GreaterThan(old.End));
            Assert.That(actual.End-actual.Start,Is.EqualTo(originalStart.UseDelay!.Value));
            Assert.That(SEntMan.System<SharedActionsSystem>().IsCooldownActive(originalStart),Is.True);
        }
        async Task<ActionCooldown?> RequestCast(float x,float y)
        {
            await EnsureActive(first,rod);
            await WaitOriginalCastReady();
            ActionCooldown? previous=null;
            NetEntity action=default;NetCoordinates target=default;
            await Server.WaitAssertion(()=>
            {
                ActiveOwner(first);
                Assert.That(cycle.GetState(first.Avatar),Is.Null);
                Assert.That(SComp<FishingRodComponent>(rod).FishingLure,Is.Null);
                var start=SComp<FishingRodComponent>(rod).ThrowLureActionEntity!.Value;
                Assert.That(SComp<ActionComponent>(start).AttachedEntity,Is.EqualTo(first.Avatar));
                CheckOriginalStart(true);
                Assert.That(SEntMan.System<SharedActionsSystem>().IsCooldownActive(originalStart),Is.False);
                previous=originalStart.Cooldown;
                action=SEntMan.GetNetEntity(start);
                target=SEntMan.GetNetCoordinates(new EntityCoordinates(domainGrid,new Vector2(x,y)));
            });
            await Client.WaitPost(()=>CEntMan.EntityNetManager.SendSystemNetworkMessage(new RequestPerformActionEvent(action,target)));
            return previous;
        }
        async Task RejectImmediateRecastAfterRecall(EntityUid original,ActionCooldown retained)
        {
            NetCoordinates target=default;
            FishingBaitSlotState before=default;
            PrivateEmeraldE3LeaseItemSnapshot stock=default;
            await Server.WaitAssertion(()=>
            {
                ActiveOwner(first);
                CheckOriginalStart(true);
                Assert.That(originalStart.Cooldown,Is.EqualTo(retained));
                Assert.That(SEntMan.System<SharedActionsSystem>().IsCooldownActive(originalStart),Is.True);
                Assert.That(cycle.GetState(first.Avatar),Is.Null);
                AssertMounted(original);
                Assert.That(baitSlots.TryReadSlotState(rod,out before),Is.True);
                Assert.That(lease.TryReadItem(original,out stock),Is.True);
                target=SEntMan.GetNetCoordinates(new EntityCoordinates(domainGrid,new Vector2(18.5f,25.5f)));
            });
            await Client.WaitAssertion(()=>
            {
                var action=CEntMan.GetEntity(originalStartNet);
                Assert.That(CEntMan.System<SharedActionsSystem>().IsCooldownActive(CEntMan.GetComponent<ActionComponent>(action)),Is.True);
            });
            // Genuine immediate attempt during the retained cooldown; do not go through the ordinary ready helper.
            await Client.WaitPost(()=>CEntMan.EntityNetManager.SendSystemNetworkMessage(new RequestPerformActionEvent(originalStartNet,target)));
            for(var i=0;i<10;i++)
            {
                await Pump(1);
                await Server.WaitAssertion(()=>
                {
                    CheckOriginalStart(true);
                    Assert.That(originalStart.Cooldown,Is.EqualTo(retained));
                    Assert.That(SEntMan.System<SharedActionsSystem>().IsCooldownActive(originalStart),Is.True);
                    Assert.That(cycle.GetState(first.Avatar),Is.Null);
                    Assert.That(SComp<FishingRodComponent>(rod).FishingLure,Is.Null);
                    AssertMounted(original);
                    Assert.That(baitSlots.TryReadSlotState(rod,out var actual) && actual==before,Is.True);
                    Assert.That(lease.TryReadItem(original,out var after) && after==stock,Is.True);
                });
            }
            await Server.WaitAssertion(()=>Mark("actual immediate post-recall recast denied by same native action deadline; exact original bait remains mounted"));
            await WaitOriginalCastReady();
        }
        async Task RejectCast(float x,float y,EntityUid original,string why)
        {
            var previous=await RequestCast(x,y);await Pump(10);
            await Server.WaitAssertion(()=>
            {
                AssertNativeCastDispatched(previous);
                Assert.That(cycle.GetState(first.Avatar),Is.Null,why);
                Assert.That(SComp<FishingRodComponent>(rod).FishingLure,Is.Null,why);
                AssertMounted(original);
            });
        }
        async Task RejectEmptyHook()
        {
            var previous=await RequestCast(18.5f,25.5f);await Pump(10);
            await Server.WaitAssertion(()=>
            {
                AssertNativeCastDispatched(previous);
                Assert.That(BaitSlot().ContainedEntity,Is.Null);
                Assert.That(cycle.GetState(first.Avatar),Is.Null);
                Assert.That(SComp<FishingRodComponent>(rod).FishingLure,Is.Null);
            });
        }
        async Task<(EntityUid Lure,uint Nonce)> Cast(float x,float y)
        {
            EntityUid lure=default;uint nonce=0;
            var previous=await RequestCast(x,y);
            for(var i=0;i<20 && !lure.IsValid();i++)
            {
                await Pump(1);
                await Server.WaitAssertion(()=>
                {
                    if(SComp<FishingRodComponent>(rod).FishingLure is not {} actual)return;
                    lure=actual;
                    AssertNativeCastDispatched(previous);
                    Assert.That(SEntMan.HasComponent<ThrownItemComponent>(lure),Is.True);
                    var state=cycle.GetState(first.Avatar)!.Value;
                    Assert.That(state.Phase,Is.EqualTo(FloatPhase.Cast));
                    nonce=state.Nonce;
                    Assert.That(nonces.Add(nonce),Is.True);
                });
            }
            Assert.That(lure.IsValid(),Is.True,"Actual connected Cast refused, no authority or transport fallback.");
            return (lure,nonce);
        }
        async Task Recall()
        {
            NetEntity action=default;
            await Server.WaitAssertion(()=>
            {
                var a=SComp<FishingRodComponent>(rod).PullLureActionEntity!.Value;
                Assert.That(SComp<ActionComponent>(a).AttachedEntity,Is.EqualTo(first.Avatar));
                action=SEntMan.GetNetEntity(a);
            });
            await Client.WaitPost(()=>CEntMan.EntityNetManager.SendSystemNetworkMessage(new RequestPerformActionEvent(action)));
            await Pump(10);
            await Server.WaitAssertion(()=>
            {
                Assert.That(cycle.GetState(first.Avatar),Is.Null);
                Assert.That(SComp<FishingRodComponent>(rod).FishingLure,Is.Null);
            });
        }
        static bool Inside(TimeSpan now,FloatCycleSnapshot snap)
        {
            var marker=FloatStrikeTiming.Sample(now,snap.NibbleStartedAt,snap.NibbleEndsAt);
            var sector=FloatStrikeTiming.SampleZone(now,snap.NibbleStartedAt,snap.StrikeZoneMin,snap.StrikeZoneMax);
            return FloatStrikeTiming.IsInside(marker.Position,sector.Min,sector.Max);
        }
        void CheckLureWater(EntityUid lure,bool beforeDebit,bool ready=false)
        {
            var gridComp=SComp<MapGridComponent>(domainGrid);
            var tx=SComp<TransformComponent>(lure);
            Assert.That(tx.MapUid,Is.EqualTo(domainMap));
            Assert.That(tx.Coordinates.EntityId,Is.EqualTo(domainGrid));
            var cell=maps.LocalToTile(domainGrid,gridComp,tx.Coordinates);
            Assert.That(waters.TryGetWater((domainGrid,gridComp),cell,out var water,out _),Is.True);
            // Before debit only the exact row-25 target. After the genuine debit the
            // scoped four original waters may support normal authored side runs; a Ready
            // lure must actually have reached one of the two closer transit cells.
            if(beforeDebit)Assert.That(water,Is.EqualTo(roster.Targets[1]));
            else if(ready)Assert.That(roster.Transits,Does.Contain(water));
            else Assert.That(roster.Targets.Concat(roster.Transits),Does.Contain(water));
        }
        async Task<(bool Consumed,EntityUid? Fish)> CatchAttempt(EntityUid original)
        {
            HashSet<EntityUid> priorFinalFish=[];
            FishingBaitSlotState mountedSlot=default;
            PrivateEmeraldE3LeaseItemSnapshot mountedOriginal=default;
            await Server.WaitAssertion(()=>
            {
                AssertMounted(original);
                Assert.That(lease.TryReadE3Final(server,out var previous),Is.True);
                priorFinalFish=previous.Select(x=>x.Fish).ToHashSet();
                Assert.That(priorFinalFish,Is.EquivalentTo(allFinalFish));
                Assert.That(baitSlots.TryReadSlotState(rod,out mountedSlot),Is.True);
                Assert.That(lease.TryReadItem(original,out mountedOriginal),Is.True);
            });
            var (lure,nonce)=await Cast(18.5f,25.5f);
            bool nibble=false,retired=false,settled=false;
            for(var i=0;i<Pair.SecondsToTicks(48) && !nibble && !retired;i+=3)
            {
                await Pump(3);
                await Server.WaitAssertion(()=>
                {
                    var current=cycle.GetState(first.Avatar);
                    retired=current is null;
                    if(retired)return;
                    Assert.That(current!.Value.Nonce,Is.EqualTo(nonce));
                    Assert.That(SComp<FishingRodComponent>(rod).FishingLure,Is.EqualTo(lure));
                    if(current.Value.Phase==FloatPhase.Settled)
                    {
                        settled=true;
                        CheckLureWater(lure,beforeDebit:true);
                    }
                    nibble=current.Value.Phase==FloatPhase.Nibble;
                });
            }
            if(!nibble)
            {
                if(!retired)await Recall();
                await Server.WaitAssertion(()=>
                {
                    AssertMounted(original);
                    Assert.That(SEntMan.Deleted(lure),Is.True);
                    Assert.That(lease.TryReadE3Final(server,out var final),Is.True);
                    Assert.That(final.Select(x=>x.Fish),Is.EquivalentTo(priorFinalFish));
                });
                return (false,null);
            }
            await Pump(3);
            await Server.WaitAssertion(()=>
            {
                Assert.That(settled,Is.True);
                Assert.That(SEntMan.HasComponent<ThrownItemComponent>(lure),Is.False);
                CheckLureWater(lure,beforeDebit:true);
                Assert.That(SEntMan.Deleted(original),Is.True,"Original mounted bait must be irreversibly consumed at real nibble.");
                Assert.That(BaitSlot().ContainedEntity,Is.Null);
                Assert.That(baitSlots.TryReadSlotState(rod,out var debited),Is.True);
                Assert.That(debited,Is.EqualTo(mountedSlot with { Bait=null, BaitGeneration=unchecked(mountedSlot.BaitGeneration+1) }));
                Assert.That(lease.TryReadE3PortionLedger(server,out var ledger),Is.True);
                var consumed=ledger.Single(x=>x.Item==original);
                Assert.That(consumed.State,Is.EqualTo(PrivateEmeraldE3LeaseState.Spent));
                Assert.That(consumed.Revision,Is.EqualTo(mountedOriginal.Revision+1));
                Assert.That(consumed.Owner,Is.EqualTo(first.Avatar));
                Assert.That(consumed.Admission,Is.EqualTo(first.Admission.Admission));
                Assert.That(FishOnMap(domainMap),Is.EquivalentTo(allFinalFish));
                Assert.That(lease.TryReadE3Final(server,out var final),Is.True);
                Assert.That(final.Select(x=>x.Fish),Is.EquivalentTo(priorFinalFish));
                Mark($"actual Nibble, spent original={original}, lure={lure}, nonce={nonce}; no fish yet");
            });
            bool pressed=false;
            for(var i=0;i<Pair.SecondsToTicks(5.55f) && !pressed && !retired;i++)
            {
                bool inside=false;
                await Server.WaitAssertion(()=>
                {
                    var current=cycle.GetState(first.Avatar);retired=current is null;
                    if(retired)return;
                    Assert.That(current!.Value.Nonce,Is.EqualTo(nonce));
                    Assert.That(current.Value.Phase,Is.EqualTo(FloatPhase.Nibble));
                    var s=current.Value;
                    inside=Inside(SGameTiming.CurTime,s) && Inside(SGameTiming.CurTime+TimeSpan.FromSeconds(.10),s);
                });
                if(inside)
                {
                    await Client.WaitAssertion(()=>
                    {
                        var view=CEntMan.System<FloatCycleClientSystem>().CurrentView;
                        Assert.That(view?.Nonce,Is.EqualTo(nonce));
                        Assert.That(view?.Phase,Is.EqualTo(FloatPhase.Nibble));
                    });
                    await SendZ();pressed=true;
                }
                else if(!retired)await Pump(1);
            }
            bool accepted=false;
            await Server.WaitAssertion(()=>
            {
                var current=cycle.GetState(first.Avatar);retired=current is null;
                accepted=current is {} s && s.Nonce==nonce && (s.Phase is FloatPhase.Strike or FloatPhase.Fight);
            });
            if(!accepted)
            {
                if(!retired)await Recall();
                await NoLand();return (true,null);
            }
            await Pump(3);
            await Client.WaitAssertion(()=>Assert.That(CEntMan.System<FloatCycleClientSystem>().StrikeAcceptedAt,Is.Not.Null));
            bool ready=false,hadProgress=false;
            int pulls=0;
            for(var i=0;i<180 && !ready && !retired;i++)
            {
                bool pull=false;float remaining=0,distance=0;
                await Server.WaitAssertion(()=>
                {
                    var current=cycle.GetState(first.Avatar);retired=current is null;
                    if(retired)return;
                    var s=current!.Value;
                    Assert.That(s.Nonce,Is.EqualTo(nonce));
                    ready=s.Phase==FloatPhase.Ready;
                    CheckLureWater(lure,beforeDebit:false,ready:ready);
                    if(ready)return;
                    Assert.That(s.Phase,Is.EqualTo(FloatPhase.Strike).Or.EqualTo(FloatPhase.Fight));
                    pull=s.Tension<.65f;remaining=s.ReelRemaining;
                    distance=Vector2.Distance(transform.GetWorldPosition(first.Avatar),transform.GetWorldPosition(lure));
                });
                if(retired || ready)break;
                await Client.WaitAssertion(()=>
                {
                    Assert.That(CEntMan.System<FloatCycleClientSystem>().CurrentView?.Nonce,Is.EqualTo(nonce));
                    var manager=Client.ResolveDependency<IUserInterfaceManager>();
                    Assert.That(manager.KeyboardFocused,Is.Null);
                    Assert.That(manager.ControlFocused,Is.Null);
                });
                if(pull)pulls++;
                await NativeDirection(pull);
                await Server.WaitAssertion(()=>
                {
                    var current=cycle.GetState(first.Avatar);
                    if(current is {} after && after.Nonce==nonce &&
                        (after.ReelRemaining<remaining-.001f || Vector2.Distance(transform.GetWorldPosition(first.Avatar),transform.GetWorldPosition(lure))<distance-.001f))hadProgress=true;
                });
            }
            if(!ready)
            {
                if(!retired)await Recall();await NoLand();return (true,null);
            }
            Assert.That(pulls,Is.Positive);
            Assert.That(hadProgress,Is.True,"Actual client physical controls must change real reel or lure position.");
            await Pump(3);
            await Client.WaitAssertion(()=>Assert.That(CEntMan.System<FloatCycleClientSystem>().CurrentView?.Phase,Is.EqualTo(FloatPhase.Ready)));
            await Server.WaitAssertion(()=>CheckLureWater(lure,beforeDebit:false,ready:true));
            // Exactly the published physical Z comparator (3 pressed ticks, 3 released ticks),
            // but sample each actual native tick to observe the new fish's genuine native throw.
            EntityUid? observedThrow=null;
            await Client.WaitPost(()=>Client.ResolveDependency<IInputManager>().KeyDown(
                new KeyEventArgs(Keyboard.Key.Z,false,false,false,false,false,0)));
            try
            {
                for(var tick=0;tick<3;tick++) { await Pump(1); await SampleThrow(); }
            }
            finally
            {
                await Client.WaitPost(()=>Client.ResolveDependency<IInputManager>().KeyUp(
                    new KeyEventArgs(Keyboard.Key.Z,false,false,false,false,false,0)));
            }
            for(var tick=0;tick<3;tick++) { await Pump(1); await SampleThrow(); }
            EntityUid? newFish=null;
            await Server.WaitAssertion(()=>
            {
                Assert.That(cycle.GetState(first.Avatar),Is.Null);
                Assert.That(SComp<FishingRodComponent>(rod).FishingLure,Is.Null);
                Assert.That(SEntMan.Deleted(lure),Is.True);
                Assert.That(lease.TryReadE3Final(server,out var final),Is.True);
                var newRows=final.Where(x=>!priorFinalFish.Contains(x.Fish)).ToArray();
                Assert.That(final.Where(x=>priorFinalFish.Contains(x.Fish)).Select(x=>x.Fish),Is.EquivalentTo(priorFinalFish));
                if(newRows.Length==0)
                {
                    Assert.That(FishOnMap(domainMap),Is.EquivalentTo(allFinalFish));
                    return;
                }
                Assert.That(newRows,Has.Length.EqualTo(1));
                var row=newRows.Single();
                Assert.That(row.Generation,Is.EqualTo(first.Admission.Generation));
                Assert.That(row.Admission,Is.EqualTo(first.Admission.Admission));
                Assert.That(row.Actor,Is.EqualTo(first.Avatar));
                Assert.That(row.Rod,Is.EqualTo(rod));
                Assert.That(row.Portion,Is.EqualTo(original));
                Assert.That(row.Lure,Is.EqualTo(lure));
                Assert.That(row.Nonce,Is.EqualTo(nonce));
                Assert.That(SEntMan.Deleted(row.Fish),Is.False);
                Assert.That(SEntMan.HasComponent<FishComponent>(row.Fish),Is.True);
                Assert.That(SEntMan.HasComponent<ItemComponent>(row.Fish),Is.True);
                Assert.That(PrivateEmeraldDockE3Resources.FishIds,Does.Contain(SComp<MetaDataComponent>(row.Fish).EntityPrototype!.ID));
                Assert.That(SComp<TransformComponent>(row.Fish).MapUid,Is.EqualTo(domainMap));
                Assert.That(SEntMan.HasComponent<BitrunningFishObjectiveCreditedComponent>(row.Fish),Is.False);
                Assert.That(SEntMan.HasComponent<PrivateEmeraldE3FishComponent>(row.Fish),Is.True);
                Assert.That(row.Species.Id,Is.EqualTo(SComp<MetaDataComponent>(row.Fish).EntityPrototype!.ID));
                Assert.That(cycle.TryGetVerifiedCatch(row.Fish,out _),Is.False);
                Assert.That(allFinalFish,Does.Not.Contain(row.Fish));
                Assert.That(observedThrow,Is.EqualTo(row.Fish),"Exact final physical fish must have been observed in a genuine native throw.");
                newFish=row.Fish;
                Mark($"actual private final fish={row.Fish}, species={row.Species}, original portion={original}, nonce={nonce}");
            });
            if(newFish is {} physical)
            {
                bool grounded=false;
                for(var i=0;i<Pair.SecondsToTicks(8) && !grounded;i+=3)
                {
                    await Pump(3);
                    await Server.WaitAssertion(()=>
                    {
                        Assert.That(SEntMan.Deleted(physical),Is.False);
                        var physics=SComp<PhysicsComponent>(physical);
                        grounded=!SEntMan.HasComponent<ThrownItemComponent>(physical) &&
                            physics.BodyStatus==BodyStatus.OnGround && physics.LinearVelocity.LengthSquared()<=.01f;
                    });
                }
                await Server.WaitAssertion(()=>
                {
                    Assert.That(grounded,Is.True,"Actual awarded fish never settled on the map in the native interval.");
                    var at=SComp<TransformComponent>(physical);
                    Assert.That(at.MapUid,Is.EqualTo(domainMap));
                    Assert.That(at.Coordinates.EntityId,Is.EqualTo(domainGrid));
                    var gridComp=SComp<MapGridComponent>(domainGrid);
                    var cell=maps.LocalToTile(domainGrid,gridComp,at.Coordinates);
                    Assert.That(maps.TryGetTile(gridComp,cell,out var turf) && !turf.IsEmpty,Is.True);
                    Assert.That(maps.GetAnchoredEntities((domainGrid,gridComp),cell)
                        .Any(uid=>SEntMan.HasComponent<FishingSpotComponent>(uid)),Is.False,
                        "A counted physical fish must actually land on dry playable terrain, not inaccessible water.");
                    Mark($"actual same native fish {physical} landed naturally on dry tile {cell}");
                });
            }
            return (true,newFish);
            async Task SampleThrow()
            {
                await Server.WaitAssertion(()=>
                {
                    Assert.That(lease.TryReadE3Final(server,out var rows),Is.True);
                    var final=rows.SingleOrDefault(x=>!priorFinalFish.Contains(x.Fish));
                    if(final==null || !SEntMan.TryGetComponent<ThrownItemComponent>(final.Fish,out var thrown))return;
                    if(!thrown.Landed && thrown.ThrownTime is { } started && thrown.LandTime is { } land && land>started)
                    {
                        Assert.That(observedThrow==null || observedThrow==final.Fish,Is.True);
                        observedThrow=final.Fish;
                    }
                });
            }
            async Task NoLand()
            {
                await Server.WaitAssertion(()=>
                {
                    Assert.That(cycle.GetState(first.Avatar),Is.Null);
                    Assert.That(SComp<FishingRodComponent>(rod).FishingLure,Is.Null);
                    Assert.That(SEntMan.Deleted(lure),Is.True);
                    Assert.That(SEntMan.Deleted(original),Is.True);
                    Assert.That(lease.TryReadE3Final(server,out var final),Is.True);
                    Assert.That(final.Select(x=>x.Fish),Is.EquivalentTo(priorFinalFish));
                    Assert.That(FishOnMap(domainMap),Is.EquivalentTo(allFinalFish));
                    CheckNoPublicReward();
                });
            }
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
        HashSet<EntityUid> DomainMaps()
        {
            HashSet<EntityUid> result=[];
            var query=SEntMan.AllEntityQueryEnumerator<BitrunningDomainRuntimeComponent>();
            while(query.MoveNext(out var uid,out _)) result.Add(uid);
            return result;
        }
        IEntityManager Entities(Runner r)=>r.Client.ResolveDependency<IEntityManager>();
        async Task Pump(int count)=>await Pair.RunTicksSync(count);
        void Mark(string message)
        {
            Assert.That(SGameTiming.TimeScale,Is.EqualTo(1f));
            TestContext.Progress.WriteLine($"{message}; round={ticker.RoundId} tick={SGameTiming.CurTick} time={SGameTiming.CurTime}");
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
            var physical=pull?Keyboard.Key.PageUp:Keyboard.Key.PageDown;
            await Client.WaitPost(()=>
            {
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
                });
            }
            await Pair.RunTicksSync(2);
        }

    }
}
