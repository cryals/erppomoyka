using System.Globalization;
using System.Linq;
using Content.Client.Guidebook;
using Content.Client.Guidebook.Richtext;
using Content.Shared.Guidebook;
using Content.Shared.Verbs;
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
                Assert.That(prototypes.Index<GuideEntryPrototype>("Fishing").Children, Does.Contain(expectedGuide));

                var entry = prototypes.Index(expectedGuide);
                Assert.That(Loc.GetString(entry.Name), Is.EqualTo(title));
                var text = resources.ContentFileReadAllText(documents.ResolveDocumentPath(entry.Text));
                Assert.That(text, Does.Contain(title));
                using var document = new Document();
                Assert.That(documents.TryAddMarkup(document, text), Is.True);
            }
            finally
            {
                guidebook.OnGuidebookOpen -= OnOpen;
                CEntMan.DeleteEntity(rod);
                loc.SetCulture(previousCulture);
            }
        });
    }
}
