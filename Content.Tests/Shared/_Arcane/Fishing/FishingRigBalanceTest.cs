using System;
using Content.Arcane.Shared.Fishing;
using NUnit.Framework;

namespace Content.Tests.Shared._Arcane.Fishing;

[TestFixture]
public sealed class FishingRigBalanceTest
{
    private const string Ash = "ArcaneFishingBodyWood";
    private const string Tele = "ArcaneFishingBodyFloatTele";
    private const string Reel = "ArcaneFishingTackleReelOpenSpin";
    private const string Mono = "ArcaneFishingTackleLineMono";
    private const string Braid = "ArcaneFishingTackleLineBraid";

    [Test]
    public void StarterStaysCalibratedToExistingRangeAndPickup()
    {
        var rig = FishingGearWikiRatings.Resolve(Ash, Reel, Mono)!.Value;
        Assert.That(rig.Line.SpoolM, Is.EqualTo(137.16).Within(1e-8));
        Assert.That(rig.LoadedLineM, Is.EqualTo(65));
        Assert.That(rig.FloatCastTiles(0), Is.EqualTo(7));
        Assert.That(rig.FloatCastTiles(1), Is.EqualTo(9));
        Assert.That(rig.RetrieveTilesPerSecond, Is.EqualTo(1.7));
        Assert.That(rig.LineOutsideRecommendation, Is.True);
        Assert.That(rig.CheckCastLoad(5), Is.EqualTo(FishingCastLoad.Unknown));
    }

    [TestCase(Mono, 0.90)]
    [TestCase(Braid, 1.80)]
    [TestCase("ArcaneFishingTackleLineFluorocarbon", 2.70)]
    public void BasicRetailSpoolUsesMetresButPreservesTheQuotedTestLoad(string lineId, double testKgf)
    {
        var line = FishingGearWikiRatings.Line(lineId)!.Value;
        Assert.That(line.SpoolM, Is.EqualTo(137.16).Within(1e-8));
        Assert.That(line.BreakKgf, Is.EqualTo(testKgf));
    }

    [Test]
    public void MoreDragIsNotAlwaysAnUpgrade()
    {
        var weak = FishingGearWikiRatings.Resolve(Ash, Reel, Mono)!.Value;
        Assert.That(weak.HighestSafeDragClick(5), Is.EqualTo(3));
        Assert.That(weak.ApplyDrag(2, 3, 5), Is.EqualTo(new FishingDragResponse(0.75, true, FishingRodFailure.None)));
        Assert.That(weak.ApplyDrag(2, 5, 5).Failure, Is.EqualTo(FishingRodFailure.Line));

        // Braid isn't Float-compatible: this is a measured Bottom comparison, not a fit check.
        var strong = FishingGearWikiRatings.Resolve(Ash, Reel, Braid)!.Value;
        Assert.That(strong.FailureLimitKgf, Is.EqualTo(1.8));
        Assert.That(strong.HighestSafeDragClick(5), Is.EqualTo(5));
        Assert.That(strong.ApplyDrag(2, 5, 5), Is.EqualTo(new FishingDragResponse(1.25, true, FishingRodFailure.None)));
    }

    [Test]
    public void ChangingBlankDoesNotIncreaseLineLimitButExtendsFloatCast()
    {
        var baseline = FishingGearWikiRatings.Resolve(Ash, Reel, Mono)!.Value;
        var longer = FishingGearWikiRatings.Resolve(Tele, Reel, Mono)!.Value;
        Assert.That(longer.Rod.LineMaxKgf, Is.GreaterThan(baseline.Rod.LineMaxKgf));
        Assert.That(longer.FailureLimitKgf, Is.EqualTo(baseline.FailureLimitKgf));
        Assert.That(longer.FloatCastTiles(0), Is.EqualTo(7d * 6.5 / 4.5).Within(1e-8));
    }

    [Test]
    public void CriticalLoadDoesNotGetRecommendedAtEquality()
    {
        var rig = new FishingRigBalance(new(4.5, 1, 2), new(4, 50, 5.5),
            new(FishingLineMaterial.Mono, 0.20, 3, 150), 65);
        Assert.That(rig.HighestSafeDragClick(4), Is.EqualTo(1));
        Assert.That(rig.ApplyDrag(2, 2, 4).Failure, Is.EqualTo(FishingRodFailure.Rod));
        Assert.That(rig.ApplyDrag(1.99, 2, 4).Failure, Is.EqualTo(FishingRodFailure.None));
    }

