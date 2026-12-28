using Content.Client.Cargo.UI;
using Content.Shared.Cargo.Components;
using JetBrains.Annotations;
using Robust.Client.UserInterface;
// Arcane-Start
using Content.Client._Arcane.SwkWebUI;
using Content.Client._Arcane.SwkWebUI.Windows;
// Arcane-End

namespace Content.Client.Cargo.BUI;

[UsedImplicitly]
public sealed class FundingAllocationConsoleBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    [ViewVariables]
    private FundingAllocationMenu? _menu;

    protected override void Open()
    {
        base.Open();

        // Arcane-Start
        if (SwkWebUiSupport.IsSwkEnabled())
        {
            _swk = this.OpenSwk<SwkFundingWindow>(() => OpenLegacy(true));
            _swk.Save += message => SendMessage(message);
            if (_latest != null)
                _swk.SetStation(_latest);
            return;
        }

        OpenLegacy();
    }

    private FundingAllocationConsoleBuiState? _latest;
    private SwkFundingWindow? _swk;

    private void OpenLegacy(bool fallback = false)
    {
        _swk = null;
        // Arcane-End
        _menu = fallback ? this.CreateFallbackWindow<FundingAllocationMenu>() : this.CreateWindow<FundingAllocationMenu>(); // Arcane-Edit: CreateWindow > fallback-aware creation
        // Arcane-Start
        if (_latest != null)
            _menu.Update(_latest);
        // Arcane-End

        _menu.OnSavePressed += (dicts, primary, lockbox) =>
        {
            SendMessage(new SetFundingAllocationBuiMessage(dicts, primary, lockbox));
        };
    }

    protected override void UpdateState(BoundUserInterfaceState message)
    {
        base.UpdateState(message);

        if (message is not FundingAllocationConsoleBuiState state)
            return;

        // Arcane-Start
        _latest = state;
        _swk?.SetStation(state);
        // Arcane-End
        _menu?.Update(state);
    }
}
