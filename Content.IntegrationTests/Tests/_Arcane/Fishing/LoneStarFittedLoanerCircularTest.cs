// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using System.Linq;
using System.Numerics;
using Content.Arcane.Common.Bitrunning.Components;
using Content.Arcane.Common.CCVar;
using Content.Arcane.Client.Fishing;
using Content.Arcane.Server.Bitrunning.Systems;
using Content.Arcane.Server.Fishing;
using Content.Arcane.Shared.Bitrunning.Components;
using Content.Arcane.Shared.Fishing;
using Content.Goobstation.Shared.Fishing.Components;
using Content.Goobstation.Shared.Fishing.Events;
using Content.IntegrationTests.Fixtures;
using Content.Server.Power.Components;
using Content.Shared.Actions;
using Content.Shared.DeviceLinking;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Item;
using Content.Shared.Interaction;
using Content.Shared.Mind;
using Content.Shared.Movement.Components;
using Content.Shared.Storage.Components;
using Content.Shared.Storage.EntitySystems;
using Content.Shared.Throwing;
using Content.Shared.Verbs;
using Content.Trauma.Client.MouseWheel;
using Content.Trauma.Common.CCVar;
using Content.Trauma.Common.Input;
using Robust.Client.Input;
using Robust.Shared;
using Robust.Shared.Configuration;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Timing;
using Robust.UnitTesting.Pool;

namespace Content.IntegrationTests.Tests._Arcane.Fishing;

