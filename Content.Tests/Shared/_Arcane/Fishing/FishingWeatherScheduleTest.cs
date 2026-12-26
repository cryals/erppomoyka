using System;
using System.Collections.Generic;
using System.Linq;
using Content.Arcane.Shared.Fishing.Weather;
using NUnit.Framework;

namespace Content.Tests.Shared._Arcane.Fishing;

[TestFixture]
public sealed class FishingWeatherScheduleTest
{
    private static readonly FishingWeatherPattern Clear =
        new(FishingWeather.Clear, 60, new[] { 0.4, 1.4, 0.4 }, new[] { 0.2, 0.6, 0.2 });
    private static readonly FishingWeatherPattern Overcast =
        new(FishingWeather.Overcast, 40, new[] { 0.5, 1.2, 0.4 }, new[] { 0.3, 0.4, 0.3 });

    [Test]
    public void MidnightAndDaylightBoundaries()
    {
        var p = new FishingWeatherSchedule("LoneStarLake", 24, 1380, 360, 1140, 240, new[] { Clear });
        var before = p.GetConditions(TimeSpan.FromMinutes(1) - TimeSpan.FromTicks(1), 4);
        var midnight = p.GetConditions(TimeSpan.FromMinutes(1), 4);
        Assert.That(before.LocalTime.Day, Is.Zero);
        Assert.That(midnight.LocalTime, Is.EqualTo(new FishingLocalTime(1, 0)));
        Assert.That(midnight.BiteMultiplier, Is.EqualTo(before.BiteMultiplier).Within(1e-6));
        Assert.That(p.GetConditions(TimeSpan.FromMinutes(7), 4).Daylight, Is.True);
        Assert.That(p.GetConditions(TimeSpan.FromMinutes(20), 4).Daylight, Is.False);
    }

    [Test]
    public void InterpolationKeepsPositiveBaseline()
    {
        var p = Standard();
        Assert.That(p.GetConditions(TimeSpan.FromMinutes(3), 9).BiteMultiplier, Is.EqualTo(0.9).Within(1e-9));
        Assert.That(p.GetConditions(TimeSpan.FromMinutes(6), 9).BiteMultiplier, Is.EqualTo(1.4).Within(1e-9));
        Assert.That(Enumerable.Range(0, 1440)
            .Select(i => p.GetConditions(TimeSpan.FromSeconds(i), 9).BiteMultiplier).Min(), Is.Positive);
    }

    [Test]
    public void ForecastPeakAndWindowsUseTheSameCurve()
    {
        var p = Standard();
        var now = TimeSpan.FromMinutes(1);
        var f = p.GetForecast(now, 37, 3);
        Assert.That(f.Current, Is.EqualTo(p.GetConditions(now, 37)));
        Assert.That(f.WeatherWindows.Count, Is.EqualTo(4));
        Assert.That(f.WeatherWindows[1].Start, Is.EqualTo(f.WeatherWindows[0].End));
        Assert.That(f.NextPeak, Is.EqualTo(p.GetConditions(TimeSpan.FromMinutes(6), 37)));
    }

    [Test]
    public void FlatCurveHasNoFabricatedPeak()
    {
        var flat = Clear with { DayBite = new[] { 0.8, 0.8 }, NightBite = new[] { 0.8, 0.8 } };
        var p = new FishingWeatherSchedule("LoneStarLake", 24, 360, 360, 1080, 240, new[] { flat });
        Assert.That(p.GetForecast(TimeSpan.Zero, 37).NextPeak, Is.Null);
    }

    [Test]
    public void QueryOrderAndInstanceDoNotAffectTheSchedule()
    {
        var a = new FishingWeatherSchedule("LoneStarLake", 36, 420, 365, 1160, 240, new[] { Clear, Overcast });
        var b = new FishingWeatherSchedule("LoneStarLake", 36, 420, 365, 1160, 240, new[] { Overcast, Clear });
        var t = TimeSpan.FromSeconds(1707);
        var first = a.GetForecast(t, 0x4abcUL);
        _ = b.GetConditions(t + TimeSpan.FromHours(2), 0x4abcUL);
        var next = b.GetForecast(t, 0x4abcUL);
        Assert.That(next.Current, Is.EqualTo(first.Current));
        Assert.That(next.NextPeak, Is.EqualTo(first.NextPeak));
        Assert.That(next.WeatherWindows, Is.EqualTo(first.WeatherWindows));
    }

