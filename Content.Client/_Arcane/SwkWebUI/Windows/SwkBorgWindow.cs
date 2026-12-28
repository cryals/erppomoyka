using System.Numerics;
using Content.Shared.CCVar;
using Content.Shared.NameIdentifier;
using Content.Shared.NameModifier.EntitySystems;
using Content.Shared.Power.EntitySystems;
using Content.Shared.PowerCell;
using Content.Shared.Silicons.Borgs.Components;
using Robust.Shared.Configuration;
using Robust.Shared.Timing;

namespace Content.Client._Arcane.SwkWebUI.Windows;

public sealed partial class SwkBorgWindow : SwkWindow
{
    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IConfigurationManager _config = default!;

    private EntityUid _owner;
    private readonly Dictionary<string, EntityUid> _modules = [];
    private readonly HashSet<EntityUid> _captured = [];
    private EntityUid? _brain;
    private float _remaining;
    private int _charge = -1;
    private bool _hasBattery;

    public event Action? EjectBrain;
    public event Action? EjectBattery;
    public event Action<string>? Rename;
    public event Action<EntityUid>? RemoveModule;

    public SwkBorgWindow() : base("borg", new Vector2(510, 480), new Vector2(360, 280))
    {
        IoCManager.InjectDependencies(this);
        Title = Loc.GetString("borg-ui-menu-title");
    }

    public void SetEntity(EntityUid owner)
    {
        _owner = owner;
        Host.RequestEntitySprite("borg", owner);
        Refresh();
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        _remaining -= args.DeltaSeconds;
        if (_remaining <= 0)
            RefreshCharge(false);
    }

    public void Refresh() => RefreshCharge(true);

    private void RefreshCharge(bool force)
    {
        _remaining = 0.25f;
        if (!_entities.TryGetComponent<BorgChassisComponent>(_owner, out var chassis))
            return;

        var charge = 0;
        var power = _entities.System<PowerCellSystem>();
        var hasBattery = power.HasBattery(_owner);
        if (power.TryGetBatteryFromSlot(_owner, out var cell))
        {
            var (current, capacity) = _entities.System<SharedBatterySystem>().GetCharge(cell.Value.Owner);
            var fraction = capacity > 0 ? current / capacity : 0f;
            charge = (int) MathF.Round(100 * Math.Clamp(fraction, 0f, 1f));
        }

        if (!force && charge == _charge && _hasBattery == hasBattery)
            return;
        _charge = charge;
        _hasBattery = hasBattery;
        var name = _entities.TryGetComponent<NameIdentifierComponent>(_owner, out var identifier)
            ? _entities.System<NameModifierSystem>().GetBaseName(_owner)
            : _entities.GetComponent<MetaDataComponent>(_owner).EntityName;
        _brain = chassis.BrainEntity;
        var w = new SwkJsonWriter().StartObject()
            .Prop("type", "state").Prop("view", "borg")
            .Property("data").StartObject()
            .Prop("name", name)
            .Prop("identifier", identifier?.FullIdentifier)
            .Prop("maxLength", _config.GetCVar(CCVars.MaxNameLength))
            .Prop("charge", charge)
            .Prop("chargeText", Loc.GetString("borg-ui-charge-label", ("charge", charge)))
            .Prop("eject", Loc.GetString("borg-ui-remove-battery"))
            .Prop("hasBattery", hasBattery)
            .Prop("label", Loc.GetString("borg-ui-modules-label"))
            .Prop("count", Loc.GetString("borg-ui-module-counter", ("actual", chassis.ModuleCount), ("max", chassis.MaxModules)));
        if (_brain is { } brain && _entities.TryGetComponent<MetaDataComponent>(brain, out var metadata))
            w.Prop("brain", metadata.EntityName).Prop("brainKey", Sprite(brain));
        else
            w.Prop("brain", Loc.GetString("borg-ui-no-brain"));

        _modules.Clear();
        w.Property("modules").StartArray();
        foreach (var module in chassis.ModuleContainer.ContainedEntities)
        {
            if (!_entities.TryGetComponent<BorgModuleComponent>(module, out var component))
                continue;
            var key = Sprite(module);
            if (!component.DefaultModule)
                _modules[key] = module;
            w.StartObject().Prop("key", key)
                .Prop("name", _entities.GetComponent<MetaDataComponent>(module).EntityName)
                .Prop("removable", !component.DefaultModule).EndObject();
        }
        PushStateJson(w.EndArray().EndObject().EndObject().ToString());
    }

    private string Sprite(EntityUid entity)
    {
        var key = $"borg-{_entities.GetNetEntity(entity).Id}";
        if (_captured.Add(entity))
            Host.RequestEntitySprite(key, entity);
        return key;
    }

    protected override void HandleAction(string action, SwkJsonNode payload)
    {
        if (!IsOpen || !_entities.TryGetComponent<BorgChassisComponent>(_owner, out var chassis))
            return;
        var container = chassis.ModuleContainer;
        switch (action)
        {
            case "brain" when _brain != null && _brain == chassis.BrainEntity:
                EjectBrain?.Invoke();
                break;
            case "battery" when _hasBattery && _entities.System<PowerCellSystem>().HasBattery(_owner):
                EjectBattery?.Invoke();
                break;
            case "rename":
                var name = payload.GetString("name");
                if (!string.IsNullOrWhiteSpace(name) && name.Length <= _config.GetCVar(CCVars.MaxNameLength))
                    Rename?.Invoke(name);
                break;
            case "module" when _modules.TryGetValue(payload.GetString("key"), out var module) &&
                               container.Contains(module):
                RemoveModule?.Invoke(module);
                break;
        }
    }
}
