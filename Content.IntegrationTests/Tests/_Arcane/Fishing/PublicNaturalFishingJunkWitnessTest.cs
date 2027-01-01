// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using System.Linq;
using Content.Arcane.Client.Fishing;
using Content.Arcane.Common.Bitrunning.Components;
using Content.Arcane.Server.Bitrunning.Components;
using Content.Arcane.Server.Bitrunning.Systems;
using Content.Arcane.Server.Fishing;
using Content.Arcane.Shared.Bitrunning;
using Content.Arcane.Shared.Bitrunning.Components;
using Content.Arcane.Shared.Bitrunning.Systems;
using Content.Arcane.Shared.Fishing;
using Content.Goobstation.Shared.Fishing.Components;
using Content.Arcane.Server.Fishing.Workbench;
using Content.Shared.Actions;
using Content.Shared.Actions.Components;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Power.Components;
using Content.Shared.Atmos;
using Content.Shared.DeviceLinking;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Item;
using Content.Shared.Mind;
using Content.Shared.Mobs.Systems;
using Content.Shared.Throwing;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._Arcane.Fishing;

/// <summary>One fixed-seed native ordinary public run at each real location. No forced table, species,
/// synthetic reward, re-seed, bait refill or second run. Fixture stages the avatar at authentic safe
/// points and bypasses station power only; movement/buttons/power have separate own acceptance tests.</summary>
[TestOf(typeof(FloatCycleSystem))]
public sealed class PublicNaturalFishingJunkWitnessTest : GameTest
{
    public override PoolSettings PoolSettings => new()
    {
        Connected = true, Dirty = true, Fresh = true, Destructive = true, ServerSeed = 47301,
    };

