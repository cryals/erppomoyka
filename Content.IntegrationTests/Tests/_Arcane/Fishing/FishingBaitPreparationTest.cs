// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Arcane.Server.Fishing.Logistics;
using Content.Arcane.Shared.Fishing.Logistics;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.ActionBlocker;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.Components.SolutionManager;
using Content.Shared.Item;
using Content.Shared.Mobs.Systems;
using Content.Shared.Stacks;
using Content.Shared.Wires;
using Robust.Shared.Player;
using Robust.Shared.Audio.Components;
using Robust.Shared.Spawners;
using Content.Shared.Interaction;
using Robust.Shared.Enums;
using Content.Server.Atmos.EntitySystems;
using Content.Shared.Atmos;
using Content.Arcane.Server.Fishing.Preparation;
using Content.Arcane.Server.Fishing.Workbench;
using Content.Arcane.Shared.Bitrunning.Components;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server.Power.Components;
using Content.Server.Kitchen.Components;
using Content.Shared.Kitchen.Components;
using Content.Server.Station.Systems;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.FixedPoint;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Mind;
using Content.Shared.Station.Components;
using Content.Shared.Verbs;
using Robust.Shared.Containers;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._Arcane.Fishing;

/// <summary>
/// Source-only native regression candidate. Call the real alternative verb on a
/// registered station with an attached, mind-owned human, not a helper-only route.
/// </summary>
[TestOf(typeof(FishingBaitPreparationSystem))]
public sealed class FishingBaitPreparationTest : InteractionTest
{
    protected override string PlayerPrototype => "MobHuman";

    private const string VerbKey = "fishing-bait-prepare-dough";
    private const string Bait = "ArcaneFishingBaitDough";
    private const string BreadBait = "ArcaneFishingBaitBread";
    private const string BreadVerbKey = "fishing-bait-prepare-bread";
    private EntityUid _bench;
    private EntityUid _station;
    private EntityUid _rack;
    private EntityUid _apc;

