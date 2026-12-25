using System.Numerics;
using Content.Client.DoAfter;
using Content.Shared.Power.Generator;
using Robust.Shared.Maths;
using Robust.Shared.Timing;

namespace Content.Client._Arcane.SwkWebUI.Windows;

public sealed partial class SwkPortableGeneratorWindow : SwkWindow
{
    [Dependency] private IEntityManager _entityManager = default!;
    [Dependency] private ILocalizationManager _loc = default!;

    private EntityUid _entity;
    private bool _spriteRequested;
    private PortableGeneratorComponentBuiState? _lastState;
    private float _pollAccum;
    private float _lastProgress = -1f;
    private bool _lastAnchored;

    public event Action<bool>? OnState;
    public event Action<int>? OnPower;
    public event Action? OnSwitchOutput;
    public event Action? OnEjectFuel;

    public SwkPortableGeneratorWindow() : base("portable_generator", new Vector2(560, 415), new Vector2(500, 390))
    {
        IoCManager.InjectDependencies(this);
        Title = _loc.GetString("portable-generator-ui-title");
    }

    public void SetEntity(EntityUid entity)
    {
        _entity = entity;
        if (_entityManager.TryGetComponent<MetaDataComponent>(entity, out var meta))
            Title = meta.EntityName;

        if (!_spriteRequested)
        {
            _spriteRequested = true;
            Host.RequestEntitySprite("generator", entity, Direction.South);
        }
    }

    public void Update(PortableGeneratorComponentBuiState state)
    {
        _lastState = state;
        PushState();
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        if (_lastState == null || !_entity.IsValid())
            return;

        _pollAccum += args.DeltaSeconds;
        if (_pollAccum < 0.1f)
            return;
        _pollAccum = 0f;

        var anchored = _entityManager.TryGetComponent<TransformComponent>(_entity, out var xform) && xform.Anchored;
        var progress = 0f;
        var starting = anchored && TryGetStartProgress(out progress);
        var roundedProg = starting ? MathF.Round(progress, 2) : -1f;

        if (anchored != _lastAnchored || MathF.Abs(roundedProg - _lastProgress) >= 0.02f)
        {
            _lastAnchored = anchored;
            _lastProgress = roundedProg;
            PushState();
        }
    }

