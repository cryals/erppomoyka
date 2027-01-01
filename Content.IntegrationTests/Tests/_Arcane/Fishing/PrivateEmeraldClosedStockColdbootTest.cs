#nullable enable
using System.Linq;
using Content.Goobstation.Shared.Fishing.Components;
using Content.Goobstation.Shared.Fishing.Events;
using Content.Shared.Actions.Components;
using Content.Shared.Bed.Components;
using Content.Shared.Bed.Sleep;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Decals;
using Content.Shared.Item;
using Robust.Shared.Containers;
using Robust.Shared.ContentPack;
using Robust.Shared.EntitySerialization;
using Robust.Shared.EntitySerialization.Components;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.Map;
using static Content.IntegrationTests.Tests._Arcane.Fishing.PrivateEmeraldClosedStockResources;

namespace Content.IntegrationTests.Tests._Arcane.Fishing;

/// <summary>One isolated real map-load/MapInit acceptance gate. Pair-local definitions, exact stock
/// original identities, and closed map only. No avatar, Quantum domain, reward, lease, pickup,
/// cast, custom authority, or test code that spawns/fills an item. Not a public region.</summary>
[NonParallelizable]
public sealed class PrivateEmeraldClosedStockColdbootTest : GameTest
{
    public override PoolSettings PoolSettings => new()
    {
        Connected = false, Dirty = true, Fresh = true, Destructive = true,
        Map = PoolManager.TestMap,
    };

    private const string ExactSourceSha256 = "6f6cb2d1f82268c3ff77da732c72740f403feb36078af37aa76db1544e7c7ed8";

