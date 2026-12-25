using System.Numerics;
using Content.Shared.Atmos;
using Content.Shared.Atmos.Prototypes;

namespace Content.Client._Arcane.SwkWebUI.Windows;

public sealed class SwkGasFilterWindow : SwkWindow
{
    private readonly List<GasEntry> _gases = new();
    private string _title = string.Empty;
    private bool _enabled;
    private float _rate;
    private float _maxRate = Atmospherics.MaxTransferRate;
    private string? _currentGasId;
    private string _currentGasName = string.Empty;

    public event Action<bool>? OnToggleStatus;
    public event Action<float>? OnRateChanged;
    public event Action<string?>? OnSelectGas;

    private readonly record struct GasEntry(string Id, string Name, string Abbr, string ColorHex);

    public SwkGasFilterWindow() : base("gas_filter", new Vector2(490, 355), new Vector2(420, 320))
    {
    }

    public void PopulateGasList(IEnumerable<GasPrototype> gases)
    {
        _gases.Clear();
        foreach (var gas in gases)
        {
            _gases.Add(new GasEntry(
                gas.ID,
                Loc.GetString(gas.Name),
                Loc.GetString(gas.Abbreviation),
                gas.Color.ToHex()));
        }
    }

    public void UpdateFilter(string title, bool enabled, float rate, float maxRate, string? currentGasId, string currentGasName)
    {
        _title = title;
        Title = title;
        _enabled = enabled;
        _rate = rate;
        _maxRate = MathF.Max(1f, maxRate);
        _currentGasId = currentGasId;
        _currentGasName = currentGasName;
        PushState();
    }

    private void PushState()
    {
        var w = new SwkJsonWriter(1024);
        w.StartObject()
            .Prop("type", "state")
            .Prop("view", "gas_filter")
            .Property("data").StartObject()
                .Prop("title", _title)
                .Prop("enabled", _enabled)
                .Prop("rate", MathF.Round(_rate, 2))
                .Prop("maxRate", MathF.Round(_maxRate, 2))
                .Prop("currentGasId", _currentGasId ?? string.Empty)
                .Prop("currentGasName", _currentGasName)
                .Property("gases").StartArray();

        foreach (var gas in _gases)
        {
            w.StartObject()
                .Prop("id", gas.Id)
                .Prop("name", gas.Name)
                .Prop("abbr", gas.Abbr)
                .Prop("color", gas.ColorHex)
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
                OnToggleStatus?.Invoke(payload.GetBool("enabled", !_enabled));
                break;
            case "setRate":
                OnRateChanged?.Invoke(Math.Clamp((float) payload.GetDouble("rate", _rate), 0f, _maxRate));
                break;
            case "selectGas":
            {
                var id = payload.GetString("id", string.Empty);
                OnSelectGas?.Invoke(string.IsNullOrEmpty(id) ? null : id);
                break;
            }
        }
    }
}
