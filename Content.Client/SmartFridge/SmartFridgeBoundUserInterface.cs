using Content.Client.UserInterface.Controls;
using Content.Shared.SmartFridge;
using Robust.Client.UserInterface;
using Robust.Shared.Input;
// Arcane-Start
using Content.Client._Arcane.SwkWebUI;
using Content.Client._Arcane.SwkWebUI.Windows;
// Arcane-End

namespace Content.Client.SmartFridge;

public sealed class SmartFridgeBoundUserInterface : BoundUserInterface
{
    private SmartFridgeMenu? _menu;

    public SmartFridgeBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey)
    {
    }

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
        _menu = fallback ? this.CreateFallbackWindow<SmartFridgeMenu>() : this.CreateWindow<SmartFridgeMenu>(); // Arcane-Edit: CreateWindow > fallback-aware creation
        _menu.OnItemSelected += OnItemSelected;
        _menu.OnRemoveButtonPressed += data => SendPredictedMessage(new SmartFridgeRemoveEntryMessage(data.Entry));
        Refresh();
    }

    public void Refresh()
    {
        // Arcane-Start
        if (_swk != null && EntMan.TryGetComponent<SmartFridgeComponent>(Owner, out var current))
        {
            _swk.ShowFridge(current, EntMan,
                entry => SendPredictedMessage(new SmartFridgeDispenseItemMessage(entry)),
                entry => SendPredictedMessage(new SmartFridgeRemoveEntryMessage(entry)));
            return;
        }
        // Arcane-End
        if (_menu is not { } menu || !EntMan.TryGetComponent(Owner, out SmartFridgeComponent? fridge))
            return;

        menu.SetFlavorText(Loc.GetString(fridge.FlavorText));
        menu.Populate((Owner, fridge));
    }

    private void OnItemSelected(GUIBoundKeyEventArgs args, ListData data)
    {
        if (args.Function != EngineKeyFunctions.UIClick)
            return;

        if (data is not SmartFridgeListData entry)
            return;
        SendPredictedMessage(new SmartFridgeDispenseItemMessage(entry.Entry));
    }
}