    // Exact 30 prototype groups / 889 serialized identities from the reviewed header-only derivative.
    // These are the loader's diagnostic YAML UID metadata, not arbitrary assumed runtime entity UIDs.
    private static readonly (string? Id, int[] Uids)[] Authored =
    [
        (null, [1]),
        ("ArcaneEmeraldLakeDockStagedWater",
        [
            30, 31, 47, 48, 49, 66, 67, 68, 69, 86, 87, 88, 89, 90, 91, 92, 109, 110, 111, 112,
            113, 114, 115, 116, 134, 135, 136, 137, 138, 139, 140, 141, 159, 160, 161, 162, 163, 164, 165, 166,
            167, 185, 186, 187, 188, 189, 190, 191, 192, 193, 211, 212, 213, 214, 215, 216, 217, 218, 219, 220,
            238, 239, 240, 241, 242, 243, 244, 245, 246, 247,
        ]),
        ("ArcaneEmeraldLakeMidlandStagedWater",
        [
            2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20, 21,
            22, 23, 24, 25, 26, 27, 28, 32, 33, 34, 35, 36, 37, 38, 39, 40, 41, 42, 51, 52,
            53, 54, 55, 56, 57, 58, 59, 60, 61, 71, 72, 73, 74, 75, 76, 77, 78, 79, 80, 81,
            94, 95, 96, 97, 98, 99, 100, 101, 102, 103, 104, 119, 120, 121, 122, 123, 124, 125, 126, 127,
            128, 129, 144, 145, 146, 147, 148, 149, 150, 151, 152, 153, 154, 170, 171, 172, 173, 174, 175, 176,
            177, 178, 179, 180,
        ]),
        ("ArcaneEmeraldLakeBasinStagedWater",
        [
            29, 43, 44, 45, 46, 50, 62, 63, 64, 65, 70, 82, 83, 84, 85, 93, 105, 106, 107, 108,
            117, 118, 130, 131, 132, 133, 142, 143, 155, 156, 157, 158, 168, 169, 181, 182, 183, 184, 194, 195,
            196, 197, 198, 199, 200, 201, 202, 203, 204, 205, 206, 207, 208, 209, 210, 221, 222, 223, 224, 225,
            226, 227, 228, 229, 230, 231, 232, 233, 234, 235, 236, 237, 248, 249, 250, 251, 252, 253, 254, 255,
            256, 257, 258, 259, 260, 261, 262, 263, 264, 265, 266, 267, 268, 269, 270, 271, 272, 273, 274, 275,
            276, 277, 278, 279, 280, 281, 282, 283, 284, 285, 286, 287, 288, 289, 290, 291, 292, 293, 294, 295,
            296, 297, 298, 299, 300, 301, 302, 303, 304, 305, 306, 307, 308, 309, 310, 311, 312, 313, 314, 315,
            316, 317, 318, 319, 320, 321, 322, 323, 324, 325, 326, 327, 328, 329, 330, 331, 332, 333, 334, 335,
            336, 337, 338, 339, 340, 341, 342, 343, 344, 345, 346, 347, 348, 349, 350, 351, 352, 353, 354, 355,
            356, 357, 358, 359, 360, 361, 362, 363, 364, 365, 366, 367, 368, 369, 370, 371, 372, 373, 374, 375,
            376, 377, 378, 379, 380, 381, 382, 383, 384, 385, 386, 387, 388, 389, 390, 391, 392, 393, 394, 395,
            396, 397, 398, 399, 400, 401, 402, 403, 404, 405, 406, 407, 408, 409, 410, 411, 412, 413, 414, 415,
            416, 417, 418, 419, 420, 421, 422, 423, 424, 425, 426, 427, 428, 429, 430, 431, 432, 433, 434, 435,
            436, 437, 438, 439, 440, 441, 442, 443, 444, 445, 446, 447, 448, 449, 450, 451, 452, 453, 454, 455,
            456, 457, 458, 459, 460, 461, 462, 463, 464, 465, 466, 467, 468, 469, 470, 471, 472, 473, 474, 475,
            476, 477, 478, 479, 480, 481, 482, 483, 484, 485, 486, 487, 488, 489, 490, 491, 492, 493, 494, 495,
            496, 497, 498, 499, 500, 501, 502, 503, 504, 505, 506, 507, 508, 509, 510, 511, 512, 513, 514, 515,
            516, 517, 518, 519, 520, 521, 522, 523, 524, 525, 526, 527, 528, 529, 530, 531, 532, 533, 534, 535,
            536, 537, 538, 539, 540, 541, 542, 543, 544, 545, 546, 547, 548, 549, 550, 551, 552, 553, 554, 555,
            556, 557, 558, 559, 560, 561, 562, 563, 564, 565, 566, 567, 568, 569, 570, 571, 572, 573, 574, 575,
            576, 577, 578, 579, 580, 581, 582, 583, 584, 585, 586, 587, 588, 589, 590, 591, 592, 593, 594, 595,
            596, 597, 598, 599, 600, 601, 602, 603, 604, 605, 606, 607, 608,
        ]),
        ("WallBinaryIndestructible",
        [
            609, 610, 611, 612, 613, 614, 615, 616, 617, 618, 619, 620, 621, 622, 623, 624, 625, 626, 627, 628,
            629, 630, 631, 632, 633, 634, 635, 636, 637, 638, 639, 640, 641, 642, 643, 644, 645, 646, 647, 648,
            649, 650, 651, 652, 653, 654, 655, 656, 657, 658, 659, 660, 661, 662, 663, 664, 665, 666, 667, 668,
            669, 670, 671, 672, 673, 674, 675, 676, 677, 678, 679, 680, 681, 682, 683, 684, 685, 686, 687, 688,
            689, 690, 691, 692, 693, 694, 695, 696, 697, 698, 699, 700, 701, 702, 703, 704, 705, 706, 707, 708,
            709, 710, 711, 712, 713, 714, 715, 716, 717, 718, 719, 720, 721, 722, 723, 724, 725, 726, 727, 728,
            729, 730, 731, 732, 733, 734, 735, 736, 737, 738, 739, 740, 741, 742,
        ]),
        ("WallWood",
        [
            743, 744, 745, 746, 747, 748, 749, 750, 751, 752, 753, 754, 755, 756, 757, 758, 759, 760, 761, 762,
            763, 764, 765, 766, 767, 768, 769, 770, 771, 772,
        ]),
        ("WoodDoor", [773, 774, 775]),
        ("Window", [776]),
        ("FenceWoodSmallStraight", [777, 778]),
        ("FloraRockSolid", [779, 780, 781, 782, 783]),
        ("FloraTreeStump", [784, 785]),
        ("FloraTreeLarge", [786, 787, 789, 790, 792, 794, 795, 798, 803, 807, 812, 813, 816, 818, 824, 829, 830, 831, 835, 846]),
        ("FloraTree",
        [
            788, 791, 793, 796, 797, 799, 800, 801, 802, 804, 805, 806, 808, 809, 810, 811, 814, 815, 817, 819,
            820, 821, 822, 823, 825, 826, 827, 828, 832, 833, 834, 836, 837, 838, 839, 840, 841, 842, 843, 844,
            845, 847, 848,
        ]),
        ("BitrunningAvatarSpawnMarker", [849]),
        ("BitrunningRewardCacheSpawnMarker", [850]),
        ("BitrunningExitMarker", [851]),
        ("BitrunningObjectiveCacheDeliveryPointMarker", [852, 853]),
        ("TestEmeraldClosedStockRack", [854, 855]),
        ("TableWood", [856, 860]),
        ("ChairWood", [857, 861]),
        ("TestEmeraldClosedStockBaitCrate", [858]),
        ("Bed", [859]),
        ("WoodenBench", [862]),
        ("PoweredSmallLight", [863]),
        ("Poweredlight", [864]),
        ("CableApcExtension", [865, 866, 867, 868, 869, 870, 871, 872, 873, 874, 875, 880, 881]),
        ("APCBasic", [876]),
        ("SubstationWallBasic", [877]),
        ("CableMV", [878, 879, 884, 885, 886, 887, 888, 889]),
        ("SignalSwitch", [882, 883]),
    ];

