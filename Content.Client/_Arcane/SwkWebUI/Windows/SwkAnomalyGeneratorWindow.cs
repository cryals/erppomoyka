using System.Numerics;
using Content.Shared.Anomaly;
using Robust.Shared.Timing;

namespace Content.Client._Arcane.SwkWebUI.Windows;

public sealed partial class SwkAnomalyGeneratorWindow : SwkWindow
{
    [Dependency] private IGameTiming _timing = default!;

    private AnomalyGeneratorUserInterfaceState? _state;
    private int _seconds;
    public event Action? Generate;

    public SwkAnomalyGeneratorWindow() : base("anomaly_generator", new Vector2(450, 286), new Vector2(370, 256))
    {
        IoCManager.InjectDependencies(this);
        Title = Loc.GetString("anomaly-generator-ui-title");
    }

    public void SetEntity(EntityUid owner) => Host.RequestEntitySprite("generator", owner);

    public void UpdateState(AnomalyGeneratorUserInterfaceState state)
    {
        _state = state;
        Refresh(true);
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        Refresh(false);
    }

    private bool Ready => _state is { FuelCost: > 0 } state && state.FuelAmount >= state.FuelCost &&
                          _timing.CurTime > state.CooldownEndTime;

    private void Refresh(bool force)
    {
        if (_state is not { } state)
            return;

        var remaining = state.CooldownEndTime - _timing.CurTime;
        var seconds = remaining < TimeSpan.Zero ? -1 : (int) remaining.TotalSeconds;
        if (!force && _seconds == seconds)
            return;

        _seconds = seconds;
        var cost = Math.Max(1, state.FuelCost);
        var cooldown = seconds < 0
            ? Loc.GetString("anomaly-generator-no-cooldown")
            : Loc.GetString("anomaly-generator-cooldown", ("time", $"{remaining.Minutes:0}:{remaining.Seconds:00}"));

        PushStateJson(new SwkJsonWriter().StartObject()
            .Prop("type", "state")
            .Prop("view", "anomaly_generator")
            .Property("data").StartObject()
            .Prop("fuel", Loc.GetString("anomaly-generator-fuel-display"))
            .Prop("progress", Math.Clamp((float) state.FuelAmount / cost, 0f, 1f))
            .Prop("charges", Loc.GetString("anomaly-generator-charges", ("charges", state.FuelAmount / cost)))
            .Prop("cooldown", cooldown)
            .Prop("ready", Ready)
            .Prop("status", Loc.GetString(Ready ? "anomaly-generator-yes-fire" : "anomaly-generator-no-fire"))
            .Prop("generate", Loc.GetString("anomaly-generator-generate"))
            .Prop("left", Loc.GetString("anomaly-generator-flavor-left"))
            .Prop("right", Loc.GetString("anomaly-generator-flavor-right"))
            .EndObject().EndObject().ToString());
    }

    protected override void HandleAction(string action, SwkJsonNode payload)
    {
        if (IsOpen && action == "generate" && Ready)
            Generate?.Invoke();
    }
}
