using System.Collections.Immutable;
using System.Linq;
using System.Numerics;
using Content.Arcane.Common.Bitrunning.Components;
using Content.Arcane.Server.Bitrunning.Components;
using Content.Arcane.Shared.Bitrunning;
using Content.Arcane.Shared.Bitrunning.Components;
using Content.Arcane.Shared.Bitrunning.Prototypes;
using Content.Arcane.Shared.Bitrunning.Systems;
using Content.Goobstation.Shared.Fishing.Components;
using Content.Shared.Access.Components;
using Content.Shared.DeviceLinking;
using Content.Shared.DoAfter;
using Content.Shared.EntityTable;
using Content.Shared.Item;
using Content.Shared.Mind;
using Content.Shared.Mobs.Systems;
using Content.Shared.Power.EntitySystems;
using Content.Shared.Station.Components;
using Content.Shared.Storage;
using Content.Shared.Storage.Components;
using Robust.Shared.Containers;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics.Events;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Arcane.Server.Fishing.Workbench;

internal enum FishingRunReceiptDenial
{
    None, StaleRun, OwnerContinuity, CatchOrder, Token, Delivery, MappedExit, StationOwnership,
}

/// <summary>Station-local immutable evidence, not a fragment, currency, permission, or recipe grant.</summary>
internal readonly record struct FishingStationRunReceipt(Guid RunId, EntityUid Station, int Round,
    EntityUid Server, EntityUid DomainMap, EntityUid DomainGrid, TimeSpan Started,
    NetUserId User, EntityUid Avatar, EntityUid Body, EntityUid Card, EntityUid Mind, EntityUid Pod,
    ImmutableArray<VerifiedFishingCatch> Catches, EntityUid Cargo, EntityUid Sensor,
    EntityUid Byteforge, EntityUid Reward, int PulseBefore, int PulseAfter,
    ImmutableArray<EntityUid> RewardContents, TimeSpan TokenAt, TimeSpan DeliveredAt,
    EntityUid Exit, TimeSpan MappedExitStartedAt, TimeSpan ReturnedAt);

internal readonly record struct FishingRunReceiptProgress(Guid RunId, int Catches, EntityUid? Cargo,
    EntityUid? Reward, bool PendingMappedExit, FishingRunReceiptDenial Denial);

public sealed partial class FishingResearchLifecycleSystem
{
    [Dependency] private SharedDeviceLinkSystem _receiptLinks = default!;
    [Dependency] private SharedUserInterfaceSystem _receiptUi = default!;
    [Dependency] private SharedPowerReceiverSystem _receiptPower = default!;
    [Dependency] private BitrunningPointsSystem _receiptAccounts = default!;
    [Dependency] private SharedMindSystem _receiptMinds = default!;
    [Dependency] private MobStateSystem _receiptMobs = default!;
    [Dependency] private FloatCycleSystem _receiptFishing = default!;
    [Dependency] private EntityTableSystem _receiptTables = default!;
    [Dependency] private IGameTiming _receiptTiming = default!;

    // One observer per native server run, no serialized or user-facing fields.
    private readonly Dictionary<EntityUid, ReceiptRun> _receiptRuns = new();
    private readonly Dictionary<EntityUid, ReceiptBoot> _receiptBootAttempts = new();
    private readonly Dictionary<EntityUid, Dictionary<Guid, FishingStationRunReceipt>> _receiptHistory = new();

    internal sealed record ReceiptEndpoint(EntityUid Uid, EntityUid Grid, EntityUid Map, Component Identity);
    internal sealed record ReceiptBoot(EntityUid Station, int Round, StationDataComponent Data,
        FishingResearchStationLedgerComponent Marker, ReceiptEndpoint Console, ReceiptEndpoint Server,
        ReceiptEndpoint Byteforge, EntityUid Requester, ICommonSession Session, int Before);
    internal sealed record ReceiptAdmission(Guid RunId, EntityUid Server, ReceiptEndpoint Pod,
        ContainerSlot Slot, EntityUid Body, EntityUid Card, IdCardComponent CardIdentity,
        EntityUid Mind, MindComponent MindIdentity, ICommonSession Session);
    internal sealed record ReceiptDelivery(Guid RunId, EntityUid Server, EntityUid Cargo,
        EntityUid Sensor, EntityUid Forge, ByteforgeComponent ForgeIdentity, int PulseBefore, int PointsBefore);
    internal sealed class MappedReceiptExit(Guid runId, EntityUid server, EntityUid avatar,
        EntityUid marker, DoAfter action, DoAfterEvent @event)
    {
        internal readonly Guid RunId = runId;
        internal readonly EntityUid Server = server, Avatar = avatar, Marker = marker;
        internal readonly DoAfter Action = action;
        internal readonly DoAfterEvent Event = @event;
        internal bool DisconnectStarted, Detached;
    }

    private sealed record OriginalMarker(EntityUid Uid, Component Identity, string Prototype, Vector2 Position);
    private sealed class ReceiptRun(Guid id, ReceiptBoot boot, StationLedger ledger, EntityUid map,
        MapComponent mapIdentity, EntityUid grid, MapGridComponent gridIdentity, TimeSpan started,
        OriginalMarker exit, OriginalMarker cache, OriginalMarker[] sensors, OriginalMarker[] rods)
    {
        internal readonly Guid Id = id;
        internal readonly ReceiptBoot Boot = boot;
        internal readonly StationLedger Ledger = ledger;
        internal readonly EntityUid Map = map, Grid = grid;
        internal readonly MapComponent MapIdentity = mapIdentity;
        internal readonly MapGridComponent GridIdentity = gridIdentity;
        internal readonly TimeSpan Started = started;
        internal readonly OriginalMarker Exit = exit, Cache = cache;
        internal readonly OriginalMarker[] Sensors = sensors, Rods = rods;
        internal readonly List<VerifiedFishingCatch> Catches = new(5);
        // Separate from the required five: these genuine later fish cannot yield a
        // second receipt, reward, objective increment, or eligibility claim.
        internal readonly List<VerifiedFishingCatch> PostCompletionCatches = new();
        internal ReceiptAdmission? Owner;
        internal EntityUid Avatar;
        internal AvatarConnectionComponent? Connection;
        internal EntityUid? Cargo, Sensor, Reward;
        internal BitrunningObjectiveCargoComponent? CargoIdentity;
        internal int PulseBefore, PulseAfter;
        internal TimeSpan TokenAt, DeliveredAt;
        internal ImmutableArray<EntityUid> RewardContents = ImmutableArray<EntityUid>.Empty;
        internal ReceiptAdmission? AdmissionAttempt;
        internal ReceiptDelivery? DeliveryAttempt;
        internal MappedReceiptExit? MappedExit, ConsumedExit, Returning;
        internal FishingRunReceiptDenial Denial;
        internal bool Accepted;
        internal QuantumServerComponent Server => (QuantumServerComponent) Boot.Server.Identity;
    }

