using System.Globalization;
using System.Linq;
using System.Numerics;
using Content.Client.Localizations;
using Content.Shared.Audio.Jukebox;
using Robust.Client.Audio;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client._Arcane.SwkWebUI.Windows;

public sealed class SwkJukeboxWindow : SwkWindow
{
    private readonly IEntityManager _entities = IoCManager.Resolve<IEntityManager>();
    private readonly IPrototypeManager _prototypes = IoCManager.Resolve<IPrototypeManager>();
    private readonly IGameTiming _timing = IoCManager.Resolve<IGameTiming>();
    private readonly DynamicLocalizationManager _locale = IoCManager.Resolve<DynamicLocalizationManager>();
    private JukeboxPrototype[] _catalog = [];
    private JukeboxQueueState _queue = new([], false);
    private EntityUid? _stream;
    private JukeboxPrototype? _track;
    private float _duration;
    private float _volume;
    private bool _loop;
    private int _revision;
    private AudioState _status;
    private int _elapsed;
    private TimeSpan? _rejectedUntil;

    public event Action<BoundUserInterfaceMessage>? Command;
    public event Action<float, EntityUid>? Seek;

    public SwkJukeboxWindow() : base("jukebox", new Vector2(620, 560), new Vector2(460, 360))
    {
        Title = Loc.GetString("jukebox-menu-title");
    }

    protected override void EnteredTree()
    {
        base.EnteredTree();
        _locale.CultureChanged += RefreshLocale;
    }

    protected override void ExitedTree()
    {
        _locale.CultureChanged -= RefreshLocale;
        base.ExitedTree();
    }

    private void RefreshLocale(CultureInfo before, CultureInfo after)
    {
        Title = Loc.GetString("jukebox-menu-title");
        Publish();
    }

    public void Populate()
    {
        _catalog = _prototypes.EnumeratePrototypes<JukeboxPrototype>()
            .OrderBy(song => song.Name, StringComparer.CurrentCultureIgnoreCase).ToArray();
        _track = null;
        _duration = 0;
    }

    public void SetQueue(JukeboxQueueState queue)
    {
        _queue = queue;
        if (_catalog.Length > 0)
            Publish();
    }

    public void SetVolume(float volume)
    {
        _volume = volume;
        Publish();
    }

    public void Rejected()
    {
        _rejectedUntil = _timing.RealTime + TimeSpan.FromSeconds(2);
        Publish();
    }

    public void UpdateDeck(EntityUid? stream, ProtoId<JukeboxPrototype>? song, float volume, bool loop)
    {
        if (_stream != stream)
            _revision++;
        _stream = stream;
        _loop = loop;
        _volume = volume;
        if (_track?.ID != song?.Id)
        {
            _track = song is { } id && _prototypes.TryIndex(id, out var track) ? track : null;
            _duration = _track == null ? 0f :
                (float) _entities.System<AudioSystem>().GetAudioLength(new ResolvedPathSpecifier(_track.Path.Path)).TotalSeconds;
        }

        Sample();
        Publish();
    }

    private bool Sample()
    {
        _entities.TryGetComponent(_stream, out AudioComponent? audio);
        var status = audio?.State ?? AudioState.Stopped;
        var elapsed = audio is { State: not AudioState.Stopped }
            ? (int) Math.Clamp(((audio.PauseTime ?? _timing.CurTime) - audio.AudioStart).TotalSeconds, 0, _duration)
            : 0;
        var changed = status != _status || elapsed != _elapsed;
        _status = status;
        _elapsed = elapsed;
        if (_rejectedUntil is { } until && _timing.RealTime >= until)
        {
            _rejectedUntil = null;
            changed = true;
        }

        return changed;
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        if (Sample())
            Publish();
    }

