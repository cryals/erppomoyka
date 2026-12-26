using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Content.Arcane.Shared.Bitrunning;
using Content.Arcane.Shared.Bitrunning.Components;
using Content.Arcane.Shared.Bitrunning.Prototypes;
using Content.Arcane.Shared.Fishing.Weather;
using Content.Shared.Light.Components;
using Content.Shared.Light.EntitySystems;
using Content.Shared.StatusEffectNew;
using Content.Shared.StatusEffectNew.Components;
using Content.Shared.Weather;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Timing;

namespace Content.Arcane.Server.Fishing.Weather;

/// <summary>
/// Physical sky and optional fishing conditions on one live domain map. A forecast query never
/// changes the scene. The ordinary station and non-fishing LightCycle remain unchanged.
/// </summary>
public sealed partial class FishingMapEnvironmentSystem : EntitySystem
{
    [Dependency] private FishingWeatherSystem _model = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private StatusEffectsSystem _effects = default!;
    [Dependency] private IGameTiming _timing = default!;

    private static readonly TimeSpan SampleInterval = TimeSpan.FromSeconds(1);
    // Use the existing bitrun light palette and native curve, without attaching a second time source.
    private static readonly LightCycleComponent VisualCurve = new()
    {
        Duration = TimeSpan.FromSeconds(1), InitialOffset = false,
        // Moonlit banks remain legible in the dark-pixel native game capture; lamps still light roofed rooms.
        MinLightLevel = 0.77f, MaxLightLevel = 2.8f, ClipLight = 1.10f,
        MinLevel = new Color(0.74f, 0.86f, 0.97f), MaxLevel = new Color(1.70f, 1.60f, 2.20f),
        ClipLevel = new Color(1f, 1.02f, 1.08f),
    };

    internal readonly record struct Prepared(FishingWeatherPrototype Profile, FishingConditions? Conditions);

    public override void Initialize()
    {
        SubscribeLocalEvent<FishingMapEnvironmentComponent, EntityUnpausedEvent>(OnUnpaused);
        SubscribeLocalEvent<FishingMapEnvironmentComponent, ComponentShutdown>(OnShutdown);
    }

    internal bool TryPrepare(BitrunningVirtualDomainPrototype domain, out Prepared prepared)
    {
        prepared = default;
        if (!domain.IsFishing || domain.FishingLighting != null || domain.FishingEnvironmentProfile is not { } key ||
            !_prototypes.TryIndex(key, out FishingWeatherPrototype? profile) || profile.Draft)
            return false;
        // The live model is unavailable in the lobby and in dummy-ticker sessions. Reject malformed
        // authoring, not a temporarily unavailable round clock: ordinary deployment must still work.
        try
        {
            _ = profile.CreateSchedule();
        }
        catch (ArgumentException error)
        {
            Log.Error($"Invalid fishing map environment {key}: {error.Message}");
            return false;
        }
        prepared = new(profile, _model.TryGetCurrent(key, out var conditions) ? conditions : null);
        return true;
    }

    internal bool TryInitializeMap(EntityUid server, EntityUid map, MapId mapId, string domain, Prepared prepared)
    {
        if (TerminatingOrDeleted(map) || !_map.TryGetMap(mapId, out var actualMap) || actualMap != map ||
            !HasComp<MapComponent>(map) || HasComp<LightCycleComponent>(map) || HasComp<FishingMapEnvironmentComponent>(map) ||
            !TryComp<QuantumServerComponent>(server, out var host) || host.State != BitrunningServerState.Ready ||
            !_prototypes.TryIndex<BitrunningVirtualDomainPrototype>(domain, out var route) || !route.IsFishing ||
            route.FishingLighting != null || route.FishingEnvironmentProfile?.Id != prepared.Profile.ID)
            return false;
        var hadLight = TryComp<MapLightComponent>(map, out var oldLight);
        var original = oldLight?.AmbientLightColor ?? Color.Black;
        // A pending clock does not claim a day, rain, wind or bite modifier. Keep any existing light;
        // for a newly allocated map use the readable neutral daylight until the first live sample.
        var color = prepared.Conditions is { } first
            ? AmbientFor(prepared.Profile, first.LocalTime)
            : oldLight?.AmbientLightColor ?? Color.FromSrgb(BitrunningFishingLighting.DefaultDaylight);
        _map.SetAmbientLight(mapId, color);
        if (!TryComp<MapLightComponent>(map, out var light))
            return false;
        var env = AddComp<FishingMapEnvironmentComponent>(map);
        env.Server = server;
        env.Domain = domain;
        env.Profile = prepared.Profile.ID;
        env.Map = mapId;
        env.Light = light;
        env.CreatedLight = !hadLight;
        env.OriginalLight = original;
        env.LastLight = color;
        _map.InitializeMap(mapId);
        // If a MapInit callback changed the light, do not claim its state as ours.
        return OwnsLight((map, env));
    }

