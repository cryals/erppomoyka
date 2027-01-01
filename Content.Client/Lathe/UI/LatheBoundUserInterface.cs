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
        // Arcane-Start: Correlation only; never authorises an assembly or changes the queue.
        private static long _assemblySequence;
        private long _pendingAssembly;
        // Arcane-End
        public LatheBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey)
        {
        }

        protected override void Open()
        {
            base.Open();

            _menu = this.CreateWindowCenteredRight<LatheMenu>();
            _menu.SetEntity(Owner);
            // Arcane-Start: Other lathes have no assembly action or handoff hooks.
            if (_menu.HasFishingAssemblyAction)
                WireFishingAssembly(_menu);
            // Arcane-End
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

        // Arcane-Start
        private void WireFishingAssembly(LatheMenu instance)
        {
            _pendingAssembly = 0;
            var entranceFocus = instance.UserInterfaceManager.GetUIController<FishingCatalogueEntranceFocusController>();
            instance.FishingAssemblyRequested += (source, keyboard) =>
            {
                if (!ReferenceEquals(instance, _menu) || !instance.IsOpen || !IsOpened ||
                    !UiSystem.TryGetOpenUi(Owner, UiKey, out var live) || !ReferenceEquals(live, this))
                    return;

                _pendingAssembly = System.Threading.Interlocked.Increment(ref _assemblySequence);
                entranceFocus.Begin(this, instance, source, keyboard, _pendingAssembly);
                SendMessage(new FishingAssemblyRequestMessage(_pendingAssembly));
            };
            instance.OnClose += () =>
            {
                if (ReferenceEquals(instance, _menu))
                    _pendingAssembly = 0;
                entranceFocus.ObserveIntentionalClose(this, instance);
            };
        }

        protected override void ReceiveMessage(BoundUserInterfaceMessage message)
        {
            base.ReceiveMessage(message);
            if (message is not FishingAssemblyGrantedMessage grant || grant.Token == 0 ||
                grant.Token != _pendingAssembly || !IsOpened || _menu is not { IsOpen: true } window ||
                !UiSystem.TryGetOpenUi(Owner, UiKey, out var live) || !ReferenceEquals(live, this))
                return;

            _pendingAssembly = 0;
            window.UserInterfaceManager.GetUIController<FishingCatalogueEntranceFocusController>()
                .Accept(this, window, grant.Token, grant.FreshBinding);
            // Deliberate native window close. Existing recipe-return code observes its OnClose;
            // server-forced disposal, a late grant or another instance cannot substitute for it.
            window.Close();
        }
        // Arcane-End

        protected override void UpdateState(BoundUserInterfaceState state)
        {
            base.UpdateState(state);

            switch (state)
            {
                case LatheUpdateState msg:
                    if (_menu != null)
                    {
                        _menu.Recipes = msg.Recipes;
                        _menu.UpdateFishingResearchCatalogue();
                    }
                    _menu?.PopulateRecipes();
                    _menu?.UpdateCategories();
                    _menu?.PopulateQueueList(msg.Queue);
                    _menu?.SetQueueInfo(msg.CurrentlyProducing);
                    break;
            }
        }
    }
}
