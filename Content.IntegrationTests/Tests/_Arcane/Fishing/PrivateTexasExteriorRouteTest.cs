#nullable enable
using System.Linq;
using System.Numerics;
using System.Security.Cryptography;
using Content.Arcane.Common.Bitrunning.Components;
using Content.Arcane.Server.Bitrunning.Systems;
using Content.Arcane.Shared.Bitrunning;
using Content.Arcane.Shared.Bitrunning.Components;
using Content.Client.Gameplay;
using Content.Client.Interaction;
using Content.IntegrationTests.Fixtures;
using Content.Server.Atmos.EntitySystems;
using Content.Server.GameTicking;
using Content.Server.Power.Components;
using Content.Shared.Atmos;
using Content.Shared.DeviceLinking;
using Content.Shared.Doors.Components;
using Content.Shared.GameTicking;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Input;
using Content.Shared.Interaction;
using Content.Shared.Light.Components;
using Content.Shared.Light.EntitySystems;
using Content.Shared.Mind;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Components;
using Content.Shared.Storage;
using Content.Shared.Storage.Components;
using Robust.Client.Input;
using Robust.Client.State;
using Robust.Shared.Containers;
using Robust.Shared.ContentPack;
using Robust.Shared.GameObjects;
using Robust.Shared.Input;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics.Components;
using Robust.Shared.Utility;
using Robust.UnitTesting.Pool;

namespace Content.IntegrationTests.Tests._Arcane.Fishing;

/// <summary>Private gate for the actual Texas stock habitat, not a second map or a custom domain.
/// No actor teleports, direct TryColdBoot/TryConnectRunner, direct door opening or direct disconnect.
/// Initial mind/body and powered station fixture are setup. All travel is authenticated client input.</summary>
[NonParallelizable]
public sealed class PrivateTexasExteriorRouteTest : GameTest
{
    private static readonly ResPath Resource = new("/Maps/_Arcane/Bitrun/fishing/lone-star-lake.yml");
    private const string Domain = "LoneStarLake";
    private const string CombinedV4Sha = "E14E9A0177087A5CE77A8DBBA58D2691B7F151CCA4A357181BA841F4C634BEE9";
    public override PoolSettings PoolSettings => new()
    {
        Connected = true, InLobby = true, DummyTicker = false, Fresh = true, Destructive = true,
        Map = PoolManager.TestMap,
    };

