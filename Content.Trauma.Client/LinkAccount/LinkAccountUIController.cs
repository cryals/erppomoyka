// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Client.Info;
using Content.Client.Lobby;
using Content.Client.Lobby.UI;
using Content.Client.Message;
using Content.Client.UserInterface.Systems.EscapeMenu;
using Content.Goobstation.Common.CCVar;
using Content.Trauma.Common.LinkAccount;
using Robust.Client.UserInterface.Controllers;
using Robust.Shared.Configuration;
using Robust.Shared.Timing;
using static Robust.Client.UserInterface.Controls.BaseButton;
using static Robust.Client.UserInterface.Controls.TabContainer;

namespace Content.Trauma.Client.LinkAccount;

public sealed partial class LinkAccountUIController : UIController, IOnSystemChanged<LinkAccountSystem>
{
    [Dependency] private EscapeUIController _escape = default!;
    [Dependency] private IClipboardManager _clipboard = default!;
    [Dependency] private IConfigurationManager _config = default!;
    [Dependency] private LinkAccountManager _linkAccount = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IUriOpener _uriOpener = default!;

    private LinkAccountWindow? _window;
    private PatronPerksWindow? _patronPerksWindow;
    private TimeSpan _disableUntil;

    private Guid _code;
    // Arcane-Start
    private TimeSpan _nextRequest;
    private int _requestsLeft;
    private Uri? _website;
    private bool _openWhenReady;
    // Arcane-End

    public override void Initialize()
    {
        _linkAccount.CodeReceived += OnCode;
        _linkAccount.Updated += OnUpdated;

        LinkBanner.OnLinkBanner += HookFunctions;
        LobbyState.OnCreated += HookFunctionsLobby;
        _escape.OnTogglePatronPerksWindow = () => TogglePatronPerksWindow();
    }

    private void HookFunctions(LinkBanner banner)
    {
        banner.OnToggleWindow = () => ToggleWindow();
    }

    private void HookFunctionsLobby(LobbyState lobby)
    {
        lobby.OnTogglePatronPerksWindow = () => TogglePatronPerksWindow();
    }

    private void OnCode(Guid code)
    {
        // Arcane-Start
        if (_linkAccount.Linked || _window == null || code == Guid.Empty)
            return;
        _nextRequest = _timing.RealTime + TimeSpan.FromSeconds(0.6);
        // Arcane-End
        _code = code;

        if (_window == null)
            return;

        _window.CopyButton.Disabled = false;
        // Arcane-Start
        if (_openWhenReady)
            OpenWebsite();
        // Arcane-End
    }

    private void OnUpdated()
    {
        // Arcane-Start
        if (_window != null)
            UpdateLinkWindow();

        if (_patronPerksWindow is { } perks)
        {
            perks.Close();
            if (_linkAccount.CanViewPatronPerks())
                TogglePatronPerksWindow();
        }
        // Arcane-End

        if (_escape.Window is { } window)
            window.PatronPerksButton.Visible = _linkAccount.CanViewPatronPerks();

        if (UIManager.ActiveScreen is not LobbyGui gui)
            return;

        gui.CharacterPreview.PatronPerks.Visible = _linkAccount.CanViewPatronPerks();
    }

    private void OnLobbyMessageReceived(SharedRMCDisplayLobbyMessageEvent message)
    {
        if (UIManager.ActiveScreen is not LobbyGui gui)
            return;

        var user = FormattedMessage.EscapeText(message.User);
        var msg = FormattedMessage.EscapeText(message.Message);
        gui.LobbyMessageLabel.SetMarkupPermissive($"[font size=20]Lobby message by: {user}\n{msg}[/font]");
    }

