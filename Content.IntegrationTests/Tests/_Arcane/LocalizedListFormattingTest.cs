using System.Globalization;
using Content.Shared.Localizations;

namespace Content.IntegrationTests.Tests._Arcane;

public sealed class LocalizedListFormattingTest : GameTest
{
    [TestCase("en-US", "A and B", "A, B, and C", "A or B", "A, B, or C")]
    [TestCase("ru-RU", "A и B", "A, B и C", "A или B", "A, B или C")]
    public async Task FormatsListsForActiveCulture(string culture, string andPair, string andMany, string orPair, string orMany)
    {
        await Server.WaitAssertion(() =>
        {
            var loc = Server.ResolveDependency<ILocalizationManager>();
            var originalCulture = loc.DefaultCulture!;
            try
            {
                loc.SetCulture(CultureInfo.GetCultureInfo(culture));

                Assert.Multiple(() =>
                {
                    Assert.That(ContentLocalizationManager.FormatList([]), Is.Empty);
                    Assert.That(ContentLocalizationManager.FormatList(["A"]), Is.EqualTo("A"));
                    Assert.That(ContentLocalizationManager.FormatList(["A", "B"]), Is.EqualTo(andPair));
                    Assert.That(ContentLocalizationManager.FormatList(["A", "B", "C"]), Is.EqualTo(andMany));

                    Assert.That(ContentLocalizationManager.FormatListToOr([]), Is.Empty);
                    Assert.That(ContentLocalizationManager.FormatListToOr(["A"]), Is.EqualTo("A"));
                    Assert.That(ContentLocalizationManager.FormatListToOr(["A", "B"]), Is.EqualTo(orPair));
                    Assert.That(ContentLocalizationManager.FormatListToOr(["A", "B", "C"]), Is.EqualTo(orMany));
                });
            }
            finally
            {
                loc.SetCulture(originalCulture);
            }
        });
    }
}
