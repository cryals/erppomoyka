using Content.Arcane.Shared.Fishing;
using Content.Goobstation.Shared.Fishing.Components;
using Content.Shared.ActionBlocker;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Verbs;
using Content.Shared.Item;
using Content.Shared.Stacks;
using Content.Shared.Tag;
using Robust.Shared.Audio.Components;
using Robust.Shared.Spawners;
using Robust.Shared.Containers;

namespace Content.Arcane.Server.Fishing;

/// <summary>
/// Validates bait on explicitly marked rigs and observes native container revisions.
/// Only original fitted Lone Star loaners expose the native hand load/unload verbs.
/// </summary>
public sealed partial class FishingBaitSlotSystem : EntitySystem
{
    internal const string BaitContainerId = "fishing-bait";
    private const string TerminalContainerId = "fishing-terminal";
    private static readonly ProtoId<TagPrototype> BaitTag = "ArcaneFishingBaitPortion";

    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private TagSystem _tags = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private ActionBlockerSystem _actions = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private FishingLoanerBaitIssueSystem _issuer = default!;
    [Dependency] private LoneStarLoanerAuthoritySystem _loanerAuthority = default!;
    [Dependency] private PrivateEmeraldE3LeaseSystem _e3 = default!;
    private readonly HashSet<EntityUid> _fittedEdits = [];
    private readonly Dictionary<EntityUid, (EntityUid Actor, EntityUid Bait)> _fittedInsert = [];

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<FishingBaitSlotComponent, ContainerIsInsertingAttemptEvent>(OnInsertAttempt);
        SubscribeLocalEvent<FishingBaitSlotComponent, EntInsertedIntoContainerMessage>(OnInserted);
        SubscribeLocalEvent<FishingBaitSlotComponent, EntRemovedFromContainerMessage>(OnRemoved);
        SubscribeLocalEvent<FishingBaitSlotComponent, GetVerbsEvent<InteractionVerb>>(OnFittedVerbs);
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
        if (TryReadSlotState(rig, out state) && state.Bait is { } bait && IsApprovedForRig(rig, bait) &&
            state.Terminal is { } hook && (_e3.IsE3Evidence(rig) ? _e3.IsE3OriginalHook(rig, hook) : IsPilotHook(hook)))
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
            !ReferenceEquals(state.BaitSlot, args.Container) || !IsApprovedForRig(rig.Owner, args.EntityUid) ||
            IsFitted(rig.Owner) && (!_fittedInsert.TryGetValue(rig.Owner, out var edit) ||
                edit.Bait != args.EntityUid || !CanEditFitted(edit.Actor, rig.Owner) || !IsLooseInRun(args.EntityUid, rig.Owner)))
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

    internal bool TryEnableFittedLoaner(EntityUid rig, out FishingBaitSlotComponent marker)
    {
        marker = default!;
        if (!IsLive(rig) || !IsFitted(rig) || HasComp<FishingBaitSlotComponent>(rig) ||
            !HasComp<FishingRigComponent>(rig) ||
            !_containers.TryGetContainer(rig, BaitContainerId, out var native) ||
            native is not ContainerSlot slot || slot.ContainedEntity != null)
            return false;

        marker = EnsureComp<FishingBaitSlotComponent>(rig);
        return TryReadSlotState(rig, out var state) && state.Bait == null &&
               state.Terminal is { } hook && IsPilotHook(hook);
    }

    private bool IsFitted(EntityUid rig)
        => IsLive(rig) && MetaData(rig).EntityPrototype?.ID == LoneStarLoanerRuntimeComponent.FittedPrototype;

    private bool IsApprovedForRig(EntityUid rig, EntityUid bait)
        => _e3.IsE3Evidence(rig) || _e3.IsE3Evidence(bait)
            ? _e3.IsE3OriginalPortion(rig, bait)
            : IsApprovedPortion(bait) && (!IsFitted(rig) || _issuer.IsIssuedForRig(bait, rig));

    internal bool TryEnableE3Original(EntityUid rig, out FishingBaitSlotState state)
    {
        state = default;
        if (!IsLive(rig) || !HasComp<PrivateEmeraldE3StockComponent>(rig) || HasComp<FishingBaitSlotComponent>(rig) ||
            !HasComp<FishingRigComponent>(rig) || !_containers.TryGetContainer(rig, BaitContainerId, out var native) ||
            native is not ContainerSlot slot || slot.ContainedEntity != null ||
            !_containers.TryGetContainer(rig, TerminalContainerId, out var terminal) || terminal is not ContainerSlot terminalSlot ||
            terminalSlot.ContainedEntity is not { } hook || !_e3.IsE3OriginalHook(rig, hook)) return false;
        EnsureComp<FishingBaitSlotComponent>(rig);
        return TryReadSlotState(rig, out state) && state.Bait == null && state.Terminal == hook &&
               ReferenceEquals(state.BaitSlot, slot) && ReferenceEquals(state.TerminalSlot, terminalSlot);
    }

    private bool CanEditFitted(EntityUid actor, EntityUid rig)
        => FittedStillHeld(actor, rig) && _actions.CanInteract(actor, rig) && FittedStillHeld(actor, rig);

    private bool FittedStillHeld(EntityUid actor, EntityUid rig)
        => IsLive(actor) && IsFitted(rig) && _loanerAuthority.CanUse(actor, rig) &&
           _hands.IsHolding(actor, rig) &&
           TryComp<FishingRodComponent>(rig, out var rod) && rod.FishingLure == null &&
           !HasComp<ActiveFishingRodComponent>(rig);

    private bool IsLooseInRun(EntityUid bait, EntityUid rig)
        => IsApprovedForRig(rig, bait) && !_containers.TryGetContainingContainer(bait, out _);

    private void OnFittedVerbs(Entity<FishingBaitSlotComponent> rig, ref GetVerbsEvent<InteractionVerb> args)
    {
        var actor = args.User;
        if (!args.CanAccess || !args.CanInteract || !CanEditFitted(actor, rig.Owner) ||
            !TryReadSlotState(rig.Owner, out var state) ||
            state.Terminal is not { } hook || !IsPilotHook(hook))
            return;

        if (state.Bait == null)
        {
            foreach (var portion in _hands.EnumerateHeld(actor))
            {
                if (portion == rig.Owner || !IsApprovedForRig(rig.Owner, portion) ||
                    !_hands.CanDrop(actor, portion))
                    continue;

                var chosen = portion;
                args.Verbs.Add(new InteractionVerb
                {
                    Text = Loc.GetString("fishing-loaner-bait-load"),
                    IconEntity = GetNetEntity(chosen),
                    DoContactInteraction = false,
                    Act = () => LoadFitted(actor, state, chosen),
                });
                break;
            }
        }
        else if (state.Bait is { } bait && IsApprovedForRig(rig.Owner, bait) &&
                 _hands.CanPickupAnyHand(actor, bait))
        {
            args.Verbs.Add(new InteractionVerb
            {
                Text = Loc.GetString("fishing-loaner-bait-unload"),
                IconEntity = GetNetEntity(bait),
                DoContactInteraction = false,
                Act = () => UnloadFitted(actor, state, bait),
            });
        }
    }

    private bool CurrentFitted(EntityUid actor, in FishingBaitSlotState expected)
        => CanEditFitted(actor, expected.Rig) &&
           TryReadSlotState(expected.Rig, out var now) && now == expected &&
           now.Terminal is { } hook && IsPilotHook(hook);

    private bool InsertFitted(EntityUid actor, in FishingBaitSlotState empty, EntityUid bait)
    {
        if (empty.Bait != null || !CurrentFitted(actor, empty) || !IsLooseInRun(bait, empty.Rig) ||
            !TryComp<LoneStarIssuedBaitRuntimeComponent>(bait, out var receipt) ||
            receipt.NativeInsertGuard != null || receipt.NativePickupGuard != null || receipt.NativeRemoveGuard != null)
            return false;

        // By-value snapshot, not an illegal closure over an 'in' parameter.
        var observed = empty;
        _fittedInsert.Add(empty.Rig, (actor, bait));
        receipt.NativeInsertGuard = destination => ReferenceEquals(destination, observed.BaitSlot) &&
            CurrentFitted(actor, observed) && IsLooseInRun(bait, observed.Rig);
        try
        {
            return _containers.Insert(bait, empty.BaitSlot) &&
                   TryReadSlotState(empty.Rig, out var after) &&
                   after == (empty with { Bait = bait, BaitGeneration = unchecked(empty.BaitGeneration + 1) }) &&
                   CanEditFitted(actor, empty.Rig) && _issuer.IsIssuedForRig(bait, empty.Rig);
        }
        finally
        {
            receipt.NativeInsertGuard = null;
            _fittedInsert.Remove(empty.Rig);
        }
    }

    private bool TryReturnFitted(EntityUid actor, FishingBaitSlotState empty, EntityUid bait)
    {
        if (empty.Bait != null || !CurrentFitted(actor, empty) || !IsLooseInRun(bait, empty.Rig) ||
            !TryComp<LoneStarIssuedBaitRuntimeComponent>(bait, out var receipt) ||
            receipt.NativeInsertGuard != null || receipt.NativePickupGuard != null || receipt.NativeRemoveGuard != null ||
            !_hands.TryGetEmptyHand(actor, out var hand) ||
            !_containers.TryGetContainer(actor, hand, out var handContainer) ||
            handContainer.ContainedEntities.Count != 0)
            return false;

        // Bind to exact current free native hand, not merely actor's other inventories.
        bool CurrentReturn()
            => CurrentFitted(actor, empty) && IsLooseInRun(bait, empty.Rig) &&
               _containers.TryGetContainer(actor, hand, out var now) &&
               ReferenceEquals(now, handContainer) && now.ContainedEntities.Count == 0;

        receipt.NativePickupGuard = user => user == actor && CurrentReturn();
        receipt.NativeInsertGuard = destination => ReferenceEquals(destination, handContainer) && CurrentReturn();
        try
        {
            return _hands.TryPickup(actor, bait, hand, animate: false);
        }
        finally
        {
            receipt.NativePickupGuard = null;
            receipt.NativeInsertGuard = null;
        }
    }

    private bool RemoveFitted(EntityUid actor, FishingBaitSlotState expected, EntityUid bait)
    {
        if (expected.Bait != bait || !CurrentFitted(actor, expected) ||
            !IsApprovedForRig(expected.Rig, bait) ||
            !_containers.TryGetContainingContainer(bait, out var actual) ||
            !ReferenceEquals(actual, expected.BaitSlot) ||
            !TryComp<LoneStarIssuedBaitRuntimeComponent>(bait, out var receipt) ||
            receipt.NativeRemoveGuard != null || receipt.NativeInsertGuard != null ||
            receipt.NativePickupGuard != null)
            return false;

        // Native item event follows source container event; recheck exact observed original
        // after any callbacks that retired authority or moved the stock. Never force-remove.
        receipt.NativeRemoveGuard = source => ReferenceEquals(source, expected.BaitSlot) &&
            CurrentFitted(actor, expected) && IsApprovedForRig(expected.Rig, bait) &&
            _containers.TryGetContainingContainer(bait, out var current) &&
            ReferenceEquals(current, expected.BaitSlot);
        try
        {
            return _containers.Remove(bait, expected.BaitSlot, destination: _transform.GetMoverCoordinates(actor));
        }
        finally
        {
            receipt.NativeRemoveGuard = null;
        }
    }

    private void LoadFitted(EntityUid actor, FishingBaitSlotState expected, EntityUid bait)
    {
        if (!_fittedEdits.Add(expected.Rig))
            return;
        try
        {
            if (expected.Bait != null || !CurrentFitted(actor, expected) ||
                !IsApprovedForRig(expected.Rig, bait) ||
                !_hands.IsHolding(actor, bait) || !_hands.CanDrop(actor, bait))
                return;
            if (!CurrentFitted(actor, expected) || !_hands.IsHolding(actor, bait) ||
                !IsApprovedForRig(expected.Rig, bait))
                return;

            if (!_hands.TryDrop(actor, bait, doDropInteraction: false, playSound: false))
                return;

            if (!InsertFitted(actor, expected, bait) &&
                CurrentFitted(actor, expected) && IsLooseInRun(bait, expected.Rig))
                TryReturnFitted(actor, expected, bait);
        }
        finally
        {
            _fittedEdits.Remove(expected.Rig);
        }
    }

    private void UnloadFitted(EntityUid actor, FishingBaitSlotState expected, EntityUid bait)
    {
        if (!_fittedEdits.Add(expected.Rig))
            return;
        try
        {
            if (expected.Bait != bait || !CurrentFitted(actor, expected) ||
                !IsApprovedForRig(expected.Rig, bait) || !_hands.CanPickupAnyHand(actor, bait))
                return;

            // CanPickupAnyHand is eventful; RemoveFitted revalidates exact slot/actor
            // and checks native item removal boundary. No redundant CanRemove preflight.
            if (!RemoveFitted(actor, expected, bait))
                return;

            var empty = expected with { Bait = null, BaitGeneration = unchecked(expected.BaitGeneration + 1) };
            if (!CurrentFitted(actor, empty) || !IsLooseInRun(bait, expected.Rig))
                return;

            if (!TryReturnFitted(actor, empty, bait) && IsLooseInRun(bait, expected.Rig))
                InsertFitted(actor, empty, bait);
        }
        finally
        {
            _fittedEdits.Remove(expected.Rig);
        }
    }

    private bool IsLive(EntityUid uid)
        => !TerminatingOrDeleted(uid) && !EntityManager.IsQueuedForDeletion(uid);

    private bool IsApprovedPortion(EntityUid uid)
        => IsLive(uid) &&
           MetaData(uid).EntityPrototype?.ID is ("ArcaneFishingBaitBread" or "ArcaneFishingBaitDough") &&
           HasComp<ItemComponent>(uid) && !HasComp<StackComponent>(uid) &&
           !HasComp<ContainerManagerComponent>(uid) &&
           HasOnlyTransientAudioChildren(uid) &&
           _tags.HasTag(uid, BaitTag);

    // Native pickup/drop sound creates a non-persistent engine Audio leaf on
    // the exact held bait. Reject every other child and any extra component.
    // Same physical-child policy as station BaitPreparation; no issuer relaxation.
    private bool HasOnlyTransientAudioChildren(EntityUid input)
    {
        using var children = Transform(input).ChildEnumerator;
        while (children.MoveNext(out var child))
        {
            if (!IsLive(child) || MetaData(child).EntityPrototype?.ID != "Audio" ||
                !TryComp<AudioComponent>(child, out var audio) || audio.Params.Loop ||
                !HasComp<TimedDespawnComponent>(child) || Transform(child).ParentUid != input ||
                Transform(child).ChildCount != 0)
            {
                return false;
            }

            foreach (var component in AllComps(child))
            {
                if (component is not (MetaDataComponent or TransformComponent or AudioComponent or TimedDespawnComponent))
                    return false;
            }
        }

        return true;
    }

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
