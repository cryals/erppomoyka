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
    private static void AssertFishingControls(string text, ILocalizationManager loc)
    {
        Assert.That(text, Does.Contain("Ctrl+PageUp"));
        Assert.That(text, Does.Contain("Ctrl+PageDown"));
        Assert.That(text, Does.Contain(loc.GetString("ui-options-function-fishing-pull")));
        Assert.That(text, Does.Contain(loc.GetString("ui-options-function-fishing-release")));
        Assert.That(text, Does.Contain(loc.GetString("ui-options-fishing-mouse-wheel")));
        var ru = loc.DefaultCulture!.Name == "ru-RU";
        Assert.That(text, Does.Contain(loc.GetString("ui-options-function-activate-item-in-hand")));
        Assert.That(text, Does.Contain(loc.GetString("ui-options-interface-volume").TrimEnd(':')));
        Assert.That(text, Does.Contain(ru ? "короткий щелчок" : "a short click"));
        Assert.That(text, Does.Contain(ru ? "не более одного раза в каждом направлении" : "at most once in each direction"));
        Assert.That(text, Does.Contain(ru ? "не автоматическая подсечка" : "not automatic hooking"));
        Assert.That(text, Does.Contain(ru
            ? "другие существующие звуки рыбалки не изменятся"
            : "not the other existing fishing sounds"));
        Assert.That(text, Does.Contain(ru ? "один протяжный сигнал" : "one sustained beep"));
        Assert.That(text, Does.Contain(ru ? "Два коротких сигнала" : "Two short beeps"));
        Assert.That(text, Does.Contain(ru ? "натяжение 24% или меньше" : "24% tension or less"));
        Assert.That(text, Does.Contain(ru ? "натяжении от 36%" : "rearms at 36% tension"));
        Assert.That(text, Does.Contain(ru ? "1,5 секунды" : "1.5-second cooldown"));
        Assert.That(text, Does.Contain(ru ? "При извлечении пассивных предметов" : "does not sound for passive objects"));
        Assert.That(text, Does.Contain(loc.GetString("float-fishing-strike-unbound")));
        Assert.That(text, Does.Contain(ru ? "под кругом" : "below the circle"));
        Assert.That(text, Does.Contain(ru ? "на нескольких строках" : "wraps across lines"));
    }

    private static void AssertPayoutPresentation(string text, ILocalizationManager loc)
    {
        var ru = loc.DefaultCulture!.Name == "ru-RU";
        Assert.That(text, Does.Contain(ru ? "фактически начисленные" : "actually credited"));
        Assert.That(text, Does.Contain(ru ? "ID-карту исходного тела" : "original body's ID card"));
        Assert.That(text, Does.Contain(ru ? "Личные битраннерские очки не начислены" : "No personal NP credited"));
    }

    [Test]
    public async Task SwitchLanguageAndFollowBankPage()
    {
        var coves = new[] { "ArcaneFishGoldenShiner", "ArcaneFishGrassPickerel", "ArcaneFishSpottedBass" };
        var dams = new[] { "ArcaneFishChannelCatfish", "ArcaneFishSmallmouthBuffalo" };
        var either = new[] { "ArcaneFishBlacktailShiner", "ArcaneFishBluegill", "ArcaneFishGreenSunfish",
            "ArcaneFishRedearSunfish", "ArcaneFishWhiteCrappie" };
        var held = new[] { "ArcaneFishGuadalupeBass", "ArcaneFishThreadfinShad", "ArcaneFishWarmouth", "ArcaneFishYellowBass" };
        var active = coves.Concat(dams).Concat(either).ToHashSet(StringComparer.Ordinal);
        var mudSummer = new[] { "ArcaneFishLargemouthBass", "ArcaneFishWhiteCrappie", "ArcaneFishGrassPickerel" };
        var mudPike = new[] { "ArcaneFishPumpkinseed", "ArcaneFishGrassPickerel", "ArcaneFishLargemouthBass",
            "ArcaneFishChainPickerel", "ArcaneFishWhiteCrappie" };
        var mudNew = new[] { "ArcaneFishLargemouthBass", "ArcaneFishChainPickerel", "ArcaneFishPumpkinseed" };
        var mudHeld = new[] { "ArcaneFishBlackBullheadCatfish", "ArcaneFishBluntnoseMinnow", "ArcaneFishBowfin",
            "ArcaneFishCommonShiner", "ArcaneFishFreshwaterDrum", "ArcaneFishSpottedGar" };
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
            Assert.That(ReadWater("ArcaneMudwaterSummerBendFishingWater", "ArcaneMudwaterSummerBendFishTable"), Is.EquivalentTo(mudSummer));
            Assert.That(ReadWater("ArcaneMudwaterPikeShoalFishingWater", "ArcaneMudwaterPikeShoalFishTable"), Is.EquivalentTo(mudPike));
            var closed = SProtoMan.Index<EntityPrototype>("ArcaneMudwaterCatfishPoolFishingWater");
            Assert.That(closed.TryComp<FishingSpotComponent>(out var closedSpot, SEntMan.ComponentFactory));
            Assert.That(closedSpot!.ZoneWater, Is.False);
            Assert.That(SEntMan.System<EntityTableSystem>().ListSpawns(closedSpot.FishList), Is.Empty);
            Assert.That(mudSummer.Concat(mudPike).Distinct().Except(active), Is.EquivalentTo(mudNew));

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
            allowedEntries.UnionWith(mudNew.Select(id => "ArcaneFishingCard" + id["ArcaneFish".Length..]));
            Assert.That(prototypes.Index(mudwaterGuideId).Children.Select(id => id.Id), Is.EquivalentTo(
                mudNew.Select(id => "ArcaneFishingCard" + id["ArcaneFish".Length..])));
            Assert.That(prototypes.Index(child).Children.Select(id => id.Id), Is.EquivalentTo(
                active.Select(id => "ArcaneFishingCard" + id["ArcaneFish".Length..])));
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
                    Assert.That(bitrunText, Does.Contain(bitrunRu ? "две пары рыболовных ботинок" : "two pairs of fishing boots"));
                    Assert.That(bitrunText, Does.Contain(bitrunRu ? "всего 20 предметов" : "20 items in total"));
                    Assert.That(bitrunText, Does.Contain(bitrunRu ? "выносить его на станцию нельзя" : "they cannot be taken back to the station"));
                    AssertFishingControls(bitrunText, loc);
                    AssertPayoutPresentation(bitrunText, loc);
                    Assert.That(bitrunPage.OfType<Label>().Select(label => label.Text),
                        Does.Contain(bitrunRu ? "Посмотреть прогноз рыбалки" : "Check the fishing forecast"));
                    Assert.That(bitrunText, Does.Contain(bitrunRu
                        ? "шесть ближайших погодных интервалов" : "six upcoming weather windows"));
                    Assert.That(bitrunText, Does.Contain(bitrunRu
                        ? "текстовая оценка активности" : "written activity level"));
                    Assert.That(bitrunText, Does.Contain(bitrunRu
                        ? "Текущие назначения находятся в «Настройки → Управление»." : "Your current controls are in Settings → Controls."));
                    Assert.That(bitrunText, Does.Contain(bitrunRu
                        ? "Открытие прогноза не запускает домен" : "Opening a forecast never deploys the domain"));
                    Assert.That(bitrunText, Does.Contain(bitrunRu
                        ? "не раскрывает скрытый водоём и не отменяет условия запуска"
                        : "does not reveal a hidden location or bypass a deployment requirement"));
                    Assert.That(bitrunText, Does.Contain(bitrunRu
                        ? "Будущие погодные интервалы и график относительной активности — устойчивый прогноз, а не вероятность улова"
                        : "Future windows and the relative-activity curve are a stable forecast, not catch probability"));
                    Assert.That(bitrunText, Does.Contain(bitrunRu
                        ? "пик по модели не гарантирует улов" : "a modeled peak does not guarantee a catch"));
                    Assert.That(bitrunText, Does.Contain(bitrunRu
                        ? "единое игровое время UTC" : "one simulated UTC clock"));
                    Assert.That(bitrunText, Does.Contain(bitrunRu
                        ? "прогноз будущего может ошибаться" : "a future forecast can be wrong"));
                    Assert.That(bitrunText, Does.Contain(bitrunRu
                        ? "начинается в 13:00 UTC" : "beginning at 13:00 UTC"));
                    Assert.That(bitrunText, Does.Contain(bitrunRu
                        ? "Лоун Стар и Маддуотер находятся в одном центральном часовом поясе"
                        : "Lone Star and Mudwater are both in Central time"));
                    Assert.That(bitrunText, Does.Contain(bitrunRu
                        ? "Утром поклёвки немного чаще, чем в середине дня, а ночью немного реже"
                        : "Bites are slightly more frequent in the morning than at midday, and slightly less frequent at night"));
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
                        Assert.That(mudwaterText, Does.Contain(ru ? "12 готовых порций хлебной наживки и 12 порций из теста" : "12 prepared bread portions and 12 prepared dough portions"));
                        Assert.That(mudwaterText, Does.Contain(ru ? "при первой настоящей поклёвке она расходуется" : "at the first actual bite the portion is spent"));
                        Assert.That(mudwaterText, Does.Contain(ru ? "Для нового заброса нужна насаженная порция" : "Every new cast requires a loaded portion"));
                        Assert.That(mudwaterText, Does.Not.Contain(ru ? "отдельная наживка для них не нужна" : "no separate bait is required"));
                        Assert.That(mudwaterText, Does.Contain(ru ? "По умолчанию полные игровые сутки занимают 36 минут смены" : "By default a full in-game day takes 36 minutes of the shift"));
                        Assert.That(mudwaterText, Does.Contain(ru ? "поэтому их местное время совпадает и продолжает идти, даже когда домен закрыт" : "so their local clocks agree and keep advancing even when the domain is closed"));
                        Assert.That(mudwaterText, Does.Contain(ru ? "Работают смена дня и ночи, штиль, ветер и дождь" : "The regional day and night, calm, wind and rain are active"));
                        Assert.That(mudwaterText, Does.Contain(ru ? "Состав улова не меняется" : "without changing which species can be caught"));
                        Assert.That(mudwaterText, Does.Not.Contain(ru ? "шесть порций хлебной наживки" : "six bread bait portions"));
                        Assert.That(mudwaterText, Does.Not.Contain(ru ? "две пары рыболовных ботинок" : "two pairs of fishing boots"));
                        AssertFishingControls(mudwaterText, loc);
                        AssertPayoutPresentation(mudwaterText, loc);
                        using var mudFile = resources.ContentFileReadText(docs.ResolveDocumentPath(prototypes.Index(mudwaterGuideId).Text));
                        var regionalLists = mudFile.ReadToEnd().Split('\n').Select(raw => raw.Trim())
                            .Where(line => line.StartsWith("- [bold]", StringComparison.Ordinal)).ToArray();
                        Assert.That(regionalLists, Has.Length.EqualTo(2));
                        var mudNames = ru
                            ? new[] { "Последние песни лета", "Щучий вызов" }
                            : new[] { "Last Songs of Summer", "Pike Challenge" };
                        var mudGroups = new[] { mudSummer, mudPike };
                        for (var i = 0; i < mudNames.Length; i++)
                        {
                            var prefix = "- [bold]" + mudNames[i] + "[/bold]: ";
                            Assert.That(regionalLists[i], Does.StartWith(prefix));
                            var actual = regionalLists[i][prefix.Length..].TrimEnd('.')
                                .Replace(ru ? " и " : " and ", ", ").Split(", ", StringSplitOptions.RemoveEmptyEntries);
                            Assert.That(actual.Select(name => name.ToLowerInvariant()), Is.EquivalentTo(
                                mudGroups[i].Select(id => loc.GetEntityData(id).Name.ToLowerInvariant())));
                        }
                        Assert.That(mudwaterText, Does.Contain(ru ? "Летняя излучина" : "Summer Bend"));
                        Assert.That(mudwaterText, Does.Contain(ru ? "Щучья коса" : "Pike Shoal"));
                        foreach (var id in mudHeld)
                        {
                            var name = loc.GetEntityData(id).Name;
                            Assert.That(mudwaterText.ToLowerInvariant(), Does.Not.Contain(name.ToLowerInvariant()));
                            Assert.That(publicGuides.Any(g => string.Equals(loc.GetString(g.Name), name,
                                StringComparison.OrdinalIgnoreCase)), Is.False, $"An article would expose {id} in global search");
                        }
                        foreach (var (id, price, quantity) in new[]
                                 {
                                     ("ArcaneFishLargemouthBass", 200, 2),
                                     ("ArcaneFishChainPickerel", 175, 2),
                                     ("ArcaneFishPumpkinseed", 100, 1),
                                     ("ArcaneFishWhiteCrappie", 135, 2),
                                     ("ArcaneFishGrassPickerel", 175, 2),
                                 })
                        {
                            var card = "ArcaneFishingCard" + id["ArcaneFish".Length..];
                            mudwaterWindow.HandleClick(card);
                            Assert.That(mudwaterWindow.Selected?.Id, Is.EqualTo(card));
                            var cardPage = Descendants(Descendants(mudwaterWindow).Single(c => c.Name == "EntryContainer")).ToArray();
                            Assert.That(cardPage.OfType<GuidebookError>(), Is.Empty);
                            Assert.That(cardPage.OfType<GuideEntityEmbed>().Count(), Is.EqualTo(1));
                            var cardText = string.Concat(cardPage.OfType<RichTextLabel>().SelectMany(label => label.Nodes)
                                .Where(node => node.IsPlainText).Select(node => node.Value.StringValue));
                            Assert.That(cardText, Does.Contain(ru ? $"целой рыбы: {price} кредитов" : $"whole fish: {price} spesos"));
                            Assert.That(cardText, Does.Contain(ru ? $"{quantity} предмет" : $"{quantity} item"));
                            Assert.That(cardText, Does.Contain(ru ? "Маддуотер, Миссури" : "Mudwater River, Missouri"));
                        }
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
                        // Actual parsed bilingual instructions for the published station inventory:
                        // exact receiver, no automatic swap, configured binding, and one live rack.
                        Assert.That(rackText, Does.Contain(loc.GetString("ui-options-function-swap-hands")));
                        Assert.That(rackText, Does.Contain(ru
                            ? "без автоматической смены рук" : "without automatically switching hands"));
                        Assert.That(rackText, Does.Contain(ru
                            ? "закрой стойку и нажми клавишу действия" : "close the rack and press the key shown in the confirmation"));
                        Assert.That(rackText, Does.Contain(ru
                            ? "Если клавиша не назначена" : "If no key is assigned"));
                        Assert.That(rackText, Does.Contain(ru
                            ? "100% и 175%" : "100% and 175%"));
                        Assert.That(rackText, Does.Contain(ru ? "Связанный накопитель:" : "Linked stock:"));
                        Assert.That(rackText, Does.Contain(loc.GetString("fishing-depot-missing-link")));
                        Assert.That(rackText, Does.Contain(loc.GetString("fishing-depot-ambiguous-link")));
                        Assert.That(rackText, Does.Contain(ru
                            ? "имя и содержимое прежней стойки скрываются" : "the former rack's name and stock are hidden"));
                        Assert.That(rackText, Does.Contain(ru
                            ? "Смена рыболовной стойки не отключает силос" : "Changing the tackle rack does not disconnect the material silo"));
                        Assert.That(rackText, Does.Contain(ru ? "от 1 до 10" : "1–10"));
                        Assert.That(rackText, Does.Contain(ru
                            ? "расход материалов на всю партию и недостающее количество"
                            : "required materials for the entire batch and any shortage"));
                        Assert.That(rackText, Does.Contain(ru
                            ? "общий доступный запас станка и подключённого силоса" : "combined available stock in the bench and linked silo"));
                        Assert.That(rackText, Does.Contain(loc.GetString("fishing-depot-tab-assembly")));
                        // Parsed instructions for the already-published keyboard comparison
                        // and read-only disabled-part reasons, not a new game mechanic.
                        foreach (var key in new[] { "fishing-depot-compact-compare", "fishing-depot-stage",
                                     "fishing-depot-comparison-info", "fishing-depot-compact-filters",
                                     "fishing-depot-compatible", "fishing-depot-incompatible",
                                     "fishing-depot-reserved" })
                            Assert.That(rackText, Does.Contain(loc.GetString(key)));
                        Assert.That(rackText, Does.Contain(ru
                            ? "Enter на совместимой детали делает только примерку" : "Enter on a compatible replacement only previews it"));
                        Assert.That(rackText, Does.Contain(ru
                            ? "текст сравнения «было — станет»" : "before-and-after comparison text"));
                        Assert.That(rackText, Does.Contain(ru
                            ? "Чтение не меняет черновик" : "Reading it does not change the draft"));
                        Assert.That(rackText, Does.Contain(ru
                            ? "Нажатие Enter или пробела на статусе не примеряет деталь, не добавляет её в сборку и не перемещает"
                            : "Enter or Space on the status does not preview, stage or move the part"));
                        Assert.That(rackText, Does.Contain(ru
                            ? "Если другое окно получило фокус или станок стал недоступен, фокус не перехватывается"
                            : "If another window takes focus, or the bench becomes unavailable, it will not take focus back"));
                        var prepScope = ru
                            ? "на основной сетке зарегистрированной станции, с закрытой сервисной панелью"
                            : "on the registered station's main grid, with its maintenance panel closed";
                        Assert.That(rackText.Split(prepScope, StringSplitOptions.None).Length - 1, Is.EqualTo(2),
                            "Both bait recipes require the same registered main grid and closed panel.");
                        Assert.That(rackText, Does.Contain(ru
                            ? "15 единиц муки и 10 единиц воды" : "15 units of flour and 10 units of water"));
                        Assert.That(rackText, Does.Contain(ru
                            ? "Один кусочек расходуется; у ног появляется одна готовая порция наживки"
                            : "One slice is consumed; one prepared bait portion appears at your feet"));
                        Assert.That(rackText, Does.Contain(ru
                            ? "не выдаёт подтверждение допуска в Битран" : "does not grant a Bitrun admission receipt"));
                        Assert.That(rackPage.OfType<Label>().Select(label => label.Text),
                            Does.Contain(ru ? "Приготовить наживку из хлеба" : "Prepare bread bait"));
                        Assert.That(rackText, Does.Contain(ru
                            ? "микроволновке 10 секунд" : "microwave for 10 seconds"));
                        Assert.That(rackText, Does.Contain(ru ? "на восемь целых ломтиков" : "eight full slices"));
                        Assert.That(rackText, Does.Contain(ru
                            ? "Один ломтик расходуется; у ног появляется одна готовая порция хлебной наживки"
                            : "One slice is consumed; one prepared bread bait portion appears at your feet"));
                        Assert.That(rackText, Does.Contain(ru
                            ? "не выдаёт личный допуск на наживку в Битран"
                            : "does not grant personal bait admission to Bitrun"));
                        Assert.That(loc.GetString("fishing-bait-prepare-bread"),
                            Is.EqualTo(ru ? "Приготовить наживку из хлеба" : "Prepare bread bait"));
                        Assert.That(rackPage.OfType<Label>().Select(label => label.Text),
                            Does.Contain(ru ? "Продвинутые снасти и характеристики" : "Advanced tackle and ratings"));
                        // F1 must be discoverable as native localized document controls, not just XML text.
                        // The station research is a separate shared paid Mudwater path, never a personal or junk shortcut.
                        var rackHeadings = rackPage.OfType<Label>().Select(label => label.Text).ToArray();
                        Assert.That(rackHeadings, Does.Contain(ru
                            ? "Общее рыболовное исследование Маддуотера" : "Shared Mudwater fishing research"));
                        Assert.That(rackHeadings, Does.Contain(ru
                            ? "Обычные исследования продвинутого снаряжения" : "Ordinary advanced equipment research"));
                        Assert.That(rackText, Does.Contain(ru
                            ? "поймайте пять рыб, доставьте кэш на обозначенную площадку"
                            : "catch five fish, deliver the completion cache to the marked delivery tile"));
                        Assert.That(rackText, Does.Contain(ru
                            ? "Уловы, не являющиеся рыбой, и поднятая с земли рыба не дают прогресса этого исследования."
                            : "Non-fish catches and fish picked up from the ground do not advance this research."));
                        Assert.That(rackText, Does.Contain(ru
                            ? "На станции одновременно только одна экспедиция может учитываться для исследования."
                            : "Only one eligible research expedition can run at a time for the station."));
                        Assert.That(rackText, Does.Contain(ru
                            ? "Рейс, начатый раньше чем через две минуты с начала охлаждения, не зачтётся, даже если сервер готов раньше."
                            : "A run started less than two minutes after cooldown begins is not eligible, even if the server becomes ready sooner."));
                        Assert.That(rackText, Does.Contain(ru
                            ? "сколько из четырёх рецептов доступно на этом станке, независимо от запасов материалов и поиска"
                            : "how many of the four designs are available at that bench, independently of materials and search"));
                        Assert.That(rackText, Does.Contain(loc.GetString("fishing-research-claim-verb")));
                        Assert.That(rackText, Does.Contain(loc.GetString("fishing-research-assemble-verb")));
                        Assert.That(rackText, Does.Contain(ru
                            ? "Выложите десять оригинальных фрагментов на пол рядом со станком, не дальше полутора клеток от его центра"
                            : "Put ten original fragments loose on the floor beside the bench, within one and a half tiles of its centre"));
                        Assert.That(rackText, Does.Contain(ru
                            ? "При сборке расходуются десять фрагментов, при регистрации четырёх рецептов — оригинал чертежа."
                            : "The ten fragments are consumed at assembly, and the original blueprint is consumed when it registers the four designs."));
                        Assert.That(rackText, Does.Contain(ru
                            ? "Утерянные или уничтоженные фрагменты повторно не выдаются"
                            : "Lost or destroyed originals are not reissued"));
                        Assert.That(rackText, Does.Contain(ru
                            ? "любой член экипажа, в том числе присоединившийся позже"
                            : "including crewmembers joining late"));
                        Assert.That(rackText, Does.Contain(ru
                            ? "телескопический бланк (100 стали, 100 стекла, 100 пластика)"
                            : "telescopic blank (100 Steel, 100 Glass, 100 Plastic)"));
                        Assert.That(rackText, Does.Contain(ru
                            ? "обычные диски исследований и сервисные ТехФабы не заменяют отдельное рыболовное исследование"
                            : "generic research disks and ordinary Service TechFabs cannot bypass this separate research family"));
                        Assert.That(rackText, Does.Contain(ru
                            ? "На озере Эмеральд берите прокатную удочку и мелкого живца в местной хижине."
                            : "At Emerald Lake, take the rental rod and small minnow bait from its own cabin."));
                        Assert.That(rackText, Does.Contain(ru
                            ? "Сборка станционной оснастки не выдаёт там допуск для личных снастей или наживки."
                            : "Station assembly does not grant personal gear or bait admission there either."));
                        Assert.That(rackText, Does.Contain(ru ? "поплавок-иглу (100 пластика)" : "pencil float (100 Plastic)"));
                        Assert.That(rackText, Does.Contain(ru ? "1 клетка примерно равна 2 м" : "1 tile is approximately 2 m"));
                        Assert.That(rackText, Does.Contain(ru
                            ? "Максимальный фрикцион — паспортное значение, не текущая настройка"
                            : "Maximum drag is the rated value, not the current setting"));
                        Assert.That(rackText, Does.Contain(ru
                            ? "50 см за оборот ручки" : "50 cm per handle revolution"));
                        Assert.That(rackText, Does.Contain(ru
                            ? "137,16 м; на базовой катушке помещается 65 м" : "137.16 m; the starter reel holds 65 m"));
                        Assert.That(rackText, Does.Contain(ru
                            ? "точную безынерционную катушку (100 стали, 100 пластика)"
                            : "fine spinning reel (100 Steel, 100 Plastic)"));
                        Assert.That(rackText, Does.Contain("Callisto XS 1000"));
                        Assert.That(rackText, Does.Contain(ru ? "2,20 кгс" : "2.20 kgf"));
                        Assert.That(rackText, Does.Contain(ru ? "60 см за оборот ручки" : "60 cm per handle revolution"));
                        Assert.That(rackText, Does.Contain(ru ? "100 м стартовой мононити" : "100 m of the starter 0.12 mm mono line"));
                        Assert.That(rackText, Does.Contain(ru
                            ? "не повышает предел лески 0,90 кгс"
                            : "does not raise the 0.90 kgf line limit"));
                        Assert.That(rackText, Does.Contain(ru
                            ? "безынерционную катушку с задним фрикционом (100 стали, 100 пластика)"
                            : "rear-drag spinning reel (100 Steel, 100 Plastic)"));
                        Assert.That(rackText, Does.Contain(ru
                            ? "монофильную леску 0,18 мм (100 пластика)" : "0.18 mm monofilament line (100 Plastic)"));
                        Assert.That(rackText, Does.Contain("Callisto XSR 1400"));
                        Assert.That(rackText, Does.Contain(ru ? "2,00 кгс" : "2.00 kgf"));
                        Assert.That(rackText, Does.Contain(ru ? "70 см за оборот ручки" : "70 cm per handle revolution"));
                        Assert.That(rackText, Does.Contain(ru ? "5,8:1" : "5.8:1"));
                        Assert.That(rackText, Does.Contain(ru ? "1,40 кгс" : "1.40 kgf"));
                        Assert.That(rackText, Does.Contain(ru ? "в этой паре на шпуле помещается 75 м" : "paired loaded capacity is 75 m"));
                        Assert.That(rackText, Does.Contain(ru ? "их ёмкость не измерена" : "their capacity is not rated"));
                        Assert.That(rackText, Does.Contain(ru ? "плетёнку 0,12 мм (100 пластика, 100 ткани)" : "braided line 0.12 mm (100 Plastic, 100 Cloth)"));
                        Assert.That(rackText, Does.Contain(ru ? "1,80 кгс" : "1.80 kgf"));
                        Assert.That(rackText, Does.Contain(ru ? "100 м этой плетёнки" : "100 m of this braid"));
                        Assert.That(rackText, Does.Contain(ru ? "ограниченная адаптация SS14" : "limited SS14 adaptation"));
                        Assert.That(rackText, Does.Contain(ru ? "Другие поплавочные комбинации с этой плетёнкой не поддерживаются" : "Other float reel and blank combinations with this braid are unsupported"));
                        Assert.That(rackText, Does.Contain(ru ? "рыболовном станке (100 стали, 200 стекла, 100 пластика)" : "dedicated fishing workbench (100 Steel, 200 Glass, 100 Plastic)"));
                        Assert.That(rackText, Does.Contain(ru ? "AllRound 3,30 м" : "AllRound 3.30 m"));
                        Assert.That(rackText, Does.Contain(ru ? "20–70 г" : "20–70 g"));
                        Assert.That(rackText, Does.Contain(ru ? "1,50–4,00 кгс" : "1.50–4.00 kgf"));
                        Assert.That(rackText, Does.Contain(ru ? "донная ловля пока недоступна" : "bottom fishing remains unavailable"));
                        Assert.That(rackText, Does.Contain(ru ? "только в специализированном рыболовном станке" : "exclusively in the dedicated fishing workbench"));
                        Assert.That(rackText, Does.Contain(ru ? "ультралайтовый спиннинговый бланк (100 стали, 100 стекла, 100 пластика)" : "ultralight spinning blank (100 Steel, 100 Glass, 100 Plastic)"));
                        Assert.That(rackText, Does.Contain(ru ? "серебристую колебалку (100 стали)" : "silver-finish casting spoon (100 Steel)"));
                        Assert.That(rackText, Does.Contain(ru ? "Elemental 2,00 м" : "Elemental 2.00 m"));
                        Assert.That(rackText, Does.Contain(ru ? "тест заброса 2–9 г" : "casting weight 2–9 g"));
                        Assert.That(rackText, Does.Contain(ru ? "7 г, 5 см, встроенный крючок № 1/0" : "7 g, 5 cm, integral hook #1/0"));
                        Assert.That(rackText, Does.Contain(ru ? "заброс и ловля спиннингом пока не включены" : "spinning casts and fishing are not yet enabled"));
                        Assert.That(rackText, Does.Contain(ru
                            ? "не открывает допуск для личных снастей ни в одном из этих доменов"
                            : "does not enable personal equipment in either domain"));
                        Assert.That(loc.GetString("fishing-depot-sort-drag"), Is.EqualTo(ru ? "Макс. фрикцион" : "Max. drag"));
                        Assert.That(loc.GetString("fishing-depot-comparison-help"), Does.Contain(ru ? "1 тайл ≈ 2 м" : "1 tile ≈ 2 m"));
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
