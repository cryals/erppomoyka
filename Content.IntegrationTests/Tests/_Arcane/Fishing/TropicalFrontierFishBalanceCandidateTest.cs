#nullable enable

using System.Linq;
using Content.Arcane.Shared.Bitrunning.Prototypes;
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

/// <summary>Tests for the isolated TropicalFrontier-root ordinary fish, without activation or private fixture mounting.</summary>
public sealed class TropicalFrontierFishBalanceCandidateTest : InteractionTest
{
    private const string TropicalFrontierRoot = "ArcaneBaseTropicalFrontierFish";
    private static readonly ProtoId<TagPrototype> FishTag = "Fish";

    private static readonly string[] SpeciesIds =
    [
        "ArcaneFishBandedTilapia",
        "ArcaneFishBulldogFish",
        "ArcaneFishElephantFish",
        "ArcaneFishGiraffeCatfish",
        "ArcaneFishNileTilapia",
        "ArcaneFishPurpleLabeo",
        "ArcaneFishRednoseLabeo",
        "ArcaneFishFlatwhiskeredCatfish",
        "ArcaneFishRipsawCatfish",
        "ArcaneFishSilverCroaker",
        "ArcaneFishSorubimCatfish",
        "ArcaneFishApapa",
        "ArcaneFishBandedAracu",
        "ArcaneFishBicuda",
        "ArcaneFishOrinocoPeacockBass",
        "ArcaneFishGiantSweetlips",
        "ArcaneFishGorgeousSwallowtail",
        "ArcaneFishIndoPacificKingMackerel",
        "ArcaneFishSleekUnicornfish",
        "ArcaneFishSpotfinFlyingfish",
        "ArcaneFishTwoSpotRedSnapper",
        "ArcaneFishYellowstripeScad",
        "ArcaneFishJapaneseAnchovy",
        "ArcaneFishRedPeacockBass",
    ];

