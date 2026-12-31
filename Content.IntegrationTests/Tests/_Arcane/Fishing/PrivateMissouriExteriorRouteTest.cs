#nullable enable
using System.Linq;
using System.Numerics;
using System.Security.Cryptography;
using Content.Arcane.Common.Bitrunning.Components;
using Content.Arcane.Server.Bitrunning.Systems;
using Content.Arcane.Shared.Bitrunning;
using Content.Arcane.Shared.Bitrunning.Components;
using Content.Arcane.Shared.Bitrunning.Systems;
using Content.Arcane.Shared.Fishing;
using Content.Goobstation.Shared.Fishing.Components;
using Content.Client.Gameplay;
using Content.Client.Interaction;
using Content.IntegrationTests.Fixtures;
using Content.Server.Atmos.EntitySystems;
using Content.Server.GameTicking;
using Content.Server.Power.Components;
using Content.Shared.Atmos;
using Content.Shared.Damage.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.DeviceLinking;
using Content.Shared.Doors.Components;
using Content.Shared.GameTicking;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Input;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Light.Components;
using Content.Shared.Light.EntitySystems;
using Content.Shared.Mind;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Components;
using Content.Shared.Power.Components;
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

/// <summary>Private gate for the actual Missouri stock habitat, not a second map or a custom domain.
/// No actor teleports, direct TryColdBoot/TryConnectRunner, direct door opening or direct disconnect.
/// Initial normal station atmosphere, mind/body, worn ID balance and one shared point, plus powered station wiring,
/// are explicit fixture setup. Only native atmosphere processing settles the synthetic station before body creation.
/// All travel and the actual paid domain request use authenticated client input. No fishing, gear export or deconstruction.</summary>
[NonParallelizable]
public sealed class PrivateMissouriExteriorRouteTest : GameTest
{
    private static readonly ResPath Resource = new("/Maps/_Arcane/Bitrun/fishing/mudwater-river.yml");
    private const string Domain = "MudwaterRiver";
    private const string CombinedV4Sha = "02187572C370874D1A18A600624D3600F6F753C3B2A2667148C311359D457B93";
    private const string Summer = "ArcaneMudwaterSummerBendFishingWater";
    private const string Pike = "ArcaneMudwaterPikeShoalFishingWater";
    private const string ClosedEast = "ArcaneMudwaterCatfishPoolFishingWater";
    private const string Loaner = "ArcaneMudwaterLoanerRod";
    private const uint InitialNp = 17;
    private static readonly string[] PartContainers = ["board", "servo", "powercell"];
    private static readonly string[] PartPrototypes = ["WallmountSubstationElectronics", "MicroServoStockPart", "PowerCellSmall"];
    private static readonly string[] StationCustodyPrototypes =
    [
        "ToolboxMechanical", "APCBasic", "SubstationWallBasic", "WallmountSubstationElectronics",
        "MicroServoStockPart", "PowerCellSmall", "CrateWooden", Loaner,
        "CrateBitrunSecureReward", "BitrunningObjectiveCacheStructure", "ArcaneFishingBaitBread", "ArcaneFishingBaitDough",
    ];
    public override PoolSettings PoolSettings => new()
    {
        Connected = true, InLobby = true, DummyTicker = false, Fresh = true, Destructive = true,
        Map = PoolManager.TestMap,
    };

