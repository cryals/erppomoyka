
#nullable enable
using System.Linq;
using System.Numerics;
using Content.Arcane.Client.Fishing;
using Content.Arcane.Common.Bitrunning.Components;
using Content.Arcane.Server.Bitrunning.Components;
using Content.Arcane.Server.Bitrunning.Systems;
using Content.Arcane.Server.Fishing;
using Content.Arcane.Shared.Bitrunning.Components;
using Content.Arcane.Shared.Fishing;
using Content.Goobstation.Shared.Fishing.Components;
using Content.Goobstation.Shared.Fishing.Events;
using Content.IntegrationTests.Fixtures;
using Content.Server.Power.Components;
using Content.Shared.DeviceLinking;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Item;
using Content.Shared.Tag;
using Content.Shared.Mind;
using Content.Shared.Throwing;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Timing;
using Robust.UnitTesting.Pool;

namespace Content.IntegrationTests.Tests._Arcane.Fishing;

/// <summary>Actual public water, normal linked Netpod, nine original physical catches without objective manipulation.</summary>
[TestOf(typeof(FloatCycleSystem))]
public sealed class LoneStarVerifiedCatchTest : GameTest
{
    private sealed class LandingProbe : EntitySystem
    {
        private EntityUid? _actor;
        private bool _delete;
        public List<EntityUid> Observed { get; } = [];

        public override void Initialize()
        {
            SubscribeLocalEvent<TagComponent, FishCaughtEvent>(OnCaught);
        }

        public void Arm(EntityUid actor, bool delete = false)
        {
            _actor = actor;
            _delete = delete;
            Observed.Clear();
        }

