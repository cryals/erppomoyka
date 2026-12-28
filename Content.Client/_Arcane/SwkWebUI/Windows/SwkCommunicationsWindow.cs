using System.Globalization;
using System.Numerics;
using Content.Shared.AlertLevel;
using Content.Shared.CCVar;
using Content.Shared.Chat;
using Content.Shared.Communications;
using Content.Trauma.Common.AlertLevel;
using Robust.Shared.Configuration;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client._Arcane.SwkWebUI.Windows;

public sealed partial class SwkCommunicationsWindow : SwkWindow
{
    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IConfigurationManager _config = default!;

    private const int LineLength = 32;
    private EntityUid _station;
    private CommunicationsConsoleInterfaceState? _state;
    private string? _display;
    private string? _lastState;
    private TimeSpan _nextUpdate;
    private bool _timed;

    public event Action<string>? Call;
    public event Action<string>? Recall;
    public event Action<string>? Announce;
    public event Action<string>? Broadcast;
    public event Action<ProtoId<AlertLevelPrototype>>? ChangeLevel;

    public SwkCommunicationsWindow() : base("communications", new Vector2(525, 615), new Vector2(380, 330))
    {
        IoCManager.InjectDependencies(this);
        Title = Loc.GetString("comms-console-menu-title");
    }

    public void SetDisplay(EntProtoId prototype)
    {
        _display = prototype.Id;
        Host.RequestPrototypeSprite(prototype.Id);
    }

    public void SetState(EntityUid station, CommunicationsConsoleInterfaceState state)
    {
        _station = station;
        _state = state;
        Refresh();
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        if (_timed && _timing.CurTime >= _nextUpdate)
            Refresh();
    }

    private void Refresh()
    {
        var now = _timing.CurTime;
        _nextUpdate = now + TimeSpan.FromSeconds(0.5);
        if (_state == null || !_entities.TryGetComponent<AlertLevelComponent>(_station, out var level))
            return;

        var alerts = _entities.System<AlertLevelSystem>();
        var levels = alerts.GetSelectableAlertLevels((_station, level));
        var current = level.CurrentAlertLevel;
        _prototypes.TryIndex(current, out var currentLevel);

        var ev = new CheckAlertLevelLockEvent();
        _entities.EventBus.RaiseLocalEvent(_station, ref ev);
        var unlockText = string.Empty;
        if (ev.NextUnlock is { } unlock && _prototypes.TryIndex<AlertLevelPrototype>(ev.LockedLevel, out var locked))
        {
            unlockText = unlock > now
                ? Loc.GetString("comms-console-menu-level-unlocked-at", ("level", locked.LocalizedName),
                    ("time", (unlock - now).ToString(@"hh\:mm\:ss", CultureInfo.CurrentCulture)))
                : Loc.GetString("comms-console-menu-level-unlocked", ("level", locked.LocalizedName));
        }

        var seconds = _state.ExpectedCountdownEnd is { } end ? Math.Max(0, (int) Math.Ceiling((end - now).TotalSeconds)) : 0;
        _timed = seconds > 0 || ev.NextUnlock > now;
        var writer = new SwkJsonWriter().StartObject()
            .Prop("type", "state").Prop("view", "communications")
            .Property("data").StartObject()
            .Prop("display", _display)
            .Prop("max", _config.GetCVar(CCVars.ChatMaxAnnouncementLength))
            .Prop("lineLength", LineLength)
            .Prop("canAnnounce", _state.CanAnnounce)
            .Prop("canBroadcast", _state.CanBroadcast)
            .Prop("canCall", _state.CanCall)
            .Prop("called", _state.CountdownStarted)
            .Prop("countdown", $"{seconds / 60:00}:{seconds % 60:00}")
            .Prop("unlock", unlockText)
            .Prop("canChange", alerts.CanChangeAlertLevel((_station, level)))
            .Prop("level", current.Id)
            .Prop("current", currentLevel?.LocalizedName ?? current.Id)
            .Prop("color", currentLevel?.Color.ToHex())
            .Prop("radioTab", Loc.GetString("comms-console-announce-tab-title"))
            .Prop("screenTab", Loc.GetString("comms-console-broadcast-tab-title"))
            .Prop("radioHeading", Loc.GetString("comms-console-station-announcements-header"))
            .Prop("screenHeading", Loc.GetString("comms-console-station-broadcast-header"))
            .Prop("radioPlaceholder", Loc.GetString("comms-console-menu-announcement-placeholder"))
            .Prop("screenPlaceholder", Loc.GetString("comms-console-menu-broadcast-placeholder"))
            .Prop("tooLong", Loc.GetString("comms-console-message-too-long"))
            .Prop("announce", Loc.GetString("comms-console-menu-announcement-button"))
            .Prop("broadcast", Loc.GetString("comms-console-menu-broadcast-button"))
            .Prop("lineOne", Loc.GetString("comms-console-screen-line-one"))
            .Prop("lineTwo", Loc.GetString("comms-console-screen-line-two"))
            .Prop("levelHeader", Loc.GetString("comms-console-alert-current-level-header"))
            .Prop("change", Loc.GetString("comms-console-change-alert-level-button"))
            .Prop("confirm", Loc.GetString("comms-console-confirm-alert-level-button"))
            .Prop("shuttle", Loc.GetString("comms-console-shuttle-controls-header"))
            .Prop("call", Loc.GetString("comms-console-call-button-label"))
            .Prop("recall", Loc.GetString("comms-console-recall-button-label"))
            .Prop("arrival", Loc.GetString("comms-console-shuttle-status-label"))
            .Property("levels").StartArray();
        foreach (var id in levels)
        {
            if (_prototypes.TryIndex(id, out var prototype))
                writer.StartObject().Prop("value", id.Id).Prop("label", prototype.LocalizedName).EndObject();
        }
        var state = writer.EndArray().EndObject().EndObject().ToString();
        if (state == _lastState)
            return;
        _lastState = state;
        PushStateJson(state);
    }

