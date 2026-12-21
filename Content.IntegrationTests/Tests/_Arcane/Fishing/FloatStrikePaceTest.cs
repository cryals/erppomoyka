using System.Linq;
using Content.Arcane.Shared.Fishing;

namespace Content.IntegrationTests.Tests._Arcane.Fishing;

[TestOf(typeof(FloatStrikeTiming))]
public sealed class FloatStrikePaceTest
{
    [Test]
    public void RaritySpeedsUpTheSameTwoHitsWithoutAReactionLock()
    {
        const float minimum = 0.325f;
        const float maximum = 0.675f;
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

                if (!FloatStrikeTiming.IsInside(sample.Position, minimum, maximum))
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
            Assert.That(runs.Min(), Is.GreaterThanOrEqualTo(979), "Even legendary fish leave about one second per pass.");
        }

        Assert.That(FloatStrikeTiming.DurationFor(FloatStrikeRarity.Common), Is.EqualTo(TimeSpan.FromSeconds(5.55)));
        Assert.That(FloatStrikeTiming.Sample(start + TimeSpan.FromSeconds(3), start,
            start + FloatStrikeTiming.NibbleDuration).Position, Is.EqualTo(0.92f));
        Assert.That(FloatStrikeTiming.IsInside(FloatStrikeTiming.Sample(start, start, start).Position, minimum, maximum),
            Is.False);
    }
}
