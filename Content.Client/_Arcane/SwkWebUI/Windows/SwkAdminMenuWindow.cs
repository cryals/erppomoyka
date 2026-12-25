using System.Globalization;
using System.Linq;
using System.Numerics;
using Content.Client.Administration.Managers;
using Content.Client.Administration.Systems;
using Content.Client.Administration.UI.Tabs.AdminbusTab;
using Content.Client.Administration.UI.Tabs.AdminTab;
using Content.Client.Administration.UI.Tabs.AtmosTab;
using Content.Client.UserInterface.Systems.DecalPlacer;
using Content.Client.Verbs.UI;
using Content.Shared.Administration;
using Content.Shared.Administration.Events;
using Content.Shared.CCVar;
using Content.Shared.Mind;
using Content.Shared.Roles;
using Content.Shared.Station.Systems;
using Robust.Client.Console;
using Robust.Client.Player;
using Robust.Client.Upload.Commands;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controllers.Implementations;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Configuration;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;

namespace Content.Client._Arcane.SwkWebUI.Windows;

public sealed partial class SwkAdminMenuWindow : SwkWindow
{
    [Dependency] private IClientAdminManager _admin = default!;
    [Dependency] private IClientConGroupController _conGroups = default!;
    [Dependency] private IClientConsoleHost _console = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IEntityManager _entityManager = default!;
    [Dependency] private IPlayerManager _playerManager = default!;
    [Dependency] private IPrototypeManager _prototypeManager = default!;
    [Dependency] private IDynamicTypeFactory _typeFactory = default!;

    private readonly AdminSystem _adminSystem;
    private readonly SharedRoleSystem _roles;
    private readonly VerbMenuUIController _verb;
    private readonly EntitySpawningUIController _entitySpawning;
    private readonly TileSpawningUIController _tileSpawning;
    private readonly DecalPlacerUIController _decalPlacer;

    private PanicBunkerStatus _panicStatus = new();
    private bool _overlayEnabled;
    private bool _showDisconnected;
    private string _objectType = "grids";
    private List<(string Name, NetEntity Entity)> _objects = [];
    private IReadOnlyList<PlayerInfo> _players = [];

    public event Action? OnDisposed;

    public SwkAdminMenuWindow() : base("admin_menu", new Vector2(920, 520), new Vector2(760, 400))
    {
        IoCManager.InjectDependencies(this);
        Title = Loc.GetString("admin-menu-title");

        _adminSystem = _entityManager.System<AdminSystem>();
        _roles = _entityManager.System<SharedRoleSystem>();
        _verb = UserInterfaceManager.GetUIController<VerbMenuUIController>();
        _entitySpawning = UserInterfaceManager.GetUIController<EntitySpawningUIController>();
        _tileSpawning = UserInterfaceManager.GetUIController<TileSpawningUIController>();
        _decalPlacer = UserInterfaceManager.GetUIController<DecalPlacerUIController>();

        _admin.AdminStatusUpdated += OnAdminStatusUpdated;
        _adminSystem.PlayerListChanged += OnPlayerListChanged;
        _adminSystem.OverlayEnabled += OnOverlayEnabled;
        _adminSystem.OverlayDisabled += OnOverlayDisabled;

        _cfg.OnValueChanged(CCVars.OocEnabled, OnBoolCvarChanged);
        _cfg.OnValueChanged(CCVars.LoocEnabled, OnBoolCvarChanged);
        _cfg.OnValueChanged(CCVars.DeadChatEnabled, OnBoolCvarChanged);
        _cfg.OnValueChanged(CCVars.AfkTime, OnFloatCvarChanged);
        _cfg.OnValueChanged(CCVars.AdminAfkTime, OnFloatCvarChanged);
        _cfg.OnValueChanged(CCVars.AfkConfirmTimeout, OnFloatCvarChanged);

        _players = _adminSystem.PlayerList;
        RefreshObjectsInternal(_objectType);
        PushState();
    }

    public void UpdatePanicBunkerStatus(PanicBunkerStatus status)
    {
        _panicStatus = status;
        PushState();
    }

