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
using Content.Shared.Inventory;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Hands;
using Content.Shared.Mind;
using Content.Shared.Storage;
using Content.Shared.Storage.Components;
using Content.Shared.Storage.EntitySystems;
using Content.Shared.Verbs;
using Robust.Shared.Audio.Components;
using Robust.Shared.Spawners;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Timing;
using Robust.UnitTesting.Pool;

namespace Content.IntegrationTests.Tests._Arcane.Bitrunning;

[TestOf(typeof(FishingLoanerBaitIssueSystem))]
public sealed class LoneStarFittedBaitTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true };

    [TestCase(0, TestName = "FittedStockNormalExitAndNestedExport")]
    [TestCase(1, TestName = "FittedStockPickupCallbackRivalAndEmergency")]
    [TestCase(2, TestName = "FittedStockAccessCallbackEmergency")]
    [TestCase(3, TestName = "FittedStockRemovalBoundaryEmergency")]
    public async Task RealIssuedStockLoadsAndUnloadsSameUidAndNeverReturnsToStation(int mode)
    {
        await Pair.CreateTestMap();
        var quantum = SEntMan.System<QuantumServerSystem>();
        var issuer = SEntMan.System<FishingLoanerBaitIssueSystem>();
        var baitSlots = SEntMan.System<FishingBaitSlotSystem>();
        var minds = SEntMan.System<SharedMindSystem>();
        var containers = SEntMan.System<SharedContainerSystem>();
        var hands = SEntMan.System<SharedHandsSystem>();
        var inventory = SEntMan.System<InventorySystem>();
        var interaction = SEntMan.System<SharedInteractionSystem>();
        var storage = SEntMan.System<SharedEntityStorageSystem>();
        var transform = SEntMan.System<SharedTransformSystem>();
        var verbs = SEntMan.System<SharedVerbSystem>();
        EntityUid server = default, pod = default, body = default, avatar = default;
        EntityUid map = default, grid = default, crate = default, rig = default;
        EntityUid bag = default, packed = default, mounted = default, stationOriginal = default;
        EntityUid stationGear = default, domainBox = default, detachedBox = default;
        EntityUid[] fittedSet = [];
        EntityUid[] stock = [];
        EntityUid[] allCrateContents = [];
        Entity<MindComponent>? created = null;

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
                    allCrateContents = contents.Contents.ContainedEntities.ToArray();
                }
                Assert.That(crate.IsValid(), Is.True);
                Assert.That(allCrateContents.Distinct().Count(), Is.EqualTo(20));
                stock = allCrateContents.Where(x => SEntMan.HasComponent<LoneStarIssuedBaitRuntimeComponent>(x)).ToArray();
                Assert.That(stock.Select(Id), Is.EquivalentTo(Enumerable.Repeat("ArcaneFishingBaitBread", 6)
                    .Concat(Enumerable.Repeat("ArcaneFishingBaitDough", 6))));
                Assert.That(allCrateContents.Except(stock).Select(Id), Is.EquivalentTo(new[]
                {
                    "ClothingHeadFishCap", "ClothingHeadFishCap",
                    "DrinkWaterBottleFull", "DrinkWaterBottleFull",
                    "FoodBreadPlainSlice", "FoodBreadPlainSlice",
                    "ArcaneLoneStarCabinFishingBoots", "ArcaneLoneStarCabinFishingBoots",
                }));
                foreach (var portion in stock)
                {
                    Assert.That(SComp<InsideEntityStorageComponent>(portion).Storage, Is.EqualTo(crate));
                    Assert.That(SComp<TransformComponent>(portion).ParentUid, Is.EqualTo(crate));
                    var issued = SComp<LoneStarIssuedBaitRuntimeComponent>(portion);
                    Assert.That(issued.Server, Is.EqualTo(server));
                    Assert.That(issued.Map, Is.EqualTo(map));
                    Assert.That(issued.Grid, Is.EqualTo(grid));
                }
                Assert.That(quantum.TryColdBoot(server, "LoneStarLake"), Is.False);
                Assert.That(issuer.TryIssueForRun(server, map, grid), Is.False);
                Assert.That(SComp<EntityStorageComponent>(crate).Contents.ContainedEntities, Is.EquivalentTo(allCrateContents));

                var rods = SEntMan.AllEntityQueryEnumerator<LoneStarLoanerRuntimeComponent, TransformComponent, MetaDataComponent>();
                while (rods.MoveNext(out var candidate, out _, out var xform, out var metadata))
                {
                    if (xform.GridUid != grid || metadata.EntityPrototype?.ID != LoneStarLoanerRuntimeComponent.FittedPrototype)
                        continue;
                    Assert.That(rig.IsValid(), Is.False);
                    rig = candidate;
                }
                Assert.That(rig.IsValid(), Is.True);
                var originalRod = SComp<TransformComponent>(rig);
                Assert.That(originalRod.Coordinates.EntityId, Is.EqualTo(grid));
                Assert.That(originalRod.Coordinates.Position, Is.EqualTo(new Vector2(7.5f, 21.82f)));
                Assert.That(originalRod.MapUid, Is.EqualTo(map));
                Assert.That(baitSlots.TryReadSlotState(rig, out var initial), Is.True);
                Assert.That(initial.Bait, Is.Null);
                var gear = SComp<LoneStarLoanerRuntimeComponent>(rig).IssuedGear!.Value;
                fittedSet = [rig, gear.Body, gear.Reel, gear.Line, gear.Terminal, gear.Float];
                Assert.That(fittedSet.Distinct().Count(), Is.EqualTo(6));
                foreach (var member in fittedSet)
                {
                    var origin = SComp<LoneStarFittedGearRuntimeComponent>(member);
                    Assert.That(origin.Server, Is.EqualTo(server));
                    Assert.That(origin.Map, Is.EqualTo(map));
                    Assert.That(origin.Grid, Is.EqualTo(grid));
                    Assert.That(origin.OriginalRig, Is.EqualTo(rig));
                    Assert.That((SComp<MetaDataComponent>(member).Flags & MetaDataFlags.ExtraTransformEvents) != 0, Is.True);
                }
                stationGear = SSpawnAtPosition("ArcaneFishingTackleHookBarbed", station);
                Assert.That(SEntMan.HasComponent<LoneStarFittedGearRuntimeComponent>(stationGear), Is.False);

                // A fixture-only independent station original, never admitted to this run.
                stationOriginal = SSpawnAtPosition("ArcaneFishingBaitBread", station.Offset(Vector2.UnitY));
                Assert.That(SEntMan.HasComponent<LoneStarIssuedBaitRuntimeComponent>(stationOriginal), Is.False);

                var mind = minds.CreateMind(ServerSession!.UserId, "Lone Star fitted bait custody");
                created = mind;
                SEntMan.System<SharedDeviceLinkSystem>().SaveLinks(null, server, pod,
                    [("BitrunningServerSource", "BitrunningNetpodSink")]);
                Assert.That(SComp<NetpodComponent>(pod).LinkedServer, Is.EqualTo(server));
                body = SSpawnAtPosition("MobHuman", station.Offset(Vector2.UnitX));
                minds.TransferTo(mind.Owner, body, mind: mind.Comp);
                Assert.That(containers.Insert(body, containers.GetContainer(pod, "netpod-body")), Is.True);
                Assert.That(quantum.TryConnectRunner(server, pod, body), Is.True);
                avatar = ServerSession.AttachedEntity!.Value;
                Assert.That(SComp<AvatarConnectionComponent>(avatar).OriginalBody, Is.EqualTo(body));
                Assert.That(run.ActiveConnections, Does.Contain(avatar));

                // Native transform staging to actual dry crate approach (not an input-walking test).
                var approach = new EntityCoordinates(grid, new Vector2(5.5f, 20.5f));
                transform.SetCoordinates(avatar, approach);
                Assert.That(interaction.InRangeUnobstructed(avatar, crate), Is.True);
                Assert.That(storage.TryOpenStorage(avatar, crate), Is.True);
                Assert.That(SComp<EntityStorageComponent>(crate).Contents.ContainedEntities, Is.Empty);

                packed = stock.First(x => Id(x) == "ArcaneFishingBaitBread");
                mounted = stock.First(x => Id(x) == "ArcaneFishingBaitDough");
                Assert.That(inventory.TryGetSlotEntity(avatar, "back", out var back), Is.True);
                bag = back!.Value;
                var bagContents = containers.GetContainer(bag, StorageComponent.ContainerId);
                foreach (var item in bagContents.ContainedEntities.ToArray())
                    Assert.That(containers.Remove(item, bagContents, destination: approach), Is.True);

                Assert.That(hands.TryPickupAnyHand(avatar, packed, animate: false), Is.True);
                Assert.That(SEntMan.System<SharedStorageSystem>().Insert(bag, packed, out _, user: avatar, playSound: false), Is.True);
                Assert.That(bagContents.ContainedEntities, Does.Contain(packed));
                Assert.That(hands.TryPickupAnyHand(avatar, mounted, animate: false), Is.True);
                Assert.That(storage.TryCloseStorage(crate, avatar), Is.True);
                Assert.That(SComp<EntityStorageComponent>(crate).Contents.ContainedEntities,
                    Is.EquivalentTo(allCrateContents.Where(x => x != mounted && x != packed)));
                Assert.That(storage.TryOpenStorage(avatar, crate), Is.True);
                Assert.That(storage.TryCloseStorage(crate, avatar), Is.True);
                Assert.That(SComp<EntityStorageComponent>(crate).Contents.ContainedEntities,
                    Is.EquivalentTo(allCrateContents.Where(x => x != mounted && x != packed)));

                // Rod is original map-owned, never respawned/replaced.
                transform.SetCoordinates(avatar, new EntityCoordinates(grid, new Vector2(7.5f, 20.5f)));
                Assert.That(interaction.InRangeUnobstructed(avatar, rig), Is.True);
                Assert.That(hands.TryPickupAnyHand(avatar, rig, animate: false), Is.True);
                Assert.That(hands.IsHolding(avatar, rig), Is.True);
                Assert.That(hands.IsHolding(avatar, mounted), Is.True);
                Assert.That(baitSlots.TryReadSlotState(rig, out var empty), Is.True);
                // Real immediate native pickup has a temporary engine sound leaf.
                // That leaf must not prevent legitimate exact issued stock from loading.
                var pickupAudio = false;
                var children = SComp<TransformComponent>(mounted).ChildEnumerator;
                while (children.MoveNext(out var child))
                    pickupAudio |= SEntMan.HasComponent<AudioComponent>(child) &&
                        SEntMan.HasComponent<TimedDespawnComponent>(child);
                Assert.That(pickupAudio, Is.True, "Native pickup generated a transient audio leaf.");
                var staleLoad = FindVerb("fishing-loaner-bait-load");
                Assert.That(staleLoad.IconEntity, Is.EqualTo(SEntMan.GetNetEntity(mounted)));
                if (mode == 0)
                {
                    // A non-audio child must invalidate even an already offered native verb.
                    // Test-only malicious attachment, not part of ordinary gameplay.
                    var attached = SEntMan.SpawnAttachedTo("Paper", new EntityCoordinates(mounted, Vector2.Zero));
                    Assert.That(SComp<TransformComponent>(attached).ParentUid, Is.EqualTo(mounted));
                    Assert.That(verbs.GetLocalVerbs(rig, avatar, typeof(InteractionVerb))
                        .Any(v => v.Text == Loc.GetString("fishing-loaner-bait-load")), Is.False);
                    verbs.ExecuteVerb(staleLoad, avatar, rig);
                    Assert.That(baitSlots.TryReadSlotState(rig, out var denied), Is.True);
                    Assert.That(denied, Is.EqualTo(empty));
                    Assert.That(hands.IsHolding(avatar, mounted), Is.True);
                    Assert.That(SEntMan.Deleted(attached), Is.False);
                    SEntMan.DeleteEntity(attached);
                    staleLoad = FindVerb("fishing-loaner-bait-load");
                }
                if (mode == 2)
                {
                    var probe = SEntMan.AddComponent<LoneStarFittedBoundaryProbeComponent>(avatar);
                    probe.Rig = rig;
                    probe.Portion = mounted;
                    probe.OnAccess = true;
                    probe.HarmfulDisconnect = true;
                    verbs.ExecuteVerb(staleLoad, avatar, rig);
                    Assert.That(probe.Ran, Is.True);
                    Assert.That(ServerSession!.AttachedEntity, Is.EqualTo(body));
                    Assert.That(run.ActiveConnections, Does.Not.Contain(avatar));
                    Assert.That(baitSlots.TryReadSlotState(rig, out var afterAccess), Is.True);
                    Assert.That(afterAccess, Is.EqualTo(empty));
                    Assert.That(hands.IsHolding(body, mounted), Is.False);
                    Assert.That(SComp<TransformComponent>(mounted).MapUid, Is.EqualTo(map));
                    Assert.That(SEntMan.Deleted(mounted) || SEntMan.IsQueuedForDeletion(mounted), Is.False);
                    return;
                }
                verbs.ExecuteVerb(staleLoad, avatar, rig);
                Assert.That(baitSlots.TryReadSlotState(rig, out var first), Is.True);
                Assert.That(first.Bait, Is.EqualTo(mounted));
                Assert.That(first.BaitGeneration, Is.EqualTo(unchecked(empty.BaitGeneration + 1)));
                Assert.That(first.OptIn, Is.SameAs(empty.OptIn));
                Assert.That(first.BaitSlot, Is.SameAs(empty.BaitSlot));
                Assert.That(first.TerminalSlot, Is.SameAs(empty.TerminalSlot));
                Assert.That(hands.IsHolding(avatar, mounted), Is.False);
                Assert.That(SComp<TransformComponent>(mounted).ParentUid, Is.EqualTo(rig));
                Assert.That(baitSlots.TryCaptureUsable(rig, out var usable), Is.True);
                Assert.That(usable.Bait, Is.EqualTo(mounted));
                Assert.That(usable.TerminalGeneration, Is.EqualTo(empty.TerminalGeneration));

                verbs.ExecuteVerb(FindVerb("fishing-loaner-bait-unload"), avatar, rig);
                Assert.That(baitSlots.TryReadSlotState(rig, out var unloaded), Is.True);
                Assert.That(unloaded.Bait, Is.Null);
                Assert.That(unloaded.BaitGeneration, Is.EqualTo(unchecked(first.BaitGeneration + 1)));
                Assert.That(hands.IsHolding(avatar, mounted), Is.True);
                // Old native callback cannot replay a previously observed empty slot.
                verbs.ExecuteVerb(staleLoad, avatar, rig);
                Assert.That(baitSlots.TryReadSlotState(rig, out var afterReplay), Is.True);
                Assert.That(afterReplay, Is.EqualTo(unloaded));
                Assert.That(hands.IsHolding(avatar, mounted), Is.True);

                // A canonical same-prototype spawn without issuer proof must not load.
                Assert.That(hands.TryDrop(avatar, mounted, doDropInteraction: false, playSound: false), Is.True);
                var unissued = SSpawnAtPosition("ArcaneFishingBaitDough", SComp<TransformComponent>(avatar).Coordinates);
                Assert.That(hands.TryPickupAnyHand(avatar, unissued, animate: false), Is.True);
                Assert.That(verbs.GetLocalVerbs(rig, avatar, typeof(InteractionVerb))
                    .Any(v => v.Text == Loc.GetString("fishing-loaner-bait-load")), Is.False);
                Assert.That(containers.CanInsert(unissued, unloaded.BaitSlot), Is.False);
                Assert.That(containers.CanInsert(stationOriginal, unloaded.BaitSlot), Is.False);
                Assert.That(hands.TryDrop(avatar, unissued, doDropInteraction: false, playSound: false), Is.True);
                SEntMan.DeleteEntity(unissued);
                Assert.That(hands.TryPickupAnyHand(avatar, mounted, animate: false), Is.True);
                verbs.ExecuteVerb(FindVerb("fishing-loaner-bait-load"), avatar, rig);
                Assert.That(baitSlots.TryCaptureUsable(rig, out var loadedAgain), Is.True);
                Assert.That(loadedAgain.Bait, Is.EqualTo(mounted));
                var stationBox = SSpawnAtPosition("CrateWooden", station);
                var otherStorage = SComp<EntityStorageComponent>(stationBox).Contents;
                Assert.That(containers.CanInsert(rig, otherStorage), Is.False);
                Assert.That(containers.Insert(rig, otherStorage), Is.False);
                Assert.That(hands.IsHolding(avatar, rig), Is.True);
                Assert.That(fittedSet.All(x => SComp<TransformComponent>(x).MapUid == map), Is.True);
                Assert.That(containers.CanInsert(stationGear, otherStorage), Is.True);

                if (mode == 1)
                {
                    var offered = FindVerb("fishing-loaner-bait-unload");
                    var probe = SEntMan.AddComponent<LoneStarFittedBoundaryProbeComponent>(avatar);
                    probe.Rig = rig;
                    probe.Portion = mounted;
                    probe.Rival = SSpawnAtPosition("MobHuman", SComp<TransformComponent>(avatar).Coordinates);
                    verbs.ExecuteVerb(offered, avatar, rig);
                    Assert.That(probe.Ran, Is.True);
                    Assert.That(probe.RivalPicked, Is.False);
                    Assert.That(hands.IsHolding(probe.Rival, mounted), Is.False);
                    Assert.That(hands.IsHolding(avatar, mounted), Is.True);
                    Assert.That(baitSlots.TryReadSlotState(rig, out var afterRival), Is.True);
                    Assert.That(afterRival.Bait, Is.Null);
                    Assert.That(afterRival.BaitGeneration, Is.EqualTo(unchecked(loadedAgain.BaitGeneration + 1)));
                    Assert.That(SEntMan.Deleted(mounted) || SEntMan.IsQueuedForDeletion(mounted), Is.False);
                    verbs.ExecuteVerb(FindVerb("fishing-loaner-bait-load"), avatar, rig);
                    Assert.That(baitSlots.TryCaptureUsable(rig, out var beforeDisconnect), Is.True);
                    Assert.That(beforeDisconnect.Bait, Is.EqualTo(mounted));

                    var unload = FindVerb("fishing-loaner-bait-unload");
                    probe.Ran = false;
                    probe.HarmfulDisconnect = true;
                    verbs.ExecuteVerb(unload, avatar, rig);
                    Assert.That(probe.Ran, Is.True);
                    Assert.That(ServerSession!.AttachedEntity, Is.EqualTo(body));
                    Assert.That(run.ActiveConnections, Does.Not.Contain(avatar));
                    Assert.That(hands.IsHolding(avatar, mounted), Is.False);
                    Assert.That(hands.IsHolding(body, mounted), Is.False);
                    Assert.That(hands.IsHolding(probe.Rival, mounted), Is.False);
                    Assert.That(baitSlots.TryReadSlotState(rig, out var afterDisconnect), Is.True);
                    Assert.That(afterDisconnect.Bait, Is.Null);
                    Assert.That(afterDisconnect.BaitGeneration, Is.EqualTo(unchecked(beforeDisconnect.BaitGeneration + 1)));
                    Assert.That(containers.TryGetContainingContainer(mounted, out _), Is.False);
                    Assert.That(SComp<TransformComponent>(mounted).MapUid, Is.EqualTo(map));
                    Assert.That(SEntMan.Deleted(mounted) || SEntMan.IsQueuedForDeletion(mounted), Is.False);
                }
                else if (mode == 3)
                {
                    var offered = FindVerb("fishing-loaner-bait-unload");
                    var probe = SEntMan.AddComponent<LoneStarFittedRemovalProbeComponent>(rig);
                    probe.Actor = avatar;
                    probe.Portion = mounted;
                    probe.Remaining = 2;
                    verbs.ExecuteVerb(offered, avatar, rig);
                    Assert.That(probe.Ran, Is.True);
                    Assert.That(ServerSession!.AttachedEntity, Is.EqualTo(body));
                    Assert.That(run.ActiveConnections, Does.Not.Contain(avatar));
                    Assert.That(baitSlots.TryReadSlotState(rig, out var afterRemoval), Is.True);
                    Assert.That(afterRemoval, Is.EqualTo(loadedAgain));
                    Assert.That(SComp<TransformComponent>(mounted).ParentUid, Is.EqualTo(rig));
                    Assert.That(hands.IsHolding(body, mounted), Is.False);
                }
                else
                {
                    Assert.That(quantum.TryRequestDisconnectAvatar(avatar, avatar, false), Is.True);
                }
            });
            var timing = Server.ResolveDependency<IGameTiming>();
            await Pair.RunTicksSync(mode == 0 ? (int) Math.Ceiling(6 / timing.TickPeriod.TotalSeconds) : 2);
            await Server.WaitAssertion(() =>
            {
                var run = SComp<QuantumServerComponent>(server);
                Assert.That(ServerSession!.AttachedEntity, Is.EqualTo(body));
                Assert.That(run.ActiveConnections, Does.Not.Contain(avatar));
                Assert.That(stock.All(x => SComp<TransformComponent>(x).MapUid == map), Is.True);
                Assert.That(SComp<TransformComponent>(rig).MapUid, Is.EqualTo(map));
                Assert.That(SComp<TransformComponent>(rig).ParentUid, Is.Not.EqualTo(avatar));
                Assert.That(hands.IsHolding(avatar, rig), Is.False);
                Assert.That(SComp<TransformComponent>(bag).MapUid, Is.EqualTo(map));
                if (mode is 0 or 3)
                    Assert.That(SComp<TransformComponent>(mounted).ParentUid, Is.EqualTo(rig));
                else
                    Assert.That(SComp<TransformComponent>(mounted).ParentUid, Is.Not.EqualTo(rig));
                Assert.That(fittedSet.All(x => SComp<TransformComponent>(x).MapUid == map), Is.True);
                Assert.That(SComp<TransformComponent>(packed).ParentUid, Is.EqualTo(bag));
                Assert.That(SEntMan.HasComponent<LoneStarIssuedBaitRuntimeComponent>(stationOriginal), Is.False);
                Assert.That(SComp<TransformComponent>(stationOriginal).MapUid,
                    Is.EqualTo(SComp<TransformComponent>(body).MapUid));

                if (mode != 0)
                    return;

                // Adversarial fixture only: native container removal to station coordinates
                // deliberately bypasses normal Bitrun exit. Nested stock must be queued,
                // never turned into a station original or force-reparented by the event.
                if (containers.TryGetContainingContainer(bag, out var worn))
                    Assert.That(containers.Remove(bag, worn, destination: TestMap!.GridCoords), Is.True);
                else
                    transform.SetCoordinates(bag, TestMap!.GridCoords);
                Assert.That(SComp<TransformComponent>(bag).MapUid, Is.EqualTo(SComp<TransformComponent>(body).MapUid));
                Assert.That(SEntMan.IsQueuedForDeletion(packed), Is.True);
                Assert.That(SEntMan.IsQueuedForDeletion(stationOriginal), Is.False);

                // Independently detached original float still has the same bound custody.
                // This is test-only adversarial native removal, not a public disassembly UI.
                if (containers.TryGetContainingContainer(rig, out var fromRig))
                    Assert.That(containers.Remove(rig, fromRig, destination: SComp<TransformComponent>(avatar).Coordinates), Is.True);
                var rigCoords = SComp<TransformComponent>(rig).Coordinates;
                var detached = fittedSet[^1];
                var floatSlot = containers.GetContainer(rig, "fishing-float");
                Assert.That(floatSlot.ContainedEntities, Does.Contain(detached));
                Assert.That(containers.Remove(detached, floatSlot, destination: rigCoords), Is.True);
                detachedBox = SSpawnAtPosition("CrateWooden", rigCoords);
                var detachedStorage = SComp<EntityStorageComponent>(detachedBox);
                Assert.That(storage.CanInsert(detached, detachedBox, detachedStorage), Is.True);
                Assert.That(storage.Insert(detached, detachedBox, detachedStorage), Is.True);
                transform.SetCoordinates(detachedBox, TestMap!.GridCoords);
                Assert.That(SEntMan.IsQueuedForDeletion(detached), Is.True);
                Assert.That(fittedSet.Where(x => x != detached).All(x => !SEntMan.IsQueuedForDeletion(x)), Is.True);

                // Deliberate nested transfer bypass: mark the actual original rod and other parts
                // without assuming it remains in a hand after DisconnectAvatar.
                domainBox = SSpawnAtPosition("CrateWooden", rigCoords);
                var boxStorage = SComp<EntityStorageComponent>(domainBox);
                Assert.That(storage.CanInsert(rig, domainBox, boxStorage), Is.True);
                Assert.That(storage.Insert(rig, domainBox, boxStorage), Is.True);
                Assert.That(SComp<TransformComponent>(rig).ParentUid, Is.EqualTo(domainBox));
                transform.SetCoordinates(domainBox, TestMap!.GridCoords);
                Assert.That(fittedSet.All(x => SEntMan.IsQueuedForDeletion(x)), Is.True);
                Assert.That(SEntMan.IsQueuedForDeletion(mounted), Is.True);
                Assert.That(SEntMan.IsQueuedForDeletion(domainBox), Is.False);
                Assert.That(SEntMan.IsQueuedForDeletion(detachedBox), Is.False);
                Assert.That(SEntMan.IsQueuedForDeletion(stationGear), Is.False);
            });
            await Pair.RunTicksSync(2);
            await Server.WaitAssertion(() =>
            {
                if (mode == 0)
                {
                    Assert.That(SEntMan.Deleted(packed), Is.True);
                    Assert.That(fittedSet.All(x => SEntMan.Deleted(x)), Is.True);
                    Assert.That(SEntMan.Deleted(mounted), Is.True);
                    Assert.That(SEntMan.Deleted(domainBox), Is.False);
                    Assert.That(SEntMan.Deleted(detachedBox), Is.False);
                }
                Assert.That(SEntMan.Deleted(stationOriginal), Is.False);
                Assert.That(SEntMan.Deleted(stationGear), Is.False);
                var run = SComp<QuantumServerComponent>(server);
                Assert.That(quantum.StopDomain((server, run), immediate: true), Is.True);
            });
            await Pair.RunTicksSync(2);
            await Server.WaitAssertion(() =>
            {
                Assert.That(SEntMan.Deleted(map), Is.True);
                Assert.That(stock.All(x => SEntMan.Deleted(x)), Is.True);
                Assert.That(fittedSet.All(x => SEntMan.Deleted(x)), Is.True);
                Assert.That(SEntMan.Deleted(stationOriginal), Is.False);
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

        string? Id(EntityUid uid) => SComp<MetaDataComponent>(uid).EntityPrototype?.ID;
        Verb FindVerb(string key) => verbs.GetLocalVerbs(rig, avatar, typeof(InteractionVerb))
            .Single(v => v.Text == Loc.GetString(key));
    }
}