    protected override void HandleAction(string action, SwkJsonNode payload)
    {
        if (!IsOpen || _state == null)
            return;

        var message = payload.GetString("message");
        var max = _config.GetCVar(CCVars.ChatMaxAnnouncementLength);
        switch (action)
        {
            case "announce" when _state.CanAnnounce && message.Length <= max && !string.IsNullOrWhiteSpace(message):
                Announce?.Invoke(message);
                break;
            case "broadcast" when _state.CanBroadcast:
                var first = payload.GetString("first");
                var second = payload.GetString("second");
                if (first.Length <= LineLength && second.Length <= LineLength &&
                    !first.Contains('\n') && !second.Contains('\n') && !first.Contains('\r') && !second.Contains('\r'))
                    Broadcast?.Invoke($"{first}\n{second}");
                break;
            case "level" when _entities.TryGetComponent<AlertLevelComponent>(_station, out var current):
                var alerts = _entities.System<AlertLevelSystem>();
                var selected = payload.GetString("level");
                if (!alerts.CanChangeAlertLevel((_station, current)) || current.CurrentAlertLevel.Id == selected)
                    return;
                foreach (var id in alerts.GetSelectableAlertLevels((_station, current)))
                {
                    if (id.Id == selected)
                    {
                        ChangeLevel?.Invoke(id);
                        break;
                    }
                }
                break;
            case "call" when _state.CanCall && !_state.CountdownStarted:
            case "recall" when _state.CanCall && _state.CountdownStarted:
                var reason = SharedChatSystem.SanitizeAnnouncement(message, max);
                if (string.IsNullOrWhiteSpace(reason))
                    return;
                if (_state.CountdownStarted)
                    Recall?.Invoke(reason);
                else
                    Call?.Invoke(reason);
                break;
        }
    }
}
