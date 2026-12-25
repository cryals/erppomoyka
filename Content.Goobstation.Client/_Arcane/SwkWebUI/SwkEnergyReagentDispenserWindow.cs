using System.Numerics;
using Content.Client._Arcane.SwkWebUI;
using Content.Goobstation.Shared.Chemistry;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.FixedPoint;
using Content.Shared.Power.Components;
using Content.Shared.Power.EntitySystems;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Goobstation.Client._Arcane.SwkWebUI;

public sealed partial class SwkEnergyReagentDispenserWindow : SwkWindow
{
    private static readonly string[] DispenseAmounts =
    [
        "1", "5", "10", "15", "20", "25", "30", "40", "50", "60", "100", "120",
    ];

    [Dependency] private IEntityManager _ent = default!;
    [Dependency] private IPrototypeManager _proto = default!;

    private readonly SharedBatterySystem _battery;
    private readonly SharedSolutionContainerSystem _solution;
    private readonly List<ReagentEntry> _reagents = [];

    private EntityUid _owner;
    private EnergyReagentDispenserComponent? _comp;
    private BatteryComponent? _batteryComp;
    private Entity<BatteryComponent?> _batteryEnt;
    private string _title;
    private string? _lastStateSig;
    private string? _lastBeakerSpriteSig;

    public event Action? OnEjectBeaker;
    public event Action? OnClearBeaker;
    public event Action<int>? OnSetAmount;
    public event Action<ProtoId<ReagentPrototype>>? OnDispenseReagent;

    private readonly record struct ReagentEntry(
        ProtoId<ReagentPrototype> Id,
        string Name,
        Color Color,
        int BaseCost);

    public SwkEnergyReagentDispenserWindow() : base("chem_dispenser", new Vector2(760, 480), new Vector2(600, 390))
    {
        IoCManager.InjectDependencies(this);
        _battery = _ent.System<SharedBatterySystem>();
        _solution = _ent.System<SharedSolutionContainerSystem>();
        _title = Loc.GetString("reagent-dispenser-bound-user-interface-title");
        Title = _title;
    }

