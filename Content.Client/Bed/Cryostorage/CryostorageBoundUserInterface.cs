using Content.Shared.Bed.Cryostorage;
using JetBrains.Annotations;
using Robust.Client.UserInterface;
// Arcane-Start
using Content.Client._Arcane.SwkWebUI;
using Content.Client._Arcane.SwkWebUI.Windows;
// Arcane-End

namespace Content.Client.Bed.Cryostorage;

[UsedImplicitly]
public sealed class CryostorageBoundUserInterface : BoundUserInterface
{
    [ViewVariables]
    private CryostorageMenu? _menu;

    public CryostorageBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey)
    {
    }

    // Arcane-Start
    private CryostorageBuiState? _latest;

    private void Refresh()
    {
        if (_latest == null)
            return;
        if (_swk != null)
            _swk.ShowCryo(_latest, message => SendMessage(message));
        else
            _menu?.UpdateState(_latest);
    }
    // Arcane-End

    protected override void Open()
    {
        base.Open();

        // Arcane-Start
        if (SwkWebUiSupport.IsSwkEnabled())
        {
            _swk = this.OpenSwk<SwkRetrievalWindow>(() => OpenLegacy(true));
            Refresh();
            return;
        }

        OpenLegacy();
    }

    private SwkRetrievalWindow? _swk;

    private void OpenLegacy(bool fallback = false)
    {
        _swk = null;
        // Arcane-End
        _menu = fallback ? this.CreateFallbackWindow<CryostorageMenu>() : this.CreateWindow<CryostorageMenu>(); // Arcane-Edit: CreateWindow > fallback-aware creation

        _menu.SlotRemoveButtonPressed += (ent, slot) =>
        {
            SendMessage(new CryostorageRemoveItemBuiMessage(ent, slot, CryostorageRemoveItemBuiMessage.RemovalType.Inventory));
        };

        _menu.HandRemoveButtonPressed += (ent, hand) =>
        {
            SendMessage(new CryostorageRemoveItemBuiMessage(ent, hand, CryostorageRemoveItemBuiMessage.RemovalType.Hand));
        };
        Refresh(); // Arcane
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);

        switch (state)
        {
            case CryostorageBuiState msg:
                _latest = msg; // Arcane
                Refresh(); // Arcane-Edit: UpdateState > Refresh
                break;
        }
    }
}
