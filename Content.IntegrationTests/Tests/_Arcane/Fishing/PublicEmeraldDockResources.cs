#nullable enable
using System.Linq;
using System.Numerics;
using System.Security.Cryptography;
using Content.Arcane.Server.Fishing;
using Content.Arcane.Shared.Bitrunning.Prototypes;
using Robust.Shared.Prototypes;
using Content.Arcane.Shared.Fishing;
using Content.Goobstation.Shared.Fishing.Components;
using Content.IntegrationTests.Pair;
using Content.Shared.EntityTable;
using Content.Shared.Item;
using Content.Shared.Placeable;
using Content.Shared.Stacks;
using Content.Shared.Storage.Components;
using Robust.Shared.Containers;
using Robust.Shared.ContentPack;
using Robust.Shared.Map.Components;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._Arcane.Fishing;

// Read-only inspection of the canonical map. No pair-local prototype registration or fixture aliases.
internal static class PublicEmeraldDockResources
{
    public static readonly ResPath Resource = new("/Maps/_Arcane/Bitrun/fishing/emerald-lake.yml");
    public const string Rack = "ArcaneEmeraldLoanerRack";
    public const string BaitBox = "ArcaneEmeraldBaitCrate";
    public const string Rod = "ArcaneEmeraldDockLoanerRig";
    public const string Portion = "ArcaneFishingBaitSmallMinnows";
    public const string BaitContainer = "emerald-bait-stock";
    private static readonly string[] RackSlots = ["emerald-rod-1", "emerald-rod-2", "emerald-rod-3"];
    private static readonly (string Slot, string Id)[] PartSlots =
    [
        ("fishing-body", "ArcaneFishingBodyFloatTele"),
        ("fishing-reel", "ArcaneFishingTackleReelRearSpin"),
        ("fishing-line", "ArcaneFishingTackleLineMono018"),
        ("fishing-terminal", "ArcaneFishingTackleHookOctopus1"),
        ("fishing-float", "ArcaneFishingTackleFloatPear"),
    ];
    private static readonly (string Id, int Count)[] ClosedWaters =
    [
        ("ArcaneEmeraldLakeDockClosedWater", 66),
        ("ArcaneEmeraldLakeMidlandClosedWater", 104),
        ("ArcaneEmeraldLakeBasinClosedWater", 433),
    ];
    public const string ResourceSha = "0cd348d1eaf1808964f00c853a5832d3e0579c599f91e2d51466df98e3ba561c";
    public const string Domain = "EmeraldLake";
    public const string TargetWater = "ArcaneEmeraldDockTargetWater";
    public const string TransitWater = "ArcaneEmeraldDockTransitWater";
    public const string FishTable = "ArcaneEmeraldDockFishTable";
    public const string Cache = "ArcaneEmeraldDockObjectiveCache";
    public static readonly string[] FishIds = ["ArcaneFishBlackCrappie", "ArcaneFishGrassPickerel", "ArcaneFishRedfinPickerel"];
    public static void AssertMapResource(IResourceManager resources)
    {
        Assert.That(resources.UserData.Exists(Resource), Is.False, "Unexpected UserData shadow.");
        using var stream = resources.ContentFileRead(Resource);
        Assert.That(Convert.ToHexString(SHA256.HashData(stream)).Equals(ResourceSha,
            StringComparison.OrdinalIgnoreCase), Is.True, "Canonical public Emerald resource SHA256.");
    }

    internal sealed record ReadOnlyRoster(EntityUid[] Racks, EntityUid BaitBox,
        EntityUid[] Rods, EntityUid[] Parts, EntityUid[] Portions,
        EntityUid[] Targets, EntityUid[] Transits, EntityUid CacheAnchor);

