using Content.Arcane.Shared.Fishing;
using Robust.Client.Player;
using Robust.Shared.Player;

namespace Content.Arcane.Client.Fishing;

/// <summary>
/// Keeps the current fisher's private, server-authoritative presentation state.
/// </summary>
public sealed partial class FloatCycleClientSystem : EntitySystem
{
    [Dependency] private IPlayerManager _player = default!;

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
