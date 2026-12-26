using Content.Arcane.Shared.Fishing;
using Content.Arcane.Shared.Fishing.Logistics;

namespace Content.Arcane.Server.Fishing.Logistics;

public sealed partial class FishingDepotSystem
{
    /// <summary>Authoritative view; nothing in this snapshot authorizes a subsequent operation.</summary>
    public FishingDepotSnapshot GetSnapshot(EntityUid actor, EntityUid bench)
    {
        if (_moving || !CanReach(actor, bench) || GetSession(actor) is not { } session ||
            !TryComp<FishingDepotBenchComponent>(bench, out var component))
        {
            return Empty(FishingDepotResult.Unavailable);
        }

        NetEntity? ready = null;
        if (component.OutputOwner == session.UserId.UserId && TryGetOutput(bench, out var bin) &&
            bin.ContainedEntity is { } item && component.OutputItem == item && Alive(item))
        {
            ready = GetNetEntity(item);
        }

        var readyTicket = 0UL;
        var recoverAtDepot = false;
        if (TryGetReadyOutput(actor, bench, out var claimItem, out var ticket))
        {
            ready = GetNetEntity(claimItem);
            readyTicket = ticket;
        }
        else
        {
            recoverAtDepot = HasReadyClaimAtOriginalBench(actor, bench);
        }

        if (!CanOperate(actor, bench))
            return Empty(FishingDepotResult.Unavailable, ready, readyTicket, recoverAtDepot);

        var link = ResolveDepot(bench, out var depot);
        if (link != FishingDepotResult.Success || !StationRackAllows(depot, actor) || !TryGetStock(depot, out var rods, out var stock))
            return Empty(link == FishingDepotResult.Success ? FishingDepotResult.Unavailable : link, ready, readyTicket, recoverAtDepot);

        _drafts.TryGetValue(actor, out var draft);
        if (draft is not null && (draft.Bench != bench || draft.Depot != depot ||
            !ReferenceEquals(draft.Session, session) || !Unchanged(draft, rods, stock)))
        {
            draft = null;
        }

        var rows = new List<FishingDepotEntry>();
        foreach (var itemUid in rods.ContainedEntities)
            AddRow(itemUid);
        foreach (var itemUid in stock.ContainedEntities)
            AddRow(itemUid);

        var slots = draft is null ? [] : new FishingDepotSlotPreview[Slots.Length];
        if (draft is not null)
        {
            foreach (var slot in Slots)
            {
                slots[(int) slot] = new FishingDepotSlotPreview(slot,
                    Preview(draft.Original[(int) slot]), Preview(draft.Proposed[(int) slot]));
            }
        }

        return new FishingDepotSnapshot(FishingDepotResult.Success, GetNetEntity(depot), InventoryGeneration(depot),
            draft?.Id ?? 0, draft?.Revision ?? 0, GetNetEntity(draft?.Rig), rows.ToArray(), slots, ready, readyTicket, recoverAtDepot);

        void AddRow(EntityUid row)
        {
            if (Classify(row) is not { } kind || !StationRackAcceptsItem(depot, row))
                return;

            var meta = MetaData(row);
            var count = Count(row);
            if (count < 1)
                return;

            var availability = !_reservations.TryGetValue(row, out var reservation)
                ? FishingDepotAvailability.Free
                : reservation == draft?.Id ? FishingDepotAvailability.OwnDraft : FishingDepotAvailability.ReservedElsewhere;

            FishingRigSlot? fit = HasComp<FishingRodBodyComponent>(row)
                ? FishingRigSlot.Body
                : TryComp<FishingTackleComponent>(row, out var tackle) ? tackle.Slot : null;
            var stage = draft is not null && fit is { } fitSlot && Enum.IsDefined(fitSlot)
                ? CanStage(draft, stock, fitSlot, row)
                : FishingDepotResult.Unavailable;
            rows.Add(new FishingDepotEntry(GetNetEntity(row), meta.EntityPrototype?.ID, meta.EntityName,
                kind, count, fit, availability, stage));
        }
    }

    private FishingDepotPartPreview? Preview(EntityUid? uid)
    {
        if (uid is not { } item || !Alive(item))
            return null;

        var meta = MetaData(item);
        return new FishingDepotPartPreview(GetNetEntity(item), meta.EntityPrototype?.ID, meta.EntityName);
    }

    private FishingDepotSnapshot Empty(FishingDepotResult status, NetEntity? ready = null, ulong readyTicket = 0,
        bool recoverAtDepot = false)
        => new(status, null, 0, 0, 0, null, [], [], ready, readyTicket, recoverAtDepot);
}
