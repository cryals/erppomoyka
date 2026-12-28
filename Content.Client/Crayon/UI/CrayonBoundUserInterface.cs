using System.Linq;
using Content.Shared.Crayon;
using Content.Shared.Decals;
using Robust.Client.UserInterface;
using Robust.Shared.Prototypes;
// Arcane-Start
using Content.Client._Arcane.SwkWebUI;
using Content.Client._Arcane.SwkWebUI.Windows;
// Arcane-End

namespace Content.Client.Crayon.UI
{
    public sealed partial class CrayonBoundUserInterface : BoundUserInterface
    {
        [Dependency] private IPrototypeManager _protoManager = default!;

        [ViewVariables]
        private CrayonWindow? _menu;

        public CrayonBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey)
        {
        }

        protected override void Open()
        {
            base.Open();
            // Arcane-Start
            if (SwkWebUiSupport.IsSwkEnabled())
            {
                _swk = this.OpenSwk<SwkCrayonWindow>(() => OpenLegacy(true));
                _swk.ColorSelected += SelectColor;
                _swk.Selected += Select;
                PopulateCrayons();
                return;
            }

            OpenLegacy();
        }

        private SwkCrayonWindow? _swk;
        private CrayonBoundUserInterfaceState? _latest;

        private void OpenLegacy(bool fallback = false)
        {
            _swk = null;
            // Arcane-End
            _menu = fallback ? this.CreateFallbackWindow<CrayonWindow>() : this.CreateWindowCenteredLeft<CrayonWindow>(); // Arcane-Edit: CreateWindowCenteredLeft > fallback-aware creation
            _menu.OnColorSelected += SelectColor;
            _menu.OnSelected += Select;
            PopulateCrayons();
        }

        private void PopulateCrayons()
        {
            var crayonDecals = _protoManager.EnumeratePrototypes<DecalPrototype>().Where(x => x.Tags.Contains("crayon"));
            // Arcane-Start
            if (_swk != null)
            {
                _swk.Populate(crayonDecals, _latest);
                return;
            }
            // Arcane-End
            _menu?.Populate(crayonDecals.ToList());
            // Arcane-Start
            if (_latest != null)
                _menu?.UpdateState(_latest);
            // Arcane-End
        }

        public override void OnProtoReload(PrototypesReloadedEventArgs args)
        {
            base.OnProtoReload(args);

            if (!args.WasModified<DecalPrototype>())
                return;

            PopulateCrayons();
        }

        protected override void ReceiveMessage(BoundUserInterfaceMessage message)
        {
            base.ReceiveMessage(message);

            // Arcane-Start
            if (message is CrayonUsedMessage used)
                _swk?.Advance(used.DrawnDecal);
            // Arcane-End
            if (_menu is null || message is not CrayonUsedMessage crayonMessage)
                return;

            _menu.AdvanceState(crayonMessage.DrawnDecal);
        }

        protected override void UpdateState(BoundUserInterfaceState state)
        {
            base.UpdateState(state);

            // Arcane-Edit-Start
            _latest = (CrayonBoundUserInterfaceState) state;
            _menu?.UpdateState(_latest);
            _swk?.Update(_latest);
            // Arcane-Edit-End
        }

        public void Select(string state)
        {
            SendMessage(new CrayonSelectMessage(state));
        }

        public void SelectColor(Color color)
        {
            SendMessage(new CrayonColorMessage(color));
        }
    }
}
