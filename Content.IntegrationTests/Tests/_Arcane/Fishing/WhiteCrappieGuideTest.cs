// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable

using System.Linq;
using Content.Client._Arcane.Guidebook.Controls;
using Content.Client.Guidebook.Controls;
using Content.Client.UserInterface.Systems.EscapeMenu;
using Content.Client.UserInterface.Systems.Guidebook;
using Content.Goobstation.Shared.Fishing.Components;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server.Cargo.Components;
using Content.Server.Cargo.Systems;
using Content.Shared.EntityTable;
using Content.Shared.EntityTable.EntitySelectors;
using Content.Shared.Guidebook;
using Content.Shared.IdentityManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared;
using Robust.Shared.Input;
using EscapeMenuWindow = Content.Client.Options.UI.EscapeMenu;

namespace Content.IntegrationTests.Tests._Arcane.Fishing;

/// <summary>
/// Walks the connected client's Escape guide and follows the first active species card in both languages.
/// The test checks real guidebook controls, not operating-system mouse or keyboard events.
/// </summary>
public sealed class WhiteCrappieGuideTest : InteractionTest
{
    private static readonly ProtoId<GuideEntryPrototype> Banks = "ArcaneFishingLoneStarBanks";
    private static readonly ProtoId<GuideEntryPrototype> Card = "ArcaneFishingCardWhiteCrappie";
    private static readonly ProtoId<GuideEntryPrototype> Station = "SS14";
    private static readonly ProtoId<GuideEntryPrototype> Fishing = "Fishing";
    private static readonly ProtoId<GuideEntryPrototype> Bitrun = "ArcaneFishingBitrun";
    private static readonly EntProtoId Fish = "ArcaneFishWhiteCrappie";