    [Test]
    public async Task AuthenticClientWalksBothExteriorDoorsBothBanksAndReturnsWithOriginalBody()
    {
        var ticker = SEntMan.System<ServerGameTicker>();
        var quantum = SEntMan.System<QuantumServerSystem>();
        var maps = SEntMan.System<SharedMapSystem>();
        var minds = SEntMan.System<SharedMindSystem>();
        var containers = SEntMan.System<SharedContainerSystem>();
        var links = SEntMan.System<SharedDeviceLinkSystem>();
        var ui = SEntMan.System<SharedUserInterfaceSystem>();
        var interaction = SEntMan.System<SharedInteractionSystem>();
        var hands = SEntMan.System<SharedHandsSystem>();
        var mobState = SEntMan.System<MobStateSystem>();
        EntityUid server = default, console = default, pod = default, body = default, avatar = default;
        EntityUid map = default, grid = default, stationMap = default, stationGridUid = default;
        EntityUid controlled = default, movementGrid = default;
        EntityUid south = default, north = default, divider = default, crate = default, toolbox = default;
        EntityUid apc = default, substation = default;
        EntityUid[] stock = [], internalParts = [], lamps = [], rods = [];
        NetEntity netControlled = default, netConsole = default, netPod = default, netBody = default;
        Entity<MindComponent>? created = null;
        QuantumServerComponent run = null!;
        HashSet<EntityUid> stationCrates = [];
        try
        {
            await Server.WaitAssertion(() =>
            {
                Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.PreRoundLobby));
                Assert.That(ticker.ReadyPlayerCount(), Is.Zero);
                Assert.That(ServerSession!.AttachedEntity, Is.Null);
                using var stream = Server.ResolveDependency<IResourceManager>().ContentFileRead(Resource);
                var hash = Convert.ToHexString(SHA256.HashData(stream));
                Assert.That(hash, Is.EqualTo(CombinedV4Sha), "No public debug map or another candidate can satisfy this route witness.");
                TestContext.WriteLine($"Actual Texas route resource SHA256: {hash}");
                ticker.Paused = false;
                ticker.SetGamePreset("sandbox");
                ticker.StartRound(force: true);
                Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.InRound));
                Assert.That(ServerSession.AttachedEntity, Is.Null);
                ticker.PlayerJoinGame(ServerSession, silent: true);
            });
            await Pair.RunTicksSync(3);
            await Pair.CreateTestMap();
            await Server.WaitAssertion(() =>
            {
                Assert.That(ServerSession!.AttachedEntity, Is.Null);
                stationMap = TestMap!.MapUid;
                var gas = new float[Atmospherics.AdjustedNumberOfGases];
                gas[(int) Gas.Oxygen] = 21.824779f;
                gas[(int) Gas.Nitrogen] = 82.10312f;
                SEntMan.System<AtmosphereSystem>().SetMapAtmosphere(stationMap, false, new GasMixture(gas, Atmospherics.T20C));
                var stationGrid = TestMap.Grid;
                stationGridUid = stationGrid.Owner;
                var plating = new Tile(Server.ResolveDependency<ITileDefinitionManager>()["Plating"].TileId);
                List<(Vector2i, Tile)> tiles = [];
                for (var x = -4; x <= 5; x++)
                for (var y = -3; y <= 3; y++)
                    tiles.Add((new Vector2i(x,y),plating));
                maps.SetTiles(stationGrid.Owner, stationGrid.Comp, tiles);
                EntityCoordinates AtStation(int x,int y) => new(stationGridUid,new Vector2(x+.5f,y+.5f));
                for (var x = -3; x <= 3; x++)
                    SSpawnAtPosition("CableApcExtension", AtStation(x,0));
                SSpawnAtPosition("APCHyperCapacity", AtStation(-3,0));
                SSpawnAtPosition("APCHyperCapacity", AtStation(-2,0));
                server = SSpawnAtPosition("QuantumServer", AtStation(2,0));
                console = SSpawnAtPosition("QuantumConsole", AtStation(1,0));
                pod = SSpawnAtPosition("Netpod", AtStation(3,0));
                links.SaveLinks(null,server,console,[("BitrunningServerSource","BitrunningConsoleSink")]);
                links.SaveLinks(null,server,pod,[("BitrunningServerSource","BitrunningNetpodSink")]);
                run = SComp<QuantumServerComponent>(server);
                Assert.That(SComp<NetpodComponent>(pod).LinkedServer, Is.EqualTo(server));
                Assert.That(run.Points, Is.Zero);
                body = SSpawnAtPosition("MobHuman", AtStation(1,1));
                var mind = minds.CreateMind(ServerSession.UserId,"Texas exterior route");
                created = mind;
                minds.TransferTo(mind.Owner,body,mind:mind.Comp);
                Assert.That(ServerSession.AttachedEntity, Is.EqualTo(body));
                controlled = body;
                movementGrid = stationGridUid;
                netControlled = netBody = SEntMan.GetNetEntity(body);
                netConsole = SEntMan.GetNetEntity(console);
                netPod = SEntMan.GetNetEntity(pod);
                stationCrates = OnMap("CrateBitrunSecureReward",stationMap);
            });
            await Client.WaitPost(() => Client.ResolveDependency<IStateManager>().RequestStateChange<GameplayState>());
            await Pair.ReallyBeIdle(5);
            var powered = false;
            for (var i = 0; i < 40 && !powered; i++)
            {
                await Pair.RunTicksSync(8);
                await Server.WaitAssertion(() => powered = SComp<ApcPowerReceiverComponent>(server).Powered &&
                    SComp<ApcPowerReceiverComponent>(console).Powered && SComp<ApcPowerReceiverComponent>(pod).Powered);
            }
            Assert.That(powered, Is.True);
            await Pair.RunTicksSync(60);
            await Server.WaitAssertion(CheckStationPower);
            await PressTarget(ContentKeyFunctions.ActivateItemInWorld, console);
            await Pair.RunTicksSync(20);
            await Pair.RunUntilSynced();
            await Server.WaitAssertion(() =>
            {
                CheckStationPower();
                Assert.That(ui.IsUiOpen(console,QuantumConsoleUiKey.Key,body), Is.True);
            });
            await Client.WaitAssertion(() =>
            {
                var client = CEntMan.System<SharedUserInterfaceSystem>();
                Assert.That(client.TryGetOpenUi(CEntMan.GetEntity(netConsole),QuantumConsoleUiKey.Key,out _), Is.True);
                Assert.That(client.TryGetUiState<QuantumConsoleBoundUiState>(CEntMan.GetEntity(netConsole),
                    QuantumConsoleUiKey.Key,out var state), Is.True);
                Assert.That(state!.Connected, Is.True);
                var listing = state.Domains.Single(d => d.Id == Domain);
                Assert.That(listing.IsFishing, Is.True);
                Assert.That(listing.Cost, Is.Zero);
                Assert.That(state.ServerPoints, Is.Zero);
            });
            await Client.WaitPost(() => CEntMan.System<SharedUserInterfaceSystem>().ClientSendUiMessage(
                CEntMan.GetEntity(netConsole),QuantumConsoleUiKey.Key,new QuantumConsoleLoadDomainMessage(Domain)));
            await Pair.RunTicksSync(16);
            await Server.WaitAssertion(() =>
            {
                CheckStationPower();
                Assert.That(run.State, Is.EqualTo(BitrunningServerState.Running));
                Assert.That(run.CurrentDomain, Is.EqualTo(Domain));
                Assert.That(run.Points, Is.Zero);
                Assert.That(run.ObjectivePoints, Is.Zero);
                map = run.DomainMapUid!.Value;
                grid = run.DomainGridUid!.Value;
                Assert.That(run.SpawnCoordinates, Is.EqualTo(At(5.5f,19.5f)));
                Assert.That(run.CacheCoordinates, Is.EqualTo(At(7.5f,19.5f)));
                Assert.That(run.ExitCoordinates, Is.EqualTo(At(11.5f,21.5f)));
                Assert.That(run.HasExplicitCacheMarker, Is.True);
                south = AtEntity("WoodDoor",6.5f,18.5f);
                north = AtEntity("WoodDoor",10.5f,22.5f);
                divider = AtEntity("WoodDoor",8.5f,20.5f);
                foreach (var door in new[] { south,north,divider })
                    DoorStateIs(door,DoorState.Closed);
                crate = AtEntity("CrateWooden",4.5f,20.5f);
                _ = AtEntity("Rack",4.5f,21.5f);
                toolbox = AtEntity("ToolboxMechanical",4.4f,21.52f);
                Assert.That(containers.GetContainer(toolbox,StorageComponent.ContainerId).ContainedEntities, Is.Empty,
                    "The actual ordinary map toolbox is empty; never inject tools to pass this route.");
                stock = SComp<EntityStorageComponent>(crate).Contents.ContainedEntities.ToArray();
                Assert.That(stock.Distinct().Count(), Is.EqualTo(20));
                rods = OnMap("ArcaneLoneStarLoanerRod",map).ToArray();
                Assert.That(rods, Has.Length.EqualTo(6));
                apc = AtEntity("APCBasic",12.5f,21.5f);
                substation = AtEntity("SubstationWallBasic",7.5f,18.5f);
                internalParts = new[] { "board", "servo", "powercell" }.Select(c =>
                    containers.GetContainer(substation,c).ContainedEntities.Single()).ToArray();
                Assert.That(internalParts.Select(p=>SComp<MetaDataComponent>(p).EntityPrototype?.ID),
                    Is.EquivalentTo(new[] { "WallmountSubstationElectronics", "MicroServoStockPart", "PowerCellSmall" }));
                lamps = new[] { AtEntity("Poweredlight",5.5f,21.5f), AtEntity("Poweredlight",6.5f,21.5f),
                    AtEntity("Poweredlight",9.5f,19.5f) };
                Assert.That(OnMap("DebugAPCRecharging",map), Is.Empty);
                Assert.That(OnMap("CrateBitrunSecureReward",map), Is.Empty);
            });
            // Close this client's open BUI normally, not via a forced server state edit.
            await Client.WaitPost(() =>
            {
                var client = CEntMan.System<SharedUserInterfaceSystem>();
                Assert.That(client.TryGetOpenUi(CEntMan.GetEntity(netConsole),QuantumConsoleUiKey.Key,out var panel),Is.True);
                panel!.Close();
            });
            await Pair.RunTicksSync(20);
            await Key(EngineKeyFunctions.Walk,BoundKeyState.Down);
            try
            {
                await WalkPath([(2,1),(3,1)]);
            }
            finally
            {
                await Key(EngineKeyFunctions.Walk,BoundKeyState.Up);
            }
            await Server.WaitAssertion(() =>
            {
                CheckStationPower();
                Assert.That(interaction.InRangeUnobstructed(body,pod),Is.True);
                Assert.That(SComp<NetpodComponent>(pod).Occupant,Is.Null);
            });
            // Same actual client drag gesture as InteractionTest.DragDrop (self -> adjacent real pod).
            // No direct insertion, runner connect call or coordinate assignment.
            float screenX = 0;
            await Client.WaitAssertion(() => screenX = CEntMan.System<DragDropSystem>().Deadzone + 1f);
            await Key(EngineKeyFunctions.Use,BoundKeyState.Down,netBody,new ScreenCoordinates(screenX,0f,WindowId.Main));
            try
            {
                await Pair.RunTicksSync(3);
            }
            finally
            {
                await Key(EngineKeyFunctions.Use,BoundKeyState.Up,netPod,new ScreenCoordinates(0f,0f,WindowId.Main));
            }
            for (var i = 0; i < 60 && avatar == default; i++)
            {
                await Pair.RunTicksSync(8);
                await Server.WaitAssertion(() =>
                {
                    if (ServerSession!.AttachedEntity is { } actor && actor != body)
                        avatar = actor;
                });
            }
            Assert.That(avatar.IsValid(),Is.True,"The native pod drag did not create an avatar; never fall back to forced insertion.");
            await Server.WaitAssertion(() =>
            {
                Assert.That(containers.GetContainer(pod,"netpod-body").ContainedEntities,Does.Contain(body));
                Assert.That(SComp<AvatarConnectionComponent>(avatar).OriginalBody,Is.EqualTo(body));
                Assert.That(run.ActiveConnections,Does.Contain(avatar));
                Assert.That(SComp<TransformComponent>(avatar).MapUid,Is.EqualTo(map));
                controlled=avatar;
                movementGrid=grid;
                netControlled=SEntMan.GetNetEntity(avatar);
            });
            await Pair.RunTicksSync(16);
            await Pair.ReallyBeIdle(5);
            await Client.WaitAssertion(() => Assert.That(Client.ResolveDependency<Robust.Client.Player.IPlayerManager>().LocalEntity,
                Is.EqualTo(CEntMan.GetEntity(netControlled))));
            CheckAt(await Position(),5,19);
            await Pair.RunTicksSync(Pair.SecondsToTicks(5));
            await Server.WaitAssertion(CheckOriginals);

            await Key(EngineKeyFunctions.Walk,BoundKeyState.Down);
            try
            {
                // Direct dry approach to the original substation from inside the room, before any
                // reward exists at the authored noncolliding cache marker. No cache use or credit.
                // Reach actual cache aisle, stocked crate and shelf from the authored entry.
                await WalkPath([(6,19),(7,19)]);
                await Server.WaitAssertion(() =>
                {
                    Shelter(7,19,true);
                    Assert.That(OnMap("CrateBitrunSecureReward",map),Is.Empty);
                    Assert.That(AtEntity("SubstationWallBasic",7.5f,18.5f),Is.EqualTo(substation));
                    Assert.That(interaction.InRangeUnobstructed(avatar,substation),Is.True);
                    CheckOriginals();
                });
                await WalkPath([(6,19),(6,20),(6,21),(5,21),(5,20)]);
                await PressTarget(ContentKeyFunctions.ActivateItemInWorld,crate);
                await Server.WaitAssertion(() =>
                {
                    Assert.That(SComp<EntityStorageComponent>(crate).Open,Is.True);
                    Assert.That(SComp<EntityStorageComponent>(crate).Contents.ContainedEntities,Is.Empty);
                });
                await PressTarget(ContentKeyFunctions.ActivateItemInWorld,crate);
                await Server.WaitAssertion(() =>
                {
                    Assert.That(SComp<EntityStorageComponent>(crate).Open,Is.False);
                    Assert.That(SComp<EntityStorageComponent>(crate).Contents.ContainedEntities,Is.EquivalentTo(stock));
                });
                await WalkPath([(5,21)]);
                await PressTarget(EngineKeyFunctions.Use,toolbox);
                await Server.WaitAssertion(() =>
                {
                    Assert.That(hands.TryGetActiveItem(avatar,out var held),Is.True);
                    Assert.That(held,Is.EqualTo(toolbox));
                    Assert.That(containers.GetContainer(toolbox,StorageComponent.ContainerId).ContainedEntities,Is.Empty);
                });

                // The two exterior approaches are NOT connected by a proven dry outside loop.
                // South door -> two genuine adjacent bank stands -> back through same door.
                await WalkPath([(6,21),(6,20),(6,19)]);
                await Server.WaitAssertion(() => Shelter(6,19,true));
                await OpenDoor(south);
                await WalkPath([(6,18),(6,17)]);
                CheckAt(await Position(),6,17);
                await Server.WaitAssertion(() => Shelter(6,17,false));
                await CloseDoor(south);
                await WalkPath([(6,16),(6,15)]);
                await Server.WaitAssertion(() =>
                {
                    _=AtEntity("ArcaneLoneStarCoveFishingWater",7.5f,15.5f);
                    CheckOriginals();
                });
                await Server.WaitAssertion(() => Shelter(6,15,false));
                await WalkPath([(6,14),(6,13),(6,12),(6,11),(6,10),(6,9),(6,8),(6,7),(6,6),
                    (7,6),(8,6),(8,5),(9,5),(10,5),(10,4),(11,4),(12,4),(12,3),(13,3),
                    (13,2),(13,1),(14,1),(15,1),(16,1),(16,2)]);
                await Server.WaitAssertion(() =>
                {
                    _=AtEntity("ArcaneLoneStarDamFishingWater",16.5f,3.5f);
                    CheckOriginals();
                });
                await Server.WaitAssertion(() => Shelter(16,2,false));
                await WalkPath([(15,2),(15,1),(14,1),(13,1),(13,2),(13,3),(12,3),(12,4),
                    (11,4),(10,4),(10,5),(9,5),(8,5),(8,6),(7,6),(6,6),(6,7),(6,8),(6,9),
                    (6,10),(6,11),(6,12),(6,13),(6,14),(6,15),(6,16),(6,17)]);
                await OpenDoor(south);
                await WalkPath([(6,18),(6,19)]);
                CheckAt(await Position(),6,19);
                await Server.WaitAssertion(() => Shelter(6,19,true));
                await CloseDoor(south);

                // Interior divider and separate north exterior pocket, verified both ways.
                await WalkPath([(6,20),(7,20)]);
                await OpenDoor(divider);
                await WalkPath([(8,20),(9,20)]);
                await CloseDoor(divider);
                await WalkPath([(9,19)]);
                await Server.WaitAssertion(() =>
                {
                    Shelter(9,19,true);
                    CheckOriginals();
                });
                await WalkPath([(9,20),(10,20),(10,21)]);
                await Server.WaitAssertion(() => Shelter(10,21,true));
                await OpenDoor(north);
                await WalkPath([(10,22),(10,23)]);
                CheckAt(await Position(),10,23);
                await Server.WaitAssertion(() => Shelter(10,23,false));
                await CloseDoor(north);
                await OpenDoor(north);
                await WalkPath([(10,22),(10,21)]);
                CheckAt(await Position(),10,21);
                await Server.WaitAssertion(() => Shelter(10,21,true));
                await CloseDoor(north);
                await WalkPath([(10,20),(11,20)]);
                await Server.WaitAssertion(() =>
                {
                    Shelter(11,20,true);
                    Assert.That(AtEntity("APCBasic",12.5f,21.5f),Is.EqualTo(apc));
                    Assert.That(interaction.InRangeUnobstructed(avatar,apc),Is.True);
                    CheckOriginals();
                    Assert.That(run.ActiveConnections,Does.Contain(avatar));
                    Assert.That(ServerSession!.AttachedEntity,Is.EqualTo(avatar));
                    Assert.That(SComp<EntityStorageComponent>(crate).Contents.ContainedEntities,Is.EquivalentTo(stock));
                    Assert.That(hands.TryGetActiveItem(avatar,out var held),Is.True);
                    Assert.That(held,Is.EqualTo(toolbox));
                    Assert.That(mobState.IsAlive(body),Is.True);
                });
                // Last, the true mapped exit sensor. No direct disconnect request.
                await WalkPath([(11,21)]);
            }
            finally
            {
                await Key(EngineKeyFunctions.Walk,BoundKeyState.Up);
            }
            await Pair.RunTicksSync(Pair.SecondsToTicks(6));
            await Server.WaitAssertion(() =>
            {
                Assert.That(ServerSession!.AttachedEntity,Is.EqualTo(body));
                Assert.That(SComp<TransformComponent>(body).MapUid,Is.EqualTo(stationMap));
                Assert.That(mobState.IsAlive(body),Is.True);
                Assert.That(run.ActiveConnections,Does.Not.Contain(avatar));
                Assert.That(SEntMan.Deleted(avatar),Is.False);
                Assert.That(SComp<TransformComponent>(toolbox).MapUid,Is.EqualTo(map));
                Assert.That(SComp<TransformComponent>(toolbox).ParentUid,Is.Not.EqualTo(avatar));
                Assert.That(OnMap("ArcaneLoneStarLoanerRod",map),Is.EquivalentTo(rods));
                foreach (var id in internalParts)
                    Assert.That(SComp<TransformComponent>(id).MapUid,Is.EqualTo(map));
                Assert.That(OnMap("CrateBitrunSecureReward",stationMap),Is.EquivalentTo(stationCrates));
                CheckOriginals();
                Assert.That(OnMap("ArcaneLoneStarLoanerRod",stationMap),Is.Empty);
                Assert.That(quantum.StopDomain((server,run),immediate:true),Is.True); // Cleanup after healthy native exit only.
            });
            await Pair.RunTicksSync(2);
            await Server.WaitAssertion(() =>
            {
                Assert.That(SEntMan.Deleted(map),Is.True);
                Assert.That(SEntMan.Deleted(toolbox),Is.True);
                Assert.That(SEntMan.Deleted(apc),Is.True);
                Assert.That(SEntMan.Deleted(substation),Is.True);
                Assert.That(internalParts.All(SEntMan.Deleted),Is.True);
                Assert.That(rods.All(SEntMan.Deleted),Is.True);
                Assert.That(stock.All(SEntMan.Deleted),Is.True);
                Assert.That(ServerSession!.AttachedEntity,Is.EqualTo(body));
                Assert.That(mobState.IsAlive(body),Is.True);
            });
        }
        finally
        {
            await Server.WaitAssertion(() =>
            {
                if (SEntMan.TryGetComponent<QuantumServerComponent>(server,out var live) && live.DomainMapUid != null)
                    quantum.StopDomain((server,live),immediate:true);
                if (created is { } mind)
                    minds.WipeMind(mind.Owner,mind.Comp);
                if (pod.IsValid() && !SEntMan.Deleted(pod))
                    SEntMan.DeleteEntity(pod);
            });
        }

        EntityCoordinates At(float x,float y) => new(grid,new Vector2(x,y));
        HashSet<EntityUid> OnMap(string proto,EntityUid where)
        {
            HashSet<EntityUid> result = [];
            var query = SEntMan.AllEntityQueryEnumerator<MetaDataComponent, TransformComponent>();
            while (query.MoveNext(out var uid,out var meta,out var tx))
                if (tx.MapUid==where && meta.EntityPrototype?.ID==proto && !SEntMan.IsQueuedForDeletion(uid))
                    result.Add(uid);
            return result;
        }
        EntityUid AtEntity(string proto,float x,float y) =>
            OnMap(proto,map).Single(uid => Vector2.DistanceSquared(SComp<TransformComponent>(uid).Coordinates.Position,new Vector2(x,y)) < .000001f &&
                SComp<TransformComponent>(uid).Coordinates.EntityId==grid);
        void CheckStationPower()
        {
            foreach (var device in new[] { server,console,pod })
                Assert.That(SComp<ApcPowerReceiverComponent>(device).Powered, Is.True);
        }
        void CheckOriginals()
        {
            Assert.That(run.ObjectivePoints,Is.Zero);
            Assert.That(run.Points,Is.Zero);
            Assert.That(OnMap("CrateBitrunSecureReward",map),Is.Empty);
            foreach (var lamp in lamps)
            {
                Assert.That(SComp<PoweredLightComponent>(lamp).CurrentLit,Is.True);
                Assert.That(SComp<ApcPowerReceiverComponent>(lamp).Powered,Is.True);
            }
            Assert.That(containers.GetContainer(toolbox,StorageComponent.ContainerId).ContainedEntities,Is.Empty);
        }
        void DoorStateIs(EntityUid door,DoorState state)
        {
            Assert.That(SComp<DoorComponent>(door).State,Is.EqualTo(state));
            Assert.That(SComp<PhysicsComponent>(door).CanCollide,Is.EqualTo(state==DoorState.Closed));
        }
        async Task OpenDoor(EntityUid door)
        {
            await Server.WaitAssertion(()=>DoorStateIs(door,DoorState.Closed));
            await PressTarget(ContentKeyFunctions.ActivateItemInWorld,door);
            await Pair.RunTicksSync(Pair.SecondsToTicks(.8f));
            await Server.WaitAssertion(()=>DoorStateIs(door,DoorState.Open));
        }
        async Task CloseDoor(EntityUid door)
        {
            await Server.WaitAssertion(()=>DoorStateIs(door,DoorState.Open));
            await PressTarget(ContentKeyFunctions.ActivateItemInWorld,door);
            await Pair.RunTicksSync(Pair.SecondsToTicks(.8f));
            await Server.WaitAssertion(()=>DoorStateIs(door,DoorState.Closed));
        }
        void Shelter(int x,int y,bool expected)
        {
            // Called on the server assertion thread. Read roof and floor only.
            var g=SComp<MapGridComponent>(grid);
            var roof=SComp<RoofComponent>(grid);
            var cell=new Vector2i(x,y);
            Assert.That(maps.GetTileRef(grid,g,cell).Tile.IsEmpty,Is.False);
            Assert.That(SEntMan.System<SharedRoofSystem>().IsRooved((grid,g,roof),cell),Is.EqualTo(expected));
        }
        async Task Key(BoundKeyFunction key,BoundKeyState state,NetEntity? target=null,ScreenCoordinates screen=default)
        {
            await Client.WaitPost(() =>
            {
                var actor=CEntMan.GetEntity(netControlled);
                var inputManager=Client.ResolveDependency<IInputManager>();
                var input=CEntMan.System<Robust.Client.GameObjects.InputSystem>();
                var cursor=target is { } net ? CEntMan.GetEntity(net) : EntityUid.Invalid;
                var coords=CEntMan.GetComponent<TransformComponent>(target is null ? actor : cursor).Coordinates;
                var message=new ClientFullInputCmdMessage(CGameTiming.CurTick,CGameTiming.TickFraction,inputManager.NetworkBindMap.KeyFunctionID(key))
                {
                    State=state,Coordinates=coords,Uid=cursor,ScreenCoordinates=screen,
                };
                input.HandleInputCommand(Client.Session,key,message);
            });
        }
        async Task PressTarget(BoundKeyFunction key,EntityUid target)
        {
            NetEntity net=default;
            await Server.WaitAssertion(() =>
            {
                Assert.That(interaction.InRangeUnobstructed(controlled,target),Is.True);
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
            await Server.WaitAssertion(() =>
            {
                Assert.That(ServerSession!.AttachedEntity,Is.EqualTo(controlled));
                var tx=SComp<TransformComponent>(controlled);
                Assert.That(tx.Coordinates.EntityId,Is.EqualTo(movementGrid));
                Assert.That(SComp<InputMoverComponent>(controlled).CanMove,Is.True);
                if (controlled==avatar)
                    Assert.That(run.ActiveConnections,Does.Contain(avatar));
                actual=tx.Coordinates.Position;
            });
            return actual;
        }
        static void CheckAt(Vector2 actual,int x,int y)
        {
            Assert.That(actual.X,Is.EqualTo(x+.5f).Within(.13f));
            Assert.That(actual.Y,Is.EqualTo(y+.5f).Within(.13f));
        }
        async Task WalkPath((int X,int Y)[] cells)
        {
            foreach (var (x,y) in cells)
            {
                var pos=await Position();
                var goal=new Vector2(x+.5f,y+.5f);
                var dx=MathF.Abs(goal.X-pos.X);
                var dy=MathF.Abs(goal.Y-pos.Y);
                Assert.That(dx<.22f || dy<.22f,Is.True,$"Non-cardinal native route {pos} → {goal}");
                if(dx>dy) await WalkAxis(goal.X,true);
                else await WalkAxis(goal.Y,false);
                CheckAt(await Position(),x,y);
            }
        }
        async Task WalkAxis(float goal,bool horizontal)
        {
            var pos=await Position();
            var lateral=horizontal?pos.Y:pos.X;
            for (var attempt=0;attempt<64;attempt++)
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
            Assert.Fail($"Native walking did not reach coordinate {goal} (horizontal={horizontal}); last {pos}.");
        }
    }
}
