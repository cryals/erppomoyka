using System.Linq;
using System.Numerics;
using Content.Shared.Bed.Cryostorage;
using Content.Shared.SmartFridge;

namespace Content.Client._Arcane.SwkWebUI.Windows;

public sealed class SwkRetrievalWindow : SwkWindow
{
    private readonly Dictionary<string, Action> _actions = new();
    private readonly Dictionary<string, EntityUid> _icons = new();
    private int _revision;

    public SwkRetrievalWindow() : base("retrieval", new Vector2(460, 510), new Vector2(340, 250))
    {
    }

    private SwkJsonWriter Start()
    {
        _actions.Clear();
        return new SwkJsonWriter().StartObject().Prop("type", "state").Prop("view", "retrieval")
            .Property("data").StartObject().Prop("revision", ++_revision);
    }

    public void ShowFridge(SmartFridgeComponent fridge, IEntityManager entities,
        Action<SmartFridgeEntry> dispense, Action<SmartFridgeEntry> remove)
    {
        Title = Loc.GetString("smart-fridge-component-title");
        var w = Start().Prop("placeholder", Loc.GetString("smart-fridge-component-search-filter"))
            .Prop("flavor", Loc.GetString(fridge.FlavorText))
            .Prop("version", Loc.GetString("vending-machine-flavor-right"))
            .Property("items").StartArray();
        foreach (var item in fridge.Entries)
        {
            var id = _actions.Count.ToString();
            fridge.ContainedEntries.TryGetValue(item, out var items);
            var amount = items?.Count ?? 0;
            w.StartObject().Prop("id", id).Prop("empty", amount == 0)
                .Prop("label", Loc.GetString("smart-fridge-list-item", ("item", item.Name), ("amount", amount)));
            if (items is { Count: > 0 })
            {
                var representative = entities.GetEntity(items.First());
                var key = $"fridge-{representative}";
                if (representative.IsValid())
                {
                    if (_icons.TryAdd(key, representative))
                        Host.RequestEntitySprite(key, representative);
                    w.Prop("sprite", key);
                }
                _actions.Add(id, () => dispense(item));
            }
            else
                _actions.Add(id, () => remove(item));
            w.EndObject();
        }
        PushStateJson(w.EndArray().EndObject().EndObject().ToString());
    }

    public void ShowCryo(CryostorageBuiState state, Action<CryostorageRemoveItemBuiMessage> send)
    {
        Title = Loc.GetString("cryostorage-ui-window-title");
        var w = Start().Prop("empty", Loc.GetString("cryostorage-ui-label-no-bodies"))
            .Prop("remove", Loc.GetString("cryostorage-ui-button-remove"))
            .Property("people").StartArray();
        foreach (var player in state.PlayerData)
        {
            var entity = player.PlayerEnt;
            w.StartObject().Prop("id", entity.Id.ToString()).Prop("name", player.PlayerName)
                .Property("slots").StartArray();
            foreach (var (slotId, slotName, itemName) in player.ItemSlots)
            {
                var name = Loc.TryGetString($"cryostorage-ui-slot-{slotId}", out var localized) ? localized : slotName;
                AddSlot(slotId, name, itemName, CryostorageRemoveItemBuiMessage.RemovalType.Inventory);
            }
            foreach (var (hand, held) in player.HeldItems)
                AddSlot(hand, Loc.GetString("cryostorage-ui-filler-hand"), held, CryostorageRemoveItemBuiMessage.RemovalType.Hand);
            w.EndArray().EndObject();

            void AddSlot(string key, string label, string item, CryostorageRemoveItemBuiMessage.RemovalType type)
            {
                var id = _actions.Count.ToString();
                _actions.Add(id, () => send(new CryostorageRemoveItemBuiMessage(entity, key, type)));
                w.StartObject().Prop("id", id).Prop("label", label).Prop("item", item).EndObject();
            }
        }
        PushStateJson(w.EndArray().EndObject().EndObject().ToString());
    }

    protected override void HandleAction(string action, SwkJsonNode payload)
    {
        if (IsOpen && action == "retrieve" && payload.GetInt("revision", -1) == _revision &&
            _actions.TryGetValue(payload.GetString("id"), out var run))
            run();
    }
}
