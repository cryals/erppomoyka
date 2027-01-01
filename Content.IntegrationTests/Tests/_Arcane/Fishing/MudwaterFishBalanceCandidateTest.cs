// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable

using System.IO;
using System.Linq;
using Content.Arcane.Shared.Bitrunning.Prototypes;
using Content.Arcane.Shared.Fishing;
using Content.Goobstation.Shared.Fishing.Components;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server.Cargo.Components;
using Content.Server.Cargo.Systems;
using Content.Shared.EntityTable;
using Content.Shared.EntityTable.EntitySelectors;
using Content.Shared.IdentityManagement;
using Content.Shared.Maps;
using Content.Shared.Popups;
using Content.Shared.Tag;
using Robust.Shared.ContentPack;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.Map.Components;
using Robust.Shared.Serialization.Markdown.Sequence;
using Robust.Shared.Serialization.Markdown.Value;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._Arcane.Fishing;

/// <summary>Verifies the approved fish data and exact single public Mudwater catalog entry.</summary>
public sealed class MudwaterFishBalanceCandidateTest : InteractionTest
{
    private const string MudwaterRoot = "ArcaneBaseMudwaterFish";
    private const string StagedMap = "/Maps/_Arcane/Bitrun/fishing/mudwater-river.yml";

    private sealed record Stage(string Water, string Table, string? MixedTable, string Sector, int Tiles, Vector2i Probe, string[] Fish);

    private static readonly Stage[] Stages =
    [
        new("ArcaneMudwaterSummerBendFishingWater", "ArcaneMudwaterSummerBendFishTable", "ArcaneMudwaterSummerBendMixedCatchTable",
            "fishing-water-sector-mudwater-summer-bend", 83, new Vector2i(18, 15),
            ["ArcaneFishLargemouthBass", "ArcaneFishWhiteCrappie", "ArcaneFishGrassPickerel"]),
        new("ArcaneMudwaterPikeShoalFishingWater", "ArcaneMudwaterPikeShoalFishTable", "ArcaneMudwaterPikeShoalMixedCatchTable",
            "fishing-water-sector-mudwater-pike-shoal", 78, new Vector2i(16, 6),
            ["ArcaneFishPumpkinseed", "ArcaneFishGrassPickerel", "ArcaneFishLargemouthBass",
              "ArcaneFishChainPickerel", "ArcaneFishWhiteCrappie"]),
        new("ArcaneMudwaterCatfishPoolFishingWater", "ArcaneMudwaterClosedFishTable", null,
            "fishing-water-sector-mudwater-catfish-pool-closed", 143, new Vector2i(26, 18), []),
    ];

    private static readonly ProtoId<TagPrototype> FishTag = "Fish";

    private static readonly string[] SpeciesIds =
    [
        "ArcaneFishBlackBullheadCatfish",
        "ArcaneFishBluntnoseMinnow",
        "ArcaneFishBowfin",
        "ArcaneFishChainPickerel",
        "ArcaneFishCommonShiner",
        "ArcaneFishFreshwaterDrum",
        "ArcaneFishLargemouthBass",
        "ArcaneFishPumpkinseed",
        "ArcaneFishSpottedGar",
    ];

