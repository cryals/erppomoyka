using Content.Client._Arcane.SwkWebUI; // Arcane
using Content.Client._Arcane.SwkWebUI.Windows; // Arcane
using Content.Client.Power.EntitySystems;
using Content.Shared.Atmos;
using Content.Shared.Atmos.Piping.Unary.Components;
using Content.Shared.Atmos.Piping.Unary.Systems;
using Content.Shared.Power.Components;
using JetBrains.Annotations;
using Robust.Client.UserInterface;

namespace Content.Client.Atmos.UI
{
    /// <summary>
    /// Initializes a <see cref="GasThermomachineWindow"/> and updates it when new server messages are received.
    /// </summary>
    [UsedImplicitly]
    public sealed class GasThermomachineBoundUserInterface : BoundUserInterface
    {
        [ViewVariables]
        private GasThermomachineWindow? _window;
        // Arcane-Start
        [ViewVariables]
        private SwkGasThermomachineWindow? _swkWindow;
        // Arcane-End

        [ViewVariables]
        private float _minTemp = 0.0f;

        [ViewVariables]
        private float _maxTemp = 0.0f;

        [ViewVariables]
        private bool _isHeater = true;

        public GasThermomachineBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey)
        {
        }

        protected override void Open()
        {
            base.Open();

            // Arcane-Start
            if (SwkWebUiSupport.IsSwkEnabled())
            {
                _swkWindow = this.CreateWindow<SwkGasThermomachineWindow>();
                _swkWindow.SetEntity(Owner);
                _swkWindow.OnFallbackToLegacy += SwitchToLegacy;
                _swkWindow.OnToggle += OnToggleStatusButtonPressed;
                _swkWindow.OnTemperatureChanged += OnTemperatureChanged;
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
            _window = isFallback ? this.CreateFallbackWindow<GasThermomachineWindow>() : this.CreateWindow<GasThermomachineWindow>();
            _window.ToggleStatusButton.OnToggled += _ => OnToggleStatusButtonPressed();
            _window.TemperatureSpinbox.OnValueChanged += _ => OnTemperatureChanged(_window.TemperatureSpinbox.Value);
            _window.Entity = Owner;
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

        private void OnToggleStatusButtonPressed()
        {
            SendPredictedMessage(new GasThermomachineToggleMessage());
        }

        private void OnTemperatureChanged(float value)
        {
            var actual = 0f;
            if (_isHeater)
                actual = Math.Min(value, _maxTemp);
            else
                actual = Math.Max(value, _minTemp);
            actual = Math.Max(actual, Atmospherics.TCMB);
            if (!MathHelper.CloseTo(actual, value, 0.09))
            {
                _window?.SetTemperature(actual);
                // Arcane-Start
                if (_swkWindow != null)
                    SendPredictedMessage(new GasThermomachineChangeTemperatureMessage(actual));
                // Arcane-End
                return;
            }

            SendPredictedMessage(new GasThermomachineChangeTemperatureMessage(actual));
        }

        public override void Update()
        {
            if ((_window == null && _swkWindow == null) || !EntMan.TryGetComponent(Owner, out GasThermoMachineComponent? thermo)) // Arcane-Edit
                return;

            var system = EntMan.System<SharedGasThermoMachineSystem>();
            _minTemp = thermo.MinTemperature;
            _maxTemp = thermo.MaxTemperature;
            _isHeater = system.IsHeater(thermo);

            var receiverSys = EntMan.System<PowerReceiverSystem>();
            SharedApcPowerReceiverComponent? receiver = null;

            receiverSys.ResolveApc(Owner, ref receiver);

            var title = _isHeater switch
            {
                false => Loc.GetString("comp-gas-thermomachine-ui-title-freezer"),
                true => Loc.GetString("comp-gas-thermomachine-ui-title-heater")
            };

            // Arcane-Start
            if (_swkWindow != null)
            {
                var enabled = receiver != null && !receiver.PowerDisabled;
                var rangeMin = _isHeater ? Atmospherics.T20C : MathF.Max(Atmospherics.TCMB, _minTemp);
                var rangeMax = _isHeater ? MathF.Max(Atmospherics.T20C + 1f, _maxTemp) : Atmospherics.T20C;
                _swkWindow.UpdateThermo(title, _isHeater, enabled, thermo.TargetTemperature, rangeMin, rangeMax);
                return;
            }
            // Arcane-End

            _window!.SetTemperature(thermo.TargetTemperature);

            // Also set in frameupdates.
            if (receiver != null)
            {
                _window.SetActive(!receiver.PowerDisabled);
            }

            _window.Title = title;
        }
    }
}
