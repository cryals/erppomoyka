#nullable enable

using System.Linq;
using Content.Goobstation.Shared.Fishing.Components;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server.Cargo.Components;
using Content.Server.Cargo.Systems;
using Content.Shared.EntityTable;
using Content.Shared.EntityTable.EntitySelectors;
using Content.Shared.IdentityManagement;
using Content.Shared.Popups;
using Content.Shared.Tag;
using Robust.Shared.Serialization.Markdown.Sequence;
using Robust.Shared.Serialization.Markdown.Value;

namespace Content.IntegrationTests.Tests._Arcane.Fishing;

/// <summary>Tests for isolated ordinary fish specimens, without activation or private fixture mounting.</summary>
public sealed class FinalSixOrdinaryFishBalanceCandidateTest : InteractionTest
{
    private const string FinalSixOrdinaryRoot = "ArcaneBaseFinalSixOrdinaryFish";
    private static readonly ProtoId<TagPrototype> FishTag = "Fish";

    private static readonly string[] SpeciesIds =
    [
        "ArcaneFishAfricanBigEyeCatfish",
        "ArcaneFishBurbot",
        "ArcaneFishChinookSalmon",
        "ArcaneFishCrucianCarp",
        "ArcaneFishFloridaGar",
        "ArcaneFishSteelhead",
    ];