/// <summary>Actual public water, original native fitted gear, real bait issuance and load verb.
/// No replacement fish/water, timing edits, direct bait insertion, fabricated rod or species force.</summary>
[TestOf(typeof(FloatCycleSystem))]
public sealed class LoneStarFittedLoanerCircularTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true, ServerSeed = 47301 };

    [TestCase("ArcaneLoneStarCoveFishingWater", 7.5f, 11.5f, 11.5f, "ArcaneFishingBaitBread")]
    [TestCase("ArcaneLoneStarDamFishingWater", 28.5f, 13.5f, 24.5f, "ArcaneFishingBaitDough")]
    public async Task OriginalMeasuredLoanerConsumesOneActualBaitAndLandsOneFish(
        string expectedWater, float originX, float originY, float aimX, string baitPrototype)
        => await Exercise(expectedWater, originX, originY, aimX, baitPrototype, stalePreviousAbort: false);

    [Test]
    public async Task PreviousLoanerAbortNativeActionCallbackCannotStartStaleFittedCast()
        => await Exercise("ArcaneLoneStarCoveFishingWater", 7.5f, 11.5f, 11.5f,
            "ArcaneFishingBaitBread", stalePreviousAbort: true);

    private async Task Exercise(string expectedWater, float originX, float originY, float aimX,
        string baitPrototype, bool stalePreviousAbort)
    {
        await Pair.CreateTestMap();
        var quantum = SEntMan.System<QuantumServerSystem>();
        var cycle = SEntMan.System<FloatCycleSystem>();
        var baitSlots = SEntMan.System<FishingBaitSlotSystem>();
        var authority = SEntMan.System<LoneStarLoanerAuthoritySystem>();
        var minds = SEntMan.System<SharedMindSystem>();
        var containers = SEntMan.System<SharedContainerSystem>();
        var hands = SEntMan.System<SharedHandsSystem>();
        var interaction = SEntMan.System<SharedInteractionSystem>();
        var storage = SEntMan.System<SharedEntityStorageSystem>();
        var transform = SEntMan.System<SharedTransformSystem>();
        var zones = SEntMan.System<FishingZoneSystem>();
        var verbs = SEntMan.System<SharedVerbSystem>();
        var timing = Server.ResolveDependency<IGameTiming>();
        EntityUid server = default, pod = default, body = default, actor = default;
        EntityUid map = default, grid = default, crate = default, rod = default, firstLure = default, lure = default;
        EntityUid chosen = default;
        EntityUid[] stock = [];
        EntityUid[] issuedParts = [];
        var basics = new List<EntityUid>();
        QuantumServerComponent? run = null;
        Entity<MindComponent>? created = null;
        EntityCoordinates origin = default, target = default;
        FishingBaitSlotState reserved = default;
        BaitDebitProbeComponent rigProbe = null!, portionProbe = null!;
        HashSet<EntityUid> baseline = [];
        uint cancelled = 0, nonce = 0;
        NetEntity netActor = default, netRod = default;
        Vector2 settledActor = default;
        EntityUid caught = default;
        var configs = Client.ResolveDependency<IConfigurationManager>();
        var oldWheel = (Zoom: false, Rotate: false, Target: false, Fishing: false, Predict: false);
        var wheelConfigured = false;
        float freeZoom = 0f;

        try
        {
            // Configure the native wheel route before the domain avatar is attached.
            await Client.WaitAssertion(() =>
            {
                var input = Client.ResolveDependency<IInputManager>();
                Assert.That(input.TryGetKeyBinding(TraumaKeyFunctions.ZoomMod, out _), Is.False);
                oldWheel = (configs.GetCVar(TraumaCVars.MouseWheelZoom), configs.GetCVar(TraumaCVars.MouseWheelRotate),
                    configs.GetCVar(TraumaCVars.MouseWheelTargeting), configs.GetCVar(ArcaneCVars.FishingMouseWheel),
                    configs.GetCVar(CVars.NetPredict));
                wheelConfigured = true;
                configs.SetCVar(TraumaCVars.MouseWheelZoom, true);
                configs.SetCVar(TraumaCVars.MouseWheelRotate, false);
                configs.SetCVar(TraumaCVars.MouseWheelTargeting, false);
                configs.SetCVar(ArcaneCVars.FishingMouseWheel, false);
                configs.SetCVar(CVars.NetPredict, false);
            });
            await Pair.RunTicksSync(2);
            await Server.WaitAssertion(() =>
            {
                var station = TestMap!.GridCoords;
                server = SSpawnAtPosition("QuantumServer", station);
                pod = SSpawnAtPosition("Netpod", station.Offset(Vector2.UnitX));
                SEntMan.RemoveComponent<ApcPowerReceiverComponent>(server);
                SEntMan.RemoveComponent<ApcPowerReceiverComponent>(pod);
                Assert.That(quantum.TryColdBoot(server, "LoneStarLake"), Is.True);
                run = SComp<QuantumServerComponent>(server);
                map = run.DomainMapUid!.Value;
                grid = run.DomainGridUid!.Value;
                origin = new EntityCoordinates(grid, new Vector2(originX, originY));
                target = new EntityCoordinates(grid, new Vector2(aimX, originY));

                // Genuine run and original map UIDs.
                var rods = SEntMan.AllEntityQueryEnumerator<LoneStarLoanerRuntimeComponent, TransformComponent, MetaDataComponent>();
                while (rods.MoveNext(out var candidate, out var initial, out var xform, out var metadata))
                {
                    if (xform.GridUid != grid)
                        continue;
                    Assert.That(SComp<FishingRodComponent>(candidate).ExternalCycle, Is.True);
                    if (metadata.EntityPrototype?.ID == LoneStarLoanerRuntimeComponent.Prototype)
                    {
                        basics.Add(candidate);
                        Assert.That(initial.IssuedGear, Is.Null);
                        Assert.That(initial.IssuedBaitSlot, Is.Null);
                        Assert.That(SEntMan.HasComponent<FishingBaitSlotComponent>(candidate), Is.False);
                        Assert.That(SEntMan.HasComponent<LoneStarFittedGearRuntimeComponent>(candidate), Is.False);
                    }
                    else if (metadata.EntityPrototype?.ID == LoneStarLoanerRuntimeComponent.FittedPrototype)
                    {
                        Assert.That(rod.IsValid(), Is.False);
                        rod = candidate;
                        var gear = initial.IssuedGear!.Value;
                        Assert.That(gear.Balance.FailureLimitKgf, Is.EqualTo(0.90));
                        Assert.That(gear.Balance.Reel.MaxDragKgf, Is.EqualTo(1.25));
                        Assert.That(gear.Balance.LoadedLineM, Is.EqualTo(65));
                        issuedParts = [gear.Body, gear.Reel, gear.Line, gear.Terminal, gear.Float];
                        Assert.That(issuedParts.Select(Id), Is.EquivalentTo(new[]
                        {
                            "ArcaneFishingBodyWood", "ArcaneFishingTackleReelOpenSpin",
                            "ArcaneFishingTackleLineMono", "ArcaneFishingTackleHookBarbed",
                            "ArcaneFishingTackleFloatPear",
                        }));
                        Assert.That(issuedParts.All(uid => SComp<TransformComponent>(uid).ParentUid == rod), Is.True);
                    }
                }
                Assert.That(basics, Has.Count.EqualTo(6));
                Assert.That(rod.IsValid(), Is.True);
                Assert.That(issuedParts.Distinct().Count(), Is.EqualTo(5));

                var crates = SEntMan.AllEntityQueryEnumerator<LoneStarBaitIssuerComponent, EntityStorageComponent, TransformComponent>();
                while (crates.MoveNext(out var candidate, out _, out var contents, out var xform))
                {
                    if (xform.GridUid != grid)
                        continue;
                    Assert.That(crate.IsValid(), Is.False);
                    crate = candidate;
                    Assert.That(xform.Coordinates.Position, Is.EqualTo(new Vector2(4.5f, 20.5f)));
                    Assert.That(contents.Contents.ContainedEntities, Has.Count.EqualTo(20));
                    stock = contents.Contents.ContainedEntities
                        .Where(x => SEntMan.HasComponent<LoneStarIssuedBaitRuntimeComponent>(x)).ToArray();
                }
                Assert.That(crate.IsValid(), Is.True);
                Assert.That(stock, Has.Length.EqualTo(12));
                chosen = stock.First(x => Id(x) == baitPrototype);

                // Actual Netpod establishes membership and a real actor, same proven setup as custody lane.
                var mind = minds.CreateMind(ServerSession!.UserId, "Lone Star fitted measured catch");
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
                netActor = SEntMan.GetNetEntity(actor);
                netRod = SEntMan.GetNetEntity(rod);

                // Stage actor only at real dry access points. Use original rod, not a fixture spawn.
                transform.SetCoordinates(actor, new EntityCoordinates(grid, new Vector2(7.5f, 20.5f)));
                Assert.That(SComp<TransformComponent>(rod).Coordinates.Position, Is.EqualTo(new Vector2(7.5f, 21.82f)));
                Assert.That(interaction.InRangeUnobstructed(actor, rod), Is.True);
                Assert.That(hands.TryPickupAnyHand(actor, rod, animate: false), Is.True);
                Activate(rod);
                Assert.That(authority.CanUse(actor, rod), Is.True);
                Assert.That(baitSlots.TryReadSlotState(rod, out var empty), Is.True);
                Assert.That(empty.Bait, Is.Null);

                // Empty hook must refuse on actual public water; no fabricated lure.
                transform.SetCoordinates(actor, origin);
                Cast(rod);
                Assert.That(cycle.GetState(actor), Is.Null);
                Assert.That(SComp<FishingRodComponent>(rod).FishingLure, Is.Null);

                // Genuine cabin retrieval and native interaction, not direct fixture insertion.
                transform.SetCoordinates(actor, new EntityCoordinates(grid, new Vector2(5.5f, 20.5f)));
                Assert.That(interaction.InRangeUnobstructed(actor, crate), Is.True);
                Assert.That(storage.TryOpenStorage(actor, crate), Is.True);
                Assert.That(hands.TryPickupAnyHand(actor, chosen, animate: false), Is.True);
                Assert.That(storage.TryCloseStorage(crate, actor), Is.True);
                Assert.That(SComp<EntityStorageComponent>(crate).Contents.ContainedEntities, Has.Count.EqualTo(19));
                var load = verbs.GetLocalVerbs(rod, actor, typeof(InteractionVerb))
                    .Single(v => v.Text == Loc.GetString("fishing-loaner-bait-load"));
                verbs.ExecuteVerb(load, actor, rod);
                Assert.That(baitSlots.TryCaptureUsable(rod, out reserved), Is.True);
                Assert.That(reserved.Bait, Is.EqualTo(chosen));
                Assert.That(reserved.Terminal, Is.EqualTo(empty.Terminal));
                Assert.That(reserved.BaitGeneration, Is.EqualTo(unchecked(empty.BaitGeneration + 1)));
                Assert.That(SComp<TransformComponent>(chosen).ParentUid, Is.EqualTo(rod));
                Assert.That(hands.IsHolding(actor, chosen), Is.False);
                Activate(rod);
                rigProbe = SEntMan.EnsureComponent<BaitDebitProbeComponent>(rod);
                rigProbe.RemovalSlot = reserved.BaitSlot;
                rigProbe.RemovalItem = chosen;
                portionProbe = SEntMan.EnsureComponent<BaitDebitProbeComponent>(chosen);
                transform.SetCoordinates(actor, origin);
                baseline = FishOnMap(grid);
            });

            if (stalePreviousAbort)
            {
                EntityUid oldRod = default, oldLure = default, rejectedLure = default;
                await Server.WaitAssertion(() =>
                {
                    // Both original loaners are from this real deployed map. Load the
                    // fitted rod beforehand, then take a basic rod from its actual cabin position.
                    transform.SetCoordinates(actor, new EntityCoordinates(grid, new Vector2(7.5f, 20.5f)));
                    oldRod = basics.Single(x => SComp<TransformComponent>(x).Coordinates.Position ==
                        new Vector2(7.36f, 21.58f));
                    Assert.That(interaction.InRangeUnobstructed(actor, oldRod), Is.True);
                    Assert.That(hands.TryPickupAnyHand(actor, oldRod, animate: false), Is.True);
                    Activate(oldRod);
                    transform.SetCoordinates(actor, origin);
                    Cast(oldRod);
                    var oldFishing = SComp<FishingRodComponent>(oldRod);
                    oldLure = oldFishing.FishingLure!.Value;
                    Assert.That(cycle.GetState(actor)?.Phase, Is.EqualTo(FloatPhase.Cast));
                    Assert.That(hands.IsHolding(actor, oldRod, out var oldHand), Is.True);
                    Activate(rod);
                    // The prior basic session is not physical-bait-reserved. It can remain
                    // until the next native update; start the replacement in this same tick.
                    Assert.That(cycle.GetState(actor)?.Phase, Is.EqualTo(FloatPhase.Cast));
                    Assert.That(oldFishing.FishingLure, Is.EqualTo(oldLure));
                    // Remove the retired throw action normally, so old Abort must restore
                    // it through the real ActionContainerSystem and emit ActionAddedEvent.
                    Assert.That(oldFishing.ThrowLureActionEntity, Is.Not.Null);
                    SEntMan.DeleteEntity(oldFishing.ThrowLureActionEntity!.Value);
                    var probe = SEntMan.EnsureComponent<FittedPreviousAbortProbeComponent>(oldRod);
                    probe.Actor = actor;
                    probe.FittedRod = rod;
                    probe.OldHand = oldHand;
                    probe.Armed = true;
                    CheckUnspent();
                    // No synthetic cast-start or hand event: actual native throw starts the lure.
                    Cast(rod);
                    Assert.That(probe.Fired, Is.EqualTo(1));
                    Assert.That(probe.ChangedHand, Is.True);
                    Assert.That(probe.CandidateLure, Is.Not.Null);
                    rejectedLure = probe.CandidateLure!.Value;
                    Assert.That(hands.TryGetActiveItem(actor, out var active) && active == oldRod, Is.True);
                    Assert.That(cycle.GetState(actor), Is.Null,
                        "A stale replacement must be rejected synchronously, not only on a later update.");
                    Assert.That(oldFishing.FishingLure, Is.Null);
                    Assert.That(SComp<FishingRodComponent>(rod).FishingLure, Is.Null);
                    CheckUnspent();
                    Assert.That(FishOnMap(grid), Is.EquivalentTo(baseline));
                    Assert.That(run!.ObjectivePoints, Is.Zero);
                });
                await Pair.RunTicksSync(3);
                await Server.WaitAssertion(() =>
                {
                    Assert.That(SEntMan.Deleted(oldLure), Is.True);
                    Assert.That(SEntMan.Deleted(rejectedLure), Is.True);
                    Assert.That(cycle.GetState(actor), Is.Null);
                    CheckUnspent();
                });
                return;
            }

            // Actual native wheel routing must change camera before a lure exists, then lock
            // during the measured fight even with fishing-wheel direction control disabled.
            // Match the previously proven stock camera regression test, not a fake zoom packet.
            await Pair.RunTicksSync(16);
            float initialZoom = 0f;
            await Server.WaitAssertion(() => initialZoom = SComp<ContentEyeComponent>(actor).TargetZoom.X);
            await Scroll();
            await Server.WaitAssertion(() =>
            {
                freeZoom = SComp<ContentEyeComponent>(actor).TargetZoom.X;
                Assert.That(freeZoom, Is.LessThan(initialZoom), "Unused fitted rod must not lock camera zoom.");
            });

            // Cast/get/recall native action cooldown is deliberately honored.
            await Pair.RunTicksSync(Pair.SecondsToTicks(3f));
            await Server.WaitAssertion(() =>
            {
                CheckUnspent();
                Cast(rod);
                firstLure = SComp<FishingRodComponent>(rod).FishingLure!.Value;
                Assert.That(SEntMan.HasComponent<ThrownItemComponent>(firstLure), Is.True);
                Assert.That(cycle.GetState(actor)?.Phase, Is.EqualTo(FloatPhase.Cast));
                cancelled = cycle.GetState(actor)!.Value.Nonce;
            });
            await WaitFor(FloatPhase.Settled, cancelled, 10f);
            await Server.WaitAssertion(() =>
            {
                CheckUnspent();
                Assert.That(FishOnMap(grid), Is.EquivalentTo(baseline));
                SEntMan.EventBus.RaiseLocalEvent(rod, new PullFishingLureActionEvent { Performer = actor });
                Assert.That(cycle.GetState(actor), Is.Null);
                Assert.That(SComp<FishingRodComponent>(rod).FishingLure, Is.Null);
                CheckUnspent();
            });
            await Pair.RunTicksSync(Pair.SecondsToTicks(3f));
            await Server.WaitAssertion(() =>
            {
                Assert.That(SEntMan.Deleted(firstLure), Is.True);
                CheckUnspent();
                Cast(rod);
                lure = SComp<FishingRodComponent>(rod).FishingLure!.Value;
                Assert.That(lure, Is.Not.EqualTo(firstLure));
                Assert.That(SEntMan.HasComponent<ThrownItemComponent>(lure), Is.True);
                Assert.That(SComp<FishingLureComponent>(lure).ExternalCycle, Is.True);
                Assert.That(cycle.GetState(actor)?.Phase, Is.EqualTo(FloatPhase.Cast));
                nonce = cycle.GetState(actor)!.Value.Nonce;
                Assert.That(nonce, Is.Not.EqualTo(cancelled));
                Assert.That(cycle.GetMeasuredDragState(actor)?.Click, Is.EqualTo(5));
            });
            await WaitFor(FloatPhase.Settled, nonce, 10f);
            await Server.WaitAssertion(() =>
            {
                CheckUnspent();
                Assert.That(zones.TryGetZone(lure, out var water), Is.True);
                Assert.That(Id(water.Owner), Is.EqualTo(expectedWater));
                Assert.That(SEntMan.HasComponent<ThrownItemComponent>(lure), Is.False);
                settledActor = transform.GetWorldPosition(actor);
                Assert.That(Vector2.Distance(settledActor, transform.GetWorldPosition(lure)), Is.GreaterThan(3f));
            });
            await WaitFor(FloatPhase.Nibble, nonce, 48f);
            await Server.WaitAssertion(() =>
            {
                CheckSpent();
                Assert.That(FishOnMap(grid), Is.EquivalentTo(baseline));
                Assert.That(run!.ObjectivePoints, Is.Zero);
                Assert.That(SEntMan.HasComponent<ActiveFishingRodComponent>(rod), Is.False);
                Assert.That(SEntMan.HasComponent<ActiveFisherComponent>(actor), Is.False);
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
            await Client.WaitAssertion(() =>
                Assert.That(CEntMan.System<FloatCycleClientSystem>().StrikeAcceptedAt, Is.Not.Null));

            await Scroll();
            await Server.WaitAssertion(() =>
            {
                Assert.That(cycle.GetState(actor)?.Phase, Is.EqualTo(FloatPhase.Fight));
                Assert.That(SComp<ContentEyeComponent>(actor).TargetZoom.X, Is.EqualTo(freeZoom),
                    "A genuine measured fight locks native wheel zoom even with wheel control disabled.");
            });

            // Real connected owner directional packets, not trusted-server TryIntent shortcut.
            // Ease at the same actual load-bar threshold as the original starter
            // calibration; authored stronger fish reach it at a lower normalized index.
            double? observedScale = null;
            var ready = false;
            var measuredSamples = 0;
            var pulls = 0;
            var releases = 0;
            var cadence = Pair.SecondsToTicks(0.25f);
            for (var i = 0; i < 150 && !ready; i++)
            {
                var intent = FloatIntent.Neutral;
                await Server.WaitAssertion(() =>
                {
                    Assert.That(cycle.GetState(actor), Is.Not.Null);
                    var state = cycle.GetState(actor)!.Value;
                    var drag = cycle.GetMeasuredDragState(actor);
                    Assert.That(drag, Is.Not.Null);
                    Assert.That(drag!.Value.Click, Is.EqualTo(5));
                    var demand = cycle.GetMeasuredDemandState(actor)!.Value;
                    observedScale ??= demand.Scale;
                    Assert.That(demand.Scale, Is.EqualTo(observedScale));
                    Assert.That(demand.Scale, Is.InRange(1.0, 1.6));
                    if (drag.Value.Load is { } load)
                    {
                        measuredSamples++;
                        Assert.That(load.Failure, Is.EqualTo(FishingRodFailure.None));
                        Assert.That(load.LoadKgf, Is.LessThanOrEqualTo(1.25 * 5 / 8 + 1e-6));
                        Assert.That(demand.DemandKgf, Is.EqualTo(0.90 * state.Tension / 0.95 * demand.Scale).Within(0.0001));
                        Assert.That(load.LoadKgf, Is.EqualTo(Math.Min(1.25 * 5 / 8, demand.DemandKgf)).Within(0.0001));
                    }
                    CheckSpent();
                    ready = state.Phase == FloatPhase.Ready;
                    if (ready)
                        return;
                    Assert.That(state.Phase, Is.EqualTo(FloatPhase.Strike).Or.EqualTo(FloatPhase.Fight));
                    var ease = drag.Value.Load is { } measuredLoad
                        ? measuredLoad.LoadKgf >= 0.90 * 0.65 / 0.95
                        : state.Tension >= 0.65f;
                    intent = ease ? FloatIntent.Release : FloatIntent.Pull;
                    if (intent == FloatIntent.Pull)
                        pulls++;
                    else
                        releases++;
                });
                if (ready)
                    break;
                await Client.WaitPost(() => CEntMan.EntityNetManager.SendSystemNetworkMessage(new FloatCycleInputEvent(nonce, intent)));
                await Pair.RunTicksSync(cadence);
            }
            Assert.That(ready, Is.True, "Actual public water must be playable on measured fitted gear.");
            Assert.That(measuredSamples, Is.Positive);
            Assert.That(pulls, Is.Positive);
            Assert.That(releases, Is.Positive);
            await Pair.RunTicksSync(6);
            await Client.WaitAssertion(() =>
                Assert.That(CEntMan.System<FloatCycleClientSystem>().CurrentView?.Phase, Is.EqualTo(FloatPhase.Ready)));

            await Server.WaitAssertion(() =>
            {
                CheckSpent();
                Assert.That(FishOnMap(grid), Is.EquivalentTo(baseline));
                Assert.That(run!.ObjectivePoints, Is.Zero);
                Assert.That(Vector2.Distance(settledActor, transform.GetWorldPosition(actor)), Is.LessThan(0.1f));
                Assert.That(Vector2.Distance(settledActor, transform.GetWorldPosition(lure)), Is.LessThanOrEqualTo(3f));
                Assert.That(hands.TryUseItemInHand(actor), Is.True);
                Assert.That(cycle.GetState(actor), Is.Null);
                var rewards = FishOnMap(grid);
                rewards.ExceptWith(baseline);
                Assert.That(rewards, Has.Count.EqualTo(1));
                caught = rewards.Single();
                Assert.That(SEntMan.HasComponent<ItemComponent>(caught), Is.True);
                Assert.That(SEntMan.IsQueuedForDeletion(caught), Is.False);
                Assert.That(Allowed(expectedWater), Does.Contain(Id(caught)));
                // Link the scale observed during the same live fight to its actual physical catch.
                Assert.That(observedScale, Is.EqualTo(MeasuredFloatLoadDemand.ScaleForDifficulty(
                    SComp<FishComponent>(caught).FishDifficulty)).Within(0.000001));
                Assert.That(cycle.TryGetVerifiedCatch(caught, out var witness), Is.True);
                Assert.That(witness.Fish, Is.EqualTo(caught));
                Assert.That(witness.Rod, Is.EqualTo(rod));
                Assert.That(witness.Profile, Is.EqualTo(expectedWater));
                Assert.That(witness.Domain, Is.EqualTo("LoneStarLake"));
                Assert.That(witness.ReceiptId, Is.Not.EqualTo(Guid.Empty));
                Assert.That(witness.Nonce, Is.EqualTo(nonce));
                Assert.That(witness.User, Is.EqualTo(ServerSession!.UserId));
                Assert.That(witness.Server, Is.EqualTo(server));
                Assert.That(witness.Mind, Is.EqualTo(created!.Value.Owner));
                Assert.That(run.ObjectivePoints, Is.EqualTo(1));
                hands.TryUseItemInHand(actor);
                Assert.That(run.ObjectivePoints, Is.EqualTo(1));
                CheckSpent();
            });
            await Pair.RunTicksSync(12);
            await Client.WaitAssertion(() =>
            {
                var presentation = CEntMan.System<FloatCycleClientSystem>();
                Assert.That(presentation.CurrentView, Is.Null);
                Assert.That(presentation.LastOutcome, Is.EqualTo(FloatOutcome.Landed));
            });
            await Scroll();
            await Server.WaitAssertion(() =>
            {
                Assert.That(SComp<ContentEyeComponent>(actor).TargetZoom.X, Is.LessThan(freeZoom),
                    "Camera zoom must become available again after the real award.");
                Assert.That(run!.ObjectivePoints, Is.EqualTo(1));
                Assert.That(SEntMan.Deleted(lure), Is.True);
                Assert.That(SComp<FishingRodComponent>(rod).FishingLure, Is.Null);
                CheckSpent();
                Assert.That(FishOnMap(grid).Except(baseline), Is.EquivalentTo(new[] { caught }));

                // Basic six remain usable without physical bait; actual existing mapped rod,
                // same real public water, and no new measured gear or second catch.
                Assert.That(hands.TryDrop(actor, rod, doDropInteraction: false, playSound: false), Is.True);
                var basic = basics[0];
                transform.SetCoordinates(actor, SComp<TransformComponent>(basic).Coordinates);
                Assert.That(hands.TryPickupAnyHand(actor, basic, animate: false), Is.True);
                Activate(basic);
                transform.SetCoordinates(actor, origin);
                Cast(basic);
                Assert.That(cycle.GetState(actor)?.Phase, Is.EqualTo(FloatPhase.Cast));
                Assert.That(cycle.GetMeasuredDragState(actor), Is.Null);
                SEntMan.EventBus.RaiseLocalEvent(basic, new PullFishingLureActionEvent { Performer = actor });
                Assert.That(cycle.GetState(actor), Is.Null);
                Assert.That(SComp<FishingRodComponent>(basic).FishingLure, Is.Null);
                Assert.That(run.ObjectivePoints, Is.EqualTo(1));
                CheckSpent();
                TestContext.Progress.WriteLine($"Actual {expectedWater}: catch={Id(caught)}, bait={chosen}, objective={run.ObjectivePoints}, measured samples={measuredSamples}, pulls={pulls}, releases={releases}; basic cast/recall confirmed.");
            });
        }
        finally
        {
            await Server.WaitAssertion(() =>
            {
                if (SEntMan.TryGetComponent<QuantumServerComponent>(server, out var liveRun) && liveRun.DomainMapUid != null)
                    quantum.StopDomain((server, liveRun), immediate: true);
                if (created is { } mind)
                    minds.WipeMind(mind.Owner, mind.Comp);
                if (pod.IsValid() && !SEntMan.Deleted(pod))
                    SEntMan.DeleteEntity(pod);
            });
            // Complete the destruction/attachment replication before restoring prediction.
            await Pair.RunUntilSynced();
            if (wheelConfigured)
            {
                await Client.WaitPost(() =>
                {
                    configs.SetCVar(TraumaCVars.MouseWheelZoom, oldWheel.Zoom);
                    configs.SetCVar(TraumaCVars.MouseWheelRotate, oldWheel.Rotate);
                    configs.SetCVar(TraumaCVars.MouseWheelTargeting, oldWheel.Target);
                    configs.SetCVar(ArcaneCVars.FishingMouseWheel, oldWheel.Fishing);
                    configs.SetCVar(CVars.NetPredict, oldWheel.Predict);
                });
            }
            await Pair.RunTicksSync(2);
        }

        async Task Scroll()
        {
            await Client.WaitPost(() =>
                CEntMan.System<MouseWheelSystem>().HandleMouseWheel(Vector2.UnitY, allowWorldClaim: true));
            await Pair.RunTicksSync(10);
        }

        string? Id(EntityUid uid) => SComp<MetaDataComponent>(uid).EntityPrototype?.ID;

        void Activate(EntityUid held)
        {
            if (hands.TryGetActiveItem(actor, out var active) && active == held)
                return;
            var hand = hands.EnumerateHands(actor).Single(name => hands.GetHeldItem(actor, name) == held);
            Assert.That(hands.TrySetActiveHand(actor, hand), Is.True);
        }

        void Cast(EntityUid held) => SEntMan.EventBus.RaiseLocalEvent(held,
            new ThrowFishingLureActionEvent { Performer = actor, Target = target });

        async Task WaitFor(FloatPhase phase, uint expectedNonce, float seconds)
        {
            // Sample at native simulation cadence; nibble lasts several seconds, so 4Hz is enough.
            var stride = phase == FloatPhase.Nibble ? Pair.SecondsToTicks(0.25f) : 1;
            for (var elapsed = 0; elapsed < Pair.SecondsToTicks(seconds); elapsed += stride)
            {
                var reached = false;
                await Server.WaitAssertion(() =>
                {
                    var state = cycle.GetState(actor);
                    Assert.That(state, Is.Not.Null, $"Cast {expectedNonce} retired before {phase}.");
                    Assert.That(state!.Value.Nonce, Is.EqualTo(expectedNonce));
                    reached = state.Value.Phase == phase;
                });
                if (reached)
                    return;
                await Pair.RunTicksSync(stride);
            }
            Assert.Fail($"Cast {expectedNonce} never reached {phase}.");
        }

        void CheckUnspent()
        {
            Assert.That(baitSlots.TryCaptureUsable(rod, out var current), Is.True);
            Assert.That(current, Is.EqualTo(reserved));
            Assert.That(SEntMan.Deleted(chosen), Is.False);
            Assert.That(rigProbe.Removals, Is.Zero);
            Assert.That(portionProbe.Terminations, Is.Zero);
            Assert.That(stock.All(x => !SEntMan.Deleted(x)), Is.True);
        }

        void CheckSpent()
        {
            Assert.That(baitSlots.TryReadSlotState(rod, out var current), Is.True);
            Assert.That(current, Is.EqualTo(reserved with
            { Bait = null, BaitGeneration = unchecked(reserved.BaitGeneration + 1) }));
            Assert.That(SEntMan.Deleted(chosen), Is.True);
            Assert.That(rigProbe.Removals, Is.EqualTo(1));
            Assert.That(portionProbe.Terminations, Is.EqualTo(1));
            Assert.That(stock.Where(x => x != chosen).All(x => !SEntMan.Deleted(x)), Is.True);
            Assert.That(issuedParts.All(x => !SEntMan.Deleted(x) &&
                SComp<TransformComponent>(x).ParentUid == rod), Is.True);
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


// Test-only probe: the real old rod action-container insertion restores a throw action
// while Abort is on the stack. It changes the native active hand once.
[RegisterComponent]
public sealed partial class FittedPreviousAbortProbeComponent : Component
{
    public EntityUid Actor;
    public EntityUid FittedRod;
    public string? OldHand;
    public bool Armed;
    public int Fired;
    public bool ChangedHand;
    public EntityUid? CandidateLure;
}

public sealed partial class FittedPreviousAbortProbeSystem : EntitySystem
{
    [Dependency] private SharedHandsSystem _hands = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<FittedPreviousAbortProbeComponent, ActionAddedEvent>(OnActionRestored);
    }

    private void OnActionRestored(Entity<FittedPreviousAbortProbeComponent> probe, ref ActionAddedEvent args)
    {
        if (!probe.Comp.Armed)
            return;
        probe.Comp.Armed = false;
        probe.Comp.Fired++;
        probe.Comp.CandidateLure = Comp<FishingRodComponent>(probe.Comp.FittedRod).FishingLure;
        probe.Comp.ChangedHand = _hands.TrySetActiveHand(probe.Comp.Actor, probe.Comp.OldHand);
    }
}
