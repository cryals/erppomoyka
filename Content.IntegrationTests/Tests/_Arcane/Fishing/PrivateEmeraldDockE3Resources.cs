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

/// <summary>Conditional E3 private resources. This is a separate pair-local test carrier;
/// E2's original closed map, declarations and read-only helper are untouched. Do not select E3
/// before exact E2 native PASS plus independent review. This helper neither loads a map nor grants
/// authority, selects a fish, mounts bait, or changes any native entity.</summary>
internal static class PrivateEmeraldDockE3Resources
{
    public static readonly ResPath Resource = new("/Maps/_Arcane/Bitrun/fishing/emerald-lake-closed-e3-dock-fixture.yml");
    public const string Rack = "TestEmeraldClosedStockRack";
    public const string BaitBox = "TestEmeraldClosedStockBaitCrate";
    public const string Rod = "TestEmeraldDockPrivateFittedRod";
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
        ("ArcaneEmeraldLakeDockStagedWater", 66),
        ("ArcaneEmeraldLakeMidlandStagedWater", 104),
        ("ArcaneEmeraldLakeBasinStagedWater", 433),
    ];
    public const string ResourceSha = "e5b5f81c9f7eae1809e7ab0ff27963894094b8e888d1d1be8c19dbfffa756e42";
    public const string Domain = "TestEmeraldDockE3FirstCatch";
    public const string TargetWater = "TestEmeraldE3DockTargetWater";
    public const string TransitWater = "TestEmeraldE3DockTransitWater";
    public const string FishTable = "TestEmeraldE3DockFishTable";
    public const string Cache = "TestEmeraldE3PrivateCache";
    private static readonly string[] LocalEntityIds = [TargetWater, TransitWater, Cache];
    public static readonly string[] FishIds = ["ArcaneFishBlackCrappie", "ArcaneFishGrassPickerel", "ArcaneFishRedfinPickerel"];
    private const string ActiveYaml = """
# CONDITIONAL private E3 native fixture, NOT global TestPrototypes or Resources/Prototypes.
# Only load in a Fresh/Destructive pair with exact E3 authority source AND an actual E2 pass.
# Equal 1:1:1 is a test policy, not source probabilities, not a public balance or guaranteed success.
- type: bitrunningVirtualDomain
  id: TestEmeraldDockE3FirstCatch
  name: fishing-domain-emerald-e3-name
  description: fishing-domain-emerald-e3-description
  difficulty: Peaceful
  isFishing: false
  hiddenUntilScanned: false
  cost: 0
  serverRewardPoints: 0
  bitrunningRewardPoints: 0
  randomServerBonusPoints: 0
  randomBitrunningBonusPoints: 0
  mapPath: /Maps/_Arcane/Bitrun/fishing/emerald-lake-closed-e3-dock-fixture.yml
  objectiveType: None
  objectiveTarget: 0
  objectiveTypePool: []
  objectiveTargetByType: {}
  spawnRewardCacheOnObjectiveComplete: false
  autoStopOnObjectiveComplete: false
  allowDiskModifications: false
  allowProfileLoad: false
  deleteAvatarOnDisconnect: false
  isModular: false
  hasSecondaryObjectives: false
  completionLoot: {}

- type: entity
  parent: ArcaneEmeraldLakeDockStagedWater
  id: TestEmeraldE3DockTargetWater
  name: Emerald Lake · Dock of Peace
  description: Fishing water in this lake sector.
  categories: [HideSpawnMenu, DoNotMap]
  components:
  - type: PrivateEmeraldE3Target
  - type: FishingWaterProfile
    region: fishing-water-region-emerald
    sector: fishing-water-sector-emerald-dock
    externalCycle: true
    rimColor: '#A2B58B'
  - type: FishingSpot
    zoneWater: true
    fishList: !type:NestedSelector
      tableId: TestEmeraldE3DockFishTable
    mixedCatchTable: TestEmeraldE3DockFishTable
    fishDefaultTimer: 20.0
    fishTimerVariety: 15.0

- type: entity
  parent: ArcaneEmeraldLakeDockStagedWater
  id: TestEmeraldE3DockTransitWater
  name: Emerald Lake · Dock of Peace
  description: Nearshore water.
  categories: [HideSpawnMenu, DoNotMap]
  components:
  - type: PrivateEmeraldE3Transit
  - type: FishingWaterProfile
    region: fishing-water-region-emerald
    sector: fishing-water-sector-emerald-dock
    externalCycle: true
    rimColor: '#A2B58B'
  - type: FishingSpot
    zoneWater: true
    fishList: !type:AllSelector
      children: []
    fishDefaultTimer: 20.0
    fishTimerVariety: 15.0

- type: entityTable
  id: TestEmeraldE3DockFishTable
  table: !type:GroupSelector
    children:
    - id: ArcaneFishBlackCrappie
      weight: 1
    - id: ArcaneFishGrassPickerel
      weight: 1
    - id: ArcaneFishRedfinPickerel
      weight: 1

# Distinct anchored physical private ledger witness, never eligible for Byteforge, pickup, storage or money.
- type: entity
  id: TestEmeraldE3PrivateCache
  name: Emerald Dock catch cache
  description: A secured catch cache.
  categories: [HideSpawnMenu, DoNotMap]
  components:
  - type: Transform
    anchored: true
  - type: Sprite
    sprite: _Arcane/Structures/Storage/Crates/wood.rsi
    layers:
    - state: base
    - state: closed
  - type: PrivateEmeraldE3Cache
""";

    public static async Task LoadFreshPair(TestPair pair)
    {
        Assert.That(pair.Settings.Fresh && pair.Settings.Destructive, Is.True);
        // Never use the inert overlay and active overlay simultaneously. No TestPrototypes/global discovery.
        await pair.Server.WaitAssertion(() => AssertLocal(pair.Server.ProtoMan, false));
        await pair.Client.WaitAssertion(() => AssertLocal(pair.Client.ProtoMan, false));
        await PrivateEmeraldClosedStockResources.LoadFreshPair(pair);
        await pair.LoadPrototypes([ActiveYaml]);
        await pair.Server.WaitAssertion(() => AssertLocal(pair.Server.ProtoMan, true));
        await pair.Client.WaitAssertion(() => AssertLocal(pair.Client.ProtoMan, true));
    }

    private static void AssertLocal(IPrototypeManager manager, bool expected)
    {
        foreach (var id in LocalEntityIds)
            Assert.That(manager.TryIndex<EntityPrototype>(id, out _), Is.EqualTo(expected), id);
        Assert.That(manager.TryIndex<BitrunningVirtualDomainPrototype>(Domain, out _), Is.EqualTo(expected));
        Assert.That(manager.TryIndex<EntityTablePrototype>(FishTable, out _), Is.EqualTo(expected));
        foreach (var id in FishIds)
            Assert.That(manager.TryIndex<EntityPrototype>(id, out _), Is.True, id);
    }

    public static void AssertMapResource(IResourceManager resources)
    {
        Assert.That(resources.UserData.Exists(Resource), Is.False, "Unexpected UserData shadow.");
        using var stream = resources.ContentFileRead(Resource);
        Assert.That(Convert.ToHexString(SHA256.HashData(stream)).Equals(ResourceSha,
            StringComparison.OrdinalIgnoreCase), Is.True, "Private E3 exact four-cell resource SHA256.");
    }

    internal sealed record ReadOnlyRoster(EntityUid[] Racks, EntityUid BaitBox,
        EntityUid[] Rods, EntityUid[] Parts, EntityUid[] Portions,
        EntityUid[] Targets, EntityUid[] Transits, EntityUid CacheAnchor);

    /// <summary>Inspect actual private native stock and exactly 603 closed cells + two targets +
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
                    "Unexpected fishing spot on the entire private E3 map.");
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
        Assert.That(OnMap(Cache), Is.Empty, "No private completion token before real fish.");
        const string anchorId = "BitrunningRewardCacheSpawnMarker";
        var cacheAnchor = OnMap(anchorId).Single();
        Actual(cacheAnchor, anchorId);
        var anchorTx = entities.GetComponent<TransformComponent>(cacheAnchor);
        Assert.That(anchorTx.ParentUid, Is.EqualTo(grid));
        Assert.That(anchorTx.LocalPosition, Is.EqualTo(new Vector2(4.5f, 27.5f)));
        return new ReadOnlyRoster(racks, box, rods.ToArray(), parts.ToArray(), portions.ToArray(), targets, transits, cacheAnchor);
    }
}
