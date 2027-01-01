using System.Collections.Immutable;
using System.Linq;
using Content.Arcane.Server.Fishing;
using Content.Arcane.Shared.Bitrunning;
using Content.Arcane.Shared.Bitrunning.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map.Components;

namespace Content.Arcane.Server.Fishing.Workbench;

/// <summary>Separate, round-local research eligibility only; not a gameplay or recipe permission.</summary>
internal enum FishingFirstEligibilityPhase : byte
{
    Available,
    Reserved,
    CoolingDown,
    WaitingForFloor,
    Blocked,
}

internal readonly record struct FishingFirstEligibilitySnapshot(EntityUid Station, int Round,
    FishingFirstEligibilityPhase Phase, Guid? RunId, EntityUid? Server, TimeSpan NextEligibleAt,
    TimeSpan? LastNativeReadyAt);

public sealed partial class FishingResearchLifecycleSystem
{
    // One station-wide authority, independent of player, bench or number of servers.
    // Keep unavailable/blocked records until actual round cleanup; a ledger loss is
    // not an eligible cooldown and a new machine cannot replace an unresolved lease.
    private readonly Dictionary<EntityUid, FirstEligibilityStation> _firstEligibility = new();
    [Dependency] private MetaDataSystem _firstEligibilityMeta = default!;

    private sealed class FirstEligibilityStation(StationLedger ledger)
    {
        internal readonly StationLedger Ledger = ledger;
        internal readonly HashSet<Guid> Eligible = new();
        internal FirstEligibilityLease? Lease;
        internal TimeSpan NextEligibleAt;
        internal TimeSpan? LastNativeReadyAt;
    }

    private sealed class FirstEligibilityLease(ReceiptRun run, EntityUid parent, MetaDataComponent? metadata)
    {
        internal readonly ReceiptRun Run = run;
        internal readonly EntityUid Parent = parent;
        internal readonly MetaDataComponent? Metadata = metadata;
        internal FishingFirstEligibilityPhase Phase = FishingFirstEligibilityPhase.Reserved;
        internal FirstEligibilityStop? Stop;
        internal TimeSpan NativeDeadline;
    }

    // Exact one-shot ticket retained by the existing native Stop -> timer callback.
    // A caller cannot establish authority from a fabricated/equal-valued ticket.
    internal sealed record FirstEligibilityStop(Guid RunId, EntityUid Station, EntityUid Server,
        QuantumServerComponent Identity, TimeSpan StopAt);

    private void InitializeFirstEligibility()
    {
        SubscribeLocalEvent<QuantumServerComponent, ComponentShutdown>(OnFirstEligibilityServerShutdown);
        SubscribeLocalEvent<QuantumServerComponent, GridUidChangedEvent>(OnFirstEligibilityServerGridChanged);
        SubscribeLocalEvent<QuantumServerComponent, MapUidChangedEvent>(OnFirstEligibilityServerMapChanged);
        SubscribeLocalEvent<QuantumServerComponent, EntParentChangedMessage>(OnFirstEligibilityServerParentChanged);
        SubscribeLocalEvent<QuantumServerComponent, MetaFlagRemoveAttemptEvent>(OnFirstEligibilityMetaFlagRemoveAttempt);
    }

    private bool FirstEligibilityStationCurrent(FirstEligibilityStation state)
        => _firstEligibility.TryGetValue(state.Ledger.Station, out var current) && ReferenceEquals(state, current) &&
           TryGetLedger(state.Ledger.Station, out var ledger) && ReferenceEquals(ledger, state.Ledger);

    private bool FirstEligibilityEndpointCurrent(FirstEligibilityStation state, FirstEligibilityLease lease)
        => FirstEligibilityStationCurrent(state) &&
           EndpointCurrent<QuantumServerComponent>(lease.Run.Boot.Server, state.Ledger) &&
           Transform(lease.Run.Boot.Server.Uid).ParentUid == lease.Parent &&
           TryComp(lease.Run.Boot.Server.Uid, out MetaDataComponent? metadata) &&
           ReferenceEquals(lease.Metadata, metadata) &&
           (metadata.Flags & MetaDataFlags.ExtraTransformEvents) != 0;

