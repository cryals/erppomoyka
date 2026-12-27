// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Arcane.Server.Fishing;
using Content.Arcane.Server.Fishing.Workbench;
using Content.Arcane.Shared.Bitrunning.Components;
using Content.Arcane.Shared.Fishing.Workbench;
using Content.Server.Power.Components;
using Content.Server.Power.EntitySystems;
using Content.Shared.ActionBlocker;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.Components.SolutionManager;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.FixedPoint;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Item;
using Content.Shared.Mind;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Stacks;
using Content.Shared.Station.Components;
using Content.Shared.Station.Systems;
using Content.Shared.Tag;
using Content.Shared.Verbs;
using Content.Shared.Wires;
using Robust.Shared.Audio.Components;
using Robust.Shared.Spawners;
using Robust.Shared.Containers;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;

namespace Content.Arcane.Server.Fishing.Preparation;

/// <summary>Round-local historical evidence of a real station conversion. Never an admission or owner entitlement.</summary>
[RegisterComponent, UnsavedComponent, Access(typeof(FishingBaitPreparationSystem))]
public sealed partial class StationPreparedBaitEvidenceComponent : Component
{
    internal StationPreparedBaitEvidence? Evidence;
}

internal readonly record struct StationPreparedBaitEvidence(Guid Receipt, EntityUid Portion, EntityUid Ingredient,
    EntProtoId OutputPrototype, EntProtoId InputPrototype, EntityUid Bench, EntityUid Station,
    EntityUid Map, EntityUid Grid, NetUserId Preparer, EntityUid Mind);

/// <summary>
/// An opt-in, server-authoritative conversion of one complete, explicitly supported station food slice
/// into a distinct physical bait UID. It does not activate fishing encounters,
/// grant admission receipts, or change the existing bait-slot approval policy.
/// </summary>
public sealed partial class FishingBaitPreparationSystem : EntitySystem
{
    // Exactly two existing station food prototypes, keyed by their direct source food solutions.
    // These are pre-existing SS14 Nutriment quantities, not Fishing Planet balance numbers.
    private static readonly BaitRecipe DoughRecipe = new("FoodDoughSlice", "ArcaneFishingBaitDough",
        FixedPoint2.New(7.5f), "fishing-bait-prepare-dough", "fishing-bait-prepare-refused", "fishing-bait-prepare-complete");
    private static readonly BaitRecipe BreadRecipe = new("FoodBreadPlainSlice", "ArcaneFishingBaitBread",
        FixedPoint2.New(10), "fishing-bait-prepare-bread", "fishing-bait-prepare-bread-refused", "fishing-bait-prepare-bread-complete");
    private static readonly EntProtoId Workbench = "ArcaneFishingWorkbench";
    private static readonly ProtoId<TagPrototype> BaitTag = "ArcaneFishingBaitPortion";
    private static readonly ReagentId Nutriment = new("Nutriment", null);

    [Dependency] private ActionBlockerSystem _actions = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedMindSystem _minds = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private PowerReceiverSystem _power = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private StationSystem _stations = default!;
    [Dependency] private TagSystem _tags = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private FishingWorkbenchSystem _workbench = default!;
    [Dependency] private SharedWiresSystem _wires = default!;

    // These are short-lived synchronous reentrancy guards, not an inventory or persistent escrow.
    private readonly HashSet<EntityUid> _busyInputs = [];
    private readonly HashSet<EntityUid> _busyBenches = [];

    public override void Initialize()
    {
        SubscribeLocalEvent<FishingBaitPreparationComponent, GetVerbsEvent<AlternativeVerb>>(OnGetVerbs);
    }

    private void OnGetVerbs(Entity<FishingBaitPreparationComponent> bench, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || !args.CanComplexInteract || args.Using is not { } slice ||
            _busyInputs.Contains(slice) || _busyBenches.Contains(bench.Owner) ||
            !TryCapture(bench.Owner, args.User, slice, out var offered))
        {
            return;
        }

