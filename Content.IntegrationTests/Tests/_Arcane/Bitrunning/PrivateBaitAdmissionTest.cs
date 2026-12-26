#nullable enable
using System.Linq;
using System.Numerics;
using Content.Arcane.Common.Bitrunning.Components;
using Content.Arcane.Server.Bitrunning.Systems;
using Content.Arcane.Server.Fishing;
using Content.Arcane.Shared.Fishing;
using Content.Goobstation.Shared.Fishing.Events;
using Content.Shared.Hands.EntitySystems;
using Robust.Shared.Map.Components;
using Robust.Shared.Timing;
using Content.Arcane.Shared.Bitrunning.Components;
using Content.IntegrationTests.Fixtures;
using Content.Server.Power.Components;
using Content.Shared.DeviceLinking;
using Content.Shared.Inventory;
using Content.Shared.Inventory.Events;
using Content.Shared.Mind;
using Content.Shared.Storage;
using Content.Shared.Storage.EntitySystems;
using Robust.Shared.Containers;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._Arcane.Bitrunning;

[TestOf(typeof(PrivateBaitAdmissionSystem))]
public sealed partial class PrivateBaitAdmissionTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true };

    [Test]
    public async Task ReservesOnlyExactPhysicallyWornStationOriginalsWithoutMovingThem()
    {
        await WithNativeStationSource(source =>
        {
            var service = SEntMan.System<PrivateBaitAdmissionSystem>();
            var session = ServerSession!;
            var bread = PutBait(source, "ArcaneFishingBaitBread");
            var dough = PutBait(source, "ArcaneFishingBaitDough");

            Assert.That(service.TryReserveStationBait(source.Server, source.Pod, source.Body, out _), Is.False);
            Assert.That(service.TrySeedFixturePermit(source.Server, session.UserId), Is.True);
            Assert.That(service.TrySeedFixtureStationOrigin(source.Server, session.UserId, bread), Is.True);
            Assert.That(service.TrySeedFixtureStationOrigin(source.Server, session.UserId, bread), Is.False);
            Assert.That(service.TrySeedFixtureStationOrigin(source.Server, session.UserId, dough), Is.True);
            Assert.That(service.TryReserveStationBait(source.Server, source.Pod, source.Body, out var ticket), Is.True);
            Assert.That(service.TryReserveStationBait(source.Server, source.Pod, source.Body, out _), Is.False);
            Assert.That(service.TryReadStationBait(source.Server, source.Pod, source.Body,
                ticket with { Operation = Guid.NewGuid() }, out _), Is.False);
            var unconnected = SSpawnAtPosition("MobHuman", source.Station);
            Assert.That(service.TryReadStationBait(source.Server, source.Pod, unconnected, ticket, out _), Is.False);
            Assert.That(service.TryReadStationBait(source.Server, source.Pod, source.Body, ticket, out var view), Is.True);
            Assert.That(view.Owner, Is.EqualTo(session.UserId));
            Assert.That(view.Pouch, Is.EqualTo(source.Pouch));
            Assert.That(view.Originals, Is.EquivalentTo(new[] { bread, dough }));
            Assert.That(Contents(source).ContainedEntities, Is.EquivalentTo(new[] { bread, dough }));
            Assert.That(SComp<TransformComponent>(bread).MapUid, Is.EqualTo(SComp<TransformComponent>(source.Body).MapUid));
            Assert.That(service.CancelStationBait(source.Server, source.Pod, source.Body, ticket), Is.True);
            Assert.That(service.TryReadStationBait(source.Server, source.Pod, source.Body, ticket, out _), Is.False);
            Assert.That(Contents(source).ContainedEntities, Is.EquivalentTo(new[] { bread, dough }));
        });
    }

    [Test]
    public async Task NativeRemoveAndReplaceOfSamePortionInvalidatesTheReservation()
    {
        await WithNativeStationSource(source =>
        {
            var system = SEntMan.System<PrivateBaitAdmissionSystem>();
            var owner = ServerSession!.UserId;
            var bread = PutBait(source, "ArcaneFishingBaitBread");

            Assert.That(system.TrySeedFixturePermit(source.Server, owner), Is.True);
            Assert.That(system.TrySeedFixtureStationOrigin(source.Server, owner, bread), Is.True);
            Assert.That(system.TryReserveStationBait(source.Server, source.Pod, source.Body, out var before), Is.True);

            var containers = SEntMan.System<SharedContainerSystem>();
            Assert.That(containers.Remove(bread, Contents(source), destination: source.Station), Is.True);
            Assert.That(SEntMan.System<SharedStorageSystem>().Insert(source.Pouch, bread, out _, playSound: false), Is.True);
            Assert.That(Contents(source).ContainedEntities.Single(), Is.EqualTo(bread));
            Assert.That(system.TryReadStationBait(source.Server, source.Pod, source.Body, before, out _), Is.False,
                "Same UID in the same slot again is not the previously observed pouch generation.");
            Assert.That(system.CancelStationBait(source.Server, source.Pod, source.Body, before), Is.True);
            Assert.That(system.TryReserveStationBait(source.Server, source.Pod, source.Body, out var after), Is.True);
            Assert.That(after, Is.Not.EqualTo(before));
            Assert.That(system.TryReadStationBait(source.Server, source.Pod, source.Body, after, out var observed), Is.True);
            Assert.That(observed.Originals.Single(), Is.EqualTo(bread));
        });
    }

    [Test]
    public async Task IdenticalDomainPortionCannotBecomeAStationOriginalByNestingOrChangingMaps()
    {
        await WithNativeStationSource(source =>
        {
            var system = SEntMan.System<PrivateBaitAdmissionSystem>();
            var owner = ServerSession!.UserId;
            var bread = PutBait(source, "ArcaneFishingBaitBread");
            var domainBread = SSpawnAtPosition("ArcaneFishingBaitBread",
                SComp<QuantumServerComponent>(source.Server).SpawnCoordinates!.Value);
            Assert.That(system.TrySeedFixturePermit(source.Server, owner), Is.True);
            Assert.That(system.TrySeedFixtureStationOrigin(source.Server, owner, bread), Is.True);
            Assert.That(system.TrySeedFixtureStationOrigin(source.Server, owner, domainBread), Is.False);

            // A privileged fixture move simulates a foreign identity at the station. No product
            // transport path is exercised or authorized by this test.
            SEntMan.System<SharedTransformSystem>().SetCoordinates(domainBread, source.Station);
            var storage = SEntMan.System<SharedStorageSystem>();
            Assert.That(storage.Insert(source.Pouch, domainBread, out _, playSound: false), Is.True);
            Assert.That(system.TryReserveStationBait(source.Server, source.Pod, source.Body, out _), Is.False);
            var containers = SEntMan.System<SharedContainerSystem>();
            Assert.That(containers.Remove(domainBread, Contents(source), destination: source.Station), Is.True);

            var inner = SSpawnAtPosition("Matchbox", source.Station);
            Assert.That(storage.Insert(source.Pouch, inner, out _, playSound: false), Is.True);
            SEntMan.System<SharedTransformSystem>().SetCoordinates(domainBread, new EntityCoordinates(inner, Vector2.Zero));
            Assert.That(SComp<TransformComponent>(domainBread).ParentUid, Is.EqualTo(inner));
            Assert.That(system.TryReserveStationBait(source.Server, source.Pod, source.Body, out _), Is.False);
            Assert.That(Contents(source).ContainedEntities, Is.EquivalentTo(new[] { bread, inner }));
            Assert.That(SEntMan.IsQueuedForDeletion(domainBread), Is.False);
        });
    }

    [Test]
    public async Task PackedNativeMoveReturnsTheExactPersonalPouchWithoutALinkedCallback()
    {
        await WithNativeStationSource(source =>
        {
            var service = SEntMan.System<PrivateBaitAdmissionSystem>();
            var (ticket, bread) = SeedPackedSource(source);
            var avatar = ConnectNative(source);
            var inventory = SEntMan.System<InventorySystem>();
            Assert.That(inventory.TryGetSlotEntity(source.Body, "belt", out var before), Is.True);
            Assert.That(before, Is.EqualTo(source.Pouch));

            var originalMap = SComp<TransformComponent>(source.Body).MapUid;
            var avatarMap = SComp<TransformComponent>(avatar).MapUid;
            Assert.That(avatarMap, Is.Not.EqualTo(originalMap));
            Assert.That(service.TryMoveIntactFixturePouch(source.Server, avatar, ticket, false), Is.EqualTo(PrivateBaitPackedMove.Moved));
            Assert.That(inventory.TryGetSlotEntity(source.Body, "belt", out _), Is.False);
            Assert.That(inventory.TryGetSlotEntity(avatar, "belt", out var worn), Is.True);
            Assert.That(worn, Is.EqualTo(source.Pouch));
            Assert.That(Contents(source).ContainedEntities.Single(), Is.EqualTo(bread));
            Assert.That(SComp<TransformComponent>(bread).MapUid, Is.EqualTo(avatarMap));
            Assert.That(service.TryMoveIntactFixturePouch(source.Server, avatar, ticket, false), Is.EqualTo(PrivateBaitPackedMove.Blocked));

            var domain = SComp<QuantumServerComponent>(source.Server).SpawnCoordinates!.Value;
            var domainBait = SSpawnAtPosition("ArcaneFishingBaitBread", domain);
            Assert.That(SEntMan.System<SharedStorageSystem>().Insert(source.Pouch, domainBait, out _, playSound: false), Is.True);
            Assert.That(service.TryMoveIntactFixturePouch(source.Server, avatar, ticket, true), Is.EqualTo(PrivateBaitPackedMove.Blocked));
            Assert.That(SComp<TransformComponent>(domainBait).MapUid, Is.EqualTo(avatarMap));
            Assert.That(SEntMan.System<SharedContainerSystem>().Remove(domainBait, Contents(source), destination: domain), Is.True);
            Assert.That(service.TryMoveIntactFixturePouch(source.Server, avatar, ticket, true), Is.EqualTo(PrivateBaitPackedMove.Moved));
            Assert.That(service.TryMoveIntactFixturePouch(source.Server, avatar, ticket, true), Is.EqualTo(PrivateBaitPackedMove.Blocked));
            Assert.That(inventory.TryGetSlotEntity(source.Body, "belt", out var after), Is.True);
            Assert.That(after, Is.EqualTo(source.Pouch));
            Assert.That(Contents(source).ContainedEntities.Single(), Is.EqualTo(bread));
            Assert.That(SComp<TransformComponent>(bread).MapUid, Is.EqualTo(originalMap));
            Assert.That(SComp<TransformComponent>(domainBait).MapUid, Is.EqualTo(avatarMap));
            SEntMan.System<QuantumServerSystem>().DisconnectAvatar(avatar, false);
            Assert.That(ServerSession!.AttachedEntity, Is.EqualTo(source.Body));
            Assert.That(Contents(source).ContainedEntities.Single(), Is.EqualTo(bread));
        });
    }

    [Test]
    public async Task NativeSourceRemovalCallbackCannotOverwriteTheReservedBeltSlot()
    {
        await WithNativeStationSource(source =>
        {
            var service = SEntMan.System<PrivateBaitAdmissionSystem>();
            var (ticket, bread) = SeedPackedSource(source);
            var avatar = ConnectNative(source);
            var destination = SComp<QuantumServerComponent>(source.Server).SpawnCoordinates!.Value;
            var inventory = SEntMan.System<InventorySystem>();
            Assert.That(inventory.TryGetSlotContainer(avatar, "belt", out var target, out _), Is.True);
            var rivalPouch = SSpawnAtPosition("ClothingBeltStorageWaistbag", destination);
            var occupied = SSpawnAtPosition("ClothingBeltStorageWaistbag", destination);
            Assert.That(inventory.TryEquip(avatar, occupied, "belt", silent: true), Is.True);
            Assert.That(service.TryMoveIntactFixturePouch(source.Server, avatar, ticket, false), Is.EqualTo(PrivateBaitPackedMove.Blocked));
            Assert.That(target!.ContainedEntity, Is.EqualTo(occupied));
            Assert.That(inventory.TryUnequip(avatar, "belt", silent: true), Is.True);

            var probe = SEntMan.AddComponent<PrivateBaitSourceRemovalProbeComponent>(source.Body);
            probe.Expected = source.Pouch;
            probe.Destination = target;
            probe.RivalPouch = rivalPouch;
            Assert.That(service.TryMoveIntactFixturePouch(source.Server, avatar, ticket, false), Is.EqualTo(PrivateBaitPackedMove.Moved));
            Assert.That(probe.Fired, Is.True, "Actual removal must attempt a synchronous rival insertion.");
            Assert.That(probe.RivalInserted, Is.False);
            Assert.That(target.ContainedEntity, Is.EqualTo(source.Pouch));
            Assert.That(Contents(source).ContainedEntities.Single(), Is.EqualTo(bread));
            Assert.That(SEntMan.IsQueuedForDeletion(rivalPouch), Is.False);
            Assert.That(service.TryMoveIntactFixturePouch(source.Server, avatar, ticket, true), Is.EqualTo(PrivateBaitPackedMove.Moved));
        });
    }

    [Test]
    public async Task NativeLateAvatarStateChangeRollsPristinePouchBackToItsOriginalBelt()
    {
        await WithNativeStationSource(source =>
        {
            var service = SEntMan.System<PrivateBaitAdmissionSystem>();
            var (ticket, bread) = SeedPackedSource(source);
            var avatar = ConnectNative(source);
            var probe = SEntMan.AddComponent<PrivateBaitLateEquipProbeComponent>(source.Pouch);
            probe.Avatar = avatar;
            Assert.That(service.TryMoveIntactFixturePouch(source.Server, avatar, ticket, false), Is.EqualTo(PrivateBaitPackedMove.RolledBack));
            Assert.That(probe.Fired, Is.True);
            var inventory = SEntMan.System<InventorySystem>();
            Assert.That(inventory.TryGetSlotEntity(source.Body, "belt", out var worn), Is.True);
            Assert.That(worn, Is.EqualTo(source.Pouch));
            Assert.That(inventory.TryGetSlotEntity(avatar, "belt", out _), Is.False);
            Assert.That(Contents(source).ContainedEntities.Single(), Is.EqualTo(bread));
            Assert.That(SEntMan.IsQueuedForDeletion(bread), Is.False);
            SComp<AvatarConnectionComponent>(avatar).Disconnecting = false;
            Assert.That(service.TryMoveIntactFixturePouch(source.Server, avatar, ticket, false), Is.EqualTo(PrivateBaitPackedMove.Blocked));
        });
    }

    private (PrivateBaitObservationTicket Ticket, EntityUid Bread) SeedPackedSource(Source source)
    {
        var service = SEntMan.System<PrivateBaitAdmissionSystem>();
        var owner = ServerSession!.UserId;
        var bread = PutBait(source, "ArcaneFishingBaitBread");
        Assert.That(service.TrySeedFixturePermit(source.Server, owner), Is.True);
        Assert.That(service.TrySeedFixtureStationOrigin(source.Server, owner, bread), Is.True);
        Assert.That(service.TryReserveStationBait(source.Server, source.Pod, source.Body, out var ticket), Is.True);
        return (ticket, bread);
    }

    private EntityUid ConnectNative(Source source)
    {
        Assert.That(SEntMan.System<QuantumServerSystem>().TryConnectRunner(source.Server, source.Pod, source.Body), Is.True);
        var avatar = ServerSession!.AttachedEntity!.Value;
        Assert.That(avatar, Is.Not.EqualTo(source.Body));
        Assert.That(SComp<AvatarConnectionComponent>(avatar).OriginalBody, Is.EqualTo(source.Body));
        Assert.That(SComp<QuantumServerComponent>(source.Server).ActiveConnections, Does.Contain(avatar));
        return avatar;
    }

    private EntityUid PutBait(Source source, string prototype)
    {
        var bait = SSpawnAtPosition(prototype, source.Station);
        Assert.That(SEntMan.System<SharedStorageSystem>().Insert(source.Pouch, bait, out _, playSound: false), Is.True);
        return bait;
    }

    private BaseContainer Contents(Source source)
        => SEntMan.System<SharedContainerSystem>().GetContainer(source.Pouch, StorageComponent.ContainerId);

    private Task WithNativeStationSource(Action<Source> check)
        => WithNativeStationSourceAsync(source => Server.WaitAssertion(() => check(source)));

    private async Task WithNativeStationSourceAsync(Func<Source, Task> check)
    {
        await Pair.CreateTestMap();
        var quantum = SEntMan.System<QuantumServerSystem>();
        var minds = SEntMan.System<SharedMindSystem>();
        EntityUid server = default;
        EntityUid pod = default;
        Entity<MindComponent>? created = null;
        Source source = default;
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
                var mind = minds.CreateMind(ServerSession!.UserId, "Private bait custody fixture");
                created = mind;
                SEntMan.System<SharedDeviceLinkSystem>().SaveLinks(null, server, pod,
                    [("BitrunningServerSource", "BitrunningNetpodSink")]);
                Assert.That(SComp<NetpodComponent>(pod).LinkedServer, Is.EqualTo(server));
                var body = SSpawnAtPosition("MobHuman", station.Offset(Vector2.UnitX));
                minds.TransferTo(mind.Owner, body, mind: mind.Comp);
                Assert.That(ServerSession.AttachedEntity, Is.EqualTo(body));
                var pouch = SSpawnAtPosition("ClothingBeltStorageWaistbag", station);
                SEntMan.AddComponent<PrivateBaitAdmissionPouchComponent>(pouch);
                Assert.That(SEntMan.System<InventorySystem>().TryEquip(body, pouch, "belt", silent: true), Is.True);
                var containers = SEntMan.System<SharedContainerSystem>();
                Assert.That(containers.Insert(body, containers.GetContainer(pod, "netpod-body")), Is.True);
                Assert.That(SComp<NetpodComponent>(pod).Occupant, Is.EqualTo(body));
                Assert.That(SComp<TransformComponent>(body).ParentUid, Is.EqualTo(pod));
                source = new Source(server, pod, body, pouch, station);
            });
            await check(source);
        }
        finally
        {
            await Server.WaitAssertion(() =>
            {
                if (SEntMan.TryGetComponent<QuantumServerComponent>(server, out var world) && world.DomainMapUid != null)
                    quantum.StopDomain((server, world), immediate: true);
                if (created is { } mind)
                    minds.WipeMind(mind.Owner, mind.Comp);
                if (pod.IsValid() && !SEntMan.Deleted(pod))
                    SEntMan.DeleteEntity(pod);
            });
        }
    }

    [Test]
    public async Task RealNibbleDebitsOwnPortionAndVoluntaryExitReturnsOnlyTheRemainingUid()
    {
        await WithNativeStationSourceAsync(async source =>
        {
            var service = SEntMan.System<PrivateBaitAdmissionSystem>();
            var quantum = SEntMan.System<QuantumServerSystem>();
            var cycle = SEntMan.System<FloatCycleSystem>();
            var hands = SEntMan.System<SharedHandsSystem>();
            var inventory = SEntMan.System<InventorySystem>();
            var containers = SEntMan.System<SharedContainerSystem>();
            EntityUid spent = default, reserve = default, avatar = default, rod = default, cabinBait = default;
            ContainerSlot baitSlot = null!;

            await Server.WaitAssertion(() =>
            {
                var owner = ServerSession!.UserId;
                spent = PutBait(source, "ArcaneFishingBaitBread");
                reserve = PutBait(source, "ArcaneFishingBaitBread");
                Assert.That(service.TrySeedFixturePermit(source.Server, owner), Is.True);
                Assert.That(service.TrySeedFixtureStationOrigin(source.Server, owner, spent), Is.True);
                Assert.That(service.TrySeedFixtureStationOrigin(source.Server, owner, reserve), Is.True);
                Assert.That(service.TryReserveStationBait(source.Server, source.Pod, source.Body, out var ticket), Is.True);
                avatar = ConnectNative(source);
                Assert.That(service.TryMoveIntactFixturePouch(source.Server, avatar, ticket, false), Is.EqualTo(PrivateBaitPackedMove.Moved));

                var grid = SComp<QuantumServerComponent>(source.Server).DomainGridUid!.Value;
                var origin = new EntityCoordinates(grid, new Vector2(10.5f, 13.5f));
                var target = new EntityCoordinates(grid, new Vector2(8.5f, 11.5f));
                var profile = SEntMan.System<SharedFishingWaterSystem>();
                var mapGrid = SComp<MapGridComponent>(grid);
                Assert.That(profile.TryGetWater((grid, mapGrid), new Vector2i(8, 11), out var water, out _), Is.True);
                Assert.That(SComp<MetaDataComponent>(water).EntityPrototype?.ID, Is.EqualTo("ArcaneLoneStarCoveFishingWater"));
                SEntMan.DeleteEntity(water);
                SSpawnAtPosition("ArcaneDevFloatCoveWater", target); // The real Cove table and timer, opt-in on this one fixture tile.
                SEntMan.System<SharedTransformSystem>().SetCoordinates(avatar, origin);
                cabinBait = SSpawnAtPosition("ArcaneFishingBaitBread", origin);
                var storage = SEntMan.System<SharedStorageSystem>();
                Assert.That(containers.Remove(reserve, Contents(source), destination: origin), Is.True);
                Assert.That(hands.TryPickupAnyHand(avatar, reserve, animate: false), Is.True);
                Assert.That(storage.Insert(source.Pouch, reserve, out _, user: avatar, playSound: false), Is.True);
                Assert.That(Contents(source).ContainedEntities, Is.EquivalentTo(new[] { spent, reserve }));
                Assert.That(storage.Insert(source.Pouch, cabinBait, out _, playSound: false), Is.True);
                Assert.That(service.TryMoveIntactFixturePouch(source.Server, avatar, ticket, returning: true),
                    Is.EqualTo(PrivateBaitPackedMove.Blocked));
                Assert.That(inventory.TryGetSlotEntity(source.Body, "belt", out _), Is.False);
                Assert.That(containers.Remove(cabinBait, Contents(source), destination: origin), Is.True);
                rod = SSpawnAtPosition("ArcaneFishingRig", origin);
                Assert.That(hands.TryPickup(avatar, rod, animate: false), Is.True);
                Assert.That(hands.TryGetActiveItem(avatar, out var active), Is.True);
                Assert.That(active, Is.EqualTo(rod));
                SEntMan.EnsureComponent<FishingBaitSlotComponent>(rod);
                baitSlot = containers.EnsureContainer<ContainerSlot>(rod, "fishing-bait");
                foreach (var id in new[] { "body", "reel", "line", "terminal", "float", "accessory", "bait" })
                {
                    Assert.That(containers.TryGetContainer(rod, $"fishing-{id}", out var slot), Is.True, id);
                    Assert.That(slot, Is.TypeOf<ContainerSlot>(), id);
                }

                Install(FishingRigSlot.Body, "ArcaneFishingBodyWood");
                Install(FishingRigSlot.Reel, "ArcaneFishingTackleReelOpenSpin");
                Install(FishingRigSlot.Line, "ArcaneFishingTackleLineMono");
                Install(FishingRigSlot.Terminal, "ArcaneFishingTackleHookBarbed");
                Install(FishingRigSlot.Float, "ArcaneFishingTackleFloatPear");
                Assert.That(Contents(source).ContainedEntities, Is.EquivalentTo(new[] { spent, reserve }));
                Assert.That(containers.Insert(spent, baitSlot), Is.True);
                Assert.That(baitSlot.ContainedEntity, Is.EqualTo(spent));
                Assert.That(Contents(source).ContainedEntities.Single(), Is.EqualTo(reserve));
                SEntMan.EventBus.RaiseLocalEvent(rod, new ThrowFishingLureActionEvent { Performer = avatar, Target = target });
                Assert.That(cycle.GetState(avatar)?.Phase, Is.EqualTo(FloatPhase.Cast));

                void Install(FishingRigSlot slot, string proto)
                {
                    var item = SSpawnAtPosition(proto, origin);
                    Assert.That(hands.TryPickupAnyHand(avatar, item, animate: false), Is.True, proto);
                    var rigs = SEntMan.System<FishingRigSystem>();
                    Assert.That(rigs.TryInstall(avatar, rod, slot, item, null), Is.True, $"{slot}: rod={rod}, part={item}");
                    Assert.That(rigs.GetInstalledPart(rod, slot), Is.EqualTo(item), proto);
                }
            });

            var timing = Server.ResolveDependency<IGameTiming>();
            var maxTicks = (int) Math.Ceiling(40 / timing.TickPeriod.TotalSeconds);
            var paid = false;
            for (var tick = 0; tick < maxTicks && !paid; tick += 4)
            {
                await Pair.RunTicksSync(4);
                await Server.WaitAssertion(() =>
                {
                    var state = cycle.GetState(avatar);
                    Assert.That(state, Is.Not.Null, "The cast retired before the real nibble.");
                    paid = state!.Value.Phase == FloatPhase.Nibble;
                    Assert.That(SEntMan.Deleted(spent), Is.EqualTo(paid));
                    Assert.That(SEntMan.Deleted(reserve), Is.False);
                });
            }
            Assert.That(paid, Is.True, "The fixture must reach the real Cove bite, not simulate deletion.");
            await Server.WaitAssertion(() =>
            {
                Assert.That(baitSlot.ContainedEntity, Is.Null);
                SEntMan.EventBus.RaiseLocalEvent(rod, new PullFishingLureActionEvent { Performer = avatar });
                Assert.That(quantum.TryRequestDisconnectAvatar(avatar, avatar, false), Is.True);
            });
            var exitTicks = (int) Math.Ceiling(6 / timing.TickPeriod.TotalSeconds);
            await Pair.RunTicksSync(exitTicks);
            await Server.WaitAssertion(() =>
            {
                Assert.That(ServerSession!.AttachedEntity, Is.EqualTo(source.Body));
                Assert.That(inventory.TryGetSlotEntity(source.Body, "belt", out var returned), Is.True);
                Assert.That(returned, Is.EqualTo(source.Pouch));
                Assert.That(Contents(source).ContainedEntities, Is.EquivalentTo(new[] { reserve }));
                Assert.That(SComp<TransformComponent>(reserve).MapUid, Is.EqualTo(SComp<TransformComponent>(source.Body).MapUid));
                Assert.That(SComp<TransformComponent>(cabinBait).MapUid, Is.EqualTo(SComp<QuantumServerComponent>(source.Server).DomainMapUid));
                Assert.That(SEntMan.Deleted(spent), Is.True);
            });
        });
    }

    private readonly record struct Source(EntityUid Server, EntityUid Pod, EntityUid Body, EntityUid Pouch,
        EntityCoordinates Station);
}

