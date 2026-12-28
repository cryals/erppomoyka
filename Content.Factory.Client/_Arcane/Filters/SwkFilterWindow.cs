using Content.Client._Arcane.SwkWebUI;
using Content.Factory.Shared.Filters;
using Content.Shared.Materials;
using Content.Shared.Mobs;
using Robust.Shared.Timing;

namespace Content.Factory.Client._Arcane.Filters;

public sealed class SwkFilterWindow : SwkWindow
{
    private const string View = "factory_filter";

    private Action<string, SwkJsonNode>? _handle;
    private MaterialFilterComponent? _materialFilter;
    private readonly Dictionary<string, string> _materials = [];
    private readonly HashSet<ProtoId<MaterialPrototype>> _whitelist = [];
    private bool _inverted;

    private event Action<BoundUserInterfaceMessage>? OnChange;

    public SwkFilterWindow() : base(View, new Vector2(430, 225), new Vector2(330, 160))
    {
    }

    public static SwkFilterWindow OpenFor(BoundUserInterface owner, Action fallback)
    {
        var window = owner.OpenSwk<SwkFilterWindow>(fallback);
        window.OnChange += owner.SendPredictedMessage;
        return window;
    }

    public void ShowFilter(LabelFilterComponent filter)
    {
        var state = Begin("label")
            .Prop("text", filter.Label)
            .Prop("limit", filter.MaxLength)
            .Prop("placeholder", Loc.GetString("label-filter-placeholder"));

        Show(state, (action, data) =>
        {
            if (action == "text" && data.Get("value")?.StringValue is { } label && label.Length < filter.MaxLength)
                OnChange?.Invoke(new LabelFilterSetLabelMessage(label));
        });
    }

    public void ShowFilter(NameFilterComponent filter)
    {
        var modes = Enum.GetValues<NameFilterMode>();
        var currentMode = filter.Mode;
        var state = Begin("name")
            .Prop("text", filter.Name)
            .Prop("limit", filter.MaxLength)
            .Prop("mode", currentMode.ToString())
            .Property("options").StartArray();

        foreach (var mode in modes)
        {
            state.StartObject()
                .Prop("value", mode.ToString())
                .Prop("label", Loc.GetString($"name-filter-mode-{mode}"))
                .EndObject();
        }

        Show(state.EndArray(), (action, data) =>
        {
            if (data.Get("value")?.StringValue is not { } value)
                return;

            if (action == "text" && value.Length < filter.MaxLength)
                OnChange?.Invoke(new NameFilterSetNameMessage(value));

            if (action != "mode")
                return;

            foreach (var mode in modes)
            {
                if (mode.ToString() == value)
                    OnChange?.Invoke(new NameFilterSetModeMessage(mode));
            }
        });
    }

    public void ShowFilter(MobFilterComponent filter)
    {
        MobState[] states = [MobState.Alive, MobState.Dead, MobState.Critical, MobState.SoftCrit];
        var selectedStates = new HashSet<MobState>(filter.States);
        var state = Begin("mob").Property("options").StartArray();
        foreach (var mob in states)
        {
            state.StartObject()
                .Prop("value", mob.ToString())
                .Prop("label", Loc.GetString($"mob-state-{mob}"))
                .Prop("checked", selectedStates.Contains(mob))
                .EndObject();
        }

        Show(state.EndArray(), (action, data) =>
        {
            if (action != "toggle")
                return;

            foreach (var mob in states)
            {
                if (mob.ToString() == data.GetString("value"))
                    OnChange?.Invoke(new MobFilterToggleMessage(mob));
            }
        });
    }

    public void ShowFilter(StackFilterComponent filter)
    {
        var state = Begin("stack")
            .Prop("min", filter.Min)
            .Prop("size", filter.Size)
            .Prop("first", Loc.GetString("stack-filter-min-stack-size"))
            .Prop("second", Loc.GetString("stack-filter-stack-chunk-size"))
            .Prop("confirm", Loc.GetString("generic-confirm"));

        Show(state, (action, data) =>
        {
            if (!int.TryParse(data.GetString("value"), out var value))
                return;

            if (action == "min" && value >= 1)
                OnChange?.Invoke(new StackFilterSetMinMessage(value));
            else if (action == "size" && value >= 0)
                OnChange?.Invoke(new StackFilterSetSizeMessage(value));
        });
    }

    public void ShowFilter(PressureFilterComponent filter)
    {
        var state = Begin("pressure")
            .Prop("min", filter.Min)
            .Prop("max", filter.Max)
            .Prop("unit", Loc.GetString("units-k-pascal"))
            .Prop("first", Loc.GetString("pressure-filter-min-pressure"))
            .Prop("second", Loc.GetString("pressure-filter-max-pressure"))
            .Prop("confirm", Loc.GetString("generic-confirm"));

        Show(state, (action, data) =>
        {
            var value = data.GetFloat("value", float.NaN);
            if (!float.IsFinite(value) || value < 0)
                return;

            if (action == "min" && value <= filter.Max && value != filter.Min)
                OnChange?.Invoke(new PressureFilterSetMinMessage(value));
            else if (action == "max" && value >= filter.Min && value != filter.Max)
                OnChange?.Invoke(new PressureFilterSetMaxMessage(value));
        });
    }

    public void ShowFilter(MaterialFilterComponent filter)
    {
        Title = "Edit Material Filter";
        SetSize = Vector2.Clamp(new Vector2(430, 440), MinSize, MaxSize);
        _materialFilter = filter;
        var prototypes = IoCManager.Resolve<IPrototypeManager>();
        foreach (var material in prototypes.EnumeratePrototypes<MaterialPrototype>())
        {
            _materials.Add(material.ID, Loc.GetString(material.Name));
            Host.RequestIcon(material.ID, material.Icon);
        }

        _handle = (action, data) =>
        {
            if (action == "invert")
                OnChange?.Invoke(new MaterialFilterInvertMessage());
            else if (action == "toggle" && data.Get("value")?.StringValue is { } id && _materials.ContainsKey(id))
                OnChange?.Invoke(new MaterialFilterToggleMessage(id));
        };
        UpdateMaterials(filter);
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        if (_materialFilter is { } filter && (_inverted != filter.Inverted || !_whitelist.SetEquals(filter.Whitelist)))
            UpdateMaterials(filter);
    }

    private void UpdateMaterials(MaterialFilterComponent filter)
    {
        _inverted = filter.Inverted;
        _whitelist.Clear();
        _whitelist.UnionWith(filter.Whitelist);
        var state = Begin("material").Prop("inverted", _inverted).Property("options").StartArray();
        foreach (var (id, name) in _materials)
        {
            state.StartObject()
                .Prop("value", id)
                .Prop("label", name)
                .Prop("checked", _whitelist.Contains(id))
                .EndObject();
        }

        PushStateJson(state.EndArray().EndObject().EndObject().ToString());
    }

    private SwkJsonWriter Begin(string kind)
    {
        if (kind != "material")
            Title = Loc.GetString($"{kind}-filter-window-title");
        return new SwkJsonWriter(512).StartObject()
            .Prop("type", "state")
            .Prop("view", View)
            .Property("data").StartObject()
            .Prop("kind", kind);
    }

    private void Show(SwkJsonWriter state, Action<string, SwkJsonNode> handle)
    {
        _handle = handle;
        PushStateJson(state.EndObject().EndObject().ToString());
    }

    protected override void HandleAction(string action, SwkJsonNode payload)
    {
        if (IsOpen)
            _handle?.Invoke(action, payload);
    }
}
