using Content.Client._Arcane.SwkWebUI; // Arcane
using Content.Client._Arcane.SwkWebUI.Windows; // Arcane
using Content.Shared.Disposal.Components;
using JetBrains.Annotations;
using Robust.Client.UserInterface;

namespace Content.Client.Disposal.Tagger
{
    /// <summary>
    /// Initializes a <see cref="DisposalTaggerWindow"/> and updates it when new server messages are received.
    /// </summary>
    [UsedImplicitly]
    public sealed class DisposalTaggerBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
    {
        private DisposalTaggerWindow? _window;
        // Arcane-Start
        private SwkDisposalTaggerWindow? _swkWindow;
        // Arcane-End

        public const int TagLimit = 30;

        protected override void Open()
        {
            base.Open();

            // Arcane-Start
            if (SwkWebUiSupport.IsSwkEnabled())
            {
                _swkWindow = this.CreateWindow<SwkDisposalTaggerWindow>();
                _swkWindow.OnFallbackToLegacy += SwitchToLegacy;
                _swkWindow.OnSubmitTag += NewRoute;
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
            _window = isFallback ? this.CreateFallbackWindow<DisposalTaggerWindow>() : this.CreateWindow<DisposalTaggerWindow>();
            _window.OnRouteChanged += NewRoute;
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

        private void NewRoute(string route)
        {
            SendMessage(new DisposalTaggerUiActionMessage(route, TagLimit));
            Close();
        }

        public override void Update()
        {
            base.Update();

            if (!EntMan.TryGetComponent<DisposalTaggerComponent>(Owner, out var tagger))
                return;

            // Arcane-Start
            if (_swkWindow != null)
            {
                _swkWindow.UpdateTag(tagger.Tag ?? string.Empty, tagger.Editable);
                return;
            }
            // Arcane-End

            _window?.Populate(tagger.Tag, tagger.Editable);
        }
    }
}
