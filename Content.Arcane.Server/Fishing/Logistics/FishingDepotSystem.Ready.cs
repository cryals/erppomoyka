using Content.Arcane.Shared.Fishing.Logistics;
using Content.Shared.Construction.Components;
using Content.Shared.Popups;
using Content.Shared.Verbs;
using Robust.Shared.Containers;
using Robust.Shared.Player;

namespace Content.Arcane.Server.Fishing.Logistics;

public sealed partial class FishingDepotSystem
{
    public const string ReadyContainer = "fishing-depot-ready";

    // Round-local indexes. Do not opt in a map-persisted production depot yet.
    private sealed record ReadyRod(Guid Owner, EntityUid Depot, EntityUid Bench, EntityUid Item,
        Container Bin, ulong Ticket);
    private sealed record ReadyPickup(ReadyRod Claim, EntityUid Actor, EntityUid Site, ICommonSession Session,
        string HandId, BaseContainer Destination, Func<bool>? ViewerCurrent);
    private readonly Dictionary<Guid, ReadyRod> _ready = new();
    private ReadyRod? _readyTransfer;
    private ReadyPickup? _readyPickup;
    private bool _rollingBackReady;
    private bool _checkingReadyPickup;
    private ulong _nextReadyTicket;
    [Dependency] private SharedPopupSystem _readyPopups = default!;

    private void OnReadyRecoveryVerbs(Entity<FishingTackleDepotComponent> depot, ref GetVerbsEvent<InteractionVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || !args.CanComplexInteract)
            return;

        var actor = args.User;
        var origin = depot.Owner;
        if (!TryGetReadyOutput(actor, origin, out var item, out var ticket))
            return;

