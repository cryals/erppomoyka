using System.Linq;
using Content.Arcane.Shared.Fishing.Logistics;
using Content.Shared.Hands.EntitySystems;
using Robust.Shared.Containers;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Arcane.Server.Fishing.Logistics;

/// <summary>
/// Adapts the physical station rack to a private per-viewer interface. Authoritative item access
/// stays in FishingDepotSystem, including the native pickup boundary and inventory generations.
/// </summary>
public sealed partial class FishingRackUiSystem : EntitySystem
{
    private const FishingRackUiKey Key = FishingRackUiKey.Key;
    private const float RefreshInterval = 0.25f;

    [Dependency] private FishingDepotSystem _depot = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedUserInterfaceSystem _ui = default!;
    [Dependency] private SharedContainerSystem _containers = default!;

    // A real native opening owns a single viewer. A bootstrap request only refreshes it.
    private sealed class Viewer(ulong binding, ICommonSession session)
    {
        public readonly ulong Binding = binding;
        public readonly ICommonSession Session = session;
        public ulong SeenGeneration;
        public int SeenCapacity;
        public int SeenUsed;
        public FishingDepotSystem.RackStockRow[] SeenRows = [];
    }

    private readonly Dictionary<(EntityUid Rack, EntityUid Actor), Viewer> _viewers = [];
    private float _elapsed;
    private ulong _nextBinding;

    public override void Initialize()
    {
        base.Initialize();
        Subs.BuiEvents<FishingStationRackComponent>(Key, subs =>
        {
            subs.Event<FishingRackRequestMessage>(OnRequest);
            subs.Event<FishingRackTakeMessage>(OnTake);
            subs.Event<FishingRackDepositMessage>(OnDeposit);
            subs.Event<BoundUIOpenedEvent>(OnOpened);
            subs.Event<BoundUIClosedEvent>(OnClosed);
        });
        SubscribeLocalEvent<FishingStationRackComponent, EntityTerminatingEvent>(OnTerminating);
        SubscribeLocalEvent<FishingStationRackComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<EntityRenamedEvent>(OnRenamed);
        SubscribeLocalEvent<PlayerDetachedEvent>(OnDetached);
    }

    private void OnOpened(Entity<FishingStationRackComponent> rack, ref BoundUIOpenedEvent args)
    {
        // BoundUIOpened is native membership, not a client request. A same-tick
        // close/reopen can keep the client adapter and never call Open() again.
        if (_nextBinding == ulong.MaxValue || _depot.GetRackViewerSession(args.Actor) is not { } session)
        {
            _ui.CloseUi(rack.Owner, Key, args.Actor);
            return;
        }

        _viewers[(rack.Owner, args.Actor)] = new Viewer(++_nextBinding, session);
        // Periodic Refresh delivers the new viewer even with no new bootstrap.
    }

    private void OnRequest(Entity<FishingStationRackComponent> rack, ref FishingRackRequestMessage args)
    {
        if (!TryGetViewer(rack.Owner, args.Actor, out _))
            return;

        // Idempotent refresh: a delayed initial request cannot replace current viewer.
        Refresh(rack.Owner, args.Actor, force: true);
    }

    private void OnClosed(Entity<FishingStationRackComponent> rack, ref BoundUIClosedEvent args)
    {
        // BoundUIClosed fires after native membership removal. If a separate native
        // callback already reopened this key, don't retire its replacement viewer.
        if (!_ui.IsUiOpen(rack.Owner, Key, args.Actor))
            _viewers.Remove((rack.Owner, args.Actor));
    }

    private void OnDetached(PlayerDetachedEvent args)
    {
        // Native SharedUI.OnPlayerDetached disposes client interfaces but does not
        // synchronously remove server membership. Retire this exact session now,
        // even if the same body is reattached before our next periodic refresh.
        foreach (var (key, view) in _viewers.ToArray())
        {
            if (key.Actor == args.Entity && ReferenceEquals(view.Session, args.Player))
                Retire(key.Rack, key.Actor, view, closeUi: true);
        }
    }

    private void Retire(EntityUid rack, EntityUid actor, Viewer view, bool closeUi)
    {
        if (!_viewers.TryGetValue((rack, actor), out var current) || !ReferenceEquals(current, view))
            return;
        _viewers.Remove((rack, actor));
        if (closeUi)
            _ui.CloseUi(rack, Key, actor);
    }

    private void OnTerminating(Entity<FishingStationRackComponent> rack, ref EntityTerminatingEvent args)
    {
        foreach (var viewer in _viewers.Keys.Where(x => x.Rack == rack.Owner).ToArray())
            _viewers.Remove(viewer);
    }

