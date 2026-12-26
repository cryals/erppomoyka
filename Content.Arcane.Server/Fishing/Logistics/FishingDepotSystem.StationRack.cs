using Content.Arcane.Shared.Bitrunning.Components;
using Content.Arcane.Shared.Fishing.Logistics;
using Robust.Shared.Containers;

namespace Content.Arcane.Server.Fishing.Logistics;

public sealed partial class FishingDepotSystem
{
    private void InitializeStationRack()
    {
        SubscribeLocalEvent<FishingStationRackComponent, ContainerIsInsertingAttemptEvent>(OnStationRackInsert);
    }

    /// <summary>
    /// The public rack is a station stock device, not a virtual-domain rental or export route.
    /// Existing private test depots and other storage retain their original semantics.
    /// </summary>
    private bool StationRackAllows(EntityUid rack, EntityUid? actor = null)
    {
        if (!HasComp<FishingStationRackComponent>(rack))
            return true;

        if (!TryComp(rack, out TransformComponent? rackTransform) || rackTransform.MapUid is not { } map ||
            HasComp<BitrunningDomainRuntimeComponent>(map))
        {
            return false;
        }

        return actor is not { } user ||
            GetSession(user) != null && !HasComp<BitrunningDomainRuntimeComponent>(user) &&
            TryComp(user, out TransformComponent? userTransform) && userTransform.MapUid == map;
    }

    private bool StationRackAcceptsItem(EntityUid rack, EntityUid item)
    {
        if (!HasComp<FishingStationRackComponent>(rack))
            return true;
        if (!Alive(item) || HasComp<BitrunningDomainRuntimeComponent>(item))
            return false;
        if (!HasComp<ContainerManagerComponent>(item))
            return true;

        // A rig is an actual container graph (including its parts). A marked child must not
        // enter communal station stock just because the outer rig itself is unmarked.
        var pending = new Stack<EntityUid>();
        var seen = new HashSet<EntityUid>();
        pending.Push(item);
        while (pending.TryPop(out var child))
        {
            if (!Alive(child) || !seen.Add(child) || seen.Count > 64 || HasComp<BitrunningDomainRuntimeComponent>(child))
                return false;

            if (!TryComp<ContainerManagerComponent>(child, out var manager))
                continue;
            foreach (var container in _containers.GetAllContainers(child, manager))
            foreach (var nested in container.ContainedEntities)
                pending.Push(nested);
        }

        return true;
    }

    // A linked station bench must apply the same policy as the physical rack. An item
    // can acquire provenance or become domain-marked after its original insertion.
    private bool StationRackAllowsDraft(Draft draft)
    {
        if (!HasComp<FishingStationRackComponent>(draft.Depot))
            return true;
        if (!StationRackAllows(draft.Depot, draft.Actor) || !StationRackAcceptsItem(draft.Depot, draft.Rig))
            return false;

        foreach (var original in draft.Original)
        {
            if (original is { } item && !StationRackAcceptsItem(draft.Depot, item))
                return false;
        }
        foreach (var proposal in draft.Proposed)
        {
            if (proposal is { } item && !StationRackAcceptsItem(draft.Depot, item))
                return false;
        }

        return true;
    }

    private bool StationRackAllowsRestore(BaseContainer target, EntityUid item)
        => target.ID is not (RodsContainer or StockContainer) ||
           StationRackAllows(target.Owner) && StationRackAcceptsItem(target.Owner, item);

    private void OnStationRackInsert(Entity<FishingStationRackComponent> rack, ref ContainerIsInsertingAttemptEvent args)
    {
        if (args.Container.ID is RodsContainer or StockContainer &&
            (!StationRackAllows(rack.Owner) || !StationRackAcceptsItem(rack.Owner, args.EntityUid)))
        {
            args.Cancel();
        }
    }
}