    [Test]
    public async Task NaturalPublicJunkOnTexasAndEarnedMissouriNeverLeavesTheirRuns()
    {
        PreFinalizeHook += () =>
        {
            var result = TestContext.CurrentContext.Result;
            if (result.Outcome.Status != global::NUnit.Framework.Interfaces.TestStatus.Failed)
                return;
            TestContext.Out.WriteLine(result.Message);
            TestContext.Out.WriteLine(result.StackTrace);
        };
        await Pair.CreateTestMap();
        var quantum = SEntMan.System<QuantumServerSystem>();
        var cycle = SEntMan.System<FloatCycleSystem>();
        var hands = SEntMan.System<SharedHandsSystem>();
        var actions = SEntMan.System<SharedActionsSystem>();
        var research = SEntMan.System<FishingResearchLifecycleSystem>();
        var minds = SEntMan.System<SharedMindSystem>();
        var containers = SEntMan.System<SharedContainerSystem>();
        var transform = SEntMan.System<SharedTransformSystem>();
        var zones = SEntMan.System<FishingZoneSystem>();
        var timing = Server.ResolveDependency<IGameTiming>();
        var caught = SEntMan.System<TexasMixedCatchAuthorityTest.MixedCatchEventObserver>();
        var published = SEntMan.System<VerifiedCatchPublicationProbeSystem>();
        var accounts = SEntMan.System<BitrunningPointsSystem>();
        var owner = ServerSession!;
        var previousAttachment = owner.AttachedEntity;
        EntityUid server = default, pod = default, body = default, card = default, stationMap = default;
        EntityUid actor = default, map = default, grid = default, rod = default, mind = default;
        QuantumServerComponent run = default!;
        EntityCoordinates origin = default, target = default;
        EntityUid[] moStock = [];
        var moNext = 0;
        HashSet<EntityUid> moSpent = [];
        HashSet<EntityUid> stationJunk = [], stationFish = [];
        try
        {
            await Server.WaitAssertion(() =>
            {
                var station = TestMap!.GridCoords;
                stationMap = TestMap.MapUid;
                var gas = new float[Atmospherics.AdjustedNumberOfGases];
                gas[(int) Gas.Oxygen] = 21.824779f;
                gas[(int) Gas.Nitrogen] = 82.10312f;
                SEntMan.System<AtmosphereSystem>().SetMapAtmosphere(stationMap, false, new GasMixture(gas, Atmospherics.T20C));
                server = SSpawnAtPosition("QuantumServer", station);
                pod = SSpawnAtPosition("Netpod", station.Offset(Vector2.UnitX));
                // Isolated fixture only, identical to the existing native fitted-loaner setup.
                SEntMan.RemoveComponent<ApcPowerReceiverComponent>(server);
                SEntMan.RemoveComponent<ApcPowerReceiverComponent>(pod);
                run = SComp<QuantumServerComponent>(server);
                Assert.That(run.Points, Is.Zero);
                Assert.That(run.ScannerTier, Is.EqualTo(1));
                body = SSpawnAtPosition("MobHuman", station.Offset(Vector2.UnitX));
                card = SSpawnAtPosition("PassengerIDCard", station);
                var uniform = SSpawnAtPosition("ClothingUniformJumpsuitColorGrey", station);
                var inventory = SEntMan.System<InventorySystem>();
                Assert.That(inventory.TryEquip(body, uniform, "jumpsuit"), Is.True);
                Assert.That(inventory.TryEquip(body, card, "id"), Is.True);
                Assert.That(accounts.GetPointComp(body)?.Owner, Is.EqualTo(card));
                Assert.That(AccountPoints(), Is.Zero);
                var created = minds.CreateMind(owner.UserId, "Natural public fishing junk witness");
                mind = created.Owner;
                minds.TransferTo(mind, body, mind: created.Comp);
                SEntMan.System<SharedDeviceLinkSystem>().SaveLinks(null, server, pod,
                    [("BitrunningServerSource", "BitrunningNetpodSink")]);
                Assert.That(SComp<NetpodComponent>(pod).LinkedServer, Is.EqualTo(server));
                // An ordinary physical station control must survive domain exit and deletion unchanged.
                var control = SSpawnAtPosition("ScrapPAI", station);
                stationJunk = DebrisOn(stationMap);
                Assert.That(stationJunk, Does.Contain(control));
                stationFish = FishOn(stationMap);
            });

            await Enter(false);
            var texasJunk = await FishNaturally(false, 48, requireFiveFish: true);
            await Server.WaitAssertion(() =>
            {
                Assert.That(run.ObjectiveCompleted, Is.True);
                Assert.That(run.ObjectivePoints, Is.EqualTo(5));
                Assert.That(run.Points, Is.EqualTo(1), "Missouri deployment is funded only by the actual five Texas fish.");
                Assert.That(AccountPoints(), Is.Positive);
            });
            await ExitAndStop(texasJunk);
            // Actual normal server cooldown; do not reset time, Points, scanner or run state.
            await Pair.RunTicksSync(Pair.SecondsToTicks(125f));
            await Server.WaitAssertion(() =>
            {
                Assert.That(run.State, Is.EqualTo(BitrunningServerState.Ready));
                Assert.That(run.Points, Is.EqualTo(1));
            });
            await Enter(true);
            await Server.WaitAssertion(() => Assert.That(run.Points, Is.Zero, "Actual paid Missouri launch debits the earned point."));
            var missouriJunk = await FishNaturally(true, 24, requireFiveFish: false);
            await ExitAndStop(missouriJunk);
            TestContext.WriteLine($"Actual natural public junk: Texas original UID {texasJunk}, Missouri original UID {missouriJunk}; normal owner return and Stop verified. No artificial catch or seeded funds.");
        }
        finally
        {
            await Server.WaitPost(() =>
            {
                caught.Disarm();
                if (server.IsValid() && SEntMan.TryGetComponent<QuantumServerComponent>(server, out var remaining) && remaining.DomainMapUid != null)
                    quantum.StopDomain((server, remaining), immediate: true); // Cleanup only, never the successful run witness.
                if (body.IsValid() && owner.AttachedEntity == body)
                    Server.PlayerMan.SetAttachedEntity(owner, previousAttachment);
            });
        }

        uint AccountPoints() => SComp<BitrunningPointsComponent>(card).Points;

        async Task Enter(bool mo)
        {
            await Server.WaitAssertion(() =>
            {
                var domain = mo ? "MudwaterRiver" : "LoneStarLake";
                Assert.That(run.State, Is.EqualTo(BitrunningServerState.Ready));
                Assert.That(quantum.TryColdBoot(server, domain), Is.True);
                Assert.That(run.CurrentDomain, Is.EqualTo(domain));
                Assert.That(run.ObjectiveType, Is.EqualTo(BitrunningObjectiveType.CatchFish));
                Assert.That(run.ObjectiveGoal, Is.EqualTo(5));
                Assert.That(run.ObjectivePoints, Is.Zero);
                map = run.DomainMapUid!.Value;
                grid = run.DomainGridUid!.Value;
                Assert.That(SEntMan.HasComponent<BitrunningDomainRuntimeComponent>(map), Is.True);
                Assert.That(owner.AttachedEntity, Is.EqualTo(body));
                Assert.That(containers.Insert(body, containers.GetContainer(pod, "netpod-body")), Is.True);
                Assert.That(quantum.TryConnectRunner(server, pod, body), Is.True);
                actor = owner.AttachedEntity!.Value;
                Assert.That(SComp<AvatarConnectionComponent>(actor).OriginalBody, Is.EqualTo(body));
                caught.Arm(actor);
                published.Arm(actor);
                origin = new EntityCoordinates(grid, mo ? new Vector2(11.5f, 21.5f) : new Vector2(7.5f, 11.5f));
                target = origin.Offset(new Vector2(4, 0));
                var rods = new List<EntityUid>();
                var query = SEntMan.AllEntityQueryEnumerator<FishingRodComponent, TransformComponent, MetaDataComponent>();
                while (query.MoveNext(out var candidate, out var comp, out var tx, out var meta))
                {
                    if (tx.GridUid != grid || meta.EntityPrototype?.ID != (mo ? "ArcaneMudwaterLoanerRod" : "ArcaneLoneStarLoanerRod"))
                        continue;
                    Assert.That(comp.ExternalCycle, Is.True);
                    Assert.That(mo ? SEntMan.HasComponent<MudwaterLoanerRuntimeComponent>(candidate) :
                        SEntMan.HasComponent<LoneStarLoanerRuntimeComponent>(candidate), Is.True);
                    rods.Add(candidate);
                }
                Assert.That(rods, Has.Count.EqualTo(mo ? 2 : 6));
                var picked = mo ? new Vector2(4.52f, 25.53f) : new Vector2(7.36f, 21.58f);
                rod = rods.Single(uid => Vector2.DistanceSquared(SComp<TransformComponent>(uid).Coordinates.Position, picked) < .001f);
                transform.SetCoordinates(actor, new EntityCoordinates(grid, mo ? new Vector2(4.5f, 24.5f) : new Vector2(7.5f, 20.5f)));
                Assert.That(SEntMan.System<SharedInteractionSystem>().InRangeUnobstructed(actor, rod), Is.True);
                Assert.That(hands.TryPickupAnyHand(actor, rod, animate: false), Is.True);
                ActivateRod();
                if (mo)
                {
                    transform.SetCoordinates(actor, new EntityCoordinates(grid, new Vector2(5.5f, 24.5f)));
                    moStock = MudwaterNativeBaitTestSupport.OpenCabin(SEntMan, actor, grid);
                    moNext = 0;
                    Assert.That(moSpent, Is.Empty);
                    CheckMoStock();
                }
                transform.SetCoordinates(actor, origin);
            });
            await Pair.RunTicksSync(Pair.SecondsToTicks(3f));
        }

        async Task<EntityUid> FishNaturally(bool mo, int maxAttempts, bool requireFiveFish)
        {
            EntityUid firstJunk = default;
            for (var attempt = 1; attempt <= maxAttempts; attempt++)
            {
                var (junk, didLand) = await Attempt(mo);
                if (junk.IsValid() && !firstJunk.IsValid())
                    firstJunk = junk;
                var goal = false;
                await Server.WaitAssertion(() => goal = run.ObjectiveCompleted);
                TestContext.WriteLine($"{(mo ? "Missouri" : "Texas")} native attempt {attempt}/{maxAttempts}, land={didLand}, junk={junk}, goal={goal}.");
                if (firstJunk.IsValid() && (!requireFiveFish || goal))
                    break;
            }
            Assert.That(firstJunk.IsValid(), Is.True,
                "No natural public junk in the bounded ordinary run. Do not substitute a private selector or reseed/retry this case.");
            return firstJunk;
        }

        async Task<(EntityUid Junk, bool Landed)> Attempt(bool mo)
        {
            EntityUid lure = default;
            uint nonce = 0;
            var points = 0;
            var objective = 0;
            var account = 0u;
            var eventCount = 0;
            var publications = 0;
            var wasComplete = false;
            HashSet<EntityUid> beforeFish = [], beforeJunk = [], beforeCaches = [];
            MudwaterBaitSlotState bait = default;
            EntityUid castUid = default;
            ActionComponent castAction = default!;
            NetEntity castNet = default;
            NetCoordinates castTarget = default;
            ActionCooldown? priorCooldown = null;
            var waitBudget = 0;
            var castReady = false;
            await Server.WaitAssertion(() =>
            {
                ActivateRod();
                Assert.That(cycle.GetState(actor), Is.Null);
                castUid = SComp<FishingRodComponent>(rod).ThrowLureActionEntity!.Value;
                castAction = SComp<ActionComponent>(castUid);
                Assert.That(castAction.AttachedEntity, Is.EqualTo(actor));
                Assert.That(castAction.Enabled, Is.True);
                Assert.That(castAction.UseDelay, Is.EqualTo(TimeSpan.FromSeconds(2.5)));
                priorCooldown = castAction.Cooldown;
                castReady = !actions.IsCooldownActive(castAction);
                if (!castReady)
                {
                    Assert.That(priorCooldown.HasValue, Is.True);
                    var remaining = priorCooldown!.Value.End - timing.CurTime;
                    Assert.That(remaining, Is.GreaterThan(TimeSpan.Zero));
                    waitBudget = (int)Math.Ceiling(remaining.TotalSeconds / timing.TickPeriod.TotalSeconds) + 2;
                    Assert.That(waitBudget, Is.InRange(1, Pair.SecondsToTicks(2.5f) + 2));
                }
            });
            // Same restored native action and deadline; ordinary ticks only, never clear its timer.
            for (var tick = 0; tick < waitBudget && !castReady; tick++)
            {
                await Pair.RunTicksSync(1);
                await Server.WaitAssertion(() =>
                {
                    Assert.That(SComp<FishingRodComponent>(rod).ThrowLureActionEntity, Is.EqualTo(castUid));
                    Assert.That(SComp<ActionComponent>(castUid), Is.SameAs(castAction));
                    Assert.That(castAction.Cooldown, Is.EqualTo(priorCooldown));
                    Assert.That(cycle.GetState(actor), Is.Null);
                    castReady = !actions.IsCooldownActive(castAction);
                });
            }
            Assert.That(castReady, Is.True, "Do not bypass or clear the retained native cast cooldown.");
            await Server.WaitAssertion(() =>
            {
                Assert.That(cycle.GetState(actor), Is.Null);
                if (mo)
                {
                    var authority = SEntMan.System<MudwaterLoanerBaitSystem>();
                    Assert.That(authority.TryReadSlotState(rod, out var current), Is.True);
                    if (current.Bait == null)
                    {
                        Assert.That(moNext, Is.LessThan(moStock.Length), "Finite genuine cabin bait exhausted; no refill or second run.");
                        transform.SetCoordinates(actor, new EntityCoordinates(grid, new Vector2(5.5f, 24.5f)));
                        MudwaterNativeBaitTestSupport.Load(SEntMan, actor, rod, moStock[moNext++]);
                        transform.SetCoordinates(actor, origin);
                    }
                    Assert.That(authority.TryCaptureUsable(rod, out bait), Is.True);
                    CheckMoStock();
                }
                ActivateRod();
                points = run.Points;
                account = AccountPoints();
                objective = run.ObjectivePoints;
                wasComplete = run.ObjectiveCompleted;
                eventCount = caught.Events.Count;
                publications = published.Observed.Count;
                beforeFish = FishOn(map);
                beforeJunk = DebrisOn(map);
                beforeCaches = CachesOn(map);
                Assert.That(SComp<FishingRodComponent>(rod).ThrowLureActionEntity, Is.EqualTo(castUid));
                Assert.That(SComp<ActionComponent>(castUid), Is.SameAs(castAction));
                Assert.That(castAction.AttachedEntity, Is.EqualTo(actor));
                Assert.That(actions.IsCooldownActive(castAction), Is.False);
                castNet = SEntMan.GetNetEntity(castUid);
                castTarget = SEntMan.GetNetCoordinates(target);
            });
            await Pair.RunUntilSynced();
            await Client.WaitAssertion(() =>
            {
                var native = CEntMan.GetEntity(castNet);
                var local = CEntMan.GetComponent<ActionComponent>(native);
                Assert.That(local.AttachedEntity, Is.EqualTo(Client.AttachedEntity));
                Assert.That(local.Enabled, Is.True);
            });
            await Client.WaitPost(() => CEntMan.EntityNetManager.SendSystemNetworkMessage(new RequestPerformActionEvent(castNet, castTarget)));
            for (var tick = 0; tick < 20 && !lure.IsValid(); tick++)
            {
                await Pair.RunTicksSync(1);
                await Server.WaitAssertion(() =>
                {
                    if (SComp<FishingRodComponent>(rod).FishingLure is not { } actual)
                        return;
                    lure = actual;
                    Assert.That(SEntMan.HasComponent<ThrownItemComponent>(lure), Is.True);
                    Assert.That(cycle.GetState(actor)?.Phase, Is.EqualTo(FloatPhase.Cast));
                    nonce = cycle.GetState(actor)!.Value.Nonce;
                    Assert.That(SComp<ActionComponent>(castUid), Is.SameAs(castAction));
                    Assert.That(castAction.Cooldown.HasValue, Is.True);
                    var current = castAction.Cooldown!.Value;
                    Assert.That(current.End - current.Start, Is.EqualTo(TimeSpan.FromSeconds(2.5)));
                    Assert.That(actions.IsCooldownActive(castAction), Is.True);
                    CheckNoAward();
                });
            }
            Assert.That(lure.IsValid(), Is.True, "Real connected start action refused; no direct event fallback or redraw.");
            var nibble = false;
            var ended = false;
            var step = Pair.SecondsToTicks(.25f);
            for (var elapsed = 0; elapsed < Pair.SecondsToTicks(48f) && !nibble && !ended; elapsed += step)
            {
                await Pair.RunTicksSync(step);
                await Server.WaitAssertion(() =>
                {
                    var state = cycle.GetState(actor);
                    ended = state == null;
                    nibble = state?.Phase == FloatPhase.Nibble;
                });
            }
            if (!nibble)
                return await RetireWithoutAward();
            await Pair.RunTicksSync(3);
            await Server.WaitAssertion(() =>
            {
                Assert.That(zones.TryGetZone(lure, out var water), Is.True);
                Assert.That(SComp<MetaDataComponent>(water.Owner).EntityPrototype?.ID, Is.EqualTo(
                    mo ? "ArcaneMudwaterSummerBendFishingWater" : "ArcaneLoneStarCoveFishingWater"));
                Assert.That(water.Comp.MixedCatchTable?.Id, Is.EqualTo(
                    mo ? "ArcaneMudwaterSummerBendMixedCatchTable" : "ArcaneLoneStarCoveMixedCatchTable"));
                if (mo)
                {
                    MudwaterNativeBaitTestSupport.Debited(SEntMan, bait);
                    Assert.That(bait.Bait, Is.Not.Null);
                    var spent = bait.Bait!.Value;
                    Assert.That(moStock, Does.Contain(spent));
                    Assert.That(moSpent.Add(spent), Is.True, "Each actual Nibble consumes one distinct original, never a refill.");
                }
                CheckNoAward();
            });
            await Client.WaitAssertion(() => Assert.That(CEntMan.System<FloatCycleClientSystem>().CurrentView?.Presentation,
                Is.EqualTo(FloatLinePresentation.NeutralContact)));
            var struck = false;
            for (var tick = 0; tick < Pair.SecondsToTicks(7f) && !struck && !ended; tick++)
            {
                await Server.WaitAssertion(() =>
                {
                    var s = cycle.GetState(actor);
                    ended = s == null;
                    if (ended) return;
                    Assert.That(s!.Value.Phase, Is.EqualTo(FloatPhase.Nibble));
                    var t = s.Value;
                    var marker = FloatStrikeTiming.Sample(timing.CurTime, t.NibbleStartedAt, t.NibbleEndsAt);
                    var sector = FloatStrikeTiming.SampleZone(timing.CurTime, t.NibbleStartedAt, t.StrikeZoneMin, t.StrikeZoneMax);
                    if (!FloatStrikeTiming.IsInside(marker.Position, sector.Min, sector.Max)) return;
                    Assert.That(hands.TryUseItemInHand(actor), Is.True);
                    struck = cycle.GetState(actor)?.Phase == FloatPhase.Strike;
                });
                if (!struck && !ended) await Pair.RunTicksSync(1);
            }
            if (!struck)
                return await RetireWithoutAward();
            var ready = false;
            var pulls = 0;
            for (var i = 0; i < 100 && !ready && !ended; i++)
            {
                var direction = FloatIntent.Neutral;
                await Server.WaitAssertion(() =>
                {
                    var state = cycle.GetState(actor);
                    ended = state == null;
                    if (ended) return;
                    Assert.That(state!.Value.Nonce, Is.EqualTo(nonce));
                    ready = state.Value.Phase == FloatPhase.Ready;
                    if (ready) return;
                    Assert.That(state.Value.Phase, Is.EqualTo(FloatPhase.Strike).Or.EqualTo(FloatPhase.Fight));
                    direction = state.Value.Tension >= .65f ? FloatIntent.Release : FloatIntent.Pull;
                    if (direction == FloatIntent.Pull) pulls++;
                    CheckNoAward();
                });
                if (ready || ended) break;
                // Genuine connected intent adapter, not an outcome setter or hardware-wheel claim.
                await Client.WaitPost(() => CEntMan.EntityNetManager.SendSystemNetworkMessage(new FloatCycleInputEvent(nonce, direction)));
                await Pair.RunTicksSync(step);
            }
            if (!ready)
                return await RetireWithoutAward();
            Assert.That(pulls, Is.Positive);
            await Pair.RunTicksSync(3);
            var passive = false;
            await Client.WaitAssertion(() =>
            {
                var view = CEntMan.System<FloatCycleClientSystem>().CurrentView;
                Assert.That(view?.Phase, Is.EqualTo(FloatPhase.Ready));
                passive = view?.Presentation == FloatLinePresentation.PassiveRetrieve;
            });
            await Server.WaitAssertion(() =>
            {
                CheckNoAward();
                Assert.That(hands.TryUseItemInHand(actor), Is.True);
            });
            await Pair.RunTicksSync(6);
            EntityUid junk = default;
            await Server.WaitAssertion(() =>
            {
                Assert.That(cycle.GetState(actor), Is.Null);
                Assert.That(SComp<FishingRodComponent>(rod).FishingLure, Is.Null);
                Assert.That(SEntMan.Deleted(lure), Is.True);
                var newFish = FishOn(map).Except(beforeFish).ToArray();
                var newJunk = DebrisOn(map).Except(beforeJunk).ToArray();
                if (passive)
                {
                    Assert.That(newJunk, Has.Length.EqualTo(1));
                    Assert.That(newFish, Is.Empty);
                    junk = newJunk.Single();
                    Assert.That(SEntMan.HasComponent<ItemComponent>(junk), Is.True);
                    Assert.That(SEntMan.HasComponent<FishComponent>(junk), Is.False);
                    Assert.That(SEntMan.HasComponent<BitrunningFishObjectiveCreditedComponent>(junk), Is.False);
                    Assert.That(SEntMan.HasComponent<VerifiedFishingCatchComponent>(junk), Is.False);
                    Assert.That(cycle.TryGetVerifiedCatch(junk, out _), Is.False);
                    Assert.That(SComp<TransformComponent>(junk).MapUid, Is.EqualTo(map));
                    Assert.That(SComp<TransformComponent>(junk).GridUid, Is.EqualTo(grid));
                    Assert.That(caught.Events.Count, Is.EqualTo(eventCount));
                    Assert.That(published.Observed.Count, Is.EqualTo(publications));
                    Assert.That(run.ObjectivePoints, Is.EqualTo(objective));
                    Assert.That(run.Points, Is.EqualTo(points));
                    Assert.That(AccountPoints(), Is.EqualTo(account));
                    Assert.That(run.ObjectiveCompleted, Is.EqualTo(wasComplete));
                    Assert.That(CachesOn(map), Is.EquivalentTo(beforeCaches));
                }
                else
                {
                    Assert.That(newJunk, Is.Empty);
                    Assert.That(newFish, Has.Length.EqualTo(1));
                    var fish = newFish.Single();
                    Assert.That(caught.Events.Skip(eventCount), Is.EqualTo(new[] { fish }));
                    Assert.That(caught.FishPayloads.Skip(eventCount), Is.EqualTo(new[] { fish }));
                    Assert.That(published.Observed.Skip(publications).Select(x => x.Witness.Fish), Is.EqualTo(new[] { fish }));
                    Assert.That(run.ObjectivePoints, Is.EqualTo(wasComplete ? objective : objective + 1));
                }
                if (mo) CheckMoStock();
                CheckStation();
            });
            await Client.WaitAssertion(() => Assert.That(CEntMan.System<FloatCycleClientSystem>().LastOutcome,
                Is.EqualTo(passive ? FloatOutcome.JunkLanded : FloatOutcome.Landed)));
            return (junk, true);

            void CheckNoAward()
            {
                Assert.That(FishOn(map), Is.EquivalentTo(beforeFish));
                Assert.That(DebrisOn(map), Is.EquivalentTo(beforeJunk));
                Assert.That(caught.Events.Count, Is.EqualTo(eventCount));
                Assert.That(published.Observed.Count, Is.EqualTo(publications));
                Assert.That(run.ObjectivePoints, Is.EqualTo(objective));
                Assert.That(run.Points, Is.EqualTo(points));
                Assert.That(AccountPoints(), Is.EqualTo(account));
                Assert.That(CachesOn(map), Is.EquivalentTo(beforeCaches));
                if (mo) CheckMoStock();
                CheckStation();
            }

            async Task<(EntityUid, bool)> RetireWithoutAward()
            {
                NetEntity? recall = null;
                await Server.WaitAssertion(() =>
                {
                    if (cycle.GetState(actor) == null)
                        return;
                    var actual = SComp<FishingRodComponent>(rod).PullLureActionEntity!.Value;
                    Assert.That(SComp<ActionComponent>(actual).AttachedEntity, Is.EqualTo(actor));
                    recall = SEntMan.GetNetEntity(actual);
                });
                if (recall is { } stop)
                    await Client.WaitPost(() => CEntMan.EntityNetManager.SendSystemNetworkMessage(new RequestPerformActionEvent(stop)));
                await Pair.RunTicksSync(10);
                await Server.WaitAssertion(() =>
                {
                    Assert.That(cycle.GetState(actor), Is.Null);
                    Assert.That(SComp<FishingRodComponent>(rod).FishingLure, Is.Null);
                    CheckNoAward();
                });
                return (default, false);
            }
        }

        async Task ExitAndStop(EntityUid junk)
        {
            await Server.WaitAssertion(() =>
            {
                Assert.That(SComp<TransformComponent>(junk).MapUid, Is.EqualTo(map));
                Assert.That(SEntMan.System<SharedInteractionSystem>().InRangeUnobstructed(actor, junk), Is.True);
                Assert.That(hands.TryPickupAnyHand(actor, junk, animate: false), Is.True);
                Assert.That(hands.IsHolding(actor, junk), Is.True);
                Assert.That(quantum.TryRequestDisconnectAvatar(actor, actor, false), Is.True);
            });
            await Pair.RunTicksSync(Pair.SecondsToTicks(6f));
            await Server.WaitAssertion(() =>
            {
                Assert.That(owner.AttachedEntity, Is.EqualTo(body));
                Assert.That(SEntMan.System<MobStateSystem>().IsAlive(body), Is.True);
                Assert.That(minds.TryGetMind(owner, out var actualMind, out var mindComp), Is.True);
                Assert.That(actualMind, Is.EqualTo(mind));
                Assert.That(mindComp.CurrentEntity, Is.EqualTo(body));
                Assert.That(run.ActiveConnections, Is.Empty);
                Assert.That(SComp<TransformComponent>(junk).MapUid, Is.EqualTo(map));
                Assert.That(hands.IsHolding(body, junk), Is.False);
                if (moStock.Length != 0) CheckMoStock();
                CheckStation();
                Assert.That(quantum.StopDomain((server, run)), Is.True);
            });
            await Pair.RunTicksSync(4);
            await Server.WaitAssertion(() =>
            {
                Assert.That(SEntMan.Deleted(junk), Is.True);
                Assert.That(SEntMan.Deleted(map), Is.True);
                Assert.That(run.DomainMapUid, Is.Null);
                if (moStock.Length != 0)
                    Assert.That(moStock.All(SEntMan.Deleted), Is.True, "Every original issued portion is gone at native Stop.");
                CheckStation();
            });
        }

        void CheckMoStock()
        {
            Assert.That(moStock, Has.Length.EqualTo(24));
            Assert.That(moStock.Distinct().Count(), Is.EqualTo(24));
            Assert.That(moSpent.All(moStock.Contains), Is.True);
            Assert.That(moSpent.Count, Is.LessThanOrEqualTo(moNext));
            Assert.That(moStock.Take(moNext).Except(moSpent).Count(), Is.LessThanOrEqualTo(1));
            Assert.That(moSpent.All(SEntMan.Deleted), Is.True);
            // Every remaining exact original is still physically on the real Missouri map, including a fitted portion.
            var remaining = moStock.Except(moSpent).ToHashSet();
            foreach (var portion in remaining)
            {
                Assert.That(SEntMan.Deleted(portion) || SEntMan.IsQueuedForDeletion(portion), Is.False);
                var tx = SComp<TransformComponent>(portion);
                var issued = SComp<MudwaterIssuedBaitRuntimeComponent>(portion);
                Assert.That(tx.MapUid, Is.EqualTo(map));
                Assert.That(tx.GridUid, Is.EqualTo(grid));
                Assert.That(issued.Server, Is.EqualTo(server));
                Assert.That(issued.Map, Is.EqualTo(map));
                Assert.That(issued.Grid, Is.EqualTo(grid));
            }
            // No extra issued bait replaced an exhausted original or escaped to the station.
            var liveIssued = new HashSet<EntityUid>();
            var query = SEntMan.AllEntityQueryEnumerator<MudwaterIssuedBaitRuntimeComponent>();
            while (query.MoveNext(out var uid, out var issued))
                if (issued.Server == server && issued.Map == map && !SEntMan.IsQueuedForDeletion(uid))
                    liveIssued.Add(uid);
            Assert.That(liveIssued, Is.EquivalentTo(remaining));
        }

        void ActivateRod()
        {
            Assert.That(hands.IsHolding(actor, rod, out var hand), Is.True);
            if (hands.GetActiveHand(actor) != hand)
                Assert.That(hands.TrySetActiveHand(actor, hand!), Is.True);
        }

        void CheckStation()
        {
            Assert.That(DebrisOn(stationMap), Is.EquivalentTo(stationJunk));
            Assert.That(FishOn(stationMap), Is.EquivalentTo(stationFish));
            // This deliberately nonregistered raw-boot fixture is not a station receipt proof.
            // It must never acquire a tracked F1 receipt as a side effect of any junk or fish.
            Assert.That(research.TryGetRunReceiptProgress(server, out _), Is.False);
        }

        HashSet<EntityUid> DebrisOn(EntityUid where)
        {
            HashSet<EntityUid> result = [];
            var query = SEntMan.AllEntityQueryEnumerator<MetaDataComponent, TransformComponent>();
            while (query.MoveNext(out var uid, out var meta, out var tx))
                if (tx.MapUid == where && PublicFishingMixedCatchTableTest.Junk.Contains(meta.EntityPrototype?.ID ?? string.Empty))
                    result.Add(uid);
            return result;
        }

        HashSet<EntityUid> FishOn(EntityUid where)
        {
            HashSet<EntityUid> result = [];
            var query = SEntMan.AllEntityQueryEnumerator<FishComponent, TransformComponent>();
            while (query.MoveNext(out var uid, out _, out var tx))
                if (tx.MapUid == where) result.Add(uid);
            return result;
        }
        HashSet<EntityUid> CachesOn(EntityUid where)
        {
            HashSet<EntityUid> result = [];
            var query = SEntMan.AllEntityQueryEnumerator<BitrunningObjectiveCargoComponent, TransformComponent>();
            while (query.MoveNext(out var uid, out _, out var tx))
                if (tx.MapUid == where) result.Add(uid);
            return result;
        }
    }
}