    [Test]
    public async Task EscapeGuideFindsActiveWhiteCrappieAndNavigatesBetweenBanks()
    {
        HashSet<string> allowedCards = null!;
        await Server.WaitAssertion(() =>
        {
            var cove = ReadWater("ArcaneLoneStarCoveFishingWater", "ArcaneLoneStarCoveFishTable");
            var dam = ReadWater("ArcaneLoneStarDamFishingWater", "ArcaneLoneStarDamFishTable");
            Assert.That(cove, Does.Contain(Fish.Id));
            Assert.That(dam, Does.Contain(Fish.Id));

            allowedCards = cove.Union(dam)
                .Where(id => id.StartsWith("ArcaneFish", StringComparison.Ordinal))
                .Select(id => "ArcaneFishingCard" + id["ArcaneFish".Length..])
                .ToHashSet(StringComparer.Ordinal);
            Assert.That(allowedCards, Does.Contain(Card.Id));
        });

        var cfg = Client.CfgMan;
        var ui = Client.ResolveDependency<IUserInterfaceManager>();
        var loc = Client.ResolveDependency<ILocalizationManager>();
        var prototypes = Client.ResolveDependency<IPrototypeManager>();
        var previous = string.Empty;
        await Client.WaitAssertion(() => previous = cfg.GetCVar(CVars.LocCultureName));
        try
        {
            foreach (var culture in new[] { "en-US", "ru-RU", "en-US" })
            {
                var ru = culture == "ru-RU";
                var title = ru ? "Белый краппи" : "White crappie";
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
                    Assert.That(prototypes.Index(Banks).Children, Does.Contain(Card));
                    Assert.That(Loc.GetString(prototypes.Index(Card).Name), Is.EqualTo(title));

                    // The Escape search can expose even an unparented guide entry.
                    // Every catalog entry for Lone Star must identify a real available fish.
                    var speciesEntries = prototypes.EnumeratePrototypes<GuideEntryPrototype>()
                        .Where(entry => entry.ID.StartsWith("ArcaneFishingCard", StringComparison.Ordinal) ||
                            entry.Text.CanonPath.StartsWith("/ServerInfo/_Arcane/Guidebook/Fishing/Species/",
                                StringComparison.Ordinal))
                        .Select(entry => entry.ID).ToArray();
                    Assert.That(speciesEntries, Does.Contain(Card.Id));
                    Assert.That(speciesEntries.Except(allowedCards), Is.Empty);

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
                var resultTitle = string.Empty;
                await Client.WaitAssertion(() =>
                {
                    window = ui.WindowRoot.Children.OfType<GuidebookWindow>().Single(g => g.IsOpen);
                    toolbar = window.FindControl<GuidebookToolbar>("WorkspaceToolbar");
                    article = window.FindControl<Control>("EntryContainer");
                    ui.WindowRoot.Children.OfType<EscapeMenuWindow>().SingleOrDefault()?.Close();
                    resultTitle = Loc.GetString("arcane-guidebook-result",
                        ("article", title), ("category", Loc.GetString(prototypes.Index(Station).Name)));
                    // Search by the localized title; search by Russian body content is a separate existing gate.
                    toolbar.Search.SetText(string.Empty, invokeEvent: true);
                    toolbar.Search.SetText(title, invokeEvent: true);
                });
                await RunTicks(3);

                Button result = null!;
                await Client.WaitAssertion(() =>
                {
                    Assert.That(toolbar.ResultsScroll.Visible);
                    result = toolbar.Results.Children.OfType<Button>().Single(b => b.Text == resultTitle);
                });
                await Click(result);
                await Client.WaitAssertion(AssertArticle);

                Label back = null!;
                await Client.WaitAssertion(() => back = Link(ru ? "К выбору берега" : "Back to the banks"));
                await Click(back);
                await Client.WaitAssertion(() =>
                {
                    Assert.That(window.Selected, Is.EqualTo(Banks));
                    Assert.That(Descendants(article).OfType<GuidebookError>(), Is.Empty);
                    Assert.That(Descendants(article).OfType<Label>().Select(label => label.Text),
                        Does.Contain(ru ? "У обоих берегов" : "Either bank"));
                });

                Label forward = null!;
                await Client.WaitAssertion(() => forward = Link(ru ? "Белый краппи: справочник" :
                    "White crappie: species guide"));
                await Click(forward);
                await Client.WaitAssertion(AssertArticle);

                Label Link(string caption)
                    => Descendants(article).OfType<Label>().Single(label => label.Text == caption &&
                        label.MouseFilter == Control.MouseFilterMode.Stop);

                void AssertArticle()
                {
                    Assert.That(window.Selected, Is.EqualTo(Card));
                    var controls = Descendants(article).ToArray();
                    Assert.That(controls.OfType<GuidebookError>(), Is.Empty);
                    Assert.That(controls.OfType<Label>().Select(label => label.Text), Does.Contain(title));
                    Assert.That(controls.OfType<Label>().Select(label => label.Text),
                        Does.Contain(ru ? "Где ловить в битране" : "Where to fish in Bitrunning"));
                    Assert.That(controls.OfType<Label>().Select(label => label.Text),
                        Does.Contain(ru ? "Сведения из Fishing Planet" : "Fishing Planet field notes"));
                    Assert.That(controls.OfType<Label>().Select(label => label.Text),
                        Does.Contain(ru ? "Показатели в игре" : "In-game values"));

                    var embed = controls.OfType<GuideEntityEmbed>().Single();
                    Assert.That(embed.Sprite, Is.Not.Null);
                    Assert.That(CEntMan.GetComponent<MetaDataComponent>(embed.Sprite!.Value.Owner).EntityPrototype?.ID,
                        Is.EqualTo(Fish.Id));
                    Assert.That(embed.Interactive, Is.False);
                    Assert.That(embed.Scale, Is.EqualTo(new Vector2(3, 3)));
                    Assert.That(Descendants(embed).OfType<Label>().Select(label => label.Text),
                        Does.Contain(ru ? "Внешний вид в игре" : "In-game sprite"));

                    var text = string.Concat(controls.OfType<RichTextLabel>().SelectMany(label => label.Nodes)
                        .Where(node => node.IsPlainText).Select(node => node.Value.StringValue));
                    foreach (var phrase in ru
                                 ? new[] { "Pomoxis annularis", "Техас", "заводи у деревянного пирса", "у земляной дамбы",
                                     "отдельная наживка не нужна", "20–30 см", "0,25–0,45 кг", "53 см", "2,5 кг",
                                     "тёплых мутных", "мелкий живец", "#8–#1/0", "а не действующие фильтры",
                                     "базовой прокатной удочке озера", "круговому индикатору ловли",
                                     "Только для классической удочки со старой шкалой", "0,026",
                                     "относительное натяжение, а не этот коэффициент",
                                     "Коэффициент не означает шанс поклёвки",
                                     "135 кредитов", "не разрешение на вынос улова",
                                     "2 предмета «сырое филе карпа»" }
                                 : new[] { "Pomoxis annularis", "Texas", "Brushy Cove", "Earthen Dam",
                                     "needs no separate bait", "20–30 cm", "0.25–0.45 kg", "53 cm", "2.5 kg",
                                     "warm, murky", "small minnows", "#8–#1/0", "not active bait filters",
                                     "mapped basic loaner at this lake", "circular fishing indicator",
                                     "Classic rod (old progress bar) only", "0.026",
                                     "normalized tension rather than this coefficient",
                                     "The coefficient is not a catch probability",
                                     "135 spesos", "not a Bitrunning payout or permission to export the catch",
                                     "2 items named “raw carp fillet”" })
                        Assert.That(text, Does.Contain(phrase), culture);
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

    [Test]
    public async Task WhiteCrappieAppraisesAt135AndKitchenKnifeYieldsTwoFillets()
    {
        const int price = 135;
        var whole = await SpawnTarget(Fish.Id);
        HashSet<EntityUid> before = [];
        var serverPopup = string.Empty;

        await Server.WaitAssertion(() =>
        {
            var proto = SProtoMan.Index(Fish);
            var uid = ToServer(whole);
            Assert.That(proto.Abstract, Is.False);
            Assert.That(Meta(uid).EntityPrototype?.ID, Is.EqualTo(Fish.Id));
            Assert.That(SEntMan.GetComponent<FishComponent>(uid).FishDifficulty,
                Is.EqualTo(0.026f).Within(0.000001f));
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
            Assert.That(fillets, Has.Count.EqualTo(2));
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

    private HashSet<string> ReadWater(EntProtoId waterId, string tableId)
    {
        var water = SProtoMan.Index(waterId);
        Assert.That(water.TryComp<FishingSpotComponent>(out var spot, SEntMan.ComponentFactory));
        Assert.That(spot!.ZoneWater);
        Assert.That(spot.FishList, Is.TypeOf<NestedSelector>());
        Assert.That(((NestedSelector) spot.FishList).TableId.Id, Is.EqualTo(tableId));
        return SEntMan.System<EntityTableSystem>().ListSpawns(spot.FishList)
            .Select(entry => entry.Item1.Id).ToHashSet(StringComparer.Ordinal);
    }

    private async Task Click(Control control)
    {
        // Match native interaction tests using GUI key events; headless clients do not have OS cursor hover.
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
