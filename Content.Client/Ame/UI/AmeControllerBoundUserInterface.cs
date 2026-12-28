using Content.Shared.Ame.Components;
using JetBrains.Annotations;
using Robust.Client.UserInterface;
// Arcane-Start
using Content.Client._Arcane.SwkWebUI;
using Content.Client._Arcane.SwkWebUI.Windows;
// Arcane-End

namespace Content.Client.Ame.UI
{
    [UsedImplicitly]
    public sealed class AmeControllerBoundUserInterface : BoundUserInterface
    {
        private AmeWindow? _window;

        public AmeControllerBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey)
        {
        }

        protected override void Open()
        {
            base.Open();

            // Arcane-Start
            if (SwkWebUiSupport.IsSwkEnabled())
            {
                _swk = this.OpenSwk<SwkDeviceWindow>(() => OpenLegacy(true));
                Refresh();
                return;
            }

            OpenLegacy();
        }

        private AmeControllerBoundUserInterfaceState? _latest;
        private SwkDeviceWindow? _swk;

        private void Refresh()
        {
            if (_latest is not { } current)
                return;
            if (_swk == null)
            {
                _window?.UpdateState(current);
                return;
            }

            static string L(string key) => Loc.GetString("ame-window-" + key);
            _swk.ShowRows(L("title"),
            [
                new(L("engine-status-label"), L(current.Injecting
                        ? "engine-injection-status-injecting-label" : "engine-injection-status-not-injecting-label"),
                    new SwkDeviceWindow.Command("inject", L("toggle-injection-button"),
                        () => ButtonPressed(UiButton.ToggleInjection),
                        !current.HasPower || !current.HasFuelJar || !current.IsMaster, current.Injecting)),
                new(L("fuel-status-label"), current.HasFuelJar ? $"{current.FuelAmount}" : L("fuel-not-inserted-text"),
                    new SwkDeviceWindow.Command("eject", L("eject-button"), () => ButtonPressed(UiButton.Eject), !current.HasFuelJar)),
                new(L("injection-amount-label"), $"{current.InjectionAmount}",
                    new("less", L("decrease-fuel-button"), () => ButtonPressed(UiButton.DecreaseFuel), !current.HasPower),
                    new("more", L("increase-fuel-button"), () => ButtonPressed(UiButton.IncreaseFuel), !current.HasPower)),
                new(L("core-count-label"), $"{current.CoreCount}"),
                new(L("power-currentsupply-label"), $"{current.CurrentPowerSupply:N1} kW"),
                new(L("power-targetsupply-label"), $"{current.TargetedPowerSupply:N1} kW"),
            ]);
        }

        private void OpenLegacy(bool fallback = false)
        {
            _swk = null;
            // Arcane-End
            _window = fallback ? this.CreateFallbackWindow<AmeWindow>() : this.CreateWindow<AmeWindow>(); // Arcane-Edit: CreateWindow > fallback-aware creation
            _window.OnAmeButton += ButtonPressed;
            Refresh(); // Arcane
        }

        /// <summary>
        /// Update the ui each time new state data is sent from the server.
        /// </summary>
        /// <param name="state">
        /// Data of the <see cref="SharedReagentDispenserComponent"/> that this ui represents.
        /// Sent from the server.
        /// </param>
        protected override void UpdateState(BoundUserInterfaceState state)
        {
            base.UpdateState(state);

            var castState = (AmeControllerBoundUserInterfaceState) state;
            // Arcane-Edit-Start
            _latest = castState;
            Refresh();
            // Arcane-Edit-End
        }

        public void ButtonPressed(UiButton button)
        {
            SendMessage(new UiButtonPressedMessage(button));
        }
    }
}
