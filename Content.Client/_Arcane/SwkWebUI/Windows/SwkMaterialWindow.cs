using System.Linq;
using System.Numerics;
using Content.Client.Materials;
using Content.Client.Materials.UI;
using Content.Shared.Materials;
using Content.Shared.Materials.OreSilo;
using Robust.Client.UserInterface;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client._Arcane.SwkWebUI.Windows;

public abstract partial class SwkMaterialWindow : SwkWindow
{
    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;

    private readonly MaterialStorageSystem _storage;
    private readonly HashSet<string> _icons = [];
    private EntityUid _owner;
    private float _remaining;
    private Dictionary<ProtoId<MaterialPrototype>, int> _materials = [];
    private bool _canEject;
    private bool _linked;

    private readonly string _view;
    protected IEntityManager Entities => _entities;
    protected IPrototypeManager Prototypes => _prototypes;
    protected MaterialStorageSystem Storage => _storage;
    protected EntityUid Device => _owner;

    protected virtual bool DeviceChanged() => false;
    protected abstract void WriteDevice(SwkJsonWriter writer);
    protected abstract void HandleDeviceAction(string action, SwkJsonNode payload);

    protected SwkMaterialWindow(string view) : base(view, new Vector2(760, 500), new Vector2(440, 320))
    {
        IoCManager.InjectDependencies(this);
        _storage = _entities.System<MaterialStorageSystem>();
        _view = view;
    }

    public void SetEntity(EntityUid owner)
    {
        _owner = owner;
        Refresh(true);
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        _remaining -= args.DeltaSeconds;
        if (_remaining <= 0f)
            Refresh(false);
    }

    protected void Refresh(bool force)
    {
        _remaining = 0.2f;
        var materials = _storage.GetStoredMaterials(_owner);
        var canEject = _entities.TryGetComponent<MaterialStorageComponent>(_owner, out var storage) && storage.CanEjectStoredMaterials;
        var linked = _entities.TryGetComponent<OreSiloClientComponent>(_owner, out var client) && client.Silo != null;
        if (!force && !DeviceChanged() && _canEject == canEject && _linked == linked && materials.Count == _materials.Count &&
            materials.All(pair => _materials.TryGetValue(pair.Key, out var value) && value == pair.Value))
            return;

        _materials = materials;
        _canEject = canEject;
        _linked = linked;
        var w = new SwkJsonWriter(1024).StartObject()
            .Prop("type", "state")
            .Prop("view", _view)
            .Property("data").StartObject()
            .Prop("siloLinked", linked);
        WriteDevice(w);
        SwkMaterialList.Write(w, materials, canEject, _prototypes, _storage, RequestIcon);
        PushStateJson(w.EndObject().EndObject().ToString());
    }

    private string RequestIcon(string key, SpriteSpecifier icon)
    {
        if (_icons.Add(key))
            Host.RequestIcon(key, icon);
        return key;
    }

    protected override void HandleAction(string action, SwkJsonNode payload)
    {
        if (!IsOpen)
            return;

        HandleDeviceAction(action, payload);
        if (action != "ejectMaterial" || !_canEject ||
            payload.Get("sheets") is not { Kind: SwkJsonKind.Number, NumberValue: 1 or 5 or 10 } count)
            return;

        var material = payload.GetString("material");
        if (!_materials.TryGetValue(material, out var volume) || !_prototypes.TryIndex<MaterialPrototype>(material, out var proto) ||
            volume < _storage.GetSheetVolume(proto) * count.NumberValue)
            return;

        UserInterfaceManager.GetUIController<MaterialStorageUIController>()
            .SendLatheEjectMessage(_owner, material, (int) count.NumberValue);
    }
}