    [Test]
    public void UnknownGearDoesNotInheritStarterNumbers()
    {
        Assert.That(FishingGearWikiRatings.Resolve("ArcaneFishingBodyBluespace", Reel, Mono), Is.Null);
        var fl = FishingGearWikiRatings.Resolve(Ash, Reel, "ArcaneFishingTackleLineFluorocarbon")!.Value;
        Assert.That(fl.LoadedLineM, Is.Null);
        Assert.That(fl.FloatCastTiles(0), Is.Null);
        Assert.That(fl.FailureLimitKgf, Is.EqualTo(2));
    }

    [Test]
    public void CastingReelRetrievesFasterWithoutImprovingLineStrength()
    {
        const string spin = "ArcaneFishingBodyReinforced";
        var before = FishingGearWikiRatings.Resolve(spin, Reel, Mono)!.Value;
        var after = FishingGearWikiRatings.Resolve(spin, "ArcaneFishingTackleReelLowCast", Mono)!.Value;
        Assert.That(after.Reel.GearRatio, Is.EqualTo(7.4));
        Assert.That(after.LoadedLineM, Is.EqualTo(100));
        Assert.That(after.RetrieveTilesPerSecond, Is.EqualTo(2.04).Within(1e-8));
        Assert.That(after.FailureLimitKgf, Is.EqualTo(before.FailureLimitKgf));
        Assert.That(after.HighestSafeDragClick(5), Is.LessThan(before.HighestSafeDragClick(5)));
    }

    [Test]
    public void RearDragPairUsesOnlyTheExactMeasuredSpoolRow()
    {
        const string rear = "ArcaneFishingTackleReelRearSpin";
        const string thicker = "ArcaneFishingTackleLineMono018";
        var pair = FishingGearWikiRatings.Resolve(Tele, rear, thicker)!.Value;
        Assert.That(pair.Reel, Is.EqualTo(new FishingReelRating(2, 70, 5.8)));
        Assert.That(pair.Line.DiameterMm, Is.EqualTo(0.18));
        Assert.That(pair.Line.BreakKgf, Is.EqualTo(1.40));
        Assert.That(pair.Line.SpoolM, Is.EqualTo(137.16).Within(1e-8));
        Assert.That(pair.LoadedLineM, Is.EqualTo(75));
        Assert.That(pair.FailureLimitKgf, Is.EqualTo(1.40));
        Assert.That(pair.LineOutsideRecommendation, Is.False);
        Assert.That(pair.RetrieveTilesPerSecond, Is.EqualTo(2.38).Within(1e-8));
        Assert.That(pair.HighestSafeDragClick(8), Is.EqualTo(5));
        Assert.That(pair.ApplyDrag(1.40, 5, 8).SpoolSlips, Is.True);
        Assert.That(pair.ApplyDrag(1.40, 6, 8).Failure, Is.EqualTo(FishingRodFailure.Line));
        Assert.That(FishingGearWikiRatings.Resolve(Tele, rear, Mono)!.Value.LoadedLineM, Is.Null);
        Assert.That(FishingGearWikiRatings.Resolve(Tele, Reel, thicker)!.Value.LoadedLineM, Is.Null);
        Assert.That(FishingGearWikiRatings.Resolve(Tele, "ArcaneFishingTackleReelFineSpin", thicker)!.Value.LoadedLineM, Is.Null);
        var old = FishingGearWikiRatings.Resolve(Tele, "ArcaneFishingTackleReelFineSpin", Mono)!.Value;
        Assert.That(old.LoadedLineM, Is.EqualTo(100));
        Assert.That(old.FailureLimitKgf, Is.EqualTo(0.90));
    }

    [Test]
    public void QuantityInputsDoNotSilentlyTurnInvalidValuesIntoNumbers()
    {
        var rig = FishingGearWikiRatings.Resolve(Ash, Reel, Mono)!.Value;
        Assert.That(rig.FloatCastTiles(double.NaN), Is.Null);
        Assert.That(rig.CheckCastLoad(double.PositiveInfinity), Is.EqualTo(FishingCastLoad.Unknown));
        Assert.Throws<ArgumentOutOfRangeException>(() => rig.ApplyDrag(double.NaN, 1, 5));
        Assert.Throws<ArgumentOutOfRangeException>(() => rig.DragKgf(6, 5));
    }

    [TestCase(6.99, FishingCastLoad.TooLight)]
    [TestCase(7, FishingCastLoad.Rated)]
    [TestCase(21, FishingCastLoad.Rated)]
    [TestCase(21.01, FishingCastLoad.TooHeavy)]
    public void MeasuredCastingTestUsesTerminalMass(double massG, FishingCastLoad expected)
    {
        var rating = FishingGearWikiRatings.Rod("ArcaneFishingBodyReinforced")!.Value;
        var rig = new FishingRigBalance(rating, new(1.25, 50, 5.5),
            new(FishingLineMaterial.Mono, 0.12, 0.90, 150), 65);
        Assert.That(rig.CheckCastLoad(massG), Is.EqualTo(expected));
    }
}
