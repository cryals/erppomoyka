// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using System.Linq;
using System.Numerics;
using Content.Arcane.Common.Bitrunning.Components;
using Content.Arcane.Server.Bitrunning.Systems;
using Content.Arcane.Shared.Bitrunning.Components;
using Content.Goobstation.Shared.Fishing.Components;
using Content.IntegrationTests.Fixtures;
using Content.Client.Gameplay;
using Content.Server.Doors.Systems;
using Content.Shared.Doors.Components;
using Content.Shared.Interaction;
using Content.Shared.Movement.Components;
using Robust.Client.Input;
using Robust.Client.State;
using Robust.Shared.Input;
using Robust.Shared.Physics.Components;
using Content.Server.Power.Components;
using Content.Shared.DeviceLinking;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Mind;
using Content.Shared.Storage;
using Content.Shared.Storage.Components;
using Content.Shared.Storage.EntitySystems;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Timing;
using Robust.UnitTesting.Pool;

namespace Content.IntegrationTests.Tests._Arcane.Bitrunning;

[TestOf(typeof(QuantumServerSystem))]
public sealed class LoneStarLoanerCustodyTest : GameTest
{
    private const string Loaner = "ArcaneLoneStarLoanerRod";
    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true };

    [Test]
    public Task VoluntaryExitKeepsHeldAndPackedMapLoanersInDomainAndStopDeletesThem() => ExerciseLoanerCustody(false);

    [Test]
    public Task NativeWalkThroughCabinDoorToExitSensorKeepsMapLoanersInDomain() => ExerciseLoanerCustody(true);

    private async Task ExerciseLoanerCustody(bool walk)
    {
        await Pair.CreateTestMap();
        var quantum = SEntMan.System<QuantumServerSystem>();
        var minds = SEntMan.System<SharedMindSystem>();
        var containers = SEntMan.System<SharedContainerSystem>();
        var hands = SEntMan.System<SharedHandsSystem>();
        var inventory = SEntMan.System<InventorySystem>();
        var transform = SEntMan.System<SharedTransformSystem>();
        EntityUid server = default, pod = default, body = default, avatar = default;
        EntityUid domainMap = default, stationMap = default, held = default, packed = default, backpack = default;
        EntityUid grid = default, divider = default, crate = default, cap = default;
        EntityUid[] stock = [];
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
                // Identical power-fixture convention to PrivateBaitAdmissionTest.
                // No special reservation, loaner spawn, or owner marker is added by this fixture.
                SEntMan.RemoveComponent<ApcPowerReceiverComponent>(server);
                SEntMan.RemoveComponent<ApcPowerReceiverComponent>(pod);
                Assert.That(quantum.TryColdBoot(server, "LoneStarLake"), Is.True);
                var run = SComp<QuantumServerComponent>(server);
                domainMap = run.DomainMapUid!.Value;
                grid = run.DomainGridUid!.Value;
                if (walk)
                {
                    var crates = SEntMan.AllEntityQueryEnumerator<EntityStorageComponent, TransformComponent, MetaDataComponent>();
                    while (crates.MoveNext(out var uid, out var storage, out var xform, out var metadata))
                    {
                        if (xform.GridUid != grid || metadata.EntityPrototype?.ID != "CrateWooden" ||
                            xform.Coordinates.Position != new Vector2(4.5f, 20.5f))
                            continue;
                        Assert.That(crate.IsValid(), Is.False);
                        crate = uid;
                        Assert.That(storage.Open, Is.False);
                        stock = storage.Contents.ContainedEntities.ToArray();
                    }
                    Assert.That(crate.IsValid(), Is.True);
                    Assert.That(stock.Distinct().Count(), Is.EqualTo(20));
                    Assert.That(stock.Select(uid => SComp<MetaDataComponent>(uid).EntityPrototype?.ID),
                        Is.EquivalentTo(new[] { "ClothingHeadFishCap", "ClothingHeadFishCap",
                            "DrinkWaterBottleFull", "DrinkWaterBottleFull", "FoodBreadPlainSlice", "FoodBreadPlainSlice",
                            "ArcaneLoneStarCabinFishingBoots", "ArcaneLoneStarCabinFishingBoots" }
                            .Concat(Enumerable.Repeat("ArcaneFishingBaitBread", 6))
                            .Concat(Enumerable.Repeat("ArcaneFishingBaitDough", 6))));
                    foreach (var item in stock)
                    {
                        Assert.That(SComp<TransformComponent>(item).ParentUid, Is.EqualTo(crate));
                        Assert.That(SEntMan.HasComponent<InsideEntityStorageComponent>(item), Is.True);
                        Assert.That(SComp<PhysicsComponent>(item).CanCollide, Is.False);
                    }
                    cap = stock.First(uid => SComp<MetaDataComponent>(uid).EntityPrototype?.ID == "ClothingHeadFishCap");
                }
                var mind = minds.CreateMind(ServerSession!.UserId, "Lone Star ordinary loaner custody");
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
                Assert.That(SComp<AvatarConnectionComponent>(avatar).Server, Is.EqualTo(server));
                Assert.That(run.ActiveConnections, Does.Contain(avatar));
                Assert.That(SComp<TransformComponent>(avatar).MapUid, Is.EqualTo(domainMap));
                Assert.That(LoanersOnMap(stationMap), Is.Empty);
                mapLoaners = LoanersOnMap(domainMap);
                Assert.That(mapLoaners, Has.Length.EqualTo(6), "Use the six real rods supplied by the production map.");
                foreach (var rod in mapLoaners)
                    Assert.That(SComp<FishingRodComponent>(rod).ExternalCycle, Is.True);

                // Existing mapped loaners. Neither rod is spawned or repositioned.
                var cabin = new EntityCoordinates(grid, new Vector2(7.5f, 21.5f));
                var nearby = mapLoaners.Where(rod =>
                    SComp<TransformComponent>(rod).Coordinates.EntityId == grid &&
                    Vector2.DistanceSquared(SComp<TransformComponent>(rod).Coordinates.Position, cabin.Position) < 1).ToArray();
                Assert.That(nearby, Has.Length.EqualTo(2), "Two physical cabin rods must be present.");
                held = nearby[0];
                packed = nearby[1];
                if (!walk)
                    transform.SetCoordinates(avatar, cabin);
            });

            if (walk)
            {
                await Pair.RunTicksSync(16);
                await Client.WaitPost(() => Client.ResolveDependency<IStateManager>().RequestStateChange<GameplayState>());
                await Pair.ReallyBeIdle(5);
                await Client.WaitAssertion(() => Assert.That(Client.ResolveDependency<Robust.Client.Player.IPlayerManager>().LocalEntity,
                    Is.EqualTo(CEntMan.GetEntity(netAvatar))));
                var spawn = await Position();
                Assert.That(spawn.X, Is.EqualTo(5.5f).Within(0.13f));
                Assert.That(spawn.Y, Is.EqualTo(19.5f).Within(0.13f));
                await Key(EngineKeyFunctions.Walk, BoundKeyState.Down);
                try
                {
                    await WalkAxis(20.5f, false);
                    await Server.WaitAssertion(() =>
                    {
                        Assert.That(Vector2.Distance(SComp<TransformComponent>(avatar).Coordinates.Position,
                            SComp<TransformComponent>(crate).Coordinates.Position), Is.LessThanOrEqualTo(1.3f));
                        SEntMan.System<SharedInteractionSystem>().InteractionActivate(avatar, crate);
                    });
                    await Pair.RunTicksSync(3);
                    await Server.WaitAssertion(() =>
                    {
                        Assert.That(SComp<EntityStorageComponent>(crate).Open, Is.True);
                        Assert.That(SComp<EntityStorageComponent>(crate).Contents.ContainedEntities, Is.Empty);
                        foreach (var item in stock)
                        {
                            Assert.That(SComp<TransformComponent>(item).ParentUid, Is.EqualTo(grid));
                            Assert.That(SEntMan.HasComponent<InsideEntityStorageComponent>(item), Is.False);
                        }
                        Assert.That(hands.TryPickup(avatar, cap, animate: false), Is.True);
                        SEntMan.System<SharedInteractionSystem>().InteractionActivate(avatar, crate);
                    });
                    await Pair.RunTicksSync(3);
                    await Server.WaitAssertion(() =>
                    {
                        Assert.That(SComp<EntityStorageComponent>(crate).Open, Is.False);
                        Assert.That(SComp<EntityStorageComponent>(crate).Contents.ContainedEntities, Is.EquivalentTo(stock.Where(item => item != cap)));
                        Assert.That(SComp<TransformComponent>(cap).ParentUid, Is.EqualTo(avatar));
                        SEntMan.System<SharedInteractionSystem>().InteractionActivate(avatar, crate);
                    });
                    await Pair.RunTicksSync(3);
                    await Server.WaitAssertion(() =>
                    {
                        Assert.That(SComp<EntityStorageComponent>(crate).Open, Is.True);
                        Assert.That(SComp<EntityStorageComponent>(crate).Contents.ContainedEntities, Is.Empty);
                        foreach (var item in stock.Where(item => item != cap))
                        {
                            Assert.That(SComp<TransformComponent>(item).ParentUid, Is.EqualTo(grid));
                            Assert.That(SEntMan.HasComponent<InsideEntityStorageComponent>(item), Is.False);
                        }
                        Assert.That(SComp<TransformComponent>(cap).ParentUid, Is.EqualTo(avatar));
                        SEntMan.System<SharedInteractionSystem>().InteractionActivate(avatar, crate);
                    });
                    await Pair.RunTicksSync(3);
                    await Server.WaitAssertion(() =>
                    {
                        Assert.That(SComp<EntityStorageComponent>(crate).Open, Is.False);
                        Assert.That(SComp<EntityStorageComponent>(crate).Contents.ContainedEntities, Is.EquivalentTo(stock.Where(item => item != cap)));
                        Assert.That(hands.TryDrop(avatar, cap), Is.True);
                        Assert.That(SComp<TransformComponent>(cap).ParentUid, Is.EqualTo(grid));
                    });

                    await WalkAxis(7.5f, true);
                    await Server.WaitAssertion(() =>
                    {
                        var expected = new[] { new Vector2(6.5f, 18.5f), new Vector2(8.5f, 20.5f), new Vector2(10.5f, 22.5f) };
                        var positions = new List<Vector2>();
                        var doors = SEntMan.AllEntityQueryEnumerator<DoorComponent, TransformComponent, MetaDataComponent>();
                        while (doors.MoveNext(out var uid, out var door, out var xform, out var meta))
                        {
                            if (xform.GridUid != grid || meta.EntityPrototype?.ID != "WoodDoor")
                                continue;
                            positions.Add(xform.Coordinates.Position);
                            Assert.That(door.State, Is.EqualTo(DoorState.Closed));
                            Assert.That(SComp<PhysicsComponent>(uid).CanCollide, Is.True);
                            if (xform.Coordinates.Position == expected[1])
                                divider = uid;
                        }
                        Assert.That(positions, Is.EquivalentTo(expected));
                        Assert.That(divider.IsValid(), Is.True);
                        Assert.That(Vector2.Distance(SComp<TransformComponent>(avatar).Coordinates.Position, expected[1]),
                            Is.LessThanOrEqualTo(1.3f));
                        SEntMan.System<SharedInteractionSystem>().UserInteraction(avatar,
                            new EntityCoordinates(grid, expected[1]), divider, altInteract: false);
                    });
                    await Pair.RunTicksSync(Pair.SecondsToTicks(0.8f));
                    await Server.WaitAssertion(() =>
                    {
                        Assert.That(SComp<DoorComponent>(divider).State, Is.EqualTo(DoorState.Open));
                        Assert.That(SComp<PhysicsComponent>(divider).CanCollide, Is.False);
                    });
                }
                finally
                {
                    await Key(EngineKeyFunctions.Walk, BoundKeyState.Up);
                }
            }

            await Server.WaitAssertion(() =>
            {
                var cabin = SComp<TransformComponent>(avatar).Coordinates;
                Assert.That(inventory.TryGetSlotEntity(avatar, "back", out var back), Is.True);
                backpack = back!.Value;
                var storage = containers.GetContainer(backpack, StorageComponent.ContainerId);
                // Empty existing supplies into the domain via native removal so the normal
                // bag has space; do not change its prototype, size or grid.
                foreach (var item in storage.ContainedEntities.ToArray())
                    Assert.That(containers.Remove(item, storage, destination: cabin), Is.True);
                Assert.That(hands.TryPickup(avatar, packed, animate: false), Is.True);
                Assert.That(SEntMan.System<SharedStorageSystem>().Insert(backpack, packed, out _, user: avatar, playSound: false), Is.True);
                Assert.That(storage.ContainedEntities, Does.Contain(packed));
                Assert.That(SComp<TransformComponent>(packed).ParentUid, Is.EqualTo(backpack));
                Assert.That(hands.TryPickup(avatar, held, animate: false), Is.True);
                Assert.That(hands.TryGetActiveItem(avatar, out var active), Is.True);
                Assert.That(active, Is.EqualTo(held));
                Assert.That(SComp<TransformComponent>(held).MapUid, Is.EqualTo(domainMap));
                Assert.That(SComp<TransformComponent>(packed).MapUid, Is.EqualTo(domainMap));

                if (!walk)
                {
                    // Original native custody fixture: real 5s disconnect action, not a mocked transfer.
                    Assert.That(quantum.TryRequestDisconnectAvatar(avatar, avatar, false), Is.True);
                }
            });

            if (walk)
            {
                await Key(EngineKeyFunctions.Walk, BoundKeyState.Down);
                try
                {
                    Assert.That((await Position()).X, Is.LessThan(8.5f));
                    await WalkAxis(9.5f, true);
                    Assert.That((await Position()).X, Is.GreaterThan(8.5f));
                    await Server.WaitAssertion(() => Assert.That(SEntMan.System<DoorSystem>().TryClose(divider, user: avatar), Is.True));
                    await Pair.RunTicksSync(Pair.SecondsToTicks(0.8f));
                    await Server.WaitAssertion(() =>
                    {
                        Assert.That(SComp<DoorComponent>(divider).State, Is.EqualTo(DoorState.Closed));
                        Assert.That(SComp<PhysicsComponent>(divider).CanCollide, Is.True);
                    });
                    await WalkAxis(11.5f, true);
                    await WalkAxis(21.5f, false);
                    // Real exit sensor starts the action; no explicit disconnect call.
                }
                finally
                {
                    await Key(EngineKeyFunctions.Walk, BoundKeyState.Up);
                }
            }
            var timing = Server.ResolveDependency<IGameTiming>();
            await Pair.RunTicksSync((int) Math.Ceiling(6 / timing.TickPeriod.TotalSeconds));
            await Server.WaitAssertion(() =>
            {
                var run = SComp<QuantumServerComponent>(server);
                Assert.That(ServerSession!.AttachedEntity, Is.EqualTo(body));
                Assert.That(SComp<TransformComponent>(body).MapUid, Is.EqualTo(stationMap));
                Assert.That(run.ActiveConnections, Does.Not.Contain(avatar));
                Assert.That(SEntMan.Deleted(avatar), Is.False, "Normal Lone Star preserves its domain avatar until teardown.");
                Assert.That(SEntMan.Deleted(held), Is.False);
                Assert.That(SEntMan.Deleted(packed), Is.False);
                Assert.That(SComp<TransformComponent>(held).MapUid, Is.EqualTo(domainMap));
                Assert.That(SComp<TransformComponent>(held).ParentUid, Is.Not.EqualTo(avatar), "Leaving drops the held rod in the domain.");
                Assert.That(SComp<TransformComponent>(packed).MapUid, Is.EqualTo(domainMap));
                Assert.That(SComp<TransformComponent>(packed).ParentUid, Is.EqualTo(backpack));
                Assert.That(containers.GetContainer(backpack, StorageComponent.ContainerId).ContainedEntities, Does.Contain(packed));
                Assert.That(LoanersOnMap(domainMap), Is.EquivalentTo(mapLoaners), "Neither held nor nested rod moved or duplicated.");
                Assert.That(LoanersOnMap(stationMap), Is.Empty, "No station loaner exists, even inside the returned body.");
                if (walk)
                {
                    Assert.That(SComp<EntityStorageComponent>(crate).Open, Is.False);
                    Assert.That(SComp<EntityStorageComponent>(crate).Contents.ContainedEntities,
                        Is.EquivalentTo(stock.Where(item => item != cap)));
                    Assert.That(SComp<TransformComponent>(cap).ParentUid, Is.EqualTo(grid));
                    foreach (var item in stock)
                    {
                        Assert.That(SEntMan.Deleted(item), Is.False);
                        Assert.That(SComp<TransformComponent>(item).MapUid, Is.EqualTo(domainMap));
                    }
                }
                Assert.That(quantum.StopDomain((server, run), immediate: true), Is.True);
            });
            await Pair.RunTicksSync(2);
            await Server.WaitAssertion(() =>
            {
                Assert.That(SEntMan.Deleted(domainMap), Is.True);
                Assert.That(mapLoaners.All(rod => SEntMan.Deleted(rod)), Is.True);
                if (walk)
                    Assert.That(stock.All(item => SEntMan.Deleted(item)), Is.True);
                Assert.That(LoanersOnMap(stationMap), Is.Empty);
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

        async Task Key(BoundKeyFunction key, BoundKeyState state)
        {
            await Client.WaitPost(() =>
            {
                var clientAvatar = CEntMan.GetEntity(netAvatar);
                var inputManager = Client.ResolveDependency<IInputManager>();
                var input = CEntMan.System<Robust.Client.GameObjects.InputSystem>();
                var message = new ClientFullInputCmdMessage(CGameTiming.CurTick, CGameTiming.TickFraction,
                    inputManager.NetworkBindMap.KeyFunctionID(key))
                {
                    State = state,
                    Coordinates = CEntMan.GetComponent<TransformComponent>(clientAvatar).Coordinates,
                    Uid = EntityUid.Invalid,
                };
                input.HandleInputCommand(Client.Session, key, message);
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

    private EntityUid[] LoanersOnMap(EntityUid map)
    {
        var result = new List<EntityUid>();
        var query = SEntMan.AllEntityQueryEnumerator<MetaDataComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var metadata, out var xform))
        {
            if (metadata.EntityPrototype?.ID == Loaner && xform.MapUid == map)
                result.Add(uid);
        }
        return result.ToArray();
    }
}
