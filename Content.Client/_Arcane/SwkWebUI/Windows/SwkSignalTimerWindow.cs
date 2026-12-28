using System.Globalization;
using System.Numerics;
using Content.Client.MachineLinking.UI;
using Content.Shared.MachineLinking;
using Robust.Shared.Timing;

namespace Content.Client._Arcane.SwkWebUI.Windows;

public sealed partial class SwkSignalTimerWindow : SwkWindow
{
    [Dependency] private IGameTiming _timing = default!;

    private SignalTimerBoundUserInterfaceState? _state;
    private TimeSpan _delay;
    private long _remaining;
    private bool _running;
    private int _revision;

    public event Action<string>? OnCurrentTextChanged;
    public event Action<TimeSpan>? OnCurrentDelayChanged;
    public event Action? OnStartTimer;

    public SwkSignalTimerWindow() : base("signal_timer", new Vector2(410, 290), new Vector2(330, 220))
    {
        IoCManager.InjectDependencies(this);
        Title = Loc.GetString("signal-timer-menu-title");
    }

    public void SetState(SignalTimerBoundUserInterfaceState state)
    {
        _state = state;
        _delay = state.CurrentDelay < TimeSpan.Zero ? TimeSpan.Zero : state.CurrentDelay;
        Refresh(true);
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        if (_running)
            Refresh(false);
    }

    private void Refresh(bool force)
    {
        if (_state is not { } state)
            return;

        var remaining = state.TimerStarted
            ? Math.Max(0, (long) Math.Ceiling((state.TriggerTime - _timing.CurTime).TotalSeconds))
            : 0;
        if (!force && remaining == _remaining)
            return;

        _remaining = remaining;
        _running = remaining > 0;
        var seconds = (decimal) (_delay.Ticks % TimeSpan.TicksPerMinute) / TimeSpan.TicksPerSecond;
        var json = new SwkJsonWriter(512).StartObject()
            .Prop("type", "state")
            .Prop("view", "signal_timer")
            .Property("data").StartObject()
            .Prop("text", state.CurrentText)
            .Prop("showText", state.ShowText)
            .Prop("editable", state.HasAccess)
            .Prop("running", _running)
            .Prop("remaining", remaining)
            .Prop("revision", _revision)
            .Prop("minutes", (_delay.Ticks / TimeSpan.TicksPerMinute).ToString("00", CultureInfo.InvariantCulture))
            .Prop("seconds", seconds.ToString("00.#######", CultureInfo.InvariantCulture))
            .Prop("minuteHint", Loc.GetString("arcane-signal-timer-minutes"))
            .Prop("secondHint", Loc.GetString("arcane-signal-timer-seconds"))
            .Prop("label", Loc.GetString("signal-timer-menu-label"))
            .Prop("delay", Loc.GetString("signal-timer-menu-delay"))
            .Prop("toggle", Loc.GetString(_running ? "arcane-signal-timer-stop" : "signal-timer-menu-start"))
            .EndObject().EndObject();
        PushStateJson(json.ToString());
    }

    protected override void HandleAction(string action, SwkJsonNode payload)
    {
        if (!IsOpen || _state is not { HasAccess: true } state)
            return;

        if (action == "text" && state.ShowText && payload.Get("value")?.StringValue is { Length: <= 5 } text)
            OnCurrentTextChanged?.Invoke(text);

        if ((action == "delay" || action == "toggle" && !_running) &&
            payload.Get("minutes")?.StringValue is { } minutes &&
            payload.Get("seconds")?.StringValue is { } seconds)
        {
            var delay = SignalTimerWindow.ParseDelay(minutes, seconds, _delay);
            if (delay != _delay)
            {
                _delay = delay;
                OnCurrentDelayChanged?.Invoke(delay);
            }

            _revision++;
            Refresh(true);
        }

        if (action == "toggle")
            OnStartTimer?.Invoke();
    }
}
