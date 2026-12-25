using Content.Client._Arcane.SwkWebUI; // Arcane
using Content.Client._Arcane.SwkWebUI.Windows; // Arcane
using Content.Shared.Atmos.Piping.Binary.Components;
using Content.Shared.IdentityManagement;
using Content.Shared.Localizations;
using JetBrains.Annotations;
using Robust.Client.UserInterface;

namespace Content.Client.Atmos.UI
{
    /// <summary>
    /// Initializes a <see cref="GasVolumePumpWindow"/> and updates it when new server messages are received.
    /// </summary>
    [UsedImplicitly]
    public sealed class GasVolumePumpBoundUserInterface : BoundUserInterface
    {
        [ViewVariables]
        private float _maxTransferRate;

        [ViewVariables]
        private GasVolumePumpWindow? _window;
        // Arcane-Start
        [ViewVariables]
        private SwkGasVolumePumpWindow? _swkWindow;
        // Arcane-End

        public GasVolumePumpBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey)
        {
        }

        protected override void Open()
        {
            base.Open();

            if (EntMan.TryGetComponent(Owner, out GasVolumePumpComponent? pump))
            {
                _maxTransferRate = pump.MaxTransferRate;
            }

            // Arcane-Start
            if (SwkWebUiSupport.IsSwkEnabled())
            {
                _swkWindow = this.CreateWindow<SwkGasVolumePumpWindow>();
                _swkWindow.OnFallbackToLegacy += SwitchToLegacy;
                _swkWindow.OnToggleStatus += OnToggleStatusButtonPressed;
                _swkWindow.OnValueChanged += OnSwkTransferRateChanged;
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
            _window = isFallback ? this.CreateFallbackWindow<GasVolumePumpWindow>() : this.CreateWindow<GasVolumePumpWindow>();
            _window.ToggleStatusButtonPressed += OnToggleStatusButtonPressed;
            _window.PumpTransferRateChanged += OnPumpTransferRatePressed;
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

        private void OnSwkTransferRateChanged(float value)
        {
            var rate = Math.Clamp(value, 0f, _maxTransferRate);
            SendPredictedMessage(new GasVolumePumpChangeTransferRateMessage(rate));
        }
        // Arcane-End

        private void OnToggleStatusButtonPressed(bool status)
        {
            SendPredictedMessage(new GasVolumePumpToggleStatusMessage(status));
        }

        private void OnPumpTransferRatePressed(string value)
        {
            var rate = UserInputParser.TryFloat(value, out var parsed) ? parsed : 0f;
            rate = Math.Clamp(rate, 0f, _maxTransferRate);

            SendPredictedMessage(new GasVolumePumpChangeTransferRateMessage(rate));
        }

        public override void Update()
        {
            base.Update();

            // Arcane-Start
            if (_swkWindow != null && EntMan.TryGetComponent(Owner, out GasVolumePumpComponent? swkPump))
            {
                _maxTransferRate = swkPump.MaxTransferRate;
                _swkWindow.UpdatePump(Identity.Name(Owner, EntMan), swkPump.Enabled, swkPump.TransferRate, swkPump.MaxTransferRate);
                return;
            }
            // Arcane-End

            if (_window is null || !EntMan.TryGetComponent(Owner, out GasVolumePumpComponent? pump))
                return;

            _window.Title = Identity.Name(Owner, EntMan);
            _window.SetPumpStatus(pump.Enabled);
            _window.SetTransferRate(pump.TransferRate);
        }
    }
}
