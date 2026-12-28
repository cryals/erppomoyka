using System.Numerics;
using Content.Shared.Anomaly;
using Robust.Shared.Maths;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client._Arcane.SwkWebUI.Windows;

public sealed class SwkAnomalyScannerWindow : SwkWindow
{
    private readonly IGameTiming _timing = IoCManager.Resolve<IGameTiming>();
    private AnomalyScannerUserInterfaceState? _state;
    private int _seconds;

    public SwkAnomalyScannerWindow() : base("anomaly_scanner", new Vector2(418, 390), new Vector2(330, 210))
    {
        Title = Loc.GetString("anomaly-scanner-ui-title");
    }

    public void Refresh(AnomalyScannerUserInterfaceState state)
    {
        _state = state;
        Push(true);
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        if (_state?.NextPulseTime != null)
            Push(false);
    }

    private void Push(bool force)
    {
        if (_state == null)
            return;

        var seconds = _state.NextPulseTime is { } pulse
            ? Math.Max(0, (int) (pulse - _timing.CurTime).TotalSeconds)
            : -1;
        if (!force && _seconds == seconds)
            return;
        _seconds = seconds;

        var message = new FormattedMessage(_state.Message);
        if (seconds >= 0)
        {
            message.PushNewline();
            message.PushNewline();
            var timer = $"{seconds / 60:00}:{seconds % 60:00}";
            message.AddMarkupOrThrow(Loc.GetString("anomaly-scanner-pulse-timer", ("time", timer)));
        }

        var writer = new SwkJsonWriter().StartObject()
            .Prop("type", "state").Prop("view", "anomaly_scanner").Property("data").StartObject()
            .Property("parts").StartArray();
        var colors = new Stack<Color>();
        var bold = 0;
        foreach (var node in message.Nodes)
        {
            if (node.Name == "color")
            {
                if (node.Closing)
                    colors.TryPop(out _);
                else if (node.Value.ColorValue is { } color)
                    colors.Push(color);
            }
            else if (node.Name == "bold")
                bold = Math.Max(0, bold + (node.Closing ? -1 : 1));
            else if (node.IsPlainText)
            {
                writer.StartObject().Prop("text", node.Value.StringValue).Prop("bold", bold > 0);
                if (colors.TryPeek(out var current))
                    writer.PropColor("color", current);
                writer.EndObject();
            }
        }
        PushStateJson(writer.EndArray().EndObject().EndObject().ToString());
    }

    protected override void HandleAction(string action, SwkJsonNode payload)
    {
    }
}
