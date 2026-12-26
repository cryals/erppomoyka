// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable

using System.Linq;
using Content.Client._Arcane.Guidebook.Controls;
using Content.Client.Guidebook.Controls;
using EscapeMenuWindow = Content.Client.Options.UI.EscapeMenu;
using Content.Client.UserInterface.Systems.EscapeMenu;
using Content.Client.UserInterface.Systems.Guidebook;
using Content.IntegrationTests.Tests.Interaction;
using Content.Goobstation.Shared.Fishing.Components;
using Content.Server.Cargo.Components;
using Content.Server.Cargo.Systems;
using Content.Shared.Guidebook;
using Content.Shared.IdentityManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared;
using Robust.Shared.Input;

namespace Content.IntegrationTests.Tests._Arcane.Fishing;

/// <summary>
/// Connected local client route: the Escape menu button opens the global guide,
/// searches each of the nine remaining active localized species titles, and follows both article links.
/// The separate WhiteCrappieGuideTest is the prerequisite native gate.
/// This is control-event integration coverage, not an operating-system screenshot or keyboard test.
/// </summary>
public sealed class LoneStarGuideSearchTest : InteractionTest
{
    private static readonly ProtoId<GuideEntryPrototype> Banks = "ArcaneFishingLoneStarBanks";
    private static readonly ProtoId<GuideEntryPrototype> Station = "SS14";
    private static readonly ProtoId<GuideEntryPrototype> Fishing = "Fishing";
    private static readonly ProtoId<GuideEntryPrototype> Bitrun = "ArcaneFishingBitrun";
    private static readonly ProtoId<GuideEntryPrototype> FirstCard = "ArcaneFishingCardWhiteCrappie";
    private static readonly string[] Holds =
    [
        "ArcaneFishGuadalupeBass", "ArcaneFishThreadfinShad", "ArcaneFishWarmouth", "ArcaneFishYellowBass",
    ];

