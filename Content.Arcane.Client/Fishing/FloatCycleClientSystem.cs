using Content.Arcane.Shared.Fishing;
using Content.Arcane.Shared.Fishing.Weather;
using Robust.Client.Player;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;

namespace Content.Arcane.Client.Fishing;

/// <summary>
/// Keeps the current fisher's private, server-authoritative presentation state.
/// </summary>
public sealed partial class FloatCycleClientSystem : EntitySystem
{
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private SharedMapSystem _map = default!;

    public FloatCycleViewEvent? CurrentView { get; private set; }
    public FloatOutcome? LastOutcome { get; private set; }
    public TimeSpan? StrikeAcceptedAt { get; private set; }

    /// <inheritdoc />
    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<FloatCycleViewEvent>(OnView);
        SubscribeNetworkEvent<FloatCycleEndedEvent>(OnEnd);
        SubscribeNetworkEvent<FloatCycleStrikeAcceptedEvent>(OnStrikeAccepted);
        SubscribeLocalEvent<LocalPlayerDetachedEvent>(OnDetached);
        InitializeInput();
    }

    /// <summary>
    /// Exposes only the weather already rendered on the local actor's currently loaded map.
    /// No lookup by domain name, no forecast, and no inferred fish identity.
    /// </summary>
    internal bool TryGetLocalWeather(out FishingWeather weather, out bool daylight)
    {
        weather = default;
        daylight = false;
        if (_player.LocalEntity is not { } actor || !TryComp(actor, out TransformComponent? xform) ||
            !TryComp<FishingSkyComponent>(xform.MapUid, out var sky))
            return false;
        weather = sky.Weather;
        daylight = sky.Daylight;
        return true;
    }

    /// <summary>
    /// Read only the current actor map's owned, sampled presentation. The local
    /// minute is a server sample, not the station/real clock or a client prediction.
    /// The existing lure/weather visual lookup above remains unchanged.
    /// </summary>
    internal bool TryGetLocalFishingTime(out FishingWeather weather, out ushort localMinute)
    {
        weather = default;
        localMinute = ushort.MaxValue;
        if (_player.LocalEntity is not { } actor || !TryComp(actor, out TransformComponent? xform) ||
            xform.MapUid is not { } map || TerminatingOrDeleted(map) ||
            !TryComp<MapComponent>(map, out var mapComponent) || _map.IsPaused((map, mapComponent)) ||
            !TryComp<FishingSkyComponent>(map, out var sky) || sky.LocalMinute >= 1440)
            return false;
        weather = sky.Weather;
        localMinute = sky.LocalMinute;
        return true;
    }

    private void OnView(FloatCycleViewEvent view)
    {
        if (_player.LocalEntity is not { } actor || view.Actor != GetNetEntity(actor))
            return;

        if (CurrentView?.Nonce != view.Nonce)
        {
            ClearHeld(sendNeutral: false);
            StrikeAcceptedAt = null;
        }

        CurrentView = view;
        LastOutcome = null;
    }

    private void OnStrikeAccepted(FloatCycleStrikeAcceptedEvent accepted)
    {
        if (CurrentView?.Nonce == accepted.Nonce)
            StrikeAcceptedAt ??= _timing.RealTime;
    }

    private void OnEnd(FloatCycleEndedEvent ended)
    {
        if (CurrentView?.Nonce != ended.Nonce)
            return;

        CurrentView = null;
        StrikeAcceptedAt = null;
        LastOutcome = ended.Outcome;
        ClearHeld(sendNeutral: false);
    }

    private void OnDetached(LocalPlayerDetachedEvent args)
    {
        ClearHeld(sendNeutral: false);
        CurrentView = null;
        StrikeAcceptedAt = null;
        LastOutcome = null;
    }
}