    private void InitializeRunReceipts()
    {
        SubscribeLocalEvent<VerifiedFishingCatchPublishedEvent>(OnReceiptCatchPublished);
        SubscribeLocalEvent<PlayerDetachedEvent>(OnReceiptDetached);
    }

    private void ClearPendingRunReceipts()
    {
        _receiptRuns.Clear();
        _receiptBootAttempts.Clear();
    }
    private void ClearRunReceiptHistory()
    {
        ClearPendingRunReceipts();
        _receiptHistory.Clear();
    }
    private void RemoveStationReceipts(EntityUid station)
    {
        foreach (var (uid, run) in _receiptRuns.ToArray())
            if (run.Boot.Station == station)
                _receiptRuns.Remove(uid);
        foreach (var (uid, ticket) in _receiptBootAttempts.ToArray())
            if (ticket.Station == station)
                _receiptBootAttempts.Remove(uid);
        _receiptHistory.Remove(station);
    }
    private void InvalidateReceiptGrid(EntityUid station, EntityUid grid)
    {
        foreach (var (uid,ticket) in _receiptBootAttempts.ToArray())
            if (ticket.Station == station &&
                (ticket.Server.Grid == grid || ticket.Console.Grid == grid || ticket.Byteforge.Grid == grid))
                _receiptBootAttempts.Remove(uid);
        foreach (var run in _receiptRuns.Values)
            if (run.Boot.Station == station &&
                (run.Boot.Server.Grid == grid || run.Boot.Console.Grid == grid ||
                 run.Boot.Byteforge.Grid == grid || run.Owner?.Pod.Grid == grid))
                Deny(run, FishingRunReceiptDenial.StationOwnership);
    }
    internal void StopReceiptTracking(EntityUid server)
    {
        _receiptRuns.Remove(server);
        _receiptBootAttempts.Remove(server);
    }
    internal void InvalidateReceiptRun(EntityUid server, FishingRunReceiptDenial reason)
    {
        if (_receiptRuns.TryGetValue(server, out var run))
            Deny(run, reason);
    }
    internal void InvalidateReceiptAvatar(EntityUid avatar)
    {
        foreach (var run in _receiptRuns.Values)
            if (run.Avatar == avatar)
                Deny(run, FishingRunReceiptDenial.OwnerContinuity);
    }
    private static void Deny(ReceiptRun run, FishingRunReceiptDenial reason)
    {
        if (run.Accepted || run.Denial != FishingRunReceiptDenial.None)
            return;
        run.Denial = reason;
        run.AdmissionAttempt = null;
        run.DeliveryAttempt = null;
        run.MappedExit = null;
        run.ConsumedExit = null;
        run.Returning = null;
    }

    internal bool TryGetStationRunReceipts(EntityUid station, out ImmutableArray<FishingStationRunReceipt> receipts)
    {
        receipts = ImmutableArray<FishingStationRunReceipt>.Empty;
        if (!TryGetLedger(station, out _))
            return false;
        if (_receiptHistory.TryGetValue(station, out var history))
            receipts = history.Values.ToImmutableArray();
        return true;
    }

    internal bool TryGetRunReceiptProgress(EntityUid server, out FishingRunReceiptProgress progress)
    {
        progress = default;
        if (!_receiptRuns.TryGetValue(server, out var run) || run.Accepted ||
            !TryGetLedger(run.Boot.Station, out var live) || !ReferenceEquals(live, run.Ledger))
            return false;
        progress = new(run.Id, run.Catches.Count, run.Cargo, run.Reward, run.MappedExit != null, run.Denial);
        return true;
    }

    private bool TryReceiptEndpoint<T>(EntityUid uid, StationLedger ledger, out ReceiptEndpoint endpoint)
        where T : Component
    {
        endpoint = default!;
        if (!Alive(uid) || DomainMarked(uid) || !TryComp<T>(uid, out var comp) ||
            _containers.TryGetContainingContainer(uid, out _) ||
            Transform(uid).GridUid is not { } grid || Transform(uid).MapUid is not { } map ||
            !TryGetOwnedGrid(ledger.Station, ledger.Data, grid, out var owningMap) || owningMap != map ||
            _stations.GetOwningStation(uid) != ledger.Station)
            return false;
        endpoint = new(uid, grid, map, comp);
        return true;
    }

    private bool EndpointCurrent<T>(ReceiptEndpoint endpoint, StationLedger ledger) where T : Component
        => TryReceiptEndpoint<T>(endpoint.Uid, ledger, out var live) &&
           live.Grid == endpoint.Grid && live.Map == endpoint.Map && ReferenceEquals(live.Identity, endpoint.Identity);

    private bool ExactReceiptLink(EntityUid server, EntityUid target, string sink)
    {
        var source = new ProtoId<SourcePortPrototype>("BitrunningServerSource");
        var dest = new ProtoId<SinkPortPrototype>(sink);
        return TryComp<DeviceLinkSourceComponent>(server,out var graph) &&
               _receiptLinks.GetLinks(server, target, graph).Contains((source, dest)) &&
               _receiptLinks.GetLinkedSinks((server,graph), source).Contains(target);
    }