    // Called only after the actual explicit paid MO boot observer added its fresh
    // exact ReceiptRun. An ordinary concurrent run is never re-selected later.
    private void ReserveFirstEligibility(ReceiptRun run)
    {
        if (!_receiptRuns.TryGetValue(run.Boot.Server.Uid, out var live) || !ReferenceEquals(live, run) ||
            !CurrentReceiptRun(run))
            return;

        if (!_firstEligibility.TryGetValue(run.Ledger.Station, out var state))
            _firstEligibility.Add(run.Ledger.Station, state = new(run.Ledger));

        if (!ReferenceEquals(state.Ledger, run.Ledger) || !FirstEligibilityStationCurrent(state) ||
            state.Lease != null || _receiptTiming.CurTime < state.NextEligibleAt)
            return;

        var server = run.Boot.Server.Uid;
        TryComp(server, out MetaDataComponent? metadata);
        var lease = new FirstEligibilityLease(run, Transform(server).ParentUid, metadata);
        state.Lease = lease;
        if (metadata != null && (metadata.Flags & MetaDataFlags.ExtraTransformEvents) == 0)
            _firstEligibilityMeta.AddFlag(server, MetaDataFlags.ExtraTransformEvents, metadata);

        // These engine events are otherwise opt-in. Hold only for this exact
        // live research lease, never for ordinary concurrent runs or all machines.
        if (!FirstEligibilityEndpointCurrent(state, lease))
            BlockFirstEligibility(lease);
    }

    // Only the existing immutable-history TryAdd producer may classify this run.
    // Keep every ordinary history entry even when no lease belongs to it.
    private void RecordFirstEligibleReceipt(ReceiptRun run, FishingStationRunReceipt receipt)
    {
        if (!_firstEligibility.TryGetValue(run.Ledger.Station, out var state) ||
            state.Lease is not { Phase: FishingFirstEligibilityPhase.Reserved } lease ||
            !ReferenceEquals(lease.Run, run) || !ReferenceEquals(state.Ledger, run.Ledger) ||
            !FirstEligibilityEndpointCurrent(state, lease) || !run.Accepted || receipt.RunId != run.Id)
            return;

        state.Eligible.Add(receipt.RunId);
    }

    // Normal StopDomain invokes this before it removes the existing observer and
    // destroys the domain. Denied/incomplete runs can release only after a real
    // normal Stop and the real timer, without a receipt. Immediate stop cannot.
    internal FirstEligibilityStop? PrepareFirstEligibilityStop(Entity<QuantumServerComponent> server, bool immediate)
    {
        FirstEligibilityStop? prepared = null;
        var conflicted = false;
        foreach (var state in _firstEligibility.Values)
        {
            if (state.Lease is not { } lease || lease.Run.Boot.Server.Uid != server.Owner ||
                lease.Phase == FishingFirstEligibilityPhase.Blocked)
                continue;

            var run = lease.Run;
            if (immediate || lease.Phase != FishingFirstEligibilityPhase.Reserved || lease.Stop != null ||
                !ReferenceEquals(run.Server, server.Comp) || !FirstEligibilityEndpointCurrent(state, lease) ||
                !_receiptRuns.TryGetValue(server.Owner, out var current) || !ReferenceEquals(run, current) ||
                server.Comp.State != BitrunningServerState.Running ||
                server.Comp.CurrentDomain != MudwaterLoanerRuntimeComponent.Domain ||
                server.Comp.DomainMapUid != run.Map || server.Comp.DomainGridUid != run.Grid ||
                server.Comp.DomainStartTime != run.Started ||
                !Alive(run.Map) || !Alive(run.Grid) ||
                !TryComp<MapComponent>(run.Map, out var map) || !ReferenceEquals(map, run.MapIdentity) ||
                !TryComp<MapGridComponent>(run.Grid, out var grid) || !ReferenceEquals(grid, run.GridIdentity) ||
                !HasComp<BitrunningDomainRuntimeComponent>(run.Map) || Transform(run.Grid).MapUid != run.Map)
            {
                BlockFirstEligibility(lease);
                continue;
            }

            // Multiple valid leases for the very same physical server cannot
            // legitimately coexist. Fail closed rather than choose one.
            if (conflicted || prepared != null)
            {
                if (prepared != null && _firstEligibility.TryGetValue(prepared.Station, out var earlier) && earlier.Lease is { } conflicting)
                    BlockFirstEligibility(conflicting);
                BlockFirstEligibility(lease);
                prepared = null;
                conflicted = true;
                continue;
            }

            lease.Stop = prepared = new(run.Id, state.Ledger.Station, server.Owner, server.Comp, _receiptTiming.CurTime);
        }

        return prepared;
    }

    private bool GetFirstEligibilityStop(FirstEligibilityStop? stop, out FirstEligibilityStation state,
        out FirstEligibilityLease lease)
    {
        state = default!;
        lease = default!;
        if (stop == null || !_firstEligibility.TryGetValue(stop.Station, out var found) ||
            found.Lease is not { } active || !ReferenceEquals(active.Stop, stop) ||
            active.Run.Id != stop.RunId || active.Run.Boot.Server.Uid != stop.Server ||
            !ReferenceEquals(active.Run.Server, stop.Identity))
            return false;

        state = found;
        lease = active;
        return true;
    }

