using System.Linq;
using Content.Arcane.Server.Fishing;
using Content.Arcane.Shared.Bitrunning;
using Content.Arcane.Shared.Bitrunning.Components;
using Content.Arcane.Shared.Bitrunning.Prototypes;
using Content.Arcane.Shared.Fishing.Workbench;
using Content.Goobstation.Shared.Fishing.Components;
using Content.Server.Cargo.Components;
using Content.Server.Construction.Components;
using Content.Server.GameTicking;
using Content.Server.Research.Disk;
using Content.Server.Station.Events;
using Content.Server.Station.Systems;
using Content.Shared.GameTicking;
using Content.Shared.Item;
using Content.Shared.Lathe;
using Content.Shared.Materials;
using Content.Shared.Research.Components;
using Content.Shared.Research.Prototypes;
using Content.Shared.Research.TechnologyDisk.Components;
using Content.Shared.Stacks;
using Content.Shared.Station.Components;
using Content.Shared.Station.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Map.Components;

namespace Content.Arcane.Server.Fishing.Workbench;

/// <summary>
/// Unsaved station-local registration witness. Its existence alone is not authority.
/// Only the lifecycle system's exact live object registration is recognized.
/// </summary>
[RegisterComponent, UnsavedComponent, Access(typeof(FishingResearchLifecycleSystem))]
public sealed partial class FishingResearchStationLedgerComponent : Component
{
    internal int RoundId;
    internal ulong Revision;
}

internal readonly record struct FishingResearchRegistrationSnapshot(EntityUid Station, int RoundId, ulong Revision);

internal readonly record struct FishingResearchWorkbenchSnapshot(EntityUid Bench, EntityUid Station,
    EntityUid Grid, EntityUid Map, int RoundId, ulong LedgerRevision, ulong SiteGeneration);

/// <summary>
/// Registers real ordinary stations and their physical bench sites independently of players and
/// bench construction. First-family research uses the same station and exact native receipt authority.
/// </summary>
public sealed partial class FishingResearchLifecycleSystem : EntitySystem
{
    internal const string FirstFamilyId = "ArcaneFishingStationTechnologyF1";
    internal const string FirstFragmentId = "ArcaneFishingResearchFragmentF1";
    internal const string FirstBlueprintId = "ArcaneFishingResearchBlueprintF1";
    private const string WorkbenchPrototypeId = "ArcaneFishingWorkbench";

    internal static readonly IReadOnlyList<string> FirstFamilyRecipes = FishingWorkbenchResearchCatalogue.MudwaterRecipes;

    [Dependency] private ServerGameTicker _ticker = default!;
    [Dependency] private StationSystem _stations = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;

    // StationPostInit is the native witness after owned grids have been installed.
    // StationData startup or a bench read must never establish this registration.
    private readonly Dictionary<EntityUid, StationDataComponent> _initializedStations = new();
    private readonly Dictionary<EntityUid, StationLedger> _stationLedgers = new();
    private readonly HashSet<(int Round, EntityUid Station)> _stationReservations = new();
    private readonly Dictionary<EntityUid, BenchSite> _benchSites = new();
    private int _currentRound;
    private ulong _nextSiteGeneration;

