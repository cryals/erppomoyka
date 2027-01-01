using System.Collections.Immutable;
using System.Linq;
using Content.Arcane.Shared.Fishing.Workbench;
using Content.Goobstation.Shared.Fishing.Components;
using Content.Server.Cargo.Components;
using Content.Server.Construction.Components;
using Content.Server.Lathe;
using Content.Server.Research.Disk;
using Content.Shared.ActionBlocker;
using Content.Shared.Examine;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Item;
using Content.Shared.Lathe;
using Content.Shared.Materials;
using Content.Shared.Mind;
using Content.Shared.Popups;
using Content.Shared.Research.Components;
using Content.Shared.Research.Prototypes;
using Content.Shared.Research.TechnologyDisk.Components;
using Content.Shared.Stacks;
using Content.Shared.Verbs;
using Robust.Shared.Containers;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using Robust.Shared.Player;

namespace Content.Arcane.Server.Fishing.Workbench;

public sealed partial class FishingResearchLifecycleSystem
{
    private const int FirstFamilyRequired = 10;
    private const float FirstFamilyAssemblyRadius = 1.5f;
    [Dependency] private FishingWorkbenchSystem _familyWorkbench = default!;
    [Dependency] private SharedHandsSystem _familyHands = default!;
    [Dependency] private SharedInteractionSystem _familyInteraction = default!;
    [Dependency] private ActionBlockerSystem _familyActions = default!;
    [Dependency] private SharedPopupSystem _familyPopup = default!;
    [Dependency] private LatheSystem _familyLathe = default!;
    [Dependency] private SharedMaterialStorageSystem _familyMaterials = default!;

    // Round-owned authority. An item's prototype is never proof of earning it. These
    // retained claims are tombstones even if the physical original burns or is deleted.
    private sealed class FamilyProgress(StationLedger ledger, FishingStationResearchFamilyPrototype definition)
    {
        public readonly StationLedger Ledger = ledger;
        public readonly FishingStationResearchFamilyPrototype Definition = definition;
        public readonly Dictionary<Guid, FamilyFragment> Claims = new();
        public readonly Dictionary<EntityUid, FamilyBlueprint> Blueprints = new();
        public bool Unlocked;
    }

    private sealed record FamilyItem(EntityUid Uid, ItemComponent Item, MetaDataComponent Meta);
    private sealed class FamilyFragment(FishingStationRunReceipt receipt, FamilyItem item)
    {
        public readonly FishingStationRunReceipt Receipt = receipt;
        public readonly FamilyItem Item = item;
        public bool Consumed;
    }
    private sealed class FamilyBlueprint(FamilyItem item, ImmutableArray<FamilyFragment> fragments)
    {
        public readonly FamilyItem Item = item;
        public readonly ImmutableArray<FamilyFragment> Fragments = fragments;
        public bool Applied;
    }

    private sealed record FamilyAccess(BenchSite Site, EntityUid Actor, ICommonSession Session,
        EntityUid Mind, MindComponent MindRef, EntityCoordinates At);
    private sealed record AssemblyInput(FamilyFragment Fragment, EntityCoordinates At);
    private sealed record HeldBlueprint(string Hand, BaseContainer Container, FamilyBlueprint Artifact);

    private readonly Dictionary<EntityUid, FamilyProgress> _familyProgress = new();
    // One synchronous mutation at a time per station, even across different benches.
    private readonly HashSet<EntityUid> _busyFamilyStations = new();

    private void InitializeFirstFamily()
    {
        SubscribeLocalEvent<FishingWorkbenchComponent, GetVerbsEvent<AlternativeVerb>>(OnFamilyVerbs);
        SubscribeLocalEvent<FishingWorkbenchComponent, InteractUsingEvent>(OnFamilyApply);
        SubscribeLocalEvent<FishingWorkbenchComponent, ExaminedEvent>(OnFamilyExamine);
        SubscribeLocalEvent<FishingWorkbenchComponent, LatheGetRecipesEvent>(OnFamilyRecipes);
        SubscribeLocalEvent<LatheComponent, LatheFilterRecipesEvent>(OnFamilyFilter);
        SubscribeLocalEvent<LatheComponent, BeforeLatheQueueEvent>(OnFamilyQueueGuard);
    }

