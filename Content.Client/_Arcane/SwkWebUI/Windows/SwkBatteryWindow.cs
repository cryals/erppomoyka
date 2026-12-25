using System.Numerics;
using Content.Shared.Power;

namespace Content.Client._Arcane.SwkWebUI.Windows;

public sealed partial class SwkBatteryWindow : SwkWindow
{
    private const float MaxEtaValueMinutes = 60f;
    private const float NotApplicableEtaHighCutoffMinutes = 1000f;
    private const float NotApplicableEtaLowCutoffMinutes = 0.01f;
    private const float PrecisionRoundFactor = 100_000f;

    [Dependency] private IEntityManager _entityManager = default!;
    [Dependency] private ILocalizationManager _loc = default!;

    private string _title = string.Empty;
    private bool _spriteRequested;

    public event Action<bool>? OnInBreaker;
    public event Action<bool>? OnOutBreaker;
    public event Action<float>? OnChargeRate;
    public event Action<float>? OnDischargeRate;

    public SwkBatteryWindow() : base("battery", new Vector2(660, 425), new Vector2(580, 405))
    {
        IoCManager.InjectDependencies(this);
        Title = _title;
    }

    public void SetEntity(EntityUid entity)
    {
        if (_entityManager.TryGetComponent<MetaDataComponent>(entity, out var meta))
        {
            _title = meta.EntityName;
            Title = _title;
        }

        if (!_spriteRequested)
        {
            _spriteRequested = true;
            Host.RequestEntitySprite("smes", entity);
        }
    }

    public void Update(BatteryBuiState msg)
    {
        var inValue = msg.CurrentReceiving;
        var outValue = msg.CurrentSupply;
        var storageDelta = inValue - outValue;
        if (msg.Capacity > 0 && Math.Abs(storageDelta) < msg.Capacity / PrecisionRoundFactor)
            storageDelta = 0f;

        var passthrough = Math.Min(inValue, outValue);
        var chargeCurrent = Math.Max(0f, storageDelta);
        var dischargeCurrent = Math.Max(0f, -storageDelta);

        var etaLabel = _loc.GetString(storageDelta > 0f ? "battery-menu-eta-full" : "battery-menu-eta-empty");
        string etaValue;
        var eff = msg.Efficiency > 0f ? msg.Efficiency : 1f;
        var storageEtaDiff = storageDelta > 0f ? (msg.Capacity - msg.Charge) * (1f / eff) : -msg.Charge;
        var etaTimeMinutes = storageDelta != 0f ? (storageEtaDiff / storageDelta) / 60.0 : double.NaN;
        if (!double.IsFinite(etaTimeMinutes)
            || Math.Abs(etaTimeMinutes) > NotApplicableEtaHighCutoffMinutes
            || Math.Abs(etaTimeMinutes) < NotApplicableEtaLowCutoffMinutes)
        {
            etaValue = _loc.GetString("battery-menu-eta-value-na");
        }
        else
        {
            etaValue = _loc.GetString(
                etaTimeMinutes > MaxEtaValueMinutes ? "battery-menu-eta-value-max" : "battery-menu-eta-value",
                ("minutes", Math.Min(Math.Ceiling(etaTimeMinutes), MaxEtaValueMinutes)));
        }

        var pctRatio = msg.Capacity > 0f ? msg.Charge / msg.Capacity : 0f;
        var storedPercentText = _loc.GetString("battery-menu-stored-percent-value", ("value", pctRatio));
        var storedEnergyText = _loc.GetString("battery-menu-stored-energy-value", ("value", msg.Charge));

        var w = new SwkJsonWriter(1024);
        w.StartObject()
            .Prop("type", "state")
            .Prop("view", "battery")
            .Prop("title", _title)
            .Property("data").StartObject()
                .Prop("title", _title)
                .Prop("smesSpriteKey", _spriteRequested ? "smes" : string.Empty)
                .Prop("charge", msg.Charge)
                .Prop("capacity", msg.Capacity)
                .Prop("chargePercent", Math.Clamp(pctRatio * 100f, 0f, 100f))
                .Prop("storedPercentText", storedPercentText)
                .Prop("storedEnergyText", storedEnergyText)
                .Prop("etaLabel", etaLabel)
                .Prop("etaValue", etaValue)
                .Prop("storageDelta", storageDelta)
                .Prop("canCharge", msg.CanCharge)
                .Prop("canDischarge", msg.CanDischarge)
                .Prop("supplyingNetworkHasPower", msg.SupplyingNetworkHasPower)
                .Prop("loadingNetworkHasPower", msg.LoadingNetworkHasPower)
                .Prop("currentReceiving", inValue)
                .Prop("currentSupply", outValue)
                .Prop("passthrough", passthrough)
                .Prop("inText", FormatPower(inValue))
                .Prop("outText", FormatPower(outValue))
                .Prop("passthroughText", FormatPower(passthrough))
                .Prop("chargeMaxText", FormatPower(msg.MaxChargeRate))
                .Prop("chargeCurrentText", FormatPower(chargeCurrent))
                .Prop("dischargeMaxText", FormatPower(msg.MaxSupply))
                .Prop("dischargeCurrentText", FormatPower(dischargeCurrent))
                .Prop("minMaxChargeRate", msg.MinMaxChargeRate)
                .Prop("maxMaxChargeRate", msg.MaxMaxChargeRate)
                .Prop("maxChargeRate", msg.MaxChargeRate)
                .Prop("minMaxSupply", msg.MinMaxSupply)
                .Prop("maxMaxSupply", msg.MaxMaxSupply)
                .Prop("maxSupply", msg.MaxSupply)
                .Prop("footerLeft", _loc.GetString("battery-menu-footer-left"))
                .Prop("footerRight", _loc.GetString("battery-menu-footer-right"))
            .EndObject()
        .EndObject();

        PushStateJson(w.ToString());
    }

    private string FormatPower(float value)
        => _loc.GetString("battery-menu-power-value", ("value", value));

    protected override void HandleAction(string action, SwkJsonNode payload)
    {
        switch (action)
        {
            case "setInBreaker":
                OnInBreaker?.Invoke(payload.GetBool("on"));
                break;
            case "setOutBreaker":
                OnOutBreaker?.Invoke(payload.GetBool("on"));
                break;
            case "setChargeRate":
                OnChargeRate?.Invoke(payload.GetFloat("rate"));
                break;
            case "setDischargeRate":
                OnDischargeRate?.Invoke(payload.GetFloat("rate"));
                break;
        }
    }
}
