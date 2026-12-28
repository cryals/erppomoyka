using Content.Shared.DeviceLinking;
using JetBrains.Annotations;
using Robust.Client.UserInterface;

// Arcane-Start
using System.Globalization;
using Content.Client._Arcane.SwkWebUI;
using Content.Client._Arcane.SwkWebUI.Windows;
// Arcane-End

namespace Content.Client.DeviceLinking.UI;

[UsedImplicitly]
public sealed class RandomGateBoundUserInterface : BoundUserInterface
{
    private RandomGateSetupWindow? _window;
    // Arcane-Start
    private SwkFieldWindow? _swk;
    private float? _lastProbability;
    // Arcane-End

    public RandomGateBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey) { }

    protected override void Open()
    {
        base.Open();
        // Arcane-Start
        if (SwkWebUiSupport.IsSwkEnabled())
        {
            _swk = this.OpenSwk<SwkFieldWindow>(() => OpenLegacy(true));
            _swk.Configure(
                Loc.GetString("random-gate-menu-setup"),
                _lastProbability?.ToString("0.00", CultureInfo.InvariantCulture) ?? string.Empty,
                Loc.GetString("random-gate-menu-settings"),
                Loc.GetString("random-gate-menu-apply"),
                kind: SwkFieldKind.Percent);
            _swk.OnValue += text =>
            {
                if (float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) && value is >= 0 and <= 100)
                    SendPredictedMessage(new RandomGateProbabilityChangedMessage(value));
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
            ? this.CreateFallbackWindow<RandomGateSetupWindow>()
            : this.CreateWindow<RandomGateSetupWindow>();
        // Arcane-Edit-End
        // Arcane-Start
        _swk = null;
        if (_lastProbability is { } probability)
            _window.SetProbability(probability);
        // Arcane-End
        _window.OnApplyPressed += OnProbabilityChanged;
    }

    private void OnProbabilityChanged(string value)
    {
        if (!float.TryParse(value, out var probability))
            return;

        SendPredictedMessage(new RandomGateProbabilityChangedMessage(probability));
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);
        // Arcane-Start
        if (state is RandomGateBoundUserInterfaceState gate)
        {
            _lastProbability = gate.SuccessProbability * 100;
            _swk?.SetValue(_lastProbability.Value.ToString("0.00", CultureInfo.InvariantCulture));
        }
        // Arcane-End
        if (state is not RandomGateBoundUserInterfaceState castState || _window == null)
            return;

        _window.SetProbability(castState.SuccessProbability * 100);
    }
}