    [Test]
    public async Task ProductionStationFlourAndWaterSlicedToRealBaitAndRackKeepsSameUid()
    {
        await SetupStation();
        var solutions = SEntMan.System<SharedSolutionContainerSystem>();
        var hands = SEntMan.System<SharedHandsSystem>();
        var interaction = SEntMan.System<SharedInteractionSystem>();
        var verbs = SEntMan.System<SharedVerbSystem>();
        var depot = SEntMan.System<FishingDepotSystem>();
        EntityUid dough = default, knife = default;
        HashSet<EntityUid> sliceBefore = [];

        await Server.WaitAssertion(() =>
        {
            var point = SComp<TransformComponent>(SPlayer).Coordinates;
            var flour = SSpawnAtPosition("ReagentContainerFlour", point);
            var water = SSpawnAtPosition("DrinkWaterBottleFull", point);
            var mixer = SSpawnAtPosition("LargeBeaker", point);
            Assert.That(solutions.TryGetSolution(flour, "food", out var flourHolder, out var flourSol), Is.True);
            Assert.That(solutions.TryGetSolution(water, "drink", out var waterHolder, out var waterSol), Is.True);
            Assert.That(solutions.TryGetSolution(mixer, "beaker", out var mixerHolder, out var mixerSol), Is.True);
            Assert.That(flourSol!.Volume, Is.EqualTo((FixedPoint2) 120));
            Assert.That(waterSol!.Volume, Is.EqualTo((FixedPoint2) 60));
            Assert.That(mixerSol!.Volume, Is.EqualTo(FixedPoint2.Zero));
            Assert.That(mixerSol!.AvailableVolume, Is.GreaterThanOrEqualTo((FixedPoint2) 25));
            var preDough = Uids("FoodDough");
            sliceBefore = Uids("FoodDoughSlice");

            // Transfer real source reagents through the native solution API; this runs
            // the existing CreateDough reaction, not a direct spawn or new recipe.
            // The active Trauma partial overrides the upstream ratio to 15 flour and 10 water.
            var flourTaken = solutions.SplitSolution(flourHolder!.Value, (FixedPoint2) 15);
            var waterTaken = solutions.SplitSolution(waterHolder!.Value, (FixedPoint2) 10);
            Assert.That(flourTaken.GetTotalPrototypeQuantity("Flour"), Is.EqualTo((FixedPoint2) 15));
            Assert.That(waterTaken.GetTotalPrototypeQuantity("Water"), Is.EqualTo((FixedPoint2) 10));
            Assert.That(solutions.TryAddSolution(mixerHolder!.Value, flourTaken), Is.True);
            Assert.That(solutions.TryAddSolution(mixerHolder!.Value, waterTaken), Is.True);
            Assert.That(flourSol!.Volume, Is.EqualTo((FixedPoint2) 105));
            Assert.That(waterSol!.Volume, Is.EqualTo((FixedPoint2) 50));
            Assert.That(mixerSol!.Volume, Is.EqualTo(FixedPoint2.Zero));

            var newDough = Uids("FoodDough").Except(preDough).ToArray();
            Assert.That(newDough, Has.Length.EqualTo(1));
            dough = newDough[0];
            Assert.That(solutions.TryGetSolution(dough, "food", out _, out var doughSol), Is.True);
            Assert.That(doughSol!.Volume, Is.EqualTo((FixedPoint2) 60));
            Assert.That(doughSol!.GetTotalPrototypeQuantity("Nutriment"), Is.EqualTo((FixedPoint2) 60));
            Assert.That(SComp<TransformComponent>(dough).GridUid, Is.EqualTo(MapData.Grid.Owner));
            knife = Hold("KitchenKnife");
            Assert.That(interaction.InRangeUnobstructed(SPlayer, dough), Is.True);
            // Real InteractionVerb uses native ToolSystem and ToolRefinable DoAfter.
            var cut = verbs.GetLocalVerbs(dough, SPlayer, typeof(InteractionVerb))
                .Single(x => x.Text == Loc.GetString("refined-slice-verb-name"));
            Assert.That(cut.Disabled, Is.False);
            verbs.ExecuteVerb(cut, SPlayer, dough);
        });

        var sliced = false;
        for (var i = 0; i < Pair.SecondsToTicks(5); i++)
        {
            await Pair.RunTicksSync(1);
            await Server.WaitAssertion(() => sliced = SEntMan.Deleted(dough));
            if (sliced)
                break;
        }
        Assert.That(sliced, Is.True, "Native kitchen knife completed the real slicing DoAfter.");

        await Server.WaitAssertion(() =>
        {
            var slices = Uids("FoodDoughSlice").Except(sliceBefore).ToArray();
            Assert.That(slices, Has.Length.EqualTo(8));
            Assert.That(slices.Distinct().Count(), Is.EqualTo(8));
            foreach (var slice in slices)
            {
                Assert.That(solutions.TryGetSolution(slice, "food", out var exact, out var sol), Is.True);
                Assert.That(exact!.Value.Owner, Is.EqualTo(slice));
                Assert.That(sol!.Volume, Is.EqualTo(FixedPoint2.New(7.5f)));
                Assert.That(sol!.Contents.Count, Is.EqualTo(1));
                Assert.That(sol!.GetReagentQuantity(new ReagentId("Nutriment", null)), Is.EqualTo(FixedPoint2.New(7.5f)));
                Assert.That(SComp<TransformComponent>(slice).GridUid, Is.EqualTo(MapData.Grid.Owner));
            }
            Assert.That(hands.TryDrop(SPlayer, knife), Is.True);
            var ingredient = slices.First(x => interaction.InRangeUnobstructed(SPlayer, x));
            Assert.That(hands.TryPickup(SPlayer, ingredient), Is.True);
            var beforeBait = BaitUids();
            AssertEligibleSlice(ingredient);
            Assert.That(GetVerb(BreadVerbKey), Is.Null, "A real dough slice cannot be prepared as bread bait.");
            var prepare = GetVerb();
            Assert.That(prepare, Is.Not.Null);
            verbs.ExecuteVerb(prepare!, SPlayer, _bench);
            verbs.ExecuteVerb(prepare!, SPlayer, _bench);
            Assert.That(SEntMan.Deleted(ingredient), Is.True);
            Assert.That(slices.Where(x => x != ingredient).All(x => !SEntMan.Deleted(x)), Is.True);
            var added = BaitUids().Except(beforeBait).ToArray();
            Assert.That(added, Has.Length.EqualTo(1));
            var result = added[0];
            Assert.That(result, Is.Not.EqualTo(ingredient));
            Assert.That(SComp<TransformComponent>(result).GridUid, Is.EqualTo(MapData.Grid.Owner));
            Assert.That(SComp<FishingDepotIngredientComponent>(result).Kind, Is.EqualTo(FishingDepotKind.Bait));
            Assert.That(SEntMan.HasComponent<BitrunningDomainRuntimeComponent>(result), Is.False);
            Assert.That(containers().TryGetContainingContainer(result, out _), Is.False);
            Assert.That(hands.TryPickup(SPlayer, result), Is.True);
            Assert.That(interaction.InRangeUnobstructed(SPlayer, _rack), Is.True);
            // Real world intake: normal held-item interaction routes OnIntake to TryDeposit.
            interaction.UserInteraction(SPlayer, SComp<TransformComponent>(_rack).Coordinates, _rack);
            Assert.That(hands.IsHolding(SPlayer, result), Is.False);
            var rows = depot.GetRackStock(SPlayer, _rack);
            Assert.That(rows.Status, Is.EqualTo(FishingDepotResult.Success));
            var row = rows.Rows.Single(x => x.Item == result);
            Assert.That(row.Kind, Is.EqualTo(FishingDepotKind.Bait));
            Assert.That(row.Count, Is.EqualTo(1));
            Assert.That(SComp<TransformComponent>(result).ParentUid, Is.EqualTo(_rack));
            Assert.That(depot.TakeRackStock(SPlayer, _rack, result, rows.Generation), Is.EqualTo(FishingDepotResult.Success));
            Assert.That(hands.IsHolding(SPlayer, result), Is.True);
            Assert.That(hands.TryDrop(SPlayer, result), Is.True);

            // Actual sliced inputs, not merely artificial portion prototypes.
            var remaining = slices.Where(x => x != ingredient).ToArray();
            var partial = remaining[0];
            Assert.That(solutions.TryGetSolution(partial, "food", out var partialHolder, out _), Is.True);
            Assert.That(solutions.RemoveReagent(partialHolder!.Value, "Nutriment", 1), Is.EqualTo((FixedPoint2) 1));
            Assert.That(interaction.InRangeUnobstructed(SPlayer, partial), Is.True);
            Assert.That(hands.TryPickup(SPlayer, partial), Is.True);
            Assert.That(GetVerb(), Is.Null);
            Assert.That(hands.TryDrop(SPlayer, partial), Is.True);
            var dirty = remaining[1];
            Assert.That(solutions.TryGetSolution(dirty, "food", out var dirtyHolder, out _), Is.True);
            Assert.That(solutions.TryAddReagent(dirtyHolder!.Value, "Water", 1), Is.True);
            Assert.That(interaction.InRangeUnobstructed(SPlayer, dirty), Is.True);
            Assert.That(hands.TryPickup(SPlayer, dirty), Is.True);
            Assert.That(GetVerb(), Is.Null);
            Assert.That(hands.TryDrop(SPlayer, dirty), Is.True);
            var ordinaryFood = Hold("FoodBreadBun");
            Assert.That(GetVerb(), Is.Null);
            Assert.That(GetVerb(BreadVerbKey), Is.Null);
            Assert.That(SEntMan.Deleted(ordinaryFood), Is.False);
            Assert.That(SEntMan.Deleted(partial) || SEntMan.Deleted(dirty), Is.False);
            Assert.That(BaitUids().Except(beforeBait), Is.EquivalentTo(new[] { result }));
        });

        SharedContainerSystem containers() => SEntMan.System<SharedContainerSystem>();
    }

