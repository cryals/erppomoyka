// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using System.Linq;
using System.Numerics;
using Content.Arcane.Client.Fishing;
using Content.Arcane.Common.Bitrunning.Components;
using Content.Arcane.Server.Bitrunning.Components;
using Content.Arcane.Server.Bitrunning.Systems;
using Content.Arcane.Server.Fishing;
using Content.Arcane.Shared.Bitrunning;
using Content.Arcane.Shared.Bitrunning.Components;
using Content.Arcane.Shared.Bitrunning.Systems;
using Content.Arcane.Shared.Fishing;
using Content.Client.Gameplay;
using Content.Goobstation.Shared.Fishing.Components;
using Content.Goobstation.Shared.Fishing.Events;
using Content.IntegrationTests.Fixtures;
using Content.Server.Power.Components;
using Content.Server.Atmos.EntitySystems;
using Content.Shared.Atmos;
using Content.Shared.Inventory;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.DeviceLinking;
using Content.Shared.Doors.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Input;
using Content.Shared.Interaction;
using Content.Shared.Mind;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Storage.Components;
using Content.Shared.Throwing;
using Robust.Client.Input;
using Robust.Client.State;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Input;
using Robust.Shared.Map;
using Robust.Shared.Physics.Components;
using Robust.Shared.Timing;
using Robust.UnitTesting.Pool;

namespace Content.IntegrationTests.Tests._Arcane.Fishing;

