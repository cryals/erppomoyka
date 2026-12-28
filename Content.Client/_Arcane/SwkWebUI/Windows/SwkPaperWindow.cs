using System.Numerics;
using Content.Client.Paper.UI;
using Robust.Shared.Utility;
using static Content.Shared.Paper.PaperComponent;

namespace Content.Client._Arcane.SwkWebUI.Windows;

public sealed class SwkPaperWindow : SwkWindow
{
    private readonly List<Action<string, string>> _fields = [];
    private PaperBoundUserInterfaceState? _state;
    private bool? _editing;
    private string? _pending;
    private string? _error;
    private int _ack;
    private uint _acceptedRevision;

    public event Action<string>? Saved;
    public uint DraftRevision { get; private set; }
    public int Limit { get; set; }
    public PaperVisualsComponent? Visuals { get; set; }
    public Func<string, FormattedMessage>? Format { get; set; }
    public Func<MarkupNode, Action<string, string>?>? Field { get; set; }

    public SwkPaperWindow() : base("paper", new Vector2(510, 660), new Vector2(340, 255))
    {
    }

    public void SetEditing(bool editing)
    {
        _editing = editing;
        Publish();
    }

    public void Populate(PaperBoundUserInterfaceState state)
    {
        _state = state;
        Publish();
    }

    public void ApplySaveResult(PaperSaveResultMessage result)
    {
        if (_pending == null)
            return;
        _pending = null;
        _error = null;
        if (result.Accepted)
        {
            _ack++;
            _acceptedRevision = result.Revision;
            _editing = false;
        }
        else
            _error = Loc.GetString(result.Conflict ? "paper-ui-save-conflict" : "paper-ui-save-failed");
        Publish();
    }

    private void Publish()
    {
        if (_state is not { } state)
            return;
        var writer = new SwkJsonWriter().StartObject()
            .Prop("type", "state").Prop("view", "paper")
            .Property("data").StartObject()
            .Prop("text", state.Text).Prop("revision", state.ContentRevision)
            .Prop("editing", _editing ?? state.Mode == PaperAction.Write)
            .Prop("limit", Limit).Prop("ack", _ack).Prop("accepted", _acceptedRevision)
            .Prop("pending", _pending != null).Prop("error", _error)
            .Prop("save", Loc.GetString("paper-field-save"))
            .Prop("cancel", Loc.GetString("paper-field-cancel"))
            .Prop("sign", Loc.GetString("paper-field-sign"))
            .Prop("fill", Loc.GetString("paper-field-fill"))
            .Prop("help", Format != null ? Loc.GetString("paper-field-help") : null)
            .Prop("conflict", Loc.GetString("paper-ui-save-conflict"))
            .Prop("saving", Loc.GetString("paper-ui-save-pending"))
            .Prop("blank", Loc.GetString("paper-ui-blank-page-message"))
            .Prop("background", Visuals?.BackgroundImagePath ?? "/Textures/Interface/Paper/paper_background_default.svg.96dpi.png")
            .Prop("tile", Visuals?.BackgroundImageTile == true)
            .Prop("content", Visuals?.ContentImagePath)
            .Prop("lines", Visuals?.ContentImageNumLines ?? 1)
            .Prop("header", Visuals?.HeaderImagePath)
            .Prop("footer", Visuals?.FooterImagePath?.ToString());
        if (Visuals != null)
            writer.PropColor("tint", Visuals.BackgroundModulate);
        if (Visuals?.DefaultTextColor is { } ink)
            writer.PropColor("ink", ink);

        writer.Property("nodes").StartArray();
        _fields.Clear();
        var text = Format?.Invoke(state.Text) ?? FormattedMessage.FromMarkupPermissive(state.Text);
        SwkDocumentMarkup.Write(writer, text, Field, _fields);
        writer.EndArray().Property("stamps").StartArray();
        var loc = IoCManager.Resolve<ILocalizationManager>();
        foreach (var stamp in state.StampedBy)
        {
            writer.StartObject()
                .Prop("name", loc.TryGetString(stamp.StampedName, out var name) ? name : stamp.StampedName)
                .PropColor("color", stamp.StampedColor)
                .Prop("image", stamp.StampLargeIcon is { } icon ? "/Textures/" + icon : null)
                .EndObject();
        }
        PushStateJson(writer.EndArray().EndObject().EndObject().ToString());
    }

    protected override void HandleAction(string action, SwkJsonNode payload)
    {
        if (!IsOpen || _state is not { } state)
            return;

        if (action == "save" && _pending != null)
        {
            Saved?.Invoke(_pending);
            return;
        }

        if (payload.GetUInt("revision", uint.MaxValue) != state.ContentRevision ||
            payload.Get("value")?.StringValue is not { } value || value.Length > Limit)
            return;

        if (action == "save" && (_editing ?? state.Mode == PaperAction.Write))
        {
            DraftRevision = state.ContentRevision;
            _pending = value;
            _error = null;
            Publish();
            Saved?.Invoke(value);
        }
        else if (action == "field" && payload.GetInt("field", -1) is var index && index >= 0 && index < _fields.Count)
            _fields[index](value, state.Text);
    }
}
