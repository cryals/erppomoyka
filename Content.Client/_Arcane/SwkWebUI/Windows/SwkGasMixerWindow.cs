using System.Numerics;
using Content.Shared.Atmos;

namespace Content.Client._Arcane.SwkWebUI.Windows;

public sealed class SwkGasMixerWindow : SwkWindow
{
    private string _title = string.Empty;
    private bool _enabled;
    private float _targetPressure = Atmospherics.OneAtmosphere;
    private float _maxPressure = Atmospherics.MaxOutputPressure;
    private float _node1Percent = 50f;

    public event Action<bool>? OnToggleStatus;
    public event Action<float>? OnPressureChanged;
    public event Action<float>? OnNode1PercentChanged;

    public SwkGasMixerWindow() : base("gas_mixer", new Vector2(490, 325), new Vector2(430, 300))
    {
    }

    public void UpdateMixer(string title, bool enabled, float targetPressure, float maxPressure, float node1Fraction)
    {
        _title = title;
        Title = title;
        _enabled = enabled;
        _targetPressure = targetPressure;
        _maxPressure = MathF.Max(1f, maxPressure);
        _node1Percent = Math.Clamp(node1Fraction * 100f, 0f, 100f);
        PushState();
    }

    private void PushState()
    {
        var w = new SwkJsonWriter(320);
        w.StartObject()
            .Prop("type", "state")
            .Prop("view", "gas_mixer")
            .Property("data").StartObject()
                .Prop("title", _title)
                .Prop("enabled", _enabled)
                .Prop("targetPressure", MathF.Round(_targetPressure, 2))
                .Prop("maxPressure", MathF.Round(_maxPressure, 2))
                .Prop("oneAtm", Atmospherics.OneAtmosphere)
                .Prop("node1Percent", MathF.Round(_node1Percent, 2))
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
            case "setPressure":
                OnPressureChanged?.Invoke(Math.Clamp((float) payload.GetDouble("pressure", _targetPressure), 0f, _maxPressure));
                break;
            case "setRatio":
                OnNode1PercentChanged?.Invoke(Math.Clamp((float) payload.GetDouble("node1", _node1Percent), 0f, 100f));
                break;
        }
    }
}
