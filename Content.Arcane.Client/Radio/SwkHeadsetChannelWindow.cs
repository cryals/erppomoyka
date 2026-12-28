using System.Numerics;
using Content.Arcane.Shared.Radio;
using Content.Client._Arcane.SwkWebUI;
using Robust.Shared.Prototypes;

namespace Content.Arcane.Client.Radio;

public sealed class SwkHeadsetChannelWindow : SwkWindow
{
    private readonly HashSet<string> _requested = [];
    private readonly Dictionary<string, int> _frequencies = [];

    public event Action<int, bool>? ChannelMuteToggled;

    public SwkHeadsetChannelWindow() : base("headset_channels", new Vector2(330, 400), new Vector2(330, 260))
    {
        Title = Loc.GetString("headset-channels-window-title");
    }

    public void UpdateState(HeadsetChannelUiUpdateMessage update)
    {
        var prototypes = IoCManager.Resolve<IPrototypeManager>();
        _frequencies.Clear();
        var state = new SwkJsonWriter(1024).StartObject()
            .Prop("type", "state")
            .Prop("view", "headset_channels")
            .Property("data").StartObject()
            .Prop("hint", Loc.GetString("headset-channel-mute-tooltip"))
            .Property("channels").StartArray();
        foreach (var channel in RadioChannelOrder.Sorted(prototypes, update.Channels))
        {
            var frequency = channel.Frequency.Value;
            _frequencies[channel.ID] = frequency;
            if (_requested.Add(channel.ID) && prototypes.TryIndex(channel.Icon, out var icon))
                Host.RequestIcon(channel.ID, icon.Icon);

            state.StartObject()
                .Prop("id", channel.ID)
                .Prop("label", Loc.GetString(channel.Name))
                .Prop("enabled", !update.MutedFrequencies.Contains(frequency))
                .EndObject();
        }

        PushStateJson(state.EndArray().EndObject().EndObject().ToString());
    }

    protected override void HandleAction(string action, SwkJsonNode payload)
    {
        if (IsOpen && action == "mute" && _frequencies.TryGetValue(payload.GetString("id"), out var frequency)
            && payload.Get("muted") is { Kind: SwkJsonKind.Bool } muted)
            ChannelMuteToggled?.Invoke(frequency, muted.BoolValue);
    }
}
