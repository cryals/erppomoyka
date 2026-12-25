using System.Numerics;
using Content.Client.VendingMachines;
using Content.Shared.Labels.Components;
using Content.Shared.Power.EntitySystems;
using Content.Shared.VendingMachines;
using Content.Shared.VendingMachines.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client._Arcane.SwkWebUI.Windows;

public sealed partial class SwkVendingWindow : SwkWindow
{
    private const float LivePollIntervalSeconds = 0.10f;

    [Dependency] private IEntityManager _entityManager = default!;
    [Dependency] private IPrototypeManager _prototypeManager = default!;
    [Dependency] private IComponentFactory _componentFactory = default!;
    [Dependency] private ILocalizationManager _loc = default!;

    private readonly SharedPowerReceiverSystem _power;
    private readonly VendingMachineSystem _vending;
    private EntityUid _owner;
    private string? _lastStateJson;
    private float _pollTimer;

    public event Action<int>? OnEjectIndex;

    public SwkVendingWindow() : base("vending", new Vector2(490, 620), new Vector2(390, 420))
    {
        IoCManager.InjectDependencies(this);
        _power = _entityManager.System<SharedPowerReceiverSystem>();
        _vending = _entityManager.System<VendingMachineSystem>();
    }

    public void SetEntity(EntityUid owner)
    {
        _owner = owner;
        if (_entityManager.TryGetComponent<MetaDataComponent>(owner, out var meta))
            Title = meta.EntityName;
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);

        if (_owner == EntityUid.Invalid || _entityManager.Deleted(_owner))
            return;

        _pollTimer += args.DeltaSeconds;
        if (_pollTimer < LivePollIntervalSeconds)
            return;

        _pollTimer = 0f;
        var enabled = _entityManager.TryGetComponent(_owner, out VendingMachineEjectComponent? eject) && !eject.Ejecting;
        var inventory = _vending.GetAllInventory(_owner);
        UpdateInventory(inventory, enabled);
    }

    public void UpdateInventory(List<VendingMachineInventoryEntry> inventory, bool enabled)
    {
        var title = _entityManager.TryGetComponent<MetaDataComponent>(_owner, out var meta)
            ? meta.EntityName
            : "Vending Machine";
        Title = title;

        var status = ResolveStatus();
        var w = new SwkJsonWriter(2048);
        w.StartObject()
            .Prop("type", "state")
            .Prop("view", "vending")
            .Prop("title", title)
            .Property("data").StartObject()
                .Prop("title", title)
                .Prop("enabled", enabled)
                .Prop("status", status)
                .Property("items").StartArray();

        for (var i = 0; i < inventory.Count; i++)
        {
            var entry = inventory[i];
            if (!_prototypeManager.Resolve(entry.ID, out var proto))
                continue;

            var name = proto.Name;
            if (proto.TryComp<LabelComponent>(out var label, _componentFactory) && label.LocalizedLabel is { } locId)
            {
                name = _loc.GetString("comp-label-format",
                    ("baseName", name),
                    ("label", _loc.GetString(locId)));
            }

            Host.RequestPrototypeSprite(proto.ID);

            var category = entry.Type switch
            {
                InventoryType.Contraband => "contraband",
                InventoryType.Emagged => "emagged",
                _ => "regular",
            };

            w.StartObject()
                .Prop("index", i)
                .Prop("type", (int) entry.Type)
                .Prop("category", category)
                .Prop("id", proto.ID)
                .Prop("name", name)
                .Prop("amount", entry.Amount)
                .Prop("spriteCached", SwkSpriteCaptureControl.TryGetProtoPng(proto.ID, out _))
            .EndObject();
        }

        w.EndArray().EndObject().EndObject();
        var json = w.ToString();
        if (!string.Equals(json, _lastStateJson, StringComparison.Ordinal))
        {
            _lastStateJson = json;
            PushStateJson(json);
        }
    }

    protected override void HandleAction(string action, SwkJsonNode payload)
    {
        if (action == "eject")
            OnEjectIndex?.Invoke(payload.GetInt("index", -1));
    }

    private string ResolveStatus()
    {
        if (_entityManager.TryGetComponent<VendingMachineComponent>(_owner, out var vend) && vend.Broken)
            return "broken";

        if (_entityManager.TryGetComponent<VendingMachineEjectComponent>(_owner, out var eject))
        {
            if (eject.Ejecting)
                return "busy";
            if (eject.Denying)
                return "denied";
        }

        if (!_power.IsPowered(_owner))
            return "off";

        return "ready";
    }
}