    private bool AttachedSession(EntityUid uid, ICommonSession? session)
        => session != null && Alive(uid) && !DomainMarked(uid) && TryComp<ActorComponent>(uid, out var actor) &&
           ReferenceEquals(actor.PlayerSession, session) && session.AttachedEntity == uid &&
           (session.Status is SessionStatus.Connected or SessionStatus.InGame) && session.UserId.UserId != Guid.Empty;

    private bool BootOriginCurrent(ReceiptBoot ticket, StationLedger ledger)
        => ReferenceEquals(ticket.Data, ledger.Data) && ReferenceEquals(ticket.Marker, ledger.Marker) &&
           ticket.Round == ledger.Round &&
           EndpointCurrent<QuantumConsoleComponent>(ticket.Console, ledger) &&
           EndpointCurrent<QuantumServerComponent>(ticket.Server, ledger) &&
           EndpointCurrent<ByteforgeComponent>(ticket.Byteforge, ledger) &&
           ExactReceiptLink(ticket.Server.Uid, ticket.Console.Uid, "BitrunningConsoleSink") &&
           ExactReceiptLink(ticket.Server.Uid, ticket.Byteforge.Uid, "BitrunningByteforgeSink") &&
           ((QuantumServerComponent)ticket.Server.Identity).LinkedByteforge == ticket.Byteforge.Uid &&
           ((ByteforgeComponent)ticket.Byteforge.Identity).LinkedServer == ticket.Server.Uid;

    internal ReceiptBoot? PrepareReceiptBoot(EntityUid console, QuantumConsoleComponent consoleComp,
        EntityUid server, QuantumConsoleLoadDomainMessage args)
    {
        if (args.DomainId != MudwaterLoanerRuntimeComponent.Domain)
            return null;
        if (!Alive(server) || !Alive(console) || args.Entity != GetNetEntity(console) ||
            !Equals(args.UiKey, QuantumConsoleUiKey.Key) || !TryComp<ActorComponent>(args.Actor, out var actor) ||
            !AttachedSession(args.Actor, actor.PlayerSession) || !_receiptUi.IsUiOpen(console, QuantumConsoleUiKey.Key, args.Actor) ||
            !TryComp<QuantumServerComponent>(server, out var quantum) || quantum.State != BitrunningServerState.Ready ||
            quantum.CurrentDomain != null || quantum.Points < 1 || quantum.LinkedByteforge is not { } forge ||
            _stations.GetOwningStation(server) is not { } station || !TryGetLedger(station, out var ledger) ||
            _stations.GetOwningStation(args.Actor) != station ||
            Transform(args.Actor).GridUid is not { } requesterGrid ||
            !TryGetOwnedGrid(station, ledger.Data, requesterGrid, out var requesterMap) ||
            Transform(args.Actor).MapUid != requesterMap ||
            !TryReceiptEndpoint<QuantumConsoleComponent>(console, ledger, out var consoleSite) ||
            !ReferenceEquals(consoleSite.Identity, consoleComp) ||
            !TryReceiptEndpoint<QuantumServerComponent>(server, ledger, out var serverSite) ||
            !ReferenceEquals(serverSite.Identity, quantum) ||
            !TryReceiptEndpoint<ByteforgeComponent>(forge, ledger, out var forgeSite) ||
            !_receiptPower.IsPowered(server))
            return null;
        var ticket = new ReceiptBoot(station, ledger.Round, ledger.Data, ledger.Marker,
            consoleSite, serverSite, forgeSite, args.Actor, actor.PlayerSession, quantum.Points);
        return BootOriginCurrent(ticket, ledger) && _receiptBootAttempts.TryAdd(server,ticket) ? ticket : null;
    }

    internal void CancelReceiptBoot(ReceiptBoot ticket)
    {
        if (_receiptBootAttempts.TryGetValue(ticket.Server.Uid,out var live) && ReferenceEquals(live,ticket))
            _receiptBootAttempts.Remove(ticket.Server.Uid);
    }

    internal void ObserveReceiptBoot(ReceiptBoot ticket)
    {
        if (!_receiptBootAttempts.TryGetValue(ticket.Server.Uid,out var prepared) || !ReferenceEquals(prepared,ticket))
            return;
        _receiptBootAttempts.Remove(ticket.Server.Uid);
        // Called only on success of the original explicit native BUI ColdBoot.
        var server = (QuantumServerComponent)ticket.Server.Identity;
        if (_receiptRuns.ContainsKey(ticket.Server.Uid) || !TryGetLedger(ticket.Station, out var ledger) ||
            !BootOriginCurrent(ticket, ledger) || !AttachedSession(ticket.Requester, ticket.Session) ||
            !_receiptUi.IsUiOpen(ticket.Console.Uid, QuantumConsoleUiKey.Key, ticket.Requester) ||
            _stations.GetOwningStation(ticket.Requester) != ticket.Station ||
            server.Points != ticket.Before - 1 || server.State != BitrunningServerState.Running ||
            server.CurrentDomain != MudwaterLoanerRuntimeComponent.Domain || server.WasRandomizedRun ||
            server.ObjectiveType != BitrunningObjectiveType.CatchFish || server.ObjectiveGoal != 5 ||
            server.ObjectivePoints != 0 || server.ObjectiveCompleted || server.CompletionLootDelivered ||
            server.ActiveConnections.Count != 0 ||
            !_prototypes.TryIndex<BitrunningVirtualDomainPrototype>(MudwaterLoanerRuntimeComponent.Domain, out var domain) ||
            !domain.IsFishing || domain.Difficulty != BitrunningDifficulty.Peaceful || domain.Cost != 1 ||
            domain.RequiredScannerTier != 1 || domain.ObjectiveType != BitrunningObjectiveType.CatchFish ||
            domain.ObjectiveTarget != 5 || domain.ObjectiveTypePool.Length != 0 || domain.ObjectiveTargetByType.Count != 0 ||
            domain.AutoStopOnObjectiveComplete || domain.DeleteAvatarOnDisconnect ||
            domain.MapPath.CanonPath != MudwaterLoanerRuntimeComponent.MapPath ||
            server.DomainMapUid is not { } map || server.DomainGridUid is not { } grid ||
            !Alive(map) || !Alive(grid) || !HasComp<BitrunningDomainRuntimeComponent>(map) ||
            !TryComp<MapComponent>(map, out var mapIdentity) || !TryComp<MapGridComponent>(grid, out var gridIdentity) ||
            Transform(grid).MapUid != map || !server.HasExplicitCacheMarker ||
            server.CacheCoordinates != new EntityCoordinates(grid, new Vector2(3.5f,22.5f)) ||
            server.ExitCoordinates != new EntityCoordinates(grid,new Vector2(3.5f,18.5f)) ||
            !FreezeOriginals<BitrunningExitMarkerComponent>(map, grid, "BitrunningExitMarker",
                [new(3.5f,18.5f)], out var exits) ||
            !FreezeOriginals<BitrunningRewardCacheSpawnMarkerComponent>(map, grid, "BitrunningRewardCacheSpawnMarker",
                [new(3.5f,22.5f)], out var caches) ||
            !FreezeOriginals<BitrunningObjectiveDeliveryPointComponent>(map, grid, "BitrunningObjectiveCacheDeliveryPointMarker",
                [new(4.5f,23.5f),new(5.5f,23.5f)], out var sensors))
            return;
        if (!FreezeOriginals<MudwaterLoanerRuntimeComponent>(map, grid, MudwaterLoanerRuntimeComponent.Prototype,
                [new(3.6f,25.55f),new(4.52f,25.53f)], out var rods) ||
            rods.Any(r => r.Identity is not MudwaterLoanerRuntimeComponent loaner ||
                          loaner.Server != ticket.Server.Uid || loaner.Map != map || loaner.Grid != grid))
            return;

        var receiptRun = new ReceiptRun(Guid.NewGuid(), ticket, ledger, map, mapIdentity, grid, gridIdentity,
            server.DomainStartTime, exits.Single(), caches.Single(), sensors, rods);
        if (_receiptRuns.TryAdd(ticket.Server.Uid, receiptRun))
            ReserveFirstEligibility(receiptRun);
    }

