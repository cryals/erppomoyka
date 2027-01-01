#nullable enable

using System.Linq;
using Content.Arcane.Server.Fishing.Workbench;
using Content.Arcane.Shared.Bitrunning.Components;
using Content.Arcane.Shared.Fishing.Workbench;
using Content.Server.GameTicking;
using Content.Server.Lathe;
using Content.Server.Station.Systems;
using Content.Shared.GameTicking;
using Content.Shared.Lathe;
using Content.Shared.Research.Prototypes;
using Content.Shared.Station;
using Content.Shared.Station.Components;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._Arcane.Fishing;

/// <summary>
/// Real station/round/bench lifecycle only. Authored F1 exists, but no fixture family,
/// manual registration, receipt, blueprint, recipe grant, or seeded research.
/// </summary>
[NonParallelizable]
public sealed class FishingResearchLifecycleTest : GameTest
{
    public override PoolSettings PoolSettings => new()
    {
        Connected = true, InLobby = true, DummyTicker = false, Fresh = true, Destructive = true,
        Map = PoolManager.TestMap,
    };

    [Test]
    public async Task NativeInitialAndLateStationsOwnIndependentDormantLedgersAndSitesUntilRoundReset()
    {
        var ticker = SEntMan.System<ServerGameTicker>();
        var stations = SEntMan.System<ServerStationSystem>();
        var lifecycle = SEntMan.System<FishingResearchLifecycleSystem>();
        var maps = SEntMan.System<SharedMapSystem>();
        var transform = SEntMan.System<SharedTransformSystem>();
        EntityUid initialStation = default, initialGrid = default, initialBench = default;
        EntityUid lateStation = default, lateGrid = default, lateBench = default;
        EntityUid borrowedGrid = default, borrowedBench = default, rawStation = default, rawBench = default;
        FishingResearchRegistrationSnapshot initial = default, late = default;
        FishingResearchWorkbenchSnapshot oldSite = default, newSite = default;
        var round = 0;
        var restarted = false;

        try
        {
            await Server.WaitAssertion(() =>
            {
                Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.PreRoundLobby));
                Assert.That(ticker.ReadyPlayerCount(), Is.Zero);
                Assert.That(ServerSession!.AttachedEntity, Is.Null);
                AssertDormant();

                // InitializeNewStation performs actual StationPostInit after OwnedGrids;
                // there is deliberately no fishing bench or research setup.
                initialGrid = CreateGrid();
                initialStation = stations.InitializeNewStation(Config(), [initialGrid], "Initial lifecycle QA");
                Assert.That(SComp<StationDataComponent>(initialStation).OwnedGrids, Does.Contain(initialGrid));
                Assert.That(lifecycle.TryGetStationRegistration(initialStation, out _), Is.False);
                Assert.That(SEntMan.HasComponent<FishingResearchStationLedgerComponent>(initialStation), Is.False);

                ticker.Paused = false;
                ticker.SetGamePreset("sandbox");
                ticker.StartRound(force: true);
                Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.InRound));
                round = ticker.RoundId;
                Assert.That(round, Is.GreaterThan(0));
                Assert.That(lifecycle.TryGetStationRunReceipts(initialStation,out var initialHistory),Is.True);
                Assert.That(initialHistory,Is.Empty);
                Assert.That(lifecycle.TryGetStationRegistration(initialStation, out initial), Is.True,
                    "The actual round lifecycle registers a station before its first bench exists.");
                Assert.That(initial.Station, Is.EqualTo(initialStation));
                Assert.That(initial.RoundId, Is.EqualTo(round));
                Assert.That(initial.Revision, Is.EqualTo(1));
            });
            await Pair.RunTicksSync(2);

            await Server.WaitAssertion(() =>
            {
                initialBench = SSpawnAtPosition("ArcaneFishingWorkbench", At(initialGrid));
                Assert.That(SComp<TransformComponent>(initialBench).Anchored, Is.True);
                Assert.That(lifecycle.TryGetWorkbenchRegistration(initialBench, out oldSite), Is.True);
                Assert.That(oldSite.Station, Is.EqualTo(initialStation));
                Assert.That(oldSite.Grid, Is.EqualTo(initialGrid));
                Assert.That(oldSite.RoundId, Is.EqualTo(round));
                Assert.That(oldSite.LedgerRevision, Is.EqualTo(initial.Revision));
                Assert.That(oldSite.SiteGeneration, Is.GreaterThan(0));
                Assert.That(lifecycle.TryGetWorkbenchRegistration(initialBench, out var same), Is.True);
                Assert.That(same, Is.EqualTo(oldSite));

                // Actual native anchor transitions, no forced transform field edits.
                transform.Unanchor(initialBench);
                Assert.That(SComp<TransformComponent>(initialBench).Anchored, Is.False);
                Assert.That(lifecycle.TryGetWorkbenchRegistration(initialBench, out _), Is.False);
                Assert.That(lifecycle.TryGetStationRegistration(initialStation, out var withoutBench), Is.True);
                Assert.That(withoutBench, Is.EqualTo(initial));
                Assert.That(transform.AnchorEntity(initialBench), Is.True);
                Assert.That(lifecycle.TryGetWorkbenchRegistration(initialBench, out newSite), Is.True);
                Assert.That(newSite.Station, Is.EqualTo(initialStation));
                Assert.That(newSite.LedgerRevision, Is.EqualTo(initial.Revision));
                Assert.That(newSite.SiteGeneration, Is.GreaterThan(oldSite.SiteGeneration));

                // A native late station can be initialized before it gains an owned grid.
                lateStation = stations.InitializeNewStation(Config(), Array.Empty<EntityUid>(), "Late lifecycle QA");
                Assert.That(lifecycle.TryGetStationRegistration(lateStation, out _), Is.False);
                lateGrid = CreateGrid();
                stations.AddGridToStation(lateStation, lateGrid, owned: true);
                Assert.That(lifecycle.TryGetStationRegistration(lateStation, out late), Is.True);
                Assert.That(late.Station, Is.EqualTo(lateStation).And.Not.EqualTo(initialStation));
                Assert.That(late.RoundId, Is.EqualTo(round));
                Assert.That(late.Revision, Is.EqualTo(1));
                lateBench = SSpawnAtPosition("ArcaneFishingWorkbench", At(lateGrid));
                Assert.That(lifecycle.TryGetWorkbenchRegistration(lateBench, out var lateSite), Is.True);
                Assert.That(lateSite.Station, Is.EqualTo(lateStation));
                Assert.That(lateSite.Grid, Is.EqualTo(lateGrid));
                Assert.That(lifecycle.TryGetStationRegistration(initialStation, out var afterLate), Is.True);
                Assert.That(afterLate, Is.EqualTo(initial));

                // Borrowed/unowned grid is not a research site even though GetOwningStation returns the station.
                borrowedGrid = CreateGrid();
                stations.AddGridToStation(lateStation, borrowedGrid, owned: false);
                borrowedBench = SSpawnAtPosition("ArcaneFishingWorkbench", At(borrowedGrid));
                Assert.That(stations.GetOwningStation(borrowedBench), Is.EqualTo(lateStation));
                Assert.That(SComp<StationDataComponent>(lateStation).Grids, Does.Contain(borrowedGrid));
                Assert.That(SComp<StationDataComponent>(lateStation).OwnedGrids, Does.Not.Contain(borrowedGrid));
                Assert.That(lifecycle.TryGetWorkbenchRegistration(borrowedBench, out _), Is.False);

                stations.RemoveGridFromStation(lateStation, borrowedGrid);
                stations.AddGridToStation(lateStation, borrowedGrid, owned: true);
                Assert.That(lifecycle.TryGetWorkbenchRegistration(borrowedBench, out var ownedSite), Is.True);
                Assert.That(ownedSite.Station, Is.EqualTo(lateStation));
                Assert.That(ownedSite.LedgerRevision, Is.EqualTo(late.Revision));
                stations.RemoveGridFromStation(lateStation, borrowedGrid);
                Assert.That(lifecycle.TryGetWorkbenchRegistration(borrowedBench, out _), Is.False);
                Assert.That(lifecycle.TryGetStationRegistration(lateStation, out var remaining), Is.True);
                Assert.That(remaining, Is.EqualTo(late));

                // Raw StationData startup and a physically owned grid do not substitute for
                // actual native StationPostInit. This is a negative, not fixture registration.
                var rawGrid = CreateGrid();
                rawStation = SSpawnAtPosition(null, At(rawGrid));
                SEntMan.EnsureComponent<StationDataComponent>(rawStation);
                stations.AddGridToStation(rawStation, rawGrid, owned: true);
                rawBench = SSpawnAtPosition("ArcaneFishingWorkbench", At(rawGrid, 1));
                Assert.That(stations.GetOwningStation(rawBench), Is.EqualTo(rawStation));
                Assert.That(lifecycle.TryGetStationRegistration(rawStation, out _), Is.False);
                Assert.That(lifecycle.TryGetStationRunReceipts(rawStation,out var rawHistory),Is.False);
                Assert.That(rawHistory,Is.Empty);
                Assert.That(lifecycle.TryGetRunReceiptProgress(rawStation,out _),Is.False);
                Assert.That(lifecycle.TryGetStationRunReceipts(initialStation,out var initialHistory),Is.True);
                Assert.That(initialHistory,Is.Empty);
                Assert.That(lifecycle.TryGetStationRunReceipts(lateStation,out var lateHistory),Is.True);
                Assert.That(lateHistory,Is.Empty);
                Assert.That(lifecycle.TryGetWorkbenchRegistration(rawBench, out _), Is.False);

                // Runtime domain marker invalidates a real site while present; no read creates a grant.
                SEntMan.EnsureComponent<BitrunningDomainRuntimeComponent>(initialBench);
                Assert.That(lifecycle.TryGetWorkbenchRegistration(initialBench, out _), Is.False);
                SEntMan.RemoveComponent<BitrunningDomainRuntimeComponent>(initialBench);
                transform.Unanchor(initialBench);
                Assert.That(transform.AnchorEntity(initialBench), Is.True);
                Assert.That(lifecycle.TryGetWorkbenchRegistration(initialBench, out var revalidated), Is.True);
                Assert.That(revalidated.Station, Is.EqualTo(initialStation));
                Assert.That(revalidated.SiteGeneration, Is.GreaterThan(newSite.SiteGeneration));

                // Ordinary R&D keeps its exact eight advanced designs. The four F1 designs are
                // a separate earned station family, not a generic technology unlock. All eighteen
                // remain physical bench capabilities (including stock whitelist purposes).
                string[] starter = ["ArcaneFishingRig", "ArcaneFishingBodyWood", "ArcaneFishingTackleReelOpenSpin",
                    "ArcaneFishingTackleLineMono", "ArcaneFishingTackleHookBarbed", "ArcaneFishingTackleFloatPear"];
                string[] ordinary = ["ArcaneFishingTackleReelFineSpin", "ArcaneFishingTackleLineBraid",
                    "ArcaneFishingBodyFeeder", "ArcaneFishingBodyUltralight", "ArcaneFishingTackleCastingSpoonSilver7g",
                    "ArcaneFishingBodyReinforced", "ArcaneFishingTackleReelLowCast", "ArcaneFishingTackleLineFluorocarbon"];
                string[] managed = ["ArcaneFishingBodyFloatTele", "ArcaneFishingTackleReelRearSpin",
                    "ArcaneFishingTackleLineMono018", "ArcaneFishingTackleFloatPencil"];
                var technology = SProtoMan.Index<TechnologyPrototype>("FishingEquipAdv");
                Assert.That(technology.RecipeUnlocks.Select(id => id.Id), Is.EquivalentTo(ordinary));
                Assert.That(FishingResearchLifecycleSystem.FirstFamilyRecipes, Is.EquivalentTo(managed));
                var latheSystem = SEntMan.System<LatheSystem>();
                foreach (var bench in new[] { initialBench, lateBench, rawBench })
                {
                    var component = SComp<LatheComponent>(bench);
                    Assert.That(latheSystem.GetAllPossibleRecipes(component).Select(id => id.Id),
                        Is.EquivalentTo(starter.Concat(ordinary).Concat(managed)));
                    // The unavailable=true list is the material-whitelist capability query. Unlike
                    // the UI/queue list, a registered station bench can include its still-locked F1
                    // material needs. The raw/unregistered site must not even expose that family.
                    var capability = bench == rawBench ? starter.Concat(ordinary) : starter.Concat(ordinary).Concat(managed);
                    Assert.That(latheSystem.GetAvailableRecipes(bench, component, getUnavailable: true).Select(id => id.Id),
                        Is.EquivalentTo(capability));
                    // These isolated lifecycle benches have no linked R&D or researched recipes.
                    // Station registration itself does not grant starter/ordinary or F1 recipes.
                    var actionable = latheSystem.GetAvailableRecipes(bench, component).Select(id => id.Id).ToArray();
                    Assert.That(actionable, Is.Empty);
                    foreach (var id in managed)
                        Assert.That(lifecycle.FirstFamilyAllowsRecipe(bench, SProtoMan.Index<LatheRecipePrototype>(id)), Is.False,
                            $"Registration or a material-whitelist lookup must not grant {id} at {bench}.");
                }
                AssertDormant();
            });

            await Server.WaitAssertion(() =>
            {
                // Both stations and real sites are valid immediately before native cleanup.
                Assert.That(lifecycle.TryGetWorkbenchRegistration(initialBench, out _), Is.True);
                Assert.That(lifecycle.TryGetWorkbenchRegistration(lateBench, out _), Is.True);
                ticker.RestartRound();
                restarted = true;
            });
            await Pair.RunTicksSync(8);
            await Server.WaitAssertion(() =>
            {
                Assert.That(ticker.RoundId, Is.Not.EqualTo(round));
                Assert.That(lifecycle.TryGetStationRegistration(initialStation, out _), Is.False);
                Assert.That(lifecycle.TryGetStationRegistration(lateStation, out _), Is.False);
                Assert.That(lifecycle.TryGetStationRegistration(rawStation, out _), Is.False);
                Assert.That(lifecycle.TryGetStationRunReceipts(initialStation,out var oldInitial),Is.False);
                Assert.That(lifecycle.TryGetStationRunReceipts(lateStation,out var oldLate),Is.False);
                Assert.That(oldInitial,Is.Empty);
                Assert.That(oldLate,Is.Empty);
                Assert.That(lifecycle.TryGetWorkbenchRegistration(initialBench, out _), Is.False);
                Assert.That(lifecycle.TryGetWorkbenchRegistration(lateBench, out _), Is.False);
                Assert.That(lifecycle.TryGetWorkbenchRegistration(borrowedBench, out _), Is.False);
                Assert.That(lifecycle.TryGetWorkbenchRegistration(rawBench, out _), Is.False);
                Assert.That(SEntMan.Deleted(initialStation), Is.True);
                Assert.That(SEntMan.Deleted(lateStation), Is.True);
                AssertDormant();
            });
        }
        finally
        {
            if (!restarted)
                await Server.WaitPost(() => ticker.RestartRound());
        }

        void AssertFamilyDefinedButNotGranted()
        {
            Assert.That(lifecycle.TryGetConfiguredFirstFamily(out var family), Is.True);
            Assert.That(family.RequiredDistinctReceipts, Is.EqualTo(10));
            Assert.That(family.Recipes.Select(x => x.Id), Is.EqualTo(FishingResearchLifecycleSystem.FirstFamilyRecipes));
            Assert.That(SProtoMan.TryIndex<FishingStationResearchFamilyPrototype>(FishingResearchLifecycleSystem.FirstFamilyId, out var authored), Is.True);
            Assert.That(authored, Is.SameAs(family));
            Assert.That(SProtoMan.TryIndex<EntityPrototype>(FishingResearchLifecycleSystem.FirstFragmentId, out _), Is.True);
            Assert.That(SProtoMan.TryIndex<EntityPrototype>(FishingResearchLifecycleSystem.FirstBlueprintId, out _), Is.True);

            // Authored prototypes are not issued originals. No player in these lifecycle/
            // account phases has claimed a fragment or applied an earned blueprint.
            var artifacts = SEntMan.AllEntityQueryEnumerator<MetaDataComponent>();
            while (artifacts.MoveNext(out var artifact, out var metadata))
                Assert.That(metadata.EntityPrototype?.ID is FishingResearchLifecycleSystem.FirstFragmentId or FishingResearchLifecycleSystem.FirstBlueprintId,
                    Is.False, $"Unexpected physical research artifact: {artifact}");

            var lathes = SEntMan.AllEntityQueryEnumerator<LatheComponent>();
            var latheSystem = SEntMan.System<LatheSystem>();
            while (lathes.MoveNext(out var lathe, out var component))
                if (!SEntMan.IsQueuedForDeletion(lathe))
                    Assert.That(latheSystem.GetAvailableRecipes(lathe, component).Any(x => FishingResearchLifecycleSystem.FirstFamilyRecipes.Contains(x.Id)),
                        Is.False, $"F1 recipe available without the original blueprint: {lathe}");
        }

        void AssertDormant()
        {
            AssertFamilyDefinedButNotGranted();
        }

        StationConfig Config() => new()
        {
            StationPrototype = "TestStation", StationComponentOverrides = new(),
        };

        EntityUid CreateGrid()
        {
            maps.CreateMap(out var mapId, runMapInit: true);
            var grid = maps.CreateGridEntity(mapId);
            var tile = new Tile(Server.ResolveDependency<ITileDefinitionManager>()["Plating"].TileId);
            var cells = new List<(Vector2i, Tile)>();
            for (var x = -2; x <= 2; x++)
            for (var y = -2; y <= 2; y++)
                cells.Add((new Vector2i(x, y), tile));
            maps.SetTiles(grid.Owner, grid.Comp, cells);
            return grid.Owner;
        }

        EntityCoordinates At(EntityUid grid, int x = 0) => new(grid, new Vector2(x + 0.5f, 0.5f));
    }
}
