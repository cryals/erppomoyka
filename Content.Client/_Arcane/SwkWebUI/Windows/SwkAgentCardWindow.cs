using System.Numerics;
using Content.Shared.Access.Components;
using Content.Shared.CCVar;
using Content.Shared.StatusIcon;
using Content.Trauma.Common.NanoChat;
using Robust.Shared.Configuration;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Client._Arcane.SwkWebUI.Windows;

public sealed partial class SwkAgentCardWindow : SwkWindow
{
    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IConfigurationManager _config = default!;

    private EntityUid _owner;
    private readonly HashSet<string> _requested = [];
    private readonly Dictionary<string, ProtoId<JobIconPrototype>> _allowed = new();
    private readonly List<JobIconGroupPrototype> _groups = [];

    public event Action<string>? OnNameChanged;
    public event Action<string>? OnJobChanged;
    public event Action<uint>? OnSetNumber;
    public event Action<ProtoId<JobIconPrototype>>? OnJobIconChanged;

    public SwkAgentCardWindow() : base("agent_card", new Vector2(570, 465), new Vector2(355, 260))
    {
        IoCManager.InjectDependencies(this);
        Title = Loc.GetString("agent-id-ui-menu-title");
    }

    public void SetOwner(EntityUid owner, IReadOnlyList<ProtoId<JobIconGroupPrototype>> groups)
    {
        _owner = owner;
        foreach (var groupId in groups)
        {
            if (_prototypes.TryIndex(groupId, out var group))
                _groups.Add(group);
        }
    }

    private string Sprite(string key, SpriteSpecifier icon)
    {
        if (_requested.Add(key))
            Host.RequestIcon(key, icon);
        return key;
    }

    public void Refresh(IdCardComponent card)
    {
        var number = _entities.TryGetComponent<NanoChatCardComponent>(_owner, out var nano)
            ? nano.Number : null;
        var writer = new SwkJsonWriter().StartObject()
            .Prop("type", "state").Prop("view", "agent_card")
            .Property("data").StartObject()
            .Prop("name", card.FullName ?? "")
            .Prop("job", card.LocalizedJobTitle ?? "")
            .Prop("number", number?.ToString("D4") ?? "")
            .Prop("maxName", _config.GetCVar(CCVars.MaxNameLength))
            .Prop("maxJob", _config.GetCVar(CCVars.MaxIdJobLength))
            .Prop("settings", Loc.GetString("agent-id-ui-tab-settings"))
            .Prop("icons", Loc.GetString("agent-id-ui-tab-job-icons"))
            .Prop("nameLabel", Loc.GetString("agent-id-ui-input-name"))
            .Prop("jobLabel", Loc.GetString("agent-id-ui-input-job"))
            .Prop("numberLabel", Loc.GetString("agent-id-card-current-number"))
            .Prop("os", Loc.GetString("agent-id-ui-os"))
            .Prop("flavor", Loc.GetString("agent-id-ui-os-flavor"))
            .Prop("footer", Loc.GetString("agent-id-ui-footer-flavor-left"))
            .Prop("version", Loc.GetString("agent-id-ui-footer-flavor-right"))
            .Prop("selected", card.JobIcon.Id);
        if (_prototypes.TryIndex(card.JobIcon, out var current))
            writer.Prop("sprite", Sprite($"job-{current.ID}", current.Icon));

        _allowed.Clear();
        writer.Property("groups").StartArray();
        foreach (var group in _groups)
        {
            writer.StartObject()
                .Prop("label", Loc.GetString(group.GroupName))
                .Prop("sprite", Sprite($"group-{group.ID}", group.Sprite))
                .Property("icons").StartArray();
            foreach (var id in group.Icons)
            {
                if (!_prototypes.TryIndex(id, out var icon))
                    continue;

                _allowed[id.Id] = id;
                writer.StartObject()
                    .Prop("id", id.Id)
                    .Prop("label", Loc.GetString(icon.JobName))
                    .Prop("sprite", Sprite($"job-{id.Id}", icon.Icon))
                    .EndObject();
            }
            writer.EndArray().EndObject();
        }
        PushStateJson(writer.EndArray().EndObject().EndObject().ToString());
    }

    protected override void HandleAction(string action, SwkJsonNode payload)
    {
        if (!IsOpen || payload.Get("value")?.StringValue is not { } value)
            return;

        switch (action)
        {
            case "name" when value.Length <= _config.GetCVar(CCVars.MaxNameLength):
                OnNameChanged?.Invoke(value);
                break;
            case "job" when value.Length <= _config.GetCVar(CCVars.MaxIdJobLength):
                OnJobChanged?.Invoke(value);
                break;
            case "number" when value.Length <= 4 && uint.TryParse(value, out var number) && number > 0:
                OnSetNumber?.Invoke(number);
                break;
            case "icon" when _allowed.TryGetValue(value, out var id):
                OnJobIconChanged?.Invoke(id);
                break;
        }
    }
}