    private bool TryFamilySite(EntityUid bench, out BenchSite site)
    {
        site = default!;
        if (!TryGetWorkbenchRegistration(bench, out _) || !_benchSites.TryGetValue(bench, out var registered))
            return false;
        site = registered;
        return true;
    }

    private bool TryReadFamily(StationLedger ledger, out FishingStationResearchFamilyPrototype definition,
        out FamilyProgress? progress)
    {
        definition = default!;
        progress = null;
        if (!TryGetLedger(ledger.Station, out var live) || !ReferenceEquals(ledger, live) ||
            !TryGetConfiguredFirstFamily(out definition))
            return false;
        if (_familyProgress.TryGetValue(ledger.Station, out var current))
        {
            if (!ReferenceEquals(current.Ledger, ledger) || !ReferenceEquals(current.Definition, definition))
                return false;
            progress = current;
        }
        return true;
    }

    private bool ProgressCurrent(FamilyProgress progress)
        => TryReadFamily(progress.Ledger, out _, out var current) && ReferenceEquals(current, progress) && !progress.Unlocked;

    private bool TryCaptureFamilyPhysical(EntityUid bench, EntityUid actor, out FamilyAccess access)
    {
        access = default!;
        if (!TryFamilySite(bench, out var site) || !_familyWorkbench.CanOperate(bench) ||
            !Alive(actor) || DomainMarked(actor) || !_receiptMobs.IsAlive(actor) ||
            !TryComp<ActorComponent>(actor, out var actorComponent) || !AttachedSession(actor, actorComponent.PlayerSession) ||
            actorComponent.PlayerSession.Status != SessionStatus.InGame ||
            !_receiptMinds.TryGetMind(actor, out var mind, out var mindRef) ||
            mindRef.OwnedEntity != actor || mindRef.CurrentEntity != actor || mindRef.IsVisitingEntity ||
            mindRef.UserId != actorComponent.PlayerSession.UserId ||
            !_receiptMinds.TryGetMind(actorComponent.PlayerSession, out var registeredMind, out var registeredMindRef) ||
            registeredMind != mind || !ReferenceEquals(mindRef, registeredMindRef) ||
            _containers.TryGetContainingContainer(actor, out _))
            return false;

        var xform = Transform(actor);
        if (xform.GridUid != site.Grid || xform.ParentUid != site.Grid || xform.MapUid != site.Map ||
            _stations.GetOwningStation(actor) != site.Ledger.Station)
            return false;
        access = new(site, actor, actorComponent.PlayerSession, mind, mindRef, xform.Coordinates);
        return true;
    }

    private static bool SameFamilyAccess(FamilyAccess a, FamilyAccess b)
        => ReferenceEquals(a.Site, b.Site) && a.Actor == b.Actor && ReferenceEquals(a.Session, b.Session) &&
           a.Mind == b.Mind && ReferenceEquals(a.MindRef, b.MindRef) && a.At == b.At;

    private bool TryCaptureFamily(EntityUid bench, EntityUid actor, out FamilyAccess access)
    {
        access = default!;
        return TryCaptureFamilyPhysical(bench, actor, out var before) &&
           _familyInteraction.IsAccessible(actor, bench) && _familyInteraction.InRangeUnobstructed(actor, bench) &&
           _familyActions.CanComplexInteract(actor) && _familyActions.CanInteract(actor, bench) &&
           TryCaptureFamilyPhysical(bench, actor, out access) && SameFamilyAccess(before, access);
    }

    private bool AccessCurrent(FamilyAccess access, bool checkInteraction = true)
    {
        FamilyAccess current;
        var valid = checkInteraction ? TryCaptureFamily(access.Site.Bench, access.Actor, out current) :
            TryCaptureFamilyPhysical(access.Site.Bench, access.Actor, out current);
        return valid && SameFamilyAccess(access, current);
    }

    private bool IsOriginalFamilyReceipt(FamilyProgress progress, in FishingStationRunReceipt receipt)
        => receipt.Round == progress.Ledger.Round && receipt.Station == progress.Ledger.Station &&
           _firstEligibility.TryGetValue(receipt.Station, out var state) && ReferenceEquals(state.Ledger, progress.Ledger) &&
           state.Eligible.Contains(receipt.RunId) && _receiptHistory.TryGetValue(receipt.Station, out var history) &&
           history.TryGetValue(receipt.RunId, out var original) && original == receipt;

