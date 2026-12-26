using Content.Arcane.Common.Bitrunning.Components;
using Content.Arcane.Shared.Bitrunning.Components;
using Content.Shared.Storage;
using Robust.Shared.Containers;
using Robust.Shared.Enums;
using Robust.Shared.Player;

namespace Content.Arcane.Server.Bitrunning.Systems;

internal enum PrivateBaitPackedStage : byte
{
    Observed,
    Admitted,
    Returned,
    Uncertain,
}

internal enum PrivateBaitPackedMove : byte
{
    Blocked,
    Moved,
    RolledBack,
    Uncertain,
}

/// <summary>
/// Temporary server-only native slot guard; no prefab or network activation.
/// </summary>
[RegisterComponent, UnsavedComponent]
public sealed partial class PrivateBaitPackedEndpointComponent : Component;

public sealed partial class PrivateBaitAdmissionSystem
{
    private sealed class PackedEndpoint(ContainerSlot slot, EntityUid pouch)
    {
        public readonly ContainerSlot Slot = slot;
        public readonly EntityUid Pouch = pouch;
        public bool AcceptNextInsert;
        public bool AcceptNextRemove;
    }

    private readonly Dictionary<EntityUid, PackedEndpoint> _packedEndpoints = [];
    private readonly HashSet<EntityUid> _packedPouches = [];

    private void InitializePackedTransfer()
    {
        SubscribeLocalEvent<PrivateBaitPackedEndpointComponent, ContainerIsInsertingAttemptEvent>(OnPackedSlotInsert);
        SubscribeLocalEvent<PrivateBaitPackedEndpointComponent, ContainerIsRemovingAttemptEvent>(OnPackedSlotRemove);
        SubscribeLocalEvent<PrivateBaitAdmissionPouchComponent, ContainerIsInsertingAttemptEvent>(OnPackedPouchInsert);
        SubscribeLocalEvent<PrivateBaitAdmissionPouchComponent, ContainerIsRemovingAttemptEvent>(OnPackedPouchRemove);
    }

