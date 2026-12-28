using Content.Client._Arcane.SwkWebUI;
using Robust.Shared.Utility;

namespace Content.Client.Silicons.Laws.Ui;

public sealed partial class SiliconLawMenu
{
    private SwkWebViewHost? _web;
    private bool _cooldown;
    private int _revision;

    internal void TryOpenWebLaws()
    {
        if (!SwkWebUiSupport.IsSwkEnabled())
            return;

        var native = ContentsContainer.GetChild(0);
        native.Visible = false;
        var host = new SwkWebViewHost("silicon_laws");
        _web = host;
        host.OnCloseRequested += Close;
        host.OnFallbackRequested += _ =>
        {
            _web = null;
            host.Orphan();
            native.Visible = true;
        };
        host.OnAction += OnWebAction;
        ContentsContainer.AddChild(host);
    }

    private void OnWebAction(string action, SwkJsonNode payload)
    {
        if (!IsOpen || _web == null || payload.GetInt("revision", -1) != _revision)
            return;
        var index = payload.GetInt("index", -1);
        switch (action)
        {
            case "all":
            case "none":
                OnMassSelectPressed(action == "all");
                break;
            case "toggle" when index >= 0 && index < LawDisplayContainer.ChildCount:
                var control = (LawDisplay) LawDisplayContainer.GetChild(index);
                if (!_selectedLaws.Add(control.Law))
                    _selectedLaws.Remove(control.Law);
                control.SetLawSelectedIndicators(_selectedLaws.Contains(control.Law));
                break;
            case "channel" when _timing.CurTime >= _nextAllowedAnnouncePress &&
                                index >= 0 && index < LawChatChannelOption.ItemCount:
                _selectedChatChannelIdx = index;
                LawChatChannelOption.Select(index);
                break;
            case "announce" when _timing.CurTime >= _nextAllowedAnnouncePress:
                AnnounceLaws();
                break;
            default:
                return;
        }
        WriteWebLaws();
    }

    private void RefreshWebLaws()
    {
        _revision++;
        WriteWebLaws();
    }

    private void SyncWebCooldown()
    {
        if (_web != null && _cooldown != (_timing.CurTime < _nextAllowedAnnouncePress))
            WriteWebLaws();
    }

    private void WriteWebLaws()
    {
        if (_web == null)
            return;

        _cooldown = _timing.CurTime < _nextAllowedAnnouncePress;
        var writer = new SwkJsonWriter().StartObject()
            .Prop("type", "state").Prop("view", "silicon_laws")
            .Property("data").StartObject()
            .Prop("revision", _revision)
            .Prop("cooldown", _cooldown)
            .Prop("channel", _selectedChatChannelIdx)
            .Prop("version", Version.Text)
            .Prop("footer", Loc.GetString("laws-window-footer-left"))
            .Prop("all", Loc.GetString("laws-ui-select-all"))
            .Prop("none", Loc.GetString("laws-ui-select-none"))
            .Prop("announce", Loc.GetString("laws-ui-state-law"))
            .Property("channels").StartArray();
        foreach (var channel in SelectableChatChannels)
            writer.StartObject().Prop("name", channel.ToString()).EndObject();
        foreach (var radio in _selectableRadioChannels)
            writer.StartObject().Prop("name", Loc.GetString(radio.Name)).EndObject();

        writer.EndArray().Property("laws").StartArray();
        foreach (var child in LawDisplayContainer.Children)
        {
            if (child is not LawDisplay display)
                continue;
            var law = display.Law;
            var header = Loc.GetString("laws-ui-law-header", ("id", law.LawIdentifierOverride ?? $"{law.Order}"));
            writer.StartObject();
            WriteLawText(writer, "header", header);
            WriteLawText(writer, "text", Loc.GetString(law.LawString));
            writer.Prop("selected", _selectedLaws.Contains(law)).EndObject();
        }

        _web.SendState(writer.EndArray().EndObject().EndObject().ToString());
    }

    // Only send text and a small set of presentation attributes. Never interpret links or commands.
    private static void WriteLawText(SwkJsonWriter writer, string field, string text)
    {
        writer.Property(field).StartArray();
        foreach (var node in FormattedMessage.FromMarkupPermissive(text))
        {
            if (node.IsPlainText)
            {
                writer.StartObject().Prop("text", node.Value.StringValue).EndObject();
                continue;
            }

            if (node.Name is not ("bold" or "bolditalic" or "italic" or "color" or "mono" or "head" or "bullet" or "scramble"))
                continue;

            writer.StartObject().Prop("tag", node.Name).Prop("closing", node.Closing);
            if (!node.Closing && node.Name == "color")
                writer.Prop("color", node.Value.ColorValue?.ToHex() ?? node.Value.StringValue);
            if (!node.Closing && node.Name == "scramble" &&
                node.Attributes.TryGetValue("length", out var length) &&
                node.Attributes.TryGetValue("rate", out var rate) &&
                node.Attributes.TryGetValue("chars", out var chars))
            {
                writer.Prop("length", Math.Clamp(length.LongValue ?? 0L, 0L, 32L))
                    .Prop("rate", Math.Clamp(rate.LongValue ?? 100L, 100L, 10000L))
                    .Prop("chars", chars.StringValue);
            }
            writer.EndObject();
        }
        writer.EndArray();
    }
}
