#nullable enable
using Content.Arcane.Server.Fishing;
using Content.Arcane.Shared.Fishing;
using Content.Goobstation.Shared.Fishing.Components;

namespace Content.IntegrationTests.Tests._Arcane.Fishing;

public sealed partial class FloatCycleTest
{
    [Test]
    public async Task OriginalAshTakesRatedAdvancedReelAndLineWithoutInventingCapacity()
    {
        await Pair.CreateTestMap();
        try
        {
            await Arrange(longCast:true,rodPrototype:"ArcaneFishingRig");
            await Server.WaitAssertion(() =>
            {
                var rigs=SEntMan.System<FishingRigSystem>();
                var mono=AssembleMeasuredFloat("ArcaneFishingTackleReelOpenSpin");
                Assert.That(rigs.TryCaptureFloatRig(_rod,out var starter),Is.True);
                Assert.That(SComp<FishingRodBodyComponent>(starter.Body).Grade,Is.EqualTo(1));
                var fine=InstallFloatPart(FishingRigSlot.Reel,"ArcaneFishingTackleReelFineSpin",starter.Reel);
                Assert.That(SComp<FishingTackleComponent>(fine).MinimumBodyGrade,Is.EqualTo(2));
                Assert.That(rigs.TryCaptureFloatRig(_rod,out var fast),Is.True);
                Assert.That(fast.Body,Is.EqualTo(starter.Body));
                Assert.That(fast.Line,Is.EqualTo(mono));
                Assert.That(fast.Balance.FailureLimitKgf,Is.EqualTo(starter.Balance.FailureLimitKgf).And.EqualTo(.9));
                Assert.That(fast.Balance.FloatCastTiles(0),Is.EqualTo(7));
                Assert.That(fast.Balance.LoadedLineM,Is.EqualTo(100));
                Assert.That(fast.Balance.RetrieveTilesPerSecond,Is.EqualTo(2.04).Within(1e-8));
                Assert.That(fast.Balance.ApplyDrag(1.0,4,8).Failure,Is.EqualTo(FishingRodFailure.Line));
                // No new braid Float exception: the exact same candidate still
                // requires the authored Tele+Fine pair for the Float technique.
                var braid=SSpawnAtPosition("ArcaneFishingTackleLineBraid",SComp<TransformComponent>(_actor).Coordinates);
                Assert.That(Hands.TryPickupAnyHand(_actor,braid,animate:false),Is.True);
                Assert.That(rigs.TryInstall(_actor,_rod,FishingRigSlot.Line,braid,mono),Is.False);
                Assert.That(Hands.TryDrop(_actor,braid),Is.True);

                var rear=InstallFloatPart(FishingRigSlot.Reel,"ArcaneFishingTackleReelRearSpin",fine);
                Assert.That(rigs.GetInstalledPart(_rod,FishingRigSlot.Reel),Is.EqualTo(rear));
                Assert.That(rigs.TryCaptureFloatRig(_rod,out _),Is.False,"A physically fitted new reel does not invent a capacity for the old line.");
                Cast(_target);
                Assert.That(Cycle.GetState(_actor),Is.Null);
                Assert.That(SComp<FishingRodComponent>(_rod).FishingLure,Is.Null);

                var thick=InstallFloatPart(FishingRigSlot.Line,"ArcaneFishingTackleLineMono018",mono);
                Assert.That(rigs.TryCaptureFloatRig(_rod,out var rated),Is.True);
                Assert.That(rated.Body,Is.EqualTo(starter.Body));
                Assert.That(rated.Reel,Is.EqualTo(rear));
                Assert.That(rated.Line,Is.EqualTo(thick));
                Assert.That(rated.Balance.LoadedLineM,Is.EqualTo(75));
                Assert.That(rated.Balance.FailureLimitKgf,Is.EqualTo(1.4));
                Assert.That(rated.Balance.Rod.LineMaxKgf,Is.EqualTo(2));
                Assert.That(rated.Balance.FloatCastTiles(0),Is.EqualTo(7));
                Assert.That(rated.Balance.RetrieveTilesPerSecond,Is.EqualTo(2.38).Within(1e-8));
                Cast(_target);
                Assert.That(Cycle.GetState(_actor)?.Phase,Is.EqualTo(FloatPhase.Cast));
                Assert.That(Cycle.GetMeasuredDragState(_actor)?.Click,Is.EqualTo(5));
            });
            await WaitFor(FloatPhase.Nibble);
        }
        finally { await Cleanup(); }
    }
}