    [Test]
    public async Task OriginalClosedCabinMapInitCreatesExactSixFittedRodsAndTwelvePortions()
    {
        MapId? isolated = null;
        HashSet<EntityUid> verified = [];
        var maps = SEntMan.System<SharedMapSystem>();
        try
        {
            await LoadFreshPair(Pair);
            await Client.WaitAssertion(() => AssertMapResource(
                Client.ResolveDependency<IResourceManager>(), ExactSourceSha256));
            await Server.WaitAssertion(() =>
            {
                Assert.That(Server.PlayerMan.Sessions, Is.Empty);
                AssertMapResource(Server.ResolveDependency<IResourceManager>(), ExactSourceSha256);
                var map = maps.CreateMap(out var id, runMapInit: true);
                isolated = id;
                Assert.That(maps.IsInitialized(map), Is.True);

                // Same native deserializer/merge and MapInit as TryLoadGrid; unlike that wrapper,
                // retain the actual LoadResult allocation set and the native optional saved UID tags.
                var loader = SEntMan.System<MapLoaderSystem>();
                Assert.That(loader.TryLoadGeneric(Resource, out LoadResult? loaded, new MapLoadOptions
                {
                    MergeMap = id,
                    ExpectedCategory = FileCategory.Grid,
                    DeserializationOptions = new DeserializationOptions { StoreYamlUids = true },
                }), Is.True);
                Assert.That(loaded, Is.Not.Null);
                Assert.That(loaded!.Version, Is.EqualTo(7));
                Assert.That(loaded.Grids, Has.Count.EqualTo(1));
                Assert.That(loaded.Maps, Is.Empty);
                Assert.That(loaded.Orphans, Is.Empty);
                Assert.That(loaded.NullspaceEntities, Is.Empty);
                var grid = loaded.Grids.Single().Owner;
                Assert.That(loaded.Entities, Has.Count.EqualTo(889));
                var byYaml = loaded.Entities.ToDictionary(uid => SComp<YamlUidComponent>(uid).Uid);
                Assert.That(byYaml.Keys, Is.EquivalentTo(Enumerable.Range(1, 889)));
                Assert.That(byYaml[1], Is.EqualTo(grid));
                foreach (var (proto, ids) in Authored)
                foreach (var yamlId in ids)
                {
                    var original = byYaml[yamlId];
                    Assert.That(SEntMan.EntityExists(original) && !SEntMan.IsQueuedForDeletion(original), Is.True, $"original YAML {yamlId}");
                    var metadata = SComp<MetaDataComponent>(original);
                    Assert.That(metadata.EntityPrototype?.ID, Is.EqualTo(proto), $"original YAML {yamlId}");
                    Assert.That(metadata.EntityLifeStage, Is.EqualTo(EntityLifeStage.MapInitialized), $"original YAML {yamlId}");
                    var tx = SComp<TransformComponent>(original);
                    Assert.That(tx.MapUid, Is.EqualTo(map));
                    Assert.That(tx.ParentUid, Is.EqualTo(yamlId == 1 ? map : grid));
                    Assert.That(verified.Add(original), Is.True);
                }

                // Only real native MapInit can populate these previously empty, serialized holders.
                // The shared inspector asserts exact slot/UID/parent and all 607 waters closed.
                var roster = Inspect(SEntMan, map, grid);
                Assert.That(roster.Racks, Is.EqualTo(new[] { byYaml[854], byYaml[855] }));
                Assert.That(roster.BaitBox, Is.EqualTo(byYaml[858]));
                var stock = roster.Rods.Concat(roster.Parts).Concat(roster.Portions).ToArray();
                Assert.That(stock, Has.Length.EqualTo(48));
                foreach (var item in stock)
                {
                    Assert.That(SEntMan.HasComponent<YamlUidComponent>(item), Is.False);
                    Assert.That(SComp<MetaDataComponent>(item).EntityLifeStage, Is.EqualTo(EntityLifeStage.MapInitialized));
                    Assert.That(verified.Add(item), Is.True, "Native stock cannot be a reused serialized entity or duplicate.");
                }

                // The original lights and finite substation also have real native fills. Recognize
                // those separately, not as fishing stock or new authored entities. No loose extra
                // item, arbitrary entity, or alternate fixture can satisfy the exact map inventory.
                var containers = SEntMan.System<SharedContainerSystem>();
                // Every native fitted rod initializes one real ActionStartFishing under its own
                // ActionsContainer. Recognize six exact technical descendants, never a generic
                // action exemption or fishing entitlement. Existing closed gear/water unchanged.
                HashSet<EntityUid> nativeRodActions = [];
                foreach (var rod in roster.Rods)
                {
                    var rodState = SComp<FishingRodComponent>(rod);
                    Assert.That(rodState.ThrowLureActionId.Id, Is.EqualTo("ActionStartFishing"));
                    Assert.That(rodState.ThrowLureActionEntity, Is.Not.Null);
                    Assert.That(rodState.PullLureActionEntity, Is.Null);
                    Assert.That(rodState.FishingLure, Is.Null);
                    var action = rodState.ThrowLureActionEntity!.Value;
                    Assert.That(SEntMan.EntityExists(action) && !SEntMan.IsQueuedForDeletion(action), Is.True);
                    var actionMeta = SComp<MetaDataComponent>(action);
                    Assert.That(actionMeta.EntityPrototype?.ID, Is.EqualTo("ActionStartFishing"));
                    Assert.That(actionMeta.EntityLifeStage, Is.EqualTo(EntityLifeStage.MapInitialized));
                    Assert.That(SEntMan.HasComponent<ItemComponent>(action), Is.False);
                    Assert.That(SEntMan.HasComponent<YamlUidComponent>(action), Is.False);
                    var state = SComp<ActionComponent>(action);
                    Assert.That(state.Container, Is.EqualTo(rod));
                    Assert.That(state.AttachedEntity, Is.EqualTo(rod));
                    Assert.That(SComp<WorldTargetActionComponent>(action).Event, Is.TypeOf<ThrowFishingLureActionEvent>());
                    var actionContainer = SComp<ActionsContainerComponent>(rod).Container;
                    Assert.That(containers.TryGetContainer(rod, ActionsContainerComponent.ContainerId, out var current), Is.True);
                    Assert.That(current, Is.SameAs(actionContainer));
                    Assert.That(actionContainer.ContainedEntities, Is.EquivalentTo(new[] { action }));
                    Assert.That(containers.TryGetContainingContainer(action, out var actual), Is.True);
                    Assert.That(actual, Is.SameAs(actionContainer));
                    var actionTransform = SComp<TransformComponent>(action);
                    Assert.That(actionTransform.ParentUid, Is.EqualTo(rod));
                    Assert.That(actionTransform.MapUid, Is.EqualTo(map));
                    Assert.That(actionTransform.GridUid, Is.EqualTo(grid));
                    Assert.That(nativeRodActions.Add(action), Is.True);
                    Assert.That(verified.Add(action), Is.True);
                }
                Assert.That(nativeRodActions, Has.Count.EqualTo(6));

                EntityUid NativeOrdinaryPart(EntityUid owner, string containerId, string prototype)
                {
                    Assert.That(containers.TryGetContainer(owner, containerId, out var container), Is.True);
                    Assert.That(container!.ContainedEntities, Has.Count.EqualTo(1));
                    var item = container.ContainedEntities.Single();
                    Assert.That(SComp<MetaDataComponent>(item).EntityPrototype?.ID, Is.EqualTo(prototype));
                    Assert.That(SEntMan.HasComponent<ItemComponent>(item), Is.True);
                    Assert.That(SEntMan.HasComponent<YamlUidComponent>(item), Is.False);
                    Assert.That(SComp<TransformComponent>(item).ParentUid, Is.EqualTo(owner));
                    Assert.That(containers.TryGetContainingContainer(item, out var actual), Is.True);
                    Assert.That(actual, Is.SameAs(container));
                    Assert.That(verified.Add(item), Is.True);
                    return item;
                }
                NativeOrdinaryPart(byYaml[863], "light_bulb", "LightBulb");
                NativeOrdinaryPart(byYaml[864], "light_bulb", "LightTube");
                NativeOrdinaryPart(byYaml[877], "board", "WallmountSubstationElectronics");
                NativeOrdinaryPart(byYaml[877], "servo", "MicroServoStockPart");
                var cell = NativeOrdinaryPart(byYaml[877], "powercell", "PowerCellSmall");
                var chemistry = SEntMan.System<SharedSolutionContainerSystem>();
                Assert.That(chemistry.TryGetSolution(cell, "battery", out var solution), Is.True);
                var solutionUid = solution!.Value.Owner;
                Assert.That(SComp<MetaDataComponent>(solutionUid).EntityPrototype?.ID, Is.EqualTo("SolutionRiggable"));
                Assert.That(SEntMan.HasComponent<ItemComponent>(solutionUid), Is.False);
                Assert.That(SEntMan.HasComponent<YamlUidComponent>(solutionUid), Is.False);
                Assert.That(SComp<TransformComponent>(solutionUid).ParentUid, Is.EqualTo(cell));
                Assert.That(containers.TryGetContainingContainer(solutionUid, out var solutionContainer), Is.True);
                Assert.That(solutionContainer!.Owner, Is.EqualTo(cell));
                Assert.That(verified.Add(solutionUid), Is.True);

                // Native engine ChunkEntity is prototyped nullspace PVS data, not an on-map object.
                // The exact MapUid filter already excludes it; no exemption for any on-map entity.
                HashSet<EntityUid> actualOnMap = [];
                var query = SEntMan.AllEntityQueryEnumerator<MetaDataComponent, TransformComponent>();
                while (query.MoveNext(out var uid, out _, out var tx))
                {
                    if (uid == map || tx.MapUid != map)
                        continue;
                    actualOnMap.Add(uid);
                }
                Assert.That(verified, Has.Count.EqualTo(949)); // 889 authored + 48 fishing + 6 native rod actions + 5 original machine parts + 1 solution.
                // V4 native diagnostic measured exactly 56 source decal identities and the Bed's
                // native sleep action outside this original, proven 949. Recognize each only after
                // a one-to-one source and reciprocal runtime association, never by class or count alone.
                HashSet<(string Id, Vector2 Position, string Color, Vector2i Chunk)> remainingSourceDecals =
                [
                    ("Bushb1", new Vector2(7, 12), "#FFFFFFFF", new Vector2i(0, 0)),
                    ("Bushb1", new Vector2(7, 16), "#FFFFFFFF", new Vector2i(0, 0)),
                    ("Bushb1", new Vector2(9, 6), "#FFFFFFFF", new Vector2i(0, 0)),
                    ("Bushb1", new Vector2(10, 5), "#FFFFFFFF", new Vector2i(0, 0)),
                    ("Bushb1", new Vector2(11, 20), "#FFFFFFFF", new Vector2i(0, 0)),
                    ("Bushb1", new Vector2(12, 19), "#FFFFFFFF", new Vector2i(0, 0)),
                    ("Bushb1", new Vector2(12, 31), "#FFFFFFFF", new Vector2i(0, 0)),
                    ("Bushb1", new Vector2(13, 30), "#FFFFFFFF", new Vector2i(0, 0)),
                    ("Bushf1", new Vector2(4, 17), "#FFFFFFFF", new Vector2i(0, 0)),
                    ("Bushf1", new Vector2(6, 17), "#FFFFFFFF", new Vector2i(0, 0)),
                    ("Bushf1", new Vector2(9, 34), "#FFFFFFFF", new Vector2i(0, 1)),
                    ("Bushf1", new Vector2(11, 34), "#FFFFFFFF", new Vector2i(0, 1)),
                    ("Bushf1", new Vector2(13, 34), "#FFFFFFFF", new Vector2i(0, 1)),
                    ("Grassa2", new Vector2(3, 17), "#C6B37AFF", new Vector2i(0, 0)),
                    ("Grassa2", new Vector2(14, 34), "#C6B37AFF", new Vector2i(0, 1)),
                    ("Grassa2", new Vector2(1, 17), "#FFFFFFFF", new Vector2i(0, 0)),
                    ("Grassa2", new Vector2(16, 34), "#FFFFFFFF", new Vector2i(0, 1)),
                    ("Grassd1", new Vector2(7, 9), "#FFFFFFFF", new Vector2i(0, 0)),
                    ("Grassd1", new Vector2(7, 17), "#FFFFFFFF", new Vector2i(0, 0)),
                    ("Grassd1", new Vector2(11, 5), "#FFFFFFFF", new Vector2i(0, 0)),
                    ("Grassd1", new Vector2(11, 21), "#FFFFFFFF", new Vector2i(0, 0)),
                    ("Grassd1", new Vector2(13, 3), "#FFFFFFFF", new Vector2i(0, 0)),
                    ("Grassd1", new Vector2(13, 27), "#FFFFFFFF", new Vector2i(0, 0)),
                    ("Grassd1", new Vector2(15, 29), "#FFFFFFFF", new Vector2i(0, 0)),
                    ("Grassd2", new Vector2(10, 16), "#95A272FF", new Vector2i(0, 0)),
                    ("Grassd2", new Vector2(11, 8), "#95A272FF", new Vector2i(0, 0)),
                    ("Grassd2", new Vector2(11, 14), "#95A272FF", new Vector2i(0, 0)),
                    ("Grassd2", new Vector2(11, 16), "#95A272FF", new Vector2i(0, 0)),
                    ("Grassd2", new Vector2(12, 8), "#95A272FF", new Vector2i(0, 0)),
                    ("Grassd2", new Vector2(12, 14), "#95A272FF", new Vector2i(0, 0)),
                    ("Grassd2", new Vector2(12, 16), "#95A272FF", new Vector2i(0, 0)),
                    ("Grassd2", new Vector2(12, 22), "#95A272FF", new Vector2i(0, 0)),
                    ("Grassd2", new Vector2(12, 23), "#95A272FF", new Vector2i(0, 0)),
                    ("Grassd2", new Vector2(13, 22), "#95A272FF", new Vector2i(0, 0)),
                    ("Grassd2", new Vector2(13, 23), "#95A272FF", new Vector2i(0, 0)),
                    ("Grassd2", new Vector2(13, 26), "#95A272FF", new Vector2i(0, 0)),
                    ("Grassd2", new Vector2(7, 6), "#FFFFFFFF", new Vector2i(0, 0)),
                    ("Grassd2", new Vector2(7, 14), "#FFFFFFFF", new Vector2i(0, 0)),
                    ("Grassd2", new Vector2(8, 5), "#FFFFFFFF", new Vector2i(0, 0)),
                    ("Grassd2", new Vector2(9, 4), "#FFFFFFFF", new Vector2i(0, 0)),
                    ("Grassd2", new Vector2(11, 6), "#FFFFFFFF", new Vector2i(0, 0)),
                    ("Grassd2", new Vector2(12, 21), "#FFFFFFFF", new Vector2i(0, 0)),
                    ("Grassd2", new Vector2(12, 29), "#FFFFFFFF", new Vector2i(0, 0)),
                    ("Grassd2", new Vector2(14, 3), "#FFFFFFFF", new Vector2i(0, 0)),
                    ("Grassd2", new Vector2(15, 2), "#FFFFFFFF", new Vector2i(0, 0)),
                    ("Grassd3", new Vector2(7, 7), "#FFFFFFFF", new Vector2i(0, 0)),
                    ("Grassd3", new Vector2(7, 11), "#FFFFFFFF", new Vector2i(0, 0)),
                    ("Grassd3", new Vector2(10, 4), "#FFFFFFFF", new Vector2i(0, 0)),
                    ("Grassd3", new Vector2(11, 3), "#FFFFFFFF", new Vector2i(0, 0)),
                    ("Grassd3", new Vector2(14, 28), "#FFFFFFFF", new Vector2i(0, 0)),
                    ("WoodTrimThinBox", new Vector2(3, 27), "#A4B18AFF", new Vector2i(0, 0)),
                    ("WoodTrimThinBox", new Vector2(3, 30), "#A4B18AFF", new Vector2i(0, 0)),
                    ("WoodTrimThinBox", new Vector2(7, 30), "#A4B18AFF", new Vector2i(0, 0)),
                    ("WoodTrimThinBox", new Vector2(4, 27), "#C3A06EFF", new Vector2i(0, 0)),
                    ("WoodTrimThinBox", new Vector2(4, 28), "#C3A06EFF", new Vector2i(0, 0)),
                    ("WoodTrimThinBox", new Vector2(5, 27), "#C3A06EFF", new Vector2i(0, 0)),
                ];
                Assert.That(remainingSourceDecals, Has.Count.EqualTo(56));
                HashSet<EntityUid> nativeDecals = [];
                var nativeGridDecals = SComp<DecalGridComponent>(grid).ChunkCollection;
                foreach (var (indices, chunk) in nativeGridDecals.ChunkCollection)
                foreach (var record in chunk)
                {
                    Assert.That(remainingSourceDecals.Remove((record.Id, record.Coordinates,
                        record.Color?.ToHex() ?? "<none>", indices)), Is.True,
                        $"No duplicate or unexpected source decal {record.Id} at {record.Coordinates} in {indices}");
                    Assert.That(record.Angle.Theta, Is.EqualTo(0d));
                    Assert.That(record.ZIndex, Is.Zero);
                    Assert.That(record.Cleanable, Is.False);
                    var decalUid = record.Ent.Owner;
                    Assert.That(SEntMan.EntityExists(decalUid) && !SEntMan.IsQueuedForDeletion(decalUid), Is.True);
                    var decal = SComp<DecalComponent>(decalUid);
                    Assert.That(record.Ent.Comp, Is.SameAs(decal));
                    Assert.That(decal.Data, Is.SameAs(record));
                    Assert.That(decal.Chunk, Is.EqualTo(indices));
                    var decalMeta = SComp<MetaDataComponent>(decalUid);
                    Assert.That(decalMeta.EntityPrototype?.ID, Is.EqualTo("Decal"));
                    Assert.That(decalMeta.EntityLifeStage, Is.EqualTo(EntityLifeStage.MapInitialized));
                    Assert.That(SEntMan.HasComponent<ItemComponent>(decalUid), Is.False);
                    Assert.That(SEntMan.HasComponent<YamlUidComponent>(decalUid), Is.False);
                    Assert.That(containers.TryGetContainingContainer(decalUid, out _), Is.False);
                    var decalTransform = SComp<TransformComponent>(decalUid);
                    Assert.That(decalTransform.ParentUid, Is.EqualTo(grid));
                    Assert.That(decalTransform.MapUid, Is.EqualTo(map));
                    Assert.That(decalTransform.GridUid, Is.EqualTo(grid));
                    Assert.That(decalTransform.Coordinates.Position, Is.EqualTo(record.Coordinates + new Vector2(0.5f)));
                    Assert.That(decalTransform.LocalRotation.Theta, Is.EqualTo(0d));
                    Assert.That(decalTransform.Anchored, Is.True);
                    Assert.That(SEntMan.GetComponents(decalUid).Select(component => component.GetType().Name),
                        Is.EquivalentTo(new[] { "DecalComponent", "MetaDataComponent", "TransformComponent" }));
                    Assert.That(nativeDecals.Add(decalUid), Is.True);
                    Assert.That(actualOnMap.Contains(decalUid), Is.True);
                    Assert.That(verified.Add(decalUid), Is.True);
                }
                Assert.That(remainingSourceDecals, Is.Empty);
                Assert.That(nativeDecals, Has.Count.EqualTo(56));

                // Exact original Bed (serialized UID 859), not a generic action allowance.
                // BedSystem.OnHealMapInit creates and stores the native SleepAction here before any player.
                var bed = byYaml[859];
                Assert.That(SComp<TransformComponent>(bed).Coordinates.Position, Is.EqualTo(new Vector2(7.5f, 34.5f)));
                var sleepPointer = SComp<HealOnBuckleComponent>(bed).SleepAction;
                Assert.That(sleepPointer, Is.Not.Null);
                var sleep = sleepPointer!.Value;
                Assert.That(SEntMan.EntityExists(sleep) && !SEntMan.IsQueuedForDeletion(sleep), Is.True);
                var sleepMeta = SComp<MetaDataComponent>(sleep);
                Assert.That(sleepMeta.EntityPrototype?.ID, Is.EqualTo("ActionSleep"));
                Assert.That(sleepMeta.EntityLifeStage, Is.EqualTo(EntityLifeStage.MapInitialized));
                Assert.That(SEntMan.HasComponent<ItemComponent>(sleep), Is.False);
                Assert.That(SEntMan.HasComponent<YamlUidComponent>(sleep), Is.False);
                var sleepState = SComp<ActionComponent>(sleep);
                Assert.That(sleepState.Container, Is.EqualTo(bed));
                Assert.That(sleepState.AttachedEntity, Is.Null);
                Assert.That(SComp<InstantActionComponent>(sleep).Event, Is.TypeOf<SleepActionEvent>());
                var sleepContainer = SComp<ActionsContainerComponent>(bed).Container;
                Assert.That(containers.TryGetContainer(bed, ActionsContainerComponent.ContainerId, out var currentSleep), Is.True);
                Assert.That(currentSleep, Is.SameAs(sleepContainer));
                Assert.That(sleepContainer.ContainedEntities, Is.EquivalentTo(new[] { sleep }));
                Assert.That(containers.TryGetContainingContainer(sleep, out var actualSleep), Is.True);
                Assert.That(actualSleep, Is.SameAs(sleepContainer));
                var sleepTransform = SComp<TransformComponent>(sleep);
                Assert.That(sleepTransform.ParentUid, Is.EqualTo(bed));
                Assert.That(sleepTransform.MapUid, Is.EqualTo(map));
                Assert.That(sleepTransform.GridUid, Is.EqualTo(grid));
                Assert.That(sleepTransform.Coordinates.Position, Is.EqualTo(Vector2.Zero));
                Assert.That(sleepTransform.LocalRotation.Theta, Is.EqualTo(0d));
                Assert.That(sleepTransform.Anchored, Is.False);
                Assert.That(SEntMan.GetComponents(sleep).Select(component => component.GetType().Name),
                    Is.EquivalentTo(new[] { "ActionComponent", "AppearanceComponent", "InstantActionComponent", "MetaDataComponent", "TransformComponent" }));
                Assert.That(actualOnMap.Contains(sleep), Is.True);
                Assert.That(verified.Add(sleep), Is.True);
                Assert.That(verified, Has.Count.EqualTo(1006)); // original verified 949 + exact 56 source decals + exact Bed action.
                TestContext.Progress.WriteLine($"EmeraldRosterRecognized original=949 exactSourceDecals={nativeDecals.Count} bed={bed} nativeSleepAction={sleep} verified={verified.Count}; no player or fishing authority added.");
                // Read-only mismatch evidence; do not extend verified, permit extra entities or alter the fixture.
                var extras = actualOnMap.Except(verified).OrderBy(uid => uid.Id).ToArray();
                var missing = verified.Except(actualOnMap).OrderBy(uid => uid.Id).ToArray();
                TestContext.Progress.WriteLine($"EmeraldRosterDiagnostic actual={actualOnMap.Count} verified={verified.Count} extras={extras.Length} missing={missing.Length} map={map} grid={grid}");
                if (extras.Length != 0 || missing.Length != 0)
                {
                    foreach (var extra in extras)
                    {
                        var meta = SComp<MetaDataComponent>(extra);
                        var transform = SComp<TransformComponent>(extra);
                        var yamlUid = SEntMan.TryGetComponent<YamlUidComponent>(extra, out var yaml) ? yaml.Uid.ToString() : "<none>";
                        var containerInfo = containers.TryGetContainingContainer(extra, out var holder) ? $"{holder!.Owner}/{holder.ID}" : "<none>";
                        var components = string.Join(",", SEntMan.GetComponents(extra).Select(component => component.GetType().Name).OrderBy(name => name, StringComparer.Ordinal));
                        var position = transform.Coordinates.Position;
                        TestContext.Progress.WriteLine(FormattableString.Invariant($"EmeraldRosterExtra uid={extra} proto={meta.EntityPrototype?.ID ?? "<none>"} parent={transform.ParentUid} map={transform.MapUid} grid={transform.GridUid} localX={position.X:R} localY={position.Y:R} rotationRadians={transform.LocalRotation.Theta:R} anchored={transform.Anchored} life={meta.EntityLifeStage} yaml={yamlUid} item={SEntMan.HasComponent<ItemComponent>(extra)} container={containerInfo} components={components}"));
                        if (SEntMan.TryGetComponent<DecalComponent>(extra, out var decal) && decal.Data is { } data)
                            TestContext.Progress.WriteLine(FormattableString.Invariant($"EmeraldRosterExtraDecal uid={extra} owner={data.Ent.Owner} chunk={decal.Chunk} id={data.Id} x={data.Coordinates.X:R} y={data.Coordinates.Y:R} color={data.Color?.ToHex() ?? "<none>"} angleRadians={data.Angle.Theta:R} z={data.ZIndex} cleanable={data.Cleanable}"));
                    }
                    foreach (var absent in missing)
                        TestContext.Progress.WriteLine($"EmeraldRosterMissing uid={absent}");
                    var records = new List<(int Uid, string Description)>();
                    var gridDecals = SComp<DecalGridComponent>(grid).ChunkCollection;
                    foreach (var (indices, chunk) in gridDecals.ChunkCollection)
                    foreach (var record in chunk)
                        records.Add((record.Ent.Owner.Id, FormattableString.Invariant($"EmeraldRosterGridDecal owner={record.Ent.Owner} chunk={indices} id={record.Id} x={record.Coordinates.X:R} y={record.Coordinates.Y:R} color={record.Color?.ToHex() ?? "<none>"} angleRadians={record.Angle.Theta:R} z={record.ZIndex} cleanable={record.Cleanable}")));
                    TestContext.Progress.WriteLine($"EmeraldRosterGridDecals count={records.Count}");
                    foreach (var (_, description) in records.OrderBy(record => record.Uid).ThenBy(record => record.Description, StringComparer.Ordinal))
                        TestContext.Progress.WriteLine(description);
                }
                Assert.That(actualOnMap, Is.EquivalentTo(verified), "No unrelated extra or missing map entity.");
                Assert.That(Server.PlayerMan.Sessions, Is.Empty);
                TestContext.Progress.WriteLine($"Emerald closed coldboot: authored={loaded.Entities.Count}; rods={string.Join(",", roster.Rods)}; parts={roster.Parts.Length}; portions={roster.Portions.Length}; native rod actions={nativeRodActions.Count}; waters=607; map={map}; grid={grid}; no players");
            });
        }
        finally
        {
            if (isolated is { } id)
            {
                await Server.WaitPost(() => maps.DeleteMap(id));
                await Server.WaitAssertion(() =>
                {
                    Assert.That(maps.MapExists(id), Is.False);
                    foreach (var uid in verified)
                        Assert.That(SEntMan.EntityExists(uid), Is.False, "No verified original remains after deleting the isolated fixture map.");
                });
            }
        }
    }
}
