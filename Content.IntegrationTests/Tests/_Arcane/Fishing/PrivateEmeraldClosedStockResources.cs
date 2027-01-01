#nullable enable
using System.Linq;
using System.Numerics;
using System.Security.Cryptography;
using Content.Arcane.Server.Fishing;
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

/// <summary>Isolated closed resource declarations and read-only physical roster inspection.
/// Never global TestPrototypes, never a public domain, issuer marker, cast, transfer or receipt.
/// Pair.LoadPrototypes uses explicit Fresh/Destructive local contexts. Actual new map is a separate
/// exact carrier; no map loaded or spawned here. No fixture fill fallback and no gameplay authority.</summary>
internal static class PrivateEmeraldClosedStockResources
{
    public static readonly ResPath Resource = new("/Maps/_Arcane/Bitrun/fishing/emerald-lake-closed-stock-layout-fixture.yml");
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
        ("ArcaneEmeraldLakeDockStagedWater", 70),
        ("ArcaneEmeraldLakeMidlandStagedWater", 104),
        ("ArcaneEmeraldLakeBasinStagedWater", 433),
    ];
    private static readonly string[] LocalIds = [Rack, BaitBox, Rod, "ArcaneEmeraldLakeDockStagedWater",
        "ArcaneEmeraldLakeMidlandStagedWater", "ArcaneEmeraldLakeBasinStagedWater"];

    // Prior exact P2b physical gear, staged closed water, and fitted rod declaration are
    // preserved in this explicitly pair-local string; only two new stock containers follow.
    public const string PrototypeYaml = """
# Shared canonical Octopus #1 and Small Minnows definitions now exist globally once.
# Pair-local fixture retains its distinct closed water and original native stock containers.
# Dormant physical water cells. Every sector is closed until a separately reviewed regional
# authority, named catches, custody and native routes are proven. No catch table or domain.
- type: entity
  parent: FloorWaterEntity
  id: ArcaneEmeraldLakeDockStagedWater
  name: Emerald Lake · Dock of Peace (closed)
  description: Fishing is not available in this sector.
  categories: [ HideSpawnMenu ]
  components:
  - type: FishingWaterProfile
    region: fishing-water-region-emerald
    sector: fishing-water-sector-emerald-dock-closed
    externalCycle: false
    rimColor: '#A2B58B'
  - type: FishingSpot
    zoneWater: false
    fishList: !type:AllSelector
      children: []

- type: entity
  parent: FloorWaterEntity
  id: ArcaneEmeraldLakeMidlandStagedWater
  name: Emerald Lake · Midland Charm (closed)
  description: Fishing is not available in this sector.
  categories: [ HideSpawnMenu ]
  components:
  - type: FishingWaterProfile
    region: fishing-water-region-emerald
    sector: fishing-water-sector-emerald-midland-closed
    externalCycle: false
    rimColor: '#A2B58B'
  - type: FishingSpot
    zoneWater: false
    fishList: !type:AllSelector
      children: []

- type: entity
  parent: FloorWaterEntity
  id: ArcaneEmeraldLakeBasinStagedWater
  name: Emerald Lake · central basin (closed)
  description: Fishing is not available in this sector.
  categories: [ HideSpawnMenu ]
  components:
  - type: FishingWaterProfile
    region: fishing-water-region-emerald
    sector: fishing-water-sector-emerald-basin-closed
    externalCycle: false
    rimColor: '#A2B58B'
  - type: FishingSpot
    zoneWater: false
    fishList: !type:AllSelector
      children: []

- type: entity
  parent: ArcaneFishingRig
  id: TestEmeraldDockPrivateFittedRod
  name: Emerald Dock private fitted rod
  description: A native fitted test rig; no public fishing entitlement.
  categories: [HideSpawnMenu]
  components:
  - type: Sprite
    sprite: _Arcane/Objects/Specific/Fishing/modular_rod_bases.rsi
    layers:
    - state: float_tele_assembled
  - type: Item
    size: Normal
    sprite: _Arcane/Objects/Specific/Fishing/InHand/float_tele.rsi
  - type: ContainerContainer
    containers:
      fishing-body: !type:ContainerSlot
      fishing-reel: !type:ContainerSlot
      fishing-line: !type:ContainerSlot
      fishing-terminal: !type:ContainerSlot
      fishing-float: !type:ContainerSlot
      fishing-accessory: !type:ContainerSlot
      fishing-bait: !type:ContainerSlot
  - type: ContainerFill
    containers:
      fishing-body:
      - ArcaneFishingBodyFloatTele
      fishing-reel:
      - ArcaneFishingTackleReelRearSpin
      fishing-line:
      - ArcaneFishingTackleLineMono018
      fishing-terminal:
      - ArcaneFishingTackleHookOctopus1
      fishing-float:
      - ArcaneFishingTackleFloatPear

# Closed pair-local stock only. No ordinary placement surface, storage lid, BUI, station rack or issuer marker.
- type: entity
  parent: BaseStructure
  id: TestEmeraldClosedStockRack
  name: Emerald closed stock rod rack
  description: Private finite native stock layout. No withdrawal authority.
  categories: [HideSpawnMenu, DoNotMap]
  components:
  - type: InteractionOutline
  - type: Sprite
    sprite: Structures/Furniture/furniture.rsi
    state: rack
    snapCardinals: true
  - type: Fixtures
    fixtures:
      fix1:
        shape:
          !type:PhysShapeAabb
          bounds: "-0.3,-0.3,0.3,0.3"
        density: 140
        mask:
        - TableMask
        layer:
        - TableLayer
  - type: Climbable
  - type: ContainerContainer
    containers:
      emerald-rod-1: !type:ContainerSlot
      emerald-rod-2: !type:ContainerSlot
      emerald-rod-3: !type:ContainerSlot
  - type: ContainerFill
    containers:
      emerald-rod-1:
      - TestEmeraldDockPrivateFittedRod
      emerald-rod-2:
      - TestEmeraldDockPrivateFittedRod
      emerald-rod-3:
      - TestEmeraldDockPrivateFittedRod

- type: entity
  parent: BaseStructure
  id: TestEmeraldClosedStockBaitCrate
  name: Emerald closed bait stock
  description: Private finite native bait stock layout. No withdrawal authority.
  categories: [HideSpawnMenu, DoNotMap]
  components:
  - type: Transform
    noRot: true
  - type: InteractionOutline
  - type: Icon
    sprite: _Arcane/Structures/Storage/Crates/wood.rsi
    state: icon
  - type: Sprite
    sprite: _Arcane/Structures/Storage/Crates/wood.rsi
    noRot: true
    offset: 0, 0.25
    layers:
    - state: base
    - state: closed
  - type: Fixtures
    fixtures:
      fix1:
        shape:
          !type:PhysShapeAabb
          bounds: "-0.4,-0.4,0.4,0.29"
        density: 50
        mask:
        - CrateMask
        layer:
        - MachineLayer
  - type: ContainerContainer
    containers:
      emerald-bait-stock: !type:Container
  - type: ContainerFill
    containers:
      emerald-bait-stock:
      - ArcaneFishingBaitSmallMinnows
      - ArcaneFishingBaitSmallMinnows
      - ArcaneFishingBaitSmallMinnows
      - ArcaneFishingBaitSmallMinnows
      - ArcaneFishingBaitSmallMinnows
      - ArcaneFishingBaitSmallMinnows
      - ArcaneFishingBaitSmallMinnows
      - ArcaneFishingBaitSmallMinnows
      - ArcaneFishingBaitSmallMinnows
      - ArcaneFishingBaitSmallMinnows
      - ArcaneFishingBaitSmallMinnows
      - ArcaneFishingBaitSmallMinnows
""";

    public static async Task LoadFreshPair(TestPair pair)
    {
        Assert.That(pair.Settings.Fresh && pair.Settings.Destructive, Is.True);
        // Both contexts are explicit. Do not mount an old P2b prototype carrier together.
        await pair.Server.WaitAssertion(() => AssertAbsent(pair.Server.ProtoMan));
        await pair.Client.WaitAssertion(() => AssertAbsent(pair.Client.ProtoMan));
        await pair.LoadPrototypes([PrototypeYaml]);
        await pair.Server.WaitAssertion(() => AssertPresent(pair.Server.ProtoMan));
        await pair.Client.WaitAssertion(() => AssertPresent(pair.Client.ProtoMan));
    }

    public static void AssertAbsent(IPrototypeManager manager)
    {
        foreach (var id in LocalIds)
            Assert.That(manager.TryIndex<EntityPrototype>(id, out _), Is.False, id);
        AssertSharedCanonicalGear(manager);
    }

    private static void AssertPresent(IPrototypeManager manager)
    {
        foreach (var id in LocalIds)
            Assert.That(manager.TryIndex<EntityPrototype>(id, out _), Is.True, id);
        AssertSharedCanonicalGear(manager);
    }

    private static void AssertSharedCanonicalGear(IPrototypeManager manager)
    {
        Assert.That(manager.TryIndex<EntityPrototype>("ArcaneFishingTackleHookOctopus1", out var hook), Is.True);
        Assert.That(hook!.Components.ContainsKey("FishingTackle"), Is.True);
        Assert.That(manager.TryIndex<EntityPrototype>(Portion, out var bait), Is.True);
        Assert.That(bait!.Components.ContainsKey("Item"), Is.True);
        Assert.That(bait.Components.ContainsKey("Stack"), Is.False);
        // Existing Inspect verifies exact native mounted part and actual original one-portion entities.
    }

    /// <summary>Caller first freezes separate exact closed map bytes, then verifies them
    /// before native load. A UserData shadow is not the actual resource. This helper never loads a map.</summary>
    public static void AssertMapResource(IResourceManager resources, string expectedSha256)
    {
        Assert.That(resources.UserData.Exists(Resource), Is.False, "Unexpected UserData shadow.");
        Assert.That(expectedSha256.Length, Is.EqualTo(64));
        using var stream = resources.ContentFileRead(Resource);
        Assert.That(Convert.ToHexString(SHA256.HashData(stream)).Equals(expectedSha256,
            StringComparison.OrdinalIgnoreCase), Is.True, "Closed stock fixture resource SHA256.");
    }

    internal sealed record ReadOnlyRoster(EntityUid[] Racks, EntityUid BaitBox,
        EntityUid[] Rods, EntityUid[] Parts, EntityUid[] Portions);

    /// <summary>Read actual native MapInit containers after the exact map loads, before any
    /// actor/claim/authority. No Spawn, insertion, deletion, state changes or fabricated count.
    /// Both rack sides, all 30 distinct mounted parts, 12 actual portions and every closed water
    /// cell are validated; any unowned same-prototype extra anywhere on this map fails.</summary>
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
                Assert.That(ClosedWaters.Any(x => x.Id == prototype.ID), Is.True,
                    "Unexpected or enabled fishing spot on closed stock map.");
                Assert.That(spot.ZoneWater, Is.False);
                Assert.That(spot.MixedCatchTable, Is.Null);
                Assert.That(tables.ListSpawns(spot.FishList).Any(), Is.False);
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
            Assert.That(entities.HasComponent<FishingBaitSlotComponent>(rod), Is.False);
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
        // The entire authored water roster stays closed; no generic fallback or open proof overlay.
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
        return new ReadOnlyRoster(racks, box, rods.ToArray(), parts.ToArray(), portions.ToArray());
    }
}
