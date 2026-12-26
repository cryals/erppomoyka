using Content.Arcane.Common.Bitrunning.Components;
using Content.Arcane.Shared.Bitrunning;
using Content.Arcane.Shared.Bitrunning.Components;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.Components.SolutionManager;
using Content.Shared.Item;
using Content.Shared.Inventory;
using Content.Shared.Inventory.Events;
using Content.Shared.Mind;
using Content.Shared.Stacks;
using Content.Shared.Storage;
using Robust.Shared.Containers;
using Robust.Shared.Enums;
using Robust.Shared.Player;

namespace Content.Arcane.Server.Bitrunning.Systems;

/// <summary>
/// A bounded observation, not an item transfer or authorization to mutate inventory.
/// </summary>
internal readonly record struct PrivateBaitObservationTicket(Guid RunGeneration, Guid Operation);

internal readonly record struct PrivateBaitObservation(
    NetUserId Owner, EntityUid Pouch, IReadOnlyList<EntityUid> Originals);

[RegisterComponent, UnsavedComponent, Access(typeof(PrivateBaitAdmissionSystem))]
public sealed partial class PrivateBaitAdmissionRunComponent : Component
{
    internal EntityUid Server;
    internal readonly Guid Generation = Guid.NewGuid();
    internal readonly HashSet<NetUserId> BaitPermitHolders = [];
    internal readonly Dictionary<NetUserId, PrivateBaitSourceReservation> Observations = [];
    internal readonly Dictionary<EntityUid, NetUserId> StationOrigins = [];
}

[RegisterComponent, UnsavedComponent, Access(typeof(PrivateBaitAdmissionSystem))]
public sealed partial class PrivateBaitAdmissionPouchComponent : Component
{
    internal ulong Revision;
}

internal sealed record PrivateBaitSourceReservation(
    PrivateBaitObservationTicket Ticket,
    EntityUid Pod,
    EntityUid Body,
    EntityUid SourceMind,
    ICommonSession Session,
    PrivateBaitObservation Observation,
    PrivateBaitAdmissionPouchComponent PouchMarker,
    BaseContainer Container,
    ulong PouchRevision)
{
    internal PrivateBaitPackedStage PackedStage;
    internal EntityUid? AdmittedAvatar;
}

/// <summary>
/// Authenticated, exact-source pre-admission ledger for private tests. No events open a
/// production run, and neither a reservation nor reading it moves or consumes a portion.
/// </summary>
public sealed partial class PrivateBaitAdmissionSystem : EntitySystem
{
    private const int MaxObservedPortions = 8;
    private const int MaxObservedAccounts = 16;
    private const int MaxFixtureOrigins = MaxObservedPortions * MaxObservedAccounts;

