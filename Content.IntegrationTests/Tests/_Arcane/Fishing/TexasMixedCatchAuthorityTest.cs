#nullable enable
using System.Linq;
using System.Numerics;
using Content.Arcane.Client.Fishing;
using Content.Arcane.Server.Fishing;
using Content.Arcane.Shared.Fishing;
using Content.Goobstation.Shared.Fishing.Components;
using Content.Goobstation.Shared.Fishing.Events;
using Content.Goobstation.Shared.Fishing.Systems;
using Content.IntegrationTests.Fixtures;
using Content.Server.Gravity;
using Content.Shared.Gravity;
using Content.Shared.Item;
using Content.Shared.PAI;
using Content.Shared.Actions;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Throwing;
using Robust.Shared.Containers;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Components;
using Robust.Shared.Timing;
using Robust.Shared.Utility;
using Robust.UnitTesting.Pool;

namespace Content.IntegrationTests.Tests._Arcane.Fishing;

/// <summary>
/// Private direct-grid proof, not domain admission, public enablement or payout.
/// </summary>
public sealed class TexasMixedCatchAuthorityTest : GameTest
{
    private const string BankFish = "ArcaneFishBluegill";
    private const string Junk = "ScrapPAI";
    private static readonly ResPath StockPath = new("/Maps/_Arcane/Bitrun/fishing/lone-star-lake.yml");
    private static readonly Vector2i[] LaneTiles = [new(10,10), new(11,10), new(12,10), new(13,10), new(14,10), new(15,10)];

    // These private tables select existing real stock entities, not fake rewards.
    [TestPrototypes]
    private const string Prototypes = """
- type: entity
  id: TestMixedTexasLegacyFishWater
  parent: ArcaneLoneStarCoveFishingWater
  components:
  - type: FishingWaterProfile
    region: fishing-water-region-texas
    sector: fishing-water-sector-brushy-cove
    externalCycle: false
  - type: FishingSpot
    zoneWater: true
    fishList: !type:NestedSelector
      tableId: ArcaneLoneStarCoveFishTable
    mixedCatchTable: TestMixedTexasFish
    fishDefaultTimer: 0.1
    fishTimerVariety: 0

- type: entity
  id: TestMixedTexasLegacyJunkWater
  parent: ArcaneLoneStarCoveFishingWater
  components:
  - type: FishingWaterProfile
    region: fishing-water-region-texas
    sector: fishing-water-sector-brushy-cove
    externalCycle: false
  - type: FishingSpot
    zoneWater: true
    fishList: !type:NestedSelector
      tableId: ArcaneLoneStarCoveFishTable
    mixedCatchTable: TestMixedTexasJunk
    fishDefaultTimer: 0.1
    fishTimerVariety: 0

- type: entity
  id: TestMixedTexasMeasuredFishWater
  parent: ArcaneLoneStarCoveFishingWater
  components:
  - type: FishingWaterProfile
    region: fishing-water-region-texas
    sector: fishing-water-sector-brushy-cove
    externalCycle: true
  - type: FishingSpot
    zoneWater: true
    fishList: !type:NestedSelector
      tableId: ArcaneLoneStarCoveFishTable
    mixedCatchTable: TestMixedTexasFish
    fishDefaultTimer: 0.1
    fishTimerVariety: 0

- type: entity
  id: TestMixedTexasMeasuredJunkWater
  parent: ArcaneLoneStarCoveFishingWater
  components:
  - type: FishingWaterProfile
    region: fishing-water-region-texas
    sector: fishing-water-sector-brushy-cove
    externalCycle: true
  - type: FishingSpot
    zoneWater: true
    fishList: !type:NestedSelector
      tableId: ArcaneLoneStarCoveFishTable
    mixedCatchTable: TestMixedTexasJunk
    fishDefaultTimer: 0.1
    fishTimerVariety: 0

- type: entity
  id: TestMixedTexasMeasuredCautiousWater
  parent: TestMixedTexasMeasuredFishWater
  components:
  - type: FishingSpot
    mixedCatchTable: TestMixedTexasCautious

- type: entity
  id: TestMixedTexasMeasuredWrapperWater
  parent: TestMixedTexasMeasuredJunkWater
  components:
  - type: FishingSpot
    mixedCatchTable: TestMixedTexasWrapper

- type: entity
  id: TestMixedTexasMeasuredBucketWater
  parent: TestMixedTexasMeasuredJunkWater
  components:
  - type: FishingSpot
    mixedCatchTable: TestMixedTexasBucket

- type: entityTable
  id: TestMixedTexasFish
  table: !type:EntSelector
    id: ArcaneFishBluegill

- type: entityTable
  id: TestMixedTexasJunk
  table: !type:EntSelector
    id: ScrapPAI

- type: entityTable
  id: TestMixedTexasCautious
  table: !type:EntSelector
    id: ArcaneFishWhiteCrappie

- type: entityTable
  id: TestMixedTexasWrapper
  table: !type:EntSelector
    id: FoodPacketChocolateTrash

- type: entityTable
  id: TestMixedTexasBucket
  table: !type:EntSelector
    id: Bucket
""";

    // One directed ItemComponent/FishCaughtEvent subscription shared by the test assembly.
    // The existing mixed-catch event stream is unchanged; the legacy achievement fixture
    // also checks the event's Fish payload against the real receiver UID.
    internal sealed class MixedCatchEventObserver : EntitySystem
    {
        private EntityUid? _actor;
        public List<EntityUid> Events { get; } = [];
        public List<EntityUid> FishPayloads { get; } = [];

        public override void Initialize()
        {
            SubscribeLocalEvent<ItemComponent, FishCaughtEvent>(OnCaught);
        }

        public void Arm(EntityUid actor)
        {
            _actor = actor;
            Events.Clear();
            FishPayloads.Clear();
        }

        public void Disarm()
        {
            _actor = null;
            Events.Clear();
            FishPayloads.Clear();
        }