    private sealed record StationLedger(EntityUid Station, StationDataComponent Data,
        FishingResearchStationLedgerComponent Marker, int Round);
    private sealed record BenchSite(EntityUid Bench, EntityUid Grid, EntityUid Map,
        FishingWorkbenchComponent Workbench, MachineComponent Machine, LatheComponent Lathe,
        StationLedger Ledger, ulong Generation);

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<StationPostInitEvent>(OnStationPostInit);
        SubscribeLocalEvent<GameRunLevelChangedEvent>(OnRoundLevelChanged);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundCleanup);
        SubscribeLocalEvent<StationGridAddedEvent>(OnStationGridAdded);
        SubscribeLocalEvent<StationGridRemovedEvent>(OnStationGridRemoved);
        SubscribeLocalEvent<FishingResearchStationLedgerComponent, ComponentShutdown>(OnLedgerShutdown);
        SubscribeLocalEvent<FishingWorkbenchComponent, ComponentStartup>(OnWorkbenchStartup);
        SubscribeLocalEvent<FishingWorkbenchComponent, MapInitEvent>(OnWorkbenchMapInit);
        SubscribeLocalEvent<FishingWorkbenchComponent, AnchorStateChangedEvent>(OnWorkbenchAnchorChanged);
        SubscribeLocalEvent<FishingWorkbenchComponent, ComponentShutdown>(OnWorkbenchShutdown);
        InitializeRunReceipts();
        InitializeFirstEligibility();
        InitializeFirstFamily();
    }

    private bool Alive(EntityUid uid)
        => uid.IsValid() && !TerminatingOrDeleted(uid) && !EntityManager.IsQueuedForDeletion(uid);

    private bool DomainMarked(EntityUid uid)
        => HasComp<BitrunningDomainRuntimeComponent>(uid) || HasComp<AvatarConnectionComponent>(uid);

    private bool IsRoundCurrent(int round)
        => round > 0 && _currentRound == round && _ticker.RoundId == round &&
           _ticker.RunLevel == GameRunLevel.InRound;

    private bool InitializedStationCurrent(EntityUid station, StationDataComponent data)
        => Alive(station) && !DomainMarked(station) &&
           _initializedStations.TryGetValue(station, out var initialized) && ReferenceEquals(initialized, data) &&
           TryComp<StationDataComponent>(station, out var actual) && ReferenceEquals(actual, data);

    private bool TryGetOwnedGrid(EntityUid station, StationDataComponent data, EntityUid grid, out EntityUid map)
    {
        map = default;
        if (!InitializedStationCurrent(station, data) || !Alive(grid) || DomainMarked(grid) ||
            !ContainsStationMember(data, grid) || !data.OwnedGrids.Contains(grid) ||
            !HasComp<MapGridComponent>(grid) ||
            !TryComp<StationMemberComponent>(grid, out var member) || member.Station != station ||
            _stations.GetOwningStation(grid) != station ||
            Transform(grid).MapUid is not { } actualMap || !Alive(actualMap) ||
            !HasComp<MapComponent>(actualMap) || DomainMarked(actualMap))
            return false;

        map = actualMap;
        return true;
    }

    private static bool ContainsStationMember(StationDataComponent data, EntityUid grid)
    {
        foreach (var member in data.Grids)
        {
            if (member == grid)
                return true;
        }

        return false;
    }

    private bool HasOwnedGrid(EntityUid station, StationDataComponent data)
    {
        foreach (var grid in data.OwnedGrids)
        {
            if (TryGetOwnedGrid(station, data, grid, out _))
                return true;
        }

        return false;
    }

    private void OnStationPostInit(ref StationPostInitEvent args)
    {
        var station = args.Station.Owner;
        var data = args.Station.Comp;
        if (!Alive(station) || DomainMarked(station) ||
            !TryComp<StationDataComponent>(station, out var actual) || !ReferenceEquals(actual, data))
            return;

        if (!_initializedStations.TryAdd(station, data) &&
            (!_initializedStations.TryGetValue(station, out var prior) || !ReferenceEquals(prior, data)))
            return;

        ReconcileStation(station, data);
        foreach (var grid in data.OwnedGrids.ToArray())
            ReconcileBenches(grid);
    }

    private void OnRoundLevelChanged(GameRunLevelChangedEvent args)
    {
        if (args.New != GameRunLevel.InRound || _ticker.RoundId <= 0)
        {
            _currentRound = 0;
            ClearPendingRunReceipts();
            BlockPendingFirstEligibility();
            return;
        }

        _currentRound = _ticker.RoundId;
        foreach (var (station, data) in _initializedStations.ToArray())
            ReconcileStation(station, data);

        ReconcileBenches();
    }

    private void OnStationGridAdded(StationGridAddedEvent args)
    {
        // This broadcast occurs before StationPostInit during native station creation.
        // A raw StationData component plus AddGridToStation is not a trusted post-init.
        if (!_initializedStations.TryGetValue(args.Station, out var data))
            return;

        ReconcileStation(args.Station, data);
        ReconcileBenches(args.GridId);
    }

    private void OnStationGridRemoved(StationGridRemovedEvent args)
    {
        InvalidateReceiptGrid(args.Station, args.GridId);
        BlockStationFirstEligibility(args.Station, args.GridId);
        foreach (var (bench, site) in _benchSites.ToArray())
        {
            if (site.Grid == args.GridId && site.Ledger.Station == args.Station)
                _benchSites.Remove(bench);
        }

        // A temporarily removed grid invalidates its sites, not the station ledger.
    }

    private void ReconcileStation(EntityUid station, StationDataComponent data)
    {
        var round = _currentRound;
        if (!IsRoundCurrent(round) || !InitializedStationCurrent(station, data) ||
            !HasOwnedGrid(station, data) || _stationLedgers.ContainsKey(station) ||
            HasComp<FishingResearchStationLedgerComponent>(station) ||
            !_stationReservations.Add((round, station)))
            return;

        // Reserve before component startup. Reentrant or failed registration may not create
        // another ledger in this round; a raw unsaved component is not a replacement.
        var marker = AddComp<FishingResearchStationLedgerComponent>(station);
        if (!IsRoundCurrent(round) || !InitializedStationCurrent(station, data) ||
            !HasOwnedGrid(station, data) ||
            !TryComp<FishingResearchStationLedgerComponent>(station, out var current) ||
            !ReferenceEquals(marker, current))
            return;

        marker.RoundId = round;
        marker.Revision = 1;
        _stationLedgers.Add(station, new StationLedger(station, data, marker, round));
    }

    private bool TryGetLedger(EntityUid station, out StationLedger ledger)
    {
        ledger = default!;
        if (!_stationLedgers.TryGetValue(station, out var registered) ||
            !IsRoundCurrent(registered.Round) || !InitializedStationCurrent(station, registered.Data) ||
            !HasOwnedGrid(station, registered.Data) ||
            !_stationReservations.Contains((registered.Round, station)) ||
            !TryComp<FishingResearchStationLedgerComponent>(station, out var current) ||
            !ReferenceEquals(current, registered.Marker) || current.RoundId != registered.Round ||
            current.Revision == 0)
            return false;

        ledger = registered;
        return true;
    }

    private void OnLedgerShutdown(Entity<FishingResearchStationLedgerComponent> station, ref ComponentShutdown args)
    {
        if (!_stationLedgers.TryGetValue(station.Owner, out var current) ||
            !ReferenceEquals(current.Marker, station.Comp))
            return;

        _stationLedgers.Remove(station.Owner);
        RemoveStationReceipts(station.Owner);
        BlockStationFirstEligibility(station.Owner);
        foreach (var (bench, site) in _benchSites.ToArray())
        {
            if (ReferenceEquals(site.Ledger, current))
                _benchSites.Remove(bench);
        }
    }

    private bool TryReadBench(EntityUid bench, out StationLedger ledger, out EntityUid grid, out EntityUid map,
        out FishingWorkbenchComponent workbench, out MachineComponent machine, out LatheComponent lathe)
    {
        ledger = default!;
        grid = default;
        map = default;
        workbench = default!;
        machine = default!;
        lathe = default!;
        if (!Alive(bench) || DomainMarked(bench) || MetaData(bench).EntityPrototype?.ID != WorkbenchPrototypeId ||
            !TryComp<FishingWorkbenchComponent>(bench, out var actualWorkbench) ||
            !TryComp<MachineComponent>(bench, out var actualMachine) ||
            !TryComp<LatheComponent>(bench, out var actualLathe) ||
            _containers.TryGetContainingContainer(bench, out _))
            return false;

        var xform = Transform(bench);
        if (!xform.Anchored || xform.GridUid is not { } actualGrid ||
            xform.ParentUid != actualGrid || xform.MapUid is not { } actualMap ||
            !TryComp<StationMemberComponent>(actualGrid, out var member) ||
            !TryGetLedger(member.Station, out var actualLedger) ||
            !TryGetOwnedGrid(member.Station, actualLedger.Data, actualGrid, out var owningMap) ||
            owningMap != actualMap || _stations.GetOwningStation(bench) != member.Station)
            return false;

        ledger = actualLedger;
        grid = actualGrid;
        map = actualMap;
        workbench = actualWorkbench;
        machine = actualMachine;
        lathe = actualLathe;
        return true;
    }

    private static bool SameSite(BenchSite site, StationLedger ledger, EntityUid grid, EntityUid map,
        FishingWorkbenchComponent workbench, MachineComponent machine, LatheComponent lathe)
        => ReferenceEquals(site.Ledger, ledger) && site.Grid == grid && site.Map == map &&
           ReferenceEquals(site.Workbench, workbench) && ReferenceEquals(site.Machine, machine) &&
           ReferenceEquals(site.Lathe, lathe);

    private void ReconcileBench(EntityUid bench)
    {
        if (!TryReadBench(bench, out var ledger, out var grid, out var map, out var workbench, out var machine, out var lathe))
        {
            _benchSites.Remove(bench);
            return;
        }

        if (_benchSites.TryGetValue(bench, out var existing) &&
            SameSite(existing, ledger, grid, map, workbench, machine, lathe))
            return;

        // New physical anchoring/membership gets a distinct site generation. A stale
        // same-bench reference after movement cannot denote the new site.
        _benchSites[bench] = new BenchSite(bench, grid, map, workbench, machine, lathe, ledger,
            checked(++_nextSiteGeneration));
    }

    private void ReconcileBenches(EntityUid? grid = null)
    {
        if (!IsRoundCurrent(_currentRound))
            return;

        var query = AllEntityQuery<FishingWorkbenchComponent>();
        while (query.MoveNext(out var bench, out _))
        {
            if (grid == null || Transform(bench).GridUid == grid)
                ReconcileBench(bench);
        }
    }

    private void OnWorkbenchStartup(Entity<FishingWorkbenchComponent> bench, ref ComponentStartup args)
        => ReconcileBench(bench.Owner);

    private void OnWorkbenchMapInit(Entity<FishingWorkbenchComponent> bench, ref MapInitEvent args)
        => ReconcileBench(bench.Owner);

    private void OnWorkbenchAnchorChanged(Entity<FishingWorkbenchComponent> bench, ref AnchorStateChangedEvent args)
    {
        if (!args.Anchored)
            _benchSites.Remove(bench.Owner);
        else
            ReconcileBench(bench.Owner);
    }

    private void OnWorkbenchShutdown(Entity<FishingWorkbenchComponent> bench, ref ComponentShutdown args)
    {
        if (_benchSites.TryGetValue(bench.Owner, out var site) && ReferenceEquals(site.Workbench, bench.Comp))
            _benchSites.Remove(bench.Owner);
    }

    private void OnRoundCleanup(RoundRestartCleanupEvent args)
    {
        _currentRound = 0;
        _initializedStations.Clear();
        _stationLedgers.Clear();
        _stationReservations.Clear();
        _benchSites.Clear();
        _nextSiteGeneration = 0;
        ClearRunReceiptHistory();
        _firstEligibility.Clear();
        _familyProgress.Clear();
        // The native round cleanup subsequently flushes all station/bench entities.
    }

    /// <summary>
    /// Returns only a currently registered ordinary station; never initializes one.
    /// </summary>
    internal bool TryGetStationRegistration(EntityUid station, out FishingResearchRegistrationSnapshot snapshot)
    {
        snapshot = default;
        if (!TryGetLedger(station, out var ledger))
            return false;

        snapshot = new FishingResearchRegistrationSnapshot(station, ledger.Round, ledger.Marker.Revision);
        return true;
    }

    /// <summary>
    /// Returns exact current physical site metadata, not operation or recipe permission.
    /// </summary>
    internal bool TryGetWorkbenchRegistration(EntityUid bench, out FishingResearchWorkbenchSnapshot snapshot)
    {
        snapshot = default;
        if (!_benchSites.TryGetValue(bench, out var site) ||
            !TryReadBench(bench, out var ledger, out var grid, out var map, out var workbench, out var machine, out var lathe) ||
            !SameSite(site, ledger, grid, map, workbench, machine, lathe))
            return false;

        snapshot = new FishingResearchWorkbenchSnapshot(bench, ledger.Station, grid, map, ledger.Round,
            ledger.Marker.Revision, site.Generation);
        return true;
    }

    /// <summary>
    /// Reads the authored F1 schema only when exactly valid. Reading it grants no recipe or station progress.
    /// </summary>
    internal bool TryGetConfiguredFirstFamily(out FishingStationResearchFamilyPrototype definition)
    {
        definition = default!;
        if (!_prototypes.TryIndex<FishingStationResearchFamilyPrototype>(FirstFamilyId, out var family) ||
            family.RequiredDistinctReceipts != FirstFamilyRequired ||
            !family.Recipes.Select(x => x.Id).SequenceEqual(FirstFamilyRecipes) ||
            family.Domain.Id != MudwaterLoanerRuntimeComponent.Domain ||
            family.Fragment.Id != FirstFragmentId || family.Blueprint.Id != FirstBlueprintId ||
            !_prototypes.TryIndex<BitrunningVirtualDomainPrototype>(family.Domain.Id, out var domain) ||
            !domain.IsFishing || domain.Difficulty != BitrunningDifficulty.Peaceful ||
            domain.Cost != 1 || domain.RequiredScannerTier != 1 ||
            domain.ObjectiveType != BitrunningObjectiveType.CatchFish || domain.ObjectiveTarget != 5 ||
            domain.ObjectiveTypePool.Length != 0 || domain.ObjectiveTargetByType.Count != 0 ||
            domain.AutoStopOnObjectiveComplete || domain.MapPath.CanonPath != MudwaterLoanerRuntimeComponent.MapPath ||
            !ValidArtifactSchema(family.Fragment.Id) || !ValidArtifactSchema(family.Blueprint.Id))
            return false;

        foreach (var id in FirstFamilyRecipes)
        {
            if (!_prototypes.TryIndex<LatheRecipePrototype>(id, out var recipe) || recipe.Abstract ||
                recipe.ApplyMaterialDiscount || recipe.ResultReagents != null || recipe.RequiredAlerts != null ||
                recipe.Result?.Id != id)
                return false;

            var steel = id is "ArcaneFishingBodyFloatTele" or "ArcaneFishingTackleReelRearSpin";
            var glass = id == "ArcaneFishingBodyFloatTele";
            if (recipe.Materials.Count != 1 + (steel ? 1 : 0) + (glass ? 1 : 0) ||
                !recipe.Materials.TryGetValue("Plastic", out var plastic) || plastic != 100 ||
                steel && (!recipe.Materials.TryGetValue("Steel", out var steelAmount) || steelAmount != 100) ||
                glass && (!recipe.Materials.TryGetValue("Glass", out var glassAmount) || glassAmount != 100) ||
                recipe.CompleteTime != TimeSpan.FromSeconds(steel ? 4 : 2))
                return false;
        }

        definition = family;
        return true;
    }

    private bool ValidArtifactSchema(string id)
    {
        if (!_prototypes.TryIndex<EntityPrototype>(id, out var prototype) || prototype.Abstract)
            return false;

        var factory = EntityManager.ComponentFactory;
        return prototype.TryComp<ItemComponent>(out _, factory) &&
               !prototype.TryComp<StackComponent>(out _, factory) &&
               !prototype.TryComp<MaterialComponent>(out _, factory) &&
               !prototype.TryComp<BlueprintComponent>(out _, factory) &&
               !prototype.TryComp<TechnologyDiskComponent>(out _, factory) &&
               !prototype.TryComp<ResearchDiskComponent>(out _, factory) &&
               !prototype.TryComp<FishComponent>(out _, factory) &&
               !prototype.TryComp<StaticPriceComponent>(out _, factory);
    }
}
