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

    /// <inheritdoc />
    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<FloatCycleViewEvent>(OnView);
        SubscribeNetworkEvent<FloatCycleEndedEvent>(OnEnd);
        SubscribeLocalEvent<LocalPlayerDetachedEvent>(OnDetached);
    }

    private void OnView(FloatCycleViewEvent view)
    {
        if (_player.LocalEntity is not { } actor || view.Actor != GetNetEntity(actor))
            return;

        CurrentView = view;
        LastOutcome = null;
    }

    private void OnEnd(FloatCycleEndedEvent ended)
    {
        if (CurrentView?.Nonce != ended.Nonce)
            return;

        CurrentView = null;
        LastOutcome = ended.Outcome;
    }

    private void OnDetached(LocalPlayerDetachedEvent args)
    {
        CurrentView = null;
        LastOutcome = null;
    }
}