    private void PushState()
    {
        if (_lastState == null || !_entity.IsValid())
            return;

        var state = _lastState;
        if (!_entityManager.TryGetComponent(_entity, out FuelGeneratorComponent? component))
            return;

        var targetKw = (int) (state.TargetPower / 1000.0f);
        var maxKw = Math.Max(1, (int) (state.MaximumPower / 1000.0f));
        var optimalKw = (int) (state.OptimalPower / 1000.0f);

        var efficiency = SharedGeneratorSystem.CalcFuelEfficiency(state.TargetPower, state.OptimalPower, component);
        var efficiencyText = efficiency.ToString("P1");
        var burnRate = component.OptimalBurnRate / efficiency;
        var leftSec = burnRate > 0f ? state.RemainingFuel / burnRate : 0f;
        var etaText = _loc.GetString("portable-generator-ui-eta", ("minutes", Math.Ceiling(leftSec / 60.0)));
        var fuelFraction = state.RemainingFuel - (int) state.RemainingFuel;
        var fuelLeft = (int) MathF.Floor(state.RemainingFuel);

        var anchored = _entityManager.TryGetComponent<TransformComponent>(_entity, out var xform) && xform.Anchored;
        var progress = 0f;
        var starting = anchored && TryGetStartProgress(out progress);
        var on = anchored && !starting && state.On;

        _lastAnchored = anchored;
        _lastProgress = starting ? MathF.Round(progress, 2) : -1f;

        string statusKind;
        string statusText;
        if (starting)
        {
            statusKind = "starting";
            statusText = _loc.GetString("portable-generator-ui-status-starting");
        }
        else if (on)
        {
            statusKind = "running";
            statusText = _loc.GetString("portable-generator-ui-status-running");
        }
        else
        {
            statusKind = "stopped";
            statusText = _loc.GetString("portable-generator-ui-status-stopped");
        }

        var canSwitch = _entityManager.TryGetComponent(_entity, out PowerSwitchableComponent? switchable);
        var currentVoltageLabel = string.Empty;
        var nextVoltageLabel = string.Empty;
        if (switchable != null)
        {
            var switcher = _entityManager.System<SharedPowerSwitchableSystem>();
            var voltage = switcher.VoltageString(switcher.GetVoltage(_entity, switchable));
            currentVoltageLabel = _loc.GetString("portable-generator-ui-current-output", ("voltage", voltage));
            var nextVoltage = switcher.VoltageString(switcher.GetNextVoltage(_entity, switchable));
            nextVoltageLabel = _loc.GetString("power-switchable-switch-voltage", ("voltage", nextVoltage));
        }

        bool networkConnected;
        bool networkGood;
        string networkStatsText;
        if (state.NetworkStats is { } netStats)
        {
            networkConnected = true;
            networkGood = netStats.Load <= netStats.Supply;
            networkStatsText = _loc.GetString(
                "portable-generator-ui-network-stats-value",
                ("load", netStats.Load),
                ("supply", netStats.Supply));
        }
        else
        {
            networkConnected = false;
            networkGood = false;
            networkStatsText = _loc.GetString("portable-generator-ui-network-stats-not-connected");
        }

        var w = new SwkJsonWriter(768);
        w.StartObject()
            .Prop("type", "state")
            .Prop("view", "portable_generator")
            .Property("data").StartObject()
                .Prop("title", Title ?? string.Empty)
                .Prop("spriteKey", "generator")
                .Prop("anchored", anchored)
                .Prop("unanchoredText", _loc.GetString("portable-generator-ui-unanchored"))
                .Prop("starting", starting)
                .Prop("startProgress", Math.Clamp(progress, 0f, 1f))
                .Prop("on", on)
                .Prop("statusKind", statusKind)
                .Prop("statusText", statusText)
                .Prop("targetKw", targetKw)
                .Prop("maxKw", maxKw)
                .Prop("optimalKw", optimalKw)
                .Prop("efficiencyText", efficiencyText)
                .Prop("etaText", etaText)
                .Prop("fuelFraction", Math.Clamp(fuelFraction, 0f, 1f))
                .Prop("fuelLeft", fuelLeft)
                .Prop("canSwitchVoltage", canSwitch)
                .Prop("currentVoltageLabel", currentVoltageLabel)
                .Prop("nextVoltageLabel", nextVoltageLabel)
                .Prop("clogged", state.Clogged)
                .Prop("cloggedText", _loc.GetString("portable-generator-ui-clogged"))
                .Prop("networkConnected", networkConnected)
                .Prop("networkGood", networkGood)
                .Prop("networkStatsText", networkStatsText)
            .EndObject()
        .EndObject();
        PushStateJson(w.ToString());
    }

    private bool TryGetStartProgress(out float progress)
    {
        if (_entityManager.TryGetComponent<ActiveGeneratorRevvingComponent>(_entity, out var revving) &&
            _entityManager.TryGetComponent<PortableGeneratorComponent>(_entity, out var gen))
        {
            progress = (float) (revving.CurrentTime / gen.StartTime);
            return true;
        }

        var doAfterSystem = _entityManager.EntitySysManager.GetEntitySystem<DoAfterSystem>();
        return doAfterSystem.TryFindActiveDoAfter<GeneratorStartedEvent>(_entity, out _, out _, out progress);
    }

    protected override void HandleAction(string action, SwkJsonNode payload)
    {
        switch (action)
        {
            case "start":
                OnState?.Invoke(true);
                break;
            case "stop":
                OnState?.Invoke(false);
                break;
            case "setPower":
            {
                var maxKw = _lastState != null ? (int) (_lastState.MaximumPower / 1000.0f) : 100;
                var kw = Math.Clamp(payload.GetInt("kw", 0), 0, Math.Max(0, maxKw));
                OnPower?.Invoke(kw);
                break;
            }
            case "ejectFuel":
                OnEjectFuel?.Invoke();
                break;
            case "switchOutput":
                OnSwitchOutput?.Invoke();
                break;
        }
    }
}