    public void ToggleWindow()
    {
        if (_window is { } window)
        {
            window.Close();
            _window = null;
            return;
        }

        _window = new LinkAccountWindow();
        _window.OnClose += () => _window = null;
        // Arcane-Edit-Start
        var websiteUrl = _config.GetCVar(GoobCVars.RMCDiscordAccountLinkingUrl).Trim();
        _website = Uri.TryCreate(websiteUrl, UriKind.Absolute, out var uri) &&
                   (uri.Scheme == "https" || uri.Scheme == "http" && uri.IsLoopback) &&
                   uri.UserInfo.Length == 0 ? uri : null;
        _window.LinkButton.Visible = _website != null;
        _openWhenReady = !_linkAccount.Linked && _website != null;
        UpdateLinkWindow();
        // Arcane-Edit-End

        _window.CopyButton.OnPressed += _ =>
        {
            _clipboard.SetText(_code.ToString());
            _window.CopyButton.Text = Loc.GetString("rmc-ui-link-discord-account-copied");
            _window.CopyButton.Disabled = true;
            _disableUntil = _timing.RealTime.Add(TimeSpan.FromSeconds(3));
        };

        // Arcane-Edit-Start
        if (_window.LinkButton.Visible)
            _window.LinkButton.OnPressed += _ => OpenWebsite();
        // Arcane-Edit-End

        _window.OpenCentered();
    }

    // Arcane-Edit-Start
    private void OpenWebsite()
    {
        _openWhenReady = false;
        if (_website == null)
            return;

        // Only the one-time linking code belongs in the browser fragment.
        _uriOpener.OpenUri(_code == default ? _website : new Uri(_website, $"/link#{_code:D}"));
    }

    private void UpdateLinkWindow()
    {
        if (_window == null)
            return;

        var websiteAvailable = _window.LinkButton.Visible;
        if (_linkAccount.Linked)
            _openWhenReady = false;
        _requestsLeft = 2;
        _code = default;
        _disableUntil = default;
        _window.Label.SetMarkupPermissive(Loc.GetString(_linkAccount.Linked
            ? "rmc-ui-link-discord-account-already-linked"
            : websiteAvailable
                ? "rmc-ui-link-discord-account-text"
                : "rmc-ui-link-discord-account-unavailable"));
        _window.CopyButton.Visible = !_linkAccount.Linked;
        if (!websiteAvailable)
            _window.CopyButton.RemoveStyleClass("OpenRight");
        if (_window.CopyButton.Visible)
            _window.LinkButton.AddStyleClass("OpenLeft");
        else
            _window.LinkButton.RemoveStyleClass("OpenLeft");
        _window.CopyButton.Text = Loc.GetString("rmc-ui-link-discord-account-copy");
        _window.CopyButton.Disabled = true;
    }
    // Arcane-Edit-End

    public void TogglePatronPerksWindow()
    {
        if (_patronPerksWindow is { } window)
        {
            window.Close();
            _patronPerksWindow = null;
            return;
        }

        _patronPerksWindow = new PatronPerksWindow();
        _patronPerksWindow.OnClose += () => _patronPerksWindow = null;

        var tier = _linkAccount.Tier;
        SetTabTitle(_patronPerksWindow.LobbyMessageTab, Loc.GetString("rmc-ui-lobby-message"));
        SetTabVisible(_patronPerksWindow.LobbyMessageTab, tier is { LobbyMessage: true });
        _patronPerksWindow.LobbyMessageSaveButton.OnPressed += OnLobbyMessageSave;

        if (_linkAccount.LobbyMessage?.Message is { } lobbyMessage)
            _patronPerksWindow.LobbyMessage.Text = lobbyMessage;

        SetTabTitle(_patronPerksWindow.ShoutoutTab, Loc.GetString("rmc-ui-shoutout"));
        SetTabVisible(_patronPerksWindow.ShoutoutTab, tier is { RoundEndShoutout: true });
        _patronPerksWindow.NTShoutoutSaveButton.OnPressed += OnNTShoutoutSave;

        if (_linkAccount.RoundEndShoutout?.NT is { } ntShoutout)
            _patronPerksWindow.NTShoutout.Text = ntShoutout;

        SetTabTitle(_patronPerksWindow.GhostColorTab, Loc.GetString("rmc-ui-ghost-color"));
        SetTabVisible(_patronPerksWindow.GhostColorTab, tier is { GhostColor: true });
        _patronPerksWindow.GhostColorSliders.Color = _linkAccount.GhostColor ?? Color.White;
        _patronPerksWindow.GhostColorSliders.OnColorChanged += OnGhostColorChanged;
        _patronPerksWindow.GhostColorClearButton.OnPressed += OnGhostColorClear;
        _patronPerksWindow.GhostColorSaveButton.OnPressed += OnGhostColorSave;

        UpdateExamples();

        for (var i = 0; i < _patronPerksWindow.Tabs.ChildCount; i++)
        {
            var child = _patronPerksWindow.Tabs.GetChild(i);
            if (!child.GetValue(TabVisibleProperty))
                continue;

            _patronPerksWindow.Tabs.CurrentTab = i;
            break;
        }

        _patronPerksWindow.OpenCentered();
    }

