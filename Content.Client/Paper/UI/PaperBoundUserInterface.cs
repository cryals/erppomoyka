using JetBrains.Annotations;
using Robust.Client.UserInterface;
using Content.Shared.Paper;
// Arcane-Start
using Content.Client._Arcane.SwkWebUI;
using Content.Client._Arcane.SwkWebUI.Windows;
// Arcane-End
using static Content.Shared.Paper.PaperComponent;

namespace Content.Client.Paper.UI;

[UsedImplicitly]
[Virtual] // Arcane
public class PaperBoundUserInterface : BoundUserInterface // Arcane-Edit: Owner-local paper window factory
{
    [ViewVariables]
    private PaperWindow? _window;
    private Guid _saveId; // Arcane

    public PaperBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey)
    {
    }

    protected override void Open()
    {
        base.Open();

        // Arcane-Start
        if (SwkWebUiSupport.IsSwkEnabled() && EntMan.TryGetComponent<PaperComponent>(Owner, out var document))
        {
            _swk = this.OpenSwk<SwkPaperWindow>(() => OpenLegacy(true));
            _swk.Title = EntMan.GetComponent<MetaDataComponent>(Owner).EntityName;
            _swk.Limit = document.ContentSize;
            if (EntMan.TryGetComponent<PaperVisualsComponent>(Owner, out var skin))
                _swk.Visuals = skin;
            ConfigureWebPaper(_swk);
            _swk.Saved += InputOnTextEntered;
            if (_latest != null)
                _swk.Populate(_latest);
            if (_editing is { } editing)
                _swk.SetEditing(editing);
            SendMessage(new PaperEditModeQueryMessage());
            return;
        }

        OpenLegacy();
    }

    private PaperBoundUserInterfaceState? _latest;
    private SwkPaperWindow? _swk;
    private bool? _editing;

    protected virtual void ConfigureWebPaper(SwkPaperWindow window)
    {
    }

    private void OpenLegacy(bool fallback = false)
    {
        _swk = null;
        // Arcane-End
        _window = CreatePaperWindow(fallback); // Arcane-Edit: CreatePaperWindow() > fallback-aware creation
        _window.OnSaved += InputOnTextEntered;
        SendMessage(new PaperEditModeQueryMessage()); // Arcane: Ask again after this BUI starts receiving messages.

        if (EntMan.TryGetComponent<PaperComponent>(Owner, out var paper))
        {
            _window.MaxInputLength = paper.ContentSize;
        }
        if (EntMan.TryGetComponent<PaperVisualsComponent>(Owner, out var visuals))
        {
            _window.InitVisuals(Owner, visuals);
        }
        // Arcane-Start
        if (_latest != null)
            _window.Populate(_latest);
        if (_editing is { } editing)
            _window.SetEditing(editing);
        // Arcane-End
    }

    // Arcane-Start
    protected virtual PaperWindow CreatePaperWindow(bool fallback) =>
        fallback ? this.CreateFallbackWindow<PaperWindow>() : this.CreateWindow<PaperWindow>();
    // Arcane-End

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);
        // Arcane-Edit-Start
        _latest = (PaperBoundUserInterfaceState) state;
        _swk?.Populate(_latest);
        _window?.Populate(_latest);
        // Arcane-Edit-End
    }

    private void InputOnTextEntered(string text)
    {
        // Arcane-Edit-Start
        // Retry the same in-flight operation; newer local edits stay in the window until its reply.
        if (_saveId == Guid.Empty)
            _saveId = Guid.NewGuid();
        SendMessage(new PaperInputTextMessage(text, _saveId, _swk?.DraftRevision ?? _window!.DraftRevision));
        // Arcane-Edit-End
    }

    // Arcane-Start
    protected override void ReceiveMessage(BoundUserInterfaceMessage message)
    {
        base.ReceiveMessage(message);
        if (message is PaperEditModeMessage mode)
        {
            _editing = mode.Editing;
            _swk?.SetEditing(mode.Editing);
            _window?.SetEditing(mode.Editing);
        }
        else if (message is PaperSaveResultMessage result && _saveId != Guid.Empty && result.SaveId == _saveId)
        {
            _saveId = Guid.Empty;
            _swk?.ApplySaveResult(result);
            _window?.ApplySaveResult(result.Accepted, result.Revision, result.Conflict);
        }
    }
    // Arcane-End
}
