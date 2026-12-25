using Content.Client._Arcane.SwkWebUI; // Arcane
using Content.Client._Arcane.SwkWebUI.Windows; // Arcane
using Content.Shared.Disposal.Components;
using JetBrains.Annotations;
using Robust.Client.UserInterface;
using System.Collections.Generic;

namespace Content.Client.Disposal.Router
{
    /// <summary>
    /// Initializes a <see cref="DisposalRouterWindow"/> and updates it when new server messages are received.
    /// </summary>
    [UsedImplicitly]
    public sealed class DisposalRouterBoundUserInterface : BoundUserInterface
    {
        private DisposalRouterWindow? _window;
        // Arcane-Start
        private SwkDisposalRouterWindow? _swkWindow;
        private DisposalRouterUserInterfaceState? _lastState;
        // Arcane-End

        private const int TagLimit = 150;

        public DisposalRouterBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey)
        {
        }

        protected override void Open()
        {
            base.Open();

            // Arcane-Start
            if (SwkWebUiSupport.IsSwkEnabled())
            {
                _swkWindow = this.CreateWindow<SwkDisposalRouterWindow>();
                _swkWindow.OnFallbackToLegacy += SwitchToLegacy;
                _swkWindow.OnSubmitTag += AcceptButtonPressed;

                var initial = EntMan.TryGetComponent<DisposalRouterComponent>(Owner, out var swkRouter) && swkRouter.Tags.Count > 0
                    ? string.Join(",", swkRouter.Tags)
                    : string.Empty;
                _swkWindow.UpdateTag(initial, true);
                return;
            }
            // Arcane-End

            OpenLegacy(); // Arcane-Edit: extracted legacy window setup for SWK fallback
        }

        // Arcane-Start
        private void OpenLegacy(bool isFallback = false)
        {
            _window = isFallback ? this.CreateFallbackWindow<DisposalRouterWindow>() : this.CreateWindow<DisposalRouterWindow>();

            _window.Confirm.OnPressed += _ => AcceptButtonPressed(_window.TagInput.Text);
            _window.TagInput.OnTextEntered += args => AcceptButtonPressed(args.Text);

            if (EntMan.TryGetComponent<DisposalRouterComponent>(Owner, out var router) &&
                router.Tags.Count > 0)
            {
                _window.TagInput.Text = string.Join(",", router.Tags);
            }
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

        private void AcceptButtonPressed(string tag)
        {
            SendMessage(new DisposalRouterUiActionMessage(tag, TagLimit));
            Close();
        }

        protected override void UpdateState(BoundUserInterfaceState state)
        {
            base.UpdateState(state);

            if (state is not DisposalRouterUserInterfaceState cast)
            {
                return;
            }

            // Arcane-Start
            _lastState = cast;
            if (_swkWindow != null)
            {
                _swkWindow.UpdateTag(cast.Tags, true);
                return;
            }
            // Arcane-End

            _window?.UpdateState(cast);
        }
    }
}
