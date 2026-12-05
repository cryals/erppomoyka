using System.Globalization;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.FixedPoint;
using Robust.Shared.Console;

namespace Content.IntegrationTests.Tests._Arcane;

public sealed class AddReagentCultureTest : GameTest
{
    [TestCase("en-US", "0.5")]
    [TestCase("en-US", "0,5")]
    [TestCase("ru-RU", "0.5")]
    [TestCase("ru-RU", "0,5")]
    public async Task AcceptsEitherDecimalSeparator(string culture, string quantity)
    {
        await Server.WaitAssertion(() =>
        {
            var originalCulture = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
                var beaker = SSpawn("Beaker");
                var solutions = SEntMan.System<SharedSolutionContainerSystem>();
                Assert.That(solutions.TryGetSolution(beaker, "beaker", out var solution), Is.True);

                var console = Server.ResolveDependency<IConsoleHost>();
                console.ExecuteCommand($"addreagent {SEntMan.GetNetEntity(beaker)} beaker Water {quantity}");

                Assert.That(solution!.Value.Comp.Solution.GetTotalPrototypeQuantity("Water"),
                    Is.EqualTo(FixedPoint2.New(0.5f)));
            }
            finally
            {
                CultureInfo.CurrentCulture = originalCulture;
            }
        });
    }
}
