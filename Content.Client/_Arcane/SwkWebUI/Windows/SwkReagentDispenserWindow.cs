using System.Numerics;
using Content.Shared.Chemistry;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Storage;
using Robust.Shared.Prototypes;

namespace Content.Client._Arcane.SwkWebUI.Windows;

public sealed partial class SwkReagentDispenserWindow : SwkWindow
{
    private static readonly string[] DispenseAmounts =
    [
        "1", "5", "10", "15", "20", "25", "30", "40", "50", "60", "100", "120", "MAX",
    ];

    [Dependency] private IEntityManager _entityManager = default!;
    [Dependency] private IPrototypeManager _prototypeManager = default!;

    private readonly List<ReagentInventoryItem> _sortedInventory = [];
    private string _title = string.Empty;
    private string? _lastBeakerSpriteSig;

    public event Action? OnEjectBeaker;
    public event Action? OnClearBeaker;
    public event Action<string>? OnSetAmount;
    public event Action<ItemStorageLocation>? OnDispenseReagent;
    public event Action<ItemStorageLocation>? OnEjectJug;

    public SwkReagentDispenserWindow() : base("chem_dispenser", new Vector2(760, 470), new Vector2(600, 380))
    {
        IoCManager.InjectDependencies(this);
        _title = Loc.GetString("reagent-dispenser-bound-user-interface-title");
        Title = _title;
    }

    public void SetEntity(EntityUid owner)
    {
        if (_entityManager.TryGetComponent<MetaDataComponent>(owner, out var meta))
        {
            _title = meta.EntityName;
            Title = _title;
        }
    }

    public void UpdateState(ReagentDispenserBoundUserInterfaceState state)
    {
        _sortedInventory.Clear();
        _sortedInventory.AddRange(state.Inventory);
        _sortedInventory.Sort((a, b) => string.Compare(a.ReagentLabel, b.ReagentLabel, StringComparison.CurrentCultureIgnoreCase));

        var selectedAmount = state.SelectedDispenseAmount == ReagentDispenserDispenseAmount.Max
            ? "MAX"
            : ((int) state.SelectedDispenseAmount).ToString();

        var hasBeakerSprite = false;
        if (state.OutputContainerEntity is { } outNetEnt &&
            _entityManager.TryGetEntity(outNetEnt, out var outEnt) &&
            !_entityManager.Deleted(outEnt))
        {
            hasBeakerSprite = true;
            var vol = state.OutputContainer?.CurrentVolume.Double() ?? 0d;
            var count = state.OutputContainer?.Reagents?.Count ?? 0;
            var sig = $"{outNetEnt}:{vol:F1}:{count}";
            if (!string.Equals(sig, _lastBeakerSpriteSig, StringComparison.Ordinal))
            {
                _lastBeakerSpriteSig = sig;
                Host.RequestEntitySprite("beaker", outEnt.Value);
            }
        }
        else if (_lastBeakerSpriteSig != null)
        {
            _lastBeakerSpriteSig = null;
            Host.ClearEntitySprite("beaker");
        }

        var w = new SwkJsonWriter(3072);
        w.StartObject()
            .Prop("type", "state")
            .Prop("view", "chem_dispenser")
            .Prop("title", _title)
            .Property("data").StartObject()
                .Prop("title", _title)
                .Prop("selectedAmount", selectedAmount)
                .Prop("beakerSpriteKey", hasBeakerSprite ? "beaker" : string.Empty)
                .Property("amounts").StartArray();
        foreach (var amt in DispenseAmounts)
            w.String(amt);
        w.EndArray()
            .Prop("hasContainer", state.OutputContainer != null)
            .Prop("containerName", state.OutputContainer?.DisplayName ?? string.Empty)
            .Prop("currentVolume", state.OutputContainer?.CurrentVolume.Double() ?? 0d)
            .Prop("maxVolume", state.OutputContainer?.MaxVolume.Double() ?? 0d);

        w.Property("containerReagents").StartArray();
        if (state.OutputContainer?.Reagents != null)
        {
            foreach (var (reagent, qty) in state.OutputContainer.Reagents)
            {
                var found = _prototypeManager.TryIndex(reagent.Prototype, out ReagentPrototype? proto);
                var name = found && proto != null
                    ? proto.LocalizedName
                    : Loc.GetString("reagent-dispenser-window-reagent-name-not-found-text");
                var color = found && proto != null ? proto.SubstanceColor.ToHexNoAlpha() : "#838da4";

                w.StartObject()
                    .Prop("name", name)
                    .Prop("quantity", qty.Double())
                    .Prop("color", color)
                .EndObject();
            }
        }
        w.EndArray();

        w.Property("inventory").StartArray();
        for (var i = 0; i < _sortedInventory.Count; i++)
        {
            var item = _sortedInventory[i];
            w.StartObject()
                .Prop("index", i)
                .Prop("label", item.ReagentLabel)
                .Prop("quantity", item.Quantity.Double())
                .PropColor("color", item.ReagentColor)
            .EndObject();
        }
        w.EndArray();

        w.EndObject().EndObject();
        PushStateJson(w.ToString());
    }

    protected override void HandleAction(string action, SwkJsonNode payload)
    {
        switch (action)
        {
            case "setAmount":
                var amount = payload.GetString("amount");
                if (!string.IsNullOrEmpty(amount))
                    OnSetAmount?.Invoke(amount);
                break;
            case "clear":
                OnClearBeaker?.Invoke();
                break;
            case "ejectBeaker":
                OnEjectBeaker?.Invoke();
                break;
            case "dispense":
                var dIdx = payload.GetInt("index", -1);
                if (dIdx >= 0 && dIdx < _sortedInventory.Count)
                    OnDispenseReagent?.Invoke(_sortedInventory[dIdx].StorageLocation);
                break;
            case "ejectJug":
                var eIdx = payload.GetInt("index", -1);
                if (eIdx >= 0 && eIdx < _sortedInventory.Count)
                    OnEjectJug?.Invoke(_sortedInventory[eIdx].StorageLocation);
                break;
        }
    }
}
