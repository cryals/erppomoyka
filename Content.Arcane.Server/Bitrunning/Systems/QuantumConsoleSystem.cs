using System.Linq;
using Content.Arcane.Server.Bitrunning.Components;
using Content.Arcane.Server.Fishing.Weather;
using Content.Arcane.Server.Fishing.Workbench;
using Content.Arcane.Shared.Bitrunning;
using Content.Arcane.Shared.Bitrunning.Components;
using Content.Arcane.Shared.Bitrunning.Prototypes;
using Content.Arcane.Common.Bitrunning.Components;
using Content.Server.Popups;
using Content.Shared.DeviceLinking;
using Content.Shared.DeviceLinking.Events;
using Content.Shared.Emag.Components;
using Robust.Server.GameObjects;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Arcane.Server.Bitrunning.Systems;

public sealed partial class QuantumConsoleSystem : EntitySystem
{
    [Dependency] private UserInterfaceSystem _ui = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private QuantumServerSystem _server = default!;
    [Dependency] private BitrunningDomainSystem _domains = default!;
    [Dependency] private SharedDeviceLinkSystem _deviceLink = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private FishingWeatherSystem _fishingWeather = default!;
    [Dependency] private FishingResearchLifecycleSystem _fishingReceipts = default!;

    private static readonly TimeSpan UiRefresh = TimeSpan.FromSeconds(1);
    private const string ServerSinkPort = "BitrunningConsoleSink";
    private TimeSpan _nextRefresh;
    private readonly HashSet<EntityUid> _openUis = new();
    private readonly List<BitrunningDomainListing> _domainBuffer = new();
    private readonly List<BitrunningOccupantListing> _occupantBuffer = new();

    public override void Initialize()
    {
        SubscribeLocalEvent<QuantumConsoleComponent, ComponentInit>(OnInit);
        SubscribeLocalEvent<QuantumConsoleComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<QuantumConsoleComponent, BoundUIOpenedEvent>(OnUiOpened);
        SubscribeLocalEvent<QuantumConsoleComponent, BoundUIClosedEvent>(OnUiClosed);
        SubscribeLocalEvent<QuantumConsoleComponent, ComponentShutdown>(OnConsoleShutdown);
        SubscribeLocalEvent<QuantumConsoleComponent, QuantumConsoleLoadDomainMessage>(OnLoadDomain);
        SubscribeLocalEvent<QuantumConsoleComponent, QuantumConsoleRandomDomainMessage>(OnRandomDomain);
        SubscribeLocalEvent<QuantumConsoleComponent, QuantumConsoleStopDomainMessage>(OnStopDomain);
        SubscribeLocalEvent<QuantumConsoleComponent, QuantumConsoleRefreshMessage>(OnRefresh);
        SubscribeLocalEvent<QuantumConsoleComponent, NewLinkEvent>(OnNewLink);
        SubscribeLocalEvent<QuantumConsoleComponent, PortDisconnectedEvent>(OnPortDisconnected);
    }

    private void OnInit(Entity<QuantumConsoleComponent> ent, ref ComponentInit args)
    {
        _deviceLink.EnsureSinkPorts(ent.Owner, ServerSinkPort);
    }

    private void OnMapInit(Entity<QuantumConsoleComponent> ent, ref MapInitEvent args)
    {
        RefreshLinkedServer(ent);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (_timing.CurTime < _nextRefresh)
            return;

        _nextRefresh = _timing.CurTime + UiRefresh;

        if (_openUis.Count == 0)
            return;

        List<EntityUid>? removedUids = null;
        foreach (var uid in _openUis)
        {
            if (!TryComp<QuantumConsoleComponent>(uid, out var comp) || !_ui.IsUiOpen(uid, QuantumConsoleUiKey.Key))
            {
                removedUids ??= new();
                removedUids.Add(uid);
                continue;
            }

            UpdateUi((uid, comp));
        }

        if (removedUids == null)
            return;

        foreach (var uid in removedUids)
        {
            _openUis.Remove(uid);
        }
    }

    private void OnUiOpened(Entity<QuantumConsoleComponent> ent, ref BoundUIOpenedEvent args)
    {
        _openUis.Add(ent.Owner);
        UpdateUi(ent);
    }

    private void OnUiClosed(Entity<QuantumConsoleComponent> ent, ref BoundUIClosedEvent args)
    {
        if (!_ui.IsUiOpen(ent.Owner, QuantumConsoleUiKey.Key))
            _openUis.Remove(ent.Owner);
    }

