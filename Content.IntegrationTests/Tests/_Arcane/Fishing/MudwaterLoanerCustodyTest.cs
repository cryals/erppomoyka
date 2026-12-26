// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using System.Linq;
using System.Numerics;
using Content.Arcane.Common.Bitrunning.Components;
using Content.Arcane.Server.Bitrunning.Systems;
using Content.Arcane.Server.Fishing;
using Content.Arcane.Shared.Bitrunning.Components;
using Content.Goobstation.Shared.Fishing.Components;
using Content.IntegrationTests.Fixtures;
using Content.Server.Power.Components;
using Content.Shared.DeviceLinking;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Mind;
using Content.Shared.Storage;
using Content.Shared.Storage.Components;
using Content.Shared.Storage.EntitySystems;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.UnitTesting.Pool;

namespace Content.IntegrationTests.Tests._Arcane.Fishing;

/// <summary>Private direct-domain custody, no production catalogue registration or paid personal admission.</summary>
[TestOf(typeof(MudwaterLoanerCustodySystem))]
public sealed class MudwaterLoanerCustodyTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true, Fresh = true, Destructive = true, ServerSeed = 47301 };

    // Same exact fixture registration as MudwaterLoanerCircularPilotTest.
    private const string PilotDomain = """
- type: bitrunningVirtualDomain
  id: MudwaterRiver
  name: bitrunning-domain-mudwater-river-name
  description: bitrunning-domain-mudwater-river-desc
  difficulty: Peaceful
  isFishing: true
  cost: 0
  hiddenUntilScanned: false
  mapPath: /Maps/_Arcane/Bitrun/fishing/mudwater-river.yml
  objectiveType: CatchFish
  objectiveTarget: 5
""";

    [Test]
    public Task StopDomainWhileActiveAvatarHoldsAndPacksOriginalsReturnsBodyAndDeletesBoth()
        => Exercise(nativeTransportProbe: false);

    [Test]
    public Task NativeCrossMapContainerAndForcedTransportProbeQuarantinesOnlyMarkedOriginals()
        => Exercise(nativeTransportProbe: true);

    private async Task Exercise(bool nativeTransportProbe)
    {
        await Pair.LoadPrototypes([PilotDomain]);
        await Pair.CreateTestMap();
        var quantum = SEntMan.System<QuantumServerSystem>();
        var minds = SEntMan.System<SharedMindSystem>();
        var containers = SEntMan.System<SharedContainerSystem>();
        var hands = SEntMan.System<SharedHandsSystem>();
        var inventory = SEntMan.System<InventorySystem>();
        var interaction = SEntMan.System<SharedInteractionSystem>();
        var storage = SEntMan.System<SharedStorageSystem>();
        var entityStorage = SEntMan.System<SharedEntityStorageSystem>();
        var transform = SEntMan.System<SharedTransformSystem>();
        EntityUid server = default, pod = default, body = default, avatar = default;
        EntityUid map = default, grid = default, stationMap = default;
        EntityUid held = default, packed = default, backpack = default;
        EntityUid stationOriginal = default, unissuedLookalike = default, stationCrate = default, controlBox = default;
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
                Assert.That(quantum.TryColdBoot(server, "MudwaterRiver"), Is.True);
                var run = SComp<QuantumServerComponent>(server);
                map = run.DomainMapUid!.Value;
                grid = run.DomainGridUid!.Value;

                // Only actual two original mapped rods, identified by original anchors.
                var originals = new List<EntityUid>();
                var rods = SEntMan.AllEntityQueryEnumerator<MudwaterLoanerRuntimeComponent, TransformComponent, MetaDataComponent>();
                while (rods.MoveNext(out var uid, out var issued, out var xform, out var meta))
                {
                    if (xform.GridUid != grid || meta.EntityPrototype?.ID != MudwaterLoanerRuntimeComponent.Prototype)
                        continue;
                    originals.Add(uid);
                    Assert.That(issued.Server, Is.EqualTo(server));
                    Assert.That(issued.Map, Is.EqualTo(map));
                    Assert.That(issued.Grid, Is.EqualTo(grid));
                    Assert.That((meta.Flags & MetaDataFlags.ExtraTransformEvents) != 0, Is.True);
                    Assert.That(SComp<FishingRodComponent>(uid).ExternalCycle, Is.True);
                    if (Vector2.DistanceSquared(xform.Coordinates.Position, new Vector2(3.6f, 25.55f)) < 0.000001f)
                        packed = uid;
                    if (Vector2.DistanceSquared(xform.Coordinates.Position, new Vector2(4.52f, 25.53f)) < 0.000001f)
                        held = uid;
                }
                mapLoaners = originals.ToArray();
                Assert.That(mapLoaners, Has.Length.EqualTo(2));
                Assert.That(packed.IsValid() && held.IsValid() && held != packed, Is.True);

                var mind = minds.CreateMind(ServerSession!.UserId, "Mudwater bounded custody");
                created = mind;
                SEntMan.System<SharedDeviceLinkSystem>().SaveLinks(null, server, pod,
                    [("BitrunningServerSource", "BitrunningNetpodSink")]);
                Assert.That(SComp<NetpodComponent>(pod).LinkedServer, Is.EqualTo(server));
                body = SSpawnAtPosition("MobHuman", station.Offset(Vector2.UnitX));
                stationMap = SComp<TransformComponent>(body).MapUid!.Value;
                minds.TransferTo(mind.Owner, body, mind: mind.Comp);
                Assert.That(containers.Insert(body, containers.GetContainer(pod, "netpod-body")), Is.True);
                Assert.That(quantum.TryConnectRunner(server, pod, body), Is.True);
                avatar = ServerSession.AttachedEntity!.Value;
                Assert.That(SComp<AvatarConnectionComponent>(avatar).OriginalBody, Is.EqualTo(body));
                Assert.That(run.ActiveConnections, Does.Contain(avatar));

                // Real dry rack aisle; stage the connected avatar, never reposition the rods.
                // Full keyboard traversal is separately covered by the native cottage route test.
                var aisle = new EntityCoordinates(grid, new Vector2(4.5f, 24.5f));
                transform.SetCoordinates(avatar, aisle);
                Assert.That(interaction.InRangeUnobstructed(avatar, packed), Is.True);
                Assert.That(interaction.InRangeUnobstructed(avatar, held), Is.True);
                Assert.That(inventory.TryGetSlotEntity(avatar, "back", out var back), Is.True);
                backpack = back!.Value;
                var contents = containers.GetContainer(backpack, StorageComponent.ContainerId);
                foreach (var item in contents.ContainedEntities.ToArray())
                    Assert.That(containers.Remove(item, contents, destination: aisle), Is.True);

                Assert.That(hands.TryPickupAnyHand(avatar, packed, animate: false), Is.True);
                Assert.That(storage.Insert(backpack, packed, out _, user: avatar, playSound: false), Is.True);
                Assert.That(contents.ContainedEntities, Does.Contain(packed));
                Assert.That(SComp<TransformComponent>(packed).ParentUid, Is.EqualTo(backpack));
                Assert.That(hands.TryPickupAnyHand(avatar, held, animate: false), Is.True);
                Assert.That(hands.IsHolding(avatar, held), Is.True);

                // Ordinary station original and an unissued same-prototype lookalike
                // are controls, not admitted rods; neither receives runtime custody.
                stationOriginal = SSpawnAtPosition("FishingRod", station);
                unissuedLookalike = SSpawnAtPosition(MudwaterLoanerRuntimeComponent.Prototype, station);
                Assert.That(SEntMan.HasComponent<MudwaterLoanerRuntimeComponent>(stationOriginal), Is.False);
                Assert.That(SEntMan.HasComponent<MudwaterLoanerRuntimeComponent>(unissuedLookalike), Is.False);
                Assert.That(SComp<TransformComponent>(stationOriginal).MapUid, Is.EqualTo(stationMap));
                Assert.That(SComp<TransformComponent>(unissuedLookalike).MapUid, Is.EqualTo(stationMap));
            });
            await Pair.RunTicksSync(12);

            if (nativeTransportProbe)
            {
                await Server.WaitAssertion(() =>
                {
                    // Adversarial fixture only: explicit server-native container boundary
                    // calls, NOT an assertion that ordinary players can teleport items.
                    var run = SComp<QuantumServerComponent>(server);
                    Assert.That(ServerSession!.AttachedEntity, Is.EqualTo(avatar));
                    Assert.That(run.ActiveConnections, Does.Contain(avatar));
                    Assert.That(hands.IsHolding(avatar, held), Is.True);
                    Assert.That(SComp<TransformComponent>(packed).ParentUid, Is.EqualTo(backpack));
                    foreach (var original in mapLoaners)
                    {
                        SEntMan.System<MetaDataSystem>().RemoveFlag(original, MetaDataFlags.ExtraTransformEvents);
                        Assert.That((SComp<MetaDataComponent>(original).Flags & MetaDataFlags.ExtraTransformEvents) != 0, Is.True);
                    }
                    var station = TestMap!.GridCoords;
                    var aisle = SComp<TransformComponent>(avatar).Coordinates;
                    stationCrate = SSpawnAtPosition("CrateWooden", station);
                    var destination = SComp<EntityStorageComponent>(stationCrate).Contents;
                    Assert.That(SComp<TransformComponent>(stationCrate).MapUid, Is.EqualTo(stationMap));
                    Assert.That(containers.Insert(held, destination), Is.False);
                    Assert.That(containers.Insert(packed, destination), Is.False);
                    Assert.That(destination.ContainedEntities, Is.Empty);
                    Assert.That(hands.IsHolding(avatar, held), Is.True);
                    Assert.That(SComp<TransformComponent>(packed).ParentUid, Is.EqualTo(backpack));
                    Assert.That(mapLoaners.All(uid => !SEntMan.IsQueuedForDeletion(uid)), Is.True);

                    // Native forced removal transports an actual worn container and its
                    // nested original across the map boundary. Queue only the original.
                    Assert.That(containers.TryGetContainingContainer(backpack, out var worn), Is.True);
                    Assert.That(containers.Remove(backpack, worn!, destination: station), Is.True);
                    Assert.That(SComp<TransformComponent>(backpack).MapUid, Is.EqualTo(stationMap));
                    Assert.That(SComp<TransformComponent>(packed).ParentUid, Is.EqualTo(backpack));
                    Assert.That(SEntMan.IsQueuedForDeletion(packed), Is.True);
                    Assert.That(SEntMan.IsQueuedForDeletion(backpack), Is.False);
                    Assert.That(SEntMan.IsQueuedForDeletion(held), Is.False);

                    // Independently transport exact held original by native hand-container removal.
                    Assert.That(containers.TryGetContainingContainer(held, out var hand), Is.True);
                    Assert.That(containers.Remove(held, hand!, destination: station), Is.True);
                    Assert.That(SEntMan.IsQueuedForDeletion(held), Is.True);

                    // Same native cross-map nested transport of an unrelated ordinary station
                    // original as an explicit control; not public personal-gear admission.
                    transform.SetCoordinates(stationOriginal, aisle);
                    controlBox = SSpawnAtPosition("CrateWooden", aisle);
                    var controlStorage = SComp<EntityStorageComponent>(controlBox);
                    Assert.That(entityStorage.CanInsert(stationOriginal, controlBox, controlStorage), Is.True);
                    Assert.That(entityStorage.Insert(stationOriginal, controlBox, controlStorage), Is.True);
                    transform.SetCoordinates(controlBox, station);
                    Assert.That(SComp<TransformComponent>(stationOriginal).MapUid, Is.EqualTo(stationMap));
                    Assert.That(SEntMan.IsQueuedForDeletion(stationOriginal), Is.False);
                    Assert.That(SEntMan.IsQueuedForDeletion(controlBox), Is.False);
                    Assert.That(SEntMan.IsQueuedForDeletion(unissuedLookalike), Is.False);
                });
                await Pair.RunTicksSync(2);
                await Server.WaitAssertion(() =>
                {
                    Assert.That(mapLoaners.All(uid => SEntMan.Deleted(uid)), Is.True);
                    Assert.That(SEntMan.Deleted(backpack), Is.False);
                    Assert.That(SEntMan.Deleted(stationOriginal), Is.False);
                    Assert.That(SEntMan.Deleted(unissuedLookalike), Is.False);
                    Assert.That(SEntMan.Deleted(controlBox), Is.False);
                });
            }

            await Server.WaitAssertion(() =>
            {
                var run = SComp<QuantumServerComponent>(server);
                Assert.That(ServerSession!.AttachedEntity, Is.EqualTo(avatar));
                Assert.That(run.ActiveConnections, Does.Contain(avatar));
                if (!nativeTransportProbe)
                {
                    // Actual forced termination while still live in domain holding both.
                    // Do not request voluntary departure or wait for a normal exit first.
                    Assert.That(hands.IsHolding(avatar, held), Is.True);
                    Assert.That(SComp<TransformComponent>(packed).ParentUid, Is.EqualTo(backpack));
                    Assert.That(mapLoaners.All(uid => SComp<TransformComponent>(uid).MapUid == map), Is.True);
                }
                Assert.That(quantum.StopDomain((server, run), immediate: true), Is.True);
            });
            await Pair.RunTicksSync(2);
            await Server.WaitAssertion(() =>
            {
                Assert.That(ServerSession!.AttachedEntity, Is.EqualTo(body));
                Assert.That(SComp<TransformComponent>(body).MapUid, Is.EqualTo(stationMap));
                Assert.That(SEntMan.Deleted(map), Is.True);
                Assert.That(mapLoaners.All(uid => SEntMan.Deleted(uid)), Is.True);
                Assert.That(SEntMan.Deleted(stationOriginal), Is.False);
                Assert.That(SEntMan.Deleted(unissuedLookalike), Is.False);
                Assert.That(SComp<TransformComponent>(stationOriginal).MapUid, Is.EqualTo(stationMap));
                Assert.That(SComp<TransformComponent>(unissuedLookalike).MapUid, Is.EqualTo(stationMap));
                // No replacement rod created on the station: only the explicit unissued control.
                var stationLoaners = new List<EntityUid>();
                var remaining = SEntMan.AllEntityQueryEnumerator<MetaDataComponent, TransformComponent>();
                while (remaining.MoveNext(out var uid, out var meta, out var xform))
                    if (meta.EntityPrototype?.ID == MudwaterLoanerRuntimeComponent.Prototype && xform.MapUid == stationMap)
                        stationLoaners.Add(uid);
                Assert.That(stationLoaners, Is.EquivalentTo(new[] { unissuedLookalike }));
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
            await Pair.RunUntilSynced();
        }
    }
}