    private bool TryNextFamilyReceipt(StationLedger ledger, FamilyProgress? progress, out FishingStationRunReceipt receipt)
    {
        receipt = default;
        if (!TryGetFirstEligibleReceipts(ledger.Station, out var receipts))
            return false;
        foreach (var original in receipts)
        {
            if (progress?.Claims.ContainsKey(original.RunId) == true)
                continue;
            receipt = original;
            return true;
        }
        return false;
    }

    private bool TryReadFamilyItem(EntityUid uid, string prototype, out FamilyItem item)
    {
        item = default!;
        if (!Alive(uid) || DomainMarked(uid) || !TryComp(uid, out MetaDataComponent? meta) ||
            meta.EntityPrototype?.ID != prototype || !TryComp<ItemComponent>(uid, out var nativeItem) ||
            HasComp<StackComponent>(uid) || HasComp<MaterialComponent>(uid) || HasComp<BlueprintComponent>(uid) ||
            HasComp<TechnologyDiskComponent>(uid) || HasComp<ResearchDiskComponent>(uid) || HasComp<FishComponent>(uid) ||
            HasComp<StaticPriceComponent>(uid) || HasComp<ContainerManagerComponent>(uid) || Transform(uid).ChildCount != 0)
            return false;
        item = new(uid, nativeItem, meta);
        return true;
    }

    private bool OriginalFamilyItem(FamilyItem artifact, string prototype)
        => TryReadFamilyItem(artifact.Uid, prototype, out var live) &&
           ReferenceEquals(artifact.Item, live.Item) && ReferenceEquals(artifact.Meta, live.Meta);

    private bool FamilyFloor(FamilyAccess access, FamilyItem item, string prototype, EntityCoordinates at)
        => OriginalFamilyItem(item, prototype) && !_containers.TryGetContainingContainer(item.Uid, out _) &&
           Transform(item.Uid).GridUid == access.Site.Grid && Transform(item.Uid).MapUid == access.Site.Map &&
           Transform(item.Uid).ParentUid == access.Site.Grid && Transform(item.Uid).Coordinates == at;

    private bool TryMintFamilyFragment(FamilyAccess offered, FishingStationRunReceipt receipt)
    {
        var station = offered.Site.Ledger.Station;
        if (!_busyFamilyStations.Add(station))
            return false;
        EntityUid? draft = null;
        var committed = false;
        try
        {
            if (!AccessCurrent(offered) || !TryReadFamily(offered.Site.Ledger, out var definition, out var progress))
                return false;
            if (progress == null)
            {
                progress = new(offered.Site.Ledger, definition);
                _familyProgress.Add(station, progress);
            }
            if (!ProgressCurrent(progress) || !IsOriginalFamilyReceipt(progress, receipt) || progress.Claims.ContainsKey(receipt.RunId))
                return false;

            // Spawn no hand/container transfer. Until the exact UID and its receipt are
            // registered below a provisional object, admin spawn or duplicate has no authority.
            draft = Spawn(FirstFragmentId, offered.At);
            if (!TryReadFamilyItem(draft.Value, FirstFragmentId, out var item) || !AccessCurrent(offered) ||
                !ProgressCurrent(progress) || !IsOriginalFamilyReceipt(progress, receipt) || progress.Claims.ContainsKey(receipt.RunId) ||
                !FamilyFloor(offered, item, FirstFragmentId, offered.At) || !AccessCurrent(offered, false))
                return false;

            progress.Claims.Add(receipt.RunId, new(receipt, item));
            committed = true;
            FamilyNotice(offered, "fishing-research-fragment-issued");
            return true;
        }
        finally
        {
            try { if (!committed && draft is { } uid && Alive(uid)) QueueDel(uid); }
            finally { _busyFamilyStations.Remove(station); }
        }
    }

    private bool OriginalFragment(FamilyProgress progress, FamilyFragment fragment, bool consumed)
        => fragment.Consumed == consumed && progress.Claims.TryGetValue(fragment.Receipt.RunId, out var live) &&
           ReferenceEquals(fragment, live) && IsOriginalFamilyReceipt(progress, fragment.Receipt);

