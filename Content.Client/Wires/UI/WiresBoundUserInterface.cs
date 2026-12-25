using Content.Client._Arcane.SwkWebUI; // Arcane
using Content.Client._Arcane.SwkWebUI.Windows; // Arcane
using Content.Shared.Wires;
using Robust.Client.UserInterface;

namespace Content.Client.Wires.UI
{
    public sealed class WiresBoundUserInterface : BoundUserInterface
    {
        [ViewVariables]
        private WiresMenu? _menu;
        // Arcane-Start
        [ViewVariables]
        private SwkWiresWindow? _swkMenu;
        private WiresBoundUserInterfaceState? _lastState;
        // Arcane-End

        public WiresBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey)
        {
        }

        protected override void Open()
        {
            base.Open();
            // Arcane-Start
            if (SwkWebUiSupport.IsSwkEnabled())
            {
                _swkMenu = this.CreateWindow<SwkWiresWindow>();
                _swkMenu.OnFallbackToLegacy += SwitchToLegacy;
                _swkMenu.OnWireAction += PerformAction;
                return;
            }
            // Arcane-End

            OpenLegacy(); // Arcane-Edit: extracted legacy window setup for SWK fallback
        }

        // Arcane-Start
        private void OpenLegacy(bool isFallback = false)
        {
            _menu = isFallback ? this.CreateFallbackWindow<WiresMenu>() : this.CreateWindow<WiresMenu>();
            _menu.OnAction += PerformAction;
        }

        private void SwitchToLegacy()
        {
            if (_swkMenu != null)
            {
                _swkMenu.OnClose -= Close;
                _swkMenu.Close();
                _swkMenu.Dispose();
                _swkMenu = null;
            }

            if (_menu == null)
            {
                OpenLegacy(isFallback: true);
                if (_lastState != null)
                    _menu?.Populate(_lastState);
            }
        }
        // Arcane-End

        protected override void UpdateState(BoundUserInterfaceState state)
        {
            base.UpdateState(state);
            var cast = (WiresBoundUserInterfaceState) state;
            // Arcane-Start
            _lastState = cast;
            if (_swkMenu != null)
            {
                _swkMenu.Populate(cast);
                return;
            }
            // Arcane-End
            _menu?.Populate(cast);
        }

        public void PerformAction(int id, WiresAction action)
        {
            SendMessage(new WiresActionMessage(id, action));
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (!disposing)
                return;

            _menu?.Dispose();
            _swkMenu?.Dispose(); // Arcane
        }
    }
}
