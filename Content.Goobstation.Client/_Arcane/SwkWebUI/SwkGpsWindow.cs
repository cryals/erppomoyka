using System.Linq;
using Content.Client._Arcane.SwkWebUI;
using Content.Goobstation.Shared.GPS;
using Content.Goobstation.Shared.GPS.Components;
using Robust.Shared.Map;
using Robust.Shared.Timing;

namespace Content.Goobstation.Client.GPS;

public sealed class SwkGpsWindow : SwkWindow
{
    private readonly IEntityManager _entities = IoCManager.Resolve<IEntityManager>();
    private readonly IPrototypeManager _prototypes = IoCManager.Resolve<IPrototypeManager>();
    private readonly IEyeManager _eye = IoCManager.Resolve<IEyeManager>();
    private readonly HashSet<string> _icons = [];
    private readonly Dictionary<string, NetEntity> _targets = [];
    private EntityUid _owner;
    private GpsEntry[] _entries = [];
    private MapCoordinates _position;
    private Angle _rotation;
    private float _elapsed;

    public event Action<NetEntity?>? Tracked;
    public event Action<string>? Renamed;
    public event Action<bool>? Distress;
    public event Action<bool>? Visibility;

    public SwkGpsWindow() : base("gps", new Vector2(620, 480), new Vector2(370, 310))
    {
        Title = Loc.GetString("gps-window-title");
    }

    public void UpdateGps(EntityUid owner)
    {
        _owner = owner;
        if (!_entities.TryGetComponent<GPSComponent>(owner, out var gps))
            return;

        _entries = gps.GpsEntries.OrderByDescending(e => e.IsDistress)
            .ThenBy(e => e.PrototypeId is { } id && _prototypes.TryIndex(id, out var proto) &&
                proto.Components.ContainsKey("NavMapBeacon"))
            .ThenBy(e => e.Name).ToArray();
        _targets.Clear();
        foreach (var entry in _entries)
        {
            _targets[entry.NetEntity.Id.ToString()] = entry.NetEntity;
            var id = entry.PrototypeId?.Id ?? "HandheldGPS";
            if (!entry.IsDistress && _icons.Add(id))
                Host.RequestPrototypeSprite(id);
        }

        Refresh(gps, true);
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        _elapsed += args.DeltaSeconds;
        if (_elapsed < 0.1f)
            return;
        _elapsed = 0;
        if (_entities.TryGetComponent<GPSComponent>(_owner, out var gps))
            Refresh(gps, false);
    }

    private void Refresh(GPSComponent gps, bool force)
    {
        var position = _entities.System<SharedTransformSystem>().GetMapCoordinates(_owner);
        var rotation = _eye.CurrentEye.Rotation;
        if (!force && _position.Equals(position) && _rotation.Equals(rotation))
            return;
        _position = position;
        _rotation = rotation;

        var target = _entries.FirstOrDefault(e => e.NetEntity == gps.TrackedEntity);
        var w = new SwkJsonWriter().StartObject().Prop("type", "state").Prop("view", "gps")
            .Property("data").StartObject()
            .Prop("name", gps.GpsName).Prop("placeholder", Loc.GetString("gps-window-name-label"))
            .Prop("positionLabel", Loc.GetString("gps-window-gps-position-label"))
            .Prop("position", $"{position.X:F0}, {position.Y:F0}")
            .Prop("targetLabel", Loc.GetString("gps-window-tracked-position-label"))
            .Prop("target", target != null ? $"{target.Coordinates.X:F0}, {target.Coordinates.Y:F0}" :
                gps.TrackedEntity.HasValue ? "?, ?" : Loc.GetString("gps-window-position-none"))
            .Prop("clear", Loc.GetString("gps-window-clear-tracking-button"))
            .Prop("clearHint", Loc.GetString("gps-window-clear-tooltip"))
            .Prop("visibility", Loc.GetString(gps.Enabled ? "gps-window-visibility-on" : "gps-window-visibility-off"))
            .Prop("visibilityHint", Loc.GetString("gps-window-visibility-tooltip"))
            .Prop("alarmHint", Loc.GetString("gps-window-alarm-tooltip"))
            .Prop("footer", Loc.GetString("gps-window-footer-text"))
            .Prop("enabled", gps.Enabled).Prop("distress", gps.InDistress)
            .Property("entries").StartArray();
        foreach (var entry in _entries)
        {
            var delta = rotation.RotateVec(entry.Coordinates.Position - position.Position);
            w.StartObject().Prop("id", entry.NetEntity.Id.ToString())
                .Prop("name", entry.Name ?? Loc.GetString("generic-unknown-title"))
                .Prop("sprite", entry.PrototypeId?.Id ?? "HandheldGPS")
                .Prop("selected", entry.NetEntity == gps.TrackedEntity)
                .Prop("distress", entry.IsDistress).Prop("color", entry.Color.ToHex())
                .Prop("visible", entry.Coordinates.MapId == position.MapId)
                .Prop("x", delta.X).Prop("y", -delta.Y).EndObject();
        }
        PushStateJson(w.EndArray().EndObject().EndObject().ToString());
    }

    protected override void HandleAction(string action, SwkJsonNode payload)
    {
        if (!IsOpen || !_entities.TryGetComponent<GPSComponent>(_owner, out var gps))
            return;
        switch (action)
        {
            case "track" when _targets.TryGetValue(payload.GetString("id"), out var target):
                Tracked?.Invoke(target);
                break;
            case "clear":
                Tracked?.Invoke(null);
                break;
            case "rename" when payload.Get("name")?.StringValue is { } name:
                Renamed?.Invoke(name);
                break;
            case "distress":
                Distress?.Invoke(!gps.InDistress);
                break;
            case "visibility":
                Visibility?.Invoke(!gps.Enabled);
                break;
        }
    }
}