    private static bool FirstEligibilityDomainCleared(QuantumServerComponent server)
        => server.CurrentDomain == null && server.DomainMapUid == null && server.DomainGridUid == null &&
           server.ActiveConnections.Count == 0;

    // Called after the real server entered CoolingDown and set its native timer
    // deadline. The station floor is the existing stock default, not a gameplay
    // timer or a replacement for the native callback.
    internal void ObserveFirstEligibilityCoolingDown(FirstEligibilityStop? stop,
        Entity<QuantumServerComponent> server, TimeSpan started, TimeSpan deadline)
    {
        if (!GetFirstEligibilityStop(stop, out var state, out var lease))
            return;

        if (lease.Phase != FishingFirstEligibilityPhase.Reserved ||
            server.Owner != stop!.Server || !ReferenceEquals(server.Comp, stop.Identity) ||
            !FirstEligibilityEndpointCurrent(state, lease) ||
            server.Comp.State != BitrunningServerState.CoolingDown || !FirstEligibilityDomainCleared(server.Comp) ||
            !Deleted(lease.Run.Map) || !Deleted(lease.Run.Grid) || started < stop.StopAt ||
            deadline <= started || server.Comp.CooldownEndTime != deadline)
        {
            BlockFirstEligibility(lease);
            return;
        }

        var floor = started + QuantumServerComponent.DefaultCooldown;
        var earliest = floor > deadline ? floor : deadline;
        if (earliest > state.NextEligibleAt)
            state.NextEligibleAt = earliest;
        lease.NativeDeadline = deadline;
        lease.Phase = FishingFirstEligibilityPhase.CoolingDown;
    }

    // Only called by the existing native timer after it really changed the
    // same state to Ready. A replaced component or stale callback cannot
    // release the station, even if its deadline coincides.
    internal void ObserveFirstEligibilityReady(FirstEligibilityStop? stop,
        Entity<QuantumServerComponent> server, TimeSpan deadline)
    {
        if (!GetFirstEligibilityStop(stop, out var state, out var lease))
            return;

        if (lease.Phase != FishingFirstEligibilityPhase.CoolingDown ||
            server.Owner != stop!.Server || !ReferenceEquals(server.Comp, stop.Identity) ||
            !FirstEligibilityEndpointCurrent(state, lease) || deadline != lease.NativeDeadline ||
            _receiptTiming.CurTime < deadline || server.Comp.State != BitrunningServerState.Ready ||
            server.Comp.CooldownEndTime != TimeSpan.Zero || !FirstEligibilityDomainCleared(server.Comp) ||
            !Deleted(lease.Run.Map) || !Deleted(lease.Run.Grid) ||
            state.LastNativeReadyAt is { } prior && _receiptTiming.CurTime < prior)
        {
            BlockFirstEligibility(lease);
            return;
        }

        state.LastNativeReadyAt = _receiptTiming.CurTime;
        // The metadata flag is a shared bit without an owner/refcount. We
        // release our veto by dropping the lease, but never clear a live bit
        // whose current use may be shared or pre-existing. Extra notifications
        // on a previously leased machine are harmless; normal entity/round
        // cleanup or another consumer's normal removal owns that bit.
        state.Lease = null;
    }

    private static void BlockFirstEligibility(FirstEligibilityLease lease)
    {
        lease.Phase = FishingFirstEligibilityPhase.Blocked;
        lease.Stop = null;
    }

    private void BlockPendingFirstEligibility()
    {
        foreach (var state in _firstEligibility.Values)
            if (state.Lease is { } lease)
                BlockFirstEligibility(lease);
    }

    private void BlockStationFirstEligibility(EntityUid station, EntityUid? grid = null)
    {
        if (_firstEligibility.TryGetValue(station, out var state) &&
            state.Lease is { } lease && (grid == null || FirstEligibilityRelevantGrid(lease.Run, grid.Value)))
            BlockFirstEligibility(lease);
    }

    // Same exact native endpoint/admitted pod witness used by published receipt
    // invalidation. The retained lease keeps it even after StopReceiptTracking.
    // Losing an unrelated station grid does not permanently block this lease.
    private static bool FirstEligibilityRelevantGrid(ReceiptRun run, EntityUid grid)
        => run.Boot.Server.Grid == grid || run.Boot.Console.Grid == grid ||
           run.Boot.Byteforge.Grid == grid || run.Owner?.Pod.Grid == grid;

