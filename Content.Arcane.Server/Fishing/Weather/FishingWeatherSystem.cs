using System.Diagnostics.CodeAnalysis;
using Content.Arcane.Common.CCVar;
using Robust.Shared.Configuration;
using Content.Arcane.Shared.Fishing.Weather;
using Content.Server.GameTicking;
using Content.Shared.GameTicking;

namespace Content.Arcane.Server.Fishing.Weather;

/// <summary>
/// Read-only forecast access for opt-in fishing callers. Does not alter any map or gameplay.
/// </summary>
public sealed partial class FishingWeatherSystem : EntitySystem
{
    [Dependency] private ServerGameTicker _ticker = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IConfigurationManager _configuration = default!;

    private readonly Dictionary<ProtoId<FishingWeatherPrototype>, Entry?> _profiles = new();
    private (int Id, TimeSpan Started)? _round;
    private FishingSimulationClock? _clock;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(OnReload);
        SubscribeLocalEvent<GameRunLevelChangedEvent>(OnRunLevelChanged);
    }

    public bool TryGetCurrent(ProtoId<FishingWeatherPrototype> waterway, out FishingConditions conditions)
    {
        conditions = default;
        if (!TryResolve(waterway, out var entry, out var elapsed, out var seed))
            return false;
        conditions = entry.Schedule.GetConditions(elapsed, seed);
        return true;
    }

    public bool TryGetForecast(ProtoId<FishingWeatherPrototype> waterway, [NotNullWhen(true)] out FishingForecast? forecast)
    {
        forecast = null;
        if (!TryResolve(waterway, out var entry, out var elapsed, out var seed))
            return false;
        forecast = entry.Forecast.GetForecast(elapsed, seed);
        return true;
    }

    private bool TryResolve(ProtoId<FishingWeatherPrototype> waterway, [NotNullWhen(true)] out Entry? entry,
        out TimeSpan elapsed, out ulong seed)
    {
        entry = null;
        elapsed = default;
        seed = 0;
        if (_ticker.RunLevel != GameRunLevel.InRound ||
            !_prototypes.TryIndex(waterway, out var profile) || profile.Draft)
        {
            return false;
        }
        var round = (_ticker.RoundId, _ticker.RoundStartTimeSpan);
        if (_round != round)
        {
            _profiles.Clear();
            _round = round;
        }
        elapsed = _ticker.RoundDuration();
        if (elapsed < TimeSpan.Zero)
            return false;
        seed = unchecked((uint) round.RoundId);
        if (_profiles.TryGetValue(waterway, out entry))
            return entry != null;

        try
        {
            entry = new(profile.CreateSchedule(_clock ??= CaptureClock()));
        }
        catch (ArgumentException error)
        {
            Log.Error($"Invalid fishing weather profile {profile.ID}: {error.Message}");
        }

        // Do not repeatedly log an invalid profile until the round or prototype data changes.
        _profiles.Add(waterway, entry);
        return entry != null;
    }

    private void OnRunLevelChanged(GameRunLevelChangedEvent args)
    {
        // RoundStartTimeSpan is assigned just after the InRound event, so capture the configuration
        // here, not a local clock or duration. All first/later queries use the same round snapshot.
        _profiles.Clear();
        _round = null;
        _clock = args.New == GameRunLevel.InRound ? CaptureClock() : null;
    }

    private FishingSimulationClock CaptureClock()
    {
        var minutes = _configuration.GetCVar(ArcaneCVars.FishingWorldClockCycleMinutes);
        if (minutes is < 1 or > 1440)
        {
            Log.Warning($"Invalid fishing world clock cycle {minutes}; using {FishingSimulationClock.DefaultCycleMinutes}.");
            minutes = FishingSimulationClock.DefaultCycleMinutes;
        }
        return new FishingSimulationClock(minutes, FishingSimulationClock.DefaultInitialUtcMinute);
    }

    private void OnReload(PrototypesReloadedEventArgs args)
    {
        if (args.ByType.ContainsKey(typeof(FishingWeatherPrototype)))
            _profiles.Clear();
    }

    private sealed class Entry(FishingWeatherSchedule schedule)
    {
        public readonly FishingWeatherSchedule Schedule = schedule;
        public readonly FishingForecastCache Forecast = new(schedule);
    }
}
