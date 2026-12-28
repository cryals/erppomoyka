using Content.Shared.MachineLinking;
using Robust.Client.UserInterface;

// Arcane-Start
using Content.Client._Arcane.SwkWebUI;
using Content.Client._Arcane.SwkWebUI.Windows;
// Arcane-End

namespace Content.Client.MachineLinking.UI;

public sealed class SignalTimerBoundUserInterface : BoundUserInterface
{
    [ViewVariables]
    private SignalTimerWindow? _window;

    // Arcane-Start
    private SwkSignalTimerWindow? _swk;
    private SignalTimerBoundUserInterfaceState? _state;
    // Arcane-End

    public SignalTimerBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey)
    {
    }

    protected override void Open()
    {
        base.Open();

        // Arcane-Start
        if (SwkWebUiSupport.IsSwkEnabled())
        {
            _swk = this.OpenSwk<SwkSignalTimerWindow>(() => OpenLegacy(true));
            _swk.OnStartTimer += StartTimer;
            _swk.OnCurrentTextChanged += OnTextChanged;
            _swk.OnCurrentDelayChanged += OnDelayChanged;
            if (_state != null)
                _swk.SetState(_state);
            return;
        }

        OpenLegacy();
    }

    private void OpenLegacy(bool fallback = false)
    {
        _swk = null;
        // Arcane-End
        // Arcane-Edit-Start
        _window = fallback
            ? this.CreateFallbackWindow<SignalTimerWindow>()
            : this.CreateWindow<SignalTimerWindow>();
        // Arcane-Edit-End
        _window.OnStartTimer += StartTimer;
        _window.OnCurrentTextChanged += OnTextChanged;
        _window.OnCurrentDelayChanged += OnDelayChanged; // Mono
        // Arcane-Start
        if (_state != null)
            ApplyState(_state);
        // Arcane-End
    }

    public void StartTimer()
    {
        SendMessage(new SignalTimerStartMessage());
    }

    private void OnTextChanged(string newText)
    {
        SendMessage(new SignalTimerTextChangedMessage(newText));
    }

    private void OnDelayChanged(TimeSpan newDelay) // Mono
    {
        if (_window == null && _swk == null) // Arcane-Edit: legacy window > either active window
            return;
        SendMessage(new SignalTimerDelayChangedMessage(newDelay)); // Mono
    }

    /// <summary>
    /// Update the UI state based on server-sent info
    /// </summary>
    /// <param name="state"></param>
    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);

        // Arcane-Start
        if (state is SignalTimerBoundUserInterfaceState current)
            ApplyState(current);
    }

    private void ApplyState(SignalTimerBoundUserInterfaceState cast)
    {
        _state = cast;
        _swk?.SetState(cast);
        // Arcane-End
        if (_window == null) // Arcane-Edit: combined state and window check > typed state
            return;

        _window.SetCurrentText(cast.CurrentText);
        _window.SetCurrentDelay(cast.CurrentDelay); // Mono
        _window.SetShowText(cast.ShowText);
        _window.SetTriggerTime(cast.TriggerTime);
        _window.SetTimerStarted(cast.TimerStarted);
        _window.SetHasAccess(cast.HasAccess);
    }
}