        args.Verbs.Add(new InteractionVerb
        {
            Text = Loc.GetString("fishing-depot-recover-ready-verb"),
            DoContactInteraction = false,
            Act = () => RecoverReadyByVerb(actor, origin, item, ticket),
        });
    }

    private void RecoverReadyByVerb(EntityUid actor, EntityUid origin, EntityUid item, ulong ticket)
    {
        var result = CollectReady(actor, origin, item, ticket);
        if (result == FishingDepotResult.Success || !CanReach(actor, origin) || GetSession(actor) == null)
            return;

        var message = result == FishingDepotResult.NoFreeHand
            ? "fishing-depot-recover-free-hand"
            : "fishing-depot-recover-try-again";
        _readyPopups.PopupEntity(Loc.GetString(message), origin, actor);
    }

    private bool TryGetReadyBin(EntityUid depot, out Container bin)
    {
        if (Alive(depot) && TryComp<FishingTackleDepotComponent>(depot, out var device) &&
            device.OwnerReadyRecovery && _containers.TryGetContainer(depot, ReadyContainer, out var native) &&
            native is Container container)
        {
            bin = container;
            return true;
        }

        bin = default!;
        return false;
    }

    private bool ReadyItemIsPresent(ReadyRod claim)
        => Alive(claim.Item) && TryGetReadyBin(claim.Depot, out var bin) &&
           ReferenceEquals(bin, claim.Bin) && bin.Contains(claim.Item);

    private bool CanCollectReadyAt(EntityUid actor, EntityUid site, ReadyRod claim)
        => StationRackAllows(claim.Depot, actor) && StationRackAcceptsItem(claim.Depot, claim.Item) &&
           (site == claim.Depot
            ? CanReach(actor, site)
            : site == claim.Bench && CanOperate(actor, site) &&
              ResolveDepot(site, out var depot) == FishingDepotResult.Success && depot == claim.Depot);

    /// <summary>
    /// A disconnected or unpowered original bench may direct its owner back to the original depot,
    /// without exposing any receipt, entity or inventory to other viewers.
    /// </summary>
    private bool HasReadyClaimAtOriginalBench(EntityUid actor, EntityUid site)
        => !_moving && GetSession(actor) is { } session &&
           _ready.TryGetValue(session.UserId.UserId, out var claim) &&
           site == claim.Bench && ReadyItemIsPresent(claim) &&
           StationRackAllows(claim.Depot, actor) && StationRackAcceptsItem(claim.Depot, claim.Item);

    /// <summary>
    /// Returns the current owner's ticket at the original depot or its original live workbench.
    /// </summary>
    public bool TryGetReadyOutput(EntityUid actor, EntityUid site, out EntityUid item, out ulong ticket)
    {
        item = default;
        ticket = 0;
        if (_moving || GetSession(actor) is not { } session || !_ready.TryGetValue(session.UserId.UserId, out var claim) ||
            !CanCollectReadyAt(actor, site, claim) || !ReadyItemIsPresent(claim) ||
            !ReferenceEquals(GetSession(actor), session) || !_ready.TryGetValue(claim.Owner, out var current) ||
            !ReferenceEquals(current, claim))
        {
            return false;
        }

        item = claim.Item;
        ticket = claim.Ticket;
        return true;
    }

    /// <summary>Hands out the exact committed item. A stale ticket never retrieves a subsequent claim.</summary>
    public FishingDepotResult CollectReady(EntityUid actor, EntityUid site, EntityUid expected, ulong ticket,
        Func<bool>? viewerCurrent = null)
    {
        if (_moving || GetSession(actor) is not { } session || !_ready.TryGetValue(session.UserId.UserId, out var claim) ||
            claim.Ticket != ticket || claim.Item != expected)
        {
            return FishingDepotResult.Unavailable;
        }

        _moving = true;
        try
        {
            if (viewerCurrent?.Invoke() == false || !CanCollectReadyAt(actor, site, claim) ||
                !ReferenceEquals(GetSession(actor), session) || !ReadyItemIsPresent(claim))
            {
                return FishingDepotResult.Unavailable;
            }

            // Native CanPickup also checks CanRemove. Capture the precise empty hand/container
            // before granting the round-local removal capability, not a later replacement hand.
            if (!_hands.TryGetEmptyHand(actor, out var handId) ||
                !_containers.TryGetContainer(actor, handId, out var destination))
            {
                return FishingDepotResult.NoFreeHand;
            }

            var pickup = new ReadyPickup(claim, actor, site, session, handId, destination, viewerCurrent);
            _readyPickup = pickup;
            if (!CheckReadyPickup(pickup))
                return FishingDepotResult.Unavailable;
            if (!_hands.TryPickup(actor, expected, handId, animate: false) ||
                !_hands.IsHolding(actor, expected) || !destination.Contains(expected) ||
                !ReferenceEquals(GetSession(actor), session) || claim.Bin.Contains(expected))
            {
                return FishingDepotResult.TransferFailed;
            }

            return FishingDepotResult.Success;
        }
        finally
        {
            _readyPickup = null;
            _checkingReadyPickup = false;
            // Keep the claim on a veto; never reconstruct an item actually lost or moved by another system.
            if (!ReadyItemIsPresent(claim))
                _ready.Remove(claim.Owner);
            _moving = false;
        }
    }

    private bool PickupStillOwnsClaim(ReadyPickup pickup)
        => pickup.Session.UserId.UserId == pickup.Claim.Owner &&
           ReferenceEquals(GetSession(pickup.Actor), pickup.Session) &&
           _ready.TryGetValue(pickup.Claim.Owner, out var current) && ReferenceEquals(current, pickup.Claim) &&
           ReadyItemIsPresent(pickup.Claim);

    private bool ReadyDestinationIsCurrent(ReadyPickup pickup)
        => _hands.TryGetHand(pickup.Actor, pickup.HandId, out _) &&
           CurrentContainer(pickup.Destination) && pickup.Destination.Owner == pickup.Actor &&
           pickup.Destination.ID == pickup.HandId && pickup.Destination.ContainedEntities.Count == 0;

    private bool CheckReadyPickup(ReadyPickup pickup)
    {
        if (_checkingReadyPickup || !ReferenceEquals(_readyPickup, pickup) ||
            pickup.ViewerCurrent?.Invoke() == false || !PickupStillOwnsClaim(pickup) || !ReadyDestinationIsCurrent(pickup))
        {
            return false;
        }

        // Reachability can invoke external callbacks, including closing the active BUI.
        _checkingReadyPickup = true;
        try
        {
            return CanCollectReadyAt(pickup.Actor, pickup.Site, pickup.Claim) &&
                   ReferenceEquals(_readyPickup, pickup) && pickup.ViewerCurrent?.Invoke() != false &&
                   PickupStillOwnsClaim(pickup) && ReadyDestinationIsCurrent(pickup);
        }
        finally
        {
            _checkingReadyPickup = false;
        }
    }

    private void InitializeReadyGraphBoundary()
    {
        SubscribeLocalEvent<ContainerManagerComponent, ContainerIsInsertingAttemptEvent>(OnReadyGraphInsert);
        SubscribeLocalEvent<ContainerManagerComponent, ContainerIsRemovingAttemptEvent>(OnReadyGraphRemove);
    }

    // Like the separate private Bitrunning escrow, seal native descendants even when a
    // receipt is not loaded. A fixed depth bound avoids allocations/cycles on ordinary item moves.
    // This is a separate reserved container ID, NOT an escrow admission or a persisted owner claim.
    private bool InsideReadyGraph(EntityUid owner)
    {
        for (var depth = 0; owner.IsValid() && depth < 64; depth++)
        {
            if (_containers.TryGetContainingContainer(owner, out var parent) && parent.ID == ReadyContainer)
                return true;
            if (!TryComp(owner, out TransformComponent? transform))
                return false;
            owner = transform.ParentUid;
        }
        return owner.IsValid(); // Fail closed on malformed/deep ancestry.
    }

    private void OnReadyGraphInsert(Entity<ContainerManagerComponent> owner, ref ContainerIsInsertingAttemptEvent args)
    {
        // The root Ready handler below authorizes only the ongoing exact Commit. Also seal an
        // orphan reserved bin if its expected depot component is missing. Do not edit mounted
        // parts of a rod while the original is held in Ready, even via direct native slots.
        if (args.Container.ID == ReadyContainer && !HasComp<FishingTackleDepotComponent>(owner.Owner) ||
            InsideReadyGraph(owner.Owner) ||
            _readyPickup is { } pickup && args.EntityUid == pickup.Claim.Item &&
            (!ReferenceEquals(args.Container, pickup.Destination) || !CheckReadyPickup(pickup)))
        {
            args.Cancel();
        }
    }

    private void OnReadyGraphRemove(Entity<ContainerManagerComponent> owner, ref ContainerIsRemovingAttemptEvent args)
    {
        if (args.Container.ID == ReadyContainer && !HasComp<FishingTackleDepotComponent>(owner.Owner) ||
            InsideReadyGraph(owner.Owner))
        {
            args.Cancel();
        }
    }

    private void OnReadyInsertAttempt(Entity<FishingTackleDepotComponent> depot, ref ContainerIsInsertingAttemptEvent args)
    {
        if (args.Container.ID == ReadyContainer &&
            (_readyTransfer is not { } claim || claim.Item != args.EntityUid || claim.Depot != depot.Owner ||
             !ReferenceEquals(claim.Bin, args.Container)))
        {
            args.Cancel();
        }
    }

    private void OnReadyRemoveAttempt(Entity<FishingTackleDepotComponent> depot, ref ContainerIsRemovingAttemptEvent args)
    {
        if (args.Container.ID != ReadyContainer)
            return;

        if (_rollingBackReady && _readyTransfer is { } transfer && transfer.Item == args.EntityUid && transfer.Depot == depot.Owner &&
            ReferenceEquals(transfer.Bin, args.Container))
        {
            return; // Synchronous rollback of the exact unpublished commit.
        }

        // This runs for both native preflight and the actual non-forced removal after
        // BeforeDoPickup callbacks. Force/admin removals intentionally bypass this API.
        if (_readyPickup is not { } pickup || pickup.Claim.Item != args.EntityUid || pickup.Claim.Depot != depot.Owner ||
            !ReferenceEquals(pickup.Claim.Bin, args.Container) || !CheckReadyPickup(pickup))
        {
            args.Cancel();
        }
    }

    private void OnReadyUnanchorAttempt(Entity<FishingTackleDepotComponent> depot, ref UnanchorAttemptEvent args)
    {
        if (TryGetReadyBin(depot.Owner, out var bin) && bin.Count != 0)
            args.Cancel();
        // Native completion of an already-started unanchor does not recheck this event.
        // Production still requires Ready/Stock/Rods empty checks in the actual depot construction graph.
    }
}
