using Content.Client._Arcane.SwkWebUI; // Arcane
using Content.Client._Arcane.SwkWebUI.Windows; // Arcane
using Content.Shared.Chemistry;
using Content.Shared.Chemistry.Components;
using Content.Shared.FixedPoint;
using JetBrains.Annotations;
using Robust.Client.UserInterface;

namespace Content.Client.Chemistry.UI;

[UsedImplicitly]
public sealed class TransferAmountBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    [ViewVariables]
    private TransferAmountWindow? _window;
    // Arcane-Start
    [ViewVariables]
    private SwkTransferAmountWindow? _swkWindow;
    // Arcane-End

    protected override void Open()
    {
        base.Open();

        // Arcane-Start
        if (SwkWebUiSupport.IsSwkEnabled())
        {
            _swkWindow = this.CreateWindow<SwkTransferAmountWindow>();
            _swkWindow.OnFallbackToLegacy += SwitchToLegacy;
            if (EntMan.TryGetComponent<SolutionTransferComponent>(Owner, out var swkComp))
                _swkWindow.SetBounds(swkComp.MinimumTransferAmount.Int(), swkComp.MaximumTransferAmount.Int(), swkComp.TransferAmount.Int());
            _swkWindow.OnApplyAmount += amount =>
            {
                SendPredictedMessage(new TransferAmountSetValueMessage(FixedPoint2.New(amount)));
                _swkWindow?.Close();
            };
            return;
        }
        // Arcane-End

        OpenLegacy(); // Arcane-Edit: extracted legacy window setup for SWK fallback
    }

    // Arcane-Start
    private void OpenLegacy(bool isFallback = false)
    {
        _window = isFallback ? this.CreateFallbackWindow<TransferAmountWindow>() : this.CreateWindow<TransferAmountWindow>();

        if (EntMan.TryGetComponent<SolutionTransferComponent>(Owner, out var comp))
            _window.SetBounds(comp.MinimumTransferAmount.Int(), comp.MaximumTransferAmount.Int());

        _window.ApplyButton.OnPressed += _ =>
        {
            if (int.TryParse(_window.AmountLineEdit.Text, out var i))
            {
                SendPredictedMessage(new TransferAmountSetValueMessage(FixedPoint2.New(i)));
                _window.Close();
            }
        };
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
            OpenLegacy(isFallback: true);
    }
    // Arcane-End
}
