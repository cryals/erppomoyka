using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using Robust.Shared.Serialization;

namespace Content.Arcane.Shared.Fishing.Weather;

[Serializable, NetSerializable]
public enum FishingWeather : byte { Clear, PartlyCloudy, Overcast, Rain, Snow, Wind }

/// <summary>
/// Weather weight and equally spaced multipliers within the local day/night phases.
/// </summary>
public readonly record struct FishingWeatherPattern(FishingWeather Weather, int Weight,
    IReadOnlyList<double> DayBite, IReadOnlyList<double> NightBite)
{
    public float LinePressure { get; init; }
}

public readonly record struct FishingLocalTime(long Day, double MinuteOfDay);
public readonly record struct FishingConditions(FishingLocalTime LocalTime, bool Daylight, FishingWeather Weather,
    double BiteMultiplier)
{
    public float LinePressure { get; init; }
}
public readonly record struct FishingWeatherWindow(FishingLocalTime Start, FishingLocalTime End, FishingWeather Weather);
public sealed record FishingForecast(FishingConditions Current, IReadOnlyList<FishingWeatherWindow> WeatherWindows,
    FishingConditions? NextPeak);

/// <summary>
/// Immutable local fishing clock. Every caller supplies the same authoritative elapsed round time and round seed;
/// neither the wall clock nor any loaded route instance is involved.
/// </summary>
public sealed class FishingWeatherSchedule
{
    private const int DayMinutes = 1440;
    private const ulong Step = 0x9E3779B97F4A7C15UL;
    private readonly long _cycleTicks;
    private readonly int _offset, _sunrise, _sunset, _window, _totalWeight;
    private readonly ulong _salt;
    private readonly Rule[] _rules;

    public FishingWeatherSchedule(string waterway, int cycleMinutes, int initialLocalMinute, int sunriseMinute,
        int sunsetMinute, int weatherWindowMinutes, IReadOnlyList<FishingWeatherPattern> patterns)
    {
        if (string.IsNullOrWhiteSpace(waterway))
            throw new ArgumentException("A canonical waterway ID is required.", nameof(waterway));
        if (cycleMinutes is < 1 or > DayMinutes)
            throw new ArgumentOutOfRangeException(nameof(cycleMinutes));
        if (initialLocalMinute is < 0 or >= DayMinutes)
            throw new ArgumentOutOfRangeException(nameof(initialLocalMinute));
        if (sunriseMinute < 0 || sunsetMinute <= sunriseMinute || sunsetMinute >= DayMinutes)
            throw new ArgumentException("Sunrise must precede sunset within the local day.");
        if (weatherWindowMinutes is < 30 or > 480 || DayMinutes % weatherWindowMinutes != 0)
            throw new ArgumentOutOfRangeException(nameof(weatherWindowMinutes));
        if (patterns is null)
            throw new ArgumentException("Weather patterns are required.", nameof(patterns));
        if (patterns.Count < 1 || patterns.Count > Enum.GetValues<FishingWeather>().Length)
            throw new ArgumentException("Invalid number of weather rules.", nameof(patterns));

        _cycleTicks = TimeSpan.FromMinutes(cycleMinutes).Ticks;
        _offset = initialLocalMinute;
        _sunrise = sunriseMinute;
        _sunset = sunsetMinute;
        _window = weatherWindowMinutes;
        var salt = 14695981039346656037UL;
        foreach (var ch in waterway)
            salt = unchecked((salt ^ ch) * 1099511628211UL);
        _salt = salt;

        var seen = new HashSet<FishingWeather>();
        _rules = new Rule[patterns.Count];
        for (var i = 0; i < patterns.Count; i++)
        {
            var pattern = patterns[i];
            if (!Enum.IsDefined(pattern.Weather) || !seen.Add(pattern.Weather) || pattern.Weight is < 1 or > 100)
                throw new ArgumentException("Weather must be unique with positive bounded weight.", nameof(patterns));
            // Keep easing the line effective even at the strongest authored pressure.
            if (!float.IsFinite(pattern.LinePressure) || pattern.LinePressure is < 0f or > 0.12f)
                throw new ArgumentOutOfRangeException(nameof(patterns), "Line pressure must be within 0..0.12 per second.");
            _totalWeight += pattern.Weight;
            _rules[i] = new Rule(pattern.Weather, pattern.Weight, CopyCurve(pattern.DayBite), CopyCurve(pattern.NightBite),
                pattern.LinePressure);
        }
        Array.Sort(_rules, static (a, b) => a.Weather.CompareTo(b.Weather));
    }

