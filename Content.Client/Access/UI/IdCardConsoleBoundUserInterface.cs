using Content.Shared.Access;
using Content.Shared.Access.Components;
using Content.Shared.Access.Systems;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.CrewManifest;
using Content.Shared.Roles;
using Robust.Shared.Prototypes;
// Arcane-Start
using Content.Client._Arcane.SwkWebUI;
using Content.Client._Arcane.SwkWebUI.Windows;
// Arcane-End
using static Content.Shared.Access.Components.IdCardConsoleComponent;

namespace Content.Client.Access.UI
{
    public sealed partial class IdCardConsoleBoundUserInterface : BoundUserInterface
    {
        [Dependency] private IPrototypeManager _prototypeManager = default!;
        private readonly SharedIdCardConsoleSystem _idCardConsoleSystem = default!;

        private IdCardConsoleWindow? _window;

        public IdCardConsoleBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey)
        {
            _idCardConsoleSystem = EntMan.System<SharedIdCardConsoleSystem>();
        }

        // Arcane-Start
        private SwkIdCardConsoleWindow? _swk;
        private IdCardConsoleBoundUserInterfaceState? _latest;
        // Arcane-End

        protected override void Open()
        {
            base.Open();
            List<ProtoId<AccessLevelPrototype>> accessLevels;

            if (EntMan.TryGetComponent<IdCardConsoleComponent>(Owner, out var idCard))
            {
                accessLevels = idCard.AccessLevels;
            }
            else
            {
                accessLevels = new List<ProtoId<AccessLevelPrototype>>();
                _idCardConsoleSystem.Log.Error($"No IdCardConsole component found for {EntMan.ToPrettyString(Owner)}!");
            }

            // Arcane-Start
            if (SwkWebUiSupport.IsSwkEnabled())
            {
                _swk = this.OpenSwk<SwkIdCardConsoleWindow>(() => OpenLegacy(accessLevels));
                _swk.Title = EntMan.GetComponent<MetaDataComponent>(Owner).EntityName;
                _swk.Manifest += () => SendMessage(new CrewManifestOpenUiMessage());
                _swk.Privileged += () => SendMessage(new ItemSlotButtonPressedEvent(PrivilegedIdCardSlotId));
                _swk.Target += () => SendMessage(new ItemSlotButtonPressedEvent(TargetIdCardSlotId));
                _swk.Write += SubmitData;
                _swk.Configure(accessLevels);
                if (_latest != null)
                    _swk.Refresh(_latest);
                return;
            }

            OpenLegacy(accessLevels);
        }

        private void OpenLegacy(List<ProtoId<AccessLevelPrototype>> accessLevels)
        {
            _swk = null;
            // Arcane-End
            _window = new IdCardConsoleWindow(this, _prototypeManager, accessLevels)
            {
                Title = EntMan.GetComponent<MetaDataComponent>(Owner).EntityName
            };

            _window.CrewManifestButton.OnPressed += _ => SendMessage(new CrewManifestOpenUiMessage());
            _window.PrivilegedIdButton.OnPressed += _ => SendMessage(new ItemSlotButtonPressedEvent(PrivilegedIdCardSlotId));
            _window.TargetIdButton.OnPressed += _ => SendMessage(new ItemSlotButtonPressedEvent(TargetIdCardSlotId));

            _window.OnClose += Close;
            _window.OpenCentered();
            // Arcane-Start
            if (_latest != null)
                _window.UpdateState(_latest);
            // Arcane-End
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (!disposing)
                return;

            _window?.Dispose();
        }

        protected override void UpdateState(BoundUserInterfaceState state)
        {
            base.UpdateState(state);
            var castState = (IdCardConsoleBoundUserInterfaceState) state;
            // Arcane-Start
            _latest = castState;
            _swk?.Refresh(castState);
            // Arcane-End
            _window?.UpdateState(castState);
        }

        public void SubmitData(string newFullName, string newJobTitle, List<ProtoId<AccessLevelPrototype>> newAccessList, ProtoId<JobPrototype>? newJobPrototype)
        {
            SendMessage(new WriteToTargetIdMessage(
                newFullName,
                newJobTitle,
                newAccessList,
                newJobPrototype));
        }
    }
}