    /// <summary>
    /// Test-only admission moves the intact original pouch after a genuine Quantum connection.
    /// A voluntary exit may move that same pouch and its surviving, previously observed UIDs.
    /// </summary>
    internal PrivateBaitPackedMove TryMoveIntactFixturePouch(EntityUid serverUid, EntityUid avatar,
        PrivateBaitObservationTicket ticket, bool returning)
    {
        var required = returning ? PrivateBaitPackedStage.Admitted : PrivateBaitPackedStage.Observed;
        if (!TryResolveLiveAvatarReservation(serverUid, avatar, ticket, returning, out var run, out var reservation) ||
            reservation.PackedStage != required)
        {
            return PrivateBaitPackedMove.Blocked;
        }

        var source = returning ? avatar : reservation.Body;
        var target = returning ? reservation.Body : avatar;
        if (!_inventory.TryGetSlotContainer(source, "belt", out var from, out _) ||
            !_inventory.TryGetSlotContainer(target, "belt", out var to, out _) ||
            from.ContainedEntity != reservation.Observation.Pouch || to.ContainedEntity != null ||
            !MatchesPackedSource(source, run, reservation, !returning) ||
            HasComp<PrivateBaitPackedEndpointComponent>(source) || HasComp<PrivateBaitPackedEndpointComponent>(target) ||
            _packedEndpoints.ContainsKey(source) || _packedEndpoints.ContainsKey(target) ||
            !_packedPouches.Add(reservation.Observation.Pouch))
        {
            return PrivateBaitPackedMove.Blocked;
        }

        var pouch = reservation.Observation.Pouch;
        var origin = new PackedEndpoint(from, pouch);
        var destination = new PackedEndpoint(to, pouch);
        _packedEndpoints.Add(source, origin);
        _packedEndpoints.Add(target, destination);
        try
        {
            EnsureComp<PrivateBaitPackedEndpointComponent>(source);
            EnsureComp<PrivateBaitPackedEndpointComponent>(target);

            // The authorized system fit check still runs real target/item rules and native
            // remove/insert attempts. It doesn't pretend the avatar can reach across maps.
            Arm(origin, destination);
            var fits = _inventory.CanEquipWithoutActor(target, pouch, "belt", out _);
            Disarm(origin, destination);
            if (!fits || !StillInExpectedSlots(from, to, source, target, pouch) ||
                !MatchesPackedSource(source, run, reservation, !returning) ||
                !StillAuthorized())
            {
                return PrivateBaitPackedMove.Blocked;
            }

            // One ordinary native Insert atomically chooses the intended container and runs
            // old-container removal. Do not separately unequip/drop or pass force.
            Arm(origin, destination);
            var inserted = _containers.Insert(pouch, to);
            Disarm(origin, destination);
            if (inserted && StillInExpectedSlots(to, from, target, source, pouch) &&
                MatchesPackedSource(target, run, reservation, false) && StillAuthorized())
            {
                reservation.PackedStage = returning ? PrivateBaitPackedStage.Returned : PrivateBaitPackedStage.Admitted;
                reservation.AdmittedAvatar = returning ? null : avatar;
                return PrivateBaitPackedMove.Moved;
            }

            if (StillInExpectedSlots(from, to, source, target, pouch) &&
                MatchesPackedSource(source, run, reservation, false))
            {
                return PrivateBaitPackedMove.Blocked;
            }

            // Never undo by dropping or spawning. Roll back only from the actual destination
            // and only if the physical pouch is still pristine and the exact source slot is free.
            if (StillInExpectedSlots(to, from, target, source, pouch) &&
                MatchesPackedSource(target, run, reservation, false))
            {
                Arm(destination, origin);
                var rollbackFits = _inventory.CanEquipWithoutActor(source, pouch, "belt", out _);
                Disarm(destination, origin);
                if (rollbackFits && StillInExpectedSlots(to, from, target, source, pouch) &&
                    MatchesPackedSource(target, run, reservation, false))
                {
                    Arm(destination, origin);
                    var rolledBack = _containers.Insert(pouch, from);
                    Disarm(destination, origin);
                    if (rolledBack && StillInExpectedSlots(from, to, source, target, pouch) &&
                        MatchesPackedSource(source, run, reservation, false))
                    {
                        reservation.PackedStage = returning ? PrivateBaitPackedStage.Admitted : PrivateBaitPackedStage.Returned;
                        return PrivateBaitPackedMove.RolledBack;
                    }
                }
            }

            // A trusted force/teardown side effect or a late veto left an unknown outcome.
            // Keep the live original where it actually is and disallow retries on this ticket.
            reservation.PackedStage = PrivateBaitPackedStage.Uncertain;
            return PrivateBaitPackedMove.Uncertain;
        }
        finally
        {
            _packedEndpoints.Remove(source);
            _packedEndpoints.Remove(target);
            _packedPouches.Remove(pouch);
            if (IsLive(source))
                RemComp<PrivateBaitPackedEndpointComponent>(source);
            if (IsLive(target))
                RemComp<PrivateBaitPackedEndpointComponent>(target);
        }

        bool StillAuthorized() => TryResolveLiveAvatarReservation(serverUid, avatar, ticket, returning, out var currentRun,
            out var current) && ReferenceEquals(run, currentRun) && ReferenceEquals(reservation, current);
    }

