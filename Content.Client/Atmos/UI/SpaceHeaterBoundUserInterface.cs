using Content.Client._Arcane.SwkWebUI; // Arcane
using Content.Client._Arcane.SwkWebUI.Windows; // Arcane
using Content.Shared.Atmos.Piping.Portable.Components;
using JetBrains.Annotations;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client.Atmos.UI;

/// <summary>
///     Initializes a <see cref="SpaceHeaterWindow"/> and updates it when new server messages are received.
/// </summary>
[UsedImplicitly]
public sealed class SpaceHeaterBoundUserInterface : BoundUserInterface
{
    [ViewVariables]
    private SpaceHeaterWindow? _window;
    // Arcane-Start
    [ViewVariables]
    private SwkSpaceHeaterWindow? _swkWindow;
    private SpaceHeaterBoundUserInterfaceState? _lastState;
    // Arcane-End

    public SpaceHeaterBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey)
    {
    }

    protected override void Open()
    {
        base.Open();

        // Arcane-Start
        if (SwkWebUiSupport.IsSwkEnabled())
        {
            _swkWindow = this.CreateWindow<SwkSpaceHeaterWindow>();
            _swkWindow.OnFallbackToLegacy += SwitchToLegacy;
            _swkWindow.OnToggle += OnToggleStatusButtonPressed;
            _swkWindow.OnDeltaTemperature += OnTemperatureRangeChanged;
            _swkWindow.OnModeChanged += mode => SendMessage(new SpaceHeaterChangeModeMessage(mode));
            _swkWindow.OnPowerLevelChanged += lvl => SendMessage(new SpaceHeaterChangePowerLevelMessage(lvl));
            return;
        }
        // Arcane-End

        OpenLegacy(); // Arcane-Edit: extracted legacy window setup for SWK fallback
    }

    // Arcane-Start
    private void OpenLegacy(bool isFallback = false)
    {
        _window = isFallback ? this.CreateFallbackWindow<SpaceHeaterWindow>() : this.CreateWindow<SpaceHeaterWindow>();

        _window.ToggleStatusButton.OnToggled += _ => OnToggleStatusButtonPressed();
        _window.IncreaseTempRange.OnPressed += _ => OnTemperatureRangeChanged(_window.TemperatureChangeDelta);
        _window.DecreaseTempRange.OnPressed += _ => OnTemperatureRangeChanged(-_window.TemperatureChangeDelta);
        _window.ModeSelector.OnItemSelected += OnModeChanged;

        _window.PowerLevelSelector.OnItemSelected += OnPowerLevelChange;
    }

    private void SwitchToLegacy()
    {
        if (_swkWindow != null)
        {
            _swkWindow.OnClose -= Close;
            _swkWindow.Close();
            _swkWindow.Dispose();
            _swkWindow = null;
        }

        if (_window == null)
        {
            OpenLegacy(isFallback: true);
            if (_lastState != null)
                ApplyLegacyState(_lastState);
        }
    }

    private void ApplyLegacyState(SpaceHeaterBoundUserInterfaceState cast)
    {
        if (_window == null)
            return;

        _window.SetActive(cast.Enabled);
        _window.ModeSelector.SelectId((int) cast.Mode);
        _window.PowerLevelSelector.Select((int) cast.PowerLevel);
        _window.MinTemp = cast.MinTemperature;
        _window.MaxTemp = cast.MaxTemperature;
        _window.SetTemperature(cast.TargetTemperature);
    }
    // Arcane-End

    private void OnToggleStatusButtonPressed()
    {
        SendMessage(new SpaceHeaterToggleMessage());
    }

    private void OnTemperatureRangeChanged(float changeAmount)
    {
        SendMessage(new SpaceHeaterChangeTemperatureMessage(changeAmount));
    }

    private void OnModeChanged(OptionButton.ItemSelectedEventArgs args)
    {
        _window?.ModeSelector.SelectId(args.Id);
        SendMessage(new SpaceHeaterChangeModeMessage((SpaceHeaterMode)args.Id));
    }

    private void OnPowerLevelChange(RadioOptionItemSelectedEventArgs<int> args)
    {
        _window?.PowerLevelSelector.Select(args.Id);
        SendMessage(new SpaceHeaterChangePowerLevelMessage((SpaceHeaterPowerLevel)args.Id));
    }

    /// <summary>
    ///     Update the UI state based on server-sent info
    /// </summary>
    /// <param name="state"></param>
    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);
        if (state is not SpaceHeaterBoundUserInterfaceState cast)
            return;

        // Arcane-Start
        _lastState = cast;
        if (_swkWindow != null)
        {
            _swkWindow.UpdateState(cast);
            return;
        }
        // Arcane-End

        ApplyLegacyState(cast); // Arcane-Edit
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (!disposing)
            return;
        _window?.Dispose();
        _swkWindow?.Dispose(); // Arcane
    }
}
