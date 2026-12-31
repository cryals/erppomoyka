// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Linq;
using System.Numerics;
using Content.Arcane.Client.Fishing;
using Content.Client.Gameplay;
using Content.Arcane.Common.Bitrunning.Components;
using Content.Arcane.Server.Bitrunning.Systems;
using Content.Arcane.Server.Fishing;
using Content.Arcane.Shared.Bitrunning;
using Content.Arcane.Shared.Bitrunning.Components;
using Content.Arcane.Shared.Fishing;
using Content.Goobstation.Shared.Fishing.Components;
using Content.Goobstation.Shared.Fishing.Events;
using Content.IntegrationTests.Fixtures;
using Content.Server.Power.Components;
using Content.Server.Power.EntitySystems;
using Content.Shared.Doors.Components;
using Content.Shared.Light.Components;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Content.Shared.DeviceLinking;
using Content.Shared.Interaction;
using Content.Shared.Input;
using Content.Shared.Inventory;
using Content.Shared.Movement.Components;
using Content.Shared.Storage;
using Content.Shared.Storage.Components;
using Content.Shared.Storage.EntitySystems;
using Content.Shared.Mind;
using Robust.Client.Input;
using Robust.Client.State;
using Robust.Shared.Containers;
using Robust.Shared.Input;
using Robust.Shared.Physics.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Item;
using Content.Shared.Throwing;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Timing;
using Robust.UnitTesting.Pool;

namespace Content.IntegrationTests.Tests._Arcane.Fishing;