        private void OnCaught(Entity<ItemComponent> item, ref FishCaughtEvent args)
        {
            if (_actor is not null && _actor == args.User)
            {
                Events.Add(item.Owner);
                FishPayloads.Add(args.Fish);
            }
        }
    }

    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true, ServerSeed = 47301 };

    [TestCase(false, false, false)]
    [TestCase(true, false, false)]
    [TestCase(true, true, false)]
    [TestCase(false, false, true)]
    [TestCase(true, false, true)]
    public async Task LegacyRealBiteAndRetrieveGiveOneTypedStockOutcome(bool junk, bool recall, bool dropBeforeAward)
    {
        const float originX = 7.5f, originY = 10.5f, aimX = 11.5f;
        var profile = junk ? "TestMixedTexasLegacyJunkWater" : "TestMixedTexasLegacyFishWater";
        await Pair.CreateTestMap();
        var ctx = new ShoreContext();
        var cadence = Pair.SecondsToTicks(0.095f);
        var started = false;
        NetEntity netRod = default;
        try
        {
            await Server.WaitAssertion(() =>
            {
                Assert.That(cadence * SGameTiming.TickPeriod.TotalSeconds, Is.InRange(0.095, 0.105));
                Setup(ctx, profile, new Vector2(originX, originY), isMeasuredRod: false);
                Assert.That(SComp<FishingRodComponent>(ctx.Rod).ExternalCycle, Is.False);
                netRod = SEntMan.GetNetEntity(ctx.Rod);
                Launch(ctx, new Vector2(aimX, originY));
            });

            for (var elapsed = 0; elapsed < Pair.SecondsToTicks(45) && !started; elapsed += cadence)
            {
                await Pair.RunTicksSync(cadence);
                await Server.WaitAssertion(() =>
                {
                    Assert.That(SComp<FishingRodComponent>(ctx.Rod).FishingLure, Is.EqualTo(ctx.Lure));
                    started = SEntMan.HasComponent<ActiveFisherComponent>(ctx.Actor);
                });
            }

            Assert.That(started, Is.True, "Native legacy bite missing.");
            await Server.WaitAssertion(() =>
            {
                var cell = AssertStableLure(ctx, profile);
                Assert.That(LaneTiles, Does.Contain(cell));
                var active = SComp<ActiveFishingRodComponent>(ctx.Rod);
                Assert.That(active.FishDifficulty, Is.EqualTo(FishComponent.DefaultDifficulty));
                Assert.That(active.Fish, Is.Null, "Mixed prototype identity must never enter networked state.");
                Assert.That(active.ServerAuthoritativeBite, Is.True);
                Assert.That(FishOnGrid(ctx.Grid), Is.EquivalentTo(ctx.Baseline));
            });

            await Pair.RunTicksSync(3);
            await Client.WaitAssertion(() =>
            {
                var rod = CEntMan.GetEntity(netRod);
                Assert.That(CEntMan.TryGetComponent(rod, out ActiveFishingRodComponent? active), Is.True);
                Assert.That(active!.ServerAuthoritativeBite, Is.True);
                Assert.That(active.FishDifficulty, Is.EqualTo(FishComponent.DefaultDifficulty));
                Assert.That(active.Fish, Is.Null);
                Assert.That(CEntMan.HasComponent<PendingMixedLegacyFishingComponent>(rod), Is.False);
            });

            if (recall)
            {
                await Server.WaitAssertion(() =>
                {
                    var action = new PullFishingLureActionEvent { Performer = ctx.Actor };
                    SEntMan.EventBus.RaiseLocalEvent(ctx.Rod, action);
                    Assert.That(SComp<FishingRodComponent>(ctx.Rod).FishingLure, Is.Null);
                    Assert.That(SEntMan.HasComponent<PendingMixedLegacyFishingComponent>(ctx.Rod), Is.False);
                });
                await Pair.RunTicksSync(Pair.SecondsToTicks(1));
                await Server.WaitAssertion(() =>
                {
                    Assert.That(FishOnGrid(ctx.Grid), Is.EquivalentTo(ctx.Baseline));
                    Assert.That(DebrisOnGrid(ctx.Grid), Is.EquivalentTo(ctx.JunkBaseline));
                    Assert.That(SEntMan.System<MixedCatchEventObserver>().Events, Is.Empty);
                });
                return;
            }

            var finished = false;
            var dropped = false;
            var hands = SEntMan.System<SharedHandsSystem>();
            for (var elapsed = 0; elapsed < Pair.SecondsToTicks(20) && !finished; elapsed += cadence)
            {
                await Server.WaitAssertion(() =>
                {
                    if (!SEntMan.TryGetComponent<ActiveFisherComponent>(ctx.Actor, out var active))
                    {
                        finished = true;
                        return;
                    }

                    var before = active.TotalProgress;
                    Assert.That(hands.TryUseItemInHand(ctx.Actor), Is.True);
                    Assert.That(active.TotalProgress, Is.GreaterThan(before));
                    if (dropBeforeAward && active.TotalProgress >= 1f)
                    {
                        Assert.That(hands.TryDrop(ctx.Actor, ctx.Rod, doDropInteraction: false, playSound: false), Is.True);
                        dropped = true;
                    }
                });
                if (!finished)
                    await Pair.RunTicksSync(cadence);
            }

            if (dropBeforeAward)
            {
                Assert.That(dropped, Is.True, "Drop the genuine rod after a real use reaches award threshold.");
                await Server.WaitAssertion(() =>
                {
                    Assert.That(SComp<FishingRodComponent>(ctx.Rod).FishingLure, Is.Null);
                    Assert.That(FishOnGrid(ctx.Grid), Is.EquivalentTo(ctx.Baseline));
                    Assert.That(DebrisOnGrid(ctx.Grid), Is.EquivalentTo(ctx.JunkBaseline));
                    Assert.That(SEntMan.System<MixedCatchEventObserver>().Events, Is.Empty);
                    var actions = SEntMan.System<SharedActionsSystem>().GetActions(ctx.Actor).Select(x => x.Owner);
                    Assert.That(actions, Does.Not.Contain(SComp<FishingRodComponent>(ctx.Rod).ThrowLureActionEntity));
                });
                return;
            }

            await Server.WaitAssertion(() => AssertOneRealOutcome(ctx, junk));
            await Pair.RunTicksSync(Pair.SecondsToTicks(1));
            await Server.WaitAssertion(() => AssertOneRealOutcome(ctx, junk));
        }
        finally
        {
            await Cleanup(ctx);
        }
    }

    [TestCase("removed")]
    [TestCase("replaced")]
    [TestCase("table")]
    public async Task LegacyMixedBiteAbortsWhenSettledWaterChanges(string change)
    {
        const string profile = "TestMixedTexasLegacyJunkWater";
        await Pair.CreateTestMap();
        var ctx = new ShoreContext();
        try
        {
            await Server.WaitAssertion(() =>
            {
                Setup(ctx, profile, new Vector2(7.5f, 10.5f), isMeasuredRod: false);
                var waterSystem = SEntMan.System<SharedFishingWaterSystem>();
                var grid = SComp<MapGridComponent>(ctx.Grid);
                foreach (var tile in LaneTiles)
                {
                    Assert.That(waterSystem.TryGetWater((ctx.Grid, grid), tile, out var water, out _), Is.True);
                    SComp<FishingSpotComponent>(water).FishDefaultTimer = 2f;
                }
                Launch(ctx, new Vector2(11.5f, 10.5f));
            });
            var settled = false;
            for (var t = 0; t < Pair.SecondsToTicks(8) && !settled; t++)
            {
                await Pair.RunTicksSync(1);
                await Server.WaitAssertion(() =>
                    settled = SEntMan.HasComponent<PendingMixedLegacyFishingComponent>(ctx.Rod));
            }
            Assert.That(settled, Is.True, "Use a real landed lure before changing the water.");
            await Server.WaitAssertion(() =>
            {
                AssertStableLure(ctx, profile);
                var zones = SEntMan.System<FishingZoneSystem>();
                Assert.That(zones.TryGetZone(ctx.Lure, out var zone), Is.True);
                Assert.That(SEntMan.HasComponent<ActiveFisherComponent>(ctx.Actor), Is.False);
                var source = SComp<TransformComponent>(zone.Owner).Coordinates;
                if (change == "table")
                {
                    zone.Comp.MixedCatchTable = "TestMixedTexasFish";
                }
                else
                {
                    SEntMan.DeleteEntity(zone.Owner);
                    if (change == "replaced")
                    {
                        var replacement = SSpawnAtPosition(profile, source);
                        Assert.That(zones.TryGetZone(ctx.Lure, out var resolved), Is.True);
                        Assert.That(resolved.Owner, Is.EqualTo(replacement).And.Not.EqualTo(zone.Owner));
                    }
                }
            });
            await Pair.RunTicksSync(Pair.SecondsToTicks(3));
            await Server.WaitAssertion(() =>
            {
                Assert.That(SEntMan.HasComponent<PendingMixedLegacyFishingComponent>(ctx.Rod), Is.False);
                Assert.That(SEntMan.HasComponent<ActiveFisherComponent>(ctx.Actor), Is.False);
                var rod = SComp<FishingRodComponent>(ctx.Rod);
                Assert.That(rod.FishingLure, Is.Null);
                var actions = SEntMan.System<SharedActionsSystem>().GetActions(ctx.Actor).Select(x => x.Owner).ToHashSet();
                Assert.That(actions, Does.Contain(rod.ThrowLureActionEntity));
                Assert.That(actions, Does.Not.Contain(rod.PullLureActionEntity));
                Assert.That(FishOnGrid(ctx.Grid), Is.EquivalentTo(ctx.Baseline));
                Assert.That(DebrisOnGrid(ctx.Grid), Is.EquivalentTo(ctx.JunkBaseline));
                Assert.That(SEntMan.System<MixedCatchEventObserver>().Events, Is.Empty);
            });
        }
        finally
        {
            await Cleanup(ctx);
        }
    }

    [TestCase("removed")]
    [TestCase("replaced")]
    [TestCase("table")]
    [TestCase("debit-callback")]
    [TestCase("unchanged")]
    public async Task MeasuredCautiousMixedBiteUsesExactSettledWaterUntilBaitDebitCompletes(string change)
    {
        const string profile = "TestMixedTexasMeasuredCautiousWater";
        await Pair.CreateTestMap();
        var ctx = new ShoreContext();
        var cycle = SEntMan.System<FloatCycleSystem>();
        var handed = SEntMan.System<SharedHandsSystem>();
        var bait = EntityUid.Invalid;
        var reserve = EntityUid.Invalid;
        ContainerSlot baitSlot = null!;
        MixedDebitWaterReplacementProbeComponent? probe = null;
        HashSet<EntityUid> baitBaseline = [];
        HashSet<EntityUid> BaitOnMap()
        {
            var map = SComp<TransformComponent>(ctx.Grid).MapUid;
            var query = SEntMan.AllEntityQueryEnumerator<ItemComponent, TransformComponent, MetaDataComponent>();
            HashSet<EntityUid> found = [];
            while (query.MoveNext(out var uid, out _, out var xform, out var metadata))
            {
                if (xform.MapUid == map && metadata.EntityPrototype?.ID is ("ArcaneFishingBaitBread" or "ArcaneFishingBaitDough"))
                    found.Add(uid);
            }
            return found;
        }

        try
        {
            await Server.WaitAssertion(() =>
            {
                Setup(ctx, profile, new Vector2(7.5f, 10.5f), isMeasuredRod: true);
                Assert.That(SComp<FishingRodComponent>(ctx.Rod).ExternalCycle, Is.True);
                var origin = new EntityCoordinates(ctx.Grid, new Vector2(7.5f, 10.5f));
                foreach (var (slot, id) in new[]
                {
                    (FishingRigSlot.Body, "ArcaneFishingBodyWood"),
                    (FishingRigSlot.Reel, "ArcaneFishingTackleReelOpenSpin"),
                    (FishingRigSlot.Line, "ArcaneFishingTackleLineMono"),
                    (FishingRigSlot.Terminal, "ArcaneFishingTackleHookBarbed"),
                    (FishingRigSlot.Float, "ArcaneFishingTackleFloatPear"),
                })
                {
                    var item = SSpawnAtPosition(id, origin);
                    Assert.That(handed.TryPickupAnyHand(ctx.Actor, item, animate: false), Is.True);
                    Assert.That(SEntMan.System<FishingRigSystem>().TryInstall(ctx.Actor, ctx.Rod, slot, item, null), Is.True);
                }

                SEntMan.EnsureComponent<FishingBaitSlotComponent>(ctx.Rod);
                var containers = SEntMan.System<SharedContainerSystem>();
                baitSlot = containers.EnsureContainer<ContainerSlot>(ctx.Rod, "fishing-bait");
                baitBaseline = BaitOnMap();
                bait = SSpawnAtPosition("ArcaneFishingBaitBread", origin);
                reserve = SSpawnAtPosition("ArcaneFishingBaitDough", origin);
                Assert.That(containers.Insert(bait, baitSlot), Is.True);
                Launch(ctx, new Vector2(11.5f, 10.5f));
            });

            await WaitForPhase(ctx, FloatPhase.Settled, Pair.SecondsToTicks(8), 1);
            TimeSpan first = default;
            await Server.WaitAssertion(() =>
            {
                AssertStableLure(ctx, profile);
                first = cycle.GetSettledBiteDeadline(ctx.Actor)!.Value;
                Assert.That(baitSlot.ContainedEntity, Is.EqualTo(bait));
            });

            // Reaching the new deadline while staying Settled proves the actual cautious
            // White Crappie was rolled and the +0.6s delay happened; no state injection.
            var postponed = false;
            for (var tick = 0; tick < Pair.SecondsToTicks(2) && !postponed; tick++)
            {
                await Pair.RunTicksSync(1);
                await Server.WaitAssertion(() =>
                {
                    Assert.That(cycle.GetState(ctx.Actor)?.Phase, Is.EqualTo(FloatPhase.Settled));
                    postponed = cycle.GetSettledBiteDeadline(ctx.Actor) is { } later && later > first;
                });
            }
            Assert.That(postponed, Is.True, "Require a real rolled cautious bite before invalidating water.");
            await Server.WaitAssertion(() =>
            {
                Assert.That(cycle.GetSettledBiteDeadline(ctx.Actor), Is.EqualTo(first + TimeSpan.FromSeconds(0.6)));
                Assert.That(baitSlot.ContainedEntity, Is.EqualTo(bait));
                Assert.That(SEntMan.Deleted(bait), Is.False);
                var zones = SEntMan.System<FishingZoneSystem>();
                Assert.That(zones.TryGetZone(ctx.Lure, out var zone), Is.True);
                var position = SComp<TransformComponent>(zone.Owner).Coordinates;
                if (change == "table")
                {
                    zone.Comp.MixedCatchTable = "TestMixedTexasJunk";
                }
                else if (change == "debit-callback")
                {
                    // The native removal event is synchronous during deletion of the reserved portion.
                    probe = SEntMan.AddComponent<MixedDebitWaterReplacementProbeComponent>(ctx.Rod);
                    probe.Bait = bait;
                    probe.Slot = baitSlot;
                    probe.Water = zone.Owner;
                    probe.Position = position;
                    probe.Profile = profile;
                }
                else if (change != "unchanged")
                {
                    SEntMan.DeleteEntity(zone.Owner);
                    if (change == "replaced")
                    {
                        var replacement = SSpawnAtPosition(profile, position);
                        Assert.That(zones.TryGetZone(ctx.Lure, out var current), Is.True);
                        Assert.That(current.Owner, Is.EqualTo(replacement).And.Not.EqualTo(zone.Owner));
                        Assert.That(current.Comp.MixedCatchTable?.Id, Is.EqualTo("TestMixedTexasCautious"));
                    }
                }
            });
            await Pair.RunTicksSync(Pair.SecondsToTicks(1));
            if (change == "unchanged")
            {
                await Server.WaitAssertion(() =>
                {
                    Assert.That(cycle.GetState(ctx.Actor)?.Phase, Is.EqualTo(FloatPhase.Nibble));
                    Assert.That(SEntMan.Deleted(bait), Is.True);
                    Assert.That(baitSlot.ContainedEntity, Is.Null);
                    Assert.That(BaitOnMap(), Is.EquivalentTo(baitBaseline.Append(reserve)));
                    Assert.That(FishOnGrid(ctx.Grid), Is.EquivalentTo(ctx.Baseline));
                    Assert.That(DebrisOnGrid(ctx.Grid), Is.EquivalentTo(ctx.JunkBaseline));
                    SEntMan.EventBus.RaiseLocalEvent(ctx.Rod, new PullFishingLureActionEvent { Performer = ctx.Actor });
                });
                await Pair.RunTicksSync(3);
            }
            await Server.WaitAssertion(() =>
            {
                Assert.That(cycle.GetState(ctx.Actor), Is.Null);
                Assert.That(SComp<FishingRodComponent>(ctx.Rod).FishingLure, Is.Null);
                if (change == "debit-callback")
                {
                    Assert.That(probe!.Fired, Is.True, "Real bait removal must run the replacement callback.");
                    Assert.That(probe.Replacement, Is.Not.EqualTo(probe.Water));
                    Assert.That(SComp<MetaDataComponent>(probe.Replacement).EntityPrototype?.ID, Is.EqualTo(profile));
                    // A valid portion was deleted before the callback. Never recreate it, never award a catch.
                    Assert.That(SEntMan.Deleted(bait), Is.True);
                    Assert.That(baitSlot.ContainedEntity, Is.Null);
                }
                else if (change != "unchanged")
                {
                    Assert.That(SEntMan.Deleted(bait), Is.False);
                    Assert.That(baitSlot.ContainedEntity, Is.EqualTo(bait));
                }
                Assert.That(SEntMan.Deleted(reserve), Is.False);
                var expectedBait = baitBaseline.Append(reserve);
                if (change is not ("debit-callback" or "unchanged"))
                    expectedBait = expectedBait.Append(bait);
                Assert.That(BaitOnMap(), Is.EquivalentTo(expectedBait),
                    "No substituted or duplicate bait anywhere on the test map.");
                Assert.That(FishOnGrid(ctx.Grid), Is.EquivalentTo(ctx.Baseline));
                Assert.That(DebrisOnGrid(ctx.Grid), Is.EquivalentTo(ctx.JunkBaseline));
                Assert.That(SEntMan.System<MixedCatchEventObserver>().Events, Is.Empty);
            });
        }
        finally
        {
            await Cleanup(ctx);
        }
    }

    [TestCase("TestMixedTexasMeasuredFishWater", BankFish, "normal")]
    [TestCase("TestMixedTexasMeasuredJunkWater", Junk, "normal")]
    [TestCase("TestMixedTexasMeasuredWrapperWater", "FoodPacketChocolateTrash", "rollback")]
    [TestCase("TestMixedTexasMeasuredBucketWater", "Bucket", "shore")]
    [TestCase("TestMixedTexasMeasuredJunkWater", Junk, "redirect")]
    public async Task MeasuredRealSettlementBiteAndRetrieveGiveOneTypedStockOutcome(
        string profile, string rewardId, string scenario)
    {
        var junk = rewardId != BankFish;
        await Pair.CreateTestMap();
        var ctx = new ShoreContext { ExpectedJunk = rewardId };
        var cycle = SEntMan.System<FloatCycleSystem>();
        var published = SEntMan.System<VerifiedCatchPublicationProbeSystem>();
        var hands = SEntMan.System<SharedHandsSystem>();
        NetEntity castAction = default;
        NetCoordinates castTarget = default;
        var started = false;
        uint nonce = 0;
        try
        {
            await Server.WaitAssertion(() =>
            {
                Setup(ctx, profile, new Vector2(7.5f, 10.5f), isMeasuredRod: true);
                published.Arm(ctx.Actor);
                Assert.That(SComp<FishingRodComponent>(ctx.Rod).ExternalCycle, Is.True);
                foreach (var (slot, id) in new[]
                {
                    (FishingRigSlot.Body, "ArcaneFishingBodyWood"),
                    (FishingRigSlot.Reel, "ArcaneFishingTackleReelOpenSpin"),
                    (FishingRigSlot.Line, "ArcaneFishingTackleLineMono"),
                    (FishingRigSlot.Terminal, "ArcaneFishingTackleHookBarbed"),
                    (FishingRigSlot.Float, "ArcaneFishingTackleFloatPear"),
                })
                {
                    var item = SSpawnAtPosition(id, new EntityCoordinates(ctx.Grid, new Vector2(7.5f, 10.5f)));
                    Assert.That(hands.TryPickupAnyHand(ctx.Actor, item, animate: false), Is.True);
                    Assert.That(SEntMan.System<FishingRigSystem>().TryInstall(ctx.Actor, ctx.Rod, slot, item, null), Is.True);
                }
                Assert.That(hands.GetActiveItem(ctx.Actor), Is.EqualTo(ctx.Rod));

                // Ordinary Cove water on the neighboring original ray remains ineligible for this exact rig.
                var negative = new ThrowFishingLureActionEvent
                {
                    Performer = ctx.Actor,
                    Target = new EntityCoordinates(ctx.Grid, new Vector2(11.5f, 11.5f)),
                };
                SEntMan.EventBus.RaiseLocalEvent(ctx.Rod, negative);
                Assert.That(cycle.GetState(ctx.Actor), Is.Null);
                var rod = SComp<FishingRodComponent>(ctx.Rod);
                Assert.That(rod.FishingLure, Is.Null);
                Assert.That(rod.ThrowLureActionEntity, Is.Not.Null);
                castAction = SEntMan.GetNetEntity(rod.ThrowLureActionEntity!.Value);
                castTarget = SEntMan.GetNetCoordinates(new EntityCoordinates(ctx.Grid, new Vector2(11.5f, 10.5f)));
            });

            await Pair.RunTicksSync(8);
            await Client.WaitAssertion(() => CEntMan.EntityNetManager.SendSystemNetworkMessage(
                new RequestPerformActionEvent(castAction, castTarget)));

            for (var tick = 0; tick < 12 && !started; tick++)
            {
                await Pair.RunTicksSync(1);
                await Server.WaitAssertion(() =>
                {
                    var state = cycle.GetState(ctx.Actor);
                    if (state?.Phase != FloatPhase.Cast)
                        return;
                    started = true;
                    nonce = state!.Value.Nonce;
                    var rod = SComp<FishingRodComponent>(ctx.Rod);
                    Assert.That(rod.FishingLure, Is.Not.Null);
                    ctx.Lure = rod.FishingLure!.Value;
                    Assert.That(SEntMan.HasComponent<ThrownItemComponent>(ctx.Lure), Is.True);
                    Assert.That(SComp<FishingLureComponent>(ctx.Lure).ExternalCycle, Is.True);
                });
            }
            Assert.That(started, Is.True, "Client targetless native Cast not accepted.");

            await WaitForPhase(ctx, FloatPhase.Settled, Pair.SecondsToTicks(8), 1);
            await Server.WaitAssertion(() =>
            {
                Assert.That(LaneTiles, Does.Contain(AssertStableLure(ctx, profile)));
                Assert.That(FishOnGrid(ctx.Grid), Is.EquivalentTo(ctx.Baseline));
            });

            await WaitForPhase(ctx, FloatPhase.Nibble, Pair.SecondsToTicks(40), 3);
            await Pair.RunTicksSync(3);
            await Client.WaitAssertion(() =>
            {
                var contact = CEntMan.System<FloatCycleClientSystem>().CurrentView;
                Assert.That(contact?.Phase, Is.EqualTo(FloatPhase.Nibble));
                Assert.That(contact?.Presentation, Is.EqualTo(FloatLinePresentation.NeutralContact),
                    "Both possible results reach the same pre-strike owner cue.");
            });

            var struck = false;
            for (var tick = 0; tick < Pair.SecondsToTicks(7) && !struck; tick++)
            {
                await Server.WaitAssertion(() =>
                {
                    var state = cycle.GetState(ctx.Actor);
                    Assert.That(state?.Phase, Is.EqualTo(FloatPhase.Nibble));
                    var b = state!.Value;
                    var now = Server.ResolveDependency<IGameTiming>().CurTime;
                    var (pos, _) = FloatStrikeTiming.Sample(now, b.NibbleStartedAt, b.NibbleEndsAt);
                    var (min, max) = FloatStrikeTiming.SampleZone(now, b.NibbleStartedAt,
                        b.StrikeZoneMin, b.StrikeZoneMax);
                    if (!FloatStrikeTiming.IsInside(pos, min, max))
                        return;
                    Assert.That(hands.TryUseItemInHand(ctx.Actor), Is.True);
                    Assert.That(cycle.GetState(ctx.Actor)?.Phase, Is.EqualTo(FloatPhase.Strike));
                    struck = true;
                });
                if (!struck)
                    await Pair.RunTicksSync(1);
            }
            Assert.That(struck, Is.True);

            if (junk)
            {
                Vector2 before = default;
                float initialLine = 0f;
                await Server.WaitAssertion(() =>
                {
                    before = SComp<TransformComponent>(ctx.Lure).Coordinates.Position;
                    initialLine = cycle.GetState(ctx.Actor)!.Value.ReelRemaining;
                    Assert.That(cycle.TryIntent(ctx.Actor, nonce, FloatIntent.Release), Is.True);
                });
                // Several consecutive real release leases, then no input while the line rests.
                for (var i = 0; i < 4; i++)
                {
                    await Pair.RunTicksSync(Pair.SecondsToTicks(0.35f));
                    await Server.WaitAssertion(() =>
                    {
                        Assert.That(cycle.GetState(ctx.Actor)?.Phase, Is.EqualTo(FloatPhase.Fight));
                        Assert.That(cycle.TryIntent(ctx.Actor, nonce, FloatIntent.Release), Is.True);
                    });
                }
                await Pair.RunTicksSync(Pair.SecondsToTicks(0.8f));
                await Server.WaitAssertion(() =>
                {
                    var current = cycle.GetState(ctx.Actor);
                    Assert.That(current?.Phase, Is.EqualTo(FloatPhase.Fight), "A slack passive object cannot escape.");
                    Assert.That(current!.Value.ReelRemaining, Is.EqualTo(initialLine).Within(0.001f));
                    Assert.That(Vector2.Distance(before, SComp<TransformComponent>(ctx.Lure).Coordinates.Position),
                        Is.LessThan(0.001f), "Easing alone cannot tow a passive lure away.");
                    Assert.That(cycle.TryIntent(ctx.Actor, nonce + 1, FloatIntent.Pull), Is.False);
                });
                await Client.WaitAssertion(() =>
                {
                    var current = CEntMan.System<FloatCycleClientSystem>().CurrentView;
                    Assert.That(current?.Presentation, Is.EqualTo(FloatLinePresentation.PassiveMeasuredLoad));
                    Assert.That(current?.TensionPercent, Is.EqualTo(0));
                });
            }

            if (scenario is "rollback" or "redirect")
            {
                EntityCoordinates before = default;
                float initialLine = 0f;
                PassiveReelMoveProbeComponent probe = default!;
                await Server.WaitAssertion(() =>
                {
                    before = SComp<TransformComponent>(ctx.Lure).Coordinates;
                    Assert.That(Vector2.Distance(before.Position,
                        SComp<TransformComponent>(ctx.Actor).Coordinates.Position), Is.GreaterThan(3.1f));
                    initialLine = cycle.GetState(ctx.Actor)!.Value.ReelRemaining;
                    probe = SEntMan.AddComponent<PassiveReelMoveProbeComponent>(ctx.Lure);
                    probe.RedirectTo = scenario == "rollback" ? before : before.Offset(new Vector2(0f, 0.07f));
                    Assert.That(cycle.TryIntent(ctx.Actor, nonce, FloatIntent.Pull), Is.True);
                });
                await Pair.RunTicksSync(1);
                await Server.WaitAssertion(() =>
                {
                    Assert.That(probe.Fired, Is.True, "A genuine reel-in movement must trigger the fixture.");
                    Assert.That(DebrisOnGrid(ctx.Grid), Is.EquivalentTo(ctx.JunkBaseline));
                    Assert.That(FishOnGrid(ctx.Grid), Is.EquivalentTo(ctx.Baseline));
                    Assert.That(SEntMan.System<MixedCatchEventObserver>().Events, Is.Empty);
                    Assert.That(published.Observed, Is.Empty);
                    var current = cycle.GetState(ctx.Actor);
                    if (scenario == "rollback")
                    {
                        Assert.That(current?.Phase, Is.EqualTo(FloatPhase.Fight));
                        Assert.That(current!.Value.ReelRemaining, Is.EqualTo(initialLine).Within(0.0001f));
                    }
                    else
                    {
                        Assert.That(current, Is.Null, "Diverted lure must fail closed without award.");
                        Assert.That(SComp<FishingRodComponent>(ctx.Rod).FishingLure, Is.Null);
                        Assert.That(cycle.TryIntent(ctx.Actor, nonce, FloatIntent.Pull), Is.False);
                    }
                });
                await Pair.RunTicksSync(1);
                if (scenario == "redirect")
                {
                    await Pair.RunTicksSync(3);
                    await Client.WaitAssertion(() => Assert.That(CEntMan.System<FloatCycleClientSystem>().LastOutcome,
                        Is.EqualTo(FloatOutcome.RetrieveFailed)));
                    return;
                }
                await Server.WaitAssertion(() =>
                {
                    var current = cycle.GetState(ctx.Actor)!.Value;
                    var actor = SComp<TransformComponent>(ctx.Actor).Coordinates.Position;
                    var actual = SComp<TransformComponent>(ctx.Lure).Coordinates.Position;
                    var travel = Vector2.Distance(before.Position, actor) - Vector2.Distance(actual, actor);
                    Assert.That(travel, Is.GreaterThan(0f), "One real pull after a rolled-back step.");
                    Assert.That(initialLine - current.ReelRemaining, Is.EqualTo(travel).Within(0.0002f));
                });
            }

            if (scenario == "shore")
            {
                await Server.WaitAssertion(() =>
                {
                    // Simulate arriving close to shore with no active pull by using the FIRST real
                    // wet tile in the same lane. Neither proximity nor one passive release should collect it.
                    SEntMan.System<SharedTransformSystem>().SetCoordinates(ctx.Lure,
                        new EntityCoordinates(ctx.Grid, new Vector2(10.2f, 10.5f)));
                });
                await Client.WaitAssertion(() => CEntMan.EntityNetManager.SendSystemNetworkMessage(
                    new FloatCycleInputEvent(nonce, FloatIntent.Release)));
                await Pair.RunTicksSync(Pair.SecondsToTicks(0.3f));
                await Server.WaitAssertion(() =>
                {
                    Assert.That(cycle.GetState(ctx.Actor)?.Phase, Is.EqualTo(FloatPhase.Fight));
                    Assert.That(DebrisOnGrid(ctx.Grid), Is.EquivalentTo(ctx.JunkBaseline));
                });
                await Client.WaitAssertion(() => CEntMan.EntityNetManager.SendSystemNetworkMessage(
                    new FloatCycleInputEvent(nonce, FloatIntent.Pull)));
                await Pair.RunTicksSync(Pair.SecondsToTicks(0.25f));
                await Server.WaitAssertion(() => Assert.That(cycle.GetState(ctx.Actor)?.Phase, Is.EqualTo(FloatPhase.Ready)));
            }

            var ready = false;
            for (var i = 0; i < 80 && !ready; i++)
            {
                await Server.WaitAssertion(() =>
                {
                    var state = cycle.GetState(ctx.Actor);
                    Assert.That(state, Is.Not.Null, "Fight retired before ready; inspect real lane length/tension.");
                    ready = state!.Value.Phase == FloatPhase.Ready;
                    if (!ready)
                    {
                        var intent = state.Value.Tension >= 0.65f ? FloatIntent.Release : FloatIntent.Pull;
                        Assert.That(cycle.TryIntent(ctx.Actor, nonce, intent), Is.True);
                    }
                });
                if (!ready)
                    await Pair.RunTicksSync(6);
            }
            Assert.That(ready, Is.True);
            await Pair.RunTicksSync(3);
            await Client.WaitAssertion(() =>
            {
                var current = CEntMan.System<FloatCycleClientSystem>().CurrentView;
                Assert.That(current?.Phase, Is.EqualTo(FloatPhase.Ready));
                Assert.That(current?.Presentation, Is.EqualTo(junk
                    ? FloatLinePresentation.PassiveRetrieve
                    : FloatLinePresentation.Ordinary));
            });
            await Server.WaitAssertion(() =>
            {
                Assert.That(FishOnGrid(ctx.Grid), Is.EquivalentTo(ctx.Baseline), "No reward before native landing input.");
                Assert.That(hands.TryUseItemInHand(ctx.Actor), Is.True);
                Assert.That(cycle.GetState(ctx.Actor), Is.Null);
                AssertOneRealOutcome(ctx, junk);
                Assert.That(published.Observed, Is.Empty, "Junk or private measured outcomes cannot publish a public catch receipt.");
            });
            await Pair.RunTicksSync(Pair.SecondsToTicks(1));
            await Server.WaitAssertion(() =>
            {
                AssertOneRealOutcome(ctx, junk);
                Assert.That(published.Observed, Is.Empty);
            });
            await Client.WaitAssertion(() =>
            {
                var client = CEntMan.System<FloatCycleClientSystem>();
                Assert.That(client.CurrentView, Is.Null);
                Assert.That(client.LastOutcome, Is.EqualTo(junk ? FloatOutcome.JunkLanded : FloatOutcome.Landed));
            });
        }
        finally
        {
            await Cleanup(ctx);
        }
    }

    private void Setup(ShoreContext ctx, string testWater, Vector2 position, bool isMeasuredRod)
    {
        SEntMan.System<SharedMapSystem>().CreateMap(out ctx.Map, runMapInit: true);
        Assert.That(SEntMan.System<MapLoaderSystem>().TryLoadGrid(ctx.Map, StockPath,
            out var loaded), Is.True);
        ctx.Grid = loaded!.Value.Owner;
        Assert.That(SEntMan.HasComponent<FishingWaterProfileGridComponent>(ctx.Grid), Is.True);
        var maps = SEntMan.System<SharedMapSystem>();
        var gridComp = SComp<MapGridComponent>(ctx.Grid);
        var gravity = SEntMan.EnsureComponent<GravityComponent>(ctx.Grid);
        SEntMan.System<GravitySystem>().EnableGravity(ctx.Grid, gravity);
        var water = SEntMan.System<SharedFishingWaterSystem>();
        foreach (var tile in LaneTiles)
        {
            Assert.That(water.TryGetWater((ctx.Grid, gridComp), tile, out var original, out _), Is.True);
            Assert.That(SComp<MetaDataComponent>(original).EntityPrototype?.ID, Is.EqualTo("ArcaneLoneStarCoveFishingWater"));
            SEntMan.DeleteEntity(original);
            SSpawnAtPosition(testWater, new EntityCoordinates(ctx.Grid, new Vector2(tile.X + 0.5f, tile.Y + 0.5f)));
        }

        var origin = new EntityCoordinates(ctx.Grid, position);
        ctx.Actor = SSpawnAtPosition("MobHuman", origin);
        ctx.Previous = ServerSession!.AttachedEntity;
        Server.PlayerMan.SetAttachedEntity(ServerSession!, ctx.Actor);
        Assert.That(SEntMan.System<FishingZoneSystem>().TryGetZone(ctx.Actor, out _), Is.False);
        ctx.Baseline = FishOnGrid(ctx.Grid);
        ctx.JunkBaseline = DebrisOnGrid(ctx.Grid);
        SEntMan.System<MixedCatchEventObserver>().Arm(ctx.Actor);

        if (isMeasuredRod)
            ctx.Rod = SSpawnAtPosition("ArcaneFishingRig", origin);
        else
        {
            // Lone Star now provides only scoped loaners. Exercise the unchanged public
            // base rod on the intentionally substituted legacy test lane.
            ctx.Rod = SSpawnAtPosition("FishingRod", origin);
        }
        Assert.That(SEntMan.System<SharedHandsSystem>().TryPickup(ctx.Actor, ctx.Rod, animate: false), Is.True);
    }

    private void Launch(ShoreContext ctx, Vector2 aim)
    {
        var act = new ThrowFishingLureActionEvent { Performer = ctx.Actor, Target = new EntityCoordinates(ctx.Grid, aim) };
        SEntMan.EventBus.RaiseLocalEvent(ctx.Rod, act);
        var rod = SComp<FishingRodComponent>(ctx.Rod);
        Assert.That(rod.FishingLure, Is.Not.Null);
        ctx.Lure = rod.FishingLure!.Value;
        Assert.That(SEntMan.HasComponent<ThrownItemComponent>(ctx.Lure), Is.True);
    }

    private Vector2i AssertStableLure(ShoreContext ctx, string profile)
    {
        Assert.That(SComp<FishingRodComponent>(ctx.Rod).FishingLure, Is.EqualTo(ctx.Lure));
        Assert.That(SEntMan.HasComponent<ThrownItemComponent>(ctx.Lure), Is.False);
        Assert.That(SComp<PhysicsComponent>(ctx.Lure).BodyStatus, Is.EqualTo(BodyStatus.OnGround));
        Assert.That(SComp<FishingLureComponent>(ctx.Lure).AttachedEntity, Is.Null);
        var xform = SComp<TransformComponent>(ctx.Lure);
        Assert.That(xform.GridUid, Is.EqualTo(ctx.Grid));
        Assert.That(SEntMan.System<FishingZoneSystem>().TryGetZone(ctx.Lure, out var zone), Is.True);
        Assert.That(SComp<MetaDataComponent>(zone.Owner).EntityPrototype?.ID, Is.EqualTo(profile));
        return SEntMan.System<SharedMapSystem>().TileIndicesFor(ctx.Grid, SComp<MapGridComponent>(ctx.Grid), xform.Coordinates);
    }

    private async Task WaitForPhase(ShoreContext ctx, FloatPhase expected, int maxTicks, int step)
    {
        var accepted = false;
        for (var elapsed = 0; elapsed <= maxTicks && !accepted; elapsed += step)
        {
            await Server.WaitAssertion(() =>
            {
                Assert.That(SComp<FishingRodComponent>(ctx.Rod).FishingLure, Is.EqualTo(ctx.Lure));
                var state = SEntMan.System<FloatCycleSystem>().GetState(ctx.Actor);
                Assert.That(state, Is.Not.Null, $"Measured phase retired before {expected}.");
                accepted = state?.Phase == expected;
            });
            if (!accepted && elapsed < maxTicks)
                await Pair.RunTicksSync(step);
        }
        Assert.That(accepted, Is.True, $"Measured phase never reached {expected}.");
    }

    private void AssertOneRealOutcome(ShoreContext ctx, bool junk)
    {
        Assert.That(SComp<FishingRodComponent>(ctx.Rod).FishingLure, Is.Null);
        Assert.That(SEntMan.HasComponent<ActiveFishingRodComponent>(ctx.Rod), Is.False);
        Assert.That(SEntMan.HasComponent<ActiveFisherComponent>(ctx.Actor), Is.False);
        var catches = FishOnGrid(ctx.Grid);
        catches.ExceptWith(ctx.Baseline);
        var objects = DebrisOnGrid(ctx.Grid);
        objects.ExceptWith(ctx.JunkBaseline);
        var observed = SEntMan.System<MixedCatchEventObserver>().Events;
        if (junk)
        {
            Assert.That(catches, Is.Empty);
            Assert.That(objects, Has.Count.EqualTo(1));
            Assert.That(SComp<MetaDataComponent>(objects.Single()).EntityPrototype?.ID, Is.EqualTo(ctx.ExpectedJunk));
            Assert.That(observed, Is.Empty, "Debris must not emit the fish event used by score/achievement systems.");
            Assert.That(SEntMan.HasComponent<PAIComponent>(objects.Single()), Is.False);
            Assert.That(SEntMan.System<FloatCycleSystem>().TryGetVerifiedCatch(objects.Single(), out _), Is.False);
            return;
        }

        Assert.That(objects, Is.Empty);
        Assert.That(catches, Has.Count.EqualTo(1));
        var fish = catches.Single();
        Assert.That(SComp<MetaDataComponent>(fish).EntityPrototype?.ID, Is.EqualTo(BankFish));
        Assert.That(observed, Is.EqualTo(new[] { fish }));
        // This private mixed water is not an authenticated public Lone Star run.
        Assert.That(SEntMan.System<FloatCycleSystem>().TryGetVerifiedCatch(fish, out _), Is.False);
    }

    private HashSet<EntityUid> DebrisOnGrid(EntityUid grid)
    {
        var map = SComp<TransformComponent>(grid).MapUid;
        var query = SEntMan.AllEntityQueryEnumerator<ItemComponent, TransformComponent, MetaDataComponent>();
        HashSet<EntityUid> result = [];
        while (query.MoveNext(out var uid, out _, out var xform, out var metadata))
        {
            if (xform.MapUid == map && metadata.EntityPrototype?.ID is
                "ScrapPAI" or "Bucket" or "FoodPacketChocolateTrash" or "FoodPacketBoritosTrash" or "FoodTinBeansTrash")
                result.Add(uid);
        }
        return result;
    }

    private HashSet<EntityUid> FishOnGrid(EntityUid grid)
    {
        var map = SComp<TransformComponent>(grid).MapUid;
        var query = SEntMan.AllEntityQueryEnumerator<FishComponent, TransformComponent>();
        HashSet<EntityUid> result = [];
        while (query.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.MapUid == map)
                result.Add(uid);
        }
        return result;
    }

    private Task Cleanup(ShoreContext ctx) => Server.WaitPost(() =>
    {
        if (ctx.Actor != default && ServerSession!.AttachedEntity == ctx.Actor)
            Server.PlayerMan.SetAttachedEntity(ServerSession!, ctx.Previous);
        if (ctx.Map != MapId.Nullspace)
            SEntMan.System<SharedMapSystem>().DeleteMap(ctx.Map);
    });

    private sealed class ShoreContext
    {
        public MapId Map = MapId.Nullspace;
        public EntityUid Grid, Actor, Rod, Lure;
        public EntityUid? Previous;
        public HashSet<EntityUid> Baseline = [];
        public HashSet<EntityUid> JunkBaseline = [];
        public string ExpectedJunk = Junk;
    }
}


