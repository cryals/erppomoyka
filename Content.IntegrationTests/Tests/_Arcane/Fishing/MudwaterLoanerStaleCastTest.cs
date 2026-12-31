// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using System.Linq;
using System.Numerics;
using Content.Arcane.Common.Bitrunning.Components;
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
using Content.Shared.Mind;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.UnitTesting.Pool;

namespace Content.IntegrationTests.Tests._Arcane.Fishing;

/// <summary>Regression for an old-cast abort callback changing the active hand before installing the next cast.</summary>
[TestOf(typeof(FloatCycleSystem))]
public sealed class MudwaterLoanerStaleCastTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true, Fresh = true, Destructive = true, ServerSeed = 47301 };

    [Test]
    public async Task OldLoanerAbortNativeActionCallbackCannotInstallStaleMudwaterSession()
    {
        await Pair.CreateTestMap();
        var quantum = SEntMan.System<QuantumServerSystem>();
        var cycle = SEntMan.System<FloatCycleSystem>();
        var minds = SEntMan.System<SharedMindSystem>();
        var containers = SEntMan.System<SharedContainerSystem>();
        var hands = SEntMan.System<SharedHandsSystem>();
        var interaction = SEntMan.System<SharedInteractionSystem>();
        var transform = SEntMan.System<SharedTransformSystem>();
        EntityUid server = default, pod = default, body = default, actor = default, grid = default;
        EntityUid oldRod = default, secondRod = default, oldLure = default, candidateLure = default;
        Entity<MindComponent>? created = null;
        EntityCoordinates target = default;
        MudwaterBaitSlotState oldBait=default, secondBait=default;
        uint oldNonce=0, newNonce=0;

        try
        {
            await Server.WaitAssertion(() =>
            {
                var station = TestMap!.GridCoords;
                server = SSpawnAtPosition("QuantumServer", station);
                pod = SSpawnAtPosition("Netpod", station.Offset(Vector2.UnitX));
                SEntMan.RemoveComponent<ApcPowerReceiverComponent>(server);
                SEntMan.RemoveComponent<ApcPowerReceiverComponent>(pod);
                // Explicit fixture funding only, as in the actual public Mudwater route test.
                SComp<QuantumServerComponent>(server).Points = 1;
                Assert.That(quantum.TryColdBoot(server, "MudwaterRiver"), Is.True);
                Assert.That(SComp<QuantumServerComponent>(server).Points, Is.Zero);
                var run = SComp<QuantumServerComponent>(server);
                grid = run.DomainGridUid!.Value;
                var rods = SEntMan.AllEntityQueryEnumerator<MudwaterLoanerRuntimeComponent, TransformComponent, MetaDataComponent>();
                while (rods.MoveNext(out var candidate, out _, out var xform, out var metadata))
                {
                    if (xform.GridUid != grid || metadata.EntityPrototype?.ID != MudwaterLoanerRuntimeComponent.Prototype)
                        continue;
                    if (Vector2.DistanceSquared(xform.Coordinates.Position, new Vector2(3.6f, 25.55f)) < 0.000001f)
                        oldRod = candidate;
                    if (Vector2.DistanceSquared(xform.Coordinates.Position, new Vector2(4.52f, 25.53f)) < 0.000001f)
                        secondRod = candidate;
                }
                Assert.That(oldRod.IsValid() && secondRod.IsValid() && oldRod != secondRod, Is.True);

                var mind = minds.CreateMind(ServerSession!.UserId, "Mudwater stale callback proof");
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

                transform.SetCoordinates(actor, new EntityCoordinates(grid, new Vector2(4.5f, 24.5f)));
                Assert.That(interaction.InRangeUnobstructed(actor, oldRod), Is.True);
                Assert.That(interaction.InRangeUnobstructed(actor, secondRod), Is.True);
                Assert.That(hands.TryPickupAnyHand(actor, oldRod, animate: false), Is.True);
                transform.SetCoordinates(actor,new EntityCoordinates(grid,new Vector2(5.5f,24.5f)));
                var physicalStock=MudwaterNativeBaitTestSupport.OpenCabin(SEntMan,actor,grid);
                MudwaterNativeBaitTestSupport.Load(SEntMan,actor,oldRod,physicalStock[0]);
                Assert.That(hands.TryDrop(actor,oldRod),Is.True);
                Assert.That(interaction.InRangeUnobstructed(actor,secondRod),Is.True);
                Assert.That(hands.TryPickupAnyHand(actor,secondRod,animate:false),Is.True);
                MudwaterNativeBaitTestSupport.Load(SEntMan,actor,secondRod,physicalStock[1]);
                Assert.That(hands.TryPickupAnyHand(actor,oldRod,animate:false),Is.True);
                Assert.That(SEntMan.System<MudwaterLoanerBaitSystem>().TryCaptureUsable(oldRod,out oldBait),Is.True);
                Assert.That(SEntMan.System<MudwaterLoanerBaitSystem>().TryCaptureUsable(secondRod,out secondBait),Is.True);
                Activate(oldRod);
                transform.SetCoordinates(actor, new EntityCoordinates(grid, new Vector2(11.5f, 21.5f)));
                target = new EntityCoordinates(grid, new Vector2(15.5f, 21.5f));
            });
            await Pair.RunTicksSync(16);

            await Server.WaitAssertion(() =>
            {
                Assert.That(hands.TryGetActiveItem(actor, out var active) && active == oldRod, Is.True);
                Cast(oldRod);
                var oldFishing = SComp<FishingRodComponent>(oldRod);
                oldLure = oldFishing.FishingLure!.Value;
                Assert.That(cycle.GetState(actor)?.Phase, Is.EqualTo(FloatPhase.Cast));oldNonce=cycle.GetState(actor)!.Value.Nonce;
                Assert.That(hands.IsHolding(actor, oldRod, out var oldHand), Is.True);
                Assert.That(oldFishing.ThrowLureActionEntity, Is.Not.Null);
                SEntMan.DeleteEntity(oldFishing.ThrowLureActionEntity!.Value);
                // Same actual ActionAdded callback armed BEFORE the new reserved-hand lifecycle aborts.
                var probe = SEntMan.EnsureComponent<FittedPreviousAbortProbeComponent>(oldRod);
                probe.Actor=actor;probe.FittedRod=secondRod;probe.OldHand=oldHand;probe.Armed=true;
                Activate(secondRod);
                Assert.That(probe.Fired,Is.EqualTo(1));
                Assert.That(probe.CandidateLure,Is.Null,"Old action restoration occurs before a second lure can exist.");
                Assert.That(probe.ChangedHand,Is.False,"Native deselection is raised before ActiveHandId changes; callback selecting the already active hand cannot change it.");
                Assert.That(hands.TryGetActiveItem(actor,out active)&&active==secondRod,Is.True);
                Assert.That(cycle.GetState(actor),Is.Null,"Reserved old cast must retire on the same native hand switch.");
                Assert.That(oldFishing.FishingLure,Is.Null);
                Assert.That(SEntMan.System<MudwaterLoanerBaitSystem>().MatchesUsable(oldBait),Is.True);
                Assert.That(SEntMan.System<MudwaterLoanerBaitSystem>().MatchesUsable(secondBait),Is.True);
                Cast(secondRod);candidateLure=SComp<FishingRodComponent>(secondRod).FishingLure!.Value;
                Assert.That(candidateLure,Is.Not.EqualTo(oldLure));Assert.That(cycle.GetState(actor)?.Phase,Is.EqualTo(FloatPhase.Cast));newNonce=cycle.GetState(actor)!.Value.Nonce;
                Assert.That(newNonce,Is.Not.EqualTo(oldNonce));Assert.That(probe.Fired,Is.EqualTo(1));Assert.That(SComp<QuantumServerComponent>(server).ObjectivePoints,Is.Zero);
            });
            await Pair.RunTicksSync(12);
            await Server.WaitAssertion(() =>
            {
                Assert.That(SEntMan.Deleted(oldLure),Is.True);Assert.That(SComp<FishingRodComponent>(oldRod).FishingLure,Is.Null);
                Assert.That(cycle.GetState(actor)?.Nonce,Is.EqualTo(newNonce));Assert.That(SComp<FishingRodComponent>(secondRod).FishingLure,Is.EqualTo(candidateLure));
                Assert.That(SEntMan.Deleted(candidateLure),Is.False,"Old native callback cannot retire the new lure/session.");
                Assert.That(SEntMan.System<MudwaterLoanerBaitSystem>().MatchesUsable(oldBait),Is.True);Assert.That(SEntMan.System<MudwaterLoanerBaitSystem>().MatchesUsable(secondBait),Is.True);
                // Actual pull/recall event before Nibble leaves both exact original portions.
                SEntMan.EventBus.RaiseLocalEvent(secondRod,new PullFishingLureActionEvent {Performer=actor});
                Assert.That(cycle.GetState(actor),Is.Null);Assert.That(SComp<FishingRodComponent>(secondRod).FishingLure,Is.Null);
                Assert.That(SEntMan.System<MudwaterLoanerBaitSystem>().MatchesUsable(oldBait),Is.True);Assert.That(SEntMan.System<MudwaterLoanerBaitSystem>().MatchesUsable(secondBait),Is.True);
                Assert.That(SComp<QuantumServerComponent>(server).ObjectivePoints,Is.Zero);
            });
            await Pair.RunTicksSync(3);
            await Server.WaitAssertion(()=>{Assert.That(SEntMan.Deleted(candidateLure),Is.True);Assert.That(SEntMan.System<MudwaterLoanerBaitSystem>().MatchesUsable(oldBait),Is.True);Assert.That(SEntMan.System<MudwaterLoanerBaitSystem>().MatchesUsable(secondBait),Is.True);});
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
            await Pair.RunUntilSynced();
        }

        void Activate(EntityUid rod)
        {
            if (hands.TryGetActiveItem(actor, out var active) && active == rod)
                return;
            var hand = hands.EnumerateHands(actor).Single(name => hands.GetHeldItem(actor, name) == rod);
            Assert.That(hands.TrySetActiveHand(actor, hand), Is.True);
        }

        void Cast(EntityUid rod) => SEntMan.EventBus.RaiseLocalEvent(rod,
            new ThrowFishingLureActionEvent { Performer = actor, Target = target });
    }
}