    internal void BindInitializedMap(EntityUid map)
    {
        if (TryComp<FishingMapEnvironmentComponent>(map, out var env))
        {
            env.Bound = true;
            env.NextUpdate = TimeSpan.Zero;
            if (!TryValidate((map, env), out _))
                Release((map, env));
        }
    }

    /// <summary>
    /// Reads the authoritative model only for a currently owned, unpaused fishing domain.
    /// This read does not advance the sky, reserve a catch, or expose a future forecast.
    /// </summary>
    public bool TryGetConditions(MapId mapId, out FishingConditions conditions)
    {
        conditions = default;
        return _map.TryGetMap(mapId, out var map) && !_map.IsPaused(mapId) &&
               TryComp<FishingMapEnvironmentComponent>(map, out var env) &&
               TryValidate((map.Value, env), out _) && _model.TryGetCurrent(env.Profile, out conditions);
    }

    public override void Update(float frameTime)
    {
        // Include paused maps for authority/teardown checks, but don't create or retime their physical effects.
        // On unpause the next update samples global round time, not accumulated map pause time.
        var query = AllEntityQuery<FishingMapEnvironmentComponent, MapComponent>();
        while (query.MoveNext(out var uid, out var env, out var map))
        {
            if (!env.Bound || env.Released)
                continue;
            if (!TryValidate((uid, env), out var profile))
            {
                Release((uid, env));
                continue;
            }
            if (_map.IsPaused((uid, map)) || _timing.CurTime < env.NextUpdate)
                continue;
            env.NextUpdate = _timing.CurTime + SampleInterval;
            if (!_model.TryGetCurrent(env.Profile, out var conditions))
            {
                ClearPresentation((uid, env));
                RemoveOwnedWeather((uid, env));
                continue; // the map may have been deployed before the round clock starts
            }
            var color = AmbientFor(profile, conditions.LocalTime);
            if (!env.LastLight.Equals(color))
                _map.SetAmbientLight(env.Map, color);
            env.LastLight = color;
            env.LastSample = _timing.CurTime;
            env.LocalTime = conditions.LocalTime;
            env.Daylight = conditions.Daylight;
            env.ModelWeather = conditions.Weather;
            PublishPresentation((uid, env), conditions);
            ReconcileWeather((uid, env), VisualWeather(conditions.Weather));
        }
    }

    private void PublishPresentation(Entity<FishingMapEnvironmentComponent> ent, FishingConditions conditions)
    {
        if (!TryComp<FishingSkyComponent>(ent.Owner, out var sky))
            ent.Comp.PublishedSky = sky = AddComp<FishingSkyComponent>(ent.Owner);
        // This is the same already-authoritative live map sample as the sky/light.
        // Never start a second clock or send forecast/seed/activity to the client.
        var minute = (ushort) Math.Floor(conditions.LocalTime.MinuteOfDay);
        if (!ReferenceEquals(ent.Comp.PublishedSky, sky) ||
            (sky.Weather == conditions.Weather && sky.Daylight == conditions.Daylight && sky.LocalMinute == minute))
            return;
        sky.Weather = conditions.Weather;
        sky.Daylight = conditions.Daylight;
        sky.LocalMinute = minute;
        Dirty(ent.Owner, sky);
    }

