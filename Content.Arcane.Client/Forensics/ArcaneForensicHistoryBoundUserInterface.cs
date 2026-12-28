using Content.Arcane.Shared.Forensics;
using Content.Client._Arcane.SwkWebUI;
using JetBrains.Annotations;
using Robust.Shared.Timing;
using CancellationTokenSource = System.Threading.CancellationTokenSource;

namespace Content.Arcane.Client.Forensics;

[UsedImplicitly]
public sealed class ArcaneForensicHistoryBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private const int MaxSyncAttempts = 20;
    private int _syncAttempts;
    private ArcaneForensicHistoryWindow? _window;
    private CancellationTokenSource? _initialSync;
    private SwkForensicHistoryWindow? _web;

    protected override void Open()
    {
        base.Open();
        if (SwkWebUiSupport.IsSwkEnabled())
        {
            _web = this.OpenSwk<SwkForensicHistoryWindow>(() => OpenLegacy(true));
            _web.Command += SendMessage;
            _web.OnClose += StopSync;
            StartSync();
            return;
        }

        OpenLegacy();
    }

    private void OpenLegacy(bool fallback = false)
    {
        DetachWeb();
        _window = fallback ? this.CreateFallbackWindow<ArcaneForensicHistoryWindow>() : this.CreateWindow<ArcaneForensicHistoryWindow>();
        _window.Command += SendMessage;
        _window.OnClose += StopSync;
        StartSync();
    }

    private void DetachWeb()
    {
        if (_web == null)
            return;
        _web.Command -= SendMessage;
        _web.OnClose -= StopSync;
        _web = null;
    }

    private void StartSync()
    {
        StopSync();
        _syncAttempts = 0;
        _initialSync = new CancellationTokenSource();
        Timer.SpawnRepeating(500, RequestInitialHistory, _initialSync.Token);
        RequestInitialHistory();
    }

    private void RequestInitialHistory()
    {
        if (_initialSync == null)
            return;

        SendMessage(new ForensicHistoryCommand(ForensicHistoryAction.Select));
        if (++_syncAttempts >= MaxSyncAttempts)
            StopSync();
    }

    private void StopSync()
    {
        _initialSync?.Cancel();
        _initialSync?.Dispose();
        _initialSync = null;
    }

    protected override void ReceiveMessage(BoundUserInterfaceMessage message)
    {
        if (message is ForensicHistoryView history)
        {
            if (history.SelectionRequest == 0)
                StopSync();
            _web?.UpdateHistory(history);
            _window?.UpdateHistory(history);
        }
        else if (message is ForensicHistorySelectionRejected rejected)
        {
            _web?.SelectionRejected(rejected.Request);
            _window?.SelectionRejected(rejected.Request);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            StopSync();
            DetachWeb();
        }
        if (disposing && _window != null)
        {
            _window.Command -= SendMessage;
            _window.OnClose -= StopSync;
            _window = null;
        }
        base.Dispose(disposing);
    }
}