[RegisterComponent]
public sealed partial class LoneStarFittedBoundaryProbeComponent : Component
{
    public EntityUid Rig;
    public EntityUid Portion;
    public EntityUid Rival;
    public bool OnAccess;
    public bool HarmfulDisconnect;
    public bool Ran;
    public bool RivalPicked;
}

public sealed partial class LoneStarFittedBoundaryProbeSystem : EntitySystem
{
    public override void Initialize()
    {
        SubscribeLocalEvent<LoneStarFittedBoundaryProbeComponent, InteractionAttemptEvent>(OnAccess);
        SubscribeLocalEvent<LoneStarFittedBoundaryProbeComponent, BeforeEquippingHandEvent>(OnPickup);
    }

    private void OnAccess(Entity<LoneStarFittedBoundaryProbeComponent> probe, ref InteractionAttemptEvent args)
    {
        if (!probe.Comp.OnAccess || probe.Comp.Ran || args.Target != probe.Comp.Rig)
            return;
        Fire(probe);
    }

    private void OnPickup(Entity<LoneStarFittedBoundaryProbeComponent> probe, ref BeforeEquippingHandEvent args)
    {
        if (probe.Comp.OnAccess || probe.Comp.Ran || args.Item != probe.Comp.Portion)
            return;
        Fire(probe);
    }

