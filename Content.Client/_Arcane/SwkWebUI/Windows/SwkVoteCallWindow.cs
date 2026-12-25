using System.Numerics;
using Content.Client.Gameplay;
using Content.Client.Voting;
using Content.Shared.CCVar;
using Content.Shared.Ghost;
using Content.Shared.Ghost.Systems;
using Content.Shared.Voting;
using Robust.Client.Console;
using Robust.Client.State;
using Robust.Shared.Configuration;
using Robust.Shared.Network;
using Robust.Shared.Timing;

namespace Content.Client._Arcane.SwkWebUI.Windows;

public sealed partial class SwkVoteCallWindow : SwkWindow
{
    [Dependency] private IClientConsoleHost _consoleHost = default!;
    [Dependency] private IVoteManager _voteManager = default!;
    [Dependency] private IGameTiming _gameTiming = default!;
    [Dependency] private IClientNetManager _netManager = default!;
    [Dependency] private IEntityManager _entityManager = default!;
    [Dependency] private IEntityNetworkManager _entNetManager = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IStateManager _state = default!;

    private readonly VotingSystem _votingSystem;
    private readonly Dictionary<string, (NetEntity Entity, string Name)> _players = new();
    private bool _isAllowedVotekick;
    private float _pollAccumulator;
    private string? _lastJson;

    public SwkVoteCallWindow() : base("vote_call", new Vector2(480, 440), new Vector2(380, 340))
    {
        IoCManager.InjectDependencies(this);
        _votingSystem = _entityManager.System<VotingSystem>();
        Title = Loc.GetString("ui-vote-create-title");
        _state.OnStateChanged += OnStateChanged;
    }

    protected override void Opened()
    {
        base.Opened();
        _netManager.ClientSendMessage(new MsgVoteMenu());
        _voteManager.CanCallVoteChanged += CanCallVoteChanged;
        _votingSystem.VotePlayerListResponse += OnPlayerListResponse;
        _votingSystem.RequestVotePlayerList();
        PushState(force: true);
    }

    public override void Close()
    {
        base.Close();
        _voteManager.CanCallVoteChanged -= CanCallVoteChanged;
        _votingSystem.VotePlayerListResponse -= OnPlayerListResponse;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _state.OnStateChanged -= OnStateChanged;
            _voteManager.CanCallVoteChanged -= CanCallVoteChanged;
            _votingSystem.VotePlayerListResponse -= OnPlayerListResponse;
        }
        base.Dispose(disposing);
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        _pollAccumulator += args.DeltaSeconds;
        if (_pollAccumulator < 0.5f)
            return;

        _pollAccumulator = 0f;
        PushState(force: false);
    }

    protected override void HandleAction(string action, SwkJsonNode payload)
    {
        switch (action)
        {
            case "selectType":
                if ((StandardVoteType) payload.GetInt("typeId") == StandardVoteType.Votekick && _isAllowedVotekick)
                    _votingSystem.RequestVotePlayerList();
                break;
            case "follow":
                var userId = payload.GetString("userId");
                if (_players.TryGetValue(userId, out var target))
                    _entNetManager.SendSystemNetworkMessage(new GhostWarpToTargetRequestEvent(target.Entity));
                break;
            case "createVote":
                var type = (StandardVoteType) payload.GetInt("typeId");
                if (type == StandardVoteType.Votekick)
                {
                    var playerId = payload.GetString("playerId");
                    var reasonId = payload.GetString("reasonId");
                    if (!string.IsNullOrWhiteSpace(playerId) && !string.IsNullOrWhiteSpace(reasonId))
                        _consoleHost.LocalShell.RemoteExecuteCommand($"createvote {type} {playerId} {reasonId}");
                }
                else
                {
                    _consoleHost.LocalShell.RemoteExecuteCommand($"createvote {type}");
                }
                Close();
                break;
        }
    }

    private void OnStateChanged(StateChangedEventArgs obj)
    {
        if (obj.NewState is GameplayState)
            Close();
    }

    private void CanCallVoteChanged(bool canCall)
    {
        if (!canCall)
            Close();
    }

    private void OnPlayerListResponse(VotePlayerListResponseEvent msg)
    {
        _players.Clear();
        foreach (var (userId, netEnt, name) in msg.Players)
            _players[userId.ToString()] = (netEnt, name);

        _isAllowedVotekick = !msg.Denied;
        PushState(force: true);
    }

    private void PushState(bool force)
    {
        var title = Loc.GetString("ui-vote-create-title");
        var notTrusted = Loc.GetString("ui-vote-trusted-users-notice",
            ("timeReq", _cfg.GetCVar(CCVars.VotekickEligibleVoterDeathtime)));

        var w = new SwkJsonWriter(1536);
        w.StartObject()
            .Prop("type", "state")
            .Prop("view", "vote_call")
            .Prop("title", title)
            .Property("data").StartObject()
                .Prop("title", title)
                .Prop("isAllowedVotekick", _isAllowedVotekick)
                .Prop("notTrustedText", notTrusted);

        w.Property("types").StartArray();
        foreach (var voteType in Enum.GetValues<StandardVoteType>())
        {
            var labelKey = voteType switch
            {
                StandardVoteType.Restart => "ui-vote-type-restart",
                StandardVoteType.Preset => "ui-vote-type-gamemode",
                StandardVoteType.Map => "ui-vote-type-map",
                StandardVoteType.Votekick => "ui-vote-type-votekick",
                _ => voteType.ToString(),
            };

            var available = _voteManager.CanCallStandardVote(voteType, out var timeout);
            var timeoutText = string.Empty;
            if (!available)
            {
                if (timeout == TimeSpan.Zero)
                {
                    timeoutText = Loc.GetString("ui-vote-type-not-available");
                }
                else
                {
                    var remaining = timeout - _gameTiming.RealTime;
                    if (remaining < TimeSpan.Zero)
                        remaining = TimeSpan.Zero;
                    timeoutText = Loc.GetString("ui-vote-type-timeout", ("remaining", remaining.ToString("mm\\:ss")));
                }
            }

            w.StartObject()
                .Prop("id", (int) voteType)
                .Prop("key", voteType.ToString())
                .Prop("label", Loc.GetString(labelKey))
                .Prop("available", available)
                .Prop("timeoutText", timeoutText)
                .Prop("isVotekick", voteType == StandardVoteType.Votekick)
            .EndObject();
        }
        w.EndArray();

        w.Property("players").StartArray();
        foreach (var (userId, (_, name)) in _players)
        {
            w.StartObject()
                .Prop("id", userId)
                .Prop("name", name)
            .EndObject();
        }
        w.EndArray();

        w.Property("reasons").StartArray();
        w.StartObject().Prop("id", VotekickReasonType.Raiding.ToString()).Prop("label", Loc.GetString("ui-vote-votekick-type-raiding")).EndObject();
        w.StartObject().Prop("id", VotekickReasonType.Cheating.ToString()).Prop("label", Loc.GetString("ui-vote-votekick-type-cheating")).EndObject();
        w.StartObject().Prop("id", VotekickReasonType.Spam.ToString()).Prop("label", Loc.GetString("ui-vote-votekick-type-spamming")).EndObject();
        w.EndArray();

        w.EndObject().EndObject();

        var json = w.ToString();
        if (!force && json == _lastJson)
            return;

        _lastJson = json;
        PushStateJson(json);
    }
}