    private void Publish()
    {
        var w = new SwkJsonWriter().StartObject()
            .Prop("type", "state").Prop("view", "jukebox")
            .Property("data").StartObject()
            .Prop("revision", _revision)
            .Prop("playing", _status == AudioState.Playing)
            .Prop("stopped", _status == AudioState.Stopped)
            .Prop("previous", _queue.CanGoPrevious)
            .Prop("canPlay", _track != null || _queue.Entries.Length > 0)
            .Prop("full", _queue.Entries.Length >= JukeboxQueueState.MaxEntries)
            .Prop("volume", _volume).Prop("loop", _loop)
            .Prop("position", _elapsed).Prop("duration", _duration)
            .Prop("track", _track?.Name ?? Loc.GetString("jukebox-deck-no-track"))
            .Prop("transport", Loc.GetString(_status == AudioState.Playing ? "jukebox-menu-buttonpause" : "jukebox-menu-buttonplay"))
            .Prop("stop", Loc.GetString("jukebox-menu-buttonstop"))
            .Prop("repeat", Loc.GetString(_loop ? "jukebox-deck-repeat-on" : "jukebox-deck-repeat-off"))
            .Prop("status", Loc.GetString(_status switch
            {
                AudioState.Playing => "jukebox-deck-playing",
                AudioState.Paused => "jukebox-deck-paused",
                _ => "jukebox-deck-standby",
            }))
            .Prop("hint", _rejectedUntil != null ? Loc.GetString("jukebox-deck-move-rejected")
                : _queue.Entries.Length == 0 ? Loc.GetString("jukebox-deck-empty")
                : Loc.GetString("jukebox-deck-queue-count", ("count", _queue.Entries.Length), ("limit", JukeboxQueueState.MaxEntries)))
            .Property("labels").StartObject();
        foreach (var key in new[] { "previous", "next", "library", "queue", "up", "down", "add", "remove", "search", "no-results" })
            w.Prop(key, Loc.GetString($"jukebox-deck-{key}"));
        w.EndObject().Property("entries").StartArray();
        foreach (var entry in _queue.Entries)
        {
            var name = _prototypes.TryIndex(entry.SongId, out var song) ? song.Name : entry.SongId.Id;
            w.StartObject().Prop("id", entry.Id).Prop("name", name).EndObject();
        }

        w.EndArray().Property("catalog").StartArray();
        foreach (var song in _catalog)
            w.StartObject().Prop("id", song.ID).Prop("name", song.Name).EndObject();
        PushStateJson(w.EndArray().EndObject().EndObject().ToString());
    }

    protected override void HandleAction(string action, SwkJsonNode payload)
    {
        if (!IsOpen)
            return;

        var value = payload.GetFloat("value", -1);
        var id = payload.GetInt("id", -1);
        var index = Array.FindIndex(_queue.Entries, entry => entry.Id == id);
        var song = payload.GetString("song");
        if (action == "seek" && _stream is { } stream && payload.GetInt("revision", -1) == _revision &&
            value >= 0 && value <= _duration && _status != AudioState.Stopped)
        {
            Seek?.Invoke(value, stream);
            return;
        }

        BoundUserInterfaceMessage? message = action switch
        {
            "play" => new JukeboxPlayingMessage(),
            "pause" => new JukeboxPauseMessage(),
            "stop" => new JukeboxStopMessage(),
            "loop" => new JukeboxToggleLoopMessage(),
            "volume" when value is >= 0 and <= 100 => new JukeboxSetVolumeMessage(value),
            "previous" when _queue.CanGoPrevious => new JukeboxQueueMessage(JukeboxQueueOperation.Previous),
            "next" when _queue.Entries.Length > 0 => new JukeboxQueueMessage(JukeboxQueueOperation.Next),
            "up" when index > 0 => new JukeboxQueueMessage(JukeboxQueueOperation.MoveUp, id),
            "down" when index >= 0 && index < _queue.Entries.Length - 1 => new JukeboxQueueMessage(JukeboxQueueOperation.MoveDown, id),
            "remove" when index >= 0 => new JukeboxQueueMessage(JukeboxQueueOperation.Remove, id),
            "add" when _queue.Entries.Length < JukeboxQueueState.MaxEntries && _catalog.Any(item => item.ID == song)
                => new JukeboxQueueMessage(JukeboxQueueOperation.Add, 0, new ProtoId<JukeboxPrototype>(song)),
            _ => null,
        };
        if (message != null)
            Command?.Invoke(message);
    }
}