    private static readonly Dictionary<string, (string EnglishTitle, string RussianTitle, string Latin,
        string EnglishLocation, string RussianLocation, string EnglishSize, string RussianSize, string Hook,
        string EnglishBaits, string RussianBaits)> Cards = new(StringComparer.Ordinal)
    {
        ["ArcaneFishingCardBlacktailShiner"] = (
            "Blacktail shiner",
            "Чернохвостый шайнер",
            "Cyprinella venusta",
            "Lone Star Lake, Texas. " +
            "Brushy Cove by the wooden dock or the water at Earthen Dam. " +
            "The mapped basic loaner at this lake needs no separate bait; use the circular " +
            "fishing indicator.",
            "Озеро Лоун Стар, Техас. " +
            "Заводь у деревянного пирса или вода у земляной дамбы. " +
            "На базовой прокатной удочке озера отдельная наживка не нужна; ориентируйтесь по " +
            "круговому индикатору ловли.",
            "In the source description, adult weight rarely exceeds the 0.1–0.2 kg range. No length " +
            "figure is given.",
            "По описанию источника взрослые особи редко превышают массу 0,1–0,2 кг. Длина не указана.",
            "#8",
            "Dough Balls, Semolina Balls",
            "шарики из теста, манные шарики"),
        ["ArcaneFishingCardBluegill"] = (
            "Bluegill",
            "Синежаберный солнечник",
            "Lepomis macrochirus",
            "Lone Star Lake, Texas. " +
            "Brushy Cove by the wooden dock or the water at Earthen Dam. " +
            "The mapped basic loaner at this lake needs no separate bait; use the circular " +
            "fishing indicator.",
            "Озеро Лоун Стар, Техас. " +
            "Заводь у деревянного пирса или вода у земляной дамбы. " +
            "На базовой прокатной удочке озера отдельная наживка не нужна; ориентируйтесь по " +
            "круговому индикатору ловли.",
            "Typical length is 10–30 cm and weight is 0.1–0.3 kg. The source also mentions specimens of " +
            "1.5 kg.",
            "Обычная длина — 10–30 см, масса — 0,1–0,3 кг. В источнике также упомянуты особи массой 1,5 " +
            "кг.",
            "#8–#2/0",
            "Dough Balls, Crickets",
            "шарики из теста, сверчки"),
        ["ArcaneFishingCardChannelCatfish"] = (
            "Channel catfish",
            "Канальный сом",
            "Ictalurus punctatus",
            "Lone Star Lake, Texas. " +
            "The water at Earthen Dam only. " +
            "The mapped basic loaner at this lake needs no separate bait; use the circular " +
            "fishing indicator.",
            "Озеро Лоун Стар, Техас. " +
            "Только вода у земляной дамбы. " +
            "На базовой прокатной удочке озера отдельная наживка не нужна; ориентируйтесь по " +
            "круговому индикатору ловли.",
            "Typical weight in the source is 4.5–9 kg. The source describes lengths up to 132 cm and " +
            "weights up to 26 kg.",
            "Обычная масса по источнику — 4,5–9 кг. Указана предельная длина 132 см и масса 26 кг.",
            "#2–#7/0",
            "Pet Food, Leeches",
            "корм для животных, пиявки"),
        ["ArcaneFishingCardGoldenShiner"] = (
            "Golden shiner",
            "Золотистый шайнер",
            "Notemigonus crysoleucas",
            "Lone Star Lake, Texas. " +
            "Brushy Cove by the wooden dock only. " +
            "The mapped basic loaner at this lake needs no separate bait; use the circular " +
            "fishing indicator.",
            "Озеро Лоун Стар, Техас. " +
            "Только заводь у деревянного пирса. " +
            "На базовой прокатной удочке озера отдельная наживка не нужна; ориентируйтесь по " +
            "круговому индикатору ловли.",
            "Typical length is 7.5–12.5 cm. Lengths up to 30 cm and weights up to 450 g are described.",
            "Обычная длина — 7,5–12,5 см. Указаны длина до 30 см и масса до 450 г.",
            "#8",
            "Dough Balls, Semolina Balls",
            "шарики из теста, манные шарики"),
        ["ArcaneFishingCardGrassPickerel"] = (
            "Grass pickerel",
            "Травяная щука",
            "Esox americanus vermiculatus",
            "Lone Star Lake, Texas. " +
            "Brushy Cove by the wooden dock only. " +
            "The mapped basic loaner at this lake needs no separate bait; use the circular " +
            "fishing indicator.",
            "Озеро Лоун Стар, Техас. " +
            "Только заводь у деревянного пирса. " +
            "На базовой прокатной удочке озера отдельная наживка не нужна; ориентируйтесь по " +
            "круговому индикатору ловли.",
            "The source reports a maximum length of 36.7 cm and weight of 0.7 kg. It gives no typical " +
            "size.",
            "В источнике указаны предельная длина 36,7 см и масса 0,7 кг. Обычный размер не указан.",
            "#1–#2/0",
            "Small Minnows, Large Minnows",
            "мелкие живцы, крупные живцы"),
        ["ArcaneFishingCardGreenSunfish"] = (
            "Green sunfish",
            "Зелёный солнечник",
            "Lepomis cyanellus",
            "Lone Star Lake, Texas. " +
            "Brushy Cove by the wooden dock or the water at Earthen Dam. " +
            "The mapped basic loaner at this lake needs no separate bait; use the circular " +
            "fishing indicator.",
            "Озеро Лоун Стар, Техас. " +
            "Заводь у деревянного пирса или вода у земляной дамбы. " +
            "На базовой прокатной удочке озера отдельная наживка не нужна; ориентируйтесь по " +
            "круговому индикатору ловли.",
            "Typical length is 7–18 cm and weight is below 450 g. The source describes a maximum length " +
            "of 30 cm and weight of 960 g.",
            "Обычная длина — 7–18 см, масса — менее 450 г. По источнику максимальная длина — 30 см, " +
            "масса — 960 г.",
            "#10",
            "Semolina Balls, Marshmallows",
            "манные шарики, зефир"),
        ["ArcaneFishingCardRedearSunfish"] = (
            "Redear sunfish",
            "Красноухий солнечник",
            "Lepomis microlophus",
            "Lone Star Lake, Texas. " +
            "Brushy Cove by the wooden dock or the water at Earthen Dam. " +
            "The mapped basic loaner at this lake needs no separate bait; use the circular " +
            "fishing indicator.",
            "Озеро Лоун Стар, Техас. " +
            "Заводь у деревянного пирса или вода у земляной дамбы. " +
            "На базовой прокатной удочке озера отдельная наживка не нужна; ориентируйтесь по " +
            "круговому индикатору ловли.",
            "Adults are typically 20–24 cm long and about 0.45 kg. The English source gives a maximum " +
            "length of 43.2 cm and weight of 2.3 kg.",
            "Обычная длина взрослых особей — 20–24 см, масса — около 0,45 кг. По английскому источнику " +
            "предельная длина — 43,2 см, масса — 2,3 кг.",
            "#8–#1/0",
            "Blood, Maggots",
            "кровь, опарыши"),
        ["ArcaneFishingCardSmallmouthBuffalo"] = (
            "Smallmouth buffalo",
            "Малоротый буффало",
            "Ictiobus bubalus",
            "Lone Star Lake, Texas. " +
            "The water at Earthen Dam only. " +
            "The mapped basic loaner at this lake needs no separate bait; use the circular " +
            "fishing indicator.",
            "Озеро Лоун Стар, Техас. " +
            "Только вода у земляной дамбы. " +
            "На базовой прокатной удочке озера отдельная наживка не нужна; ориентируйтесь по " +
            "круговому индикатору ловли.",
            "Typical adult length is 40–60 cm and weight is 2.5–7 kg. The source reports up to 90 cm and " +
            "16 kg.",
            "Обычная длина взрослых особей — 40–60 см, масса — 2,5–7 кг. По источнику длина достигает 90 " +
            "см, масса — 16 кг.",
            "#6–#1/0",
            "Semolina Balls, Corn",
            "манные шарики, кукуруза"),
        ["ArcaneFishingCardSpottedBass"] = (
            "Spotted bass",
            "Пятнистый басс",
            "Micropterus punctulatus",
            "Lone Star Lake, Texas. " +
            "Brushy Cove by the wooden dock only. " +
            "The mapped basic loaner at this lake needs no separate bait; use the circular " +
            "fishing indicator.",
            "Озеро Лоун Стар, Техас. " +
            "Только заводь у деревянного пирса. " +
            "На базовой прокатной удочке озера отдельная наживка не нужна; ориентируйтесь по " +
            "круговому индикатору ловли.",
            "The source describes average catches of 0.4–1.5 kg, with lengths up to 64 cm and weights up " +
            "to 4.6 kg.",
            "По источнику средняя масса улова — 0,4–1,5 кг; длина достигает 64 см, масса — 4,6 кг.",
            "#1–#4/0",
            "Small Minnows, Shiners",
            "мелкие живцы, шайнеры"),
    };

