using Content.Arcane.Client.Paint;
using Content.Client._Arcane.SwkWebUI;

namespace Content.Arcane.Client.Whiteboard;

public sealed partial class WhiteboardWindow
{
    private SwkWebViewHost? _webTools;

    // Keep the native canvas and its stroke queue intact. Tool changes alone cross the WebView bridge.
    private void MountWebTools()
    {
        if (!SwkWebUiSupport.IsSwkEnabled())
            return;

        var host = new SwkWebViewHost("whiteboard")
        {
            HorizontalExpand = false,
            SetWidth = 278,
        };
        _webTools = host;
        NativeTools.Visible = ModeText.Visible = NativePalette.Visible = Picker.Visible = false;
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
            NativeTools.Visible = ModeText.Visible = NativePalette.Visible = true;
            RefreshDrawingTools();
        };
        EditorBody.AddChild(host);
        UpdateWebTools();
    }

    private void UpdateWebTools()
    {
        if (_webTools == null)
            return;
        var writer = new SwkJsonWriter().StartObject()
            .Prop("type", "state").Prop("view", "whiteboard")
            .Property("data").StartObject()
            .Prop("resolution", ResolutionText.Text).Prop("mode", ModeText.Text)
            .Prop("wipe", WipeHelp.Text).Prop("editable", _editable)
            .Prop("grid", Canvas.ShowGrid).Prop("gridLabel", GridTool.Text)
            .Prop("picker", ColorTool.Pressed).Prop("colorLabel", ColorTool.Text)
            .Prop("tool", (int) _tool)
            .Property("tools").StartArray();
        foreach (var (_, label, _) in _toolButtons)
            writer.StartObject().Prop("label", label.Text).EndObject();
        writer.EndArray().Property("swatches").StartArray();
        foreach (var (key, hex) in Presets)
            writer.StartObject().Prop("label", Loc.GetString("whiteboard-ink-" + key)).Prop("color", hex).EndObject();
        writer.EndArray();
        SwkInkPicker.Write(writer, Picker.Color, Picker.ReferenceColor);
        _webTools.SendState(writer.EndObject().EndObject().ToString());
    }

    private void OnWebTool(string action, SwkJsonNode payload)
    {
        if (!IsOpen || _webTools == null)
            return;

        if (action == "grid")
        {
            GridTool.Pressed = Canvas.ShowGrid = _showGrid = !_showGrid;
            UpdateWebTools();
            return;
        }
        if (!_editable)
            return;

        var index = payload.GetInt("index", -1);
        switch (action)
        {
            case "tool" when index >= 0 && index < _toolButtons.Length:
                SelectTool((Tool) index);
                break;
            case "swatch" when index >= 0 && index < Presets.Length:
                SampleInk(Color.FromHex(Presets[index].Hex));
                break;
            case "picker":
                ColorTool.Pressed = !ColorTool.Pressed;
                RefreshDrawingTools();
                break;
            case "ink" when SwkInkPicker.TryGetColor(payload, out var color):
                Picker.Color = color;
                UpdateWebTools();
                break;
        }
    }
}
