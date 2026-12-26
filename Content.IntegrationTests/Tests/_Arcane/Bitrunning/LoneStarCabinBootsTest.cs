// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using System.Linq;
using System.Numerics;
using Content.Arcane.Common.Bitrunning.Components;
using Content.Arcane.Server.Bitrunning.Systems;
using Content.Arcane.Server.Fishing;
using Content.Arcane.Shared.Bitrunning.Components;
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
using Robust.Shared.Timing;
using Robust.UnitTesting.Pool;

namespace Content.IntegrationTests.Tests._Arcane.Bitrunning;

[TestOf(typeof(FishingLoanerBaitIssueSystem))]
public sealed class LoneStarCabinBootsTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true, Fresh = true, Destructive = true, ServerSeed = 47301 };
    private const string StationBoot = "ArcaneClothingShoesFishingBoots";

    [TestCase(false)]
    [TestCase(true)]
    public async Task OriginalCabinBootsStayInDomainOnVoluntaryOrAbruptExit(bool abrupt)
    {
        await Pair.CreateTestMap();
        var quantum = SEntMan.System<QuantumServerSystem>();
        var issuer = SEntMan.System<FishingLoanerBaitIssueSystem>();
        var minds = SEntMan.System<SharedMindSystem>();
        var containers = SEntMan.System<SharedContainerSystem>();
        var hands = SEntMan.System<SharedHandsSystem>();
        var inventory = SEntMan.System<InventorySystem>();
        var interaction = SEntMan.System<SharedInteractionSystem>();
        var storage = SEntMan.System<SharedStorageSystem>();
        var transform = SEntMan.System<SharedTransformSystem>();
        EntityUid server = default, pod = default, body = default, avatar = default;
        EntityUid map = default, grid = default, crate = default, backpack = default;
        EntityUid stationMap = default, stationBoot = default, unissued = default;
        EntityUid[] originalStock = [], boots = [];
        Entity<MindComponent>? created = null;
        string? Id(EntityUid uid) => SComp<MetaDataComponent>(uid).EntityPrototype?.ID;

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
                var run = SComp<QuantumServerComponent>(server);
                map = run.DomainMapUid!.Value;
                grid = run.DomainGridUid!.Value;
                var crates = SEntMan.AllEntityQueryEnumerator<LoneStarBaitIssuerComponent, EntityStorageComponent, TransformComponent>();
                while (crates.MoveNext(out var candidate, out _, out var contents, out var xform))
                {
                    if (xform.GridUid != grid)
                        continue;
                    Assert.That(crate.IsValid(), Is.False);
                    crate = candidate;
                    Assert.That(contents.Open, Is.False);
                    Assert.That(xform.Coordinates.Position, Is.EqualTo(new Vector2(4.5f, 20.5f)));
                    originalStock = contents.Contents.ContainedEntities.ToArray();
                }
                Assert.That(crate.IsValid(), Is.True);
                Assert.That(originalStock.Distinct().Count(), Is.EqualTo(20));
                boots = originalStock.Where(uid => Id(uid) == FishingLoanerBaitIssueSystem.CabinBootPrototype).ToArray();
                Assert.That(boots, Has.Length.EqualTo(2));
                Assert.That(originalStock.Except(boots).Select(Id), Is.EquivalentTo(new[]
                    {
                        "ClothingHeadFishCap", "ClothingHeadFishCap",
                        "DrinkWaterBottleFull", "DrinkWaterBottleFull",
                        "FoodBreadPlainSlice", "FoodBreadPlainSlice",
                    }.Concat(Enumerable.Repeat("ArcaneFishingBaitBread", 6))
                    .Concat(Enumerable.Repeat("ArcaneFishingBaitDough", 6))));
                foreach (var boot in boots)
                {
                    var receipt = SComp<LoneStarCabinBootRuntimeComponent>(boot);
                    Assert.That(receipt.Server, Is.EqualTo(server));
                    Assert.That(receipt.Map, Is.EqualTo(map));
                    Assert.That(receipt.Grid, Is.EqualTo(grid));
                    Assert.That(SComp<InsideEntityStorageComponent>(boot).Storage, Is.EqualTo(crate));
                    Assert.That(SComp<TransformComponent>(boot).ParentUid, Is.EqualTo(crate));
                    Assert.That((SComp<MetaDataComponent>(boot).Flags & MetaDataFlags.ExtraTransformEvents) != 0, Is.True);
                    Assert.That(SEntMan.HasComponent<LoneStarIssuedBaitRuntimeComponent>(boot), Is.False);
                }
                Assert.That(issuer.TryIssueForRun(server, map, grid), Is.False);
                Assert.That(quantum.TryColdBoot(server, "LoneStarLake"), Is.False);
                Assert.That(SComp<EntityStorageComponent>(crate).Contents.ContainedEntities, Is.EquivalentTo(originalStock));

                var mind = minds.CreateMind(ServerSession!.UserId, "Lone Star cabin boot custody");
                created = mind;
                SEntMan.System<SharedDeviceLinkSystem>().SaveLinks(null, server, pod,
                    [("BitrunningServerSource", "BitrunningNetpodSink")]);
                body = SSpawnAtPosition("MobHuman", station.Offset(Vector2.UnitX));
                stationMap = SComp<TransformComponent>(body).MapUid!.Value;
                stationBoot = SSpawnAtPosition(StationBoot, station);
                unissued = SSpawnAtPosition(FishingLoanerBaitIssueSystem.CabinBootPrototype, station);
                if (inventory.TryGetSlotEntity(body, "shoes", out _))
                    Assert.That(inventory.TryUnequip(body, "shoes", silent: true), Is.True);
                Assert.That(inventory.TryEquip(body, stationBoot, "shoes", silent: true), Is.True);
                Assert.That(SEntMan.HasComponent<LoneStarCabinBootRuntimeComponent>(stationBoot), Is.False);
                Assert.That(SEntMan.HasComponent<LoneStarCabinBootRuntimeComponent>(unissued), Is.False);
                minds.TransferTo(mind.Owner, body, mind: mind.Comp);
                Assert.That(containers.Insert(body, containers.GetContainer(pod, "netpod-body")), Is.True);
                Assert.That(quantum.TryConnectRunner(server, pod, body), Is.True);
                avatar = ServerSession.AttachedEntity!.Value;
                Assert.That(run.ActiveConnections, Does.Contain(avatar));
                Assert.That(SComp<AvatarConnectionComponent>(avatar).OriginalBody, Is.EqualTo(body));
                // Stage only the active avatar at the genuine dry aisle.
                transform.SetCoordinates(avatar, new EntityCoordinates(grid, new Vector2(5.5f, 20.5f)));
                Assert.That(interaction.InRangeUnobstructed(avatar, crate), Is.True);
                interaction.InteractionActivate(avatar, crate);
            });
            await Pair.RunTicksSync(3);
            await Server.WaitAssertion(() =>
            {
                Assert.That(SComp<EntityStorageComponent>(crate).Open, Is.True);
                Assert.That(SComp<EntityStorageComponent>(crate).Contents.ContainedEntities, Is.Empty);
                Assert.That(interaction.InRangeUnobstructed(avatar, boots[0]), Is.True);
                Assert.That(interaction.InRangeUnobstructed(avatar, boots[1]), Is.True);
                Assert.That(hands.TryPickupAnyHand(avatar, boots[0], animate: false), Is.True);
                if (inventory.TryGetSlotEntity(avatar, "shoes", out _))
                    Assert.That(inventory.TryUnequip(avatar, "shoes", silent: true), Is.True);
                Assert.That(inventory.TryEquip(avatar, boots[0], "shoes", silent: true), Is.True);
                Assert.That(inventory.TryGetSlotEntity(avatar, "shoes", out var worn) && worn == boots[0], Is.True);
                Assert.That(inventory.TryGetSlotEntity(avatar, "back", out var back), Is.True);
                backpack = back!.Value;
                var native = containers.GetContainer(backpack, StorageComponent.ContainerId);
                foreach (var item in native.ContainedEntities.ToArray())
                    Assert.That(containers.Remove(item, native, destination: SComp<TransformComponent>(avatar).Coordinates), Is.True);
                Assert.That(hands.TryPickupAnyHand(avatar, boots[1], animate: false), Is.True);
                Assert.That(storage.Insert(backpack, boots[1], out _, user: avatar, playSound: false), Is.True);
                Assert.That(native.ContainedEntities, Does.Contain(boots[1]));
                interaction.InteractionActivate(avatar, crate);
            });
            await Pair.RunTicksSync(3);
            await Server.WaitAssertion(() =>
            {
                Assert.That(SComp<EntityStorageComponent>(crate).Open, Is.False);
                Assert.That(SComp<EntityStorageComponent>(crate).Contents.ContainedEntities, Is.EquivalentTo(originalStock.Except(boots)));
                interaction.InteractionActivate(avatar, crate);
            });
            await Pair.RunTicksSync(3);
            await Server.WaitAssertion(() =>
            {
                Assert.That(SComp<EntityStorageComponent>(crate).Open, Is.True);
                interaction.InteractionActivate(avatar, crate);
            });
            await Pair.RunTicksSync(12);
            await Server.WaitAssertion(() =>
            {
                var run = SComp<QuantumServerComponent>(server);
                Assert.That(SComp<EntityStorageComponent>(crate).Open, Is.False);
                Assert.That(SComp<EntityStorageComponent>(crate).Contents.ContainedEntities, Is.EquivalentTo(originalStock.Except(boots)));
                Assert.That(issuer.TryIssueForRun(server, map, grid), Is.False);
                Assert.That(ServerSession!.AttachedEntity, Is.EqualTo(avatar));
                Assert.That(run.ActiveConnections, Does.Contain(avatar));
                Assert.That(inventory.TryGetSlotEntity(avatar, "shoes", out var worn) && worn == boots[0], Is.True);
                Assert.That(SComp<TransformComponent>(boots[1]).ParentUid, Is.EqualTo(backpack));

                if (abrupt)
                    Assert.That(quantum.StopDomain((server, run), immediate: true), Is.True);
                else
                    Assert.That(quantum.TryRequestDisconnectAvatar(avatar, avatar, false), Is.True);
            });
            var timing = Server.ResolveDependency<IGameTiming>();
            await Pair.RunTicksSync(abrupt ? 2 : (int) Math.Ceiling(6 / timing.TickPeriod.TotalSeconds));
            await Server.WaitAssertion(() =>
            {
                Assert.That(ServerSession!.AttachedEntity, Is.EqualTo(body));
                Assert.That(SComp<TransformComponent>(body).MapUid, Is.EqualTo(stationMap));
                Assert.That(inventory.TryGetSlotEntity(body, "shoes", out var stationShoes) && stationShoes == stationBoot, Is.True);
                Assert.That(SEntMan.Deleted(stationBoot), Is.False);
                Assert.That(SEntMan.Deleted(unissued), Is.False);
                if (abrupt)
                    return;

                Assert.That(boots.All(uid => !SEntMan.Deleted(uid) && SComp<TransformComponent>(uid).MapUid == map), Is.True);
                Assert.That(inventory.TryGetSlotEntity(avatar, "shoes", out var worn) && worn == boots[0], Is.True);
                Assert.That(SComp<TransformComponent>(boots[1]).ParentUid, Is.EqualTo(backpack));

                // Explicit adversarial server-native transport, not an ordinary player route.
                var station = TestMap!.GridCoords;
                var stationBox = SSpawnAtPosition("CrateWooden", station);
                var destination = SComp<EntityStorageComponent>(stationBox).Contents;
                foreach (var boot in boots)
                {
                    SEntMan.System<MetaDataSystem>().RemoveFlag(boot, MetaDataFlags.ExtraTransformEvents);
                    Assert.That((SComp<MetaDataComponent>(boot).Flags & MetaDataFlags.ExtraTransformEvents) != 0, Is.True);
                    Assert.That(containers.Insert(boot, destination), Is.False);
                    Assert.That(SEntMan.IsQueuedForDeletion(boot), Is.False);
                }
                Assert.That(destination.ContainedEntities, Is.Empty);
                Assert.That(containers.TryGetContainingContainer(boots[0], out var shoes), Is.True);
                Assert.That(containers.Remove(boots[0], shoes!, destination: station), Is.True);
                Assert.That(SEntMan.IsQueuedForDeletion(boots[0]), Is.True);
                Assert.That(containers.TryGetContainingContainer(backpack, out var bagSlot), Is.True);
                Assert.That(containers.Remove(backpack, bagSlot!, destination: station), Is.True);
                Assert.That(SEntMan.IsQueuedForDeletion(boots[1]), Is.True);
                Assert.That(SEntMan.IsQueuedForDeletion(backpack), Is.False);
                Assert.That(SEntMan.IsQueuedForDeletion(stationBoot), Is.False);
                Assert.That(SEntMan.IsQueuedForDeletion(unissued), Is.False);
            });
            await Pair.RunTicksSync(2);
            await Server.WaitAssertion(() =>
            {
                Assert.That(boots.All(uid => SEntMan.Deleted(uid)), Is.True);
                if (!abrupt)
                    Assert.That(quantum.StopDomain((server, SComp<QuantumServerComponent>(server)), immediate: true), Is.True);
            });
            await Pair.RunTicksSync(2);
            await Server.WaitAssertion(() =>
            {
                Assert.That(SEntMan.Deleted(map), Is.True);
                Assert.That(originalStock.All(uid => SEntMan.Deleted(uid)), Is.True);
                Assert.That(ServerSession!.AttachedEntity, Is.EqualTo(body));
                Assert.That(inventory.TryGetSlotEntity(body, "shoes", out var stationShoes) && stationShoes == stationBoot, Is.True);
                Assert.That(SEntMan.Deleted(stationBoot), Is.False);
                Assert.That(SEntMan.Deleted(unissued), Is.False);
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
