using System.Linq;
using Content.Arcane.Common.CCVar;
using Content.Arcane.Common.Input;
using Content.Arcane.Shared.Fishing;
using Content.Client.Gameplay;
using Content.Goobstation.Shared.Fishing.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Trauma.Common.MouseWheel;
using Robust.Client.Graphics;
using Robust.Client.Input;
using Robust.Client.State;
using Robust.Client.UserInterface;
using Robust.Shared.Configuration;
using Robust.Shared.Input.Binding;
using Robust.Shared.Timing;

namespace Content.Arcane.Client.Fishing;

public sealed partial class FloatCycleClientSystem
{
    private static readonly TimeSpan ClientInputInterval = TimeSpan.FromMilliseconds(250);

    [Dependency] private IClyde _clyde = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private IInputManager _input = default!;
    [Dependency] private IStateManager _state = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IUserInterfaceManager _ui = default!;

    private TimeSpan _nextInput;
    private uint? _heldNonce;
    private bool _heldPull;
    private uint? _directionNonce;
    private FloatIntent _wireDirection;

    private void InitializeInput()
    {
        SubscribeLocalEvent<UnmodifiedWorldWheelEvent>(OnWheel);
        SubscribeLocalEvent<WheelZoomAttemptEvent>(OnWheelZoomAttempt);
        _clyde.OnWindowFocused += OnWindowFocused;
        var context = _input.Contexts.GetContext("human");
        context.AddFunction(ArcaneKeyFunctions.FishingPull);
        context.AddFunction(ArcaneKeyFunctions.FishingRelease);
        CommandBinds.Builder
            .Bind(ArcaneKeyFunctions.FishingPull, InputCmdHandler.FromDelegate(_ => OnKeyDown(true), _ => OnKeyUp(true)))
            .Bind(ArcaneKeyFunctions.FishingRelease, InputCmdHandler.FromDelegate(_ => OnKeyDown(false), _ => OnKeyUp(false)))
            .Register<FloatCycleClientSystem>();
    }

    /// <inheritdoc />
    public override void Shutdown()
    {
        _clyde.OnWindowFocused -= OnWindowFocused;
        CommandBinds.Unregister<FloatCycleClientSystem>();
        base.Shutdown();
    }

    private void OnWindowFocused(WindowFocusedEventArgs args)
    {
        if (!args.Focused && args.Window == _clyde.MainWindow)
            ClearHeld(sendNeutral: true);
    }

    private bool CanControl(out FloatCycleViewEvent view)
    {
        view = default!;
        // Fresh input is routed by the main viewport or gameplay bindings; focus loss clears held input.
        if (_state.CurrentState is not GameplayState ||
            _ui.KeyboardFocused != null || _ui.ModalRoot.Children.Any(child => child.VisibleInTree) ||
            _ui.ControlFocused != null ||
            _player.LocalEntity is not { } actor || CurrentView is not { } current ||
            !TryGetEntity(current.Rod, out var rod) || rod == null ||
            !_hands.TryGetActiveItem(actor, out var active) || active != rod)
        {
            return false;
        }

        view = current;
        return true;
    }

    private void OnWheelZoomAttempt(ref WheelZoomAttemptEvent args)
    {
        if (CurrentView is { } view && GetNetEntity(args.Actor) == view.Actor &&
            TryGetEntity(view.Rod, out var viewRod) && viewRod is { } activeRod &&
            _hands.IsHolding(args.Actor, activeRod))
        {
            args.Cancelled = true;
            return;
        }

        // A stock cast has no float-cycle snapshot, but its lure and holder are replicated.
        foreach (var held in _hands.EnumerateHeld(args.Actor))
        {
            if (!TryComp<FishingRodComponent>(held, out var rod) || rod.FishingLure is not { } lure ||
                !TryComp<FishingLureComponent>(lure, out var fishingLure) || fishingLure.Fisher != args.Actor ||
                fishingLure.FishingRod != held)
            {
                continue;
            }

            args.Cancelled = true;
            return;
        }
    }

    private void OnWheel(ref UnmodifiedWorldWheelEvent args)
    {
        if (args.Claimed || args.Delta.Y == 0f || !float.IsFinite(args.Delta.Y) ||
            !_cfg.GetCVar(ArcaneCVars.FishingMouseWheel) ||
            !CanControl(out var view) || _heldNonce == view.Nonce ||
            ResolveIntent(view.Phase, args.Delta.Y > 0) is not { } intent)
        {
            return;
        }

        args.Claimed = true;
        Send(view.Nonce, intent);
    }

    private void OnKeyDown(bool pull)
    {
        if (!CanControl(out var view) || ResolveIntent(view.Phase, pull) is not { } intent)
        {
            return;
        }

        _heldNonce = view.Nonce;
        _heldPull = pull;
        Send(view.Nonce, intent);
    }

    private void OnKeyUp(bool pull)
    {
        if (_heldNonce != null && _heldPull == pull)
            ClearHeld(sendNeutral: true);
    }

    /// <inheritdoc />
    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        if (_heldNonce == null && _directionNonce == null)
            return;

        if (!CanControl(out var view) ||
            _heldNonce != null && _heldNonce != view.Nonce ||
            _directionNonce != null && _directionNonce != view.Nonce)
        {
            ClearHeld(sendNeutral: true);
            return;
        }

        // A held key can renew one direction, but never repeats the strike or resumes after a focus change.
        if (_heldNonce != null && view.Phase is FloatPhase.Strike or FloatPhase.Fight)
            Send(view.Nonce, _heldPull ? FloatIntent.Pull : FloatIntent.Release);
    }

    private static FloatIntent? ResolveIntent(FloatPhase phase, bool pull)
    {
        return phase switch
        {
            FloatPhase.Nibble when pull => FloatIntent.Strike,
            FloatPhase.Strike or FloatPhase.Fight => pull ? FloatIntent.Pull : FloatIntent.Release,
            _ => null,
        };
    }

    private void ClearHeld(bool sendNeutral)
    {
        if (sendNeutral && _directionNonce is { } nonce)
            StopDirection(nonce);

        _directionNonce = null;
        _wireDirection = FloatIntent.Neutral;
        _heldNonce = null;
    }

    private void StopDirection(uint nonce)
    {
        RaiseNetworkEvent(new FloatCycleInputEvent(nonce, FloatIntent.Neutral));
        _directionNonce = null;
        _wireDirection = FloatIntent.Neutral;
    }

    private void Send(uint nonce, FloatIntent intent)
    {
        var now = _timing.RealTime;
        if (now < _nextInput)
        {
            if (_directionNonce == nonce && intent != _wireDirection && intent is FloatIntent.Pull or FloatIntent.Release)
                StopDirection(nonce);
            return;
        }

        _nextInput = now + ClientInputInterval;
        if (intent is FloatIntent.Pull or FloatIntent.Release)
        {
            _directionNonce = nonce;
            _wireDirection = intent;
        }
        RaiseNetworkEvent(new FloatCycleInputEvent(nonce, intent));
    }
}