        // Capture identifiers, not a cached grant. The action revalidates the actual active hand.
        var benchUid = bench.Owner;
        var user = args.User;
        args.Verbs.Add(new AlternativeVerb
        {
            Text = Loc.GetString(offered.Recipe.Verb),
            // Native ExecuteVerbEvent rebuilds the verb set. CompareTo includes IconEntity,
            // so the actual held slice UID participates in matching the original UI offer.
            IconEntity = GetNetEntity(slice),
            Act = () =>
            {
                if (!TryPrepare(benchUid, user, slice, offered) && Alive(user) &&
                    TryComp<ActorComponent>(user, out var currentActor) &&
                    ReferenceEquals(currentActor.PlayerSession, offered.Session) &&
                    currentActor.PlayerSession.AttachedEntity == user)
                {
                    _popup.PopupEntity(Loc.GetString(offered.Recipe.Refused), user, user);
                }
            },
        });
    }

    private bool TryPrepare(EntityUid bench, EntityUid user, EntityUid slice, in Preparation offered)
    {
        if (!_busyInputs.Add(slice))
            return false;

        if (!_busyBenches.Add(bench))
        {
            _busyInputs.Remove(slice);
            return false;
        }

        EntityUid? staged = null;
        var consumed = false;
        var released = false;
        Preparation scope = default;
        try
        {
            if (!TryCapture(bench, user, slice, out scope) || !SameOfferedActorAndHand(offered, scope) ||
                !_prototypes.TryIndex(scope.Recipe.Output, out EntityPrototype? prototype) ||
                prototype.Abstract)
            {
                return false;
            }

            // Prepare exactly one inaccessible UID before modifying the original slice.
            // Every failure path deletes this staging object; no nullspace claim persists.
            staged = Spawn(scope.Recipe.Output, MapCoordinates.Nullspace);
            if (!IsStagedPortion(staged.Value, scope.Recipe) ||
                !TryCapture(bench, user, slice, out var current) ||
                current != scope || !ReferenceEquals(current.Session, scope.Session) ||
                !IsStagedPortion(staged.Value, scope.Recipe))
            {
                return false;
            }

            // Capture checks finished; no mutating container operations between here and deletion.
            Del(slice);
            consumed = Deleted(slice);
            if (!consumed)
                return false;

            // Commit was authorized while the item was held at a functioning station workbench.
            // Place the *same* staged UID at the original user's station tile, even if an
            // input-removal callback changes power or hand selection after the paid conversion.
            // No admission authority or chemical state is copied to the output.
            if (IsStagedPortion(staged.Value, scope.Recipe) && ReleaseSiteStillExists(scope))
                _transform.SetCoordinates(staged.Value, scope.OutputCoordinates);

            // If a server callback already released this exact paid entity on the original
            // station grid, count the valid release rather than issuing another portion.
            released = IsReleasedPortion(staged.Value, scope);
            if (!released)
                return false;

            // Evidence is historical only. An evidence callback cannot create another
            // portion or alter the existing conversion success/ingredient debit.
            RecordPreparedEvidence(staged.Value, bench, slice, scope);
            if (Alive(user) && TryComp<ActorComponent>(user, out var actor) &&
                ReferenceEquals(actor.PlayerSession, scope.Session) && actor.PlayerSession.AttachedEntity == user)
            {
                _popup.PopupEntity(Loc.GetString(scope.Recipe.Complete), user, user);
            }

            return true;
        }
        finally
        {
            // A callback in placement could have completed the exact release before returning.
            // Keep a legitimately paid portion on the original station grid, never an unpaid
            // or offsite/nullspace staging object. If a station is destroyed during commit,
            // do not fabricate replacement ingredients or an extra bait portion.
            try
            {
                if (staged is { } output && Alive(output) && !released)
                {
                    if (!consumed || !IsReleasedPortion(output, scope))
                        Del(output);
                    else
                        RecordPreparedEvidence(output, bench, slice, scope);
                }
            }
            finally
            {
                _busyBenches.Remove(bench);
                _busyInputs.Remove(slice);
            }
        }
    }

    private void RecordPreparedEvidence(EntityUid portion, EntityUid bench, EntityUid slice, in Preparation scope)
    {
        if (!Deleted(slice) || scope.Session.UserId.UserId == Guid.Empty ||
            !IsCanonicalPreparedPair(scope.Recipe.Input, scope.Recipe.Output) || !IsReleasedPortion(portion, scope) ||
            HasComp<StationPreparedBaitEvidenceComponent>(portion))
            return;

        var marker = AddComp<StationPreparedBaitEvidenceComponent>(portion);
        if (!TryComp<StationPreparedBaitEvidenceComponent>(portion, out var current) ||
            !ReferenceEquals(marker, current) || current.Evidence != null ||
            !Deleted(slice) || !IsReleasedPortion(portion, scope))
            return;

        current.Evidence = new StationPreparedBaitEvidence(Guid.NewGuid(), portion, slice,
            scope.Recipe.Output, scope.Recipe.Input, bench, scope.Station, scope.Map, scope.Grid,
            scope.Session.UserId, scope.Mind);
    }

    /// <summary>Read birth evidence on the same live UID after ordinary storage moves.
    /// A future admission adapter must separately verify current source/owner/physical custody.</summary>
    internal bool TryGetPreparedEvidence(EntityUid portion, out StationPreparedBaitEvidence evidence)
    {
        evidence = default;
        if (!Alive(portion) ||
            !TryComp<StationPreparedBaitEvidenceComponent>(portion, out var marker) ||
            marker.Evidence is not { } actual || actual.Portion != portion || actual.Receipt == Guid.Empty ||
            !IsCanonicalPreparedPair(actual.InputPrototype, actual.OutputPrototype) ||
            MetaData(portion).EntityPrototype?.ID != actual.OutputPrototype.Id ||
            !HasComp<ItemComponent>(portion) || HasComp<StackComponent>(portion) ||
            HasComp<ContainerManagerComponent>(portion) || IsDomainMarked(portion) ||
            HasComp<LoneStarIssuedBaitRuntimeComponent>(portion) || HasComp<AvatarConnectionComponent>(portion) ||
            !_tags.HasTag(portion, BaitTag) || !HasOnlyTransientAudioChildren(portion))
            return false;

        evidence = actual;
        return true;
    }

    // The output whitelist is the two exact canonical prepared-bait prototypes, not a generic tag.
    // The transient Audio exception below is only a treatment of genuine pickup/drop child entities.
    private static bool IsCanonicalPreparedPair(EntProtoId input, EntProtoId output)
        => (input.Id, output.Id) is ("FoodDoughSlice", "ArcaneFishingBaitDough") or
            ("FoodBreadPlainSlice", "ArcaneFishingBaitBread");

    private static bool SameOfferedActorAndHand(in Preparation offered, in Preparation current)
        => ReferenceEquals(offered.Session, current.Session) && offered.Mind == current.Mind &&
           offered.Hand == current.Hand && offered.Station == current.Station &&
           offered.Grid == current.Grid && offered.Map == current.Map && offered.Recipe == current.Recipe;

    private bool TryCapture(EntityUid bench, EntityUid user, EntityUid slice, out Preparation scope)
    {
        scope = default;
        if (!TryCapturePhysical(bench, user, slice, out var before) ||
            !_solutions.TryGetSolution(slice, "food", out var solutionEntity, out _, errorOnMissing: false) ||
            solutionEntity.Value.Owner != slice ||
            !_interaction.IsAccessible(user, bench) ||
            !_interaction.InRangeUnobstructed(user, bench) ||
            !_actions.CanUseHeldEntity(user, slice) ||
            !_actions.CanComplexInteract(user) ||
            !_actions.CanInteract(user, bench) ||
            !TryCapturePhysical(bench, user, slice, out scope) ||
            scope != before || !ReferenceEquals(scope.Session, before.Session))
        {
            return false;
        }

        // Direct solution re-check after access events. No foreign solution entities,
        // diluted/partially eaten slices or additional reagents can be silently consumed.
        return IsFullCleanSlice(slice, scope.Recipe);
    }

    private bool TryCapturePhysical(EntityUid bench, EntityUid user, EntityUid slice, out Preparation scope)
    {
        scope = default;
        if (!Alive(bench) || !Alive(user) || !Alive(slice) ||
            MetaData(bench).EntityPrototype?.ID != Workbench.Id ||
            !HasComp<FishingBaitPreparationComponent>(bench) ||
            !HasComp<FishingWorkbenchComponent>(bench) ||
            !Transform(bench).Anchored ||
            !TryComp<ApcPowerReceiverComponent>(bench, out var receiver) ||
            !_power.IsPowered(bench, receiver) || _wires.IsPanelOpen(bench) ||
            _workbench.GetInstalledTier(bench) < 1 ||
            !_mobs.IsAlive(user) ||
            !TryComp<ActorComponent>(user, out var actor) ||
            actor.PlayerSession.AttachedEntity != user ||
            actor.PlayerSession.Status != SessionStatus.InGame ||
            !_minds.TryGetMind(user, out var mindId, out var mind) ||
            mind.OwnedEntity != user || mind.CurrentEntity != user ||
            mind.UserId != actor.PlayerSession.UserId ||
            !_minds.TryGetMind(actor.PlayerSession, out var registeredMindId, out var registeredMind) ||
            registeredMindId != mindId || !ReferenceEquals(registeredMind, mind) ||
            !_hands.TryGetActiveItem(user, out var active) || active != slice ||
            _hands.GetActiveHand(user) is not { } hand ||
            _containers.TryGetContainingContainer(user, out _) ||
            _containers.TryGetContainingContainer(bench, out _) ||
            !_containers.TryGetContainingContainer(slice, out var held) || held.Owner != user ||
            !TrySelectRecipe(slice, out var recipe))
        {
            return false;
        }

        var userXform = Transform(user);
        var benchXform = Transform(bench);
        var sliceXform = Transform(slice);
        if (userXform.GridUid is not { } grid || !Alive(grid) ||
            !HasComp<MapGridComponent>(grid) ||
            userXform.ParentUid != grid || benchXform.ParentUid != grid ||
            sliceXform.ParentUid != user || benchXform.GridUid != grid || sliceXform.GridUid != grid ||
            userXform.MapUid is not { } map || !Alive(map) || !HasComp<MapComponent>(map) ||
            benchXform.MapUid != map || sliceXform.MapUid != map || Transform(grid).MapUid != map ||
            HasComp<AvatarConnectionComponent>(user) || HasComp<AvatarConnectionComponent>(bench) ||
            HasComp<AvatarConnectionComponent>(slice) ||
            IsDomainMarked(user) || IsDomainMarked(bench) || IsDomainMarked(slice) ||
            IsDomainMarked(grid) || IsDomainMarked(map) ||
            _stations.GetOwningStation(grid) is not { } station || !Alive(station) ||
            IsDomainMarked(station) || !HasComp<StationDataComponent>(station) ||
            _stations.GetLargestGrid(station) != grid ||
            _stations.GetOwningStation(user) != station ||
            _stations.GetOwningStation(bench) != station ||
            _stations.GetOwningStation(slice) != station)
        {
            return false;
        }

        // Require the real registered station's main grid, not a coincident map or tracked tag.
        // This is location at conversion time, not an invented immutable food-origin receipt.
        scope = new Preparation(actor.PlayerSession, mindId, hand, station, grid, map, userXform.Coordinates, recipe);
        return true;
    }

    private bool TrySelectRecipe(EntityUid input, out BaitRecipe recipe)
    {
        recipe = default;
        if (!Alive(input))
            return false;

        var prototype = MetaData(input).EntityPrototype?.ID;
        if (prototype == DoughRecipe.Input.Id)
            recipe = DoughRecipe;
        else if (prototype == BreadRecipe.Input.Id)
            recipe = BreadRecipe;
        else
            return false;

        return IsFullCleanSlice(input, recipe);
    }

    private bool IsFullCleanSlice(EntityUid input, in BaitRecipe recipe)
        => Alive(input) &&
           MetaData(input).EntityPrototype?.ID == recipe.Input.Id &&
           HasComp<ItemComponent>(input) && !HasComp<StackComponent>(input) &&
           !HasComp<ContainerManagerComponent>(input) &&
           !HasComp<SolutionManagerComponent>(input) &&
           !HasComp<ContainedSolutionComponent>(input) &&
           HasOnlyTransientAudioChildren(input) &&
           TryComp<SolutionComponent>(input, out var chemical) &&
           chemical.Solution.Volume == recipe.Nutriment &&
           chemical.Solution.Contents.Count == 1 &&
           chemical.Solution.GetReagentQuantity(Nutriment) == recipe.Nutriment;

    // Native pickup handling spawns an engine Audio child on the held item. A
    // non-looping, timed, non-persistent audio leaf is not nested tackle or food.
    // Reject all other attached entities and any extra component on the audio.
    private bool HasOnlyTransientAudioChildren(EntityUid input)
    {
        using var children = Transform(input).ChildEnumerator;
        while (children.MoveNext(out var child))
        {
            if (!Alive(child) || MetaData(child).EntityPrototype?.ID != "Audio" ||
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

    private bool IsStagedPortion(EntityUid output, in BaitRecipe recipe)
        => IsBaitPortion(output, recipe) && Transform(output).MapID == MapId.Nullspace &&
           !_containers.TryGetContainingContainer(output, out _);

    private bool IsBaitPortion(EntityUid output, in BaitRecipe recipe)
        => Alive(output) && MetaData(output).EntityPrototype?.ID == recipe.Output.Id &&
           HasComp<ItemComponent>(output) && !HasComp<StackComponent>(output) &&
           !HasComp<ContainerManagerComponent>(output) && Transform(output).ChildCount == 0 &&
           !IsDomainMarked(output) && !HasComp<AvatarConnectionComponent>(output) &&
           _tags.HasTag(output, BaitTag);

    private bool ReleaseSiteStillExists(in Preparation scope)
        => Alive(scope.Grid) && Alive(scope.Map) && Alive(scope.Station) &&
           HasComp<MapGridComponent>(scope.Grid) && HasComp<MapComponent>(scope.Map) &&
           HasComp<StationDataComponent>(scope.Station) && !IsDomainMarked(scope.Grid) &&
           !IsDomainMarked(scope.Map) && !IsDomainMarked(scope.Station) &&
           Transform(scope.Grid).MapUid == scope.Map &&
           _stations.GetOwningStation(scope.Grid) == scope.Station &&
           scope.OutputCoordinates.EntityId == scope.Grid;

    private bool IsReleasedPortion(EntityUid output, in Preparation scope)
        => IsBaitPortion(output, scope.Recipe) && ReleaseSiteStillExists(scope) &&
           Transform(output).GridUid == scope.Grid && Transform(output).MapUid == scope.Map;

    private bool IsDomainMarked(EntityUid entity)
        => HasComp<BitrunningDomainRuntimeComponent>(entity);

    private bool Alive(EntityUid entity)
        => !TerminatingOrDeleted(entity) && !EntityManager.IsQueuedForDeletion(entity);

    private readonly record struct BaitRecipe(EntProtoId Input, EntProtoId Output,
        FixedPoint2 Nutriment, string Verb, string Refused, string Complete);

    private readonly record struct Preparation(ICommonSession Session, EntityUid Mind, string Hand,
        EntityUid Station, EntityUid Grid, EntityUid Map, EntityCoordinates OutputCoordinates, BaitRecipe Recipe);
}
