using System.Numerics;
using Content.Client.Silicons.StationAi;
using Content.Shared.Lock;
using Content.Shared.Silicons.StationAi;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client._Arcane.SwkWebUI.Windows;

public sealed partial class SwkAiFixerWindow : SwkWindow
{
    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IGameTiming _timing = default!;

    private EntityUid _owner;
    private EntityUid? _target;
    private bool _busy;
    private float _remaining;
    private SpriteSpecifier? _portrait;
    private int _revision;

    public event Action<StationAiFixerConsoleAction>? Requested;

    public SwkAiFixerWindow() : base("ai_fixer", new Vector2(560, 370), new Vector2(360, 250))
    {
        IoCManager.InjectDependencies(this);
        Title = Loc.GetString("station-ai-fixer-console-window");
    }

    public void SetEntity(EntityUid owner)
    {
        _owner = owner;
        Refresh();
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        _remaining -= args.DeltaSeconds;
        if (_busy && _remaining <= 0f)
            Refresh();
    }

    private bool Locked => _entities.TryGetComponent<LockComponent>(_owner, out var device) && device.Locked;

    public void Refresh()
    {
        _remaining = 0.25f;
        if (!_entities.TryGetComponent<StationAiFixerConsoleComponent>(_owner, out var component))
            return;

        var system = _entities.System<StationAiFixerConsoleSystem>();
        var target = component.ActionTarget;
        if (_target != target)
        {
            _revision++;
            _target = target;
        }

        var state = _entities.TryGetComponent<StationAiCustomizationComponent>(target, out var appearance)
            ? appearance.State : StationAiState.Empty;
        var portrait = new SpriteSpecifier.Rsi(new ResPath("Mobs/Silicon/station_ai.rsi"),
            state == StationAiState.Rebooting ? "ai_fuzz" : "ai_empty");
        if (state != StationAiState.Rebooting && target is { } ai && appearance != null &&
            _entities.System<StationAiSystem>().TryGetCustomizedAppearanceData((ai, appearance), out var layers) &&
            layers.TryGetValue(state.ToString(), out var layer) && layer is { RsiPath: { } path, State: { } icon })
            portrait = new SpriteSpecifier.Rsi(new ResPath(path), icon);
        if (!portrait.Equals(_portrait))
        {
            _portrait = portrait;
            Host.RequestIcon("portrait", portrait);
        }

        var hasHolder = system.IsStationAiHolderInserted((_owner, component));
        _busy = system.IsActionInProgress((_owner, component));
        var w = new SwkJsonWriter().StartObject()
            .Prop("type", "state").Prop("view", "ai_fixer")
            .Property("data").StartObject()
            .Prop("revision", _revision)
            .Prop("name", _entities.TryGetComponent<MetaDataComponent>(target, out var metadata)
                ? metadata.EntityName : Loc.GetString("station-ai-fixer-console-window-no-station-ai"))
            .Prop("state", state.ToString())
            .Prop("status", state switch
            {
                StationAiState.Occupied => Loc.GetString("station-ai-fixer-console-window-station-ai-online"),
                StationAiState.Dead => Loc.GetString("station-ai-fixer-console-window-station-ai-offline"),
                StationAiState.Rebooting => Loc.GetString("station-ai-fixer-console-window-station-ai-rebooting"),
                _ => Loc.GetString("station-ai-fixer-console-window-no-station-ai-status"),
            })
            .Prop("locked", Locked)
            .Prop("busy", _busy)
            .Prop("canEject", hasHolder)
            .Prop("canRepair", hasHolder && state == StationAiState.Dead)
            .Prop("canPurge", hasHolder && state != StationAiState.Empty)
            .Prop("lockText", Loc.GetString("station-ai-fixer-console-window-controls-locked"))
            .Prop("controls", Loc.GetString("station-ai-fixer-console-window-controls"))
            .Prop("eject", Loc.GetString("station-ai-fixer-console-window-station-ai-eject"))
            .Prop("repair", Loc.GetString("station-ai-fixer-console-window-station-ai-repair"))
            .Prop("purge", Loc.GetString("station-ai-fixer-console-window-station-ai-purge"))
            .Prop("cancel", Loc.GetString("station-ai-fixer-console-window-cancel-action"))
            .Prop("confirm", Loc.GetString("station-ai-fixer-console-window-continue-action"))
            .Prop("warning", Loc.GetString("station-ai-fixer-console-window-purge-warning-title"))
            .Prop("warning1", Loc.GetString("station-ai-fixer-console-window-purge-warning-1"))
            .Prop("warning2", Loc.GetString("station-ai-fixer-console-window-purge-warning-2"))
            .Prop("warning3", Loc.GetString("station-ai-fixer-console-window-purge-warning-3"))
            .Prop("footer", Loc.GetString("station-ai-fixer-console-window-flavor-left"))
            .Prop("version", Loc.GetString("station-ai-fixer-console-window-flavor-right"));
        if (_busy)
        {
            var seconds = Math.Max(0, (component.ActionEndTime - _timing.CurTime).TotalSeconds);
            var total = (component.ActionEndTime - component.ActionStartTime).TotalSeconds;
            var units = seconds > 60 ? Loc.GetString("generic-minutes") : Loc.GetString("generic-seconds");
            w.Prop("progress", total <= 0 ? 1f : (float) Math.Clamp(1 - seconds / total, 0, 1))
                .Prop("operation", component.ActionType == StationAiFixerConsoleAction.Repair
                    ? Loc.GetString("station-ai-fixer-console-window-action-progress-repair")
                    : Loc.GetString("station-ai-fixer-console-window-action-progress-purge"))
                .Prop("eta", Loc.GetString("station-ai-fixer-console-window-action-progress-eta",
                    ("time", (int) (seconds > 60 ? seconds / 60 : seconds)), ("units", units)));
        }

        PushStateJson(w.EndObject().EndObject().ToString());
    }

    protected override void HandleAction(string action, SwkJsonNode payload)
    {
        if (!IsOpen || Locked || payload.GetInt("revision", -1) != _revision ||
            !_entities.TryGetComponent<StationAiFixerConsoleComponent>(_owner, out var component) ||
            component.ActionTarget != _target)
            return;

        var system = _entities.System<StationAiFixerConsoleSystem>();
        if (system.IsActionInProgress((_owner, component)))
        {
            if (action == "cancel")
                Requested?.Invoke(StationAiFixerConsoleAction.Cancel);
            return;
        }

        if (!system.IsStationAiHolderInserted((_owner, component)))
            return;
        var state = _entities.TryGetComponent<StationAiCustomizationComponent>(_target, out var appearance)
            ? appearance.State : StationAiState.Empty;
        switch (action)
        {
            case "eject":
                Requested?.Invoke(StationAiFixerConsoleAction.Eject);
                break;
            case "repair" when state == StationAiState.Dead:
                Requested?.Invoke(StationAiFixerConsoleAction.Repair);
                break;
            case "purge" when state != StationAiState.Empty:
                Requested?.Invoke(StationAiFixerConsoleAction.Purge);
                break;
        }
    }
}
