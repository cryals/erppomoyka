using Content.Arcane.Shared.Clipboard;
using Content.Client._Arcane.SwkWebUI;
using JetBrains.Annotations;

namespace Content.Arcane.Client.Clipboard;

[UsedImplicitly]
public sealed class PaperClipboardBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private PaperClipboardWindow? _window;
    private SwkClipboardWindow? _swk;
    private PaperClipboardState? _latest;

    protected override void Open()
    {
        base.Open();
        if (SwkWebUiSupport.IsSwkEnabled())
        {
            _swk = this.OpenSwk<SwkClipboardWindow>(() => OpenLegacy(true));
            _swk.Command += SendMessage;
            if (_latest != null)
                _swk.SetState(_latest);
            return;
        }

        OpenLegacy();
    }

    private void OpenLegacy(bool fallback = false)
    {
        _swk = null;
        _window = fallback ? this.CreateFallbackWindow<PaperClipboardWindow>() : this.CreateWindow<PaperClipboardWindow>();
        _window.Command += SendMessage;
        if (_latest != null)
            _window.SetState(_latest);
    }

    protected override void ReceiveMessage(BoundUserInterfaceMessage message)
    {
        base.ReceiveMessage(message);
        if (message is PaperClipboardRenameResult result)
        {
            _swk?.ApplyRenameResult(result);
            _window?.ApplyRenameResult(result);
        }
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);
        if (state is PaperClipboardState clipboard)
        {
            _latest = clipboard;
            _swk?.SetState(clipboard);
            _window?.SetState(clipboard);
        }
    }
}
