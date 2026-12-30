// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Linq;
using System.Numerics;
using Content.Arcane.Common.CCVar;
using Content.Arcane.Server.Achievements;
using Content.Arcane.Server.Achievements.Conditions;
using Content.Goobstation.Shared.Fishing.Components;
using Content.Goobstation.Shared.Fishing.Events;
using Content.Goobstation.Shared.Fishing.Systems;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Gravity;
using Content.Shared.Atmos;
using Content.Shared.EntityTable;
using Content.Shared.EntityTable.EntitySelectors;
using Content.Shared.Gravity;
using Content.Shared.Item;
using Content.Shared.Mind;
using Content.Shared.Roles;
using Content.Shared.Throwing;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._Arcane.Fishing;

/// <summary>Ordinary stock fishing and the real achievement manager on an isolated non-domain map.</summary>
[TestOf(typeof(FishCaughtConditionSystem))]
[EnsureCVar(Side.Server, typeof(ArcaneCVars), nameof(ArcaneCVars.AchievementsEnabled), true)]
public sealed class LegacyFishingAchievementTest : InteractionTest
{
    private const string Junk = "ScrapPAI";
    private const string Fish = "FishBass";
    private const string FirstCatch = "GoneFishing";
    private const string HundredCatches = "LegendaryFisher";

    protected override string PlayerPrototype => "MobHuman";

    // Match the existing achievement-runtime fixture. Empty is excluded in a real
    // ticker round; do not emit a synthetic round start to override that rule.
    public override PoolSettings PoolSettings => new()
    {
        Connected = true, DummyTicker = true, Dirty = true, Fresh = true, Destructive = true,
        ServerSeed = 47301,
    };

