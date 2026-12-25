using System.Numerics;
using Content.Shared.Disposal.Components;
using Robust.Shared.Timing;

namespace Content.Client._Arcane.SwkWebUI.Windows;

public sealed partial class SwkDisposalUnitWindow : SwkWindow
{
    [Dependency] private IGameTiming _timing = default!;

    private bool _powered;
    private bool _engaged;
    private string _stateText = string.Empty;
    private string _stateKind = "ready";
    private TimeSpan _fullPressure;
    private float _pressurePerSecond = 0.05f;
    private bool _routingVisible;
    private bool _routingAccessible;
    private float _lastSentPressure = -1f;
    private float _pollAccum;

    public event Action<DisposalUnitUiButton>? OnTogglePower;
    public event Action<DisposalUnitUiButton>? OnEject;
    public event Action<DisposalUnitUiButton>? OnEngage;
    public event Action? OnChangeRouting;

    public SwkDisposalUnitWindow() : base("disposal_unit", new Vector2(440, 270), new Vector2(390, 250))
    {
        IoCManager.InjectDependencies(this);
        Title = Loc.GetString("ui-disposal-unit-title");
    }

    public void Populate(
        string title,
        bool powered,
        bool engaged,
        DisposalsPressureState disposalState,
        TimeSpan fullPressure,
        float pressurePerSecond)
    {
        Title = title;
        _powered = powered;
        _engaged = engaged;
        _stateText = powered
            ? Loc.GetString($"disposal-unit-state-{disposalState}")
            : Loc.GetString("disposal-unit-state-unpowered");
        _stateKind = !powered
            ? "off"
            : disposalState == DisposalsPressureState.Ready
                ? "ready"
                : "pressurizing";
        _fullPressure = fullPressure;
        _pressurePerSecond = pressurePerSecond;
        PushState();
    }

    public void PopulateRouting(bool editable, bool accessible)
    {
        _routingVisible = editable;
        _routingAccessible = accessible;
        PushState();
    }

    private float ComputePressure()
    {
        var raw = 1.0 - (_fullPressure.TotalSeconds - _timing.CurTime.TotalSeconds) * _pressurePerSecond;
        return Math.Clamp((float) raw, 0f, 1f);
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        _pollAccum += args.DeltaSeconds;
        if (_pollAccum < 0.1f)
            return;

        _pollAccum = 0f;
        var p = MathF.Round(ComputePressure(), 2);
        if (MathF.Abs(p - _lastSentPressure) >= 0.01f)
            PushState();
    }

    private void PushState()
    {
        var p = MathF.Round(ComputePressure(), 2);
        _lastSentPressure = p;

        var w = new SwkJsonWriter(320);
        w.StartObject()
            .Prop("type", "state")
            .Prop("view", "disposal_unit")
            .Property("data").StartObject()
                .Prop("title", Title ?? string.Empty)
                .Prop("powered", _powered)
                .Prop("engaged", _engaged)
                .Prop("stateText", _stateText)
                .Prop("stateKind", _stateKind)
                .Prop("pressure", p)
                .Prop("routingVisible", _routingVisible)
                .Prop("routingAccessible", _routingAccessible)
            .EndObject()
        .EndObject();
        PushStateJson(w.ToString());
    }

    protected override void HandleAction(string action, SwkJsonNode payload)
    {
        switch (action)
        {
            case "power":
                OnTogglePower?.Invoke(DisposalUnitUiButton.Power);
                break;
            case "engage":
                OnEngage?.Invoke(DisposalUnitUiButton.Engage);
                break;
            case "eject":
                OnEject?.Invoke(DisposalUnitUiButton.Eject);
                break;
            case "routing":
                OnChangeRouting?.Invoke();
                break;
        }
    }
}