    private bool AssemblyInputCurrent(FamilyAccess access, FamilyProgress progress, AssemblyInput input, bool checkInteraction)
    {
        var fragment = input.Fragment;
        var item = fragment.Item;
        if (!OriginalFragment(progress, fragment, false) || !FamilyFloor(access, item, FirstFragmentId, input.At) ||
            Vector2.DistanceSquared(Transform(access.Site.Bench).LocalPosition, input.At.Position) >
            FirstFamilyAssemblyRadius * FirstFamilyAssemblyRadius)
            return false;
        return !checkInteraction || _familyInteraction.IsAccessible(access.Actor, item.Uid) &&
            _familyInteraction.InRangeUnobstructed(access.Actor, item.Uid);
    }

    private ImmutableArray<AssemblyInput> SelectFamilyInputs(FamilyAccess access, FamilyProgress progress)
    {
        var selected = ImmutableArray.CreateBuilder<AssemblyInput>();
        foreach (var fragment in progress.Claims.Values.OrderBy(x => x.Receipt.ReturnedAt).ThenBy(x => x.Receipt.RunId).ToArray())
        {
            if (fragment.Consumed || !Alive(fragment.Item.Uid))
                continue;
            var candidate = new AssemblyInput(fragment, Transform(fragment.Item.Uid).Coordinates);
            if (!AssemblyInputCurrent(access, progress, candidate, true))
                continue;
            selected.Add(candidate);
            if (selected.Count == FirstFamilyRequired)
                break;
        }
        return selected.ToImmutable();
    }

    private bool FamilyInputsCurrent(FamilyAccess access, FamilyProgress progress,
        ImmutableArray<AssemblyInput> inputs, bool checkInteraction)
        => inputs.Length == FirstFamilyRequired && inputs.Select(x => x.Fragment.Item.Uid).Distinct().Count() == FirstFamilyRequired &&
           inputs.Select(x => x.Fragment.Receipt.RunId).Distinct().Count() == FirstFamilyRequired &&
           inputs.All(x => AssemblyInputCurrent(access, progress, x, checkInteraction));

    private bool TryAssembleFamily(FamilyAccess offered, FamilyProgress progress, ImmutableArray<AssemblyInput> inputs)
    {
        var station = offered.Site.Ledger.Station;
        if (!_busyFamilyStations.Add(station))
            return false;
        EntityUid? draft = null;
        var committed = false;
        try
        {
            if (!ReferenceEquals(progress.Ledger, offered.Site.Ledger) || !AccessCurrent(offered) ||
                !ProgressCurrent(progress) || !FamilyInputsCurrent(offered, progress, inputs, true))
                return false;
            draft = Spawn(FirstBlueprintId, offered.At);
            if (!TryReadFamilyItem(draft.Value, FirstBlueprintId, out var blueprint) ||
                !AccessCurrent(offered) || !FamilyInputsCurrent(offered, progress, inputs, true) ||
                !AccessCurrent(offered, false) || !ProgressCurrent(progress) ||
                !FamilyFloor(offered, blueprint, FirstBlueprintId, offered.At) ||
                !FamilyInputsCurrent(offered, progress, inputs, false))
                return false;

            // No callbacks between final physical checks and the complete logical commit.
            // Delete only the ten exact originals, after they have all been marked spent.
            var originals = inputs.Select(x => x.Fragment).ToImmutableArray();
            progress.Blueprints.Add(blueprint.Uid, new(blueprint, originals));
            foreach (var fragment in originals)
                fragment.Consumed = true;
            committed = true;
            foreach (var fragment in originals)
                QueueDel(fragment.Item.Uid);
            FamilyNotice(offered, "fishing-research-blueprint-issued");
            return true;
        }
        finally
        {
            try { if (!committed && draft is { } uid && Alive(uid)) QueueDel(uid); }
            finally { _busyFamilyStations.Remove(station); }
        }
    }

