using System.Linq;
using Content.Client._Arcane.SwkWebUI;
using Content.Shared.Contraband;
using Content.Shared.Toggleable;
using Content.Shared.Weapons.Melee.EnergySword;

namespace Content.Goobstation.Client.Weapons.Melee.EnergySword;

public sealed class SwkSwordWindow : SwkWindow
{
    private readonly IEntityManager _entities = IoCManager.Resolve<IEntityManager>();
    private EntityUid _preview;
    public event Action<Color, bool>? Confirmed;

    public SwkSwordWindow() : base("sword", new Vector2(508, 310), new Vector2(340, 230))
    {
        Title = Loc.GetString("escolorpicker-menu-title");
    }

    public void Setup(EntityUid preview, EnergySwordComponent sword)
    {
        _preview = preview;
        var nt = _entities.TryGetComponent<ContrabandComponent>(preview, out var contraband) &&
            contraband.AllowedDepartments.ToHashSet().Contains("CentralCommand");
        var color = sword.ActivatedColor;
        ShowColor(color);
        PushStateJson(new SwkJsonWriter().StartObject().Prop("type", "state").Prop("view", "sword")
            .Property("data").StartObject().Prop("nt", nt).Prop("cycle", sword.Hacked)
            .Prop("color", color.ToHex()[..7]).Prop("label", Loc.GetString("escolorpicker-color-pick"))
            .Prop("confirm", Loc.GetString("escolorpicker-confirm"))
            .Prop("left", Loc.GetString(nt ? "escolorpicker-menu-flavor-left-nanotrasen" : "escolorpicker-menu-flavor-left-syndicate"))
            .Prop("right", Loc.GetString("escolorpicker-menu-flavor-right")).EndObject().EndObject().ToString());
    }

    private void ShowColor(Color color)
    {
        if (!_entities.TryGetComponent<AppearanceComponent>(_preview, out var appearance))
            return;
        var system = _entities.System<SharedAppearanceSystem>();
        system.SetData(_preview, ToggleableVisuals.Enabled, true, appearance);
        system.SetData(_preview, ToggleableVisuals.Color, color, appearance);
        Host.RequestEntitySprite("blade", _preview);
    }

    protected override void HandleAction(string action, SwkJsonNode payload)
    {
        if (!IsOpen || payload.GetString("color") is not { Length: 7 } hex ||
            hex[0] != '#' || !Color.TryFromHex(hex, out var color))
            return;
        if (action == "preview")
            ShowColor(color);
        if (action == "confirm")
            Confirmed?.Invoke(color, payload.GetBool("cycle"));
    }
}
