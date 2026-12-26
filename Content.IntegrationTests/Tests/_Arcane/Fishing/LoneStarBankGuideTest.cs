using System.Linq;
using Content.Arcane.Shared.Bitrunning.Prototypes;
using Content.Client.UserInterface.Systems.Guidebook;
using Content.Shared.Verbs;
using Robust.Shared.Map;
using Content.Arcane.Shared.Fishing.Logistics;
using Content.Client.Guidebook;
using Content.Goobstation.Shared.Fishing.Components;
using Content.Shared.EntityTable;
using Content.Shared.EntityTable.EntitySelectors;
using Robust.Shared.ContentPack;
using Content.Client.Guidebook.Controls;
using Content.Shared.Guidebook;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared;
using Robust.Shared.Configuration;

namespace Content.IntegrationTests.Tests._Arcane.Fishing;

public sealed class LoneStarBankGuideTest : GameTest
{
    [Test]
    public async Task SwitchLanguageAndFollowBankPage()
    {
        var coves = new[] { "ArcaneFishGoldenShiner", "ArcaneFishGrassPickerel", "ArcaneFishSpottedBass" };
        var dams = new[] { "ArcaneFishChannelCatfish", "ArcaneFishSmallmouthBuffalo" };
        var either = new[] { "ArcaneFishBlacktailShiner", "ArcaneFishBluegill", "ArcaneFishGreenSunfish",
            "ArcaneFishRedearSunfish", "ArcaneFishWhiteCrappie" };
        var held = new[] { "ArcaneFishGuadalupeBass", "ArcaneFishThreadfinShad", "ArcaneFishWarmouth", "ArcaneFishYellowBass" };
        var active = coves.Concat(dams).Concat(either).ToHashSet(StringComparer.Ordinal);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SProtoMan.TryIndex<BitrunningVirtualDomainPrototype>("MudwaterRiver", out var missouri), Is.True);
            Assert.That(missouri!.IsFishing, Is.True);
            Assert.That(missouri.MapPath.CanonPath, Is.EqualTo("/Maps/_Arcane/Bitrun/fishing/mudwater-river.yml"));
            var cove = ReadWater("ArcaneLoneStarCoveFishingWater", "ArcaneLoneStarCoveFishTable");
            var dam = ReadWater("ArcaneLoneStarDamFishingWater", "ArcaneLoneStarDamFishTable");
            Assert.That(cove, Is.EquivalentTo(coves.Concat(either)));
            Assert.That(dam, Is.EquivalentTo(dams.Concat(either)));
            Assert.That(cove.Except(dam), Is.EquivalentTo(coves));
            Assert.That(dam.Except(cove), Is.EquivalentTo(dams));
            Assert.That(cove.Intersect(dam), Is.EquivalentTo(either));
            Assert.That(cove.Union(dam), Is.EquivalentTo(active));
            Assert.That(cove.Concat(dam).Intersect(held), Is.Empty);