    private void Fire(Entity<LoneStarFittedBoundaryProbeComponent> probe)
    {
        probe.Comp.Ran = true; // set before native reentrant events
        // Test systems can be discovered on both sides; resolve the server-only
        // QuantumServerSystem locally only when this server callback actually executes.
        if (probe.Comp.HarmfulDisconnect)
            EntityManager.System<QuantumServerSystem>().DisconnectAvatar(probe.Owner, harmful: true);
        else
            probe.Comp.RivalPicked = EntityManager.System<SharedHandsSystem>()
                .TryPickupAnyHand(probe.Comp.Rival, probe.Comp.Portion, animate: false);
    }
}

[RegisterComponent]
public sealed partial class LoneStarFittedRemovalProbeComponent : Component
{
    public EntityUid Actor;
    public EntityUid Portion;
    public int Remaining;
    public bool Ran;
}

public sealed partial class LoneStarFittedRemovalProbeSystem : EntitySystem
{
    public override void Initialize()
        => SubscribeLocalEvent<LoneStarFittedRemovalProbeComponent, ContainerIsRemovingAttemptEvent>(OnRemoval);

    private void OnRemoval(Entity<LoneStarFittedRemovalProbeComponent> probe, ref ContainerIsRemovingAttemptEvent args)
    {
        if (probe.Comp.Ran || args.EntityUid != probe.Comp.Portion ||
            args.Container.ID != "fishing-bait" || --probe.Comp.Remaining > 0)
            return;
        probe.Comp.Ran = true;
        EntityManager.System<QuantumServerSystem>().DisconnectAvatar(probe.Comp.Actor, harmful: true);
    }
}