    private void OnShutdown(Entity<FishingStationRackComponent> rack, ref ComponentShutdown args)
    {
        foreach (var viewer in _viewers.Keys.Where(x => x.Rack == rack.Owner).ToArray())
            _viewers.Remove(viewer);

        // Component removal without entity deletion would otherwise leave a dead BUI open.
        // On entity termination the native UserInterfaceComponent already closes its actors.
        if (TerminatingOrDeleted(rack.Owner))
            return;

        foreach (var actor in _ui.GetActors(rack.Owner, Key).ToArray())
            _ui.CloseUi(rack.Owner, Key, actor);
    }

    private void OnRenamed(ref EntityRenamedEvent args)
    {
        if (!_containers.TryGetContainingContainer(args.Uid, out var container) ||
            container.ID is not (FishingDepotSystem.RodsContainer or FishingDepotSystem.StockContainer))
        {
            return;
        }

        foreach (var viewer in _viewers.Keys.Where(x => x.Rack == container.Owner).ToArray())
            _viewers[viewer].SeenGeneration = 0;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        _elapsed += frameTime;
        if (_elapsed < RefreshInterval)
            return;

        _elapsed = 0;
        foreach (var viewer in _viewers.Keys.ToArray())
            Refresh(viewer.Rack, viewer.Actor);
    }

    private void Refresh(EntityUid rack, EntityUid actor, bool force = false)
    {
        var key = (rack, actor);
        if (!_viewers.TryGetValue(key, out var viewer))
            return;

        if (TerminatingOrDeleted(rack) || !_ui.IsUiOpen(rack, Key, actor) ||
            !ReferenceEquals(_depot.GetRackViewerSession(actor), viewer.Session))
        {
            Retire(rack, actor, viewer, closeUi: true);
            return;
        }

        var view = _depot.GetRackStock(actor, rack);
        // Access checks can raise local events. If one closed or reopened the BUI, the old
        // request must not publish a snapshot or recreate the closed viewer entry.
        if (!IsCurrent(rack, actor, viewer))
            return;

        if (view.Status != FishingDepotResult.Success || !HasComp<FishingStationRackComponent>(rack) ||
            !TryComp<FishingTackleDepotComponent>(rack, out var component) ||
            !_containers.TryGetContainer(rack, FishingDepotSystem.RodsContainer, out var rods) ||
            !_containers.TryGetContainer(rack, FishingDepotSystem.StockContainer, out var stock))
        {
            Retire(rack, actor, viewer, closeUi: true);
            return;
        }

        var used = rods.ContainedEntities.Count + stock.ContainedEntities.Count;
        // Item ownership/provenance may change without a native stock insertion or removal.
        if (!force && viewer.SeenGeneration == view.Generation && viewer.SeenCapacity == component.Capacity &&
            viewer.SeenUsed == used && viewer.SeenRows.AsSpan().SequenceEqual(view.Rows))
            return;

        var rows = new List<FishingRackUiRow>(view.Rows.Length);
        foreach (var row in view.Rows)
        {
            if (TerminatingOrDeleted(row.Item))
                continue;

            var metadata = MetaData(row.Item);
            var literal = (EntityManager.GetComponentState(EntityManager.EventBus, metadata, null, GameTick.Zero)
                as MetaDataComponentState)?.Name;
            rows.Add(new FishingRackUiRow(GetNetEntity(row.Item), metadata.EntityPrototype?.ID, literal,
                Category(row.Kind), row.Count, row.Reserved));
        }

        // Do not store private rows on UserInterfaceComponent.States: that state is included in PVS.
        // This message is sent to the one viewer after the authoritative rack/access check.
        if (!IsCurrent(rack, actor, viewer))
            return;

        // Metadata callbacks must not publish a row that acquired private provenance in
        // the meantime. Its actual stock/visibility is checked again after those callbacks.
        var current = _depot.GetRackStock(actor, rack);
        if (!IsCurrent(rack, actor, viewer))
            return;
        if (current.Status != FishingDepotResult.Success || current.Generation != view.Generation ||
            !current.Rows.AsSpan().SequenceEqual(view.Rows))
        {
            viewer.SeenGeneration = 0;
            return;
        }

        _ui.ServerSendUiMessage(rack, Key, new FishingRackSnapshotMessage(viewer.Binding, view.Generation, component.Capacity,
            used, rows.ToArray()), actor);
        viewer.SeenGeneration = view.Generation;
        viewer.SeenCapacity = component.Capacity;
        viewer.SeenUsed = used;
        viewer.SeenRows = view.Rows;
    }

