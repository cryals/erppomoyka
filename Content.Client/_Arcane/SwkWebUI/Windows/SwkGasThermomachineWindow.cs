using System.Numerics;
using Content.Client.Power.Components;
using Content.Shared.Atmos;
using Robust.Shared.Timing;

namespace Content.Client._Arcane.SwkWebUI.Windows;

public sealed partial class SwkGasThermomachineWindow : SwkWindow
{
    [Dependency] private IEntityManager _entityManager = default!;

    private EntityUid _entity;
    private string _title = string.Empty;
    private bool _isHeater = true;
    private bool _enabled;
    private float _targetTemp = Atmospherics.T20C;
    private float _minTemp = Atmospherics.TCMB;
    private float _maxTemp = 593.15f;
    private float _pollAccum;

    public event Action? OnToggle;
    public event Action<float>? OnTemperatureChanged;

    public SwkGasThermomachineWindow() : base("gas_thermo", new Vector2(440, 265), new Vector2(390, 245))
    {
        IoCManager.InjectDependencies(this);
    }

    public void SetEntity(EntityUid entity)
    {
        _entity = entity;
    }

    public void UpdateThermo(string title, bool isHeater, bool enabled, float targetTemp, float minTemp, float maxTemp)
    {
        _title = title;
        Title = title;
        _isHeater = isHeater;
        _enabled = enabled;
        _targetTemp = targetTemp;
        _minTemp = MathF.Max(Atmospherics.TCMB, minTemp);
        _maxTemp = MathF.Max(_minTemp + 1f, maxTemp);
        PushState();
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        _pollAccum += args.DeltaSeconds;
        if (_pollAccum < 0.1f)
            return;

        _pollAccum = 0f;
        if (_entity.IsValid() && _entityManager.TryGetComponent(_entity, out ApcPowerReceiverComponent? receiver))
        {
            var nextEnabled = !receiver.PowerDisabled;
            if (nextEnabled != _enabled)
            {
                _enabled = nextEnabled;
                PushState();
            }
        }
    }

    private void PushState()
    {
        var w = new SwkJsonWriter(320);
        w.StartObject()
            .Prop("type", "state")
            .Prop("view", "gas_thermo")
            .Property("data").StartObject()
                .Prop("title", _title)
                .Prop("isHeater", _isHeater)
                .Prop("enabled", _enabled)
                .Prop("targetTemp", MathF.Round(_targetTemp, 2))
                .Prop("minTemp", MathF.Round(_minTemp, 2))
                .Prop("maxTemp", MathF.Round(_maxTemp, 2))
                .Prop("roomTemp", Atmospherics.T20C)
                .Prop("t0c", Atmospherics.T0C)
            .EndObject()
        .EndObject();
        PushStateJson(w.ToString());
    }

    protected override void HandleAction(string action, SwkJsonNode payload)
    {
        switch (action)
        {
            case "toggle":
                OnToggle?.Invoke();
                break;
            case "setTemp":
            {
                var v = (float) payload.GetDouble("temp", _targetTemp);
                OnTemperatureChanged?.Invoke(v);
                break;
            }
        }
    }
}
