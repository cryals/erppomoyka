#nullable enable
using Content.Arcane.Server.Fishing;
using Content.Arcane.Shared.Fishing;
using Content.Goobstation.Shared.Fishing.Components;

namespace Content.IntegrationTests.Tests._Arcane.Fishing;

public sealed partial class FloatCycleTest
{
    [Test]
    public async Task StarterModularRigNeedsARealMountedFloatToCast()
    {
        await Pair.CreateTestMap();
        try
        {
            await Arrange(rodPrototype: "ArcaneFishingRig");
            await Server.WaitAssertion(() =>
            {
                InstallFloatPart(FishingRigSlot.Body, "ArcaneFishingBodyWood");
                InstallFloatPart(FishingRigSlot.Reel, "ArcaneFishingTackleReelOpenSpin");
                InstallFloatPart(FishingRigSlot.Line, "ArcaneFishingTackleLineMono");
                InstallFloatPart(FishingRigSlot.Terminal, "ArcaneFishingTackleHookBarbed");
                var rig = SEntMan.System<FishingRigSystem>();
                Assert.That(rig.GetInstalledPart(_rod, FishingRigSlot.Float), Is.Null);

                var rod = SComp<FishingRodComponent>(_rod);
                Cast(_target);
                Assert.That(rod.FishingLure, Is.Null);
                Assert.That(Cycle.GetState(_actor), Is.Null);

                var pear = InstallFloatPart(FishingRigSlot.Float, "ArcaneFishingTackleFloatPear");
                Assert.That(rig.GetInstalledPart(_rod, FishingRigSlot.Float), Is.EqualTo(pear));
                Cast(_target);
                Assert.That(rod.FishingLure, Is.Not.Null);
                Assert.That(Cycle.GetState(_actor)?.Phase, Is.EqualTo(FloatPhase.Cast));
            });
        }
        finally
        {
            await Cleanup();
        }
    }
}
