using Content.Shared.Atmos.Components;
using Content.Shared.Atmos.EntitySystems;
using JetBrains.Annotations;
using Robust.Client.UserInterface;
// Arcane-Start
using Content.Client._Arcane.SwkWebUI;
using Content.Client._Arcane.SwkWebUI.Windows;
// Arcane-End

namespace Content.Client.UserInterface.Systems.Atmos.GasTank
{
    [UsedImplicitly]
    public sealed class GasTankBoundUserInterface : BoundUserInterface
    {
        [ViewVariables]
        private GasTankWindow? _window;
        // Arcane-Start
        private SwkGasTankWindow? _swk;
        private GasTankBoundUserInterfaceState? _latest;
        // Arcane-End

        public GasTankBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey)
        {
        }

        public void SetOutputPressure(float value)
        {
            SendPredictedMessage(new GasTankSetPressureMessage
            {
                Pressure = value
            });
        }

        public void ToggleInternals()
        {
            SendPredictedMessage(new GasTankToggleInternalsMessage());
        }

        protected override void Open()
        {
            base.Open();
            // Arcane-Start
            if (SwkWebUiSupport.IsSwkEnabled())
            {
                _swk = this.OpenSwk<SwkGasTankWindow>(() => OpenLegacy(true));
                _swk.Title = EntMan.GetComponent<MetaDataComponent>(Owner).EntityName;
                _swk.OnOutputPressure += SetOutputPressure;
                _swk.OnToggleInternals += ToggleInternals;
                _swk.SetTank(Owner, _latest);
                return;
            }

            OpenLegacy();
        }

        private void OpenLegacy(bool fallback = false)
        {
            _swk = null;
            // Arcane-End
            _window = fallback ? this.CreateFallbackWindow<GasTankWindow>() : this.CreateWindow<GasTankWindow>(); // Arcane-Edit: CreateWindow > fallback-aware creation
            _window.Entity = Owner;
            _window.SetTitle(EntMan.GetComponent<MetaDataComponent>(Owner).EntityName);
            _window.OnOutputPressure += SetOutputPressure;
            _window.OnToggleInternals += ToggleInternals;
            // Arcane-Start
            if (_latest != null)
                Refresh(_latest);
            // Arcane-End
        }

        protected override void UpdateState(BoundUserInterfaceState state)
        {
            base.UpdateState(state);
            // Arcane-Start
            if (state is GasTankBoundUserInterfaceState next)
                _latest = next;

            if (_swk != null)
            {
                _swk.SetTank(Owner, _latest);
                return;
            }

            Refresh(state);
        }

        private void Refresh(BoundUserInterfaceState state)
        {
            // Arcane-End

            if (EntMan.TryGetComponent(Owner, out GasTankComponent? component))
            {
                var canConnect = EntMan.System<SharedGasTankSystem>().CanConnectToInternals((Owner, component));
                _window?.Update(canConnect, component.IsConnected, component.ReleasePressure);
            }

            if (state is GasTankBoundUserInterfaceState cast)
                _window?.UpdateState(cast);
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);

            _swk?.Close(); // Arcane
            _window?.Close();
        }
    }
}
