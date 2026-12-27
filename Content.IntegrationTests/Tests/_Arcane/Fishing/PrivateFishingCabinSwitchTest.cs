#nullable enable
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared.Light.Components;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._Arcane.Fishing;

/// <summary>Connected isolated map gate for real authored controls. Placement at reachable approach cells
/// is setup for the interaction, not proof of walking, domain, custody or successful exit.</summary>
[NonParallelizable]
public sealed class PrivateFishingCabinSwitchTest : InteractionTest
{
    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true, Fresh = true, Destructive = true };

    [TestCase("lone-star-lake",5,18,5,19,12,20,11,20,5,21,6,21,10,21)]
    [TestCase("mudwater-river",7,26,7,25,8,20,7,20,4,24,5,24,4,20)]
    public async Task OriginalThreeLightsHaveTwoIndependentPhysicalWallSwitches(
        string name, int ax, int ay, int aaX, int aaY, int bx, int by, int baX, int baY,
        int lamp1X, int lamp1Y, int lamp2X, int lamp2Y, int lamp3X, int lamp3Y)
    {
        var maps = SEntMan.System<SharedMapSystem>();
        var transform = SEntMan.System<SharedTransformSystem>();
        MapId? isolated = null;
        EntityUid grid = default, first = default, second = default, l1 = default, l2 = default, l3 = default;
        EntityCoordinates saved = default;
        try
        {
            await Server.WaitAssertion(() =>
            {
                saved = SComp<TransformComponent>(SPlayer).Coordinates;
                maps.CreateMap(out var id, runMapInit: true);
                isolated=id;
                Assert.That(SEntMan.System<MapLoaderSystem>().TryLoadGrid(id,
                    new ResPath($"/Maps/_Arcane/Bitrun/fishing/{name}.yml"), out var loaded), Is.True);
                grid = loaded!.Value.Owner;
                first = At("SignalSwitch", ax, ay);
                second = At("SignalSwitch", bx, by);
                l1 = At("Poweredlight",lamp1X,lamp1Y);
                l2 = At("Poweredlight",lamp2X,lamp2Y);
                l3 = At("Poweredlight",lamp3X,lamp3Y);
            });
            await Pair.RunTicksSync(Pair.SecondsToTicks(6));
            await Server.WaitAssertion(() => { Lit(true,true); Activate(first,aaX,aaY); });
            await Pair.RunTicksSync(Pair.SecondsToTicks(1));
            await Server.WaitAssertion(() => { Lit(false,true); Activate(first,aaX,aaY); });
            await Pair.RunTicksSync(Pair.SecondsToTicks(1));
            await Server.WaitAssertion(() => { Lit(true,true); Activate(second,baX,baY); });
            await Pair.RunTicksSync(Pair.SecondsToTicks(1));
            await Server.WaitAssertion(() => { Lit(true,false); Activate(second,baX,baY); });
            await Pair.RunTicksSync(Pair.SecondsToTicks(1));
            await Server.WaitAssertion(() => Lit(true,true));
        }
        finally
        {
            await Server.WaitAssertion(() =>
            {
                if (isolated is not { } id)
                    return;
                transform.SetCoordinates(SPlayer,saved);
                maps.DeleteMap(id);
                Assert.That(maps.TryGetMap(id,out _), Is.False);
            });
        }
        EntityCoordinates Here(int x,int y) => new(grid, new Vector2(x+.5f,y+.5f));
        EntityUid At(string p,int x,int y)
        {
            var list = new List<EntityUid>();
            var query = SEntMan.AllEntityQueryEnumerator<MetaDataComponent, TransformComponent>();
            while (query.MoveNext(out var uid,out var meta,out var tx))
                if (meta.EntityPrototype?.ID == p && tx.GridUid == grid && tx.Coordinates == Here(x,y))
                    list.Add(uid);
            return list.Single();
        }
        void Activate(EntityUid block,int x,int y)
        {
            transform.SetCoordinates(SPlayer, Here(x,y));
            Assert.That(InteractSys.InRangeUnobstructed(SPlayer,block),Is.True);
            Assert.That(InteractSys.InteractionActivate(SPlayer,block),Is.True);
        }
        void Lit(bool firstRoom,bool secondRoom)
        {
            foreach (var (uid,on) in new[] { (l1,firstRoom),(l2,firstRoom),(l3,secondRoom) })
            {
                var lamp = SComp<PoweredLightComponent>(uid);
                Assert.That(lamp.On,Is.EqualTo(on));
                Assert.That(lamp.CurrentLit,Is.EqualTo(on));
            }
        }
    }
}
