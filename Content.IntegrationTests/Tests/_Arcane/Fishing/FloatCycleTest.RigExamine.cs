#nullable enable
using Content.Arcane.Server.Fishing;
using Content.Arcane.Shared.Fishing;
using Content.Shared.Examine;

namespace Content.IntegrationTests.Tests._Arcane.Fishing;

public sealed partial class FloatCycleTest
{
    [Test]
    public async Task ExaminingFloatRigSeparatesPhysicalFitFromMeasuredCapacityAndRecommendation()
    {
        await Pair.CreateTestMap();
        try
        {
            await Arrange(longCast: true, rodPrototype: "ArcaneFishingRig");
            await Server.WaitAssertion(() =>
            {
                var examine = SEntMan.System<ExamineSystemShared>();
                string Text(EntityUid rod) => examine.GetExamineText(rod, _actor).ToString();

                Assert.That(Text(_rod), Does.Contain(Loc.GetString("fishing-rig-examine-float-parts")));

                var mono = AssembleMeasuredFloat("ArcaneFishingTackleReelOpenSpin");
                var starter = Text(_rod);
                Assert.That(starter, Does.Contain(Loc.GetString("fishing-rig-examine-float-supported")));
                Assert.That(starter, Does.Contain(Loc.GetString("fishing-rig-examine-float-range", ("min", 1d),
                    ("max", 2d), ("line", 0.9d), ("limit", 0.9d))));
                Assert.That(starter, Does.Contain(Loc.GetString("fishing-rig-examine-float-range-advice")));
                Assert.That(starter, Does.Not.Contain(Loc.GetString("fishing-rig-examine-float-capacity")));

                var body = SEntMan.System<FishingRigSystem>()
                    .GetInstalledPart(_rod, FishingRigSlot.Body)!.Value;
                InstallFloatPart(FishingRigSlot.Body, "ArcaneFishingBodyFloatTele", body);
                InstallFloatPart(FishingRigSlot.Line, "ArcaneFishingTackleLineFluorocarbon", mono);
                var unmeasured = Text(_rod);
                Assert.That(unmeasured, Does.Contain(Loc.GetString("fishing-rig-examine-float-capacity")));
                Assert.That(unmeasured, Does.Contain(Loc.GetString("fishing-rig-examine-float-range", ("min", 1d),
                    ("max", 3d), ("line", 2.7d), ("limit", 2.7d))));
                Assert.That(unmeasured, Does.Not.Contain(Loc.GetString("fishing-rig-examine-float-range-advice")));
                Assert.That(unmeasured, Does.Not.Contain(Loc.GetString("fishing-rig-examine-float-supported")));

                var stock = SSpawnAtPosition("FishingRod", SComp<TransformComponent>(_actor).Coordinates);
                Assert.That(Text(stock), Does.Not.Contain(Loc.GetString("fishing-rig-examine-float-parts")));
            });
        }
        finally
        {
            await Cleanup();
        }
    }
}