    private void OnConsoleShutdown(Entity<QuantumConsoleComponent> ent, ref ComponentShutdown args)
    {
        _openUis.Remove(ent.Owner);
    }

    private void OnLoadDomain(Entity<QuantumConsoleComponent> ent, ref QuantumConsoleLoadDomainMessage args)
    {
        var server = FindServer(ent);
        if (server == null)
        {
            NotifyDeployRefused(ent, args);
            UpdateUi(ent);
            return;
        }

        var receiptBoot = _fishingReceipts.PrepareReceiptBoot(ent.Owner, ent.Comp, server.Value, args);
        var booted = _server.TryColdBoot(server.Value, args.DomainId);
        if (receiptBoot != null)
        {
            if (booted) _fishingReceipts.ObserveReceiptBoot(receiptBoot);
            else _fishingReceipts.CancelReceiptBoot(receiptBoot);
        }
        // A live request can become stale, or real map/stock loading can refuse after preflight.
        // Report only the actual refusal, to this console's requester, never a guessed hidden cause.
        if (!booted)
            NotifyDeployRefused(ent, args);
        UpdateUi(ent);
    }

    private void NotifyDeployRefused(Entity<QuantumConsoleComponent> ent, QuantumConsoleLoadDomainMessage args)
    {
        if (Exists(args.Actor) && _ui.IsUiOpen(ent.Owner, QuantumConsoleUiKey.Key, args.Actor))
            _popup.PopupEntity(Loc.GetString("bitrunning-ui-deploy-refused"), ent.Owner, args.Actor);
    }

    private void OnRandomDomain(Entity<QuantumConsoleComponent> ent, ref QuantumConsoleRandomDomainMessage args)
    {
        var server = FindServer(ent);
        if (server == null)
            return;

        var domain = _server.GetRandomDomainId(server.Value);
        if (domain == null)
            return;

        _server.TryColdBoot(server.Value, domain, true);
        UpdateUi(ent);
    }

    private void OnStopDomain(Entity<QuantumConsoleComponent> ent, ref QuantumConsoleStopDomainMessage args)
    {
        var serverUid = FindServer(ent);
        if (serverUid == null || !TryComp<QuantumServerComponent>(serverUid, out var serverComp))
            return;

        _server.StopDomain((serverUid.Value, serverComp));
        UpdateUi(ent);
    }

    private void OnRefresh(Entity<QuantumConsoleComponent> ent, ref QuantumConsoleRefreshMessage args)
    {
        UpdateUi(ent);
    }

    private void UpdateUi(Entity<QuantumConsoleComponent> ent)
    {
        var serverUid = FindServer(ent);
        if (serverUid == null || !TryComp<QuantumServerComponent>(serverUid, out var server))
        {
            _ui.SetUiState(ent.Owner,
                QuantumConsoleUiKey.Key,
                new QuantumConsoleBoundUiState(
                connected: false,
                server: null,
                currentDomain: null,
                occupants: 0,
                connectedPods: 0,
                serverPoints: 0,
                scannerTier: 0,
                state: BitrunningServerState.Ready,
                extremeDifficultyUnlocked: false,
                cooldownTotalSeconds: 0f,
                cooldownRemainingSeconds: 0f,
                domains: new List<BitrunningDomainListing>(),
                connectedAvatars: new List<BitrunningOccupantListing>()));
            return;
        }

        _domainBuffer.Clear();
        var emagged = HasComp<EmaggedComponent>(serverUid.Value);
        foreach (var domain in _domains.GetAllDomains()
                     .OrderBy(d => d.Difficulty)
                     .ThenBy(d => d.Cost)
                     .ThenBy(d => d.ID))
        {
            if (domain.Difficulty == BitrunningDifficulty.Extreme && !emagged)
                continue;

            _domainBuffer.Add(new BitrunningDomainListing(
                domain.ID,
                _domains.GetDisplayName(domain, server.ScannerTier, server.Points),
                _domains.GetDisplayDescription(domain, server.ScannerTier, server.Points),
                domain.Cost,
                _domains.GetDisplayReward(domain, server.ScannerTier, server.Points),
                domain.Difficulty,
                domain.IsModular,
                domain.HasSecondaryObjectives,
                domain.IsFishing && domain.Difficulty == BitrunningDifficulty.Peaceful,
                _server.GetDeployAvailability(serverUid.Value, domain.ID),
                GetFishingWeatherAdvice(domain, server)));
        }

        _occupantBuffer.Clear();
        foreach (var uid in server.ActiveConnections)
        {
            if (!Exists(uid))
                continue;

            var name = Name(uid);
            var noHit = CompOrNull<AvatarConnectionComponent>(uid)?.NoHit ?? false;
            _occupantBuffer.Add(new BitrunningOccupantListing(name, noHit));
        }

        var cooldownTotal = (float) server.Cooldown.TotalSeconds;
        var cooldownRemaining = Math.Max(0f, (float) (server.CooldownEndTime - _timing.CurTime).TotalSeconds);
        var connectedPods = 0;
        var netpodQuery = EntityQueryEnumerator<NetpodComponent>();
        while (netpodQuery.MoveNext(out _, out var pod))
        {
            if (pod.LinkedServer == serverUid)
                connectedPods++;
        }

        _ui.SetUiState(ent.Owner,
            QuantumConsoleUiKey.Key,
            new QuantumConsoleBoundUiState(
            connected: true,
            server: GetNetEntity(serverUid.Value),
            currentDomain: server.CurrentDomain,
            occupants: server.ActiveConnections.Count,
            connectedPods: connectedPods,
            serverPoints: server.Points,
            scannerTier: server.ScannerTier,
            state: server.State,
            extremeDifficultyUnlocked: emagged,
            cooldownTotalSeconds: cooldownTotal,
            cooldownRemainingSeconds: cooldownRemaining,
            domains: _domainBuffer.ToList(),
            connectedAvatars: _occupantBuffer.ToList()));
    }

