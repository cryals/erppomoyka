using System.Numerics;
using Content.Shared.Access;
using Robust.Shared.Prototypes;
using static Content.Shared.Access.Components.AccessOverriderComponent;

namespace Content.Client._Arcane.SwkWebUI.Windows;

/// <summary>
/// Shared SWK access-level configurator window for DoorElectronicsConfigurationMenu
/// and AccessOverriderWindow.
/// </summary>
public abstract class SwkAccessConfigWindowBase : SwkWindow
{
    private readonly string _mode;
    private readonly List<AccessEntry> _levels = new();
    private bool _showPrivilegedIdGrid;
    private string _privilegedIdName = string.Empty;
    private bool _isPrivilegedIdPresent;
    private string _privilegedButtonLabel = string.Empty;
    private string _targetLabel = string.Empty;
    private Color _targetLabelColor = Color.White;
    private string _missingHeader = string.Empty;
    private string _missingText = string.Empty;

    public event Action<List<ProtoId<AccessLevelPrototype>>>? OnSubmitAccess;
    public event Action? OnTogglePrivilegedId;

    protected readonly record struct AccessEntry(string Id, string Name, bool Selected, bool Disabled);

    protected SwkAccessConfigWindowBase(string mode, Vector2 size, Vector2 minSize)
        : base("access_config", size, minSize)
    {
        _mode = mode;
    }

    protected void SetDoorAccessState(
        IPrototypeManager protoManager,
        List<ProtoId<AccessLevelPrototype>> allLevels,
        List<ProtoId<AccessLevelPrototype>> activeLevels)
    {
        var activeSet = new HashSet<string>(StringComparer.Ordinal);
        foreach (var id in activeLevels)
            activeSet.Add(id.Id);

        _levels.Clear();
        foreach (var levelId in allLevels)
        {
            if (!protoManager.Resolve(levelId, out var proto))
                continue;

            _levels.Add(new AccessEntry(proto.ID, proto.GetAccessLevelName(), activeSet.Contains(proto.ID), false));
        }

        _showPrivilegedIdGrid = false;
        _targetLabel = string.Empty;
        _missingHeader = string.Empty;
        _missingText = string.Empty;
        PushState();
    }

    protected void SetOverriderState(
        IPrototypeManager protoManager,
        List<ProtoId<AccessLevelPrototype>> allLevels,
        AccessOverriderBoundUserInterfaceState state)
    {
        _showPrivilegedIdGrid = state.ShowPrivilegedIdGrid;
        _privilegedIdName = state.PrivilegedIdName;
        _isPrivilegedIdPresent = state.IsPrivilegedIdPresent;
        _privilegedButtonLabel = state.IsPrivilegedIdPresent
            ? Loc.GetString("access-overrider-window-eject-button")
            : Loc.GetString("access-overrider-window-insert-button");
        _targetLabel = state.TargetLabel;
        _targetLabelColor = state.TargetLabelColor;

        _missingHeader = string.Empty;
        _missingText = string.Empty;
        if (state.MissingPrivilegesList is { Length: > 0 })
        {
            var names = new List<string>(state.MissingPrivilegesList.Length);
            foreach (var tag in state.MissingPrivilegesList)
            {
                var name = protoManager.TryIndex<AccessLevelPrototype>(tag, out var p) && p.Name != null
                    ? Loc.GetString(p.Name)
                    : Loc.GetString("generic-unknown");
                names.Add(name);
            }

            _missingHeader = state.ShowPrivilegedIdGrid
                ? Loc.GetString("access-overrider-window-missing-privileges")
                : Loc.GetString("access-overrider-window-missing-privileges-no-id");
            _missingText = string.Join(", ", names);
        }

        var enabled = state.IsPrivilegedIdPresent && state.IsPrivilegedIdAuthorized;
        var targetSet = new HashSet<string>(StringComparer.Ordinal);
        if (state.TargetAccessReaderIdAccessList != null)
        {
            foreach (var a in state.TargetAccessReaderIdAccessList)
                targetSet.Add(a.Id);
        }

        var allowedSet = new HashSet<string>(StringComparer.Ordinal);
        if (state.AllowedModifyAccessList != null)
        {
            foreach (var a in state.AllowedModifyAccessList)
                allowedSet.Add(a.Id);
        }

        _levels.Clear();
        foreach (var levelId in allLevels)
        {
            if (!protoManager.Resolve(levelId, out var proto))
                continue;

            var selected = enabled && targetSet.Contains(proto.ID);
            var disabled = !enabled || !allowedSet.Contains(proto.ID);
            _levels.Add(new AccessEntry(proto.ID, proto.GetAccessLevelName(), selected, disabled));
        }

        PushState();
    }

    private void PushState()
    {
        var w = new SwkJsonWriter(2048);
        w.StartObject()
            .Prop("type", "state")
            .Prop("view", "access_config")
            .Property("data").StartObject()
                .Prop("title", Title ?? string.Empty)
                .Prop("mode", _mode)
                .Prop("showPrivilegedIdGrid", _showPrivilegedIdGrid)
                .Prop("privilegedIdName", _privilegedIdName)
                .Prop("isPrivilegedIdPresent", _isPrivilegedIdPresent)
                .Prop("privilegedButtonLabel", _privilegedButtonLabel)
                .Prop("targetLabel", _targetLabel)
                .PropColor("targetLabelColor", _targetLabelColor)
                .Prop("missingHeader", _missingHeader)
                .Prop("missingText", _missingText)
                .Property("levels").StartArray();

        foreach (var l in _levels)
        {
            w.StartObject()
                .Prop("id", l.Id)
                .Prop("name", l.Name)
                .Prop("selected", l.Selected)
                .Prop("disabled", l.Disabled)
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
            case "togglePrivilegedId":
                OnTogglePrivilegedId?.Invoke();
                break;
            case "setAccess":
            {
                var arr = payload.Get("ids")?.ArrayValue;
                var list = new List<ProtoId<AccessLevelPrototype>>();
                if (arr != null)
                {
                    foreach (var item in arr)
                    {
                        if (!string.IsNullOrEmpty(item.StringValue))
                            list.Add(new ProtoId<AccessLevelPrototype>(item.StringValue));
                    }
                }
                OnSubmitAccess?.Invoke(list);
                break;
            }
        }
    }
}

public sealed class SwkDoorElectronicsWindow : SwkAccessConfigWindowBase
{
    public SwkDoorElectronicsWindow()
        : base("door", new Vector2(540, 440), new Vector2(460, 360))
    {
        Title = Loc.GetString("door-electronics-title");
    }

    public void UpdateDoor(
        IPrototypeManager protoManager,
        List<ProtoId<AccessLevelPrototype>> allLevels,
        List<ProtoId<AccessLevelPrototype>> activeLevels)
    {
        SetDoorAccessState(protoManager, allLevels, activeLevels);
    }
}

public sealed class SwkAccessOverriderWindow : SwkAccessConfigWindowBase
{
    public SwkAccessOverriderWindow()
        : base("overrider", new Vector2(560, 490), new Vector2(480, 400))
    {
    }

    public void UpdateOverrider(
        IPrototypeManager protoManager,
        List<ProtoId<AccessLevelPrototype>> allLevels,
        AccessOverriderBoundUserInterfaceState state)
    {
        SetOverriderState(protoManager, allLevels, state);
    }
}
