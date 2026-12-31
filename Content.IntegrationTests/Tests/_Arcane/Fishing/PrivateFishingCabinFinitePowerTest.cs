#nullable enable
using System.Linq;
using System.Numerics;
using System.Security.Cryptography;
using Content.IntegrationTests.Fixtures;
using Content.Server.Power.Components;
using Content.Server.Power.EntitySystems;
using Content.Shared.Doors.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Light.Components;
using Content.Shared.Light.EntitySystems;
using Content.Shared.Power;
using Content.Shared.Power.Components;
using Content.Shared.Stacks;
using Robust.Shared.ContentPack;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Utility;
using Robust.UnitTesting.Pool;

namespace Content.IntegrationTests.Tests._Arcane.Fishing;

/// <summary>Private canonical-map retrofit gate; run only on the exact candidate map bytes.
/// No catalog, catch, active domain, power setter or debug power. Explicit disconnected controlled
/// repair actor and stock tools are test fixture only, not a claim that the ordinary map issues them.
/// Existing connected player-route, custody, fishing and weather tests remain separate mandatory regressions.</summary>
[NonParallelizable]
public sealed class PrivateFishingCabinFinitePowerTest : GameTest
{
    public override PoolSettings PoolSettings => new()
    {
        Connected = false, Dirty = true, Fresh = true, Destructive = true,
        Map = PoolManager.TestMap,
    };