[RegisterComponent]
public sealed partial class PassiveReelMoveProbeComponent : Component
{
    public EntityCoordinates RedirectTo;
    public bool Fired;
}

public sealed partial class PassiveReelMoveProbeSystem : EntitySystem
{
    [Dependency] private SharedTransformSystem _transform = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<PassiveReelMoveProbeComponent, MoveEvent>(OnMoved);
    }

    private void OnMoved(Entity<PassiveReelMoveProbeComponent> probe, ref MoveEvent args)
    {
        if (probe.Comp.Fired || args.OnlyRotation)
            return;

        probe.Comp.Fired = true;
        _transform.SetCoordinates(probe.Owner, probe.Comp.RedirectTo);
    }
}


[RegisterComponent]
public sealed partial class MixedDebitWaterReplacementProbeComponent : Component
{
    public EntityUid Bait;
    public BaseContainer Slot = default!;
    public EntityUid Water;
    public EntityCoordinates Position;
    public string Profile = default!;
    public EntityUid Replacement;
    public bool Fired;
}

public sealed partial class MixedDebitWaterReplacementProbeSystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<MixedDebitWaterReplacementProbeComponent, EntRemovedFromContainerMessage>(OnRemoved);
    }

    private void OnRemoved(Entity<MixedDebitWaterReplacementProbeComponent> probe, ref EntRemovedFromContainerMessage args)
    {
        if (probe.Comp.Fired || !ReferenceEquals(probe.Comp.Slot, args.Container) || probe.Comp.Bait != args.Entity)
            return;

        probe.Comp.Fired = true;
        Del(probe.Comp.Water);
        probe.Comp.Replacement = Spawn(probe.Comp.Profile, probe.Comp.Position);
    }
}
