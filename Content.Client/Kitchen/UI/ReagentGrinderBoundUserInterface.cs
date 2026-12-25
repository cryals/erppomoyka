using Content.Client._Arcane.SwkWebUI; // Arcane
using Content.Client._Arcane.SwkWebUI.Windows; // Arcane
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Kitchen;
using Content.Shared.Kitchen.Components;
using Robust.Client.UserInterface;

namespace Content.Client.Kitchen.UI;

public sealed class ReagentGrinderBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    [ViewVariables]
    private GrinderMenu? _menu;
    // Arcane-Start
    [ViewVariables]
    private SwkReagentGrinderWindow? _swkMenu;
    // Arcane-End

    protected override void Open()
    {
        base.Open();

        // Arcane-Start
        if (SwkWebUiSupport.IsSwkEnabled())
        {
            _swkMenu = this.CreateWindow<SwkReagentGrinderWindow>();
            _swkMenu.SetEntity(Owner);
            _swkMenu.OnFallbackToLegacy += SwitchToLegacy;
            _swkMenu.OnToggleAuto += ToggleAutoMode;
            _swkMenu.OnGrind += StartGrinding;
            _swkMenu.OnJuice += StartJuicing;
            _swkMenu.OnEjectAll += EjectAll;
            _swkMenu.OnEjectBeaker += EjectBeaker;
            _swkMenu.OnEjectChamber += EjectChamberContent;
            return;
        }
        // Arcane-End

        OpenLegacy(); // Arcane-Edit: extracted legacy window setup for SWK fallback
    }

    // Arcane-Start
    private void OpenLegacy(bool isFallback = false)
    {
        _menu = isFallback ? this.CreateFallbackWindow<GrinderMenu>() : this.CreateWindow<GrinderMenu>();
        _menu.SetEntity(Owner);
        _menu.OnToggleAuto += ToggleAutoMode;
        _menu.OnGrind += StartGrinding;
        _menu.OnJuice += StartJuicing;
        _menu.OnEjectAll += EjectAll;
        _menu.OnEjectBeaker += EjectBeaker;
        _menu.OnEjectChamber += EjectChamberContent;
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
    // Arcane-End

    public override void Update()
    {
        base.Update();

        _swkMenu?.UpdateUi(); // Arcane
        _menu?.UpdateUi();
    }

    /// <summary>
    ///     Send a message to toggle automatic grinding mode for this grinder.
    /// </summary>
    public void ToggleAutoMode()
    {
        SendPredictedMessage(new ReagentGrinderToggleAutoModeMessage());
    }

    /// <summary>
    ///     Send a message to begin grinding the grinder's contents.
    /// </summary>
    public void StartGrinding()
    {
        SendPredictedMessage(new ReagentGrinderStartMessage(GrinderProgram.Grind));
    }

    /// <summary>
    ///     Send a message to begin juicing the grinder's contents.
    /// </summary>
    public void StartJuicing()
    {
        SendPredictedMessage(new ReagentGrinderStartMessage(GrinderProgram.Juice));
    }

    /// <summary>
    ///     Send a message to request all entities be ejected from the grinder.
    /// </summary>
    public void EjectAll()
    {
        SendPredictedMessage(new ReagentGrinderEjectChamberAllMessage());
    }

    /// <summary>
    ///     Send a message to remove the reagent container from the grinder.
    /// </summary>
    public void EjectBeaker()
    {
        SendPredictedMessage(new ItemSlotButtonPressedEvent(ReagentGrinderComponent.BeakerSlotId));
    }

    /// <summary>
    ///     Send a message to request a specific entity be ejected from the grinder.
    /// </summary>
    /// <param name="uid">The entity to eject.</param>
    public void EjectChamberContent(EntityUid uid)
    {
        SendPredictedMessage(new ReagentGrinderEjectChamberContentMessage(EntMan.GetNetEntity(uid)));
    }
}