    [TestCase("lone-star-lake","E14E9A0177087A5CE77A8DBBA58D2691B7F151CCA4A357181BA841F4C634BEE9",12,21,7,18,50,266,1,10,15)]
    [TestCase("mudwater-river","011439A3FCC89CEC082759E097D2A564BE54A89A4460E15B63724F6D8B33A142",8,25,2,24,70,304,9,11,15)]
    public async Task OriginalCabinLampsUseRealFiniteStockBatteryAndRecoverFromNativeCableReflood(
        string name,string hash,int serviceX,int serviceY,int subX,int subY,int roofCount,int waterCount,int decorativeLights,int mvCount,int lvCount)
    {
        var path = new ResPath($"/Maps/_Arcane/Bitrun/fishing/{name}.yml");
        var maps = SEntMan.System<SharedMapSystem>();
        var loader = SEntMan.System<MapLoaderSystem>();
        var battery = SEntMan.System<BatterySystem>();
        var interaction = SEntMan.System<SharedInteractionSystem>();
        var hands = SEntMan.System<SharedHandsSystem>();
        var tileDefs = Server.ResolveDependency<ITileDefinitionManager>();
        var isTexas = name=="lone-star-lake";
        var mvCell = isTexas ? new Vector2i(7,20) : new Vector2i(3,23);
        var lvCell = isTexas ? new Vector2i(11,20) : new Vector2i(7,25);
        var mvStand = isTexas ? new Vector2i(6,20) : new Vector2i(4,23);
        var lvStand = isTexas ? new Vector2i(10,20) : new Vector2i(7,24);
        var receiverSystem = SEntMan.System<PowerReceiverSystem>();
        MapId? isolated = null;
        EntityUid grid = default, substation = default, apc = default, mvCable = default, lvCable = default;
        EntityUid[] lamps = [], bulbs = [];
        var probes = new List<PrivateCabinPowerRampProbeComponent>();
        float initialTotal = 0f, beforeBreak = 0f, beforeReconnect = 0f, subBeforeReconnect = 0f;
        try
        {
            await Server.WaitAssertion(() =>
            {
                Assert.That(Server.PlayerMan.Sessions,Is.Empty);
                using var stream = Server.ResolveDependency<IResourceManager>().ContentFileRead(path);
                Assert.That(Convert.ToHexString(SHA256.HashData(stream)),Is.EqualTo(hash));
                maps.CreateMap(out var id,runMapInit:true);
                isolated=id;
                Assert.That(loader.TryLoadGrid(id,path,out var loaded),Is.True);
                grid=loaded!.Value.Owner;
                apc=At("APCBasic",serviceX+.5f,serviceY+.5f);
                substation=At("SubstationWallBasic",subX+.5f,subY+.5f);
                mvCable=At("CableMV",mvCell.X+.5f,mvCell.Y+.5f);
                lvCable=At("CableApcExtension",lvCell.X+.5f,lvCell.Y+.5f);
                Assert.That(At("CableMV",serviceX+.5f,serviceY+.5f),Is.Not.EqualTo(mvCable));
                Assert.That(At("CableMV",subX+.5f,subY+.5f),Is.Not.EqualTo(mvCable));
                Assert.That(At("CableApcExtension",serviceX+.5f,serviceY+.5f),Is.Not.EqualTo(lvCable));
                Assert.That(TileAt(mvCell).TypeId,Is.EqualTo(tileDefs["FloorWood"].TileId));
                Assert.That(TileAt(lvCell).TypeId,Is.EqualTo(tileDefs[isTexas ? "FloorWoodLarge" : "FloorWood"].TileId));
                Assert.That(OnGrid("APCBasic"),Has.Count.EqualTo(1));
                Assert.That(OnGrid("SubstationWallBasic"),Has.Count.EqualTo(1));
                Assert.That(OnGrid("CableMV"),Has.Count.EqualTo(mvCount));
                Assert.That(OnGrid("CableApcExtension"),Has.Count.EqualTo(lvCount));
                Assert.That(OnGrid("SignalSwitch"),Has.Count.EqualTo(2));
                Assert.That(OnGrid("DebugAPCRecharging"),Is.Empty);
                Assert.That(OnGrid("CableApcExtensionUncuttable"),Is.Empty);
                Assert.That(OnGrid("GeneratorWallmountBasic"),Is.Empty);
                Assert.That(OnGrid("InvisibleLightWarm"),Has.Count.EqualTo(decorativeLights),
                    "Decorative light is preserved, never counted as a powered lamp.");
                Assert.That(SComp<BatteryComponent>(apc).MaxCharge,Is.EqualTo(50_000f));
                Assert.That(SComp<BatteryComponent>(substation).MaxCharge,Is.EqualTo(2_000_000f));
                var recharge=SEntMan.AllEntityQueryEnumerator<BatterySelfRechargerComponent,TransformComponent>();
                while(recharge.MoveNext(out _,out _,out var tx))
                    Assert.That(tx.GridUid,Is.Not.EqualTo(grid),"No self-recharge on the loaded map.");
                // Original powered bulbs and original doorway geometry, not an easier replacement cabin.
                lamps=name=="lone-star-lake" ?
                [
                    At("Poweredlight",5.5f,21.5f),
                    At("Poweredlight",6.5f,21.5f),
                    At("Poweredlight",9.5f,19.5f),
                ] :
                [
                    At("Poweredlight",3.5f,23.5f),
                    At("Poweredlight",4.5f,22.5f),
                    At("Poweredlight",4.5f,20.5f),
                ];
                Assert.That(OnGrid("Poweredlight"),Is.EquivalentTo(lamps));
                if (isTexas)
                {
                    (EntityUid Lamp, Vector2 Wall, double Radians)[] mounts =
                    [
                        (lamps[0], new Vector2(5.5f,22.5f), 0),
                        (lamps[1], new Vector2(6.5f,22.5f), 0),
                        (lamps[2], new Vector2(8.5f,19.5f), Math.PI/2),
                    ];
                    foreach (var (lamp, wallPos, radians) in mounts)
                    {
                        var mountTx = SComp<TransformComponent>(lamp);
                        var wall = At("WallWood",wallPos.X,wallPos.Y);
                        var wallTx = SComp<TransformComponent>(wall);
                        Assert.That(mountTx.Anchored,Is.True);
                        Assert.That(wallTx.Anchored,Is.True);
                        Assert.That(Math.Abs(Angle.ShortestDistance(mountTx.LocalRotation,new Angle(radians)).Theta),Is.LessThan(0.0001));
                        Assert.That(Vector2.Distance(mountTx.LocalPosition + mountTx.LocalRotation.RotateVec(Vector2.UnitY),wallTx.LocalPosition),Is.LessThan(0.0001f));
                        var cable = At("CableApcExtension",mountTx.LocalPosition.X,mountTx.LocalPosition.Y);
                        Assert.That(SComp<TransformComponent>(cable).Anchored,Is.True);
                        Assert.That(SComp<ExtensionCableReceiverComponent>(lamp).ReceptionRange,Is.EqualTo(3));
                    }
                    var apcTx = SComp<TransformComponent>(apc);
                    Assert.That(apcTx.Coordinates,Is.EqualTo(SComp<TransformComponent>(At("WallWood",12.5f,21.5f)).Coordinates));
                    Assert.That(Math.Abs(Angle.ShortestDistance(apcTx.LocalRotation,new Angle(-Math.PI/2)).Theta),Is.LessThan(0.0001));
                    Assert.That(SComp<TransformComponent>(At("BitrunningExitMarker",11.5f,21.5f)).Coordinates,Is.Not.EqualTo(apcTx.Coordinates));
                }
                if (!isTexas)
                {
                    (EntityUid Lamp, Vector2 Wall, double Radians)[] mounts =
                    [
                        (lamps[0], new Vector2(2.5f,23.5f), Math.PI/2),
                        (lamps[1], new Vector2(4.5f,21.5f), Math.PI),
                        (lamps[2], new Vector2(4.5f,21.5f), 0),
                    ];
                    foreach (var (lamp, wallPos, radians) in mounts)
                    {
                        var mountTx = SComp<TransformComponent>(lamp);
                        var wall = At("WallWood",wallPos.X,wallPos.Y);
                        var wallTx = SComp<TransformComponent>(wall);
                        Assert.That(mountTx.Anchored,Is.True);
                        Assert.That(wallTx.Anchored,Is.True);
                        Assert.That(mountTx.GridUid,Is.EqualTo(grid));
                        Assert.That(wallTx.GridUid,Is.EqualTo(grid));
                        var difference = Math.Abs(Angle.ShortestDistance(mountTx.LocalRotation,new Angle(radians)).Theta);
                        Assert.That(difference,Is.LessThan(0.0001));
                        var offset = mountTx.LocalRotation.RotateVec(Vector2.UnitY);
                        Assert.That(Vector2.Distance(mountTx.LocalPosition + offset,wallTx.LocalPosition),Is.LessThan(0.0001f),
                            "Stock wall-light artwork offset now points to a real adjacent wood wall, not empty floor/rack/crate.");
                        var cable = At("CableApcExtension",mountTx.LocalPosition.X,mountTx.LocalPosition.Y);
                        Assert.That(SComp<TransformComponent>(cable).Anchored,Is.True);
                        Assert.That(SComp<ExtensionCableReceiverComponent>(lamp).ReceptionRange,Is.EqualTo(3));
                    }
                }
                foreach(var lamp in lamps)
                    probes.Add(SEntMan.AddComponent<PrivateCabinPowerRampProbeComponent>(lamp));
                Assert.That(OnGrid("WoodDoor"),Has.Count.EqualTo(3));
                foreach(var door in OnGrid("WoodDoor"))
                    Assert.That(SComp<DoorComponent>(door).State,Is.EqualTo(DoorState.Closed));
                Assert.That(SEntMan.HasComponent<ImplicitRoofComponent>(grid),Is.False);
                var roof=SComp<RoofComponent>(grid);
                var g=SComp<MapGridComponent>(grid);
                var roofs=SEntMan.System<SharedRoofSystem>();
                // The authored cabin mask and the effective roof are different measurements.
                // SharedRoofSystem.IsRooved also accepts enabled IsRoof entities (stock walls).
                var explicitRoof = new HashSet<Vector2i>();
                foreach (var (chunk,mask) in roof.Data)
                for (var bit=0;bit<RoofComponent.ChunkSize*RoofComponent.ChunkSize;bit++)
                {
                    if ((mask & (1UL << bit)) == 0)
                        continue;
                    explicitRoof.Add(new Vector2i(chunk.X*RoofComponent.ChunkSize+bit%RoofComponent.ChunkSize,
                        chunk.Y*RoofComponent.ChunkSize+bit/RoofComponent.ChunkSize));
                }
                var texas=name=="lone-star-lake";
                var expectedCabin = new HashSet<Vector2i>();
                for (var x=texas?3:2;x<=(texas?12:8);x++)
                for (var y=texas?18:17;y<=(texas?22:26);y++)
                    expectedCabin.Add(new Vector2i(x,y));
                Assert.That(explicitRoof,Has.Count.EqualTo(roofCount));
                Assert.That(explicitRoof,Is.EquivalentTo(expectedCabin),"Exact authored cabin roof cells, including walls.");
                var binaryWalls=OnGrid("WallBinaryIndestructible");
                var woodWalls=OnGrid("WallWood");
                Assert.That(binaryWalls,Has.Count.EqualTo(texas?108:136));
                Assert.That(woodWalls,Has.Count.EqualTo(texas?26:32));
                var effectiveExpected = new HashSet<Vector2i>(explicitRoof);
                foreach (var wall in binaryWalls.Concat(woodWalls))
                {
                    Assert.That(SComp<IsRoofComponent>(wall).Enabled,Is.True);
                    var cell=maps.LocalToTile(grid,g,SComp<TransformComponent>(wall).Coordinates);
                    effectiveExpected.Add(cell);
                }
                var effectiveActual = new HashSet<Vector2i>();
                for(var x=-1;x<48;x++)
                for(var y=-1;y<40;y++)
                {
                    var cell=new Vector2i(x,y);
                    if(roofs.IsRooved((grid,g,roof),cell))
                        effectiveActual.Add(cell);
                }
                Assert.That(effectiveExpected,Has.Count.EqualTo(texas?158:206));
                Assert.That(effectiveActual,Is.EquivalentTo(effectiveExpected),"Native roof includes explicit cabin and actual enabled stock wall cells.");
                Assert.That(roofs.IsRooved((grid,g,roof),new Vector2i(serviceX,serviceY)),Is.True);
                Assert.That(roofs.IsRooved((grid,g,roof),new Vector2i(subX,subY)),Is.True);
                // All actual water and original loaner IDs still load, but this isolated fixture
                // has no active domain authority and never casts a lure or awards a fish.
                (string Proto,int Count)[] water=name=="lone-star-lake" ?
                [
                    ("ArcaneLoneStarCoveFishingWater",89),
                    ("ArcaneFishingZoneWater",1),
                    ("ArcaneLoneStarDamFishingWater",176),
                ] :
                [
                    ("ArcaneMudwaterSummerBendFishingWater",83),
                    ("ArcaneMudwaterPikeShoalFishingWater",78),
                    ("ArcaneMudwaterCatfishPoolFishingWater",143),
                ];
                Assert.That(water.Sum(x=>x.Count),Is.EqualTo(waterCount));
                foreach(var p in water)
                    Assert.That(OnGrid(p.Proto),Has.Count.EqualTo(p.Count));
                if(name=="lone-star-lake")
                {
                    Assert.That(OnGrid("ArcaneLoneStarLoanerRod"),Has.Count.EqualTo(6));
                    Assert.That(OnGrid("ArcaneLoneStarFittedLoanerRod"),Has.Count.EqualTo(1));
                }
                else Assert.That(OnGrid("ArcaneMudwaterLoanerRod"),Has.Count.EqualTo(2));
            });
            // Capture actual transition events during cold ramp; never conclude success from one
            // sampled Powered=true (the console test found a True→False→True transient).
            await Pair.RunTicksSync(Pair.SecondsToTicks(6));
            await Server.WaitAssertion(() =>
            {
                AssertConnected();
                bulbs=lamps.Select(l=>SComp<PoweredLightComponent>(l).LightBulbContainer.ContainedEntity!.Value).ToArray();
                foreach(var bulb in bulbs)
                {
                    Assert.That(SComp<MetaDataComponent>(bulb).EntityPrototype?.ID,Is.EqualTo("LightTube"));
                    Assert.That(SComp<LightBulbComponent>(bulb).PowerUse,Is.EqualTo(25));
                }
                AssertLights(true);
                foreach(var probe in probes)
                {
                    TestContext.WriteLine($"{name} ramp: {string.Join(",",probe.Events.Select(e=>e.Powered))}");
                    probe.Events.Clear();
                }
                initialTotal=Charge(apc)+Charge(substation);
                Assert.That(initialTotal,Is.GreaterThan(2_000_000f));
            });
            for(var i=0;i<30;i++)
            {
                await Pair.RunTicksSync(Pair.SecondsToTicks(1));
                await Server.WaitAssertion(() => { AssertConnected(); AssertLights(true); });
            }
            await Server.WaitAssertion(() =>
            {
                AssertStable();
                Assert.That(initialTotal-Charge(apc)-Charge(substation),Is.GreaterThan(1000f),
                    "Actual finite stock supply must consume stored energy.");
            });
            var mvRepair=await OpenServiceFloor(mvCell,mvStand,mvCable,"CableMV","CableMVStack1");
            await Server.WaitAssertion(() =>
            {
                // Measure the actual supply immediately before the genuine timed cutter interaction.
                AssertConnected();AssertLights(true);AssertStable();
                beforeBreak=Charge(apc);
            });
            await CutOriginalCable(mvRepair);
            await Pair.RunTicksSync(Pair.SecondsToTicks(10));
            await Server.WaitAssertion(() =>
            {
                AssertLights(true);
                AssertStable(); // APC battery buffers upstream MV failure; no lamp dip.
                Assert.That(SComp<BatteryDischargerComponent>(substation).Net,
                    Is.Not.SameAs(SComp<BatteryChargerComponent>(apc).Net));
                beforeReconnect=Charge(apc);
                subBeforeReconnect=Charge(substation);
                Assert.That(beforeBreak-beforeReconnect,Is.GreaterThan(300f));
                PlaceDroppedCoil(mvRepair);
            });
            float maximumSupply=0f,maximumReceiving=0f;
            // Native 30Hz samples during reconnect, not only one-second samples that can miss a ramp.
            for(var i=0;i<60;i++)
            {
                await Pair.RunTicksSync(1);
                await Server.WaitAssertion(() =>
                {
                    maximumSupply=Math.Max(maximumSupply,SComp<PowerNetworkBatteryComponent>(substation).CurrentSupply);
                    maximumReceiving=Math.Max(maximumReceiving,SComp<PowerNetworkBatteryComponent>(apc).CurrentReceiving);
                    AssertLights(true);
                });
            }
            await Pair.RunTicksSync(Pair.SecondsToTicks(8));
            await Server.WaitAssertion(() =>
            {
                AssertConnected();AssertLights(true);AssertStable();
                Assert.That(Charge(apc)-beforeReconnect,Is.GreaterThan(200f));
                Assert.That(subBeforeReconnect-Charge(substation),Is.GreaterThan(200f));
                Assert.That(maximumSupply,Is.GreaterThan(0f));
                Assert.That(maximumReceiving,Is.GreaterThan(0f));
            });
            await RestoreOriginalFloor(mvRepair);
            await Server.WaitAssertion(() => { AssertConnected();AssertLights(true);AssertStable(); });
            var lvRepair=await OpenServiceFloor(lvCell,lvStand,lvCable,"CableApcExtension","CableApcStack1");
            await Server.WaitAssertion(() =>
            {
                // True downstream disconnection must extinguish ONLY the actual powered lamps.
                AssertConnected();AssertLights(true);AssertStable();
                foreach(var probe in probes)probe.Events.Clear();
            });
            await CutOriginalCable(lvRepair);
            await Pair.RunTicksSync(Pair.SecondsToTicks(5));
            await Server.WaitAssertion(() =>
            {
                AssertNoSourceSideReceiverCandidates();
                AssertLights(false);
                foreach(var probe in probes)
                {
                    Assert.That(probe.Events.Any(e=>!e.Powered),Is.True);
                    // The recovery event must be observed AFTER the actual reconnect; do not
                    // let an earlier transient True during the intentional break satisfy it.
                    probe.Events.Clear();
                }
                Assert.That(OnGrid("InvisibleLightWarm"),Has.Count.EqualTo(decorativeLights));
                PlaceDroppedCoil(lvRepair);
            });
            await Pair.RunTicksSync(Pair.SecondsToTicks(6));
            await Server.WaitAssertion(() =>
            {
                AssertConnected();AssertLights(true);
                foreach(var probe in probes)
                    Assert.That(probe.Events.Any(e=>e.Powered),Is.True);
                Assert.That(Server.PlayerMan.Sessions,Is.Empty);
                foreach(var probe in probes)probe.Events.Clear();
            });
            await RestoreOriginalFloor(lvRepair);
            await Server.WaitAssertion(() =>
            {
                AssertConnected();AssertLights(true);AssertStable();
                Assert.That(OnGrid("CableMV"),Has.Count.EqualTo(mvCount));
                Assert.That(OnGrid("CableApcExtension"),Has.Count.EqualTo(lvCount));
                Assert.That(Server.PlayerMan.Sessions,Is.Empty);
            });
        }
        finally
        {
            if(isolated is { } id)
                await Server.WaitAssertion(() =>
                {
                    maps.DeleteMap(id);
                    Assert.That(SEntMan.Deleted(grid),Is.True);
                });
        }

        List<EntityUid> OnGrid(string proto)
        {
            List<EntityUid> found=[];
            var query=SEntMan.AllEntityQueryEnumerator<MetaDataComponent,TransformComponent>();
            while(query.MoveNext(out var uid,out var meta,out var tx))
                if(tx.GridUid==grid&&meta.EntityPrototype?.ID==proto)found.Add(uid);
            return found;
        }
        EntityUid At(string proto,float x,float y)
        {
            var point=new EntityCoordinates(grid,new Vector2(x,y));
            var found=OnGrid(proto).Where(uid=>SComp<TransformComponent>(uid).Coordinates==point).ToArray();
            Assert.That(found,Has.Length.EqualTo(1), $"{proto} at {point}");
            return found[0];
        }
        float Charge(EntityUid uid)=>battery.GetCharge(uid).Charge;
        void AssertConnected()
        {
            var output=SComp<BatteryDischargerComponent>(substation);
            var input=SComp<BatteryChargerComponent>(apc);
            Assert.That(output.Net,Is.Not.Null);
            Assert.That(output.Net,Is.SameAs(input.Net));
            Assert.That(SComp<ApcPowerProviderComponent>(apc).Net,Is.Not.Null);
            Assert.That(SComp<ApcComponent>(apc).MainBreakerEnabled,Is.True);
            Assert.That(SComp<ApcComponent>(apc).TripFlag,Is.False);
        }
        void AssertNoSourceSideReceiverCandidates()
        {
            // Every stock LV cable and the APC itself can act as a range-based extension provider.
            // Do not assume a lamp is attached to its nearest cable, or depend on map load/startup order.
            var sourceNet=SComp<ApcPowerProviderComponent>(apc).Net;
            Assert.That(sourceNet,Is.Not.Null);
            var endpoint=At("CableApcExtension",serviceX+.5f,serviceY+.5f);
            var sourceProviders=new HashSet<EntityUid>();
            var query=SEntMan.AllEntityQueryEnumerator<ApcPowerProviderComponent,ExtensionCableProviderComponent,TransformComponent>();
            while(query.MoveNext(out var uid,out var provider,out var extension,out var xform))
            {
                if(xform.GridUid!=grid || !ReferenceEquals(provider.Net,sourceNet))
                    continue;
                sourceProviders.Add(uid);
                Assert.That(extension.TransferRange,Is.EqualTo(3),"No custom APC/cable range override.");
                Assert.That(extension.Connectable,Is.True);
                foreach(var lamp in lamps)
                {
                    var lampTx=SComp<TransformComponent>(lamp);
                    var receiver=SComp<ExtensionCableReceiverComponent>(lamp);
                    Assert.That(receiver.ReceptionRange,Is.EqualTo(3),"Preserve stock lamp receiver range.");
                    var distance=(lampTx.LocalPosition-xform.LocalPosition).Length();
                    Assert.That(distance,Is.GreaterThan(Math.Min(extension.TransferRange,receiver.ReceptionRange)),
                        $"Actual energized source-side provider {uid} at {xform.Coordinates} is still eligible for lamp {lamp} at {lampTx.Coordinates} after LV cut.");
                }
            }
            var expectedSourceProviders = isTexas ? new[] { apc,endpoint,At("CableApcExtension",12.5f,20.5f) } : new[] {apc,endpoint};
            Assert.That(sourceProviders,Is.EquivalentTo(expectedSourceProviders),
                "Only the exact authored APC and expected endpoint/short source-side segment remain energized; every provider still obeys stock range and cannot reach any lamp.");
            foreach(var lamp in lamps)
            {
                var receiver=SComp<ApcPowerReceiverComponent>(lamp);
                var extension=SComp<ExtensionCableReceiverComponent>(lamp);
                var linked=extension.Provider;
                var desc=linked is { } p ? $"{p.Owner} {SComp<MetaDataComponent>(p.Owner).EntityPrototype?.ID} {SComp<TransformComponent>(p.Owner).Coordinates}" : "none";
                TestContext.WriteLine($"{name} LV cut lamp {lamp} {SComp<TransformComponent>(lamp).Coordinates}: provider {desc}, W={receiver.PowerReceived}, sourceNet={ReferenceEquals(receiver.Provider?.Net,sourceNet)}, lit={SComp<PoweredLightComponent>(lamp).CurrentLit}.");
                Assert.That(receiver.Provider?.Net,Is.Not.SameAs(sourceNet),"No original lamp can retain a direct source-net provider.");
            }
        }
        void AssertStable()
        {
            foreach(var probe in probes)
                Assert.That(probe.Events.Any(e=>!e.Powered),Is.False,
                    "No actual power-loss event during steady or buffered operation.");
        }
        void AssertLights(bool lit)
        {
            for(var i=0;i<lamps.Length;i++)
            {
                var uid=lamps[i];
                var lamp=SComp<PoweredLightComponent>(uid);
                var receiver=SComp<ApcPowerReceiverComponent>(uid);
                Assert.That(receiver.NeedsPower,Is.True);
                Assert.That(lamp.On,Is.True);
                Assert.That(lamp.CurrentLit,Is.EqualTo(lit));
                Assert.That(lamp.LightBulbContainer.ContainedEntity,Is.EqualTo(bulbs[i]));
                Assert.That(receiverSystem.IsPowered(uid,receiver),Is.EqualTo(lit));
                if(lit)
                {
                    Assert.That(receiver.Provider?.Net,Is.SameAs(SComp<ApcPowerProviderComponent>(apc).Net));
                    Assert.That(receiver.PowerReceived,Is.GreaterThan(0f));
                    Assert.That(receiver.Load,Is.EqualTo(25f).Within(.1f));
                }
                else Assert.That(receiver.PowerReceived,Is.LessThanOrEqualTo(.1f));
            }
        }
        Tile TileAt(Vector2i cell) => maps.GetTileRef(grid,SComp<MapGridComponent>(grid),cell).Tile;
        EntityCoordinates Center(Vector2i cell) => new(grid,new Vector2(cell.X+.5f,cell.Y+.5f));
        Vector2i CellOf(EntityUid uid) => maps.LocalToTile(grid,SComp<MapGridComponent>(grid),SComp<TransformComponent>(uid).Coordinates);
        async Task<NativeRepair> OpenServiceFloor(Vector2i cell,Vector2i stand,EntityUid original,string cableProto,string coilProto)
        {
            NativeRepair repair = null!;
            await Server.WaitAssertion(() =>
            {
                Assert.That(SEntMan.Deleted(original),Is.False);
                Assert.That(SComp<TransformComponent>(original).Anchored,Is.True);
                Assert.That(SComp<TransformComponent>(original).Coordinates,Is.EqualTo(Center(cell)));
                var originalTile=TileAt(cell);
                var largeWood = isTexas && cell == lvCell;
                var floorItemProto = largeWood ? "FloorTileItemWoodLarge" : "FloorTileItemWood";
                Assert.That(originalTile.TypeId,Is.EqualTo(tileDefs[largeWood ? "FloorWoodLarge" : "FloorWood"].TileId));
                // The actual existing integration actor has a hand and DoAfter. This controlled
                // disconnected fixture supplies crowbar/cutter, never ordinary player availability.
                var actor=SEntMan.SpawnEntity("InteractionTestMob",Center(stand));
                var crowbar=SEntMan.SpawnEntity("Crowbar",Center(stand));
                var cutter=SEntMan.SpawnEntity("Wirecutter",Center(stand));
                repair=new NativeRepair(actor,crowbar,cutter,original,cell,stand,originalTile,cableProto,coilProto,
                    floorItemProto,OnGrid(cableProto).ToHashSet(),OnGrid(coilProto).ToHashSet(),OnGrid(floorItemProto).ToHashSet());
                Pickup(repair,crowbar);
                InteractOnFloor(repair,crowbar);
            });
            await Pair.RunTicksSync(Pair.SecondsToTicks(4));
            await Server.WaitAssertion(() =>
            {
                // Native Crowbar ToolTileCompatible + TileToolDoAfter must expose real plating.
                Assert.That(TileAt(cell).TypeId,Is.EqualTo(tileDefs["Plating"].TileId));
                Assert.That(OnGrid(cableProto),Is.EquivalentTo(repair.CablesBefore));
                Assert.That(SComp<TransformComponent>(original).Anchored,Is.True);
                repair.FloorItem=OnGrid(repair.FloorItemProto).Except(repair.FloorBefore).Single();
                Assert.That(CellOf(repair.FloorItem),Is.EqualTo(cell));
                Assert.That(SComp<StackComponent>(repair.FloorItem).Count,Is.EqualTo(1));
                Release(repair,repair.Crowbar);
                Pickup(repair,repair.Cutter);
            });
            return repair;
        }
        async Task CutOriginalCable(NativeRepair repair)
        {
            await Server.WaitAssertion(() =>
            {
                Assert.That(TileAt(repair.Cell).TypeId,Is.EqualTo(tileDefs["Plating"].TileId));
                Assert.That(hands.IsHolding(repair.Actor,repair.Cutter),Is.True);
                Assert.That(interaction.InRangeUnobstructed(repair.Actor,repair.Original),Is.True);
                // Normal tool interaction -> CableSystem.OnInteractUsing -> actual DoAfter -> native cut.
                interaction.UserInteraction(repair.Actor,Center(repair.Cell),repair.Original);
            });
            await Pair.RunTicksSync(Pair.SecondsToTicks(4));
            await Server.WaitAssertion(() =>
            {
                Assert.That(SEntMan.Deleted(repair.Original),Is.True,"Native cutting must retire the original cable UID.");
                Assert.That(OnGrid(repair.CableProto),Is.EquivalentTo(repair.CablesBefore.Where(uid=>uid!=repair.Original)));
                repair.Coil=OnGrid(repair.CoilProto).Except(repair.CoilsBefore).Single();
                Assert.That(CellOf(repair.Coil),Is.EqualTo(repair.Cell));
                Assert.That(SComp<StackComponent>(repair.Coil).Count,Is.EqualTo(1));
                Release(repair,repair.Cutter);
            });
        }
        void PlaceDroppedCoil(NativeRepair repair)
        {
            Assert.That(SEntMan.Deleted(repair.Original),Is.True);
            Assert.That(TileAt(repair.Cell).TypeId,Is.EqualTo(tileDefs["Plating"].TileId));
            Assert.That(SEntMan.EntityExists(repair.Coil),Is.True);
            Assert.That(SComp<StackComponent>(repair.Coil).Count,Is.EqualTo(1));
            Pickup(repair,repair.Coil);
            // Actual reachable ground interaction invokes stock CablePlacer and StackSystem.TryUse.
            // Never spawn, anchor, resurrect, or assign power to a replacement cable here.
            InteractOnFloor(repair,repair.Coil);
            repair.Replacement=At(repair.CableProto,repair.Cell.X+.5f,repair.Cell.Y+.5f);
            Assert.That(repair.Replacement,Is.Not.EqualTo(repair.Original));
            Assert.That(SComp<TransformComponent>(repair.Replacement).Anchored,Is.True);
            Assert.That(OnGrid(repair.CableProto),Is.EquivalentTo(repair.CablesBefore.Where(uid=>uid!=repair.Original).Append(repair.Replacement)));
        }
        async Task RestoreOriginalFloor(NativeRepair repair)
        {
            await Server.WaitAssertion(() =>
            {
                Assert.That(SEntMan.Deleted(repair.Coil),Is.True,"Exactly one physical dropped coil was consumed by stock CablePlacer.");
                Assert.That(OnGrid(repair.CoilProto),Is.EquivalentTo(repair.CoilsBefore));
                Assert.That(SEntMan.Deleted(repair.Original),Is.True);
                Assert.That(SEntMan.EntityExists(repair.Replacement),Is.True);
                Assert.That(SComp<StackComponent>(repair.FloorItem).Count,Is.EqualTo(1));
                Pickup(repair,repair.FloorItem);
                // The actual dropped wood tile, not a SetTile call, restores the authored floor.
                InteractOnFloor(repair,repair.FloorItem);
            });
            await Pair.RunTicksSync(Pair.SecondsToTicks(2));
            await Server.WaitAssertion(() =>
            {
                Assert.That(TileAt(repair.Cell),Is.EqualTo(repair.OriginalTile));
                Assert.That(SEntMan.Deleted(repair.FloorItem),Is.True);
                Assert.That(OnGrid(repair.FloorItemProto),Is.EquivalentTo(repair.FloorBefore));
                Assert.That(SEntMan.Deleted(repair.Original),Is.True);
                Assert.That(At(repair.CableProto,repair.Cell.X+.5f,repair.Cell.Y+.5f),Is.EqualTo(repair.Replacement));
                Assert.That(SComp<TransformComponent>(repair.Replacement).Anchored,Is.True);
                TestContext.WriteLine($"{name} true repaired {repair.CableProto} {repair.Cell}: cut {repair.Original}, consumed {repair.Coil}, placed {repair.Replacement}, restored floor with actual item {repair.FloorItem}.");
                // These are explicit temporary tools/actor for this disconnected native fixture only.
                SEntMan.DeleteEntity(repair.Crowbar);
                SEntMan.DeleteEntity(repair.Cutter);
                SEntMan.DeleteEntity(repair.Actor);
            });
        }
        void Pickup(NativeRepair repair,EntityUid item)
        {
            Assert.That(interaction.InRangeUnobstructed(repair.Actor,item),Is.True);
            Assert.That(hands.TryGetActiveItem(repair.Actor,out _),Is.False);
            interaction.UserInteraction(repair.Actor,SComp<TransformComponent>(item).Coordinates,item);
            Assert.That(hands.IsHolding(repair.Actor,item),Is.True);
            Assert.That(hands.TryGetActiveItem(repair.Actor,out var active),Is.True);
            Assert.That(active,Is.EqualTo(item));
        }
        void Release(NativeRepair repair,EntityUid item)
        {
            Assert.That(hands.IsHolding(repair.Actor,item),Is.True);
            Assert.That(hands.TryDrop(repair.Actor,item,Center(repair.Stand)),Is.True);
            Assert.That(hands.IsHolding(repair.Actor,item),Is.False);
        }
        void InteractOnFloor(NativeRepair repair,EntityUid held)
        {
            Assert.That(hands.IsHolding(repair.Actor,held),Is.True);
            var point=Center(repair.Cell);
            var canReach=interaction.InRangeUnobstructed(repair.Actor,point);
            Assert.That(canReach,Is.True,"Do not bypass a wall/furniture or floor reach requirement.");
            interaction.UserInteraction(repair.Actor,point,null);
        }

    }

    private sealed record NativeRepair(EntityUid Actor,EntityUid Crowbar,EntityUid Cutter,EntityUid Original,
        Vector2i Cell,Vector2i Stand,Tile OriginalTile,string CableProto,string CoilProto,string FloorItemProto,
        HashSet<EntityUid> CablesBefore,HashSet<EntityUid> CoilsBefore,HashSet<EntityUid> FloorBefore)
    {
        public EntityUid FloorItem;
        public EntityUid Coil;
        public EntityUid Replacement;
    }
}

// Read-only native event observer for actual per-tick transitions. Never intercepts or changes power.
[RegisterComponent]
public sealed partial class PrivateCabinPowerRampProbeComponent : Component
{
    public List<PowerChangedEvent> Events = [];
}

public sealed partial class PrivateCabinPowerRampProbeSystem : EntitySystem
{
    public override void Initialize()
    {
        SubscribeLocalEvent<PrivateCabinPowerRampProbeComponent,PowerChangedEvent>(OnPowerChanged);
    }
    private void OnPowerChanged(Entity<PrivateCabinPowerRampProbeComponent> probe,ref PowerChangedEvent args)
        => probe.Comp.Events.Add(args);
}