    private bool TryResolveLiveAvatarReservation(EntityUid serverUid, EntityUid avatar, PrivateBaitObservationTicket ticket,
        bool returning, out PrivateBaitAdmissionRunComponent run, out PrivateBaitSourceReservation reservation)
    {
        run = default!;
        reservation = default!;
        if (!TryResolveRunMap(serverUid, out var server, out var map) ||
            !TryComp<PrivateBaitAdmissionRunComponent>(map, out var domain) ||
            domain.Server != serverUid || domain.Generation != ticket.RunGeneration ||
            !IsLive(avatar) || !TryComp<ActorComponent>(avatar, out var actor) ||
            actor.PlayerSession.AttachedEntity != avatar || !server.ActiveConnections.Contains(avatar) ||
            !domain.Observations.TryGetValue(actor.PlayerSession.UserId, out var observed) ||
            observed.Ticket != ticket ||
            !TryComp<AvatarConnectionComponent>(avatar, out var connection) ||
            !returning && connection.Disconnecting ||
            connection.Server != serverUid || connection.Netpod != observed.Pod ||
            connection.OriginalBody != observed.Body || connection.RunnerMind is not { } runnerMind ||
            !MatchesPackedSession(avatar, runnerMind, actor.PlayerSession, observed) ||
            !IsLive(observed.Body) || !IsLive(observed.Pod) ||
            !TryComp<NetpodComponent>(observed.Pod, out var pod) || pod.Avatar != avatar ||
            pod.LinkedServer != serverUid || pod.Occupant != observed.Body || !pod.DeployedAvatar ||
            !_containers.TryGetContainer(observed.Pod, "netpod-body", out var bodySlot) ||
            bodySlot is not ContainerSlot slot || slot.ContainedEntity != observed.Body ||
            !TryComp(avatar, out TransformComponent? avatarXform) || avatarXform.MapUid != map ||
            !TryComp(serverUid, out TransformComponent? host) || host.MapUid is not { } station || station == map ||
            !TryComp(observed.Pod, out TransformComponent? podXform) || podXform.MapUid != station ||
            !TryComp(observed.Body, out TransformComponent? bodyXform) || bodyXform.MapUid != station)
        {
            return false;
        }

        run = domain;
        reservation = observed;
        return true;
    }

    /// <summary>
    /// A disconnected client may resume an existing trip with the same account, mind and avatar.
    /// A new session cannot authorize a station draft or a second transfer into the domain.
    /// </summary>
    private bool MatchesPackedSession(EntityUid avatar, EntityUid runnerMind, ICommonSession session,
        PrivateBaitSourceReservation reservation)
    {
        if (runnerMind != reservation.SourceMind || session.UserId != reservation.Observation.Owner ||
            !_minds.TryGetMind(session.UserId, out var currentMind, out var mind) ||
            currentMind != runnerMind || mind.OwnedEntity != avatar || mind.IsVisitingEntity)
            return false;

        var originalSession = ReferenceEquals(session, reservation.Session);
        if (reservation.PackedStage != PrivateBaitPackedStage.Admitted)
            return originalSession;

        return reservation.AdmittedAvatar == avatar &&
               (originalSession || reservation.Session.Status == SessionStatus.Disconnected && session.Status == SessionStatus.InGame);
    }

    private bool MatchesPackedSource(EntityUid holder, PrivateBaitAdmissionRunComponent run,
        PrivateBaitSourceReservation reservation, bool requireOriginalRevision)
        => TrySnapshotPouch(holder, run, reservation.Observation.Owner, out var pouch, out var marker,
               out var container, out var originals, allowEmpty: reservation.PackedStage == PrivateBaitPackedStage.Admitted) &&
           pouch == reservation.Observation.Pouch && ReferenceEquals(marker, reservation.PouchMarker) &&
           ReferenceEquals(container, reservation.Container) &&
           (!requireOriginalRevision || marker.Revision == reservation.PouchRevision) &&
           (reservation.PackedStage == PrivateBaitPackedStage.Admitted
               ? SameRemainingOriginals(reservation.Observation.Originals, originals)
               : SameOriginals(reservation.Observation.Originals, originals));

