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

/// <summary>One simulated UTC instant for an entire round. Fixed synthetic day zero, not the host clock or calendar.</summary>
public readonly record struct FishingSimulationClock
{
    public const int DefaultCycleMinutes = 36;
    public const int DefaultInitialUtcMinute = 13 * 60;
    public static FishingSimulationClock Default => new(DefaultCycleMinutes, DefaultInitialUtcMinute);
    public int CycleMinutes { get; }
    public int InitialUtcMinute { get; }

    public FishingSimulationClock(int cycleMinutes, int initialUtcMinute)
    {
        if (cycleMinutes is < 1 or > 1440)
            throw new ArgumentOutOfRangeException(nameof(cycleMinutes));
        if (initialUtcMinute is < 0 or >= 1440)
            throw new ArgumentOutOfRangeException(nameof(initialUtcMinute));
        CycleMinutes = cycleMinutes;
        InitialUtcMinute = initialUtcMinute;
    }

    public decimal AbsoluteUtcMinute(TimeSpan elapsed)
    {
        if (CycleMinutes is < 1 or > 1440 || elapsed < TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(elapsed));
        return elapsed.Ticks * 1440m / TimeSpan.FromMinutes(CycleMinutes).Ticks + InitialUtcMinute;
    }

    public decimal AbsoluteLocalMinute(TimeSpan elapsed, int utcOffsetMinutes)
    {
        // Minute precision also supports actual non-hour time zones. Never wrap the signed offset itself.
        if (utcOffsetMinutes is < -720 or > 840)
            throw new ArgumentOutOfRangeException(nameof(utcOffsetMinutes));
        return AbsoluteUtcMinute(elapsed) + utcOffsetMinutes;
    }

    public static FishingLocalTime ToLocal(decimal absoluteMinute)
    {
        var day = (long) decimal.Floor(absoluteMinute / 1440m);
        return new(day, (double) (absoluteMinute - day * 1440m));
    }
}
public readonly record struct FishingConditions(FishingLocalTime LocalTime, bool Daylight, FishingWeather Weather,
    double BiteMultiplier)
{
    public float LinePressure { get; init; }
}
public readonly record struct FishingWeatherWindow(FishingLocalTime Start, FishingLocalTime End, FishingWeather Weather);
public sealed record FishingForecast(FishingConditions Current, IReadOnlyList<FishingWeatherWindow> WeatherWindows,
    FishingConditions? NextPeak)
{
    public IReadOnlyList<FishingConditions> PlanningSamples { get; init; } = Array.Empty<FishingConditions>();
    public int SunriseMinute { get; init; }
    public int SunsetMinute { get; init; }
}

/// <summary>
/// Immutable local fishing clock. Every caller supplies the same authoritative elapsed round time and round seed;
/// neither the wall clock nor any loaded route instance is involved.
/// </summary>
public sealed class FishingWeatherSchedule
{
    private const int DayMinutes = 1440;
    private const ulong Step = 0x9E3779B97F4A7C15UL;
    private const ulong ForecastSalt = 0xD6E8FEB86659FD93UL;
    private const int ForecastErrorGroup = 6;
    private readonly FishingSimulationClock _clock;
    private readonly int _utcOffsetMinutes, _sunrise, _sunset, _window, _totalWeight;
    private readonly ulong _salt;
    private readonly Rule[] _rules;
    private readonly bool _moderateActivity;
    private readonly Rule _weatherBaseline;

    // Mild Arcane gameplay calibration, not measured Fishing Planet activity or rarity.
    // Shared sunrise/sunset endpoint (0.95) prevents an instantaneous phase jump.
    private static readonly double[] DayBias = [0.95, 1.12, 1.00, 1.00, 0.95];
    private static readonly double[] NightBias = [0.95, 0.88, 0.86, 0.88, 0.95];
    private const double RegionalDeviation = 0.015;

    // Standalone local curve fixtures; authored gameplay profiles always use the shared-clock overload below.
    public FishingWeatherSchedule(string waterway, int cycleMinutes, int initialLocalMinute, int sunriseMinute,
        int sunsetMinute, int weatherWindowMinutes, IReadOnlyList<FishingWeatherPattern> patterns, bool moderateActivity = false)
        : this(waterway, new FishingSimulationClock(cycleMinutes, initialLocalMinute), 0,
            sunriseMinute, sunsetMinute, weatherWindowMinutes, patterns, moderateActivity)
    {
    }

