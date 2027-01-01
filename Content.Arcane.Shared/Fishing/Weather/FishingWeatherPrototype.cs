namespace Content.Arcane.Shared.Fishing.Weather;

/// <summary>
/// A weather profile identified by canonical waterway, independent of the loaded map or route.
/// </summary>
[Prototype]
public sealed partial class FishingWeatherPrototype : IPrototype
{
    [IdDataField] public string ID { get; private set; } = default!;
    [DataField] public bool Draft { get; private set; }
    /// <summary>Fixed geographic standard offset from pinned IANA data, in signed minutes. Missing means unresolved; no live weather.</summary>
    [DataField] public int? UtcOffsetMinutes { get; private set; }
    [DataField(required: true)] public int SunriseMinute { get; private set; }
    [DataField(required: true)] public int SunsetMinute { get; private set; }
    [DataField(required: true)] public int WeatherWindowMinutes { get; private set; }
    [DataField(required: true)] public List<WeatherRule> Weather { get; private set; } = new();

    public FishingWeatherSchedule CreateSchedule(FishingSimulationClock? clock = null)
    {
        if (UtcOffsetMinutes is not { } offset)
            throw new ArgumentException($"Unresolved geographic UTC offset for {ID}.");
        var patterns = new FishingWeatherPattern[Weather.Count];
        for (var i = 0; i < patterns.Length; i++)
        {
            var rule = Weather[i];
            patterns[i] = new(rule.Kind, rule.Weight, rule.DayBite, rule.NightBite) { LinePressure = rule.LinePressure };
        }
        // All authored waterways share one simulated UTC clock. Their signed geographic offsets differ only by zone.
        return new(ID, clock ?? FishingSimulationClock.Default, offset, SunriseMinute, SunsetMinute, WeatherWindowMinutes,
            patterns, moderateActivity: true);
    }

    [DataDefinition]
    public sealed partial class WeatherRule
    {
        [DataField(required: true)] public FishingWeather Kind;
        [DataField(required: true)] public int Weight;
        [DataField(required: true)] public List<double> DayBite = new();
        [DataField(required: true)] public List<double> NightBite = new();

        /// <summary>Added normalized line demand per second while fighting, not fish weight or physical kgf.</summary>
        [DataField] public float LinePressure;
    }
}