    private bool FreezeOriginals<T>(EntityUid map, EntityUid grid, string prototype,
        Vector2[] positions, out OriginalMarker[] originals) where T : Component
    {
        originals = [];
        var found = new Dictionary<int, OriginalMarker>();
        var entities = AllEntityQuery<T, TransformComponent>();
        while (entities.MoveNext(out var uid, out var marker, out var tx))
        {
            if (tx.MapUid != map)
                continue;
            if (!Alive(uid) || tx.GridUid != grid || tx.ParentUid != grid ||
                MetaData(uid).EntityPrototype?.ID != prototype)
                return false;
            var index = Array.FindIndex(positions, pos => Vector2.DistanceSquared(pos, tx.Coordinates.Position) < .000001f);
            if (index < 0 || !found.TryAdd(index, new(uid, marker, prototype, positions[index])))
                return false;
        }
        if (found.Count != positions.Length)
            return false;
        originals = found.OrderBy(x => x.Key).Select(x => x.Value).ToArray();
        return true;
    }

    private bool OriginalCurrent<T>(ReceiptRun run, OriginalMarker marker, bool fixedPosition = true)
        where T : Component
        => Alive(marker.Uid) && TryComp<T>(marker.Uid, out var live) && ReferenceEquals(live, marker.Identity) &&
           MetaData(marker.Uid).EntityPrototype?.ID == marker.Prototype &&
           Transform(marker.Uid).MapUid == run.Map && Transform(marker.Uid).GridUid == run.Grid &&
           (!fixedPosition || Transform(marker.Uid).ParentUid == run.Grid &&
            Vector2.DistanceSquared(Transform(marker.Uid).Coordinates.Position, marker.Position) < .000001f);

    private bool CurrentReceiptRun(ReceiptRun run)
        => !run.Accepted && run.Denial == FishingRunReceiptDenial.None &&
           _receiptRuns.TryGetValue(run.Boot.Server.Uid, out var current) && ReferenceEquals(current, run) &&
           TryGetLedger(run.Boot.Station, out var ledger) && ReferenceEquals(ledger, run.Ledger) &&
           BootOriginCurrent(run.Boot, ledger) && Alive(run.Map) && Alive(run.Grid) &&
           TryComp<MapComponent>(run.Map, out var map) && ReferenceEquals(map, run.MapIdentity) &&
           TryComp<MapGridComponent>(run.Grid, out var grid) && ReferenceEquals(grid, run.GridIdentity) &&
           HasComp<BitrunningDomainRuntimeComponent>(run.Map) && Transform(run.Grid).MapUid == run.Map &&
           run.Server.State == BitrunningServerState.Running &&
           run.Server.CurrentDomain == MudwaterLoanerRuntimeComponent.Domain && !run.Server.WasRandomizedRun &&
           run.Server.DomainMapUid == run.Map && run.Server.DomainGridUid == run.Grid &&
           run.Server.DomainStartTime == run.Started && run.Server.ObjectiveType == BitrunningObjectiveType.CatchFish &&
           run.Server.ObjectiveGoal == 5 && OriginalCurrent<BitrunningExitMarkerComponent>(run, run.Exit) &&
           OriginalCurrent<BitrunningRewardCacheSpawnMarkerComponent>(run, run.Cache) &&
           run.Sensors.All(x=>OriginalCurrent<BitrunningObjectiveDeliveryPointComponent>(run, x)) &&
           run.Rods.All(x=>OriginalCurrent<MudwaterLoanerRuntimeComponent>(run, x, fixedPosition:false) &&
               x.Identity is MudwaterLoanerRuntimeComponent issued && issued.Server == run.Boot.Server.Uid &&
               issued.Map == run.Map && issued.Grid == run.Grid);

    private bool GetReceiptRun(EntityUid server, out ReceiptRun run)
    {
        run = default!;
        if (!_receiptRuns.TryGetValue(server, out var current) || current.Accepted ||
            current.Denial != FishingRunReceiptDenial.None)
            return false;
        if (!CurrentReceiptRun(current))
        {
            Deny(current, FishingRunReceiptDenial.StaleRun);
            return false;
        }
        run = current;
        return true;
    }