    public void SetOwner(EntityUid uid, EnergyReagentDispenserComponent comp)
    {
        _owner = uid;
        _comp = comp;
        _ent.TryGetComponent(uid, out _batteryComp);
        _batteryEnt = (uid, _batteryComp);

        if (_ent.TryGetComponent<MetaDataComponent>(uid, out var meta))
        {
            _title = meta.EntityName;
            Title = _title;
        }

        _reagents.Clear();
        foreach (var (id, cost) in comp.Reagents)
        {
            if (!_proto.TryIndex(id, out var proto))
                continue;

            _reagents.Add(new ReagentEntry(id, proto.LocalizedName, proto.SubstanceColor, cost));
        }

        _reagents.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase));
        _lastStateSig = null;
        RefreshState();
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        RefreshState();
    }

    private void RefreshState()
    {
        if (_comp == null || _ent.Deleted(_owner))
            return;

        var selectedAmount = _comp.DispenseAmount;
        var costMultiplier = _comp.EnergyCostMultiplier;
        var charge = _batteryComp != null ? _battery.GetCharge(_batteryEnt) : 0f;
        var chargeInt = (int) MathF.Floor(charge);
        var maxCharge = _batteryComp?.MaxCharge ?? 0f;
        var beaker = _comp.Beaker;

        var hasContainer = false;
        var containerName = string.Empty;
        var curVol = 0d;
        var maxVol = 0d;
        Solution? beakerSolution = null;
        var solHash = 0;

        if (beaker is { } beakerUid && !_ent.Deleted(beakerUid))
        {
            hasContainer = true;
            if (_ent.TryGetComponent<MetaDataComponent>(beakerUid, out var bMeta))
                containerName = bMeta.EntityName;

            if (_solution.TryGetFitsInDispenser(beakerUid, out _, out var sol))
            {
                beakerSolution = sol;
                curVol = sol.Volume.Double();
                maxVol = sol.MaxVolume.Double();
                var hash = new HashCode();
                foreach (var q in sol.Contents)
                {
                    hash.Add(q.Reagent.Prototype);
                    hash.Add(q.Quantity);
                }
                solHash = hash.ToHashCode();
            }

            var spriteSig = $"{beakerUid}:{curVol:F1}:{beakerSolution?.Contents.Count ?? 0}";
            if (!string.Equals(spriteSig, _lastBeakerSpriteSig, StringComparison.Ordinal))
            {
                _lastBeakerSpriteSig = spriteSig;
                Host.RequestEntitySprite("beaker", beakerUid);
            }
        }
        else if (_lastBeakerSpriteSig != null)
        {
            _lastBeakerSpriteSig = null;
            Host.ClearEntitySprite("beaker");
        }

        var stateSig = $"{selectedAmount}|{chargeInt}|{(int) MathF.Round(maxCharge)}|{costMultiplier:F3}|{beaker}|{curVol:F2}|{maxVol:F2}|{solHash}";
        if (string.Equals(stateSig, _lastStateSig, StringComparison.Ordinal))
            return;

        _lastStateSig = stateSig;

        var w = new SwkJsonWriter(3072);
        w.StartObject()
            .Prop("type", "state")
            .Prop("view", "chem_dispenser")
            .Prop("title", _title)
            .Property("data").StartObject()
                .Prop("title", _title)
                .Prop("energyMode", true)
                .Prop("batteryCharge", charge)
                .Prop("batteryMaxCharge", maxCharge)
                .Prop("selectedAmount", selectedAmount.ToString())
                .Prop("beakerSpriteKey", hasContainer ? "beaker" : string.Empty)
                .Property("amounts").StartArray();
        foreach (var amt in DispenseAmounts)
            w.String(amt);
        w.EndArray()
            .Prop("hasContainer", hasContainer)
            .Prop("containerName", containerName)
            .Prop("currentVolume", curVol)
            .Prop("maxVolume", maxVol);

        w.Property("containerReagents").StartArray();
        if (beakerSolution != null)
        {
            foreach (var pair in beakerSolution.Contents)
            {
                var found = _proto.TryIndex(pair.Reagent.Prototype, out ReagentPrototype? proto);
                var name = found && proto != null
                    ? proto.LocalizedName
                    : Loc.GetString("reagent-dispenser-window-reagent-name-not-found-text");
                var color = found && proto != null ? proto.SubstanceColor.ToHexNoAlpha() : "#838da4";

                w.StartObject()
                    .Prop("name", name)
                    .Prop("quantity", pair.Quantity.Double())
                    .Prop("color", color)
                .EndObject();
            }
        }
        w.EndArray();

        w.Property("inventory").StartArray();
        for (var i = 0; i < _reagents.Count; i++)
        {
            var item = _reagents[i];
            var unitCost = MathF.Round(item.BaseCost * costMultiplier * 10f) / 10f;
            w.StartObject()
                .Prop("index", i)
                .Prop("id", item.Id.Id)
                .Prop("label", item.Name)
                .Prop("quantity", 0)
                .Prop("energyCost", unitCost)
                .PropColor("color", item.Color)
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
                if (int.TryParse(payload.GetString("amount"), out var amt))
                    OnSetAmount?.Invoke(amt);
                break;
            case "clear":
                OnClearBeaker?.Invoke();
                break;
            case "ejectBeaker":
                OnEjectBeaker?.Invoke();
                break;
            case "dispense":
                var id = payload.GetString("id");
                if (!string.IsNullOrEmpty(id))
                {
                    OnDispenseReagent?.Invoke(new ProtoId<ReagentPrototype>(id));
                    break;
                }

                var idx = payload.GetInt("index", -1);
                if (idx >= 0 && idx < _reagents.Count)
                    OnDispenseReagent?.Invoke(_reagents[idx].Id);
                break;
        }
    }
}
