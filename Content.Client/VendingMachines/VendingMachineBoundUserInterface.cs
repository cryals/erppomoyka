using Content.Client._Arcane.SwkWebUI; // Arcane
using Content.Client._Arcane.SwkWebUI.Windows; // Arcane
using Content.Client.UserInterface.Controls;
using Content.Client.VendingMachines.UI;
using Content.Shared.VendingMachines;
using Robust.Client.UserInterface;
using Robust.Shared.Input;
using System.Linq;
using Content.Shared.VendingMachines.Components;

namespace Content.Client.VendingMachines;

public sealed class VendingMachineBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    [ViewVariables]
    private VendingMachineMenu? _menu;
    // Arcane-Start
    [ViewVariables]
    private SwkVendingWindow? _swkMenu;
    // Arcane-End

    [ViewVariables]
    private List<VendingMachineInventoryEntry> _cachedInventory = new();

    protected override void Open()
    {
        base.Open();

        // Arcane-Start
        if (SwkWebUiSupport.IsSwkEnabled())
        {
            _swkMenu = this.CreateWindowCenteredLeft<SwkVendingWindow>();
            _swkMenu.SetEntity(Owner);
            _swkMenu.OnEjectIndex += OnSwkEjectIndex;
            _swkMenu.OnFallbackToLegacy += SwitchToLegacy;
            Refresh();
            return;
        }
        // Arcane-End

        OpenLegacy(); // Arcane-Edit: extracted legacy window setup for SWK fallback
    }

    // Arcane-Start
    private void OpenLegacy(bool isFallback = false)
    {
        _menu = isFallback ? this.CreateFallbackWindow<VendingMachineMenu>() : this.CreateWindowCenteredLeft<VendingMachineMenu>();
        _menu.Title = EntMan.GetComponent<MetaDataComponent>(Owner).EntityName;
        _menu.OnItemSelected += OnItemSelected;
        Refresh();
    }

    private void SwitchToLegacy()
    {
        if (_swkMenu != null)
        {
            _swkMenu.OnClose -= Close;
            _swkMenu.OnEjectIndex -= OnSwkEjectIndex;
            _swkMenu.Close();
            _swkMenu.Dispose();
            _swkMenu = null;
        }

        if (_menu == null)
            OpenLegacy(isFallback: true);
    }

    private void OnSwkEjectIndex(int itemIndex)
    {
        if (_cachedInventory.Count == 0)
            return;

        var selectedItem = _cachedInventory.ElementAtOrDefault(itemIndex);
        if (selectedItem == null)
            return;

        SendPredictedMessage(new VendingMachineEjectMessage(selectedItem.Type, selectedItem.ID));
    }
    // Arcane-End

    public void Refresh()
    {
        var enabled = EntMan.TryGetComponent(Owner, out VendingMachineEjectComponent? eject) && !eject.Ejecting;

        var system = EntMan.System<VendingMachineSystem>();
        _cachedInventory = system.GetAllInventory(Owner);

        _swkMenu?.UpdateInventory(_cachedInventory, enabled); // Arcane
        _menu?.Populate(_cachedInventory, enabled);
    }

    public void UpdateAmounts()
    {
        var enabled = EntMan.TryGetComponent(Owner, out VendingMachineEjectComponent? eject) && !eject.Ejecting;

        var system = EntMan.System<VendingMachineSystem>();
        _cachedInventory = system.GetAllInventory(Owner);
        _swkMenu?.UpdateInventory(_cachedInventory, enabled); // Arcane
        _menu?.UpdateAmounts(_cachedInventory, enabled);
    }

    private void OnItemSelected(GUIBoundKeyEventArgs args, ListData data)
    {
        if (args.Function != EngineKeyFunctions.UIClick)
            return;

        if (data is not VendorItemsListData { ItemIndex: var itemIndex })
            return;

        if (_cachedInventory.Count == 0)
            return;

        var selectedItem = _cachedInventory.ElementAtOrDefault(itemIndex);

        if (selectedItem == null)
            return;

        SendPredictedMessage(new VendingMachineEjectMessage(selectedItem.Type, selectedItem.ID));
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (!disposing)
            return;

        // Arcane-Start
        if (_swkMenu != null)
        {
            _swkMenu.OnEjectIndex -= OnSwkEjectIndex;
            _swkMenu.OnClose -= Close;
            _swkMenu.Dispose();
            _swkMenu = null;
        }
        // Arcane-End

        if (_menu == null)
            return;

        _menu.OnItemSelected -= OnItemSelected;
        _menu.OnClose -= Close;
        _menu.Dispose();
    }
}