    [Dependency] private SharedMindSystem _minds = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedContainerSystem _containers = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<PrivateBaitAdmissionPouchComponent, EntInsertedIntoContainerMessage>(OnStorageInserted);
        SubscribeLocalEvent<PrivateBaitAdmissionPouchComponent, EntRemovedFromContainerMessage>(OnStorageRemoved);
        SubscribeLocalEvent<PrivateBaitAdmissionPouchComponent, GotEquippedEvent>(OnPouchEquipped);
        SubscribeLocalEvent<PrivateBaitAdmissionPouchComponent, GotUnequippedEvent>(OnPouchUnequipped);
        InitializePackedTransfer();
    }

    /// <summary>
    /// Trusted fixture setup only; has no player, vendor or network caller.
    /// </summary>
    internal bool TrySeedFixturePermit(EntityUid serverUid, NetUserId owner)
    {
        if (owner.UserId == Guid.Empty || !TryResolveRunMap(serverUid, out _, out var map))
            return false;

        var run = EnsureComp<PrivateBaitAdmissionRunComponent>(map);
        if (run.Server != default && run.Server != serverUid)
            return false;

        run.Server = serverUid;
        return run.BaitPermitHolders.Count < MaxObservedAccounts && run.BaitPermitHolders.Add(owner);
    }

    /// <summary>
    /// Trusted fixture source stamp, made before admission. Being on the station map
    /// after a move is not provenance; production must replace this with an authorized issuer.
    /// </summary>
    internal bool TrySeedFixtureStationOrigin(EntityUid serverUid, NetUserId owner, EntityUid portion)
    {
        if (!TryResolveRunMap(serverUid, out _, out var map) ||
            !TryComp<PrivateBaitAdmissionRunComponent>(map, out var run) || run.Server != serverUid ||
            !run.BaitPermitHolders.Contains(owner) || run.StationOrigins.Count >= MaxFixtureOrigins ||
            !TryComp(serverUid, out TransformComponent? host) || host.MapUid is not { } station || station == map ||
            !IsLive(portion) || !IsCanonicalPortion(portion, out var xform) || xform.MapUid != station)
        {
            return false;
        }

        return run.StationOrigins.TryAdd(portion, owner);
    }

    internal bool TryReserveStationBait(EntityUid serverUid, EntityUid pod, EntityUid body,
        out PrivateBaitObservationTicket ticket)
    {
        ticket = default;
        if (!TryResolveStationSource(serverUid, pod, body, out var run, out var session) ||
            !_minds.TryGetMind(session.UserId, out var mindId, out var mind) ||
            mind.OwnedEntity != body || mind.IsVisitingEntity ||
            !TrySnapshotPouch(body, run, session.UserId, out var pouch, out var marker, out var storage, out var originals))
        {
            return false;
        }

        // An uncommitted draft from a disconnected session cannot authorize a transfer.
        // On an explicit fresh reservation, replace it only after validating the exact station source again.
        if (run.Observations.TryGetValue(session.UserId, out var previous) &&
            (previous.PackedStage != PrivateBaitPackedStage.Observed || previous.Body != body || previous.Pod != pod ||
             previous.SourceMind != mindId.Value || previous.Ticket.RunGeneration != run.Generation ||
             ReferenceEquals(previous.Session, session) || previous.Session.Status != SessionStatus.Disconnected ||
             session.Status != SessionStatus.InGame))
        {
            return false;
        }

        ticket = new PrivateBaitObservationTicket(run.Generation, Guid.NewGuid());
        var observation = new PrivateBaitObservation(session.UserId, pouch, Array.AsReadOnly(originals));
        run.Observations[session.UserId] =
            new PrivateBaitSourceReservation(ticket, pod, body, mindId.Value, session, observation, marker, storage, marker.Revision);
        return true;
    }

    internal bool TryReadStationBait(EntityUid serverUid, EntityUid pod, EntityUid body,
        PrivateBaitObservationTicket ticket, out PrivateBaitObservation observation)
    {
        observation = default;
        if (!TryResolveStationSource(serverUid, pod, body, out var run, out var session) ||
            !run.Observations.TryGetValue(session.UserId, out var reservation) ||
            reservation.Ticket != ticket || run.Generation != ticket.RunGeneration ||
            reservation.PackedStage != PrivateBaitPackedStage.Observed ||
            reservation.Pod != pod || reservation.Body != body || !ReferenceEquals(reservation.Session, session) ||
            !TrySnapshotPouch(body, run, session.UserId, out var pouch, out var marker, out var storage, out var originals) ||
            reservation.Observation.Pouch != pouch || !ReferenceEquals(reservation.PouchMarker, marker) ||
            !ReferenceEquals(reservation.Container, storage) || reservation.PouchRevision != marker.Revision ||
            !SameOriginals(reservation.Observation.Originals, originals))
        {
            return false;
        }

        observation = reservation.Observation;
        return true;
    }

    /// <summary>
    /// Retires an uncommitted observation. Does not move, release or delete any objects.
    /// </summary>
    internal bool CancelStationBait(EntityUid serverUid, EntityUid pod, EntityUid body, PrivateBaitObservationTicket ticket)
    {
        if (!TryResolveStationSource(serverUid, pod, body, out var run, out var session) ||
            !run.Observations.TryGetValue(session.UserId, out var reservation) ||
            reservation.Ticket != ticket || reservation.Pod != pod || reservation.Body != body ||
            reservation.PackedStage != PrivateBaitPackedStage.Observed ||
            !ReferenceEquals(reservation.Session, session))
        {
            return false;
        }

        return run.Observations.Remove(session.UserId);
    }

    private bool TryResolveRunMap(EntityUid serverUid, out QuantumServerComponent server, out EntityUid map)
    {
        server = default!;
        map = default;
        if (!IsLive(serverUid) || !TryComp<QuantumServerComponent>(serverUid, out var quantum) ||
            quantum.State != BitrunningServerState.Running || quantum.CurrentDomain != "LoneStarLake" ||
            quantum.DomainMapUid is not { } domain || !IsLive(domain) ||
            !HasComp<BitrunningDomainRuntimeComponent>(domain))
        {
            return false;
        }

        server = quantum;
        map = domain;
        return true;
    }

    private bool TryResolveStationSource(EntityUid serverUid, EntityUid pod, EntityUid body,
        out PrivateBaitAdmissionRunComponent run, out ICommonSession session)
    {
        run = default!;
        session = default!;
        if (!TryResolveRunMap(serverUid, out _, out var map) ||
            !TryComp<PrivateBaitAdmissionRunComponent>(map, out var domain) || domain.Server != serverUid ||
            !IsLive(body) || !TryComp<ActorComponent>(body, out var actor) ||
            actor.PlayerSession.AttachedEntity != body || !domain.BaitPermitHolders.Contains(actor.PlayerSession.UserId) ||
            HasComp<AvatarConnectionComponent>(body) ||
            !IsLive(pod) || !TryComp<NetpodComponent>(pod, out var netpod) ||
            netpod.LinkedServer != serverUid || netpod.Occupant != body || netpod.Avatar != null ||
            netpod.DeployedAvatar || !_containers.TryGetContainer(pod, "netpod-body", out var bodySlot) ||
            bodySlot is not ContainerSlot slot || slot.ContainedEntity != body ||
            !TryComp(serverUid, out TransformComponent? serverTransform) ||
            serverTransform.MapUid is not { } station || station == map ||
            !TryComp(pod, out TransformComponent? podTransform) || podTransform.MapUid != station ||
            !TryComp(body, out TransformComponent? bodyTransform) || bodyTransform.MapUid != station ||
            bodyTransform.ParentUid != pod)
        {
            return false;
        }

        run = domain;
        session = actor.PlayerSession;
        return true;
    }

    private bool TrySnapshotPouch(EntityUid body, PrivateBaitAdmissionRunComponent run, NetUserId owner,
        out EntityUid pouch, out PrivateBaitAdmissionPouchComponent marker, out BaseContainer container,
        out EntityUid[] originals, bool allowEmpty = false)
    {
        pouch = default;
        marker = default!;
        container = default!;
        originals = [];
        if (!_inventory.TryGetSlotEntity(body, "belt", out var worn) || !IsLive(worn.Value) ||
            !TryComp<PrivateBaitAdmissionPouchComponent>(worn.Value, out var identity) ||
            !TryComp<StorageComponent>(worn.Value, out var storage) ||
            !_containers.TryGetContainer(worn.Value, StorageComponent.ContainerId, out var native) ||
            !ReferenceEquals(storage.Container, native) ||
            !TryComp(worn.Value, out TransformComponent? xform) || xform.ParentUid != body ||
            (!allowEmpty && native.ContainedEntities.Count == 0) || native.ContainedEntities.Count > MaxObservedPortions ||
            !HasOnlyBaitAndDryClothingStain(worn.Value, xform, native))
        {
            return false;
        }

        var vetted = new EntityUid[native.ContainedEntities.Count];
        var unique = new HashSet<EntityUid>();
        var index = 0;
        foreach (var portion in native.ContainedEntities)
        {
            if (!unique.Add(portion) || !IsLive(portion) ||
                !run.StationOrigins.TryGetValue(portion, out var stampedOwner) || stampedOwner != owner ||
                !IsCanonicalPortion(portion, out var portionXform) ||
                portionXform.ParentUid != worn.Value || portionXform.MapUid != xform.MapUid)
            {
                return false;
            }

            vetted[index++] = portion;
        }

        pouch = worn.Value;
        marker = identity;
        container = native;
        originals = vetted;
        return true;
    }

    private bool HasOnlyBaitAndDryClothingStain(EntityUid pouch, TransformComponent xform, BaseContainer storage)
    {
        if (xform.ChildCount == storage.ContainedEntities.Count)
            return true;

        // Station clothing may carry one genuine empty runtime solution in addition to its items.
        // Match both native links and its concrete child; never count nested entities as bait.
        if (xform.ChildCount != storage.ContainedEntities.Count + 1 ||
            !_containers.TryGetContainer(pouch, SolutionManagerComponent.DefaultContainerId, out var solutions) ||
            solutions.ContainedEntities.Count != 1)
            return false;

        foreach (var stain in solutions.ContainedEntities)
        {
            return IsLive(stain) && Transform(stain).ParentUid == pouch && Transform(stain).ChildCount == 0 &&
                   MetaData(stain).EntityPrototype?.ID == "SolutionClothingStain" &&
                   !HasComp<ItemComponent>(stain) && !HasComp<ContainerManagerComponent>(stain) &&
                   TryComp<ContainedSolutionComponent>(stain, out var backref) && backref.Container == pouch &&
                   TryComp<SolutionComponent>(stain, out var solution) && solution.Id == "stain" &&
                   solution.Solution.Volume == 0 && solution.Solution.Contents.Count == 0;
        }
        return false;
    }

    private bool IsCanonicalPortion(EntityUid uid, out TransformComponent xform)
    {
        xform = default!;
        if (MetaData(uid).EntityPrototype?.ID is not ("ArcaneFishingBaitBread" or "ArcaneFishingBaitDough") ||
            HasComp<StackComponent>(uid) || HasComp<ContainerManagerComponent>(uid) ||
            !TryComp(uid, out TransformComponent? transform) || transform.ChildCount != 0)
        {
            return false;
        }

        xform = transform;
        return true;
    }

    private static bool SameOriginals(IReadOnlyList<EntityUid> expected, EntityUid[] actual)
    {
        if (expected.Count != actual.Length)
            return false;

        foreach (var uid in expected)
        {
            if (Array.IndexOf(actual, uid) < 0)
                return false;
        }
        return true;
    }

    private bool IsLive(EntityUid uid) => !TerminatingOrDeleted(uid) && !EntityManager.IsQueuedForDeletion(uid);

    private static void OnStorageInserted(Entity<PrivateBaitAdmissionPouchComponent> ent, ref EntInsertedIntoContainerMessage args)
    {
        if (args.Container.ID == StorageComponent.ContainerId)
            ent.Comp.Revision++;
    }

    private static void OnStorageRemoved(Entity<PrivateBaitAdmissionPouchComponent> ent, ref EntRemovedFromContainerMessage args)
    {
        if (args.Container.ID == StorageComponent.ContainerId)
            ent.Comp.Revision++;
    }

    private static void OnPouchEquipped(Entity<PrivateBaitAdmissionPouchComponent> ent, ref GotEquippedEvent args)
        => ent.Comp.Revision++;

    private static void OnPouchUnequipped(Entity<PrivateBaitAdmissionPouchComponent> ent, ref GotUnequippedEvent args)
        => ent.Comp.Revision++;
}