    [TestCase("ArcaneFishBlackBullheadCatfish", 0.031f, 175, 2)]
    [TestCase("ArcaneFishBluntnoseMinnow", 0.022f, 100, 1)]
    [TestCase("ArcaneFishBowfin", 0.034f, 200, 2)]
    [TestCase("ArcaneFishChainPickerel", 0.031f, 175, 2)]
    [TestCase("ArcaneFishCommonShiner", 0.022f, 100, 1)]
    [TestCase("ArcaneFishFreshwaterDrum", 0.034f, 200, 2)]
    [TestCase("ArcaneFishLargemouthBass", 0.034f, 200, 2)]
    [TestCase("ArcaneFishPumpkinseed", 0.022f, 100, 1)]
    [TestCase("ArcaneFishSpottedGar", 0.034f, 200, 2)]
    public async Task ResolvedFishAppraisesAndSlicesAsProposed(string species, float difficulty, int price, int quantity)
    {
        var whole = await SpawnTarget(species);
        HashSet<EntityUid> before = [];
        var serverPopup = string.Empty;

        await Server.WaitAssertion(() =>
        {
            var proto = SProtoMan.Index<EntityPrototype>(species);
            Assert.That(proto.Abstract, Is.False);
            Assert.That(proto.Parents, Does.Contain(MudwaterRoot));
            var uid = ToServer(whole);
            Assert.That(Meta(uid).EntityPrototype?.ID, Is.EqualTo(species));
            Assert.That(SEntMan.GetComponent<FishComponent>(uid).FishDifficulty, Is.EqualTo(difficulty).Within(0.000001f));
            Assert.That(SEntMan.GetComponent<StaticPriceComponent>(uid).Price, Is.EqualTo(price));
            Assert.That(SEntMan.System<TagSystem>().HasTag(uid, FishTag), Is.True);

            var pricing = SEntMan.System<PricingSystem>();
            Assert.That(pricing.GetEstimatedPrice(proto), Is.EqualTo(price).Within(0.001));
            Assert.That(pricing.GetPrice(uid), Is.EqualTo(price).Within(0.001));

            // Match the exact server localization and format; no assumptions about en-US decimal separators.
            serverPopup = Loc.GetString("price-gun-pricing-result",
                ("object", Identity.Entity(uid, SEntMan)), ("price", $"{(double) price:F2}"));
            before = FindFillets();
        });

        await Client.WaitPost(() => CEntMan.System<MudwaterPricePopupObserverSystem>().Arm(Player, serverPopup));
        try
        {
            await InteractUsing("AppraisalTool");
            await Pair.RunUntilSynced();
            await Client.WaitAssertion(() =>
                Assert.That(CEntMan.System<MudwaterPricePopupObserverSystem>().Matches, Is.EqualTo(1)));
        }
        finally
        {
            await Client.WaitPost(() => CEntMan.System<MudwaterPricePopupObserverSystem>().Disarm());
        }

        // Real ordinary knife interaction, not direct creation of output or calling the refine event.
        await InteractUsing("KitchenKnife");
        AssertDeleted(whole);
        await Server.WaitAssertion(() =>
        {
            var fillets = FindFillets();
            fillets.ExceptWith(before);
            Assert.That(fillets, Has.Count.EqualTo(quantity));
        });
    }

