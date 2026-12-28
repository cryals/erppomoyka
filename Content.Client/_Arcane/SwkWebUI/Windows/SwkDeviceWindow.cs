using System.Numerics;

namespace Content.Client._Arcane.SwkWebUI.Windows;

[Virtual]
public class SwkDeviceWindow : SwkWindow
{
    public sealed record Command(string Id, string Text, Action Run, bool Disabled = false, bool Selected = false);
    public sealed record Row(string Label, string Value, params Command[] Commands);
    private readonly Dictionary<string, Action> _actions = new();

    public SwkDeviceWindow() : base("device", new Vector2(510, 420), new Vector2(352, 240))
    {
    }

    public void ShowRows(string title, Row[] rows, string? warning = null, string? note = null,
        bool[]? accelerator = null, int glow = -1, float? progress = null)
    {
        Title = title;
        _actions.Clear();
        var writer = new SwkJsonWriter(1024).StartObject().Prop("type", "state").Prop("view", "device")
            .Property("data").StartObject().Prop("warning", warning).Prop("note", note);
        if (progress is { } fraction)
            writer.Prop("progress", Math.Clamp(fraction, 0f, 1f));
        if (accelerator != null)
        {
            writer.Prop("glow", glow).Property("parts").StartArray();
            foreach (var present in accelerator)
                writer.StartObject().Prop("present", present).EndObject();
            writer.EndArray();
        }

        writer.Property("rows").StartArray();
        foreach (var row in rows)
        {
            writer.StartObject().Prop("label", row.Label).Prop("value", row.Value)
                .Property("commands").StartArray();
            foreach (var command in row.Commands)
            {
                if (!command.Disabled)
                    _actions.Add(command.Id, command.Run);
                writer.StartObject().Prop("id", command.Id).Prop("text", command.Text)
                    .Prop("disabled", command.Disabled).Prop("selected", command.Selected).EndObject();
            }

            writer.EndArray().EndObject();
        }
        PushStateJson(writer.EndArray().EndObject().EndObject().ToString());
    }

    protected override void HandleAction(string action, SwkJsonNode payload)
    {
        if (IsOpen && action == "command" && _actions.TryGetValue(payload.GetString("id"), out var run))
            run();
    }
}