    private void OnLobbyMessageSave(ButtonEventArgs args)
    {
        var text = _patronPerksWindow?.LobbyMessage.Text;
        if (text == null)
            return;

        if (text.Length > SharedRMCLobbyMessage.CharacterLimit)
        {
            text = text[..SharedRMCLobbyMessage.CharacterLimit];
            _patronPerksWindow?.LobbyMessage.SetText(text, false);
        }

        _net.ClientSendMessage(new RMCChangeLobbyMessageMsg { Text = text });
    }

    private void OnNTShoutoutSave(ButtonEventArgs args)
    {
        var text = _patronPerksWindow?.NTShoutout.Text;
        if (text == null)
            return;

        if (text.Length > SharedRMCRoundEndShoutouts.CharacterLimit)
        {
            text = text[..SharedRMCRoundEndShoutouts.CharacterLimit];
            _patronPerksWindow?.NTShoutout.SetText(text, false);
        }

        _net.ClientSendMessage(new RMCChangeNTShoutoutMsg { Name = text });
        UpdateExamples();
    }

    private void OnGhostColorChanged(Color color)
    {
        if (_patronPerksWindow is not { IsOpen: true })
            return;

        _patronPerksWindow.GhostColorSaveButton.Disabled = false;
    }

    private void OnGhostColorClear(ButtonEventArgs args)
    {
        if (_patronPerksWindow is not { IsOpen: true })
            return;

        _patronPerksWindow.GhostColorSliders.Color = Color.White;
        _net.ClientSendMessage(new RMCClearGhostColorMsg());
    }

    private void OnGhostColorSave(ButtonEventArgs args)
    {
        if (_patronPerksWindow is not { IsOpen: true })
            return;

        _net.ClientSendMessage(new RMCChangeGhostColorMsg { Color = _patronPerksWindow.GhostColorSliders.Color });
    }

    private void UpdateExamples()
    {
        if (_patronPerksWindow == null)
            return;

        var nt = _patronPerksWindow.NTShoutout.Text.Trim();
        _patronPerksWindow.NTShoutoutExample.SetMarkupPermissive(string.IsNullOrWhiteSpace(nt)
            ? " "
            : $"{Loc.GetString("rmc-ui-shoutout-example")} {Loc.GetString("rmc-ui-shoutout-nt", ("name", nt))}");
    }

    public void OnSystemLoaded(LinkAccountSystem system)
    {
        system.LobbyMessageReceived += OnLobbyMessageReceived;
    }

    public void OnSystemUnloaded(LinkAccountSystem system)
    {
        system.LobbyMessageReceived -= OnLobbyMessageReceived;
        // Arcane-Start
        _window?.Close();
        _patronPerksWindow?.Close();
        // Arcane-End
    }

    public override void FrameUpdate(FrameEventArgs args)
    {
        if (_window == null)
            return;

        var time = _timing.RealTime;
        // Arcane-Start
        // Reopening during the server cooldown must not leave the copy button disabled forever.
        if (!_linkAccount.Linked && _code == default && _requestsLeft > 0 && time >= _nextRequest)
        {
            _requestsLeft--;
            _nextRequest = time + TimeSpan.FromSeconds(3);
            _net.ClientSendMessage(new LinkAccountRequestMsg());
        }
        // Arcane-End

        if (_disableUntil != default && time > _disableUntil)
        {
            _disableUntil = default;
            _window.CopyButton.Text = Loc.GetString("rmc-ui-link-discord-account-copy");
            _window.CopyButton.Disabled = false;
        }
    }
}