    [Test]
    public async Task LegacyStationJunkStillEmitsEventButOnlyActualFishProgressesAchievements()
    {
        var manager = SEntMan.System<AchievementManager>();
        var observer = SEntMan.System<TexasMixedCatchAuthorityTest.MixedCatchEventObserver>();
        var session = ServerSession!;
        AchievementPrototype first = null!, hundred = null!;
        EntityUid rod = default, water = default;
        EntityTableSelector? original = null;
        var origin = new EntityCoordinates(MapData.Grid.Owner, new Vector2(1.5f, 0.5f));
        var target = new EntityCoordinates(MapData.Grid.Owner, new Vector2(4.5f, 0.5f));
        var cadence = Pair.SecondsToTicks(0.095f);

        try
        {
            await Server.WaitAssertion(() =>
            {
                Assert.That(manager.IsLoaded(session), Is.True, "Use a real loaded test account.");
                var minds = SEntMan.System<SharedMindSystem>();
                var mind = minds.CreateMind(session.UserId);
                minds.TransferTo(mind, SPlayer);
                SEntMan.System<SharedRoleSystem>().MindAddJobRole(mind, silent: true, jobPrototype: "Passenger");
                Assert.That(SEntMan.System<AchievementSystem>().CanProgress(SPlayer, out var eligible), Is.True);
                Assert.That(eligible, Is.SameAs(session));

                first = SProtoMan.Index<AchievementPrototype>(FirstCatch);
                hundred = SProtoMan.Index<AchievementPrototype>(HundredCatches);
                Assert.That(first.Condition.Count, Is.EqualTo(1));
                Assert.That(hundred.Condition.Count, Is.EqualTo(100));
                AssertProgress(0);

                // Real contact fishing on a small ordinary grid: both entities are
                // the existing station prototypes, not special external-cycle water.
                var tile = new Tile(TileMan["Plating"].TileId);
                List<(Vector2i, Tile)> tiles = [];
                for (var x = -1; x <= 6; x++)
                for (var y = -1; y <= 2; y++)
                    tiles.Add((new Vector2i(x, y), tile));
                MapSystem.SetTiles(MapData.Grid.Owner, MapData.Grid.Comp, tiles);
                var gravity = SEntMan.EnsureComponent<GravityComponent>(MapData.Grid.Owner);
                Server.System<GravitySystem>().EnableGravity(MapData.Grid.Owner, gravity);
                var gas = new float[Atmospherics.AdjustedNumberOfGases];
                gas[(int) Gas.Oxygen] = 21.824779f;
                gas[(int) Gas.Nitrogen] = 82.10312f;
                Server.System<AtmosphereSystem>().SetMapAtmosphere(MapData.MapUid, false,
                    new GasMixture(gas, Atmospherics.T20C));
                Transform.SetCoordinates(SPlayer, origin);
                rod = SSpawnAtPosition("FishingRod", origin);
                water = SSpawnAtPosition("FishingSpotWater", target);
                Assert.That(HandSys.TryPickup(SPlayer, rod, animate: false), Is.True);
                Assert.That(HandSys.TryGetActiveItem(SPlayer, out var held) && held == rod, Is.True);
                Assert.That(SComp<FishingRodComponent>(rod).ExternalCycle, Is.False);
                var spot = SComp<FishingSpotComponent>(water);
                Assert.That(spot.ZoneWater, Is.False);
                Assert.That(spot.MixedCatchTable, Is.Null);
                Assert.That(spot.FishList, Is.TypeOf<NestedSelector>());
                Assert.That(((NestedSelector) spot.FishList).TableId.Id, Is.EqualTo("WaterFishingLootTable"));
                original = spot.FishList;
                var leaves = SEntMan.System<EntityTableSystem>().ListSpawns(original)
                    .Select(entry => entry.spawn.Id).ToHashSet();
                Assert.That(leaves, Does.Contain(Junk));
                Assert.That(leaves, Does.Contain(Fish));
                Assert.That(cadence * SGameTiming.TickPeriod.TotalSeconds, Is.InRange(0.095, 0.105));
                observer.Arm(SPlayer);
            });

            // Junk first catches the single-unlock regression on a fresh account.
            // No injected FishCaughtEvent, achievement progress or fishing timer.
            var junkUid = await CatchStock(Junk, false, 0);
            await Server.WaitAssertion(() =>
            {
                AssertProgress(0);
                Assert.That(observer.Events, Is.EqualTo(new[] { junkUid }));
                Assert.That(observer.FishPayloads, Is.EqualTo(new[] { junkUid }));
                // Remove the already-proven physical result from the next throw lane.
                SEntMan.DeleteEntity(junkUid);
            });
            await Pair.RunTicksSync(Pair.SecondsToTicks(2.6f));

            var fishUid = await CatchStock(Fish, true, 1);
            await Server.WaitAssertion(() =>
            {
                Assert.That(fishUid, Is.Not.EqualTo(junkUid));
                Assert.That(observer.Events, Is.EqualTo(new[] { junkUid, fishUid }));
                Assert.That(observer.FishPayloads, Is.EqualTo(new[] { junkUid, fishUid }));
                AssertProgress(1);
            });
        }
        finally
        {
            await Server.WaitPost(() =>
            {
                observer.Disarm();
                if (original != null && SEntMan.TryGetComponent<FishingSpotComponent>(water, out var spot))
                    spot.FishList = original;
            });
        }

        void AssertProgress(int expected)
        {
            Assert.That(manager.BuildData(session, first).Progress, Is.EqualTo(expected));
            Assert.That(manager.BuildData(session, hundred).Progress, Is.EqualTo(expected));
            Assert.That(manager.IsUnlocked(session, FirstCatch), Is.EqualTo(expected == 1));
            Assert.That(manager.IsUnlocked(session, HundredCatches), Is.False);
        }

        async Task<EntityUid> CatchStock(string expected, bool genuineFish, int expectedProgress)
        {
            EntityUid lure = default;
            HashSet<EntityUid> before = [];
            var eventsBefore = 0;
            await Server.WaitAssertion(() =>
            {
                var spot = SComp<FishingSpotComponent>(water);
                Assert.That(SComp<FishingRodComponent>(rod).FishingLure, Is.Null);
                Assert.That(HandSys.TryGetActiveItem(SPlayer, out var held) && held == rod, Is.True);
                Assert.That(spot.MixedCatchTable, Is.Null);
                // Deterministic sub-selection of one existing leaf of the station pool,
                // on this live test instance alone; ordinary bite/fight/reward code is unchanged.
                spot.FishList = new EntSelector { Id = expected };
                before = Rewards();
                eventsBefore = observer.Events.Count;

                var action = new ThrowFishingLureActionEvent { Performer = SPlayer, Target = target };
                SEntMan.EventBus.RaiseLocalEvent(rod, action);
                Assert.That(SComp<FishingRodComponent>(rod).FishingLure, Is.Not.Null);
                lure = SComp<FishingRodComponent>(rod).FishingLure!.Value;
                Assert.That(SEntMan.HasComponent<ThrownItemComponent>(lure), Is.True);
                Assert.That(SEntMan.HasComponent<ActiveFisherComponent>(SPlayer), Is.False);
            });

            var reeling = false;
            for (var elapsed = 0; elapsed < Pair.SecondsToTicks(45) && !reeling; elapsed += cadence)
            {
                await Pair.RunTicksSync(cadence);
                await Server.WaitAssertion(() =>
                {
                    Assert.That(SComp<FishingRodComponent>(rod).FishingLure, Is.EqualTo(lure));
                    reeling = SEntMan.HasComponent<ActiveFisherComponent>(SPlayer);
                });
            }

            Assert.That(reeling, Is.True, "The ordinary lure must make real contact and reach its timed bite.");
            await Server.WaitAssertion(() =>
            {
                Assert.That(SComp<FishingLureComponent>(lure).AttachedEntity, Is.EqualTo(water));
                Assert.That(SComp<FishingLureComponent>(lure).ExternalCycle, Is.False);
                var active = SComp<ActiveFishingRodComponent>(rod);
                Assert.That(active.ServerAuthoritativeBite, Is.False);
                Assert.That(active.Fish?.Id, Is.EqualTo(expected));
                Assert.That(SEntMan.HasComponent<PendingMixedLegacyFishingComponent>(rod), Is.False);
                Assert.That(Rewards(), Is.EquivalentTo(before));
                Assert.That(observer.Events.Count, Is.EqualTo(eventsBefore));
                Assert.That(observer.FishPayloads.Count, Is.EqualTo(eventsBefore));
            });

            var completed = false;
            var inputs = 0;
            for (var elapsed = 0; elapsed < Pair.SecondsToTicks(20) && !completed; elapsed += cadence)
            {
                await Server.WaitAssertion(() =>
                {
                    if (!SEntMan.TryGetComponent<ActiveFisherComponent>(SPlayer, out var active))
                    {
                        completed = true;
                        return;
                    }

                    var progress = active.TotalProgress;
                    Assert.That(HandSys.TryUseItemInHand(SPlayer), Is.True);
                    Assert.That(active.TotalProgress, Is.GreaterThan(progress));
                    inputs++;
                });
                if (!completed)
                    await Pair.RunTicksSync(cadence);
            }

            Assert.That(completed, Is.True);
            Assert.That(inputs, Is.Positive);
            EntityUid landed = default;
            await Pair.RunTicksSync(3);
            await Server.WaitAssertion(() =>
            {
                Assert.That(SComp<FishingRodComponent>(rod).FishingLure, Is.Null);
                Assert.That(SEntMan.Deleted(lure), Is.True);
                Assert.That(SEntMan.HasComponent<ActiveFishingRodComponent>(rod), Is.False);
                var results = Rewards();
                results.ExceptWith(before);
                Assert.That(results, Has.Count.EqualTo(1));
                landed = results.Single();
                Assert.That(SComp<MetaDataComponent>(landed).EntityPrototype?.ID, Is.EqualTo(expected));
                Assert.That(SEntMan.HasComponent<FishComponent>(landed), Is.EqualTo(genuineFish));
                Assert.That(SEntMan.HasComponent<ItemComponent>(landed), Is.True);
                Assert.That(observer.Events.Count, Is.EqualTo(eventsBefore + 1),
                    "The legacy generic award event itself remains unchanged.");
                Assert.That(observer.Events[^1], Is.EqualTo(landed));
                Assert.That(observer.FishPayloads.Count, Is.EqualTo(eventsBefore + 1));
                Assert.That(observer.FishPayloads[^1], Is.EqualTo(landed),
                    "The actual event payload must identify the same physical receiver.");
                AssertProgress(expectedProgress);
            });
            return landed;
        }

        HashSet<EntityUid> Rewards()
        {
            HashSet<EntityUid> result = [];
            var query = SEntMan.AllEntityQueryEnumerator<ItemComponent, TransformComponent, MetaDataComponent>();
            while (query.MoveNext(out var uid, out _, out var xform, out var metadata))
            {
                if (xform.MapUid == MapData.MapUid && metadata.EntityPrototype?.ID is Junk or Fish)
                    result.Add(uid);
            }

            return result;
        }
    }

}
