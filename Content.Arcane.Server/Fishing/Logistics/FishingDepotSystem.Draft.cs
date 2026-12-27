using System.Linq;
using Content.Arcane.Shared.Fishing;
using Content.Arcane.Shared.Fishing.Logistics;
using Robust.Shared.Containers;
using Robust.Shared.Player;

namespace Content.Arcane.Server.Fishing.Logistics;

public sealed partial class FishingDepotSystem
{
    [Dependency] private FishingRigSystem _rigSystem = default!;

    private static readonly FishingRigSlot[] Slots = Enum.GetValues<FishingRigSlot>();

    private sealed class Draft(EntityUid actor, EntityUid bench, EntityUid depot, EntityUid rig, ulong id,
        ICommonSession session, EntityUid?[] original)
    {
        public readonly EntityUid Actor = actor;
        public readonly EntityUid Bench = bench;
        public readonly EntityUid Depot = depot;
        public readonly EntityUid Rig = rig;
        public readonly ulong Id = id;
        public readonly ICommonSession Session = session;
        public readonly EntityUid?[] Original = original;
        public readonly EntityUid?[] Proposed = (EntityUid?[]) original.Clone();
        public uint Revision;
    }

    private readonly Dictionary<EntityUid, Draft> _drafts = [];
    private readonly Dictionary<EntityUid, ulong> _reservations = [];

    /// <summary>Trusted UI adapter resolves actor from its UI session; Begin never moves an item.</summary>
    public FishingDepotResult Begin(EntityUid actor, EntityUid bench, EntityUid rod, ulong inventoryGeneration)
    {
        if (_moving || !CanOperate(actor, bench) || GetSession(actor) is not { } session)
            return FishingDepotResult.Unavailable;

        var link = ResolveDepot(bench, out var depot);
        if (link != FishingDepotResult.Success)
            return link;
        if (!StationRackAllows(depot, actor))
            return FishingDepotResult.Unavailable;

        if (inventoryGeneration == 0 || inventoryGeneration != InventoryGeneration(depot) ||
            !TryGetStock(depot, out var rods, out _) ||
            !rods.Contains(rod) || Classify(rod) != FishingDepotKind.Rod || !StationRackAcceptsItem(depot, rod))
        {
            return FishingDepotResult.Stale;
        }

        if (_drafts.ContainsKey(actor) || _reservations.ContainsKey(rod))
            return FishingDepotResult.Reserved;

        var original = new EntityUid?[Slots.Length];
        foreach (var slot in Slots)
        {
            if (!TryGetRigSlot(rod, slot, out var container))
                return FishingDepotResult.InvalidItem;

            original[(int) slot] = container.ContainedEntity;
        }

        var draft = new Draft(actor, bench, depot, rod, ++_nextDraft, session, original);
        _drafts.Add(actor, draft);
        _reservations.Add(rod, draft.Id);
        TouchInventory(draft.Depot);
        return FishingDepotResult.Success;
    }

    /// <summary>Stage a loose item from the linked stock, or clear this slot. No matter is moved or consumed.</summary>
    public FishingDepotResult Stage(EntityUid actor, EntityUid bench, ulong id, uint revision,
        FishingRigSlot slot, EntityUid? item)
    {
        if (!TryGetDraft(actor, bench, id, revision, out var draft, out _, out var stock))
            return FishingDepotResult.Stale;

        if (!Enum.IsDefined(slot))
            return FishingDepotResult.InvalidItem;

        var result = CanStage(draft, stock, slot, item);
        if (result != FishingDepotResult.Success)
            return result;

        var index = (int) slot;
        if (draft.Proposed[index] is { } before && before != draft.Original[index])
            _reservations.Remove(before);
        draft.Proposed[index] = item;
        if (item is { } candidate && item != draft.Original[index])
            _reservations[candidate] = id;

        draft.Revision++;
        TouchInventory(draft.Depot);
        return FishingDepotResult.Success;
    }

    /// <summary>Cancel a versioned plan without moving any original or staged items.</summary>
    public FishingDepotResult Cancel(EntityUid actor, EntityUid bench, ulong id, uint revision)
    {
        if (_moving || !_drafts.TryGetValue(actor, out var draft) || draft.Bench != bench ||
            draft.Id != id || draft.Revision != revision || !ReferenceEquals(draft.Session, GetSession(actor)))
        {
            return FishingDepotResult.Stale;
        }

        CloseDraft(draft);
        return FishingDepotResult.Success;
    }

    /// <summary>Wire this to authorised BUI close as well as actor detach.</summary>
    public void OnUiClosed(EntityUid actor, EntityUid bench)
    {
        if (_drafts.TryGetValue(actor, out var draft) && draft.Bench == bench)
            CloseDraft(draft);
    }

    private FishingDepotResult CanStage(Draft draft, BaseContainer stock, FishingRigSlot slot, EntityUid? item)
    {
        var index = (int) slot;
        if (item is { } candidate && (!Alive(candidate) || !StationRackAcceptsItem(draft.Depot, candidate) ||
            candidate != draft.Original[index] && !stock.Contains(candidate)))
        {
            return FishingDepotResult.InvalidItem;
        }

        if (item is { } requested && _reservations.TryGetValue(requested, out var reserved) && reserved != draft.Id)
            return FishingDepotResult.Reserved;

        var plan = (EntityUid?[]) draft.Proposed.Clone();
        plan[index] = item;
        return Compatible(plan, requireComplete: false) ? FishingDepotResult.Success : FishingDepotResult.Incompatible;
    }

