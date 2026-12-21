// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server.Kitchen.Components;
using Content.Server.Kitchen.EntitySystems;
using Content.Server.Power.EntitySystems;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.FixedPoint;
using Robust.Shared.Containers;

namespace Content.IntegrationTests.Tests._Arcane.Fishing;

public sealed class TexasFishCookingTest : InteractionTest
{
    [Test]
    public async Task KnifeYieldsOneTwoAndThreeFilletsAndCaughtFishCanBeCooked()
    {
        EntityUid burgerFillet = default;
        foreach (var (species, servings) in new[]
                 {
                     ("ArcaneFishBluegill", 1),
                     ("ArcaneFishChannelCatfish", 2),
                     ("ArcaneFishSmallmouthBuffalo", 3),
                 })
        {
            HashSet<EntityUid> before = [];
            await Server.WaitAssertion(() => before = FindByPrototype("FoodMeatFish"));
            var wholeFish = await SpawnTarget(species);

            await InteractUsing("KitchenKnife");

            AssertDeleted(wholeFish);
            await Server.WaitAssertion(() =>
            {
                var fillets = FindByPrototype("FoodMeatFish");
                fillets.ExceptWith(before);
                Assert.That(fillets, Has.Count.EqualTo(servings), species);
                if (servings == 1)
                    burgerFillet = fillets.Single();
            });
        }

        await SpawnTarget("KitchenMicrowave");
        var microwave = STarget!.Value;
        await Server.WaitPost(() => SEntMan.System<PowerReceiverSystem>().SetNeedsPower(microwave, false));
        await RunTicks(15);

        await Server.WaitAssertion(() =>
        {
            var cooking = SEntMan.GetComponent<MicrowaveComponent>(microwave);
            var contents = SEntMan.System<SharedContainerSystem>();
            var coords = Xform(microwave).Coordinates;
            var bun = SEntMan.SpawnAttachedTo("FoodBreadBun", coords);
            var cheese = SEntMan.SpawnAttachedTo("FoodCheeseSlice", coords);
            Assert.That(contents.Insert(bun, cooking.Storage), Is.True);
            Assert.That(contents.Insert(cheese, cooking.Storage), Is.True);
            Assert.That(contents.Insert(burgerFillet, cooking.Storage), Is.True);

            cooking.CurrentCookTimerTime = 10;
            cooking.CookTimeMultiplier = 0.01f;
            SEntMan.System<MicrowaveSystem>().Wzhzhzh(microwave, cooking, SPlayer);
            var (recipe, portions) = SEntMan.GetComponent<ActiveMicrowaveComponent>(microwave).PortionedRecipe;
            Assert.That(recipe?.ID, Is.EqualTo("RecipeCarpBurger"));
            Assert.That(portions, Is.EqualTo(1));
        });

        await RunSeconds(0.5f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.Deleted(burgerFillet), Is.True);
            var burgers = FindByPrototype("FoodBurgerCarp");
            Assert.That(burgers, Has.Count.EqualTo(1));

            var solutions = SEntMan.System<SharedSolutionContainerSystem>();
            Assert.That(solutions.TryGetSolution(burgers.Single(), "food", out _, out var food), Is.True);
            Assert.That(food!.GetTotalPrototypeQuantity("CarpoToxin"), Is.EqualTo(FixedPoint2.Zero));
        });
    }

    private HashSet<EntityUid> FindByPrototype(string prototype)
    {
        HashSet<EntityUid> found = [];
        var query = SEntMan.AllEntityQueryEnumerator<MetaDataComponent>();
        while (query.MoveNext(out var uid, out var metadata))
        {
            if (metadata.EntityPrototype?.ID == prototype)
                found.Add(uid);
        }

        return found;
    }
}