    public FishingConditions GetConditions(TimeSpan elapsed, ulong seed) => Sample(ToMinutes(elapsed), seed);

    /// <summary>
    /// Returns exact current conditions and the next completed rising-to-falling peak at local-minute resolution.
    /// </summary>
    public FishingForecast GetForecast(TimeSpan elapsed, ulong seed, int futureWindows = 5)
    {
        if (futureWindows is < 1 or > 8)
            throw new ArgumentOutOfRangeException(nameof(futureWindows));
        var minute = ToMinutes(elapsed);
        var firstWindow = WindowAt(minute);
        var windows = new FishingWeatherWindow[futureWindows + 1];
        for (var i = 0; i < windows.Length; i++)
        {
            var w = firstWindow + i;
            windows[i] = new(ToLocal(w * _window), ToLocal((w + 1) * _window), Pick(w, seed).Weather);
        }
        var bucket = (long) decimal.Floor(minute);
        var previous = Sample(bucket, seed).BiteMultiplier;
        FishingConditions? rising = null;
        FishingConditions? peak = null;
        for (var i = bucket + 1; i < (firstWindow + windows.Length) * _window; i++)
        {
            var next = Sample(i, seed);
            var delta = next.BiteMultiplier - previous;
            if (delta > 1e-10)
                rising = next;
            else if (delta < -1e-10 && rising != null)
            {
                peak = rising;
                break;
            }
            previous = next.BiteMultiplier;
        }
        return new(Sample(minute, seed), ImmutableArray.CreateRange(windows), peak);
    }

    private FishingConditions Sample(decimal absolute, ulong seed)
    {
        var clock = ToLocal(absolute);
        var minute = clock.MinuteOfDay;
        var day = minute >= _sunrise && minute < _sunset;
        var daylight = _sunset - _sunrise;
        var phase = day ? (minute - _sunrise) / daylight
            : (minute - _sunset + (minute < _sunrise ? DayMinutes : 0)) / (DayMinutes - daylight);
        var rule = Pick(WindowAt(absolute), seed);
        var values = day ? rule.Day : rule.Night;
        var point = Math.Clamp(phase, 0, 1) * (values.Length - 1);
        var i = Math.Min((int) point, values.Length - 2);
        return new(clock, day, rule.Weather, values[i] + (values[i + 1] - values[i]) * (point - i))
            { LinePressure = rule.LinePressure };
    }

    private Rule Pick(long window, ulong seed)
    {
        var value = unchecked((ulong) window * Step + _salt) ^ seed;
        // A non-cryptographic mix with deterministic results across processes.
        value = unchecked((value ^ (value >> 30)) * 0xBF58476D1CE4E5B9UL);
        value = unchecked((value ^ (value >> 27)) * 0x94D049BB133111EBUL);
        var slot = (int) ((value ^ (value >> 31)) % (uint) _totalWeight);
        foreach (var rule in _rules)
        {
            if (slot < rule.Weight)
                return rule;
            slot -= rule.Weight;
        }
        throw new InvalidOperationException("Validated weather weights did not select a rule.");
    }

    private decimal ToMinutes(TimeSpan elapsed)
    {
        if (elapsed < TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(elapsed));
        return elapsed.Ticks * (decimal) DayMinutes / _cycleTicks + _offset;
    }

    private long WindowAt(decimal minute) => (long) decimal.Floor(minute / _window);

    private static FishingLocalTime ToLocal(decimal minute)
    {
        var day = (long) decimal.Floor(minute / DayMinutes);
        return new(day, (double) (minute - day * DayMinutes));
    }

    private static double[] CopyCurve(IReadOnlyList<double> input)
    {
        if (input is null)
            throw new ArgumentException("A bite curve is required.", nameof(input));
        if (input.Count is < 2 or > 16)
            throw new ArgumentException("A curve requires 2 to 16 points.", nameof(input));
        var result = new double[input.Count];
        for (var i = 0; i < input.Count; i++)
        {
            var value = input[i];
            if (!double.IsFinite(value) || value is < 0.05 or > 3.0)
                throw new ArgumentException("A bite multiplier must be finite and have a nonzero baseline.", nameof(input));
            result[i] = value;
        }
        return result;
    }

    private readonly record struct Rule(FishingWeather Weather, int Weight, double[] Day, double[] Night, float LinePressure);
}
