using Content.Arcane.Shared.Paint;
using Content.Client._Arcane.SwkWebUI;

namespace Content.Arcane.Client.Paint;

public sealed partial class PaintWindow
{
    private SwkWebViewHost? _webTools;
    private string? _signature;
    private Color _reference = Color.Black;

    private void MountWebTools()
    {
        if (!SwkWebUiSupport.IsSwkEnabled())
            return;

        var host = new SwkWebViewHost("paint")
        {
            HorizontalExpand = false,
            SetWidth = 278,
        };
        _webTools = host;
        NativeTools.Visible = false;
        host.OnAction += OnWebTool;
        host.OnCloseRequested += Close;
        host.OnFallbackRequested += _ =>
        {
            if (_webTools != host)
                return;
            _webTools = null;
            host.OnAction -= OnWebTool;
            host.OnCloseRequested -= Close;
            EditorBody.RemoveChild(host);
            NativeTools.Visible = true;
        };
        EditorBody.AddChild(host);
        host.SetPositionInParent(0);
        UpdateWebTools();
    }

    private void UpdateWebTools()
    {
        if (_webTools == null)
            return;
        var writer = new SwkJsonWriter().StartObject()
            .Prop("type", "state").Prop("view", "paint")
            .Property("data").StartObject()
            .Prop("signature", _finished ? _signature : null)
            .Prop("status", StatusLabel.Text).Prop("enabled", HasTool)
            .Prop("tool", (int) SelectedTool).Prop("style", (int) SelectedStyle)
            .Prop("size", BrushSize).Prop("min", SizeSlider.MinValue).Prop("max", SizeSlider.MaxValue)
            .Prop("picker", ColorPicker.Visible)
            .PropColor("color", _swatch.BackgroundColor)
            .Prop("limit", PaintFinishMessage.MaxTitleLength)
            .Property("labels").StartObject();
        foreach (var key in new[] { "tools", "brush", "size", "color", "undo", "finish", "title-placeholder",
                     "finish-button", "finish-confirm" })
            writer.Prop(key, Loc.GetString($"paint-window-{key}"));
        writer.EndObject().Property("tools").StartArray();
        foreach (var (tool, icon, key) in Tools)
        {
            writer.StartObject().Prop("id", (int) tool).Prop("label", Loc.GetString(key))
                .Prop("icon", IconDirectory + icon + ".svg.192dpi.png")
                .Prop("disabled", _toolButtons[tool].Disabled).EndObject();
        }
        writer.EndArray().Property("styles").StartArray();
        foreach (var (style, icon, key) in Styles)
        {
            writer.StartObject().Prop("id", (int) style).Prop("label", Loc.GetString(key))
                .Prop("icon", IconDirectory + icon + ".svg.192dpi.png")
                .Prop("disabled", _styleButtons[style].Disabled).EndObject();
        }
        writer.EndArray();
        SwkInkPicker.Write(writer, PickedColor, _reference);
        _webTools.SendState(writer.EndObject().EndObject().ToString());
    }

    private void OnWebTool(string action, SwkJsonNode payload)
    {
        if (!IsOpen || _webTools == null || _finished || !HasTool)
            return;

        var index = payload.GetInt("index", -1);
        switch (action)
        {
            case "tool" when index >= 0 && index < Tools.Length && !_toolButtons[Tools[index].Tool].Disabled:
                SelectTool(Tools[index].Tool);
                _toolButtons[SelectedTool].Pressed = true;
                break;
            case "style" when index >= 0 && index < Styles.Length && !_styleButtons[Styles[index].Style].Disabled:
                SelectStyle(Styles[index].Style);
                _styleButtons[SelectedStyle].Pressed = true;
                break;
            case "size":
                SizeSlider.Value = Math.Clamp(payload.GetInt("size", BrushSize), SizeSlider.MinValue, SizeSlider.MaxValue);
                break;
            case "ink" when ColorPicker.Visible && SwkInkPicker.TryGetColor(payload, out var color):
                _reference = PickedColor;
                PickedColor = color;
                return;
            case "undo":
                UndoPressed?.Invoke();
                return;
            case "finish":
                if (payload.Get("title")?.StringValue is { } title &&
                    title.Length <= PaintFinishMessage.MaxTitleLength && !System.Linq.Enumerable.Any(title, char.IsControl))
                    FinishPressed?.Invoke(title);
                return;
        }
        UpdateWebTools();
    }
}
