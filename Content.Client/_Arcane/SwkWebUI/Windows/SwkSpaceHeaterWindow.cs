using System.Numerics;
using Content.Shared.Atmos;
using Content.Shared.Atmos.Piping.Portable.Components;

namespace Content.Client._Arcane.SwkWebUI.Windows;

public sealed class SwkSpaceHeaterWindow : SwkWindow
{
    public const int TemperatureChangeDelta = 5;

    private bool _enabled;
    private int _mode;
    private int _powerLevel;
    private float _targetTemp = Atmospherics.T20C;
    private float _minTemp = Atmospherics.T0C;
    private float _maxTemp = Atmospherics.T0C + 100f;

    public event Action? OnToggle;
    public event Action<float>? OnDeltaTemperature;
    public event Action<SpaceHeaterMode>? OnModeChanged;
    public event Action<SpaceHeaterPowerLevel>? OnPowerLevelChanged;

    public SwkSpaceHeaterWindow() : base("space_heater", new Vector2(440, 330), new Vector2(390, 315))
    {
        Title = Loc.GetString("comp-space-heater-ui-title");
    }

    public void UpdateState(SpaceHeaterBoundUserInterfaceState state)
    {
        _enabled = state.Enabled;
        _mode = (int) state.Mode;
        _powerLevel = (int) state.PowerLevel;
        _targetTemp = state.TargetTemperature;
        _minTemp = state.MinTemperature;
        _maxTemp = state.MaxTemperature;
        PushState();
    }

    private void PushState()
    {
        var w = new SwkJsonWriter(512);
        w.StartObject()
            .Prop("type", "state")
            .Prop("view", "space_heater")
            .Property("data").StartObject()
                .Prop("title", Title ?? string.Empty)
                .Prop("enabled", _enabled)
                .Prop("mode", _mode)
                .Prop("powerLevel", _powerLevel)
                .Prop("targetTemp", MathF.Round(_targetTemp, 2))
                .Prop("minTemp", MathF.Round(_minTemp, 2))
                .Prop("maxTemp", MathF.Round(_maxTemp, 2))
                .Prop("t0c", Atmospherics.T0C)
                .Prop("step", TemperatureChangeDelta)
                .Property("modes").StartArray();

        foreach (var value in Enum.GetValues<SpaceHeaterMode>())
        {
            w.StartObject()
                .Prop("id", (int) value)
                .Prop("key", value.ToString().ToLowerInvariant())
                .Prop("label", Loc.GetString($"comp-space-heater-mode-{value}"))
            .EndObject();
        }

        w.EndArray()
            .Property("powerLevels").StartArray();

        foreach (var value in Enum.GetValues<SpaceHeaterPowerLevel>())
        {
            w.StartObject()
                .Prop("id", (int) value)
                .Prop("key", value.ToString().ToLowerInvariant())
                .Prop("label", Loc.GetString($"comp-space-heater-ui-{value}-power-consumption"))
            .EndObject();
        }

        w.EndArray()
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
            case "deltaTemp":
            {
                var delta = (float) payload.GetDouble("delta", 0);
                if (delta != 0f)
                    OnDeltaTemperature?.Invoke(delta);
                break;
            }
            case "setMode":
                OnModeChanged?.Invoke((SpaceHeaterMode) payload.GetInt("mode", _mode));
                break;
            case "setPowerLevel":
                OnPowerLevelChanged?.Invoke((SpaceHeaterPowerLevel) payload.GetInt("powerLevel", _powerLevel));
                break;
        }
    }
}
