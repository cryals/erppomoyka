using Content.Client._Arcane.SwkWebUI; // Arcane
using Content.Client._Arcane.SwkWebUI.Windows; // Arcane
using Content.Client.Power.APC.UI;
using Content.Shared.Access.Systems;
using Content.Shared.APC;
using JetBrains.Annotations;
using Robust.Client.UserInterface;

namespace Content.Client.Power.APC
{
    [UsedImplicitly]
    public sealed class ApcBoundUserInterface : BoundUserInterface
    {
        [ViewVariables]
        private ApcMenu? _menu;
        // Arcane-Start
        [ViewVariables]
        private SwkApcWindow? _swkMenu;
        private ApcBoundInterfaceState? _lastState;
        private bool _hasAccess;
        // Arcane-End

        public ApcBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey)
        {
        }

        protected override void Open()
        {
            base.Open();

            // Arcane-Start
            _hasAccess = false;
            if (PlayerManager.LocalEntity != null)
            {
                var accessReader = EntMan.System<AccessReaderSystem>();
                _hasAccess = accessReader.IsAllowed((EntityUid) PlayerManager.LocalEntity, Owner);
            }

            if (SwkWebUiSupport.IsSwkEnabled())
            {
                _swkMenu = this.CreateWindow<SwkApcWindow>();
                _swkMenu.SetEntity(Owner);
                _swkMenu.OnBreaker += BreakerPressed;
                _swkMenu.OnFallbackToLegacy += SwitchToLegacy;
                _swkMenu.SetAccessEnabled(_hasAccess);
                return;
            }
            // Arcane-End

            OpenLegacy(); // Arcane-Edit: extracted legacy window setup for SWK fallback
        }

        // Arcane-Start
        private void OpenLegacy(bool isFallback = false)
        {
            _menu = isFallback ? this.CreateFallbackWindow<ApcMenu>() : this.CreateWindow<ApcMenu>();
            _menu.SetEntity(Owner);
            _menu.OnBreaker += BreakerPressed;
            _menu?.SetAccessEnabled(_hasAccess);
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
                    _menu?.UpdateState(_lastState);
            }
        }
        // Arcane-End

        protected override void UpdateState(BoundUserInterfaceState state)
        {
            base.UpdateState(state);

            var castState = (ApcBoundInterfaceState) state;
            // Arcane-Start
            _lastState = castState;
            if (_swkMenu != null)
            {
                _swkMenu.UpdateState(castState);
                return;
            }
            // Arcane-End
            _menu?.UpdateState(castState);
        }

        public void BreakerPressed()
        {
            SendMessage(new ApcToggleMainBreakerMessage());
        }
    }
}
