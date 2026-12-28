using System.IO;
using Content.Shared.Fax;
using JetBrains.Annotations;
using Robust.Client.UserInterface;
// Arcane-Start
using Content.Client._Arcane.SwkWebUI;
using Content.Client._Arcane.SwkWebUI.Windows;
// Arcane-End

namespace Content.Client.Fax.UI;

[UsedImplicitly]
public sealed partial class FaxBoundUi : BoundUserInterface
{
    [Dependency] private IFileDialogManager _fileDialogManager = default!;

    [ViewVariables]
    private FaxWindow? _window;

    private bool _dialogIsOpen = false;

    public FaxBoundUi(EntityUid owner, Enum uiKey) : base(owner, uiKey)
    {
    }

    protected override void Open()
    {
        base.Open();

        // Arcane-Start
        if (SwkWebUiSupport.IsSwkEnabled())
        {
            _swk = this.OpenSwk<SwkFaxWindow>(() => OpenLegacy(true));
            _swk.File += OnFileButtonPressed;
            _swk.Send += OnSendButtonPressed;
            _swk.Copy += OnCopyButtonPressed;
            _swk.Refresh += OnRefreshButtonPressed;
            _swk.SelectPeer += OnPeerSelected;
            if (_latest != null)
                _swk.UpdateFax(_latest);
            return;
        }

        OpenLegacy();
    }

    private SwkFaxWindow? _swk;
    private FaxUiState? _latest;

    private void OpenLegacy(bool fallback = false)
    {
        _swk = null;
        // Arcane-End
        _window = fallback ? this.CreateFallbackWindow<FaxWindow>() : this.CreateWindow<FaxWindow>(); // Arcane-Edit: CreateWindow > fallback-aware creation
        _window.FileButtonPressed += OnFileButtonPressed;
        _window.CopyButtonPressed += OnCopyButtonPressed;
        _window.SendButtonPressed += OnSendButtonPressed;
        _window.RefreshButtonPressed += OnRefreshButtonPressed;
        _window.PeerSelected += OnPeerSelected;
        // Arcane-Start
        if (_latest != null)
            _window.UpdateState(_latest);
        // Arcane-End
    }

    private async void OnFileButtonPressed()
    {
        if (_dialogIsOpen)
            return;

        _dialogIsOpen = true;
        var filters = new FileDialogFilters(new FileDialogFilters.Group("txt"));
        await using var file = await _fileDialogManager.OpenFile(filters, FileAccess.Read);
        _dialogIsOpen = false;

        if (file == null || !HasOpenWindow()) // Arcane-Edit: native window only > active window
        {
            return;
        }

        using var reader = new StreamReader(file);

        var firstLine = await reader.ReadLineAsync();
        string? label = null;
        var content = await reader.ReadToEndAsync();

        if (firstLine is { })
        {
            if (firstLine.StartsWith('#'))
            {
                label = firstLine[1..].Trim();
            }
            else
            {
                content = firstLine + "\n" + content;
            }
        }

        // Arcane-Start
        if (!HasOpenWindow())
            return;
        // Arcane-End
        SendMessage(new FaxFileMessage(
            label?[..Math.Min(label.Length, FaxFileMessageValidation.MaxLabelSize)],
            content[..Math.Min(content.Length, FaxFileMessageValidation.MaxContentSize)],
            _swk?.OfficePaper ?? _window!.OfficePaper)); // Arcane-Edit: _window.OfficePaper > active window paper stock
    }

    private bool HasOpenWindow() => _swk?.IsOpen == true || _window?.IsOpen == true; // Arcane

    private void OnSendButtonPressed()
    {
        SendMessage(new FaxSendMessage());
    }

    private void OnCopyButtonPressed()
    {
        SendMessage(new FaxCopyMessage());
    }

    private void OnRefreshButtonPressed()
    {
        SendMessage(new FaxRefreshMessage());
    }

    private void OnPeerSelected(string address)
    {
        SendMessage(new FaxDestinationMessage(address));
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);

        if (state is not FaxUiState cast) // Arcane-Edit: native window guard > state guard
            return;

        // Arcane-Edit-Start
        _latest = cast;
        _swk?.UpdateFax(cast);
        _window?.UpdateState(cast);
        // Arcane-Edit-End
    }
}
