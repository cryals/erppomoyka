using Content.Client._Arcane.SwkWebUI; // Arcane
using Content.Client._Arcane.SwkWebUI.Windows; // Arcane
// <Trauma>
using Content.Goobstation.Common.Lathe;
using Content.Trauma.Common.Salvage;
// </Trauma>
using Content.Shared.Lathe;
using Content.Shared.Research.Components;
using JetBrains.Annotations;
using Robust.Client.UserInterface;

namespace Content.Client.Lathe.UI
{
    [UsedImplicitly]
    public sealed class LatheBoundUserInterface : BoundUserInterface
    {
        [ViewVariables]
        private LatheMenu? _menu;
        // Arcane-Start
        [ViewVariables]
        private SwkLatheWindow? _swkMenu;
        private LatheUpdateState? _lastState;
        // Arcane-End
        public LatheBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey)
        {
        }

        protected override void Open()
        {
            base.Open();

            // Arcane-Start
            if (SwkWebUiSupport.IsSwkEnabled())
            {
                OpenSwk();
                return;
            }
            // Arcane-End

            OpenLegacy(); // Arcane-Edit: extracted legacy window setup for SWK fallback
        }

        // Arcane-Start
        private void OpenSwk()
        {
            _swkMenu = this.CreateWindowCenteredRight<SwkLatheWindow>();
            _swkMenu.SetEntity(Owner);
            _swkMenu.OnFallbackToLegacy += SwitchToLegacy;
            _swkMenu.OnResetQueueList += () => SendMessage(new LatheQueueResetMessage());
            _swkMenu.OnClaimMiningPoints += () => SendMessage(new LatheClaimMiningPointsMessage());
            _swkMenu.OnServerListButtonPressed += () => SendMessage(new ConsoleServerSelectionMessage());
            _swkMenu.RecipeQueueAction += (recipe, amount) => SendMessage(new LatheQueueRecipeMessage(recipe, amount));
            _swkMenu.QueueDeleteAction += index => SendMessage(new LatheDeleteRequestMessage(index));
            _swkMenu.QueueMoveUpAction += index => SendMessage(new LatheMoveRequestMessage(index, -1));
            _swkMenu.QueueMoveDownAction += index => SendMessage(new LatheMoveRequestMessage(index, 1));
            _swkMenu.DeleteFabricatingAction += () => SendMessage(new LatheAbortFabricationMessage());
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
            {
                OpenLegacy(isFallback: true);
                if (_lastState != null)
                    ApplyLegacyState(_lastState);
            }
        }

        private void OpenLegacy(bool isFallback = false)
        {
            _menu = isFallback ? this.CreateFallbackWindow<LatheMenu>() : this.CreateWindowCenteredRight<LatheMenu>();
        // Arcane-End
            _menu.SetEntity(Owner);
            // <Trauma>
            _menu.OnResetQueueList += () => SendMessage(new LatheQueueResetMessage());
            _menu.OnClaimMiningPoints += () => SendMessage(new LatheClaimMiningPointsMessage());
            // </Trauma>

            _menu.OnServerListButtonPressed += _ =>
            {
                SendMessage(new ConsoleServerSelectionMessage());
            };

            _menu.RecipeQueueAction += (recipe, amount) =>
            {
                SendMessage(new LatheQueueRecipeMessage(recipe, amount));
            };

            _menu.QueueDeleteAction += index => SendMessage(new LatheDeleteRequestMessage(index));
            _menu.QueueMoveUpAction += index => SendMessage(new LatheMoveRequestMessage(index, -1));
            _menu.QueueMoveDownAction += index => SendMessage(new LatheMoveRequestMessage(index, 1));
            _menu.DeleteFabricatingAction += () => SendMessage(new LatheAbortFabricationMessage());
        }

        protected override void UpdateState(BoundUserInterfaceState state)
        {
            base.UpdateState(state);

            switch (state)
            {
                case LatheUpdateState msg:
                    // Arcane-Start
                    _lastState = msg;
                    if (_swkMenu != null)
                    {
                        _swkMenu.UpdateLatheState(msg);
                        break;
                    }
                    ApplyLegacyState(msg);
                    // Arcane-End
                    break;
            }
        }

        // Arcane-Start
        private void ApplyLegacyState(LatheUpdateState msg)
        {
            if (_menu != null)
                _menu.Recipes = msg.Recipes;
            _menu?.PopulateRecipes();
            _menu?.UpdateCategories();
            _menu?.PopulateQueueList(msg.Queue);
            _menu?.SetQueueInfo(msg.CurrentlyProducing);
        }
        // Arcane-End
    }
}
