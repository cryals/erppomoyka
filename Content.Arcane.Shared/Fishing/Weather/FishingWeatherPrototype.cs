namespace Content.Arcane.Shared.Fishing.Weather;

/// <summary>
/// A weather profile identified by canonical waterway, independent of the loaded map or route.
/// </summary>
[Prototype]
public sealed partial class FishingWeatherPrototype : IPrototype
{
    [IdDataField] public string ID { get; private set; } = default!;
    [DataField] public bool Draft { get; private set; }
    [DataField(required: true)] public int CycleMinutes { get; private set; }
    [DataField(required: true)] public int InitialLocalMinute { get; private set; }
    [DataField(required: true)] public int SunriseMinute { get; private set; }
    [DataField(required: true)] public int SunsetMinute { get; private set; }
    [DataField(required: true)] public int WeatherWindowMinutes { get; private set; }
    [DataField(required: true)] public List<WeatherRule> Weather { get; private set; } = new();

    public FishingWeatherSchedule CreateSchedule()
    {
        var patterns = new FishingWeatherPattern[Weather.Count];
        for (var i = 0; i < patterns.Length; i++)
        {
            var rule = Weather[i];
            patterns[i] = new(rule.Kind, rule.Weight, rule.DayBite, rule.NightBite) { LinePressure = rule.LinePressure };
        }
        // These are independent in-game local clock calibrations, not real-world UTC offsets.
        return new(ID, CycleMinutes, InitialLocalMinute, SunriseMinute, SunsetMinute, WeatherWindowMinutes,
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