    private static readonly Dictionary<string, (string Coefficient, int Price, int Fillets)> Values = new(StringComparer.Ordinal)
    {
        ["ArcaneFishingCardBlacktailShiner"] = ("0.021", 90, 1),
        ["ArcaneFishingCardBluegill"] = ("0.023", 110, 1),
        ["ArcaneFishingCardChannelCatfish"] = ("0.034", 200, 2),
        ["ArcaneFishingCardGoldenShiner"] = ("0.022", 100, 1),
        ["ArcaneFishingCardGrassPickerel"] = ("0.031", 175, 2),
        ["ArcaneFishingCardGreenSunfish"] = ("0.024", 115, 1),
        ["ArcaneFishingCardRedearSunfish"] = ("0.025", 125, 2),
        ["ArcaneFishingCardSmallmouthBuffalo"] = ("0.036", 245, 3),
        ["ArcaneFishingCardSpottedBass"] = ("0.033", 220, 2),
    };

    [Test]
    public async Task EscapeCatalogFindsNineRemainingLocalizedCardsAndNoInactiveSpecies()
    {
        var cfg = Client.CfgMan;
        var ui = Client.ResolveDependency<IUserInterfaceManager>();
        var loc = Client.ResolveDependency<ILocalizationManager>();
        var prototypes = Client.ResolveDependency<IPrototypeManager>();
        string previous = string.Empty;

        await Client.WaitAssertion(() => previous = cfg.GetCVar(CVars.LocCultureName));
        try
        {
            foreach (var culture in new[] { "en-US", "ru-RU", "en-US" })
            {
                Button escapeGuide = null!;
                await Client.WaitAssertion(() =>
                {
                    ui.GetUIController<GuidebookUIController>().CloseGuidebook();
                    ui.WindowRoot.Children.OfType<EscapeMenuWindow>().SingleOrDefault()?.Close();
                    cfg.SetCVar(CVars.LocCultureName, culture);
                    Assert.That(loc.DefaultCulture!.Name, Is.EqualTo(culture));
                    Assert.That(prototypes.Index(Station).Children, Does.Contain(Fishing));
                    Assert.That(prototypes.Index(Fishing).Children, Does.Contain(Bitrun));
                    Assert.That(prototypes.Index(Bitrun).Children, Does.Contain(Banks));

                    // Same controller action the Escape binding invokes, followed by its actual menu button.
                    ui.GetUIController<EscapeUIController>().ToggleWindow();
                    var menu = ui.WindowRoot.Children.OfType<EscapeMenuWindow>().Single();
                    Assert.That(menu.IsOpen);
                    escapeGuide = menu.GuidebookButton;
                });
                await Click(escapeGuide);
                await RunTicks(3);

                GuidebookWindow window = null!;
                GuidebookToolbar toolbar = null!;
                Control article = null!;
                ProtoId<GuideEntryPrototype>[] cards = null!;
                string category = string.Empty;
                await Client.WaitAssertion(() =>
                {
                    window = ui.WindowRoot.Children.OfType<GuidebookWindow>().Single(g => g.IsOpen);
                    toolbar = window.FindControl<GuidebookToolbar>("WorkspaceToolbar");
                    article = window.FindControl<Control>("EntryContainer");
                    var children = prototypes.Index(Banks).Children;
                    Assert.That(children, Does.Contain(FirstCard));
                    cards = children.Where(card => card != FirstCard).ToArray();
                    Assert.That(cards.Select(card => card.Id), Is.EquivalentTo(Cards.Keys));
                    Assert.That(prototypes.EnumeratePrototypes<GuideEntryPrototype>()
                        .Where(entry => entry.ID.StartsWith("ArcaneFishingCard", StringComparison.Ordinal) ||
                            entry.Text.CanonPath.StartsWith("/ServerInfo/_Arcane/Guidebook/Fishing/Species/",
                                StringComparison.Ordinal))
                        .Select(entry => entry.ID), Is.EquivalentTo(Cards.Keys.Append(FirstCard.Id)),
                        "An unparented entry is discoverable in global Escape search");
                    category = loc.GetString(prototypes.Index(Station).Name);
                    // The Escape menu may remain open behind the guide; the fine-grained view stays.
                    ui.WindowRoot.Children.OfType<EscapeMenuWindow>().SingleOrDefault()?.Close();
                });

                foreach (var card in cards)
                {
                    string title = string.Empty;
                    string resultTitle = string.Empty;
                    await Client.WaitAssertion(() =>
                    {
                        title = loc.GetString(prototypes.Index(card).Name);
                        var facts = Cards[card.Id];
                        Assert.That(title, Is.EqualTo(culture == "ru-RU" ? facts.RussianTitle : facts.EnglishTitle));
                        resultTitle = Loc.GetString("arcane-guidebook-result",
                            ("article", title), ("category", category));
                        toolbar.Search.SetText(title, invokeEvent: true);
                    });
                    await RunTicks(3);
                    Button result = null!;
                    await Client.WaitAssertion(() =>
                    {
                        Assert.That(toolbar.ResultsScroll.Visible);
                        result = toolbar.Results.Children.OfType<Button>()
                            .Single(b => b.Text == resultTitle);
                    });
                    await Click(result);
                    await Client.WaitAssertion(() => AssertCard(card, title));

                    Label back = null!;
                    await Client.WaitAssertion(() =>
                        back = Link(culture == "ru-RU" ? "К выбору берега" : "Back to the banks"));
                    await Click(back);
                    await Client.WaitAssertion(() =>
                    {
                        Assert.That(window.Selected, Is.EqualTo(Banks));
                        Assert.That(Descendants(article).OfType<GuidebookError>(), Is.Empty);
                    });

                    // Follow the rendered species link from the appropriate bank section, not HandleClick directly.
                    Label forward = null!;
                    await Client.WaitAssertion(() => forward = Link(title +
                        (culture == "ru-RU" ? ": справочник" : ": species guide")));
                    await Click(forward);
                    await Client.WaitAssertion(() => AssertCard(card, title));
                }

                foreach (var hold in Holds)
                {
                    await Client.WaitAssertion(() =>
                    {
                        var displayName = loc.GetString("ent-" + hold);
                        Assert.That(displayName, Is.Not.Empty.And.Not.EqualTo("ent-" + hold));
                        toolbar.Search.SetText(displayName, invokeEvent: true);
                    });
                    await RunTicks(3);
                    await Client.WaitAssertion(() =>
                        Assert.That(toolbar.Results.Children.OfType<Button>(), Is.Empty, hold));
                }

                await Client.WaitAssertion(() =>
                    ui.GetUIController<GuidebookUIController>().CloseGuidebook());

                Label Link(string title)
                    => Descendants(article).OfType<Label>()
                        .Single(label => label.Text != null
                            && label.Text.Equals(title, StringComparison.OrdinalIgnoreCase)
                            && label.MouseFilter == Control.MouseFilterMode.Stop);

                void AssertCard(ProtoId<GuideEntryPrototype> card, string title)
                {
                    Assert.That(window.Selected, Is.EqualTo(card));
                    var controls = Descendants(article).ToArray();
                    Assert.That(controls.OfType<GuidebookError>(), Is.Empty);
                    Assert.That(controls.OfType<Label>().Select(label => label.Text), Does.Contain(title));
                    var ru = culture == "ru-RU";
                    Assert.That(controls.OfType<Label>().Select(label => label.Text), Does.Contain(ru
                        ? "Сведения из Fishing Planet" : "Fishing Planet field notes"));
                    Assert.That(controls.OfType<Label>().Select(label => label.Text),
                        Does.Contain(ru ? "Показатели в игре" : "In-game values"));

                    var embed = controls.OfType<GuideEntityEmbed>().Single();
                    Assert.That(embed.Sprite, Is.Not.Null);
                    Assert.That(CEntMan.GetComponent<MetaDataComponent>(embed.Sprite!.Value.Owner).EntityPrototype?.ID,
                        Is.EqualTo("ArcaneFish" + card.Id["ArcaneFishingCard".Length..]));
                    Assert.That(embed.Interactive, Is.False);
                    Assert.That(embed.Scale, Is.EqualTo(new Vector2(3, 3)));
                    Assert.That(Descendants(embed).OfType<Label>().Select(label => label.Text),
                        Does.Contain(ru ? "Внешний вид в игре" : "In-game sprite"));

                    var facts = Cards[card.Id];
                    var text = string.Concat(controls.OfType<RichTextLabel>().SelectMany(label => label.Nodes)
                        .Where(node => node.IsPlainText).Select(node => node.Value.StringValue));
                    var values = Values[card.Id];
                    foreach (var phrase in new[]
                             {
                                 facts.Latin, ru ? facts.RussianLocation : facts.EnglishLocation,
                                 ru ? facts.RussianSize : facts.EnglishSize,
                                 ru ? facts.RussianBaits : facts.EnglishBaits, facts.Hook,
                                 ru ? "а не действующие фильтры" : "not active bait filters",
                                 ru ? "Только для классической удочки со старой шкалой" : "Classic rod (old progress bar) only",
                                 ru ? $"базовый коэффициент сопротивления {values.Coefficient.Replace('.', ',')}" :
                                     $"base resistance coefficient {values.Coefficient}",
                                 ru ? "относительное натяжение, а не этот коэффициент" : "normalized tension rather than this coefficient",
                                 ru ? "Коэффициент не означает шанс поклёвки" : "The coefficient is not a catch probability",
                                 ru ? $"{values.Price} кредитов" : $"{values.Price} spesos",
                                 ru ? "не разрешение на вынос улова" : "not a Bitrunning payout or permission to export the catch",
                                 ru ? $"{values.Fillets} {(values.Fillets == 1 ? "предмет" : "предмета")} «сырое филе карпа»" :
                                     $"{values.Fillets} {(values.Fillets == 1 ? "item" : "items")} named “raw carp fillet”",
                             })
                        Assert.That(text, Does.Contain(phrase), card.Id + " " + culture);

                }
            }
        }
        finally
        {
            await Client.WaitPost(() =>
            {
                ui.GetUIController<GuidebookUIController>().CloseGuidebook();
                ui.WindowRoot.Children.OfType<EscapeMenuWindow>().SingleOrDefault()?.Close();
                if (previous != string.Empty)
                    cfg.SetCVar(CVars.LocCultureName, previous);
            });
        }
    }

