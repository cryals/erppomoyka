using System.Numerics;
using Content.Shared.Atmos;

namespace Content.Client._Arcane.SwkWebUI.Windows;

/// <summary>
/// Shared SWK window base for GasPressurePump (kPa) and GasVolumePump (L/s).
/// </summary>
public abstract class SwkGasPumpWindowBase : SwkWindow
{
    private readonly string _mode;
    private readonly string _unit;
    private string _title = string.Empty;
    private bool _enabled;
    private float _value;
    private float _maxValue;

    public event Action<bool>? OnToggleStatus;
    public event Action<float>? OnValueChanged;

    protected SwkGasPumpWindowBase(string mode, string unit, float defaultMax)
        : base("gas_pump", new Vector2(440, 225), new Vector2(380, 210))
    {
        _mode = mode;
        _unit = unit;
        _maxValue = defaultMax;
    }

    public void UpdatePump(string title, bool enabled, float value, float maxValue)
    {
        _title = title;
        Title = title;
        _enabled = enabled;
        _value = value;
        _maxValue = MathF.Max(1f, maxValue);
        PushState();
    }

    private void PushState()
    {
        var w = new SwkJsonWriter(256);
        w.StartObject()
            .Prop("type", "state")
            .Prop("view", "gas_pump")
            .Property("data").StartObject()
                .Prop("title", _title)
                .Prop("mode", _mode)
                .Prop("unit", _unit)
                .Prop("enabled", _enabled)
                .Prop("value", MathF.Round(_value, 2))
                .Prop("maxValue", MathF.Round(_maxValue, 2))
                .Prop("oneAtm", Atmospherics.OneAtmosphere)
            .EndObject()
        .EndObject();
        PushStateJson(w.ToString());
    }

    protected override void HandleAction(string action, SwkJsonNode payload)
    {
        switch (action)
        {
            case "toggle":
                OnToggleStatus?.Invoke(payload.GetBool("enabled", !_enabled));
                break;
            case "setValue":
            {
                var v = Math.Clamp((float) payload.GetDouble("value", _value), 0f, _maxValue);
                OnValueChanged?.Invoke(v);
                break;
            }
        }
    }
}

public sealed class SwkGasPressurePumpWindow : SwkGasPumpWindowBase
{
    public SwkGasPressurePumpWindow() : base("pressure", "kPa", Atmospherics.MaxOutputPressure)
    {
    }
}

public sealed class SwkGasVolumePumpWindow : SwkGasPumpWindowBase
{
    public SwkGasVolumePumpWindow() : base("volume", "L/s", Atmospherics.MaxTransferRate)
    {
    }
}