    private bool SameRemainingOriginals(IReadOnlyList<EntityUid> admitted, EntityUid[] remaining)
    {
        var count = 0;
        foreach (var original in admitted)
        {
            if (Deleted(original))
                continue;
            if (Array.IndexOf(remaining, original) < 0)
                return false;
            count++;
        }
        return count == remaining.Length;
    }

    /// <summary>
    /// Finishes an admitted private fixture pouch before a voluntary disconnect destroys the avatar.
    /// No reservation means normal gameplay. Uncertain moves refuse departure rather than duplicate gear.
    /// </summary>
    internal bool TryReturnBeforeVoluntaryExit(EntityUid avatar, EntityUid? serverUid)
    {
        if (serverUid is not { } server || !TryResolveRunMap(server, out _, out var map) ||
            !TryComp<PrivateBaitAdmissionRunComponent>(map, out var run))
            return true;

        if (!TryComp<ActorComponent>(avatar, out var actor))
            return false;

        if (!run.Observations.TryGetValue(actor.PlayerSession.UserId, out var reservation) ||
            reservation.PackedStage is PrivateBaitPackedStage.Observed or PrivateBaitPackedStage.Returned)
            return true;

        return TryMoveIntactFixturePouch(server, avatar, reservation.Ticket, true) == PrivateBaitPackedMove.Moved;
    }

    private bool StillInExpectedSlots(ContainerSlot occupied, ContainerSlot empty, EntityUid holder, EntityUid receiver,
        EntityUid pouch)
        => IsLive(holder) && IsLive(receiver) && IsLive(pouch) &&
           _inventory.TryGetSlotContainer(holder, "belt", out var actualOccupied, out _) &&
           _inventory.TryGetSlotContainer(receiver, "belt", out var actualEmpty, out _) &&
           ReferenceEquals(actualOccupied, occupied) && ReferenceEquals(actualEmpty, empty) &&
           occupied.ContainedEntity == pouch && empty.ContainedEntity == null;

    private static void Arm(PackedEndpoint origin, PackedEndpoint destination)
    {
        origin.AcceptNextRemove = true;
        destination.AcceptNextInsert = true;
    }

    private static void Disarm(PackedEndpoint origin, PackedEndpoint destination)
    {
        origin.AcceptNextRemove = false;
        destination.AcceptNextInsert = false;
    }

    private void OnPackedSlotInsert(Entity<PrivateBaitPackedEndpointComponent> ent, ref ContainerIsInsertingAttemptEvent args)
    {
        if (!_packedEndpoints.TryGetValue(ent.Owner, out var endpoint) || !ReferenceEquals(args.Container, endpoint.Slot))
            return;

        if (endpoint.Pouch != args.EntityUid || !endpoint.AcceptNextInsert)
            args.Cancelled = true;
        else
            endpoint.AcceptNextInsert = false;
    }

    private void OnPackedSlotRemove(Entity<PrivateBaitPackedEndpointComponent> ent, ref ContainerIsRemovingAttemptEvent args)
    {
        if (!_packedEndpoints.TryGetValue(ent.Owner, out var endpoint) || !ReferenceEquals(args.Container, endpoint.Slot))
            return;

        if (endpoint.Pouch != args.EntityUid || !endpoint.AcceptNextRemove)
            args.Cancelled = true;
        else
            endpoint.AcceptNextRemove = false;
    }

    private void OnPackedPouchInsert(Entity<PrivateBaitAdmissionPouchComponent> ent, ref ContainerIsInsertingAttemptEvent args)
    {
        if (_packedPouches.Contains(ent.Owner) && args.Container.ID == StorageComponent.ContainerId)
            args.Cancelled = true;
    }

    private void OnPackedPouchRemove(Entity<PrivateBaitAdmissionPouchComponent> ent, ref ContainerIsRemovingAttemptEvent args)
    {
        if (_packedPouches.Contains(ent.Owner) && args.Container.ID == StorageComponent.ContainerId)
            args.Cancelled = true;
    }
}
