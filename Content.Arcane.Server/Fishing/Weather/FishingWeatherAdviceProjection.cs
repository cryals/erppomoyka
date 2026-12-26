using System.Linq;
using Content.Arcane.Shared.Bitrunning;
using Content.Arcane.Shared.Fishing.Weather;

namespace Content.Arcane.Server.Fishing.Weather;

/// <summary>
/// Whitelists local clock, weather and a deliberately coarse relative activity index.
/// No raw multiplier, RNG seed, fish identities, odds, gear or reward fields.
/// </summary>
public static class FishingWeatherAdviceProjection
{
    public static FishingWeatherAdvice FromForecast(FishingForecast forecast)
    {
        var now = forecast.Current;
        return new FishingWeatherAdvice(now.LocalTime.Day, Minute(now.LocalTime), now.Daylight, Key(now.Weather),
            forecast.WeatherWindows.Select(window => new FishingWeatherAdviceWindow(window.Start.Day,
                Minute(window.Start), window.End.Day, Minute(window.End), Key(window.Weather))).ToArray(),
            forecast.NextPeak?.LocalTime.Day, forecast.NextPeak is { } peak ? Minute(peak.LocalTime) : null,
            forecast.SunriseMinute, forecast.SunsetMinute,
            forecast.PlanningSamples.Select(s => new FishingWeatherAdviceSample(s.LocalTime.Day,
                Minute(s.LocalTime), s.Daylight, Key(s.Weather), Activity(s.BiteMultiplier))).ToArray(),
            forecast.NextPeak is { } next ? Activity(next.BiteMultiplier) : null);
    }

    // Fixed gameplay display calibration, not min/max normalization per graph and not catch probability.
    private static byte Activity(double multiplier)
        => (byte) Math.Clamp((int) Math.Round((multiplier - 0.80) / 0.45 * 20), 0, 20);

    private static int Minute(FishingLocalTime local) => (int) Math.Floor(local.MinuteOfDay);

    private static string Key(FishingWeather weather) => weather switch
    {
        FishingWeather.Wind => "bitrunning-fishing-advice-wind",
        FishingWeather.Clear => "bitrunning-fishing-advice-clear",
        FishingWeather.PartlyCloudy => "bitrunning-fishing-advice-partly-cloudy",
        FishingWeather.Overcast => "bitrunning-fishing-advice-overcast",
        FishingWeather.Rain => "bitrunning-fishing-advice-rain",
        FishingWeather.Snow => "bitrunning-fishing-advice-snow",
        _ => "bitrunning-fishing-advice-weather-unknown",
    };
}
