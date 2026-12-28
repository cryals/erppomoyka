using System.Linq;
using System.Numerics;
using Content.Client.Popups;
using Content.Shared.Access.Systems;
using Content.Shared.Holopad;
using Content.Shared.Telephone;
using Robust.Shared.Player;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client._Arcane.SwkWebUI.Windows;

public sealed partial class SwkHolopadWindow : SwkWindow
{
    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private ISharedPlayerManager _players = default!;

    private EntityUid _owner;
    private HolopadUiKey _key;
    private readonly Dictionary<string, NetEntity> _contacts = [];
    private readonly List<(string Id, string Name)> _labels = [];
    private float _remaining;
    private (TelephoneState State, bool Locked, int Timer)? _last;

    public event Action<NetEntity>? Call;
    public event Action? Answer;
    public event Action? EndCall;
    public event Action? Broadcast;
    public event Action? Project;
    public event Action? RequestAi;

    public SwkHolopadWindow() : base("holopad", new Vector2(450, 520), new Vector2(340, 210))
    {
        IoCManager.InjectDependencies(this);
    }

    private bool HasContacts => _key is HolopadUiKey.InteractionWindow or HolopadUiKey.AiActionWindow;

    public void Initialize(EntityUid owner, HolopadUiKey key, Dictionary<NetEntity, string> contacts)
    {
        _owner = owner;
        _key = key;
        Title = Loc.GetString("holopad-window-title", ("title", _entities.GetComponent<MetaDataComponent>(owner).EntityName));
        if (!HasContacts)
            SetSize = new Vector2(420, 290);
        SetContacts(contacts);
    }

    public void SetContacts(Dictionary<NetEntity, string> contacts)
    {
        _contacts.Clear();
        _labels.Clear();
        if (HasContacts)
        {
            foreach (var (entity, label) in contacts.OrderBy(pair => pair.Value))
            {
                var id = entity.Id.ToString();
                _contacts[id] = entity;
                _labels.Add((id, Loc.GetString("holopad-window-contact-label", ("label", label))));
            }
        }
        Refresh(true);
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        _remaining -= args.DeltaSeconds;
        if (_remaining <= 0f)
            Refresh(false);
    }

