using Content.Shared.Audio.Jukebox;
using Robust.Client.Audio;
using Robust.Client.UserInterface;
using Robust.Shared.Audio.Components;
using Robust.Shared.Prototypes;

// Arcane-Start
using Content.Client._Arcane.Audio.Jukebox;
using Content.Client._Arcane.SwkWebUI;
using Content.Client._Arcane.SwkWebUI.Windows;
// Arcane-End

namespace Content.Client.Audio.Jukebox;

public sealed partial class JukeboxBoundUserInterface : BoundUserInterface
{
    [Dependency] private IPrototypeManager _protoManager = default!;

    [ViewVariables]
    private JukeboxDeckWindow? _menu; // Arcane-Edit: JukeboxMenu > JukeboxDeckWindow

    private ProtoId<JukeboxPrototype>? _displayedSong; // Arcane

    public JukeboxBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey)
    {
        IoCManager.InjectDependencies(this);
    }

    protected override void Open()
    {
        base.Open();

        // Arcane-Start
        if (SwkWebUiSupport.IsSwkEnabled())
        {
            _swk = this.OpenSwk<SwkJukeboxWindow>(() => OpenLegacy(true));
            _swk.Command += SendMessage;
            _swk.Seek += SetTime;
            _swk.SetQueue(_queue);
            PopulateMusic();
            return;
        }

        OpenLegacy();
    }

    private SwkJukeboxWindow? _swk;
    private JukeboxQueueState _queue = new([], false);

    private void OpenLegacy(bool fallback = false)
    {
        _swk = null;
        // Arcane-End
        _menu = fallback ? this.CreateFallbackWindow<JukeboxDeckWindow>() : this.CreateWindow<JukeboxDeckWindow>(); // Arcane-Edit: JukeboxMenu > fallback-aware JukeboxDeckWindow
        _menu.SetQueue(_queue); // Arcane

        _menu.OnPlayPressed += args =>
        {
            if (args)
            {
                SendMessage(new JukeboxPlayingMessage());
            }
            else
            {
                SendMessage(new JukeboxPauseMessage());
            }
        };

        _menu.OnStopPressed += () =>
        {
            SendMessage(new JukeboxStopMessage());
        };

        _menu.OnQueueAction += SendMessage; // Arcane-Edit: select a single song > edit the jukebox queue

        _menu.SetTime += SetTime;
        // Arcane-Start
        _menu.SetVolume += volume => SendMessage(new JukeboxSetVolumeMessage(volume));
        _menu.OnLoopToggled += () => SendMessage(new JukeboxToggleLoopMessage());
        // Arcane-End
        PopulateMusic();
        Reload();
    }

    /// <summary>
    /// Reloads the attached menu if it exists.
    /// </summary>
    public void Reload()
    {
        // Arcane-Start
        if (_swk != null && EntMan.TryGetComponent<JukeboxComponent>(Owner, out var current))
        {
            _swk.UpdateDeck(current.AudioStream, current.SelectedSongId, current.Volume, current.LoopEnabled);
            return;
        }
        // Arcane-End
        if (_menu == null || !EntMan.TryGetComponent(Owner, out JukeboxComponent? jukebox))
            return;

        _menu.SetAudioStream(jukebox.AudioStream);
        // Arcane-Start
        _menu.SetVolumeSlider(jukebox.Volume);
        _menu.SetLoopButton(jukebox.LoopEnabled);
        // Arcane-End

        // Arcane-Edit-Start: only resolve audio metadata when the selected track changes
        if (_displayedSong == jukebox.SelectedSongId)
            return;

        _displayedSong = jukebox.SelectedSongId;
        if (_displayedSong is { } songId && _protoManager.TryIndex(songId, out var songProto))
        {
            var length = EntMan.System<AudioSystem>().GetAudioLength(songProto.Path.Path.ToString());
            _menu.UpdateTrack(songId, songProto.Name, (float)length.TotalSeconds);
        }
        else
        {
            _menu.UpdateTrack(null, null, 0f);
        }
        // Arcane-Edit-End
    }

    public void PopulateMusic()
    {
        _swk?.Populate(); // Arcane
        _menu?.Populate(_protoManager.EnumeratePrototypes<JukeboxPrototype>());
        // Arcane-Start: a prototype reload may update the selected track metadata without changing its ID
        _displayedSong = null;
        Reload();
        // Arcane-End
    }

    public void SelectSong(ProtoId<JukeboxPrototype> songid)
    {
        SendMessage(new JukeboxSelectedMessage(songid));
    }

    public void SetTime(float time)
    {
        // Arcane-Edit-Start: Forward seeks with the active audio stream ID.
        if (EntMan.TryGetComponent(Owner, out JukeboxComponent? jukebox) && jukebox.AudioStream is { } stream)
            SetTime(time, stream);
        // Arcane-Edit-End
    }
}
