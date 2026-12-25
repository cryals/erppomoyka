using Content.Client._Arcane.SwkWebUI; // Arcane
using Content.Client._Arcane.SwkWebUI.Windows; // Arcane
using Content.Shared.Atmos.Piping.Binary.Components;
using Content.Shared.IdentityManagement;
using Content.Shared.Localizations;
using Robust.Client.UserInterface;

namespace Content.Client.Atmos.UI;

public sealed class GasPressureRegulatorBoundUserInterface(EntityUid owner, Enum uiKey)
    : BoundUserInterface(owner, uiKey)
{
    private GasPressureRegulatorWindow? _window;
    // Arcane-Start
    private SwkGasPressureRegulatorWindow? _swkWindow;
    // Arcane-End

    protected override void Open()
    {
        base.Open();

        // Arcane-Start
        if (SwkWebUiSupport.IsSwkEnabled())
        {
            _swkWindow = this.CreateWindow<SwkGasPressureRegulatorWindow>();
            _swkWindow.SetEntity(Owner);
            _swkWindow.OnFallbackToLegacy += SwitchToLegacy;
            _swkWindow.OnThresholdChanged += OnSwkThresholdChanged;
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
        _window = isFallback ? this.CreateFallbackWindow<GasPressureRegulatorWindow>() : this.CreateWindow<GasPressureRegulatorWindow>();
        _window.SetEntity(Owner);
        _window.ThresholdPressureChanged += OnThresholdChanged;

        if (EntMan.TryGetComponent(Owner, out GasPressureRegulatorComponent? comp))
            _window.SetThresholdPressureInput(comp.Threshold);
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

    private void OnSwkThresholdChanged(float threshold)
    {
        SendPredictedMessage(new GasPressureRegulatorChangeThresholdMessage(threshold));
    }
    // Arcane-End

    public override void Update()
    {
        // Arcane-Start
        if (_swkWindow != null)
        {
            var title = Identity.Name(Owner, EntMan);
            if (!EntMan.TryGetComponent(Owner, out GasPressureRegulatorComponent? swkComp))
                return;

            _swkWindow.UpdateRegulator(title, swkComp.Threshold, swkComp.InletPressure, swkComp.OutletPressure, swkComp.FlowRate);
            return;
        }
        // Arcane-End

        if (_window == null)
            return;

        _window.Title = Identity.Name(Owner, EntMan);

        if (!EntMan.TryGetComponent(Owner, out GasPressureRegulatorComponent? comp))
            return;

        _window.SetThresholdPressureLabel(comp.Threshold);
        _window.UpdateInfo(comp.InletPressure, comp.OutletPressure, comp.FlowRate);
    }

    private void OnThresholdChanged(string newThreshold)
    {
        var sentThreshold = 0f;

        if (UserInputParser.TryFloat(newThreshold, out var parsedNewThreshold) && parsedNewThreshold >= 0 &&
            !float.IsInfinity(parsedNewThreshold))
        {
            sentThreshold = parsedNewThreshold;
        }

        // Autofill to zero if the user inputs an invalid value.
        _window?.SetThresholdPressureInput(sentThreshold);

        SendPredictedMessage(new GasPressureRegulatorChangeThresholdMessage(sentThreshold));
    }
}