    private void Refresh(bool force)
    {
        _remaining = 0.25f;
        if (!_entities.TryGetComponent<TelephoneComponent>(_owner, out var phone) ||
            !_entities.TryGetComponent<HolopadComponent>(_owner, out var pad))
            return;

        var system = _entities.System<SharedHolopadSystem>();
        var telephone = _entities.System<SharedTelephoneSystem>();
        var locked = system.IsHolopadControlLocked((_owner, pad), _players.LocalEntity);
        var cooldown = system.IsHolopadBroadcastOnCoolDown((_owner, pad));
        var remaining = locked ? system.GetHolopadControlLockedPeriod((_owner, pad)) :
            system.GetHolopadBroadcastCoolDown((_owner, pad));
        var timer = locked || cooldown ? Math.Max(0, (int) remaining.TotalSeconds) : -1;
        var state = phone.CurrentState;
        if (!force && _last == (state, locked, timer))
            return;

        _last = (state, locked, timer);
        var countdown = $"{timer / 60:00}:{timer % 60:00}";
        var incoming = _key == HolopadUiKey.AiRequestWindow;
        var active = state != TelephoneState.Idle || incoming;
        var status = state switch
        {
            TelephoneState.Calling => Loc.GetString("holopad-window-outgoing-call"),
            TelephoneState.Ringing when incoming => Loc.GetString("holopad-window-ai-request"),
            TelephoneState.Ringing => Loc.GetString("holopad-window-incoming-call"),
            TelephoneState.InCall => Loc.GetString("holopad-window-call-in-progress"),
            TelephoneState.EndingCall when phone.PreviousState is TelephoneState.Idle or TelephoneState.Calling
                => Loc.GetString("holopad-window-call-rejected"),
            TelephoneState.EndingCall => Loc.GetString("holopad-window-call-ending"),
            _ => Loc.GetString("holopad-window-no-calls-in-progress"),
        };
        var caller = phone.LastCallerId;
        var w = new SwkJsonWriter().StartObject()
            .Prop("type", "state").Prop("view", "holopad")
            .Property("data").StartObject()
            .Prop("locked", locked)
            .Prop("active", active)
            .Prop("status", status)
            .Prop("caller", FormattedMessage.RemoveMarkupPermissive(telephone.GetFormattedCallerIdForEntity(
                caller?.CallerId, caller?.CallerJob, Color.LightGray)))
            .Prop("device", FormattedMessage.RemoveMarkupPermissive(telephone.GetFormattedDeviceIdForEntity(
                caller?.DeviceId, Color.LightGray)))
            .Prop("relay", Loc.GetString("holopad-window-relay-label"))
            .Prop("answer", Loc.GetString("holopad-window-answer-call"))
            .Prop("end", Loc.GetString("holopad-window-end-call"))
            .Prop("ringing", state == TelephoneState.Ringing)
            .Prop("canEnd", state is not (TelephoneState.Idle or TelephoneState.EndingCall))
            .Prop("heading", FormattedMessage.RemoveMarkupPermissive(Loc.GetString("holopad-window-emergency-broadcast-in-progress")))
            .Prop("lockText", Loc.GetString("holopad-window-controls-locked-out"))
            .Prop("unlock", Loc.GetString("holopad-window-controls-unlock-countdown", ("countdown", countdown)))
            .Prop("subtitle", FormattedMessage.RemoveMarkupPermissive(Loc.GetString("holopad-window-subtitle")))
            .Prop("options", FormattedMessage.RemoveMarkupPermissive(Loc.GetString("holopad-window-options")))
            .Prop("project", _key == HolopadUiKey.InteractionWindowForAi ? Loc.GetString("holopad-window-activate-projector") : null)
            .Prop("request", _key == HolopadUiKey.InteractionWindow ? Loc.GetString("holopad-window-request-station-ai") : null)
            .Prop("broadcast", cooldown
                ? Loc.GetString("holopad-window-emergency-broadcast-with-countdown", ("countdown", countdown))
                : Loc.GetString("holopad-window-emergency-broadcast"))
            .Prop("cooldown", cooldown)
            .Prop("hasContacts", HasContacts)
            .Prop("choose", Loc.GetString("holopad-window-select-contact-from-list"))
            .Prop("waiting", Loc.GetString("holopad-window-fetching-contacts-list"))
            .Prop("footer", Loc.GetString("holopad-window-flavor-left"))
            .Prop("version", Loc.GetString("holopad-window-flavor-right"))
            .Property("contacts").StartArray();
        if (!locked && !active)
        {
            foreach (var (id, name) in _labels)
                w.StartObject().Prop("id", id).Prop("name", name).EndObject();
        }
        PushStateJson(w.EndArray().EndObject().EndObject().ToString());
    }

    protected override void HandleAction(string action, SwkJsonNode payload)
    {
        if (!IsOpen || !_entities.TryGetComponent<TelephoneComponent>(_owner, out var phone) ||
            !_entities.TryGetComponent<HolopadComponent>(_owner, out var pad))
            return;

        var system = _entities.System<SharedHolopadSystem>();
        if (system.IsHolopadControlLocked((_owner, pad), _players.LocalEntity))
            return;
        if (phone.CurrentState != TelephoneState.Idle)
        {
            if (action == "answer" && phone.CurrentState == TelephoneState.Ringing)
                Answer?.Invoke();
            if (action == "end" && phone.CurrentState != TelephoneState.EndingCall)
            {
                EndCall?.Invoke();
                if (_key == HolopadUiKey.AiRequestWindow)
                    Close();
            }
            return;
        }
        if (_key == HolopadUiKey.AiRequestWindow)
            return;
        switch (action)
        {
            case "call" when _contacts.TryGetValue(payload.GetString("id"), out var contact):
                Call?.Invoke(contact);
                break;
            case "request" when _key == HolopadUiKey.InteractionWindow:
                RequestAi?.Invoke();
                break;
            case "project" when _key == HolopadUiKey.InteractionWindowForAi:
                Project?.Invoke();
                break;
            case "broadcast" when !system.IsHolopadBroadcastOnCoolDown((_owner, pad)) &&
                                  _players.LocalEntity is { } player:
                if (_entities.System<AccessReaderSystem>().IsAllowed(player, _owner))
                    Broadcast?.Invoke();
                else
                    _entities.System<PopupSystem>().PopupEntity(Loc.GetString("holopad-window-access-denied"), _owner, player);
                break;
        }
    }
}