    private bool Compatible(EntityUid?[] plan, bool requireComplete)
    {
        var items = plan.OfType<EntityUid>().ToArray();
        if (items.Distinct().Count() != items.Length)
            return false;

        if (plan[(int) FishingRigSlot.Body] is not { } blank)
            return !requireComplete && items.Length == 0;
        if (!Alive(blank) || !TryComp<FishingRodBodyComponent>(blank, out var body) || body.Grade < 1)
            return false;

        foreach (var technique in body.Techniques)
        {
            if (requireComplete &&
                (plan[(int) FishingRigSlot.Reel] is null || plan[(int) FishingRigSlot.Line] is null ||
                 plan[(int) FishingRigSlot.Terminal] is null ||
                 technique == FishingTechnique.Float && plan[(int) FishingRigSlot.Float] is null))
            {
                continue;
            }

            var valid = true;
            foreach (var slot in Slots)
            {
                if (slot == FishingRigSlot.Body || plan[(int) slot] is not { } uid)
                    continue;

                if (!Alive(uid) || !TryComp<FishingTackleComponent>(uid, out var part) ||
                    part.Slot != slot || part.MinimumBodyGrade < 1 || part.MinimumBodyGrade > body.Grade ||
                    !_rigSystem.SupportsPartTechnique(uid, part, technique,
                        blank, plan[(int) FishingRigSlot.Reel]))
                {
                    valid = false;
                    break;
                }
            }

            if (valid)
                return true;
        }

        return false;
    }

    private bool TryGetDraft(EntityUid actor, EntityUid bench, ulong id, uint revision,
        out Draft draft, out BaseContainer rods, out BaseContainer stock)
    {
        draft = default!;
        rods = stock = default!;
        if (_moving || !_drafts.TryGetValue(actor, out var current) || current.Bench != bench ||
            current.Id != id || current.Revision != revision || !ReferenceEquals(GetSession(actor), current.Session))
        {
            return false;
        }

        if (!CanOperate(actor, bench) || ResolveDepot(bench, out var depot) != FishingDepotResult.Success ||
            current.Depot != depot || !TryGetStock(depot, out rods, out stock) || !Unchanged(current, rods, stock))
        {
            CloseDraft(current);
            return false;
        }

        draft = current;
        return true;
    }

    private bool Unchanged(Draft draft, BaseContainer rods, BaseContainer stock)
    {
        if (!StationRackAllowsDraft(draft) || !Alive(draft.Rig) || BusyRod(draft.Rig) || !rods.Contains(draft.Rig) ||
            !_reservations.TryGetValue(draft.Rig, out var rodLease) || rodLease != draft.Id)
        {
            return false;
        }

        foreach (var slot in Slots)
        {
            var index = (int) slot;
            if (!TryGetRigSlot(draft.Rig, slot, out var native) || native.ContainedEntity != draft.Original[index] ||
                native.ContainedEntity is { } original && !Alive(original))
            {
                return false;
            }

            if (draft.Proposed[index] is { } staged && staged != draft.Original[index] &&
                (!Alive(staged) || !stock.Contains(staged) ||
                 !_reservations.TryGetValue(staged, out var partLease) || partLease != draft.Id))
            {
                return false;
            }
        }

        return true;
    }

    private void CloseDraft(Draft draft)
    {
        // Releasing an old draft must not clear a newer reservation on this actor.
        if (!_drafts.TryGetValue(draft.Actor, out var current) || current != draft)
            return;

        _drafts.Remove(draft.Actor);
        Release(draft.Rig);
        for (var index = 0; index < draft.Proposed.Length; index++)
        {
            if (draft.Proposed[index] is { } part && part != draft.Original[index])
                Release(part);
        }

        TouchInventory(draft.Depot);

        void Release(EntityUid item)
        {
            if (!_reservations.TryGetValue(item, out var owner) || owner != draft.Id)
                return;

            _reservations.Remove(item);
            // External movement can leave a leased item temporarily visible in another depot.
            if (_containers.TryGetContainingContainer(item, out var container) && container.Owner != draft.Depot &&
                container.ID is RodsContainer or StockContainer)
            {
                TouchInventory(container.Owner);
            }
        }
    }

    private bool TryGetRigSlot(EntityUid rig, FishingRigSlot slot, out ContainerSlot target)
    {
        target = default!;
        var id = slot switch
        {
            FishingRigSlot.Body => "fishing-body",
            FishingRigSlot.Reel => "fishing-reel",
            FishingRigSlot.Line => "fishing-line",
            FishingRigSlot.Terminal => "fishing-terminal",
            FishingRigSlot.Float => "fishing-float",
            FishingRigSlot.Accessory => "fishing-accessory",
            _ => null,
        };
        if (id == null || !Alive(rig) || !_containers.TryGetContainer(rig, id, out var native) ||
            native is not ContainerSlot container)
        {
            return false;
        }

        target = container;
        return true;
    }
}
