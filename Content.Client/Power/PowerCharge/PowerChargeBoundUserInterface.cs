using Content.Client._Arcane.SwkWebUI; // Arcane
using Content.Client._Arcane.SwkWebUI.Windows; // Arcane
using Content.Shared.Power;
using Robust.Client.UserInterface;

namespace Content.Client.Power.PowerCharge;

public sealed class PowerChargeBoundUserInterface : BoundUserInterface
{
    [ViewVariables]
    private PowerChargeWindow? _window;
    // Arcane-Start
    [ViewVariables]
    private SwkPowerChargeWindow? _swkWindow;
    private PowerChargeState? _lastState;
    private string _windowTitle = string.Empty;
    // Arcane-End

    public PowerChargeBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey)
    {
    }

    public void SetPowerSwitch(bool on)
    {
        SendMessage(new SwitchChargingMachineMessage(on));
    }

    protected override void Open()
    {
        base.Open();
        if (!EntMan.TryGetComponent(Owner, out PowerChargeComponent? component))
            return;

        // Arcane-Start
        _windowTitle = Loc.GetString(component.WindowTitle);
        if (SwkWebUiSupport.IsSwkEnabled())
        {
            _swkWindow = this.CreateWindow<SwkPowerChargeWindow>();
            _swkWindow.InitEntity(Owner, _windowTitle);
            _swkWindow.OnFallbackToLegacy += SwitchToLegacy;
            _swkWindow.OnPowerSwitch += SetPowerSwitch;
            return;
        }
        // Arcane-End

        OpenLegacy(); // Arcane-Edit: extracted legacy window setup for SWK fallback
    }

    // Arcane-Start
    private void OpenLegacy(bool isFallback = false)
    {
        _window = isFallback ? this.CreateFallbackWindow<PowerChargeWindow>() : this.CreateWindow<PowerChargeWindow>();
        _window.UpdateWindow(this, _windowTitle);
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
                _window?.UpdateState(_lastState);
        }
    }
    // Arcane-End

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);
        if (state is not PowerChargeState chargeState)
            return;

        // Arcane-Start
        _lastState = chargeState;
        if (_swkWindow != null)
        {
            _swkWindow.UpdateState(chargeState);
            return;
        }
        // Arcane-End

        _window?.UpdateState(chargeState);
    }
}
