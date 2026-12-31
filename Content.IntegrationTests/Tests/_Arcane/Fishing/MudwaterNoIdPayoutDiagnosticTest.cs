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
using Content.Shared.Popups;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.DeviceLinking;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Mind;
using Content.Shared.Throwing;
using Robust.Client.State;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Timing;
using Robust.UnitTesting.Pool;

namespace Content.IntegrationTests.Tests._Arcane.Fishing;

/// <summary>Native actual payout and matching recipient popup after five genuine catches and healthy return.
/// Cover absent account, ordinary worn ID, and a worn ID whose actual uint balance saturates.</summary>
public sealed class MudwaterNoIdPayoutDiagnosticTest : GameTest
{
    private const string Domain = "MudwaterRiver";
    private const string Summer = "ArcaneMudwaterSummerBendFishingWater";
    private const string Pike = "ArcaneMudwaterPikeShoalFishingWater";

    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true, Fresh = true, Destructive = true, ServerSeed = 47301 };

    [TestCase(false, false)]
    [TestCase(true, false)]
    [TestCase(true, true)]
    public async Task ActualPayoutPopupMatchesCreditedBalanceAfterFiveRealCatchesAndHealthyReturn(bool withCard, bool nearCap)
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
        var timing = SGameTiming;
        EntityUid server = default, console = default, pod = default, body = default, card = default;
        var initialNp = !withCard ? 0u : nearCap ? uint.MaxValue - 7u : 17u;
        var actualCredit = !withCard ? 0u : nearCap ? 7u : 84u;
        var finalNp = initialNp + actualCredit;
        EntityUid map = default, grid = default, stationMap = default, actor = default, rod = default;
        NetEntity netConsole = default, netActor = default, netRod = default;
        EntityUid[] packedBait=[];
        Entity<MindComponent>? created = null;
        QuantumServerComponent run = null!;
        var fish = new HashSet<EntityUid>();
        var originals = new List<EntityUid>();
        string expectedPopup = string.Empty;
        string falseGenericPopup = string.Empty;
        string expectedJoinPopup = string.Empty;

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
                // Reuse the proven powered-fixture setup; no assertion of a real station power network.
                foreach (var machine in new[] { server, console, pod })
                    SEntMan.RemoveComponent<ApcPowerReceiverComponent>(machine);
                links.SaveLinks(null, server, console, [("BitrunningServerSource", "BitrunningConsoleSink")]);
                links.SaveLinks(null, server, pod, [("BitrunningServerSource", "BitrunningNetpodSink")]);
                run = SComp<QuantumServerComponent>(server);
                Assert.That(SComp<NetpodComponent>(pod).LinkedServer, Is.EqualTo(server));
                Assert.That(run.ScannerTier, Is.EqualTo(1));
                Assert.That(run.Points, Is.Zero);
                Assert.That(run.QualityBonus, Is.Zero);
                body = SSpawnAtPosition("MobHuman", station.Offset(Vector2.UnitY));
                stationMap = SComp<TransformComponent>(body).MapUid!.Value;
                var uniform = SSpawnAtPosition("ClothingUniformJumpsuitColorGrey", station.Offset(Vector2.UnitY));
                Assert.That(inventory.TryEquip(body, uniform, "jumpsuit"), Is.True);
                if (withCard)
                {
                    card = SSpawnAtPosition("PassengerIDCard", station.Offset(Vector2.UnitY));
                    Assert.That(inventory.TryEquip(body, card, "id"), Is.True);
                    Assert.That(accounts.GetPointComp(body)?.Owner, Is.EqualTo(card));
                    Assert.That(accounts.AddPoints(accounts.GetPointComp(body)!.Value, initialNp), Is.True);
                }
                AssertBalance(initialNp);
                var mind = minds.CreateMind(ServerSession!.UserId, "Mudwater payout display witness");
                created = mind;
                minds.TransferTo(mind.Owner, body, mind: mind.Comp);
                Assert.That(ServerSession.AttachedEntity, Is.EqualTo(body));
                netConsole = SEntMan.GetNetEntity(console);
                // Fixture funding only; no claim of an earned prior Texas payout.
                run.Points = 1;
            });
            await Client.WaitPost(() => Client.ResolveDependency<IStateManager>().RequestStateChange<GameplayState>());
            await Pair.ReallyBeIdle(5);
            await Server.WaitAssertion(() => Assert.That(ui.TryOpenUi(console, QuantumConsoleUiKey.Key, body), Is.True));
            await Pair.RunTicksSync(16);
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
            // Calibrate the actual network observer with the genuine production join popup, not a synthetic reward.
            await Client.WaitPost(() => CEntMan.System<MudwaterNoIdPayoutPopupProbeSystem>().ArmAny());
            await Server.WaitAssertion(() =>
            {
                Assert.That(run.DomainMapUid, Is.EqualTo(map));
                Assert.That(run.Points, Is.Zero);
                ui.CloseUi(console, QuantumConsoleUiKey.Key);
                transform.SetCoordinates(body, SComp<TransformComponent>(pod).Coordinates);
                Assert.That(containers.Insert(body, containers.GetContainer(pod, "netpod-body")), Is.True);
                AssertBalance(initialNp);
                expectedJoinPopup = Loc.GetString("bitrunning-training-instructions-catch-fish", ("target", run.ObjectiveGoal.ToString()));
                Assert.That(quantum.TryConnectRunner(server, pod, body), Is.True);
                actor = ServerSession!.AttachedEntity!.Value;
                Assert.That(SComp<AvatarConnectionComponent>(actor).OriginalBody, Is.EqualTo(body));
                Assert.That(run.ActiveConnections, Does.Contain(actor));
                Assert.That(actor, Is.Not.EqualTo(body));
                AssertBalance(initialNp);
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
            await Pair.RunUntilSynced();
            await Client.WaitAssertion(() =>
            {
                var probe = CEntMan.System<MudwaterNoIdPayoutPopupProbeSystem>();
                Assert.That(probe.Messages.Count(x => x.Actor == netActor && x.Message == expectedJoinPopup), Is.EqualTo(1),
                    "The actual actor-directed join popup proves that the diagnostic network observation is working.");
                probe.Disarm();
            });

            for (var n = 0; n < 5; n++)
            {
                if (n == 4)
                {
                    await Server.WaitAssertion(() =>
                    {
                        AssertBalance(initialNp);
                        falseGenericPopup = Loc.GetString("bitrunning-objective-completed-rewards",
                            ("server", 1), ("np", 84));
                        expectedPopup = actualCredit > 0
                            ? Loc.GetString("bitrunning-objective-completed-rewards", ("server", 1), ("np", actualCredit))
                            : Loc.GetString("bitrunning-objective-completed-server-only", ("server", 1));
                    });
                    await Client.WaitPost(() => CEntMan.System<MudwaterNoIdPayoutPopupProbeSystem>().Arm(netActor));
                }
                var atSummer = n % 2 == 0;
                await CatchOne(atSummer ? Summer : Pike,
                    atSummer ? At(11.5f, 21.5f) : At(10.5f, 6.5f),
                    atSummer ? At(15.5f, 21.5f) : At(14.5f, 6.5f), n + 1);
            }

            // The recipient's actual balance and actual popup must agree, including a saturated card.
            await Pair.RunTicksSync(16);
            await Server.WaitAssertion(() =>
            {
                Assert.That(fish, Has.Count.EqualTo(5));
                Assert.That(run.ObjectiveCompleted, Is.True);
                Assert.That(run.ObjectivePoints, Is.EqualTo(5));
                Assert.That(run.Points, Is.EqualTo(1));
                Assert.That(SComp<AvatarConnectionComponent>(actor).NoHit, Is.True);
                Assert.That(OnMap("BitrunningObjectiveCacheStructure", map), Has.Count.EqualTo(1));
                AssertBalance(finalNp);
                TestContext.Progress.WriteLine($"Actual account at completion: {DescribeActualAccount()}");
            });
            await Client.WaitAssertion(() =>
            {
                var probe = CEntMan.System<MudwaterNoIdPayoutPopupProbeSystem>();
                Assert.That(probe.Messages.Count(x => x.Actor == netActor && x.Message == expectedPopup),
                    Is.EqualTo(1), "Exactly one actual actor-directed completion popup must show the credited amount.");
                if (actualCredit != 84u)
                    Assert.That(probe.Messages.Count(x => x.Actor == netActor && x.Message == falseGenericPopup), Is.Zero);
                foreach (var message in probe.Messages.Where(x => x.Actor == netActor))
                    TestContext.Progress.WriteLine($"Actual actor popup: {message.Message}");
                probe.Disarm();
            });
            await Server.WaitAssertion(() => Assert.That(quantum.TryRequestDisconnectAvatar(actor, actor, false), Is.True));
            await Pair.RunTicksSync(Pair.SecondsToTicks(6));
            await Server.WaitAssertion(() =>
            {
                Assert.That(ServerSession!.AttachedEntity, Is.EqualTo(body));
                Assert.That(SComp<TransformComponent>(body).MapUid, Is.EqualTo(stationMap));
                Assert.That(run.ActiveConnections, Does.Not.Contain(actor));
                Assert.That(SComp<MobStateComponent>(body).CurrentState, Is.EqualTo(MobState.Alive));
                AssertBalance(finalNp);
                Assert.That(fish.All(uid => SComp<TransformComponent>(uid).MapUid == map), Is.True);
                TestContext.Progress.WriteLine($"Actual account after healthy return: {DescribeActualAccount()}");
                Assert.That(quantum.StopDomain((server, run), immediate: true), Is.True);
            });
            await Pair.RunTicksSync(3);
            await Server.WaitAssertion(() =>
            {
                Assert.That(SEntMan.Deleted(map), Is.True);
                Assert.That(fish.All(uid => SEntMan.Deleted(uid)), Is.True);
                Assert.That(ServerSession!.AttachedEntity, Is.EqualTo(body));
                AssertBalance(finalNp);
                TestContext.Progress.WriteLine($"Actual account after map teardown: {DescribeActualAccount()}");
            });
        }
        finally
        {
            await Client.WaitPost(() => CEntMan.System<MudwaterNoIdPayoutPopupProbeSystem>().Disarm());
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

        void AssertBalance(uint expected)
        {
            Assert.That(SEntMan.HasComponent<BitrunningPointsComponent>(body), Is.False);
            Assert.That(SComp<MobStateComponent>(body).CurrentState, Is.EqualTo(MobState.Alive));
            if (!withCard)
            {
                Assert.That(inventory.TryGetSlotEntity(body, "id", out _), Is.False);
                Assert.That(accounts.GetPointComp(body), Is.Null);
                Assert.That(expected, Is.Zero);
                return;
            }

            Assert.That(inventory.TryGetSlotEntity(body, "id", out var worn) && worn == card, Is.True);
            Assert.That(accounts.GetPointComp(body)?.Owner, Is.EqualTo(card));
            Assert.That(SComp<BitrunningPointsComponent>(card).Points, Is.EqualTo(expected));
        }

        string DescribeActualAccount()
        {
            if (accounts.GetPointComp(body) is not { } account)
                return "no selected account";
            uint? points = account.Comp?.Points;
            return $"account entity={account.Owner}; physical component points={points?.ToString() ?? "none"}";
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
                AssertBalance(initialNp);
                Assert.That(hands.TryUseItemInHand(actor), Is.True);
                Assert.That(cycle.GetState(actor), Is.Null);
                if (count < 5)
                    AssertBalance(initialNp);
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
                    AssertBalance(initialNp);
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
    }
}

/// <summary>Optional test-only client observation; no persistent account or gameplay changes.</summary>
public sealed partial class MudwaterNoIdPayoutPopupProbeSystem : EntitySystem
{
    private NetEntity? _actor;
    private bool _captureAny;
    internal readonly List<(NetEntity Actor, string Message)> Messages = [];

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<PopupEntityEvent>(message =>
        {
            if (_captureAny || _actor is { } actor && message.Uid == actor)
                Messages.Add((message.Uid, message.Message));
        });
    }

    internal void ArmAny()
    {
        _captureAny = true;
        _actor = null;
        Messages.Clear();
    }

    internal void Arm(NetEntity actor)
    {
        _captureAny = false;
        _actor = actor;
        Messages.Clear();
    }

    internal void Disarm()
    {
        _captureAny = false;
        _actor = null;
        Messages.Clear();
    }
}
