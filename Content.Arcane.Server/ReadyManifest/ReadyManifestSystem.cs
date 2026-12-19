using System.Linq;
using Content.Arcane.Shared.ReadyManifest;
using Content.Server.EUI;
using Content.Server.GameTicking;
using Content.Server.Preferences.Managers;
using Content.Shared.CCVar;
using Content.Shared.GameTicking;
using Content.Shared.Preferences;
using Content.Shared.Roles;
using Robust.Shared.Configuration;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Arcane.Server.ReadyManifest;

/// <summary>
/// Shows lobby players which characters are ready for which jobs.
/// </summary>
public sealed partial class ReadyManifestSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IServerPreferencesManager _prefs = default!;
    [Dependency] private EuiManager _eui = default!;
    [Dependency] private ServerGameTicker _gameTicker = default!;
    [Dependency] private RoundstartJobsSystem _jobs = default!;

    /// <summary>
    /// Medium-priority jobs with at least this weight (heads) are listed too.
    /// </summary>
    private const int MinJobWeightForAutoInclude = 10;

    private static readonly TimeSpan RefreshInterval = TimeSpan.FromSeconds(2);

    private readonly Dictionary<ICommonSession, ReadyManifestEui> _openEuis = new();
    private TimeSpan _nextRefresh;

    /// <summary>
    /// The manifest all open windows show, built once per refresh instead of once per viewer.
    /// </summary>
    private Dictionary<ProtoId<JobPrototype>, List<ReadyManifestCharacter>>? _manifest;

    public Dictionary<ProtoId<JobPrototype>, List<ReadyManifestCharacter>> CurrentManifest => _manifest ??= BuildManifest();

    public override void Initialize()
    {
        base.Initialize();

        SubscribeNetworkEvent<RequestReadyManifestMessage>(OnRequest);
        SubscribeLocalEvent<GameRunLevelChangedEvent>(OnRunLevelChanged);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => CloseWindows());
        _jobs.ReservationsChanged += RequestRefresh;
    }

    public override void Shutdown()
    {
        _jobs.ReservationsChanged -= RequestRefresh;
        base.Shutdown();
    }

    private void RequestRefresh()
    {
        // Coalesce any reservation changes in this tick into the next manifest update.
        _nextRefresh = TimeSpan.Zero;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (_openEuis.Count == 0 || _timing.CurTime < _nextRefresh)
            return;

        _nextRefresh = _timing.CurTime + RefreshInterval;
        RefreshManifest();
        foreach (var eui in _openEuis.Values)
            eui.RefreshIfChanged();
    }

    private void RefreshManifest()
    {
        var current = BuildManifest();
        if (_manifest == null || current.Count != _manifest.Count)
        {
            _manifest = current;
            return;
        }

        foreach (var (job, characters) in current)
        {
            if (_manifest.TryGetValue(job, out var previous) && previous.SequenceEqual(characters))
                continue;

            _manifest = current;
            return;
        }
    }

    private void OnRequest(RequestReadyManifestMessage message, EntitySessionEventArgs args)
    {
        if (_gameTicker.RunLevel != GameRunLevel.PreRoundLobby
            || !_gameTicker.PlayerGameStatuses.TryGetValue(args.SenderSession.UserId, out var status)
            || status == PlayerGameStatus.JoinedGame
            || !_cfg.GetCVar(CCVars.CrewManifestWithoutEntity)
            || _openEuis.ContainsKey(args.SenderSession))
            return;

        // Opening a window must reflect ready changes since the previous periodic refresh.
        RefreshManifest();
        var eui = new ReadyManifestEui(this, _jobs);
        _openEuis.Add(args.SenderSession, eui);
        _eui.OpenEui(eui, args.SenderSession);
        eui.StateDirty();
    }

    private void OnRunLevelChanged(GameRunLevelChangedEvent ev)
    {
        if (ev.New != GameRunLevel.PreRoundLobby)
            CloseWindows();
    }

    private void CloseWindows()
    {
        foreach (var eui in _openEuis.Values.ToArray())
            eui.Close();

        _manifest = null;
    }

    public void OnEuiClosed(ICommonSession session)
    {
        _openEuis.Remove(session);
    }

    public Dictionary<ProtoId<JobPrototype>, List<ReadyManifestCharacter>> BuildManifest()
    {
        var weights = _proto.TryIndex(JobWeightPrototype.Default, out var weightProto)
            ? weightProto.Weights
            : new Dictionary<ProtoId<JobPrototype>, int>();

        var manifest = new Dictionary<ProtoId<JobPrototype>, List<ReadyManifestCharacter>>();
        foreach (var (userId, status) in _gameTicker.PlayerGameStatuses)
        {
            if (status != PlayerGameStatus.ReadyToPlay
                || !_prefs.TryGetCachedPreferences(userId, out var preferences)
                || preferences.SelectedCharacter is not { } profile)
                continue;

            // Keep the character's ordinary preferences for fallback, without duplicating the reserved job.
            var reserved = _jobs.EligibleReadyReservation(userId);
            if (reserved is { } reservation)
                manifest.GetOrNew(reservation.Job).Add(new ReadyManifestCharacter(profile.Name, reservation.AdminName));

            foreach (var (job, priority) in profile.JobPriorities)
            {
                if (reserved?.Job == job)
                    continue;

                var include = priority == JobPriority.High
                              || priority > JobPriority.Never && weights.GetValueOrDefault(job) >= MinJobWeightForAutoInclude;
                if (!include)
                    continue;

                // One entry per ready player: names are not unique between accounts.
                manifest.GetOrNew(job).Add(new ReadyManifestCharacter(profile.Name));
            }
        }

        return manifest;
    }
}
