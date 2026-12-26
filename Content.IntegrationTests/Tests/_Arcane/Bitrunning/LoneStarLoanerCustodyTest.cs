// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using System.Linq;
using System.Numerics;
using Content.Arcane.Common.Bitrunning.Components;
using Content.Arcane.Server.Bitrunning.Systems;
using Content.Arcane.Shared.Bitrunning.Components;
using Content.Goobstation.Shared.Fishing.Components;
using Content.IntegrationTests.Fixtures;
using Content.Server.Power.Components;
using Content.Shared.DeviceLinking;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Mind;
using Content.Shared.Storage;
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
    public async Task VoluntaryExitKeepsHeldAndPackedMapLoanersInDomainAndStopDeletesThem()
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
                var grid = run.DomainGridUid!.Value;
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

                // Move only the actor for fixture setup: these are the two existing loans
                // placed together in the cabin. Neither rod is spawned or repositioned.
                var cabin = new EntityCoordinates(grid, new Vector2(7.5f, 21.5f));
                var nearby = mapLoaners.Where(rod =>
                    SComp<TransformComponent>(rod).Coordinates.EntityId == grid &&
                    Vector2.DistanceSquared(SComp<TransformComponent>(rod).Coordinates.Position, cabin.Position) < 1).ToArray();
                Assert.That(nearby, Has.Length.EqualTo(2), "Two physical cabin rods must be present.");
                held = nearby[0];
                packed = nearby[1];
                transform.SetCoordinates(avatar, cabin);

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

                // Real 5s disconnect action, not direct DisconnectAvatar or a mocked transfer.
                Assert.That(quantum.TryRequestDisconnectAvatar(avatar, avatar, false), Is.True);
            });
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
                Assert.That(quantum.StopDomain((server, run), immediate: true), Is.True);
            });
            await Pair.RunTicksSync(2);
            await Server.WaitAssertion(() =>
            {
                Assert.That(SEntMan.Deleted(domainMap), Is.True);
                Assert.That(mapLoaners.All(rod => SEntMan.Deleted(rod)), Is.True);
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
