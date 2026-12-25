using Content.Client._Arcane.SwkWebUI; // Arcane
using Content.Client._Arcane.SwkWebUI.Windows; // Arcane
using Content.Shared.Atmos;
using Content.Shared.Atmos.Components;
using Content.Shared.Atmos.Piping.Binary.Components;
using Content.Shared.IdentityManagement;
using JetBrains.Annotations;
using Robust.Client.UserInterface;

namespace Content.Client.Atmos.UI;

/// <summary>
/// Initializes a <see cref="GasPressurePumpWindow"/> and updates it when new server messages are received.
/// </summary>
[UsedImplicitly]
public sealed class GasPressurePumpBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    [ViewVariables]
    private GasPressurePumpWindow? _window;
    // Arcane-Start
    [ViewVariables]
    private SwkGasPressurePumpWindow? _swkWindow;
    // Arcane-End

    protected override void Open()
    {
        base.Open();

        // Arcane-Start
        if (SwkWebUiSupport.IsSwkEnabled())
        {
            _swkWindow = this.CreateWindow<SwkGasPressurePumpWindow>();
            _swkWindow.OnFallbackToLegacy += SwitchToLegacy;
            _swkWindow.OnToggleStatus += OnToggleStatusButtonPressed;
            _swkWindow.OnValueChanged += OnPumpOutputPressurePressed;
            Update();
            return;
        }
        // Arcane-End

        OpenLegacy(); // Arcane-Edit: extracted legacy window setup for SWK fallback
        Update();
    }

    // Arcane-Start
    private void OpenLegacy(bool isFallback = false)
    {
        _window = isFallback ? this.CreateFallbackWindow<GasPressurePumpWindow>() : this.CreateWindow<GasPressurePumpWindow>();
        _window.ToggleStatusButtonPressed += OnToggleStatusButtonPressed;
        _window.PumpOutputPressureChanged += OnPumpOutputPressurePressed;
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
            Update();
        }
    }
    // Arcane-End

    public override void Update()
    {
        // Arcane-Start
        if (_swkWindow != null)
        {
            var title = Identity.Name(Owner, EntMan);
            if (!EntMan.TryGetComponent(Owner, out GasPressurePumpComponent? swkPump))
                return;

            _swkWindow.UpdatePump(title, swkPump.Enabled, swkPump.TargetPressure, swkPump.MaxTargetPressure);
            return;
        }
        // Arcane-End

        if (_window == null)
            return;

        _window.Title = Identity.Name(Owner, EntMan);

        if (!EntMan.TryGetComponent(Owner, out GasPressurePumpComponent? pump))
            return;

        _window.SetPumpStatus(pump.Enabled);
        _window.MaxPressure = pump.MaxTargetPressure;
        _window.SetOutputPressure(pump.TargetPressure);
    }

    private void OnToggleStatusButtonPressed(bool status)
    {
        SendPredictedMessage(new GasPressurePumpToggleStatusMessage(status));
    }

    private void OnPumpOutputPressurePressed(float value)
    {
        SendPredictedMessage(new GasPressurePumpChangeOutputPressureMessage(value));
    }
}
