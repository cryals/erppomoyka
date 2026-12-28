using Content.Client.Eui;
using Content.Shared.Eui;
using Content.Shared.Fax;
using JetBrains.Annotations;
// Arcane-Start
using Content.Client._Arcane.SwkWebUI;
using Content.Client._Arcane.SwkWebUI.Windows;
// Arcane-End

namespace Content.Client.Fax.AdminUI;

[UsedImplicitly]
public sealed class AdminFaxEui : BaseEui
{
    // Arcane-Edit-Start
    private AdminFaxWindow? _window;
    private SwkAdminFaxWindow? _swk;
    private AdminFaxEuiState? _latest;

    private void RequestClose() => SendMessage(new AdminFaxEuiMsg.Close());
    // Arcane-Edit-End

    private void OpenLegacy() // Arcane-Edit: constructor > lazy legacy creation
    {
        _window = new AdminFaxWindow();
        _window.OnClose += RequestClose; // Arcane-Edit: anonymous close > detachable handler
        _window.OnFollowFax += entity => SendMessage(new AdminFaxEuiMsg.Follow(entity));
        _window.OnMessageSend += args => SendMessage(new AdminFaxEuiMsg.Send(args.entity, args.title,
                    args.stampedBy, args.message, args.stampSprite, args.stampColor, args.locked));
        // Arcane-Start
        _window.OpenCentered();
        if (_latest != null)
            _window.PopulateFaxes(_latest.Entries);
        // Arcane-End
    }

    public override void Opened()
    {
        // Arcane-Edit-Start
        if (!SwkWebUiSupport.IsSwkEnabled())
        {
            OpenLegacy();
            return;
        }

        _swk = new SwkAdminFaxWindow();
        _swk.OnClose += RequestClose;
        _swk.Command += SendMessage;
        _swk.OnFallbackToLegacy += Fallback;
        _swk.OpenCentered();
        if (_latest != null)
            _swk.SetFaxes(_latest);
    }

    private void Fallback()
    {
        if (_swk?.IsOpen != true)
            return;

        CloseWeb();
        OpenLegacy();
    }

    private void CloseWeb()
    {
        if (_swk == null)
            return;

        _swk.OnClose -= RequestClose;
        _swk.Command -= SendMessage;
        _swk.OnFallbackToLegacy -= Fallback;
        _swk.Close();
        _swk = null;
        // Arcane-Edit-End
    }

    public override void Closed()
    {
        // Arcane-Start
        CloseWeb();
        _latest = null;
        if (_window == null)
            return;
        _window.OnClose -= RequestClose;
        // Arcane-End
        _window.Close();
    }

    public override void HandleState(EuiStateBase state)
    {
        if (state is not AdminFaxEuiState cast)
            return;
        // Arcane-Edit-Start
        _latest = cast;
        _swk?.SetFaxes(cast);
        _window?.PopulateFaxes(cast.Entries);
        // Arcane-Edit-End
    }
}
