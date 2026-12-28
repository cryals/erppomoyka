// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Goobstation.Shared.Stacks;
using Content.Shared.Stacks;
using JetBrains.Annotations;

// Arcane-Start
using Content.Client._Arcane.SwkWebUI;
using Content.Client._Arcane.SwkWebUI.Windows;
// Arcane-End

namespace Content.Goobstation.Client.Stack
{
    [UsedImplicitly]
    public sealed class StackCustomSplitBoundUserInterface : BoundUserInterface
    {
        private IEntityManager _entManager;
        private EntityUid _owner;
        [ViewVariables]
        private StackCustomSplitWindow? _window;

        public StackCustomSplitBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey)
        {
            _owner = owner;
            _entManager = IoCManager.Resolve<IEntityManager>();
        }

        protected override void Open()
        {
            base.Open();
            // Arcane-Start
            if (SwkWebUiSupport.IsSwkEnabled() && _entManager.TryGetComponent<StackComponent>(_owner, out var stack))
            {
                var window = this.OpenSwk<SwkFieldWindow>(() => OpenLegacy(true));
                window.Configure(
                    Loc.GetString("ui-custom-stack-split-title"),
                    string.Empty,
                    Loc.GetString("comp-stack-split-size", ("size", stack.Count)),
                    Loc.GetString("ui-custom-stack-split-apply"),
                    placeholder: Loc.GetString("ui-custom-stack-split-line-edit-placeholder"),
                    maximum: stack.Count);
                window.OnValue += text =>
                {
                    if (!int.TryParse(text, out var amount) || amount < 1 || amount > stack.Count)
                        return;

                    SendMessage(new StackCustomSplitAmountMessage(amount));
                    window.Close();
                };
                return;
            }

            OpenLegacy();
        }

        private void OpenLegacy(bool fallback = false)
        {
            // Arcane-End
            // Arcane-Edit-Start
            _window = fallback
                ? this.CreateFallbackWindow<StackCustomSplitWindow>()
                : this.CreateWindow<StackCustomSplitWindow>();
            // Arcane-Edit-End

            if (_entManager.TryGetComponent<StackComponent>(_owner, out var comp))
                _window.SetMax(comp.Count);

            _window.ApplyButton.OnPressed += _ =>
            {
                if (int.TryParse((string?)_window.AmountLineEdit.Text, out var i))
                {
                    SendMessage(new StackCustomSplitAmountMessage(i));
                    _window.Close();
                }
            };
        }
    }
}
