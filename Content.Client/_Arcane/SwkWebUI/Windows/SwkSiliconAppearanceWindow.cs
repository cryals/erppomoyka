using System.Linq;
using System.Numerics;
using Content.Shared.Silicons.Borgs;
using Content.Shared.Silicons.StationAi;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Client._Arcane.SwkWebUI.Windows;

public sealed class SwkSiliconAppearanceWindow : SwkWindow
{
    private readonly HashSet<(string Group, string Item)> _choices = [];
    public event Action<string, string>? Selected;

    public SwkSiliconAppearanceWindow() : base("silicon_appearance", new Vector2(680, 510), new Vector2(410, 310))
    {
    }

    private SwkJsonWriter Begin(string categories, string options)
    {
        return new SwkJsonWriter().StartObject()
            .Prop("type", "state")
            .Prop("view", "silicon_appearance")
            .Property("data").StartObject()
            .Prop("categories", Loc.GetString(categories))
            .Prop("options", Loc.GetString(options));
    }

    public void ShowChassis()
    {
        Title = Loc.GetString("borg-select-type-menu-title");
        HelpGuidebookIds = ["Cyborgs", "Robotics"];
        var prototypes = IoCManager.Resolve<IPrototypeManager>();
        var subtypes = prototypes.EnumeratePrototypes<BorgSubtypePrototype>().ToLookup(item => item.ParentBorgType.Id);
        var writer = Begin("borg-select-type-menu-available", "borg-select-type-menu-information")
            .Prop("confirm", Loc.GetString("borg-select-type-menu-confirm"))
            .Prop("warning", Loc.GetString("borg-select-type-menu-bottom-text"))
            .Prop("hint", Loc.GetString("borg-select-subtype-flavour-text"))
            .Property("groups").StartArray();

        foreach (var type in prototypes.EnumeratePrototypes<BorgTypePrototype>()
                     .OrderBy(item => Loc.GetString($"borg-type-{item.ID}-name")))
        {
            Host.RequestPrototypeSprite(type.DummyPrototype.Id);
            writer.StartObject()
                .Prop("id", type.ID)
                .Prop("name", Loc.GetString($"borg-type-{type.ID}-name"))
                .Prop("description", Loc.GetString($"borg-type-{type.ID}-desc"))
                .Prop("prototype", type.DummyPrototype.Id)
                .Property("items").StartArray();
            foreach (var item in subtypes[type.ID])
            {
                Host.RequestPrototypeSprite(item.DummyPrototype.Id);
                _choices.Add((type.ID, item.ID));
                writer.StartObject()
                    .Prop("id", item.ID)
                    .Prop("name", prototypes.Index<EntityPrototype>(item.DummyPrototype).Name)
                    .Prop("prototype", item.DummyPrototype.Id)
                    .EndObject();
            }

            writer.EndArray().EndObject();
        }

        PushStateJson(writer.EndArray().EndObject().EndObject().ToString());
    }

    public void ShowAi(EntityUid owner, IEntityManager entities)
    {
        Title = Loc.GetString("station-ai-customization-menu");
        var prototypes = IoCManager.Resolve<IPrototypeManager>();
        entities.TryGetComponent<StationAiCoreComponent>(owner, out var core);
        entities.System<SharedStationAiSystem>().TryGetHeld((owner, core), out var ai);
        entities.TryGetComponent<StationAiCustomizationComponent>(ai, out var appearance);
        var writer = Begin("station-ai-customization-categories", "station-ai-customization-options")
            .Property("groups").StartArray();
        foreach (var group in prototypes.EnumeratePrototypes<StationAiCustomizationGroupPrototype>().OrderBy(x => x.ID))
        {
            writer.StartObject().Prop("id", group.ID).Prop("name", Loc.GetString(group.Name));
            if (appearance != null && appearance.ProtoIds.TryGetValue(group, out var selected))
                writer.Prop("selected", selected.Id);
            writer.Property("items").StartArray();
            foreach (var id in group.ProtoIds)
            {
                if (!prototypes.Resolve(id, out var item))
                    continue;

                _choices.Add((group.ID, item.ID));
                writer.StartObject().Prop("id", item.ID).Prop("name", Loc.GetString(item.Name));
                if (item.PreviewBackground != null)
                {
                    Host.RequestIcon($"bg-{item.ID}", item.PreviewBackground);
                    writer.Prop("background", $"bg-{item.ID}");
                }

                var layer = !string.IsNullOrEmpty(item.PreviewKey) && item.LayerData.TryGetValue(item.PreviewKey, out var preview)
                    ? preview
                    : item.LayerData.FirstOrDefault().Value;
                if (layer is { RsiPath: { } path, State: { } state })
                {
                    Host.RequestIcon(item.ID, new SpriteSpecifier.Rsi(new ResPath(path), state));
                    writer.Prop("icon", item.ID);
                }
                writer.EndObject();
            }
            writer.EndArray().EndObject();
        }
        PushStateJson(writer.EndArray().EndObject().EndObject().ToString());
    }

    protected override void HandleAction(string action, SwkJsonNode payload)
    {
        var group = payload.GetString("group");
        var item = payload.GetString("item");
        if (IsOpen && action == "choose" && _choices.Contains((group, item)))
            Selected?.Invoke(group, item);
    }
}
