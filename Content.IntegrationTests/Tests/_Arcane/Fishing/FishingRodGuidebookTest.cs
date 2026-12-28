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
                    russian ? "длина намотанной лески 75 м." : "loaded length is 75 m.");

                var bitrun = new ProtoId<GuideEntryPrototype>("ArcaneFishingBitrun");
                Assert.That(children, Does.Contain(bitrun));
                guidebook.OpenHelp([bitrun]);
                Assert.That(requestedGuide, Is.EqualTo(bitrun));
                AssertArticle(bitrun,
                    russian ? "Рыбалка в битране" : "Bitrunning: Fishing",
                    russian ? "Возвращение на станцию" : "Return to the station",
                    russian ? "Отключиться от аватара" : "Disconnect avatar");
                AssertArticle(bitrun,
                    russian ? "Рыбалка в битране" : "Bitrunning: Fishing",
                    russian ? "Клавиатура в квантовой консоли" : "Keyboard on the quantum console",
                    russian ? "Нажмите и отпустите Enter на кнопке «Рыбалка»" : "Press and release Enter on the Fishing button",
                    russian ? "Нажмите и отпустите Enter на кнопке «Запуск»" : "Press and release Enter on the Deploy button",
                    russian ? "Скрытые водоёмы не становятся доступными целями клавиатурного запуска." :
                        "Undisclosed rows do not become keyboard deploy targets.",
                    russian ? "Enter в списке открывает или закрывает доступный прогноз, но не запускает домен." :
                        "Enter on the list opens or closes the available forecast; it never deploys.");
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
                Assert.That(nodes.Count(node => node.Name == "keybind" && !node.Closing &&
                    node.Value.TryGetString(out var binding) && binding == "ActivateItemInHand"),
                    Is.EqualTo(id.Id == "ArcaneFishingBitrun" ? 2 : 1));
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