    [TestCase("ArcaneFishBlacktailShiner", 0.021f, 90, 1)]
    [TestCase("ArcaneFishBluegill", 0.023f, 110, 1)]
    [TestCase("ArcaneFishChannelCatfish", 0.034f, 200, 2)]
    [TestCase("ArcaneFishGoldenShiner", 0.022f, 100, 1)]
    [TestCase("ArcaneFishGrassPickerel", 0.031f, 175, 2)]
    [TestCase("ArcaneFishGreenSunfish", 0.024f, 115, 1)]
    [TestCase("ArcaneFishRedearSunfish", 0.025f, 125, 2)]
    [TestCase("ArcaneFishSmallmouthBuffalo", 0.036f, 245, 3)]
    [TestCase("ArcaneFishSpottedBass", 0.033f, 220, 2)]
    public async Task ActualSpeciesAppraisesAndKitchenKnifeYieldsDocumentedFillets(string species, float difficulty, int price, int quantity)
    {
        var whole = await SpawnTarget(species);
        HashSet<EntityUid> before = [];
        var serverPopup = string.Empty;

        await Server.WaitAssertion(() =>
        {
            var proto = SProtoMan.Index<EntityPrototype>(species);
            var uid = ToServer(whole);
            Assert.That(proto.Abstract, Is.False);
            Assert.That(Meta(uid).EntityPrototype?.ID, Is.EqualTo(species));
            Assert.That(SEntMan.GetComponent<FishComponent>(uid).FishDifficulty,
                Is.EqualTo(difficulty).Within(0.000001f));
            Assert.That(SEntMan.GetComponent<StaticPriceComponent>(uid).Price, Is.EqualTo(price));

            var pricing = SEntMan.System<PricingSystem>();
            Assert.That(pricing.GetEstimatedPrice(proto), Is.EqualTo(price).Within(0.001));
            Assert.That(pricing.GetPrice(uid), Is.EqualTo(price).Within(0.001));
            serverPopup = Loc.GetString("price-gun-pricing-result",
                ("object", Identity.Entity(uid, SEntMan)), ("price", $"{(double) price:F2}"));
            before = FindFillets();
        });

        await Client.WaitPost(() => CEntMan.System<TexasExtendedPricePopupObserverSystem>().Arm(Player, serverPopup));
        try
        {
            await InteractUsing("AppraisalTool");
            await Pair.RunUntilSynced();
            await Client.WaitAssertion(() =>
                Assert.That(CEntMan.System<TexasExtendedPricePopupObserverSystem>().Matches, Is.EqualTo(1)));
        }
        finally
        {
            await Client.WaitPost(() => CEntMan.System<TexasExtendedPricePopupObserverSystem>().Disarm());
        }

        await InteractUsing("KitchenKnife");
        AssertDeleted(whole);
        await Server.WaitAssertion(() =>
        {
            var fillets = FindFillets();
            fillets.ExceptWith(before);
            Assert.That(fillets, Has.Count.EqualTo(quantity));
        });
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

    private async Task Click(Control control)
    {
        // Headless clients have no physical cursor hover; match the established direct GUI-event tests.
        if (control is Button button)
            await Client.WaitPost(() => button.Mode = BaseButton.ActionMode.Press);
        await Client.DoGuiEvent(control, new GUIBoundKeyEventArgs(
            EngineKeyFunctions.UIClick, BoundKeyState.Down, default, default, default, default));
        if (!control.Disposed)
            await Client.DoGuiEvent(control, new GUIBoundKeyEventArgs(
                EngineKeyFunctions.UIClick, BoundKeyState.Up, default, default, default, default));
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
