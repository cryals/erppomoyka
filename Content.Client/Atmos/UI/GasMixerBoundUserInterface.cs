using Content.Client._Arcane.SwkWebUI; // Arcane
using Content.Client._Arcane.SwkWebUI.Windows; // Arcane
using Content.Shared.Atmos.Piping.Trinary.Components;
using Content.Shared.Localizations;
using JetBrains.Annotations;
using Robust.Client.UserInterface;

namespace Content.Client.Atmos.UI;

/// <summary>
/// Initializes a <see cref="GasMixerWindow"/> and updates it from the entity's <see cref="GasMixerComponent"/>.
/// </summary>
[UsedImplicitly]
public sealed class GasMixerBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    [ViewVariables]
    private GasMixerWindow? _window;
    // Arcane-Start
    [ViewVariables]
    private SwkGasMixerWindow? _swkWindow;
    // Arcane-End

    protected override void Open()
    {
        base.Open();

        // Arcane-Start
        if (SwkWebUiSupport.IsSwkEnabled())
        {
            _swkWindow = this.CreateWindow<SwkGasMixerWindow>();
            _swkWindow.OnFallbackToLegacy += SwitchToLegacy;
            _swkWindow.OnToggleStatus += OnToggleStatusButtonPressed;
            _swkWindow.OnPressureChanged += OnSwkPressureChanged;
            _swkWindow.OnNode1PercentChanged += OnSwkNode1PercentChanged;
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
        _window = isFallback ? this.CreateFallbackWindow<GasMixerWindow>() : this.CreateWindow<GasMixerWindow>();
        _window.ToggleStatusButtonPressed += OnToggleStatusButtonPressed;
        _window.MixerOutputPressureChanged += OnMixerOutputPressurePressed;
        _window.MixerNodePercentageChanged += OnMixerSetPercentagePressed;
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
            Update();
        }
    }

    private void OnSwkPressureChanged(float pressure)
    {
        SendPredictedMessage(new GasMixerChangeOutputPressureMessage(pressure));
    }

    private void OnSwkNode1PercentChanged(float pct)
    {
        SendPredictedMessage(new GasMixerChangeNodePercentageMessage(Math.Clamp(pct, 0f, 100f)));
    }
    // Arcane-End

    public override void Update()
    {
        base.Update();

        // Arcane-Start
        if (_swkWindow != null && EntMan.TryGetComponent(Owner, out GasMixerComponent? swkMixer))
        {
            var title = EntMan.GetComponent<MetaDataComponent>(Owner).EntityName;
            _swkWindow.UpdateMixer(title, swkMixer.Enabled, swkMixer.TargetPressure, swkMixer.MaxTargetPressure, swkMixer.InletOneConcentration);
            return;
        }
        // Arcane-End

        if (_window == null || !EntMan.TryGetComponent(Owner, out GasMixerComponent? mixer))
            return;

        _window.Title = EntMan.GetComponent<MetaDataComponent>(Owner).EntityName;
        _window.SetMixerStatus(mixer.Enabled);
        _window.SetOutputPressure(mixer.TargetPressure);
        _window.SetNodePercentages(mixer.InletOneConcentration);
    }

    private void OnToggleStatusButtonPressed(bool status)
    {
        SendPredictedMessage(new GasMixerToggleStatusMessage(status));
    }

    private void OnMixerOutputPressurePressed(string value)
    {
        var pressure = UserInputParser.TryFloat(value, out var parsed) ? parsed : 0f;

        SendPredictedMessage(new GasMixerChangeOutputPressureMessage(pressure));
    }

    private void OnMixerSetPercentagePressed(string value)
    {
        // We don't need to send both nodes because it's just 100.0f - node
        var node = UserInputParser.TryFloat(value, out var parsed) ? parsed : 1.0f;

        node = Math.Clamp(node, 0f, 100.0f);

        if (_window is not null)
            node = _window.NodeOneLastEdited ? node : 100.0f - node;

        SendPredictedMessage(new GasMixerChangeNodePercentageMessage(node));
    }
}