    [Test]
    public async Task SpeciesAndAllDescendantsAreRestrictedToExactMudwaterSourceTables()
    {
        await Server.WaitAssertion(() =>
        {
            var prototypes = SProtoMan.EnumeratePrototypes<EntityPrototype>().ToArray();
            var candidates = prototypes.Where(p => IsMudwaterDescendant(p.ID)).Select(p => p.ID).ToHashSet(StringComparer.Ordinal);
            Assert.That(candidates, Is.EquivalentTo(SpeciesIds), "unexpected exportable species/alias of the Mudwater base");
            var tables = SEntMan.System<EntityTableSystem>();

            void AssertNoRelease(EntityTableSelector? selector, string source)
            {
                Assert.That(ReferencesStage(selector, new HashSet<string>(StringComparer.Ordinal)), Is.False,
                    $"staged table referenced outside its exact roots: {source}");
                foreach (var (leaf, _) in tables.ListSpawns(selector))
                {
                    Assert.That(candidates.Contains(leaf.Id) || IsMudwaterDescendant(leaf.Id) ||
                        leaf.Id.StartsWith("TestArcaneMudwater", StringComparison.OrdinalIgnoreCase),
                        Is.False, $"staged ID reachable from {source}: {leaf.Id}");
                }
            }

            // Before exempting the original six exact roots plus the two new public mixed
            // roots, validate their full contents. The closed shore stays empty.
            void AssertNoForeignMixed(FishingSpotComponent spot, string source)
            {
                if (spot.MixedCatchTable is not { } key)
                    return;
                Assert.That(Stages.Any(stage => stage.Table == key.Id || stage.MixedTable == key.Id), Is.False,
                    $"Restricted Mudwater root referenced outside its exact water: {source}");
                AssertNoRelease(SProtoMan.Index(key).Table, source);
            }
            foreach (var stage in Stages)
            {
                var water = SProtoMan.Index<EntityPrototype>(stage.Water);
                Assert.That(water.TryComp<FishingSpotComponent>(out var spot, SEntMan.ComponentFactory), Is.True);
                Assert.That(water.TryComp<FishingWaterProfileComponent>(out var profile, SEntMan.ComponentFactory), Is.True);
                Assert.That(profile!.Region.Id, Is.EqualTo("fishing-water-region-mudwater"));
                Assert.That(profile.Sector.Id, Is.EqualTo(stage.Sector));
                // Only the two approved source profiles have modern fishing enabled.
                Assert.That(profile.ExternalCycle, Is.EqualTo(stage.Fish.Length > 0));
                Assert.That(spot!.ZoneWater, Is.EqualTo(stage.Fish.Length > 0));
                var selector = spot.FishList as NestedSelector;
                Assert.That(selector, Is.Not.Null);
                Assert.That(selector!.TableId.Id, Is.EqualTo(stage.Table));
                Assert.That(selector.Conditions, Is.Empty);
                Assert.That(selector.ConditionsForChildren, Is.Empty);
                Assert.That(spot.MixedCatchTable?.Id, Is.EqualTo(stage.MixedTable));
                if (stage.MixedTable != null)
                {
                    var mixed = SProtoMan.Index<EntityTablePrototype>(stage.MixedTable).Table;
                    Assert.That(mixed, Is.TypeOf<GroupSelector>());
                    var mixedGroup = (GroupSelector) mixed;
                    Assert.That(mixedGroup.Children, Has.Count.EqualTo(2));
                    Assert.That(mixedGroup.Children.All(child => child is NestedSelector), Is.True);
                    var children = mixedGroup.Children.Cast<NestedSelector>().ToDictionary(child => child.TableId.Id);
                    Assert.That(children.Keys, Is.EquivalentTo(new[] { stage.Table, "ArcanePublicFishingJunkTable" }));
                    Assert.That(children[stage.Table].Weight, Is.EqualTo(95f));
                    Assert.That(children["ArcanePublicFishingJunkTable"].Weight, Is.EqualTo(5f));
                    Assert.That(tables.ListSpawns(mixed).Select(row => row.Item1.Id),
                        Is.EquivalentTo(stage.Fish.Concat(PublicFishingMixedCatchTableTest.Junk)));
                }

                var table = SProtoMan.Index<EntityTablePrototype>(stage.Table).Table;
                if (stage.Fish.Length == 0)
                {
                    Assert.That(table, Is.TypeOf<AllSelector>());
                    Assert.That(((AllSelector) table).Children, Is.Empty);
                }
                else
                {
                    Assert.That(table, Is.TypeOf<GroupSelector>());
                    var group = (GroupSelector) table;
                    Assert.That(group.Children.Select(child => ((EntSelector) child).Id.Id), Is.EquivalentTo(stage.Fish));
                    Assert.That(group.Conditions, Is.Empty);
                    Assert.That(group.ConditionsForChildren, Is.Empty);
                    foreach (var child in group.Children)
                    {
                        Assert.That(child.Weight, Is.EqualTo(1f));
                        Assert.That(child.Prob, Is.EqualTo(1f));
                        Assert.That(child.Conditions, Is.Empty);
                    }
                }

                var rows = tables.ListSpawns(spot.FishList).ToArray();
                Assert.That(rows.Select(r => r.spawn.Id), Is.EquivalentTo(stage.Fish));
                Assert.That(rows.Any(r => r.spawn.Id == "ArcaneFishSpottedGar"), Is.False);
                foreach (var row in rows)
                    Assert.That(row.Item2, Is.EqualTo(1d / rows.Length).Within(1e-6));
            }

            foreach (var prototype in prototypes)
            {
                if (!Stages.Any(stage => stage.Water == prototype.ID) &&
                    prototype.TryComp<FishingSpotComponent>(out var spot, SEntMan.ComponentFactory))
                {
                    AssertNoRelease(spot.FishList, prototype.ID);
                    AssertNoForeignMixed(spot, prototype.ID);
                }
            }

            foreach (var table in SProtoMan.EnumeratePrototypes<EntityTablePrototype>())
            {
                if (!Stages.Any(stage => stage.Table == table.ID || stage.MixedTable == table.ID))
                    AssertNoRelease(table.Table, table.ID);
            }

            // Never exempt live entities from the normal-world scan.
            var spots = SEntMan.AllEntityQueryEnumerator<FishingSpotComponent>();
            while (spots.MoveNext(out var uid, out var spot))
            {
                AssertNoRelease(spot.FishList, $"live FishingSpot {uid}");
                AssertNoForeignMixed(spot, $"live FishingSpot {uid}");
            }

            var mudwaterDomains = SProtoMan.EnumeratePrototypes<BitrunningVirtualDomainPrototype>()
                .Where(domain => domain.ID.Contains("Mudwater", StringComparison.OrdinalIgnoreCase) ||
                    domain.MapPath.ToString().Contains("mudwater", StringComparison.OrdinalIgnoreCase)).ToArray();
            Assert.That(mudwaterDomains, Has.Length.EqualTo(1));
            var mudwater = mudwaterDomains.Single();
            Assert.That(mudwater.ID, Is.EqualTo("MudwaterRiver"));
            Assert.That(mudwater.MapPath.CanonPath, Is.EqualTo(StagedMap));
            Assert.That(mudwater.IsFishing, Is.True);
            Assert.That(mudwater.Difficulty, Is.EqualTo(Content.Arcane.Shared.Bitrunning.BitrunningDifficulty.Peaceful));
            Assert.That(mudwater.Cost, Is.EqualTo(1));
            Assert.That(mudwater.RequiredScannerTier, Is.EqualTo(1));
            Assert.That(mudwater.ObjectiveTarget, Is.EqualTo(5));
            Assert.That(mudwater.ObjectiveType, Is.EqualTo(Content.Arcane.Shared.Bitrunning.BitrunningObjectiveType.CatchFish));
            Assert.That(mudwater.ServerRewardPoints, Is.EqualTo(1));
            Assert.That(mudwater.BitrunningRewardPoints, Is.EqualTo(60));
            Assert.That(mudwater.FishingEnvironmentProfile?.Id, Is.EqualTo("MudwaterRiver"));
            foreach (var map in SProtoMan.EnumeratePrototypes<GameMapPrototype>())
            {
                Assert.That(string.Equals(map.MapPath.CanonPath, StagedMap, StringComparison.OrdinalIgnoreCase),
                    Is.False, "no station map registration for the staged grid");
            }
        });
    }

