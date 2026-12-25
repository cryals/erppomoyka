using Content.Client._Arcane.SwkWebUI;
using Content.Client._Arcane.SwkWebUI.Windows;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Kitchen;
using Content.Shared.Kitchen.Components;
using JetBrains.Annotations;

namespace Content.Arcane.Client.Kitchen.UI;

/// <summary>
/// Connects the grinder's existing predicted messages to the Arcane window or SPACE-WEB-KIT WebUI.
/// </summary>
[UsedImplicitly]
public sealed class ArcaneGrinderBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    [ViewVariables]
    private ArcaneGrinderWindow? _menu;

    [ViewVariables]
    private SwkReagentGrinderWindow? _swkMenu;

    protected override void Open()
    {
        // Predicted opening may be replayed while the window is still active.
        if (_menu is { IsOpen: true } || _swkMenu is { IsOpen: true })
            return;

        base.Open();

        if (SwkWebUiSupport.IsSwkEnabled())
        {
            _swkMenu = this.CreateWindow<SwkReagentGrinderWindow>();
            _swkMenu.SetEntity(Owner);
            _swkMenu.OnFallbackToLegacy += SwitchToLegacy;
            _swkMenu.OnToggleAuto += () => SendPredictedMessage(new ReagentGrinderToggleAutoModeMessage());
            _swkMenu.OnGrind += () => SendPredictedMessage(new ReagentGrinderStartMessage(GrinderProgram.Grind));
            _swkMenu.OnJuice += () => SendPredictedMessage(new ReagentGrinderStartMessage(GrinderProgram.Juice));
            _swkMenu.OnEjectAll += () => SendPredictedMessage(new ReagentGrinderEjectChamberAllMessage());
            _swkMenu.OnEjectBeaker += () => SendPredictedMessage(new ItemSlotButtonPressedEvent(ReagentGrinderComponent.BeakerSlotId));
            _swkMenu.OnEjectChamber += uid => SendPredictedMessage(new ReagentGrinderEjectChamberContentMessage(EntMan.GetNetEntity(uid)));
            return;
        }

        OpenLegacy();
    }

    private void OpenLegacy(bool isFallback = false)
    {
        _menu = isFallback ? this.CreateFallbackWindow<ArcaneGrinderWindow>() : this.CreateWindow<ArcaneGrinderWindow>();
        _menu.SetEntity(Owner);
        _menu.OnToggleAuto += () => SendPredictedMessage(new ReagentGrinderToggleAutoModeMessage());
        _menu.OnGrind += () => SendPredictedMessage(new ReagentGrinderStartMessage(GrinderProgram.Grind));
        _menu.OnJuice += () => SendPredictedMessage(new ReagentGrinderStartMessage(GrinderProgram.Juice));
        _menu.OnEjectAll += () => SendPredictedMessage(new ReagentGrinderEjectChamberAllMessage());
        _menu.OnEjectBeaker += () => SendPredictedMessage(new ItemSlotButtonPressedEvent(ReagentGrinderComponent.BeakerSlotId));
        _menu.OnEjectChamber += uid => SendPredictedMessage(new ReagentGrinderEjectChamberContentMessage(EntMan.GetNetEntity(uid)));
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
            OpenLegacy(isFallback: true);
    }

    public override void Update()
    {
        base.Update();

        _swkMenu?.UpdateUi();
        _menu?.UpdateUi();
    }
}
