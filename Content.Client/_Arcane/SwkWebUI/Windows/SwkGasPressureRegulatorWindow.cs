using System.Numerics;
using Content.Shared.Atmos.Piping.Binary.Components;
using Robust.Shared.Maths;
using Robust.Shared.Timing;

namespace Content.Client._Arcane.SwkWebUI.Windows;

public sealed partial class SwkGasPressureRegulatorWindow : SwkWindow
{
    [Dependency] private IEntityManager _entityManager = default!;

    private EntityUid _entity;
    private bool _spriteRequested;
    private string _title = string.Empty;
    private float _threshold;
    private float _inletPressure;
    private float _outletPressure;
    private float _flowRate;
    private float _pollAccum;

    public event Action<float>? OnThresholdChanged;

    public SwkGasPressureRegulatorWindow() : base("gas_regulator", new Vector2(460, 365), new Vector2(410, 345))
    {
        IoCManager.InjectDependencies(this);
    }

    public void SetEntity(EntityUid entity)
    {
        _entity = entity;
        if (!_spriteRequested)
        {
            _spriteRequested = true;
            Host.RequestEntitySprite("regulator", entity, Direction.North);
        }
    }

    public void UpdateRegulator(string title, float threshold, float inletPressure, float outletPressure, float flowRate)
    {
        _title = title;
        Title = title;
        _threshold = threshold;
        _inletPressure = float.IsFinite(inletPressure) ? inletPressure : 0f;
        _outletPressure = float.IsFinite(outletPressure) ? outletPressure : 0f;
        _flowRate = float.IsFinite(flowRate) ? flowRate : 0f;
        PushState();
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        _pollAccum += args.DeltaSeconds;
        if (_pollAccum < 0.15f)
            return;

        _pollAccum = 0f;
        if (_entity.IsValid() && _entityManager.TryGetComponent(_entity, out GasPressureRegulatorComponent? comp))
        {
            var inlet = float.IsFinite(comp.InletPressure) ? comp.InletPressure : 0f;
            var outlet = float.IsFinite(comp.OutletPressure) ? comp.OutletPressure : 0f;
            var flow = float.IsFinite(comp.FlowRate) ? comp.FlowRate : 0f;
            if (MathF.Abs(inlet - _inletPressure) >= 0.5f ||
                MathF.Abs(outlet - _outletPressure) >= 0.5f ||
                MathF.Abs(flow - _flowRate) >= 0.05f ||
                MathF.Abs(comp.Threshold - _threshold) >= 0.01f)
            {
                _threshold = comp.Threshold;
                _inletPressure = inlet;
                _outletPressure = outlet;
                _flowRate = flow;
                PushState();
            }
        }
    }

    private void PushState()
    {
        var w = new SwkJsonWriter(320);
        w.StartObject()
            .Prop("type", "state")
            .Prop("view", "gas_regulator")
            .Property("data").StartObject()
                .Prop("title", _title)
                .Prop("spriteKey", "regulator")
                .Prop("threshold", MathF.Round(_threshold, 2))
                .Prop("inletPressure", MathF.Round(_inletPressure, 1))
                .Prop("outletPressure", MathF.Round(_outletPressure, 1))
                .Prop("flowRate", MathF.Round(_flowRate, 2))
            .EndObject()
        .EndObject();
        PushStateJson(w.ToString());
    }

    protected override void HandleAction(string action, SwkJsonNode payload)
    {
        if (action == "setThreshold")
        {
            var v = (float) payload.GetDouble("threshold", _threshold);
            if (!float.IsFinite(v) || v < 0f)
                v = 0f;
            OnThresholdChanged?.Invoke(v);
        }
    }
}