    private FishingWeatherAdvice? GetFishingWeatherAdvice(BitrunningVirtualDomainPrototype domain, QuantumServerComponent server)
    {
        // A redacted row already has an internal ID. Do not expose a forecast through that ID.
        // Only actual opted-in canonical fishing domains; an authored clock alone is not public access.
        var canonical = domain.ID switch
        {
            "LoneStarLake" => domain.MapPath == new ResPath("/Maps/_Arcane/Bitrun/fishing/lone-star-lake.yml"),
            "MudwaterRiver" => domain.MapPath == new ResPath("/Maps/_Arcane/Bitrun/fishing/mudwater-river.yml"),
            "EmeraldLake" => domain.MapPath == new ResPath("/Maps/_Arcane/Bitrun/fishing/emerald-lake.yml"),
            _ => false,
        };
        if (!canonical || !domain.IsFishing || domain.Difficulty != BitrunningDifficulty.Peaceful ||
            !BitrunningDomainSystem.CanViewName(domain, server.ScannerTier, server.Points) ||
            domain.FishingEnvironmentProfile is not { } profile || profile.Id != domain.ID ||
            !_fishingWeather.TryGetForecast(profile, out var forecast))
        {
            return null;
        }

        return FishingWeatherAdviceProjection.FromForecast(forecast);
    }

    private EntityUid? FindServer(Entity<QuantumConsoleComponent> ent)
    {
        if (ent.Comp.LinkedServerId is { } linkedUid && Exists(linkedUid) && HasComp<QuantumServerComponent>(linkedUid))
            return linkedUid;

        RefreshLinkedServer(ent);
        return ent.Comp.LinkedServerId;
    }

    private void OnNewLink(Entity<QuantumConsoleComponent> ent, ref NewLinkEvent args)
    {
        if (args.Sink != ent.Owner || args.SinkPort != ServerSinkPort)
            return;

        if (!HasComp<QuantumServerComponent>(args.Source))
            return;

        ent.Comp.LinkedServerId = args.Source;
    }

    private static void OnPortDisconnected(Entity<QuantumConsoleComponent> ent, ref PortDisconnectedEvent args)
    {
        // Without the other end's uid the cached link cannot be trusted: drop it and re-read the graph on next use.
        if (args.Port != ServerSinkPort || args.RemovedPortUid != null && ent.Comp.LinkedServerId != args.RemovedPortUid)
            return;

        ent.Comp.LinkedServerId = null;
    }

    private void RefreshLinkedServer(Entity<QuantumConsoleComponent> ent)
    {
        if (!TryComp<DeviceLinkSinkComponent>(ent.Owner, out var sink))
            return;

        foreach (var source in sink.LinkedSources)
        {
            if (!HasComp<QuantumServerComponent>(source))
                continue;

            ent.Comp.LinkedServerId = source;
            return;
        }

        ent.Comp.LinkedServerId = null;
    }
}