    /// <summary>Inspect actual public native stock and exactly 603 closed cells + two targets +
    /// two post-bite transit cells. Nothing is spawned or altered. Physical bait slot component may
    /// be scoped by E3, but every native bait and accessory slot must be initially empty.</summary>
    public static ReadOnlyRoster Inspect(IEntityManager entities, EntityUid map, EntityUid grid)
    {
        var containers = entities.System<SharedContainerSystem>();
        var waters = entities.System<SharedFishingWaterSystem>();
        var tables = entities.System<EntityTableSystem>();
        Assert.That(entities.GetComponent<TransformComponent>(grid).MapUid, Is.EqualTo(map));
        Assert.That(entities.HasComponent<FishingWaterProfileGridComponent>(grid), Is.True);
        var gridComp = entities.GetComponent<MapGridComponent>(grid);
        var mapSystem = entities.System<SharedMapSystem>();
        var rosterByPrototype = new Dictionary<string, List<EntityUid>>(StringComparer.Ordinal);
        var query = entities.AllEntityQueryEnumerator<MetaDataComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var metadata, out var transform))
        {
            if (transform.MapUid != map || metadata.EntityPrototype is not { } prototype)
                continue;
            if (!rosterByPrototype.TryGetValue(prototype.ID, out var rows))
            {
                rows = [];
                rosterByPrototype.Add(prototype.ID, rows);
            }
            rows.Add(uid);
            if (entities.TryGetComponent<FishingSpotComponent>(uid, out var spot))
            {
                Assert.That(ClosedWaters.Any(x => x.Id == prototype.ID) ||
                    prototype.ID is TargetWater or TransitWater, Is.True,
                    "Unexpected fishing spot on the entire public Emerald map.");
                Assert.That(spot.ZoneWater, Is.EqualTo(prototype.ID is TargetWater or TransitWater));
                if (prototype.ID == TargetWater)
                {
                    Assert.That(spot.MixedCatchTable, Is.EqualTo(new ProtoId<EntityTablePrototype>(FishTable)));
                    Assert.That(tables.ListSpawns(spot.FishList).Select(x => x.spawn.Id), Is.EquivalentTo(FishIds));
                }
                else
                {
                    Assert.That(spot.MixedCatchTable, Is.Null);
                    Assert.That(tables.ListSpawns(spot.FishList).Any(), Is.False);
                }
            }
        }
        List<EntityUid> OnMap(string id) => rosterByPrototype.TryGetValue(id, out var rows) ? rows : [];
        void Actual(EntityUid uid, string id)
        {
            Assert.That(entities.EntityExists(uid) && !entities.IsQueuedForDeletion(uid), Is.True);
            Assert.That(entities.GetComponent<MetaDataComponent>(uid).EntityPrototype?.ID, Is.EqualTo(id));
            var transform = entities.GetComponent<TransformComponent>(uid);
            Assert.That(transform.MapUid, Is.EqualTo(map));
            Assert.That(transform.GridUid, Is.EqualTo(grid));
        }
        EntityUid Holder(string id, Vector2 position)
        {
            var uid = OnMap(id).Single(x => Vector2.DistanceSquared(
                entities.GetComponent<TransformComponent>(x).LocalPosition, position) < .0001f);
            Actual(uid, id);
            var tx = entities.GetComponent<TransformComponent>(uid);
            Assert.That(tx.ParentUid, Is.EqualTo(grid));
            Assert.That(tx.Anchored, Is.True);
            Assert.That(entities.HasComponent<PlaceableSurfaceComponent>(uid), Is.False);
            Assert.That(entities.HasComponent<EntityStorageComponent>(uid), Is.False);
            return uid;
        }
        T Native<T>(EntityUid owner, string id) where T : BaseContainer
        {
            Assert.That(containers.TryGetContainer(owner, id, out var container), Is.True, id);
            Assert.That(container, Is.TypeOf<T>(), id);
            return (T) container!;
        }
        void Contained(EntityUid uid, string id, BaseContainer source)
        {
            Actual(uid, id);
            Assert.That(source.ContainedEntities.Contains(uid), Is.True);
            Assert.That(entities.GetComponent<TransformComponent>(uid).ParentUid, Is.EqualTo(source.Owner));
            Assert.That(containers.TryGetContainingContainer(uid, out var actual), Is.True);
            Assert.That(actual, Is.SameAs(source));
        }
        var racks = new[] { Holder(Rack, new(3.5f, 30.5f)), Holder(Rack, new(7.5f, 30.5f)) };
        var box = Holder(BaitBox, new(3.5f, 27.5f));
        Assert.That(OnMap(Rack), Is.EquivalentTo(racks));
        Assert.That(OnMap(BaitBox), Is.EquivalentTo(new[] { box }));
        HashSet<EntityUid> all = [];
        List<EntityUid> rods = [], parts = [], portions = [];
        foreach (var rack in racks)
        foreach (var slotId in RackSlots)
        {
            var slot = Native<ContainerSlot>(rack, slotId);
            Assert.That(slot.ContainedEntities, Has.Count.EqualTo(1));
            var rod = slot.ContainedEntities.Single();
            Contained(rod, Rod, slot);
            Assert.That(all.Add(rod), Is.True);
            rods.Add(rod);
            Assert.That(entities.HasComponent<FishingRigComponent>(rod), Is.True);
            var rodState = entities.GetComponent<FishingRodComponent>(rod);
            Assert.That(rodState.ExternalCycle && rodState.FishingLure == null, Is.True);
            Assert.That(Native<ContainerSlot>(rod, "fishing-bait").ContainedEntity, Is.Null);
            Assert.That(Native<ContainerSlot>(rod, "fishing-accessory").ContainedEntity, Is.Null);
            foreach (var (partSlot, id) in PartSlots)
            {
                var native = Native<ContainerSlot>(rod, partSlot);
                Assert.That(native.ContainedEntities, Has.Count.EqualTo(1));
                var part = native.ContainedEntities.Single();
                Contained(part, id, native);
                Assert.That(all.Add(part), Is.True);
                Assert.That(entities.HasComponent<ItemComponent>(part), Is.True);
                parts.Add(part);
            }
        }
        var bait = Native<Container>(box, BaitContainer);
        Assert.That(bait.ContainedEntities, Has.Count.EqualTo(12));
        foreach (var portion in bait.ContainedEntities)
        {
            Contained(portion, Portion, bait);
            Assert.That(all.Add(portion), Is.True);
            Assert.That(entities.HasComponent<ItemComponent>(portion), Is.True);
            Assert.That(entities.HasComponent<StackComponent>(portion), Is.False);
            Assert.That(entities.HasComponent<ContainerManagerComponent>(portion), Is.False);
            Assert.That(entities.GetComponent<TransformComponent>(portion).ChildCount, Is.Zero);
            portions.Add(portion);
        }
        // Native ContainerFill can log and leave a failed insertion loose. Don't trust only filled slots.
        Assert.That(rods, Has.Count.EqualTo(6));
        Assert.That(parts, Has.Count.EqualTo(30));
        Assert.That(portions, Has.Count.EqualTo(12));
        Assert.That(all, Has.Count.EqualTo(48));
        Assert.That(OnMap(Rod), Is.EquivalentTo(rods));
        Assert.That(OnMap(Portion), Is.EquivalentTo(portions));
        foreach (var (_, id) in PartSlots)
            Assert.That(OnMap(id), Is.EquivalentTo(parts.Where(uid =>
                entities.GetComponent<MetaDataComponent>(uid).EntityPrototype?.ID == id)));
        // All 603 unchanged water surfaces must remain closed, including the surrounding dock cells.
        foreach (var (id, count) in ClosedWaters)
        {
            Assert.That(OnMap(id), Has.Count.EqualTo(count));
            foreach (var water in OnMap(id))
            {
                Actual(water, id);
                var profile = entities.GetComponent<FishingWaterProfileComponent>(water);
                Assert.That(profile.ExternalCycle, Is.False);
                var tile = mapSystem.LocalToTile(grid, gridComp,
                    entities.GetComponent<TransformComponent>(water).Coordinates);
                Assert.That(waters.TryGetWater((grid, gridComp), tile, out _, out _), Is.False);
            }
        }
        EntityUid ExactWater(string id, Vector2 position)
        {
            var uid = OnMap(id).Single(x => Vector2.DistanceSquared(
                entities.GetComponent<TransformComponent>(x).LocalPosition, position) < .0001f);
            Actual(uid, id);
            var tx = entities.GetComponent<TransformComponent>(uid);
            Assert.That(tx.ParentUid, Is.EqualTo(grid));
            Assert.That(tx.Anchored, Is.True);
            var profile = entities.GetComponent<FishingWaterProfileComponent>(uid);
            Assert.That(profile.ExternalCycle, Is.True);
            Assert.That(entities.HasComponent<PrivateEmeraldE3TargetComponent>(uid), Is.EqualTo(id == TargetWater));
            Assert.That(entities.HasComponent<PrivateEmeraldE3TransitComponent>(uid), Is.EqualTo(id == TransitWater));
            var tile = mapSystem.LocalToTile(grid, gridComp, tx.Coordinates);
            Assert.That(waters.TryGetWater((grid, gridComp), tile, out var actual, out var prototypeProfile), Is.True);
            Assert.That(actual, Is.EqualTo(uid));
            Assert.That(prototypeProfile?.ExternalCycle, Is.True);
            return uid;
        }
        var targets = new[] { ExactWater(TargetWater, new(18.5f, 24.5f)), ExactWater(TargetWater, new(18.5f, 25.5f)) };
        var transits = new[] { ExactWater(TransitWater, new(17.5f, 24.5f)), ExactWater(TransitWater, new(17.5f, 25.5f)) };
        Assert.That(OnMap(TargetWater), Is.EquivalentTo(targets));
        Assert.That(OnMap(TransitWater), Is.EquivalentTo(transits));
        Assert.That(OnMap(Cache), Is.Empty, "No public completion token before real fish.");
        const string anchorId = "BitrunningRewardCacheSpawnMarker";
        var cacheAnchor = OnMap(anchorId).Single();
        Actual(cacheAnchor, anchorId);
        var anchorTx = entities.GetComponent<TransformComponent>(cacheAnchor);
        Assert.That(anchorTx.ParentUid, Is.EqualTo(grid));
        Assert.That(anchorTx.LocalPosition, Is.EqualTo(new Vector2(4.5f, 27.5f)));
        return new ReadOnlyRoster(racks, box, rods.ToArray(), parts.ToArray(), portions.ToArray(), targets, transits, cacheAnchor);
    }

}