    private bool ReferencesStage(EntityTableSelector? selector, HashSet<string> visited)
    {
        // A flattened leaf scan alone cannot see references to the empty closed table.
        if (selector is NestedSelector nested)
        {
            var id = nested.TableId.Id;
            if (Stages.Any(stage => stage.Table == id || stage.MixedTable == id))
                return true;
            return visited.Add(id) && ReferencesStage(SProtoMan.Index(nested.TableId).Table, visited);
        }

        return selector switch
        {
            EntityTableSelectorWithChildrenBase parent => parent.Children.Any(child => ReferencesStage(child, visited)),
            EntSelector leaf => Stages.Any(stage => stage.Water == leaf.Id.Id),
            _ => false,
        };
    }

    [Test]
    public async Task StagedWaterIsPlacedOnlyInTheStagedMap()
    {
        await Server.WaitAssertion(() =>
        {
            var resources = Server.ResolveDependency<IResourceManager>();
            var stagedSeen = false;
            foreach (var path in resources.ContentFindFiles("/Maps").Where(p => p.CanonPath.EndsWith(".yml", StringComparison.OrdinalIgnoreCase)))
            {
                using var reader = new StreamReader(resources.ContentFileRead(path));
                var exact = string.Equals(path.CanonPath, StagedMap, StringComparison.Ordinal);
                stagedSeen |= exact;
                var text = reader.ReadToEnd();
                foreach (var stage in Stages)
                {
                    if (exact)
                        Assert.That(text, Does.Contain($"- proto: {stage.Water}\n"));
                    else
                        Assert.That(text.Contains(stage.Water, StringComparison.Ordinal), Is.False,
                            $"staged water placed in {path}");
                }
            }
            Assert.That(stagedSeen, Is.True);
        });
    }