    internal ReceiptAdmission? PrepareReceiptAdmission(EntityUid server, EntityUid pod, NetpodComponent podComp, EntityUid body)
    {
        if (!GetReceiptRun(server, out var run))
            return null;
        if (run.Owner != null || run.Server.ActiveConnections.Count != 0)
        {
            Deny(run, FishingRunReceiptDenial.OwnerContinuity);
            return null;
        }
        if (!Alive(body) || !TryComp<ActorComponent>(body, out var actor) || !AttachedSession(body, actor.PlayerSession) ||
            !_receiptMobs.IsAlive(body) || !TryReceiptEndpoint<NetpodComponent>(pod, run.Ledger, out var podSite) ||
            !ReferenceEquals(podSite.Identity, podComp) || podComp.LinkedServer != server || podComp.Occupant != body ||
            podComp.Avatar != null || podComp.DeployedAvatar || !ExactReceiptLink(server, pod, "BitrunningNetpodSink") ||
            !_containers.TryGetContainer(pod, "netpod-body", out var bodySlot) || bodySlot is not ContainerSlot slot ||
            slot.ContainedEntity != body || Transform(body).ParentUid != pod ||
            Transform(body).MapUid != podSite.Map || Transform(body).GridUid != podSite.Grid ||
            !_receiptMinds.TryGetMind(body, out var mind, out var mindComp) ||
            mindComp.OwnedEntity != body || mindComp.CurrentEntity != body || mindComp.IsVisitingEntity ||
            _receiptAccounts.TryFindIdCard(body) is not { } card || !Alive(card.Owner) ||
            _receiptAccounts.GetPointComp(body)?.Owner != card.Owner ||
            !TryComp<IdCardComponent>(card.Owner, out var cardIdentity))
            return null;
        // A genuine card with no points component is valid: native award can create it.
        if (run.AdmissionAttempt != null)
            return null;
        var ticket = new ReceiptAdmission(run.Id, server, podSite, slot, body, card.Owner, cardIdentity,
            mind, mindComp, actor.PlayerSession);
        run.AdmissionAttempt = ticket;
        return ticket;
    }

    internal void CancelReceiptAdmission(ReceiptAdmission ticket)
    {
        if (_receiptRuns.TryGetValue(ticket.Server,out var run) && ReferenceEquals(run.AdmissionAttempt,ticket))
            run.AdmissionAttempt = null;
    }

    internal void ObserveReceiptAdmission(ReceiptAdmission owner)
    {
        if (!GetReceiptRun(owner.Server, out var run) || run.Id != owner.RunId ||
            !ReferenceEquals(run.AdmissionAttempt,owner))
            return;
        run.AdmissionAttempt = null;
        var pod = (NetpodComponent)owner.Pod.Identity;
        if (run.Owner != null || pod.Avatar is not { } avatar ||
            !TryComp<AvatarConnectionComponent>(avatar, out var connection))
        {
            Deny(run, FishingRunReceiptDenial.OwnerContinuity);
            return;
        }
        run.Owner = owner;
        run.Avatar = avatar;
        run.Connection = connection;
        if (!ConnectedReceiptOwner(run))
            Deny(run, FishingRunReceiptDenial.OwnerContinuity);
    }

    private bool SameReceiptCard(ReceiptAdmission owner)
        => Alive(owner.Body) && Alive(owner.Card) &&
           TryComp<IdCardComponent>(owner.Card, out var card) && ReferenceEquals(card, owner.CardIdentity) &&
           _receiptAccounts.TryFindIdCard(owner.Body)?.Owner == owner.Card &&
           _receiptAccounts.GetPointComp(owner.Body)?.Owner == owner.Card;

    private bool OwnerPodCurrent(ReceiptRun run, ReceiptAdmission owner)
        => EndpointCurrent<NetpodComponent>(owner.Pod, run.Ledger) &&
           ExactReceiptLink(run.Boot.Server.Uid, owner.Pod.Uid, "BitrunningNetpodSink") &&
           _containers.TryGetContainer(owner.Pod.Uid, "netpod-body", out var slot) && ReferenceEquals(slot, owner.Slot);

    private bool ConnectedReceiptOwner(ReceiptRun run)
    {
        if (run.Owner is not { } owner || run.Connection is not { } connection ||
            !SameReceiptCard(owner) || !OwnerPodCurrent(run, owner) ||
            !Alive(run.Avatar) || !_receiptMobs.IsAlive(run.Avatar) || !_receiptMobs.IsAlive(owner.Body) ||
            !TryComp<ActorComponent>(run.Avatar, out var actor) || !ReferenceEquals(actor.PlayerSession, owner.Session) ||
            owner.Session.AttachedEntity != run.Avatar || owner.Session.Status is not (SessionStatus.InGame or SessionStatus.Connected) ||
            !TryComp<AvatarConnectionComponent>(run.Avatar, out var live) || !ReferenceEquals(live, connection) ||
            connection.Disconnecting || connection.OriginalBody != owner.Body || connection.RunnerMind != owner.Mind ||
            connection.Server != run.Boot.Server.Uid || connection.Netpod != owner.Pod.Uid || connection.DeleteOnDisconnect ||
            !HasComp<BitrunningDomainRuntimeComponent>(run.Avatar) ||
            Transform(run.Avatar).MapUid != run.Map || Transform(run.Avatar).GridUid != run.Grid ||
            run.Server.ActiveConnections.Count != 1 || !run.Server.ActiveConnections.Contains(run.Avatar) ||
            !_receiptMinds.TryGetMind(run.Avatar, out var mind, out var mindComp) ||
            mind != owner.Mind || !ReferenceEquals(mindComp,owner.MindIdentity) || mindComp.OwnedEntity != run.Avatar ||
            mindComp.CurrentEntity != run.Avatar || mindComp.IsVisitingEntity ||
            Transform(owner.Body).ParentUid != owner.Pod.Uid || Transform(owner.Body).GridUid != owner.Pod.Grid ||
            Transform(owner.Body).MapUid != owner.Pod.Map)
            return false;
        var pod = (NetpodComponent)owner.Pod.Identity;
        return pod.LinkedServer == run.Boot.Server.Uid && pod.Avatar == run.Avatar && pod.Occupant == owner.Body &&
               pod.DeployedAvatar && owner.Slot.ContainedEntity == owner.Body;
    }

