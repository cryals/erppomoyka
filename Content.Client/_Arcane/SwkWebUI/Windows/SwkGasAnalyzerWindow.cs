using System.Numerics;
using Content.Shared.Atmos;
using Content.Shared.Atmos.Components;
using Content.Shared.Atmos.EntitySystems;
using Content.Shared.Temperature;

namespace Content.Client._Arcane.SwkWebUI.Windows;

public sealed partial class SwkGasAnalyzerWindow : SwkWindow
{
    [Dependency] private IEntityManager _entityManager = default!;
    private readonly SharedAtmosphereSystem _atmosphere;
    private string? _lastDeviceSpriteSig;

    public SwkGasAnalyzerWindow() : base("gas_analyzer", new Vector2(560, 325), new Vector2(460, 290))
    {
        IoCManager.InjectDependencies(this);
        _atmosphere = _entityManager.System<SharedAtmosphereSystem>();
        Title = Loc.GetString("gas-analyzer-window-name");
    }

    public void Populate(GasAnalyzerUserMessage msg)
    {
        var title = Loc.GetString("gas-analyzer-window-name");
        Title = title;

        var deviceSpriteKey = string.Empty;
        if (msg.NodeGasMixes.Length > 1 &&
            _entityManager.TryGetEntity(msg.DeviceUid, out var devEnt) &&
            !_entityManager.Deleted(devEnt))
        {
            var dir = msg.NodeGasMixes.Length == 2 ? Direction.South : Direction.East;
            var sig = $"{msg.DeviceUid}:{dir}";
            if (!string.Equals(sig, _lastDeviceSpriteSig, StringComparison.Ordinal))
            {
                _lastDeviceSpriteSig = sig;
                Host.RequestEntitySprite("device", devEnt.Value, dir);
            }
            deviceSpriteKey = "device";
        }
        else if (_lastDeviceSpriteSig != null)
        {
            _lastDeviceSpriteSig = null;
            Host.ClearEntitySprite("device");
        }

        var w = new SwkJsonWriter(2048);
        w.StartObject()
            .Prop("type", "state")
            .Prop("view", "gas_analyzer")
            .Prop("title", title)
            .Property("data").StartObject()
                .Prop("title", title)
                .Prop("deviceUid", msg.DeviceUid.ToString())
                .Prop("deviceSpriteKey", deviceSpriteKey)
                .Prop("deviceName", msg.NodeGasMixes.Length > 1
                    ? Loc.GetString("gas-analyzer-window-tab-title-capitalized", ("title", msg.DeviceName))
                    : string.Empty);

        if (msg.NodeGasMixes.Length > 0)
        {
            w.Property("environment");
            WriteGasMix(w, msg.NodeGasMixes[0], msg.NodeGasMixes[0].Name);
        }
        else
        {
            w.PropNull("environment");
        }

        w.Property("deviceMixes").StartArray();
        if (msg.NodeGasMixes.Length == 4)
        {
            var left = msg.DeviceFlipped ? msg.NodeGasMixes[1] : msg.NodeGasMixes[3];
            var mid = msg.NodeGasMixes[2];
            var right = msg.DeviceFlipped ? msg.NodeGasMixes[3] : msg.NodeGasMixes[1];
            WriteGasMix(w, left, Loc.GetString("gas-analyzer-window-tab-title-capitalized", ("title", left.Name)));
            WriteGasMix(w, mid, Loc.GetString("gas-analyzer-window-tab-title-capitalized", ("title", mid.Name)));
            WriteGasMix(w, right, Loc.GetString("gas-analyzer-window-tab-title-capitalized", ("title", right.Name)));
        }
        else if (msg.NodeGasMixes.Length > 1)
        {
            for (var i = 1; i < msg.NodeGasMixes.Length; i++)
            {
                var entry = msg.NodeGasMixes[i];
                WriteGasMix(w, entry, Loc.GetString("gas-analyzer-window-tab-title-capitalized", ("title", entry.Name)));
            }
        }
        w.EndArray();

        w.EndObject().EndObject();
        PushStateJson(w.ToString());
    }

    protected override void HandleAction(string action, SwkJsonNode payload)
    {
        // Gas analyzer is telemetry-only
    }

    private void WriteGasMix(SwkJsonWriter w, GasMixEntry mix, string displayName)
    {
        var totalMoles = 0f;
        if (mix.Gases != null)
        {
            foreach (var g in mix.Gases)
                totalMoles += g.Amount;
        }

        w.StartObject()
            .Prop("name", displayName)
            .Prop("volume", mix.Volume)
            .Prop("pressure", mix.Pressure)
            .Prop("temperatureK", mix.Temperature)
            .Prop("temperatureC", TemperatureHelpers.KelvinToCelsius(mix.Temperature))
            .Prop("hasTemperature", mix.Pressure > Atmospherics.GasMinMoles)
            .Property("gases").StartArray();

        if (mix.Gases != null && totalMoles > 0f)
        {
            foreach (var gasEntry in mix.Gases)
            {
                var proto = _atmosphere.GetGas(gasEntry.Gas);
                w.StartObject()
                    .Prop("name", Loc.GetString(proto.Name))
                    .Prop("moles", gasEntry.Amount)
                    .Prop("percent", gasEntry.Amount / totalMoles * 100f)
                    .PropColor("color", proto.Color)
                .EndObject();
            }
        }

        w.EndArray().EndObject();
    }
}