    public FishingWeatherSchedule(string waterway, FishingSimulationClock clock, int utcOffsetMinutes, int sunriseMinute,
        int sunsetMinute, int weatherWindowMinutes, IReadOnlyList<FishingWeatherPattern> patterns, bool moderateActivity = false)
    {
        if (string.IsNullOrWhiteSpace(waterway))
            throw new ArgumentException("A canonical waterway ID is required.", nameof(waterway));
        // Validate the clock and signed geographic offset before accepting any profile.
        _ = clock.AbsoluteLocalMinute(TimeSpan.Zero, utcOffsetMinutes);
        if (sunriseMinute < 0 || sunsetMinute <= sunriseMinute || sunsetMinute >= DayMinutes)
            throw new ArgumentException("Sunrise must precede sunset within the local day.");
        if (weatherWindowMinutes is < 30 or > 480 || DayMinutes % weatherWindowMinutes != 0)
            throw new ArgumentOutOfRangeException(nameof(weatherWindowMinutes));
        if (patterns is null)
            throw new ArgumentException("Weather patterns are required.", nameof(patterns));
        if (patterns.Count < 1 || patterns.Count > Enum.GetValues<FishingWeather>().Length)
            throw new ArgumentException("Invalid number of weather rules.", nameof(patterns));

        _moderateActivity = moderateActivity;
        _clock = clock;
        _utcOffsetMinutes = utcOffsetMinutes;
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
            var dayCurve = CopyCurve(pattern.DayBite);
            var nightCurve = CopyCurve(pattern.NightBite);
            var lo = double.PositiveInfinity;
            var hi = double.NegativeInfinity;
            foreach (var value in dayCurve)
            {
                lo = Math.Min(lo, value);
                hi = Math.Max(hi, value);
            }
            foreach (var value in nightCurve)
            {
                lo = Math.Min(lo, value);
                hi = Math.Max(hi, value);
            }
            _rules[i] = new Rule(pattern.Weather, pattern.Weight, dayCurve, nightCurve,
                pattern.LinePressure, (lo + hi) / 2, (hi - lo) / 2);
        }
        Array.Sort(_rules, static (a, b) => a.Weather.CompareTo(b.Weather));
        // Calm is the reference for wind/rain. A draft without Clear keeps its first
        // ordinary authored weather shape as that reference; no climate rule is added.
        _weatherBaseline = _rules[0];
        foreach (var rule in _rules)
        {
            if (rule.Weather is FishingWeather.Wind or FishingWeather.Rain)
                continue;
            _weatherBaseline = rule;
            break;
        }
    }

    public FishingConditions GetConditions(TimeSpan elapsed, ulong seed) => Sample(ToMinutes(elapsed), seed);

    /// <summary>
    /// Returns exact current conditions and a stable, imperfect future outlook. The current window is always observational;
    /// the advertised future windows, graph samples and peak use the same predicted rules, never gameplay weather.
    /// </summary>
    public FishingForecast GetForecast(TimeSpan elapsed, ulong seed, int futureWindows = 5)
    {
        if (futureWindows is < 1 or > 8)
            throw new ArgumentOutOfRangeException(nameof(futureWindows));
        var minute = ToMinutes(elapsed);
        var firstWindow = WindowAt(minute);
        var windows = new FishingWeatherWindow[futureWindows + 1];
        var predicted = new Rule[windows.Length];
        for (var i = 0; i < windows.Length; i++)
        {
            var w = firstWindow + i;
            predicted[i] = i == 0 ? Pick(w, seed) : ForecastRule(w, seed);
            windows[i] = new(ToLocal(w * _window), ToLocal((w + 1) * _window), predicted[i].Weather);
        }
        FishingConditions ForecastAt(decimal absolute) => Sample(absolute, predicted[(int) (WindowAt(absolute) - firstWindow)]);
        var bucket = (long) decimal.Floor(minute);
        var previous = ForecastAt(bucket).BiteMultiplier;
        FishingConditions? rising = null;
        FishingConditions? peak = null;
        for (var i = bucket + 1; i < (firstWindow + windows.Length) * _window; i++)
        {
            var next = ForecastAt(i);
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
        // Fixed, bounded server-side planning samples from the same published prediction.
        // Never sample beyond the already advertised weather horizon.
        var lastBucket = (firstWindow + windows.Length) * _window - 1;
        var samples = new FishingConditions[25];
        for (var i = 0; i < samples.Length; i++)
            samples[i] = ForecastAt(bucket + (lastBucket - bucket) * i / (samples.Length - 1));
        return new(Sample(minute, seed), ImmutableArray.CreateRange(windows), peak)
        {
            PlanningSamples = ImmutableArray.CreateRange(samples),
            SunriseMinute = _sunrise,
            SunsetMinute = _sunset,
        };
    }

    private FishingConditions Sample(decimal absolute, ulong seed) => Sample(absolute, Pick(WindowAt(absolute), seed));

    private FishingConditions Sample(decimal absolute, Rule rule)
    {
        var clock = ToLocal(absolute);
        var minute = clock.MinuteOfDay;
        var day = minute >= _sunrise && minute < _sunset;
        var daylight = _sunset - _sunrise;
        var phase = day ? (minute - _sunrise) / daylight
            : (minute - _sunset + (minute < _sunrise ? DayMinutes : 0)) / (DayMinutes - daylight);
        var bite = _moderateActivity
            ? ModerateBite(rule, day, phase)
            : Interpolate(day ? rule.Day : rule.Night, phase);
        return new(clock, day, rule.Weather, bite) { LinePressure = rule.LinePressure };
    }

    private double ModerateBite(Rule weather, bool day, double phase)
    {
        // Wind maintains the calm time curve; rain adds 10% at the same local time.
        // Authored regional day/night silhouettes are retained in a deliberately
        // narrow band, rather than allowing a raw 0.27..1.55 curve to overpower
        // the general morning > midday > night preference.
        var regional = weather.Weather is FishingWeather.Wind or FishingWeather.Rain ? _weatherBaseline : weather;
        var dawn = (regional.Day[0] + regional.Night[^1]) / 2;
        var dusk = (regional.Day[^1] + regional.Night[0]) / 2;
        var raw = Interpolate(day ? regional.Day : regional.Night, phase,
            first: day ? dawn : dusk, last: day ? dusk : dawn);
        var deviation = regional.HalfRange > 1e-12
            ? Math.Clamp((raw - regional.Midpoint) / regional.HalfRange, -1, 1) * RegionalDeviation
            : 0;
        var bias = Interpolate(day ? DayBias : NightBias, phase, smooth: true);
        return (bias + deviation) * (weather.Weather == FishingWeather.Rain ? 1.10 : 1);
    }

    private static double Interpolate(double[] values, double phase, double? first = null,
        double? last = null, bool smooth = false)
    {
        var point = Math.Clamp(phase, 0, 1) * (values.Length - 1);
        var i = Math.Min((int) point, values.Length - 2);
        var a = i == 0 ? first ?? values[i] : values[i];
        var b = i+1 == values.Length-1 ? last ?? values[i+1] : values[i+1];
        var t = point-i;
        if (smooth)
            t = t*t*(3-2*t);
        return a + (b-a)*t;
    }

    private Rule Pick(long window, ulong seed)
    {
        var value = unchecked((ulong) window * Step + _salt) ^ seed;
        var slot = (int) (Mix(value) % (uint) _totalWeight);
        foreach (var rule in _rules)
        {
            if (slot < rule.Weight)
                return rule;
            slot -= rule.Weight;
        }
        throw new InvalidOperationException("Validated weather weights did not select a rule.");
    }

    private Rule ForecastRule(long window, ulong seed)
    {
        var actual = Pick(window, seed);
        // At most one misleading category in each absolute six-window group. Only the middle
        // slots can differ, so even sliding horizons cannot contain a long chain of fabricated fronts.
        var group = (long) decimal.Floor(window / (decimal) ForecastErrorGroup);
        var slot = (int) (window - group * ForecastErrorGroup);
        var hash = Mix(unchecked((ulong) group * Step + _salt) ^ seed ^ ForecastSalt);
        if (slot != 1 + (int) (hash % 4) || _rules.Length < 2)
            return actual;
        Span<int> candidates = stackalloc int[_rules.Length];
        var count = 0;
        for (var i = 0; i < _rules.Length; i++)
        {
            if (IsMildForecastAlternative(actual.Weather, _rules[i].Weather))
                candidates[count++] = i;
        }
        if (count == 0)
            return actual;
        var choice = Mix(hash ^ unchecked((ulong) window) ^ 0xA0761D6478BD642FUL);
        return _rules[candidates[(int) (choice % (uint) count)]];
    }

    private static bool IsMildForecastAlternative(FishingWeather a, FishingWeather b)
    {
        if (a == b)
            return false;
        // Only mild neighboring weather states from this location's authored choices.
        // Do not turn clear skies straight into snow, or invent an absent climate condition.
        if (a == FishingWeather.Wind || b == FishingWeather.Wind)
            return a != FishingWeather.Snow && b != FishingWeather.Snow;
        return (a, b) is (FishingWeather.Clear, FishingWeather.PartlyCloudy) or (FishingWeather.PartlyCloudy, FishingWeather.Clear)
            or (FishingWeather.PartlyCloudy, FishingWeather.Overcast) or (FishingWeather.Overcast, FishingWeather.PartlyCloudy)
            or (FishingWeather.Overcast, FishingWeather.Rain) or (FishingWeather.Rain, FishingWeather.Overcast)
            or (FishingWeather.Overcast, FishingWeather.Snow) or (FishingWeather.Snow, FishingWeather.Overcast);
    }

    // Non-cryptographic deterministic mixing, with the original actual weather hash unchanged.
    private static ulong Mix(ulong value)
    {
        value = unchecked((value ^ (value >> 30)) * 0xBF58476D1CE4E5B9UL);
        value = unchecked((value ^ (value >> 27)) * 0x94D049BB133111EBUL);
        return value ^ (value >> 31);
    }

    private decimal ToMinutes(TimeSpan elapsed) => _clock.AbsoluteLocalMinute(elapsed, _utcOffsetMinutes);

    private long WindowAt(decimal minute) => (long) decimal.Floor(minute / _window);

    private static FishingLocalTime ToLocal(decimal minute) => FishingSimulationClock.ToLocal(minute);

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

    private readonly record struct Rule(FishingWeather Weather, int Weight, double[] Day, double[] Night,
        float LinePressure, double Midpoint, double HalfRange);
}
