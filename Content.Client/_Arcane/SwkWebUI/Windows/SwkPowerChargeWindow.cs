using System.Numerics;
using Content.Shared.Power;
using Robust.Shared.Maths;

namespace Content.Client._Arcane.SwkWebUI.Windows;

public sealed class SwkPowerChargeWindow : SwkWindow
{
    private bool _spriteRequested;

    public event Action<bool>? OnPowerSwitch;

    public SwkPowerChargeWindow() : base("power_charge", new Vector2(480, 275), new Vector2(430, 255))
    {
    }

    public void InitEntity(EntityUid entity, string title)
    {
        Title = title;
        if (!_spriteRequested)
        {
            _spriteRequested = true;
            Host.RequestEntitySprite("charger", entity, Direction.South);
        }
    }

    public void UpdateState(PowerChargeState state)
    {
        var powerDrawText = Loc.GetString(
            "power-charge-window-power-label",
            ("draw", state.PowerDraw),
            ("max", state.PowerDrawMax));
        var powerGood = MathHelper.CloseTo(state.PowerDraw, state.PowerDrawMax);

        var statusText = Loc.GetString(state.PowerStatus switch
        {
            PowerChargePowerStatus.Off => "power-charge-window-status-off",
            PowerChargePowerStatus.Discharging => "power-charge-window-status-discharging",
            PowerChargePowerStatus.Charging => "power-charge-window-status-charging",
            PowerChargePowerStatus.FullyCharged => "power-charge-window-status-fully-charged",
            _ => "power-charge-window-status-off",
        });

        var statusKind = state.PowerStatus switch
        {
            PowerChargePowerStatus.Off => "off",
            PowerChargePowerStatus.Discharging => "discharging",
            PowerChargePowerStatus.Charging => "charging",
            PowerChargePowerStatus.FullyCharged => "full",
            _ => "off",
        };

        var hasEta = state.EtaSeconds >= 0;
        var etaText = hasEta
            ? Loc.GetString("power-charge-window-eta-value", ("left", TimeSpan.FromSeconds(state.EtaSeconds)))
            : Loc.GetString("power-charge-window-eta-none");

        var w = new SwkJsonWriter(512);
        w.StartObject()
            .Prop("type", "state")
            .Prop("view", "power_charge")
            .Property("data").StartObject()
                .Prop("title", Title ?? string.Empty)
                .Prop("spriteKey", "charger")
                .Prop("on", state.On)
                .Prop("charge", (int) state.Charge)
                .Prop("chargePercentText", (state.Charge / 255f).ToString("P0"))
                .Prop("powerDrawText", powerDrawText)
                .Prop("powerGood", powerGood)
                .Prop("statusText", statusText)
                .Prop("statusKind", statusKind)
                .Prop("hasEta", hasEta)
                .Prop("etaText", etaText)
            .EndObject()
        .EndObject();
        PushStateJson(w.ToString());
    }

    protected override void HandleAction(string action, SwkJsonNode payload)
    {
        if (action == "setPower")
        {
            OnPowerSwitch?.Invoke(payload.GetBool("on", false));
        }
    }
}