    [TestCase("ArcaneFishAfricanBigEyeCatfish", "ArcaneFishWhiteCatfish", 0.031f, 175, 2)]
    [TestCase("ArcaneFishBurbot", "ArcaneFishEuropeanEel", 0.034f, 200, 2)]
    [TestCase("ArcaneFishChinookSalmon", "ArcaneFishCohoSalmon", 0.036f, 245, 2)]
    [TestCase("ArcaneFishCrucianCarp", "ArcaneFishGoldenTench", 0.031f, 175, 2)]
    [TestCase("ArcaneFishFloridaGar", "ArcaneFishSpottedGar", 0.034f, 200, 2)]
    [TestCase("ArcaneFishSteelhead", "ArcaneFishRainbowTrout", 0.031f, 175, 2)]
    public async Task ResolvedFishAppraisesAndSlicesAsProposed(string species, string comparator, float difficulty, int price, int quantity)
    {
        var whole = await SpawnTarget(species);
        HashSet<EntityUid> before = [];
        var serverPopup = string.Empty;
        double candidateCutPrice = 0;
        NetEntity cutTarget = NetEntity.Invalid;
        var cutPopup = string.Empty;

        await Server.WaitAssertion(() =>
        {
            var proto = SProtoMan.Index<EntityPrototype>(species);
            Assert.That(proto.Abstract, Is.False);
            Assert.That(proto.Parents, Does.Contain(FinalSixOrdinaryRoot));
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

        await Client.WaitPost(() => CEntMan.System<FinalSixOrdinaryPricePopupObserverSystem>().Arm(Player, serverPopup));
        try
        {
            await InteractUsing("AppraisalTool");
            await Pair.RunUntilSynced();
            await Client.WaitAssertion(() =>
                Assert.That(CEntMan.System<FinalSixOrdinaryPricePopupObserverSystem>().Matches, Is.EqualTo(1)));
        }
        finally
        {
            await Client.WaitPost(() => CEntMan.System<FinalSixOrdinaryPricePopupObserverSystem>().Disarm());
        }

        // Real ordinary knife interaction, not direct creation of output or calling the refine event.
        await InteractUsing("KitchenKnife");
        AssertDeleted(whole);
        await Server.WaitAssertion(() =>
        {
            var fillets = FindFillets();
            fillets.ExceptWith(before);
            Assert.That(fillets, Has.Count.EqualTo(quantity));
            var pricing = SEntMan.System<PricingSystem>();
            candidateCutPrice = fillets.Sum(uid => pricing.GetPrice(uid));
            Assert.That(candidateCutPrice, Is.GreaterThanOrEqualTo(0));
            var first = fillets.First();
            cutTarget = SEntMan.GetNetEntity(first);
            cutPopup = Loc.GetString("price-gun-pricing-result",
                ("object", Identity.Entity(first, SEntMan)), ("price", $"{pricing.GetPrice(first):F2}"));
        });

        // Appraise one real generated fillet through the same actual client interaction as the whole.
        Target = cutTarget;
        await Pair.RunUntilSynced();
        await Client.WaitPost(() => CEntMan.System<FinalSixOrdinaryPricePopupObserverSystem>().Arm(Player, cutPopup));
        try
        {
            await InteractUsing("AppraisalTool");
            await Pair.RunUntilSynced();
            await Client.WaitAssertion(() =>
                Assert.That(CEntMan.System<FinalSixOrdinaryPricePopupObserverSystem>().Matches, Is.EqualTo(1)));
        }
        finally
        {
            await Client.WaitPost(() => CEntMan.System<FinalSixOrdinaryPricePopupObserverSystem>().Disarm());
        }

        // Real stock comparator, not an estimated source-price conversion or assumed fillet value.
        var stock = await SpawnTarget(comparator);
        await Server.WaitAssertion(() =>
        {
            var uid = ToServer(stock);
            var pricing = SEntMan.System<PricingSystem>();
            Assert.That(pricing.GetPrice(uid), Is.EqualTo(price).Within(0.001));
            Assert.That(SEntMan.GetComponent<FishComponent>(uid).FishDifficulty,
                Is.EqualTo(difficulty).Within(0.000001f));
            before = FindFillets();
        });
        await InteractUsing("KitchenKnife");
        AssertDeleted(stock);
        await Server.WaitAssertion(() =>
        {
            var fillets = FindFillets();
            fillets.ExceptWith(before);
            Assert.That(fillets, Has.Count.EqualTo(quantity));
            var pricing = SEntMan.System<PricingSystem>();
            var comparatorCutPrice = fillets.Sum(uid => pricing.GetPrice(uid));
            Assert.That(comparatorCutPrice, Is.EqualTo(candidateCutPrice).Within(0.001));
        });
    }

    [Test]
    public async Task StagedSpeciesAndAllDescendantsAreAbsentFromCatchSources()
    {
        await Server.WaitAssertion(() =>
        {
            var prototypes = SProtoMan.EnumeratePrototypes<EntityPrototype>().ToArray();
            var candidates = prototypes.Where(p => IsFinalSixOrdinaryDescendant(p.ID)).Select(p => p.ID).ToHashSet(StringComparer.Ordinal);
            Assert.That(candidates, Is.EquivalentTo(SpeciesIds), "unexpected exportable species/alias of the FinalSixOrdinary base");
            var tables = SEntMan.System<EntityTableSystem>();

            void AssertNoRelease(EntityTableSelector? selector, string source)
            {
                foreach (var (leaf, _) in tables.ListSpawns(selector))
                {
                    Assert.That(candidates.Contains(leaf.Id) || IsFinalSixOrdinaryDescendant(leaf.Id) ||
                        leaf.Id.StartsWith("TestArcaneFinalSixOrdinary", StringComparison.OrdinalIgnoreCase),
                        Is.False, $"staged ID reachable from {source}: {leaf.Id}");
                }
            }

            // Cold enumeration, incl. nested and conditional leaves, not stochastic samples.
            foreach (var prototype in prototypes)
            {
                if (prototype.TryComp<FishingSpotComponent>(out var spot, SEntMan.ComponentFactory))
                    AssertNoRelease(spot.FishList, prototype.ID);
            }

            // Also covers inline variant roots referencing standalone entity tables by ID.
            foreach (var table in SProtoMan.EnumeratePrototypes<EntityTablePrototype>())
                AssertNoRelease(table.Table, table.ID);

            // Include the existing live world after map load to cover any already-instantiated override.
            var spots = SEntMan.AllEntityQueryEnumerator<FishingSpotComponent>();
            while (spots.MoveNext(out var uid, out var spot))
                AssertNoRelease(spot.FishList, $"live FishingSpot {uid}");

        });
    }

    [Test]
    public async Task SharedSpeciesKeepTheirExistingIdentityAndArtRoots()
    {
        await Server.WaitAssertion(() =>
        {
            // Existing ordinary identities and comparator roots remain global.
            foreach (var (id, parent) in new[]
            {
                ("ArcaneFishAtlanticSalmon", "ArcaneBaseColdwaterFish"),
                ("ArcaneFishBrownTrout", "ArcaneBaseFalconFish"),
                ("ArcaneFishChannelCatfish", "ArcaneBaseTexasFish"),
                ("ArcaneFishButterflyPeacockBass", "ArcaneBaseEvergladesFish"),
                ("ArcaneFishOscar", "ArcaneBaseEvergladesFish"),
                ("ArcaneFishBlueBream", "ArcaneBaseDniproFish"),
                ("ArcaneFishCommonRoach", "ArcaneBaseTiberFish"),
                ("ArcaneFishTench", "ArcaneBaseLesniFish"),
                ("ArcaneFishBlackBullheadCatfish", "ArcaneBaseMudwaterFish"),
                ("ArcaneFishRainbowTrout", "ArcaneBaseRockyFish"),
                ("ArcaneFishLargemouthBass", "ArcaneBaseMudwaterFish"),
            })
            {
                var fish = SProtoMan.Index<EntityPrototype>(id);
                Assert.That(fish.Parents, Does.Contain(parent));
                Assert.That(IsFinalSixOrdinaryDescendant(id), Is.False);
            }

            foreach (var held in new[] { "ArcaneFishArapaima", "ArcaneFishGildedCatfish",
                "ArcaneFishBiara", "ArcaneFishJacunda", "ArcaneFishRedTailBarracuda",
                "ArcaneFishFlatwhiskeredCatfish", "ArcaneFishPayara", "ArcaneFishRipsawCatfish",
                "ArcaneFishSilverArowana", "ArcaneFishSilverCroaker", "ArcaneFishSorubimCatfish" })
                Assert.That(IsFinalSixOrdinaryDescendant(held), Is.False);
            Assert.That(IsFinalSixOrdinaryDescendant("FishBass"), Is.False);
        });
    }

    private bool IsFinalSixOrdinaryDescendant(string id)
    {
        // Abstract parents may not be returned by EnumerateParents; use mappings and handle both YAML forms.
        HashSet<string> visited = new(StringComparer.OrdinalIgnoreCase);
        Queue<string> pending = new();
        pending.Enqueue(id);
        while (pending.TryDequeue(out var current))
        {
            if (string.Equals(current, FinalSixOrdinaryRoot, StringComparison.OrdinalIgnoreCase))
                return !string.Equals(id, FinalSixOrdinaryRoot, StringComparison.OrdinalIgnoreCase);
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

public sealed partial class FinalSixOrdinaryPricePopupObserverSystem : EntitySystem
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
