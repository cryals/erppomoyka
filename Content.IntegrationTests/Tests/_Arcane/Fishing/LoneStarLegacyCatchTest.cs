// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Linq;
using System.Numerics;
using Content.Arcane.Server.Bitrunning.Components;
using Content.Arcane.Server.Bitrunning.Systems;
using Content.Arcane.Server.Fishing;
using Content.Arcane.Shared.Bitrunning.Components;
using Content.Goobstation.Shared.Fishing.Components;
using Content.Goobstation.Shared.Fishing.Events;
using Content.Goobstation.Shared.Fishing.Systems;
using Content.IntegrationTests.Fixtures;
using Content.Shared.EntityTable;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Item;
using Content.Shared.Throwing;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.UnitTesting.Pool;

namespace Content.IntegrationTests.Tests._Arcane.Fishing;

[TestOf(typeof(FishingZoneSystem))]
public sealed class LoneStarLegacyCatchTest : GameTest
{
    // Fixture-local seed for stock table selection, not a forced species, and no
    // change to the stock per-tick struggle logic.
    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true, ServerSeed = 47301 };

    [TestCase("LoneStarLake", "ArcaneLoneStarCoveFishingWater", 7.5f, 11.5f, 11.5f)]
    [TestCase("LoneStarLake", "ArcaneLoneStarDamFishingWater", 28.5f, 13.5f, 24.5f)]
    [TestCase("BreezeBay", "ArcaneBreezeBayFishingZone", 12.5f, -11.5f, 8.5f)]
    public Task OrdinaryThrowAndTimedHandUseAwardOneStockCatch(
        string domain, string expectedWater, float originX, float originY, float aimX)
        => RunOrdinaryStockCatches(domain, expectedWater, originX, originY, aimX, 1, false);

    [Test]
    public Task ReplayedRealCatchUidDoesNotCountAndSecondRealCatchStillCounts()
        => RunOrdinaryStockCatches("LoneStarLake", "ArcaneLoneStarCoveFishingWater", 7.5f, 11.5f, 11.5f, 2, true);

    private async Task RunOrdinaryStockCatches(
        string domain, string expectedWater, float originX, float originY, float aimX, int catchCount, bool replay)
    {
        await Pair.CreateTestMap();
        var quantum = SEntMan.System<QuantumServerSystem>();
        var hands = SEntMan.System<SharedHandsSystem>();
        var zones = SEntMan.System<FishingZoneSystem>();
        var session = ServerSession!;
        EntityUid server = default;
        EntityUid grid = default;
        EntityUid fisher = default;
        EntityUid rod = default;
        EntityUid lure = default;
        EntityUid? previousAttachment = null;
        QuantumServerComponent? run = null;
        HashSet<EntityUid> baseline = [];
        HashSet<EntityUid> junkBaseline = [];
        var mixed = domain == "LoneStarLake";
        FishingCatchOutcome? mixedOutcome = null;
        NetEntity netRod = default;
        string? selected = null;
        HashSet<EntityUid> credited = [];
        var pulses = 0;
        var expectedPoints = 0;
        var attempts = 0;
        var cadence = Pair.SecondsToTicks(0.095f);

        try
        {
            await Server.WaitAssertion(() =>
            {
                Assert.That(cadence * SGameTiming.TickPeriod.TotalSeconds, Is.InRange(0.095, 0.105));
                server = SSpawnAtPosition(null, TestMap!.GridCoords);
                run = SEntMan.AddComponent<QuantumServerComponent>(server);
                Assert.That(quantum.TryColdBoot(server, domain), Is.True);
                Assert.That(run.ObjectivePoints, Is.Zero);
                grid = run.DomainGridUid!.Value;
                var origin = new EntityCoordinates(grid, new Vector2(originX, originY));

                // The fixture stages an ordinary connected avatar at the bank.
                // Its membership lets the genuine directed catch event increment
                // the existing Bitrun objective, without also testing netpod login.
                fisher = SSpawnAtPosition("MobHuman", origin);
                previousAttachment = session.AttachedEntity;
                Server.PlayerMan.SetAttachedEntity(session, fisher);
                SEntMan.AddComponent<AvatarConnectionComponent>(fisher).Server = server;
                run.ActiveConnections.Add(fisher);

                // Texas now provides only the scoped loaner. Deliberately test the
                // unchanged real base rod against its exact public water as a
                // compatibility fixture. Breeze Bay still supplies its own stock rod.
                if (domain == "LoneStarLake")
                {
                    rod = SSpawnAtPosition("FishingRod", origin);
                }
                else
                {
                    var rods = SEntMan.AllEntityQueryEnumerator<FishingRodComponent, TransformComponent, MetaDataComponent>();
                    while (rods.MoveNext(out var candidate, out _, out var xform, out var metadata))
                    {
                        if (xform.GridUid != grid || metadata.EntityPrototype?.ID != "FishingRod")
                            continue;

                        rod = candidate;
                        break;
                    }

                    Assert.That(rod, Is.Not.EqualTo(default(EntityUid)), "Breeze Bay should still supply an ordinary rod.");
                    SEntMan.System<SharedTransformSystem>().SetCoordinates(rod, origin);
                }
                Assert.That(hands.TryPickup(fisher, rod, animate: false), Is.True);
                Assert.That(SComp<FishingRodComponent>(rod).ExternalCycle, Is.False);
                if (mixed)
                {
                    Assert.That(SEntMan.System<PublicTexasProjectionResultSystem>().IsCanonicalRunBound(server, run), Is.False);
                    Assert.That(SEntMan.System<PublicTexasProjectionResultSystem>().IsRunForActor(fisher), Is.False);
                    netRod = SEntMan.GetNetEntity(rod);
                }
                Assert.That(zones.TryGetZone(fisher, out _), Is.False, "The fixture starts on the bank, not in fishing water.");
            });

            // A one-catch check accepts either natural type. The replay check still requires two
            // actual fish, with a finite allowance for genuine landed junk (no failed-cast retry).
            var attemptLimit = mixed && replay ? catchCount + 8 : catchCount;
            for (var catchIndex = 0; catchIndex < attemptLimit && (!replay || expectedPoints < catchCount); catchIndex++)
            {
                await Server.WaitAssertion(() =>
                {
                    Assert.That(SComp<FishingRodComponent>(rod).FishingLure, Is.Null);
                    Assert.That(run!.ObjectivePoints, Is.EqualTo(expectedPoints));
                    pulses = 0;
                    selected = null;
                    baseline = FishOnMap(grid);
                    if (mixed)
                    {
                        Assert.That(SEntMan.HasComponent<PendingMixedLegacyFishingComponent>(rod), Is.False);
                        junkBaseline = JunkOnMap(grid);
                        mixedOutcome = null;
                    }

                    var action = new ThrowFishingLureActionEvent
                    {
                        Performer = fisher,
                        Target = new EntityCoordinates(grid, new Vector2(aimX, originY)),
                    };
                    SEntMan.EventBus.RaiseLocalEvent(rod, action);
                    Assert.That(SComp<FishingRodComponent>(rod).FishingLure, Is.Not.Null);
                    lure = SComp<FishingRodComponent>(rod).FishingLure!.Value;
                    Assert.That(SEntMan.HasComponent<ThrownItemComponent>(lure), Is.True, "The stock action must create a physical throw.");
                    Assert.That(SEntMan.HasComponent<ActiveFisherComponent>(fisher), Is.False);
                });

                // Poll the real server ticks through the untouched 5–35s bite delay.
                var reeling = false;
                for (var elapsed = 0; elapsed < Pair.SecondsToTicks(45) && !reeling; elapsed += cadence)
                {
                    await Pair.RunTicksSync(cadence);
                    await Server.WaitAssertion(() =>
                    {
                        Assert.That(SComp<FishingRodComponent>(rod).FishingLure, Is.EqualTo(lure), "Cast was cancelled before a bite.");
                        reeling = SEntMan.HasComponent<ActiveFisherComponent>(fisher);
                    });
                }

                Assert.That(reeling, Is.True, "No ordinary bite after allowing time for landing and the full stock bite interval.");
                await Server.WaitAssertion(() =>
                {
                    Assert.That(SEntMan.HasComponent<ThrownItemComponent>(lure), Is.False);
                    Assert.That(zones.TryGetZone(lure, out var zone), Is.True);
                    Assert.That(SComp<MetaDataComponent>(zone.Owner).EntityPrototype?.ID, Is.EqualTo(expectedWater));
                    var active = SComp<ActiveFishingRodComponent>(rod);
                    Assert.That(active.Reeling, Is.True);
                    Assert.That(active.Fisher, Is.EqualTo(fisher));
                    if (mixed)
                    {
                        Assert.That(active.ServerAuthoritativeBite, Is.True);
                        Assert.That(active.Fish, Is.Null, "Mixed identity must not enter the networked fishing component.");
                        Assert.That(active.FishDifficulty, Is.EqualTo(FishComponent.DefaultDifficulty));
                        var pending = SComp<PendingMixedLegacyFishingComponent>(rod);
                        Assert.That(zone.Comp.ZoneWater, Is.True);
                        Assert.That(pending.Spot, Is.SameAs(zone.Comp));
                        Assert.That(pending.Lure, Is.EqualTo(lure));
                        Assert.That(pending.Table, Is.EqualTo(zone.Comp.MixedCatchTable));
                        var tableId = expectedWater == "ArcaneLoneStarCoveFishingWater"
                            ? "ArcaneLoneStarCoveMixedCatchTable" : "ArcaneLoneStarDamMixedCatchTable";
                        Assert.That(zone.Comp.MixedCatchTable?.Id, Is.EqualTo(tableId));
                        // Enumerate the actual unmodified public selector (no live draw or mutation).
                        var tables = SEntMan.System<EntityTableSystem>();
                        var available = tables.ListSpawns(SProtoMan.Index<EntityTablePrototype>(tableId)).Select(row => row.Item1.Id).ToArray();
                        Assert.That(available, Is.EquivalentTo(Allowed(expectedWater).Concat(PublicFishingMixedCatchTableTest.Junk)));
                        Assert.That(pending.Outcome, Is.Not.Null, "The server must latch exactly one real bite before retrieval.");
                        mixedOutcome = pending.Outcome!.Value;
                        selected = mixedOutcome.Value.Prototype.Id;
                        Assert.That(available, Does.Contain(selected));
                        if (mixedOutcome.Value.Kind == FishingCatchKind.Fish)
                            Assert.That(Allowed(expectedWater), Does.Contain(selected));
                        else
                        {
                            Assert.That(mixedOutcome.Value.Kind, Is.EqualTo(FishingCatchKind.Junk));
                            Assert.That(PublicFishingMixedCatchTableTest.Junk, Does.Contain(selected));
                        }
                        Assert.That(JunkOnMap(grid), Is.EquivalentTo(junkBaseline));
                    }
                    else
                    {
                        selected = active.Fish?.Id;
                        Assert.That(Allowed(expectedWater), Does.Contain(selected));
                        Assert.That(active.ServerAuthoritativeBite, Is.False);
                    }
                    Assert.That(run!.ObjectivePoints, Is.EqualTo(expectedPoints));
                    Assert.That(FishOnMap(grid), Is.EquivalentTo(baseline));
                });
                if (mixed)
                {
                    await Pair.RunTicksSync(3);
                    await Client.WaitAssertion(() =>
                    {
                        var clientRod = CEntMan.GetEntity(netRod);
                        Assert.That(CEntMan.TryGetComponent(clientRod, out ActiveFishingRodComponent? active), Is.True);
                        Assert.That(active!.ServerAuthoritativeBite, Is.True);
                        Assert.That(active.Fish, Is.Null);
                        Assert.That(active.FishDifficulty, Is.EqualTo(FishComponent.DefaultDifficulty));
                        Assert.That(CEntMan.HasComponent<PendingMixedLegacyFishingComponent>(clientRod), Is.False);
                    });
                }

                var finished = false;
                for (var elapsed = 0; elapsed < Pair.SecondsToTicks(20) && !finished; elapsed += cadence)
                {
                    await Server.WaitAssertion(() =>
                    {
                        if (!SEntMan.TryGetComponent<ActiveFisherComponent>(fisher, out var active))
                        {
                            finished = true;
                            return;
                        }

                        var before = active.TotalProgress;
                        Assert.That(hands.TryUseItemInHand(fisher), Is.True);
                        // UseInHandInteraction can return true on cooldown. Insist on
                        // actual progress from this input, before another server tick.
                        Assert.That(active.TotalProgress, Is.GreaterThan(before),
                            $"Pulse {pulses + 1} was reported handled but gave no progress.");
                        pulses++;
                    });
                    if (!finished)
                        await Pair.RunTicksSync(cadence);
                }

                EntityUid caught = default;
                await Server.WaitAssertion(() =>
                {
                    expectedPoints += !mixed || mixedOutcome!.Value.Kind == FishingCatchKind.Fish ? 1 : 0;
                    caught = AssertCatch(expectedPoints);
                    attempts++;
                    Assert.That(credited.Add(caught), Is.True, "Each native catch must spawn a distinct physical reward UID.");
                    if (!replay)
                        return;
                    // Replay genuine already-awarded reward events before the five-fish objective finishes.
                    // No synthetic fish rewards or direct calls to AddObjectiveProgress.
                    foreach (var original in credited)
                    {
                        for (var attempt = 0; attempt < 3; attempt++)
                        {
                            var duplicate = new FishCaughtEvent(original, fisher);
                            SEntMan.EventBus.RaiseLocalEvent(original, ref duplicate);
                        }
                    }
                    Assert.That(run!.ObjectiveCompleted, Is.False);
                    Assert.That(AssertCatch(expectedPoints), Is.EqualTo(caught));
                });
                // Let the first physical reward settle and the full native cast cooldown expire
                // before a second legitimate catch on this same held stock rod.
                await Pair.RunTicksSync(Pair.SecondsToTicks(replay && expectedPoints < catchCount ? 2.6f : 1f));
                await Server.WaitAssertion(() => Assert.That(AssertCatch(expectedPoints), Is.EqualTo(caught)));
                if (mixed)
                    TestContext.Out.WriteLine($"{domain}/{expectedWater} actual mixed attempt {attempts}/{attemptLimit}: {mixedOutcome!.Value.Kind} {selected} uid={caught}; points={expectedPoints}; {pulses} accepted stock inputs at {cadence} ticks each.");
                else
                    TestContext.Out.WriteLine($"{domain}/{expectedWater} catch {catchIndex + 1}/{catchCount}: {selected}; {pulses} accepted stock inputs at {cadence} ticks each.");
            }
            if (replay)
            {
                Assert.That(expectedPoints, Is.EqualTo(catchCount), "Two distinct genuine fish are required; landed junk is not a fish. Do not retry failed catches.");
                Assert.That(credited, Has.Count.EqualTo(attempts));
            }
        }
        finally
        {
            await Server.WaitPost(() =>
            {
                if (fisher != default && session.AttachedEntity == fisher)
                    Server.PlayerMan.SetAttachedEntity(session, previousAttachment);
                if (run?.DomainMapUid is not null)
                {
                    run.ActiveConnections.Remove(fisher);
                    quantum.StopDomain((server, run), immediate: true);
                }
            });
        }

        EntityUid AssertCatch(int expectedCount)
        {
            Assert.That(pulses, Is.Positive);
            Assert.That(SEntMan.HasComponent<ActiveFisherComponent>(fisher), Is.False);
            Assert.That(SEntMan.HasComponent<ActiveFishingRodComponent>(rod), Is.False);
            Assert.That(SComp<FishingRodComponent>(rod).FishingLure, Is.Null);
            Assert.That(SEntMan.Deleted(lure), Is.True);
            Assert.That(hands.IsHolding(fisher, rod), Is.True);
            Assert.That(run!.ObjectivePoints, Is.EqualTo(expectedCount), "Each distinct genuine fish grants one objective point; junk grants none.");
            var catches = FishOnMap(grid);
            catches.ExceptWith(baseline);
            if (mixed)
            {
                Assert.That(SEntMan.HasComponent<PendingMixedLegacyFishingComponent>(rod), Is.False);
                var debris = JunkOnMap(grid);
                debris.ExceptWith(junkBaseline);
                var isFish = mixedOutcome!.Value.Kind == FishingCatchKind.Fish;
                Assert.That(catches, Has.Count.EqualTo(isFish ? 1 : 0));
                Assert.That(debris, Has.Count.EqualTo(isFish ? 0 : 1));
                catches.UnionWith(debris);
            }
            Assert.That(catches, Has.Count.EqualTo(1));
            var caught = catches.Single();
            Assert.That(SComp<MetaDataComponent>(caught).EntityPrototype?.ID, Is.EqualTo(selected));
            if (mixed)
            {
                var isFish = mixedOutcome!.Value.Kind == FishingCatchKind.Fish;
                Assert.That(SEntMan.HasComponent<ItemComponent>(caught), Is.True);
                Assert.That(SEntMan.HasComponent<FishComponent>(caught), Is.EqualTo(isFish));
                Assert.That(SEntMan.HasComponent<BitrunningFishObjectiveCreditedComponent>(caught), Is.EqualTo(isFish));
            }
            return caught;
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

    private HashSet<EntityUid> JunkOnMap(EntityUid grid)
    {
        var mapUid = SComp<TransformComponent>(grid).MapUid;
        HashSet<EntityUid> result = [];
        var query = SEntMan.AllEntityQueryEnumerator<MetaDataComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var metadata, out var xform))
        {
            if (xform.MapUid == mapUid && PublicFishingMixedCatchTableTest.Junk.Contains(metadata.EntityPrototype?.ID ?? string.Empty))
                result.Add(uid);
        }
        return result;
    }

    private static string[] Allowed(string zone) => zone switch
    {
        "ArcaneLoneStarCoveFishingWater" =>
        [
            "ArcaneFishBlacktailShiner", "ArcaneFishBluegill", "ArcaneFishGoldenShiner", "ArcaneFishGrassPickerel",
            "ArcaneFishGreenSunfish", "ArcaneFishRedearSunfish", "ArcaneFishSpottedBass", "ArcaneFishWhiteCrappie",
        ],
        "ArcaneLoneStarDamFishingWater" =>
        [
            "ArcaneFishBlacktailShiner", "ArcaneFishBluegill", "ArcaneFishChannelCatfish", "ArcaneFishGreenSunfish",
            "ArcaneFishRedearSunfish", "ArcaneFishSmallmouthBuffalo", "ArcaneFishWhiteCrappie",
        ],
        "ArcaneBreezeBayFishingZone" => ["FishBass", "FishBlueFintuna", "FishCat", "FishSilver", "FishTropical"],
        _ => throw new ArgumentOutOfRangeException(nameof(zone)),
    };
}
