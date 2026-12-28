using System.Numerics;
using Content.Shared.Kitchen.Components;
using Robust.Shared.Timing;

namespace Content.Client._Arcane.SwkWebUI.Windows;

public sealed partial class SwkMicrowaveWindow : SwkWindow
{
    private const int PresetCount = 6;
    private const uint SecondsPerPreset = 5;

    [Dependency] private IEntityManager _entityManager = default!;
    [Dependency] private IGameTiming _timing = default!;

    private MicrowaveUpdateUserInterfaceState? _lastState;
    private EntityUid[] _contents = [];
    private readonly HashSet<string> _capturedSpriteKeys = new(StringComparer.Ordinal);
    private long _lastDisplayedSeconds = -1;

    public event Action? OnStartCook;
    public event Action? OnEjectAll;
    public event Action<EntityUid>? OnIngredientPressed;
    public event Action<int, uint>? OnCookTimeSelected;

    public SwkMicrowaveWindow() : base("microwave", new Vector2(580, 390), new Vector2(490, 340))
    {
        IoCManager.InjectDependencies(this);
        Title = Loc.GetString("microwave-menu-title");
    }

    public void RefreshDisplay(EntityUid[] contents, MicrowaveUpdateUserInterfaceState state)
    {
        _contents = contents;
        _lastState = state;
        _lastDisplayedSeconds = -1;
        PushCurrentState();
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        if (_lastState is not { IsMicrowaveBusy: true })
            return;

        var remaining = _lastState.CurrentCookTimeEnd - _timing.CurTime;
        var secs = Math.Max(0, (long) Math.Ceiling(remaining.TotalSeconds));
        if (secs != _lastDisplayedSeconds)
            PushCurrentState();
    }

    protected override void HandleAction(string action, SwkJsonNode payload)
    {
        switch (action)
        {
            case "start":
                OnStartCook?.Invoke();
                break;
            case "ejectAll":
                OnEjectAll?.Invoke();
                break;
            case "ejectItem":
                if (NetEntity.TryParse(payload.GetString("netEntity"), out var netEnt) &&
                    _entityManager.TryGetEntity(netEnt, out var uid) &&
                    !_entityManager.Deleted(uid))
                {
                    OnIngredientPressed?.Invoke(uid.Value);
                }
                break;
            case "selectCookTime":
                var idx = payload.GetInt("index");
                var secs = payload.GetUInt("seconds");
                OnCookTimeSelected?.Invoke(idx, secs);
                break;
        }
    }

    private void PushCurrentState()
    {
        if (_lastState == null)
            return;

        long displaySeconds;
        if (_lastState.IsMicrowaveBusy)
        {
            var remaining = _lastState.CurrentCookTimeEnd - _timing.CurTime;
            displaySeconds = Math.Max(0, (long) Math.Ceiling(remaining.TotalSeconds));
        }
        else
        {
            displaySeconds = _lastState.CurrentCookTime;
        }

        _lastDisplayedSeconds = displaySeconds;
        var title = Loc.GetString("microwave-menu-title");

        var w = new SwkJsonWriter(1024);
        w.StartObject()
            .Prop("type", "state")
            .Prop("view", "microwave")
            .Prop("title", title)
            .Property("data").StartObject()
                .Prop("cooking", Loc.GetString("arcane-microwave-cooking"))
                .Prop("ejectHint", Loc.GetString("microwave-menu-eject-all-tooltip"))
                .Prop("footerLeft", Loc.GetString("microwave-menu-footer-flavor-left"))
                .Prop("footerRight", Loc.GetString("microwave-menu-footer-flavor-right"))
                .Prop("title", title)
                .Prop("isBusy", _lastState.IsMicrowaveBusy)
                .Prop("activeButtonIndex", _lastState.ActiveButtonIndex)
                .Prop("remainingSeconds", displaySeconds);

        w.Property("presets").StartArray();
        w.StartObject().Prop("index", 0).Prop("seconds", 0).Prop("label", "0").EndObject();
        for (var i = 1; i <= PresetCount; i++)
        {
            var s = i * SecondsPerPreset;
            w.StartObject().Prop("index", i).Prop("seconds", s).Prop("label", s.ToString()).EndObject();
        }
        w.EndArray();

        w.Property("items").StartArray();
        foreach (var entity in _contents)
        {
            if (!_entityManager.TryGetComponent<MetaDataComponent>(entity, out var meta) || meta.Deleted)
                continue;

            var netId = _entityManager.GetNetEntity(entity).ToString();
            var spriteKey = "micro_" + netId;
            if (_capturedSpriteKeys.Add(spriteKey))
                Host.RequestEntitySprite(spriteKey, entity);

            w.StartObject()
                .Prop("netEntity", netId)
                .Prop("name", meta.EntityName)
                .Prop("spriteKey", spriteKey)
            .EndObject();
        }
        w.EndArray();

        w.EndObject().EndObject();
        PushStateJson(w.ToString());
    }
}
