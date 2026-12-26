using Robust.Shared.Serialization;

namespace Content.Arcane.Shared.Bitrunning;

/// <summary>
/// Read-only local clock and weather outlook. The next peak is a modeled time, not an individual catch probability.
/// </summary>
[Serializable, NetSerializable]
public sealed class FishingWeatherAdvice(long localDay, int localMinute, bool daylight, string weatherKey,
    FishingWeatherAdviceWindow[] windows, long? peakDay, int? peakMinute, int sunriseMinute, int sunsetMinute,
    FishingWeatherAdviceSample[] samples, byte? peakActivity)
{
    public readonly long LocalDay = localDay;
    public readonly int LocalMinute = localMinute;
    public readonly bool Daylight = daylight;
    public readonly string WeatherKey = weatherKey;
    public readonly FishingWeatherAdviceWindow[] Windows = windows;
    public readonly long? PeakDay = peakDay;
    public readonly int? PeakMinute = peakMinute;
    public readonly int SunriseMinute = sunriseMinute;
    public readonly int SunsetMinute = sunsetMinute;
    public readonly FishingWeatherAdviceSample[] Samples = samples;
    public readonly byte? PeakActivity = peakActivity;
}

[Serializable, NetSerializable]
public sealed class FishingWeatherAdviceWindow(long startDay, int startMinute, long endDay, int endMinute, string weatherKey)
{
    public readonly long StartDay = startDay;
    public readonly int StartMinute = startMinute;
    public readonly long EndDay = endDay;
    public readonly int EndMinute = endMinute;
    public readonly string WeatherKey = weatherKey;
}

/// <summary>Coarsened planning index (0..20), not a percent or an individual fish probability.</summary>
[Serializable, NetSerializable]
public sealed class FishingWeatherAdviceSample(long localDay, int localMinute, bool daylight, string weatherKey,
    byte activity)
{
    public readonly long LocalDay = localDay;
    public readonly int LocalMinute = localMinute;
    public readonly bool Daylight = daylight;
    public readonly string WeatherKey = weatherKey;
    public readonly byte Activity = activity;
}