            HashSet<string> ReadWater(string waterId, string tableId)
            {
                var water = SProtoMan.Index<EntityPrototype>(waterId);
                Assert.That(water.TryComp<FishingSpotComponent>(out var spot, SEntMan.ComponentFactory));
                Assert.That(spot!.ZoneWater);
                Assert.That(spot.FishList, Is.TypeOf<NestedSelector>());
                Assert.That(((NestedSelector) spot.FishList).TableId.Id, Is.EqualTo(tableId));
                return SEntMan.System<EntityTableSystem>().ListSpawns(spot.FishList)
                    .Select(entry => entry.Item1.Id).ToHashSet(StringComparer.Ordinal);
            }
        });

        await Client.WaitAssertion(() =>
        {
            var config = Client.ResolveDependency<IConfigurationManager>();
            var prototypes = Client.ResolveDependency<IPrototypeManager>();
            var loc = Client.ResolveDependency<ILocalizationManager>();
            var docs = Client.ResolveDependency<DocumentParsingManager>();
            var resources = Client.ResolveDependency<IResourceManager>();
            var previous = config.GetCVar(CVars.LocCultureName);
            ProtoId<GuideEntryPrototype> parent = "ArcaneFishingBitrun";
            ProtoId<GuideEntryPrototype> child = "ArcaneFishingLoneStarBanks";
            Assert.That(prototypes.Index<GuideEntryPrototype>("Fishing").Children, Does.Contain(parent));
            Assert.That(prototypes.Index(parent).Children, Does.Contain(child));

            // The global Escape guide searches every registered guideEntry, including unparented entries.
            // Non-catalog Arcane fishing guides must be explicitly classified; a card must be a live fish.
            var allowedEntries = active.Select(id => "ArcaneFishingCard" + id["ArcaneFish".Length..]).ToHashSet();
            allowedEntries.UnionWith(["ArcaneFishingLegacyRod", "ArcaneFishingBitrun", "ArcaneFishingLoneStarBanks"]);
            // This one extra non-catalog guide may be public only together with the actual station rack.
            ProtoId<GuideEntryPrototype> rackGuideId = "ArcaneFishingLoadingRack";
            var rackGuide = prototypes.Index(rackGuideId);
            ProtoId<GuideEntryPrototype> fishingRoot = "Fishing";
            Assert.That(prototypes.Index(fishingRoot).Children, Does.Contain(rackGuideId));
            var rackPrototype = prototypes.Index<EntityPrototype>("ArcaneFishingTackleLoadingRack");
            Assert.That(rackPrototype.TryComp<FishingStationRackComponent>(out _, CEntMan.ComponentFactory), Is.True);
            Assert.That(rackPrototype.TryComp<FishingTackleDepotComponent>(out _, CEntMan.ComponentFactory), Is.True);
            Assert.That(rackPrototype.TryComp<FishingRackDisplayComponent>(out _, CEntMan.ComponentFactory), Is.True);
            Assert.That(rackGuide.Text.CanonPath, Is.EqualTo("/ServerInfo/_Arcane/Guidebook/Fishing/LoadingRack.xml"));
            allowedEntries.Add(rackGuideId.Id);
            // The one Missouri non-card guide is public only with its actual production catalog route.
            ProtoId<GuideEntryPrototype> mudwaterGuideId = "ArcaneFishingMudwaterBanks";
            Assert.That(prototypes.Index(parent).Children, Does.Contain(mudwaterGuideId));
            Assert.That(prototypes.Index(mudwaterGuideId).Text.CanonPath,
                Is.EqualTo("/ServerInfo/_Arcane/Guidebook/Fishing/MudwaterBanks.xml"));
            allowedEntries.Add(mudwaterGuideId.Id);
            var publicGuides = prototypes.EnumeratePrototypes<GuideEntryPrototype>().ToArray();
            Assert.That(publicGuides.Where(g => g.ID.StartsWith("ArcaneFishing", StringComparison.Ordinal) ||
                g.Text.CanonPath.StartsWith("/ServerInfo/_Arcane/Guidebook/Fishing/", StringComparison.Ordinal))
                .Select(g => g.ID).Except(allowedEntries), Is.Empty, "Unlisted fishing guide is globally discoverable");

            try
            {
                foreach (var culture in new[] { "en-US", "ru-RU", "en-US" })
                {
                    config.SetCVar(CVars.LocCultureName, culture);
                    Assert.That(Client.ResolveDependency<ILocalizationManager>().DefaultCulture!.Name, Is.EqualTo(culture));
                    var entries = prototypes.EnumeratePrototypes<GuideEntryPrototype>()
                        .ToDictionary(e => new ProtoId<GuideEntryPrototype>(e.ID), e => (GuideEntry) e);
                    using var window = new GuidebookWindow();
                    window.UpdateGuides(entries, [parent], selected: parent);
                    window.HandleClick(parent.Id);
                    Assert.That(window.Selected, Is.EqualTo(parent));
                    var bitrunPage = Descendants(Descendants(window).Single(c => c.Name == "EntryContainer")).ToArray();
                    Assert.That(bitrunPage.OfType<GuidebookError>(), Is.Empty);
                    var bitrunRu = culture == "ru-RU";
                    Assert.That(bitrunPage.OfType<Label>().Select(label => label.Text),
                        Does.Contain(bitrunRu ? "Наживка для оснащённой удочки" : "Bait for the fitted loaner"));
                    var bitrunText = string.Concat(bitrunPage.OfType<RichTextLabel>().SelectMany(label => label.Nodes)
                        .Where(node => node.IsPlainText).Select(node => node.Value.StringValue));
                    Assert.That(bitrunText, Does.Contain(bitrunRu
                        ? "шесть порций хлебной наживки и шесть порций наживки из теста"
                        : "six bread bait portions and six dough bait portions"));
                    Assert.That(bitrunText, Does.Contain(bitrunRu ? "он не пополняется" : "does not refill during the run"));
                    Assert.That(bitrunText, Does.Contain(loc.GetString("fishing-loaner-bait-load")));
                    Assert.That(bitrunText, Does.Contain(loc.GetString("fishing-loaner-bait-unload")));
                    Assert.That(bitrunText, Does.Contain(bitrunRu
                        ? "Каждая действительная поклёвка расходует одну порцию"
                        : "Each valid bite consumes one portion"));
                    Assert.That(bitrunText, Does.Contain(bitrunRu
                        ? "не выдаёт допуск для личных снастей или наживки"
                        : "does not grant personal gear or bait admission"));
                    window.HandleClick("ArcaneFishingLoneStarBanks");
                    Assert.That(window.Selected, Is.EqualTo(child));
                    var article = Descendants(window).Single(c => c.Name == "EntryContainer");
                    var page = Descendants(article).ToArray();
                    Assert.That(page.OfType<GuidebookError>(), Is.Empty);
                    var ru = culture == "ru-RU";

                    // The actual Missouri loaner help must open its own localized article, not Texas gear instructions.
                    var mudwaterRod = CEntMan.SpawnEntity("ArcaneMudwaterLoanerRod", MapCoordinates.Nullspace);
                    var guidebook = CEntMan.System<GuidebookSystem>();
                    var verbs = CEntMan.System<SharedVerbSystem>();
                    ProtoId<GuideEntryPrototype>? requested = null;
                    void OnOpen(List<ProtoId<GuideEntryPrototype>> _, List<ProtoId<GuideEntryPrototype>>? roots,
                        ProtoId<GuideEntryPrototype>? forceRoot, bool includeChildren, ProtoId<GuideEntryPrototype>? selected)
                        => requested = selected;
                    try
                    {
                        guidebook.OnGuidebookOpen += OnOpen;
                        var help = (ExamineVerb) verbs.GetLocalVerbs(mudwaterRod, guidebook.GetGuidebookUser(), typeof(ExamineVerb), force: true)
                            .Single(verb => verb.Text == Loc.GetString("guide-help-verb"));
                        Assert.That(help.ClientExclusive && help.ShowOnExamineTooltip, Is.True);
                        Assert.That(help.Act, Is.Not.Null);
                        help.Act!();
                        Assert.That(requested, Is.EqualTo(mudwaterGuideId));

                        using var mudwaterWindow = new GuidebookWindow();
                        mudwaterWindow.UpdateGuides(entries, [parent], selected: parent);
                        mudwaterWindow.HandleClick(mudwaterGuideId.Id);
                        Assert.That(mudwaterWindow.Selected, Is.EqualTo(mudwaterGuideId));
                        var mudwaterArticle = Descendants(mudwaterWindow).Single(c => c.Name == "EntryContainer");
                        var mudwaterPage = Descendants(mudwaterArticle).ToArray();
                        Assert.That(mudwaterPage.OfType<GuidebookError>(), Is.Empty);
                        Assert.That(mudwaterPage.OfType<Label>().Select(label => label.Text),
                            Does.Contain(ru ? "Река Маддуотер: выбор берега" : "Mudwater River: choosing a bank"));
                        var mudwaterText = string.Concat(mudwaterPage.OfType<RichTextLabel>().SelectMany(label => label.Nodes)
                            .Where(node => node.IsPlainText).Select(node => node.Value.StringValue));
                        Assert.That(mudwaterText, Does.Contain(ru ? "две базовые прокатные удочки" : "Two basic loaner rods"));
                        Assert.That(mudwaterText, Does.Contain(ru ? "отдельная наживка для них не нужна" : "no separate bait is required"));
                        Assert.That(mudwaterText, Does.Contain(ru ? "система ветра, дождя и смены дня и ночи пока не активна" : "regional wind, rain and day/night cycle are not active"));
                        Assert.That(mudwaterText, Does.Not.Contain(ru ? "шесть порций хлебной наживки" : "six bread bait portions"));
                    }
                    finally
                    {
                        guidebook.OnGuidebookOpen -= OnOpen;
                        Client.ResolveDependency<IUserInterfaceManager>().GetUIController<GuidebookUIController>().CloseGuidebook();
                        CEntMan.DeleteEntity(mudwaterRod);
                    }

                    // The station help target must be an actual readable localized article, not a catalog card.
                    using (var rackWindow = new GuidebookWindow())
                    {
                        rackWindow.UpdateGuides(entries, [fishingRoot], selected: fishingRoot);
                        rackWindow.HandleClick(rackGuideId.Id);
                        Assert.That(rackWindow.Selected, Is.EqualTo(rackGuideId));
                        var rackArticle = Descendants(rackWindow).Single(c => c.Name == "EntryContainer");
                        var rackPage = Descendants(rackArticle).ToArray();
                        Assert.That(rackPage.OfType<GuidebookError>(), Is.Empty);
                        Assert.That(rackPage.OfType<Label>().Select(label => label.Text),
                            Does.Contain(ru ? "Хранилище рыболовных снастей" : "Fishing tackle stock"));
                        Assert.That(rackPage.OfType<Label>().Select(label => label.Text),
                            Does.Contain(ru ? "Приготовить наживку из теста" : "Prepare dough bait"));
                        var rackText = string.Concat(rackPage.OfType<RichTextLabel>().SelectMany(label => label.Nodes)
                            .Where(node => node.IsPlainText).Select(node => node.Value.StringValue));
                        Assert.That(rackText, Does.Contain(ru
                            ? "15 единиц муки и 10 единиц воды" : "15 units of flour and 10 units of water"));
                        Assert.That(rackText, Does.Contain(ru
                            ? "Один кусочек расходуется; у ног появляется одна готовая порция наживки"
                            : "One slice is consumed; one prepared bait portion appears at your feet"));
                        Assert.That(rackText, Does.Contain(ru
                            ? "не выдаёт подтверждение допуска в Битран" : "does not grant a Bitrun admission receipt"));
                    }

                    var titles = page.OfType<Label>().Select(label => label.Text).ToArray();
                    Assert.That(titles, Does.Contain(ru ? "Лоун Стар: выбор берега" : "Lone Star: choosing a bank"));
                    foreach (var title in ru
                                 ? new[] { "Только в заводи", "Только у дамбы", "У обоих берегов" }
                                 : new[] { "Brushy Cove only", "Earthen Dam only", "Either bank" })
                        Assert.That(titles, Does.Contain(title));

                    var text = string.Concat(page.OfType<RichTextLabel>().SelectMany(label => label.Nodes)
                        .Where(node => node.IsPlainText).Select(node => node.Value.StringValue));
                    var headings = ru
                        ? new[] { "Только в заводи", "Только у дамбы", "У обоих берегов" }
                        : new[] { "Brushy Cove only", "Earthen Dam only", "Either bank" };
                    var groups = new[] { coves, dams, either };
                    using var file = resources.ContentFileReadText(docs.ResolveDocumentPath(prototypes.Index(child).Text));
                    var sections = new Dictionary<string, List<string>>(StringComparer.Ordinal);
                    string? section = null;
                    foreach (var raw in file.ReadToEnd().Split('\n'))
                    {
                        var line = raw.Trim();
                        if (line.StartsWith("## ", StringComparison.Ordinal))
                        {
                            section = line[3..];
                            sections.Add(section, []);
                        }
                        else if (line.StartsWith("- ", StringComparison.Ordinal) && section != null)
                            sections[section].Add(line[2..].ToLowerInvariant());
                    }
                    Assert.That(sections.Keys, Is.EquivalentTo(headings));
                    for (var i = 0; i < headings.Length; i++)
                    {
                        var expected = groups[i].Select(id => loc.GetEntityData(id).Name.ToLowerInvariant()).ToArray();
                        Assert.That(sections[headings[i]], Is.EquivalentTo(expected), headings[i]);
                        foreach (var species in expected)
                            Assert.That(text.ToLowerInvariant(), Does.Contain(species), culture);
                    }

                    foreach (var id in held)
                    {
                        var name = loc.GetString("ent-" + id);
                        Assert.That(name, Is.Not.Empty);
                        Assert.That(name, Is.Not.EqualTo("ent-" + id));
                        Assert.That(text.ToLowerInvariant(), Does.Not.Contain(name.ToLowerInvariant()), id);
                        Assert.That(publicGuides.Any(g => string.Equals(loc.GetString(g.Name), name,
                            StringComparison.OrdinalIgnoreCase)), Is.False, $"An article would expose {id} in global search");
                    }

                }
            }
            finally
            {
                config.SetCVar(CVars.LocCultureName, previous);
            }
        });
    }

    private static IEnumerable<Control> Descendants(Control root)
    {
        foreach (var child in root.Children)
        {
            yield return child;
            foreach (var descendant in Descendants(child))
                yield return descendant;
        }
    }
}
