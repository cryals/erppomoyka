using System.Linq;
using System.Numerics;
using Content.Shared.Chemistry;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.FixedPoint;
using Robust.Shared.Prototypes;

namespace Content.Client._Arcane.SwkWebUI.Windows;

public sealed partial class SwkChemMasterWindow : SwkWindow
{
    [Dependency] private IEntityManager _entityManager = default!;
    [Dependency] private IPrototypeManager _prototypeManager = default!;

    private readonly List<ReagentId> _inputReagents = [];
    private readonly List<ReagentId> _bufferReagents = [];
    private string _title;
    private int _labelSeq;
    private string _generatedLabel = string.Empty;

    public event Action? OnInputEject;
    public event Action? OnOutputEject;
    public event Action<ChemMasterMode>? OnSetMode;
    public event Action? OnCycleSort;
    public event Action<ChemMasterDrawSource>? OnSetDrawSource;
    public event Action<uint>? OnSetPillType;
    public event Action<ReagentId, ChemMasterReagentAmount, bool>? OnReagentButtonPressed;
    public event Action<uint, uint, string>? OnCreatePills;
    public event Action<uint, string>? OnCreateBottle;

    public SwkChemMasterWindow() : base("chem_master", new Vector2(760, 580), new Vector2(620, 480))
    {
        IoCManager.InjectDependencies(this);
        _title = Loc.GetString("chem-master-bound-user-interface-title");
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

    public void UpdateState(ChemMasterBoundUserInterfaceState state)
    {
        if (state.UpdateLabel)
        {
            _labelSeq++;
            _generatedLabel = GenerateLabel(state);
        }

        var sortLabel = state.SortingType switch
        {
            ChemMasterSortingType.Alphabetical => Loc.GetString("chem-master-window-sort-type-alphabetical"),
            ChemMasterSortingType.Quantity => Loc.GetString("chem-master-window-sort-type-quantity"),
            ChemMasterSortingType.Latest => Loc.GetString("chem-master-window-sort-type-latest"),
            _ => Loc.GetString("chem-master-window-sort-type-none"),
        };

        // Build sorted buffer list and cache ReagentIds in exact index order
        var sortedBuffer = new List<(ReagentId Id, string Name, Color Color, FixedPoint2 Quantity)>();
        foreach (var (reagent, quantity) in state.BufferReagents)
        {
            _prototypeManager.TryIndex(reagent.Prototype, out ReagentPrototype? proto);
            var name = proto?.LocalizedName ?? Loc.GetString("chem-master-window-unknown-reagent-text");
            var color = proto?.SubstanceColor ?? Color.FromHex("#838da4");
            sortedBuffer.Add((reagent, name, color, quantity));
        }

        switch (state.SortingType)
        {
            case ChemMasterSortingType.Alphabetical:
                sortedBuffer = sortedBuffer.OrderBy(x => x.Name).ToList();
                break;
            case ChemMasterSortingType.Quantity:
                sortedBuffer = sortedBuffer.OrderByDescending(x => x.Quantity).ToList();
                break;
            case ChemMasterSortingType.Latest:
                sortedBuffer.Reverse();
                break;
        }

        _bufferReagents.Clear();
        foreach (var item in sortedBuffer)
            _bufferReagents.Add(item.Id);

        _inputReagents.Clear();
        if (state.InputContainerInfo?.Reagents != null)
        {
            foreach (var r in state.InputContainerInfo.Reagents)
                _inputReagents.Add(r.Reagent);
        }

        var w = new SwkJsonWriter(4096);
        w.StartObject()
            .Prop("type", "state")
            .Prop("view", "chem_master")
            .Prop("title", _title)
            .Property("data").StartObject()
                .Prop("title", _title)
                .Prop("mode", state.Mode == ChemMasterMode.Discard ? "discard" : "transfer")
                .Prop("sortingLabel", sortLabel)
                .Prop("drawSource", state.DrawSource == ChemMasterDrawSource.External ? "external" : "internal")
                .Prop("bufferCurrentVolume", (state.BufferCurrentVolume ?? FixedPoint2.Zero).Double())
                .Prop("bufferMaxVolume", state.BufferMaxVolume.Double())
                .Prop("selectedPillType", state.SelectedPillType)
                .Prop("pillTypesCount", SharedChemMaster.PillTypes)
                .Prop("pillDosageLimit", state.PillDosageLimit)
                .Prop("labelMaxLength", SharedChemMaster.LabelMaxLength)
                .Prop("labelSeq", _labelSeq)
                .Prop("generatedLabel", _generatedLabel)
                .Prop("inputTabLabel", Loc.GetString("chem-master-window-input-tab"))
                .Prop("outputTabLabel", Loc.GetString("chem-master-window-output-tab"));

        w.Property("inputContainer");
        WriteContainerInfo(w, state.InputContainerInfo);

        w.Property("outputContainer");
        WriteContainerInfo(w, state.OutputContainerInfo);

        w.Property("bufferReagents").StartArray();
        for (var i = 0; i < sortedBuffer.Count; i++)
        {
            var r = sortedBuffer[i];
            w.StartObject()
                .Prop("index", i)
                .Prop("name", r.Name)
                .Prop("quantity", r.Quantity.Double())
                .PropColor("color", r.Color)
            .EndObject();
        }
        w.EndArray();

        w.EndObject().EndObject();
        PushStateJson(w.ToString());
    }

    private void WriteContainerInfo(SwkJsonWriter w, ContainerInfo? info)
    {
        if (info == null)
        {
            w.Null();
            return;
        }

        w.StartObject()
            .Prop("displayName", info.DisplayName)
            .Prop("currentVolume", info.CurrentVolume.Double())
            .Prop("maxVolume", info.MaxVolume.Double())
            .Prop("holdsReagents", info.Reagents != null)
            .Prop("holdsEntities", info.Entities != null);

        w.Property("entities").StartArray();
        if (info.Entities != null)
        {
            foreach (var (id, qty) in info.Entities)
            {
                w.StartObject()
                    .Prop("name", id)
                    .Prop("quantity", qty.Double())
                .EndObject();
            }
        }
        w.EndArray();

        w.Property("reagents").StartArray();
        if (info.Reagents != null)
        {
            for (var i = 0; i < info.Reagents.Count; i++)
            {
                var r = info.Reagents[i];
                _prototypeManager.TryIndex(r.Reagent.Prototype, out ReagentPrototype? proto);
                var name = proto?.LocalizedName ?? Loc.GetString("chem-master-window-unknown-reagent-text");
                var color = proto?.SubstanceColor ?? Color.FromHex("#838da4");

                w.StartObject()
                    .Prop("index", i)
                    .Prop("name", name)
                    .Prop("quantity", r.Quantity.Double())
                    .PropColor("color", color)
                .EndObject();
            }
        }
        w.EndArray();

        w.EndObject();
    }

    private string GenerateLabel(ChemMasterBoundUserInterfaceState state)
    {
        if (state.BufferCurrentVolume == 0 && state.DrawSource == ChemMasterDrawSource.Internal ||
            state.InputContainerInfo?.CurrentVolume == 0 && state.DrawSource == ChemMasterDrawSource.External ||
            state.InputContainerInfo?.Reagents == null && state.DrawSource == ChemMasterDrawSource.External)
        {
            return string.Empty;
        }

        var source = state.DrawSource == ChemMasterDrawSource.Internal
            ? state.BufferReagents
            : (IReadOnlyList<ReagentQuantity>?) state.InputContainerInfo?.Reagents ?? [];

        if (source.Count == 0)
            return string.Empty;

        var reagent = source.MinBy(r => r.Quantity).Reagent;
        _prototypeManager.TryIndex(reagent.Prototype, out ReagentPrototype? proto);
        return proto?.LocalizedName ?? string.Empty;
    }

    private static string ClampLabel(string raw)
    {
        var max = (int) SharedChemMaster.LabelMaxLength;
        return raw.Length > max ? raw[..max] : raw;
    }

    private static bool TryParseAmount(string raw, out ChemMasterReagentAmount amount)
    {
        switch (raw.ToLowerInvariant())
        {
            case "1": amount = ChemMasterReagentAmount.U1; return true;
            case "5": amount = ChemMasterReagentAmount.U5; return true;
            case "10": amount = ChemMasterReagentAmount.U10; return true;
            case "15": amount = ChemMasterReagentAmount.U15; return true;
            case "20": amount = ChemMasterReagentAmount.U20; return true;
            case "25": amount = ChemMasterReagentAmount.U25; return true;
            case "30": amount = ChemMasterReagentAmount.U30; return true;
            case "40": amount = ChemMasterReagentAmount.U40; return true;
            case "50": amount = ChemMasterReagentAmount.U50; return true;
            case "60": amount = ChemMasterReagentAmount.U60; return true;
            case "100": amount = ChemMasterReagentAmount.U100; return true;
            case "120": amount = ChemMasterReagentAmount.U120; return true;
            case "all": amount = ChemMasterReagentAmount.All; return true;
            default: amount = ChemMasterReagentAmount.U1; return false;
        }
    }

    protected override void HandleAction(string action, SwkJsonNode payload)
    {
        switch (action)
        {
            case "ejectInput":
                OnInputEject?.Invoke();
                break;
            case "ejectOutput":
                OnOutputEject?.Invoke();
                break;
            case "setMode":
                var mode = payload.GetString("mode") == "discard"
                    ? ChemMasterMode.Discard
                    : ChemMasterMode.Transfer;
                OnSetMode?.Invoke(mode);
                break;
            case "cycleSort":
                OnCycleSort?.Invoke();
                break;
            case "setDrawSource":
                var src = payload.GetString("source") == "external"
                    ? ChemMasterDrawSource.External
                    : ChemMasterDrawSource.Internal;
                OnSetDrawSource?.Invoke(src);
                break;
            case "setPillType":
                var pillType = payload.GetUInt("pillType");
                if (pillType < SharedChemMaster.PillTypes)
                    OnSetPillType?.Invoke(pillType);
                break;
            case "reagentTransfer":
                var isBuffer = payload.GetBool("isBuffer");
                var index = payload.GetInt("index", -1);
                if (!TryParseAmount(payload.GetString("amount"), out var amt))
                    break;
                var list = isBuffer ? _bufferReagents : _inputReagents;
                if (index >= 0 && index < list.Count)
                    OnReagentButtonPressed?.Invoke(list[index], amt, isBuffer);
                break;
            case "createPills":
                var pDosage = payload.GetUInt("dosage");
                var pCount = payload.GetUInt("count");
                var pLabel = ClampLabel(payload.GetString("label"));
                OnCreatePills?.Invoke(pDosage, pCount, pLabel);
                break;
            case "createBottle":
                var bDosage = payload.GetUInt("dosage");
                var bLabel = ClampLabel(payload.GetString("label"));
                OnCreateBottle?.Invoke(bDosage, bLabel);
                break;
        }
    }
}