    private HashSet<EntityUid> Uids(string prototype)
    {
        HashSet<EntityUid> result = [];
        var query = SEntMan.AllEntityQueryEnumerator<MetaDataComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var metadata, out var xform))
        {
            if (metadata.EntityPrototype?.ID == prototype && xform.MapUid == MapData.MapUid)
                result.Add(uid);
        }
        return result;
    }

    [Test]
    public async Task ProductionStationBakesPlainBreadSlicesAndPreparesExactlyOneBreadBait()
    {
        await SetupStation();
        var solutions = SEntMan.System<SharedSolutionContainerSystem>();
        var hands = SEntMan.System<SharedHandsSystem>();
        var interaction = SEntMan.System<SharedInteractionSystem>();
        var verbs = SEntMan.System<SharedVerbSystem>();
        var depot = SEntMan.System<FishingDepotSystem>();
        var containers = SEntMan.System<SharedContainerSystem>();
        EntityUid microwave = default, dough = default, loaf = default, knife = default;
        NetEntity netMicrowave = default;
        HashSet<EntityUid> breadBefore = [], slicesBefore = [];

        await Server.WaitAssertion(() =>
        {
            // The real microwave is on the same live APC network, adjacent to the actor.
            var coords = MapData.GridCoords.Offset(new Vector2(-1, -1));
            SSpawnAtPosition("CableApcExtension", coords);
            microwave = SSpawnAtPosition("KitchenMicrowave", coords);
            netMicrowave = SEntMan.GetNetEntity(microwave);
            Assert.That(interaction.InRangeUnobstructed(SPlayer, microwave), Is.True);

            var point = SComp<TransformComponent>(SPlayer).Coordinates;
            var flour = SSpawnAtPosition("ReagentContainerFlour", point);
            var water = SSpawnAtPosition("DrinkWaterBottleFull", point);
            var mixer = SSpawnAtPosition("LargeBeaker", point);
            Assert.That(solutions.TryGetSolution(flour, "food", out var flourHolder, out var flourSol), Is.True);
            Assert.That(solutions.TryGetSolution(water, "drink", out var waterHolder, out var waterSol), Is.True);
            Assert.That(solutions.TryGetSolution(mixer, "beaker", out var mixerHolder, out var mixerSol), Is.True);
            Assert.That(flourSol!.Volume, Is.EqualTo((FixedPoint2) 120));
            Assert.That(waterSol!.Volume, Is.EqualTo((FixedPoint2) 60));
            Assert.That(mixerSol!.Volume, Is.EqualTo(FixedPoint2.Zero));
            Assert.That(mixerSol!.AvailableVolume, Is.GreaterThanOrEqualTo((FixedPoint2) 25));
            var doughBefore = Uids("FoodDough");
            breadBefore = Uids("FoodBreadPlain");
            slicesBefore = Uids("FoodBreadPlainSlice");

            // Active Trauma partial CreateDough 15 Flour + 10 Water, with source material debit.
            var flourTaken = solutions.SplitSolution(flourHolder!.Value, (FixedPoint2) 15);
            var waterTaken = solutions.SplitSolution(waterHolder!.Value, (FixedPoint2) 10);
            Assert.That(flourTaken.GetTotalPrototypeQuantity("Flour"), Is.EqualTo((FixedPoint2) 15));
            Assert.That(waterTaken.GetTotalPrototypeQuantity("Water"), Is.EqualTo((FixedPoint2) 10));
            Assert.That(solutions.TryAddSolution(mixerHolder!.Value, flourTaken), Is.True);
            Assert.That(solutions.TryAddSolution(mixerHolder!.Value, waterTaken), Is.True);
            Assert.That(flourSol!.Volume, Is.EqualTo((FixedPoint2) 105));
            Assert.That(waterSol!.Volume, Is.EqualTo((FixedPoint2) 50));
            Assert.That(mixerSol!.Volume, Is.EqualTo(FixedPoint2.Zero));
            var newDough = Uids("FoodDough").Except(doughBefore).ToArray();
            Assert.That(newDough, Has.Length.EqualTo(1));
            dough = newDough[0];
            Assert.That(solutions.TryGetSolution(dough, "food", out _, out var doughSol), Is.True);
            Assert.That(doughSol!.Volume, Is.EqualTo((FixedPoint2) 60));
            Assert.That(doughSol!.GetTotalPrototypeQuantity("Nutriment"), Is.EqualTo((FixedPoint2) 60));
        });

        var powered = false;
        for (var i = 0; i < 40 && !powered; i++)
        {
            await Pair.RunTicksSync(8);
            await Server.WaitAssertion(() =>
            {
                var receiver = SComp<ApcPowerReceiverComponent>(microwave);
                Assert.That(receiver.NeedsPower, Is.True);
                powered = receiver.Powered;
            });
        }
        Assert.That(powered, Is.True, "Actual charged APC powers the native kitchen microwave.");

        await Server.WaitAssertion(() =>
        {
            Assert.That(hands.TryPickup(SPlayer, dough), Is.True);
            interaction.UserInteraction(SPlayer, SComp<TransformComponent>(microwave).Coordinates, microwave);
            var cooking = SComp<MicrowaveComponent>(microwave);
            Assert.That(cooking.Storage.ContainedEntities, Is.EquivalentTo(new[] { dough }));
            Assert.That(hands.IsHolding(SPlayer, dough), Is.False);
        });
        Target = netMicrowave;
        await Activate(netMicrowave);
        Assert.That(IsUiOpen(MicrowaveUiKey.Key));
        // Real UI message preset 2 is 10 seconds (5 seconds per preset).
        await SendBui(MicrowaveUiKey.Key, new MicrowaveSelectCookTimeMessage(2, 10), netMicrowave);
        await SendBui(MicrowaveUiKey.Key, new MicrowaveStartCookMessage(), netMicrowave);
        await Server.WaitAssertion(() =>
        {
            var active = SComp<ActiveMicrowaveComponent>(microwave);
            var (recipe, portions) = active.PortionedRecipe;
            Assert.That(recipe?.ID, Is.EqualTo("RecipeBread"));
            Assert.That(portions, Is.EqualTo(1));
            Assert.That(SComp<MicrowaveComponent>(microwave).CurrentCookTimerTime, Is.EqualTo(10u));
        });

        var baked = false;
        for (var tick = 0; tick < Pair.SecondsToTicks(18) && !baked; tick += 8)
        {
            await Pair.RunTicksSync(8);
            await Server.WaitAssertion(() => baked = SEntMan.Deleted(dough));
        }
        Assert.That(baked, Is.True, "Real timed RecipeBread consumes the original cooked dough.");
        await CloseBui(MicrowaveUiKey.Key, netMicrowave);
        await Server.WaitAssertion(() =>
        {
            var loaves = Uids("FoodBreadPlain").Except(breadBefore).ToArray();
            Assert.That(loaves, Has.Length.EqualTo(1));
            loaf = loaves[0];
            Assert.That(SComp<MicrowaveComponent>(microwave).Storage.ContainedEntities, Is.Empty);
            Assert.That(solutions.TryGetSolution(loaf, "food", out _, out var breadSol), Is.True);
            Assert.That(breadSol!.Volume, Is.EqualTo((FixedPoint2) 80));
            Assert.That(breadSol!.GetTotalPrototypeQuantity("Nutriment"), Is.EqualTo((FixedPoint2) 80));
            Assert.That(interaction.InRangeUnobstructed(SPlayer, loaf), Is.True);
            knife = Hold("KitchenKnife");
            var cut = verbs.GetLocalVerbs(loaf, SPlayer, typeof(InteractionVerb))
                .Single(x => x.Text == Loc.GetString("refined-slice-verb-name"));
            Assert.That(cut.Disabled, Is.False);
            verbs.ExecuteVerb(cut, SPlayer, loaf);
        });

        var sliced = false;
        for (var i = 0; i < Pair.SecondsToTicks(5); i++)
        {
            await Pair.RunTicksSync(1);
            await Server.WaitAssertion(() => sliced = SEntMan.Deleted(loaf));
            if (sliced)
                break;
        }
        Assert.That(sliced, Is.True, "Native kitchen knife completed actual loaf slicing.");

        await Server.WaitAssertion(() =>
        {
            var slices = Uids("FoodBreadPlainSlice").Except(slicesBefore).ToArray();
            Assert.That(slices, Has.Length.EqualTo(8));
            Assert.That(slices.Distinct().Count(), Is.EqualTo(8));
            foreach (var slice in slices)
            {
                Assert.That(solutions.TryGetSolution(slice, "food", out var food, out var sol), Is.True);
                Assert.That(food!.Value.Owner, Is.EqualTo(slice));
                Assert.That(sol!.Volume, Is.EqualTo((FixedPoint2) 10));
                Assert.That(sol!.Contents.Count, Is.EqualTo(1));
                Assert.That(sol!.GetReagentQuantity(new ReagentId("Nutriment", null)), Is.EqualTo((FixedPoint2) 10));
            }

            Assert.That(hands.TryDrop(SPlayer, knife), Is.True);
            var ingredient = slices.First(x => interaction.InRangeUnobstructed(SPlayer, x));
            Assert.That(hands.TryPickup(SPlayer, ingredient), Is.True);
            AssertEligibleSlice(ingredient, 10f);
            var before = BaitUids(BreadBait);
            var doughBaitBefore = BaitUids();
            Assert.That(GetVerb(), Is.Null, "Plain bread must not use the dough conversion.");
            var prepare = GetVerb(BreadVerbKey);
            Assert.That(prepare, Is.Not.Null);

            // Same physical anti-smuggling guard for real bakery bread, not only raw dough.
            var foreign = SEntMan.SpawnAttachedTo("FoodDoughSlice", new EntityCoordinates(ingredient, Vector2.Zero));
            Assert.That(SComp<TransformComponent>(foreign).ParentUid, Is.EqualTo(ingredient));
            Assert.That(GetVerb(BreadVerbKey), Is.Null);
            Assert.That(GetVerb(), Is.Null);
            verbs.ExecuteVerb(prepare!, SPlayer, _bench);
            Assert.That(SEntMan.Deleted(ingredient), Is.False);
            Assert.That(SEntMan.Deleted(foreign), Is.False);
            Assert.That(BaitUids(BreadBait), Is.EquivalentTo(before));
            Assert.That(BaitUids(), Is.EquivalentTo(doughBaitBefore));
            SEntMan.DeleteEntity(foreign);
            AssertEligibleSlice(ingredient, 10f);
            prepare = GetVerb(BreadVerbKey);
            Assert.That(prepare, Is.Not.Null);
            verbs.ExecuteVerb(prepare!, SPlayer, _bench);
            verbs.ExecuteVerb(prepare!, SPlayer, _bench);
            Assert.That(SEntMan.Deleted(ingredient), Is.True);
            Assert.That(slices.Where(x => x != ingredient).All(x => !SEntMan.Deleted(x)), Is.True);
            var added = BaitUids(BreadBait).Except(before).ToArray();
            Assert.That(added, Has.Length.EqualTo(1));
            var result = added[0];
            Assert.That(BaitUids(), Is.EquivalentTo(doughBaitBefore));
            Assert.That(result, Is.Not.EqualTo(ingredient));
            Assert.That(SComp<TransformComponent>(result).GridUid, Is.EqualTo(MapData.Grid.Owner));
            Assert.That(SComp<FishingDepotIngredientComponent>(result).Kind, Is.EqualTo(FishingDepotKind.Bait));
            Assert.That(SEntMan.HasComponent<BitrunningDomainRuntimeComponent>(result), Is.False);
            Assert.That(containers.TryGetContainingContainer(result, out _), Is.False);
            Assert.That(hands.TryPickup(SPlayer, result), Is.True);
            Assert.That(interaction.InRangeUnobstructed(SPlayer, _rack), Is.True);
            interaction.UserInteraction(SPlayer, SComp<TransformComponent>(_rack).Coordinates, _rack);
            Assert.That(hands.IsHolding(SPlayer, result), Is.False);
            var rows = depot.GetRackStock(SPlayer, _rack);
            Assert.That(rows.Status, Is.EqualTo(FishingDepotResult.Success));
            var row = rows.Rows.Single(x => x.Item == result);
            Assert.That(row.Kind, Is.EqualTo(FishingDepotKind.Bait));
            Assert.That(row.Count, Is.EqualTo(1));
            Assert.That(SComp<TransformComponent>(result).ParentUid, Is.EqualTo(_rack));
            Assert.That(depot.TakeRackStock(SPlayer, _rack, result, rows.Generation), Is.EqualTo(FishingDepotResult.Success));
            Assert.That(hands.IsHolding(SPlayer, result), Is.True);
            Assert.That(hands.TryDrop(SPlayer, result), Is.True);

            // Reject other bread variants, ordinary food, a partly eaten slice and a mixed slice.
            var remaining = slices.Where(x => x != ingredient && interaction.InRangeUnobstructed(SPlayer, x)).ToArray();
            Assert.That(remaining.Length, Is.GreaterThanOrEqualTo(2));
            var partial = remaining[0];
            Assert.That(solutions.TryGetSolution(partial, "food", out var partialHolder, out _), Is.True);
            Assert.That(solutions.RemoveReagent(partialHolder!.Value, "Nutriment", 1), Is.EqualTo((FixedPoint2) 1));
            Assert.That(hands.TryPickup(SPlayer, partial), Is.True);
            Assert.That(GetVerb(BreadVerbKey), Is.Null);
            Assert.That(GetVerb(), Is.Null);
            Assert.That(hands.TryDrop(SPlayer, partial), Is.True);

            var dirty = remaining[1];
            Assert.That(solutions.TryGetSolution(dirty, "food", out var dirtyHolder, out _), Is.True);
            Assert.That(solutions.TryAddReagent(dirtyHolder!.Value, "Water", 1), Is.True);
            Assert.That(hands.TryPickup(SPlayer, dirty), Is.True);
            Assert.That(GetVerb(BreadVerbKey), Is.Null);
            Assert.That(GetVerb(), Is.Null);
            Assert.That(hands.TryDrop(SPlayer, dirty), Is.True);

            foreach (var other in new[] { "FoodBreadBun", "FoodBreadCottonSlice", "FoodBreadMoldySlice" })
            {
                var actual = Hold(other);
                Assert.That(GetVerb(BreadVerbKey), Is.Null, other);
                Assert.That(GetVerb(), Is.Null, other);
                Assert.That(SEntMan.Deleted(actual), Is.False);
                Assert.That(hands.TryDrop(SPlayer, actual), Is.True);
            }
            Assert.That(SEntMan.Deleted(partial) || SEntMan.Deleted(dirty), Is.False);
            Assert.That(BaitUids(BreadBait).Except(before), Is.EquivalentTo(new[] { result }));
            Assert.That(BaitUids(), Is.EquivalentTo(doughBaitBefore));
        });
    }

    [Test]
    public async Task WrongFoodAndPartialSliceCannotCreateBait()
    {
        await SetupStation();
        await Server.WaitAssertion(() =>
        {
            var before = BaitUids();
            foreach (var prototype in new[] { "FoodDough", "FoodDoughCornmealSlice", "FoodDoughCottonSlice" })
            {
                var wrong = Hold(prototype);
                Assert.That(GetVerb(), Is.Null, $"{prototype} is not the exact wheat-dough slice.");
                Assert.That(SEntMan.EntityExists(wrong), Is.True);
                SEntMan.DeleteEntity(wrong);
            }

            var partial = Hold("FoodDoughSlice");
            var solutions = SEntMan.System<SharedSolutionContainerSystem>();
            Assert.That(solutions.TryGetSolution(partial, "food", out var solutionEntity, out _), Is.True);
            Assert.That(solutions.RemoveReagent(solutionEntity!.Value, "Nutriment", 1), Is.EqualTo((FixedPoint2) 1));
            Assert.That(GetVerb(), Is.Null);
            Assert.That(SEntMan.EntityExists(partial), Is.True);
            Assert.That(BaitUids(), Is.EquivalentTo(before));
        });
    }

    [Test]
    public async Task StaleVerbRejectsChangedHandDomainMarkerAndLostPower()
    {
        await SetupStation();
        Verb powerVerb = default!;
        EntityUid second = default;
        HashSet<EntityUid> before = [];
        await Server.WaitAssertion(() =>
        {
            var original = Hold("FoodDoughSlice");
            AssertEligibleSlice(original);
            before = BaitUids();
            var verb = GetVerb();
            Assert.That(verb, Is.Not.Null);
            var verbs = SEntMan.System<SharedVerbSystem>();
            var hands = SEntMan.System<SharedHandsSystem>();

            Assert.That(hands.TryDrop(SPlayer, original), Is.True);
            second = Hold("FoodDoughSlice");
            // SharedVerbSystem.HandleExecuteVerb reconstructs this set on the server and
            // matches by Verb.CompareTo. The new slice cannot match the old network offer.
            var freshOffers = verbs.GetLocalVerbs(_bench, SPlayer, typeof(AlternativeVerb));
            Assert.That(freshOffers.TryGetValue(verb!, out _), Is.False);
            Assert.That(GetVerb(), Is.Not.Null);
            verbs.ExecuteVerb(verb!, SPlayer, _bench);
            Assert.That(SEntMan.EntityExists(original), Is.True);
            Assert.That(SEntMan.EntityExists(second), Is.True);
            Assert.That(BaitUids(), Is.EquivalentTo(before));

            var old = GetVerb();
            Assert.That(old, Is.Not.Null);
            SEntMan.EnsureComponent<BitrunningDomainRuntimeComponent>(second);
            Assert.That(GetVerb(), Is.Null, "A domain-marked input is not a station ingredient.");
            verbs.ExecuteVerb(old!, SPlayer, _bench);
            Assert.That(SEntMan.EntityExists(second), Is.True);
            SEntMan.RemoveComponent<BitrunningDomainRuntimeComponent>(second);

            SEntMan.EnsureComponent<BitrunningDomainRuntimeComponent>(MapData.MapUid);
            Assert.That(GetVerb(), Is.Null, "A registered station grid does not override the domain map marker.");
            SEntMan.RemoveComponent<BitrunningDomainRuntimeComponent>(MapData.MapUid);
            SEntMan.EnsureComponent<BitrunningDomainRuntimeComponent>(SPlayer);
            Assert.That(GetVerb(), Is.Null, "The domain avatar marker is independent of station location.");
            SEntMan.RemoveComponent<BitrunningDomainRuntimeComponent>(SPlayer);

            var ownerOffer = GetVerb();
            Assert.That(ownerOffer, Is.Not.Null);
            var minds = SEntMan.System<SharedMindSystem>();
            Assert.That(minds.TryGetMind(SPlayer, out var mindId, out _), Is.True);
            var otherBody = SSpawnAtPosition("MobHuman", MapData.GridCoords.Offset(new Vector2(-2, 1)));
            minds.TransferTo(mindId, otherBody);
            verbs.ExecuteVerb(ownerOffer!, SPlayer, _bench);
            Assert.That(SEntMan.EntityExists(second), Is.True, "An old body cannot use a captured offer after mind transfer.");
            Assert.That(BaitUids(), Is.EquivalentTo(before));
            minds.TransferTo(mindId, SPlayer);

            var current = GetVerb();
            Assert.That(current, Is.Not.Null);
            powerVerb = current!;
            SEntMan.DeleteEntity(_apc);
        });

        var unpowered = false;
        for (var i = 0; i < 40 && !unpowered; i++)
        {
            await Pair.RunTicksSync(8);
            await Server.WaitAssertion(() => unpowered = !SComp<ApcPowerReceiverComponent>(_bench).Powered);
        }
        Assert.That(unpowered, Is.True, "Loss of actual APC must remove bench power.");
        await Server.WaitAssertion(() =>
        {
            Assert.That(SComp<ApcPowerReceiverComponent>(_bench).Powered, Is.False);
            Assert.That(GetVerb(), Is.Null);
            SEntMan.System<SharedVerbSystem>().ExecuteVerb(powerVerb, SPlayer, _bench);
            Assert.That(SEntMan.EntityExists(second), Is.True);
            Assert.That(BaitUids(), Is.EquivalentTo(before));
        });
    }

    [Test]
    public async Task StationDeregistrationInvalidatesPreviouslyOfferedRecipe()
    {
        await SetupStation();
        await Server.WaitAssertion(() =>
        {
            var slice = Hold("FoodDoughSlice");
            AssertEligibleSlice(slice);
            var before = BaitUids();
            var verb = GetVerb();
            Assert.That(verb, Is.Not.Null);
            Server.System<ServerStationSystem>().RemoveGridFromStation(_station, MapData.Grid.Owner);
            Assert.That(GetVerb(), Is.Null);
            SEntMan.System<SharedVerbSystem>().ExecuteVerb(verb!, SPlayer, _bench);
            Assert.That(SEntMan.EntityExists(slice), Is.True);
            Assert.That(BaitUids(), Is.EquivalentTo(before));
        });
    }

    [Test]
    public async Task NativePickupAudioIsHarmlessButAttachedOrdinaryItemRefusesConversion()
    {
        await SetupStation();
        await Server.WaitAssertion(() =>
        {
            var slice = Hold("FoodDoughSlice");
            AssertEligibleSlice(slice);
            var audioFound = false;
            var children = SComp<TransformComponent>(slice).ChildEnumerator;
            while (children.MoveNext(out var child))
                audioFound |= SEntMan.HasComponent<AudioComponent>(child);
            Assert.That(audioFound, Is.True, "Native pickup generated a transient audio leaf.");
            var before = BaitUids();
            var offered = GetVerb();
            Assert.That(offered, Is.Not.Null);
            var foreign = SEntMan.SpawnAttachedTo("FoodBreadPlainSlice", new EntityCoordinates(slice, Vector2.Zero));
            Assert.That(SComp<TransformComponent>(foreign).ParentUid, Is.EqualTo(slice));
            Assert.That(GetVerb(), Is.Null, "A real attached child is not disposable audio.");
            SEntMan.System<SharedVerbSystem>().ExecuteVerb(offered!, SPlayer, _bench);
            Assert.That(SEntMan.EntityExists(slice), Is.True);
            Assert.That(SEntMan.EntityExists(foreign), Is.True);
            Assert.That(BaitUids(), Is.EquivalentTo(before));
            SEntMan.DeleteEntity(foreign);
            AssertEligibleSlice(slice);
            Assert.That(GetVerb(), Is.Not.Null, "Removing the ordinary attached item restores a valid offer.");
        });
    }

    private async Task SetupStation()
    {
        await Server.WaitAssertion(() =>
        {
            var map = MapData;
            var gas = new float[Atmospherics.AdjustedNumberOfGases];
            gas[(int) Gas.Oxygen] = 21.824779f;
            gas[(int) Gas.Nitrogen] = 82.10312f;
            Server.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, new GasMixture(gas, Atmospherics.T20C));
            var plating = new Tile(Server.ResolveDependency<ITileDefinitionManager>()["Plating"].TileId);
            var tiles = new List<(Vector2i, Tile)>();
            for (var x = -3; x <= 3; x++)
            for (var y = -2; y <= 2; y++)
                tiles.Add((new Vector2i(x, y), plating));
            Server.System<SharedMapSystem>().SetTiles(map.Grid.Owner, map.Grid.Comp, tiles);

            var stations = Server.System<ServerStationSystem>();
            _station = SSpawnAtPosition(null, map.GridCoords.Offset(new Vector2(-2, 0)));
            SEntMan.EnsureComponent<StationDataComponent>(_station);
            stations.AddGridToStation(_station, map.Grid.Owner);
            Assert.That(stations.GetLargestGrid(_station), Is.EqualTo(map.Grid.Owner));

            var actorCoords = map.GridCoords.Offset(new Vector2(-1, 0));
            SEntMan.System<SharedTransformSystem>().SetCoordinates(SPlayer, actorCoords);
            var minds = SEntMan.System<SharedMindSystem>();
            var session = ServerSession!;
            Assert.That(session.Status, Is.EqualTo(SessionStatus.InGame));
            Assert.That(session.AttachedEntity, Is.EqualTo(SPlayer));
            var mind = minds.CreateMind(session.UserId, "Bait preparation test");
            minds.TransferTo(mind, SPlayer);
            Assert.That(minds.TryGetMind(session, out var registeredMindId, out var registeredMind), Is.True);
            Assert.That(registeredMindId, Is.EqualTo(mind.Owner));
            Assert.That(registeredMind, Is.SameAs(mind.Comp));
            Assert.That(mind.Comp.OwnedEntity, Is.EqualTo(SPlayer));
            Assert.That(mind.Comp.CurrentEntity, Is.EqualTo(SPlayer));
            for (var x = -3; x <= 2; x++)
                SSpawnAtPosition("CableApcExtension", map.GridCoords.Offset(new Vector2(x, 0)));
            _apc = SSpawnAtPosition("APCHyperCapacity", map.GridCoords.Offset(new Vector2(-2, 0)));
            _bench = SSpawnAtPosition("ArcaneFishingWorkbench", map.GridCoords);
            _rack = SSpawnAtPosition("ArcaneFishingTackleLoadingRack", map.GridCoords.Offset(new Vector2(-1, 1)));
            Assert.That(SEntMan.HasComponent<FishingBaitPreparationComponent>(_bench), Is.True,
                "Authored production prototype, not a fixture component.");
        });

        var powered = false;
        for (var i = 0; i < 40 && !powered; i++)
        {
            await Pair.RunTicksSync(8);
            await Server.WaitAssertion(() =>
            {
                var receiver = SComp<ApcPowerReceiverComponent>(_bench);
                Assert.That(receiver.NeedsPower, Is.True);
                powered = receiver.Powered;
            });
        }
        Assert.That(powered, Is.True, "Actual charged APC powers the production bench.");
        await Server.WaitAssertion(() =>
        {
            Assert.That(SComp<TransformComponent>(SPlayer).ParentUid, Is.EqualTo(MapData.Grid.Owner));
            Assert.That(SComp<TransformComponent>(_bench).ParentUid, Is.EqualTo(MapData.Grid.Owner));
            Assert.That(SComp<ApcPowerReceiverComponent>(_bench).Powered, Is.True);
            Assert.That(SEntMan.System<FishingWorkbenchSystem>().GetInstalledTier(_bench), Is.GreaterThanOrEqualTo(1));
        });
    }

    private EntityUid Hold(string prototype)
    {
        var item = SSpawnAtPosition(prototype, SComp<TransformComponent>(SPlayer).Coordinates);
        Assert.That(SEntMan.System<SharedHandsSystem>().TryPickup(SPlayer, item), Is.True);
        return item;
    }

    private void AssertEligibleSlice(EntityUid slice, float expectedNutriment = 7.5f)
    {
        var stations = SEntMan.System<ServerStationSystem>();
        var hands = SEntMan.System<SharedHandsSystem>();
        var container = SEntMan.System<SharedContainerSystem>();
        var interaction = SEntMan.System<SharedInteractionSystem>();
        var actions = SEntMan.System<ActionBlockerSystem>();
        var solutions = SEntMan.System<SharedSolutionContainerSystem>();
        var x = SComp<TransformComponent>(slice);
        var u = SComp<TransformComponent>(SPlayer);
        var b = SComp<TransformComponent>(_bench);
        Assert.That(b.Anchored, Is.True, "Workbench anchored.");
        Assert.That(SEntMan.System<Content.Server.Power.EntitySystems.PowerReceiverSystem>().IsPowered(_bench, SComp<ApcPowerReceiverComponent>(_bench)), Is.True, "Powered.");
        Assert.That(SEntMan.System<SharedWiresSystem>().IsPanelOpen(_bench), Is.False, "Panel closed.");
        Assert.That(SEntMan.System<MobStateSystem>().IsAlive(SPlayer), Is.True, "Actor alive.");
        var session = SComp<ActorComponent>(SPlayer).PlayerSession;
        Assert.That(session.AttachedEntity, Is.EqualTo(SPlayer), "Attached actor.");
        Assert.That(session.Status, Is.EqualTo(SessionStatus.InGame));
        var minds = SEntMan.System<SharedMindSystem>();
        Assert.That(minds.TryGetMind(SPlayer, out var mindId, out var mind), Is.True);
        Assert.That(mind!.OwnedEntity, Is.EqualTo(SPlayer));
        Assert.That(mind.CurrentEntity, Is.EqualTo(SPlayer));
        Assert.That(mind.UserId, Is.EqualTo(session.UserId));
        Assert.That(minds.TryGetMind(session, out var registeredId, out var registered), Is.True);
        Assert.That(registeredId, Is.EqualTo(mindId));
        Assert.That(registered, Is.SameAs(mind));
        Assert.That(hands.TryGetActiveItem(SPlayer, out var active), Is.True);
        Assert.That(active, Is.EqualTo(slice));
        Assert.That(hands.GetActiveHand(SPlayer), Is.Not.Null);
        Assert.That(container.TryGetContainingContainer(SPlayer, out _), Is.False);
        Assert.That(container.TryGetContainingContainer(_bench, out _), Is.False);
        Assert.That(container.TryGetContainingContainer(slice, out var held), Is.True);
        Assert.That(held!.Owner, Is.EqualTo(SPlayer));
        Assert.That(SEntMan.HasComponent<ItemComponent>(slice), Is.True);
        Assert.That(SEntMan.HasComponent<StackComponent>(slice), Is.False);
        Assert.That(SEntMan.HasComponent<ContainerManagerComponent>(slice), Is.False, "Slice has no container manager.");
        Assert.That(SEntMan.HasComponent<SolutionManagerComponent>(slice), Is.False, "Slice has direct solution.");
        Assert.That(SEntMan.HasComponent<ContainedSolutionComponent>(slice), Is.False);
        var children = x.ChildEnumerator;
        while (children.MoveNext(out var child))
        {
            Assert.That(SComp<MetaDataComponent>(child).EntityPrototype?.ID, Is.EqualTo("Audio"));
            Assert.That(SEntMan.HasComponent<AudioComponent>(child), Is.True);
            Assert.That(SComp<AudioComponent>(child).Params.Loop, Is.False);
            Assert.That(SEntMan.HasComponent<TimedDespawnComponent>(child), Is.True);
            Assert.That(SComp<TransformComponent>(child).ParentUid, Is.EqualTo(slice));
            Assert.That(SComp<TransformComponent>(child).ChildCount, Is.Zero);
            Assert.That(SEntMan.GetComponents(child).All(c => c is MetaDataComponent or TransformComponent or AudioComponent or TimedDespawnComponent), Is.True);
        }
        Assert.That(SEntMan.HasComponent<SolutionComponent>(slice), Is.True);
        Assert.That(solutions.TryGetSolution(slice, "food", out var owner, out var sol), Is.True);
        Assert.That(owner!.Value.Owner, Is.EqualTo(slice));
        Assert.That(sol!.Volume, Is.EqualTo(FixedPoint2.New(expectedNutriment)));
        Assert.That(sol.Contents.Count, Is.EqualTo(1));
        Assert.That(sol.GetReagentQuantity(new ReagentId("Nutriment", null)), Is.EqualTo(FixedPoint2.New(expectedNutriment)));
        Assert.That(u.ParentUid, Is.EqualTo(MapData.Grid.Owner));
        Assert.That(b.ParentUid, Is.EqualTo(MapData.Grid.Owner));
        Assert.That(x.ParentUid, Is.EqualTo(SPlayer));
        Assert.That(u.GridUid, Is.EqualTo(MapData.Grid.Owner));
        Assert.That(b.GridUid, Is.EqualTo(MapData.Grid.Owner));
        Assert.That(x.GridUid, Is.EqualTo(MapData.Grid.Owner));
        Assert.That(u.MapUid, Is.EqualTo(MapData.MapUid));
        Assert.That(b.MapUid, Is.EqualTo(MapData.MapUid));
        Assert.That(x.MapUid, Is.EqualTo(MapData.MapUid));
        Assert.That(stations.GetOwningStation(MapData.Grid.Owner), Is.EqualTo(_station));
        Assert.That(stations.GetLargestGrid(_station), Is.EqualTo(MapData.Grid.Owner));
        Assert.That(stations.GetOwningStation(SPlayer), Is.EqualTo(_station));
        Assert.That(stations.GetOwningStation(_bench), Is.EqualTo(_station));
        Assert.That(stations.GetOwningStation(slice), Is.EqualTo(_station));
        Assert.That(interaction.IsAccessible(SPlayer, _bench), Is.True);
        Assert.That(interaction.InRangeUnobstructed(SPlayer, _bench), Is.True);
        Assert.That(actions.CanUseHeldEntity(SPlayer, slice), Is.True);
        Assert.That(actions.CanComplexInteract(SPlayer), Is.True);
        Assert.That(actions.CanInteract(SPlayer, _bench), Is.True);
        Assert.That(interaction.TryGetUsedEntity(SPlayer, out var used), Is.True);
        Assert.That(used, Is.EqualTo(slice));
    }

    private Verb? GetVerb(string key = VerbKey)
        => SEntMan.System<SharedVerbSystem>().GetLocalVerbs(_bench, SPlayer, typeof(AlternativeVerb))
            .SingleOrDefault(v => v.Text == Loc.GetString(key));

    private HashSet<EntityUid> BaitUids(string prototype = Bait)
    {
        HashSet<EntityUid> result = [];
        var query = SEntMan.AllEntityQueryEnumerator<MetaDataComponent>();
        while (query.MoveNext(out var uid, out var metadata))
        {
            if (metadata.EntityPrototype?.ID == prototype)
                result.Add(uid);
        }

        return result;
    }
}
