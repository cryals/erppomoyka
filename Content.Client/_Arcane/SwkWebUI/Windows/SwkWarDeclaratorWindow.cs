using System.Numerics;
using Content.Shared.NukeOps;
using Robust.Shared.Timing;

namespace Content.Client._Arcane.SwkWebUI.Windows;

public sealed class SwkWarDeclaratorWindow : SwkWindow
{
    private readonly IGameTiming _timing = IoCManager.Resolve<IGameTiming>();
    private WarDeclaratorBoundUserInterfaceState? _state;
    private int _seconds;
    public event Action<string>? OnActivated;

    public SwkWarDeclaratorWindow() : base("war", new Vector2(480, 360), new Vector2(340, 230))
    {
        Title = Loc.GetString("war-declarator-ui-header");
    }

    public void Update(WarDeclaratorBoundUserInterfaceState? state)
    {
        _state = state;
        Refresh(true);
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        if (_seconds > 0)
            Refresh(false);
    }

    private void Refresh(bool force)
    {
        var status = _state?.Status;
        var end = status switch
        {
            WarConditionStatus.WarReady => _state!.ShuttleDisabledTime,
            WarConditionStatus.YesWar => _state!.EndTime,
            _ => TimeSpan.Zero,
        };
        var seconds = Math.Max(0, (int) Math.Ceiling((end - _timing.CurTime).TotalSeconds));
        if (!force && _seconds == seconds)
            return;
        _seconds = seconds;
        if (seconds == 0 && status == WarConditionStatus.YesWar)
            status = WarConditionStatus.NoWarTimeout;

        var declared = status == WarConditionStatus.WarReady;
        var possible = status == WarConditionStatus.YesWar;
        var detail = seconds > 0
            ? Loc.GetString("war-declarator-boost-timer", ("time", TimeSpan.FromSeconds(seconds).ToString(@"mm\:ss")))
            : status switch
            {
                WarConditionStatus.NoWarSmallCrew => Loc.GetString("war-declarator-conditions-small-crew"),
                WarConditionStatus.NoWarShuttleDeparted => Loc.GetString("war-declarator-conditions-left-outpost"),
                WarConditionStatus.NoWarTimeout => Loc.GetString("war-declarator-conditions-time-out"),
                WarConditionStatus.WarReady => Loc.GetString("war-declarator-conditions-ready"),
                _ => Loc.GetString("war-declarator-conditions-unknown"),
            };
        var writer = new SwkJsonWriter().StartObject().Prop("type", "state").Prop("view", "war")
            .Property("data").StartObject()
            .Prop("declared", declared).Prop("possible", possible)
            .Prop("placeholder", Loc.GetString("war-declarator-message-placeholder"))
            .Prop("button", Loc.GetString(possible ? "war-declarator-ui-war-button" : "war-declarator-ui-try-war-button"))
            .Prop("status", Loc.GetString(declared ? "war-declarator-boost-declared" :
                possible ? "war-declarator-boost-possible" : "war-declarator-boost-impossible"))
            .Prop("detail", detail);
        PushStateJson(writer.EndObject().EndObject().ToString());
    }

    protected override void HandleAction(string action, SwkJsonNode payload)
    {
        if (IsOpen && action == "declare" && _state?.Status != WarConditionStatus.WarReady &&
            payload.Get("message")?.StringValue is { } message)
            OnActivated?.Invoke(message);
    }
}
