using System.Numerics;
using Content.Shared.Atmos.Components;
using Content.Shared.Atmos.EntitySystems;
using Content.Shared.Timing.Systems;
using Robust.Shared.Timing;

namespace Content.Client._Arcane.SwkWebUI.Windows;

public sealed partial class SwkGasTankWindow : SwkWindow
{
    [Dependency] private IEntityManager _entities = default!;

    private EntityUid _owner;
    private GasTankBoundUserInterfaceState? _state;
    private bool _canToggle;

    public event Action<float>? OnOutputPressure;
    public event Action? OnToggleInternals;

    public SwkGasTankWindow() : base("gas_tank", new Vector2(394, 254), new Vector2(340, 230))
    {
        IoCManager.InjectDependencies(this);
    }

    public void SetTank(EntityUid owner, GasTankBoundUserInterfaceState? state)
    {
        _owner = owner;
        _state = state;
        Refresh(true);
    }

    private bool CanToggle(GasTankComponent tank)
    {
        return _entities.System<SharedGasTankSystem>().CanConnectToInternals((_owner, tank)) &&
               !_entities.System<UseDelaySystem>().IsDelayed(_owner, id: SharedGasTankSystem.GasTankDelay);
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        Refresh(false);
    }

    private void Refresh(bool force)
    {
        if (!_entities.TryGetComponent<GasTankComponent>(_owner, out var tank))
            return;

        var available = CanToggle(tank);
        if (!force && available == _canToggle)
            return;

        _canToggle = available;
        var status = Loc.GetString(tank.IsConnected
            ? "gas-tank-window-internal-connected"
            : "gas-tank-window-internal-disconnected");
        var pressure = _state == null ? string.Empty : Loc.GetString("gas-tank-window-tank-pressure-text",
            ("tankPressure", $"{_state.TankPressure:0.##}"));

        PushStateJson(new SwkJsonWriter(512).StartObject()
            .Prop("type", "state")
            .Prop("view", "gas_tank")
            .Property("data").StartObject()
                .Prop("pressure", pressure)
                .Prop("output", tank.ReleasePressure)
                .Prop("maximum", tank.MaxReleasePressure)
                .Prop("connected", tank.IsConnected)
                .Prop("available", available)
                .Prop("status", Loc.GetString("gas-tank-window-internal-text", ("status", status)))
                .Prop("toggle", Loc.GetString("gas-tank-window-internals-toggle-button"))
                .Prop("label", Loc.GetString("gas-tank-window-output-pressure-label"))
            .EndObject().EndObject().ToString());
    }

    protected override void HandleAction(string action, SwkJsonNode payload)
    {
        if (!IsOpen || !_entities.TryGetComponent<GasTankComponent>(_owner, out var tank))
            return;

        if (action == "toggle" && CanToggle(tank))
            OnToggleInternals?.Invoke();

        if (action == "pressure" && payload.Get("value") is { Kind: SwkJsonKind.Number } number &&
            number.NumberValue >= 0 && number.NumberValue <= tank.MaxReleasePressure)
            OnOutputPressure?.Invoke((float) number.NumberValue);
    }
}
