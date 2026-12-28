using System.Linq;
using System.Numerics;
using Content.Shared.Access;
using Content.Shared.CCVar;
using Content.Shared.Roles;
using Robust.Shared.Configuration;
using Robust.Shared.Prototypes;
using static Content.Shared.Access.Components.IdCardConsoleComponent;

namespace Content.Client._Arcane.SwkWebUI.Windows;

public sealed partial class SwkIdCardConsoleWindow : SwkWindow
{
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IConfigurationManager _config = default!;

    private readonly Dictionary<ProtoId<AccessLevelPrototype>, string> _levels = [];
    private readonly Dictionary<string, JobPrototype> _jobs = new();
    private IdCardConsoleBoundUserInterfaceState? _state;
    private readonly HashSet<ProtoId<AccessLevelPrototype>> _selected = [];
    private readonly HashSet<ProtoId<AccessLevelPrototype>> _allowed = [];
    private int _revision;

    public event Action? Manifest;
    public event Action? Privileged;
    public event Action? Target;
    public event Action<string, string, List<ProtoId<AccessLevelPrototype>>, ProtoId<JobPrototype>?>? Write;

    public SwkIdCardConsoleWindow() : base("id_console", new Vector2(700, 640), new Vector2(395, 350))
    {
        IoCManager.InjectDependencies(this);
    }

    public void Configure(IEnumerable<ProtoId<AccessLevelPrototype>> levels)
    {
        foreach (var id in levels)
        {
            if (_prototypes.TryIndex(id, out var level))
                _levels[id] = level.GetAccessLevelName();
        }
        foreach (var job in _prototypes.EnumeratePrototypes<JobPrototype>().OrderBy(job => job.LocalizedName))
        {
            if (job.OverrideConsoleVisibility.GetValueOrDefault(job.SetPreference))
                _jobs[job.ID] = job;
        }
    }

    private bool Editable => _state is { IsTargetIdPresent: true, IsPrivilegedIdPresent: true, IsPrivilegedIdAuthorized: true };

    public void Refresh(IdCardConsoleBoundUserInterfaceState state)
    {
        _state = state;
        _revision++;
        _selected.Clear();
        _allowed.Clear();
        foreach (var level in _levels.Keys)
        {
            if (state.TargetIdAccessList?.Contains(level) == true)
                _selected.Add(level);
            if (Editable && state.AllowedModifyAccessList?.Contains(level) == true)
                _allowed.Add(level);
        }
        var w = new SwkJsonWriter().StartObject()
            .Prop("type", "state").Prop("view", "id_console")
            .Property("data").StartObject()
            .Prop("revision", _revision)
            .Prop("editable", Editable)
            .Prop("privileged", state.PrivilegedIdName)
            .Prop("target", state.TargetIdName)
            .Prop("privilegedLabel", Loc.GetString("id-card-console-window-privileged-id"))
            .Prop("targetLabel", Loc.GetString("id-card-console-window-target-id"))
            .Prop("privilegedAction", SlotAction(state.IsPrivilegedIdPresent))
            .Prop("targetAction", SlotAction(state.IsTargetIdPresent))
            .Prop("manifest", Loc.GetString("crew-manifest-button-label"))
            .Prop("nameLabel", Loc.GetString("id-card-console-window-full-name-label"))
            .Prop("jobLabel", Loc.GetString("id-card-console-window-job-title-label"))
            .Prop("presetLabel", Loc.GetString("id-card-console-window-job-selection-label"))
            .Prop("name", state.TargetIdFullName ?? "")
            .Prop("job", state.TargetIdJobTitle ?? "")
            .Prop("maxName", _config.GetCVar(CCVars.MaxNameLength))
            .Prop("maxJob", _config.GetCVar(CCVars.MaxIdJobLength))
            .Prop("save", Loc.GetString("id-card-console-window-save-button"))
            .Prop("all", Loc.GetString("id-card-console-window-select-all-button"))
            .Prop("none", Loc.GetString("id-card-console-window-deselect-all-button"))
            .Prop("search", Loc.GetString("id-card-console-window-job-search-label"))
            .Prop("preset", _jobs.ContainsKey(state.TargetIdJobPrototype.Id) ? state.TargetIdJobPrototype.Id : "Passenger")
            .Property("jobs").StartArray();
        foreach (var job in _jobs.Values)
            w.StartObject().Prop("value", job.ID).Prop("label", job.LocalizedName).EndObject();
        w.EndArray().Property("access").StartArray();
        foreach (var (id, name) in _levels)
        {
            w.StartObject().Prop("id", id.Id).Prop("name", name)
                .Prop("selected", _selected.Contains(id)).Prop("allowed", _allowed.Contains(id)).EndObject();
        }
        PushStateJson(w.EndArray().EndObject().EndObject().ToString());
    }

    private static string SlotAction(bool present) => Loc.GetString(present
        ? "id-card-console-window-eject-button" : "id-card-console-window-insert-button");

    protected override void HandleAction(string action, SwkJsonNode payload)
    {
        if (!IsOpen || payload.GetInt("revision", -1) != _revision || _state == null)
            return;

        switch (action)
        {
            case "privileged":
                Privileged?.Invoke();
                return;
            case "target":
                Target?.Invoke();
                return;
            case "manifest":
                Manifest?.Invoke();
                return;
        }
        if (!Editable || payload.Get("name")?.StringValue is not { } name ||
            payload.Get("job")?.StringValue is not { } job ||
            name.Length > _config.GetCVar(CCVars.MaxNameLength) ||
            job.Length > _config.GetCVar(CCVars.MaxIdJobLength))
            return;

        ProtoId<JobPrototype>? preset = null;
        switch (action)
        {
            case "save":
                break;
            case "toggle":
                ProtoId<AccessLevelPrototype> level = payload.GetString("id");
                if (!_allowed.Contains(level))
                    return;
                if (!_selected.Add(level))
                    _selected.Remove(level);
                break;
            case "all":
                _selected.UnionWith(_allowed);
                break;
            case "none":
                _selected.ExceptWith(_allowed);
                break;
            case "preset" when _jobs.TryGetValue(payload.GetString("id"), out var prototype):
                preset = prototype.ID;
                job = prototype.LocalizedName;
                var permissions = new HashSet<ProtoId<AccessLevelPrototype>>(prototype.Access);
                foreach (var groupId in prototype.AccessGroups)
                {
                    if (_prototypes.Resolve(groupId, out var group))
                        permissions.UnionWith(group.Tags);
                }
                _selected.ExceptWith(_allowed);
                _selected.UnionWith(permissions.Where(_allowed.Contains));
                break;
            default:
                return;
        }
        Write?.Invoke(name, job, _levels.Keys.Where(_selected.Contains).ToList(), preset);
    }
}
