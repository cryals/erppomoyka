using System.Linq;
using System.Numerics;
using Content.Shared.Crayon;
using Content.Shared.Decals;

namespace Content.Client._Arcane.SwkWebUI.Windows;

public sealed class SwkCrayonWindow : SwkWindow
{
    private readonly Dictionary<string, string> _decals = new();
    private CrayonBoundUserInterfaceState? _state;
    private int _sequence;
    private string? _drawn;
    public event Action<string>? Selected;
    public event Action<Color>? ColorSelected;

    public SwkCrayonWindow() : base("crayon", new Vector2(454, 520), new Vector2(332, 260))
    {
        Title = Loc.GetString("crayon-window-title");
    }

    public void Populate(IEnumerable<DecalPrototype> decals, CrayonBoundUserInterfaceState? state)
    {
        _decals.Clear();
        foreach (var decal in decals.OrderBy(d => d.ID))
        {
            var category = decal.Tags.Count > 1 && decal.Tags[1].StartsWith("crayon-", StringComparison.Ordinal)
                ? decal.Tags[1][7..] : "random";
            _decals[decal.ID] = category;
            Host.RequestIcon(decal.ID, decal.Sprite);
        }
        Update(state);
    }

    public void Advance(string drawn)
    {
        _sequence++;
        _drawn = drawn;
        Update(_state);
    }

    public void Update(CrayonBoundUserInterfaceState? state)
    {
        _state = state;
        var writer = new SwkJsonWriter().StartObject().Prop("type", "state").Prop("view", "crayon")
            .Property("data").StartObject()
            .Prop("selected", state?.Selected)
            .Prop("editable", state?.SelectableColor == true)
            .Prop("color", (state?.Color ?? Color.White).ToHex()[..7])
            .Prop("placeholder", Loc.GetString("crayon-window-placeholder"))
            .Prop("sequence", _sequence).Prop("drawn", _drawn)
            .Property("groups").StartArray();
        foreach (var group in _decals.GroupBy(pair => pair.Value).OrderBy(g => g.Key == "random").ThenBy(g => g.Key))
        {
            writer.StartObject().Prop("name", Loc.GetString("crayon-category-" + group.Key))
                .Property("items").StartArray();
            foreach (var item in group)
                writer.StartObject().Prop("id", item.Key).EndObject();
            writer.EndArray().EndObject();
        }
        PushStateJson(writer.EndArray().EndObject().EndObject().ToString());
    }

    protected override void HandleAction(string action, SwkJsonNode payload)
    {
        if (!IsOpen)
            return;
        var value = payload.GetString("value");
        if (action == "decal" && _decals.ContainsKey(value))
            Selected?.Invoke(value);
        if (action == "color" && _state?.SelectableColor == true && value.Length == 7 &&
            value[0] == '#' && Color.TryFromHex(value, out var color))
            ColorSelected?.Invoke(color);
    }
}
