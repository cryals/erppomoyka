using System.Linq;
using Content.Client._Arcane.SwkWebUI;

namespace Content.Client.UserInterface.Controls;

public sealed partial class SimpleRadialMenu
{
    private SwkWebViewHost? _web;
    private readonly Dictionary<int, RadialMenuActionOptionBase> _actions = [];
    private RadialMenuOptionBase[] _options = [];
    private SimpleRadialMenuSettings? _settings;
    private int _revision;
    private bool _failed;

    private bool TrySetWebButtons(IEnumerable<RadialMenuOptionBase> models, SimpleRadialMenuSettings? settings)
    {
        if (_failed || !SwkWebUiSupport.IsSwkEnabled())
        {
            _web = null;
            _actions.Clear();
            _options = [];
            return false;
        }

        _options = models.ToArray();
        _settings = settings;
        if (_web == null)
        {
            ClearExistingChildrenRadialButtons();
            ContextualButton.Visible = false;
            MenuOuterAreaButton.Visible = false;
            var host = new SwkWebViewHost("radial");
            _web = host;
            host.OnCloseRequested += () =>
            {
                if (_web == host && IsOpen)
                    Close();
            };
            host.OnFallbackRequested += _ =>
            {
                if (_web != host || !IsOpen)
                    return;

                _failed = true;
                _web = null;
                _actions.Clear();
                SetNativeButtons(_options, _settings);
            };
            host.OnAction += (action, payload) =>
            {
                if (_web != host || !IsOpen || action != "select" ||
                    payload.GetInt("revision", -1) != _revision ||
                    !_actions.TryGetValue(payload.GetInt("id", -1), out var option))
                    return;

                option.OnPressed();
                if (CloseOnPressed && IsOpen)
                    Close();
            };
            AddChild(host);
        }

        _revision++;
        _actions.Clear();
        var writer = new SwkJsonWriter(1024).StartObject()
            .Prop("type", "state")
            .Prop("view", "radial")
            .Property("data").StartObject()
            .Prop("revision", _revision)
            .Prop("sectors", settings?.UseSectors ?? true)
            .Prop("borders", settings?.DisplayBorders ?? true)
            .Prop("background", settings?.NoBackground != true)
            .Prop("radius", settings?.DefaultContainerRadius ?? 100);
        var index = 0;
        WriteLayer(writer, _web, _options, ref index);
        _web.SendState(writer.EndObject().EndObject().ToString());
        return true;
    }

    private void WriteLayer(SwkJsonWriter writer, SwkWebViewHost host,
        IEnumerable<RadialMenuOptionBase> options, ref int index)
    {
        writer.Property("options").StartArray();
        foreach (var option in SortOptions(options))
        {
            var id = index++;
            var key = $"radial-{_revision}-{id}";
            writer.StartObject()
                .Prop("id", id)
                .Prop("text", option.ToolTip)
                .Prop("color", option.Color.ToHex())
                .Prop("fill", option.BackgroundColor?.ToHex())
                .Prop("hover", option.HoverBackgroundColor?.ToHex())
                .Prop("border", option.BorderColor?.ToHex())
                .Prop("hoverBorder", option.HoverBorderColor?.ToHex());

            switch (option.IconSpecifier)
            {
                case RadialMenuTextureIconSpecifier texture:
                    host.RequestIcon(key, texture.Sprite);
                    writer.Prop("sprite", key);
                    break;
                case RadialMenuEntityIconSpecifier entity:
                    host.RequestEntitySprite(key, entity.Entity);
                    writer.Prop("sprite", key);
                    break;
                case RadialMenuEntityPrototypeIconSpecifier prototype:
                    host.RequestPrototypeSprite(prototype.ProtoId.Id);
                    writer.Prop("prototype", prototype.ProtoId.Id);
                    break;
            }

            if (option is RadialMenuNestedLayerOption nested)
            {
                writer.Prop("radius", nested.ContainerRadius ?? 100);
                WriteLayer(writer, host, nested.Nested, ref index);
            }
            else if (option is RadialMenuActionOptionBase action)
            {
                _actions.Add(id, action);
            }
            writer.EndObject();
        }
        writer.EndArray();
    }
}