    private void OnTake(Entity<FishingStationRackComponent> rack, ref FishingRackTakeMessage args)
    {
        if (!TryGetViewer(rack.Owner, args.Actor, out var viewer) || args.Binding != viewer.Binding)
            return;

        var actor = args.Actor;
        // A BUI close during native hand callbacks revokes this exact request, even
        // if the same actor subsequently opens another rack viewer.
        var result = TryGetEntity(args.Item, out var item) && item is { } uid
            ? _depot.TakeRackStock(actor, rack.Owner, uid, args.Generation, () => IsCurrent(rack.Owner, actor, viewer))
            : FishingDepotResult.Stale;
        var destination = FishingRackHandDestination.Unknown;
        NetEntity? taken = null;
        // Only a successful transfer of this very item to this viewer can add hand detail.
        if (result == FishingDepotResult.Success && item is { } actual && !TerminatingOrDeleted(actual) &&
            _hands.IsHolding(actor, actual, out var hand) && _hands.GetActiveHand(actor) is { } active)
        {
            taken = args.Item;
            destination = hand == active ? FishingRackHandDestination.Active : FishingRackHandDestination.Other;
        }
        Feedback(rack.Owner, args.Actor, viewer, result, deposit: false, taken: taken, destination: destination);
    }

    private void OnDeposit(Entity<FishingStationRackComponent> rack, ref FishingRackDepositMessage args)
    {
        if (!TryGetViewer(rack.Owner, args.Actor, out var viewer) || args.Binding != viewer.Binding)
            return;

        var actor = args.Actor;
        var result = _depot.GetRackStock(actor, rack.Owner).Status;
        if (!IsCurrent(rack.Owner, actor, viewer))
            return;

        if (result == FishingDepotResult.Success)
        {
            // The UI can select or drag only the actual active-hand item. A delayed
            // intent must never store a different item the player picked up meanwhile.
            result = TryGetEntity(args.Item, out var item) && item is { } uid &&
                     _hands.GetActiveItem(actor) == uid
                ? _depot.TryDeposit(actor, rack.Owner, uid, () => IsCurrent(rack.Owner, actor, viewer))
                : FishingDepotResult.Stale;
        }

        Feedback(rack.Owner, actor, viewer, result, deposit: true);
    }

    private bool TryGetViewer(EntityUid rack, EntityUid actor, out Viewer viewer)
    {
        viewer = default!;
        if (!_viewers.TryGetValue((rack, actor), out var active) || !_ui.IsUiOpen(rack, Key, actor) ||
            !ReferenceEquals(_depot.GetRackViewerSession(actor), active.Session))
            return false;

        viewer = active;
        return true;
    }

    private bool IsCurrent(EntityUid rack, EntityUid actor, Viewer viewer)
        => TryGetViewer(rack, actor, out var active) && ReferenceEquals(active, viewer);

    private void Feedback(EntityUid rack, EntityUid actor, Viewer viewer, FishingDepotResult result, bool deposit,
        NetEntity? taken = null, FishingRackHandDestination destination = FishingRackHandDestination.Unknown)
    {
        if (!IsCurrent(rack, actor, viewer))
            return;

        var feedback = result switch
        {
            FishingDepotResult.Success => deposit ? FishingRackUiFeedback.Deposited : FishingRackUiFeedback.Taken,
            FishingDepotResult.Unavailable => FishingRackUiFeedback.Unavailable,
            FishingDepotResult.Stale => FishingRackUiFeedback.Stale,
            FishingDepotResult.Reserved => FishingRackUiFeedback.Reserved,
            FishingDepotResult.NoFreeHand => FishingRackUiFeedback.NoFreeHand,
            FishingDepotResult.InvalidItem => FishingRackUiFeedback.InvalidItem,
            FishingDepotResult.Full => FishingRackUiFeedback.Full,
            _ => FishingRackUiFeedback.TransferFailed,
        };

        _ui.ServerSendUiMessage(rack, Key, new FishingRackFeedbackMessage(viewer.Binding, feedback, taken, destination), actor);
        Refresh(rack, actor, force: true);
    }

    private static FishingRackUiCategory Category(FishingDepotKind kind) => kind switch
    {
        FishingDepotKind.Rod => FishingRackUiCategory.Rod,
        FishingDepotKind.Part => FishingRackUiCategory.Part,
        FishingDepotKind.Bait => FishingRackUiCategory.Bait,
        _ => FishingRackUiCategory.Ingredient,
    };
}
