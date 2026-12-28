using System.Globalization;
using Content.Client._Arcane.SwkWebUI;
using Content.Client.Localizations;
using Content.Goobstation.Shared.TapeRecorder;
using Robust.Shared.Timing;

namespace Content.Goobstation.Client._Arcane.SwkWebUI;

public sealed class SwkTapeRecorderWindow : SwkWindow
{
    private readonly DynamicLocalizationManager _localization = IoCManager.Resolve<DynamicLocalizationManager>();
    private readonly IEntityManager _entities = IoCManager.Resolve<IEntityManager>();
    private EntityUid _owner;
    private TapeRecorderState? _state;
    private TapeRecorderMode _mode;
    private float _position;
    private int _second;
    private bool _cooldown;

    public event Action<TapeRecorderMode>? ChangeMode;
    public event Action? Print;

    public SwkTapeRecorderWindow() : base("tape_recorder", new(490, 250), new(420, 200))
    {
        Title = Loc.GetString("tape-recorder-menu-title");
    }

    protected override void EnteredTree()
    {
        base.EnteredTree();
        _localization.CultureChanged += RefreshLocale;
    }

    protected override void ExitedTree()
    {
        _localization.CultureChanged -= RefreshLocale;
        base.ExitedTree();
    }

    private void RefreshLocale(CultureInfo before, CultureInfo after)
    {
        Title = Loc.GetString("tape-recorder-menu-title");
        Publish();
    }

    public void UpdatePrint(bool cooldown)
    {
        _cooldown = cooldown;
        Publish();
    }

    public void UpdateTape(EntityUid owner, TapeRecorderState state)
    {
        _owner = owner;
        _state = state;
        _position = state.HasCasette ? state.CurrentTime : 0;
        if (_entities.TryGetComponent<TapeRecorderComponent>(owner, out var tape))
            _mode = tape.Mode;
        Publish();
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        if (_state is not { HasCasette: true } state ||
            !_entities.TryGetComponent<TapeRecorderComponent>(_owner, out var tape))
            return;

        if (tape.Mode != TapeRecorderMode.Stopped && _entities.HasComponent<ActiveTapeRecorderComponent>(_owner))
        {
            var speed = tape.Mode == TapeRecorderMode.Rewinding ? -tape.RewindSpeed : 1f;
            _position = Math.Clamp(_position + args.DeltaSeconds * speed, 0, state.MaxTime);
        }

        if (_mode != tape.Mode || (int) _position != _second)
        {
            _mode = tape.Mode;
            Publish();
        }
    }

    private bool Enabled(TapeRecorderMode mode)
    {
        if (_state is not { HasCasette: true } state)
            return false;
        return mode switch
        {
            TapeRecorderMode.Stopped => true,
            TapeRecorderMode.Rewinding => _position > float.Epsilon,
            TapeRecorderMode.Playing or TapeRecorderMode.Recording => _position < state.MaxTime,
            _ => false,
        };
    }

    private void Publish()
    {
        if (_state is not { } state || !IsOpen)
            return;

        _second = (int) _position;
        var name = string.IsNullOrWhiteSpace(state.CassetteName) ? Loc.GetString("arcane-tape-unnamed") : state.CassetteName;
        var writer = new SwkJsonWriter().StartObject()
            .Prop("type", "state").Prop("view", "tape_recorder")
            .Property("data").StartObject()
            .Prop("label", state.HasCasette
                ? Loc.GetString("tape-recorder-menu-cassette-label", ("cassetteName", name))
                : Loc.GetString("tape-recorder-menu-no-cassette-label"))
            .Prop("position", _position).Prop("duration", state.HasCasette ? state.MaxTime : 0)
            .Prop("controls", Loc.GetString("tape-recorder-menu-controls-label"))
            .Prop("print", Loc.GetString("tape-recorder-menu-print-button"))
            .Prop("canPrint", state.HasCasette && !_cooldown)
            .Property("modes").StartArray();
        foreach (var mode in Enum.GetValues<TapeRecorderMode>())
        {
            writer.StartObject().Prop("id", (int) mode)
                .Prop("label", Loc.GetString($"tape-recorder-menu-{mode.ToString().ToLowerInvariant()}-button"))
                .Prop("enabled", Enabled(mode)).Prop("selected", mode == _mode)
                .Prop("record", mode == TapeRecorderMode.Recording).EndObject();
        }
        PushStateJson(writer.EndArray().EndObject().EndObject().ToString());
    }

    protected override void HandleAction(string action, SwkJsonNode payload)
    {
        if (!IsOpen || _state is not { HasCasette: true })
            return;
        if (action == "print" && !_cooldown)
            Print?.Invoke();
        var id = payload.GetInt("id", -1);
        if (action == "mode" && id is >= 0 and <= byte.MaxValue &&
            Enabled((TapeRecorderMode) id))
            ChangeMode?.Invoke((TapeRecorderMode) id);
    }
}