/// <summary>Conditional production paid run. Never include in the dormant/private prototype lane.
/// Real connected BUI requests, original mapped loaner, actual five timed catches, actual cache delivery and body return.
/// Stage the actor at verified dry bank coordinates for catch economy only; the independent native route gate walks the full bank path.</summary>
public sealed class MudwaterProductionDeploymentTest : GameTest
{
    private const string Domain = "MudwaterRiver";
    private const string Summer = "ArcaneMudwaterSummerBendFishingWater";
    private const string Pike = "ArcaneMudwaterPikeShoalFishingWater";

    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true, Fresh = true, Destructive = true, ServerSeed = 47301 };

    [Test]
    public async Task PaidConsoleDeploymentFiveRealCatchesCacheDeliveryAndReturn()
    {
        await Pair.CreateTestMap();
        var quantum = SEntMan.System<QuantumServerSystem>();
        var cycle = SEntMan.System<FloatCycleSystem>();
        var hands = SEntMan.System<SharedHandsSystem>();
        var zones = SEntMan.System<FishingZoneSystem>();
        var transform = SEntMan.System<SharedTransformSystem>();
        var minds = SEntMan.System<SharedMindSystem>();
        var containers = SEntMan.System<SharedContainerSystem>();
        var links = SEntMan.System<SharedDeviceLinkSystem>();
        var ui = SEntMan.System<SharedUserInterfaceSystem>();
        var interaction = SEntMan.System<SharedInteractionSystem>();
        var accounts = SEntMan.System<BitrunningPointsSystem>();
        var inventory = SEntMan.System<InventorySystem>();
        var pulling = SEntMan.System<PullingSystem>();
        var timing = SGameTiming;
        EntityUid server = default, console = default, pod = default, byteforge = default, body = default, card = default;
        EntityUid map = default, grid = default, stationMap = default, actor = default, rod = default, cargo = default, divider = default;
        NetEntity netConsole = default, netActor = default, netRod = default;
        EntityUid[] packedBait=[];
        Entity<MindComponent>? created = null;
        QuantumServerComponent run = null!;
        var fish = new HashSet<EntityUid>();
        var originals = new List<EntityUid>();
        HashSet<EntityUid> stationCrates = [];
        const uint InitialNP = 17;

        try
        {
            await Server.WaitAssertion(() =>
            {
                var station = TestMap!.GridCoords;
                // The one-tile test map has vacuum by default; give the original body normal station air.
                var gas = new float[Atmospherics.AdjustedNumberOfGases];
                gas[(int) Gas.Oxygen] = 21.824779f;
                gas[(int) Gas.Nitrogen] = 82.10312f;
                SEntMan.System<AtmosphereSystem>().SetMapAtmosphere(TestMap.MapUid, false, new GasMixture(gas, Atmospherics.T20C));
                server = SSpawnAtPosition("QuantumServer", station);
                console = SSpawnAtPosition("QuantumConsole", station.Offset(Vector2.UnitY));
                pod = SSpawnAtPosition("Netpod", station.Offset(Vector2.UnitX));
                byteforge = SSpawnAtPosition("Byteforge", station.Offset(-Vector2.UnitX));
                // Reuse the proven powered-fixture setup; no assertion of a real station power network.
                foreach (var machine in new[] { server, console, pod, byteforge })
                    SEntMan.RemoveComponent<ApcPowerReceiverComponent>(machine);
                links.SaveLinks(null, server, console, [("BitrunningServerSource", "BitrunningConsoleSink")]);
                links.SaveLinks(null, server, pod, [("BitrunningServerSource", "BitrunningNetpodSink")]);
                links.SaveLinks(null, server, byteforge, [("BitrunningServerSource", "BitrunningByteforgeSink")]);
                run = SComp<QuantumServerComponent>(server);
                Assert.That(run.LinkedByteforge, Is.EqualTo(byteforge));
                Assert.That(SComp<NetpodComponent>(pod).LinkedServer, Is.EqualTo(server));
                Assert.That(run.ScannerTier, Is.EqualTo(1));
                Assert.That(run.Points, Is.Zero);
                Assert.That(run.QualityBonus, Is.Zero);
                body = SSpawnAtPosition("MobHuman", station.Offset(Vector2.UnitY));
                stationMap = SComp<TransformComponent>(body).MapUid!.Value;
                card = SSpawnAtPosition("PassengerIDCard", station.Offset(Vector2.UnitY));
                var uniform = SSpawnAtPosition("ClothingUniformJumpsuitColorGrey", station.Offset(Vector2.UnitY));
                Assert.That(inventory.TryEquip(body, uniform, "jumpsuit"), Is.True);
                Assert.That(inventory.TryEquip(body, card, "id"), Is.True);
                AssertAccountWorn();
                Assert.That(accounts.AddPoints(accounts.GetPointComp(body)!.Value, InitialNP), Is.True);
                var mind = minds.CreateMind(ServerSession!.UserId, "Mudwater paid native run");
                created = mind;
                minds.TransferTo(mind.Owner, body, mind: mind.Comp);
                Assert.That(ServerSession.AttachedEntity, Is.EqualTo(body));
                netConsole = SEntMan.GetNetEntity(console);
                stationCrates = OnMap("CrateBitrunSecureReward", stationMap);
            });
            await Client.WaitPost(() => Client.ResolveDependency<IStateManager>().RequestStateChange<GameplayState>());
            await Pair.ReallyBeIdle(5);
            await Server.WaitAssertion(() => Assert.That(ui.TryOpenUi(console, QuantumConsoleUiKey.Key, body), Is.True));
            await Pair.RunTicksSync(16);
            await CheckListing(points: 0, tier: 1, redacted: false);
            await Deploy();
            await AssertNotDeployed(0);

            // Explicit test-only funding: no claim this fixture earned shared points.
            // Real insufficient scanner rejection still happens at the server despite an affordable request.
            await Server.WaitAssertion(() =>
            {
                run.Points = 1;
                run.ScannerTier = 0;
            });
            await Refresh();
            await CheckListing(points: 1, tier: 0, redacted: true);
            await Deploy();
            await AssertNotDeployed(1);

            await Server.WaitAssertion(() => run.ScannerTier = 1);
            await Refresh();
            await CheckListing(points: 1, tier: 1, redacted: false);
            await Deploy();
            await Server.WaitAssertion(() =>
            {
                Assert.That(run.State, Is.EqualTo(BitrunningServerState.Running));
                Assert.That(run.CurrentDomain, Is.EqualTo(Domain));
                Assert.That(run.Points, Is.Zero);
                Assert.That(run.ObjectiveType, Is.EqualTo(BitrunningObjectiveType.CatchFish));
                Assert.That(run.ObjectiveGoal, Is.EqualTo(5));
                Assert.That(run.ObjectivePoints, Is.Zero);
                Assert.That(run.WasRandomizedRun, Is.False);
                map = run.DomainMapUid!.Value;
                grid = run.DomainGridUid!.Value;
                Assert.That(run.CacheCoordinates, Is.EqualTo(At(3.5f, 22.5f)));
                Assert.That(run.HasExplicitCacheMarker, Is.True);
                Assert.That(run.ExitCoordinates, Is.EqualTo(At(3.5f, 18.5f)));
                var rods = SEntMan.AllEntityQueryEnumerator<MudwaterLoanerRuntimeComponent, FishingRodComponent, TransformComponent, MetaDataComponent>();
                while (rods.MoveNext(out var candidate, out _, out var comp, out var xform, out var metadata))
                {
                    if (xform.GridUid != grid)
                        continue;
                    Assert.That(metadata.EntityPrototype?.ID, Is.EqualTo("ArcaneMudwaterLoanerRod"));
                    Assert.That(comp.ExternalCycle, Is.True);
                    originals.Add(candidate);
                    if (xform.Coordinates.Position == new Vector2(4.52f, 25.53f))
                        rod = candidate;
                }
                Assert.That(originals, Has.Count.EqualTo(2));
                Assert.That(rod.IsValid(), Is.True);
            });
            await Deploy(); // running repeat: no further debit or map duplicate.
            await Server.WaitAssertion(() =>
            {
                Assert.That(run.DomainMapUid, Is.EqualTo(map));
                Assert.That(run.Points, Is.Zero);
                ui.CloseUi(console, QuantumConsoleUiKey.Key);
                transform.SetCoordinates(body, SComp<TransformComponent>(pod).Coordinates);
                Assert.That(containers.Insert(body, containers.GetContainer(pod, "netpod-body")), Is.True);
                AssertAccountWorn();
                Assert.That(quantum.TryConnectRunner(server, pod, body), Is.True);
                actor = ServerSession!.AttachedEntity!.Value;
                Assert.That(SComp<AvatarConnectionComponent>(actor).OriginalBody, Is.EqualTo(body));
                Assert.That(run.ActiveConnections, Does.Contain(actor));
                Assert.That(actor, Is.Not.EqualTo(body));
                AssertAccountWorn();
                netActor = SEntMan.GetNetEntity(actor);
                netRod = SEntMan.GetNetEntity(rod);
                // Real in-range pickup of the exact issued physical rod, no spawn or moving the rod.
                transform.SetCoordinates(actor, At(4.5f, 24.5f));
                Assert.That(interaction.InRangeUnobstructed(actor, rod), Is.True);
                Assert.That(hands.TryPickupAnyHand(actor, rod, animate: false), Is.True);
                var hand = hands.EnumerateHands(actor).Single(name => hands.GetHeldItem(actor, name) == rod);
                if (!hands.TryGetActiveItem(actor, out var currentRod) || currentRod != rod)
                    Assert.That(hands.TrySetActiveHand(actor, hand), Is.True);
                transform.SetCoordinates(actor,At(5.5f,24.5f));
                var physicalStock=MudwaterNativeBaitTestSupport.OpenCabin(SEntMan,actor,grid);
                packedBait=MudwaterNativeBaitTestSupport.Pack(SEntMan,actor,physicalStock,5);
                Assert.That(OnMap("BitrunningObjectiveCacheStructure", map), Is.Empty);
            });
            await Pair.RunTicksSync(16);

            for (var n = 0; n < 5; n++)
            {
                var atSummer = n % 2 == 0;
                await CatchOne(atSummer ? Summer : Pike,
                    atSummer ? At(11.5f, 21.5f) : At(10.5f, 6.5f),
                    atSummer ? At(15.5f, 21.5f) : At(14.5f, 6.5f), n + 1);
            }

            // Actual fifth catch completed. Token is not a storage crate; move it to real delivery sensor.
            await Server.WaitAssertion(() =>
            {
                Assert.That(fish, Has.Count.EqualTo(5));
                Assert.That(run.ObjectiveCompleted, Is.True);
                Assert.That(run.Points, Is.EqualTo(1)); // Round(1 * 1.4) for one no-hit avatar.
                Assert.That(SComp<AvatarConnectionComponent>(actor).NoHit, Is.True);
                Assert.That(SComp<BitrunningPointsComponent>(card).Points, Is.EqualTo(InitialNP + 84u));
                Assert.That(OnMap("CrateBitrunSecureReward", stationMap), Is.EquivalentTo(stationCrates));
                cargo = OnMap("BitrunningObjectiveCacheStructure", map).Single();
                Assert.That(SComp<TransformComponent>(cargo).Coordinates, Is.EqualTo(At(3.5f, 22.5f)));
                Assert.That(SEntMan.HasComponent<EntityStorageComponent>(cargo), Is.False);
                transform.SetCoordinates(actor, At(4.5f, 22.5f));
                Assert.That(interaction.InRangeUnobstructed(actor, cargo), Is.True);
                Assert.That(pulling.TryStartPull(actor, cargo), Is.True);
            });
            await Pair.ReallyBeIdle(5);
            await Key(EngineKeyFunctions.Walk, BoundKeyState.Down);
            try
            {
                // A native pull joint + actual keyboard movement, not a synthetic StartCollideEvent or direct delivery call.
                await WalkAxis(23.5f, false);
                await WalkAxis(6.5f, true);
                await Pair.RunTicksSync(20);
                await Server.WaitAssertion(() =>
                {
                    Assert.That(SEntMan.Deleted(cargo), Is.True);
                    Assert.That(OnMap("BitrunningObjectiveCacheStructure", map), Is.Empty);
                    var added = OnMap("CrateBitrunSecureReward", stationMap);
                    added.ExceptWith(stationCrates);
                    Assert.That(added, Has.Count.EqualTo(1));
                    var reward = added.Single();
                    Assert.That(Vector2.Distance(transform.GetWorldPosition(reward), transform.GetWorldPosition(byteforge)), Is.LessThanOrEqualTo(1f));
                    Assert.That(SComp<EntityStorageComponent>(reward).Contents.ContainedEntities, Is.Not.Empty);
                    Assert.That(run.CompletionLootDelivered, Is.True);
                    Assert.That(run.ObjectivePoints, Is.EqualTo(5));
                    Assert.That(run.Points, Is.EqualTo(1));
                    Assert.That(SComp<BitrunningPointsComponent>(card).Points, Is.EqualTo(InitialNP + 84u));
                    var matchingDoors = new List<EntityUid>();
                    var doors = SEntMan.AllEntityQueryEnumerator<DoorComponent, TransformComponent>();
                    while (doors.MoveNext(out var doorUid, out _, out var doorXform))
                        if (doorXform.GridUid == grid && doorXform.Coordinates.Position == new Vector2(5.5f, 21.5f))
                            matchingDoors.Add(doorUid);
                    divider = matchingDoors.Single();
                });

                // Actual interior divider and real exit sensor; no DisconnectAvatar shortcut.
                await WalkAxis(5.5f, true);
                await WalkAxis(22.5f, false);
                await Server.WaitAssertion(() => Assert.That(SComp<DoorComponent>(divider).State, Is.EqualTo(DoorState.Closed)));
                await PressTarget(ContentKeyFunctions.ActivateItemInWorld, divider);
                await Pair.RunTicksSync(Pair.SecondsToTicks(0.8f));
                await Server.WaitAssertion(() =>
                {
                    Assert.That(SComp<DoorComponent>(divider).State, Is.EqualTo(DoorState.Open));
                    Assert.That(SComp<PhysicsComponent>(divider).CanCollide, Is.False);
                });
                await WalkAxis(20.5f, false);
                await WalkAxis(19.5f, false);
                await WalkAxis(3.5f, true);
                await WalkAxis(18.5f, false);
            }
            finally
            {
                await Key(EngineKeyFunctions.Walk, BoundKeyState.Up);
            }

            await Pair.RunTicksSync(Pair.SecondsToTicks(6));
            await Server.WaitAssertion(() =>
            {
                AssertAccountWorn();
                Assert.That(ServerSession!.AttachedEntity, Is.EqualTo(body));
                Assert.That(SComp<TransformComponent>(body).MapUid, Is.EqualTo(stationMap));
                Assert.That(run.ActiveConnections, Does.Not.Contain(actor));
                Assert.That(hands.IsHolding(body, rod), Is.False);
                Assert.That(originals.All(uid => SComp<TransformComponent>(uid).MapUid == map), Is.True);
                Assert.That(fish.All(uid => SComp<TransformComponent>(uid).MapUid == map), Is.True);
                Assert.That(SComp<BitrunningPointsComponent>(card).Points, Is.EqualTo(InitialNP + 84u));
                Assert.That(quantum.StopDomain((server, run), immediate: true), Is.True);
            });
            await Pair.RunTicksSync(3);
            await Server.WaitAssertion(() =>
            {
                Assert.That(SEntMan.Deleted(map), Is.True);
                Assert.That(originals.All(uid => SEntMan.Deleted(uid)), Is.True);
                Assert.That(fish.All(uid => SEntMan.Deleted(uid)), Is.True);
                Assert.That(ServerSession!.AttachedEntity, Is.EqualTo(body));
                Assert.That(OnMap("CrateBitrunSecureReward", stationMap).Except(stationCrates).Count(), Is.EqualTo(1));
                Assert.That(SComp<BitrunningPointsComponent>(card).Points, Is.EqualTo(InitialNP + 84u));
            });
        }
        finally
        {
            await Server.WaitAssertion(() =>
            {
                if (SEntMan.TryGetComponent<QuantumServerComponent>(server, out var live) && live.DomainMapUid != null)
                    quantum.StopDomain((server, live), immediate: true);
                if (created is { } mind)
                    minds.WipeMind(mind.Owner, mind.Comp);
                if (pod.IsValid() && !SEntMan.Deleted(pod))
                    SEntMan.DeleteEntity(pod);
            });
        }

        void AssertAccountWorn()
        {
            Assert.That(inventory.TryGetSlotEntity(body, "id", out var worn) && worn == card, Is.True);
            Assert.That(accounts.GetPointComp(body)?.Owner, Is.EqualTo(card));
            Assert.That(SComp<MobStateComponent>(body).CurrentState, Is.EqualTo(MobState.Alive));
        }

        EntityCoordinates At(float x, float y) => new(grid, new Vector2(x, y));
        HashSet<EntityUid> OnMap(string prototype, EntityUid mapUid)
        {
            var result = new HashSet<EntityUid>();
            var query = SEntMan.AllEntityQueryEnumerator<MetaDataComponent, TransformComponent>();
            while (query.MoveNext(out var uid, out var metadata, out var xform))
                if (metadata.EntityPrototype?.ID == prototype && xform.MapUid == mapUid && !SEntMan.IsQueuedForDeletion(uid))
                    result.Add(uid);
            return result;
        }

        HashSet<EntityUid> FishOnMap()
        {
            var result = new HashSet<EntityUid>();
            var query = SEntMan.AllEntityQueryEnumerator<FishComponent, TransformComponent>();
            while (query.MoveNext(out var uid, out _, out var xform))
                if (xform.MapUid == map && !SEntMan.IsQueuedForDeletion(uid))
                    result.Add(uid);
            return result;
        }

        async Task Send(BoundUserInterfaceMessage message)
        {
            await Client.WaitPost(() =>
                CEntMan.System<SharedUserInterfaceSystem>().ClientSendUiMessage(CEntMan.GetEntity(netConsole),
                    QuantumConsoleUiKey.Key, message));
            await Pair.RunTicksSync(12);
        }
        Task Deploy() => Send(new QuantumConsoleLoadDomainMessage(Domain));
        Task Refresh() => Send(new QuantumConsoleRefreshMessage());
        async Task CheckListing(int points, int tier, bool redacted)
        {
            await Client.WaitAssertion(() =>
            {
                var cui = CEntMan.System<SharedUserInterfaceSystem>();
                Assert.That(cui.TryGetUiState<QuantumConsoleBoundUiState>(CEntMan.GetEntity(netConsole), QuantumConsoleUiKey.Key, out var state), Is.True);
                Assert.That(state!.Connected, Is.True);
                Assert.That(state.ServerPoints, Is.EqualTo(points));
                Assert.That(state.ScannerTier, Is.EqualTo(tier));
                var entry = state.Domains.Single(d => d.Id == Domain);
                Assert.That(entry.IsFishing, Is.True);
                Assert.That(entry.Cost, Is.EqualTo(1));
                Assert.That(entry.Difficulty, Is.EqualTo(BitrunningDifficulty.Peaceful));
                Assert.That(entry.Name, Is.EqualTo(Loc.GetString(redacted ? "bitrunning-console-redacted" : "bitrunning-domain-mudwater-river-name")));
            });
        }
        async Task AssertNotDeployed(int points)
        {
            await Server.WaitAssertion(() =>
            {
                Assert.That(run.Points, Is.EqualTo(points));
                Assert.That(run.State, Is.EqualTo(BitrunningServerState.Ready));
                Assert.That(run.DomainMapUid, Is.Null);
                Assert.That(run.CurrentDomain, Is.Null);
                Assert.That(SComp<BitrunningPointsComponent>(card).Points, Is.EqualTo(InitialNP));
            });
        }

        async Task CatchOne(string expectedWater, EntityCoordinates origin, EntityCoordinates target, int count)
        {
            EntityUid lure = default;
            uint nonce = 0;
            HashSet<EntityUid> baseline = [];
            MudwaterBaitSlotState reservedBait=default;
            await Server.WaitAssertion(() =>
            {
                // The true map route has its own connected native walking gate.
                // This gate independently stages the genuine avatar on each exact dry origin to exercise the paid objective.
                transform.SetCoordinates(actor, origin);
                baseline = FishOnMap();
                Assert.That(run.ObjectivePoints, Is.EqualTo(count - 1));
                Assert.That(hands.IsHolding(actor, rod), Is.True);
                MudwaterNativeBaitTestSupport.Load(SEntMan,actor,rod,packedBait[count-1]);
                Assert.That(SEntMan.System<MudwaterLoanerBaitSystem>().TryCaptureUsable(rod,out reservedBait),Is.True);
                SEntMan.EventBus.RaiseLocalEvent(rod, new ThrowFishingLureActionEvent { Performer = actor, Target = target });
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
            Assert.That(nibble, Is.True);
            await Server.WaitAssertion(() =>
            {
                MudwaterNativeBaitTestSupport.Debited(SEntMan,reservedBait);
                Assert.That(zones.TryGetZone(lure, out var water), Is.True);
                Assert.That(SComp<MetaDataComponent>(water.Owner).EntityPrototype?.ID, Is.EqualTo(expectedWater));
                Assert.That(Vector2.Distance(transform.GetWorldPosition(actor), transform.GetWorldPosition(lure)), Is.GreaterThan(3f));
                Assert.That(FishOnMap(), Is.EquivalentTo(baseline));
            });
            await Pair.RunTicksSync(6);
            await Client.WaitAssertion(() =>
            {
                var view = CEntMan.System<FloatCycleClientSystem>().CurrentView;
                Assert.That(view?.Nonce, Is.EqualTo(nonce));
                Assert.That(view?.Actor, Is.EqualTo(netActor));
                Assert.That(view?.Rod, Is.EqualTo(netRod));
                Assert.That(view?.Phase, Is.EqualTo(FloatPhase.Nibble));
            });

            var accepted = false;
            for (var i = 0; i < Pair.SecondsToTicks(5.55f) && !accepted; i++)
            {
                await Server.WaitAssertion(() =>
                {
                    var current = cycle.GetState(actor)!.Value;
                    Assert.That(current.Phase, Is.EqualTo(FloatPhase.Nibble));
                    var marker = FloatStrikeTiming.Sample(timing.CurTime, current.NibbleStartedAt, current.NibbleEndsAt);
                    var sector = FloatStrikeTiming.SampleZone(timing.CurTime, current.NibbleStartedAt, current.StrikeZoneMin, current.StrikeZoneMax);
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
            var ready = false;
            for (var i = 0; i < 100 && !ready; i++)
            {
                var intent = FloatIntent.Neutral;
                await Server.WaitAssertion(() =>
                {
                    var current = cycle.GetState(actor)!.Value;
                    ready = current.Phase == FloatPhase.Ready;
                    if (!ready)
                    {
                        Assert.That(current.Phase, Is.EqualTo(FloatPhase.Strike).Or.EqualTo(FloatPhase.Fight));
                        intent = current.Tension >= 0.65f ? FloatIntent.Release : FloatIntent.Pull;
                    }
                });
                if (ready)
                    break;
                await Client.WaitPost(() => CEntMan.EntityNetManager.SendSystemNetworkMessage(new FloatCycleInputEvent(nonce, intent)));
                await Pair.RunTicksSync(poll);
            }
            Assert.That(ready, Is.True);
            await Pair.RunTicksSync(6);
            await Client.WaitAssertion(() => Assert.That(CEntMan.System<FloatCycleClientSystem>().CurrentView?.Phase, Is.EqualTo(FloatPhase.Ready)));
            await Server.WaitAssertion(() =>
            {
                Assert.That(FishOnMap(), Is.EquivalentTo(baseline));
                Assert.That(run.ObjectivePoints, Is.EqualTo(count - 1));
                AssertAccountWorn();
                Assert.That(hands.TryUseItemInHand(actor), Is.True);
                Assert.That(cycle.GetState(actor), Is.Null);
                AssertAccountWorn();
                Assert.That(run.ObjectivePoints, Is.EqualTo(count));
                var caught = FishOnMap();
                caught.ExceptWith(baseline);
                Assert.That(caught, Has.Count.EqualTo(1));
                var uid = caught.Single();
                Assert.That(fish.Add(uid), Is.True);
                Assert.That(SEntMan.HasComponent<BitrunningFishObjectiveCreditedComponent>(uid), Is.True);
                Assert.That(Allowed(expectedWater), Does.Contain(SComp<MetaDataComponent>(uid).EntityPrototype!.ID));
                Assert.That(run.ObjectiveCompleted, Is.EqualTo(count == 5));
                if (count < 5)
                {
                    Assert.That(run.Points, Is.Zero);
                    Assert.That(SComp<BitrunningPointsComponent>(card).Points, Is.EqualTo(InitialNP));
                    Assert.That(OnMap("BitrunningObjectiveCacheStructure", map), Is.Empty);
                }
            });
            await Pair.RunTicksSync(12);
            await Client.WaitAssertion(() =>
            {
                var presentation = CEntMan.System<FloatCycleClientSystem>();
                Assert.That(presentation.CurrentView, Is.Null);
                Assert.That(presentation.LastOutcome, Is.EqualTo(FloatOutcome.Landed));
            });
        }

        static string[] Allowed(string zone) => zone == Summer
            ? ["ArcaneFishLargemouthBass", "ArcaneFishWhiteCrappie", "ArcaneFishGrassPickerel"]
            : ["ArcaneFishPumpkinseed", "ArcaneFishGrassPickerel", "ArcaneFishLargemouthBass", "ArcaneFishChainPickerel", "ArcaneFishWhiteCrappie"];
        async Task Key(BoundKeyFunction key, BoundKeyState state, NetEntity? target = null)
        {
            await Client.WaitPost(() =>
            {
                var clientAvatar = CEntMan.GetEntity(netActor);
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
                Assert.That(interaction.InRangeUnobstructed(actor, target), Is.True);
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

        async Task<Vector2> Position()
        {
            Vector2 actual = default;
            await Server.WaitAssertion(() =>
            {
                Assert.That(ServerSession!.AttachedEntity, Is.EqualTo(actor));
                var xform = SComp<TransformComponent>(actor);
                Assert.That(xform.Coordinates.EntityId, Is.EqualTo(grid));
                Assert.That(SComp<InputMoverComponent>(actor).CanMove, Is.True);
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

}