    [Test]
    public void WaterwaysCanHaveDifferentClockAndBite()
    {
        var texas = new FishingWeatherSchedule("LoneStarLake", 36, 420, 365, 1160, 240, new[] { Clear, Overcast });
        var czech = new FishingWeatherSchedule("LesniVilaFishery", 49, 310, 305, 1250, 180, new[] { Clear, Overcast });
        var t = TimeSpan.FromMinutes(37);
        Assert.That(texas.GetConditions(t, 420).LocalTime.Day, Is.EqualTo(1));
        Assert.That(czech.GetConditions(t, 420).LocalTime.Day, Is.Zero);
        Assert.That(texas.GetConditions(t, 420).BiteMultiplier, Is.Not.EqualTo(czech.GetConditions(t, 420).BiteMultiplier));
    }

    [Test]
    public void InvalidConfigurationFailsFast()
    {
        Assert.That(() => new FishingWeatherSchedule("", 36, 420, 365, 1160, 240, new[] { Clear }), Throws.ArgumentException);
        Assert.That(() => new FishingWeatherSchedule("A", 0, 420, 365, 1160, 240, new[] { Clear }),
            Throws.TypeOf<ArgumentOutOfRangeException>());
        Assert.That(() => new FishingWeatherSchedule("A", 36, 420, 1160, 365, 240, new[] { Clear }), Throws.ArgumentException);
        Assert.That(() => new FishingWeatherSchedule("A", 36, 420, 365, 1160, 119, new[] { Clear }),
            Throws.TypeOf<ArgumentOutOfRangeException>());
        Assert.That(() => new FishingWeatherSchedule("A", 36, 420, 365, 1160, 240,
            new[] { Clear with { DayBite = new[] { 0.0, double.NaN } } }), Throws.ArgumentException);
    }

    [Test]
    public void CachePreservesExactCurrentAndInvalidatesAtMinuteOrSeed()
    {
        var p = Standard();
        var c = new FishingForecastCache(p);
        var first = c.GetForecast(TimeSpan.Zero, 1);
        var laterTime = TimeSpan.FromMilliseconds(850);
        var later = c.GetForecast(laterTime, 1);
        var second = c.GetForecast(TimeSpan.FromSeconds(1), 1);
        var newSeed = c.GetForecast(TimeSpan.FromSeconds(1), 2);
        Assert.That(later.Current, Is.EqualTo(p.GetConditions(laterTime, 1)));
        Assert.That(later.WeatherWindows, Is.SameAs(first.WeatherWindows));
        Assert.That(later.NextPeak, Is.EqualTo(first.NextPeak));
        Assert.That(second.WeatherWindows, Is.Not.SameAs(first.WeatherWindows));
        Assert.That(newSeed.WeatherWindows, Is.Not.SameAs(second.WeatherWindows));
    }

    [Test]
    public void ForecastWindowsCannotBeChangedByReaders()
    {
        var cache = new FishingForecastCache(Standard());
        var forecast = cache.GetForecast(TimeSpan.Zero, 1);
        var original = forecast.WeatherWindows[0];
        Assert.That(forecast.WeatherWindows, Is.Not.InstanceOf<FishingWeatherWindow[]>());
        var mutableView = (IList<FishingWeatherWindow>) forecast.WeatherWindows;
        Assert.That(() => mutableView[0] = default, Throws.TypeOf<NotSupportedException>());
        Assert.That(cache.GetForecast(TimeSpan.Zero, 1).WeatherWindows[0], Is.EqualTo(original));
    }

