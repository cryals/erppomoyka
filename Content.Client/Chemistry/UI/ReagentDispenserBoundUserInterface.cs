using Content.Client._Arcane.SwkWebUI; // Arcane
using Content.Client._Arcane.SwkWebUI.Windows; // Arcane
using Content.Client.Guidebook.Components;
using Content.Client.UserInterface.Controls;
using Content.Shared.Chemistry;
using Content.Shared.Containers.ItemSlots;
using JetBrains.Annotations;
using Robust.Client.UserInterface;

namespace Content.Client.Chemistry.UI
{
    /// <summary>
    /// Initializes a <see cref="ReagentDispenserWindow"/> and updates it when new server messages are received.
    /// </summary>
    [UsedImplicitly]
    public sealed class ReagentDispenserBoundUserInterface : BoundUserInterface
    {
        [ViewVariables]
        private ReagentDispenserWindow? _window;
        // Arcane-Start
        [ViewVariables]
        private SwkReagentDispenserWindow? _swkWindow;
        private ReagentDispenserBoundUserInterfaceState? _lastState;
        // Arcane-End

        public ReagentDispenserBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey)
        {
        }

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
                _swkWindow = this.CreateWindow<SwkReagentDispenserWindow>();
                _swkWindow.SetEntity(Owner);
                _swkWindow.OnFallbackToLegacy += SwitchToLegacy;
                _swkWindow.OnEjectBeaker += () => SendMessage(new ItemSlotButtonPressedEvent(SharedReagentDispenser.OutputSlotName));
                _swkWindow.OnClearBeaker += () => SendMessage(new ReagentDispenserClearContainerSolutionMessage());
                _swkWindow.OnSetAmount += s => SendMessage(new ReagentDispenserSetDispenseAmountMessage(s));
                _swkWindow.OnDispenseReagent += location => SendMessage(new ReagentDispenserDispenseReagentMessage(location));
                _swkWindow.OnEjectJug += location => SendMessage(new ReagentDispenserEjectContainerMessage(location));
                return;
            }
            // Arcane-End

            OpenLegacy(); // Arcane-Edit: extracted legacy window setup for SWK fallback
        }

        // Arcane-Start
        private void OpenLegacy(bool isFallback = false)
        {
            // Setup window layout/elements
            _window = isFallback ? this.CreateFallbackWindow<ReagentDispenserWindow>() : this.CreateWindow<ReagentDispenserWindow>();
        // Arcane-End
            _window.SetInfoFromEntity(EntMan, Owner);

            // Setup static button actions.
            _window.EjectButton.OnPressed += _ => SendMessage(new ItemSlotButtonPressedEvent(SharedReagentDispenser.OutputSlotName));
            _window.ClearButton.OnPressed += _ => SendMessage(new ReagentDispenserClearContainerSolutionMessage());

            _window.AmountGrid.OnButtonPressed += s => SendMessage(new ReagentDispenserSetDispenseAmountMessage(s));

            _window.OnDispenseReagentButtonPressed += (location) => SendMessage(new ReagentDispenserDispenseReagentMessage(location));
            _window.OnEjectJugButtonPressed += (location) => SendMessage(new ReagentDispenserEjectContainerMessage(location));
        }

        // Arcane-Start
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
            {
                OpenLegacy(isFallback: true);
                if (_lastState != null)
                    _window?.UpdateState(_lastState);
            }
        }
        // Arcane-End

        /// <summary>
        /// Update the UI each time new state data is sent from the server.
        /// </summary>
        /// <param name="state">
        /// Data of the <see cref="ReagentDispenserComponent"/> that this UI represents.
        /// Sent from the server.
        /// </param>
        protected override void UpdateState(BoundUserInterfaceState state)
        {
            base.UpdateState(state);

            var castState = (ReagentDispenserBoundUserInterfaceState) state;
            // Arcane-Start
            _lastState = castState;
            if (_swkWindow != null)
            {
                _swkWindow.UpdateState(castState);
                return;
            }
            // Arcane-End
            _window?.UpdateState(castState); //Update window state
        }
    }
}