    [TestCase("ArcaneFishBandedTilapia", 0.023f, 110, 1)]
    [TestCase("ArcaneFishBulldogFish", 0.023f, 110, 1)]
    [TestCase("ArcaneFishElephantFish", 0.025f, 125, 2)]
    [TestCase("ArcaneFishGiraffeCatfish", 0.034f, 200, 2)]
    [TestCase("ArcaneFishNileTilapia", 0.034f, 200, 2)]
    [TestCase("ArcaneFishPurpleLabeo", 0.031f, 175, 2)]
    [TestCase("ArcaneFishRednoseLabeo", 0.031f, 175, 2)]
    [TestCase("ArcaneFishFlatwhiskeredCatfish", 0.034f, 200, 2)]
    [TestCase("ArcaneFishRipsawCatfish", 0.034f, 200, 2)]
    [TestCase("ArcaneFishSilverCroaker", 0.034f, 200, 2)]
    [TestCase("ArcaneFishSorubimCatfish", 0.034f, 200, 2)]
    [TestCase("ArcaneFishApapa", 0.026f, 135, 2)]
    [TestCase("ArcaneFishBandedAracu", 0.022f, 100, 1)]
    [TestCase("ArcaneFishBicuda", 0.034f, 200, 2)]
    [TestCase("ArcaneFishOrinocoPeacockBass", 0.034f, 200, 2)]
    [TestCase("ArcaneFishGiantSweetlips", 0.034f, 200, 2)]
    [TestCase("ArcaneFishGorgeousSwallowtail", 0.025f, 125, 2)]
    [TestCase("ArcaneFishIndoPacificKingMackerel", 0.034f, 200, 2)]
    [TestCase("ArcaneFishSleekUnicornfish", 0.034f, 200, 2)]
    [TestCase("ArcaneFishSpotfinFlyingfish", 0.022f, 100, 1)]
    [TestCase("ArcaneFishTwoSpotRedSnapper", 0.034f, 200, 2)]
    [TestCase("ArcaneFishYellowstripeScad", 0.022f, 100, 1)]
    [TestCase("ArcaneFishJapaneseAnchovy", 0.022f, 100, 1)]
    [TestCase("ArcaneFishRedPeacockBass", 0.034f, 200, 2)]
    public async Task ResolvedFishAppraisesAndSlicesAsProposed(string species, float difficulty, int price, int quantity)
    {
        var whole = await SpawnTarget(species);
        HashSet<EntityUid> before = [];
        var serverPopup = string.Empty;

        await Server.WaitAssertion(() =>
        {
            var proto = SProtoMan.Index<EntityPrototype>(species);
            Assert.That(proto.Abstract, Is.False);
            Assert.That(proto.Parents, Does.Contain(TropicalFrontierRoot));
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

        await Client.WaitPost(() => CEntMan.System<TropicalFrontierPricePopupObserverSystem>().Arm(Player, serverPopup));
        try
        {
            await InteractUsing("AppraisalTool");
            await Pair.RunUntilSynced();
            await Client.WaitAssertion(() =>
                Assert.That(CEntMan.System<TropicalFrontierPricePopupObserverSystem>().Matches, Is.EqualTo(1)));
        }
        finally
        {
            await Client.WaitPost(() => CEntMan.System<TropicalFrontierPricePopupObserverSystem>().Disarm());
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
    public async Task StagedSpeciesAndAllDescendantsAreAbsentFromCatchSources()
    {
        await Server.WaitAssertion(() =>
        {
            var prototypes = SProtoMan.EnumeratePrototypes<EntityPrototype>().ToArray();
            var candidates = prototypes.Where(p => IsTropicalFrontierDescendant(p.ID)).Select(p => p.ID).ToHashSet(StringComparer.Ordinal);
            Assert.That(candidates, Is.EquivalentTo(SpeciesIds), "unexpected exportable species/alias of the TropicalFrontier base");
            var tables = SEntMan.System<EntityTableSystem>();

            void AssertNoRelease(EntityTableSelector? selector, string source)
            {
                foreach (var (leaf, _) in tables.ListSpawns(selector))
                {
                    Assert.That(candidates.Contains(leaf.Id) || IsTropicalFrontierDescendant(leaf.Id) ||
                        leaf.Id.StartsWith("TestArcaneTropicalFrontier", StringComparison.OrdinalIgnoreCase),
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

            foreach (var domain in SProtoMan.EnumeratePrototypes<BitrunningVirtualDomainPrototype>())
            {
                static string Normalize(string key) =>
                    string.Concat(key.Where(char.IsLetterOrDigit)).ToLowerInvariant();
                foreach (var closed in new[] { "congo", "makumaku", "marron", "amazon", "kaijino", "noomaa" })
                {
                    Assert.That(Normalize(domain.ID).Contains(closed, StringComparison.Ordinal) ||
                        Normalize(domain.MapPath.ToString()).Contains(closed, StringComparison.Ordinal),
                        Is.False, $"no new catalog domain for {closed}");
                }
            }
        });
    }

    [Test]
    public async Task SharedSpeciesKeepTheirExistingIdentityAndArtRoots()
    {
        await Server.WaitAssertion(() =>
        {
            // Existing ordinary shared identities and comparator roots remain global.
            foreach (var (id, parent) in new[]
            {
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
                Assert.That(IsTropicalFrontierDescendant(id), Is.False);
            }

            Assert.That(IsTropicalFrontierDescendant("FishBass"), Is.False);
        });
    }

    private bool IsTropicalFrontierDescendant(string id)
    {
        // Abstract parents may not be returned by EnumerateParents; use mappings and handle both YAML forms.
        HashSet<string> visited = new(StringComparer.OrdinalIgnoreCase);
        Queue<string> pending = new();
        pending.Enqueue(id);
        while (pending.TryDequeue(out var current))
        {
            if (string.Equals(current, TropicalFrontierRoot, StringComparison.OrdinalIgnoreCase))
                return !string.Equals(id, TropicalFrontierRoot, StringComparison.OrdinalIgnoreCase);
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

public sealed partial class TropicalFrontierPricePopupObserverSystem : EntitySystem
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