    private bool CurrentBlueprintHistory(FamilyProgress progress, FamilyBlueprint blueprint)
        => !blueprint.Applied && progress.Blueprints.TryGetValue(blueprint.Item.Uid, out var live) &&
           ReferenceEquals(blueprint, live) && blueprint.Fragments.Length == FirstFamilyRequired &&
           blueprint.Fragments.Select(x => x.Receipt.RunId).Distinct().Count() == FirstFamilyRequired &&
           blueprint.Fragments.Select(x => x.Item.Uid).Distinct().Count() == FirstFamilyRequired &&
           blueprint.Fragments.All(x => OriginalFragment(progress, x, true) &&
               (Deleted(x.Item.Uid) || EntityManager.IsQueuedForDeletion(x.Item.Uid)));

    private bool TryHeldFamilyBlueprint(FamilyAccess access, FamilyProgress progress, EntityUid uid,
        out HeldBlueprint held)
    {
        held = default!;
        if (!progress.Blueprints.TryGetValue(uid, out var artifact) || !CurrentBlueprintHistory(progress, artifact) ||
            !OriginalFamilyItem(artifact.Item, FirstBlueprintId) || !_familyHands.TryGetActiveItem(access.Actor, out var item) ||
            item != uid || _familyHands.GetActiveHand(access.Actor) is not { } hand ||
            !_containers.TryGetContainingContainer(uid, out var container) || container.Owner != access.Actor ||
            !_containers.TryGetContainer(access.Actor, hand, out var activeContainer) || !ReferenceEquals(container, activeContainer) ||
            Transform(uid).ParentUid != access.Actor || Transform(uid).GridUid != access.Site.Grid ||
            Transform(uid).MapUid != access.Site.Map)
            return false;
        held = new(hand, container, artifact);
        return true;
    }

    private void OnFamilyApply(Entity<FishingWorkbenchComponent> bench, ref InteractUsingEvent args)
    {
        if (args.Handled || !Alive(args.Used) || MetaData(args.Used).EntityPrototype?.ID != FirstBlueprintId)
            return;
        args.Handled = true;
        if (!TryCaptureFamily(bench.Owner, args.User, out var access) ||
            !TryReadFamily(access.Site.Ledger, out _, out var progress) || progress == null ||
            !TryApplyFamily(access, progress, args.Used))
        {
            if (Alive(args.User))
                _familyPopup.PopupEntity(Loc.GetString("fishing-research-refused"), args.User, args.User);
        }
    }

    private bool TryApplyFamily(FamilyAccess access, FamilyProgress progress, EntityUid uid)
    {
        var station = access.Site.Ledger.Station;
        if (!_busyFamilyStations.Add(station))
            return false;
        try
        {
            if (!ReferenceEquals(progress.Ledger, access.Site.Ledger) || !ProgressCurrent(progress) ||
                !AccessCurrent(access) || !TryHeldFamilyBlueprint(access, progress, uid, out var before) ||
                !_familyActions.CanUseHeldEntity(access.Actor, uid) || !AccessCurrent(access) ||
                !ProgressCurrent(progress) || !TryHeldFamilyBlueprint(access, progress, uid, out var current) ||
                current.Hand != before.Hand || !ReferenceEquals(current.Container, before.Container) ||
                !ReferenceEquals(current.Artifact, before.Artifact) || !AccessCurrent(access, false))
                return false;

            // Irreversible station knowledge is committed before the exact original is queued
            // for deletion, so a deletion/reentrancy callback cannot apply it twice.
            current.Artifact.Applied = true;
            progress.Unlocked = true;
            QueueDel(uid);
            RefreshFamilyViews(progress);
            FamilyNotice(access, "fishing-research-unlocked");
            return true;
        }
        finally { _busyFamilyStations.Remove(station); }
    }

    private void FamilyNotice(FamilyAccess scope, LocId message)
    {
        if (AttachedSession(scope.Actor, scope.Session))
            _familyPopup.PopupEntity(Loc.GetString(message), scope.Actor, scope.Actor);
    }

    private void OnFamilyVerbs(Entity<FishingWorkbenchComponent> bench, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || !args.CanComplexInteract ||
            !TryCaptureFamily(bench.Owner, args.User, out var access) || _busyFamilyStations.Contains(access.Site.Ledger.Station) ||
            !TryReadFamily(access.Site.Ledger, out _, out var progress) || progress?.Unlocked == true)
            return;

