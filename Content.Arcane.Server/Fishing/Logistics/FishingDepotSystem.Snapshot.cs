using Content.Arcane.Shared.Fishing;
using Content.Arcane.Shared.Fishing.Logistics;
using Robust.Shared.Timing;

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

        // The authorized unique rack may be outside the client's PVS. Preserve a literal rename
        // and prototype identity, not server-culture text. Metadata serialization can raise
        // callbacks; revalidate access and the exact link/containers before publishing rows/name.
        var depotMeta = MetaData(depot);
        var depotPrototype = depotMeta.EntityPrototype?.ID;
        var depotLiteralName = (EntityManager.GetComponentState(EntityManager.EventBus, depotMeta, null, GameTick.Zero)
            as MetaDataComponentState)?.Name;
        if (_moving || !CanOperate(actor, bench) || !ReferenceEquals(GetSession(actor), session) ||
            ResolveDepot(bench, out var currentDepot) != FishingDepotResult.Success || currentDepot != depot ||
            !StationRackAllows(depot, actor) || !TryGetStock(depot, out var currentRods, out var currentStock) ||
            !ReferenceEquals(currentRods, rods) || !ReferenceEquals(currentStock, stock))
        {
            return Empty(FishingDepotResult.Unavailable, ready, readyTicket, recoverAtDepot);
        }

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

        // The same server predicate as Commit. This is compatible-part readiness only;
        // actual Commit still rechecks access, draft, output, capacity and every physical transfer.
        var draftComplete = draft != null && Compatible(draft.Proposed, requireComplete: true);
        FishingRigSlot? missingRequiredSlot = null;
        if (draft != null && !draftComplete)
        {
            foreach (var slot in Slots)
            {
                if (slot is (FishingRigSlot.Body or FishingRigSlot.Reel or FishingRigSlot.Line or FishingRigSlot.Terminal) &&
                    draft.Proposed[(int) slot] == null)
                {
                    missingRequiredSlot = slot;
                    break;
                }
            }
            // All common attachments exist. A partially compatible but incomplete plan
            // without a Float genuinely requires one; an already incompatible plan is unknown.
            if (missingRequiredSlot == null && draft.Proposed[(int) FishingRigSlot.Float] == null &&
                Compatible(draft.Proposed, requireComplete: false))
                missingRequiredSlot = FishingRigSlot.Float;
        }

        return new FishingDepotSnapshot(FishingDepotResult.Success, GetNetEntity(depot), InventoryGeneration(depot),
            draft?.Id ?? 0, draft?.Revision ?? 0, GetNetEntity(draft?.Rig), rows.ToArray(), slots, ready, readyTicket, recoverAtDepot,
            depotPrototype, depotLiteralName, draftComplete, missingRequiredSlot,
            draft is null ? null : _rigSystem.MeasureDepotRig(draft.Original, Compatible(draft.Original, requireComplete: true)),
            draft is null ? null : _rigSystem.MeasureDepotRig(draft.Proposed, draftComplete));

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
            FishingDepotRigStats? candidateStats = null;
            if (draft is not null && stage == FishingDepotResult.Success && fit is { } candidateSlot)
            {
                var proposed = (EntityUid?[]) draft.Proposed.Clone();
                proposed[(int) candidateSlot] = row;
                candidateStats = _rigSystem.MeasureDepotRig(proposed, Compatible(proposed, requireComplete: true));
            }
            rows.Add(new FishingDepotEntry(GetNetEntity(row), meta.EntityPrototype?.ID, meta.EntityName,
                kind, count, fit, availability, stage, candidateStats));
        }
    }

    /// <summary>
    /// Redacts a successful snapshot if the final BUI reachability callback changed its link
    /// or displayed rack identity. This boundary must not raise another interaction callback:
    /// the viewer was just checked. No new inventory or action authority is established here.
    /// </summary>
    internal FishingDepotSnapshot RevalidateSnapshotLink(EntityUid actor, EntityUid bench, FishingDepotSnapshot snapshot)
    {
        if (snapshot.Status != FishingDepotResult.Success)
            return snapshot;

        if (_moving || GetSession(actor) == null || ResolveDepot(bench, out var depot) != FishingDepotResult.Success ||
            snapshot.Depot != GetNetEntity(depot) || !StationRackAllows(depot, actor) || !TryGetStock(depot, out _, out _))
        {
            return Empty(FishingDepotResult.Unavailable);
        }

        var metadata = MetaData(depot);
        // Read the public current entity name without re-serializing metadata (another
        // callback). Raw overrides are already in the snapshot; the prototype default
        // checks the effective name here only, not a localized network field.
        if (metadata.EntityPrototype?.ID != snapshot.DepotPrototype ||
            metadata.EntityName != (snapshot.DepotLiteralName ?? metadata.EntityPrototype?.Name ?? string.Empty))
        {
            return Empty(FishingDepotResult.Unavailable);
        }

        return snapshot;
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
