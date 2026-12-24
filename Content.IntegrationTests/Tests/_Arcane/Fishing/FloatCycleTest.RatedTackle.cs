#nullable enable
using Content.Arcane.Server.Fishing;
using Content.Arcane.Shared.Fishing;
using Content.Goobstation.Shared.Fishing.Components;

namespace Content.IntegrationTests.Tests._Arcane.Fishing;

public sealed partial class FloatCycleTest
{
    [Test]
    public async Task MeasuredCastKeepsTheStarterWeakLinkAndRequiresKnownSpoolCapacity()
    {
        await Pair.CreateTestMap();
        try
        {
            await Arrange(longCast: true, rodPrototype: "ArcaneFishingRig");
            await Server.WaitAssertion(() =>
            {
                var rigs = SEntMan.System<FishingRigSystem>();
                var mono = AssembleMeasuredFloat("ArcaneFishingTackleReelOpenSpin");
                Assert.That(rigs.TryCaptureFloatRig(_rod, out var starter), Is.True);
                Assert.That(starter.Balance.Line.SpoolM, Is.EqualTo(137.16).Within(1e-8));
                Assert.That(starter.Balance.LoadedLineM, Is.EqualTo(65));
                Assert.That(starter.Balance.LineOutsideRecommendation, Is.True,
                    "The 0.90 kgf starter line is below the 1.00 kgf recommendation, not forbidden.");
                Assert.That(starter.Balance.FailureLimitKgf, Is.EqualTo(0.90));

                InstallFloatPart(FishingRigSlot.Body, "ArcaneFishingBodyFloatTele", starter.Body);
                Assert.That(rigs.TryCaptureFloatRig(_rod, out var telescopic), Is.True);
                Assert.That(telescopic.Balance.Rod.LineMaxKgf, Is.EqualTo(3));
                Assert.That(telescopic.Balance.FailureLimitKgf, Is.EqualTo(0.90));
                Assert.That(telescopic.Balance.FloatCastTiles(0),
                    Is.EqualTo(7d * 6.5 / 4.5).Within(1e-8));

                var fluoro = InstallFloatPart(FishingRigSlot.Line, "ArcaneFishingTackleLineFluorocarbon", mono);
                Assert.That(rigs.GetInstalledPart(_rod, FishingRigSlot.Line), Is.EqualTo(fluoro));
                Assert.That(rigs.TryCaptureFloatRig(_rod, out _), Is.False,
                    "Physical fit and known line strength are not a measured reel-spool capacity.");
                Cast(_target);
                Assert.That(Cycle.GetState(_actor), Is.Null);
                Assert.That(SComp<FishingRodComponent>(_rod).FishingLure, Is.Null);

                // Refit the exact original Mono rather than synthesize a replacement.
                Assert.That(Hands.TryPickupAnyHand(_actor, mono, animate: false), Is.True);
                Assert.That(rigs.TryInstall(_actor, _rod, FishingRigSlot.Line, mono, fluoro), Is.True);
                Assert.That(rigs.GetInstalledPart(_rod, FishingRigSlot.Line), Is.EqualTo(mono));
                Cast(_target);
                Assert.That(Cycle.GetState(_actor)?.Phase, Is.EqualTo(FloatPhase.Cast));
                Assert.That(Cycle.GetMeasuredDragState(_actor)?.Click, Is.EqualTo(5),
                    "The exact 1.25 kgf reel settings still stop strictly under the original 0.90 kgf line limit.");
            });
            await WaitFor(FloatPhase.Nibble);
        }
        finally
        {
            await Cleanup();
        }
    }
}