[RegisterComponent]
public sealed partial class PrivateBaitSourceRemovalProbeComponent : Component
{
    public EntityUid Expected;
    public EntityUid RivalPouch;
    public ContainerSlot? Destination;
    public bool Fired;
    public bool RivalInserted;
}

[RegisterComponent]
public sealed partial class PrivateBaitLateEquipProbeComponent : Component
{
    public EntityUid Avatar;
    public bool Fired;
}

public sealed partial class PrivateBaitPackedNativeProbeSystem : EntitySystem
{
    [Dependency] private SharedContainerSystem _containers = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<PrivateBaitSourceRemovalProbeComponent, EntRemovedFromContainerMessage>(OnRemoved);
        SubscribeLocalEvent<PrivateBaitLateEquipProbeComponent, GotEquippedEvent>(OnEquipped);
    }

    private void OnRemoved(Entity<PrivateBaitSourceRemovalProbeComponent> ent, ref EntRemovedFromContainerMessage args)
    {
        if (ent.Comp.Fired || args.Entity != ent.Comp.Expected || ent.Comp.Destination is not { } target)
            return;

        ent.Comp.Fired = true;
        ent.Comp.RivalInserted = _containers.Insert(ent.Comp.RivalPouch, target);
    }

    private void OnEquipped(Entity<PrivateBaitLateEquipProbeComponent> ent, ref GotEquippedEvent args)
    {
        if (ent.Comp.Fired || args.EquipTarget != ent.Comp.Avatar)
            return;

        ent.Comp.Fired = true;
        Comp<AvatarConnectionComponent>(ent.Comp.Avatar).Disconnecting = true;
    }
}
