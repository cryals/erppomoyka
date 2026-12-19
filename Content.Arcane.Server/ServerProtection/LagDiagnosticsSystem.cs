using Content.Arcane.Common.CCVar;
using Content.Arcane.Shared.Achievements;
using Content.Arcane.Shared.ReadyManifest;
using Content.Server.GameTicking;
using Content.Shared.GameTicking;
using Content.Shared.Ghost.Systems;
using Robust.Server.GameStates;
using Robust.Shared.Configuration;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Arcane.Server.ServerProtection;

public sealed partial class LagDiagnosticsSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _config = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private ServerGameTicker _ticker = default!;
    [Dependency] private IServerGameStateManager _states = default!;

    private readonly Dictionary<(long Connection, PlayerGameStatus? Status, string Event), long> _requests = new();
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(10);
    private TimeSpan _start;
    private uint _startTick;
    private long _sentBytes;
    private bool _enabled;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<RequestReadyManifestMessage>(CountRequest);
        SubscribeNetworkEvent<RequestAchievementsEvent>(CountRequest);
        SubscribeNetworkEvent<GhostWarpsRequestEvent>(CountRequest);
        Subs.CVar(_config, ArcaneCCVars.LagDiagnostics, enabled =>
        {
            if (_enabled == enabled)
                return;
            _enabled = enabled;
            _requests.Clear();
            if (enabled)
            {
                StartWindow(_net.Statistics.SentBytes);
                _states.ClientAck += CountAck;
                _states.ClientRequestFull += CountFullRequest;
            }
            else
                UnsubscribeStateEvents();
        }, true);
    }

    public override void Shutdown()
    {
        UnsubscribeStateEvents();
        base.Shutdown();
    }

    private void UnsubscribeStateEvents()
    {
        _states.ClientAck -= CountAck;
        _states.ClientRequestFull -= CountFullRequest;
    }

    private void CountAck(ICommonSession session, GameTick tick) => Count(session, "MsgStateAck");

    private void CountFullRequest(ICommonSession session, GameTick tick, NetEntity? missing) => Count(session, "MsgStateRequestFull");

    private void CountRequest<T>(T message, EntitySessionEventArgs args) where T : EntityEventArgs
    {
        if (_enabled)
            Count(args.SenderSession, typeof(T).Name);
    }

    private void Count(ICommonSession session, string type)
    {
        PlayerGameStatus? status = _ticker.PlayerGameStatuses.TryGetValue(session.UserId, out var value) ? value : null;
        var key = (session.Channel.ConnectionId, status, type);
        _requests[key] = _requests.GetValueOrDefault(key) + 1;
    }

    private void StartWindow(long sentBytes)
    {
        _start = _timing.RealTime;
        _startTick = _timing.CurTick.Value;
        _sentBytes = sentBytes;
    }

    public override void Update(float frameTime)
    {
        if (!_enabled || _timing.RealTime - _start < Interval)
            return;

        var elapsed = (_timing.RealTime - _start).TotalSeconds;
        var ticks = _timing.CurTick.Value - _startTick;
        var sentBytes = _net.Statistics.SentBytes;
        Log.Info($"window_s={elapsed:F2} ticks={ticks} phase={_ticker.RunLevel} entities={EntityManager.EntityCount} connections={_net.ChannelCount} sent_bytes={sentBytes - _sentBytes}");
        foreach (var ((connection, status, type), count) in _requests)
            Log.Info($"connection={connection} player_status={status} event={type} count={count}");
        _requests.Clear();
        StartWindow(sentBytes);
    }
}
