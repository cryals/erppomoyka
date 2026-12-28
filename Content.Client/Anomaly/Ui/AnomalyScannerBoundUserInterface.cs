using Content.Shared.Anomaly;
using JetBrains.Annotations;
// Arcane-Start
using Content.Client._Arcane.SwkWebUI;
using Content.Client._Arcane.SwkWebUI.Windows;
// Arcane-End

namespace Content.Client.Anomaly.Ui;

[UsedImplicitly]
public sealed class AnomalyScannerBoundUserInterface : BoundUserInterface
{
    private AnomalyScannerMenu? _menu;

    public AnomalyScannerBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey)
    {

    }

    protected override void Open()
    {
        base.Open();

        // Arcane-Start
        if (SwkWebUiSupport.IsSwkEnabled())
        {
            _web = this.OpenSwk<SwkAnomalyScannerWindow>(OpenLegacy);
            if (State is AnomalyScannerUserInterfaceState current)
                _web.Refresh(current);
            return;
        }

        OpenLegacy();
    }

    private SwkAnomalyScannerWindow? _web;

    private void OpenLegacy()
    {
        _web = null;
        // Arcane-End
        _menu = new AnomalyScannerMenu();
        _menu.OpenCentered();
        _menu.OnClose += Close;
        // Arcane-Start
        if (State is AnomalyScannerUserInterfaceState current)
            Refresh(current);
        // Arcane-End
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);

        if (state is not AnomalyScannerUserInterfaceState msg)
            return;

        // Arcane-Start
        Refresh(msg);
    }

    private void Refresh(AnomalyScannerUserInterfaceState msg)
    {
        _web?.Refresh(msg);
        // Arcane-End
        if (_menu == null)
            return;

        _menu.LastMessage = msg.Message;
        _menu.NextPulseTime = msg.NextPulseTime;
        _menu.UpdateMenu();
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (!disposing)
            return;
        _menu?.Dispose();
    }
}