    private void ClearPresentation(Entity<FishingMapEnvironmentComponent> ent)
    {
        if (ent.Comp.PublishedSky is not { } sky)
            return;
        ent.Comp.PublishedSky = null;
        if (TryComp<FishingSkyComponent>(ent.Owner, out var current) && ReferenceEquals(current, sky))
            RemComp(ent.Owner, sky);
    }

    private void OnUnpaused(Entity<FishingMapEnvironmentComponent> ent, ref EntityUnpausedEvent args)
    {
        // EntityUnpaused for the root occurs before child status effects have finished unpausing.
        // Reconcile on the next normal system update, after the recursive operation has completed.
        ent.Comp.NextUpdate = TimeSpan.Zero;
    }

    private bool TryValidate(Entity<FishingMapEnvironmentComponent> env, [NotNullWhen(true)] out FishingWeatherPrototype? profile)
    {
        profile = null;
        return env.Comp.Bound && !env.Comp.Released && !TerminatingOrDeleted(env.Owner) &&
               TryComp<FishingMapEnvironmentComponent>(env.Owner, out var current) && ReferenceEquals(current, env.Comp) &&
               _map.TryGetMap(env.Comp.Map, out var currentMap) && currentMap == env.Owner &&
               HasComp<BitrunningDomainRuntimeComponent>(env.Owner) &&
               TryComp<QuantumServerComponent>(env.Comp.Server, out var server) &&
               server.State == BitrunningServerState.Running && server.DomainMapUid == env.Owner &&
               server.CurrentDomain == env.Comp.Domain &&
               _prototypes.TryIndex<BitrunningVirtualDomainPrototype>(env.Comp.Domain, out var domain) &&
               domain.IsFishing && domain.FishingLighting == null && domain.FishingEnvironmentProfile == env.Comp.Profile &&
               _prototypes.TryIndex(env.Comp.Profile, out profile) && !profile.Draft && OwnsLight(env);
    }

    private bool OwnsLight(Entity<FishingMapEnvironmentComponent> ent)
        => !HasComp<LightCycleComponent>(ent.Owner) && TryComp<MapLightComponent>(ent.Owner, out var light) &&
           ReferenceEquals(light, ent.Comp.Light) && light.AmbientLightColor.Equals(ent.Comp.LastLight);

    private void ReconcileWeather(Entity<FishingMapEnvironmentComponent> env, EntProtoId? desired)
    {
        if (env.Comp.ManagedWeather is { } managed)
        {
            if (managed.Prototype == desired && OwnsManagedWeather(env.Owner, managed.Entity, managed.Prototype))
                return;
            RemoveOwnedWeather(env);
        }
        if (desired is not { } prototype || _effects.TryGetStatusEffect(env.Owner, prototype, out _))
            return; // A pre-existing effect may be an administrator's or another system's. Never retime or steal it.

        // Use the native status-creation path without TrySetWeather or the duration-overwriting API.
        if (!_effects.TryAddStatusEffect(env.Owner, prototype, out var added))
            return;
        var actual = added.Value;
        // Creation may dispatch callbacks. Revalidate the exact map, current effect and exclusive own identity.
        // In case of a duplicate created by another callback, only the entity we just created is removed.
        if (!TryValidate(env, out _) || !_model.TryGetCurrent(env.Comp.Profile, out var current) ||
            VisualWeather(current.Weather) != prototype || !OwnsManagedWeather(env.Owner, actual, prototype) ||
            !_effects.TryEffectsWithComp<WeatherStatusEffectComponent>(env.Owner, out var all) ||
            all.Count(effect => Prototype(effect.Owner)?.ID == prototype.Id) != 1)
        {
            if (OwnsManagedWeather(env.Owner, actual, prototype))
                QueueDel(actual);
            return;
        }
        env.Comp.ManagedWeather = (actual, prototype);
    }

