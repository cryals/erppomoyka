// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using System.Linq;
using Content.Arcane.Shared.Bitrunning.Components;
using Content.Goobstation.Shared.Fishing.Components;
using Content.Shared.EntityTable;
using Content.Shared.EntityTable.EntitySelectors;
using Content.Shared.Item;
using Robust.Shared.Random;

namespace Content.IntegrationTests.Tests._Arcane.Fishing;

/// <summary>Actual loaded production selectors. This does not start a fishing session or award a catch.</summary>
public sealed class PublicFishingMixedCatchTableTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Dirty = true, NoLoadTestPrototypes = true };
    private const string JunkTable = "ArcanePublicFishingJunkTable";
    internal static readonly string[] Junk =
    ["FoodPacketChocolateTrash", "FoodPacketBoritosTrash", "FoodTinBeansTrash", "Bucket", "ScrapPAI"];

    private static readonly (string Water, string Fish, string Mixed)[] Profiles =
    [
        ("ArcaneLoneStarCoveFishingWater", "ArcaneLoneStarCoveFishTable", "ArcaneLoneStarCoveMixedCatchTable"),
        ("ArcaneLoneStarDamFishingWater", "ArcaneLoneStarDamFishTable", "ArcaneLoneStarDamMixedCatchTable"),
        ("ArcaneMudwaterSummerBendFishingWater", "ArcaneMudwaterSummerBendFishTable", "ArcaneMudwaterSummerBendMixedCatchTable"),
        ("ArcaneMudwaterPikeShoalFishingWater", "ArcaneMudwaterPikeShoalFishTable", "ArcaneMudwaterPikeShoalMixedCatchTable"),
    ];

    [Test]
    public async Task FourPublicWaterProfilesUseOneWeightedOriginalFishOrJunkResult()
    {
        await Server.WaitAssertion(() =>
        {
            var tables = SEntMan.System<EntityTableSystem>();
            var junkRoot = SProtoMan.Index<EntityTablePrototype>(JunkTable).Table;
            Assert.That(junkRoot, Is.TypeOf<GroupSelector>());
            var junk = (GroupSelector) junkRoot;
            Assert.That(junk.Children.Select(child => ((EntSelector) child).Id.Id), Is.EquivalentTo(Junk));
            foreach (var child in junk.Children)
            {
                Assert.That(child.Weight, Is.EqualTo(1f));
                Assert.That(child.Prob, Is.EqualTo(1f));
                Assert.That(child.Conditions, Is.Empty);
            }
            foreach (var id in Junk)
            {
                var proto = SProtoMan.Index<EntityPrototype>(id);
                Assert.That(proto.Abstract, Is.False);
                Assert.That(proto.TryComp<ItemComponent>(out _, SEntMan.ComponentFactory), Is.True);
                Assert.That(proto.TryComp<FishComponent>(out _, SEntMan.ComponentFactory), Is.False);
                Assert.That(proto.TryComp<BitrunningObjectiveCargoComponent>(out _, SEntMan.ComponentFactory), Is.False);
            }
            var random = new RobustRandom();
            random.SetSeed(47301); // Local engineering sample only; never the server RNG or a live reward.
            foreach (var (waterId, fishId, mixedId) in Profiles)
            {
                var water = SProtoMan.Index<EntityPrototype>(waterId);
                Assert.That(water.TryComp<FishingSpotComponent>(out var spot, SEntMan.ComponentFactory), Is.True);
                Assert.That(spot!.ZoneWater, Is.True);
                Assert.That(spot.FishList, Is.TypeOf<NestedSelector>());
                Assert.That(((NestedSelector) spot.FishList).TableId.Id, Is.EqualTo(fishId));
                Assert.That(spot.MixedCatchTable?.Id, Is.EqualTo(mixedId));
                var fish = tables.ListSpawns(spot.FishList).ToDictionary(row => row.Item1.Id, row => row.Item2);
                Assert.That(fish.Count, Is.Positive);
                Assert.That(fish.Keys.Intersect(Junk), Is.Empty);
                foreach (var id in fish.Keys)
                    Assert.That(SProtoMan.Index<EntityPrototype>(id).TryComp<FishComponent>(out _, SEntMan.ComponentFactory), Is.True);
                var root = SProtoMan.Index<EntityTablePrototype>(mixedId).Table;
                Assert.That(root, Is.TypeOf<GroupSelector>());
                var group = (GroupSelector) root;
                Assert.That(group.Children, Has.Count.EqualTo(2));
                Assert.That(group.Children.All(child => child is NestedSelector), Is.True);
                var children = group.Children.Cast<NestedSelector>().ToDictionary(child => child.TableId.Id);
                Assert.That(children.Keys, Is.EquivalentTo(new[] { fishId, JunkTable }));
                Assert.That(children[fishId].Weight, Is.EqualTo(95f));
                Assert.That(children[JunkTable].Weight, Is.EqualTo(5f));
                Assert.That(group.Conditions, Is.Empty);
                Assert.That(group.ConditionsForChildren, Is.Empty);
                foreach (var child in children.Values)
                {
                    Assert.That(child.Prob, Is.EqualTo(1f));
                    Assert.That(child.Conditions, Is.Empty);
                    Assert.That(child.ConditionsForChildren, Is.Empty);
                }
                var actual = tables.ListSpawns(root).ToDictionary(row => row.Item1.Id, row => row.Item2);
                Assert.That(actual.Keys, Is.EquivalentTo(fish.Keys.Concat(Junk)));
                Assert.That(actual.Values.Sum(), Is.EqualTo(1d).Within(1e-6));
                Assert.That(Junk.Sum(id => actual[id]), Is.EqualTo(.05d).Within(1e-6));
                foreach (var id in Junk)
                    Assert.That(actual[id], Is.EqualTo(.01d).Within(1e-6));
                foreach (var (id, ratio) in fish)
                    Assert.That(actual[id], Is.EqualTo(.95d * ratio).Within(1e-6), "Preserve the exact relative fish weights.");

                // A fixed engineering-only stream samples the actual parsed selectors, not a
                // forced result or a mutation to any live FishingSpot. Every draw must have one leaf.
                var seen = new HashSet<string>();
                for (var i = 0; i < 2048; i++)
                {
                    var outcome = tables.GetSpawns(root, random).ToArray();
                    Assert.That(outcome, Has.Length.EqualTo(1));
                    Assert.That(actual.ContainsKey(outcome[0].Id), Is.True);
                    seen.Add(outcome[0].Id);
                }
                Assert.That(seen, Is.EquivalentTo(actual.Keys));
            }
            var closed = SProtoMan.Index<EntityPrototype>("ArcaneMudwaterCatfishPoolFishingWater");
            Assert.That(closed.TryComp<FishingSpotComponent>(out var closedSpot, SEntMan.ComponentFactory), Is.True);
            Assert.That(closedSpot!.ZoneWater, Is.False);
            Assert.That(closedSpot.MixedCatchTable, Is.Null);
            Assert.That(tables.ListSpawns(closedSpot.FishList), Is.Empty);
            // The two pre-existing developer water variants deliberately retain their fish-only parents' old behavior.
            foreach (var (waterId, fishId) in new[]
                     {
                         ("ArcaneDevFloatCoveWater", "ArcaneLoneStarCoveFishTable"),
                         ("ArcaneDevFloatDamWater", "ArcaneLoneStarDamFishTable"),
                     })
            {
                var dev = SProtoMan.Index<EntityPrototype>(waterId);
                Assert.That(dev.TryComp<FishingSpotComponent>(out var spot, SEntMan.ComponentFactory), Is.True);
                Assert.That(spot!.ZoneWater, Is.True);
                Assert.That(spot.MixedCatchTable, Is.Null);
                Assert.That(spot.FishList, Is.TypeOf<NestedSelector>());
                Assert.That(((NestedSelector) spot.FishList).TableId.Id, Is.EqualTo(fishId));
                Assert.That(spot.FishDefaultTimer, Is.EqualTo(20f));
                Assert.That(spot.FishTimerVariety, Is.EqualTo(15f));
            }
            // No other prototype becomes an implicit consumer of these new public roots.
            var mixedIds = Profiles.Select(profile => profile.Mixed).Append(JunkTable).ToHashSet(StringComparer.Ordinal);
            foreach (var proto in SProtoMan.EnumeratePrototypes<EntityPrototype>())
            {
                if (!proto.TryComp<FishingSpotComponent>(out var spot, SEntMan.ComponentFactory) ||
                    spot.MixedCatchTable is not { } selected || !mixedIds.Contains(selected.Id))
                    continue;
                Assert.That(Profiles.Any(profile => profile.Water == proto.ID && profile.Mixed == selected.Id), Is.True,
                    $"Unexpected consumer of a public mixed root: {proto.ID}");
            }
        });
    }
}
