using Content.Arcane.Shared.Fishing;
using Content.Goobstation.Shared.Fishing.Components;
using Content.Shared.ActionBlocker;
using Content.Shared.Hands.EntitySystems;
using Robust.Shared.Containers;

namespace Content.Arcane.Server.Fishing;

/// <summary>
/// Validates and edits modular rigs. The loaded parts are real entities in native containers.
/// </summary>
public sealed partial class FishingRigSystem : EntitySystem
{
    private static readonly FishingRigSlot[] Slots = Enum.GetValues<FishingRigSlot>();

    [Dependency] private ActionBlockerSystem _actions = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private readonly HashSet<EntityUid> _editing = [];

    public override void Initialize()
    {
        base.Initialize();
        InitializeFloatExamine();
    }

    /// <summary>
    /// Returns the actual stored entity, never a proxy or a newly spawned part.
    /// </summary>
    public EntityUid? GetInstalledPart(EntityUid rig, FishingRigSlot slot)
        => TryGetSlot(rig, slot, out var container) ? container?.ContainedEntity : null;

    /// <summary>
    /// Checks the resulting configuration, after replacing the current occupant of this slot.
    /// This does not grant permission to move either item.
    /// </summary>
    public bool CanFit(EntityUid rig, FishingRigSlot slot, EntityUid candidate)
    {
        if (rig == candidate || TerminatingOrDeleted(candidate) || !TryGetSlot(rig, slot, out _))
            return false;

        if (slot != FishingRigSlot.Body &&
            (!TryComp<FishingTackleComponent>(candidate, out var part) || part.Slot != slot))
        {
            return false;
        }

        var bodyId = slot == FishingRigSlot.Body ? candidate : GetInstalledPart(rig, FishingRigSlot.Body);
        if (!TryComp<FishingRodBodyComponent>(bodyId, out var body) || body.Grade < 1)
            return false;

        // Pairwise compatibility against a multi-technique body is insufficient.
        // The entire resulting rig must have at least one technique in common.
        // Positive grade is metadata, not a physical mounting standard. Research
        // governs acquiring parts; the rated blank/line still limit transmitted load.
        foreach (var technique in body.Techniques)
        {
            if (SupportsParts(rig, slot, candidate, bodyId, body.Grade, technique))
                return true;
        }

        return false;
    }

    /// <summary>
    /// Installs a held part into a held rig and rejects stale edits.
    /// The caller must pass the occupant it observed, or null for an observed empty slot.
    /// </summary>
    /// <remarks>
    /// On failure after detaching the previous part, a native rule may reject restoring it.
    /// In that case it is returned rather than forced into the slot; callers must refresh their view.
    /// </remarks>
    public bool TryInstall(EntityUid actor, EntityUid rig, FishingRigSlot slot, EntityUid candidate,
        EntityUid? expectedPrevious)
    {
        if (!_editing.Add(rig))
            return false;

        try
        {
            if (!CanEdit(actor, rig) || !_hands.CanDrop(actor, candidate) ||
                !CanFit(rig, slot, candidate) ||
                !TryGetSlot(rig, slot, out var container) || container is null ||
                container.ContainedEntity != expectedPrevious ||
                !_containers.CanInsert(candidate, container, assumeEmpty: expectedPrevious != null) ||
                expectedPrevious is { } previous && !_containers.CanRemove(previous, container))
            {
                return false;
            }

            if (!_hands.TryDrop(actor, candidate, doDropInteraction: false, playSound: false))
                return false;

            // Dropping the replacement dispatches hand events before returning.
            if (!CanCommit(actor, rig, slot, candidate, container, expectedPrevious))
            {
                ReturnLoosePart(actor, candidate);
                return false;
            }

            if (expectedPrevious is { } old &&
                !_containers.Remove(old, container, destination: _transform.GetMoverCoordinates(actor)))
            {
                ReturnLoosePart(actor, candidate);
                return false;
            }

            // Native removal dispatches events synchronously too. Revalidate before changing ownership.
            if (!CanCommit(actor, rig, slot, candidate, container, expected: null) ||
                !_containers.Insert(candidate, container))
            {
                if (expectedPrevious is { } removed)
                    RestoreOrReturn(actor, rig, slot, removed, container);

                ReturnLoosePart(actor, candidate);
                return false;
            }

            if (expectedPrevious is { } replaced)
                ReturnLoosePart(actor, replaced);

            return true;
        }
        finally
        {
            _editing.Remove(rig);
        }
    }

    /// <summary>
    /// Detaches and returns the specified part. A body can be removed only from an otherwise empty rig.
    /// </summary>
    public bool TryRemove(EntityUid actor, EntityUid rig, FishingRigSlot slot, EntityUid expectedPart)
    {
        if (!_editing.Add(rig))
            return false;

        try
        {
            if (!CanEdit(actor, rig) || !TryGetSlot(rig, slot, out var container) || container is null ||
                container.ContainedEntity != expectedPart || TerminatingOrDeleted(expectedPart) ||
                (slot == FishingRigSlot.Body && HasTackle(rig)) ||
                !_containers.Remove(expectedPart, container, destination: _transform.GetMoverCoordinates(actor)))
            {
                return false;
            }

            ReturnLoosePart(actor, expectedPart);
            return true;
        }
        finally
        {
            _editing.Remove(rig);
        }
    }

