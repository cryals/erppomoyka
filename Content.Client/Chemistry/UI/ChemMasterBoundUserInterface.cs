using Content.Client._Arcane.SwkWebUI; // Arcane
using Content.Client._Arcane.SwkWebUI.Windows; // Arcane
using Content.Shared.Chemistry;
using Content.Shared.Containers.ItemSlots;
using JetBrains.Annotations;
using Robust.Client.UserInterface;

namespace Content.Client.Chemistry.UI
{
    /// <summary>
    /// Initializes a <see cref="ChemMasterWindow"/> and updates it when new server messages are received.
    /// </summary>
    [UsedImplicitly]
    public sealed class ChemMasterBoundUserInterface : BoundUserInterface
    {
        [ViewVariables]
        private ChemMasterWindow? _window;

        // Arcane-Start
        [ViewVariables]
        private SwkChemMasterWindow? _swkWindow;
        private ChemMasterBoundUserInterfaceState? _lastState;
        // Arcane-End

        public ChemMasterBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey)
        {
        }

        /// <summary>
        /// Called each time a chem master UI instance is opened. Generates the window and fills it with
        /// relevant info. Sets the actions for static buttons.
        /// </summary>
        protected override void Open()
        {
            base.Open();

            // Arcane-Start
            if (SwkWebUiSupport.IsSwkEnabled())
            {
                _swkWindow = this.CreateWindow<SwkChemMasterWindow>();
                _swkWindow.SetEntity(Owner);

                _swkWindow.OnInputEject += () => SendMessage(new ItemSlotButtonPressedEvent(SharedChemMaster.InputSlotName));
                _swkWindow.OnOutputEject += () => SendMessage(new ItemSlotButtonPressedEvent(SharedChemMaster.OutputSlotName));
                _swkWindow.OnSetMode += mode => SendMessage(new ChemMasterSetModeMessage(mode));
                _swkWindow.OnCycleSort += () => SendMessage(new ChemMasterSortingTypeCycleMessage());
                _swkWindow.OnSetDrawSource += src => SendMessage(new ChemMasterOutputDrawSourceMessage(src));
                _swkWindow.OnSetPillType += pillType => SendMessage(new ChemMasterSetPillTypeMessage(pillType));
                _swkWindow.OnReagentButtonPressed += (id, amt, isBuf) => SendMessage(new ChemMasterReagentAmountButtonMessage(id, amt, isBuf));
                _swkWindow.OnCreatePills += (dosage, count, label) => SendMessage(new ChemMasterCreatePillsMessage(dosage, count, label));
                _swkWindow.OnCreateBottle += (dosage, label) => SendMessage(new ChemMasterOutputToBottleMessage(dosage, label));
                _swkWindow.OnFallbackToLegacy += SwitchToLegacy;
                return;
            }
            // Arcane-End

            OpenLegacy(); // Arcane-Edit: extracted legacy window setup for SWK fallback
        }

        // Arcane-Start
        private void OpenLegacy(bool isFallback = false)
        {
            // Setup window layout/elements
            _window = isFallback
                ? this.CreateFallbackWindow<ChemMasterWindow>()
                : this.CreateWindow<ChemMasterWindow>();
            _window.Title = EntMan.GetComponent<MetaDataComponent>(Owner).EntityName;

            // Setup static button actions.
            _window.InputEjectButton.OnPressed += _ => SendMessage(
                new ItemSlotButtonPressedEvent(SharedChemMaster.InputSlotName));
            _window.OutputEjectButton.OnPressed += _ => SendMessage(
                new ItemSlotButtonPressedEvent(SharedChemMaster.OutputSlotName));
            _window.BufferTransferButton.OnPressed += _ => SendMessage(
                new ChemMasterSetModeMessage(ChemMasterMode.Transfer));
            _window.BufferDiscardButton.OnPressed += _ => SendMessage(
                new ChemMasterSetModeMessage(ChemMasterMode.Discard));
            _window.CreatePillButton.OnPressed += _ => SendMessage(
                new ChemMasterCreatePillsMessage(
                    (uint) _window.PillDosage.Value, (uint) _window.PillNumber.Value, _window.LabelLine));
            _window.CreateBottleButton.OnPressed += _ => SendMessage(
                new ChemMasterOutputToBottleMessage(
                    (uint) _window.BottleDosage.Value, _window.LabelLine));
            _window.BufferSortButton.OnPressed += _ => SendMessage(
                new ChemMasterSortingTypeCycleMessage());
            _window.OutputBufferDraw.OnPressed += _ => SendMessage(
                new ChemMasterOutputDrawSourceMessage(ChemMasterDrawSource.Internal));
            _window.OutputBeakerDraw.OnPressed += _ => SendMessage(
                new ChemMasterOutputDrawSourceMessage(ChemMasterDrawSource.External));

            for (uint i = 0; i < _window.PillTypeButtons.Length; i++)
            {
                var pillType = i;
                _window.PillTypeButtons[i].OnPressed += _ => SendMessage(new ChemMasterSetPillTypeMessage(pillType));
            }

            _window.OnReagentButtonPressed += (args, button) => SendMessage(new ChemMasterReagentAmountButtonMessage(button.Id, button.Amount, button.IsBuffer));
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
            {
                OpenLegacy(isFallback: true);
                if (_lastState != null)
                    _window?.UpdateState(_lastState);
            }
        }
        // Arcane-End

        /// <summary>
        /// Update the ui each time new state data is sent from the server.
        /// </summary>
        /// <param name="state">
        /// Data of the <see cref="SharedReagentDispenserComponent"/> that this ui represents.
        /// Sent from the server.
        /// </param>
        protected override void UpdateState(BoundUserInterfaceState state)
        {
            base.UpdateState(state);

            var castState = (ChemMasterBoundUserInterfaceState) state;

            // Arcane-Start
            _lastState = castState;
            if (_swkWindow != null)
            {
                _swkWindow.UpdateState(castState);
                return;
            }
            // Arcane-End

            _window?.UpdateState(castState); // Update window state
        }
    }
}
