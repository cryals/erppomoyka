using Content.Shared.Research;
using Content.Shared.Research.Components;
using Robust.Client.UserInterface;
// Arcane-Start
using Content.Client._Arcane.SwkWebUI;
using Content.Client._Arcane.SwkWebUI.Windows;
// Arcane-End

namespace Content.Client.Research.UI
{
    public sealed class DiskConsoleBoundUserInterface : BoundUserInterface
    {
        [ViewVariables]
        private DiskConsoleMenu? _menu;

        public DiskConsoleBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey)
        {
        }

        protected override void Open()
        {
            base.Open();

            // Arcane-Start
            if (SwkWebUiSupport.IsSwkEnabled())
            {
                _web = this.OpenSwk<SwkDiskConsoleWindow>(() => OpenLegacy(true));
                _web.Server += () => SendMessage(new ConsoleServerSelectionMessage());
                _web.Print += () => SendMessage(new DiskConsolePrintDiskMessage());
                if (_latest != null)
                    _web.Refresh(_latest);
                return;
            }

            OpenLegacy();
        }

        private SwkDiskConsoleWindow? _web;
        private DiskConsoleBoundUserInterfaceState? _latest;

        private void OpenLegacy(bool fallback = false)
        {
            _web = null;
            // Arcane-End
            _menu = fallback ? this.CreateFallbackWindow<DiskConsoleMenu>() : this.CreateWindow<DiskConsoleMenu>(); // Arcane-Edit: CreateWindow > fallback-aware creation
            // Arcane-Start
            if (_latest != null)
                _menu.Update(_latest);
            // Arcane-End

            _menu.OnServerButtonPressed += () =>
            {
                SendMessage(new ConsoleServerSelectionMessage());
            };
            _menu.OnPrintButtonPressed += () =>
            {
                SendMessage(new DiskConsolePrintDiskMessage());
            };
        }

        protected override void UpdateState(BoundUserInterfaceState state)
        {
            base.UpdateState(state);

            if (state is not DiskConsoleBoundUserInterfaceState msg)
                return;

            // Arcane-Start
            _latest = msg;
            _web?.Refresh(msg);
            // Arcane-End
            _menu?.Update(msg);
        }
    }
}