    protected override void Opened()
    {
        base.Opened();
        _players = _adminSystem.PlayerList;
        RefreshObjectsInternal(_objectType);
        PushState();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _admin.AdminStatusUpdated -= OnAdminStatusUpdated;
            _adminSystem.PlayerListChanged -= OnPlayerListChanged;
            _adminSystem.OverlayEnabled -= OnOverlayEnabled;
            _adminSystem.OverlayDisabled -= OnOverlayDisabled;

            _cfg.UnsubValueChanged(CCVars.OocEnabled, OnBoolCvarChanged);
            _cfg.UnsubValueChanged(CCVars.LoocEnabled, OnBoolCvarChanged);
            _cfg.UnsubValueChanged(CCVars.DeadChatEnabled, OnBoolCvarChanged);
            _cfg.UnsubValueChanged(CCVars.AfkTime, OnFloatCvarChanged);
            _cfg.UnsubValueChanged(CCVars.AdminAfkTime, OnFloatCvarChanged);
            _cfg.UnsubValueChanged(CCVars.AfkConfirmTimeout, OnFloatCvarChanged);
        }

        OnDisposed?.Invoke();
        OnDisposed = null;
        base.Dispose(disposing);
    }

    protected override void HandleAction(string action, SwkJsonNode payload)
    {
        switch (action)
        {
            case "action":
                ExecuteAdminAction(payload.GetString("id"));
                break;
            case "setServerCvar":
                var key = payload.GetString("key");
                var rawVal = payload.GetString("value");
                if ((key == CCVars.AfkTime.Name || key == CCVars.AdminAfkTime.Name || key == CCVars.AfkConfirmTimeout.Name) &&
                    float.TryParse(rawVal, NumberStyles.Float, CultureInfo.InvariantCulture, out var fVal) &&
                    fVal >= 0f)
                {
                    _console.ExecuteCommand($"changecvar {key} {fVal.ToString(CultureInfo.InvariantCulture)}");
                }
                break;
            case "setPanicAccountAge":
                if (int.TryParse(payload.GetString("value"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var ageMin))
                    _console.ExecuteCommand($"panicbunker_min_account_age {ageMin}");
                break;
            case "setPanicOverallMinutes":
                if (int.TryParse(payload.GetString("value"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var overallMin))
                    _console.ExecuteCommand($"panicbunker_min_overall_minutes {overallMin}");
                break;
            case "toggleOverlay":
                if (payload.GetBool("enabled"))
                    _adminSystem.AdminOverlayOn();
                else
                    _adminSystem.AdminOverlayOff();
                break;
            case "toggleDisconnected":
                _showDisconnected = payload.GetBool("enabled");
                PushState();
                break;
            case "playerVV":
            case "objectVV":
                var vvEnt = payload.GetString("entity");
                if (NetEntity.TryParse(vvEnt, out var vvNetEnt))
                    _console.ExecuteCommand($"vv {vvNetEnt}");
                break;
            case "playerVerbs":
                var verbEnt = payload.GetString("entity");
                if (NetEntity.TryParse(verbEnt, out var verbNetEnt))
                    _verb.OpenVerbMenu(verbNetEnt, true);
                break;
            case "refreshObjects":
                _objectType = payload.GetString("objectType", _objectType);
                RefreshObjectsInternal(_objectType);
                PushState();
                break;
            case "objectTeleport":
                TeleportToObject(payload.GetString("entity"), payload.GetString("objectType", _objectType));
                break;
            case "objectDelete":
                if (NetEntity.TryParse(payload.GetString("entity"), out var delNetEnt))
                {
                    _console.ExecuteCommand($"delete {delNetEnt}");
                    RefreshObjectsInternal(_objectType);
                    PushState();
                }
                break;
        }
    }

    private void ExecuteAdminAction(string id)
    {
        switch (id)
        {
            case "banpanel": _console.ExecuteCommand("banpanel"); break;
            case "aghost": _console.ExecuteCommand("aghost"); break;
            case "permissions": _console.ExecuteCommand("permissions"); break;
            case "announceui": _console.ExecuteCommand("announceui"); break;
            case "roundstartjobs": _console.ExecuteCommand("roundstartjobs"); break;
            case "callshuttle": OpenSubWindow<AdminShuttleWindow>(); break;
            case "responseforceui": _console.ExecuteCommand("responseforceui"); break;
            case "eventlog": _console.ExecuteCommand("eventlog"); break;
            case "adminlogs": _console.ExecuteCommand("adminlogs"); break;
            case "faxui": _console.ExecuteCommand("faxui"); break;
            case "timetransferpanel": _console.ExecuteCommand("timetransferpanel"); break;
            case "achatwindow": _console.ExecuteCommand("achatwindow"); break;

            case "spawn_entities": _entitySpawning.ToggleWindow(); break;
            case "spawn_tiles": _tileSpawning.ToggleWindow(); break;
            case "spawn_decals": _decalPlacer.ToggleWindow(); break;
            case "load_prototype": LoadPrototypeCommand.LoadPrototype(); break;
            case "load_blueprints": OpenSubWindow<LoadBlueprintsWindow>(); break;

            case "addatmos": OpenSubWindow<AddAtmosWindow>(); break;
            case "addgas": OpenSubWindow<AddGasWindow>(); break;
            case "fillgas": OpenSubWindow<FillGasWindow>(); break;
            case "settemp": OpenSubWindow<SetTemperatureWindow>(); break;

            case "startround": _console.ExecuteCommand("startround"); break;
            case "endround": _console.ExecuteCommand("endround"); break;
            case "restartround": _console.ExecuteCommand("restartround"); break;
            case "restartroundnow": _console.ExecuteCommand("restartroundnow"); break;

            case "shutdown": _console.ExecuteCommand("shutdown"); break;
            case "toggle_ooc": _console.ExecuteCommand("togglechat OOC"); break;
            case "toggle_looc": _console.ExecuteCommand("togglechat LOOC"); break;
            case "toggle_deadchat": _console.ExecuteCommand("togglechat Dead"); break;

            case "panic_toggle": _console.ExecuteCommand("panicbunker"); break;
            case "panic_disable_with_admins": _console.ExecuteCommand("panicbunker_disable_with_admins"); break;
            case "panic_enable_without_admins": _console.ExecuteCommand("panicbunker_enable_without_admins"); break;
            case "panic_count_deadminned": _console.ExecuteCommand("panicbunker_count_deadminned_admins"); break;
            case "panic_show_reason": _console.ExecuteCommand("panicbunker_show_reason"); break;
        }
    }

    private void OpenSubWindow<TWindow>() where TWindow : DefaultWindow, new()
    {
        var window = _typeFactory.CreateInstance<TWindow>();
        window.OpenCentered();
    }

    private void TeleportToObject(string rawNetEnt, string objectType)
    {
        if (!NetEntity.TryParse(rawNetEnt, out var nent))
            return;

        switch (objectType)
        {
            case "maps":
                if (_entityManager.TryGetEntity(nent, out var map) &&
                    _entityManager.TryGetComponent<MapComponent>(map, out var mapComp))
                {
                    _console.ExecuteCommand($"tp 0 0 {mapComp.MapId}");
                }
                break;
            case "stations":
                if (_entityManager.TryGetEntity(nent, out var station))
                {
                    var largestGrid = _entityManager.System<StationSystem>().GetLargestGrid(station.Value);
                    if (largestGrid != null)
                        _console.ExecuteCommand($"tpto {largestGrid.Value}");
                }
                break;
            default:
                _console.ExecuteCommand($"tpto {nent}");
                break;
        }
    }

    private void RefreshObjectsInternal(string selection)
    {
        _objects.Clear();
        switch (selection)
        {
            case "stations":
                _objects.AddRange(_entityManager.System<StationSystem>().GetStationNames());
                break;
            case "maps":
                var mapQuery = _entityManager.AllEntityQueryEnumerator<MapComponent, MetaDataComponent>();
                while (mapQuery.MoveNext(out var uid, out _, out var meta))
                    _objects.Add((meta.EntityName, _entityManager.GetNetEntity(uid)));
                break;
            default:
                _objectType = "grids";
                var gridQuery = _entityManager.AllEntityQueryEnumerator<MapGridComponent, MetaDataComponent>();
                while (gridQuery.MoveNext(out var uid, out _, out var meta))
                    _objects.Add((meta.EntityName, _entityManager.GetNetEntity(uid)));
                break;
        }

        _objects.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase));
    }

    private void OnAdminStatusUpdated() => PushState();
    private void OnBoolCvarChanged(bool _) => PushState();
    private void OnFloatCvarChanged(float _) => PushState();

    private void OnPlayerListChanged(IReadOnlyList<PlayerInfo> players)
    {
        _players = players;
        PushState();
    }

    private void OnOverlayEnabled()
    {
        _overlayEnabled = true;
        PushState();
    }

    private void OnOverlayDisabled()
    {
        _overlayEnabled = false;
        PushState();
    }

    private void PushState()
    {
        var title = Loc.GetString("admin-menu-title");
        var w = new SwkJsonWriter(8192);
        w.StartObject()
            .Prop("type", "state")
            .Prop("view", "admin_menu")
            .Prop("title", title)
            .Property("data").StartObject()
                .Prop("title", title)
                .Prop("playerCount", _playerManager.PlayerCount)
                .Prop("overlayEnabled", _overlayEnabled)
                .Prop("showDisconnected", _showDisconnected)
                .Prop("objectType", _objectType)
                .Prop("canTeleport", _admin.CanCommand("tpto"))
                .Prop("canDelete", _admin.CanCommand("delete"));

        w.Property("adminActions").StartArray();
        WriteAction(w, "banpanel", Loc.GetString("admin-player-actions-window-ban"), "security", CanCmd("banpanel"));
        WriteAction(w, "aghost", Loc.GetString("admin-player-actions-window-admin-ghost"), "visibility", CanCmd("aghost"));
        WriteAction(w, "permissions", Loc.GetString("admin-player-actions-window-permissions"), "lock", CanCmd("permissions"));
        WriteAction(w, "announceui", Loc.GetString("admin-player-actions-window-announce"), "notifications", CanCmd("announceui"));
        WriteAction(w, "roundstartjobs", Loc.GetString("roundstart-jobs-admin-action"), "person", CanCmd("roundstartjobs"));
        WriteAction(w, "callshuttle", Loc.GetString("admin-player-actions-window-shuttle"), "rocket_launch", CanCmd("callshuttle"));
        WriteAction(w, "responseforceui", Loc.GetString("admin-player-actions-window-response-force"), "shield", CanCmd("responseforceui"));
        WriteAction(w, "eventlog", Loc.GetString("admin-player-actions-window-event-log"), "description", CanCmd("eventlog"));
        WriteAction(w, "adminlogs", Loc.GetString("admin-player-actions-window-admin-logs"), "terminal", CanCmd("adminlogs"));
        WriteAction(w, "faxui", Loc.GetString("admin-player-actions-window-admin-fax"), "print", CanCmd("faxui"));
        WriteAction(w, "timetransferpanel", Loc.GetString("admin-player-actions-window-time-transfer"), "timer", CanCmd("timetransferpanel"));
        WriteAction(w, "achatwindow", Loc.GetString("admin-player-actions-window-admin-chat"), "chat", CanCmd("achatwindow"));
        w.EndArray();

        w.Property("adminbusActions").StartArray();
        WriteAction(w, "spawn_entities", Loc.GetString("sandbox-window-spawn-entities-button"), "add", true);
        WriteAction(w, "spawn_tiles", Loc.GetString("sandbox-window-spawn-tiles-button"), "grid_view", true);
        WriteAction(w, "spawn_decals", Loc.GetString("sandbox-window-spawn-decals-button"), "image", true);
        WriteAction(w, "load_prototype", Loc.GetString("load-game-prototype"), "upload", _admin.CanCommand("loadprototype"));
        WriteAction(w, "load_blueprints", Loc.GetString("load-blueprints"), "layers", _admin.CanCommand("loadgrid"));
        w.EndArray();

        w.Property("atmosActions").StartArray();
        WriteAction(w, "addatmos", Loc.GetString("admin-ui-atmos-add"), "sensors", CanCmd("addatmos"));
        WriteAction(w, "addgas", Loc.GetString("admin-ui-atmos-add-gas"), "science", CanCmd("addgas"));
        WriteAction(w, "fillgas", Loc.GetString("admin-ui-atmos-fill-gas"), "bolt", CanCmd("fillgas"));
        WriteAction(w, "settemp", Loc.GetString("admin-ui-atmos-set-temperature"), "tune", CanCmd("settemp"));
        w.EndArray();

        w.Property("roundActions").StartArray();
        WriteAction(w, "startround", Loc.GetString("administration-ui-round-tab-start-round"), "play_arrow", CanCmd("startround"), dangerous: true);
        WriteAction(w, "endround", Loc.GetString("administration-ui-round-tab-end-round"), "pause", CanCmd("endround"), dangerous: true);
        WriteAction(w, "restartround", Loc.GetString("administration-ui-round-tab-restart-round"), "refresh", CanCmd("restartround"), dangerous: true);
        WriteAction(w, "restartroundnow", Loc.GetString("administration-ui-round-tab-restart-round-now"), "bolt", CanCmd("restartroundnow"), dangerous: true);
        w.EndArray();

        w.Property("server").StartObject()
            .Prop("oocEnabled", _cfg.GetCVar(CCVars.OocEnabled))
            .Prop("loocEnabled", _cfg.GetCVar(CCVars.LoocEnabled))
            .Prop("deadChatEnabled", _cfg.GetCVar(CCVars.DeadChatEnabled))
            .Prop("canShutdown", CanCmd("shutdown"))
            .Prop("canToggleChat", CanCmd("togglechat"))
            .Prop("afkTime", _cfg.GetCVar(CCVars.AfkTime).ToString(CultureInfo.InvariantCulture))
            .Prop("adminAfkTime", _cfg.GetCVar(CCVars.AdminAfkTime).ToString(CultureInfo.InvariantCulture))
            .Prop("afkConfirmTimeout", _cfg.GetCVar(CCVars.AfkConfirmTimeout).ToString(CultureInfo.InvariantCulture))
        .EndObject();

        w.Property("panic").StartObject()
            .Prop("enabled", _panicStatus.Enabled)
            .Prop("disableWithAdmins", _panicStatus.DisableWithAdmins)
            .Prop("enableWithoutAdmins", _panicStatus.EnableWithoutAdmins)
            .Prop("countDeadminned", _panicStatus.CountDeadminnedAdmins)
            .Prop("showReason", _panicStatus.ShowReason)
            .Prop("minAccountAge", _panicStatus.MinAccountAgeMinutes)
            .Prop("minOverallMinutes", _panicStatus.MinOverallMinutes)
            .Prop("canPanicBunker", CanCmd("panicbunker"))
        .EndObject();

        w.Property("players").StartArray();
        foreach (var p in _players.OrderBy(x => x.Username, StringComparer.OrdinalIgnoreCase))
        {
            var roleProto = p.RoleProto == null ? null : _prototypeManager.Index(p.RoleProto.Value);
            var roleName = _roles.GetRoleSubtypeLabel(roleProto?.Name ?? RoleTypePrototype.FallbackName, p.Subtype);
            var roleColor = (roleProto?.Color ?? RoleTypePrototype.FallbackColor).ToHexNoAlpha();

            w.StartObject()
                .Prop("username", p.Username)
                .Prop("character", p.CharacterName)
                .Prop("identity", p.IdentityName)
                .Prop("job", p.StartingJob)
                .Prop("role", roleName)
                .Prop("roleColor", roleColor)
                .Prop("antag", p.Antag)
                .Prop("connected", p.Connected)
                .Prop("playtime", p.PlaytimeString)
                .Prop("netEntity", p.NetEntity?.ToString() ?? string.Empty)
            .EndObject();
        }
        w.EndArray();

        w.Property("objects").StartArray();
        foreach (var (name, ent) in _objects)
        {
            w.StartObject()
                .Prop("name", name)
                .Prop("entity", ent.ToString())
            .EndObject();
        }
        w.EndArray();

        w.EndObject().EndObject();
        PushStateJson(w.ToString());
    }

    private bool CanCmd(string command) => _conGroups.CanCommand(command);

    private static void WriteAction(SwkJsonWriter w, string id, string label, string icon, bool allowed, bool dangerous = false)
    {
        w.StartObject()
            .Prop("id", id)
            .Prop("label", label)
            .Prop("icon", icon)
            .Prop("allowed", allowed)
            .Prop("dangerous", dangerous)
        .EndObject();
    }
}
