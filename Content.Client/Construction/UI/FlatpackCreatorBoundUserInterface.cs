using Content.Shared.Construction.Components;
using JetBrains.Annotations;
using Robust.Client.UserInterface;
// Arcane-Start
using Content.Client._Arcane.SwkWebUI;
using Content.Client._Arcane.SwkWebUI.Windows;
// Arcane-End

namespace Content.Client.Construction.UI
{
    [UsedImplicitly]
    public sealed class FlatpackCreatorBoundUserInterface : BoundUserInterface
    {
        [ViewVariables]
        private FlatpackCreatorMenu? _menu;

        public FlatpackCreatorBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey)
        {
        }

        protected override void Open()
        {
            base.Open();

            // Arcane-Start
            if (SwkWebUiSupport.IsSwkEnabled())
            {
                var window = this.OpenSwk<SwkFlatpackWindow>(() => OpenLegacy(true));
                window.SetEntity(Owner);
                window.Pack += () => SendMessage(new FlatpackCreatorStartPackBuiMessage());
                return;
            }

            OpenLegacy();
        }

        private void OpenLegacy(bool fallback = false)
        {
            // Arcane-End
            _menu = fallback ? this.CreateFallbackWindow<FlatpackCreatorMenu>() : this.CreateWindow<FlatpackCreatorMenu>(); // Arcane-Edit: CreateWindow > fallback-aware creation
            _menu.SetEntity(Owner);

            _menu.PackButtonPressed += () =>
            {
                SendMessage(new FlatpackCreatorStartPackBuiMessage());
            };

            _menu.OpenCentered();
        }
    }
}
