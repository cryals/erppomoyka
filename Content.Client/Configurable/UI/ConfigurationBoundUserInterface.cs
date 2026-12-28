using System.Numerics;
using System.Text.RegularExpressions;
using Content.Shared.Configurable;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
// Arcane-Start
using System.Linq;
using Content.Client._Arcane.SwkWebUI;
using Content.Client._Arcane.SwkWebUI.Windows;
// Arcane-End
using static Content.Shared.Configurable.ConfigurationComponent;

namespace Content.Client.Configurable.UI
{
    public sealed class ConfigurationBoundUserInterface : BoundUserInterface
    {
        [ViewVariables]
        private ConfigurationMenu? _menu;

        public ConfigurationBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey)
        {
        }

        // Arcane-Start
        private SwkSettingsWindow? _swk;
        private Regex? _validation;
        // Arcane-End

        protected override void Open()
        {
            base.Open();
            // Arcane-Start
            if (SwkWebUiSupport.IsSwkEnabled())
            {
                _swk = this.OpenSwk<SwkSettingsWindow>(() => OpenLegacy(true));
                _swk.Validate = value => _validation?.IsMatch(value) != false;
                _swk.Submitted += values =>
                {
                    SendConfiguration(values);
                    _swk?.Close();
                };
                if (EntMan.TryGetComponent<ConfigurationComponent>(Owner, out var current))
                    Refresh((Owner, current));
                return;
            }

            OpenLegacy();
        }

        private void OpenLegacy(bool fallback = false)
        {
            // Arcane-End
            _menu = fallback ? this.CreateFallbackWindow<ConfigurationMenu>() : this.CreateWindow<ConfigurationMenu>(); // Arcane-Edit: CreateWindow > fallback-aware creation
            _menu.OnConfiguration += SendConfiguration;
            // Arcane-Start
            _swk = null;
            _menu.Validation = _validation;
            // Arcane-End
            if (EntMan.TryGetComponent(Owner, out ConfigurationComponent? component))
                Refresh((Owner, component));
        }

        public void Refresh(Entity<ConfigurationComponent> entity)
        {
            // Arcane-Start
            if (_swk != null)
            {
                _validation ??= entity.Comp.Validation;
                _swk.Configure(Loc.GetString("configuration-menu-device-title"),
                    entity.Comp.Config.Select(pair => new SwkSettingsWindow.Field(pair.Key, pair.Key, pair.Value ?? "")).ToArray(),
                    Loc.GetString("configuration-menu-confirm"));
                return;
            }
            // Arcane-End
            if (_menu == null)
                return;

            _menu.Column.Children.Clear();
            _menu.Inputs.Clear();

            foreach (var field in entity.Comp.Config)
            {
                var label = new Label
                {
                    Margin = new Thickness(0, 0, 8, 0),
                    Name = field.Key,
                    Text = field.Key + ":",
                    VerticalAlignment = Control.VAlignment.Center,
                    HorizontalExpand = true,
                    SizeFlagsStretchRatio = .2f,
                    MinSize = new Vector2(60, 0)
                };

                var input = new LineEdit
                {
                    Name = field.Key + "-input",
                    Text = field.Value ?? "",
                    IsValid = _menu.Validate,
                    HorizontalExpand = true,
                    SizeFlagsStretchRatio = .8f
                };

                _menu.Inputs.Add((field.Key, input));

                var row = new BoxContainer
                {
                    Orientation = BoxContainer.LayoutOrientation.Horizontal
                };

                ConfigurationMenu.CopyProperties(_menu.Row, row);

                row.AddChild(label);
                row.AddChild(input);
                _menu.Column.AddChild(row);
            }
        }

        protected override void ReceiveMessage(BoundUserInterfaceMessage message)
        {
            base.ReceiveMessage(message);
            // Arcane-Start
            if (message is ValidationUpdateMessage update)
                _validation = new Regex(update.ValidationString, RegexOptions.Compiled);
            // Arcane-End

            if (_menu == null)
                return;

            if (message is ValidationUpdateMessage) // Arcane-Edit: remove unused binding > type check
            {
                _menu.Validation = _validation; // Arcane-Edit: new Regex > shared validation
            }
        }

        public void SendConfiguration(Dictionary<string, string> config)
        {
            SendMessage(new ConfigurationUpdatedMessage(config));
        }
    }
}
