using Content.Arcane.Shared.Fishing;

namespace Content.IntegrationTests.Tests._Arcane.Fishing;

public sealed class MeasuredFloatFightPressureTest
{
    [Test]
    public void BoundedBurstsCannotBeSampledAwayBySlowUpdates()
    {
        // In the live system a .5 s or 1 s tick supplies the same accepted .15 s step.
        // Over 20 such updates, all 3 simulated seconds must still contribute their pulses.
        var burstElapsed = 0d;
        var steadyElapsed = 0d;
        var burst = 0f;
        var steady = 0f;
        for (var i = 0; i < 20; i++)
        {
            burst += MeasuredFloatFightPressure.Advance(MeasuredFloatFightPattern.Burst, ref burstElapsed, 0.15f);
            steady += MeasuredFloatFightPressure.Advance(MeasuredFloatFightPattern.Sustained, ref steadyElapsed, 0.15f);
        }

        Assert.That(burstElapsed, Is.EqualTo(3).Within(0.00001));
        Assert.That(steadyElapsed, Is.EqualTo(burstElapsed));
        Assert.That(burst, Is.EqualTo(0.135f).Within(0.00001f));
        Assert.That(steady, Is.EqualTo(burst).Within(0.00001f));
    }

    [Test]
    public void StationaryClockDoesNotAdvanceAndBurstOverlapIsIntegrated()
    {
        var elapsed = 0d;
        Assert.That(MeasuredFloatFightPressure.Advance(MeasuredFloatFightPattern.Burst, ref elapsed, 0f), Is.Zero);
        Assert.That(elapsed, Is.Zero);
        Assert.That(MeasuredFloatFightPressure.Advance(MeasuredFloatFightPattern.Burst, ref elapsed, 0.15f),
            Is.EqualTo(0.027f).Within(0.00001f));
        Assert.That(MeasuredFloatFightPressure.Advance(MeasuredFloatFightPattern.Burst, ref elapsed, 0.15f),
            Is.EqualTo(0.018f).Within(0.00001f));
        Assert.That(MeasuredFloatFightPressure.Advance(MeasuredFloatFightPattern.Burst, ref elapsed, 0.15f),
            Is.EqualTo(0f).Within(0.00001f));
    }
}