    [Test]
    public async Task StagedMudwaterLoadsDirectlyWithClosedEastAndDryBridge()
    {
        await Server.WaitAssertion(() =>
        {
            var maps = SEntMan.System<SharedMapSystem>();
            maps.CreateMap(out var mapId);
            try
            {
                var loader = SEntMan.System<MapLoaderSystem>();
                Assert.That(loader.TryLoadGrid(mapId, new ResPath(StagedMap), out var loaded), Is.True);
                var grid = loaded!.Value;
                Assert.That(SEntMan.HasComponent<FishingWaterProfileGridComponent>(grid.Owner), Is.True);
                var waters = SEntMan.System<SharedFishingWaterSystem>();
                var tables = SEntMan.System<EntityTableSystem>();
                var counts = new Dictionary<string, int>(StringComparer.Ordinal);
                var coordinates = new HashSet<Vector2i>();
                var spots = SEntMan.AllEntityQueryEnumerator<FishingSpotComponent, TransformComponent, MetaDataComponent>();
                while (spots.MoveNext(out var uid, out var spot, out var xform, out var metadata))
                {
                    if (xform.GridUid != grid.Owner)
                        continue;

                    var stage = Stages.Single(s => s.Water == metadata.EntityPrototype?.ID);
                    var cell = maps.TileIndicesFor(grid.Owner, grid.Comp, xform.Coordinates);
                    Assert.That(coordinates.Add(cell), Is.True, $"stacked water at {cell}");
                    counts[stage.Water] = counts.GetValueOrDefault(stage.Water) + 1;
                    Assert.That(waters.TryGetWater(grid, cell, out var actual, out var profile), Is.EqualTo(stage.Fish.Length > 0));
                    if (stage.Fish.Length > 0)
                    {
                        Assert.That(actual, Is.EqualTo(uid));
                        Assert.That(profile!.Sector.Id, Is.EqualTo(stage.Sector));
                        Assert.That(profile.ExternalCycle, Is.True);
                    }
                    Assert.That(tables.ListSpawns(spot.FishList).Select(r => r.spawn.Id), Is.EquivalentTo(stage.Fish));
                }

                foreach (var stage in Stages)
                {
                    Assert.That(counts.GetValueOrDefault(stage.Water), Is.EqualTo(stage.Tiles));
                    var anchors = new List<string?>();
                    foreach (var uid in maps.GetAnchoredEntities(grid, stage.Probe))
                        anchors.Add(Meta(uid).EntityPrototype?.ID);
                    Assert.That(anchors, Does.Contain(stage.Water));
                }
                foreach (var dry in new[] { new Vector2i(19, 14), new Vector2i(28, 14) })
                {
                    Assert.That(maps.TryGetTile(grid.Comp, dry, out var tile) && !tile.IsEmpty, Is.True);
                    Assert.That(coordinates.Contains(dry), Is.False);
                    Assert.That(waters.TryGetWater(grid, dry, out _, out _), Is.False);
                }
            }
            finally
            {
                maps.DeleteMap(mapId);
            }
        });
    }

    private bool IsMudwaterDescendant(string id)
    {
        // Abstract parents may not be returned by EnumerateParents; use mappings and handle both YAML forms.
        HashSet<string> visited = new(StringComparer.OrdinalIgnoreCase);
        Queue<string> pending = new();
        pending.Enqueue(id);
        while (pending.TryDequeue(out var current))
        {
            if (string.Equals(current, MudwaterRoot, StringComparison.OrdinalIgnoreCase))
                return !string.Equals(id, MudwaterRoot, StringComparison.OrdinalIgnoreCase);
            if (!visited.Add(current))
                continue;
            if (SProtoMan.TryIndex<EntityPrototype>(current, out var prototype) && prototype.Parents is not null)
            {
                foreach (var idParent in prototype.Parents)
                    pending.Enqueue(idParent);
                continue;
            }

            if (!SProtoMan.TryGetMapping<EntityPrototype>(current, out var mapping) ||
                !mapping.TryGet("parent", out var parents))
                continue;
            if (parents is ValueDataNode parent)
                pending.Enqueue(parent.Value);
            else if (parents is SequenceDataNode sequence)
            {
                foreach (var item in sequence.OfType<ValueDataNode>())
                    pending.Enqueue(item.Value);
            }
        }
        return false;
    }

    private HashSet<EntityUid> FindFillets()
    {
        HashSet<EntityUid> result = [];
        var entities = SEntMan.AllEntityQueryEnumerator<MetaDataComponent>();
        while (entities.MoveNext(out var uid, out var meta))
        {
            if (meta.EntityPrototype?.ID == "FoodMeatFish")
                result.Add(uid);
        }
        return result;
    }
}

public sealed partial class MudwaterPricePopupObserverSystem : EntitySystem
{
    private string? _expected;
    private NetEntity _owner;
    public int Matches { get; private set; }

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<PopupEntityEvent>(message =>
        {
            if (_expected is not null && message.Uid == _owner && message.Message == _expected)
                Matches++;
        });
    }

    public void Arm(NetEntity owner, string expected)
    {
        _owner = owner;
        _expected = expected;
        Matches = 0;
    }

    public void Disarm()
    {
        _expected = null;
        Matches = 0;
    }
}
