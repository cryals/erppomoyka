using System.Linq;
using Content.Client.Construction;
using Content.Client.Construction.UI;
using Content.Shared.Construction.Components;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Materials;
using Robust.Shared.Prototypes;

namespace Content.Client._Arcane.SwkWebUI.Windows;

public sealed class SwkFlatpackWindow : SwkMaterialWindow
{
    private EntityUid? _board;
    private bool _packing;
    private bool _canPack;
    private string? _sprite;

    public event Action? Pack;

    public SwkFlatpackWindow() : base("flatpack")
    {
        Title = Loc.GetString("flatpacker-ui-title");
    }

    private EntityUid? Board(FlatpackCreatorComponent component)
    {
        return Entities.System<ItemSlotsSystem>().TryGetSlot(Device, component.SlotId, out var slot)
            ? slot.Item
            : null;
    }

    protected override bool DeviceChanged()
    {
        return !Entities.TryGetComponent<FlatpackCreatorComponent>(Device, out var component)
            ? _board != null
            : _packing != component.Packing || _board != Board(component);
    }

    protected override void WriteDevice(SwkJsonWriter w)
    {
        Entities.TryGetComponent<FlatpackCreatorComponent>(Device, out var component);
        _board = component == null ? null : Board(component);
        _packing = component?.Packing == true;
        _canPack = false;
        var system = Entities.System<FlatpackSystem>();
        var sprite = FlatpackCreatorMenu.NoBoardEffectId.Id;
        var name = Loc.GetString("flatpacker-ui-no-board-label");
        w.Prop("materialsTitle", Loc.GetString("flatpacker-ui-materials-label"))
            .Prop("pack", Loc.GetString("flatpacker-ui-pack-button"));
        if (component != null && _board is { } board &&
            system.TryGetFlatpackResultPrototype(board, out var prototype) &&
            system.TryGetFlatpackCreationCost((Device, component), board, out var costs))
        {
            name = Prototypes.Index<EntityPrototype>(prototype).Name;
            sprite = prototype.Value.Id;
            _canPack = !_packing && Storage.CanChangeMaterialAmount(Device, costs);
            w.Prop("costTitle", Loc.GetString("flatpacker-ui-cost-label")).Property("costs").StartArray();
            foreach (var (id, amount) in costs.OrderBy(pair => pair.Value))
            {
                var material = Prototypes.Index<MaterialPrototype>(id);
                var count = -(float) amount / Math.Max(1, Storage.GetSheetVolume(material));
                w.StartObject().Prop("name", Loc.GetString(material.Name))
                    .Prop("amount", Loc.GetString("lathe-menu-material-amount",
                        ("amount", count), ("unit", Loc.GetString(material.Unit)))).EndObject();
            }
            w.EndArray();
        }
        else if (_board != null)
            name = Loc.GetString("flatpacker-ui-board-invalid-label").Replace("[color=red]", "").Replace("[/color]", "");
        else
            w.Prop("hint", Loc.GetString("flatpacker-ui-insert-board"));

        if (sprite != _sprite)
        {
            _sprite = sprite;
            Host.RequestPrototypeSprite(sprite);
        }

        w.Prop("sprite", sprite).Prop("name", name).Prop("enabled", _canPack).Prop("packing", _packing);
    }

    protected override void HandleDeviceAction(string action, SwkJsonNode payload)
    {
        if (action == "pack" && _canPack && !DeviceChanged())
            Pack?.Invoke();
    }
}
