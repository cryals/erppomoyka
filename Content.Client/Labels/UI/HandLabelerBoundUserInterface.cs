using Content.Shared.Labels;
using Content.Shared.Labels.Components;
using Robust.Client.UserInterface;

// Arcane-Start
using Content.Client._Arcane.SwkWebUI;
using Content.Client._Arcane.SwkWebUI.Windows;
// Arcane-End

namespace Content.Client.Labels.UI
{
    /// <summary>
    /// Initializes a <see cref="HandLabelerWindow"/> and updates it when new server messages are received.
    /// </summary>
    public sealed partial class HandLabelerBoundUserInterface : BoundUserInterface
    {
        [Dependency] private IEntityManager _entManager = default!;

        [ViewVariables]
        private HandLabelerWindow? _window;
        private SwkFieldWindow? _swk; // Arcane

        public HandLabelerBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey)
        {
            IoCManager.InjectDependencies(this);
        }

        protected override void Open()
        {
            base.Open();

            // Arcane-Start
            if (SwkWebUiSupport.IsSwkEnabled() && _entManager.TryGetComponent<HandLabelerComponent>(Owner, out var current))
            {
                _swk = this.OpenSwk<SwkFieldWindow>(() => OpenLegacy(true));
                _swk.Configure(
                    Loc.GetString("hand-labeler-ui-header"),
                    current.AssignedLabel,
                    Loc.GetString("hand-labeler-current-text-label"),
                    limit: current.MaxLabelChars,
                    reset: Loc.GetString("hand-labeler-ui-reset-label-text"),
                    clear: Loc.GetString("hand-labeler-ui-clear-label-text"));
                _swk.OnValue += OnLabelChanged;
                return;
            }

            OpenLegacy();
        }

        private void OpenLegacy(bool fallback = false)
        {
            // Arcane-End
            // Arcane-Edit-Start
            _window = fallback
                ? this.CreateFallbackWindow<HandLabelerWindow>()
                : this.CreateWindow<HandLabelerWindow>();
            // Arcane-Edit-End
            _swk = null; // Arcane

            if (_entManager.TryGetComponent(Owner, out HandLabelerComponent? labeler))
            {
                _window.SetMaxLabelLength(labeler!.MaxLabelChars);
            }

            _window.OnLabelChanged += OnLabelChanged;
            Reload();
            _window.SetInitialLabelState(); // Must be after Reload() has set the label text
        }

        private void OnLabelChanged(string newLabel)
        {
            // Focus moment
            if (_entManager.TryGetComponent(Owner, out HandLabelerComponent? labeler) &&
                labeler.AssignedLabel.Equals(newLabel))
                return;

            SendPredictedMessage(new HandLabelerLabelChangedMessage(newLabel));
        }

        public void Reload()
        {
            // Arcane-Start
            if (_swk != null && _entManager.TryGetComponent<HandLabelerComponent>(Owner, out var current))
            {
                _swk.SetValue(current.AssignedLabel);
                return;
            }

            // Arcane-End
            if (_window == null || !_entManager.TryGetComponent(Owner, out HandLabelerComponent? component))
                return;

            _window.SetCurrentLabel(component.AssignedLabel);
        }
    }
}
