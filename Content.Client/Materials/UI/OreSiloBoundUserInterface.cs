using Content.Shared.Materials.OreSilo;
using JetBrains.Annotations;
using Robust.Client.UserInterface;
// Arcane-Start
using Content.Client._Arcane.SwkWebUI;
using Content.Client._Arcane.SwkWebUI.Windows;
// Arcane-End

namespace Content.Client.Materials.UI;

[UsedImplicitly]
public sealed class OreSiloBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    [ViewVariables]
    private OreSiloMenu? _menu;

    // Arcane-Start
    private SwkOreSiloWindow? _swk;
    private OreSiloBuiState? _state;
    // Arcane-End

    protected override void Open()
    {
        base.Open();

        // Arcane-Start
        if (SwkWebUiSupport.IsSwkEnabled())
        {
            _swk = this.OpenSwk<SwkOreSiloWindow>(() => OpenLegacy(true));
            _swk.SetEntity(Owner);
            _swk.OnToggle += client => SendPredictedMessage(new ToggleOreSiloClientMessage(client));
            if (_state != null)
                _swk.UpdateClients(_state);
            return;
        }

        OpenLegacy();
    }

    private void OpenLegacy(bool fallback = false)
    {
        _swk = null;
        // Arcane-End
        _menu = fallback ? this.CreateFallbackWindow<OreSiloMenu>() : this.CreateWindow<OreSiloMenu>(); // Arcane-Edit: CreateWindow > fallback-aware creation
        _menu.SetEntity(Owner);
        // Arcane-Start
        if (_state != null)
            _menu.Update(_state);
        // Arcane-End

        _menu.OnClientEntryPressed += netEnt =>
        {
            SendPredictedMessage(new ToggleOreSiloClientMessage(netEnt));
        };
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);

        if (state is not OreSiloBuiState msg)
            return;
        // Arcane-Start
        _state = msg;
        _swk?.UpdateClients(msg);
        // Arcane-End
        _menu?.Update(msg);
    }
}