    private bool SupportsParts(EntityUid rig, FishingRigSlot changedSlot, EntityUid candidate, EntityUid? body,
        int bodyGrade, FishingTechnique technique)
    {
        if (bodyGrade < 1)
            return false;
        var reel = changedSlot == FishingRigSlot.Reel ? candidate : GetInstalledPart(rig, FishingRigSlot.Reel);
        foreach (var slot in Slots)
        {
            if (slot == FishingRigSlot.Body)
                continue;

            var installed = slot == changedSlot ? candidate : GetInstalledPart(rig, slot);
            if (installed is null)
                continue;

            if (!TryComp<FishingTackleComponent>(installed, out var part) || part.Slot != slot ||
                part.MinimumBodyGrade < 1 ||
                !SupportsPartTechnique(installed.Value, part, technique, body, reel))
            {
                return false;
            }
        }

        return true;
    }

    // A single, explicitly limited SS14 adaptation. The pinned Wiki lists the
    // Callisto XS 1000 as a float-capable reel and braid 0.12/100 m, but does not
    // document this exact complete float setup. Do not mark braid globally Float.
    // Shared by native direct edits, the depot draft and authoritative cast capture.
    internal bool SupportsPartTechnique(EntityUid item, FishingTackleComponent part, FishingTechnique technique,
        EntityUid? body = null, EntityUid? reel = null)
    {
        if (technique != FishingTechnique.Float || part.Slot != FishingRigSlot.Line ||
            !HasPrototype(item, "ArcaneFishingTackleLineBraid"))
            return part.Techniques.Contains(technique);

        return body is { } blank && reel is { } spinning &&
               !TerminatingOrDeleted(blank) && !EntityManager.IsQueuedForDeletion(blank) &&
               !TerminatingOrDeleted(spinning) && !EntityManager.IsQueuedForDeletion(spinning) &&
               !TerminatingOrDeleted(item) && !EntityManager.IsQueuedForDeletion(item) &&
               FishingGearWikiRatings.IsAdaptedFloatBraidPair(MetaData(blank).EntityPrototype?.ID,
                   MetaData(spinning).EntityPrototype?.ID, MetaData(item).EntityPrototype?.ID) &&
               TryComp<FishingTackleComponent>(spinning, out var reelPart) &&
               reelPart.Slot == FishingRigSlot.Reel && reelPart.WikiReelModel == FishingWikiReelModel.CallistoXs1000;
    }

    private bool HasTackle(EntityUid rig)
    {
        foreach (var slot in Slots)
        {
            if (slot != FishingRigSlot.Body && GetInstalledPart(rig, slot) != null)
                return true;
        }

        return false;
    }

    private bool CanEdit(EntityUid actor, EntityUid rig)
        => !TerminatingOrDeleted(actor) &&
           !TerminatingOrDeleted(rig) &&
           !EntityManager.System<PrivateEmeraldE3LeaseSystem>().IsE3Evidence(rig) &&
           (!TryComp<FishingRodComponent>(rig, out var rod) || rod.FishingLure is null) &&
           _hands.IsHolding(actor, rig) &&
           _actions.CanInteract(actor, rig);

    private bool TryGetSlot(EntityUid rig, FishingRigSlot slot, out ContainerSlot? container)
    {
        container = null;
        if (TerminatingOrDeleted(rig) || !HasComp<FishingRigComponent>(rig))
            return false;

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

        if (id == null || !_containers.TryGetContainer(rig, id, out var nativeSlot))
            return false;

        container = nativeSlot as ContainerSlot;
        return container != null;
    }

    private bool CanCommit(EntityUid actor, EntityUid rig, FishingRigSlot slot, EntityUid candidate,
        ContainerSlot container, EntityUid? expected)
        => CanEdit(actor, rig) &&
           IsCurrentSlot(rig, slot, container, expected) &&
           CanFit(rig, slot, candidate) &&
           IsLoose(candidate);

    private bool IsCurrentSlot(EntityUid rig, FishingRigSlot slot, ContainerSlot container, EntityUid? expected)
        => TryGetSlot(rig, slot, out var current) && current == container && container.ContainedEntity == expected;

    private void RestoreOrReturn(EntityUid actor, EntityUid rig, FishingRigSlot slot, EntityUid previous,
        ContainerSlot container)
    {
        if (IsLoose(previous) &&
            (!IsCurrentSlot(rig, slot, container, expected: null) || !_containers.Insert(previous, container)))
        {
            ReturnLoosePart(actor, previous);
        }
    }

    private bool IsLoose(EntityUid part)
        => !TerminatingOrDeleted(part) && !_containers.TryGetContainingContainer(part, out _);

    private void ReturnLoosePart(EntityUid actor, EntityUid part)
    {
        // A callback may already have handed this entity to someone else. Never take it back by force.
        if (IsLoose(part))
            _hands.PickupOrDrop(actor, part);
    }
}
