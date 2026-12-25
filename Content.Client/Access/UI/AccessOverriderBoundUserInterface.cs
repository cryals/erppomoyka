using Content.Client._Arcane.SwkWebUI; // Arcane
using Content.Client._Arcane.SwkWebUI.Windows; // Arcane
using Content.Shared.Access;
using Content.Shared.Access.Components;
using Content.Shared.Access.Systems;
using Content.Shared.Containers.ItemSlots;
using Robust.Client.UserInterface;
using Robust.Shared.Prototypes;
using static Content.Shared.Access.Components.AccessOverriderComponent;

namespace Content.Client.Access.UI
{
    public sealed partial class AccessOverriderBoundUserInterface : BoundUserInterface
    {
        [Dependency] private IPrototypeManager _prototypeManager = default!;
        private readonly SharedAccessOverriderSystem _accessOverriderSystem = default!;

        private AccessOverriderWindow? _window;
        // Arcane-Start
        private SwkAccessOverriderWindow? _swkWindow;
        private List<ProtoId<AccessLevelPrototype>> _allLevels = new();
        private AccessOverriderBoundUserInterfaceState? _lastState;
        // Arcane-End

        public AccessOverriderBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey)
        {
            _accessOverriderSystem = EntMan.System<SharedAccessOverriderSystem>();
        }

        protected override void Open()
        {
            base.Open();

            // Arcane-Start
            if (SwkWebUiSupport.IsSwkEnabled())
            {
                _swkWindow = this.CreateWindow<SwkAccessOverriderWindow>();
                _swkWindow.Title = EntMan.GetComponent<MetaDataComponent>(Owner).EntityName;
                _swkWindow.OnFallbackToLegacy += SwitchToLegacy;
                _swkWindow.OnSubmitAccess += SubmitData;
                _swkWindow.OnTogglePrivilegedId += () => SendMessage(new ItemSlotButtonPressedEvent(PrivilegedIdCardSlotId));
                RefreshAccess();
                return;
            }
            // Arcane-End

            OpenLegacy(); // Arcane-Edit: extracted legacy window setup for SWK fallback
            RefreshAccess();
        }

        // Arcane-Start
        private void OpenLegacy(bool isFallback = false)
        {
            _window = isFallback ? this.CreateFallbackWindow<AccessOverriderWindow>() : this.CreateWindow<AccessOverriderWindow>();
            _window.Title = EntMan.GetComponent<MetaDataComponent>(Owner).EntityName;
            _window.OnSubmit += SubmitData;

            _window.PrivilegedIdButton.OnPressed += _ => SendMessage(new ItemSlotButtonPressedEvent(PrivilegedIdCardSlotId));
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
                RefreshAccess();
                if (_lastState != null)
                    _window?.UpdateState(_prototypeManager, _lastState);
            }
        }
        // Arcane-End

        public override void OnProtoReload(PrototypesReloadedEventArgs args)
        {
            base.OnProtoReload(args);
            if (!args.WasModified<AccessLevelPrototype>())
                return;

            RefreshAccess();

            if (State != null)
            {
                var cast = (AccessOverriderBoundUserInterfaceState) State;
                // Arcane-Start
                _lastState = cast;
                if (_swkWindow != null)
                {
                    _swkWindow.UpdateOverrider(_prototypeManager, _allLevels, cast);
                    return;
                }
                // Arcane-End
                _window?.UpdateState(_prototypeManager, cast);
            }
        }

        private void RefreshAccess()
        {
            List<ProtoId<AccessLevelPrototype>> accessLevels;

            if (EntMan.TryGetComponent<AccessOverriderComponent>(Owner, out var accessOverrider))
            {
                accessLevels = accessOverrider.AccessLevels;
                accessLevels.Sort();
            }
            else
            {
                accessLevels = new List<ProtoId<AccessLevelPrototype>>();
                _accessOverriderSystem.Log.Error($"No AccessOverrider component found for {EntMan.ToPrettyString(Owner)}!");
            }

            // Arcane-Start
            _allLevels = accessLevels;
            if (_swkWindow != null)
            {
                if (_lastState != null)
                    _swkWindow.UpdateOverrider(_prototypeManager, _allLevels, _lastState);
                return;
            }
            // Arcane-End

            _window?.SetAccessLevels(_prototypeManager, accessLevels);
        }

        protected override void UpdateState(BoundUserInterfaceState state)
        {
            base.UpdateState(state);
            var castState = (AccessOverriderBoundUserInterfaceState) state;
            // Arcane-Start
            _lastState = castState;
            if (_swkWindow != null)
            {
                _swkWindow.UpdateOverrider(_prototypeManager, _allLevels, castState);
                return;
            }
            // Arcane-End
            _window?.UpdateState(_prototypeManager, castState);
        }

        public void SubmitData(List<ProtoId<AccessLevelPrototype>> newAccessList)
        {
            SendMessage(new WriteToTargetAccessReaderIdMessage(newAccessList));
        }
    }
}
