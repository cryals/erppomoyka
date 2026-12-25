using System.Globalization;
using Content.Client._Arcane.SwkWebUI;
using Content.Client.Options.UI;
using Robust.Shared.Configuration;

namespace Content.Client.Options.UI.Tabs;

public sealed partial class AnimationsTab
{
    private OptionDropDownCVar<string>? _uiModeOption;

    private void InitializeSwkOptions()
    {
        _uiModeOption = Control.AddOptionDropDown(
            SwkUiCVars.UiMode,
            UiModeOption,
            new List<OptionDropDownCVar<string>.ValueOption>
            {
                new(SwkUiCVars.ModeLegacy, () => Loc.GetString("ui-swk-mode-legacy")),
                new(SwkUiCVars.ModeSwk, () => Loc.GetString("ui-swk-mode-swk")),
            },
            StringComparer.OrdinalIgnoreCase);
        _uiModeOption.ImmediateValueChanged += _ => RefreshSwkModeVisibility();

        Control.AddOptionDropDown(
            SwkUiCVars.Palette,
            SwkPaletteOption,
            new List<OptionDropDownCVar<string>.ValueOption>
            {
                new(SwkUiCVars.PaletteNavy, () => Loc.GetString("ui-swk-palette-navy")),
                new(SwkUiCVars.PaletteCyan, () => Loc.GetString("ui-swk-palette-cyan")),
            },
            StringComparer.OrdinalIgnoreCase);

        Control.AddOptionDropDown(
            SwkUiCVars.ColorMode,
            SwkColorModeOption,
            new List<OptionDropDownCVar<string>.ValueOption>
            {
                new(SwkUiCVars.ColorDark, () => Loc.GetString("ui-swk-color-mode-dark")),
                new(SwkUiCVars.ColorLight, () => Loc.GetString("ui-swk-color-mode-light")),
            },
            StringComparer.OrdinalIgnoreCase);

        Control.AddOptionDropDown(
            SwkUiCVars.Shape,
            SwkShapeOption,
            new List<OptionDropDownCVar<string>.ValueOption>
            {
                new(SwkUiCVars.ShapeChamfer, () => Loc.GetString("ui-swk-shape-chamfer")),
                new(SwkUiCVars.ShapeSharp, () => Loc.GetString("ui-swk-shape-sharp")),
            },
            StringComparer.OrdinalIgnoreCase);

        Control.AddOptionDropDown(
            SwkUiCVars.MotionProfile,
            SwkMotionProfileOption,
            new List<OptionDropDownCVar<string>.ValueOption>
            {
                new(SwkUiCVars.MotionExpressive, () => Loc.GetString("ui-swk-motion-expressive")),
                new(SwkUiCVars.MotionStandard, () => Loc.GetString("ui-swk-motion-standard")),
                new(SwkUiCVars.MotionReduced, () => Loc.GetString("ui-swk-motion-reduced")),
                new(SwkUiCVars.MotionOff, () => Loc.GetString("ui-swk-motion-off")),
            },
            StringComparer.OrdinalIgnoreCase);

        Control.AddOption(new SwkSpeedSliderOption(
            Control,
            _motionConfiguration,
            SwkUiCVars.AnimationSpeed,
            SwkAnimationSpeedSlider,
            SwkUiCVars.MinAnimationSpeed,
            SwkUiCVars.MaxAnimationSpeed));
    }

    private void ReloadSwkLocalization()
    {
        UiModeOption.Title = Loc.GetString("ui-swk-mode");
        SwkSectionHeader.Text = Loc.GetString("ui-swk-section-header");
        SwkSectionDescription.Text = Loc.GetString("ui-swk-section-description");
        SwkPaletteOption.Title = Loc.GetString("ui-swk-palette");
        SwkColorModeOption.Title = Loc.GetString("ui-swk-color-mode");
        SwkShapeOption.Title = Loc.GetString("ui-swk-shape");
        SwkMotionProfileOption.Title = Loc.GetString("ui-swk-motion-profile");
        SwkAnimationSpeedSlider.Title = Loc.GetString("ui-swk-animation-speed");
        SwkLiveNote.Text = Loc.GetString("ui-swk-live-note");
    }

    private void RefreshSwkModeVisibility()
    {
        var selectedMode = UiModeOption.Button.SelectedMetadata as string ?? SwkUiCVars.ModeSwk;
        var isSwk = SwkUiCVars.IsSwkMode(selectedMode);

        LegacyMotionContainer.Visible = !isSwk;
        SwkOptionsContainer.Visible = isSwk;
        UiModeDescription.Text = Loc.GetString(isSwk
            ? "ui-swk-mode-description-swk"
            : "ui-swk-mode-description-legacy");
    }

    private sealed class SwkSpeedSliderOption : BaseOptionCVar<float>
    {
        private readonly OptionSlider _slider;

        protected override float Value
        {
            get => SwkUiCVars.NormalizeAnimationSpeed(_slider.Slider.Value);
            set
            {
                _slider.Slider.Value = SwkUiCVars.NormalizeAnimationSpeed(value);
                UpdateLabel();
            }
        }

        public SwkSpeedSliderOption(
            OptionsTabControlRow controller,
            IConfigurationManager cfg,
            CVarDef<float> cVar,
            OptionSlider slider,
            float min,
            float max) : base(controller, cfg, cVar)
        {
            _slider = slider;
            slider.Slider.MinValue = min;
            slider.Slider.MaxValue = max;
            slider.Slider.OnValueChanged += _ =>
            {
                ValueChanged();
                UpdateLabel();
            };
        }

        public override void ReloadLocalization() => UpdateLabel();

        private void UpdateLabel()
        {
            _slider.ValueLabel.Text = Loc.GetString("ui-motion-value-multiplier",
                ("value", Value.ToString("0.00", CultureInfo.CurrentUICulture)));
        }
    }
}
