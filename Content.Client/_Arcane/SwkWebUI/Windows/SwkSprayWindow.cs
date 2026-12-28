using System.Linq;
using System.Numerics;
using Content.Client.SprayPainter;
using Content.Shared.Decals;
using Content.Shared.SprayPainter;
using Content.Shared.SprayPainter.Components;
using Robust.Shared.Prototypes;

namespace Content.Client._Arcane.SwkWebUI.Windows;

public sealed class SwkSprayWindow : SwkWindow
{
    private readonly HashSet<string> _requested = [];
    private SprayPainterSystem? _system;
    private SprayPainterComponent? _component;
    private int _lastTab;
    public event Action<BoundUserInterfaceMessage>? Send;

    public SwkSprayWindow() : base("spray", new Vector2(680, 560), new Vector2(380, 310))
    {
        Title = Loc.GetString("spray-painter-window-title");
    }

    public void Refresh(SprayPainterSystem system, SprayPainterComponent component)
    {
        _system = system;
        _component = component;
        var categories = system.PaintableGroupsByCategory.Where(c => c.Value.Count > 0).OrderBy(c => c.Key).ToArray();
        _lastTab = categories.Length + 1;
        var index = Math.Clamp(component.SelectedTab, 0, _lastTab);
        var w = new SwkJsonWriter(2048).StartObject().Prop("type", "state").Prop("view", "spray")
            .Property("data").StartObject().Prop("index", index)
            .Property("tabs").StartArray();
        foreach (var category in categories)
            w.StartObject().Prop("label", Loc.GetString("spray-painter-tab-category-" + category.Key.ToLowerInvariant())).EndObject();
        w.StartObject().Prop("label", Loc.GetString("spray-painter-tab-category-pipes")).EndObject()
            .StartObject().Prop("label", Loc.GetString("spray-painter-tab-category-decals")).EndObject().EndArray();

        if (index == _lastTab)
            WriteDecals(w, component, system);
        else if (index == categories.Length)
        {
            w.Prop("pipe", component.PickedColor).Property("colors").StartArray();
            foreach (var (key, color) in component.ColorPalette)
            {
                var name = Loc.TryGetString("pipe-painter-color-" + key, out var text) ? text : key;
                w.StartObject().Prop("id", key).Prop("name", name).Prop("color", color.ToHex()).EndObject();
            }
            w.EndArray();
        }
        else
        {
            var groups = categories[index].Value;
            w.Property("groups").StartArray();
            foreach (var group in groups)
            {
                if (!system.PaintableStylesByGroup.TryGetValue(group, out var styles))
                    continue;
                var prefix = group.ToLowerInvariant();
                w.StartObject().Prop("id", group)
                    .Prop("name", groups.Count == 1 ? "" : Loc.GetString("spray-painter-tab-group-" + prefix))
                    .Prop("selected", component.StylesByGroup.GetValueOrDefault(group))
                    .Property("items").StartArray();
                foreach (var (style, proto) in styles)
                {
                    if (_requested.Add("style-" + proto.Id))
                        Host.RequestPrototypeSprite(proto.Id);
                    w.StartObject().Prop("id", style).Prop("prototype", proto.Id)
                        .Prop("name", Loc.GetString($"spray-painter-style-{prefix}-{style.ToLowerInvariant()}")).EndObject();
                }
                w.EndArray().EndObject();
            }
            w.EndArray();
        }

        PushStateJson(w.EndObject().EndObject().ToString());
    }

    private void WriteDecals(SwkJsonWriter w, SprayPainterComponent component, SprayPainterSystem system)
    {
        w.Prop("customLabel", Loc.GetString("spray-painter-use-custom-color"))
            .Prop("snapLabel", Loc.GetString("spray-painter-use-snap-to-tile"))
            .Prop("angleLabel", Loc.GetString("spray-painter-angle-rotation"))
            .Prop("resetLabel", Loc.GetString("spray-painter-angle-rotation-reset"))
            .Prop("angle", component.SelectedDecalAngle)
            .Prop("snap", component.SnapDecals).Prop("picker", component.ColorPickerEnabled)
            .Prop("tint", component.SelectedDecalColor?.ToHex())
            .Prop("selected", component.SelectedDecal.Id)
            .Property("palettes").StartArray();
        foreach (var palette in IoCManager.Resolve<IPrototypeManager>().EnumeratePrototypes<ColorPalettePrototype>())
        {
            w.StartObject().Prop("name", palette.Name).Property("colors").StartArray();
            foreach (var (name, color) in palette.Colors)
                w.StartObject().Prop("name", name).Prop("color", color.ToHex()).EndObject();
            w.EndArray().EndObject();
        }

        w.EndArray().Property("decals").StartArray();
        foreach (var decal in system.Decals)
        {
            if (_requested.Add("decal-" + decal.Name))
                Host.RequestIcon(decal.Name, decal.Sprite);
            w.StartObject().Prop("id", decal.Name).EndObject();
        }
        w.EndArray();
    }

    protected override void HandleAction(string action, SwkJsonNode payload)
    {
        if (!IsOpen || _system == null || _component == null)
            return;
        var id = payload.GetString("id");
        var group = payload.GetString("group");
        var index = payload.GetInt("index", -1);
        switch (action)
        {
            case "tab" when index >= 0 && index <= _lastTab:
                Send?.Invoke(new SprayPainterTabChangedMessage(index, index == _lastTab));
                break;
            case "pipe" when _component.ColorPalette.ContainsKey(id):
                Send?.Invoke(new SprayPainterSetPipeColorMessage(id));
                break;
            case "style" when _system.PaintableStylesByGroup.TryGetValue(group, out var styles) && styles.ContainsKey(id):
                Send?.Invoke(new SprayPainterSetPaintableStyleMessage(group, id));
                break;
            case "decal" when _system.Decals.Any(d => d.Name == id):
                Send?.Invoke(new SprayPainterSetDecalMessage(id));
                break;
            case "angle" when payload.GetInt("angle", 360) is >= -359 and <= 359:
                Send?.Invoke(new SprayPainterSetDecalAngleMessage(payload.GetInt("angle")));
                break;
            case "snap":
                Send?.Invoke(new SprayPainterSetDecalSnapMessage(!_component.SnapDecals));
                break;
            case "picker":
                Send?.Invoke(new SprayPainterSetDecalColorPickerMessage(!_component.ColorPickerEnabled));
                break;
            case "clear":
                Send?.Invoke(new SprayPainterSetDecalColorMessage(null));
                break;
            case "tint" when id.Length is 7 or 9 && id[0] == '#' && Color.TryFromHex(id, out var color):
                Send?.Invoke(new SprayPainterSetDecalColorMessage(color));
                break;
        }
    }
}
