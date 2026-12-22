using Content.Arcane.Shared.Fishing;
using Content.Shared.Item;
using Content.Shared.Stacks;
using Content.Shared.Tag;
using Robust.Shared.Containers;

namespace Content.Arcane.Server.Fishing;

/// <summary>
/// Validates bait on explicitly marked rigs, and observes native container
/// changes without moving, consuming or spawning items.
/// </summary>
public sealed partial class FishingBaitSlotSystem : EntitySystem
{
    internal const string BaitContainerId = "fishing-bait";
    private const string TerminalContainerId = "fishing-terminal";
    private static readonly ProtoId<TagPrototype> BaitTag = "ArcaneFishingBaitPortion";

    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private TagSystem _tags = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<FishingBaitSlotComponent, ContainerIsInsertingAttemptEvent>(OnInsertAttempt);
        SubscribeLocalEvent<FishingBaitSlotComponent, EntInsertedIntoContainerMessage>(OnInserted);
        SubscribeLocalEvent<FishingBaitSlotComponent, EntRemovedFromContainerMessage>(OnRemoved);
    }

    /// <summary>
    /// Reads the actual containers and their current occupants, including an empty bait slot.
    /// </summary>
    internal bool TryReadSlotState(EntityUid rig, out FishingBaitSlotState state)
    {
        state = default;
        if (!IsLive(rig) || !TryComp<FishingBaitSlotComponent>(rig, out var scope) ||
            !HasComp<FishingRigComponent>(rig) ||
            !_containers.TryGetContainer(rig, BaitContainerId, out var bait) || bait is not ContainerSlot baitSlot ||
            !_containers.TryGetContainer(rig, TerminalContainerId, out var terminal) ||
            terminal is not ContainerSlot terminalSlot)
        {
            return false;
        }

        state = new FishingBaitSlotState(rig, scope, baitSlot, terminalSlot, baitSlot.ContainedEntity,
            terminalSlot.ContainedEntity, scope.BaitGeneration, scope.TerminalGeneration);
        return true;
    }

    /// <summary>
    /// Snapshots one valid physical bait portion and the actual mounted pilot hook.
    /// </summary>
    internal bool TryCaptureUsable(EntityUid rig, out FishingBaitSlotState state)
    {
        if (TryReadSlotState(rig, out state) && state.Bait is { } bait && IsApprovedPortion(bait) &&
            state.Terminal is { } hook && IsPilotHook(hook))
        {
            return true;
        }

        state = default;
        return false;
    }

    /// <summary>
    /// Rejects replacement of a slot, marker, occupant or either mount generation.
    /// </summary>
    internal bool MatchesUsable(in FishingBaitSlotState expected)
        => TryCaptureUsable(expected.Rig, out var current) && current == expected;

    private void OnInsertAttempt(Entity<FishingBaitSlotComponent> rig, ref ContainerIsInsertingAttemptEvent args)
    {
        if (args.Container.ID != BaitContainerId)
            return;

        if (!TryReadSlotState(rig.Owner, out var state) ||
            !ReferenceEquals(state.BaitSlot, args.Container) || !IsApprovedPortion(args.EntityUid))
        {
            args.Cancel();
        }
    }

    private void OnInserted(Entity<FishingBaitSlotComponent> rig, ref EntInsertedIntoContainerMessage args)
        => AdvanceGeneration(rig, args.Container);

    private void OnRemoved(Entity<FishingBaitSlotComponent> rig, ref EntRemovedFromContainerMessage args)
        => AdvanceGeneration(rig, args.Container);

    private static void AdvanceGeneration(Entity<FishingBaitSlotComponent> rig, BaseContainer container)
    {
        if (container.Owner != rig.Owner)
            return;

        switch (container.ID)
        {
            case BaitContainerId:
                rig.Comp.BaitGeneration = unchecked(rig.Comp.BaitGeneration + 1);
                break;
            case TerminalContainerId:
                rig.Comp.TerminalGeneration = unchecked(rig.Comp.TerminalGeneration + 1);
                break;
        }
    }

    private bool IsLive(EntityUid uid)
        => !TerminatingOrDeleted(uid) && !EntityManager.IsQueuedForDeletion(uid);

    private bool IsApprovedPortion(EntityUid uid)
        => IsLive(uid) &&
           MetaData(uid).EntityPrototype?.ID is ("ArcaneFishingBaitBread" or "ArcaneFishingBaitDough") &&
           HasComp<ItemComponent>(uid) && !HasComp<StackComponent>(uid) &&
           !HasComp<ContainerManagerComponent>(uid) &&
           Transform(uid).ChildCount == 0 &&
           _tags.HasTag(uid, BaitTag);

    private bool IsPilotHook(EntityUid uid)
        => IsLive(uid) &&
           MetaData(uid).EntityPrototype?.ID == "ArcaneFishingTackleHookBarbed" &&
           TryComp<FishingTackleComponent>(uid, out var tackle) && tackle.Slot == FishingRigSlot.Terminal;
}

/// <summary>
/// Server-local slot identity, occupancy and revision. Not saved or networked.
/// </summary>
internal readonly record struct FishingBaitSlotState(
    EntityUid Rig,
    FishingBaitSlotComponent OptIn,
    ContainerSlot BaitSlot,
    ContainerSlot TerminalSlot,
    EntityUid? Bait,
    EntityUid? Terminal,
    ulong BaitGeneration,
    ulong TerminalGeneration);