    private bool MatchesReceiptFish(ReceiptRun run, VerifiedFishingCatch w, bool credited = true)
        => run.Owner is { } owner && w.ReceiptId != Guid.Empty && w.Nonce != 0 &&
           w.Actor == run.Avatar && w.User == owner.Session.UserId && w.Mind == owner.Mind &&
           w.Server == run.Boot.Server.Uid && w.MapUid == run.Map && w.Grid == run.Grid &&
           w.Map == run.MapIdentity.MapId && w.Domain == MudwaterLoanerRuntimeComponent.Domain &&
           run.Rods.Any(rod=>rod.Uid == w.Rod) && MudwaterLoanerRuntimeComponent.IsPublicWater(w.Profile) &&
           _prototypes.TryIndex<EntityPrototype>(w.Profile, out var water) &&
           water.TryComp<FishingSpotComponent>(out var spot, EntityManager.ComponentFactory) && spot.ZoneWater &&
           _receiptTables.ListSpawns(spot.FishList).Any(x=>x.Item1.Id==w.Prototype.Id) &&
           Alive(w.Fish) && HasComp<FishComponent>(w.Fish) && HasComp<ItemComponent>(w.Fish) &&
           HasComp<BitrunningFishObjectiveCreditedComponent>(w.Fish) == credited &&
           Transform(w.Fish).MapUid == run.Map && Transform(w.Fish).GridUid == run.Grid &&
           _receiptFishing.TryGetVerifiedCatch(w.Fish, out var actual) && actual == w;

    private void OnReceiptCatchPublished(ref VerifiedFishingCatchPublishedEvent args)
    {
        var w = args.Witness;
        if (!GetReceiptRun(w.Server, out var run))
            return;
        // Already-observed exact publication cannot count again, including a late repeat.
        if (run.Catches.Contains(w) || run.PostCompletionCatches.Contains(w))
            return;

        // The native objective stops crediting fish at five, while ordinary fishing
        // may continue. Keep the original five immutable: a later, genuine uncredited
        // physical fish is not a sixth receipt catch and must not revoke the first five.
        // Never allow an invalid completion, lost token/delivery, foreign catch, or
        // conflicting identity to pass through this post-completion branch.
        if (run.Catches.Count == 5)
        {
            if (!ConnectedReceiptOwner(run) || !FiveReceiptFish(run) ||
                !MatchesReceiptFish(run, w, credited: false) ||
                run.Catches.Concat(run.PostCompletionCatches).Any(x =>
                    x.Fish == w.Fish || x.ReceiptId == w.ReceiptId || x.Nonce == w.Nonce) ||
                (run.Server.CompletionLootDelivered ? !DeliveredReceipt(run) :
                    run.Reward != null || !CurrentReceiptToken(run)))
            {
                Deny(run, FishingRunReceiptDenial.CatchOrder);
                return;
            }
            run.PostCompletionCatches.Add(w);
            return;
        }

        if (!ConnectedReceiptOwner(run) || run.Catches.Count >= 5 ||
            run.Server.ObjectivePoints != run.Catches.Count + 1 ||
            run.Server.ObjectiveCompleted != (run.Catches.Count == 4) ||
            run.Server.CompletionLootDelivered ||
            run.Catches.Any(x=>x.Fish == w.Fish || x.ReceiptId == w.ReceiptId || x.Nonce == w.Nonce) ||
            !MatchesReceiptFish(run, w) ||
            (run.Catches.Count == 4 ? !CurrentReceiptToken(run) : run.Cargo != null))
        {
            Deny(run, FishingRunReceiptDenial.CatchOrder);
            return;
        }
        run.Catches.Add(w);
    }

    // The fifth raw objective award synchronously spawns the virtual token before
    // the fifth immutable post-award publication: record it only provisionally.
    internal void ObserveReceiptToken(EntityUid server, QuantumServerComponent quantum, EntityUid cargo, EntityCoordinates coordinates)
    {
        if (!GetReceiptRun(server, out var run))
            return;
        if (!ReferenceEquals(quantum, run.Server) || !ConnectedReceiptOwner(run) ||
            run.Catches.Count != 4 || quantum.ObjectivePoints != 5 || !quantum.ObjectiveCompleted ||
            quantum.CompletionLootDelivered || run.Cargo != null ||
            coordinates != new EntityCoordinates(run.Grid, run.Cache.Position) ||
            !Alive(cargo) || MetaData(cargo).EntityPrototype?.ID != "BitrunningObjectiveCacheStructure" ||
            !TryComp<BitrunningObjectiveCargoComponent>(cargo, out var identity) ||
            HasComp<BitrunningDeliveredObjectiveCargoComponent>(cargo) || HasComp<StorageComponent>(cargo) ||
            HasComp<EntityStorageComponent>(cargo) || Transform(cargo).MapUid != run.Map ||
            Transform(cargo).GridUid != run.Grid || Transform(cargo).Coordinates != coordinates)
        {
            Deny(run, FishingRunReceiptDenial.Token);
            return;
        }
        run.Cargo = cargo;
        run.CargoIdentity = identity;
        run.TokenAt = _receiptTiming.CurTime;
    }

    private bool CurrentReceiptToken(ReceiptRun run)
        => run.Cargo is { } cargo && Alive(cargo) &&
           TryComp<BitrunningObjectiveCargoComponent>(cargo, out var identity) && ReferenceEquals(identity, run.CargoIdentity) &&
           !HasComp<BitrunningDeliveredObjectiveCargoComponent>(cargo) &&
           Transform(cargo).MapUid == run.Map && Transform(cargo).GridUid == run.Grid;

    private bool FiveReceiptFish(ReceiptRun run)
        => run.Catches.Count == 5 && run.Server.ObjectivePoints == 5 && run.Server.ObjectiveCompleted &&
           run.Catches.All(w=>MatchesReceiptFish(run,w));

