// SPDX-License-Identifier: AGPL-3.0-or-later
using Content.Arcane.Shared.Fishing;
using NUnit.Framework;

namespace Content.Tests.Shared._Arcane.Fishing;

[TestFixture]
public sealed class MeasuredFloatLoadDemandTest
{
    [Test]
    public void AuthoredDifficultyScalesSameDemandWithoutChangingStarterOrWeakestLink()
    {
        foreach (var difficulty in new[] {0.0f, 0.021f, 0.026f, float.NaN, float.PositiveInfinity})
            Assert.That(MeasuredFloatLoadDemand.ScaleForDifficulty(difficulty), Is.EqualTo(1d));
        Assert.That(MeasuredFloatLoadDemand.ScaleForDifficulty(0.029f), Is.EqualTo(1.18).Within(1e-6));
        Assert.That(MeasuredFloatLoadDemand.ScaleForDifficulty(0.031f), Is.EqualTo(1.30).Within(1e-6));
        Assert.That(MeasuredFloatLoadDemand.ScaleForDifficulty(0.033f), Is.EqualTo(1.42).Within(1e-6));
        Assert.That(MeasuredFloatLoadDemand.ScaleForDifficulty(0.034f), Is.EqualTo(1.48).Within(1e-6));
        Assert.That(MeasuredFloatLoadDemand.ScaleForDifficulty(0.036f), Is.EqualTo(1.60).Within(1e-6));
        Assert.That(MeasuredFloatLoadDemand.ScaleForDifficulty(1.0f), Is.EqualTo(1.60).Within(1e-6));
        Assert.That(MeasuredFloatLoadDemand.Kgf(0.65f,1d),Is.EqualTo(0.90*0.65/0.95).Within(1e-6));
        var demand=MeasuredFloatLoadDemand.Kgf(1.2f,1.6);
        Assert.That(demand, Is.EqualTo(1.818947).Within(1e-6));

        var weak = FishingGearWikiRatings.Resolve("ArcaneFishingBodyFloatTele", "ArcaneFishingTackleReelFineSpin", "ArcaneFishingTackleLineMono")!.Value;
        var strong = FishingGearWikiRatings.Resolve("ArcaneFishingBodyFloatTele", "ArcaneFishingTackleReelFineSpin", "ArcaneFishingTackleLineBraid")!.Value;
        Assert.That(weak.ApplyDrag(demand,4,8).Failure,Is.EqualTo(FishingRodFailure.Line));
        Assert.That(strong.ApplyDrag(demand,4,8),Is.EqualTo(new FishingDragResponse(1.1,true,FishingRodFailure.None)));
        Assert.That(strong.ApplyDrag(demand,7,8).Failure,Is.EqualTo(FishingRodFailure.Line));
        Assert.That(strong.HighestSafeDragClick(8),Is.EqualTo(6));
    }
}