    private bool IsAttachedWeather(EntityUid map, EntityUid exact, EntProtoId prototype)
    {
        if (TerminatingOrDeleted(exact) || EntityManager.IsQueuedForDeletion(exact) || Prototype(exact)?.ID != prototype.Id ||
            !_effects.TryEffectsWithComp<WeatherStatusEffectComponent>(map, out var effects))
            return false;
        return effects.Any(effect => effect.Owner == exact && effect.Comp2.AppliedTo == map);
    }

    // Our native effect is indefinite. A different caller setting a finite end-time on that
    // exact UID has taken over the lifetime; do not remove or reset it, even when the model changes.
    private bool OwnsManagedWeather(EntityUid map, EntityUid exact, EntProtoId prototype)
        => IsAttachedWeather(map, exact, prototype) && TryComp<StatusEffectComponent>(exact, out var status) &&
           status.EndEffectTime == null;

    private void RemoveOwnedWeather(Entity<FishingMapEnvironmentComponent> env)
    {
        if (env.Comp.ManagedWeather is not { } old)
            return;
        env.Comp.ManagedWeather = null; // invalidate ownership before any native removal callback
        if (OwnsManagedWeather(env.Owner, old.Entity, old.Prototype))
            QueueDel(old.Entity); // exact original UID, not prototype-wide removal of a replacement
    }

    private void Release(Entity<FishingMapEnvironmentComponent> ent)
    {
        ent.Comp.Released = true;
        ClearPresentation(ent);
        RemoveOwnedWeather(ent);
        RemCompDeferred(ent.Owner, ent.Comp);
    }

    private void OnShutdown(Entity<FishingMapEnvironmentComponent> ent, ref ComponentShutdown args)
    {
        if (TerminatingOrDeleted(ent.Owner))
            return; // native map destruction deletes its own status container and map light
        ClearPresentation(ent);
        RemoveOwnedWeather(ent);
        // Preserve external replacement light or changed tint. Restore only our own original map state.
        if (!OwnsLight(ent))
            return;
        if (ent.Comp.CreatedLight)
            RemComp(ent.Owner, ent.Comp.Light);
        else if (_map.TryGetMap(ent.Comp.Map, out var map) && map == ent.Owner)
            _map.SetAmbientLight(ent.Comp.Map, ent.Comp.OriginalLight);
    }

    internal static EntProtoId? VisualWeather(FishingWeather weather) => weather switch
    {
        FishingWeather.Wind => "ArcaneFishingWind",
        FishingWeather.Rain => "WeatherRain",
        FishingWeather.Snow => "WeatherSnowfallLight",
        // No physical cloud effect exists. Do not silently substitute rain for clouds or infer intensity.
        _ => null,
    };

    /// <summary>
    /// Sunrise and sunset align with the configured asymmetric day interval. Re-use the stock visual
    /// curve at normalized phases 1/4 sunrise, 1/2 day midpoint, 3/4 sunset, 0 night midpoint.
    /// A single duration/offset cannot express asymmetric dawn/dusk or the paused-map discrepancy.
    /// </summary>
    internal static Color AmbientFor(FishingWeatherPrototype profile, FishingLocalTime time)
    {
        var minute = time.MinuteOfDay;
        var rise = profile.SunriseMinute;
        var set = profile.SunsetMinute;
        var day = minute >= rise && minute < set;
        var phase = day ? 0.25 + 0.5 * (minute - rise) / (set - rise)
            : 0.75 + 0.5 * (minute - set + (minute < rise ? 1440 : 0)) / (1440 - (set - rise));
        phase -= Math.Floor(phase);
        var light = SharedLightCycleSystem.CalculateLightLevel(VisualCurve, (float) phase);
        var tint = SharedLightCycleSystem.CalculateColorLevel(VisualCurve, (float) phase);
        var baseColor = Color.FromSrgb(BitrunningFishingLighting.DefaultDaylight.WithAlpha(1));
        return new Color((byte) Math.Min(255, baseColor.RByte * tint.R * light),
            (byte) Math.Min(255, baseColor.GByte * tint.G * light),
            (byte) Math.Min(255, baseColor.BByte * tint.B * light));
    }
}
