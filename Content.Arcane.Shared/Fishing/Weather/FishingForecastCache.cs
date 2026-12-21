using System;

namespace Content.Arcane.Shared.Fishing.Weather;

/// <summary>
/// Reuses one profile's forecast for a seed and local minute, without rounding the current conditions.
/// </summary>
public sealed class FishingForecastCache(FishingWeatherSchedule schedule)
{
    private FishingForecast? _forecast;
    private (ulong Seed, long Day, int Minute) _key;

    public FishingForecast GetForecast(TimeSpan elapsed, ulong seed)
    {
        var current = schedule.GetConditions(elapsed, seed);
        var key = (seed, current.LocalTime.Day, (int) current.LocalTime.MinuteOfDay);
        if (_forecast == null || _key != key)
        {
            _forecast = schedule.GetForecast(elapsed, seed);
            _key = key;
        }
        return _forecast with { Current = current };
    }
}