    private void OnFirstEligibilityMetaFlagRemoveAttempt(Entity<QuantumServerComponent> server,
        ref MetaFlagRemoveAttemptEvent args)
    {
        if ((args.ToRemove & MetaDataFlags.ExtraTransformEvents) == 0)
            return;
        foreach (var state in _firstEligibility.Values)
        {
            if (state.Lease is not { Phase: FishingFirstEligibilityPhase.Reserved or FishingFirstEligibilityPhase.CoolingDown } lease ||
                lease.Run.Boot.Server.Uid != server.Owner || !ReferenceEquals(lease.Run.Server, server.Comp))
                continue;
            if (!Alive(server.Owner) || !TryComp(server.Owner, out MetaDataComponent? metadata) ||
                !ReferenceEquals(lease.Metadata, metadata))
            {
                BlockFirstEligibility(lease);
                continue;
            }

            // Match the native custody removal-veto contract. Do not touch
            // any other flag, or veto after genuine release/block/round reset.
            args.ToRemove &= ~MetaDataFlags.ExtraTransformEvents;
        }
    }

    private void OnFirstEligibilityServerShutdown(Entity<QuantumServerComponent> server, ref ComponentShutdown args)
    {
        foreach (var state in _firstEligibility.Values)
            if (state.Lease is { } lease && lease.Run.Boot.Server.Uid == server.Owner &&
                ReferenceEquals(lease.Run.Server, server.Comp))
                BlockFirstEligibility(lease);
    }

    private void OnFirstEligibilityServerGridChanged(Entity<QuantumServerComponent> server, ref GridUidChangedEvent args)
    {
        foreach (var state in _firstEligibility.Values)
            if (state.Lease is { } lease && lease.Run.Boot.Server.Uid == server.Owner &&
                ReferenceEquals(lease.Run.Server, server.Comp) && args.NewGrid != lease.Run.Boot.Server.Grid)
                BlockFirstEligibility(lease);
    }

    private void OnFirstEligibilityServerMapChanged(Entity<QuantumServerComponent> server, ref MapUidChangedEvent args)
    {
        foreach (var state in _firstEligibility.Values)
            if (state.Lease is { } lease && lease.Run.Boot.Server.Uid == server.Owner &&
                ReferenceEquals(lease.Run.Server, server.Comp) && args.NewMap != lease.Run.Boot.Server.Map)
                BlockFirstEligibility(lease);
    }

    private void OnFirstEligibilityServerParentChanged(Entity<QuantumServerComponent> server, ref EntParentChangedMessage args)
    {
        foreach (var state in _firstEligibility.Values)
            if (state.Lease is { } lease && lease.Run.Boot.Server.Uid == server.Owner &&
                ReferenceEquals(lease.Run.Server, server.Comp) && Transform(server).ParentUid != lease.Parent)
                BlockFirstEligibility(lease);
    }

    // Read-only, no lazy station allocation and no entitlement. A future
    // research-item implementation must consume its own exact once-only artifact
    // custody; merely seeing these records cannot grant anything.
    internal bool TryGetFirstEligibility(EntityUid station, out FishingFirstEligibilitySnapshot snapshot)
    {
        snapshot = default;
        if (!TryGetLedger(station, out var ledger))
            return false;
        if (!_firstEligibility.TryGetValue(station, out var state))
        {
            snapshot = new(station, ledger.Round, FishingFirstEligibilityPhase.Available,
                null, null, TimeSpan.Zero, null);
            return true;
        }

        if (!ReferenceEquals(state.Ledger, ledger))
            return false;
        var phase = state.Lease?.Phase ?? (_receiptTiming.CurTime < state.NextEligibleAt
            ? FishingFirstEligibilityPhase.WaitingForFloor : FishingFirstEligibilityPhase.Available);
        snapshot = new(station, ledger.Round, phase,
            state.Lease?.Run.Id, state.Lease?.Run.Boot.Server.Uid, state.NextEligibleAt, state.LastNativeReadyAt);
        return true;
    }

    internal bool TryGetFirstEligibleReceipts(EntityUid station, out ImmutableArray<FishingStationRunReceipt> receipts)
    {
        receipts = ImmutableArray<FishingStationRunReceipt>.Empty;
        if (!TryGetLedger(station, out var ledger))
            return false;
        if (!_firstEligibility.TryGetValue(station, out var state))
            return true;
        if (!ReferenceEquals(state.Ledger, ledger))
            return false;
        if (state.Eligible.Count == 0)
            return true;
        if (!_receiptHistory.TryGetValue(station, out var history) || state.Eligible.Any(id => !history.ContainsKey(id)))
            return false;

        receipts = state.Eligible.Select(id => history[id]).OrderBy(x => x.ReturnedAt).ThenBy(x => x.RunId).ToImmutableArray();
        return true;
    }
}