        private void OnCaught(Entity<TagComponent> item, ref FishCaughtEvent args)
        {
            if (args.User != _actor || args.Fish != item.Owner)
                return;
            Observed.Add(item.Owner);
            if (_delete)
            {
                _delete = false;
                QueueDel(item.Owner);
            }
        }
    }

    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true, ServerSeed = 47301 };

    [Test]
    public async Task OriginalLoanerWitnessesSixthThroughNinthAndRejectsSpoofAndCallbackDeletion()
    {
        await Pair.CreateTestMap();
        var quantum = SEntMan.System<QuantumServerSystem>();
        var cycle = SEntMan.System<FloatCycleSystem>();
        var authority = SEntMan.System<LoneStarLoanerAuthoritySystem>();
        var minds = SEntMan.System<SharedMindSystem>();
        var containers = SEntMan.System<SharedContainerSystem>();
        var hands = SEntMan.System<SharedHandsSystem>();
        var interaction = SEntMan.System<SharedInteractionSystem>();
        var transform = SEntMan.System<SharedTransformSystem>();
        var zones = SEntMan.System<FishingZoneSystem>();
        var probe = SEntMan.System<LandingProbe>();
        var published = SEntMan.System<VerifiedCatchPublicationProbeSystem>();
        var timing = Server.ResolveDependency<IGameTiming>();
        EntityUid server = default, pod = default, body = default, actor = default, rod = default;
        EntityUid map = default, grid = default;
        Entity<MindComponent>? created = null;
        QuantumServerComponent? run = null;
        EntityCoordinates origin = default, target = default;
        var witnesses = new Dictionary<EntityUid, VerifiedFishingCatch>();
        var nonces = new HashSet<uint>();
        var allCastNonces = new HashSet<uint>();
        var junkUids = new HashSet<EntityUid>();
        var attemptCount = 0;
        var receiptIds = new HashSet<Guid>();
        const string profile = "ArcaneLoneStarCoveFishingWater";
        string[] allowed =
        [
            "ArcaneFishBlacktailShiner", "ArcaneFishBluegill", "ArcaneFishGoldenShiner",
            "ArcaneFishGrassPickerel", "ArcaneFishGreenSunfish", "ArcaneFishRedearSunfish",
            "ArcaneFishSpottedBass", "ArcaneFishWhiteCrappie",
        ];

        try
        {
            await Server.WaitAssertion(() =>
            {
                var station = TestMap!.GridCoords;
                server = SSpawnAtPosition("QuantumServer", station);
                pod = SSpawnAtPosition("Netpod", station.Offset(Vector2.UnitX));
                SEntMan.RemoveComponent<ApcPowerReceiverComponent>(server);
                SEntMan.RemoveComponent<ApcPowerReceiverComponent>(pod);
                Assert.That(quantum.TryColdBoot(server, "LoneStarLake"), Is.True);
                run = SComp<QuantumServerComponent>(server);
                Assert.That(run.ObjectiveGoal, Is.EqualTo(5));
                map = run.DomainMapUid!.Value;
                grid = run.DomainGridUid!.Value;
                origin = new EntityCoordinates(grid, new Vector2(7.5f, 11.5f));
                target = new EntityCoordinates(grid, new Vector2(11.5f, 11.5f));

                // Exact mapped original 285 at the existing rod rack, not a clone.
                var originals = new List<EntityUid>();
                var rods = SEntMan.AllEntityQueryEnumerator<LoneStarLoanerRuntimeComponent, TransformComponent, MetaDataComponent>();
                while (rods.MoveNext(out var candidate, out _, out var xform, out var metadata))
                {
                    if (xform.GridUid != grid || metadata.EntityPrototype?.ID != LoneStarLoanerRuntimeComponent.Prototype)
                        continue;
                    originals.Add(candidate);
                    if (Vector2.DistanceSquared(xform.Coordinates.Position, new Vector2(7.36f, 21.58f)) < 0.0001f)
                        rod = candidate;
                }
                Assert.That(originals, Has.Count.EqualTo(6));
                Assert.That(rod.IsValid(), Is.True);
                Assert.That(SComp<FishingRodComponent>(rod).ExternalCycle, Is.True);

                var mind = minds.CreateMind(ServerSession!.UserId, "Lone Star catch origin");
                created = mind;
                SEntMan.System<SharedDeviceLinkSystem>().SaveLinks(null, server, pod,
                    [("BitrunningServerSource", "BitrunningNetpodSink")]);
                Assert.That(SComp<NetpodComponent>(pod).LinkedServer, Is.EqualTo(server));
                body = SSpawnAtPosition("MobHuman", station.Offset(Vector2.UnitX));
                minds.TransferTo(mind.Owner, body, mind: mind.Comp);
                Assert.That(containers.Insert(body, containers.GetContainer(pod, "netpod-body")), Is.True);
                Assert.That(quantum.TryConnectRunner(server, pod, body), Is.True);
                actor = ServerSession.AttachedEntity!.Value;
                Assert.That(SComp<AvatarConnectionComponent>(actor).OriginalBody, Is.EqualTo(body));
                Assert.That(run.ActiveConnections, Does.Contain(actor));

                transform.SetCoordinates(actor, new EntityCoordinates(grid, new Vector2(7.5f, 20.5f)));
                Assert.That(interaction.InRangeUnobstructed(actor, rod), Is.True);
                Assert.That(hands.TryPickupAnyHand(actor, rod, animate: false), Is.True);
                if (!hands.TryGetActiveItem(actor, out var active) || active != rod)
                {
                    var hand = hands.EnumerateHands(actor).Single(name => hands.GetHeldItem(actor, name) == rod);
                    Assert.That(hands.TrySetActiveHand(actor, hand), Is.True);
                }
                Assert.That(authority.CanUse(actor, rod), Is.True);
                transform.SetCoordinates(actor, origin);
                probe.Arm(actor);
                published.Arm(actor);
            });
            await Pair.RunTicksSync(16);

            // Actual recall, no witness, no fish or objective changed.
            HashSet<EntityUid> recalledBaseline = [];
            EntityUid recalledLure = default;
            await Server.WaitAssertion(() =>
            {
                recalledBaseline = FishOnMap();
                Cast();
                recalledLure = SComp<FishingRodComponent>(rod).FishingLure!.Value;
                Assert.That(cycle.GetState(actor)?.Phase, Is.EqualTo(FloatPhase.Cast));
                SEntMan.EventBus.RaiseLocalEvent(rod, new PullFishingLureActionEvent { Performer = actor });
                Assert.That(cycle.GetState(actor), Is.Null);
                Assert.That(cycle.TryGetVerifiedCatch(recalledLure, out _), Is.False);
                Assert.That(probe.Observed, Is.Empty);
                Assert.That(published.Observed, Is.Empty);
                Assert.That(run!.ObjectivePoints, Is.Zero);
            });
            await Pair.RunTicksSync(12);
            await Server.WaitAssertion(() =>
            {
                Assert.That(SEntMan.EntityExists(recalledLure), Is.False);
                Assert.That(FishOnMap(), Is.EquivalentTo(recalledBaseline));
            });

            for (var catchIndex = 1; catchIndex <= 9; catchIndex++)
            {
                await ActualLand(catchIndex, deleteInCallback: false);
                TestContext.Progress.WriteLine($"Actual public fish {catchIndex}/9, distinct physical witnesses={witnesses.Count}.");
            }

            // Replay on genuine prior reward and spoof on an unearned fish after goal.
            // Neither creates a new authoritative witness; this does not change legacy event semantics.
            await Server.WaitAssertion(() =>
            {
                var finalPublication = published.Observed.Single();
                foreach (var (uid, expected) in witnesses)
                {
                    var duplicate = new FishCaughtEvent(uid, actor);
                    SEntMan.EventBus.RaiseLocalEvent(uid, ref duplicate);
                    Assert.That(cycle.TryGetVerifiedCatch(uid, out var after), Is.True);
                    Assert.That(after, Is.EqualTo(expected));
                }
                var fake = SSpawnAtPosition("ArcaneFishBluegill", origin);
                Assert.That(SEntMan.HasComponent<TagComponent>(fake), Is.True);
                Assert.That(cycle.TryGetVerifiedCatch(fake, out _), Is.False);
                var forged = new FishCaughtEvent(fake, actor);
                SEntMan.EventBus.RaiseLocalEvent(fake, ref forged);
                Assert.That(cycle.TryGetVerifiedCatch(fake, out _), Is.False);
                SEntMan.DeleteEntity(fake);
                Assert.That(published.Observed, Is.EquivalentTo(new[] { finalPublication }));
                Assert.That(run!.ObjectivePoints, Is.EqualTo(5));
                Assert.That(run.ObjectiveCompleted, Is.True);
            });
            await Pair.RunTicksSync(12);

            // Same genuine landing action as above, but the normal local event callback
            // queues the actual newly spawned fish for deletion before LiveAward returns.
            await ActualLand(10, deleteInCallback: true);
            await Server.WaitAssertion(() =>
            {
                Assert.That(witnesses, Has.Count.EqualTo(9));
                Assert.That(nonces, Has.Count.EqualTo(10));
                Assert.That(allCastNonces, Has.Count.EqualTo(10 + junkUids.Count));
                Assert.That(nonces.IsSubsetOf(allCastNonces), Is.True);
                Assert.That(junkUids.All(JunkOnMap().Contains), Is.True);
                Assert.That(run!.ObjectivePoints, Is.EqualTo(5));
                Assert.That(run.ObjectiveCompleted, Is.True);
                foreach (var (uid, expected) in witnesses)
                {
                    Assert.That(cycle.TryGetVerifiedCatch(uid, out var actual), Is.True);
                    Assert.That(actual, Is.EqualTo(expected));
                }
            });
        }
        finally
        {
            await Server.WaitPost(() =>
            {
                if (SEntMan.TryGetComponent<QuantumServerComponent>(server, out var liveRun) && liveRun.DomainMapUid != null)
                    quantum.StopDomain((server, liveRun), immediate: true);
                if (created is { } mind)
                    minds.WipeMind(mind.Owner, mind.Comp);
                if (pod.IsValid() && !SEntMan.Deleted(pod))
                    SEntMan.DeleteEntity(pod);
            });
            await Pair.RunUntilSynced();
        }

        void Cast() => SEntMan.EventBus.RaiseLocalEvent(rod,
            new ThrowFishingLureActionEvent { Performer = actor, Target = target });

        HashSet<EntityUid> FishOnMap()
        {
            HashSet<EntityUid> result = [];
            var query = SEntMan.AllEntityQueryEnumerator<FishComponent, TransformComponent>();
            while (query.MoveNext(out var uid, out _, out var xform))
            {
                if (xform.MapUid == map)
                    result.Add(uid);
            }
            return result;
        }

        HashSet<EntityUid> JunkOnMap()
        {
            HashSet<EntityUid> result = [];
            var query = SEntMan.AllEntityQueryEnumerator<MetaDataComponent, TransformComponent>();
            while (query.MoveNext(out var uid, out var metadata, out var xform))
                if (xform.MapUid == map && PublicFishingMixedCatchTableTest.Junk.Contains(metadata.EntityPrototype?.ID ?? string.Empty))
                    result.Add(uid);
            return result;
        }

        async Task ActualLand(int index, bool deleteInCallback)
        {
            // Same run and seed. Only a genuinely landed passive item may repeat
            // this fish ordinal. No retry on broken/failed fish or missing witness.
            while (attemptCount < 48)
            {
                attemptCount++;
                if (await ActualLandAttempt(index, deleteInCallback))
                    return;
            }
            Assert.Fail($"No genuine fish for ordinal {index} in 48 actual casts; no reseed or selector override.");
        }

        async Task<bool> ActualLandAttempt(int index, bool deleteInCallback)
        {
            EntityUid lure = default, caught = default, junk = default;
            uint nonce = 0;
            HashSet<EntityUid> baseline = [], junkBefore = [];
            int pointsBefore = 0;
            bool completionBefore = false, passive = false;
            await Server.WaitAssertion(() =>
            {
                Assert.That(run!.ObjectivePoints, Is.EqualTo(Math.Min(index - 1, 5)));
                Assert.That(authority.CanUse(actor, rod), Is.True);
                Assert.That(cycle.GetState(actor), Is.Null);
                Assert.That(SComp<FishingRodComponent>(rod).FishingLure, Is.Null);
                probe.Arm(actor, deleteInCallback);
                published.Arm(actor);
                baseline = FishOnMap();
                junkBefore = JunkOnMap();
                pointsBefore = run.Points;
                completionBefore = run.ObjectiveCompleted;
                Cast();
                lure = SComp<FishingRodComponent>(rod).FishingLure!.Value;
                var cast = cycle.GetState(actor)!.Value;
                nonce = cast.Nonce;
                Assert.That(allCastNonces.Add(nonce), Is.True);
                Assert.That(cast.Phase, Is.EqualTo(FloatPhase.Cast));
                Assert.That(SEntMan.HasComponent<ThrownItemComponent>(lure), Is.True);
            });

            var nibble = false;
            var poll = Pair.SecondsToTicks(0.25f);
            for (var elapsed = 0; elapsed < Pair.SecondsToTicks(45) && !nibble; elapsed += poll)
            {
                await Pair.RunTicksSync(poll);
                await Server.WaitAssertion(() =>
                {
                    var current = cycle.GetState(actor);
                    Assert.That(current, Is.Not.Null);
                    Assert.That(current!.Value.Nonce, Is.EqualTo(nonce));
                    nibble = current.Value.Phase == FloatPhase.Nibble;
                    Assert.That(SComp<FishingRodComponent>(rod).FishingLure, Is.EqualTo(lure));
                });
            }
            Assert.That(nibble, Is.True, $"Actual bite {index} did not arrive.");
            await Server.WaitAssertion(() =>
            {
                Assert.That(zones.TryGetZone(lure, out var water), Is.True);
                Assert.That(SComp<MetaDataComponent>(water.Owner).EntityPrototype?.ID, Is.EqualTo(profile));
                Assert.That(Vector2.Distance(transform.GetWorldPosition(actor), transform.GetWorldPosition(lure)),
                    Is.GreaterThan(3f));
                Assert.That(probe.Observed, Is.Empty);
                Assert.That(published.Observed, Is.Empty);
                Assert.That(FishOnMap(), Is.EquivalentTo(baseline));
            });

            var accepted = false;
            for (var tick = 0; tick < Pair.SecondsToTicks(5.55f) && !accepted; tick++)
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
            Assert.That(accepted, Is.True, $"Actual strike {index} did not succeed.");

            var ready = false;
            for (var step = 0; step < 100 && !ready; step++)
            {
                var intent = FloatIntent.Neutral;
                await Server.WaitAssertion(() =>
                {
                    var state = cycle.GetState(actor);
                    Assert.That(state, Is.Not.Null);
                    Assert.That(state!.Value.Nonce, Is.EqualTo(nonce));
                    ready = state.Value.Phase == FloatPhase.Ready;
                    if (!ready)
                    {
                        Assert.That(state.Value.Phase, Is.EqualTo(FloatPhase.Strike).Or.EqualTo(FloatPhase.Fight));
                        intent = state.Value.Tension >= 0.65f ? FloatIntent.Release : FloatIntent.Pull;
                    }
                });
                if (ready)
                    break;
                await Client.WaitPost(() => CEntMan.EntityNetManager.SendSystemNetworkMessage(new FloatCycleInputEvent(nonce, intent)));
                await Pair.RunTicksSync(poll);
            }
            Assert.That(ready, Is.True, $"Actual fight {index} did not reach Ready.");
            await Pair.RunTicksSync(6);
            await Client.WaitAssertion(() =>
            {
                var view = CEntMan.System<FloatCycleClientSystem>().CurrentView;
                Assert.That(view?.Phase, Is.EqualTo(FloatPhase.Ready));
                Assert.That(view!.Presentation, Is.EqualTo(FloatLinePresentation.Ordinary).Or.EqualTo(FloatLinePresentation.PassiveRetrieve));
                passive = view.Presentation == FloatLinePresentation.PassiveRetrieve;
            });

            await Server.WaitAssertion(() =>
            {
                Assert.That(FishOnMap(), Is.EquivalentTo(baseline));
                Assert.That(JunkOnMap(), Is.EquivalentTo(junkBefore));
                Assert.That(probe.Observed, Is.Empty);
                Assert.That(published.Observed, Is.Empty);
                Assert.That(hands.TryUseItemInHand(actor), Is.True);
                Assert.That(cycle.GetState(actor), Is.Null);
                if (passive)
                {
                    var actualJunk = JunkOnMap().Except(junkBefore).ToArray();
                    Assert.That(actualJunk, Has.Length.EqualTo(1));
                    junk = actualJunk.Single();
                    Assert.That(junkUids.Add(junk), Is.True);
                    Assert.That(SEntMan.HasComponent<ItemComponent>(junk), Is.True);
                    Assert.That(SEntMan.HasComponent<FishComponent>(junk), Is.False);
                    Assert.That(SEntMan.HasComponent<BitrunningFishObjectiveCreditedComponent>(junk), Is.False);
                    Assert.That(SEntMan.HasComponent<VerifiedFishingCatchComponent>(junk), Is.False);
                    Assert.That(cycle.TryGetVerifiedCatch(junk, out _), Is.False);
                    Assert.That(SComp<TransformComponent>(junk).GridUid, Is.EqualTo(grid));
                    Assert.That(FishOnMap(), Is.EquivalentTo(baseline));
                    Assert.That(probe.Observed, Is.Empty);
                    Assert.That(published.Observed, Is.Empty);
                    Assert.That(run!.ObjectivePoints, Is.EqualTo(Math.Min(index - 1, 5)));
                    Assert.That(run.ObjectiveCompleted, Is.EqualTo(completionBefore));
                    Assert.That(run.Points, Is.EqualTo(pointsBefore));
                    return;
                }
                Assert.That(JunkOnMap(), Is.EquivalentTo(junkBefore));
                Assert.That(nonces.Add(nonce), Is.True);
                Assert.That(probe.Observed, Has.Count.EqualTo(1));
                caught = probe.Observed.Single();
                Assert.That(run!.ObjectivePoints, Is.EqualTo(Math.Min(index, 5)));
                Assert.That(run.ObjectiveCompleted, Is.EqualTo(index >= 5));
                if (deleteInCallback)
                {
                    Assert.That(SEntMan.IsQueuedForDeletion(caught), Is.True);
                    Assert.That(cycle.TryGetVerifiedCatch(caught, out _), Is.False);
                    Assert.That(published.Observed, Is.Empty);
                    return;
                }

                Assert.That(FishOnMap().Except(baseline), Is.EquivalentTo(new[] { caught }));
                Assert.That(SEntMan.HasComponent<ItemComponent>(caught), Is.True);
                Assert.That(SEntMan.IsQueuedForDeletion(caught), Is.False);
                var prototype = SComp<MetaDataComponent>(caught).EntityPrototype!.ID;
                Assert.That(allowed, Does.Contain(prototype));
                Assert.That(cycle.TryGetVerifiedCatch(caught, out var witness), Is.True);
                Assert.That(witness.Fish, Is.EqualTo(caught));
                Assert.That(witness.Prototype.Id, Is.EqualTo(prototype));
                Assert.That(witness.Actor, Is.EqualTo(actor));
                Assert.That(witness.Rod, Is.EqualTo(rod));
                Assert.That(witness.Lure, Is.EqualTo(lure));
                Assert.That(witness.Nonce, Is.EqualTo(nonce));
                Assert.That(witness.User, Is.EqualTo(ServerSession!.UserId));
                Assert.That(witness.Mind, Is.EqualTo(created!.Value.Owner));
                Assert.That(witness.Map, Is.EqualTo(transform.GetMapCoordinates(actor).MapId));
                Assert.That(witness.MapUid, Is.EqualTo(map));
                Assert.That(witness.Grid, Is.EqualTo(grid));
                Assert.That(witness.Server, Is.EqualTo(server));
                Assert.That(witness.Profile, Is.EqualTo(profile));
                Assert.That(witness.Domain, Is.EqualTo("LoneStarLake"));
                Assert.That(witness.ReceiptId, Is.Not.EqualTo(Guid.Empty));
                Assert.That(receiptIds.Add(witness.ReceiptId), Is.True);
                Assert.That(published.Observed, Is.EquivalentTo(new[] { (witness, true) }));
                witnesses.Add(caught, witness);
            });
            await Pair.RunTicksSync(12);
            await Client.WaitAssertion(() =>
            {
                var presentation = CEntMan.System<FloatCycleClientSystem>();
                Assert.That(presentation.CurrentView, Is.Null);
                if (passive)
                    Assert.That(presentation.LastOutcome, Is.EqualTo(FloatOutcome.JunkLanded));
                else
                    Assert.That(presentation.LastOutcome,
                        Is.EqualTo(deleteInCallback ? FloatOutcome.Cancelled : FloatOutcome.Landed));
            });
            await Server.WaitAssertion(() =>
            {
                Assert.That(SEntMan.EntityExists(lure), Is.False);
                Assert.That(SComp<FishingRodComponent>(rod).FishingLure, Is.Null);
                if (passive)
                {
                    Assert.That(junk.IsValid(), Is.True);
                    Assert.That(JunkOnMap().Except(junkBefore), Is.EquivalentTo(new[] { junk }));
                    Assert.That(FishOnMap(), Is.EquivalentTo(baseline));
                    Assert.That(probe.Observed, Is.Empty);
                    Assert.That(published.Observed, Is.Empty);
                    Assert.That(cycle.TryGetVerifiedCatch(junk, out _), Is.False);
                    Assert.That(run!.ObjectivePoints, Is.EqualTo(Math.Min(index - 1, 5)));
                    Assert.That(run.Points, Is.EqualTo(pointsBefore));
                    return;
                }
                if (deleteInCallback)
                {
                    Assert.That(SEntMan.EntityExists(caught), Is.False);
                    Assert.That(cycle.TryGetVerifiedCatch(caught, out _), Is.False);
                    Assert.That(FishOnMap(), Is.EquivalentTo(baseline));
                    Assert.That(published.Observed, Is.Empty);
                    return;
                }

                Assert.That(FishOnMap().Except(baseline), Is.EquivalentTo(new[] { caught }));
                Assert.That(cycle.TryGetVerifiedCatch(caught, out var retained), Is.True);
                Assert.That(retained, Is.EqualTo(witnesses[caught]));
                Assert.That(published.Observed, Is.EquivalentTo(new[] { (retained, true) }));
            });
            if (passive)
                TestContext.Progress.WriteLine($"Actual junk UID {junk}, nonce {nonce}; fish ordinal {index} unchanged.");
            return !passive;
        }
    }
}

// Shared native test observation of the server-local post-award event. It does not award progress.
public sealed class VerifiedCatchPublicationProbeSystem : EntitySystem
{
    private EntityUid? _actor;
    internal readonly List<(VerifiedFishingCatch Witness, bool QueryMatches)> Observed = [];

    public override void Initialize()
    {
        SubscribeLocalEvent<VerifiedFishingCatchPublishedEvent>(OnPublished);
    }

    internal void Arm(EntityUid actor)
    {
        _actor = actor;
        Observed.Clear();
    }

    private void OnPublished(ref VerifiedFishingCatchPublishedEvent args)
    {
        var witness = args.Witness;
        if (witness.Actor != _actor)
            return;
        // This integration-test assembly is loaded on both sides. Resolve the server-only
        // system only while observing its genuine server-local event, never at client IoC startup.
        var cycle = EntityManager.System<FloatCycleSystem>();
        Observed.Add((witness, cycle.TryGetVerifiedCatch(witness.Fish, out var actual) && actual == witness));
    }
}
