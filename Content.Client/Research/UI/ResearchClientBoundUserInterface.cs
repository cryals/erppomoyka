using Content.Shared.Research.Components;
using Robust.Client.UserInterface;
// Arcane-Start
using Content.Client._Arcane.SwkWebUI;
using Content.Client._Arcane.SwkWebUI.Windows;
// Arcane-End

namespace Content.Client.Research.UI
{
    public sealed class ResearchClientBoundUserInterface : BoundUserInterface
    {
        [ViewVariables]
        private ResearchClientServerSelectionMenu? _menu;

        public ResearchClientBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey)
        {
            SendMessage(new ResearchClientSyncMessage());
        }

        protected override void Open()
        {
            base.Open();
            // Arcane-Start
            if (SwkWebUiSupport.IsSwkEnabled())
            {
                _swk = this.OpenSwk<SwkChoiceWindow>(() => OpenLegacy(true));
                _swk.Title = Loc.GetString("research-client-server-selection-menu-title");
                _swk.OnChoice += value =>
                {
                    if (!int.TryParse(value, out var id))
                        return;
                    if (_latest?.SelectedServerId == id)
                        DeselectServer();
                    else
                        SelectServer(id);
                };
                Refresh();
                return;
            }

            OpenLegacy();
        }

        private SwkChoiceWindow? _swk;
        private ResearchClientBoundInterfaceState? _latest;

        private void OpenLegacy(bool fallback = false)
        {
            _swk = null;
            // Arcane-End
            _menu = fallback ? this.CreateFallbackWindow<ResearchClientServerSelectionMenu>() : this.CreateWindow<ResearchClientServerSelectionMenu>(); // Arcane-Edit: CreateWindow > fallback-aware creation
            _menu.OnServerSelected += SelectServer;
            _menu.OnServerDeselected += DeselectServer;
            Refresh(); // Arcane
        }

        public void SelectServer(int serverId)
        {
            SendMessage(new ResearchClientServerSelectedMessage(serverId));
        }

        public void DeselectServer()
        {
            SendMessage(new ResearchClientServerDeselectedMessage());
        }

        protected override void UpdateState(BoundUserInterfaceState state)
        {
            base.UpdateState(state);
            if (state is not ResearchClientBoundInterfaceState rState) return;
            // Arcane-Start
            _latest = rState;
            Refresh();
        }

        private void Refresh()
        {
            if (_latest is not { } rState)
                return;
            if (_swk != null)
            {
                var choices = new Dictionary<string, string>();
                for (var i = 0; i < rState.ServerCount; i++)
                {
                    var id = rState.ServerIds[i];
                    var name = ResearchClientServerSelectionMenu.FormatServerName(rState.ServerNames[i]);
                    choices[id.ToString()] = Loc.GetString("research-client-server-selection-menu-server-entry-text",
                        ("id", id), ("serverName", name));
                }

                _swk.SetChoices(choices, rState.SelectedServerId.ToString());
                return;
            }
            // Arcane-End
            _menu?.Populate(rState.ServerCount, rState.ServerNames, rState.ServerIds, rState.SelectedServerId);
        }
    }
}
