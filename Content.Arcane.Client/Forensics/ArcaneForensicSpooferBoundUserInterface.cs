using Content.Arcane.Shared.Forensics;
using Content.Client._Arcane.SwkWebUI;

namespace Content.Arcane.Client.Forensics;

public sealed class ArcaneForensicSpooferBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private ArcaneForensicSpooferWindow? _window;
    private SwkForensicSpooferWindow? _web;

    protected override void Open()
    {
        base.Open();

        if (SwkWebUiSupport.IsSwkEnabled())
        {
            _web = this.OpenSwk<SwkForensicSpooferWindow>(() => OpenLegacy(true));
            _web.Command += SendMessage;
            if (State is ForensicSpooferState state)
                _web.Refresh(state);
            return;
        }
        OpenLegacy();
    }

    private void OpenLegacy(bool fallback = false)
    {
        if (_web != null)
            _web.Command -= SendMessage;
        _web = null;
        _window = fallback ? this.CreateFallbackWindow<ArcaneForensicSpooferWindow>() : this.CreateWindow<ArcaneForensicSpooferWindow>();
        if (State is ForensicSpooferState state)
            _window.Refresh(state);
        _window.Command += SendMessage;
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);

        if (state is ForensicSpooferState spoofer)
        {
            _web?.Refresh(spoofer);
            _window?.Refresh(spoofer);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && _web != null)
        {
            _web.Command -= SendMessage;
            _web = null;
        }
        if (disposing && _window != null)
        {
            _window.Command -= SendMessage;
            _window = null;
        }

        base.Dispose(disposing);
    }
}
