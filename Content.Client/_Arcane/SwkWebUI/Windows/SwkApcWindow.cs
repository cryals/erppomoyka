using System.Numerics;
using Content.Shared.APC;

namespace Content.Client._Arcane.SwkWebUI.Windows;

public sealed partial class SwkApcWindow : SwkWindow
{
    [Dependency] private IEntityManager _entityManager = default!;

    private bool _hasAccess;
    private ApcBoundInterfaceState? _lastState;
    private string _title;

    public event Action? OnBreaker;

    public SwkApcWindow() : base("apc", new Vector2(450, 265), new Vector2(360, 235))
    {
        IoCManager.InjectDependencies(this);
        _title = Loc.GetString("apc-menu-title");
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

    public void SetAccessEnabled(bool hasAccess)
    {
        _hasAccess = hasAccess;
        if (_lastState != null)
            PushApcState(_lastState);
    }

    public void UpdateState(ApcBoundInterfaceState state)
    {
        _lastState = state;
        PushApcState(state);
    }

    protected override void HandleAction(string action, SwkJsonNode payload)
    {
        if (action == "toggleBreaker" && _hasAccess)
            OnBreaker?.Invoke();
    }

    private void PushApcState(ApcBoundInterfaceState state)
    {
        var (extKey, extLabel) = state.ApcExternalPower switch
        {
            ApcExternalPowerState.Good => ("good", Loc.GetString("apc-menu-power-state-good")),
            ApcExternalPowerState.Low => ("low", Loc.GetString("apc-menu-power-state-low")),
            _ => ("none", Loc.GetString("apc-menu-power-state-none")),
        };

        var w = new SwkJsonWriter(512);
        w.StartObject()
            .Prop("type", "state")
            .Prop("view", "apc")
            .Prop("title", _title)
            .Property("data").StartObject()
                .Prop("title", _title)
                .Prop("mainBreaker", state.MainBreaker)
                .Prop("hasAccess", _hasAccess)
                .Prop("accessTooltip", _hasAccess ? string.Empty : Loc.GetString("apc-component-insufficient-access"))
                .Prop("power", state.Power)
                .Prop("maxLoad", state.MaxLoad)
                .Prop("tripped", state.Tripped)
                .Prop("externalPower", extKey)
                .Prop("externalPowerLabel", extLabel)
                .Prop("charge", state.Charge)
            .EndObject()
        .EndObject();

        PushStateJson(w.ToString());
    }
}
