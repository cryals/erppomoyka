using System.Numerics;
using Content.Shared.Atmos;
using Content.Shared.Atmos.Piping.Unary.Components;

namespace Content.Client._Arcane.SwkWebUI.Windows;

public sealed partial class SwkGasCanisterWindow : SwkWindow
{
    [Dependency] private IEntityManager _entityManager = default!;

    private bool _canisterSpriteRequested;
    private EntityUid? _lastTankEntity;

    public event Action? TankEjectButtonPressed;
    public event Action<float>? ReleasePressureSet;
    public event Action? ReleaseValveCloseButtonPressed;
    public event Action? ReleaseValveOpenButtonPressed;

    public SwkGasCanisterWindow() : base("gas_canister", new Vector2(490, 390), new Vector2(420, 355))
    {
        IoCManager.InjectDependencies(this);
        Title = Loc.GetString("comp-gas-canister-ui-canister-status");
    }

    public void SetOwner(EntityUid owner)
    {
        if (!_canisterSpriteRequested && !_entityManager.Deleted(owner))
        {
            _canisterSpriteRequested = true;
            Host.RequestEntitySprite("canister", owner);
        }
    }

    public void UpdateState(
        string canisterLabel,
        float canisterPressure,
        bool portConnected,
        EntityUid? tankEntity,
        string? tankLabel,
        float tankPressure,
        GasCanisterComponent component)
    {
        Title = canisterLabel;

        var validTank = tankEntity is { } tEnt && !_entityManager.Deleted(tEnt);
        if (validTank)
        {
            if (_lastTankEntity != tankEntity)
            {
                _lastTankEntity = tankEntity;
                Host.RequestEntitySprite("tank", tankEntity!.Value);
            }
        }
        else if (_lastTankEntity != null)
        {
            _lastTankEntity = null;
            Host.ClearEntitySprite("tank");
        }

        var w = new SwkJsonWriter(768);
        w.StartObject()
            .Prop("type", "state")
            .Prop("view", "gas_canister")
            .Prop("title", canisterLabel)
            .Property("data").StartObject()
                .Prop("canisterLabel", canisterLabel)
                .Prop("canisterPressure", canisterPressure)
                .Prop("canisterPressureText", Loc.GetString("comp-gas-canister-ui-pressure", ("pressure", Math.Round(canisterPressure))))
                .Prop("portConnected", portConnected)
                .Prop("portStatusText", Loc.GetString(portConnected ? "comp-gas-canister-ui-port-connected" : "comp-gas-canister-ui-port-disconnected"))
                .Prop("canisterSpriteKey", _canisterSpriteRequested ? "canister" : string.Empty)
                .Prop("hasTank", tankLabel != null)
                .Prop("tankLabel", tankLabel ?? Loc.GetString("comp-gas-canister-ui-holding-tank-label-empty"))
                .Prop("tankPressure", tankPressure)
                .Prop("tankPressureText", Loc.GetString("comp-gas-canister-ui-pressure", ("pressure", Math.Round(tankPressure))))
                .Prop("tankSpriteKey", validTank ? "tank" : string.Empty)
                .Prop("minReleasePressure", component.MinReleasePressure)
                .Prop("maxReleasePressure", component.MaxReleasePressure)
                .Prop("defaultReleasePressure", Atmospherics.OneAtmosphere)
                .Prop("releasePressure", component.ReleasePressure)
                .Prop("valveOpen", component.ReleaseValveOpen)
                .Prop("safetyPressure", component.SafetyPressure)
                .Prop("overpressure", component.Overpressure)
                .Prop("safetyValveOpen", component.SafetyValveOpen)
            .EndObject()
        .EndObject();

        PushStateJson(w.ToString());
    }

    protected override void HandleAction(string action, SwkJsonNode payload)
    {
        switch (action)
        {
            case "setValve":
                if (payload.GetBool("open"))
                    ReleaseValveOpenButtonPressed?.Invoke();
                else
                    ReleaseValveCloseButtonPressed?.Invoke();
                break;
            case "setPressure":
                ReleasePressureSet?.Invoke(payload.GetFloat("pressure"));
                break;
            case "ejectTank":
                TankEjectButtonPressed?.Invoke();
                break;
        }
    }
}
