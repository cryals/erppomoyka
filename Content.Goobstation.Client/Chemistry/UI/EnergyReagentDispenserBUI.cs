// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Client._Arcane.SwkWebUI; // Arcane
using Content.Client.UserInterface.Controls;
using Content.Goobstation.Client._Arcane.SwkWebUI; // Arcane
using Content.Goobstation.Shared.Chemistry;
using Content.Shared.Containers.ItemSlots;
using JetBrains.Annotations;

namespace Content.Goobstation.Client.Chemistry.UI;

/// <summary>
/// Initializes a <see cref="EnergyReagentDispenserWindow"/>.
/// </summary>
[UsedImplicitly]
public sealed class EnergyReagentDispenserBUI(EntityUid owner, Enum key) : BoundUserInterface(owner, key)
{
    [ViewVariables]
    private EnergyReagentDispenserWindow? _window;

    // Arcane-Start
    [ViewVariables]
    private SwkEnergyReagentDispenserWindow? _swkWindow;
    // Arcane-End

    /// <summary>
    /// Called each time a dispenser UI instance is opened. Generates the dispenser window and fills it with
    /// relevant info. Sets the actions for static buttons.
    /// <para>Buttons which can change like reagent dispense buttons have their actions set in <see cref="UpdateReagentsList"/>.</para>
    /// </summary>
    protected override void Open()
    {
        base.Open();

        // Arcane-Start
        if (SwkWebUiSupport.IsSwkEnabled())
        {
            var comp = EntMan.GetComponent<EnergyReagentDispenserComponent>(Owner);
            _swkWindow = this.CreateWindow<SwkEnergyReagentDispenserWindow>();
            _swkWindow.SetOwner(Owner, comp);
            _swkWindow.OnEjectBeaker += () => SendPredictedMessage(new ItemSlotButtonPressedEvent(comp.OutputSlotName));
            _swkWindow.OnClearBeaker += () => SendPredictedMessage(new EnergyReagentDispenserClearContainerSolutionMessage());
            _swkWindow.OnSetAmount += i => SendPredictedMessage(new EnergyReagentDispenserSetDispenseAmountMessage(i));
            _swkWindow.OnDispenseReagent += id => SendPredictedMessage(new EnergyReagentDispenserDispenseReagentMessage(id));
            _swkWindow.OnFallbackToLegacy += SwitchToLegacy;
            return;
        }
        // Arcane-End

        OpenLegacy(); // Arcane-Edit: extracted legacy window setup for SWK fallback
    }

    // Arcane-Start
    private void OpenLegacy(bool isFallback = false)
    {
        // Setup window info
        _window = isFallback
            ? this.CreateFallbackWindow<EnergyReagentDispenserWindow>()
            : this.CreateWindow<EnergyReagentDispenserWindow>();
        var comp = EntMan.GetComponent<EnergyReagentDispenserComponent>(Owner);
        _window.SetInfoFromEntity(EntMan, Owner);
        _window.SetOwner(Owner, comp);

        // Handle button actions.
        _window.OnEjectBeaker += () => SendPredictedMessage(new ItemSlotButtonPressedEvent(comp.OutputSlotName));
        _window.OnClearBeaker += () => SendPredictedMessage(new EnergyReagentDispenserClearContainerSolutionMessage());
        _window.OnSetAmount += i => SendPredictedMessage(new EnergyReagentDispenserSetDispenseAmountMessage(i));
        _window.OnDispenseReagent += id => SendPredictedMessage(new EnergyReagentDispenserDispenseReagentMessage(id));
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
            OpenLegacy(isFallback: true);
    }
    // Arcane-End
}
