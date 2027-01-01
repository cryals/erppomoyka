using System.Globalization;
using System.Linq;
using Content.Client.Guidebook;
using Content.Client.Guidebook.Controls;
using Content.Client.Guidebook.Richtext;
using Content.Client.UserInterface.Systems.Guidebook;
using Content.Shared.Guidebook;
using Content.Shared.Verbs;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.ContentPack;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._Arcane.Fishing;

public sealed class FishingRodGuidebookTest : GameTest
{
    [TestCase("FishingRod", "en-US", "Basic fishing rods")]
    [TestCase("FishingRodMakeshift", "ru-RU", "Обычные удочки")]
    public async Task ExamineHelpRequestsLocalizedRodGuide(string prototype, string culture, string title)
    {
        await Client.WaitAssertion(() =>
        {
            var loc = Client.ResolveDependency<ILocalizationManager>();
            var prototypes = Client.ResolveDependency<IPrototypeManager>();
            var documents = Client.ResolveDependency<DocumentParsingManager>();
            var resources = Client.ResolveDependency<IResourceManager>();
            var guidebook = CEntMan.System<GuidebookSystem>();
            var verbs = CEntMan.System<SharedVerbSystem>();
            var previousCulture = loc.DefaultCulture!;
            var rod = CEntMan.SpawnEntity(prototype, MapCoordinates.Nullspace);
            ProtoId<GuideEntryPrototype>? requestedGuide = null;
            void OnOpen(List<ProtoId<GuideEntryPrototype>> _, List<ProtoId<GuideEntryPrototype>>? roots,
                ProtoId<GuideEntryPrototype>? forceRoot, bool includeChildren, ProtoId<GuideEntryPrototype>? selected)
                => requestedGuide = selected;

            try
            {
                loc.SetCulture(CultureInfo.GetCultureInfo(culture));
                guidebook.OnGuidebookOpen += OnOpen;
                var help = (ExamineVerb) verbs.GetLocalVerbs(rod, guidebook.GetGuidebookUser(), typeof(ExamineVerb), force: true)
                    .Single(verb => verb.Text == Loc.GetString("guide-help-verb"));
                Assert.That(help.ClientExclusive && help.ShowOnExamineTooltip, Is.True);
                Assert.That(help.Icon, Is.Not.Null);
                Assert.That(help.Act, Is.Not.Null);
                help.Act!();

                var expectedGuide = new ProtoId<GuideEntryPrototype>("ArcaneFishingLegacyRod");
                Assert.That(requestedGuide, Is.EqualTo(expectedGuide));
                var children = prototypes.Index<GuideEntryPrototype>("Fishing").Children;
                Assert.That(children, Does.Contain(expectedGuide));
                var russian = culture == "ru-RU";
                AssertArticle(expectedGuide, title,
                    russian ? "Где взять удочку" : "Get a rod",
                    russian ? "Отдельная наживка не нужна." : "No separate bait is needed.");

                AssertArticle(expectedGuide, title,
                    russian ? "Как улучшить модульную поплавочную удочку" : "Upgrade a modular float rod",
                    russian ? "длина намотанной лески 75 м." : "loaded length is 75 m.",
                    russian ? "Достижения за вылов рыбы учитывают настоящие уловы рыбы, а не мусор и другие предметы." :
                        "Fish-catching achievements count successful catches of fish, not junk or other non-fish objects.");

                var bitrun = new ProtoId<GuideEntryPrototype>("ArcaneFishingBitrun");
                Assert.That(children, Does.Contain(bitrun));
                guidebook.OpenHelp([bitrun]);
                Assert.That(requestedGuide, Is.EqualTo(bitrun));
                AssertArticle(bitrun,
                    russian ? "Рыбалка в битране" : "Bitrunning: Fishing",
                    russian ? "Возвращение на станцию" : "Return to the station",
                    russian ? "Отключиться от аватара" : "Disconnect avatar",
                    russian ? "Ctrl+ЛКМ" : "Ctrl+left click",
                    russian ? "Ctrl+ПКМ по площадке" : "Ctrl+right click",
                    russian ? "двух обозначенных напольных площадок сдачи" : "two marked delivery floor tiles",
                    russian ? "Вернитесь через выход хижины" : "Use the cabin exit",
                    russian ? "дождитесь доставки физического ящика награды на станцию" : "wait for the physical reward crate to be delivered to the station",
                    russian ? "вернитесь живым в исходное тело через отмеченный выход хижины" : "return alive to your original body through the marked cabin exit",
                    russian ? "Отключение аватара или принудительная остановка сами по себе не дают зачтённого рейса." : "Disconnect avatar or a forced Stop alone earns no research receipt.",
                    russian ? "Остановить домен" : "Stop Domain",
                    russian ? "недоставленный кэш исчезают" : "an undelivered cache",
                    russian ? "охлаждение стандартного квантового сервера длится две минуты" : "the normal cooldown is two minutes",
                    russian ? "вместо рыбы иногда можно вытащить обычный мусор" : "you may sometimes reel in an ordinary discarded item instead of a fish",
                    russian ? "не засчитывается в цель из пяти рыб и рыболовный прогресс" : "does not count toward the five-fish objective or fish-catching progression",
                    russian ? "Пойманная рыба и мусор не переносятся." : "This does not export the fish or junk you caught.");
                AssertArticle(bitrun,
                    russian ? "Рыбалка в битране" : "Bitrunning: Fishing",
                    russian ? "Клавиатура в квантовой консоли" : "Keyboard on the quantum console",
                    russian ? "Нажмите и отпустите Enter на кнопке «Рыбалка»" : "Press and release Enter on the Fishing button",
                    russian ? "Нажмите и отпустите Enter на кнопке «Запуск»" : "Press and release Enter on the Deploy button",
                    russian ? "Скрытые водоёмы не становятся доступными целями клавиатурного запуска." :
                        "Undisclosed rows do not become keyboard deploy targets.",
                    russian ? "Enter в списке открывает или закрывает доступный прогноз, но не запускает домен." :
                        "Enter on the list opens or closes the available forecast; it never deploys.",
                    russian ? "Текущие назначения находятся в «Настройки → Управление»." :
                        "Your current controls are in Settings → Controls.",
                    russian ? "Дождь повышает активность клёва на 10% относительно сухой погоды в тот же местный час." :
                        "Rain raises bite activity by 10% compared with dry weather at the same local time.",
                    russian ? "пик по модели не гарантирует улов" : "a modeled peak does not guarantee a catch",
                    russian ? "единое игровое время UTC" : "one simulated UTC clock",
                    russian ? "начинается в 13:00 UTC" : "beginning at 13:00 UTC",
                    russian ? "Лоун Стар и Маддуотер находятся в одном центральном часовом поясе" : "Lone Star and Mudwater are both in Central time",
                    russian ? "прогноз будущего может ошибаться" : "a future forecast can be wrong");

                var rack = new ProtoId<GuideEntryPrototype>("ArcaneFishingLoadingRack");
                Assert.That(children, Does.Contain(rack));
                AssertArticle(rack,
                    russian ? "Хранилище рыболовных снастей" : "Fishing tackle stock",
                    russian ? "Собрать или изменить удочку" : "Assemble or change a rod",
                    russian ? "Снять в черновике" : "Remove in draft",
                    russian ? "фокус переходит на первую доступную строку" : "focuses its first available row",
                    russian ? "фокус остаётся на креплении" : "focus stays on the slot",
                    russian ? "ответ не вернёт его назад" : "the reply does not move it back",
                    russian ? "Новая деталь не ставится автоматически" : "No replacement is installed automatically");
            }
            finally
            {
                guidebook.OnGuidebookOpen -= OnOpen;
                Client.ResolveDependency<IUserInterfaceManager>().GetUIController<GuidebookUIController>().CloseGuidebook();
                CEntMan.DeleteEntity(rod);
                loc.SetCulture(previousCulture);
            }

            void AssertArticle(ProtoId<GuideEntryPrototype> id, string expectedTitle, string section, params string[] phrases)
            {
                var entry = prototypes.Index(id);
                Assert.That(Loc.GetString(entry.Name), Is.EqualTo(expectedTitle));
                var path = documents.ResolveDocumentPath(entry.Text);
                var expectedPath = culture == "ru-RU"
                    ? new ResPath($"/ServerInfo/_Arcane/Guidebook/ru-RU/{entry.Text.CanonPath["/ServerInfo/".Length..]}")
                    : entry.Text;
                Assert.That(path, Is.EqualTo(expectedPath));
                Assert.That(resources.ContentFileExists(path), Is.True);

                // Use the native resource-loaded parser; a true return alone can miss an inline
                // GuidebookError or a suffix that did not become visible controls.
                using var document = new Document();
                Assert.That(documents.TryAddMarkup(document, id), Is.True);
                var controls = Descendants(document).ToArray();
                Assert.That(controls.OfType<GuidebookError>(), Is.Empty);
                Assert.That(controls.OfType<Label>().Select(label => label.Text), Does.Contain(expectedTitle));
                Assert.That(controls.OfType<Label>().Select(label => label.Text), Does.Contain(section));
                var nodes = controls.OfType<RichTextLabel>().SelectMany(label => label.Nodes).ToArray();
                var body = string.Concat(nodes.Where(node => node.IsPlainText).Select(node => node.Value.StringValue));
                foreach (var phrase in phrases)
                    Assert.That(body, Does.Contain(phrase));
                var inHandBindings = id.Id switch
                {
                    "ArcaneFishingBitrun" => 2,
                    "ArcaneFishingLegacyRod" => 1,
                    _ => 0
                };
                Assert.That(nodes.Count(node => node.Name == "keybind" && !node.Closing &&
                    node.Value.TryGetString(out var binding) && binding == "ActivateItemInHand"),
                    Is.EqualTo(inHandBindings));
                if (id.Id == "ArcaneFishingBitrun")
                {
                    foreach (var action in new[] { "TryPullObject", "MovePulledObject", "TextSubmit", "TextCursorLeft",
                                 "TextCursorRight", "TextCursorUp", "TextCursorDown", "GuiTabNavigateNext",
                                 "GuiTabNavigatePrev", "TextTabComplete" })
                        Assert.That(nodes.Count(node => node.Name == "keybind" && !node.Closing &&
                            node.Value.TryGetString(out var binding) && binding == action), Is.EqualTo(1));
                }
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
