using System.Numerics;
using Content.Shared.CCVar;
using Content.Shared.Pinpointer;
using Robust.Shared.Configuration;
using Robust.Shared.Maths;

namespace Content.Client._Arcane.SwkWebUI.Windows;

public sealed partial class SwkNavMapBeaconWindow : SwkWindow
{
    [Dependency] private IConfigurationManager _cfg = default!;

    public event Action<NavMapBeaconConfigureBuiMessage>? OnApply;

    public SwkNavMapBeaconWindow() : base("nav_beacon", new Vector2(430, 306), new Vector2(350, 280))
    {
        IoCManager.InjectDependencies(this);
        Title = Loc.GetString("nav-beacon-window-title");
    }

    public void SetBeacon(NavMapBeaconComponent beacon)
    {
        PushStateJson(new SwkJsonWriter(512).StartObject()
            .Prop("type", "state")
            .Prop("view", "nav_beacon")
            .Property("data").StartObject()
                .Prop("text", beacon.Text ?? string.Empty)
                .Prop("enabled", beacon.Enabled)
                .PropColor("color", beacon.Color)
                .Prop("limit", _cfg.GetCVar(CCVars.MaxNameLength))
                .Prop("label", Loc.GetString("nav-beacon-text-label"))
                .Prop("visible", Loc.GetString("nav-beacon-toggle-visible"))
                .Prop("hidden", Loc.GetString("nav-beacon-toggle-invisible"))
                .Prop("apply", Loc.GetString("nav-beacon-button-apply"))
            .EndObject().EndObject().ToString());
    }

    protected override void HandleAction(string action, SwkJsonNode payload)
    {
        if (!IsOpen || action != "apply" || payload.Get("text")?.StringValue is not { } text ||
            text.Length > _cfg.GetCVar(CCVars.MaxNameLength) ||
            payload.Get("enabled") is not { Kind: SwkJsonKind.Bool } enabled ||
            payload.GetString("color") is not { Length: 7 } hex || hex[0] != '#' ||
            !Color.TryFromHex(hex, out var color))
            return;

        OnApply?.Invoke(new NavMapBeaconConfigureBuiMessage(text.Length == 0 ? null : text, enabled.BoolValue, color));
    }
}
