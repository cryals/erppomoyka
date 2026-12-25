using Content.Client._Arcane.SwkWebUI; // Arcane
using Content.Client._Arcane.SwkWebUI.Windows; // Arcane
using Content.Client.Power.EntitySystems;
using Content.Client.UserInterface.Controls;
using Content.Shared.Access.Systems;
using Content.Shared.Disposal.Components;
using JetBrains.Annotations;
using Robust.Client.UserInterface;

namespace Content.Client.Disposal.Unit
{
    [UsedImplicitly]
    public sealed class DisposalUnitBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
    {
        [ViewVariables]
        private DisposalUnitWindow? _disposalUnitWindow;
        // Arcane-Start
        [ViewVariables]
        private SwkDisposalUnitWindow? _swkWindow;
        // Arcane-End

        protected override void Open()
        {
            base.Open();

            // Arcane-Start
            if (SwkWebUiSupport.IsSwkEnabled())
            {
                _swkWindow = this.CreateWindowCenteredRight<SwkDisposalUnitWindow>();
                _swkWindow.OnFallbackToLegacy += SwitchToLegacy;
                _swkWindow.OnTogglePower += ButtonPressed;
                _swkWindow.OnEject += ButtonPressed;
                _swkWindow.OnEngage += ButtonPressed;
                _swkWindow.OnChangeRouting += OpenRoutingWindow;
                Update();
                return;
            }
            // Arcane-End

            OpenLegacy(); // Arcane-Edit: extracted legacy window setup for SWK fallback
            Update();
        }

        // Arcane-Start
        private void OpenLegacy(bool isFallback = false)
        {
            _disposalUnitWindow = isFallback ? this.CreateFallbackWindow<DisposalUnitWindow>() : this.CreateWindow<DisposalUnitWindow>();
            _disposalUnitWindow.OpenCenteredRight();
            _disposalUnitWindow.SetInfoFromEntity(EntMan, Owner);

            _disposalUnitWindow.OnTogglePower += ButtonPressed;
            _disposalUnitWindow.OnEject += ButtonPressed;
            _disposalUnitWindow.OnEngage += ButtonPressed;

            _disposalUnitWindow.OnChangeRouting += OpenRoutingWindow;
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

            if (_disposalUnitWindow == null)
            {
                OpenLegacy(isFallback: true);
                Update();
            }
        }
        // Arcane-End

        public override void Update()
        {
            base.Update();

            if (_disposalUnitWindow == null && _swkWindow == null) // Arcane-Edit
                return;

            // Update general fields
            if (!EntMan.TryGetComponent<DisposalUnitComponent>(Owner, out var component))
                return;

            var disposalSystem = EntMan.System<DisposalUnitSystem>();
            var powered = EntMan.System<PowerReceiverSystem>().IsPowered(Owner);
            var disposalState = disposalSystem.GetState((Owner, component));
            var fullPressure = disposalSystem.EstimatedFullPressure((Owner, component));

            // Arcane-Start
            if (_swkWindow != null)
            {
                var title = EntMan.TryGetComponent<MetaDataComponent>(Owner, out var meta)
                    ? meta.EntityName
                    : Loc.GetString("ui-disposal-unit-title");
                _swkWindow.Populate(title, powered, component.Engaged, disposalState, fullPressure, component.PressurePerSecond);

                if (!EntMan.TryGetComponent<DisposalTaggerComponent>(Owner, out var swkTagger))
                {
                    _swkWindow.PopulateRouting(false, false);
                    return;
                }

                var swkAccess = false;
                if (PlayerManager.LocalEntity != null)
                {
                    var accessReader = EntMan.System<AccessReaderSystem>();
                    swkAccess = accessReader.IsAllowed((EntityUid) PlayerManager.LocalEntity, Owner);
                }

                _swkWindow.PopulateRouting(swkTagger.Editable, swkAccess);
                return;
            }
            // Arcane-End

            _disposalUnitWindow!.Populate(
                    powered,
                    component.Engaged,
                    disposalState,
                    fullPressure,
                    component.PressurePerSecond);

            // Update if routing is enabled or accessible
            if (!EntMan.TryGetComponent<DisposalTaggerComponent>(Owner, out var tagger))
            {
                _disposalUnitWindow.PopulateRouting(false, false);
                return;
            }

            var hasAccess = false;
            if (PlayerManager.LocalEntity != null)
            {
                var accessReader = EntMan.System<AccessReaderSystem>();
                hasAccess = accessReader.IsAllowed((EntityUid)PlayerManager.LocalEntity, Owner);
            }

            _disposalUnitWindow.PopulateRouting(tagger.Editable, hasAccess);
        }

        private void ButtonPressed(DisposalUnitUiButton button)
        {
            SendPredictedMessage(new DisposalUnitUiButtonPressedMessage(button));
        }

        private void OpenRoutingWindow()
        {
            SendPredictedMessage(new DisposalTaggerOpenUiMessage());
        }
    }
}