    [Test]
    public async Task AuthenticPaidClientWalksBothExteriorDoorsBothBanksAndReturnsWithOriginalBody()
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
        var accounts = SEntMan.System<BitrunningPointsSystem>();
        var inventory = SEntMan.System<InventorySystem>();
        var damage = SEntMan.System<DamageableSystem>();
        var atmosphere = SEntMan.System<AtmosphereSystem>();
        var published = SEntMan.System<VerifiedCatchPublicationProbeSystem>();
        EntityUid server = default, console = default, pod = default, body = default, avatar = default;
        EntityUid map = default, grid = default, stationMap = default, stationGridUid = default;
        EntityUid controlled = default, movementGrid = default;
        EntityUid south = default, north = default, divider = default, crate = default, toolbox = default;
        EntityUid apc = default, substation = default, card = default;
        EntityUid[] internalParts = [], lamps = [], rods = [], baitStock = [];
        Dictionary<string, HashSet<EntityUid>> stationCustody = [];
        HashSet<EntityUid> stationFish = [], domainFish = [];
        FixedPoint2 originalBodyDamage = default;
        NetEntity netControlled = default, netConsole = default, netPod = default, netBody = default;
        Entity<MindComponent>? created = null;
        QuantumServerComponent run = null!;
        // This route never takes fishing equipment and never produces a FishCaught receipt.
        try
        {
            await Server.WaitAssertion(() =>
            {
                Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.PreRoundLobby));
                Assert.That(ticker.ReadyPlayerCount(), Is.Zero);
                Assert.That(ServerSession!.AttachedEntity, Is.Null);
                using var stream = Server.ResolveDependency<IResourceManager>().ContentFileRead(Resource);
                var hash = Convert.ToHexString(SHA256.HashData(stream));
                Assert.That(hash, Is.EqualTo(CombinedV4Sha), "Require the exact revised weather + finite-stock Missouri map.");
                TestContext.WriteLine($"Actual Missouri route resource SHA256: {hash}");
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
                atmosphere.SetMapAtmosphere(stationMap, false, new GasMixture(gas, Atmospherics.T20C));
                var stationGrid = TestMap.Grid;
                stationGridUid = stationGrid.Owner;
                var plating = new Tile(Server.ResolveDependency<ITileDefinitionManager>()["Plating"].TileId);
                List<(Vector2i, Tile)> tiles = [];
                for (var x = -4; x <= 5; x++)
                for (var y = -3; y <= 3; y++)
                    tiles.Add((new Vector2i(x,y),plating));
                maps.SetTiles(stationGrid.Owner, stationGrid.Comp, tiles);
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
                Assert.That(run.ScannerTier, Is.EqualTo(1));
                Assert.That(run.QualityBonus, Is.Zero);
            });
            // Newly added synthetic plating undergoes native atmosphere initialization/equalization.
            // No living runner exists yet. Require real grid-tile mixtures, not map atmosphere fallback,
            // over the original spawn, normal walking path and the pod cell, before creating the body.
            Vector2i[] stationAirTiles = [new(1,1),new(2,1),new(3,1),new(3,0)];
            Vector3[]? priorAir = null;
            var stableAir = 0;
            await Pair.RunTicksSync(Pair.SecondsToTicks(3));
            for (var i = 0; i < 24 && stableAir < 3; i++)
            {
                await Pair.RunTicksSync(Pair.SecondsToTicks(1));
                await Server.WaitAssertion(() =>
                {
                    Assert.That(ServerSession!.AttachedEntity, Is.Null);
                    Assert.That(body, Is.EqualTo(default(EntityUid)));
                    var air = stationAirTiles.Select(tile =>
                    {
                        var mix = atmosphere.GetTileMixture(stationGridUid,null,tile,excite:false);
                        Assert.That(mix, Is.Not.Null, $"Actual station grid gas at {tile}");
                        return new Vector3(mix!.Pressure,mix.GetMoles(Gas.Oxygen),mix.Temperature);
                    }).ToArray();
                    var normal = air.All(a => a.X is >= 95f and <= 105f &&
                        a.Y is >= 20f and <= 24f && a.Z is >= 290f and <= 297f);
                    var unchanged = priorAir != null && air.Zip(priorAir).All(pair =>
                        MathF.Abs(pair.First.X-pair.Second.X) <= 1f &&
                        MathF.Abs(pair.First.Y-pair.Second.Y) <= .25f &&
                        MathF.Abs(pair.First.Z-pair.Second.Z) <= .5f);
                    stableAir = normal && unchanged ? stableAir+1 : 0;
                    priorAir = air;
                    TestContext.WriteLine($"Actual station air sample {i+1}, stable={stableAir}: "+
                        string.Join(", ",stationAirTiles.Zip(air).Select(pair=>$"{pair.First}: {pair.Second.X:F2}kPa, "+
                            $"O2 {pair.Second.Y:F2}mol, {pair.Second.Z:F2}K")));
                });
            }
            Assert.That(stableAir, Is.EqualTo(3), "Actual dry station spawn/path/pod air must stabilize before the ordinary runner exists.");
            await Server.WaitAssertion(() =>
            {
                CheckStationPower();
                Assert.That(ServerSession!.AttachedEntity, Is.Null);
                body = SSpawnAtPosition("MobHuman", AtStation(1,1));
                card = SSpawnAtPosition("PassengerIDCard", AtStation(1,1));
                var uniform = SSpawnAtPosition("ClothingUniformJumpsuitColorGrey", AtStation(1,1));
                Assert.That(inventory.TryEquip(body,uniform,"jumpsuit"),Is.True);
                Assert.That(inventory.TryEquip(body,card,"id"),Is.True);
                Assert.That(accounts.GetPointComp(body)?.Owner,Is.EqualTo(card));
                // Explicit station fixture balance only; not a claim of prior earned Texas progress.
                Assert.That(accounts.AddPoints(accounts.GetPointComp(body)!.Value,InitialNp),Is.True);
                run.Points = 1;
                originalBodyDamage = damage.GetTotalDamage(body);
                Assert.That(originalBodyDamage, Is.EqualTo(FixedPoint2.Zero));
                CheckOriginalBody();
                var mind = minds.CreateMind(ServerSession.UserId,"Missouri paid exterior route");
                created = mind;
                minds.TransferTo(mind.Owner,body,mind:mind.Comp);
                Assert.That(ServerSession.AttachedEntity, Is.EqualTo(body));
                controlled = body;
                movementGrid = stationGridUid;
                netControlled = netBody = SEntMan.GetNetEntity(body);
                netConsole = SEntMan.GetNetEntity(console);
                netPod = SEntMan.GetNetEntity(pod);
                stationCustody = StationCustodyPrototypes.ToDictionary(p=>p,p=>OnMap(p,stationMap));
                stationFish = FishOnMap(stationMap);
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
            await Server.WaitAssertion(() =>
            {
                CheckStationPower();
                CheckOriginalBody();
            });
            await PressTarget(ContentKeyFunctions.ActivateItemInWorld, console);
            await Pair.RunTicksSync(20);
            await Pair.RunUntilSynced();
            await Server.WaitAssertion(() =>
            {
                CheckStationPower();
                CheckOriginalBody();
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
                Assert.That(listing.IsFishing,Is.True);
                Assert.That(listing.Cost,Is.EqualTo(1));
                Assert.That(listing.Difficulty,Is.EqualTo(BitrunningDifficulty.Peaceful));
                Assert.That(listing.Name,Is.EqualTo(Loc.GetString("bitrunning-domain-mudwater-river-name")));
                Assert.That(state.ScannerTier,Is.EqualTo(1));
                Assert.That(state.ServerPoints,Is.EqualTo(1));
            });
            await Client.WaitPost(() => CEntMan.System<SharedUserInterfaceSystem>().ClientSendUiMessage(
                CEntMan.GetEntity(netConsole),QuantumConsoleUiKey.Key,new QuantumConsoleLoadDomainMessage(Domain)));
            await Pair.RunTicksSync(16);
            await Server.WaitAssertion(() =>
            {
                CheckStationPower();
                Assert.That(run.State, Is.EqualTo(BitrunningServerState.Running));
                Assert.That(run.CurrentDomain, Is.EqualTo(Domain));
                Assert.That(run.Points,Is.Zero,"The ordinary production paid BUI consumed exactly the one fixture-funded shared point.");
                Assert.That(run.ObjectiveType,Is.EqualTo(BitrunningObjectiveType.CatchFish));
                Assert.That(run.ObjectiveGoal,Is.EqualTo(5));
                Assert.That(run.ObjectivePoints,Is.Zero);
                Assert.That(run.ObjectiveCompleted,Is.False);
                Assert.That(run.WasRandomizedRun,Is.False);
                CheckOriginalBody();
                map = run.DomainMapUid!.Value;
                grid = run.DomainGridUid!.Value;
                Assert.That(run.SpawnCoordinates, Is.EqualTo(At(7.5f,24.5f)));
                Assert.That(run.CacheCoordinates, Is.EqualTo(At(3.5f,22.5f)));
                Assert.That(run.ExitCoordinates, Is.EqualTo(At(3.5f,18.5f)));
                Assert.That(run.HasExplicitCacheMarker, Is.True);
                south = AtEntity("WoodDoor",8.5f,19.5f);
                north = AtEntity("WoodDoor",8.5f,23.5f);
                divider = AtEntity("WoodDoor",5.5f,21.5f);
                Assert.That(OnMap("WoodDoor",map),Is.EquivalentTo(new[] { south,north,divider }));
                foreach (var door in new[] { south,north,divider })
                    DoorStateIs(door,DoorState.Closed);
                crate = AtEntity("CrateWooden",5.5f,25.5f);
                Assert.That(SComp<EntityStorageComponent>(crate).Open,Is.False);
                baitStock=MudwaterNativeBaitTestSupport.OriginalCrate(SEntMan,crate,server,map,grid);
                Assert.That(OnMap("ArcaneFishingBaitBread",map).Concat(OnMap("ArcaneFishingBaitDough",map)),Is.EquivalentTo(baitStock));
                _ = AtEntity("Rack",3.5f,25.5f);
                _ = AtEntity("Rack",4.5f,25.5f);
                toolbox = AtEntity("ToolboxMechanical",6.29f,25.47f);
                Assert.That(containers.GetContainer(toolbox,StorageComponent.ContainerId).ContainedEntities,Is.Empty,
                    "The actual ordinary map toolbox is empty; never inject tools to pass this route.");
                rods = [AtEntity(Loaner,3.6f,25.55f),AtEntity(Loaner,4.52f,25.53f)];
                Assert.That(OnMap(Loaner,map),Is.EquivalentTo(rods));
                foreach (var rod in rods)
                    Assert.That(SComp<FishingRodComponent>(rod).ExternalCycle,Is.True);
                apc = AtEntity("APCBasic",8.5f,25.5f);
                substation = AtEntity("SubstationWallBasic",2.5f,24.5f);
                Assert.That(SComp<BatteryComponent>(apc).MaxCharge,Is.EqualTo(50_000f));
                Assert.That(SComp<BatteryComponent>(substation).MaxCharge,Is.EqualTo(2_000_000f));
                // APC battery is its own component, not a fabricated child item. Only these actual
                // substation container contents are separately identified by native runtime UIDs.
                internalParts = PartContainers.Select(c=>containers.GetContainer(substation,c).ContainedEntities.Single()).ToArray();
                Assert.That(internalParts.Distinct().Count(),Is.EqualTo(3));
                CheckHardware();
                lamps = [AtEntity("Poweredlight",3.5f,23.5f),AtEntity("Poweredlight",4.5f,22.5f),
                    AtEntity("Poweredlight",4.5f,20.5f)];
                Assert.That(OnMap("Poweredlight",map),Is.EquivalentTo(lamps));
                Assert.That(OnMap("DebugAPCRecharging",map),Is.Empty);
                Assert.That(OnMap("CableApcExtensionUncuttable",map),Is.Empty);
                Assert.That(OnMap(Summer,map),Has.Count.EqualTo(83));
                Assert.That(OnMap(Pike,map),Has.Count.EqualTo(78));
                Assert.That(OnMap(ClosedEast,map),Has.Count.EqualTo(143));
                Assert.That(OnMap(ClosedEast,map).All(w=>!SComp<FishingSpotComponent>(w).ZoneWater &&
                    !SComp<FishingWaterProfileComponent>(w).ExternalCycle),Is.True);
                domainFish = FishOnMap(map);
                Assert.That(domainFish,Is.Empty);
                Assert.That(OnMap("CrateBitrunSecureReward",map),Is.Empty);
                Assert.That(OnMap("BitrunningObjectiveCacheStructure",map),Is.Empty);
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
                Assert.That(SComp<AvatarConnectionComponent>(avatar).Server,Is.EqualTo(server));
                published.Arm(avatar);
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
            CheckAt(await Position(),7,24);
            await Pair.RunTicksSync(Pair.SecondsToTicks(5));
            await Server.WaitAssertion(CheckOriginals);

            await Key(EngineKeyFunctions.Walk,BoundKeyState.Down);
            try
            {
                // Spawn -> genuinely adjacent dry wall-service approach, then same supply and shore route.
                await WalkPath([(7,25)]);
                await Server.WaitAssertion(() =>
                {
                    Shelter(7,25,true);
                    CheckOriginals();
                    Assert.That(interaction.InRangeUnobstructed(avatar,apc),Is.True);
                });
                await WalkPath([(7,24),(6,24)]);
                await PressTarget(EngineKeyFunctions.Use,toolbox);
                await Server.WaitAssertion(() =>
                {
                    Assert.That(hands.TryGetActiveItem(avatar,out var held),Is.True);
                    Assert.That(held,Is.EqualTo(toolbox));
                    Assert.That(containers.GetContainer(toolbox,StorageComponent.ContainerId).ContainedEntities,Is.Empty);
                });
                await WalkPath([(5,24)]);
                await PressTarget(ContentKeyFunctions.ActivateItemInWorld,crate);
                await Server.WaitAssertion(() =>
                {
                    Assert.That(SComp<EntityStorageComponent>(crate).Open,Is.True);
                    Assert.That(SComp<EntityStorageComponent>(crate).Contents.ContainedEntities,Is.Empty);
                    Assert.That(baitStock.All(x=>!SEntMan.Deleted(x)&&SComp<TransformComponent>(x).MapUid==map&&SComp<TransformComponent>(x).GridUid==grid),Is.True);
                    Assert.That(OnMap("ArcaneFishingBaitBread",map).Concat(OnMap("ArcaneFishingBaitDough",map)),Is.EquivalentTo(baitStock));
                });
                await PressTarget(ContentKeyFunctions.ActivateItemInWorld,crate);
                await Server.WaitAssertion(() =>
                {
                    Assert.That(SComp<EntityStorageComponent>(crate).Open,Is.False);
                    Assert.That(MudwaterNativeBaitTestSupport.OriginalCrate(SEntMan,crate,server,map,grid),Is.EquivalentTo(baitStock));
                });
                // Walk the actual cache aisle beside the other power device; do not touch or deconstruct it.
                await WalkPath([(4,24),(3,24),(3,23)]);
                await Server.WaitAssertion(() =>
                {
                    Shelter(3,23,true);
                    CheckOriginals();
                });
                // Direct cardinal reach from the ordinary traversed dry aisle, one tile east of
                // the same original inward wall-mounted substation. No diagonal corner ray or range override.
                await WalkPath([(3,24)]);
                await Server.WaitAssertion(() =>
                {
                    Shelter(3,24,true);
                    Assert.That(interaction.InRangeUnobstructed(avatar,substation),Is.True);
                    CheckOriginals();
                });
                await WalkPath([(4,24),(5,24),(5,23),(5,22)]);
                await OpenDoor(divider);
                await WalkPath([(5,21),(5,20)]);
                await CloseDoor(divider);
                await WalkPath([(6,20),(7,20),(7,19)]);
                await Server.WaitAssertion(() => Shelter(7,19,true));
                await OpenDoor(south);
                await WalkPath([(8,19),(9,19)]);
                await Server.WaitAssertion(() => Shelter(9,19,false));
                await CloseDoor(south);

                // Actual dry connected shore loop: separate open Pike and Summer sectors, not the closed east.
                await WalkPath([(9,18),(10,18),(11,18),(12,18),(12,17),(12,16),(12,15),(12,14),
                    (12,13),(12,12),(12,11),(12,10),(12,9),(12,8),(12,7),(12,6)]);
                await Server.WaitAssertion(() =>
                {
                    CheckOpenWater(Pike,13.5f,6.5f);
                    Shelter(12,6,false);
                    CheckOriginals();
                });
                await WalkPath([(12,7),(12,8),(12,9),(12,10),(12,11),(12,12),(13,12),(13,13),
                    (13,14),(13,15),(13,16),(13,17),(13,18),(13,19)]);
                await Server.WaitAssertion(() =>
                {
                    CheckOpenWater(Summer,14.5f,19.5f);
                    Shelter(13,19,false);
                    CheckOriginals();
                });
                await WalkPath([(13,20),(13,21),(12,21),(12,22),(12,23),(11,23),(10,23),(9,23)]);
                await Server.WaitAssertion(() => Shelter(9,23,false));
                await OpenDoor(north);
                await WalkPath([(8,23),(7,23)]);
                await Server.WaitAssertion(() => Shelter(7,23,true));
                await CloseDoor(north);

                // Return through the true divider, not through the reward cache or early exit.
                await WalkPath([(6,23),(5,23),(5,22)]);
                await OpenDoor(divider);
                await WalkPath([(5,21),(5,20)]);
                await CloseDoor(divider);
                await WalkPath([(4,20),(4,19),(3,19)]);
                await Server.WaitAssertion(() =>
                {
                    Shelter(3,19,true);
                    CheckOriginals();
                    Assert.That(run.ActiveConnections,Does.Contain(avatar));
                    Assert.That(ServerSession!.AttachedEntity,Is.EqualTo(avatar));
                    Assert.That(hands.TryGetActiveItem(avatar,out var held),Is.True);
                    Assert.That(held,Is.EqualTo(toolbox));
                    CheckOriginalBody();
                });
                // Last, the true mapped exit sensor. No direct disconnect request.
                await WalkPath([(3,18)]);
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
                CheckOriginalBody();
                Assert.That(run.ActiveConnections,Does.Not.Contain(avatar));
                Assert.That(containers.GetContainer(pod,"netpod-body").ContainedEntities,Is.Empty);
                Assert.That(SEntMan.Deleted(avatar),Is.False);
                Assert.That(SComp<TransformComponent>(toolbox).MapUid,Is.EqualTo(map));
                Assert.That(SComp<TransformComponent>(toolbox).ParentUid,Is.Not.EqualTo(avatar));
                Assert.That(hands.IsHolding(body,toolbox),Is.False);
                Assert.That(hands.IsHolding(avatar,toolbox),Is.False);
                CheckOriginals();
                CheckStationCustody();
                // Only after the true sensor returned the same healthy body, invoke actual domain teardown.
                // This is test cleanup, not a substitute for the player exit above.
                Assert.That(quantum.StopDomain((server,run),immediate:true),Is.True);
            });
            await Pair.RunTicksSync(2);
            await Server.WaitAssertion(() =>
            {
                Assert.That(SEntMan.Deleted(map),Is.True);
                Assert.That(SEntMan.Deleted(toolbox),Is.True);
                Assert.That(SEntMan.Deleted(apc),Is.True);
                Assert.That(SEntMan.Deleted(substation),Is.True);
                Assert.That(SEntMan.Deleted(crate),Is.True);
                Assert.That(internalParts.All(SEntMan.Deleted),Is.True);
                Assert.That(rods.All(SEntMan.Deleted),Is.True);
                Assert.That(baitStock.All(SEntMan.Deleted),Is.True);
                Assert.That(lamps.All(SEntMan.Deleted),Is.True);
                Assert.That(ServerSession!.AttachedEntity,Is.EqualTo(body));
                CheckOriginalBody();
                CheckStationCustody();
                Assert.That(run.Points,Is.Zero);
                Assert.That(published.Observed,Is.Empty);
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
        EntityCoordinates AtStation(int x,int y) => new(stationGridUid,new Vector2(x+.5f,y+.5f));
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
        HashSet<EntityUid> FishOnMap(EntityUid where)
        {
            HashSet<EntityUid> result = [];
            var query = SEntMan.AllEntityQueryEnumerator<FishComponent,TransformComponent>();
            while (query.MoveNext(out var uid,out _,out var tx))
                if (tx.MapUid==where && !SEntMan.IsQueuedForDeletion(uid))
                    result.Add(uid);
            return result;
        }
        void CheckOriginalBody()
        {
            Assert.That(mobState.IsAlive(body),Is.True);
            Assert.That(damage.GetTotalDamage(body),Is.EqualTo(originalBodyDamage));
            Assert.That(inventory.TryGetSlotEntity(body,"id",out var worn) && worn==card,Is.True);
            Assert.That(accounts.GetPointComp(body)?.Owner,Is.EqualTo(card));
            Assert.That(SComp<BitrunningPointsComponent>(card).Points,Is.EqualTo(InitialNp));
        }
        void CheckStationCustody()
        {
            // Baseline actual station state, not objects created on the domain or fake export receipts.
            foreach (var (proto,baseline) in stationCustody)
                Assert.That(OnMap(proto,stationMap),Is.EquivalentTo(baseline),proto);
            Assert.That(FishOnMap(stationMap),Is.EquivalentTo(stationFish));
        }
        void CheckHardware()
        {
            Assert.That(AtEntity("APCBasic",8.5f,25.5f),Is.EqualTo(apc));
            Assert.That(AtEntity("SubstationWallBasic",2.5f,24.5f),Is.EqualTo(substation));
            for (var i=0;i<PartContainers.Length;i++)
            {
                var child=internalParts[i];
                Assert.That(SEntMan.EntityExists(child),Is.True);
                Assert.That(SEntMan.IsQueuedForDeletion(child),Is.False);
                Assert.That(containers.GetContainer(substation,PartContainers[i]).ContainedEntities,Is.EquivalentTo(new[] {child}));
                Assert.That(SComp<MetaDataComponent>(child).EntityPrototype?.ID,Is.EqualTo(PartPrototypes[i]));
                Assert.That(SComp<TransformComponent>(child).ParentUid,Is.EqualTo(substation));
                Assert.That(SComp<TransformComponent>(child).MapUid,Is.EqualTo(map));
            }
        }
        void CheckOpenWater(string prototype,float x,float y)
        {
            var water=AtEntity(prototype,x,y);
            Assert.That(SComp<FishingSpotComponent>(water).ZoneWater,Is.True);
            Assert.That(SComp<FishingWaterProfileComponent>(water).ExternalCycle,Is.True);
        }
        void CheckOriginals()
        {
            Assert.That(run.ObjectivePoints,Is.Zero);
            Assert.That(run.Points,Is.Zero);
            Assert.That(run.ObjectiveCompleted,Is.False);
            Assert.That(run.CompletionLootDelivered,Is.False);
            Assert.That(published.Observed,Is.Empty);
            Assert.That(FishOnMap(map),Is.EquivalentTo(domainFish));
            Assert.That(OnMap("CrateBitrunSecureReward",map),Is.Empty);
            Assert.That(OnMap("BitrunningObjectiveCacheStructure",map),Is.Empty);
            Assert.That(SComp<TransformComponent>(toolbox).MapUid,Is.EqualTo(map));
            Assert.That(containers.GetContainer(toolbox,StorageComponent.ContainerId).ContainedEntities,Is.Empty);
            Assert.That(OnMap(Loaner,map),Is.EquivalentTo(rods));
            Assert.That(AtEntity(Loaner,3.6f,25.55f),Is.EqualTo(rods[0]));
            Assert.That(AtEntity(Loaner,4.52f,25.53f),Is.EqualTo(rods[1]));
            Assert.That(MudwaterNativeBaitTestSupport.OriginalCrate(SEntMan,crate,server,map,grid),Is.EquivalentTo(baitStock));
            Assert.That(OnMap("ArcaneFishingBaitBread",map).Concat(OnMap("ArcaneFishingBaitDough",map)),Is.EquivalentTo(baitStock));
            CheckHardware();
            CheckOriginalBody();
            foreach (var lamp in lamps)
            {
                Assert.That(SComp<PoweredLightComponent>(lamp).CurrentLit,Is.True);
                Assert.That(SComp<ApcPowerReceiverComponent>(lamp).Powered,Is.True);
            }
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
