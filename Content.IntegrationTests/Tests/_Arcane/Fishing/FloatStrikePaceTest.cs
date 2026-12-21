using System.Linq;
using Content.Arcane.Shared.Fishing;

namespace Content.IntegrationTests.Tests._Arcane.Fishing;

[TestOf(typeof(FloatStrikeTiming))]
public sealed class FloatStrikePaceTest
{
    [TestCase(0f)]
    [TestCase(0.5f)]
    [TestCase(1f)]
    public void RaritySpeedsUpTheSameTwoHitsWithoutAReactionLock(float skill)
    {
        var minimum = 0.325f - 0.049f * skill;
        var maximum = 0.675f + 0.049f * skill;
        var start = TimeSpan.FromSeconds(31);
        var previousDuration = TimeSpan.MaxValue;

        foreach (var rarity in Enum.GetValues<FloatStrikeRarity>())
        {
            var duration = FloatStrikeTiming.DurationFor(rarity);
            Assert.That(duration, Is.LessThan(previousDuration));
            previousDuration = duration;
            var end = start + duration;
            var runs = new List<int>();
            var currentRun = 0;

            for (var elapsed = 0; elapsed < (int) duration.TotalMilliseconds; elapsed++)
            {
                var time = start + TimeSpan.FromMilliseconds(elapsed);
                var sample = FloatStrikeTiming.Sample(time, start, end);
                if (elapsed % 250 == 0)
                    Assert.That(FloatStrikeTiming.Sample(time, start, end), Is.EqualTo(sample));

                var (min, max) = FloatStrikeTiming.SampleZone(time, start, minimum, maximum);
                Assert.That(max - min, Is.EqualTo(maximum - minimum).Within(0.000001f));
                if (!FloatStrikeTiming.IsInside(sample.Position, min, max))
                {
                    if (currentRun == 0)
                        continue;

                    runs.Add(currentRun);
                    currentRun = 0;
                    continue;
                }

                Assert.That(sample.MovingRight, Is.EqualTo(runs.Count == 0));
                currentRun++;
            }

            Assert.That(currentRun, Is.Zero, "Both passes must clear the target before the deadline.");
            Assert.That(runs, Has.Count.EqualTo(2));
            Assert.That(runs.Min(), Is.GreaterThanOrEqualTo(940), "Even legendary fish leave about one second per pass.");
        }

        Assert.That(FloatStrikeTiming.DurationFor(FloatStrikeRarity.Common), Is.EqualTo(TimeSpan.FromSeconds(5.55)));
        Assert.That(FloatStrikeTiming.Sample(start + TimeSpan.FromSeconds(3), start,
            start + FloatStrikeTiming.NibbleDuration).Position, Is.EqualTo(0.92f));
        Assert.That(FloatStrikeTiming.IsInside(FloatStrikeTiming.Sample(start, start, start).Position, minimum, maximum),
            Is.False);
    }

    [Test]
    public void TargetMovesOnAbsoluteTimeWithoutScalingToRarity()
    {
        const float minimum = 0.325f;
        const float maximum = 0.675f;
        var start = TimeSpan.FromSeconds(31);
        var commonEnd = start + FloatStrikeTiming.DurationFor(FloatStrikeRarity.Common);
        var legendaryEnd = start + FloatStrikeTiming.DurationFor(FloatStrikeRarity.Legendary);
        var quarterPeriod = start + TimeSpan.FromSeconds(1.2);
        var threeQuarters = start + TimeSpan.FromSeconds(3.6);

        Assert.That(FloatStrikeTiming.SampleZone(start, start, minimum, maximum),
            Is.EqualTo((minimum, maximum)));
        Assert.That(FloatStrikeTiming.SampleZone(start - TimeSpan.FromSeconds(1), start, minimum, maximum),
            Is.EqualTo((minimum, maximum)));
        Assert.That(FloatStrikeTiming.Sample(quarterPeriod, start, commonEnd).Position,
            Is.LessThan(FloatStrikeTiming.Sample(quarterPeriod, start, legendaryEnd).Position));

        var right = FloatStrikeTiming.SampleZone(quarterPeriod, start, minimum, maximum);
        var left = FloatStrikeTiming.SampleZone(threeQuarters, start, minimum, maximum);
        Assert.That(right.Min - minimum, Is.EqualTo(0.064f).Within(0.000001f));
        Assert.That(right.Max - maximum, Is.EqualTo(0.064f).Within(0.000001f));
        Assert.That(left.Min - minimum, Is.EqualTo(-0.064f).Within(0.000001f));
        Assert.That(left.Max - maximum, Is.EqualTo(-0.064f).Within(0.000001f));
    }
}