    internal ReceiptDelivery? PrepareReceiptDelivery(EntityUid server, QuantumServerComponent quantum,
        EntityUid sensor, StartCollideEvent collision)
    {
        if (!GetReceiptRun(server, out var run))
            return null;
        var forge = (ByteforgeComponent)run.Boot.Byteforge.Identity;
        if (!ReferenceEquals(quantum, run.Server) || !ConnectedReceiptOwner(run) ||
            !FiveReceiptFish(run) || !CurrentReceiptToken(run) || run.Cargo != collision.OtherEntity ||
            collision.OurEntity != sensor || collision.OurFixtureId != "sensor" || collision.OtherFixtureId != "fix1" ||
            !run.Sensors.Any(x=>x.Uid == sensor) || quantum.CompletionLootDelivered || run.Reward != null || run.DeliveryAttempt != null)
        {
            Deny(run, FishingRunReceiptDenial.Delivery);
            return null;
        }
        var ticket = new ReceiptDelivery(run.Id, server, collision.OtherEntity, sensor, run.Boot.Byteforge.Uid, forge,
            forge.VisualPulseSerial, quantum.Points);
        run.DeliveryAttempt = ticket;
        return ticket;
    }

    internal void CancelReceiptDelivery(ReceiptDelivery ticket)
    {
        if (_receiptRuns.TryGetValue(ticket.Server,out var run) && ReferenceEquals(run.DeliveryAttempt,ticket))
            run.DeliveryAttempt = null;
    }

    internal void ObserveReceiptDelivery(ReceiptDelivery delivered, EntityUid reward, EntityUid forge)
    {
        if (!GetReceiptRun(delivered.Server, out var run) || run.Id != delivered.RunId ||
            !ReferenceEquals(run.DeliveryAttempt,delivered))
            return;
        run.DeliveryAttempt = null;
        if (!ConnectedReceiptOwner(run) || !FiveReceiptFish(run) || run.Cargo != delivered.Cargo ||
            !run.Sensors.Any(x=>x.Uid == delivered.Sensor) || run.Reward != null ||
            forge != delivered.Forge || forge != run.Boot.Byteforge.Uid ||
            !TryComp<ByteforgeComponent>(forge, out var live) || !ReferenceEquals(live, delivered.ForgeIdentity) ||
            live.VisualPulseSerial != delivered.PulseBefore + 1 || run.Server.Points != delivered.PointsBefore ||
            !run.Server.CompletionLootDelivered || !HasComp<BitrunningDeliveredObjectiveCargoComponent>(delivered.Cargo) ||
            !TryComp<BitrunningObjectiveCargoComponent>(delivered.Cargo, out var cargoIdentity) ||
            !ReferenceEquals(cargoIdentity, run.CargoIdentity) || !EntityManager.IsQueuedForDeletion(delivered.Cargo) ||
            !Alive(reward) || reward == delivered.Cargo || MetaData(reward).EntityPrototype?.ID != "CrateBitrunSecureReward" ||
            Transform(reward).MapUid != run.Boot.Byteforge.Map || Transform(reward).GridUid != run.Boot.Byteforge.Grid ||
            !TryComp<EntityStorageComponent>(reward,out var storage) || storage.Contents.ContainedEntities.Count == 0 ||
            !storage.Contents.ContainedEntities.All(Alive))
        {
            Deny(run, FishingRunReceiptDenial.Delivery);
            return;
        }
        run.Sensor = delivered.Sensor;
        run.Reward = reward;
        run.PulseBefore = delivered.PulseBefore;
        run.PulseAfter = live.VisualPulseSerial;
        run.RewardContents = storage.Contents.ContainedEntities.ToImmutableArray();
        run.DeliveredAt = _receiptTiming.CurTime;
    }

    private bool DeliveredReceipt(ReceiptRun run)
        => FiveReceiptFish(run) && run.Cargo is { } cargo && Deleted(cargo) &&
           run.Sensor != null && run.Reward != null && run.Server.CompletionLootDelivered &&
           run.DeliveredAt >= run.TokenAt && !run.RewardContents.IsEmpty && run.PulseAfter == run.PulseBefore + 1;

    // Only the original mapped physics callback may arm this exact stored native DoAfter.
    // Generic action/instant/forced exits retain gameplay but do not get a ticket.
    internal void TrackMappedReceiptExit(EntityUid avatar, EntityUid marker, DoAfter action, DoAfterEvent @event)
    {
        if (!TryComp<AvatarConnectionComponent>(avatar,out var connection) || connection.Server is not { } server ||
            !GetReceiptRun(server,out var run) || !ConnectedReceiptOwner(run) || !DeliveredReceipt(run) ||
            marker != run.Exit.Uid || avatar != run.Avatar || run.MappedExit != null ||
            action.Cancelled || action.Completed || action.Args.Delay <= TimeSpan.Zero ||
            action.Args.User != avatar || action.Args.Target != avatar || action.Args.EventTarget != avatar ||
            !ReferenceEquals(action.Args.Event,@event))
            return;
        run.ConsumedExit = null;
        run.MappedExit = new(run.Id, server, avatar, marker, action, @event);
    }

    internal MappedReceiptExit? TakeMappedReceiptExit(EntityUid avatar, BitrunningDisconnectAvatarDoAfterEvent args)
    {
        if (!TryComp<AvatarConnectionComponent>(avatar,out var connection) || connection.Server is not { } server ||
            !GetReceiptRun(server,out var run) || run.MappedExit is not { } ticket ||
            ticket.Avatar != avatar || !ReferenceEquals(ticket.Action,args.DoAfter) || !ReferenceEquals(ticket.Event,args))
            return null;
        run.MappedExit = null;
        // Cancellation consumes only this ticket. A fresh genuine later collision may arm another.
        if (args.Cancelled || !args.DoAfter.Completed || args.User != avatar || args.Target != avatar ||
            _receiptTiming.CurTime - args.DoAfter.StartTime < args.Args.Delay ||
            ticket.Marker != run.Exit.Uid || ticket.Action.StartTime < run.DeliveredAt ||
            !ConnectedReceiptOwner(run) || !DeliveredReceipt(run))
            return null;
        run.ConsumedExit = ticket;
        return ticket;
    }