/// <summary>
/// Uses the actual catalog Mudwater route, original loaners and stock
/// water tables. No substituted water, accelerated bite, or forced species.
/// </summary>
[TestOf(typeof(FloatCycleSystem))]
public sealed class MudwaterLoanerCircularPilotTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true, Fresh = true, Destructive = true, ServerSeed = 47301 };

    [TestCase("ArcaneMudwaterSummerBendFishingWater", 11.5f, 21.5f, 15.5f)]
    [TestCase("ArcaneMudwaterPikeShoalFishingWater", 10.5f, 6.5f, 14.5f)]
    public async Task OriginalLoanerOnMudwaterPilotWaterSendsCircularViewAndAwardsRealFish(
        string expectedWater, float originX, float originY, float aimX)
    {
        await Pair.CreateTestMap();
        var quantum = SEntMan.System<QuantumServerSystem>();
        var cycle = SEntMan.System<FloatCycleSystem>();
        var published = SEntMan.System<VerifiedCatchPublicationProbeSystem>();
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
        EntityUid pod = default, body = default, domainMap = default, stationMap = default;
        EntityUid heldReward = default;
        HashSet<EntityUid> stationFish = [];
        Entity<MindComponent>? createdMind = null;
        EntityUid[] mapLoaners = [];
        var minds = SEntMan.System<SharedMindSystem>();
        var containers = SEntMan.System<SharedContainerSystem>();
        QuantumServerComponent? run = null;
        EntityCoordinates origin = default;
        EntityCoordinates target = default;
        HashSet<EntityUid> baseline = [];
        uint nonce = 0;
        NetEntity netActor = default;
        NetEntity netRod = default;
        MudwaterBaitSlotState reservedBait = default;
        float settledDistance = 0f;
        Vector2 settledActor = default;

        try
        {
            await Server.WaitAssertion(() =>
            {
                var station = TestMap!.GridCoords;
                server = SSpawnAtPosition("QuantumServer", station);
                pod = SSpawnAtPosition("Netpod", station.Offset(Vector2.UnitX));
                SEntMan.RemoveComponent<ApcPowerReceiverComponent>(server);
                SEntMan.RemoveComponent<ApcPowerReceiverComponent>(pod);
                // Explicit fixture funding only, not a claim of earning shared points.
                SComp<QuantumServerComponent>(server).Points = 1;
                Assert.That(quantum.TryColdBoot(server, "MudwaterRiver"), Is.True);
                run = SComp<QuantumServerComponent>(server);
                domainMap = run.DomainMapUid!.Value;
                grid = run.DomainGridUid!.Value;
                Assert.That(run.SpawnCoordinates, Is.EqualTo(new EntityCoordinates(grid, new Vector2(7.5f, 24.5f))));
                Assert.That(run.ExitCoordinates, Is.EqualTo(new EntityCoordinates(grid, new Vector2(3.5f, 18.5f))));
                Assert.That(run.CacheCoordinates, Is.EqualTo(new EntityCoordinates(grid, new Vector2(3.5f, 22.5f))));
                Assert.That(run.ObjectiveGoal, Is.EqualTo(5));

                var mind = minds.CreateMind(session.UserId, "Mudwater pilot loaner");
                createdMind = mind;
                SEntMan.System<SharedDeviceLinkSystem>().SaveLinks(null, server, pod,
                    [("BitrunningServerSource", "BitrunningNetpodSink")]);
                Assert.That(SComp<NetpodComponent>(pod).LinkedServer, Is.EqualTo(server));
                body = SSpawnAtPosition("MobHuman", station.Offset(Vector2.UnitX));
                stationMap = SComp<TransformComponent>(body).MapUid!.Value;
                stationFish = FishOnMap(TestMap!.Grid.Owner);
                minds.TransferTo(mind.Owner, body, mind: mind.Comp);
                Assert.That(session.AttachedEntity, Is.EqualTo(body));
                Assert.That(containers.Insert(body, containers.GetContainer(pod, "netpod-body")), Is.True);
                Assert.That(SComp<NetpodComponent>(pod).Occupant, Is.EqualTo(body));
                Assert.That(quantum.TryConnectRunner(server, pod, body), Is.True);
                actor = session.AttachedEntity!.Value;
                published.Arm(actor);
                Assert.That(actor, Is.Not.EqualTo(body));
                Assert.That(SComp<AvatarConnectionComponent>(actor).OriginalBody, Is.EqualTo(body));
                Assert.That(SComp<AvatarConnectionComponent>(actor).Server, Is.EqualTo(server));
                Assert.That(run.ActiveConnections, Does.Contain(actor));
                Assert.That(SComp<TransformComponent>(actor).MapUid, Is.EqualTo(domainMap));
                origin = new EntityCoordinates(grid, new Vector2(originX, originY));
                target = new EntityCoordinates(grid, new Vector2(aimX, originY));

                // Real domain load and physical mapped rods; stage a connected
                // participant at the bank for setup, not an admin or test rod.
                var originals = new List<EntityUid>();
                var rods = SEntMan.AllEntityQueryEnumerator<FishingRodComponent, TransformComponent, MetaDataComponent>();
                while (rods.MoveNext(out var candidate, out var comp, out var xform, out var metadata))
                {
                    if (xform.GridUid != grid || metadata.EntityPrototype?.ID != "ArcaneMudwaterLoanerRod")
                        continue;

                    Assert.That(comp.ExternalCycle, Is.True);
                    Assert.That(SEntMan.HasComponent<MudwaterLoanerRuntimeComponent>(candidate), Is.True);
                    originals.Add(candidate);
                }

                Assert.That(originals, Has.Count.EqualTo(2), "Both original map rods must receive runtime authority.");
                mapLoaners = originals.ToArray();
                rod = originals[0];
                netActor = SEntMan.GetNetEntity(actor);
                netRod = SEntMan.GetNetEntity(rod);
                // Actual connected avatar placed at a dry bank for this fishing fixture, not route traversal.
                transform.SetCoordinates(actor, origin);

                // Same prototype in the same live domain is not an issued map rod.
                var clone = SSpawnAtPosition("ArcaneMudwaterLoanerRod", origin);
                Assert.That(SEntMan.HasComponent<MudwaterLoanerRuntimeComponent>(clone), Is.False);
                Assert.That(hands.TryPickup(actor, clone, animate: false), Is.True);
                Cast(clone, target);
                Assert.That(cycle.GetState(actor), Is.Null);
                Assert.That(SComp<FishingRodComponent>(clone).FishingLure, Is.Null);
                Assert.That(hands.TryDrop(actor, clone, origin), Is.True);
                SEntMan.DeleteEntity(clone);

                // Pick up the original from the rack from a real accessible aisle; stage the actor only.
                transform.SetCoordinates(actor, new EntityCoordinates(grid, new Vector2(4.5f, 24.5f)));
                Assert.That(SEntMan.System<SharedInteractionSystem>().InRangeUnobstructed(actor, rod), Is.True);
                Assert.That(hands.TryPickup(actor, rod, animate: false), Is.True);
                // The exact authorized original, not just a clone, must reject an empty cast.
                transform.SetCoordinates(actor, origin);
                Assert.That(SEntMan.System<MudwaterLoanerBaitSystem>().TryReadSlotState(rod,out var empty)&&empty.Bait==null,Is.True);
                Cast(rod,target);
                Assert.That(cycle.GetState(actor),Is.Null);
                Assert.That(SComp<FishingRodComponent>(rod).FishingLure,Is.Null);
                Assert.That(run.ObjectivePoints,Is.Zero);
                transform.SetCoordinates(actor,new EntityCoordinates(grid,new Vector2(5.5f,24.5f)));
                var physicalStock=MudwaterNativeBaitTestSupport.OpenCabin(SEntMan,actor,grid);
                MudwaterNativeBaitTestSupport.Load(SEntMan,actor,rod,physicalStock[0]);
                Assert.That(SEntMan.System<MudwaterLoanerBaitSystem>().TryCaptureUsable(rod,out reservedBait),Is.True);
                transform.SetCoordinates(actor, origin);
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

                // Authorized original rod, real closed eastern cell, no lure or fish.
                transform.SetCoordinates(actor, new EntityCoordinates(grid, new Vector2(22.5f, 14.5f)));
                Cast(rod, new EntityCoordinates(grid, new Vector2(22.5f, 18.5f)));
                Assert.That(cycle.GetState(actor), Is.Null);
                Assert.That(SComp<FishingRodComponent>(rod).FishingLure, Is.Null);
                Assert.That(run.ObjectivePoints, Is.Zero);
                Assert.That(FishOnMap(grid), Is.EquivalentTo(baseline));
                Assert.That(published.Observed, Is.Empty);
                transform.SetCoordinates(actor, origin);
            });

            // Genuine ordinary-lure landing must not bypass the modern public-water guard.
            EntityUid ordinary = default, ordinaryLure = default;
            await Server.WaitAssertion(() =>
            {
                Assert.That(hands.TryDrop(actor, rod, origin), Is.True);
                ordinary = SSpawnAtPosition("FishingRod", origin);
                Assert.That(hands.TryPickup(actor, ordinary, animate: false), Is.True);
                Cast(ordinary, target);
                ordinaryLure = SComp<FishingRodComponent>(ordinary).FishingLure!.Value;
                Assert.That(SEntMan.HasComponent<ThrownItemComponent>(ordinaryLure), Is.True);
                Assert.That(SComp<FishingLureComponent>(ordinaryLure).ExternalCycle, Is.False);
            });
            var legacySettled = false;
            for (var elapsed = 0; elapsed < Pair.SecondsToTicks(10f) && !legacySettled; elapsed++)
            {
                await Pair.RunTicksSync(1);
                await Server.WaitAssertion(() =>
                {
                    Assert.That(SComp<FishingRodComponent>(ordinary).FishingLure, Is.EqualTo(ordinaryLure));
                    var bodyState = SComp<PhysicsComponent>(ordinaryLure);
                    legacySettled = !SEntMan.HasComponent<ThrownItemComponent>(ordinaryLure) &&
                        !SEntMan.HasComponent<PendingFishingZoneLandingComponent>(ordinaryLure) &&
                        bodyState.BodyStatus == BodyStatus.OnGround && bodyState.LinearVelocity.LengthSquared() <= 0.01f;
                });
            }
            Assert.That(legacySettled, Is.True, "Use a naturally settled legacy lure, never synthesize StopThrow.");
            await Server.WaitAssertion(() =>
            {
                Assert.That(zones.TryGetZone(ordinaryLure, out var actual), Is.True);
                Assert.That(SComp<MetaDataComponent>(actual.Owner).EntityPrototype?.ID, Is.EqualTo(expectedWater));
                Assert.That(SEntMan.HasComponent<ActiveFishingRodComponent>(ordinary), Is.False);
                Assert.That(SEntMan.HasComponent<ActiveFisherComponent>(actor), Is.False);
                Assert.That(cycle.GetState(actor), Is.Null);
                Assert.That(run!.ObjectivePoints, Is.Zero);
                Assert.That(FishOnMap(grid), Is.EquivalentTo(baseline));
                Assert.That(published.Observed, Is.Empty, "Naturally settled but denied ordinary lure is not a catch receipt.");
                SEntMan.EventBus.RaiseLocalEvent(ordinary, new PullFishingLureActionEvent { Performer = actor });
                Assert.That(hands.TryDrop(actor, ordinary, origin), Is.True);
                SEntMan.DeleteEntity(ordinary);
                Assert.That(hands.TryPickup(actor, rod, animate: false), Is.True);
            });
            await Pair.RunTicksSync(2);
            await Server.WaitAssertion(() => Assert.That(SEntMan.Deleted(ordinaryLure), Is.True));

            // Allow the real client attachment and held item to replicate.
            await Pair.RunTicksSync(16);
            await Server.WaitAssertion(() =>
            {
                Assert.That(SEntMan.System<MudwaterLoanerBaitSystem>().MatchesUsable(reservedBait),Is.True,"Denied earlier casts must not consume or replace the original.");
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

            Assert.That(nibble, Is.True, "The original pilot water must produce an actual bite.");
            await Server.WaitAssertion(() =>
            {
                MudwaterNativeBaitTestSupport.Debited(SEntMan,reservedBait);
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

            Assert.That(ready, Is.True, "The real pilot water must permit a completed fight.");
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
                Assert.That(cycle.TryGetVerifiedCatch(fish, out var witness), Is.True);
                Assert.That(witness.ReceiptId, Is.Not.EqualTo(Guid.Empty));
                Assert.That(witness.Fish, Is.EqualTo(fish));
                Assert.That(witness.Prototype.Id, Is.EqualTo(actual));
                Assert.That(witness.Domain, Is.EqualTo("MudwaterRiver"));
                Assert.That(witness.Profile, Is.EqualTo(expectedWater));
                Assert.That(witness.User, Is.EqualTo(session.UserId));
                Assert.That(witness.Mind, Is.EqualTo(createdMind!.Value.Owner));
                Assert.That(witness.Actor, Is.EqualTo(actor));
                Assert.That(witness.Rod, Is.EqualTo(rod));
                Assert.That(witness.Lure, Is.EqualTo(lure));
                Assert.That(witness.Nonce, Is.EqualTo(nonce));
                Assert.That(witness.Server, Is.EqualTo(server));
                Assert.That(witness.MapUid, Is.EqualTo(domainMap));
                Assert.That(witness.Map, Is.EqualTo(transform.GetMapCoordinates(actor).MapId));
                Assert.That(witness.Grid, Is.EqualTo(grid));
                Assert.That(published.Observed, Is.EquivalentTo(new[] { (witness, true) }));
                hands.TryUseItemInHand(actor);
                Assert.That(run.ObjectivePoints, Is.EqualTo(1));
                Assert.That(published.Observed, Is.EquivalentTo(new[] { (witness, true) }));
            });
            await Pair.RunTicksSync(12);
            await Client.WaitAssertion(() =>
            {
                var presentation = CEntMan.System<FloatCycleClientSystem>();
                Assert.That(presentation.CurrentView, Is.Null);
                Assert.That(presentation.LastOutcome, Is.EqualTo(FloatOutcome.Landed));
            });
            // Let the genuine thrown reward finish approaching the bank before ordinary pickup.
            await Pair.RunTicksSync(Pair.SecondsToTicks(1.5f));
            await Server.WaitAssertion(() =>
            {
                Assert.That(run!.ObjectivePoints, Is.EqualTo(1));
                var caught = FishOnMap(grid);
                caught.ExceptWith(baseline);
                Assert.That(caught, Has.Count.EqualTo(1));
                Assert.That(SEntMan.EntityExists(lure), Is.False);
                Assert.That(SComp<FishingRodComponent>(rod).FishingLure, Is.Null);
                heldReward = caught.Single();
                Assert.That(SEntMan.System<SharedInteractionSystem>().InRangeUnobstructed(actor, heldReward), Is.True,
                    "The actual landed fish must be reachable on the bank, not an inaccessible visual reward.");
                Assert.That(hands.TryPickupAnyHand(actor, heldReward, animate: false), Is.True);
                Assert.That(hands.IsHolding(actor, heldReward), Is.True);
                Assert.That(SComp<TransformComponent>(heldReward).MapUid, Is.EqualTo(domainMap));
                Assert.That(FishOnMap(TestMap!.Grid.Owner), Is.EquivalentTo(stationFish));
                Assert.That(quantum.TryRequestDisconnectAvatar(actor, actor, false), Is.True);
            });
            await Pair.RunTicksSync(Pair.SecondsToTicks(6f));
            await Server.WaitAssertion(() =>
            {
                Assert.That(session.AttachedEntity, Is.EqualTo(body));
                Assert.That(SComp<TransformComponent>(body).MapUid, Is.EqualTo(stationMap));
                Assert.That(run!.ActiveConnections, Does.Not.Contain(actor));
                Assert.That(hands.IsHolding(body, heldReward), Is.False);
                Assert.That(SEntMan.EntityExists(heldReward), Is.True);
                Assert.That(SComp<TransformComponent>(heldReward).MapUid, Is.EqualTo(domainMap));
                Assert.That(FishOnMap(TestMap!.Grid.Owner), Is.EquivalentTo(stationFish));
                foreach (var original in mapLoaners)
                    Assert.That(SComp<TransformComponent>(original).MapUid, Is.EqualTo(domainMap));
                Assert.That(quantum.StopDomain((server, run), immediate: true), Is.True);
            });
            await Pair.RunTicksSync(2);
            await Server.WaitAssertion(() =>
            {
                Assert.That(SEntMan.Deleted(domainMap), Is.True);
                Assert.That(mapLoaners.All(original => SEntMan.Deleted(original)), Is.True);
                Assert.That(SEntMan.Deleted(heldReward), Is.True);
                Assert.That(FishOnMap(TestMap!.Grid.Owner), Is.EquivalentTo(stationFish));
            });
        }
        finally
        {
            await Server.WaitPost(() =>
            {
                if (run?.DomainMapUid is not null)
                    quantum.StopDomain((server, run), immediate: true);
                if (createdMind is { } mind)
                    minds.WipeMind(mind.Owner, mind.Comp);
                if (pod.IsValid() && !SEntMan.Deleted(pod))
                    SEntMan.DeleteEntity(pod);
            });
        }

        void Cast(EntityUid held, EntityCoordinates coordinates)
        {
            var action = new ThrowFishingLureActionEvent { Performer = actor, Target = coordinates };
            SEntMan.EventBus.RaiseLocalEvent(held, action);
        }
    }

    [Test]
    public async Task FixtureRouteNeverEntersOrdinaryRandomSelection()
    {
        await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var domains = SEntMan.System<BitrunningDomainSystem>();
            var quantum = SEntMan.System<QuantumServerSystem>();
            Assert.That(domains.TryGetDomain("MudwaterRiver", out var mudwater), Is.True);
            Assert.That(mudwater!.IsFishing, Is.True);
            Assert.That(mudwater.Difficulty, Is.EqualTo(BitrunningDifficulty.Peaceful));
            var server = SSpawnAtPosition(null, TestMap!.GridCoords);
            var run = SEntMan.AddComponent<QuantumServerComponent>(server);
            try
            {
                run.Points = 1; // Ensure the paid public route is affordable before random filtering.
                run.ScannerTier = 1;
                var oldEligible = domains.GetAllDomains()
                    .Where(d => d.Cost <= run.Points)
                    .Where(d => !d.HiddenUntilScanned || run.ScannerTier >= d.RequiredScannerTier)
                    .Where(d => d.Difficulty != BitrunningDifficulty.Extreme)
                    .ToArray();
                Assert.That(oldEligible.Select(d => d.ID), Does.Contain("MudwaterRiver"));
                var expected = oldEligible.Where(d => !d.IsFishing).Select(d => d.ID).ToArray();
                var candidates = quantum.GetRandomDomainCandidates(server);
                Assert.That(candidates, Is.EqualTo(expected));
                Assert.That(candidates, Does.Not.Contain("MudwaterRiver"));
                Assert.That(candidates, Does.Not.Contain("LoneStarLake"));
                Assert.That(candidates, Does.Contain("BreezeBay"));
                var chosen = quantum.GetRandomDomainId(server);
                Assert.That(chosen, Is.Not.Null);
                Assert.That(expected, Does.Contain(chosen));
            }
            finally
            {
                SEntMan.DeleteEntity(server);
            }
        });
    }

    [Test]
    public async Task FixtureColdBootHasClosedCabinAndThreePoweredLights()
    {
        await Pair.CreateTestMap();
        var quantum = SEntMan.System<QuantumServerSystem>();
        EntityUid server = default;
        QuantumServerComponent? run = null;
        try
        {
            await Server.WaitAssertion(() =>
            {
                server = SSpawnAtPosition(null, TestMap!.GridCoords);
                run = SEntMan.AddComponent<QuantumServerComponent>(server);
                // Explicit fixture funding only, not a claim of earning shared points.
                SComp<QuantumServerComponent>(server).Points = 1;
                Assert.That(quantum.TryColdBoot(server, "MudwaterRiver"), Is.True);
                var grid = run.DomainGridUid!.Value;
                Assert.That(run.SpawnCoordinates, Is.EqualTo(At(grid, 7.5f, 24.5f)));
                Assert.That(run.ExitCoordinates, Is.EqualTo(At(grid, 3.5f, 18.5f)));
                Assert.That(run.CacheCoordinates, Is.EqualTo(At(grid, 3.5f, 22.5f)));
                Assert.That(run.HasExplicitCacheMarker, Is.True);
                var doors = SEntMan.AllEntityQueryEnumerator<DoorComponent, TransformComponent, MetaDataComponent>();
                var positions = new List<EntityCoordinates>();
                while (doors.MoveNext(out var uid, out var door, out var xform, out var metadata))
                {
                    if (xform.GridUid != grid || metadata.EntityPrototype?.ID != "WoodDoor")
                        continue;
                    Assert.That(door.State, Is.EqualTo(DoorState.Closed));
                    Assert.That(SComp<PhysicsComponent>(uid).CanCollide, Is.True);
                    positions.Add(xform.Coordinates);
                }
                Assert.That(positions, Is.EquivalentTo(new[] { At(grid, 8.5f, 23.5f), At(grid, 5.5f, 21.5f), At(grid, 8.5f, 19.5f) }));

                Assert.That(SEntMan.HasComponent<ImplicitRoofComponent>(grid), Is.False);
                var roof = SComp<RoofComponent>(grid);
                var gridComp = SComp<MapGridComponent>(grid);
                var roofs = SEntMan.System<Content.Shared.Light.EntitySystems.SharedRoofSystem>();
                foreach (var tile in new[] { new Vector2i(7, 24), new Vector2i(3, 18), new Vector2i(5, 21), new Vector2i(8, 19), new Vector2i(8, 23) })
                    Assert.That(roofs.IsRooved((grid, gridComp, roof), tile), Is.True);
                foreach (var tile in new[] { new Vector2i(11, 21), new Vector2i(10, 6), new Vector2i(15, 21), new Vector2i(24, 18) })
                    Assert.That(roofs.IsRooved((grid, gridComp, roof), tile), Is.False);
            });
            await Pair.RunTicksSync(180);
            await Server.WaitAssertion(() =>
            {
                var grid = run!.DomainGridUid!.Value;
                var power = SEntMan.System<PowerReceiverSystem>();
                ApcPowerProviderComponent? provider = null;
                var providers = SEntMan.AllEntityQueryEnumerator<ApcPowerProviderComponent, TransformComponent, MetaDataComponent>();
                while (providers.MoveNext(out _, out var candidate, out var xform, out var metadata))
                {
                    if (xform.GridUid != grid || metadata.EntityPrototype?.ID != "APCBasic")
                        continue;
                    Assert.That(provider, Is.Null);
                    Assert.That(xform.Coordinates, Is.EqualTo(At(grid, 8.5f, 25.5f)));
                    provider = candidate;
                }
                Assert.That(provider?.Net, Is.Not.Null);
                var lamps = SEntMan.AllEntityQueryEnumerator<PoweredLightComponent, TransformComponent>();
                var lampPositions = new List<EntityCoordinates>();
                while (lamps.MoveNext(out var uid, out var lamp, out var xform))
                {
                    if (xform.GridUid != grid)
                        continue;
                    var receiver = SComp<ApcPowerReceiverComponent>(uid);
                    Assert.That(receiver.NeedsPower, Is.True);
                    Assert.That(receiver.Provider?.Net, Is.SameAs(provider!.Net));
                    Assert.That(receiver.PowerReceived, Is.GreaterThan(0));
                    Assert.That(power.IsPowered(uid, receiver), Is.True);
                    Assert.That(lamp.CurrentLit, Is.True);
                    lampPositions.Add(xform.Coordinates);
                }
                Assert.That(lampPositions, Is.EquivalentTo(new[] { At(grid, 3.5f, 23.5f), At(grid, 4.5f, 22.5f), At(grid, 4.5f, 20.5f) }));
            });
        }
        finally
        {
            if (run is not null)
                await Server.WaitPost(() => quantum.StopDomain((server, run), immediate: true));
        }

        static EntityCoordinates At(EntityUid grid, float x, float y) => new(grid, new Vector2(x, y));
    }

    [Test]
    public async Task NativeWalkThroughAllCabinDoorsAndExitSensorKeepsBothLoanersInDomain()
    {
        await Pair.CreateTestMap();
        var quantum = SEntMan.System<QuantumServerSystem>();
        var minds = SEntMan.System<SharedMindSystem>();
        var containers = SEntMan.System<SharedContainerSystem>();
        var hands = SEntMan.System<SharedHandsSystem>();
        var inventory = SEntMan.System<InventorySystem>();
        var interaction = SEntMan.System<SharedInteractionSystem>();
        EntityUid server = default, pod = default, body = default, avatar = default;
        EntityUid map = default, grid = default, stationMap = default;
        EntityUid crate = default, held = default, packed = default, backpack = default;
        EntityUid outsideNorth = default, outsideSouth = default, divider = default;
        EntityUid waterBottle = default, snack = default;
        NetEntity netAvatar = default;
        Entity<MindComponent>? created = null;
        EntityUid[] mapLoaners = [];

        try
        {
            await Server.WaitAssertion(() =>
            {
                var station = TestMap!.GridCoords;
                server = SSpawnAtPosition("QuantumServer", station);
                pod = SSpawnAtPosition("Netpod", station.Offset(Vector2.UnitX));
                SEntMan.RemoveComponent<ApcPowerReceiverComponent>(server);
                SEntMan.RemoveComponent<ApcPowerReceiverComponent>(pod);
                // Explicit fixture funding only, not a claim of earning shared points.
                SComp<QuantumServerComponent>(server).Points = 1;
                Assert.That(quantum.TryColdBoot(server, "MudwaterRiver"), Is.True);
                var run = SComp<QuantumServerComponent>(server);
                map = run.DomainMapUid!.Value;
                grid = run.DomainGridUid!.Value;
                Assert.That(run.SpawnCoordinates, Is.EqualTo(new EntityCoordinates(grid, new Vector2(7.5f, 24.5f))));
                Assert.That(run.ExitCoordinates, Is.EqualTo(new EntityCoordinates(grid, new Vector2(3.5f, 18.5f))));
                Assert.That(run.CacheCoordinates, Is.EqualTo(new EntityCoordinates(grid, new Vector2(3.5f, 22.5f))));
                Assert.That(run.HasExplicitCacheMarker, Is.True);

                var actualDoors = new List<Vector2>();
                var doors = SEntMan.AllEntityQueryEnumerator<DoorComponent, TransformComponent, MetaDataComponent>();
                while (doors.MoveNext(out var uid, out var door, out var xform, out var metadata))
                {
                    if (xform.GridUid != grid || metadata.EntityPrototype?.ID != "WoodDoor")
                        continue;
                    Assert.That(door.State, Is.EqualTo(DoorState.Closed));
                    Assert.That(SComp<PhysicsComponent>(uid).CanCollide, Is.True);
                    var pos = xform.Coordinates.Position;
                    actualDoors.Add(pos);
                    if (pos == new Vector2(8.5f, 23.5f))
                        outsideNorth = uid;
                    else if (pos == new Vector2(8.5f, 19.5f))
                        outsideSouth = uid;
                    else if (pos == new Vector2(5.5f, 21.5f))
                        divider = uid;
                }
                Assert.That(actualDoors, Is.EquivalentTo(new[] { new Vector2(8.5f, 23.5f), new Vector2(8.5f, 19.5f), new Vector2(5.5f, 21.5f) }));

                var stores = SEntMan.AllEntityQueryEnumerator<EntityStorageComponent, TransformComponent, MetaDataComponent>();
                while (stores.MoveNext(out var uid, out var storage, out var xform, out var metadata))
                {
                    if (xform.GridUid != grid || metadata.EntityPrototype?.ID != "CrateWooden" ||
                        xform.Coordinates.Position != new Vector2(5.5f, 25.5f))
                        continue;
                    Assert.That(crate.IsValid(), Is.False);
                    crate = uid;
                    Assert.That(storage.Open, Is.False);
                    // Exactly the native coldboot-issued physical portions, never an authored fake pile.
                    _=MudwaterNativeBaitTestSupport.OriginalCrate(SEntMan,crate,server,map,grid);
                }
                Assert.That(crate.IsValid(), Is.True);
                var rackPositions = new List<Vector2>();
                var stockEntities = SEntMan.AllEntityQueryEnumerator<MetaDataComponent, TransformComponent>();
                while (stockEntities.MoveNext(out var uid, out var metadata, out var xform))
                {
                    if (xform.GridUid != grid)
                        continue;
                    switch (metadata.EntityPrototype?.ID)
                    {
                        case "Rack":
                            rackPositions.Add(xform.Coordinates.Position);
                            break;
                        case "DrinkWaterBottleFull" when Vector2.DistanceSquared(xform.Coordinates.Position, new Vector2(6.69f, 18.55f)) < 0.000001f:
                            Assert.That(waterBottle.IsValid(), Is.False);
                            waterBottle = uid;
                            break;
                        case "FoodBreadPlainSlice" when Vector2.DistanceSquared(xform.Coordinates.Position, new Vector2(6.29f, 18.49f)) < 0.000001f:
                            Assert.That(snack.IsValid(), Is.False);
                            snack = uid;
                            break;
                    }
                }
                Assert.That(rackPositions, Is.EquivalentTo(new[] { new Vector2(3.5f, 25.5f), new Vector2(4.5f, 25.5f) }));
                Assert.That(waterBottle.IsValid(), Is.True);
                Assert.That(snack.IsValid(), Is.True);

                var rods = SEntMan.AllEntityQueryEnumerator<MudwaterLoanerRuntimeComponent, TransformComponent, MetaDataComponent>();
                var originals = new List<EntityUid>();
                while (rods.MoveNext(out var uid, out _, out var xform, out var metadata))
                {
                    if (xform.GridUid != grid || metadata.EntityPrototype?.ID != MudwaterLoanerRuntimeComponent.Prototype)
                        continue;
                    originals.Add(uid);
                    Assert.That(SComp<FishingRodComponent>(uid).ExternalCycle, Is.True);
                }
                mapLoaners = originals.ToArray();
                Assert.That(mapLoaners, Has.Length.EqualTo(2));
                Assert.That(mapLoaners.Select(uid => SComp<TransformComponent>(uid).Coordinates.Position),
                    Is.EquivalentTo(new[] { new Vector2(3.6f, 25.55f), new Vector2(4.52f, 25.53f) }));
                packed = mapLoaners[0];
                held = mapLoaners[1];

                var mind = minds.CreateMind(ServerSession!.UserId, "Mudwater native cottage route");
                created = mind;
                SEntMan.System<SharedDeviceLinkSystem>().SaveLinks(null, server, pod,
                    [("BitrunningServerSource", "BitrunningNetpodSink")]);
                Assert.That(SComp<NetpodComponent>(pod).LinkedServer, Is.EqualTo(server));
                body = SSpawnAtPosition("MobHuman", station.Offset(Vector2.UnitX));
                stationMap = SComp<TransformComponent>(body).MapUid!.Value;
                minds.TransferTo(mind.Owner, body, mind: mind.Comp);
                Assert.That(ServerSession.AttachedEntity, Is.EqualTo(body));
                Assert.That(containers.Insert(body, containers.GetContainer(pod, "netpod-body")), Is.True);
                Assert.That(SComp<NetpodComponent>(pod).Occupant, Is.EqualTo(body));
                Assert.That(quantum.TryConnectRunner(server, pod, body), Is.True);
                avatar = ServerSession.AttachedEntity!.Value;
                netAvatar = SEntMan.GetNetEntity(avatar);
                Assert.That(avatar, Is.Not.EqualTo(body));
                Assert.That(SComp<AvatarConnectionComponent>(avatar).OriginalBody, Is.EqualTo(body));
                Assert.That(run.ActiveConnections, Does.Contain(avatar));
                Assert.That(SComp<TransformComponent>(avatar).MapUid, Is.EqualTo(map));
            });

            // Same actual connected input path as the existing Lone Star walk test.
            await Pair.RunTicksSync(16);
            await Client.WaitPost(() => Client.ResolveDependency<IStateManager>().RequestStateChange<GameplayState>());
            await Pair.ReallyBeIdle(5);
            await Client.WaitAssertion(() => Assert.That(Client.ResolveDependency<Robust.Client.Player.IPlayerManager>().LocalEntity,
                Is.EqualTo(CEntMan.GetEntity(netAvatar))));
            var spawn = await Position();
            Assert.That(spawn.X, Is.EqualTo(7.5f).Within(0.13f));
            Assert.That(spawn.Y, Is.EqualTo(24.5f).Within(0.13f));

            await Key(EngineKeyFunctions.Walk, BoundKeyState.Down);
            try
            {
                // Reach actual finite supply crate from the aisle; E opens and closes it.
                await WalkAxis(5.5f, true);
                await PressTarget(ContentKeyFunctions.ActivateItemInWorld, crate);
                await Server.WaitAssertion(() =>
                {
                    Assert.That(SComp<EntityStorageComponent>(crate).Open, Is.True);
                    Assert.That(SComp<EntityStorageComponent>(crate).Contents.ContainedEntities, Is.Empty);
                    var originalStock=SComp<MudwaterBaitIssuerComponent>(crate).Originals;
                    Assert.That(originalStock.All(x=>!SEntMan.Deleted(x)&&SComp<TransformComponent>(x).MapUid==map&&SComp<TransformComponent>(x).GridUid==grid),Is.True);
                });
                await PressTarget(ContentKeyFunctions.ActivateItemInWorld, crate);
                await Server.WaitAssertion(() =>
                {
                    Assert.That(SComp<EntityStorageComponent>(crate).Open, Is.False);
                    Assert.That(SComp<EntityStorageComponent>(crate).Contents.ContainedEntities,Is.EquivalentTo(SComp<MudwaterBaitIssuerComponent>(crate).Originals));
                    var aisle = SComp<TransformComponent>(avatar).Coordinates;
                    Assert.That(inventory.TryGetSlotEntity(avatar, "back", out var back), Is.True);
                    backpack = back!.Value;
                    var storage = containers.GetContainer(backpack, StorageComponent.ContainerId);
                    foreach (var item in storage.ContainedEntities.ToArray())
                        Assert.That(containers.Remove(item, storage, destination: aisle), Is.True);
                });

                // The two rack rod centres are both within normal interaction reach from this aisle point.
                await WalkAxis(4.25f, true);
                await PressTarget(EngineKeyFunctions.Use, packed);
                await Server.WaitAssertion(() =>
                {
                    Assert.That(hands.IsHolding(avatar, packed), Is.True);
                    Assert.That(SEntMan.System<SharedStorageSystem>().Insert(backpack, packed, out _, user: avatar, playSound: false), Is.True);
                    Assert.That(containers.GetContainer(backpack, StorageComponent.ContainerId).ContainedEntities, Does.Contain(packed));
                    Assert.That(SComp<TransformComponent>(packed).ParentUid, Is.EqualTo(backpack));
                });
                await PressTarget(EngineKeyFunctions.Use, held);
                await Server.WaitAssertion(() => Assert.That(hands.IsHolding(avatar, held), Is.True));

                // Out the north exterior door, down the actual open exterior path, in the south door.
                await WalkAxis(7.5f, true);
                await WalkAxis(23.5f, false);
                await OpenDoor(outsideNorth);
                await WalkAxis(9.5f, true);
                Assert.That((await Position()).X, Is.GreaterThan(8.5f));
                await CloseDoor(outsideNorth);
                await WalkAxis(19.5f, false);
                await OpenDoor(outsideSouth);
                await WalkAxis(7.5f, true);
                Assert.That((await Position()).X, Is.LessThan(8.5f));
                await CloseDoor(outsideSouth);

                // Actual living room refreshments are reachable but are not fishing bait.
                await WalkAxis(6.5f, true);
                await Server.WaitAssertion(() =>
                {
                    Assert.That(interaction.InRangeUnobstructed(avatar, waterBottle), Is.True);
                    Assert.That(interaction.InRangeUnobstructed(avatar, snack), Is.True);
                });

                // Cross the middle door both directions. Keep the actual reward cache and exit clear.
                await WalkAxis(5.5f, true);
                await WalkAxis(20.5f, false);
                await OpenDoor(divider);
                await WalkAxis(22.5f, false);
                Assert.That((await Position()).Y, Is.GreaterThan(21.5f));
                await CloseDoor(divider);
                await OpenDoor(divider);
                await WalkAxis(20.5f, false);
                Assert.That((await Position()).Y, Is.LessThan(21.5f));
                await CloseDoor(divider);

                await WalkAxis(4.5f, true);
                await WalkAxis(19.5f, false);
                await WalkAxis(3.5f, true);
                await WalkAxis(18.5f, false);
                // Physical exit collision starts real five-second DoAfter. No direct disconnect request.
            }
            finally
            {
                await Key(EngineKeyFunctions.Walk, BoundKeyState.Up);
            }

            var timing = Server.ResolveDependency<IGameTiming>();
            await Pair.RunTicksSync((int) Math.Ceiling(6 / timing.TickPeriod.TotalSeconds));
            await Server.WaitAssertion(() =>
            {
                var run = SComp<QuantumServerComponent>(server);
                Assert.That(ServerSession!.AttachedEntity, Is.EqualTo(body));
                Assert.That(SComp<TransformComponent>(body).MapUid, Is.EqualTo(stationMap));
                Assert.That(run.ActiveConnections, Does.Not.Contain(avatar));
                Assert.That(SEntMan.Deleted(avatar), Is.False);
                Assert.That(SComp<TransformComponent>(held).MapUid, Is.EqualTo(map));
                Assert.That(SComp<TransformComponent>(held).ParentUid, Is.Not.EqualTo(avatar));
                Assert.That(SComp<TransformComponent>(packed).MapUid, Is.EqualTo(map));
                Assert.That(SComp<TransformComponent>(packed).ParentUid, Is.EqualTo(backpack));
                Assert.That(containers.GetContainer(backpack, StorageComponent.ContainerId).ContainedEntities, Does.Contain(packed));
                var loans = SEntMan.AllEntityQueryEnumerator<MetaDataComponent, TransformComponent>();
                var remaining = new List<EntityUid>();
                while (loans.MoveNext(out var uid, out var metadata, out var xform))
                {
                    if (metadata.EntityPrototype?.ID != MudwaterLoanerRuntimeComponent.Prototype)
                        continue;
                    Assert.That(xform.MapUid, Is.Not.EqualTo(stationMap));
                    if (xform.MapUid == map)
                        remaining.Add(uid);
                }
                Assert.That(remaining, Is.EquivalentTo(mapLoaners));
                Assert.That(quantum.StopDomain((server, run), immediate: true), Is.True);
            });
            await Pair.RunTicksSync(2);
            await Server.WaitAssertion(() =>
            {
                Assert.That(SEntMan.Deleted(map), Is.True);
                Assert.That(mapLoaners.All(uid => SEntMan.Deleted(uid)), Is.True);
                Assert.That(ServerSession!.AttachedEntity, Is.EqualTo(body));
            });
        }
        finally
        {
            await Server.WaitAssertion(() =>
            {
                if (SEntMan.TryGetComponent<QuantumServerComponent>(server, out var run) && run.DomainMapUid != null)
                    quantum.StopDomain((server, run), immediate: true);
                if (created is { } mind)
                    minds.WipeMind(mind.Owner, mind.Comp);
                if (pod.IsValid() && !SEntMan.Deleted(pod))
                    SEntMan.DeleteEntity(pod);
            });
        }

        async Task Key(BoundKeyFunction key, BoundKeyState state, NetEntity? target = null)
        {
            await Client.WaitPost(() =>
            {
                var clientAvatar = CEntMan.GetEntity(netAvatar);
                var inputManager = Client.ResolveDependency<IInputManager>();
                var input = CEntMan.System<Robust.Client.GameObjects.InputSystem>();
                var cursor = target is { } netTarget ? CEntMan.GetEntity(netTarget) : EntityUid.Invalid;
                var coords = target is null
                    ? CEntMan.GetComponent<TransformComponent>(clientAvatar).Coordinates
                    : CEntMan.GetComponent<TransformComponent>(cursor).Coordinates;
                var message = new ClientFullInputCmdMessage(CGameTiming.CurTick, CGameTiming.TickFraction,
                    inputManager.NetworkBindMap.KeyFunctionID(key))
                {
                    State = state,
                    Coordinates = coords,
                    Uid = cursor,
                };
                input.HandleInputCommand(Client.Session, key, message);
            });
        }

        async Task PressTarget(BoundKeyFunction key, EntityUid target)
        {
            NetEntity net = default;
            await Server.WaitAssertion(() =>
            {
                Assert.That(interaction.InRangeUnobstructed(avatar, target), Is.True);
                net = SEntMan.GetNetEntity(target);
            });
            await Pair.RunTicksSync(3);
            await Key(key, BoundKeyState.Down, net);
            try
            {
                await Pair.RunTicksSync(3);
            }
            finally
            {
                await Key(key, BoundKeyState.Up, net);
            }
            await Pair.RunTicksSync(3);
        }

        async Task OpenDoor(EntityUid door)
        {
            await Server.WaitAssertion(() =>
            {
                Assert.That(SComp<DoorComponent>(door).State, Is.EqualTo(DoorState.Closed));
                Assert.That(SComp<PhysicsComponent>(door).CanCollide, Is.True);
            });
            await PressTarget(ContentKeyFunctions.ActivateItemInWorld, door);
            await Pair.RunTicksSync(Pair.SecondsToTicks(0.8f));
            await Server.WaitAssertion(() =>
            {
                Assert.That(SComp<DoorComponent>(door).State, Is.EqualTo(DoorState.Open));
                Assert.That(SComp<PhysicsComponent>(door).CanCollide, Is.False);
            });
        }

        async Task CloseDoor(EntityUid door)
        {
            await PressTarget(ContentKeyFunctions.ActivateItemInWorld, door);
            await Pair.RunTicksSync(Pair.SecondsToTicks(0.8f));
            await Server.WaitAssertion(() =>
            {
                Assert.That(SComp<DoorComponent>(door).State, Is.EqualTo(DoorState.Closed));
                Assert.That(SComp<PhysicsComponent>(door).CanCollide, Is.True);
            });
        }

        async Task<Vector2> Position()
        {
            Vector2 actual = default;
            await Server.WaitAssertion(() =>
            {
                Assert.That(ServerSession!.AttachedEntity, Is.EqualTo(avatar));
                var xform = SComp<TransformComponent>(avatar);
                Assert.That(xform.Coordinates.EntityId, Is.EqualTo(grid));
                Assert.That(SComp<InputMoverComponent>(avatar).CanMove, Is.True);
                actual = xform.Coordinates.Position;
            });
            return actual;
        }

        async Task WalkAxis(float goal, bool horizontal)
        {
            var pos = await Position();
            var lateral = horizontal ? pos.Y : pos.X;
            for (var attempt = 0; attempt < 64; attempt++)
            {
                pos = await Position();
                var delta = goal - (horizontal ? pos.X : pos.Y);
                if (MathF.Abs(delta) <= 0.13f)
                {
                    Assert.That(horizontal ? pos.Y : pos.X, Is.EqualTo(lateral).Within(0.20f));
                    return;
                }
                BoundKeyFunction key = horizontal
                    ? (delta > 0 ? EngineKeyFunctions.MoveRight : EngineKeyFunctions.MoveLeft)
                    : (delta > 0 ? EngineKeyFunctions.MoveUp : EngineKeyFunctions.MoveDown);
                await Key(key, BoundKeyState.Down);
                try
                {
                    await Pair.RunTicksSync(MathF.Abs(delta) > 0.40f ? 5 : 1);
                }
                finally
                {
                    await Key(key, BoundKeyState.Up);
                }
                await Pair.RunTicksSync(5);
            }
            Assert.Fail($"Native walking did not reach coordinate {goal} (horizontal={horizontal}); last {pos}.");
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
        "ArcaneMudwaterSummerBendFishingWater" =>
        [
            "ArcaneFishLargemouthBass", "ArcaneFishWhiteCrappie", "ArcaneFishGrassPickerel",
        ],
        "ArcaneMudwaterPikeShoalFishingWater" =>
        [
            "ArcaneFishPumpkinseed", "ArcaneFishGrassPickerel", "ArcaneFishLargemouthBass",
            "ArcaneFishChainPickerel", "ArcaneFishWhiteCrappie",
        ],
        _ => throw new ArgumentOutOfRangeException(nameof(zone)),
    };
}
