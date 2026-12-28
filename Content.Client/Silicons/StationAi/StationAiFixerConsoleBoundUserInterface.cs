using Content.Shared.Silicons.StationAi;
using Robust.Client.UserInterface;
// Arcane-Start
using Content.Client._Arcane.SwkWebUI;
using Content.Client._Arcane.SwkWebUI.Windows;
// Arcane-End

namespace Content.Client.Silicons.StationAi;

public sealed class StationAiFixerConsoleBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private StationAiFixerConsoleWindow? _window;

    private SwkAiFixerWindow? _swk; // Arcane

    protected override void Open()
    {
        base.Open();

        // Arcane-Start
        if (SwkWebUiSupport.IsSwkEnabled())
        {
            _swk = this.OpenSwk<SwkAiFixerWindow>(() => OpenLegacy(true));
            _swk.Requested += SendStationAiFixerConsoleMessage;
            _swk.SetEntity(Owner);
            return;
        }

        OpenLegacy();
    }

    private void OpenLegacy(bool fallback = false)
    {
        _swk = null;
        // Arcane-End
        _window = fallback ? this.CreateFallbackWindow<StationAiFixerConsoleWindow>() : this.CreateWindow<StationAiFixerConsoleWindow>(); // Arcane-Edit: CreateWindow > fallback-aware creation
        _window.SetOwner(Owner);

        _window.SendStationAiFixerConsoleMessageAction += SendStationAiFixerConsoleMessage;
        _window.OpenConfirmationDialogAction += OpenConfirmationDialog;
    }

    public override void Update()
    {
        base.Update();
        _swk?.Refresh(); // Arcane
        _window?.UpdateState();
    }

    private void OpenConfirmationDialog()
    {
        if (_window == null)
            return;

        _window.ConfirmationDialog?.Close();
        _window.ConfirmationDialog = new StationAiFixerConsoleConfirmationDialog();
        _window.ConfirmationDialog.OpenCentered();
        _window.ConfirmationDialog.SendStationAiFixerConsoleMessageAction += SendStationAiFixerConsoleMessage;
    }

    private void SendStationAiFixerConsoleMessage(StationAiFixerConsoleAction action)
    {
        SendPredictedMessage(new StationAiFixerConsoleMessage(action));
    }
}
