// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Linq;
using System.Numerics;
using Content.Arcane.Client.Fishing;
using Content.Arcane.Server.Bitrunning.Systems;
using Content.Arcane.Server.Fishing;
using Content.Arcane.Shared.Bitrunning.Components;
using Content.Arcane.Shared.Fishing;
using Content.Goobstation.Shared.Fishing.Components;
using Content.Goobstation.Shared.Fishing.Events;
using Content.IntegrationTests.Fixtures;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Item;
using Content.Shared.Throwing;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Timing;
using Robust.UnitTesting.Pool;

namespace Content.IntegrationTests.Tests._Arcane.Fishing;

/// <summary>
/// Uses the actual public Lone Star map, its original loaner rods, and the stock
/// water tables. No substituted water, accelerated bite, or forced species.
/// </summary>
[TestOf(typeof(FloatCycleSystem))]
public sealed class LoneStarLoanerCircularTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true, ServerSeed = 47301 };

    [TestCase("ArcaneLoneStarCoveFishingWater", 7.5f, 11.5f, 11.5f)]
    [TestCase("ArcaneLoneStarDamFishingWater", 28.5f, 13.5f, 24.5f)]
    public async Task OriginalLoanerOnPublicWaterSendsCircularViewAndAwardsRealFish(
        string expectedWater, float originX, float originY, float aimX)
    {
        await Pair.CreateTestMap();
        var quantum = SEntMan.System<QuantumServerSystem>();
        var cycle = SEntMan.System<FloatCycleSystem>();
        var hands = SEntMan.System<SharedHandsSystem>();
        var zones = SEntMan.System<FishingZoneSystem>();
        var transform = SEntMan.System<SharedTransformSystem>();
        var timing = Server.ResolveDependency<IGameTiming>();
        var session = ServerSession!;
        EntityUid server = default;
        EntityUid grid = default;
        EntityUid actor = default;
        EntityUid rod = default;
        EntityUid lure = default;
        EntityUid? previousAttachment = null;
        QuantumServerComponent? run = null;
        EntityCoordinates origin = default;
        EntityCoordinates target = default;
        HashSet<EntityUid> baseline = [];
        uint nonce = 0;
        NetEntity netActor = default;
        NetEntity netRod = default;
        float settledDistance = 0f;
        Vector2 settledActor = default;

        try
        {
            await Server.WaitAssertion(() =>
            {
                server = SSpawnAtPosition(null, TestMap!.GridCoords);
                run = SEntMan.AddComponent<QuantumServerComponent>(server);
                Assert.That(quantum.TryColdBoot(server, "LoneStarLake"), Is.True);
                grid = run.DomainGridUid!.Value;
                origin = new EntityCoordinates(grid, new Vector2(originX, originY));
                target = new EntityCoordinates(grid, new Vector2(aimX, originY));

                // Real domain load and physical mapped rods; stage a connected
                // participant at the bank for setup, not an admin or test rod.
                var originals = new List<EntityUid>();
                var rods = SEntMan.AllEntityQueryEnumerator<FishingRodComponent, TransformComponent, MetaDataComponent>();
                while (rods.MoveNext(out var candidate, out var comp, out var xform, out var metadata))
                {
                    if (xform.GridUid != grid || metadata.EntityPrototype?.ID != "ArcaneLoneStarLoanerRod")
                        continue;

                    Assert.That(comp.ExternalCycle, Is.True);
                    Assert.That(SEntMan.HasComponent<LoneStarLoanerRuntimeComponent>(candidate), Is.True);
                    originals.Add(candidate);
                }

                Assert.That(originals, Has.Count.EqualTo(6), "All six original map rods must receive runtime authority.");
                rod = originals[0];
                actor = SSpawnAtPosition("MobHuman", origin);
                previousAttachment = session.AttachedEntity;
                Server.PlayerMan.SetAttachedEntity(session, actor);
                SEntMan.AddComponent<AvatarConnectionComponent>(actor).Server = server;
                run.ActiveConnections.Add(actor);
                netActor = SEntMan.GetNetEntity(actor);
                netRod = SEntMan.GetNetEntity(rod);

                // Same prototype in the same live domain is not an issued map rod.
                var clone = SSpawnAtPosition("ArcaneLoneStarLoanerRod", origin);
                Assert.That(SEntMan.HasComponent<LoneStarLoanerRuntimeComponent>(clone), Is.False);
                Assert.That(hands.TryPickup(actor, clone, animate: false), Is.True);
                Cast(clone, target);
                Assert.That(cycle.GetState(actor), Is.Null);
                Assert.That(SComp<FishingRodComponent>(clone).FishingLure, Is.Null);
                Assert.That(hands.TryDrop(actor, clone, origin), Is.True);
                SEntMan.DeleteEntity(clone);

                transform.SetCoordinates(rod, origin);
                Assert.That(hands.TryPickup(actor, rod, animate: false), Is.True);
                Assert.That(zones.TryGetZone(actor, out _), Is.False);
                run.ActiveConnections.Remove(actor);
                Cast(rod, target);
                Assert.That(cycle.GetState(actor), Is.Null, "An inactive avatar must not cast an issued loaner.");
                Assert.That(SComp<FishingRodComponent>(rod).FishingLure, Is.Null);
                run.ActiveConnections.Add(actor);
                Cast(rod, TestMap.GridCoords);
                Assert.That(cycle.GetState(actor), Is.Null, "An issued loaner cannot cast across maps.");
                Assert.That(SComp<FishingRodComponent>(rod).FishingLure, Is.Null);
                baseline = FishOnMap(grid);
            });

            // Allow the real client attachment and held item to replicate.
            await Pair.RunTicksSync(16);
            await Server.WaitAssertion(() =>
            {
                Cast(rod, target);
                lure = SComp<FishingRodComponent>(rod).FishingLure!.Value;
                Assert.That(SEntMan.HasComponent<ThrownItemComponent>(lure), Is.True);
                Assert.That(SComp<FishingLureComponent>(lure).ExternalCycle, Is.True);
                Assert.That(cycle.GetState(actor)?.Phase, Is.EqualTo(FloatPhase.Cast));
                nonce = cycle.GetState(actor)!.Value.Nonce;
            });

            var nibble = false;
            var poll = Pair.SecondsToTicks(0.25f);
            for (var elapsed = 0; elapsed < Pair.SecondsToTicks(45) && !nibble; elapsed += poll)
            {
                await Pair.RunTicksSync(poll);
                await Server.WaitAssertion(() =>
                {
                    Assert.That(cycle.GetState(actor), Is.Not.Null);
                    nibble = cycle.GetState(actor)?.Phase == FloatPhase.Nibble;
                    Assert.That(SComp<FishingRodComponent>(rod).FishingLure, Is.EqualTo(lure));
                });
            }

            Assert.That(nibble, Is.True, "The original public water must produce an actual bite.");
            await Server.WaitAssertion(() =>
            {
                Assert.That(SEntMan.HasComponent<ThrownItemComponent>(lure), Is.False);
                Assert.That(zones.TryGetZone(lure, out var water), Is.True);
                Assert.That(SComp<MetaDataComponent>(water.Owner).EntityPrototype?.ID, Is.EqualTo(expectedWater));
                Assert.That(SEntMan.HasComponent<ActiveFishingRodComponent>(rod), Is.False);
                Assert.That(SEntMan.HasComponent<ActiveFisherComponent>(actor), Is.False);
                Assert.That(run!.ObjectivePoints, Is.Zero);
                Assert.That(FishOnMap(grid), Is.EquivalentTo(baseline));
                settledActor = transform.GetWorldPosition(actor);
                settledDistance = Vector2.Distance(settledActor, transform.GetWorldPosition(lure));
                Assert.That(settledDistance, Is.GreaterThan(3f));

                // The exact shared sampling is used by both the authoritative check
                // and the circular client dial. Both marker and target sector move.
                var state = cycle.GetState(actor)!.Value;
                var start = state.NibbleStartedAt;
                var later = start + TimeSpan.FromSeconds(0.5);
                Assert.That(FloatStrikeTiming.Sample(start, start, state.NibbleEndsAt).Position,
                    Is.Not.EqualTo(FloatStrikeTiming.Sample(later, start, state.NibbleEndsAt).Position));
                Assert.That(FloatStrikeTiming.SampleZone(start, start, state.StrikeZoneMin, state.StrikeZoneMax).Min,
                    Is.Not.EqualTo(FloatStrikeTiming.SampleZone(later, start, state.StrikeZoneMin, state.StrikeZoneMax).Min));
            });
            await Pair.RunTicksSync(6);
            await Client.WaitAssertion(() =>
            {
                var view = CEntMan.System<FloatCycleClientSystem>().CurrentView;
                Assert.That(view, Is.Not.Null);
                Assert.That(view!.Nonce, Is.EqualTo(nonce));
                Assert.That(view.Actor, Is.EqualTo(netActor));
                Assert.That(view.Rod, Is.EqualTo(netRod));
                Assert.That(view.Phase, Is.EqualTo(FloatPhase.Nibble));
                Assert.That(view.DistanceTenths, Is.Positive);
                Assert.That(view.StrikeZoneMax, Is.GreaterThan(view.StrikeZoneMin));
            });

            // Real use-in-hand, not a server shortcut accepting a strike packet.
            var accepted = false;
            for (var i = 0; i < Pair.SecondsToTicks(5.55f) && !accepted; i++)
            {
                await Server.WaitAssertion(() =>
                {
                    var state = cycle.GetState(actor)!.Value;
                    Assert.That(state.Phase, Is.EqualTo(FloatPhase.Nibble));
                    var marker = FloatStrikeTiming.Sample(timing.CurTime, state.NibbleStartedAt, state.NibbleEndsAt);
                    var sector = FloatStrikeTiming.SampleZone(timing.CurTime, state.NibbleStartedAt,
                        state.StrikeZoneMin, state.StrikeZoneMax);
                    if (!FloatStrikeTiming.IsInside(marker.Position, sector.Min, sector.Max))
                        return;

                    Assert.That(hands.TryUseItemInHand(actor), Is.True);
                    Assert.That(cycle.GetState(actor)?.Phase, Is.EqualTo(FloatPhase.Strike));
                    accepted = true;
                });
                if (!accepted)
                    await Pair.RunTicksSync(1);
            }

            Assert.That(accepted, Is.True);
            await Pair.RunTicksSync(6);
            await Client.WaitAssertion(() => Assert.That(CEntMan.System<FloatCycleClientSystem>().StrikeAcceptedAt, Is.Not.Null));

            // Real connected client packets, as used by the wheel/key controls.
            // Their source/UI mapping is verified separately in actual GUI.
            var ready = false;
            var cadence = Pair.SecondsToTicks(0.25f);
            var pulls = 0;
            var releases = 0;
            for (var i = 0; i < 100 && !ready; i++)
            {
                var intent = FloatIntent.Neutral;
                await Server.WaitAssertion(() =>
                {
                    Assert.That(cycle.GetState(actor), Is.Not.Null);
                    var state = cycle.GetState(actor)!.Value;
                    ready = state.Phase == FloatPhase.Ready;
                    if (!ready)
                    {
                        Assert.That(state.Phase, Is.EqualTo(FloatPhase.Strike).Or.EqualTo(FloatPhase.Fight));
                        intent = state.Tension >= 0.65f ? FloatIntent.Release : FloatIntent.Pull;
                        if (intent == FloatIntent.Pull)
                            pulls++;
                        else
                            releases++;
                    }
                });
                if (ready)
                    break;
                await Client.WaitPost(() => CEntMan.EntityNetManager.SendSystemNetworkMessage(new FloatCycleInputEvent(nonce, intent)));
                await Pair.RunTicksSync(cadence);
            }

            Assert.That(ready, Is.True, "The real public water must permit a completed fight.");
            Assert.That(pulls, Is.Positive);
            Assert.That(releases, Is.Positive);
            await Pair.RunTicksSync(6);
            await Client.WaitAssertion(() =>
            {
                var view = CEntMan.System<FloatCycleClientSystem>().CurrentView;
                Assert.That(view?.Phase, Is.EqualTo(FloatPhase.Ready));
            });

            await Server.WaitAssertion(() =>
            {
                Assert.That(FishOnMap(grid), Is.EquivalentTo(baseline));
                Assert.That(run!.ObjectivePoints, Is.Zero);
                Assert.That(Vector2.Distance(settledActor, transform.GetWorldPosition(actor)), Is.LessThan(0.1f));
                Assert.That(Vector2.Distance(settledActor, transform.GetWorldPosition(lure)), Is.LessThanOrEqualTo(3f));
                Assert.That(hands.TryUseItemInHand(actor), Is.True);
                Assert.That(cycle.GetState(actor), Is.Null);
                Assert.That(run.ObjectivePoints, Is.EqualTo(1));
                var caught = FishOnMap(grid);
                caught.ExceptWith(baseline);
                Assert.That(caught, Has.Count.EqualTo(1));
                var fish = caught.Single();
                Assert.That(SEntMan.HasComponent<ItemComponent>(fish), Is.True);
                Assert.That(SEntMan.IsQueuedForDeletion(fish), Is.False);
                var actual = SComp<MetaDataComponent>(fish).EntityPrototype!.ID;
                Assert.That(Allowed(expectedWater), Does.Contain(actual));
                hands.TryUseItemInHand(actor);
                Assert.That(run.ObjectivePoints, Is.EqualTo(1));
            });
            await Pair.RunTicksSync(12);
            await Client.WaitAssertion(() =>
            {
                var presentation = CEntMan.System<FloatCycleClientSystem>();
                Assert.That(presentation.CurrentView, Is.Null);
                Assert.That(presentation.LastOutcome, Is.EqualTo(FloatOutcome.Landed));
            });
            await Server.WaitAssertion(() =>
            {
                Assert.That(run!.ObjectivePoints, Is.EqualTo(1));
                var caught = FishOnMap(grid);
                caught.ExceptWith(baseline);
                Assert.That(caught, Has.Count.EqualTo(1));
                Assert.That(SEntMan.EntityExists(lure), Is.False);
                Assert.That(SComp<FishingRodComponent>(rod).FishingLure, Is.Null);
            });
        }
        finally
        {
            await Server.WaitPost(() =>
            {
                if (actor != default && session.AttachedEntity == actor)
                    Server.PlayerMan.SetAttachedEntity(session, previousAttachment);
                if (run?.DomainMapUid is not null)
                {
                    run.ActiveConnections.Remove(actor);
                    quantum.StopDomain((server, run), immediate: true);
                }
            });
        }

        void Cast(EntityUid held, EntityCoordinates coordinates)
        {
            var action = new ThrowFishingLureActionEvent { Performer = actor, Target = coordinates };
            SEntMan.EventBus.RaiseLocalEvent(held, action);
        }
    }

    private HashSet<EntityUid> FishOnMap(EntityUid grid)
    {
        var mapUid = SComp<TransformComponent>(grid).MapUid;
        HashSet<EntityUid> result = [];
        var query = SEntMan.AllEntityQueryEnumerator<FishComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.MapUid == mapUid)
                result.Add(uid);
        }

        return result;
    }

    private static string[] Allowed(string zone) => zone switch
    {
        "ArcaneLoneStarCoveFishingWater" =>
        [
            "ArcaneFishBlacktailShiner", "ArcaneFishBluegill", "ArcaneFishGoldenShiner",
            "ArcaneFishGrassPickerel", "ArcaneFishGreenSunfish", "ArcaneFishRedearSunfish",
            "ArcaneFishSpottedBass", "ArcaneFishWhiteCrappie",
        ],
        "ArcaneLoneStarDamFishingWater" =>
        [
            "ArcaneFishBlacktailShiner", "ArcaneFishBluegill", "ArcaneFishChannelCatfish",
            "ArcaneFishGreenSunfish", "ArcaneFishRedearSunfish", "ArcaneFishSmallmouthBuffalo",
            "ArcaneFishWhiteCrappie",
        ],
        _ => throw new ArgumentOutOfRangeException(nameof(zone)),
    };
}