    [Test]
    public void MissingCurvesAndWeatherAreStillRejected()
    {
        Assert.That(() => new FishingWeatherSchedule("A", 36, 420, 365, 1160, 240, null!),
            Throws.ArgumentException);
        Assert.That(() => new FishingWeatherSchedule("A", 36, 420, 365, 1160, 240,
            new[] { Clear with { NightBite = null! } }), Throws.ArgumentException);
    }

    [TestCase(-0.001f)]
    [TestCase(0.13f)]
    [TestCase(float.NaN)]
    [TestCase(float.PositiveInfinity)]
    public void InvalidPressureDoesNotCreateAnUnplayableRule(float load)
    {
        Assert.That(() => new FishingWeatherSchedule("A", 36, 420, 365, 1160, 240,
            new[] { Clear with { LinePressure = load } }), Throws.TypeOf<ArgumentOutOfRangeException>());
    }

    [TestCase(FishingWeather.Clear, 0f)]
    [TestCase(FishingWeather.Wind, 0.035f)]
    [TestCase(FishingWeather.Rain, 0.11f)]
    public void PressureIsStableAcrossDayAndNightAndMatchesForecast(FishingWeather kind, float load)
    {
        var schedule = new FishingWeatherSchedule("A", 36, 420, 365, 1160, 240,
            new[] { Clear with { Weather = kind, LinePressure = load } });
        var day = schedule.GetConditions(TimeSpan.Zero, 42);
        var night = schedule.GetConditions(TimeSpan.FromMinutes(24), 42);
        Assert.That(day.Daylight, Is.True);
        Assert.That(night.Daylight, Is.False);
        Assert.That(day.LinePressure, Is.EqualTo(load));
        Assert.That(night.LinePressure, Is.EqualTo(load));
        Assert.That(schedule.GetForecast(TimeSpan.FromMinutes(24), 42).Current, Is.EqualTo(night));
    }

    [Test]
    public void ModeratedActivitySmoothsBoundariesAndPreservesExactWeatherFactor()
    {
        var clear = new FishingWeatherPattern(FishingWeather.Clear, 55,
            new[] { 0.27, 1.55, 0.35 }, new[] { 0.45, 1.50, 0.72 });
        var wind = clear with { Weather = FishingWeather.Wind, Weight = 35, LinePressure = 0.035f };
        var rain = clear with { Weather = FishingWeather.Rain, Weight = 10, LinePressure = 0.11f };
        var schedule = new FishingWeatherSchedule("A", 24, 0, 360, 1080, 240,
            new[] { clear, wind, rain }, moderateActivity: true);

        FishingConditions At(double minute, FishingWeather weather)
        {
            var elapsed = TimeSpan.FromSeconds(minute); // 24 real minutes per local day.
            for (ulong seed = 0; seed < 2048; seed++)
            {
                var current = schedule.GetConditions(elapsed, seed);
                if (current.Weather == weather)
                    return current;
            }
            Assert.Fail("No matching deterministic rule.");
            return default;
        }

        Assert.That(At(540,FishingWeather.Clear).BiteMultiplier/
            At(720,FishingWeather.Clear).BiteMultiplier,Is.InRange(1.08,1.16));
        Assert.That(At(0,FishingWeather.Clear).BiteMultiplier/
            At(720,FishingWeather.Clear).BiteMultiplier,Is.InRange(.82,.92));
        foreach (var minute in new[] { 0d, 360, 540, 720, 1080, 1440 })
        {
            var calm = At(minute,FishingWeather.Clear).BiteMultiplier;
            Assert.That(At(minute,FishingWeather.Wind).BiteMultiplier,Is.EqualTo(calm).Within(1e-10));
            Assert.That(At(minute,FishingWeather.Rain).BiteMultiplier,Is.EqualTo(calm*1.10).Within(1e-10));
        }
        foreach (var boundary in new[] { 360d,1080d,1440d })
            Assert.That(At(boundary-.001,FishingWeather.Clear).BiteMultiplier,
                Is.EqualTo(At(boundary+.001,FishingWeather.Clear).BiteMultiplier).Within(.00001));
    }

    private static FishingWeatherSchedule Standard() =>
        new("LoneStarLake", 24, 360, 360, 1080, 240, new[] { Clear });
}
