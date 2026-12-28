using System.Numerics;
using Content.Shared.Radio.Components;
using Robust.Shared.Prototypes;

namespace Content.Client._Arcane.SwkWebUI.Windows;

public sealed partial class SwkIntercomWindow : SwkWindow
{
    [Dependency] private IPrototypeManager _prototypes = default!;
    private readonly HashSet<string> _channels = [];

    public event Action<bool>? OnMic;
    public event Action<bool>? OnSpeaker;
    public event Action<string>? OnChannel;

    public SwkIntercomWindow() : base("intercom", new Vector2(360, 250), new Vector2(310, 210))
    {
        IoCManager.InjectDependencies(this);
        Title = Loc.GetString("intercom-menu-title");
    }

    public void SetState(IntercomComponent component)
    {
        var w = new SwkJsonWriter(512).StartObject()
            .Prop("type", "state")
            .Prop("view", "intercom")
            .Property("data").StartObject()
            .Prop("label", Loc.GetString("intercom-channel-label"))
            .Prop("micText", Loc.GetString("intercom-button-text-mic"))
            .Prop("speakerText", Loc.GetString("intercom-button-text-speaker"))
            .Prop("none", Loc.GetString("intercom-options-none"))
            .Prop("footer", Loc.GetString("intercom-flavor-text-left"))
            .Prop("mic", component.MicrophoneEnabled)
            .Prop("speaker", component.SpeakerEnabled)
            .Prop("current", component.CurrentChannel?.Id)
            .Property("channels").StartArray();

        _channels.Clear();
        foreach (var channel in component.SupportedChannels)
        {
            if (_prototypes.Resolve(channel, out var proto) && _channels.Add(channel.Id))
                w.StartObject().Prop("id", channel.Id).Prop("name", Loc.GetString(proto.Name)).EndObject();
        }

        PushStateJson(w.EndArray().EndObject().EndObject().ToString());
    }

    protected override void HandleAction(string action, SwkJsonNode payload)
    {
        if (!IsOpen || _channels.Count == 0)
            return;

        if (action == "channel" && payload.Get("id")?.StringValue is { } id && _channels.Contains(id))
            OnChannel?.Invoke(id);

        if (payload.Get("enabled") is not { Kind: SwkJsonKind.Bool } enabled)
            return;

        if (action == "mic")
            OnMic?.Invoke(enabled.BoolValue);
        else if (action == "speaker")
            OnSpeaker?.Invoke(enabled.BoolValue);
    }
}