    internal void DiscardConsumedReceiptExit(MappedReceiptExit? ticket)
    {
        if (ticket != null && _receiptRuns.TryGetValue(ticket.Server,out var run) && ReferenceEquals(run.ConsumedExit,ticket))
            run.ConsumedExit = null;
    }

    internal bool BeginMappedReceiptReturn(MappedReceiptExit ticket)
    {
        if (!GetReceiptRun(ticket.Server,out var run) || run.Id != ticket.RunId || run.Returning != null ||
            !ReferenceEquals(run.ConsumedExit,ticket))
            return false;
        run.ConsumedExit = null;
        if (run.Avatar != ticket.Avatar || !ConnectedReceiptOwner(run) || !DeliveredReceipt(run))
            return false;
        run.Returning = ticket;
        return true;
    }

    internal void ObserveReceiptDisconnect(EntityUid avatar, AvatarConnectionComponent connection, bool harmful, MappedReceiptExit? ticket)
    {
        foreach (var run in _receiptRuns.Values)
        {
            if ((run.Avatar != avatar && connection.Server != run.Boot.Server.Uid) ||
                run.Accepted || run.Denial != FishingRunReceiptDenial.None)
                continue;
            if (harmful || ticket == null || !ReferenceEquals(run.Returning,ticket) || ticket.DisconnectStarted ||
                run.Id != ticket.RunId || ticket.Server != run.Boot.Server.Uid || connection.Server != ticket.Server ||
                avatar != ticket.Avatar || avatar != run.Avatar || !ReferenceEquals(connection,run.Connection))
            {
                Deny(run,FishingRunReceiptDenial.OwnerContinuity);
                continue;
            }
            ticket.DisconnectStarted = true;
        }
    }

    private void OnReceiptDetached(PlayerDetachedEvent args)
    {
        foreach (var run in _receiptRuns.Values)
        {
            if (run.Owner is not { } owner || run.Avatar != args.Entity ||
                run.Accepted || run.Denial != FishingRunReceiptDenial.None)
                continue;
            // Precisely the single synchronous detach during the already-authorized
            // original mapped return. Any other detachment invalidates the run.
            if (run.Returning is { } ticket && ticket.DisconnectStarted && !ticket.Detached &&
                ticket.Avatar == args.Entity && ReferenceEquals(args.Player,owner.Session) &&
                run.Connection is { Disconnecting:true, Netpod:null } &&
                owner.Session.AttachedEntity == null)
                ticket.Detached = true;
            else
                Deny(run,FishingRunReceiptDenial.OwnerContinuity);
        }
    }

    internal void ObserveMappedReceiptReturn(MappedReceiptExit ticket)
    {
        if (!GetReceiptRun(ticket.Server,out var run) || !ReferenceEquals(run.Returning,ticket) ||
            run.Id != ticket.RunId || !ticket.DisconnectStarted || !ticket.Detached ||
            run.Owner is not { } owner || run.Connection is not { } connection ||
            !DeliveredReceipt(run) || !SameReceiptCard(owner) || !OwnerPodCurrent(run,owner) ||
            !AttachedSession(owner.Body,owner.Session) || !_receiptMobs.IsAlive(owner.Body) ||
            !_receiptMinds.TryGetMind(owner.Body,out var mind,out var mindComp) ||
            mind != owner.Mind || !ReferenceEquals(mindComp,owner.MindIdentity) || mindComp.OwnedEntity != owner.Body ||
            mindComp.CurrentEntity != owner.Body || mindComp.IsVisitingEntity ||
            Transform(owner.Body).GridUid is not { } bodyGrid ||
            !TryGetOwnedGrid(run.Boot.Station,run.Ledger.Data,bodyGrid,out var bodyMap) ||
            Transform(owner.Body).MapUid != bodyMap ||
            _stations.GetOwningStation(owner.Body) != run.Boot.Station ||
            !Alive(run.Avatar) || !_receiptMobs.IsAlive(run.Avatar) || HasComp<ActorComponent>(run.Avatar) ||
            !TryComp<AvatarConnectionComponent>(run.Avatar,out var live) || !ReferenceEquals(live,connection) ||
            connection.Disconnecting || connection.Netpod != null || connection.OriginalBody != owner.Body ||
            connection.RunnerMind != owner.Mind || connection.Server != run.Boot.Server.Uid ||
            connection.DeleteOnDisconnect || Transform(run.Avatar).MapUid != run.Map ||
            Transform(run.Avatar).GridUid != run.Grid || run.Server.ActiveConnections.Count != 0)
            return;
        var pod = (NetpodComponent)owner.Pod.Identity;
        if (!pod.DeployedAvatar || pod.LinkedServer != ticket.Server || pod.Avatar != run.Avatar ||
            pod.Occupant != null || owner.Slot.ContainedEntity != null)
            return;

        var receipt = new FishingStationRunReceipt(run.Id,run.Boot.Station,run.Boot.Round,
            ticket.Server,run.Map,run.Grid,run.Started,owner.Session.UserId,run.Avatar,owner.Body,owner.Card,owner.Mind,
            owner.Pod.Uid,run.Catches.ToImmutableArray(),run.Cargo!.Value,run.Sensor!.Value,
            run.Boot.Byteforge.Uid,run.Reward!.Value,run.PulseBefore,run.PulseAfter,run.RewardContents,
            run.TokenAt,run.DeliveredAt,ticket.Marker,ticket.Action.StartTime,_receiptTiming.CurTime);
        if (!_receiptHistory.TryGetValue(run.Boot.Station,out var history))
            _receiptHistory.Add(run.Boot.Station,history = new());
        if (history.TryAdd(run.Id,receipt))
        {
            run.Accepted = true;
            RecordFirstEligibleReceipt(run, receipt);
        }
    }

    internal void EndMappedReceiptReturn(MappedReceiptExit ticket)
    {
        if (!_receiptRuns.TryGetValue(ticket.Server,out var run) || !ReferenceEquals(run.Returning,ticket))
            return;
        run.Returning = null;
        if (!run.Accepted)
            Deny(run,FishingRunReceiptDenial.MappedExit);
    }
}
