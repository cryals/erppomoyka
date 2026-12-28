using System.Numerics;
using Content.Shared.Solar;
using Robust.Shared.Maths;
using Robust.Shared.Timing;

namespace Content.Client._Arcane.SwkWebUI.Windows;

public sealed partial class SwkSolarControlWindow : SwkWindow
{
    [Dependency] private IGameTiming _timing = default!;

    private SolarControlConsoleBoundInterfaceState _lastState = new(0, 0, 0, 0);
    private TimeSpan _lastStateTime = TimeSpan.Zero;
    private int _stateSeq;

    public event Action<Angle, Angle>? OnAdjust;

    public SwkSolarControlWindow() : base("solar_control", new Vector2(660, 450), new Vector2(620, 420))
    {
        IoCManager.InjectDependencies(this);
        Title = Loc.GetString("solar-control-window-title");
    }

    private Angle PredictedPanelRotation =>
        _lastState.Rotation + _lastState.AngularVelocity * (_timing.CurTime - _lastStateTime).TotalSeconds;

    public void UpdateState(SolarControlConsoleBoundInterfaceState scc)
    {
        _lastState = scc;
        _lastStateTime = _timing.CurTime;
        _stateSeq++;
        PushState();
    }

    private void PushState()
    {
        var w = new SwkJsonWriter(320);
        w.StartObject()
            .Prop("type", "state")
            .Prop("view", "solar_control")
            .Property("data").StartObject()
                .Prop("confirmHint", Loc.GetString("solar-control-window-press-enter-to-confirm"))
                .Prop("watts", Loc.GetString("solar-control-window-watts"))
                .Prop("velocityUnit", Loc.GetString("solar-control-window-degrees-per-minute"))
                .Prop("title", Title ?? string.Empty)
                .Prop("seq", _stateSeq)
                .Prop("outputPower", MathF.Floor(_lastState.OutputPower))
                .Prop("sunAngleDeg", Math.Round(_lastState.TowardsSun.Degrees, 2))
                .Prop("panelRotationDeg", Math.Round(_lastState.Rotation.Degrees, 2))
                .Prop("panelVelocityDegPerMin", Math.Round(_lastState.AngularVelocity.Degrees * 60.0, 2))
            .EndObject()
        .EndObject();
        PushStateJson(w.ToString());
    }

    protected override void HandleAction(string action, SwkJsonNode payload)
    {
        switch (action)
        {
            case "setRotation":
            {
                var deg = payload.GetDouble("deg", _lastState.Rotation.Degrees);
                var rot = Angle.FromDegrees(deg);
                var vel = _lastState.AngularVelocity;
                _lastState.Rotation = rot;
                _lastStateTime = _timing.CurTime;
                _stateSeq++;
                OnAdjust?.Invoke(rot, vel);
                PushState();
                break;
            }
            case "setVelocity":
            {
                var degPerMin = payload.GetDouble("degPerMin", _lastState.AngularVelocity.Degrees * 60.0);
                var rot = PredictedPanelRotation;
                var vel = Angle.FromDegrees(degPerMin / 60.0);
                _lastState.Rotation = rot;
                _lastState.AngularVelocity = vel;
                _lastStateTime = _timing.CurTime;
                _stateSeq++;
                OnAdjust?.Invoke(rot, vel);
                PushState();
                break;
            }
            case "alignSun":
            {
                var rot = _lastState.TowardsSun;
                var vel = _lastState.AngularVelocity;
                _lastState.Rotation = rot;
                _lastStateTime = _timing.CurTime;
                _stateSeq++;
                OnAdjust?.Invoke(rot, vel);
                PushState();
                break;
            }
        }
    }
}