        if (TryNextFamilyReceipt(access.Site.Ledger, progress, out var receipt))
            args.Verbs.Add(new AlternativeVerb
            {
                Text = Loc.GetString("fishing-research-claim-verb"),
                Act = () => TryMintFamilyFragment(access, receipt),
            });
        if (progress is { } current)
        {
            var selected = SelectFamilyInputs(access, current);
            if (selected.Length == FirstFamilyRequired && FamilyInputsCurrent(access, current, selected, false))
                args.Verbs.Add(new AlternativeVerb
                {
                    Text = Loc.GetString("fishing-research-assemble-verb"),
                    Act = () => TryAssembleFamily(access, current, selected),
                });
        }
    }

    private void OnFamilyExamine(Entity<FishingWorkbenchComponent> bench, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange || !TryFamilySite(bench.Owner, out var site) ||
            !TryReadFamily(site.Ledger, out _, out var progress) ||
            !TryGetFirstEligibleReceipts(site.Ledger.Station, out var receipts))
            return;
        if (progress?.Unlocked == true)
            args.PushMarkup(Loc.GetString("fishing-research-status-unlocked"));
        else
        {
            var claimed = progress?.Claims.Count ?? 0;
            var originals = progress == null ? 0 : progress.Claims.Values.Count(fragment =>
                OriginalFragment(progress, fragment, false) && OriginalFamilyItem(fragment.Item, FirstFragmentId));
            args.PushMarkup(Loc.GetString("fishing-research-status-locked", ("available", receipts.Length - claimed),
                ("originals", originals), ("required", FirstFamilyRequired)));
            if (progress != null && progress.Blueprints.Values.Any(blueprint =>
                CurrentBlueprintHistory(progress, blueprint) && OriginalFamilyItem(blueprint.Item, FirstBlueprintId)))
                args.PushMarkup(Loc.GetString("fishing-research-status-blueprint-ready"));
        }
    }

    private bool FamilyRecipesAt(EntityUid bench, bool includeUnavailable)
        => TryFamilySite(bench, out var site) && TryReadFamily(site.Ledger, out _, out var progress) &&
           (includeUnavailable || progress?.Unlocked == true);

    internal bool FirstFamilyAllowsRecipe(EntityUid bench, LatheRecipePrototype recipe)
        => !FirstFamilyRecipes.Contains(recipe.ID) || FamilyRecipesAt(bench, false) &&
           _prototypes.TryIndex<LatheRecipePrototype>(recipe.ID, out var current) && ReferenceEquals(current, recipe);

    private void OnFamilyRecipes(EntityUid bench, FishingWorkbenchComponent component, LatheGetRecipesEvent args)
    {
        if (args.Lathe != bench || !FamilyRecipesAt(bench, args.GetUnavailable))
            return;
        foreach (var id in FirstFamilyRecipes)
            args.Recipes.Add(id);
    }

    // Ordinary research databases, generic blueprints and emag may have already supplied
    // an ID; this final deny-only pass removes every F1 recipe outside its own authority.
    private void OnFamilyFilter(EntityUid uid, LatheComponent component, LatheFilterRecipesEvent args)
    {
        if (uid != args.Lathe || FamilyRecipesAt(uid, args.GetUnavailable))
            return;
        foreach (var id in FirstFamilyRecipes)
            args.Deny(id);
    }

    private void OnFamilyQueueGuard(EntityUid uid, LatheComponent component, ref BeforeLatheQueueEvent args)
    {
        if (FirstFamilyRecipes.Contains(args.Recipe.ID) &&
            (!FirstFamilyAllowsRecipe(uid, args.Recipe) || !_familyWorkbench.CanOperate(uid)))
            args.Cancelled = true;
    }

    private void RefreshFamilyViews(FamilyProgress progress)
    {
        foreach (var bench in _benchSites.Keys.ToArray())
        {
            if (!TryFamilySite(bench, out var site) || !ReferenceEquals(site.Ledger, progress.Ledger) ||
                !FamilyRecipesAt(bench, false))
                continue;
            _familyMaterials.UpdateMaterialWhitelist(bench);
            if (FamilyRecipesAt(bench, false))
                _familyLathe.UpdateUserInterfaceState(bench);
        }
    }
}
