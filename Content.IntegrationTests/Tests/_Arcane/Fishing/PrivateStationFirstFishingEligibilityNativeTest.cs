#nullable enable
using System.Collections.Immutable;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using Content.Arcane.Client.Fishing;
using Content.Arcane.Common.Bitrunning.Components;
using Content.Arcane.Common.Input;
using Content.Arcane.Server.Bitrunning.Components;
using Content.Arcane.Server.Bitrunning.Systems;
using Content.Arcane.Server.Fishing;
using Content.Arcane.Server.Fishing.Workbench;
using Content.Arcane.Shared.Bitrunning;
using Content.Arcane.Shared.Bitrunning.Components;
using Content.Arcane.Shared.Bitrunning.Prototypes;
using Content.Arcane.Shared.Bitrunning.Systems;
using Content.Arcane.Shared.Fishing;
using Content.Arcane.Shared.Fishing.Workbench;
using Content.Client.Gameplay;
using Content.Client.Interaction;
using Content.Goobstation.Shared.Fishing.Components;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Pair;
using Content.Server.Atmos.EntitySystems;
using Content.Server.GameTicking;
using Content.Server.Movement.Components;
using Content.Server.Power.Components;
using Content.Server.Power.EntitySystems;
using Content.Server.Station.Systems;
using Content.Shared.Actions;
using Content.Shared.Actions.Components;
using Content.Shared.Atmos;
using Content.Shared.DeviceLinking;
using Content.Shared.Doors.Components;
using Content.Shared.Doors.Systems;
using Content.Shared.GameTicking;
using Content.Shared.Gravity;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Input;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Item;
using Content.Shared.Mind;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Power.Components;
using Content.Shared.Storage;
using Content.Shared.Storage.Components;
using Content.Shared.Throwing;
using Content.Shared.Verbs;
using Content.Shared.Station;
using Content.Shared.Station.Components;
using Robust.Client.Input;
using Robust.Client.Timing;
using Robust.Client.State;
using Robust.Client.UserInterface;
using Robust.Server.Player;
using Robust.Shared.Containers;
using Robust.Shared.Enums;
using Robust.Shared.ContentPack;
using Robust.Shared.GameObjects;
using Robust.Shared.Input;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Network;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Events;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;
using Robust.UnitTesting;
using Robust.UnitTesting.Pool;
using Content.Server.Lathe;
using Content.Shared.Lathe;

namespace Content.IntegrationTests.Tests._Arcane.Fishing;

/// <summary>Stage A controlled native station-wide first-research eligibility.
/// Each of two actual distinct networked clients and separate real finite hubs funds
/// its own paid MO solely through five physical TX catches/Byteforge/mapped exit/normal
/// cooldown. The two paid MO runs overlap in lifetime; B boots while A owns the
/// station lease and stays unadmitted until A's real normal Stop and Ready. B later
/// completes its own actual five/cargo/return but cannot retroactively qualify.
/// A then spends its actually re-earned point for a third new paid MO boot: reserve,
/// not a third receipt or fragment. No direct boot/receipt/point/time mutation,
/// no authored WonderBox, license, family, provider, recipe or public pacing claim.</summary>
[NonParallelizable]
public sealed class PrivateStationFirstFishingEligibilityNativeTest : GameTest
{
    private const string Domain = "LoneStarLake";
    private const string Profile = "ArcaneLoneStarCoveFishingWater";
    private const string ResourceSha = "E14E9A0177087A5CE77A8DBBA58D2691B7F151CCA4A357181BA841F4C634BEE9";
    private const string MudwaterResourceSha = "02187572C370874D1A18A600624D3600F6F753C3B2A2667148C311359D457B93";
    public override PoolSettings PoolSettings => new()
    {
        Connected = true, InLobby = true, DummyTicker = false, Fresh = true, Destructive = true,
        Map = PoolManager.TestMap,
    };

    private sealed record FundingWitness(EntityUid Station, EntityUid StationGrid, EntityUid StationMap,
        EntityUid Body, EntityUid Card, EntityUid Mind, EntityUid Server, EntityUid Console,
        EntityUid Pod, EntityUid Byteforge, MetaDataComponent ServerMetadata, bool HadExtraTransformEvents,
        int Points, uint Account, EntityUid TexasMap, EntityUid TexasGrid, EntityUid TexasReward, ImmutableArray<EntityUid> TexasContents,
        ImmutableArray<VerifiedFishingCatch> TexasCatches);

    private sealed record BootWitness(EntityUid Server, QuantumServerComponent Identity, EntityUid Map,
        EntityUid Grid, Guid RunId, EntityUid Body, EntityUid Card, EntityUid Mind);

    private sealed record StockWitness(EntityUid Server, EntityUid Map, EntityUid Grid, EntityUid Crate,
        MudwaterBaitIssuerComponent Issuer, Guid Generation,
        Dictionary<EntityUid,MudwaterIssuedBaitRuntimeComponent> Originals, HashSet<EntityUid> Spent);
    private sealed class ParticipantGates
    {
        internal StockWitness? Stock;
        internal bool Retired;
        internal readonly TaskCompletionSource<FundingWitness> Funded = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal readonly TaskCompletionSource<BootWitness> Booted = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal readonly TaskCompletionSource<bool> AllowBoot = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal readonly TaskCompletionSource<bool> AllowCatch = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal readonly TaskCompletionSource<bool> NativeReady = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal readonly TaskCompletionSource<bool> AllowReboot = new(TaskCreationOptions.RunContinuationsAsynchronously);

        internal void Cancel()
        {
            AllowBoot.TrySetCanceled();
            AllowCatch.TrySetCanceled();
            AllowReboot.TrySetCanceled();
        }
    }

    private sealed class SharedStages
    {
        internal readonly ParticipantGates A = new();
        internal readonly ParticipantGates B = new();
        internal EntityUid Station, FirstStationGrid, SecondStationGrid;
        internal FishingResearchRegistrationSnapshot Registration;
        internal BootWitness? FirstBoot, SecondBoot;
        internal FishingStationRunReceipt? FirstReceipt, SecondReceipt;
        internal EntityUid FirstOtherDeliverySensor;
        internal VerifiedFishingCatch? FirstAdditionalCatch;
        internal bool FirstReady;
    }

    [Test]
    public async Task TwoEarnedPaidRunsShareOneEligibilityAndActualNativeCooldown()
    {
        var ticker = SEntMan.System<ServerGameTicker>();
        var lifecycle = SEntMan.System<FishingResearchLifecycleSystem>();
        var firstSession = ServerSession!;
        var stages = new SharedStages();
        ICommonSession? secondSession = null;
        Task? a = null, b = null;
        var connected = false;
        await using var other = await PoolManager.GetServerClient(new PoolSettings
        {
            Connected=false, Fresh=true, Destructive=true, Map=PoolManager.TestMap,
        });

        async Task Pump(int count)
        {
            for (var i=0;i<count;i++)
            {
                await Pair.RunTicksSync(1);
                if (connected)
                {
                    await other.Client.WaitRunTicks(1);
                    await other.Client.WaitIdleAsync();
                }
            }
        }

        // Same engine synchronization definition, but advance both real connected
        // clients while the server progresses. Bounded failure, no stale state acceptance.
        async Task Sync(RobustIntegrationTest.ClientIntegrationInstance target)
        {
            var start=Server.Timing.CurTick;
            var timing=(IClientGameTiming)target.Timing;
            for (var i=0;i<240 && timing.LastRealTick<start;i++)
                await Pump(1);
            Assert.That(timing.LastRealTick,Is.GreaterThanOrEqualTo(start));
        }

        async Task<T> AwaitStage<T>(TaskCompletionSource<T> signal, Task worker)
        {
            if (await Task.WhenAny(signal.Task,worker)==worker && !signal.Task.IsCompleted)
            {
                await worker;
                Assert.Fail("Worker stopped before its required real native stage.");
            }
            return await signal.Task;
        }

        async Task WaitServer(Func<bool> predicate,string reason)
        {
            for(var i=0;i<240;i++)
            {
                await Pump(2);
                var done=false;
                await Server.WaitPost(()=>done=predicate());
                if(done)return;
            }
            Assert.Fail(reason);
        }

        try
        {
            await Server.WaitAssertion(()=>
            {
                Assert.That(ticker.RunLevel,Is.EqualTo(GameRunLevel.PreRoundLobby));
                Assert.That(firstSession.AttachedEntity,Is.Null);
                ticker.Paused=false;
                ticker.SetGamePreset("sandbox");
                ticker.StartRound(force:true);
                Assert.That(ticker.RunLevel,Is.EqualTo(GameRunLevel.InRound));
                Assert.That(firstSession.AttachedEntity,Is.Null);
                ticker.PlayerJoinGame(firstSession,silent:true);
            });
            await Pump(3);
            // Existing actual independent client connection/late-player transport,
            // not a second fake actor on the first user's session.
            await other.Client.Connect(Server);
            connected=true;
            await WaitServer(()=>
            {
                secondSession=Server.ResolveDependency<IPlayerManager>().Sessions.SingleOrDefault(player=>
                    player.UserId!=firstSession.UserId && player.Status==SessionStatus.InGame);
                return secondSession!=null;
            },"Actual distinct second networked client did not connect.");
            await Server.WaitAssertion(()=>
            {
                Assert.That(secondSession!.UserId,Is.Not.EqualTo(firstSession.UserId));
                Assert.That(secondSession.AttachedEntity,Is.Null);
                ticker.PlayerJoinGame(secondSession,silent:true);
            });
            await Pump(4);

            a=RunParticipant(Client,firstSession,true,stages,Pump,Sync);
            var paidA=await AwaitStage(stages.A.Funded,a);
            b=RunParticipant(other.Client,secondSession!,false,stages,Pump,Sync);
            var paidB=await AwaitStage(stages.B.Funded,b);
            Assert.That(paidA.Station,Is.EqualTo(paidB.Station));
            Assert.That(paidA.StationGrid,Is.Not.EqualTo(paidB.StationGrid));
            Assert.That(paidA.StationMap,Is.Not.EqualTo(paidB.StationMap));
            Assert.That(paidA.Body,Is.Not.EqualTo(paidB.Body));
            Assert.That(paidA.Card,Is.Not.EqualTo(paidB.Card));
            Assert.That(paidA.Mind,Is.Not.EqualTo(paidB.Mind));
            Assert.That(paidA.Server,Is.Not.EqualTo(paidB.Server));
            Assert.That(paidA.Points,Is.EqualTo(1));Assert.That(paidB.Points,Is.EqualTo(1));
            Assert.That(paidA.Account,Is.InRange(60u,84u));Assert.That(paidB.Account,Is.InRange(60u,84u));
            Assert.That(paidA.TexasMap,Is.Not.EqualTo(paidB.TexasMap));
            Assert.That(paidA.TexasGrid,Is.Not.EqualTo(paidB.TexasGrid));
            Assert.That(paidA.TexasReward,Is.Not.EqualTo(paidB.TexasReward));
            Assert.That(paidA.TexasContents.Intersect(paidB.TexasContents),Is.Empty);
            Assert.That(paidA.TexasCatches.Concat(paidB.TexasCatches).Select(x=>x.ReceiptId).Distinct().Count(),Is.EqualTo(10));
            Assert.That(paidA.TexasCatches.Concat(paidB.TexasCatches).Select(x=>x.Fish).Distinct().Count(),Is.EqualTo(10));
            Assert.That(paidA.TexasCatches.Concat(paidB.TexasCatches).Select(x=>x.Nonce).Distinct().Count(),Is.EqualTo(10));

            stages.A.AllowBoot.SetResult(true);
            var bootA=await AwaitStage(stages.A.Booted,a);
            stages.B.AllowBoot.SetResult(true);
            var bootB=await AwaitStage(stages.B.Booted,b);
            Assert.That(bootA.RunId,Is.Not.EqualTo(bootB.RunId));
            Assert.That(bootA.Map,Is.Not.EqualTo(bootB.Map));
            Assert.That(bootA.Grid,Is.Not.EqualTo(bootB.Grid));
            await Server.WaitAssertion(()=>
            {
                Assert.That(stages.A.Stock,Is.Not.Null);Assert.That(stages.B.Stock,Is.Not.Null);
                var aStock=stages.A.Stock!;var bStock=stages.B.Stock!;
                Assert.That(aStock.Server,Is.EqualTo(bootA.Server));Assert.That(bStock.Server,Is.EqualTo(bootB.Server));
                Assert.That(aStock.Crate,Is.Not.EqualTo(bStock.Crate));Assert.That(aStock.Generation,Is.Not.EqualTo(bStock.Generation));
                Assert.That(aStock.Originals.Keys.Intersect(bStock.Originals.Keys),Is.Empty);
                Assert.That(aStock.Originals.Count+bStock.Originals.Count,Is.EqualTo(48));
                var data=SComp<StationDataComponent>(stages.Station);
                Assert.That(data.OwnedGrids,Is.EquivalentTo(new[]{paidA.StationGrid,paidB.StationGrid}));
                Assert.That(data.Grids,Is.EquivalentTo(new[]{paidA.StationGrid,paidB.StationGrid}));
                Assert.That(lifecycle.TryGetStationRegistration(stages.Station,out var sharedRegistration),Is.True);
                Assert.That(sharedRegistration,Is.EqualTo(stages.Registration));
                Assert.That(SComp<QuantumServerComponent>(bootA.Server),Is.SameAs(bootA.Identity));
                Assert.That(SComp<QuantumServerComponent>(bootB.Server),Is.SameAs(bootB.Identity));
                Assert.That(SComp<MetaDataComponent>(bootA.Server),Is.SameAs(paidA.ServerMetadata));
                Assert.That(SComp<MetaDataComponent>(bootB.Server),Is.SameAs(paidB.ServerMetadata));
                Assert.That((paidA.ServerMetadata.Flags&MetaDataFlags.ExtraTransformEvents)!=0,Is.True);
                Assert.That((paidB.ServerMetadata.Flags&MetaDataFlags.ExtraTransformEvents)!=0,Is.EqualTo(paidB.HadExtraTransformEvents));
                var links=SEntMan.System<SharedDeviceLinkSystem>();
                var sourcePort=new ProtoId<SourcePortPrototype>("BitrunningServerSource");
                Assert.That(links.GetLinkedSinks(paidA.Server,sourcePort),Is.EquivalentTo(new[]{paidA.Console,paidA.Pod,paidA.Byteforge}));
                Assert.That(links.GetLinkedSinks(paidB.Server,sourcePort),Is.EquivalentTo(new[]{paidB.Console,paidB.Pod,paidB.Byteforge}));
                Assert.That(new[]{paidA.Server,paidA.Console,paidA.Pod,paidA.Byteforge,paidB.Server,paidB.Console,paidB.Pod,paidB.Byteforge}.Distinct().Count(),Is.EqualTo(8));
                Assert.That(lifecycle.TryGetFirstEligibility(stages.Station,out var lease),Is.True);
                Assert.That(lease.Phase,Is.EqualTo(FishingFirstEligibilityPhase.Reserved));
                Assert.That(lease.RunId,Is.EqualTo(bootA.RunId));
                Assert.That(lease.Server,Is.EqualTo(bootA.Server));
                Assert.That(bootA.Identity.State,Is.EqualTo(BitrunningServerState.Running));
                Assert.That(bootB.Identity.State,Is.EqualTo(BitrunningServerState.Running));
                Assert.That(bootA.Identity.Points,Is.Zero);Assert.That(bootB.Identity.Points,Is.Zero);
                Assert.That(bootA.Identity.ActiveConnections,Is.Empty);Assert.That(bootB.Identity.ActiveConnections,Is.Empty);
                Assert.That(lifecycle.TryGetStationRunReceipts(stages.Station,out var history),Is.True);Assert.That(history,Is.Empty);
                Assert.That(lifecycle.TryGetFirstEligibleReceipts(stages.Station,out var eligible),Is.True);Assert.That(eligible,Is.Empty);
                Assert.That(lifecycle.TryGetRunReceiptProgress(bootB.Server,out var ordinaryB),Is.True);
                Assert.That(ordinaryB.RunId,Is.EqualTo(bootB.RunId));
                Assert.That(ordinaryB.Catches,Is.Zero);
            });

            stages.A.AllowCatch.SetResult(true);
            await AwaitStage(stages.A.NativeReady,a);
            // B was genuinely paid before A returned and cooled down. Only now let
            // B catch/return, proving a late normal receipt is not promoted retroactively.
            stages.B.AllowCatch.SetResult(true);
            await b;
            Assert.That(stages.FirstReceipt,Is.Not.Null);
            Assert.That(stages.SecondReceipt,Is.Not.Null);
            var rA=stages.FirstReceipt!.Value;var rB=stages.SecondReceipt!.Value;
            Assert.That(rA.RunId,Is.EqualTo(bootA.RunId));
            Assert.That(rB.RunId,Is.EqualTo(bootB.RunId));
            Assert.That(rA.User,Is.Not.EqualTo(rB.User));
            Assert.That(rA.Body,Is.Not.EqualTo(rB.Body));Assert.That(rA.Card,Is.Not.EqualTo(rB.Card));
            Assert.That(rA.Reward,Is.Not.EqualTo(rB.Reward));Assert.That(rA.Cargo,Is.Not.EqualTo(rB.Cargo));
            Assert.That(rA.RewardContents.Intersect(rB.RewardContents),Is.Empty);
            Assert.That(rA.Catches.Concat(rB.Catches).Select(x=>x.ReceiptId).Distinct().Count(),Is.EqualTo(10));
            Assert.That(rA.Catches.Concat(rB.Catches).Select(x=>x.Fish).Distinct().Count(),Is.EqualTo(10));
            Assert.That(rA.Catches.Concat(rB.Catches).Select(x=>x.Nonce).Distinct().Count(),Is.EqualTo(10));
            var allCatches=paidA.TexasCatches.Concat(paidB.TexasCatches).Concat(rA.Catches).Concat(rB.Catches).ToArray();
            Assert.That(allCatches.Select(x=>x.Fish).Distinct().Count(),Is.EqualTo(20));
            Assert.That(allCatches.Select(x=>x.ReceiptId).Distinct().Count(),Is.EqualTo(20));
            Assert.That(allCatches.Select(x=>x.Nonce).Distinct().Count(),Is.EqualTo(20));
            Assert.That(stages.FirstAdditionalCatch,Is.Not.Null);
            var additional=stages.FirstAdditionalCatch!.Value;
            Assert.That(additional.Server,Is.EqualTo(rA.Server));
            Assert.That(additional.Actor,Is.EqualTo(rA.Avatar));
            Assert.That(additional.MapUid,Is.EqualTo(rA.DomainMap));
            Assert.That(additional.Grid,Is.EqualTo(rA.DomainGrid));
            Assert.That(allCatches.Select(x=>x.Fish),Does.Not.Contain(additional.Fish));
            Assert.That(allCatches.Select(x=>x.ReceiptId),Does.Not.Contain(additional.ReceiptId));
            Assert.That(allCatches.Select(x=>x.Nonce),Does.Not.Contain(additional.Nonce));
            Assert.That(rA.Catches,Has.Length.EqualTo(5));Assert.That(rB.Catches,Has.Length.EqualTo(5));
            Assert.That(new[]{paidA.TexasReward,paidB.TexasReward,rA.Reward,rB.Reward}.Distinct().Count(),Is.EqualTo(4));
            var allContents=paidA.TexasContents.Concat(paidB.TexasContents).Concat(rA.RewardContents).Concat(rB.RewardContents).ToArray();
            Assert.That(allContents.Distinct().Count(),Is.EqualTo(allContents.Length));
            Assert.That(rB.Started,Is.LessThan(rA.ReturnedAt));
            Assert.That(rB.ReturnedAt,Is.GreaterThan(rA.ReturnedAt+QuantumServerComponent.DefaultCooldown));
            await Server.WaitAssertion(()=>
            {
                Assert.That(lifecycle.TryGetStationRunReceipts(stages.Station,out var history),Is.True);
                Assert.That(history,Is.EquivalentTo(new[]{rA,rB}));
                Assert.That(lifecycle.TryGetFirstEligibleReceipts(stages.Station,out var eligible),Is.True);
                Assert.That(eligible,Is.EqualTo(new[]{rA}));
            });
            stages.A.AllowReboot.SetResult(true);
            await a;
            await Server.WaitAssertion(()=>
            {
                foreach(var (crate,contents) in new[]{(paidA.TexasReward,paidA.TexasContents),
                    (paidB.TexasReward,paidB.TexasContents),(rA.Reward,rA.RewardContents),(rB.Reward,rB.RewardContents)})
                {
                    Assert.That(SEntMan.Deleted(crate),Is.False);
                    Assert.That(contents.All(x=>!SEntMan.Deleted(x)),Is.True);
                    Assert.That(SComp<EntityStorageComponent>(crate).Contents.ContainedEntities,Is.EquivalentTo(contents));
                }
                Assert.That(allCatches.All(x=>SEntMan.Deleted(x.Fish)),Is.True);
                Assert.That(SEntMan.Deleted(additional.Fish),Is.True);
                Assert.That(lifecycle.TryGetStationRunReceipts(stages.Station,out var history),Is.True);
                Assert.That(history,Is.EquivalentTo(new[]{rA,rB}));
                Assert.That(lifecycle.TryGetFirstEligibleReceipts(stages.Station,out var eligible),Is.True);
                Assert.That(eligible,Is.EqualTo(new[]{rA}));
            });
            var completedRound=ticker.RoundId;
            await Server.WaitPost(()=>ticker.RestartRound());
            await Pump(8);
            await Server.WaitAssertion(()=>
            {
                Assert.That(ticker.RoundId,Is.Not.EqualTo(completedRound));
                Assert.That(lifecycle.TryGetFirstEligibility(stages.Station,out _),Is.False);
                Assert.That(lifecycle.TryGetFirstEligibleReceipts(stages.Station,out var retired),Is.False);
                Assert.That(retired,Is.Empty);
                Assert.That(lifecycle.TryGetStationRunReceipts(stages.Station,out var old),Is.False);
                Assert.That(old,Is.Empty);
            });
        }
        finally
        {
            stages.A.Cancel();stages.B.Cancel();
            // Cancel only test-control gates. No production receipt/lease mutation.
            foreach(var worker in new[]{a,b})
                if(worker!=null)
                    try { await worker; } catch { /* primary failed stage retains its exception */ }
            await Client.WaitPost(()=>Client.ResolveDependency<IInputManager>().ReleaseAllKeys());
            if(connected)
            {
                await other.Client.WaitPost(()=>
                {
                    other.Client.ResolveDependency<IInputManager>().ReleaseAllKeys();
                    var net=other.Client.ResolveDependency<IClientNetManager>();
                    if(net.ServerChannel is {IsConnected:true})
                        net.ClientDisconnect("Station F1 eligibility native cleanup");
                });
                if(secondSession!=null)
                    await WaitServer(()=>secondSession.Status==SessionStatus.Disconnected,
                        "Actual second client disconnected during normal cleanup.");
                await other.Client.WaitAssertion(()=>Assert.That(other.Client.Session,Is.Null));
                await other.Server.WaitAssertion(()=>Assert.That(other.Server.ResolveDependency<IPlayerManager>().Sessions,Is.Empty));
                other.Client.SetConnectTarget(other.Server);
                connected=false;
            }
            if(ticker.RunLevel==GameRunLevel.InRound)
                await Server.WaitPost(()=>ticker.RestartRound());
            await other.CleanReturnAsync();
        }
    }

    private async Task RunParticipant(RobustIntegrationTest.ClientIntegrationInstance client,
        ICommonSession owner,bool first, SharedStages stages, Func<int,Task> pump,
        Func<RobustIntegrationTest.ClientIntegrationInstance,Task> sync)
    {
        var gate=first?stages.A:stages.B;
        IEntityManager ClientEntities()=>client.ResolveDependency<IEntityManager>();
        IClientGameTiming ClientTiming()=>client.ResolveDependency<IClientGameTiming>();
        var tracePath = Path.Combine(TestContext.CurrentContext.WorkDirectory,
            $"fishing-station-first-eligibility-{(first?"A":"B")}-{Environment.ProcessId}-{Guid.NewGuid():N}.trace.log");
        using var traceStream = new FileStream(tracePath,FileMode.CreateNew,FileAccess.Write,FileShare.Read);
        using var traceWriter = new StreamWriter(traceStream,new UTF8Encoding(false),1024,leaveOpen:true);
        var traceLines = 0;
        Stage("controlled component method entered; no result yet");
        var ticker = SEntMan.System<ServerGameTicker>();
        var maps = SEntMan.System<SharedMapSystem>();
        var stations = SEntMan.System<ServerStationSystem>();
        var lifecycle = SEntMan.System<FishingResearchLifecycleSystem>();
        var minds = SEntMan.System<SharedMindSystem>();
        var accounts = SEntMan.System<BitrunningPointsSystem>();
        var inventory = SEntMan.System<InventorySystem>();
        var atmosphere = SEntMan.System<AtmosphereSystem>();
        var batteries = SEntMan.System<BatterySystem>();
        var mobState = SEntMan.System<MobStateSystem>();
        var interactions = SEntMan.System<SharedInteractionSystem>();
        var links = SEntMan.System<SharedDeviceLinkSystem>();
        var ui = SEntMan.System<SharedUserInterfaceSystem>();
        var hands = SEntMan.System<SharedHandsSystem>();
        var containers = SEntMan.System<SharedContainerSystem>();
        var cycle = SEntMan.System<FloatCycleSystem>();
        var zones = SEntMan.System<FishingZoneSystem>();
        var transform = SEntMan.System<SharedTransformSystem>();
        var published = SEntMan.System<VerifiedCatchPublicationProbeSystem>();
        var moDeliveryProbe = SEntMan.System<EarnedMudwaterCacheContactProbeSystem>();
        var moBaitSlots=SEntMan.System<MudwaterLoanerBaitSystem>();
        var clock = Stopwatch.StartNew();
        TimeSpan? lastNativeDirectionReleasedReal = null;
        var nativeDirectionPaceChecks = 0;
        // Owner is the actual session belonging to this participant's connected client.
        EntityUid body = default, mind = default, card = default, station = default, grid = default, map = default;
        EntityUid console = default, server = default, byteforge = default, pod = default, gravityGenerator = default;
        EntityUid controlled = default, movementGrid = default, movementMap = default;
        EntityUid currentAvatar = default, domainMap = default, domainGrid = default, rod = default;
        EntityUid south = default, divider = default, texasRack = default, cache = default, reward = default;
        NetEntity netBody = default, netConsole = default, netServer = default, netControlled = default;
        List<EntityUid> apcs = [], cables = [];
        var issuedRods = new Dictionary<EntityUid,LoneStarLoanerRuntimeComponent>();
        LoneStarLoanerRuntimeComponent? originalIssue = null;
        HashSet<Guid> receiptIds = [];
        HashSet<EntityUid> fishIds = [];
        HashSet<uint> nonces = [];
        HashSet<EntityUid> stationCrates = [], rewardContents = [], initialFish = [];
        QuantumServerComponent run = null!;
        MetaDataComponent serverMetadata = null!;
        var initialExtraEvents = false;
        StationDataComponent registeredData = null!;
        FishingResearchStationLedgerComponent registeredMarker = null!;
        FishingResearchRegistrationSnapshot registeredStation = default;
        EntityUid moMap = default, moGrid = default;
        HashSet<EntityUid> moOriginals = [];
        Dictionary<EntityUid,MudwaterLoanerRuntimeComponent> moIssues = [];
        EntityUid moBaitCrate=default;
        MudwaterBaitIssuerComponent moBaitIssuer=null!;
        EntityStorageComponent moBaitStorage=null!;
        Guid moBaitIssueGeneration=Guid.Empty;
        Dictionary<EntityUid,MudwaterIssuedBaitRuntimeComponent> moBaitOriginals=[];
        Dictionary<EntityUid,MudwaterBaitSlotState> moOriginalSlots=[];
        HashSet<EntityUid> moSpentBait=[];
        long moVerbRequestId=10000;
        int moLastLoadPriority=0;
        HashSet<Guid> moReceiptIds = [];
        HashSet<EntityUid> moFishIds = [];
        VerifiedFishingCatch? moAdditionalCatch = null;
        HashSet<uint> moNonces = [];
        EntityUid moFirstReadyCastAction=default;
        ActionCooldown moFirstReadyCastCooldown=default;
        (VerifiedFishingCatch Witness,bool QueryMatches)[] texasWitnessHistory = [];
        EntityUid texasOriginalMap=default,texasOriginalGrid=default,texasOriginalAvatar=default,texasOriginalRod=default;
        EntityUid moAvatar=default,moNorthDoor=default,moDivider=default,moUntouchedRod=default;
        TimeSpan moStartedAt=default;
        EntityUid moCache=default,moSensor=default,moOtherSensor=default,moReward=default;
        HashSet<EntityUid> moRewardContents=[];
        int moEarnedPoints=0;
        uint moEarnedAccount=0;
        Guid moReceiptRunId=Guid.Empty;
        FishingStationRunReceipt? acceptedReceipt=null;
        var moStopRequest = TimeSpan.Zero;
        var cooldownEnd = TimeSpan.Zero;
        var chargeBeforeCooldown = 0f;
        var startingCharge = 0f;
        var lastMeasuredCharge = float.PositiveInfinity;
        var texasPoints = 0;
        var pulseBefore = 0;
        uint texasAccount = 0;
        try
        {
            // Deliberately small controlled station fixture; only infrastructure/body/card are fixture-created.
            // No authored WonderBox/ordinary-shift timing claim. Native Texas map loads from its public definition.
            await Server.WaitAssertion(() =>
            {
                Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.InRound));
                Assert.That(owner.AttachedEntity, Is.Null);
                using var stream = Server.ResolveDependency<IResourceManager>().ContentFileRead(
                    new ResPath("/Maps/_Arcane/Bitrun/fishing/lone-star-lake.yml"));
                Assert.That(Convert.ToHexString(SHA256.HashData(stream)), Is.EqualTo(ResourceSha));
                using var moStream = Server.ResolveDependency<IResourceManager>().ContentFileRead(
                    new ResPath(MudwaterLoanerRuntimeComponent.MapPath));
                Assert.That(Convert.ToHexString(SHA256.HashData(moStream)), Is.EqualTo(MudwaterResourceSha));
            });
            await pump(3);
            // Each hub has its own small controlled native grid/map so their real
            // power, bodies, physical payouts and movement coordinates cannot mix.
            // Both are owned by the SAME actual initialized station ledger.

            await Server.WaitAssertion(() =>
            {
                Assert.That(owner.AttachedEntity,Is.Null);
                map=maps.CreateMap(out var mapId,runMapInit:true);
                var actualGrid=maps.CreateGridEntity(mapId);
                grid=actualGrid.Owner;
                var gas=new float[Atmospherics.AdjustedNumberOfGases];
                gas[(int)Gas.Oxygen]=21.824779f;
                gas[(int)Gas.Nitrogen]=82.10312f;
                atmosphere.SetMapAtmosphere(map,false,new GasMixture(gas,Atmospherics.T20C));
                var plating=new Tile(Server.ResolveDependency<ITileDefinitionManager>()["Plating"].TileId);
                List<(Vector2i,Tile)> tiles=[];
                for(var x=-4;x<=5;x++)
                for(var y=-3;y<=3;y++)
                    tiles.Add((new Vector2i(x,y),plating));
                maps.SetTiles(grid,actualGrid.Comp,tiles);
                maps.SetTiles(grid,actualGrid.Comp,
                    Enumerable.Range(-49,45).Select(x=>(new Vector2i(x,0),plating)).ToList());
                // Actual late station initialization after round start, matching the native F1 lifecycle test.
                // No manually attached StationData or synthetic StationPostInit event.
                if(first)
                {
                    Assert.That(stages.Station.IsValid(),Is.False);
                    station=stations.InitializeNewStation(new StationConfig
                    {
                        StationPrototype="TestStation", StationComponentOverrides=new(),
                    }, [grid], "Controlled shared station first eligibility QA");
                    stages.Station=station;stages.FirstStationGrid=grid;
                    Assert.That(stations.GetLargestGrid(station),Is.EqualTo(grid));
                }
                else
                {
                    station=stages.Station;
                    Assert.That(station.IsValid(),Is.True);
                    stations.AddGridToStation(station,grid,owned:true);
                    stages.SecondStationGrid=grid;
                }
                Assert.That(lifecycle.TryGetStationRegistration(station,out registeredStation),Is.True);
                Assert.That(registeredStation.Station,Is.EqualTo(station));
                Assert.That(registeredStation.RoundId,Is.EqualTo(ticker.RoundId));
                Assert.That(registeredStation.Revision,Is.EqualTo(1));
                if(first) stages.Registration=registeredStation;
                else Assert.That(registeredStation,Is.EqualTo(stages.Registration));
                registeredData=SComp<StationDataComponent>(station);
                registeredMarker=SComp<FishingResearchStationLedgerComponent>(station);
                CheckStationAuthority();
                Assert.That(lifecycle.TryGetStationRunReceipts(station,out var initialReceipts),Is.True);
                Assert.That(initialReceipts,Is.Empty);
                Assert.That(lifecycle.TryGetFirstEligibility(station,out var initialEligibility),Is.True);
                Assert.That(initialEligibility.Phase,Is.EqualTo(FishingFirstEligibilityPhase.Available));
                Assert.That(initialEligibility.RunId,Is.Null);
                Assert.That(lifecycle.TryGetFirstEligibleReceipts(station,out var initialEligible),Is.True);
                Assert.That(initialEligible,Is.Empty);
                for(var x=-49;x<=3;x++) cables.Add(SSpawnAtPosition("CableApcExtension",AtStation(x,0)));
                for(var x=-49;x<=-2;x++) apcs.Add(SSpawnAtPosition("APCHyperCapacity",AtStation(x,0)));
                server=SSpawnAtPosition("QuantumServer",AtStation(2,0));
                console=SSpawnAtPosition("QuantumConsole",AtStation(1,0));
                pod=SSpawnAtPosition("Netpod",AtStation(3,0));
                byteforge=SSpawnAtPosition("Byteforge",AtStation(0,0));
                gravityGenerator=SSpawnAtPosition("GravityGeneratorMini",AtStation(-1,1));
                links.SaveLinks(null,server,console,[("BitrunningServerSource","BitrunningConsoleSink")]);
                links.SaveLinks(null,server,pod,[("BitrunningServerSource","BitrunningNetpodSink")]);
                links.SaveLinks(null,server,byteforge,[("BitrunningServerSource","BitrunningByteforgeSink")]);
                run=SComp<QuantumServerComponent>(server);
                serverMetadata=SComp<MetaDataComponent>(server);
                initialExtraEvents=(serverMetadata.Flags&MetaDataFlags.ExtraTransformEvents)!=0;
                Assert.That(run.Points,Is.Zero);
                Assert.That(run.ScannerTier,Is.EqualTo(1));
                Assert.That(run.QualityBonus,Is.Zero);
                Assert.That(run.DomainMapUid,Is.Null);
                Assert.That(run.ActiveConnections,Is.Empty);
                Assert.That(DomainMaps(),Is.EquivalentTo(ExpectedRuntimeMaps()));
                netConsole=SEntMan.GetNetEntity(console);
                netServer=SEntMan.GetNetEntity(server);
                Assert.That(SComp<NetpodComponent>(pod).LinkedServer,Is.EqualTo(server));
                Assert.That(SEntMan.System<ByteforgeSystem>().HasLinkedByteforge(server,run),Is.True);
                Assert.That(links.GetLinks(server,console),Does.Contain((new ProtoId<SourcePortPrototype>("BitrunningServerSource"),new ProtoId<SinkPortPrototype>("BitrunningConsoleSink"))));
                Assert.That(links.GetLinks(server,pod),Does.Contain((new ProtoId<SourcePortPrototype>("BitrunningServerSource"),new ProtoId<SinkPortPrototype>("BitrunningNetpodSink"))));
                Assert.That(links.GetLinks(server,byteforge),Does.Contain((new ProtoId<SourcePortPrototype>("BitrunningServerSource"),new ProtoId<SinkPortPrototype>("BitrunningByteforgeSink"))));
                pulseBefore=SComp<ByteforgeComponent>(byteforge).VisualPulseSerial;
                Assert.That(pulseBefore,Is.Zero);
            });
            // Same finite-power/actual native atmosphere comparator as the previously measured small C fixture.
            // No living runner exists while the fixture's air and stock gravity stabilize.
            Vector2i[] stationAirTiles=[new(1,1),new(2,1),new(3,1),new(3,0),new(3,2)];
            Vector3[]? priorAir=null;
            var stableAir=0;
            await pump(Pair.SecondsToTicks(3));
            for(var i=0;i<24 && stableAir<3;i++)
            {
                await pump(Pair.SecondsToTicks(1));
                await Server.WaitAssertion(()=>
                {
                    Assert.That(owner.AttachedEntity,Is.Null);
                    var air=stationAirTiles.Select(tile=>
                    {
                        var mix=atmosphere.GetTileMixture(grid,null,tile,excite:false);
                        Assert.That(mix,Is.Not.Null);
                        return new Vector3(mix!.Pressure,mix.GetMoles(Gas.Oxygen),mix.Temperature);
                    }).ToArray();
                    var normal=air.All(a=>a.X is >=95f and <=105f && a.Y is >=20f and <=24f && a.Z is >=290f and <=297f);
                    var unchanged=priorAir!=null && air.Zip(priorAir).All(pair=>
                        MathF.Abs(pair.First.X-pair.Second.X)<=1f && MathF.Abs(pair.First.Y-pair.Second.Y)<=.25f &&
                        MathF.Abs(pair.First.Z-pair.Second.Z)<=.5f);
                    stableAir=normal && unchanged ? stableAir+1 : 0;
                    priorAir=air;
                });
            }
            Assert.That(stableAir,Is.EqualTo(3),"Actual stable station air must precede the fixture body's creation.");
            var powered=false;
            for(var i=0;i<30 && !powered;i++)
            {
                await pump(Pair.SecondsToTicks(1));
                await Server.WaitAssertion(()=>powered=HubDevices().All(uid=>SComp<ApcPowerReceiverComponent>(uid).Powered) &&
                    SComp<GravityGeneratorComponent>(gravityGenerator).GravityActive && SComp<GravityComponent>(grid).Enabled);
            }
            Assert.That(powered,Is.True,"Actual finite station network never became healthy; no receiver bypass.");
            await Server.WaitAssertion(()=>
            {
                startingCharge=CheckHubPower();
                Assert.That(startingCharge,Is.GreaterThan(9_200_000f));
                Assert.That(owner.AttachedEntity,Is.Null);
                body=SSpawnAtPosition("MobHuman",AtStation(1,1));
                card=SSpawnAtPosition("PassengerIDCard",AtStation(1,1));
                var uniform=SSpawnAtPosition("ClothingUniformJumpsuitColorGrey",AtStation(1,1));
                Assert.That(inventory.TryEquip(body,uniform,"jumpsuit"),Is.True);
                Assert.That(inventory.TryEquip(body,card,"id"),Is.True);
                Assert.That(accounts.GetPointComp(body)?.Owner,Is.EqualTo(card));
                Assert.That(AccountPoints(),Is.Zero);
                Assert.That(run.Points,Is.Zero);
                var created=minds.CreateMind(owner.UserId,"Controlled Texas basic payout component");
                mind=created.Owner;
                minds.TransferTo(mind,body,mind:created.Comp);
                Assert.That(owner.AttachedEntity,Is.EqualTo(body));
                controlled=body;movementGrid=grid;movementMap=map;
                netControlled=netBody=SEntMan.GetNetEntity(body);
                stationCrates=StationRewardCrates();
                Assert.That(stationCrates,Is.Empty);
                Assert.That(FishOnMap(map),Is.Empty);
                StationOwner();
                Assert.That(run.State,Is.EqualTo(BitrunningServerState.Ready));
                Mark($"actual controlled stock power ready; nameplate 9.6MJ (48 original finite APCs, no refill), charge={startingCharge:F0}J, body={body} mind={mind} card={card}, original default server/NP zero");
            });
            await client.WaitPost(()=>client.ResolveDependency<IStateManager>().RequestStateChange<GameplayState>());
            await pump(5);
            await pump(10);
            await sync(client);
            await client.WaitAssertion(()=>Assert.That(client.AttachedEntity,Is.EqualTo(ClientEntities().GetEntity(netBody))));
            await OpenConsole();
            await client.WaitAssertion(()=>
            {
                var cUi=ClientEntities().System<SharedUserInterfaceSystem>();
                Assert.That(cUi.TryGetUiState<QuantumConsoleBoundUiState>(ClientEntities().GetEntity(netConsole),QuantumConsoleUiKey.Key,out var state),Is.True);
                Assert.That(state!.Connected,Is.True);
                Assert.That(state.Server,Is.EqualTo(netServer));
                Assert.That(state.ServerPoints,Is.Zero);
                Assert.That(state.Domains.Single(d=>d.Id==Domain).Cost,Is.Zero);
                Assert.That(state.Domains.Single(d=>d.Id==MudwaterLoanerRuntimeComponent.Domain).Cost,Is.EqualTo(1));
            });
            // Native denied paid load from the same real zero-point BUI. This is
            // deliberately a denied request, not seeded points or a direct boot.
            await client.WaitPost(()=>ClientEntities().System<SharedUserInterfaceSystem>().ClientSendUiMessage(
                ClientEntities().GetEntity(netConsole),QuantumConsoleUiKey.Key,
                new QuantumConsoleLoadDomainMessage(MudwaterLoanerRuntimeComponent.Domain)));
            await pump(20);
            await sync(client);
            await Server.WaitAssertion(()=>
            {
                StationOwner();
                Assert.That(run.State,Is.EqualTo(BitrunningServerState.Ready));
                Assert.That(run.CurrentDomain,Is.Null);
                Assert.That(run.DomainMapUid,Is.Null);
                Assert.That(run.Points,Is.Zero);
                Assert.That(AccountPoints(),Is.Zero);
                CheckNoStationReceipt();
                Mark("actual denied zero-point paid MO BUI; no pending station run receipt or history");
            });
            // Native actual client request, not TryColdBoot or a domain-loading helper call.
            await client.WaitPost(()=>ClientEntities().System<SharedUserInterfaceSystem>().ClientSendUiMessage(
                ClientEntities().GetEntity(netConsole),QuantumConsoleUiKey.Key,new QuantumConsoleLoadDomainMessage(Domain)));
            await pump(20);
            await sync(client);
            await Server.WaitAssertion(()=>
            {
                StationOwner();
                Assert.That(run.State,Is.EqualTo(BitrunningServerState.Running));
                Assert.That(run.CurrentDomain,Is.EqualTo(Domain));
                Assert.That(run.Points,Is.Zero);
                Assert.That(AccountPoints(),Is.Zero);
                Assert.That(run.ObjectiveType,Is.EqualTo(BitrunningObjectiveType.CatchFish));
                Assert.That(run.ObjectiveGoal,Is.EqualTo(5));
                Assert.That(run.ObjectivePoints,Is.Zero);
                Assert.That(run.ObjectiveCompleted,Is.False);
                Assert.That(run.WasRandomizedRun,Is.False);
                domainMap=run.DomainMapUid!.Value;domainGrid=run.DomainGridUid!.Value;
                Assert.That(DomainMaps(),Is.EquivalentTo(ExpectedRuntimeMaps(domainMap)));
                initialFish=FishOnMap(domainMap);
                Assert.That(initialFish,Is.Empty);
                texasRack=DomainAt("Rack",7.5f,21.5f);
                // Freeze all six actual keyed original basic identities at cold boot, prior to admission.
                // Choose one by measured native position nearest the authored rack-side approach,
                // with a stable UID tie break; never search for an alternate after admission.
                foreach(var uid in DomainEntities(LoneStarLoanerRuntimeComponent.Prototype))
                {
                    var issue=SComp<LoneStarLoanerRuntimeComponent>(uid);
                    issuedRods.Add(uid,issue);
                    CheckBasicOriginal(uid,issue,onGrid:true);
                    Mark($"coldboot basic issue uid={uid}, actual coordinate={SComp<TransformComponent>(uid).Coordinates}");
                }
                Assert.That(issuedRods,Has.Count.EqualTo(6));
                rod=issuedRods.Keys.OrderBy(uid=>Vector2.DistanceSquared(SComp<TransformComponent>(uid).Coordinates.Position,new Vector2(6.5f,21.5f)))
                    .ThenBy(uid=>uid.Id).First();
                originalIssue=issuedRods[rod];
                south=DomainAt("WoodDoor",6.5f,18.5f);
                divider=DomainAt("WoodDoor",8.5f,20.5f);
                Assert.That(run.HasExplicitCacheMarker,Is.True);
                Assert.That(run.CacheCoordinates,Is.EqualTo(new EntityCoordinates(domainGrid,new Vector2(7.5f,19.5f))));
                Assert.That(run.SpawnCoordinates,Is.EqualTo(new EntityCoordinates(domainGrid,new Vector2(5.5f,19.5f))));
                Assert.That(run.ExitCoordinates,Is.EqualTo(new EntityCoordinates(domainGrid,new Vector2(11.5f,21.5f))));
                Assert.That(SEntMan.HasComponent<BitrunningExitMarkerComponent>(DomainAt("BitrunningExitMarker",11.5f,21.5f)),Is.True);
                Assert.That(SEntMan.HasComponent<BitrunningObjectiveDeliveryPointComponent>(DomainAt("BitrunningObjectiveCacheDeliveryPointMarker",5.5f,21.5f)),Is.True);
                Assert.That(SEntMan.HasComponent<BitrunningObjectiveDeliveryPointComponent>(DomainAt("BitrunningObjectiveCacheDeliveryPointMarker",6.5f,21.5f)),Is.True);
                CheckIncomplete();
                Mark($"actual native zero-cost Texas loaded, frozen original basic={rod}, no fitted use or replenishment");
            });
            await CloseConsole();
            await WalkCells([(2,1),(3,1)]);
            await EnterPod(5,19);
            await Server.WaitAssertion(()=>
            {
                Assert.That(DomainEntities(LoneStarLoanerRuntimeComponent.Prototype),Is.EquivalentTo(issuedRods.Keys));
                foreach(var (uid,issue) in issuedRods) CheckBasicOriginal(uid,issue,onGrid:true);
            });
            await WalkCells([(6,19),(6,20),(6,21)]);
            await Server.WaitAssertion(()=>
            {
                ActiveOwner();
                CheckBasicOriginal(rod,originalIssue!,onGrid:true);
                Assert.That(interactions.InRangeUnobstructed(currentAvatar,texasRack),Is.True);
                Assert.That(interactions.InRangeUnobstructed(currentAvatar,rod),Is.True,"Same coldboot selected original must be reachable; no relocation/alternate.");
            });
            await PressTarget(EngineKeyFunctions.Use,rod);
            await Server.WaitAssertion(()=>
            {
                Assert.That(hands.IsHolding(currentAvatar,rod),Is.True);
                CheckBasicOriginal(rod,originalIssue!,onGrid:false);
                Assert.That(SEntMan.System<LoneStarLoanerAuthoritySystem>().CanUse(currentAvatar,rod),Is.True);
                Mark($"same original basic rod={rod} held by actual avatar={currentAvatar}");
            });
            // Single rack-to-bank walk, no repeated fitted bait trips. Same live run/cast producer.
            await WalkCells([(6,20),(6,19)]);
            await Door(south,true);
            await WalkCells([(6,18),(6,17)]);
            await Door(south,false);
            await WalkCells([(6,16),(6,15),(6,14),(6,13),(6,12),(6,11),(7,11)]);
            for(var attempt=1;attempt<=24;attempt++)
            {
                await CatchAttempt(Domain,Profile,11.5f,11.5f,attempt);
                var completed=false;
                await Server.WaitAssertion(()=>
                {
                    ActiveOwner();
                    Assert.That(FishOnMap(domainMap),Is.EquivalentTo(initialFish.Concat(fishIds)));
                    Assert.That(run.ObjectivePoints,Is.EqualTo(fishIds.Count));
                    Assert.That(published.Observed.Count,Is.EqualTo(fishIds.Count));
                    completed=run.ObjectiveCompleted;
                    Assert.That(completed,Is.EqualTo(fishIds.Count==5));
                    if(!completed) CheckIncomplete();
                    Mark($"actual basic attempt {attempt}/24; same-run credited physical fish {fishIds.Count}/5");
                });
                if(completed) break;
            }
            await Server.WaitAssertion(()=>
            {
                ActiveOwner();
                Assert.That(run.ObjectiveCompleted,Is.True,"Five genuine physical catches not reached in bounded 24 native attempts; no seed, replay or refill.");
                texasPoints=run.Points;texasAccount=AccountPoints();
                var multiplier=1f+run.QualityBonus+(SComp<AvatarConnectionComponent>(currentAvatar).NoHit ? .4f : 0f);
                Assert.That(texasPoints,Is.EqualTo((int)MathF.Round(multiplier)));
                Assert.That(texasPoints,Is.EqualTo(1));
                Assert.That(texasAccount,Is.EqualTo((uint)MathF.Round(60*multiplier)));
                CheckFiveReceipts("fifth real basic catch on the bank");
                Assert.That(StationRewardCrates(),Is.EquivalentTo(stationCrates));
                cache=DomainEntities("BitrunningObjectiveCacheStructure").Single();
                Assert.That(SEntMan.HasComponent<BitrunningObjectiveCargoComponent>(cache),Is.True);
                Assert.That(SEntMan.HasComponent<BitrunningDeliveredObjectiveCargoComponent>(cache),Is.False);
                Assert.That(SEntMan.HasComponent<EntityStorageComponent>(cache),Is.False);
                Assert.That(SEntMan.HasComponent<StorageComponent>(cache),Is.False);
                var cachePos=SComp<TransformComponent>(cache).Coordinates.Position;
                Assert.That(((int)MathF.Floor(cachePos.X),(int)MathF.Floor(cachePos.Y)),Is.EqualTo((7,19)));
                Assert.That(run.CompletionLootDelivered,Is.False);
                Assert.That(SComp<ByteforgeComponent>(byteforge).VisualPulseSerial,Is.EqualTo(pulseBefore));
                Mark($"fifth real basic catch: earned server={texasPoints}, original station ID NP={texasAccount}, virtual token={cache} actual pose={cachePos}, no station cargo before delivery");
            });
            await WalkCells([(6,11),(6,12),(6,13),(6,14),(6,15),(6,16),(6,17)]);
            await Door(south,true);
            await WalkCells([(6,18),(6,19)]);
            await Door(south,false);
            // Same actual original token at the authored cache cell. Native target pull
            // input, not a direct system call; the only movement is the original walker.
            await Server.WaitAssertion(() =>
            {
                ActiveOwner();
                Assert.That(DomainEntities("BitrunningObjectiveCacheStructure"),Is.EquivalentTo(new[]{cache}));
                Assert.That(interactions.InRangeUnobstructed(currentAvatar,cache),Is.True);
                Assert.That(SComp<PullerComponent>(currentAvatar).Pulling,Is.Null);
            });
            await sync(client);
            await PressTarget(ContentKeyFunctions.TryPullObject,cache);
            await Server.WaitAssertion(() =>
            {
                Assert.That(SComp<PullerComponent>(currentAvatar).Pulling,Is.EqualTo(cache));
                Assert.That(SComp<PullableComponent>(cache).Puller,Is.EqualTo(currentAvatar));
                Assert.That(SComp<PullableComponent>(cache).PullJointId,Is.Not.Null);
                Mark($"native mapped cache pull input accepted, original UID={cache}");
            });
            // Native walking alone leaves enough distance-joint slack for the crate to stay
            // below the two authored sensors. Approach the free floor cell, stop walking,
            // then use the existing remappable MovePulledObject pointer binding on the actual
            // original sensor. The normal server PullController moves the existing crate
            // by physics; no relocation, joint edit, collision injection or delivery API.
            var at=(X:5,Y:20);
            await WalkCells([(5,19),at],recenterPulledCache:true);
            await pump(15);
            await sync(client);
            EntityUid deliverySensor=default;
            var delivered=false;
            await Server.WaitAssertion(() =>
            {
                CheckHubPower();
                Assert.That(DomainEntities("BitrunningObjectiveCacheDeliveryPointMarker").Count,Is.EqualTo(2));
                deliverySensor=DomainAt("BitrunningObjectiveCacheDeliveryPointMarker",5.5f,21.5f);
                Assert.That(DomainAt("BitrunningObjectiveCacheDeliveryPointMarker",6.5f,21.5f),Is.Not.EqualTo(deliverySensor));
                Assert.That(DomainEntities("BitrunningObjectiveCacheStructure"),Is.EquivalentTo(new[]{cache}));
                Assert.That(SComp<PullerComponent>(currentAvatar).Pulling,Is.EqualTo(cache));
                Assert.That(SComp<PullableComponent>(cache).Puller,Is.EqualTo(currentAvatar));
                Assert.That(SComp<PullableComponent>(cache).PullJointId,Is.Not.Null);
                CheckAt(SComp<TransformComponent>(currentAvatar).Coordinates.Position,at.X,at.Y);
                Assert.That(SComp<PhysicsComponent>(currentAvatar).LinearVelocity.Length(),Is.LessThan(.05f));
                Mark($"native stationary cache approach: original token={cache} pos={SComp<TransformComponent>(cache).Coordinates}, original sensor={deliverySensor} pos={SComp<TransformComponent>(deliverySensor).Coordinates}");
            });
            await PressTarget(ContentKeyFunctions.MovePulledObject,deliverySensor);
            await Server.WaitAssertion(() =>
            {
                delivered=SEntMan.Deleted(cache);
                if(!delivered)
                {
                    Assert.That(SComp<PullerComponent>(currentAvatar).Pulling,Is.EqualTo(cache));
                    Assert.That(SComp<PullableComponent>(cache).Puller,Is.EqualTo(currentAvatar));
                    var moving=SComp<PullMovingComponent>(cache);
                    Assert.That(Vector2.DistanceSquared(transform.ToMapCoordinates(moving.MovingTo).Position,
                        transform.GetWorldPosition(deliverySensor)),Is.LessThan(.000001f));
                    Mark($"native MovePulledObject accepted for original token={cache}, actual target={moving.MovingTo}, sensor={deliverySensor}");
                }
                else
                    Mark($"native MovePulledObject input reached original sensor={deliverySensor}; token={cache} deleted before the first observer tick");
            });
            // A single real pointer input only. Give physics a bounded settle window while
            // the actor stays within that same tile; never reissue an input or move the crate.
            for(var window=0;!delivered && window<20;window++)
            {
                await pump(6);
                await Server.WaitAssertion(() =>
                {
                    CheckHubPower();
                    delivered=SEntMan.Deleted(cache);
                    if(!delivered)
                    {
                        Assert.That(SComp<PullerComponent>(currentAvatar).Pulling,Is.EqualTo(cache));
                        Assert.That(SComp<PullableComponent>(cache).Puller,Is.EqualTo(currentAvatar));
                        Assert.That(SComp<PullableComponent>(cache).PullJointId,Is.Not.Null);
                        CheckAt(SComp<TransformComponent>(currentAvatar).Coordinates.Position,at.X,at.Y);
                        Mark($"native stationary cache physics window={window+1}: exact original token={cache}, actual pos={SComp<TransformComponent>(cache).Coordinates}");
                    }
                });
            }
            await Server.WaitAssertion(() =>
            {
                CheckHubPower();
                Assert.That(delivered,Is.True,"Original virtual token never collided with the actual mapped delivery sensor. No direct delivery or relocation fallback.");
                Assert.That(DomainEntities("BitrunningObjectiveCacheStructure"),Is.Empty);
                Assert.That(run.CompletionLootDelivered,Is.True);
                Assert.That(SComp<ByteforgeComponent>(byteforge).VisualPulseSerial,Is.EqualTo(pulseBefore+1));
                Assert.That(SComp<PullerComponent>(currentAvatar).Pulling,Is.Null);
                var added=StationRewardCrates();
                added.ExceptWith(stationCrates);
                reward=added.Single();
                Assert.That(Vector2.Distance(transform.GetWorldPosition(reward),transform.GetWorldPosition(byteforge)),Is.LessThanOrEqualTo(1f));
                rewardContents=SComp<EntityStorageComponent>(reward).Contents.ContainedEntities.ToHashSet();
                Assert.That(rewardContents,Is.Not.Empty);
                CheckFiveReceipts("physical cache delivered through native sensor and actual Byteforge");
                Mark($"exact native token={cache} deleted; new physical station reward={reward} through actual Byteforge={byteforge} and nonempty original contents={string.Join(",",rewardContents)}");
            });
            // Return to the exact previously passed cabin exit approach, independent of
            // which natural sensor accepted the pull. No direct avatar/cargo relocation.
            if(at.X==5) await WalkCells([(6,at.Y)]);
            if(at.Y!=20) await WalkCells([(6,20)]);
            await WalkCells([(7,20)]);
            await Door(divider,true);
            await WalkCells([(8,20),(9,20)]);
            await Door(divider,false);
            await WalkCells([(10,20),(11,20),(11,21)]);
            await Server.WaitAssertion(()=>Mark("actual cardinal path reached original mapped exit tile"));
            await ObserveVoluntaryExit();
            await Server.WaitAssertion(()=>
            {
                Assert.That(DomainEntities(LoneStarLoanerRuntimeComponent.Prototype),Is.EquivalentTo(issuedRods.Keys));
                Assert.That(SComp<LoneStarLoanerRuntimeComponent>(rod),Is.SameAs(originalIssue));
                Assert.That(SComp<TransformComponent>(rod).MapUid,Is.EqualTo(domainMap));
                Assert.That(SComp<TransformComponent>(rod).ParentUid,Is.EqualTo(domainGrid));
                Assert.That(FishOnMap(domainMap),Is.EquivalentTo(fishIds));
                Assert.That(FishOnMap(map),Is.Empty);
                CheckFiveReceipts("mapped voluntary exit; all five actual fish remain in domain");
                CheckStationReward();
            });
            await ReturnToConsole();
            await OpenConsole();
            await Server.WaitAssertion(()=>
            {
                StationOwner();
                CheckFiveReceipts("before native Stop");
                CheckStationReward();
                Assert.That(run.Cooldown.TotalSeconds,Is.EqualTo(120d));
                Assert.That(run.CooldownEfficiency,Is.EqualTo(1f));
                moStopRequest=SGameTiming.CurTime;
            });
            await client.WaitPost(()=>ClientEntities().System<SharedUserInterfaceSystem>().ClientSendUiMessage(
                ClientEntities().GetEntity(netConsole),QuantumConsoleUiKey.Key,new QuantumConsoleStopDomainMessage()));
            await pump(20);
            await sync(client);
            await Server.WaitAssertion(()=>
            {
                StationOwner();
                Assert.That(run.State,Is.EqualTo(BitrunningServerState.CoolingDown));
                Assert.That(SEntMan.Deleted(domainMap),Is.True);
                Assert.That(run.DomainMapUid,Is.Null);
                Assert.That(DomainMaps(),Is.EquivalentTo(ExpectedRuntimeMaps()));
                Assert.That(run.Points,Is.EqualTo(texasPoints));
                Assert.That(AccountPoints(),Is.EqualTo(texasAccount));
                Assert.That(issuedRods.Keys.Concat(fishIds).All(SEntMan.Deleted),Is.True);
                Assert.That(SEntMan.Deleted(cache),Is.True);
                Assert.That(FishOnMap(map),Is.Empty);
                CheckStationReward();
                var remaining=CheckHubPower();
                Assert.That(remaining,Is.GreaterThan(0f).And.LessThan(startingCharge));
                chargeBeforeCooldown=remaining;
                cooldownEnd=run.CooldownEndTime;
                Assert.That(cooldownEnd,Is.GreaterThanOrEqualTo(moStopRequest+TimeSpan.FromSeconds(120)));
                Assert.That(cooldownEnd,Is.LessThanOrEqualTo(SGameTiming.CurTime+TimeSpan.FromSeconds(120)));
                Assert.That(SGameTiming.CurTime,Is.LessThan(cooldownEnd));
                Mark($"actual same body/card and earned balances retained through normal Stop; station reward={reward}; finite real charge={remaining:F0}J; native cooldown end={cooldownEnd}; no fresh/fitted or export-licence proof");
            });
            await client.WaitAssertion(()=>
            {
                var cUi=ClientEntities().System<SharedUserInterfaceSystem>();
                Assert.That(cUi.TryGetUiState<QuantumConsoleBoundUiState>(ClientEntities().GetEntity(netConsole),QuantumConsoleUiKey.Key,out var state),Is.True);
                Assert.That(state!.State,Is.EqualTo(BitrunningServerState.CoolingDown));
                Assert.That(state.Server,Is.EqualTo(netServer));
                Assert.That(state.ServerPoints,Is.EqualTo(texasPoints));
                Assert.That(state.CooldownTotalSeconds,Is.EqualTo(120f));
                Assert.That(state.CooldownRemainingSeconds,Is.GreaterThan(0f));
            });

            // Wait normal live simulation at scale 1, keeping the exact station device, card, crate and power.
            // Approach within two ticks of the recorded native deadline, then cross it; no clock/cooldown override.
            var ready=false;
            var sawBeforeBoundary=false;
            for(var batch=0;batch<24 && !ready;batch++)
            {
                var ticks=1;
                await Server.WaitAssertion(()=>
                {
                    CheckBeforeMudwater();
                    var remaining=cooldownEnd-SGameTiming.CurTime;
                    if(remaining>TimeSpan.Zero)
                    {
                        Assert.That(run.State,Is.EqualTo(BitrunningServerState.CoolingDown));
                        Assert.That(run.CooldownEndTime,Is.EqualTo(cooldownEnd));
                        var remainingTicks=(int)Math.Ceiling(remaining.TotalSeconds/SGameTiming.TickPeriod.TotalSeconds);
                        if(remainingTicks>3)
                            ticks=Math.Min(Pair.SecondsToTicks(10),remainingTicks-2);
                        else
                        {
                            sawBeforeBoundary=true;
                            ticks=3;
                            Mark("actual native server still cooling immediately before its recorded deadline");
                        }
                    }
                    else if(run.State==BitrunningServerState.Ready)
                    {
                        Assert.That(run.CooldownEndTime,Is.EqualTo(TimeSpan.Zero));
                        ready=true;
                        Mark("actual normal120s cooldown reached Ready with same earned server/card and untouched original crate");
                    }
                    else
                    {
                        Assert.That(run.State,Is.EqualTo(BitrunningServerState.CoolingDown));
                        Assert.That(SGameTiming.CurTime-cooldownEnd,Is.LessThanOrEqualTo(TimeSpan.FromSeconds(1)));
                    }
                });
                if(!ready) await pump(ticks);
            }
            Assert.That(sawBeforeBoundary,Is.True);
            Assert.That(ready,Is.True,"Wait for the real deadline, never a stop-immediate or timer override.");
            await sync(client);
            await Server.WaitAssertion(()=>
            {
                CheckBeforeMudwater();
                Assert.That(run.State,Is.EqualTo(BitrunningServerState.Ready));
                Assert.That(CheckHubPower(),Is.LessThan(chargeBeforeCooldown));
                Assert.That(ui.IsUiOpen(console,QuantumConsoleUiKey.Key,body),Is.True);
            });
            // The cooldown callback dirties the server, while the open console publishes its BUI state
            // on its independent one-second refresh. Wait only for that real update using bounded normal ticks.
            // Retain the native near-boundary assertions above and never manually refresh or advance the clock.
            var clientReady=false;
            for(var sample=0;sample<=8 && !clientReady;sample++)
            {
                await client.WaitAssertion(()=>
                {
                    var cUi=ClientEntities().System<SharedUserInterfaceSystem>();
                    Assert.That(cUi.TryGetUiState<QuantumConsoleBoundUiState>(ClientEntities().GetEntity(netConsole),QuantumConsoleUiKey.Key,out var state),Is.True);
                    Assert.That(state!.Connected,Is.True);
                    Assert.That(state.Server,Is.EqualTo(netServer));
                    Assert.That(state.ServerPoints,Is.EqualTo(texasPoints));
                    Assert.That(state.State,Is.EqualTo(BitrunningServerState.CoolingDown).Or.EqualTo(BitrunningServerState.Ready));
                    clientReady=state.State==BitrunningServerState.Ready;
                });
                if(clientReady || sample==8) break;
                await pump(Pair.SecondsToTicks(.25f));
                await sync(client);
                await Server.WaitAssertion(()=>
                {
                    CheckBeforeMudwater();
                    Assert.That(run.State,Is.EqualTo(BitrunningServerState.Ready));
                    Assert.That(run.CooldownEndTime,Is.EqualTo(TimeSpan.Zero));
                    Assert.That(CheckHubPower(),Is.LessThan(chargeBeforeCooldown));
                    Assert.That(ui.IsUiOpen(console,QuantumConsoleUiKey.Key,body),Is.True);
                });
            }
            Assert.That(clientReady,Is.True,"The open native console never published Ready after the real server cooldown. No manual refresh or timer override.");
            await Server.WaitAssertion(()=>
            {
                CheckBeforeMudwater();
                texasOriginalMap=domainMap;texasOriginalGrid=domainGrid;texasOriginalAvatar=currentAvatar;texasOriginalRod=rod;
                texasWitnessHistory=published.Observed.ToArray();
                Assert.That(texasWitnessHistory,Has.Length.EqualTo(5));
                Assert.That(texasWitnessHistory.All(x=>x.QueryMatches),Is.True);
                Assert.That(texasWitnessHistory.Select(w=>w.Witness.ReceiptId),Is.EquivalentTo(receiptIds));
                Assert.That(texasWitnessHistory.Select(w=>w.Witness.Fish),Is.EquivalentTo(fishIds));
                Mark("actual periodic console BUI Ready after true TX cooldown, original payer/reward; freeze original actual funding witnesses before peer uses probe");
            });
            gate.Funded.SetResult(new(station,grid,map,body,card,mind,server,console,pod,byteforge,serverMetadata,initialExtraEvents,texasPoints,texasAccount,
                texasOriginalMap,texasOriginalGrid,reward,rewardContents.ToImmutableArray(),
                texasWitnessHistory.Select(x=>x.Witness).ToImmutableArray()));
            await gate.AllowBoot.Task;
            await sync(client);
            await client.WaitAssertion(()=>
            {
                var cUi=ClientEntities().System<SharedUserInterfaceSystem>();
                Assert.That(cUi.TryGetUiState<QuantumConsoleBoundUiState>(ClientEntities().GetEntity(netConsole),QuantumConsoleUiKey.Key,out var state),Is.True);
                Assert.That(state!.Connected,Is.True);
                Assert.That(state.State,Is.EqualTo(BitrunningServerState.Ready));
                Assert.That(state.Server,Is.EqualTo(netServer));
                Assert.That(state.ServerPoints,Is.EqualTo(texasPoints));
                Assert.That(state.CooldownRemainingSeconds,Is.Zero);
                var listing=state.Domains.Single(d=>d.Id==MudwaterLoanerRuntimeComponent.Domain);
                Assert.That(listing.Cost,Is.EqualTo(1));
                Assert.That(listing.IsFishing,Is.True);
                Assert.That(listing.Difficulty,Is.EqualTo(BitrunningDifficulty.Peaceful));
            });
            // Same native BUI actor and actual server, only the newly earned server point pays for this boot.
            await client.WaitPost(()=>ClientEntities().System<SharedUserInterfaceSystem>().ClientSendUiMessage(
                ClientEntities().GetEntity(netConsole),QuantumConsoleUiKey.Key,new QuantumConsoleLoadDomainMessage(MudwaterLoanerRuntimeComponent.Domain)));
            await pump(20);
            await sync(client);
            await Server.WaitAssertion(()=>
            {
                StationOwner();
                Assert.That(SGameTiming.TimeScale,Is.EqualTo(1f));
                Assert.That(run.State,Is.EqualTo(BitrunningServerState.Running));
                Assert.That(run.CurrentDomain,Is.EqualTo(MudwaterLoanerRuntimeComponent.Domain));
                Assert.That(run.DomainStartTime,Is.GreaterThanOrEqualTo(cooldownEnd));
                Assert.That(run.Points,Is.EqualTo(texasPoints-1));
                Assert.That(run.Points,Is.Zero);
                Assert.That(AccountPoints(),Is.EqualTo(texasAccount),"Personal NP must not be a deployment payment.");
                Assert.That(run.ObjectiveType,Is.EqualTo(BitrunningObjectiveType.CatchFish));
                Assert.That(run.ObjectiveGoal,Is.EqualTo(5));
                Assert.That(run.ObjectivePoints,Is.Zero);
                Assert.That(run.ObjectiveCompleted,Is.False);
                Assert.That(run.CompletionLootDelivered,Is.False);
                Assert.That(run.WasRandomizedRun,Is.False);
                moMap=run.DomainMapUid!.Value;
                moGrid=run.DomainGridUid!.Value;
                Assert.That(moMap,Is.Not.EqualTo(domainMap).And.Not.EqualTo(map));
                Assert.That(moGrid,Is.Not.EqualTo(domainGrid).And.Not.EqualTo(grid));
                Assert.That(DomainMaps(),Is.EquivalentTo(ExpectedRuntimeMaps(moMap)));
                Assert.That(SEntMan.Deleted(domainMap),Is.True);
                Assert.That(issuedRods.Keys.Concat(fishIds).All(SEntMan.Deleted),Is.True);
                Assert.That(lifecycle.TryGetStationRegistration(moMap,out _),Is.False);
                Assert.That(SComp<TransformComponent>(moGrid).MapUid,Is.EqualTo(moMap));
                Assert.That(run.SpawnCoordinates,Is.EqualTo(new EntityCoordinates(moGrid,new Vector2(7.5f,24.5f))));
                Assert.That(run.ExitCoordinates,Is.EqualTo(new EntityCoordinates(moGrid,new Vector2(3.5f,18.5f))));
                Assert.That(run.CacheCoordinates,Is.EqualTo(new EntityCoordinates(moGrid,new Vector2(3.5f,22.5f))));
                Assert.That(run.HasExplicitCacheMarker,Is.True);
                CheckMoPositions("BitrunningAvatarSpawnMarker",[new(7.5f,24.5f)]);
                CheckMoPositions("BitrunningExitMarker",[new(3.5f,18.5f)]);
                CheckMoPositions("BitrunningRewardCacheSpawnMarker",[new(3.5f,22.5f)]);
                CheckMoPositions("BitrunningObjectiveCacheDeliveryPointMarker",[new(4.5f,23.5f),new(5.5f,23.5f)]);
                CheckMoPositions("Rack",[new(3.5f,25.5f),new(4.5f,25.5f)]);
                moOriginals=MoEntities(MudwaterLoanerRuntimeComponent.Prototype);
                Assert.That(moOriginals,Has.Count.EqualTo(2));
                CheckMoPositions(MudwaterLoanerRuntimeComponent.Prototype,[new(3.6f,25.55f),new(4.52f,25.53f)]);
                foreach(var uid in moOriginals)
                {
                    var issued=SComp<MudwaterLoanerRuntimeComponent>(uid);
                    Assert.That(issued.Server,Is.EqualTo(server));
                    Assert.That(issued.Map,Is.EqualTo(moMap));
                    Assert.That(issued.Grid,Is.EqualTo(moGrid));
                    Assert.That(SComp<TransformComponent>(uid).ParentUid,Is.EqualTo(moGrid));
                    Assert.That(SComp<FishingRodComponent>(uid).ExternalCycle,Is.True);
                    Assert.That(SComp<FishingRodComponent>(uid).FishingLure,Is.Null);
                    Assert.That(SEntMan.HasComponent<FishingBaitSlotComponent>(uid),Is.False);
                    Assert.That((SComp<MetaDataComponent>(uid).Flags & MetaDataFlags.ExtraTransformEvents)!=0,Is.True);
                    Assert.That(moBaitSlots.TryReadSlotState(uid,out var empty),Is.True);
                    Assert.That(empty.Rig,Is.EqualTo(uid));Assert.That(empty.Origin,Is.SameAs(issued));
                    Assert.That(empty.OptIn,Is.SameAs(SComp<MudwaterBaitSlotComponent>(uid)));
                    Assert.That(empty.RodIdentity,Is.SameAs(SComp<FishingRodComponent>(uid)));
                    Assert.That(empty.BaitSlot,Is.SameAs(containers.GetContainer(uid,MudwaterLoanerBaitSystem.BaitContainerId)));
                    Assert.That(empty.Bait,Is.Null);Assert.That(empty.BaitIdentity,Is.Null);
                    Assert.That(empty.BaitGeneration,Is.Zero);Assert.That(empty.BaitRevision,Is.Zero);
                    Assert.That(moOriginalSlots.TryAdd(uid,empty),Is.True);
                }
                Assert.That(moOriginalSlots.Values.Select(x=>x.BaitSlot).Distinct().Count(),Is.EqualTo(2));
                moBaitCrate=MoEntities("CrateWooden").Single();
                Assert.That(SComp<TransformComponent>(moBaitCrate).Coordinates,Is.EqualTo(new EntityCoordinates(moGrid,new Vector2(5.5f,25.5f))));
                moBaitIssuer=SComp<MudwaterBaitIssuerComponent>(moBaitCrate);
                moBaitStorage=SComp<EntityStorageComponent>(moBaitCrate);
                Assert.That(moBaitIssuer.Attempted&&moBaitIssuer.Bound,Is.True);
                Assert.That(moBaitIssuer.Crate,Is.EqualTo(moBaitCrate));Assert.That(moBaitIssuer.Server,Is.EqualTo(server));
                Assert.That(moBaitIssuer.Map,Is.EqualTo(moMap));Assert.That(moBaitIssuer.Grid,Is.EqualTo(moGrid));
                moBaitIssueGeneration=moBaitIssuer.Generation;Assert.That(moBaitIssueGeneration,Is.Not.EqualTo(Guid.Empty));
                Assert.That(moBaitStorage.Open,Is.False);
                Assert.That(moBaitStorage.Contents.ContainedEntities,Is.EquivalentTo(moBaitIssuer.Originals));
                Assert.That(moBaitIssuer.Originals,Has.Count.EqualTo(24));
                foreach(var uid in moBaitIssuer.Originals)
                {
                    var original=SComp<MudwaterIssuedBaitRuntimeComponent>(uid);
                    Assert.That(original.Revision,Is.Positive);
                    Assert.That(containers.TryGetContainingContainer(uid,out var actual)&&ReferenceEquals(actual,moBaitStorage.Contents),Is.True);
                    Assert.That(moBaitOriginals.TryAdd(uid,original),Is.True);
                }
                Assert.That(moBaitOriginals.Keys.Count(uid=>Id(uid)=="ArcaneFishingBaitBread"),Is.EqualTo(12));
                Assert.That(moBaitOriginals.Keys.Count(uid=>Id(uid)=="ArcaneFishingBaitDough"),Is.EqualTo(12));
                Assert.That(gate.Stock,Is.Null);
                gate.Stock=new(server,moMap,moGrid,moBaitCrate,moBaitIssuer,moBaitIssueGeneration,moBaitOriginals,moSpentBait);
                CheckMoBaitStock(requireClosed:true);
                Mark($"actual paid native MO original cabin crate={moBaitCrate} finite 24 physical portions, 12 Bread+12 Dough, two exact empty basic dedicated slots; no refill or catch odds change");
                CheckMoWater("ArcaneMudwaterSummerBendFishingWater",83,true);
                CheckMoWater("ArcaneMudwaterPikeShoalFishingWater",78,true);
                CheckMoWater("ArcaneMudwaterCatfishPoolFishingWater",143,false);
                Assert.That(FishOnMap(moMap),Is.Empty);
                Assert.That(FishOnMap(map),Is.Empty);
                Assert.That(MoEntities("BitrunningObjectiveCacheStructure"),Is.Empty);
                Assert.That(MoEntities(LoneStarLoanerRuntimeComponent.Prototype),Is.Empty);
                Assert.That(MoEntities(LoneStarLoanerRuntimeComponent.FittedPrototype),Is.Empty);
                CheckStationReward();
                Assert.That(lifecycle.TryGetStationRunReceipts(station,out var history),Is.True);
                Assert.That(history,Is.Empty);
                Assert.That(lifecycle.TryGetRunReceiptProgress(server,out var pending),Is.True);
                Assert.That(pending.RunId,Is.Not.EqualTo(Guid.Empty));
                Assert.That(pending.Catches,Is.Zero);
                Assert.That(pending.Cargo,Is.Null);
                Assert.That(pending.Reward,Is.Null);
                Assert.That(pending.Denial,Is.EqualTo(FishingRunReceiptDenial.None));
                moReceiptRunId=pending.RunId;
                Assert.That(lifecycle.TryGetFirstEligibility(station,out var activeLease),Is.True);
                Assert.That(activeLease.Phase,Is.EqualTo(FishingFirstEligibilityPhase.Reserved));
                Assert.That(activeLease.RunId,Is.EqualTo(first?moReceiptRunId:stages.FirstBoot!.RunId));
                Assert.That(activeLease.Server,Is.EqualTo(first?server:stages.FirstBoot!.Server));
                Assert.That(lifecycle.TryGetFirstEligibleReceipts(station,out var emptyEligible),Is.True);
                Assert.That(emptyEligible,Is.Empty);
                Assert.That(SComp<MetaDataComponent>(server),Is.SameAs(serverMetadata));
                Assert.That((serverMetadata.Flags&MetaDataFlags.ExtraTransformEvents)!=0,Is.EqualTo(first||initialExtraEvents));
                Mark($"actual earned paid MO boot: same server={server}, station={station}, body={body}, card={card}, server {texasPoints}->0, NP retained={texasAccount}; exact original map={moMap} grid={moGrid} two native rods={string.Join(",",moOriginals)}, no avatar/catch/payout; actual pending run={moReceiptRunId}, station history empty");
            });

            var actualBoot=new BootWitness(server,run,moMap,moGrid,moReceiptRunId,body,card,mind);
            if(first)stages.FirstBoot=actualBoot;else stages.SecondBoot=actualBoot;
            gate.Booted.SetResult(actualBoot);
            await gate.AllowCatch.Task;
            await sync(client);

            // The other actual participant may have re-armed the common passive
            // catch probe while this participant was suspended. Preserve only our
            // already frozen genuine Texas witness snapshot, never re-read/replay it.
            await Server.WaitAssertion(()=>
            {
                StationOwner();
                Assert.That(texasOriginalMap,Is.EqualTo(domainMap));
                Assert.That(texasOriginalGrid,Is.EqualTo(domainGrid));
                Assert.That(texasOriginalAvatar,Is.EqualTo(currentAvatar));
                Assert.That(texasOriginalRod,Is.EqualTo(rod));
                Assert.That(texasWitnessHistory,Has.Length.EqualTo(5));
                Assert.That(texasWitnessHistory.All(x=>x.QueryMatches),Is.True);
                Assert.That(texasWitnessHistory.Select(x=>x.Witness.Fish),Is.EquivalentTo(fishIds));
                Assert.That(texasWitnessHistory.Select(x=>x.Witness.ReceiptId),Is.EquivalentTo(receiptIds));
                Assert.That(SEntMan.Deleted(texasOriginalMap),Is.True);
                Assert.That(issuedRods.Keys.Concat(fishIds).All(SEntMan.Deleted),Is.True);
                // Only change the fixture's observation target, never the domain, avatar or station state.
                domainMap=moMap;
                domainGrid=moGrid;
                moStartedAt=run.DomainStartTime;
                foreach(var uid in moOriginals) moIssues.Add(uid,SComp<MudwaterLoanerRuntimeComponent>(uid));
                Assert.That(moIssues,Has.Count.EqualTo(2));
                rod=DomainAt(MudwaterLoanerRuntimeComponent.Prototype,4.52f,25.53f);
                moUntouchedRod=DomainAt(MudwaterLoanerRuntimeComponent.Prototype,3.6f,25.55f);
                Assert.That(rod,Is.Not.EqualTo(moUntouchedRod));
                Assert.That(rod,Is.Not.EqualTo(texasOriginalRod));
                moNorthDoor=DomainAt("WoodDoor",8.5f,23.5f);
                moDivider=DomainAt("WoodDoor",5.5f,21.5f);
                Assert.That(moNorthDoor,Is.Not.EqualTo(moDivider));
                Assert.That(SEntMan.HasComponent<BitrunningExitMarkerComponent>(DomainAt("BitrunningExitMarker",3.5f,18.5f)),Is.True);
                _=DomainAt("ArcaneMudwaterSummerBendFishingWater",16.5f,21.5f);
                foreach(var uid in moOriginals) CheckMoOriginal(uid,onGrid:true);
                // The cargo-side contact probe is one passive system for this actual server. Before
                // changing its observation target, prove A has no prior contact or B is seeing exactly
                // A's already accepted, retired original delivery. Do not clear any unknown contact.
                if(first)
                {
                    Assert.That(moDeliveryProbe.Observed,Is.Empty);
                    Assert.That(stages.FirstOtherDeliverySensor.IsValid(),Is.False);
                }
                else
                {
                    Assert.That(stages.FirstReady&&stages.A.Retired,Is.True);
                    Assert.That(stages.FirstBoot,Is.Not.Null);
                    Assert.That(stages.FirstReceipt,Is.Not.Null);
                    var firstReceipt=stages.FirstReceipt!.Value;
                    Assert.That(firstReceipt.RunId,Is.EqualTo(stages.FirstBoot!.RunId));
                    Assert.That(firstReceipt.Station,Is.EqualTo(station));
                    Assert.That(firstReceipt.DomainMap,Is.EqualTo(stages.FirstBoot.Map).And.Not.EqualTo(moMap));
                    Assert.That(firstReceipt.DomainGrid,Is.EqualTo(stages.FirstBoot.Grid).And.Not.EqualTo(moGrid));
                    Assert.That(moDeliveryProbe.Observed,Is.EquivalentTo(new[]{(firstReceipt.Cargo,firstReceipt.Sensor,"fix1","sensor")}));
                    Assert.That(stages.FirstOtherDeliverySensor.IsValid(),Is.True);
                    Assert.That(stages.FirstOtherDeliverySensor,Is.Not.EqualTo(firstReceipt.Sensor));
                    Assert.That(new[]{firstReceipt.DomainMap,firstReceipt.DomainGrid,firstReceipt.Cargo,firstReceipt.Sensor,
                        stages.FirstOtherDeliverySensor}.All(SEntMan.Deleted),Is.True);
                    Assert.That(SEntMan.Deleted(firstReceipt.Reward),Is.False);
                    Assert.That(lifecycle.TryGetStationRunReceipts(station,out var previousHistory),Is.True);
                    Assert.That(previousHistory,Is.EqualTo(new[]{firstReceipt}));
                    Assert.That(lifecycle.TryGetFirstEligibleReceipts(station,out var previousEligible),Is.True);
                    Assert.That(previousEligible,Is.EqualTo(new[]{firstReceipt}));
                    Mark($"A exact passive delivered cargo={firstReceipt.Cargo} sensor={firstReceipt.Sensor} and both original sensors retired; first immutable receipt {firstReceipt.RunId} retained before B observation handoff");
                }
                // Freeze each original pair and arm once BEFORE its native admission. This observes
                // the entire admitted run, including old no-contact checks before the first catch.
                Assert.That(MoEntities("BitrunningObjectiveCacheStructure"),Is.Empty);
                moSensor=DomainAt("BitrunningObjectiveCacheDeliveryPointMarker",4.5f,23.5f);
                moOtherSensor=DomainAt("BitrunningObjectiveCacheDeliveryPointMarker",5.5f,23.5f);
                CheckMoSensors();
                if(first)stages.FirstOtherDeliverySensor=moOtherSensor;
                else
                {
                    Assert.That(new[]{moSensor,moOtherSensor},Does.Not.Contain(stages.FirstReceipt!.Value.Sensor));
                    Assert.That(new[]{moSensor,moOtherSensor},Does.Not.Contain(stages.FirstOtherDeliverySensor));
                }
                moDeliveryProbe.Arm(moSensor,moOtherSensor);
                Assert.That(moDeliveryProbe.Observed,Is.Empty);
                Mark($"Before native MO admission, armed passive contact observer exactly once for own original sensor pair={moSensor},{moOtherSensor}; no contact or cache");
                Mark($"MO admission target frozen from exact paid original map: selected rod={rod}, untouched={moUntouchedRod}, north={moNorthDoor}, divider={moDivider}, same original body={body} card={card} server={server}");
            });
            await CloseConsole();
            await WalkCells([(2,1),(3,1)]);
            await EnterPod(7,24);
            await Server.WaitAssertion(()=>
            {
                moAvatar=currentAvatar;
                ActiveOwner();
                Assert.That(moAvatar,Is.Not.EqualTo(texasOriginalAvatar).And.Not.EqualTo(body));
                Assert.That(published.Observed,Is.Empty);
                CheckMoIncomplete(0,rodOnGrid:true);
                Mark($"actual MO active typed map={moMap}; complete runtime owners exactly map={moMap} and same connected avatar={moAvatar}; neither is a second map");
                Mark($"actual same original body admitted through native pod to first paid MO avatar={moAvatar}; no receipt replay or prior balance seed");
            });

            // Original authored MO cabin route, not a coordinate staging shortcut.
            await WalkCells([(6,24),(5,24),(4,24)]);
            await Server.WaitAssertion(()=>
            {
                ActiveOwner();
                CheckMoIncomplete(0,rodOnGrid:true);
                Assert.That(interactions.InRangeUnobstructed(moAvatar,rod),Is.True);
            });
            await PressTarget(EngineKeyFunctions.Use,rod);
            await EnsureActive(rod);
            await Server.WaitAssertion(()=>
            {
                ActiveOwner();
                Assert.That(hands.IsHolding(moAvatar,rod),Is.True);
                CheckMoIncomplete(0,rodOnGrid:false);
                Mark($"native original MO second rack rod picked up: {rod}; other original {moUntouchedRod} still in rack");
            });
            await WalkCells([(5,24),(6,24),(7,24),(7,23)]);
            await Door(moNorthDoor,true);
            await WalkCells([(8,23),(9,23)]);
            await Door(moNorthDoor,false);
            await WalkCells([(10,23),(11,23),(12,23),(12,22),(12,21)]);
            await ProveEmptyMoNativeCastDenied();
            // Same exact dry bank/cabin route for initial and subsequent real
            // reload. No pre-seeding, pile teleport, spare bait gear or auto-issue.
            await EnsureMoBaitAtBank();
            await ProveUnspentPreNibbleRecall();

            // Same paid native run and original map, original rod and physical controls;
            // extend 1/5 to five new distinct physical receipts, not an additional run or refill.
            // Recheck the same original sensor pair and the entire observation interval from
            // before admission. Do not re-arm here or hide any earlier native contact.
            await Server.WaitAssertion(()=>
            {
                ActiveOwner();
                CheckMoSensors();
                Assert.That(moDeliveryProbe.Observed,Is.Empty);
                CheckMoIncomplete(0,rodOnGrid:false);
            });
            var firstMarked=false;
            for(var attempt=1;attempt<=24;attempt++)
            {
                await EnsureMoBaitAtBank();
                await CatchMoAttempt(attempt);
                var complete=false;
                await Server.WaitAssertion(()=>
                {
                    ActiveOwner();
                    complete=moFishIds.Count==5 && (!first || moAdditionalCatch != null);
                    Assert.That(hands.TryGetActiveItem(moAvatar,out var held) && held==rod,Is.True);
                    if(moFishIds.Count==5)
                        CheckMoCompleted(rodOnGrid:false,delivered:false);
                    else
                        CheckMoIncomplete(moFishIds.Count,rodOnGrid:false);
                    if(moFishIds.Count==1 && !firstMarked)
                    {
                        firstMarked=true;
                        Mark($"first actual MO physical fish={moFishIds.Single()}, receipt={moReceiptIds.Single()}, owner={moAvatar} body={body} card={card}; exactly 1/5, uncompleted and no MO reward or export");
                    }
                    Mark($"actual MO attempt {attempt}/24; same paid run physical fish={moFishIds.Count}/5");
                });
                if(complete) break;
            }
            await Server.WaitAssertion(()=>
            {
                ActiveOwner();
                Assert.That(firstMarked,Is.True);
                Assert.That(moFishIds,Has.Count.EqualTo(5),"Five genuine MO physical fish were not obtained in bounded ordinary attempts; no second run/retry or fallback.");
                Assert.That(moAdditionalCatch.HasValue,Is.EqualTo(first),"The first paid run must land one more genuine physical fish within the same 24 attempts/original stock and still retain the original five-credit receipt; no second run or forced draw.");
                CheckMoCompleted(rodOnGrid:false,delivered:false);
                Mark($"actual new MO five fish={string.Join(",",moFishIds)} unique receipts={string.Join(",",moReceiptIds)}; same owner={moAvatar} body={body} card={card} server={server}, 5/5, exact earned server={moEarnedPoints} cumulative NP={moEarnedAccount}; one original token={moCache}, no MO station crate yet");
            });

            await WalkCells([(12,22),(12,23),(11,23),(10,23),(9,23)]);
            await Door(moNorthDoor,true);
            await WalkCells([(8,23),(7,23)]);
            await CloseMoNorthReturnDoor();
            await WalkCells([(6,23),(5,23),(5,22)]);
            // One extra original dry cabin cell west of (5,22), token one tile west
            // and selected original sensor one tile north. No walking with pulled cargo.
            await WalkCells([(4,22)]);
            await pump(15);
            await sync(client);
            string? moPullJoint=null;
            await Server.WaitAssertion(()=>
            {
                CheckMoCompleted(rodOnGrid:false,delivered:false);
                CheckMoCacheStand();
                Assert.That(interactions.InRangeUnobstructed(moAvatar,moCache),Is.True);
                Assert.That(interactions.InRangeUnobstructed(moAvatar,moSensor),Is.True);
                Assert.That(SComp<PullerComponent>(moAvatar).Pulling,Is.Null);
                Assert.That(SComp<PullableComponent>(moCache).Puller,Is.Null);
                Assert.That(moDeliveryProbe.Observed,Is.Empty);
            });
            await PressTarget(ContentKeyFunctions.TryPullObject,moCache);
            await Server.WaitAssertion(()=>
            {
                moPullJoint=SComp<PullableComponent>(moCache).PullJointId;
                Assert.That(moPullJoint,Is.Not.Null);
                CheckMoCachePull(moPullJoint!);
                Mark($"native MO original mapped token pull accepted: cargo={moCache} joint={moPullJoint} actual two sensors={moSensor},{moOtherSensor}");
            });
            await pump(15);
            await sync(client);
            await Server.WaitAssertion(()=>
            {
                CheckMoCompleted(rodOnGrid:false,delivered:false);
                CheckMoCachePull(moPullJoint!);
                Assert.That(moDeliveryProbe.Observed,Is.Empty);
                Mark($"native stationary MO cache approach: original token={moCache} pos={SComp<TransformComponent>(moCache).Coordinates}, actual target sensor={moSensor} pos={SComp<TransformComponent>(moSensor).Coordinates}, other sensor={moOtherSensor}, no native cargo collision yet");
            });
            // Exactly one existing native pointer input, not a sensor/cargo event injection,
            // direct delivery, transform or joint edit, second attempt or alternative sensor.
            await PressTarget(ContentKeyFunctions.MovePulledObject,moSensor);
            var moDelivered=false;
            await Server.WaitAssertion(()=>
            {
                moDelivered=SEntMan.Deleted(moCache);
                CheckMoCacheStand();
                if(!moDelivered)
                {
                    CheckMoCachePull(moPullJoint!);
                    var moving=SComp<PullMovingComponent>(moCache);
                    Assert.That(Vector2.DistanceSquared(transform.ToMapCoordinates(moving.MovingTo).Position,
                        transform.GetWorldPosition(moSensor)),Is.LessThan(.000001f));
                    Mark($"native MO MovePulledObject accepted for original token={moCache}, actual target={moving.MovingTo}, original sensor={moSensor}");
                }
                else
                    Mark($"native MO MovePulledObject input reached original target={moSensor}; cargo={moCache} deleted before first observer tick");
            });
            // Same one-input bounded physics window as the previously proved Texas route.
            for(var window=0;!moDelivered && window<20;window++)
            {
                await pump(6);
                await Server.WaitAssertion(()=>
                {
                    CheckMoCacheStand();
                    moDelivered=SEntMan.Deleted(moCache);
                    if(!moDelivered)
                    {
                        CheckMoCachePull(moPullJoint!);
                        Mark($"native stationary MO cache physics window={window+1}: exact original token={moCache}, actual pos={SComp<TransformComponent>(moCache).Coordinates}");
                    }
                });
            }
            await Server.WaitAssertion(()=>
            {
                CheckMoCacheStand();
                Assert.That(moDelivered,Is.True,"Original MO token never collided with the selected actual mapped sensor; no retry or direct delivery fallback.");
                Assert.That(SEntMan.Deleted(moCache),Is.True);
                Assert.That(DomainEntities("BitrunningObjectiveCacheStructure"),Is.Empty);
                Assert.That(SComp<PullerComponent>(moAvatar).Pulling,Is.Null);
                Assert.That(run.CompletionLootDelivered,Is.True);
                // Directed native physics emits both entities' StartCollideEvent. The passive
                // cargo-side probe sees the exact original UID and sensor fixture without
                // duplicating the production delivery-side subscription or mutating state.
                CheckMoDeliveryContact();
                Assert.That(SComp<ByteforgeComponent>(byteforge).VisualPulseSerial,Is.EqualTo(pulseBefore+2));
                moReward=StationRewardCrates().Except(stationCrates.Append(reward)).Single();
                Assert.That(Vector2.Distance(transform.GetWorldPosition(moReward),transform.GetWorldPosition(byteforge)),Is.LessThanOrEqualTo(1f));
                moRewardContents=SComp<EntityStorageComponent>(moReward).Contents.ContainedEntities.ToHashSet();
                CheckMoCompleted(rodOnGrid:false,delivered:true);
                Mark($"actual MO collision cargo={moCache} fixture=fix1 sensor={moSensor} fixture=sensor (other original {moOtherSensor} no contact), token deleted; new physical station reward={moReward} contents={string.Join(",",moRewardContents)}, original Texas reward={reward} contents={string.Join(",",rewardContents)} unchanged, actual Byteforge={byteforge} second pulse, earned balances retained");
            });
            await WalkCells([(5,22)]);
            await Door(moDivider,true);
            await WalkCells([(5,21),(5,20)]);
            await Door(moDivider,false);
            await WalkCells([(4,20),(4,19),(3,19)]);
            await Server.WaitAssertion(()=>
            {
                ActiveOwner();
                CheckMoCompleted(rodOnGrid:false,delivered:true);
                Assert.That(hands.TryGetActiveItem(moAvatar,out var held) && held==rod,Is.True);
            });
            await WalkCells([(3,18)]);
            await Server.WaitAssertion(()=>
            {
                ActiveOwner();
                CheckMoCompleted(rodOnGrid:false,delivered:true);
                Assert.That(lifecycle.TryGetRunReceiptProgress(server,out var pending),Is.True);
                Assert.That(pending.RunId,Is.EqualTo(moReceiptRunId));
                Assert.That(pending.PendingMappedExit,Is.True);
                Assert.That(lifecycle.TryGetStationRunReceipts(station,out var history),Is.True);
                Assert.That(history,Is.EquivalentTo(PriorOrdinaryHistory()));
                CheckEligibilityForOwnReceipt();
                Mark("actual cardinal MO reached original mapped exit, stored native DoAfter pending; no station receipt before native return");
            });
            await ObserveVoluntaryExit();
            await Server.WaitAssertion(()=>
            {
                StationOwner();
                CheckMoCompleted(rodOnGrid:true,delivered:true,avatarConnected:false);
                Mark($"actual MO detached shell={moAvatar} remains same map/grid under exact reciprocal pod reference, no actor control; typed map={moMap} only, complete runtime owners exactly map + shell");
                CheckMoBaitStock(requireClosed:true);
                Assert.That(moBaitOriginals.Keys.Where(uid=>!moSpentBait.Contains(uid)).All(uid=>SComp<TransformComponent>(uid).MapUid==moMap),Is.True);
                Mark($"native MO mapped voluntary exit returned same original body/card and left {5+(moAdditionalCatch.HasValue?1:0)} physical fish, only five credited, both original loaners and all unspent original domain bait in MO; both physical station crates retained, no export");
            });
            await ReturnToConsole();
            await OpenConsole();
            await Server.WaitAssertion(()=>
            {
                StationOwner();
                CheckMoCompleted(rodOnGrid:true,delivered:true,avatarConnected:false);
                Assert.That(run.Cooldown.TotalSeconds,Is.EqualTo(120d));
                Assert.That(run.CooldownEfficiency,Is.EqualTo(1f));
                moStopRequest=SGameTiming.CurTime;
            });
            // Normal Stop retains only the actually earned fifth-catch points and
            // both already delivered physical station crates; no paid entry refund.
            await client.WaitPost(()=>ClientEntities().System<SharedUserInterfaceSystem>().ClientSendUiMessage(
                ClientEntities().GetEntity(netConsole),QuantumConsoleUiKey.Key,new QuantumConsoleStopDomainMessage()));
            await pump(20);
            await sync(client);
            await Server.WaitAssertion(()=>
            {
                StationOwner();
                Assert.That(run.State,Is.EqualTo(BitrunningServerState.CoolingDown));
                Assert.That(SEntMan.Deleted(moMap),Is.True);
                Assert.That(SEntMan.Deleted(moGrid),Is.True);
                Assert.That(moOriginals.All(SEntMan.Deleted),Is.True);
                Assert.That(moBaitOriginals.Keys.All(SEntMan.Deleted),Is.True);
                Assert.That(SEntMan.Deleted(moBaitCrate),Is.True);
                Assert.That(moSpentBait.Count,Is.InRange(first?6:5,24));
                Assert.That(gate.Retired,Is.False); gate.Retired=true;
                CheckAllLiveStock();
                Assert.That(SEntMan.Deleted(moAvatar),Is.True);
                Assert.That(SEntMan.Deleted(moCache),Is.True);
                Assert.That(TypedRuntimeMaps(),Is.EquivalentTo(ExpectedRuntimeMaps()));
                Assert.That(moFishIds,Has.Count.EqualTo(5));
                Assert.That(moFishIds.All(SEntMan.Deleted),Is.True);
                if(first) Assert.That(SEntMan.Deleted(moAdditionalCatch!.Value.Fish),Is.True);
                Assert.That(issuedRods.Keys.Concat(fishIds).All(SEntMan.Deleted),Is.True);
                Assert.That(SEntMan.Deleted(texasOriginalMap),Is.True);
                CheckMoTexasHistory();
                Assert.That(run.DomainMapUid,Is.Null);
                Assert.That(run.CurrentDomain,Is.Null);
                Assert.That(DomainMaps(),Is.EquivalentTo(ExpectedRuntimeMaps()));
                Assert.That(run.Points,Is.EqualTo(moEarnedPoints));
                Assert.That(AccountPoints(),Is.EqualTo(moEarnedAccount));
                Assert.That(FishOnMap(map),Is.Empty);
                CheckMoDeliveryContact();
                CheckMoStationRewards();
                Assert.That(CheckHubPower(),Is.GreaterThan(0f).And.LessThan(startingCharge));
                Mark($"actual MO Stop deleted own original runtime map={moMap}, grid={moGrid}, disconnected shell={moAvatar}; exact global runtime marker oracle preserves only the other genuinely paid paused map if live");
                Assert.That(acceptedReceipt,Is.Not.Null);
                Assert.That(lifecycle.TryGetStationRunReceipts(station,out var history),Is.True);
                Assert.That(history,Is.EquivalentTo(PriorOrdinaryHistory().Append(acceptedReceipt!.Value)));
                Assert.That(lifecycle.TryGetRunReceiptProgress(server,out _),Is.False);
                CheckEligibilityForOwnReceipt();
                if(first)
                {
                    Assert.That(lifecycle.TryGetFirstEligibility(station,out var cooling),Is.True);
                    Assert.That(cooling.Phase,Is.EqualTo(FishingFirstEligibilityPhase.CoolingDown));
                    Assert.That(cooling.RunId,Is.EqualTo(moReceiptRunId));
                    Assert.That(cooling.Server,Is.EqualTo(server));
                    Assert.That(cooling.NextEligibleAt,Is.EqualTo(run.CooldownEndTime));
                    Assert.That(run.CooldownEndTime,Is.GreaterThanOrEqualTo(moStopRequest+QuantumServerComponent.DefaultCooldown));
                    Assert.That(SGameTiming.CurTime,Is.LessThan(run.CooldownEndTime));
                }
                Mark($"normal completed paid MO Stop retired all actual fish (5 credited) and both original rods, server={moEarnedPoints}, cumulative personal NP={moEarnedAccount}, original Texas and new MO physical station crates retained without refund; exact own immutable shared station receipt retained={acceptedReceipt.Value.RunId}; no export or entitlement");
            });
            if(first)
            {
                await WaitFirstNativeMoReady();
                gate.NativeReady.SetResult(true);
                await gate.AllowReboot.Task;
                await ThirdPaidBootAfterBothReceipts();
            }
        }
        finally
        {
            await client.WaitPost(()=>client.ResolveDependency<IInputManager>().ReleaseAllKeys());
            Stage("participant native teardown requested (not a success marker)");
            TestContext.AddTestAttachment(tracePath,"Flushed controlled real participant observations");
        }

        async Task WaitFirstNativeMoReady()
        {
            TimeSpan nativeEnd=default;
            await Server.WaitAssertion(()=>
            {
                StationOwner();
                nativeEnd=run.CooldownEndTime;
                Assert.That(nativeEnd,Is.GreaterThanOrEqualTo(moStopRequest+QuantumServerComponent.DefaultCooldown));
                Assert.That(stages.SecondBoot,Is.Not.Null);
                Assert.That(ExpectedRuntimeMaps(),Is.EquivalentTo(new[]{stages.SecondBoot!.Map}));
            });
            var ready=false;var beforeBoundary=false;
            for(var batch=0;batch<24 && !ready;batch++)
            {
                var ticks=1;
                await Server.WaitAssertion(()=>
                {
                    StationOwner();CheckStationAuthority();CheckMoStationRewards();
                    Assert.That(AccountPoints(),Is.EqualTo(moEarnedAccount));
                    Assert.That(run.Points,Is.EqualTo(moEarnedPoints));
                    Assert.That(DomainMaps(),Is.EquivalentTo(ExpectedRuntimeMaps()));
                    Assert.That(lifecycle.TryGetStationRunReceipts(station,out var history),Is.True);
                    Assert.That(history,Is.EqualTo(new[]{acceptedReceipt!.Value}));
                    Assert.That(lifecycle.TryGetFirstEligibleReceipts(station,out var eligible),Is.True);
                    Assert.That(eligible,Is.EqualTo(new[]{acceptedReceipt!.Value}));
                    Assert.That(lifecycle.TryGetFirstEligibility(station,out var current),Is.True);
                    Assert.That(current.NextEligibleAt,Is.EqualTo(nativeEnd));
                    var remaining=nativeEnd-SGameTiming.CurTime;
                    if(remaining>TimeSpan.Zero)
                    {
                        Assert.That(run.State,Is.EqualTo(BitrunningServerState.CoolingDown));
                        Assert.That(run.CooldownEndTime,Is.EqualTo(nativeEnd));
                        Assert.That(current.Phase,Is.EqualTo(FishingFirstEligibilityPhase.CoolingDown));
                        Assert.That(current.RunId,Is.EqualTo(moReceiptRunId));
                        Assert.That(current.Server,Is.EqualTo(server));
                        Assert.That(SComp<MetaDataComponent>(server),Is.SameAs(serverMetadata));
                        Assert.That((serverMetadata.Flags&MetaDataFlags.ExtraTransformEvents)!=0,Is.True);
                        var remainingTicks=(int)Math.Ceiling(remaining.TotalSeconds/SGameTiming.TickPeriod.TotalSeconds);
                        if(remainingTicks>3) ticks=Math.Min(Pair.SecondsToTicks(10),remainingTicks-2);
                        else
                        {
                            beforeBoundary=true;ticks=1;
                            Assert.That(SComp<QuantumServerComponent>(server),Is.SameAs(run));
                            Assert.That(current.LastNativeReadyAt,Is.Null);
                            Mark($"A same original server and lease still cooling immediately before native deadline; absolute deadline={nativeEnd:c} observed={SGameTiming.CurTime:c} remainingTicks={remainingTicks} remaining100ns={remaining.Ticks}");
                        }
                    }
                    else if(run.State==BitrunningServerState.Ready)
                    {
                        Assert.That(run.CooldownEndTime,Is.EqualTo(TimeSpan.Zero));
                        Assert.That(current.Phase,Is.EqualTo(FishingFirstEligibilityPhase.Available));
                        Assert.That(current.RunId,Is.Null);Assert.That(current.Server,Is.Null);
                        Assert.That(current.LastNativeReadyAt,Is.GreaterThanOrEqualTo(nativeEnd));
                        Assert.That(current.LastNativeReadyAt,Is.LessThanOrEqualTo(SGameTiming.CurTime));
                        Assert.That(SComp<MetaDataComponent>(server),Is.SameAs(serverMetadata));
                        // Release the lease veto, not an unattributable shared live flag.
                        Assert.That((serverMetadata.Flags&MetaDataFlags.ExtraTransformEvents)!=0,Is.True);
                        ready=true;
                        Mark($"A actual default120 normal native MO Stop/CoolingDown/Ready released exact station lease; B remains genuinely paid before admission; absolute deadline={nativeEnd:c} observed={SGameTiming.CurTime:c} actual native Ready={current.LastNativeReadyAt:c}");
                    }
                    else
                    {
                        Assert.That(run.State,Is.EqualTo(BitrunningServerState.CoolingDown));
                        Assert.That(current.Phase,Is.EqualTo(FishingFirstEligibilityPhase.CoolingDown));
                        Assert.That(SGameTiming.CurTime-nativeEnd,Is.LessThanOrEqualTo(TimeSpan.FromSeconds(1)));
                        Assert.That(SComp<QuantumServerComponent>(server),Is.SameAs(run));
                        Assert.That(run.CooldownEndTime,Is.EqualTo(nativeEnd));
                        Assert.That(current.LastNativeReadyAt,Is.Null);
                        Assert.That(current.RunId,Is.EqualTo(moReceiptRunId));
                        Assert.That(current.Server,Is.EqualTo(server));
                        Assert.That(SComp<MetaDataComponent>(server),Is.SameAs(serverMetadata));
                        Assert.That((serverMetadata.Flags&MetaDataFlags.ExtraTransformEvents)!=0,Is.True);
                        Mark($"A same exact lease still CoolingDown at reached absolute deadline while native callback completes; deadline={nativeEnd:c} observed={SGameTiming.CurTime:c}");
                    }
                });
                if(!ready)await pump(ticks);
            }
            Assert.That(beforeBoundary,Is.True);Assert.That(ready,Is.True);
            await sync(client);
            var uiReady=false;
            for(var sample=0;sample<=8 && !uiReady;sample++)
            {
                await client.WaitAssertion(()=>
                {
                    var cUi=ClientEntities().System<SharedUserInterfaceSystem>();
                    Assert.That(cUi.TryGetUiState<QuantumConsoleBoundUiState>(ClientEntities().GetEntity(netConsole),
                        QuantumConsoleUiKey.Key,out var state),Is.True);
                    Assert.That(state!.Connected,Is.True);Assert.That(state.Server,Is.EqualTo(netServer));
                    Assert.That(state.ServerPoints,Is.EqualTo(moEarnedPoints));
                    uiReady=state.State==BitrunningServerState.Ready;
                });
                if(!uiReady) { await pump(Pair.SecondsToTicks(.25f));await sync(client); }
            }
            Assert.That(uiReady,Is.True,"Actual periodic console Ready after real native MO cooldown.");
            await Server.WaitAssertion(()=>
            {
                Assert.That(lifecycle.TryGetFirstEligibility(station,out var current),Is.True);
                Assert.That(current.Phase,Is.EqualTo(FishingFirstEligibilityPhase.Available));
                Assert.That(SGameTiming.CurTime,Is.GreaterThanOrEqualTo(current.NextEligibleAt));
                stages.FirstReady=true;
            });
        }

        // Reboot with A's actual server point earned by its own fifth MO catch,
        // never from a seed or receipt replay. This only proves a fresh eligible
        // reservation after real release, not a new completed receipt.
        async Task ThirdPaidBootAfterBothReceipts()
        {
            FishingFirstEligibilitySnapshot prior=default;
            await Server.WaitAssertion(()=>
            {
                StationOwner();CheckStationAuthority();CheckMoStationRewards();
                Assert.That(stages.FirstReady,Is.True);
                Assert.That(stages.FirstReceipt,Is.EqualTo(acceptedReceipt));Assert.That(stages.SecondReceipt,Is.Not.Null);
                Assert.That(run.State,Is.EqualTo(BitrunningServerState.Ready));
                Assert.That(run.Points,Is.EqualTo(1));
                Assert.That(AccountPoints(),Is.EqualTo(moEarnedAccount));
                Assert.That(lifecycle.TryGetFirstEligibility(station,out prior),Is.True);
                Assert.That(prior.Phase,Is.EqualTo(FishingFirstEligibilityPhase.Available));
                Assert.That(SGameTiming.CurTime,Is.GreaterThanOrEqualTo(prior.NextEligibleAt));
                Assert.That(lifecycle.TryGetStationRunReceipts(station,out var history),Is.True);
                Assert.That(history,Is.EquivalentTo(new[]{stages.FirstReceipt!.Value,stages.SecondReceipt!.Value}));
                Assert.That(lifecycle.TryGetFirstEligibleReceipts(station,out var eligible),Is.True);
                Assert.That(eligible,Is.EqualTo(new[]{acceptedReceipt!.Value}));
                Assert.That(DomainMaps(),Is.Empty);
            });
            await sync(client);
            await client.WaitAssertion(()=>
            {
                var cUi=ClientEntities().System<SharedUserInterfaceSystem>();
                Assert.That(cUi.TryGetUiState<QuantumConsoleBoundUiState>(ClientEntities().GetEntity(netConsole),
                    QuantumConsoleUiKey.Key,out var state),Is.True);
                Assert.That(state!.Connected,Is.True);Assert.That(state.Server,Is.EqualTo(netServer));
                Assert.That(state.State,Is.EqualTo(BitrunningServerState.Ready));Assert.That(state.ServerPoints,Is.EqualTo(1));
                Assert.That(state.Domains.Single(d=>d.Id==MudwaterLoanerRuntimeComponent.Domain).Cost,Is.EqualTo(1));
            });
            await client.WaitPost(()=>ClientEntities().System<SharedUserInterfaceSystem>().ClientSendUiMessage(
                ClientEntities().GetEntity(netConsole),QuantumConsoleUiKey.Key,
                new QuantumConsoleLoadDomainMessage(MudwaterLoanerRuntimeComponent.Domain)));
            await pump(20);await sync(client);
            EntityUid freshMap=default,freshGrid=default;Guid freshRun=default;
            HashSet<EntityUid> freshRods=[];
            HashSet<EntityUid> freshStock=[];
            EntityUid freshCrate=default;
            await Server.WaitAssertion(()=>
            {
                StationOwner();CheckStationAuthority();CheckMoStationRewards();
                Assert.That(run.State,Is.EqualTo(BitrunningServerState.Running));
                Assert.That(run.Points,Is.Zero);Assert.That(AccountPoints(),Is.EqualTo(moEarnedAccount));
                Assert.That(run.CurrentDomain,Is.EqualTo(MudwaterLoanerRuntimeComponent.Domain));
                Assert.That(run.ObjectiveType,Is.EqualTo(BitrunningObjectiveType.CatchFish));
                Assert.That(run.ObjectiveGoal,Is.EqualTo(5));Assert.That(run.ObjectivePoints,Is.Zero);
                Assert.That(run.ObjectiveCompleted,Is.False);Assert.That(run.CompletionLootDelivered,Is.False);
                Assert.That(run.WasRandomizedRun,Is.False);
                freshMap=run.DomainMapUid!.Value;freshGrid=run.DomainGridUid!.Value;
                Assert.That(freshMap,Is.Not.EqualTo(moMap).And.Not.EqualTo(stages.SecondBoot!.Map));
                Assert.That(freshGrid,Is.Not.EqualTo(moGrid).And.Not.EqualTo(stages.SecondBoot!.Grid));
                Assert.That(TypedRuntimeMaps(),Is.EquivalentTo(new[]{freshMap}));
                Assert.That(DomainMaps(),Is.EquivalentTo(new[]{freshMap}));
                Assert.That(FishOnMap(freshMap),Is.Empty);
                var originals=SEntMan.AllEntityQueryEnumerator<MudwaterLoanerRuntimeComponent,TransformComponent>();
                while(originals.MoveNext(out var uid,out var issue,out var freshTransform))
                    if(freshTransform.MapUid==freshMap)
                    {
                        Assert.That(issue.Server,Is.EqualTo(server));Assert.That(issue.Map,Is.EqualTo(freshMap));
                        Assert.That(issue.Grid,Is.EqualTo(freshGrid));Assert.That(freshTransform.GridUid,Is.EqualTo(freshGrid));
                        Assert.That(moOriginals.Contains(uid),Is.False);
                        Assert.That(freshRods.Add(uid),Is.True);
                    }
                Assert.That(freshRods,Has.Count.EqualTo(2));
                // No other MO run is active here. Account for the entire new issue, not just
                // items inside a selected crate, and prove none of the retired identities returned.
                var stock=SEntMan.AllEntityQueryEnumerator<MudwaterIssuedBaitRuntimeComponent,TransformComponent>();
                while(stock.MoveNext(out var portion,out var freshIssue,out var location))
                {
                    Assert.That(freshIssue.Server,Is.EqualTo(server));Assert.That(freshIssue.Map,Is.EqualTo(freshMap));
                    Assert.That(freshIssue.Grid,Is.EqualTo(freshGrid));Assert.That(location.MapUid,Is.EqualTo(freshMap));
                    Assert.That(location.GridUid,Is.EqualTo(freshGrid));Assert.That(freshIssue.Issuer,Is.Not.SameAs(moBaitIssuer));
                    var issuer=freshIssue.Issuer; Assert.That(issuer,Is.Not.Null);
                    Assert.That(issuer!.Bound && issuer.Attempted,Is.True);
                    if(freshStock.Count==0) freshCrate=issuer!.Crate;
                    Assert.That(issuer!.Crate,Is.EqualTo(freshCrate));
                    Assert.That(freshIssue.Issuer,Is.SameAs(SComp<MudwaterBaitIssuerComponent>(freshCrate)));
                    Assert.That(containers.TryGetContainingContainer(portion,out var box) &&
                        ReferenceEquals(box,SComp<EntityStorageComponent>(freshCrate).Contents),Is.True);
                    Assert.That(stages.A.Stock!.Originals.ContainsKey(portion)||stages.B.Stock!.Originals.ContainsKey(portion),Is.False);Assert.That(freshStock.Add(portion),Is.True);
                }
                Assert.That(freshStock,Has.Count.EqualTo(24));Assert.That(freshCrate,Is.Not.EqualTo(moBaitCrate));
                Assert.That(freshStock.Count(x=>Id(x)=="ArcaneFishingBaitBread"),Is.EqualTo(12));
                Assert.That(freshStock.Count(x=>Id(x)=="ArcaneFishingBaitDough"),Is.EqualTo(12));
                Assert.That(SComp<MudwaterBaitIssuerComponent>(freshCrate).Originals,Is.EquivalentTo(freshStock));
                Assert.That(lifecycle.TryGetRunReceiptProgress(server,out var pending),Is.True);
                freshRun=pending.RunId;
                Assert.That(freshRun,Is.Not.EqualTo(Guid.Empty).And.Not.EqualTo(moReceiptRunId).And.Not.EqualTo(stages.SecondReceipt!.Value.RunId));
                Assert.That(pending.Catches,Is.Zero);Assert.That(pending.Cargo,Is.Null);Assert.That(pending.Reward,Is.Null);
                Assert.That(lifecycle.TryGetFirstEligibility(station,out var current),Is.True);
                Assert.That(current.Phase,Is.EqualTo(FishingFirstEligibilityPhase.Reserved));
                Assert.That(current.RunId,Is.EqualTo(freshRun));Assert.That(current.Server,Is.EqualTo(server));
                Assert.That(current.NextEligibleAt,Is.EqualTo(prior.NextEligibleAt));
                Assert.That(current.LastNativeReadyAt,Is.EqualTo(prior.LastNativeReadyAt));
                Assert.That(lifecycle.TryGetFirstEligibleReceipts(station,out var stillOne),Is.True);
                Assert.That(stillOne,Is.EqualTo(new[]{acceptedReceipt!.Value}));
                Mark($"actual later eligible paid MO boot run={freshRun} from re-earned point on original A server={server}, no catch, reward or new receipt");
            });
            // End this deliberately incomplete third run by ordinary native BUI,
            // not an instant teardown. Its cost is spent and no eligibility credit.
            await client.WaitPost(()=>ClientEntities().System<SharedUserInterfaceSystem>().ClientSendUiMessage(
                ClientEntities().GetEntity(netConsole),QuantumConsoleUiKey.Key,new QuantumConsoleStopDomainMessage()));
            await pump(20);await sync(client);
            await Server.WaitAssertion(()=>
            {
                StationOwner();CheckStationAuthority();CheckMoStationRewards();
                Assert.That(run.State,Is.EqualTo(BitrunningServerState.CoolingDown));
                Assert.That(run.Points,Is.Zero);Assert.That(AccountPoints(),Is.EqualTo(moEarnedAccount));
                Assert.That(SEntMan.Deleted(freshMap),Is.True);Assert.That(SEntMan.Deleted(freshGrid),Is.True);
                Assert.That(freshRods.All(SEntMan.Deleted),Is.True);
                Assert.That(freshStock.All(SEntMan.Deleted),Is.True);Assert.That(SEntMan.Deleted(freshCrate),Is.True);
                Assert.That(DomainMaps(),Is.Empty);
                Assert.That(lifecycle.TryGetRunReceiptProgress(server,out _),Is.False);
                Assert.That(lifecycle.TryGetFirstEligibility(station,out var cooling),Is.True);
                Assert.That(cooling.Phase,Is.EqualTo(FishingFirstEligibilityPhase.CoolingDown));
                Assert.That(cooling.RunId,Is.EqualTo(freshRun));Assert.That(cooling.Server,Is.EqualTo(server));
                Assert.That(cooling.NextEligibleAt,Is.EqualTo(run.CooldownEndTime));
                Assert.That(cooling.NextEligibleAt,Is.GreaterThan(prior.NextEligibleAt));
                Assert.That(lifecycle.TryGetStationRunReceipts(station,out var history),Is.True);
                Assert.That(history,Is.EquivalentTo(new[]{stages.FirstReceipt!.Value,stages.SecondReceipt!.Value}));
                Assert.That(lifecycle.TryGetFirstEligibleReceipts(station,out var stillOne),Is.True);
                Assert.That(stillOne,Is.EqualTo(new[]{acceptedReceipt!.Value}));
                Assert.That(CheckHubPower(),Is.GreaterThan(0f).And.LessThan(startingCharge));
                Mark("third incomplete paid MO ordinary Stop retained same two ordinary histories and one research eligible receipt, no refunded point");
            });
        }
        EntityCoordinates AtStation(int x,int y)=>new(grid,new Vector2(x+.5f,y+.5f));
        EntityUid[] HubDevices()=>[server,console,pod,byteforge,gravityGenerator];
        void AssertFamilyDefinedButNotGranted()
        {
            Assert.That(lifecycle.TryGetConfiguredFirstFamily(out var family), Is.True);
            Assert.That(family.RequiredDistinctReceipts, Is.EqualTo(10));
            Assert.That(family.Recipes.Select(x => x.Id), Is.EqualTo(FishingResearchLifecycleSystem.FirstFamilyRecipes));
            Assert.That(SProtoMan.TryIndex<FishingStationResearchFamilyPrototype>(FishingResearchLifecycleSystem.FirstFamilyId, out var authored), Is.True);
            Assert.That(authored, Is.SameAs(family));
            Assert.That(SProtoMan.TryIndex<EntityPrototype>(FishingResearchLifecycleSystem.FirstFragmentId, out _), Is.True);
            Assert.That(SProtoMan.TryIndex<EntityPrototype>(FishingResearchLifecycleSystem.FirstBlueprintId, out _), Is.True);

            // Authored prototypes are not issued originals. No player in these lifecycle/
            // account phases has claimed a fragment or applied an earned blueprint.
            var artifacts = SEntMan.AllEntityQueryEnumerator<MetaDataComponent>();
            while (artifacts.MoveNext(out var artifact, out var metadata))
                Assert.That(metadata.EntityPrototype?.ID is FishingResearchLifecycleSystem.FirstFragmentId or FishingResearchLifecycleSystem.FirstBlueprintId,
                    Is.False, $"Unexpected physical research artifact: {artifact}");

            var lathes = SEntMan.AllEntityQueryEnumerator<LatheComponent>();
            var latheSystem = SEntMan.System<LatheSystem>();
            while (lathes.MoveNext(out var lathe, out var component))
                if (!SEntMan.IsQueuedForDeletion(lathe))
                    Assert.That(latheSystem.GetAvailableRecipes(lathe, component).Any(x => FishingResearchLifecycleSystem.FirstFamilyRecipes.Contains(x.Id)),
                        Is.False, $"F1 recipe available without the original blueprint: {lathe}");
        }

        void CheckStationAuthority()
        {
            Assert.That(ticker.RunLevel,Is.EqualTo(GameRunLevel.InRound));
            Assert.That(ticker.RoundId,Is.EqualTo(registeredStation.RoundId));
            Assert.That(lifecycle.TryGetStationRegistration(station,out var current),Is.True);
            Assert.That(current,Is.EqualTo(registeredStation));
            Assert.That(SComp<StationDataComponent>(station),Is.SameAs(registeredData));
            Assert.That(SComp<FishingResearchStationLedgerComponent>(station),Is.SameAs(registeredMarker));
            Assert.That(registeredData.Grids,Does.Contain(grid));
            Assert.That(registeredData.OwnedGrids,Does.Contain(grid));
            Assert.That(SComp<StationMemberComponent>(grid).Station,Is.EqualTo(station));
            Assert.That(stations.GetOwningStation(grid),Is.EqualTo(station));
            Assert.That(SComp<TransformComponent>(grid).MapUid,Is.EqualTo(map));
            AssertFamilyDefinedButNotGranted();
        }
        void CheckNoStationReceipt()
        {
            Assert.That(lifecycle.TryGetStationRunReceipts(station,out var history),Is.True);
            Assert.That(history,Is.Empty);
            Assert.That(lifecycle.TryGetRunReceiptProgress(server,out _),Is.False);
            Assert.That(lifecycle.TryGetFirstEligibility(station,out var noLease),Is.True);
            Assert.That(noLease.Phase,Is.EqualTo(FishingFirstEligibilityPhase.Available));
            Assert.That(noLease.RunId,Is.Null);
            Assert.That(lifecycle.TryGetFirstEligibleReceipts(station,out var none),Is.True);
            Assert.That(none,Is.Empty);
        }
        void CheckBeforeMudwater()
        {
            StationOwner();
            CheckNoStationReceipt();
            Assert.That(SGameTiming.TimeScale,Is.EqualTo(1f));
            Assert.That(run.Points,Is.EqualTo(texasPoints));
            Assert.That(texasPoints,Is.EqualTo(1));
            Assert.That(AccountPoints(),Is.EqualTo(texasAccount));
            Assert.That(run.DomainMapUid,Is.Null);
            Assert.That(run.CurrentDomain,Is.Null);
            Assert.That(DomainMaps(),Is.EquivalentTo(ExpectedRuntimeMaps()));
            Assert.That(SEntMan.Deleted(domainMap),Is.True);
            CheckStationReward();
        }
        HashSet<EntityUid> MoEntities(string proto)
        {
            HashSet<EntityUid> found=[];
            var query=SEntMan.AllEntityQueryEnumerator<MetaDataComponent,TransformComponent>();
            while(query.MoveNext(out var uid,out var meta,out var tx))
                if(meta.EntityPrototype?.ID==proto && tx.MapUid==moMap && tx.GridUid==moGrid && !SEntMan.IsQueuedForDeletion(uid))
                    found.Add(uid);
            return found;
        }
        void CheckMoPositions(string proto,Vector2[] expected)
        {
            var actual=MoEntities(proto);
            Assert.That(actual,Has.Count.EqualTo(expected.Length),proto);
            foreach(var pos in expected)
                Assert.That(actual.Count(uid=>Vector2.DistanceSquared(SComp<TransformComponent>(uid).Coordinates.Position,pos)<.000001f),Is.EqualTo(1),proto);
        }
        void CheckMoWater(string proto,int count,bool active)
        {
            var found=MoEntities(proto);
            Assert.That(found,Has.Count.EqualTo(count),proto);
            foreach(var uid in found)
                Assert.That(SComp<FishingSpotComponent>(uid).ZoneWater,Is.EqualTo(active),proto);
        }
        float CheckHubPower()
        {
            CheckStationAuthority();
            Assert.That(SComp<QuantumServerComponent>(server),Is.SameAs(run));
            Assert.That(apcs,Has.Count.EqualTo(48));
            Assert.That(cables,Has.Count.EqualTo(53));
            var net=SComp<ApcPowerProviderComponent>(apcs[0]).Net;
            Assert.That(net,Is.Not.Null);
            foreach(var uid in apcs.Concat(cables))
            {
                Assert.That(SComp<ApcPowerProviderComponent>(uid).Net,Is.SameAs(net));
                Assert.That(SComp<TransformComponent>(uid).GridUid,Is.EqualTo(grid));
            }
            foreach(var uid in HubDevices())
            {
                Assert.That(stations.GetOwningStation(uid),Is.EqualTo(station));
                var receiver=SComp<ApcPowerReceiverComponent>(uid);
                Assert.That(receiver.Powered,Is.True);
                Assert.That(receiver.Provider?.Net,Is.SameAs(net));
                Assert.That(receiver.PowerReceived,Is.GreaterThan(0f));
            }
            Assert.That(SComp<GravityGeneratorComponent>(gravityGenerator).GravityActive,Is.True);
            Assert.That(SComp<GravityComponent>(grid).Inherent,Is.False);
            Assert.That(SComp<GravityComponent>(grid).Enabled,Is.True);
            Assert.That(SComp<ApcPowerReceiverComponent>(gravityGenerator).Load,Is.EqualTo(500f));
            Assert.That(SEntMan.System<ByteforgeSystem>().HasLinkedByteforge(server,run),Is.True);
            var charges=apcs.Select(uid=>batteries.GetCharge(uid)).ToArray();
            Assert.That(charges.Sum(c=>c.MaxCharge),Is.EqualTo(9_600_000f));
            var total=charges.Sum(c=>c.Charge);
            Assert.That(total,Is.GreaterThan(0f));
            Assert.That(total,Is.LessThanOrEqualTo(lastMeasuredCharge), "Finite original fixture stock cannot refill.");
            lastMeasuredCharge=total;
            return total;
        }
        void CheckBasicOriginal(EntityUid uid,LoneStarLoanerRuntimeComponent issue,bool onGrid)
        {
            Assert.That(SEntMan.Deleted(uid),Is.False);
            Assert.That(SEntMan.IsQueuedForDeletion(uid),Is.False);
            Assert.That(Id(uid),Is.EqualTo(LoneStarLoanerRuntimeComponent.Prototype));
            Assert.That(SComp<LoneStarLoanerRuntimeComponent>(uid),Is.SameAs(issue));
            Assert.That(issue.Server,Is.EqualTo(server));
            Assert.That(issue.Map,Is.EqualTo(domainMap));
            Assert.That(issue.Grid,Is.EqualTo(domainGrid));
            Assert.That(issue.IssuedGear,Is.Null);
            Assert.That(issue.IssuedBaitSlot,Is.Null);
            Assert.That(SEntMan.HasComponent<FishingBaitSlotComponent>(uid),Is.False);
            Assert.That(SComp<FishingRodComponent>(uid).ExternalCycle,Is.True);
            var tx=SComp<TransformComponent>(uid);
            Assert.That(tx.MapUid,Is.EqualTo(domainMap));
            Assert.That(tx.GridUid,Is.EqualTo(domainGrid));
            if(onGrid) Assert.That(tx.ParentUid,Is.EqualTo(domainGrid));
        }
        HashSet<EntityUid> FishOnMap(EntityUid where)
        {
            HashSet<EntityUid> result=[];
            var q=SEntMan.AllEntityQueryEnumerator<FishComponent,TransformComponent>();
            while(q.MoveNext(out var uid,out _,out var tx))
                if(tx.MapUid==where && !SEntMan.IsQueuedForDeletion(uid)) result.Add(uid);
            return result;
        }
        void CheckIncomplete()
        {
            CheckNoStationReceipt();
            Assert.That(run.ObjectivePoints,Is.InRange(0,4));
            Assert.That(run.ObjectiveCompleted,Is.False);
            Assert.That(run.Points,Is.Zero);
            Assert.That(AccountPoints(),Is.Zero);
            Assert.That(DomainEntities("BitrunningObjectiveCacheStructure"),Is.Empty);
            Assert.That(run.CompletionLootDelivered,Is.False);
            Assert.That(StationRewardCrates(),Is.EquivalentTo(stationCrates));
            Assert.That(SComp<ByteforgeComponent>(byteforge).VisualPulseSerial,Is.EqualTo(pulseBefore));
        }
        HashSet<EntityUid> StationRewardCrates()
        {
            HashSet<EntityUid> found=[];
            var query=SEntMan.AllEntityQueryEnumerator<MetaDataComponent,TransformComponent>();
            while(query.MoveNext(out var uid,out var meta,out var tx))
                if(meta.EntityPrototype?.ID=="CrateBitrunSecureReward" && tx.MapUid==map && tx.GridUid==grid && !SEntMan.IsQueuedForDeletion(uid))
                    found.Add(uid);
            return found;
        }

        void CheckStationReward()
        {
            Assert.That(reward.IsValid(),Is.True);
            Assert.That(SComp<ByteforgeComponent>(byteforge).VisualPulseSerial,Is.EqualTo(pulseBefore+1));
            Assert.That(SEntMan.Deleted(reward),Is.False);
            Assert.That(StationRewardCrates(),Is.EquivalentTo(stationCrates.Append(reward)));
            Assert.That(SComp<TransformComponent>(reward).MapUid,Is.EqualTo(map));
            Assert.That(SComp<EntityStorageComponent>(reward).Contents.ContainedEntities,Is.EquivalentTo(rewardContents));
        }

        void CheckFiveReceipts(string stage)
        {
            CheckNoStationReceipt();
            Assert.That(run.ObjectivePoints,Is.EqualTo(5));
            Assert.That(run.ObjectiveGoal,Is.EqualTo(5));
            Assert.That(run.ObjectiveCompleted,Is.True);
            Assert.That(run.Points,Is.EqualTo(texasPoints));
            Assert.That(AccountPoints(),Is.EqualTo(texasAccount));
            Assert.That(published.Observed,Has.Count.EqualTo(5));
            Assert.That(fishIds,Has.Count.EqualTo(5));
            Assert.That(receiptIds,Has.Count.EqualTo(5));
            Assert.That(published.Observed.Select(x=>x.Item1.Fish),Is.EquivalentTo(fishIds));
            Assert.That(published.Observed.Select(x=>x.Item1.ReceiptId),Is.EquivalentTo(receiptIds));
            Assert.That(published.Observed.Select(x=>x.Item1.Nonce).Distinct().Count(),Is.EqualTo(5));
            foreach(var (witness,match) in published.Observed)
            {
                var caught=witness.Fish;
                Assert.That(match,Is.True);
                Assert.That(witness.Actor,Is.EqualTo(currentAvatar));
                Assert.That(witness.Rod,Is.EqualTo(rod));
                Assert.That(witness.Server,Is.EqualTo(server));
                Assert.That(witness.MapUid,Is.EqualTo(domainMap));
                Assert.That(witness.Grid,Is.EqualTo(domainGrid));
                Assert.That(witness.Domain,Is.EqualTo("LoneStarLake"));
                Assert.That(witness.Profile,Is.EqualTo("ArcaneLoneStarCoveFishingWater"));
                Assert.That(witness.User,Is.EqualTo(owner.UserId));
                Assert.That(witness.Mind,Is.EqualTo(mind));
                Assert.That(cycle.TryGetVerifiedCatch(caught,out var current) && current==witness,Is.True);
                Assert.That(SEntMan.HasComponent<FishComponent>(caught),Is.True);
                Assert.That(witness.Prototype.Id,Is.EqualTo(Id(caught)));
                Assert.That(SEntMan.HasComponent<ItemComponent>(caught),Is.True);
                Assert.That(SEntMan.HasComponent<BitrunningFishObjectiveCreditedComponent>(caught),Is.True);
                Assert.That(SComp<TransformComponent>(caught).MapUid,Is.EqualTo(domainMap));
                Assert.That(SComp<TransformComponent>(caught).GridUid,Is.EqualTo(domainGrid));
            }
            Mark($"{stage}: actual five fish={string.Join(",",fishIds)} unique receipts={string.Join(",",receiptIds)} body={body} card={card} mind={mind}, completed 5/5, server={texasPoints}, NP={texasAccount}");
        }

        string? Id(EntityUid uid) => SComp<MetaDataComponent>(uid).EntityPrototype?.ID;

        uint AccountPoints()
        {
            Assert.That(accounts.GetPointComp(body)?.Owner,Is.EqualTo(card));
            return accounts.GetPointComp(body)!.Value.Comp?.Points ?? 0u;
        }

        void StationOwner()
        {
            Assert.That(Server.ResolveDependency<IPlayerManager>().Sessions.Single(p=>p.UserId==owner.UserId),Is.SameAs(owner));
            Assert.That(owner.AttachedEntity,Is.EqualTo(body));
            Assert.That(mobState.IsAlive(body),Is.True);
            Assert.That(minds.TryGetMind(body,out var actualMind,out var live),Is.True);
            Assert.That(actualMind,Is.EqualTo(mind));
            Assert.That(live!.OwnedEntity,Is.EqualTo(body));
            Assert.That(live.CurrentEntity,Is.EqualTo(body));
            Assert.That(live.IsVisitingEntity,Is.False);
            Assert.That(stations.GetOwningStation(body),Is.EqualTo(station));
            Assert.That(SComp<TransformComponent>(body).GridUid,Is.EqualTo(grid));
            Assert.That(SComp<TransformComponent>(body).MapUid,Is.EqualTo(map));
            Assert.That(accounts.TryFindIdCard(body)?.Owner,Is.EqualTo(card));
            Assert.That(inventory.TryGetSlotEntity(body,"id",out var worn) && worn==card,Is.True);
            _=AccountPoints();
            Assert.That(run.ActiveConnections,Is.Empty);
            CheckHubPower();
        }

        void ActiveOwner()
        {
            Assert.That(Server.ResolveDependency<IPlayerManager>().Sessions.Single(p=>p.UserId==owner.UserId),Is.SameAs(owner));
            Assert.That(owner.AttachedEntity,Is.EqualTo(currentAvatar));
            Assert.That(mobState.IsAlive(currentAvatar),Is.True);
            Assert.That(mobState.IsAlive(body),Is.True);
            Assert.That(run.ActiveConnections,Is.EquivalentTo(new[]{currentAvatar}));
            Assert.That(run.DomainMapUid,Is.EqualTo(domainMap));
            Assert.That(run.DomainGridUid,Is.EqualTo(domainGrid));
            var connection=SComp<AvatarConnectionComponent>(currentAvatar);
            Assert.That(connection.OriginalBody,Is.EqualTo(body));
            Assert.That(connection.RunnerMind,Is.EqualTo(mind));
            Assert.That(connection.Netpod,Is.EqualTo(pod));
            Assert.That(connection.Server,Is.EqualTo(server));
            Assert.That(containers.GetContainer(pod,"netpod-body").ContainedEntities,Is.EquivalentTo(new[]{body}));
            Assert.That(SComp<TransformComponent>(currentAvatar).GridUid,Is.EqualTo(domainGrid));
            Assert.That(SComp<TransformComponent>(currentAvatar).MapUid,Is.EqualTo(domainMap));
            Assert.That(SEntMan.System<SharedGravitySystem>().IsWeightless(currentAvatar),Is.False);
            Assert.That(minds.TryGetMind(currentAvatar,out var actualMind,out _) && actualMind==mind,Is.True);
            CheckHubPower();
            _=AccountPoints();
        }

        async Task CloseConsole()
        {
            await client.WaitPost(()=>
            {
                Assert.That(ClientEntities().System<SharedUserInterfaceSystem>().TryGetOpenUi(ClientEntities().GetEntity(netConsole),
                    QuantumConsoleUiKey.Key,out var panel),Is.True);
                panel!.Close();
            });
            await pump(10);
            await Server.WaitAssertion(()=>Assert.That(ui.IsUiOpen(console,QuantumConsoleUiKey.Key,body),Is.False));
        }

        async Task OpenConsole()
        {
            await PressTarget(ContentKeyFunctions.ActivateItemInWorld,console);
            await pump(20);
            await sync(client);
            await Server.WaitAssertion(()=>
            {
                StationOwner();
                Assert.That(ui.IsUiOpen(console,QuantumConsoleUiKey.Key,body),Is.True);
            });
        }

        async Task EnterPod(int x,int y)
        {
            currentAvatar=default;
            await Server.WaitAssertion(()=>
            {
                StationOwner();
                Assert.That(run.CurrentDomain,Is.Not.Null);
                Assert.That(interactions.InRangeUnobstructed(body,pod),Is.True);
                Assert.That(SComp<NetpodComponent>(pod).Occupant,Is.Null);
            });
            float sx=0;
            await client.WaitAssertion(()=>sx=ClientEntities().System<DragDropSystem>().Deadzone+1f);
            NetEntity net=default;
            await Server.WaitAssertion(()=>net=SEntMan.GetNetEntity(pod));
            await Key(EngineKeyFunctions.Use,BoundKeyState.Down,netBody,new ScreenCoordinates(sx,0f,WindowId.Main));
            try { await pump(3); }
            finally { await Key(EngineKeyFunctions.Use,BoundKeyState.Up,net,new ScreenCoordinates(0f,0f,WindowId.Main)); }
            for(var i=0;i<60 && currentAvatar==default;i++)
            {
                await pump(8);
                await Server.WaitAssertion(()=>
                {
                    if(owner.AttachedEntity is {} a && a!=body) currentAvatar=a;
                });
            }
            Assert.That(currentAvatar.IsValid(),Is.True,"Actual native pod admission did not create an avatar; no fallback.");
            await Server.WaitAssertion(()=>
            {
                controlled=currentAvatar;
                movementGrid=domainGrid;
                movementMap=domainMap;
                netControlled=SEntMan.GetNetEntity(currentAvatar);
                ActiveOwner();
                Assert.That(hands.EnumerateHeld(currentAvatar),Is.Empty,"Original avatar must have the ordinary empty hands, not a fixture kit.");
                published.Arm(currentAvatar);
                Mark("ordinary native pod admission of this original station body");
            });
            await sync(client);
            await client.WaitAssertion(()=>Assert.That(client.AttachedEntity,Is.EqualTo(ClientEntities().GetEntity(netControlled))));
            bool mobile=false;
            for(var i=0;i<10 && !mobile;i++)
            {
                await pump(Pair.SecondsToTicks(1));
                await Server.WaitAssertion(()=>mobile=SComp<InputMoverComponent>(currentAvatar).CanMove);
            }
            Assert.That(mobile,Is.True,"Actual avatar never became mobile.");
            CheckAt(await Position(),x,y);
            await client.WaitAssertion(()=>
            {
                var input=client.ResolveDependency<IInputManager>();
                Assert.That(input.TryGetKeyBinding(ContentKeyFunctions.UseItemInHand,out var z),Is.True);
                Assert.That(z!.BaseKey,Is.EqualTo(Keyboard.Key.Z));
                Assert.That(input.TryGetKeyBinding(ArcaneKeyFunctions.FishingPull,out var up),Is.True);
                Assert.That(up!.BaseKey,Is.EqualTo(Keyboard.Key.PageUp));
                Assert.That(up.Mod1,Is.EqualTo(Keyboard.Key.Control));
                Assert.That(input.TryGetKeyBinding(ArcaneKeyFunctions.FishingRelease,out var down),Is.True);
                Assert.That(down!.BaseKey,Is.EqualTo(Keyboard.Key.PageDown));
                Assert.That(down.Mod1,Is.EqualTo(Keyboard.Key.Control));
            });
        }

        HashSet<EntityUid> DomainEntities(string proto)
        {
            HashSet<EntityUid> result=[];
            var q=SEntMan.AllEntityQueryEnumerator<MetaDataComponent,TransformComponent>();
            while(q.MoveNext(out var uid,out var meta,out var tx))
                if(meta.EntityPrototype?.ID==proto && tx.MapUid==domainMap && tx.GridUid==domainGrid &&
                    !SEntMan.IsQueuedForDeletion(uid)) result.Add(uid);
            return result;
        }

        EntityUid DomainAt(string proto,float x,float y) =>
            DomainEntities(proto).Single(uid=>
                SComp<TransformComponent>(uid).Coordinates.EntityId==domainGrid &&
                Vector2.DistanceSquared(SComp<TransformComponent>(uid).Coordinates.Position,new Vector2(x,y))<.000001f);

        async Task TapBinding(BoundKeyFunction key)
        {
            await Key(key,BoundKeyState.Down);
            try { await pump(3); }
            finally { await Key(key,BoundKeyState.Up); }
            await pump(3);
        }

        async Task EnsureActive(EntityUid wanted)
        {
            bool active=false;
            await Server.WaitAssertion(()=>
            {
                Assert.That(hands.IsHolding(currentAvatar,wanted),Is.True);
                active=hands.TryGetActiveItem(currentAvatar,out var held) && held==wanted;
            });
            if(!active) await TapBinding(ContentKeyFunctions.SwapHands);
            await Server.WaitAssertion(()=>Assert.That(hands.TryGetActiveItem(currentAvatar,out var held) && held==wanted,Is.True));
        }

        async Task ClearOtherHeld()
        {
            EntityUid[] extras=[];
            await Server.WaitAssertion(()=>extras=hands.EnumerateHeld(currentAvatar).Where(x=>x!=rod).ToArray());
            foreach(var held in extras)
            {
                // Drop through the actual bound world input at the active body coordinate.
                await EnsureActive(held);
                await TapBinding(ContentKeyFunctions.Drop);
                await Server.WaitAssertion(()=>
                {
                    Assert.That(hands.IsHolding(currentAvatar,held),Is.False);
                    Assert.That(SComp<TransformComponent>(held).MapUid,Is.EqualTo(domainMap));
                });
            }
            await EnsureActive(rod);
        }

        async Task SendZ()
        {
            await client.WaitPost(()=>client.ResolveDependency<IInputManager>().KeyDown(
                new KeyEventArgs(Keyboard.Key.Z,false,false,false,false,false,0)));
            try { await pump(3); }
            finally
            {
                await client.WaitPost(()=>client.ResolveDependency<IInputManager>().KeyUp(
                    new KeyEventArgs(Keyboard.Key.Z,false,false,false,false,false,0)));
            }
            await pump(3);
        }

        async Task NativeDirection(bool pull)
        {
            // Client input throttling uses genuine wall RealTime, not accelerated test game ticks.
            // Wait through the full real limiter interval after the preceding physical KeyUp, without
            // ticking either game, changing clock/limiter state or replacing the native input route.
            var interval=TimeSpan.FromMilliseconds(250);
            var previousReleased=lastNativeDirectionReleasedReal;
            var wait=Stopwatch.StartNew();
            if(previousReleased is {} previous)
            {
                TimeSpan now=default;
                await client.WaitAssertion(()=>now=ClientTiming().RealTime);
                while(now-previous<interval && wait.Elapsed<TimeSpan.FromSeconds(2))
                {
                    var remaining=interval-(now-previous);
                    await Task.Delay(TimeSpan.FromMilliseconds(Math.Max(1,Math.Ceiling(remaining.TotalMilliseconds))));
                    await client.WaitAssertion(()=>now=ClientTiming().RealTime);
                }
                Assert.That(now-previous,Is.GreaterThanOrEqualTo(interval),"Native physical direction pacing must respect actual client RealTime; no limiter reset or fallback.");
            }
            var waited=wait.Elapsed;
            TimeSpan keyDownAt=default;
            var physical=pull?Keyboard.Key.PageUp:Keyboard.Key.PageDown;
            await client.WaitPost(()=>
            {
                keyDownAt=ClientTiming().RealTime;
                var input=client.ResolveDependency<IInputManager>();
                input.KeyDown(new KeyEventArgs(Keyboard.Key.Control,false,false,true,false,false,0));
                input.KeyDown(new KeyEventArgs(physical,false,false,true,false,false,0));
            });
            try { await pump(Pair.SecondsToTicks(.25f)); }
            finally
            {
                await client.WaitPost(()=>
                {
                    var input=client.ResolveDependency<IInputManager>();
                    input.KeyUp(new KeyEventArgs(physical,false,false,true,false,false,0));
                    input.KeyUp(new KeyEventArgs(Keyboard.Key.Control,false,false,false,false,false,0));
                    lastNativeDirectionReleasedReal=ClientTiming().RealTime;
                });
            }
            await pump(2);
            if(previousReleased is {} previousKeyUp)
            {
                var elapsed=keyDownAt-previousKeyUp;
                Assert.That(elapsed,Is.GreaterThanOrEqualTo(interval),"Actual next physical KeyDown must follow the prior KeyUp by at least the native client limiter interval.");
                var observation=$"physical direction pace #{++nativeDirectionPaceChecks}: prior client KeyUp={previousKeyUp}, next client KeyDown={keyDownAt}, elapsed={elapsed.TotalMilliseconds:F3}ms, wall wait={waited.TotalMilliseconds:F3}ms";
                // Preserve per-direction raw evidence without overflowing the original bounded 512-line stage trace.
                TestContext.WriteLine(observation);
                if(nativeDirectionPaceChecks==1)
                    await Server.WaitAssertion(()=>Mark(observation));
            }
        }

        async Task CatchAttempt(string domain,string profile,float x,float y,int count)
        {
            await EnsureActive(rod);
            TimeSpan clientRealStart=default;
            await client.WaitAssertion(()=>clientRealStart=ClientTiming().RealTime);
            EntityUid lure=default;
            uint nonce=0;
            NetEntity startAction=default;
            NetCoordinates target=default;
            int before=0, eventsBefore=0, pointsBefore=0;
            uint accountBefore=0;
            bool noHit=false;
            await Server.WaitAssertion(()=>
            {
                ActiveOwner();
                before=run.ObjectivePoints;
                eventsBefore=published.Observed.Count;
                pointsBefore=run.Points;
                accountBefore=AccountPoints();
                noHit=SComp<AvatarConnectionComponent>(currentAvatar).NoHit;
                Assert.That(cycle.GetState(currentAvatar),Is.Null);
                Assert.That(SComp<FishingRodComponent>(rod).FishingLure,Is.Null);
                Assert.That(domain,Is.EqualTo("LoneStarLake"));
                Assert.That(before,Is.InRange(0,4));
                Assert.That(eventsBefore,Is.EqualTo(before));
                Assert.That(run.ObjectiveCompleted,Is.False);
                Assert.That(run.WasRandomizedRun,Is.False);
                Assert.That(run.ActiveConnections,Is.EquivalentTo(new[]{currentAvatar}));
                Assert.That(pointsBefore,Is.Zero);
                Assert.That(accountBefore,Is.Zero);
                CheckBasicOriginal(rod,originalIssue!,onGrid:false);
                Assert.That(SEntMan.System<LoneStarLoanerAuthoritySystem>().CanUse(currentAvatar,rod),Is.True);
                _=DomainAt(profile,x,y);
                var action=SComp<FishingRodComponent>(rod).ThrowLureActionEntity!.Value;
                Assert.That(SComp<ActionComponent>(action).AttachedEntity,Is.EqualTo(currentAvatar));
                startAction=SEntMan.GetNetEntity(action);
                target=SEntMan.GetNetCoordinates(new EntityCoordinates(domainGrid,new Vector2(x,y)));
                Mark($"{domain} attempt {count} start: clientRealTime={clientRealStart}");
            });
            // Actual native action transport from connected client; no direct event or fake lore/catch.
            await client.WaitPost(()=>ClientEntities().EntityNetManager.SendSystemNetworkMessage(new RequestPerformActionEvent(startAction,target)));
            for(var i=0;i<20 && !lure.IsValid();i++)
            {
                await pump(1);
                await Server.WaitAssertion(()=>
                {
                    if(SComp<FishingRodComponent>(rod).FishingLure is not {} actual) return;
                    lure=actual;
                    Assert.That(SEntMan.HasComponent<ThrownItemComponent>(lure),Is.True);
                    var state=cycle.GetState(currentAvatar)!.Value;
                    Assert.That(state.Phase,Is.EqualTo(FloatPhase.Cast));
                    nonce=state.Nonce;
                    Assert.That(nonces.Add(nonce),Is.True);
                    Mark($"actual native Cast observed: rod={rod} lure={lure} nonce={nonce} original basic");
                });
            }
            Assert.That(lure.IsValid(),Is.True,"Actual native cast action refused; no direct cast fallback.");
            var nibble=false;
            var retired=false;
            var settled=false;
            for(var i=0;i<Pair.SecondsToTicks(48) && !nibble && !retired;i+=3)
            {
                await pump(3);
                await Server.WaitAssertion(()=>
                {
                    var current=cycle.GetState(currentAvatar);
                    retired=current is null;
                    if(retired) return;
                    Assert.That(current!.Value.Nonce,Is.EqualTo(nonce));
                    Assert.That(SComp<FishingRodComponent>(rod).FishingLure,Is.EqualTo(lure));
                    if(!settled && current.Value.Phase==FloatPhase.Settled)
                    {
                        settled=true;
                        Mark($"actual native Settled observed: lure={lure} nonce={nonce}");
                    }
                    nibble=current.Value.Phase==FloatPhase.Nibble;
                });
            }
            if(!nibble)
            {
                if(!retired) await Recall();
                await NoObjectiveChange("pre-bite timeout/retirement");
                return;
            }
            await Server.WaitAssertion(()=>
            {
                Assert.That(settled,Is.True);
                Assert.That(zones.TryGetZone(lure,out var water),Is.True);
                Assert.That(Id(water.Owner),Is.EqualTo(profile));
                Assert.That(SEntMan.HasComponent<ThrownItemComponent>(lure),Is.False);
                CheckBasicOriginal(rod,originalIssue!,onGrid:false);
                Mark($"actual native basic Nibble observed: lure={lure} nonce={nonce}");
            });
            await pump(3);
            var pressed=false;
            for(var i=0;i<Pair.SecondsToTicks(5.55f) && !pressed && !retired;i++)
            {
                bool inside=false;
                await Server.WaitAssertion(()=>
                {
                    var current=cycle.GetState(currentAvatar);
                    retired=current is null;
                    if(retired) return;
                    Assert.That(current!.Value.Nonce,Is.EqualTo(nonce));
                    Assert.That(current.Value.Phase,Is.EqualTo(FloatPhase.Nibble));
                    var s=current.Value;
                    // Require a genuine window stable across a small ordinary input latency.
                    inside=Inside(SGameTiming.CurTime,s) &&
                        Inside(SGameTiming.CurTime+TimeSpan.FromSeconds(.10),s);
                });
                if(inside)
                {
                    await client.WaitAssertion(()=>
                    {
                        var view=ClientEntities().System<FloatCycleClientSystem>().CurrentView;
                        Assert.That(view?.Nonce,Is.EqualTo(nonce));
                        Assert.That(view?.Phase,Is.EqualTo(FloatPhase.Nibble));
                    });
                    await SendZ();
                    pressed=true;
                }
                else if(!retired) await pump(1);
            }
            var accepted=false;
            await Server.WaitAssertion(()=>
            {
                var current=cycle.GetState(currentAvatar);
                accepted=current is {} s && s.Nonce==nonce && (s.Phase is FloatPhase.Strike or FloatPhase.Fight);
                retired=current is null;
            });
            if(!accepted)
            {
                if(!retired) await Recall();
                await NoObjectiveChange("actual missed Z or expired moving sector");
                return;
            }
            await pump(3);
            await client.WaitAssertion(()=>Assert.That(ClientEntities().System<FloatCycleClientSystem>().StrikeAcceptedAt,Is.Not.Null));
            await Server.WaitAssertion(()=>Mark($"actual physical Z accepted and client received strike cue, nonce={nonce}"));
            var ready=false;
            var pulls=0;
            var releases=0;
            var hadProgress=false;
            for(var i=0;i<180 && !ready && !retired;i++)
            {
                bool pull=false;
                float remaining=0,distance=0;
                await Server.WaitAssertion(()=>
                {
                    var current=cycle.GetState(currentAvatar);
                    retired=current is null;
                    if(retired) return;
                    var s=current!.Value;
                    Assert.That(s.Nonce,Is.EqualTo(nonce));
                    ready=s.Phase==FloatPhase.Ready;
                    if(ready) return;
                    Assert.That(s.Phase,Is.EqualTo(FloatPhase.Strike).Or.EqualTo(FloatPhase.Fight));
                    pull=s.Tension<.65f;
                    remaining=s.ReelRemaining;
                    distance=Vector2.Distance(transform.GetWorldPosition(currentAvatar),transform.GetWorldPosition(lure));
                });
                if(retired || ready) break;
                await client.WaitAssertion(()=>
                {
                    var view=ClientEntities().System<FloatCycleClientSystem>().CurrentView;
                    Assert.That(view?.Nonce,Is.EqualTo(nonce));
                    var uiManager=client.ResolveDependency<IUserInterfaceManager>();
                    Assert.That(uiManager.KeyboardFocused,Is.Null);
                    Assert.That(uiManager.ControlFocused,Is.Null);
                });
                if(pull) pulls++; else releases++;
                // Physical Ctrl+PageUp/Down; normal client 250ms limiter and native server lease.
                // Never reset RealTime/limiter or send a direct FloatCycleInputEvent fallback.
                await NativeDirection(pull);
                await Server.WaitAssertion(()=>
                {
                    var current=cycle.GetState(currentAvatar);
                    // Passive junk pulls the actual lure without changing abstract ReelRemaining.
                    if(!hadProgress && current is {} after && after.Nonce==nonce &&
                        (after.ReelRemaining<remaining-.001f ||
                         Vector2.Distance(transform.GetWorldPosition(currentAvatar),transform.GetWorldPosition(lure))<distance-.001f))
                    {
                        hadProgress=true;
                        Mark($"actual physical Ctrl+PgUp/Dn progress observed, nonce={nonce}, beforeRemaining={remaining:F4}, afterRemaining={after.ReelRemaining:F4}, pulls={pulls}, releases={releases}");
                    }
                });
            }
            if(!ready)
            {
                if(!retired) await Recall();
                await NoObjectiveChange($"fight timeout/escape; pulls={pulls} releases={releases} actualReelProgress={hadProgress}");
                return;
            }
            Assert.That(pulls,Is.Positive);
            Assert.That(hadProgress,Is.True,"Physical client controls did not move the actual reel; no transport fallback.");
            await pump(3);
            await client.WaitAssertion(()=>Assert.That(ClientEntities().System<FloatCycleClientSystem>().CurrentView?.Phase,Is.EqualTo(FloatPhase.Ready)));
            await Server.WaitAssertion(()=>Mark($"actual client Ready observed before physical Z retrieval, nonce={nonce}, pulls={pulls}, releases={releases}"));
            await SendZ();
            TimeSpan clientRealEnd=default;
            await client.WaitAssertion(()=>clientRealEnd=ClientTiming().RealTime);
            await Server.WaitAssertion(()=>
            {
                Assert.That(cycle.GetState(currentAvatar),Is.Null);
                Assert.That(SComp<FishingRodComponent>(rod).FishingLure,Is.Null);
                Assert.That(SEntMan.Deleted(lure),Is.True);
                var newEvents=published.Observed.Skip(eventsBefore).ToArray();
                var delta=run.ObjectivePoints-before;
                if(delta==0)
                {
                    Assert.That(newEvents,Is.Empty); // legitimate non-fish or failed award
                    Assert.That(run.Points,Is.EqualTo(pointsBefore));
                    Assert.That(AccountPoints(),Is.EqualTo(accountBefore));
                    Mark($"{domain} attempt {count}: genuine non-fish/no objective");
                    return;
                }
                Assert.That(delta,Is.EqualTo(1));
                Assert.That(newEvents,Has.Length.EqualTo(1));
                var (witness,match)=newEvents.Single();
                Assert.That(match,Is.True);
                Assert.That(receiptIds.Add(witness.ReceiptId) && witness.ReceiptId!=Guid.Empty,Is.True);
                Assert.That(fishIds.Add(witness.Fish),Is.True);
                Assert.That(witness.Actor,Is.EqualTo(currentAvatar));
                Assert.That(witness.Rod,Is.EqualTo(rod));
                Assert.That(witness.Lure,Is.EqualTo(lure));
                Assert.That(witness.Nonce,Is.EqualTo(nonce));
                Assert.That(witness.User,Is.EqualTo(owner.UserId));
                Assert.That(witness.Mind,Is.EqualTo(mind));
                Assert.That(witness.Server,Is.EqualTo(server));
                Assert.That(witness.MapUid,Is.EqualTo(domainMap));
                Assert.That(witness.Grid,Is.EqualTo(domainGrid));
                Assert.That(witness.Map,Is.EqualTo(transform.GetMapCoordinates(currentAvatar).MapId));
                Assert.That(witness.Profile,Is.EqualTo(profile));
                Assert.That(witness.Domain,Is.EqualTo(domain));
                Assert.That(SEntMan.HasComponent<FishComponent>(witness.Fish),Is.True);
                Assert.That(SEntMan.HasComponent<ItemComponent>(witness.Fish),Is.True);
                Assert.That(SEntMan.HasComponent<BitrunningFishObjectiveCreditedComponent>(witness.Fish),Is.True);
                Assert.That(cycle.TryGetVerifiedCatch(witness.Fish,out var actual) && actual==witness,Is.True);
                if(before<4)
                {
                    Assert.That(run.Points,Is.EqualTo(pointsBefore));
                    Assert.That(AccountPoints(),Is.EqualTo(accountBefore));
                    Assert.That(run.ObjectiveCompleted,Is.False);
                }
                else
                {
                    // Same actual ordinary payout arithmetic as the original full-chain V3.
                    var multiplier=1f+run.QualityBonus+(SComp<AvatarConnectionComponent>(currentAvatar).NoHit ? .4f : 0f);
                    Assert.That(run.ObjectiveCompleted,Is.True);
                    Assert.That(run.Points-pointsBefore,Is.EqualTo((int)MathF.Round(multiplier)));
                    Assert.That(AccountPoints()-accountBefore,Is.EqualTo((uint)MathF.Round(60*multiplier)));
                }
                Mark($"{domain} physical fish={witness.Fish}, receipt={witness.ReceiptId}, nonce={nonce}, noHitBefore={noHit}, pulls={pulls}, releases={releases}, clientRealElapsed={clientRealEnd-clientRealStart}");
            });
            await ClearOtherHeld();

            bool Inside(TimeSpan now,FloatCycleSnapshot snap)
            {
                var marker=FloatStrikeTiming.Sample(now,snap.NibbleStartedAt,snap.NibbleEndsAt);
                var sector=FloatStrikeTiming.SampleZone(now,snap.NibbleStartedAt,snap.StrikeZoneMin,snap.StrikeZoneMax);
                return FloatStrikeTiming.IsInside(marker.Position,sector.Min,sector.Max);
            }

            async Task Recall()
            {
                NetEntity action=default;
                await Server.WaitAssertion(()=>
                {
                    var a=SComp<FishingRodComponent>(rod).PullLureActionEntity!.Value;
                    Assert.That(SComp<ActionComponent>(a).AttachedEntity,Is.EqualTo(currentAvatar));
                    action=SEntMan.GetNetEntity(a);
                });
                await client.WaitPost(()=>ClientEntities().EntityNetManager.SendSystemNetworkMessage(new RequestPerformActionEvent(action)));
                await pump(10);
            }

            async Task NoObjectiveChange(string reason)
            {
                TimeSpan failedRealEnd=default;
                await client.WaitAssertion(()=>failedRealEnd=ClientTiming().RealTime);
                await Server.WaitAssertion(()=>
                {
                    Assert.That(cycle.GetState(currentAvatar),Is.Null);
                    Assert.That(SComp<FishingRodComponent>(rod).FishingLure,Is.Null);
                    Assert.That(published.Observed.Count,Is.EqualTo(eventsBefore));
                    Assert.That(run.ObjectivePoints,Is.EqualTo(before));
                    Assert.That(run.Points,Is.EqualTo(pointsBefore));
                    Assert.That(AccountPoints(),Is.EqualTo(accountBefore));
                    Mark($"{domain} attempt {count}: {reason}, clientRealElapsed={failedRealEnd-clientRealStart}");
                });
                await ClearOtherHeld();
            }
        }

        void CheckMoOriginal(EntityUid uid,bool onGrid)
        {
            Assert.That(moOriginals,Does.Contain(uid));
            Assert.That(SEntMan.Deleted(uid),Is.False);
            Assert.That(SEntMan.IsQueuedForDeletion(uid),Is.False);
            Assert.That(Id(uid),Is.EqualTo(MudwaterLoanerRuntimeComponent.Prototype));
            var issue=SComp<MudwaterLoanerRuntimeComponent>(uid);
            Assert.That(issue,Is.SameAs(moIssues[uid]));
            Assert.That(issue.Server,Is.EqualTo(server));
            Assert.That(issue.Map,Is.EqualTo(moMap));
            Assert.That(issue.Grid,Is.EqualTo(moGrid));
            Assert.That(SEntMan.HasComponent<FishingBaitSlotComponent>(uid),Is.False);
            Assert.That(moBaitSlots.TryReadSlotState(uid,out var slot),Is.True);
            var initial=moOriginalSlots[uid];
            Assert.That(slot.Rig,Is.EqualTo(uid));Assert.That(slot.OptIn,Is.SameAs(initial.OptIn));
            Assert.That(slot.Origin,Is.SameAs(initial.Origin));Assert.That(slot.RodIdentity,Is.SameAs(initial.RodIdentity));
            Assert.That(slot.BaitSlot,Is.SameAs(initial.BaitSlot));
            if(uid!=rod)Assert.That(slot,Is.EqualTo(initial));
            Assert.That(SComp<FishingRodComponent>(uid).ExternalCycle,Is.True);
            Assert.That((SComp<MetaDataComponent>(uid).Flags & MetaDataFlags.ExtraTransformEvents)!=0,Is.True);
            var tx=SComp<TransformComponent>(uid);
            Assert.That(tx.MapUid,Is.EqualTo(moMap));
            Assert.That(tx.GridUid,Is.EqualTo(moGrid));
            if(onGrid) Assert.That(tx.ParentUid,Is.EqualTo(moGrid));
        }

        void CheckMoTexasHistory()
        {
            // Never re-arm old actor or reconstruct/re-publish prior catches.
            // The read-only snapshot may be compared after deletion, but it is not an entitlement.
            Assert.That(texasOriginalMap,Is.Not.EqualTo(moMap).And.Not.EqualTo(map));
            Assert.That(texasOriginalGrid,Is.Not.EqualTo(moGrid).And.Not.EqualTo(grid));
            Assert.That(texasWitnessHistory,Has.Length.EqualTo(5));
            Assert.That(fishIds,Has.Count.EqualTo(5));
            Assert.That(receiptIds,Has.Count.EqualTo(5));
            Assert.That(texasWitnessHistory.Select(x=>x.Witness.Fish),Is.EquivalentTo(fishIds));
            Assert.That(texasWitnessHistory.Select(x=>x.Witness.ReceiptId),Is.EquivalentTo(receiptIds));
            Assert.That(texasWitnessHistory.Select(x=>x.Witness.Nonce).Distinct().Count(),Is.EqualTo(5));
            Assert.That(texasWitnessHistory.All(x=>x.QueryMatches &&
                x.Witness.Actor==texasOriginalAvatar && x.Witness.Rod==texasOriginalRod &&
                x.Witness.MapUid==texasOriginalMap && x.Witness.Grid==texasOriginalGrid &&
                x.Witness.Server==server && x.Witness.User==owner.UserId && x.Witness.Mind==mind &&
                x.Witness.Domain==Domain && x.Witness.Profile==Profile && nonces.Contains(x.Witness.Nonce)),Is.True);
            Assert.That(moFishIds.Overlaps(fishIds),Is.False);
            Assert.That(moReceiptIds.Overlaps(receiptIds),Is.False);
            Assert.That(moNonces.Overlaps(nonces),Is.False);
        }

        // The preexisting DomainMaps helper actually returns all runtime markers.
        // Leave that exact old set oracle intact for the proven earned route. The
        // actual producer marks both the map at ColdBoot and the deployed avatar.
        HashSet<EntityUid> TypedRuntimeMaps()
        {
            HashSet<EntityUid> result=[];
            var query=SEntMan.AllEntityQueryEnumerator<BitrunningDomainRuntimeComponent,MapComponent>();
            while(query.MoveNext(out var uid,out _,out _)) result.Add(uid);
            return result;
        }

        void CheckMoRuntimeOwners(bool avatarConnected)
        {
            // No marker exclusion or count-only acceptance: prove the full runtime
            // population AND the actual typed map population on each MO stage.
            Assert.That(TypedRuntimeMaps(),Is.EquivalentTo(ExpectedRuntimeMaps(moMap)));
            Assert.That(DomainMaps(),Is.EquivalentTo(ExpectedRuntimeMaps(moMap,moAvatar)));
            Assert.That(moAvatar.IsValid(),Is.True);
            Assert.That(moAvatar,Is.EqualTo(currentAvatar));
            Assert.That(moAvatar,Is.Not.EqualTo(moMap).And.Not.EqualTo(body).And.Not.EqualTo(texasOriginalAvatar));
            Assert.That(SEntMan.HasComponent<MapComponent>(moMap),Is.True);
            Assert.That(SEntMan.HasComponent<MapComponent>(moAvatar),Is.False);
            Assert.That(SEntMan.HasComponent<BitrunningDomainRuntimeComponent>(moMap),Is.True);
            Assert.That(SEntMan.HasComponent<BitrunningDomainRuntimeComponent>(moAvatar),Is.True);
            Assert.That(SEntMan.Deleted(moAvatar),Is.False);
            Assert.That(SEntMan.IsQueuedForDeletion(moAvatar),Is.False);
            Assert.That(mobState.IsAlive(moAvatar),Is.True);
            Assert.That(SComp<TransformComponent>(moAvatar).MapUid,Is.EqualTo(moMap));
            Assert.That(SComp<TransformComponent>(moAvatar).GridUid,Is.EqualTo(moGrid));
            Assert.That(SComp<TransformComponent>(moGrid).MapUid,Is.EqualTo(moMap));
            var connection=SComp<AvatarConnectionComponent>(moAvatar);
            Assert.That(connection.OriginalBody,Is.EqualTo(body));
            Assert.That(connection.RunnerMind,Is.EqualTo(mind));
            Assert.That(connection.Server,Is.EqualTo(server));
            Assert.That(connection.DeleteOnDisconnect,Is.False);
            Assert.That(connection.Disconnecting,Is.False);
            var linkedPod=SComp<NetpodComponent>(pod);
            Assert.That(linkedPod.Avatar,Is.EqualTo(moAvatar));
            Assert.That(linkedPod.LinkedServer,Is.EqualTo(server));
            Assert.That(linkedPod.DeployedAvatar,Is.True);
            // The authored peaceful domain does not opt into DeleteAvatarOnDisconnect.
            // Healthy voluntary return detaches, but keeps this exact shell in the
            // run for genuine reconnection. Stop must delete it with the map.
            if(avatarConnected)
            {
                ActiveOwner();
                Assert.That(connection.Netpod,Is.EqualTo(pod));
                Assert.That(SComp<ActorComponent>(moAvatar).PlayerSession,Is.SameAs(owner));
                Assert.That(linkedPod.Occupant,Is.EqualTo(body));
            }
            else
            {
                StationOwner();
                Assert.That(connection.Netpod,Is.Null);
                Assert.That(SEntMan.HasComponent<ActorComponent>(moAvatar),Is.False);
                Assert.That(linkedPod.Occupant,Is.Null);
                Assert.That(containers.GetContainer(pod,"netpod-body").ContainedEntities,Is.Empty);
                Assert.That(hands.EnumerateHeld(moAvatar),Is.Empty);
            }
        }

        void CheckMoIncomplete(int expected,bool rodOnGrid,bool avatarConnected=true)
        {
            Assert.That(expected,Is.InRange(0,4));
            CheckMoProgress(expected,rodOnGrid,avatarConnected,delivered:false);
        }

        // Reload, cast and misses still work on the same original rod after completion.
        void CheckMoPendingDelivery(int expected,bool rodOnGrid)
        {
            if(expected==5) CheckMoCompleted(rodOnGrid,delivered:false);
            else CheckMoIncomplete(expected,rodOnGrid);
        }

        void CheckMoCompleted(bool rodOnGrid,bool delivered,bool avatarConnected=true)
            => CheckMoProgress(5,rodOnGrid,avatarConnected,delivered);

        void CheckMoProgress(int expected,bool rodOnGrid,bool avatarConnected,bool delivered)
        {
            Assert.That(expected,Is.InRange(0,5));
            Assert.That(SGameTiming.TimeScale,Is.EqualTo(1f));
            Assert.That(run.State,Is.EqualTo(BitrunningServerState.Running));
            Assert.That(run.CurrentDomain,Is.EqualTo(MudwaterLoanerRuntimeComponent.Domain));
            Assert.That(run.DomainStartTime,Is.EqualTo(moStartedAt));
            Assert.That(run.DomainMapUid,Is.EqualTo(moMap));
            Assert.That(run.DomainGridUid,Is.EqualTo(moGrid));
            CheckMoRuntimeOwners(avatarConnected);
            Assert.That(run.ObjectiveType,Is.EqualTo(BitrunningObjectiveType.CatchFish));
            Assert.That(run.ObjectiveGoal,Is.EqualTo(5));
            Assert.That(run.ObjectivePoints,Is.EqualTo(expected));
            Assert.That(run.ObjectiveCompleted,Is.EqualTo(expected==5));
            Assert.That(run.CompletionLootDelivered,Is.EqualTo(delivered));
            Assert.That(run.WasRandomizedRun,Is.False);
            if(expected<5)
            {
                Assert.That(delivered,Is.False);
                Assert.That(run.Points,Is.Zero);
                Assert.That(AccountPoints(),Is.EqualTo(texasAccount));
                Assert.That(MoEntities("BitrunningObjectiveCacheStructure"),Is.Empty);
                Assert.That(moCache.IsValid(),Is.False);
                Assert.That(moDeliveryProbe.Observed,Is.Empty);
            }
            else
            {
                Assert.That(moEarnedPoints,Is.Positive);
                Assert.That(moEarnedAccount,Is.GreaterThan(texasAccount));
                Assert.That(run.Points,Is.EqualTo(moEarnedPoints));
                Assert.That(AccountPoints(),Is.EqualTo(moEarnedAccount));
                Assert.That(moCache.IsValid(),Is.True);
                CheckMoSensors();
                if(delivered)
                {
                    Assert.That(SEntMan.Deleted(moCache),Is.True);
                    Assert.That(MoEntities("BitrunningObjectiveCacheStructure"),Is.Empty);
                    CheckMoDeliveryContact();
                }
                else
                {
                    Assert.That(SEntMan.Deleted(moCache),Is.False);
                    Assert.That(SEntMan.IsQueuedForDeletion(moCache),Is.False);
                    Assert.That(MoEntities("BitrunningObjectiveCacheStructure"),Is.EquivalentTo(new[]{moCache}));
                    Assert.That(SEntMan.HasComponent<BitrunningObjectiveCargoComponent>(moCache),Is.True);
                    Assert.That(SEntMan.HasComponent<BitrunningDeliveredObjectiveCargoComponent>(moCache),Is.False);
                    Assert.That(SEntMan.HasComponent<EntityStorageComponent>(moCache),Is.False);
                    Assert.That(SEntMan.HasComponent<StorageComponent>(moCache),Is.False);
                    Assert.That(moDeliveryProbe.Observed,Is.Empty);
                }
            }
            Assert.That(MoEntities(MudwaterLoanerRuntimeComponent.Prototype),Is.EquivalentTo(moOriginals));
            Assert.That(MoEntities(LoneStarLoanerRuntimeComponent.Prototype),Is.Empty);
            Assert.That(MoEntities(LoneStarLoanerRuntimeComponent.FittedPrototype),Is.Empty);
            CheckMoOriginal(rod,onGrid:rodOnGrid);
            CheckMoOriginal(moUntouchedRod,onGrid:true);
            Assert.That(SComp<TransformComponent>(moUntouchedRod).Coordinates,Is.EqualTo(new EntityCoordinates(moGrid,new Vector2(3.6f,25.55f))));
            Assert.That(SComp<FishingRodComponent>(rod).FishingLure,Is.Null);
            Assert.That(SComp<FishingRodComponent>(moUntouchedRod).FishingLure,Is.Null);
            var extraCount=moAdditionalCatch.HasValue?1:0;
            var expectedFish=moAdditionalCatch is {} extra?moFishIds.Append(extra.Fish):moFishIds.AsEnumerable();
            Assert.That(FishOnMap(moMap),Is.EquivalentTo(expectedFish));
            Assert.That(FishOnMap(map),Is.Empty);
            Assert.That(moFishIds,Has.Count.EqualTo(expected));
            Assert.That(moReceiptIds,Has.Count.EqualTo(expected));
            Assert.That(published.Observed,Has.Count.EqualTo(expected+extraCount));
            Assert.That(published.Observed.Take(expected).Select(x=>x.Witness.Fish),Is.EquivalentTo(moFishIds));
            Assert.That(published.Observed.Take(expected).Select(x=>x.Witness.ReceiptId),Is.EquivalentTo(moReceiptIds));
            Assert.That(published.Observed.Select(x=>x.Witness.Nonce).Distinct().Count(),Is.EqualTo(expected+extraCount));
            if(moAdditionalCatch is {} afterFive)
            {
                Assert.That(first && expected==5,Is.True);
                Assert.That(published.Observed.Last().Witness,Is.EqualTo(afterFive));
                Assert.That(moFishIds,Does.Not.Contain(afterFive.Fish));
                Assert.That(moReceiptIds,Does.Not.Contain(afterFive.ReceiptId));
                Assert.That(fishIds,Does.Not.Contain(afterFive.Fish));
                Assert.That(receiptIds,Does.Not.Contain(afterFive.ReceiptId));
            }
            foreach(var (witness,match) in published.Observed)
            {
                Assert.That(match,Is.True);
                Assert.That(witness.Actor,Is.EqualTo(moAvatar));
                Assert.That(witness.Rod,Is.EqualTo(rod));
                Assert.That(witness.Server,Is.EqualTo(server));
                Assert.That(witness.MapUid,Is.EqualTo(moMap));
                Assert.That(witness.Grid,Is.EqualTo(moGrid));
                Assert.That(witness.User,Is.EqualTo(owner.UserId));
                Assert.That(witness.Mind,Is.EqualTo(mind));
                Assert.That(witness.Domain,Is.EqualTo(MudwaterLoanerRuntimeComponent.Domain));
                Assert.That(witness.Profile,Is.EqualTo("ArcaneMudwaterSummerBendFishingWater"));
                Assert.That(moNonces,Does.Contain(witness.Nonce));
                Assert.That(witness.Prototype.Id,Is.EqualTo(Id(witness.Fish)));
                Assert.That(witness.Prototype.Id,Is.AnyOf("ArcaneFishLargemouthBass","ArcaneFishWhiteCrappie","ArcaneFishGrassPickerel"));
                Assert.That(SEntMan.HasComponent<FishComponent>(witness.Fish),Is.True);
                Assert.That(SEntMan.HasComponent<ItemComponent>(witness.Fish),Is.True);
                Assert.That(SEntMan.HasComponent<BitrunningFishObjectiveCreditedComponent>(witness.Fish),Is.EqualTo(moFishIds.Contains(witness.Fish)));
                Assert.That(cycle.TryGetVerifiedCatch(witness.Fish,out var actual) && actual==witness,Is.True);
                Assert.That(SComp<TransformComponent>(witness.Fish).MapUid,Is.EqualTo(moMap));
                Assert.That(SComp<TransformComponent>(witness.Fish).GridUid,Is.EqualTo(moGrid));
            }
            CheckMoTexasHistory();
            if(delivered) CheckMoStationRewards(); else CheckStationReward();
            CheckStationRunReceipt(expected,delivered,avatarConnected);
            CheckMoBaitStock(requireClosed:true);
            Assert.That(CheckHubPower(),Is.GreaterThan(0f));
        }

        void CheckStationRunReceipt(int expected,bool delivered,bool avatarConnected)
        {
            Assert.That(lifecycle.TryGetStationRunReceipts(station,out var history),Is.True);
            if(avatarConnected)
            {
                Assert.That(history,Is.EquivalentTo(PriorOrdinaryHistory()));
                CheckEligibilityForOwnReceipt();
                Assert.That(lifecycle.TryGetRunReceiptProgress(server,out var pending),Is.True);
                Assert.That(pending.RunId,Is.EqualTo(moReceiptRunId));
                Assert.That(pending.Denial,Is.EqualTo(FishingRunReceiptDenial.None));
                Assert.That(pending.Catches,Is.EqualTo(expected));
                Assert.That(pending.Cargo,Is.EqualTo(expected==5?(EntityUid?)moCache:null));
                Assert.That(pending.Reward,Is.EqualTo(delivered?(EntityUid?)moReward:null));
                return;
            }

            Assert.That(expected,Is.EqualTo(5));
            Assert.That(delivered,Is.True);
            Assert.That(history,Has.Length.EqualTo(first?1:2));
            Assert.That(lifecycle.TryGetRunReceiptProgress(server,out _),Is.False);
            var receipt=history.Single(r=>r.RunId==moReceiptRunId);
            Assert.That(history,Is.EquivalentTo(PriorOrdinaryHistory().Append(receipt)));
            Assert.That(receipt.RunId,Is.EqualTo(moReceiptRunId));
            Assert.That(receipt.Station,Is.EqualTo(station));
            Assert.That(receipt.Round,Is.EqualTo(ticker.RoundId));
            Assert.That(receipt.Server,Is.EqualTo(server));
            Assert.That(receipt.DomainMap,Is.EqualTo(moMap));
            Assert.That(receipt.DomainGrid,Is.EqualTo(moGrid));
            Assert.That(receipt.Started,Is.EqualTo(moStartedAt));
            Assert.That(receipt.User,Is.EqualTo(owner.UserId));
            Assert.That(receipt.Avatar,Is.EqualTo(moAvatar));
            Assert.That(receipt.Body,Is.EqualTo(body));
            Assert.That(receipt.Card,Is.EqualTo(card));
            Assert.That(receipt.Mind,Is.EqualTo(mind));
            Assert.That(receipt.Pod,Is.EqualTo(pod));
            Assert.That(receipt.Catches,Is.EqualTo(published.Observed.Take(5).Select(x=>x.Witness).ToArray()));
            Assert.That(receipt.Catches,Has.Length.EqualTo(5));
            if(moAdditionalCatch is {} extra) Assert.That(receipt.Catches,Does.Not.Contain(extra));
            Assert.That(receipt.Cargo,Is.EqualTo(moCache));
            Assert.That(receipt.Sensor,Is.EqualTo(moSensor));
            Assert.That(receipt.Byteforge,Is.EqualTo(byteforge));
            Assert.That(receipt.Reward,Is.EqualTo(moReward));
            Assert.That(receipt.PulseBefore,Is.EqualTo(pulseBefore+1));
            Assert.That(receipt.PulseAfter,Is.EqualTo(pulseBefore+2));
            Assert.That(receipt.RewardContents,Is.EquivalentTo(moRewardContents));
            Assert.That(receipt.TokenAt,Is.GreaterThan(moStartedAt));
            Assert.That(receipt.DeliveredAt,Is.GreaterThan(receipt.TokenAt));
            Assert.That(receipt.MappedExitStartedAt,Is.GreaterThan(receipt.DeliveredAt));
            Assert.That(receipt.ReturnedAt,Is.GreaterThan(receipt.MappedExitStartedAt));
            Assert.That(receipt.Exit,Is.EqualTo(DomainAt("BitrunningExitMarker",3.5f,18.5f)));
            Assert.That(receipt.ReturnedAt,Is.GreaterThan(moStartedAt).And.LessThanOrEqualTo(SGameTiming.CurTime));
            if(acceptedReceipt is {} prior)
                Assert.That(receipt,Is.EqualTo(prior));
            else
            {
                acceptedReceipt=receipt;
                if(first)stages.FirstReceipt=receipt;else stages.SecondReceipt=receipt;
                Mark($"actual immutable station receipt only after native mapped return: run={receipt.RunId}, station={receipt.Station}, five exact physical receipt GUIDs={string.Join(",",receipt.Catches.Select(x=>x.ReceiptId))}, cargo={receipt.Cargo}, sensor={receipt.Sensor}, original body={receipt.Body} card={receipt.Card}, no fragment or grant");
            }
            CheckEligibilityForOwnReceipt();
        }

        FishingStationRunReceipt[] PriorOrdinaryHistory()=>first?[]:[stages.FirstReceipt!.Value];

        void CheckEligibilityForOwnReceipt()
        {
            Assert.That(lifecycle.TryGetFirstEligibleReceipts(station,out var eligible),Is.True);
            if(first)
                Assert.That(eligible,Is.EqualTo(acceptedReceipt is {} own?new[]{own}:Array.Empty<FishingStationRunReceipt>()));
            else
                Assert.That(eligible,Is.EqualTo(new[]{stages.FirstReceipt!.Value}));
            Assert.That(lifecycle.TryGetFirstEligibility(station,out var current),Is.True);
            if(first)
            {
                Assert.That(current.RunId,Is.EqualTo(moReceiptRunId));
                Assert.That(current.Server,Is.EqualTo(server));
                Assert.That(current.Phase,Is.EqualTo(FishingFirstEligibilityPhase.Reserved).Or.EqualTo(FishingFirstEligibilityPhase.CoolingDown));
            }
            else
            {
                Assert.That(stages.FirstReady,Is.True);
                Assert.That(current.Phase,Is.EqualTo(FishingFirstEligibilityPhase.Available));
                Assert.That(current.RunId,Is.Null);
                Assert.That(current.LastNativeReadyAt,Is.Not.Null);
                Assert.That(SGameTiming.CurTime,Is.GreaterThanOrEqualTo(current.NextEligibleAt));
            }
        }

        void CheckMoSensors()
        {
            Assert.That(moSensor.IsValid() && moOtherSensor.IsValid(),Is.True);
            Assert.That(moSensor,Is.Not.EqualTo(moOtherSensor));
            Assert.That(MoEntities("BitrunningObjectiveCacheDeliveryPointMarker"),Is.EquivalentTo(new[]{moSensor,moOtherSensor}));
            Assert.That(DomainAt("BitrunningObjectiveCacheDeliveryPointMarker",4.5f,23.5f),Is.EqualTo(moSensor));
            Assert.That(DomainAt("BitrunningObjectiveCacheDeliveryPointMarker",5.5f,23.5f),Is.EqualTo(moOtherSensor));
            Assert.That(SEntMan.HasComponent<BitrunningObjectiveDeliveryPointComponent>(moSensor),Is.True);
            Assert.That(SEntMan.HasComponent<BitrunningObjectiveDeliveryPointComponent>(moOtherSensor),Is.True);
        }

        void CheckMoDeliveryContact()
        {
            Assert.That(moDeliveryProbe.Observed,Is.EquivalentTo(new[]{(moCache,moSensor,"fix1","sensor")}));
            Assert.That(moDeliveryProbe.Observed.Any(x=>x.Sensor==moOtherSensor),Is.False);
        }

        void CheckMoCacheStand()
        {
            ActiveOwner();
            CheckMoRuntimeOwners(avatarConnected:true);
            CheckMoSensors();
            var pose=SComp<TransformComponent>(moAvatar).Coordinates;
            Assert.That(pose.EntityId,Is.EqualTo(moGrid));
            CheckAt(pose.Position,4,22);
            Assert.That(((int)MathF.Floor(pose.Position.X),(int)MathF.Floor(pose.Position.Y)),Is.EqualTo((4,22)));
            Assert.That(SComp<PhysicsComponent>(moAvatar).LinearVelocity.Length(),Is.LessThan(.05f));
            Assert.That(hands.TryGetActiveItem(moAvatar,out var held) && held==rod,Is.True);
            CheckHubPower();
        }

        void CheckMoCachePull(string joint)
        {
            CheckMoCacheStand();
            Assert.That(SComp<PullerComponent>(moAvatar).Pulling,Is.EqualTo(moCache));
            Assert.That(SComp<PullableComponent>(moCache).Puller,Is.EqualTo(moAvatar));
            Assert.That(SComp<PullableComponent>(moCache).PullJointId,Is.EqualTo(joint));
            Assert.That(SComp<TransformComponent>(moCache).MapUid,Is.EqualTo(moMap));
            Assert.That(SComp<TransformComponent>(moCache).GridUid,Is.EqualTo(moGrid));
        }

        void CheckMoStationRewards()
        {
            Assert.That(reward.IsValid() && moReward.IsValid(),Is.True);
            Assert.That(moReward,Is.Not.EqualTo(reward));
            Assert.That(SComp<ByteforgeComponent>(byteforge).VisualPulseSerial,Is.EqualTo(pulseBefore+2));
            Assert.That(SEntMan.Deleted(reward) || SEntMan.Deleted(moReward),Is.False);
            Assert.That(StationRewardCrates(),Is.EquivalentTo(stationCrates.Append(reward).Append(moReward)));
            Assert.That(rewardContents,Is.Not.Empty);
            Assert.That(moRewardContents,Is.Not.Empty);
            Assert.That(moRewardContents.Overlaps(rewardContents),Is.False);
            Assert.That(rewardContents.Concat(moRewardContents).Any(SEntMan.Deleted),Is.False);
            foreach(var crate in new[]{reward,moReward})
            {
                Assert.That(SComp<TransformComponent>(crate).MapUid,Is.EqualTo(map));
                Assert.That(SComp<TransformComponent>(crate).GridUid,Is.EqualTo(grid));
            }
            Assert.That(SComp<EntityStorageComponent>(reward).Contents.ContainedEntities,Is.EquivalentTo(rewardContents));
            Assert.That(SComp<EntityStorageComponent>(moReward).Contents.ContainedEntities,Is.EquivalentTo(moRewardContents));
        }

        void CheckMoBaitStock(bool requireClosed)
        {
            Assert.That(moBaitIssuer,Is.SameAs(SComp<MudwaterBaitIssuerComponent>(moBaitCrate)));
            Assert.That(moBaitIssuer.Attempted&&moBaitIssuer.Bound,Is.True);
            Assert.That(moBaitIssuer.Crate,Is.EqualTo(moBaitCrate));Assert.That(moBaitIssuer.Server,Is.EqualTo(server));
            Assert.That(moBaitIssuer.Map,Is.EqualTo(moMap));Assert.That(moBaitIssuer.Grid,Is.EqualTo(moGrid));
            Assert.That(moBaitIssuer.Generation,Is.EqualTo(moBaitIssueGeneration));
            Assert.That(moBaitIssuer.Originals,Is.EquivalentTo(moBaitOriginals.Keys));
            Assert.That(moBaitOriginals,Has.Count.EqualTo(24));
            Assert.That(moBaitStorage,Is.SameAs(SComp<EntityStorageComponent>(moBaitCrate)));
            Assert.That(moBaitStorage.Contents,Is.SameAs(containers.GetContainer(moBaitCrate,"entity_storage")));
            Assert.That(SComp<TransformComponent>(moBaitCrate).Coordinates,Is.EqualTo(new EntityCoordinates(moGrid,new Vector2(5.5f,25.5f))));
            Assert.That(moSpentBait.IsSubsetOf(moBaitOriginals.Keys),Is.True);
            CheckAllLiveStock();
            var live=moBaitOriginals.Keys.Except(moSpentBait).ToHashSet();
            Assert.That(moSpentBait.All(SEntMan.Deleted),Is.True);
            Assert.That(live.Any(SEntMan.Deleted),Is.False);
            // The global assertion above validates both paid runs, with no UID or map filter.
            if(!requireClosed)return;
            Assert.That(moBaitStorage.Open,Is.False);
            var mounted=new HashSet<EntityUid>();
            foreach(var issuedRod in moOriginalSlots.Keys)
            {
                Assert.That(moBaitSlots.TryReadSlotState(issuedRod,out var slot),Is.True);
                if(slot.Bait is {} portion)Assert.That(mounted.Add(portion),Is.True);
            }
            Assert.That(mounted.IsSubsetOf(live),Is.True);
            Assert.That(moBaitStorage.Contents.ContainedEntities,Is.EquivalentTo(live.Except(mounted)));
            foreach(var portion in mounted)
                Assert.That(containers.TryGetContainingContainer(portion,out var slot)&&moOriginalSlots.Values.Any(x=>ReferenceEquals(x.BaitSlot,slot)),Is.True);
        }

        void CheckAllLiveStock()
        {
            var active=new[]{stages.A,stages.B}.Where(x=>x.Stock!=null&&!x.Retired).Select(x=>x.Stock!).ToArray();
            var expected=new Dictionary<EntityUid,StockWitness>();
            foreach(var w in active)
            {
                Assert.That(w.Originals,Has.Count.EqualTo(24));Assert.That(w.Spent.IsSubsetOf(w.Originals.Keys),Is.True);
                Assert.That(w.Issuer,Is.SameAs(SComp<MudwaterBaitIssuerComponent>(w.Crate)));
                Assert.That(w.Issuer.Originals,Is.EquivalentTo(w.Originals.Keys));Assert.That(w.Spent.All(SEntMan.Deleted),Is.True);
                foreach(var uid in w.Originals.Keys.Except(w.Spent)) Assert.That(expected.TryAdd(uid,w),Is.True);
            }
            var current=new HashSet<EntityUid>();
            var q=SEntMan.AllEntityQueryEnumerator<MudwaterIssuedBaitRuntimeComponent,TransformComponent>();
            while(q.MoveNext(out var uid,out var issue,out var tx))
            {
                Assert.That(expected.TryGetValue(uid,out var w),Is.True);
                Assert.That(issue,Is.SameAs(w!.Originals[uid]));
                Assert.That(issue.Server,Is.EqualTo(w.Server));Assert.That(issue.Map,Is.EqualTo(w.Map));
                Assert.That(issue.Grid,Is.EqualTo(w.Grid));Assert.That(tx.MapUid,Is.EqualTo(w.Map));Assert.That(tx.GridUid,Is.EqualTo(w.Grid));
                Assert.That(issue.Issuer,Is.SameAs(w.Issuer));Assert.That(issue.Generation,Is.EqualTo(w.Generation));
                Assert.That((SComp<MetaDataComponent>(uid).Flags&MetaDataFlags.ExtraTransformEvents)!=0,Is.True);
                Assert.That(current.Add(uid),Is.True);
            }
            Assert.That(current,Is.EquivalentTo(expected.Keys));
        }

        void CheckMoUnspent(MudwaterBaitSlotState reserved)
        {
            Assert.That(reserved.Bait,Is.Not.Null);
            var portion=reserved.Bait!.Value;
            Assert.That(moBaitSlots.TryCaptureUsable(rod,out var actual),Is.True);
            Assert.That(actual,Is.EqualTo(reserved));
            Assert.That(moSpentBait.Contains(portion),Is.False);Assert.That(SEntMan.Deleted(portion),Is.False);
            Assert.That(reserved.BaitIdentity,Is.SameAs(moBaitOriginals[portion]));
            CheckMoBaitStock(requireClosed:true);
        }

        void CheckMoDebited(MudwaterBaitSlotState reserved)
        {
            var portion=reserved.Bait!.Value;
            Assert.That(moSpentBait.Contains(portion),Is.True);
            Assert.That(SEntMan.Deleted(portion),Is.True);
            Assert.That(moBaitSlots.TryReadSlotState(rod,out var after),Is.True);
            Assert.That(after,Is.EqualTo(reserved with {Bait=null,BaitIdentity=null,BaitGeneration=unchecked(reserved.BaitGeneration+1),BaitRevision=0}));
            CheckMoBaitStock(requireClosed:true);
        }

        async Task ProveEmptyMoNativeCastDenied()
        {
            NetEntity start=default;NetCoordinates target=default;MudwaterBaitSlotState empty=default;
            await Server.WaitAssertion(()=>
            {
                ActiveOwner();CheckMoIncomplete(0,rodOnGrid:false);
                Assert.That(moBaitSlots.TryReadSlotState(rod,out empty),Is.True);
                Assert.That(empty,Is.EqualTo(moOriginalSlots[rod]));
                Assert.That(moBaitSlots.TryCaptureUsable(rod,out _),Is.False);
                Assert.That(moSpentBait,Is.Empty);Assert.That(moBaitStorage.Contents.ContainedEntities,Has.Count.EqualTo(24));
                _=DomainAt("ArcaneMudwaterSummerBendFishingWater",16.5f,21.5f);
                var action=SComp<FishingRodComponent>(rod).ThrowLureActionEntity!.Value;
                Assert.That(SComp<ActionComponent>(action).AttachedEntity,Is.EqualTo(moAvatar));
                start=SEntMan.GetNetEntity(action);
                target=SEntMan.GetNetCoordinates(new EntityCoordinates(moGrid,new Vector2(16.5f,21.5f)));
            });
            await client.WaitPost(()=>ClientEntities().EntityNetManager.SendSystemNetworkMessage(new RequestPerformActionEvent(start,target)));
            for(var i=0;i<20;i++)
            {
                await pump(1);
                await Server.WaitAssertion(()=>
                {
                    Assert.That(cycle.GetState(moAvatar),Is.Null);
                    Assert.That(SComp<FishingRodComponent>(rod).FishingLure,Is.Null);
                    Assert.That(MoEntities("FishingLure"),Is.Empty);
                });
            }
            await sync(client);
            await Server.WaitAssertion(()=>
            {
                ActiveOwner();
                Assert.That(cycle.GetState(moAvatar),Is.Null);
                Assert.That(SComp<FishingRodComponent>(rod).FishingLure,Is.Null);
                Assert.That(SComp<FishingRodComponent>(rod).ThrowLureActionEntity,Is.Not.Null);
                Assert.That(moBaitSlots.TryReadSlotState(rod,out var actual),Is.True);Assert.That(actual,Is.EqualTo(empty));
                Assert.That(published.Observed,Is.Empty);Assert.That(run.Points,Is.Zero);Assert.That(AccountPoints(),Is.EqualTo(texasAccount));
                CheckMoIncomplete(0,rodOnGrid:false);CheckMoBaitStock(requireClosed:true);
                Mark("actual native empty original MO basic rod cast on original active water denied; no lure/cycle, objective, debit or free fallback; all24 originals intact");
            });
        }

        async Task EnsureMoBaitAtBank()
        {
            bool loaded=false;int currentCatches=0;
            await Server.WaitAssertion(()=>
            {
                ActiveOwner();currentCatches=moFishIds.Count;
                CheckMoPendingDelivery(currentCatches,rodOnGrid:false);
                Assert.That(cycle.GetState(moAvatar),Is.Null);
                Assert.That(SComp<FishingRodComponent>(rod).FishingLure,Is.Null);
                Assert.That(moBaitSlots.TryReadSlotState(rod,out var current),Is.True);
                loaded=current.Bait!=null;
                if(loaded)CheckMoUnspent(current);
            });
            if(loaded)return; // pre-bite recall/timeout genuinely kept same portion
            // Walk only the exact existing dry bank/cabin corridor and original
            // real doors. A reload is ordinary physical player movement, never
            // direct position change or a new/newly issued bait/rod.
            await WalkCells([(12,22),(12,23),(11,23),(10,23),(9,23)]);
            await Door(moNorthDoor,true);
            await WalkCells([(8,23),(7,23)]);
            await CloseMoNorthReturnDoor(currentCatches);
            await WalkCells([(7,24),(6,24),(5,24)]);
            await LoadNativeCabinPortion(currentCatches);
            await WalkCells([(6,24),(7,24),(7,23)]);
            await Door(moNorthDoor,true);
            await WalkCells([(8,23),(9,23)]);
            await Door(moNorthDoor,false);
            await WalkCells([(10,23),(11,23),(12,23),(12,22),(12,21)]);
            await Server.WaitAssertion(()=>
            {
                CheckMoPendingDelivery(currentCatches,rodOnGrid:false);
                Assert.That(moBaitSlots.TryCaptureUsable(rod,out var actual),Is.True);CheckMoUnspent(actual);
                Mark($"actual dry cabin reload returned to original Summer Bend stand, same held rod={rod}, original portion={actual.Bait}, objective unchanged {currentCatches}/5");
            });
        }

        async Task LoadNativeCabinPortion(int expectedCatches)
        {
            EntityUid chosen=default;NetEntity netChosen=default,netRod=default;
            MudwaterBaitSlotState empty=default;ulong heldRevision=0;
            string expectedText=string.Empty;
            await Server.WaitAssertion(()=>
            {
                ActiveOwner();CheckMoPendingDelivery(expectedCatches,rodOnGrid:false);
                Assert.That(moBaitSlots.TryReadSlotState(rod,out empty),Is.True);Assert.That(empty.Bait,Is.Null);
                Assert.That(hands.EnumerateHeld(moAvatar),Is.EquivalentTo(new[]{rod}));
                Assert.That(interactions.InRangeUnobstructed(moAvatar,moBaitCrate),Is.True);
                // Freeze the exact original UID before opening. Dough first when
                // available, then Bread. This is a local pilot stock choice, not
                // source odds or a fish preference filter. Never spawn a new one.
                chosen=moBaitStorage.Contents.ContainedEntities.Where(uid=>moBaitOriginals.ContainsKey(uid)&&!moSpentBait.Contains(uid))
                    .OrderBy(uid=>Id(uid)=="ArcaneFishingBaitDough"?0:1).ThenBy(uid=>uid.Id).FirstOrDefault();
                Assert.That(chosen.IsValid(),Is.True,"Original finite authored cabin stock exhausted; no refill or alternate rig fallback.");
                netChosen=SEntMan.GetNetEntity(chosen);netRod=SEntMan.GetNetEntity(rod);
                expectedText=Loc.GetString("fishing-loaner-bait-load");
            });
            await PressTarget(ContentKeyFunctions.ActivateItemInWorld,moBaitCrate);
            await pump(10);await sync(client);
            await Server.WaitAssertion(()=>
            {
                ActiveOwner();Assert.That(moBaitStorage.Open,Is.True);
                Assert.That(moBaitStorage.Contents.ContainedEntities,Is.Empty);
                Assert.That(containers.TryGetContainingContainer(chosen,out _),Is.False);
                Assert.That(interactions.InRangeUnobstructed(moAvatar,chosen),Is.True);
                CheckMoBaitStock(requireClosed:false);
            });
            // Real swap to empty hand so Use on the actual original exposed
            // bait UID is native pickup, not an attack with the held rod.
            await EnsureActive(rod);
            await TapBinding(ContentKeyFunctions.SwapHands);
            await Server.WaitAssertion(()=>Assert.That(hands.GetActiveItem(moAvatar),Is.Null));
            await PressTarget(EngineKeyFunctions.Use,chosen);
            await pump(5);await sync(client);
            await Server.WaitAssertion(()=>
            {
                ActiveOwner();Assert.That(hands.EnumerateHeld(moAvatar),Is.EquivalentTo(new[]{rod,chosen}));
                Assert.That(hands.TryGetActiveItem(moAvatar,out var active)&&active==chosen,Is.True);
                Assert.That(moBaitSlots.TryReadSlotState(rod,out var current),Is.True);Assert.That(current,Is.EqualTo(empty));
                heldRevision=moBaitOriginals[chosen].Revision;
                CheckMoBaitStock(requireClosed:false);
            });
            // Actual client requests server-authored verbs of the held original
            // rod. Capture the correlated response and execute only the returned
            // real enabled native verb for this exact held portion; server
            // rebuilds/revalidates its offer/priority/holder/slot revisions.
            Verb? offer=null;bool responseSeen=false;
            var requestId=++moVerbRequestId;
            Action<VerbsResponseEvent> handler=message=>
            {
                if(message.Entity!=netRod||message.RequestId!=requestId)return;
                responseSeen=true;
                offer=message.Verbs?.Where(v=>v is InteractionVerb&&!v.Disabled&&!v.ClientExclusive&&v.Text==expectedText&&v.IconEntity==netChosen).SingleOrDefault();
            };
            await client.WaitPost(()=>
            {
                var system=ClientEntities().System<Content.Client.Verbs.VerbSystem>();
                system.OnVerbsResponse+=handler;
                system.GetVerbs(netRod,client.AttachedEntity!.Value,[typeof(InteractionVerb)],out _,requestId:requestId);
            });
            try
            {
                for(var i=0;i<30;i++)
                {
                    await pump(1);
                    var received=false;
                    await client.WaitPost(()=>received=responseSeen);
                    if(received)break;
                }
                await client.WaitAssertion(()=>
                {
                    Assert.That(responseSeen,Is.True,"Actual correlated server-authored load verb response absent.");
                    Assert.That(offer,Is.Not.Null,"Actual original bait load verb not available for current held portion/rod.");
                    Assert.That(offer!.Priority,Is.GreaterThan(moLastLoadPriority));
                    moLastLoadPriority=offer.Priority;
                });
                await client.WaitPost(()=>ClientEntities().System<Content.Client.Verbs.VerbSystem>().ExecuteVerb(netRod,offer!));
                await pump(10);await sync(client);
            }
            finally { await client.WaitPost(()=>ClientEntities().System<Content.Client.Verbs.VerbSystem>().OnVerbsResponse-=handler); }
            await Server.WaitAssertion(()=>
            {
                ActiveOwner();Assert.That(moBaitSlots.TryCaptureUsable(rod,out var mounted),Is.True);
                Assert.That(mounted,Is.EqualTo(empty with {Bait=chosen,BaitIdentity=moBaitOriginals[chosen],BaitGeneration=unchecked(empty.BaitGeneration+1),BaitRevision=heldRevision+2}));
                Assert.That(moBaitOriginals[chosen].Revision,Is.EqualTo(heldRevision+2));
                Assert.That(containers.TryGetContainingContainer(chosen,out var slot)&&ReferenceEquals(slot,mounted.BaitSlot),Is.True);
                Assert.That(hands.IsHolding(moAvatar,chosen),Is.False);Assert.That(hands.EnumerateHeld(moAvatar),Is.EquivalentTo(new[]{rod}));
                Assert.That(SEntMan.Deleted(chosen),Is.False);
                CheckMoBaitStock(requireClosed:false);
                Mark($"actual correlated native server load verb accepted original physical bait={chosen} into original held rod={rod}, exact generation/revision advance, no deletion/duplicate");
            });
            await PressTarget(ContentKeyFunctions.ActivateItemInWorld,moBaitCrate);
            await pump(10);await sync(client);
            await EnsureActive(rod);
            await Server.WaitAssertion(()=>
            {
                Assert.That(moBaitStorage.Open,Is.False);
                Assert.That(moBaitSlots.TryCaptureUsable(rod,out var actual),Is.True);Assert.That(actual.Bait,Is.EqualTo(chosen));
                CheckMoUnspent(actual);CheckMoPendingDelivery(expectedCatches,rodOnGrid:false);
            });
        }

        async Task ProveUnspentPreNibbleRecall()
        {
            NetEntity action=default;NetCoordinates target=default;EntityUid lure=default;
            MudwaterBaitSlotState reserved=default;uint nonce=0;
            EntityUid originalStartUid=default;NetEntity originalStartNet=default,netOriginalRod=default;
            ActionComponent originalStart=null!;ActionCooldown originalCooldown=default;
            await Server.WaitAssertion(()=>
            {
                ActiveOwner();CheckMoIncomplete(0,rodOnGrid:false);
                Assert.That(moBaitSlots.TryCaptureUsable(rod,out reserved),Is.True);CheckMoUnspent(reserved);
                var start=SComp<FishingRodComponent>(rod).ThrowLureActionEntity!.Value;
                Assert.That(SComp<ActionComponent>(start).AttachedEntity,Is.EqualTo(moAvatar));action=SEntMan.GetNetEntity(start);
                originalStartUid=start;originalStartNet=action;netOriginalRod=SEntMan.GetNetEntity(rod);
                originalStart=SComp<ActionComponent>(start);
                Assert.That(originalStart.Enabled,Is.True);
                Assert.That(originalStart.UseDelay,Is.EqualTo(TimeSpan.FromSeconds(2.5)));
                Assert.That(SEntMan.System<SharedActionsSystem>().IsCooldownActive(originalStart),Is.False);
                target=SEntMan.GetNetCoordinates(new EntityCoordinates(moGrid,new Vector2(16.5f,21.5f)));
            });
            await client.WaitPost(()=>ClientEntities().EntityNetManager.SendSystemNetworkMessage(new RequestPerformActionEvent(action,target)));
            for(var i=0;i<20&&!lure.IsValid();i++)
            {
                await pump(1);
                await Server.WaitAssertion(()=>
                {
                    if(SComp<FishingRodComponent>(rod).FishingLure is not {} actual)return;
                    lure=actual;
                    var view=cycle.GetState(moAvatar)!.Value;
                    Assert.That(view.Phase,Is.EqualTo(FloatPhase.Cast));nonce=view.Nonce;
                    Assert.That(moNonces.Add(nonce)&&!nonces.Contains(nonce),Is.True);
                    CheckMoUnspent(reserved);
                    Assert.That(SComp<ActionComponent>(originalStartUid),Is.SameAs(originalStart));
                    Assert.That(originalStart.Cooldown.HasValue,Is.True);
                    originalCooldown=originalStart.Cooldown!.Value;
                    Assert.That(originalCooldown.End-originalCooldown.Start,Is.EqualTo(originalStart.UseDelay));
                    Assert.That(SEntMan.System<SharedActionsSystem>().IsCooldownActive(originalStart),Is.True);
                    var pull=SComp<FishingRodComponent>(rod).PullLureActionEntity!.Value;
                    Assert.That(SComp<ActionComponent>(pull).AttachedEntity,Is.EqualTo(moAvatar));
                    action=SEntMan.GetNetEntity(pull);
                });
            }
            Assert.That(lure.IsValid(),Is.True,"The actual loaded original rod must cast before testing native early recall.");
            await sync(client);
            await Server.WaitAssertion(()=>
            {
                Assert.That(cycle.GetState(moAvatar)!.Value.Nonce,Is.EqualTo(nonce));
                Assert.That(cycle.GetState(moAvatar)!.Value.Phase,Is.EqualTo(FloatPhase.Cast).Or.EqualTo(FloatPhase.Settled));
                CheckMoUnspent(reserved);
            });
            await client.WaitPost(()=>ClientEntities().EntityNetManager.SendSystemNetworkMessage(new RequestPerformActionEvent(action)));
            await pump(10);await sync(client);
            await Server.WaitAssertion(()=>
            {
                Assert.That(cycle.GetState(moAvatar),Is.Null);Assert.That(SComp<FishingRodComponent>(rod).FishingLure,Is.Null);
                Assert.That(SEntMan.Deleted(lure),Is.True);Assert.That(moSpentBait,Is.Empty);
                CheckMoUnspent(reserved);CheckMoIncomplete(0,rodOnGrid:false);
                Mark($"actual native pre-Nibble recall of original loaded MO rod nonce={nonce}, exact original physical bait={reserved.Bait} remains mounted and all24 originals survive; no objective/reward");
                CheckRestoredCastUnspent();
                Assert.That(SEntMan.System<SharedActionsSystem>().IsCooldownActive(originalStart),Is.True);
            });

            // The restored ActionStartFishing is the original action, not a new one.
            // Its native useDelay remains after even a proper pre-bite recall.
            // Send one real immediate recast through the attached client, while
            // the unchanged recorded deadline is still in the future. No reset.
            await client.WaitAssertion(()=>CheckReplicatedCast(expectCooling:true));
            await client.WaitPost(()=>ClientEntities().EntityNetManager.SendSystemNetworkMessage(new RequestPerformActionEvent(originalStartNet,target)));
            for(var i=0;i<20;i++)
            {
                await pump(1);
                await Server.WaitAssertion(()=>
                {
                    Assert.That(SEntMan.System<SharedActionsSystem>().IsCooldownActive(originalStart),Is.True);
                    Assert.That(cycle.GetState(moAvatar),Is.Null);
                    Assert.That(SComp<FishingRodComponent>(rod).FishingLure,Is.Null);
                    Assert.That(MoEntities("FishingLure"),Is.Empty);
                });
            }
            await sync(client);
            int waitBudget=0;
            await Server.WaitAssertion(()=>
            {
                CheckRestoredCastUnspent();
                Assert.That(SEntMan.System<SharedActionsSystem>().IsCooldownActive(originalStart),Is.True);
                var remaining=originalCooldown.End-SGameTiming.CurTime;
                Assert.That(remaining,Is.GreaterThan(TimeSpan.Zero));
                waitBudget=(int)Math.Ceiling(remaining.TotalSeconds/SGameTiming.TickPeriod.TotalSeconds)+2;
                Assert.That(waitBudget,Is.InRange(1,(int)Math.Ceiling(originalStart.UseDelay!.Value.TotalSeconds/SGameTiming.TickPeriod.TotalSeconds)+2));
                Mark($"actual immediate native MO recast denied before retained action={originalStartUid} cooldown end={originalCooldown.End}; same mounted original={reserved.Bait}, all24 originals, no lure/cycle/receipt/reward");
            });

            // Advance ordinary ticks only, bounded by the actual server deadline
            // and its tick period; not an invented sleep, time scale or cooldown setter.
            bool ready=false;
            for(var i=0;i<waitBudget&&!ready;i++)
            {
                await pump(1);
                await Server.WaitAssertion(()=>
                {
                    Assert.That(SComp<ActionComponent>(originalStartUid),Is.SameAs(originalStart));
                    Assert.That(originalStart.Cooldown,Is.EqualTo(originalCooldown));
                    Assert.That(cycle.GetState(moAvatar),Is.Null);
                    ready=SGameTiming.CurTime>=originalCooldown.End;
                });
            }
            Assert.That(ready,Is.True,"Wait for the exact native restored action deadline, never clear it or retry a refused real cast.");
            await Server.WaitAssertion(()=>
            {
                CheckRestoredCastUnspent();
                Assert.That(SGameTiming.CurTime,Is.GreaterThanOrEqualTo(originalCooldown.End));
                Assert.That(SGameTiming.CurTime-originalCooldown.End,Is.LessThanOrEqualTo(SGameTiming.TickPeriod+SGameTiming.TickPeriod));
                Assert.That(SEntMan.System<SharedActionsSystem>().IsCooldownActive(originalStart),Is.False);
            });
            await sync(client);
            await client.WaitAssertion(()=>CheckReplicatedCast(expectCooling:false));
            await Server.WaitAssertion(()=>
            {
                CheckRestoredCastUnspent();
                Assert.That(SEntMan.System<SharedActionsSystem>().IsCooldownActive(originalStart),Is.False);
                moFirstReadyCastAction=originalStartUid;moFirstReadyCastCooldown=originalCooldown;
                Mark($"actual same native MO cast action={originalStartUid} ready after retained deadline={originalCooldown.End}, actual client synced; next genuine cast must succeed with same original={reserved.Bait}");
            });

            void CheckRestoredCastUnspent()
            {
                ActiveOwner();
                Assert.That(SComp<FishingRodComponent>(rod).ThrowLureActionEntity,Is.EqualTo(originalStartUid));
                Assert.That(SComp<ActionComponent>(originalStartUid),Is.SameAs(originalStart));
                Assert.That(originalStart.AttachedEntity,Is.EqualTo(moAvatar));
                Assert.That(originalStart.Enabled,Is.True);
                Assert.That(originalStart.Cooldown,Is.EqualTo(originalCooldown));
                Assert.That(SEntMan.System<SharedActionsSystem>().GetActions(moAvatar).Any(a=>a.Owner==originalStartUid),Is.True);
                Assert.That(hands.TryGetActiveItem(moAvatar,out var held)&&held==rod,Is.True);
                Assert.That(cycle.GetState(moAvatar),Is.Null);
                Assert.That(SComp<FishingRodComponent>(rod).FishingLure,Is.Null);
                Assert.That(MoEntities("FishingLure"),Is.Empty);
                Assert.That(moSpentBait,Is.Empty);Assert.That(moBaitOriginals.Count,Is.EqualTo(24));
                Assert.That(published.Observed,Is.Empty);Assert.That(moNonces,Is.EquivalentTo(new[]{nonce}));
                CheckMoUnspent(reserved);CheckMoIncomplete(0,rodOnGrid:false);
            }

            void CheckReplicatedCast(bool expectCooling)
            {
                Assert.That(client.AttachedEntity,Is.Not.Null);
                var localRod=ClientEntities().GetEntity(netOriginalRod);var localStart=ClientEntities().GetEntity(originalStartNet);
                var localRodState=ClientEntities().GetComponent<FishingRodComponent>(localRod);
                var localAction=ClientEntities().GetComponent<ActionComponent>(localStart);
                Assert.That(localRodState.ThrowLureActionEntity,Is.EqualTo(localStart));
                Assert.That(localRodState.FishingLure,Is.Null);
                Assert.That(localAction.AttachedEntity,Is.EqualTo(client.AttachedEntity));
                Assert.That(localAction.Enabled,Is.True);
                Assert.That(localAction.Cooldown,Is.EqualTo(originalCooldown));
                var actions=ClientEntities().System<SharedActionsSystem>();
                Assert.That(actions.GetActions(client.AttachedEntity!.Value).Any(a=>a.Owner==localStart),Is.True);
                Assert.That(actions.IsCooldownActive(localAction,ClientTiming().CurTime),Is.EqualTo(expectCooling));
            }
        }

        async Task CatchMoAttempt(int count)
        {
            // Same genuine connected-client cast/Z/Ctrl+PgUp/Dn sequence as the
            // independently executed first MO catch, with a five-receipt ledger oracle.
            const string domain=MudwaterLoanerRuntimeComponent.Domain;
            const string profile="ArcaneMudwaterSummerBendFishingWater";
            const float x=16.5f,y=21.5f;
            await EnsureActive(rod);
            TimeSpan clientRealStart=default;
            await client.WaitAssertion(()=>clientRealStart=ClientTiming().RealTime);
            EntityUid lure=default;
            uint nonce=0;
            NetEntity startAction=default;
            NetCoordinates target=default;
            int before=0, eventsBefore=0, pointsBefore=0;
            uint accountBefore=0;
            bool noHit=false, additional=false;
            MudwaterBaitSlotState reserved=default;
            EntityUid spentCandidate=default;
            bool debited=false;
            bool rewardNoHit=false;
            float rewardQuality=0f;
            await Server.WaitAssertion(()=>
            {
                ActiveOwner();
                before=run.ObjectivePoints;
                eventsBefore=published.Observed.Count;
                pointsBefore=run.Points;
                accountBefore=AccountPoints();
                noHit=SComp<AvatarConnectionComponent>(currentAvatar).NoHit;
                Assert.That(cycle.GetState(currentAvatar),Is.Null);
                Assert.That(SComp<FishingRodComponent>(rod).FishingLure,Is.Null);
                Assert.That(run.CurrentDomain,Is.EqualTo(domain));
                Assert.That(domainMap,Is.EqualTo(moMap));
                Assert.That(currentAvatar,Is.EqualTo(moAvatar));
                additional=before==5;
                Assert.That(before,Is.InRange(0,5));
                if(additional) Assert.That(first && moAdditionalCatch == null,Is.True);
                Assert.That(eventsBefore,Is.EqualTo(before));
                Assert.That(run.ObjectiveCompleted,Is.EqualTo(additional));
                Assert.That(run.WasRandomizedRun,Is.False);
                Assert.That(run.ActiveConnections,Is.EquivalentTo(new[]{currentAvatar}));
                Assert.That(pointsBefore,Is.EqualTo(additional?moEarnedPoints:0));
                Assert.That(accountBefore,Is.EqualTo(additional?moEarnedAccount:texasAccount));
                CheckMoPendingDelivery(before,rodOnGrid:false);
                CheckMoOriginal(rod,onGrid:false);
                Assert.That(hands.TryGetActiveItem(currentAvatar,out var held) && held==rod,Is.True);
                Assert.That(moBaitSlots.TryCaptureUsable(rod,out reserved),Is.True);
                spentCandidate=reserved.Bait!.Value;
                Assert.That(moBaitOriginals.ContainsKey(spentCandidate),Is.True);
                Assert.That(moSpentBait.Contains(spentCandidate),Is.False);
                CheckMoUnspent(reserved);
                _=DomainAt(profile,x,y);
                var action=SComp<FishingRodComponent>(rod).ThrowLureActionEntity!.Value;
                Assert.That(SComp<ActionComponent>(action).AttachedEntity,Is.EqualTo(currentAvatar));
                if(count==1)
                {
                    Assert.That(moFirstReadyCastAction.IsValid(),Is.True);
                    Assert.That(action,Is.EqualTo(moFirstReadyCastAction));
                    Assert.That(SComp<ActionComponent>(action).Cooldown,Is.EqualTo(moFirstReadyCastCooldown));
                    Assert.That(SEntMan.System<SharedActionsSystem>().IsCooldownActive(SComp<ActionComponent>(action)),Is.False);
                }
                startAction=SEntMan.GetNetEntity(action);
                target=SEntMan.GetNetCoordinates(new EntityCoordinates(domainGrid,new Vector2(x,y)));
                Mark($"{domain} attempt {count} start: clientRealTime={clientRealStart}");
            });
            // Actual native action transport from connected client; no direct event or fake lore/catch.
            await client.WaitPost(()=>ClientEntities().EntityNetManager.SendSystemNetworkMessage(new RequestPerformActionEvent(startAction,target)));
            for(var i=0;i<20 && !lure.IsValid();i++)
            {
                await pump(1);
                await Server.WaitAssertion(()=>
                {
                    if(SComp<FishingRodComponent>(rod).FishingLure is not {} actual) return;
                    lure=actual;
                    Assert.That(SEntMan.HasComponent<ThrownItemComponent>(lure),Is.True);
                    var state=cycle.GetState(currentAvatar)!.Value;
                    Assert.That(state.Phase,Is.EqualTo(FloatPhase.Cast));
                    nonce=state.Nonce;
                    Assert.That(moNonces.Add(nonce) && !nonces.Contains(nonce),Is.True);
                    CheckMoUnspent(reserved);
                    Mark($"actual native MO Cast observed: rod={rod} lure={lure} nonce={nonce} original basic, reserved original unspent portion={spentCandidate}");
                });
            }
            Assert.That(lure.IsValid(),Is.True,"Actual native cast action refused; no direct cast fallback.");
            var nibble=false;
            var retired=false;
            var settled=false;
            for(var i=0;i<Pair.SecondsToTicks(48) && !nibble && !retired;i+=3)
            {
                await pump(3);
                await Server.WaitAssertion(()=>
                {
                    var current=cycle.GetState(currentAvatar);
                    retired=current is null;
                    if(retired) return;
                    Assert.That(current!.Value.Nonce,Is.EqualTo(nonce));
                    Assert.That(SComp<FishingRodComponent>(rod).FishingLure,Is.EqualTo(lure));
                    if(!settled && current.Value.Phase==FloatPhase.Settled)
                    {
                        settled=true;
                        Mark($"actual native Settled observed: lure={lure} nonce={nonce}");
                    }
                    nibble=current.Value.Phase==FloatPhase.Nibble;
                    if(!nibble)CheckMoUnspent(reserved);
                });
            }
            if(!nibble)
            {
                if(!retired) await Recall();
                await NoObjectiveChange("pre-bite timeout/retirement");
                return;
            }
            await Server.WaitAssertion(()=>
            {
                Assert.That(settled,Is.True);
                // The actual first server Nibble could only follow one native
                // synchronous deletion of this exact reserved original portion.
                Assert.That(moSpentBait.Add(spentCandidate),Is.True);
                debited=true;CheckMoDebited(reserved);
                Assert.That(zones.TryGetZone(lure,out var water),Is.True);
                Assert.That(Id(water.Owner),Is.EqualTo(profile));
                Assert.That(SEntMan.HasComponent<ThrownItemComponent>(lure),Is.False);
                CheckMoOriginal(rod,onGrid:false);
                Mark($"actual native MO basic Nibble observed: lure={lure} nonce={nonce}; exact physical portion={spentCandidate} deleted once, slot generation+1, all other original finite stock unchanged/live");
            });
            await pump(3);
            var pressed=false;
            for(var i=0;i<Pair.SecondsToTicks(5.55f) && !pressed && !retired;i++)
            {
                bool inside=false;
                await Server.WaitAssertion(()=>
                {
                    var current=cycle.GetState(currentAvatar);
                    retired=current is null;
                    if(retired) return;
                    Assert.That(current!.Value.Nonce,Is.EqualTo(nonce));
                    Assert.That(current.Value.Phase,Is.EqualTo(FloatPhase.Nibble));
                    var s=current.Value;
                    // Require a genuine window stable across a small ordinary input latency.
                    inside=Inside(SGameTiming.CurTime,s) &&
                        Inside(SGameTiming.CurTime+TimeSpan.FromSeconds(.10),s);
                });
                if(inside)
                {
                    await client.WaitAssertion(()=>
                    {
                        var view=ClientEntities().System<FloatCycleClientSystem>().CurrentView;
                        Assert.That(view?.Nonce,Is.EqualTo(nonce));
                        Assert.That(view?.Phase,Is.EqualTo(FloatPhase.Nibble));
                    });
                    await SendZ();
                    pressed=true;
                }
                else if(!retired) await pump(1);
            }
            var accepted=false;
            await Server.WaitAssertion(()=>
            {
                var current=cycle.GetState(currentAvatar);
                accepted=current is {} s && s.Nonce==nonce && (s.Phase is FloatPhase.Strike or FloatPhase.Fight);
                retired=current is null;
            });
            if(!accepted)
            {
                if(!retired) await Recall();
                await NoObjectiveChange("actual missed Z or expired moving sector");
                return;
            }
            await pump(3);
            await client.WaitAssertion(()=>Assert.That(ClientEntities().System<FloatCycleClientSystem>().StrikeAcceptedAt,Is.Not.Null));
            await Server.WaitAssertion(()=>Mark($"actual physical Z accepted and client received strike cue, nonce={nonce}"));
            var ready=false;
            var pulls=0;
            var releases=0;
            var hadProgress=false;
            for(var i=0;i<180 && !ready && !retired;i++)
            {
                bool pull=false;
                float remaining=0,distance=0;
                await Server.WaitAssertion(()=>
                {
                    var current=cycle.GetState(currentAvatar);
                    retired=current is null;
                    if(retired) return;
                    var s=current!.Value;
                    Assert.That(s.Nonce,Is.EqualTo(nonce));
                    ready=s.Phase==FloatPhase.Ready;
                    if(ready) return;
                    Assert.That(s.Phase,Is.EqualTo(FloatPhase.Strike).Or.EqualTo(FloatPhase.Fight));
                    pull=s.Tension<.65f;
                    remaining=s.ReelRemaining;
                    distance=Vector2.Distance(transform.GetWorldPosition(currentAvatar),transform.GetWorldPosition(lure));
                });
                if(retired || ready) break;
                await client.WaitAssertion(()=>
                {
                    var view=ClientEntities().System<FloatCycleClientSystem>().CurrentView;
                    Assert.That(view?.Nonce,Is.EqualTo(nonce));
                    var uiManager=client.ResolveDependency<IUserInterfaceManager>();
                    Assert.That(uiManager.KeyboardFocused,Is.Null);
                    Assert.That(uiManager.ControlFocused,Is.Null);
                });
                if(pull) pulls++; else releases++;
                // Physical Ctrl+PageUp/Down; normal client 250ms limiter and native server lease.
                // Never reset RealTime/limiter or send a direct FloatCycleInputEvent fallback.
                await NativeDirection(pull);
                await Server.WaitAssertion(()=>
                {
                    var current=cycle.GetState(currentAvatar);
                    // Passive junk pulls the actual lure without changing abstract ReelRemaining.
                    if(!hadProgress && current is {} after && after.Nonce==nonce &&
                        (after.ReelRemaining<remaining-.001f ||
                         Vector2.Distance(transform.GetWorldPosition(currentAvatar),transform.GetWorldPosition(lure))<distance-.001f))
                    {
                        hadProgress=true;
                        Mark($"actual physical Ctrl+PgUp/Dn progress observed, nonce={nonce}, beforeRemaining={remaining:F4}, afterRemaining={after.ReelRemaining:F4}, pulls={pulls}, releases={releases}");
                    }
                });
            }
            if(!ready)
            {
                if(!retired) await Recall();
                await NoObjectiveChange($"fight timeout/escape; pulls={pulls} releases={releases} actualReelProgress={hadProgress}");
                return;
            }
            Assert.That(pulls,Is.Positive);
            Assert.That(hadProgress,Is.True,"Physical client controls did not move the actual reel; no transport fallback.");
            await pump(3);
            await client.WaitAssertion(()=>Assert.That(ClientEntities().System<FloatCycleClientSystem>().CurrentView?.Phase,Is.EqualTo(FloatPhase.Ready)));
            await Server.WaitAssertion(()=>
            {
                Mark($"actual client Ready observed before physical Z retrieval, nonce={nonce}, pulls={pulls}, releases={releases}");
                CheckMoDebited(reserved);
                CheckMoOriginal(rod,onGrid:false);
                Assert.That(run.ActiveConnections,Is.EquivalentTo(new[]{moAvatar}));
                rewardNoHit=SComp<AvatarConnectionComponent>(moAvatar).NoHit;
                rewardQuality=run.QualityBonus;
            });
            await SendZ();
            TimeSpan clientRealEnd=default;
            await client.WaitAssertion(()=>clientRealEnd=ClientTiming().RealTime);
            await Server.WaitAssertion(()=>
            {
                Assert.That(cycle.GetState(currentAvatar),Is.Null);
                Assert.That(SComp<FishingRodComponent>(rod).FishingLure,Is.Null);
                Assert.That(SEntMan.Deleted(lure),Is.True);
                Assert.That(debited,Is.True);CheckMoDebited(reserved);
                var newEvents=published.Observed.Skip(eventsBefore).ToArray();
                var delta=run.ObjectivePoints-before;
                if(delta==0 && newEvents.Length==0)
                {
                    Assert.That(newEvents,Is.Empty); // legitimate non-fish or failed award
                    Assert.That(run.Points,Is.EqualTo(pointsBefore));
                    Assert.That(AccountPoints(),Is.EqualTo(accountBefore));
                    CheckMoPendingDelivery(before,rodOnGrid:false);
                    Mark($"{domain} attempt {count}: genuine non-fish/no objective");
                    return;
                }
                Assert.That(delta,Is.EqualTo(additional?0:1));
                Assert.That(newEvents,Has.Length.EqualTo(1));
                var (witness,match)=newEvents.Single();
                Assert.That(match,Is.True);
                Assert.That(witness.ReceiptId!=Guid.Empty && !receiptIds.Contains(witness.ReceiptId),Is.True);
                Assert.That(fishIds,Does.Not.Contain(witness.Fish));
                if(additional)
                {
                    Assert.That(moReceiptIds,Does.Not.Contain(witness.ReceiptId));
                    Assert.That(moFishIds,Does.Not.Contain(witness.Fish));
                }
                else
                {
                    Assert.That(moReceiptIds.Add(witness.ReceiptId),Is.True);
                    Assert.That(moFishIds.Add(witness.Fish),Is.True);
                }
                Assert.That(witness.Actor,Is.EqualTo(currentAvatar));
                Assert.That(witness.Rod,Is.EqualTo(rod));
                Assert.That(witness.Lure,Is.EqualTo(lure));
                Assert.That(witness.Nonce,Is.EqualTo(nonce));
                Assert.That(witness.User,Is.EqualTo(owner.UserId));
                Assert.That(witness.Mind,Is.EqualTo(mind));
                Assert.That(witness.Server,Is.EqualTo(server));
                Assert.That(witness.MapUid,Is.EqualTo(domainMap));
                Assert.That(witness.Grid,Is.EqualTo(domainGrid));
                Assert.That(witness.Map,Is.EqualTo(transform.GetMapCoordinates(currentAvatar).MapId));
                Assert.That(witness.Profile,Is.EqualTo(profile));
                Assert.That(witness.Domain,Is.EqualTo(domain));
                Assert.That(witness.Prototype.Id,Is.EqualTo(Id(witness.Fish)));
                Assert.That(witness.Prototype.Id,Is.AnyOf("ArcaneFishLargemouthBass","ArcaneFishWhiteCrappie","ArcaneFishGrassPickerel"));
                Assert.That(SComp<TransformComponent>(witness.Fish).MapUid,Is.EqualTo(moMap));
                Assert.That(SComp<TransformComponent>(witness.Fish).GridUid,Is.EqualTo(moGrid));
                Assert.That(SEntMan.HasComponent<FishComponent>(witness.Fish),Is.True);
                Assert.That(SEntMan.HasComponent<ItemComponent>(witness.Fish),Is.True);
                Assert.That(SEntMan.HasComponent<BitrunningFishObjectiveCreditedComponent>(witness.Fish),Is.EqualTo(!additional));
                Assert.That(cycle.TryGetVerifiedCatch(witness.Fish,out var actual) && actual==witness,Is.True);
                Assert.That(run.ObjectivePoints,Is.EqualTo(additional?before:before+1));
                if(additional)
                {
                    Assert.That(first && moAdditionalCatch == null && stages.FirstAdditionalCatch == null,Is.True);
                    moAdditionalCatch=witness;
                    stages.FirstAdditionalCatch=witness;
                    Assert.That(run.Points,Is.EqualTo(pointsBefore));
                    Assert.That(AccountPoints(),Is.EqualTo(accountBefore));
                    CheckMoCompleted(rodOnGrid:false,delivered:false);
                    Mark($"MO sixth genuine physical fish {witness.Fish}, receipt={witness.ReceiptId}, NON-credit; original five receipt candidates remain valid with same token={moCache}, unchanged §/NP and no second reward");
                }
                else if(before<4)
                {
                    Assert.That(run.Points,Is.EqualTo(pointsBefore));
                    Assert.That(AccountPoints(),Is.EqualTo(accountBefore));
                    Assert.That(run.ObjectiveCompleted,Is.False);
                    CheckMoIncomplete(before+1,rodOnGrid:false);
                }
                else
                {
                    // Same actual loaded nonrandom domain, and exactly one connected
                    // original body. Mirror the live production reward formula, never grant.
                    Assert.That(run.ActiveConnections,Is.EquivalentTo(new[]{moAvatar}));
                    Assert.That(SComp<AvatarConnectionComponent>(moAvatar).NoHit,Is.EqualTo(rewardNoHit));
                    Assert.That(run.QualityBonus,Is.EqualTo(rewardQuality));
                    var source=SProtoMan.Index<BitrunningVirtualDomainPrototype>(domain);
                    Assert.That(source.ID,Is.EqualTo(run.CurrentDomain));
                    Assert.That(source.Cost,Is.EqualTo(1));
                    Assert.That(source.IsFishing,Is.True);
                    Assert.That(source.Difficulty,Is.EqualTo(BitrunningDifficulty.Peaceful));
                    Assert.That(source.ObjectiveType,Is.EqualTo(BitrunningObjectiveType.CatchFish));
                    Assert.That(source.ObjectiveTarget,Is.EqualTo(5));
                    Assert.That(source.ServerRewardPoints,Is.EqualTo(1));
                    Assert.That(source.BitrunningRewardPoints,Is.EqualTo(60));
                    Assert.That(run.WasRandomizedRun,Is.False);
                    var multiplier=Math.Max(1f,1f+rewardQuality+(rewardNoHit ? .4f : 0f));
                    moEarnedPoints=pointsBefore+Math.Max(0,(int)MathF.Round(source.ServerRewardPoints*multiplier));
                    moEarnedAccount=accountBefore+(uint)Math.Max(0,(int)MathF.Round(source.BitrunningRewardPoints*multiplier));
                    Assert.That(run.ObjectiveCompleted,Is.True);
                    Assert.That(run.Points,Is.EqualTo(moEarnedPoints));
                    Assert.That(AccountPoints(),Is.EqualTo(moEarnedAccount));
                    Assert.That(run.HasExplicitCacheMarker,Is.True);
                    Assert.That(run.CacheCoordinates,Is.EqualTo(new EntityCoordinates(moGrid,new Vector2(3.5f,22.5f))));
                    Assert.That(DomainAt("BitrunningRewardCacheSpawnMarker",3.5f,22.5f).IsValid(),Is.True);
                    moCache=MoEntities("BitrunningObjectiveCacheStructure").Single();
                    var cachePose=SComp<TransformComponent>(moCache).Coordinates;
                    Assert.That(cachePose.EntityId,Is.EqualTo(moGrid));
                    CheckAt(cachePose.Position,3,22);
                    CheckMoCompleted(rodOnGrid:false,delivered:false);
                    Mark($"MO fifth physical catch awarded actual loaded base={source.ServerRewardPoints}/{source.BitrunningRewardPoints}, live NoHit={rewardNoHit} QualityBonus={rewardQuality:F4} multiplier={multiplier:F4}, server {pointsBefore}->{moEarnedPoints} and original card NP {accountBefore}->{moEarnedAccount}; freshly spawned original token={moCache} pose={cachePose}, zero extra station payout before delivery");
                }
                Mark($"{domain} physical fish={witness.Fish}, receipt={witness.ReceiptId}, nonce={nonce}, noHitBefore={noHit}, pulls={pulls}, releases={releases}, clientRealElapsed={clientRealEnd-clientRealStart}");
            });
            await ClearOtherHeld();

            bool Inside(TimeSpan now,FloatCycleSnapshot snap)
            {
                var marker=FloatStrikeTiming.Sample(now,snap.NibbleStartedAt,snap.NibbleEndsAt);
                var sector=FloatStrikeTiming.SampleZone(now,snap.NibbleStartedAt,snap.StrikeZoneMin,snap.StrikeZoneMax);
                return FloatStrikeTiming.IsInside(marker.Position,sector.Min,sector.Max);
            }

            async Task Recall()
            {
                NetEntity action=default;
                await Server.WaitAssertion(()=>
                {
                    var a=SComp<FishingRodComponent>(rod).PullLureActionEntity!.Value;
                    Assert.That(SComp<ActionComponent>(a).AttachedEntity,Is.EqualTo(currentAvatar));
                    action=SEntMan.GetNetEntity(a);
                });
                await client.WaitPost(()=>ClientEntities().EntityNetManager.SendSystemNetworkMessage(new RequestPerformActionEvent(action)));
                await pump(10);
            }

            async Task NoObjectiveChange(string reason)
            {
                TimeSpan failedRealEnd=default;
                await client.WaitAssertion(()=>failedRealEnd=ClientTiming().RealTime);
                await Server.WaitAssertion(()=>
                {
                    Assert.That(cycle.GetState(currentAvatar),Is.Null);
                    Assert.That(SComp<FishingRodComponent>(rod).FishingLure,Is.Null);
                    Assert.That(published.Observed.Count,Is.EqualTo(eventsBefore));
                    Assert.That(run.ObjectivePoints,Is.EqualTo(before));
                    Assert.That(run.Points,Is.EqualTo(pointsBefore));
                    Assert.That(AccountPoints(),Is.EqualTo(accountBefore));
                    if(debited)CheckMoDebited(reserved);else CheckMoUnspent(reserved);
                    CheckMoPendingDelivery(before,rodOnGrid:false);
                    Mark($"{domain} attempt {count}: {reason}, actual committed bait debit={debited}, clientRealElapsed={failedRealEnd-clientRealStart}");
                });
                await ClearOtherHeld();
            }
        }

        async Task WalkCells((int X,int Y)[] cells,bool recenterPulledCache=false)
        {
            // Only the two original cache-approach cells may consume one lateral
            // correction opportunity. All other routes use the unchanged strict walker.
            var usedPullRecenter=false;
            string? originalPullJoint=null;
            if(recenterPulledCache)
                await Server.WaitAssertion(()=>
                {
                    Assert.That(cells,Is.EqualTo(new[]{(5,19),(5,20)}));
                    originalPullJoint=SComp<PullableComponent>(cache).PullJointId;
                    Assert.That(originalPullJoint,Is.Not.Null);
                    CheckLiveOriginalPull();
                });
            await Key(EngineKeyFunctions.Walk,BoundKeyState.Down);
            try
            {
                foreach(var c in cells)
                {
                    var from=await Position();
                    var goal=new Vector2(c.X+.5f,c.Y+.5f);
                    var dx=MathF.Abs(goal.X-from.X);
                    var dy=MathF.Abs(goal.Y-from.Y);
                    Assert.That(dx<.22f || dy<.22f,Is.True,$"Non-cardinal native route {from} -> {goal}");
                    var horizontal=dx>dy;
                    await WalkAxis(horizontal?goal.X:goal.Y,horizontal);
                    if(recenterPulledCache)
                    {
                        var observed=await Position();
                        var lateralOffset=horizontal?observed.Y-goal.Y:observed.X-goal.X;
                        if(MathF.Abs(lateralOffset)>.13f)
                        {
                            Assert.That(usedPullRecenter,Is.False,"A repeated cache approach correction is not permitted.");
                            usedPullRecenter=true;
                            await Server.WaitAssertion(()=>
                            {
                                CheckLiveOriginalPull();
                                CheckCorrectionBounds(observed);
                                Mark($"native pulled cache approach lateral drift at {c}: actual={observed}; settle before one normal lateral correction");
                            });
                            // Release from the original WalkAxis has already been sent.
                            // Observe natural settle, not a velocity or transform adjustment.
                            await pump(15);
                            await sync(client);
                            Vector2 settled=default;
                            await Server.WaitAssertion(()=>
                            {
                                CheckLiveOriginalPull();
                                settled=SComp<TransformComponent>(currentAvatar).Coordinates.Position;
                                CheckCorrectionBounds(settled);
                                Assert.That(SComp<PhysicsComponent>(currentAvatar).LinearVelocity.Length(),Is.LessThan(.05f));
                                Mark($"native pulled cache approach settled at {settled}; same cell and original live pull");
                            });
                            if(MathF.Abs(horizontal?settled.Y-goal.Y:settled.X-goal.X)>.13f)
                            {
                                // One bounded invocation of the existing normal key walker
                                // on the lateral axis. No extra route, retries or second correction.
                                await WalkAxis(horizontal?goal.Y:goal.X,!horizontal);
                                await pump(15);
                                await sync(client);
                            }
                            await Server.WaitAssertion(()=>
                            {
                                CheckLiveOriginalPull();
                                var final=SComp<TransformComponent>(currentAvatar).Coordinates.Position;
                                CheckAt(final,c.X,c.Y);
                                Assert.That(SComp<PhysicsComponent>(currentAvatar).LinearVelocity.Length(),Is.LessThan(.05f));
                                CheckFiveReceipts("strict stationary same-cell cache approach after bounded native lateral correction opportunity");
                                Mark($"native cache approach strict stationary cell {c}: actual={final}; original cache remains undelivered");
                            });
                        }
                    }
                    CheckAt(await Position(),c.X,c.Y);

                    void CheckCorrectionBounds(Vector2 actual)
                    {
                        // This is eligibility to correct inside the same authored cell,
                        // not an acceptance radius. The final CheckAt still requires .13 on both axes.
                        Assert.That(((int)MathF.Floor(actual.X),(int)MathF.Floor(actual.Y)),Is.EqualTo(c));
                        Assert.That(horizontal?actual.X:actual.Y,Is.EqualTo(horizontal?goal.X:goal.Y).Within(.13f));
                        Assert.That(horizontal?actual.Y:actual.X,Is.EqualTo(horizontal?goal.Y:goal.X).Within(.20f));
                    }
                }
            }
            finally { await Key(EngineKeyFunctions.Walk,BoundKeyState.Up); }

            void CheckLiveOriginalPull()
            {
                ActiveOwner();
                Assert.That(controlled,Is.EqualTo(currentAvatar));
                Assert.That(DomainEntities("BitrunningObjectiveCacheStructure"),Is.EquivalentTo(new[]{cache}));
                Assert.That(SComp<PullerComponent>(currentAvatar).Pulling,Is.EqualTo(cache));
                Assert.That(SComp<PullableComponent>(cache).Puller,Is.EqualTo(currentAvatar));
                Assert.That(SComp<PullableComponent>(cache).PullJointId,Is.EqualTo(originalPullJoint));
                Assert.That(run.CompletionLootDelivered,Is.False);
                Assert.That(SComp<ByteforgeComponent>(byteforge).VisualPulseSerial,Is.EqualTo(pulseBefore));
                Assert.That(StationRewardCrates(),Is.EquivalentTo(stationCrates));
                Assert.That(run.Points,Is.EqualTo(texasPoints));
                Assert.That(AccountPoints(),Is.EqualTo(texasAccount));
            }
        }

        async Task CloseMoNorthReturnDoor(int expectedCatches=5)
        {
            // Previous actual MO route: at this exact return cell (7,23), the
            // north door occasionally sees the original avatar as its sole native
            // blocker. Use its own read-only occupancy query, not CanClose (which
            // raises a mutable event). No other door or actor may use this path.
            var clearanceUsed=false;
            const float westGoal=7.37f; // Inside the original cell's strict .13 radius.
            Vector2 start=default;
            await Server.WaitAssertion(()=>
            {
                CheckOwnedReturnDoor(DoorState.Open);
                start=SComp<TransformComponent>(moAvatar).Coordinates.Position;
                var blockers=CurrentBlockers();
                if(blockers.Length==0)
                {
                    Mark($"MO north return door clearance not used; exact actor={moAvatar} at {start}, native blockers empty");
                    return;
                }
                Assert.That(blockers,Is.EquivalentTo(new[]{moAvatar}),"Non-actor, additional, or wrong native blocker; no clearance attempt.");
                // The proved historical x7.62 -> x7.46 case lies on this normal
                // westward axis. A smaller/ambiguous displacement cannot use
                // the existing WalkAxis's strict .13 stopping condition.
                Assert.That(start.X-westGoal,Is.GreaterThan(.13f).And.LessThanOrEqualTo(.26f));
                clearanceUsed=true;
                Mark($"MO north return door sole native actor blocker: original door={moNorthDoor}, actor={moAvatar} at {start}; one bounded west key-walk toward {westGoal:F2}");
            });
            if(clearanceUsed)
            {
                // One invocation of the existing bounded normal cardinal native
                // key walker. No transform/velocity edits, no wider acceptance,
                // no second click or correction, and release all pressed keys.
                await Key(EngineKeyFunctions.Walk,BoundKeyState.Down);
                try { await WalkAxis(westGoal,true); }
                finally { await Key(EngineKeyFunctions.Walk,BoundKeyState.Up); }
                await pump(15);
                await sync(client);
                await Server.WaitAssertion(()=>
                {
                    CheckOwnedReturnDoor(DoorState.Open);
                    var final=SComp<TransformComponent>(moAvatar).Coordinates.Position;
                    Assert.That(final.X,Is.LessThan(start.X));
                    Assert.That(SComp<PhysicsComponent>(moAvatar).LinearVelocity.Length(),Is.LessThan(.05f));
                    Assert.That(CurrentBlockers(),Is.Empty,"One bounded ordinary west clearance did not clear the exact native north door; no retry.");
                    Mark($"MO north return door clearance used once: actual strict stationary pose {final}, native blockers empty");
                });
            }
            // Exactly one original actual door input/normal closure; never force
            // collision flags and never attempt a second click on a blocked door.
            await Door(moNorthDoor,false);
            await Server.WaitAssertion(()=>
            {
                CheckOwnedReturnDoor(DoorState.Closed);
                Assert.That(CurrentBlockers(),Is.Empty);
                Mark($"MO native north return door actual strict closure, clearanceUsed={clearanceUsed}");
            });

            EntityUid[] CurrentBlockers()
            {
                var door=SComp<DoorComponent>(moNorthDoor);
                return SEntMan.System<SharedDoorSystem>().GetColliding(moNorthDoor,
                    checkFixtureCollision:door.CheckFixtureCollision,allowMachineLayer:door.PerformCollisionCheck).ToArray();
            }

            void CheckOwnedReturnDoor(DoorState expected)
            {
                ActiveOwner();
                Assert.That(currentAvatar,Is.EqualTo(moAvatar));
                Assert.That(controlled,Is.EqualTo(moAvatar));
                Assert.That(movementMap,Is.EqualTo(moMap));
                Assert.That(movementGrid,Is.EqualTo(moGrid));
                Assert.That(moNorthDoor,Is.EqualTo(DomainAt("WoodDoor",8.5f,23.5f)));
                Assert.That(moNorthDoor,Is.Not.EqualTo(moDivider));
                var door=SComp<DoorComponent>(moNorthDoor);
                Assert.That(door.State,Is.EqualTo(expected));
                Assert.That(door.PerformCollisionCheck,Is.True);
                Assert.That(SComp<PhysicsComponent>(moNorthDoor).CanCollide,Is.EqualTo(expected==DoorState.Closed));
                var pose=SComp<TransformComponent>(moAvatar).Coordinates;
                Assert.That(pose.EntityId,Is.EqualTo(moGrid));
                CheckAt(pose.Position,7,23);
                Assert.That(((int)MathF.Floor(pose.Position.X),(int)MathF.Floor(pose.Position.Y)),Is.EqualTo((7,23)));
                Assert.That(interactions.InRangeUnobstructed(moAvatar,moNorthDoor),Is.True);
                Assert.That(hands.TryGetActiveItem(moAvatar,out var held) && held==rod,Is.True);
                Assert.That(moFishIds.Count,Is.EqualTo(expectedCatches));
                if(expectedCatches==5) CheckMoCompleted(rodOnGrid:false,delivered:false);
                else CheckMoPendingDelivery(expectedCatches,rodOnGrid:false);
            }
        }

        async Task Door(EntityUid door,bool open)
        {
            await Server.WaitAssertion(()=>Assert.That(SComp<DoorComponent>(door).State,Is.EqualTo(open?DoorState.Closed:DoorState.Open)));
            await PressTarget(ContentKeyFunctions.ActivateItemInWorld,door);
            await pump(Pair.SecondsToTicks(.8f));
            await Server.WaitAssertion(()=>
            {
                Assert.That(SComp<DoorComponent>(door).State,Is.EqualTo(open?DoorState.Open:DoorState.Closed));
                Assert.That(SComp<PhysicsComponent>(door).CanCollide,Is.EqualTo(!open));
            });
        }

        async Task ObserveVoluntaryExit()
        {
            // Movement into the original mapped marker starts the actual engine DoAfter.
            var exited=false;
            for(var i=0;i<12 && !exited;i++)
            {
                await pump(Pair.SecondsToTicks(1));
                await Server.WaitAssertion(()=>exited=owner.AttachedEntity==body);
            }
            await Server.WaitAssertion(()=>
            {
                StationOwner();
                Assert.That(SComp<NetpodComponent>(pod).Occupant,Is.Null);
                Assert.That(containers.GetContainer(pod,"netpod-body").ContainedEntities,Is.Empty);
                Assert.That(run.DomainMapUid,Is.EqualTo(domainMap));
                controlled=body;
                movementGrid=grid;
                movementMap=map;
                netControlled=netBody;
                // No loaner prototype may be exported to the actual station map.
            var originals=SEntMan.AllEntityQueryEnumerator<MetaDataComponent, TransformComponent>();
            while(originals.MoveNext(out _,out var meta,out var tx))
                if(meta.EntityPrototype?.ID is ("ArcaneLoneStarLoanerRod" or "ArcaneLoneStarFittedLoanerRod" or "ArcaneMudwaterLoanerRod"))
                    Assert.That(tx.MapUid,Is.Not.EqualTo(map));
            Mark("native mapped voluntary exit returned same original body and card");
            });
            await sync(client);
            await client.WaitAssertion(()=>Assert.That(client.AttachedEntity,Is.EqualTo(ClientEntities().GetEntity(netBody))));
        }

        async Task ReturnToConsole()
        {
            var movable=false;
            for(var i=0;i<12 && !movable;i++)
            {
                await pump(Pair.SecondsToTicks(1));
                await Server.WaitAssertion(()=>movable=SComp<InputMoverComponent>(body).CanMove);
            }
            Assert.That(movable,Is.True,"Actual normal exit paralysis did not clear.");
            var pos=await Position();
            // Prior measured small station pod exit corridor, no coordinate setter.
            Assert.That(pos.X,Is.EqualTo(3.5f).Within(.22f));
            await Key(EngineKeyFunctions.Walk,BoundKeyState.Down);
            try
            {
                if(MathF.Abs(pos.Y-1.5f)>.13f)
                {
                    Assert.That(pos.Y,Is.InRange(-.1f,1.9f));
                    await WalkAxis(1.5f,false);
                }
            }
            finally { await Key(EngineKeyFunctions.Walk,BoundKeyState.Up); }
            await WalkCells([(2,1),(1,1)]);
        }
        void Mark(string label)
        {
            Assert.That(SGameTiming.TimeScale, Is.EqualTo(1f));
            Stage($"{label}: round={ticker.RoundId} elapsed={ticker.RoundDuration().TotalSeconds:F2}s CurTime={SGameTiming.CurTime} tick={SGameTiming.CurTick} scale={SGameTiming.TimeScale} wall={clock.Elapsed.TotalSeconds:F2}s.");
        }
        void Stage(string observation)
        {
            lock(traceWriter)
            {
                Assert.That(++traceLines,Is.LessThanOrEqualTo(512),"Bounded controlled basic payout trace overflow.");
                var line=$"{DateTimeOffset.UtcNow:O} | {traceLines:D3} | {observation}";
                traceWriter.WriteLine(line);
                traceWriter.Flush();
                traceStream.Flush(flushToDisk:true);
                TestContext.Progress.WriteLine(line);
                TestContext.WriteLine(line);
            }
        }
        EntityUid[] ExpectedRuntimeMaps(params EntityUid[] own)
        {
            var otherBoot=first?stages.SecondBoot:stages.FirstBoot;
            if(otherBoot is not {} other)return own;
            if(other.Identity.State==BitrunningServerState.Running)
            {
                Assert.That(other.Identity.DomainMapUid,Is.EqualTo(other.Map));
                Assert.That(other.Identity.DomainGridUid,Is.EqualTo(other.Grid));
                Assert.That(other.Identity.CurrentDomain,Is.EqualTo(MudwaterLoanerRuntimeComponent.Domain));
                Assert.That(other.Identity.ActiveConnections,Is.Empty,
                    "The other genuinely paid run is paused before admission.");
                Assert.That(SEntMan.HasComponent<MapComponent>(other.Map),Is.True);
                Assert.That(SEntMan.HasComponent<BitrunningDomainRuntimeComponent>(other.Map),Is.True);
                Assert.That(SEntMan.Deleted(other.Map),Is.False);
                Assert.That(SComp<TransformComponent>(other.Grid).MapUid,Is.EqualTo(other.Map));
                Assert.That(lifecycle.TryGetRunReceiptProgress(other.Server,out var pendingOther),Is.True);
                Assert.That(pendingOther.RunId,Is.EqualTo(other.RunId));
                Assert.That(pendingOther.Catches,Is.Zero);
                return own.Append(other.Map).ToArray();
            }
            Assert.That(SEntMan.Deleted(other.Map),Is.True);
            Assert.That(other.Identity.DomainMapUid,Is.Null);
            return own;
        }
        HashSet<EntityUid> DomainMaps()
        {
            HashSet<EntityUid> result=[];
            var query=SEntMan.AllEntityQueryEnumerator<BitrunningDomainRuntimeComponent>();
            while(query.MoveNext(out var uid,out _)) result.Add(uid);
            return result;
        }
        async Task Key(BoundKeyFunction key,BoundKeyState state,NetEntity? target=null,ScreenCoordinates screen=default)
        {
            await client.WaitPost(()=>
            {
                var actor=ClientEntities().GetEntity(netControlled);
                var inputManager=client.ResolveDependency<IInputManager>();
                var input=ClientEntities().System<Robust.Client.GameObjects.InputSystem>();
                var cursor=target is { } net?ClientEntities().GetEntity(net):EntityUid.Invalid;
                var coords=ClientEntities().GetComponent<TransformComponent>(target is null?actor:cursor).Coordinates;
                var message=new ClientFullInputCmdMessage(ClientTiming().CurTick,ClientTiming().TickFraction,inputManager.NetworkBindMap.KeyFunctionID(key))
                {State=state,Coordinates=coords,Uid=cursor,ScreenCoordinates=screen};
                input.HandleInputCommand(client.Session,key,message);
            });
        }
        async Task PressTarget(BoundKeyFunction key,EntityUid target)
        {
            NetEntity net=default;
            await Server.WaitAssertion(()=>
            {
                Assert.That(interactions.InRangeUnobstructed(controlled,target),Is.True);
                net=SEntMan.GetNetEntity(target);
            });
            await pump(3);
            await Key(key,BoundKeyState.Down,net);
            try { await pump(3); }
            finally { await Key(key,BoundKeyState.Up,net); }
            await pump(3);
        }
        async Task<Vector2> Position()
        {
            Vector2 actual=default;
            await Server.WaitAssertion(()=>
            {
                Assert.That(owner.AttachedEntity,Is.EqualTo(controlled));
                Assert.That(mobState.IsAlive(controlled),Is.True);
                var tx=SComp<TransformComponent>(controlled);
                Assert.That(tx.MapUid,Is.EqualTo(movementMap));
                Assert.That(tx.Coordinates.EntityId,Is.EqualTo(movementGrid));
                Assert.That(SComp<InputMoverComponent>(controlled).CanMove,Is.True);
                actual=tx.Coordinates.Position;
            });
            return actual;
        }
        static void CheckAt(Vector2 actual,int x,int y)
        {
            Assert.That(actual.X,Is.EqualTo(x+.5f).Within(.13f));
            Assert.That(actual.Y,Is.EqualTo(y+.5f).Within(.13f));
        }
        async Task WalkAxis(float goal,bool horizontal)
        {
            var pos=await Position();
            var lateral=horizontal?pos.Y:pos.X;
            for(var attempt=0;attempt<64;attempt++)
            {
                pos=await Position();
                var delta=goal-(horizontal?pos.X:pos.Y);
                if(MathF.Abs(delta)<=.13f)
                {
                    Assert.That(horizontal?pos.Y:pos.X,Is.EqualTo(lateral).Within(.20f));
                    return;
                }
                BoundKeyFunction key=horizontal?(delta>0?EngineKeyFunctions.MoveRight:EngineKeyFunctions.MoveLeft):
                    (delta>0?EngineKeyFunctions.MoveUp:EngineKeyFunctions.MoveDown);
                await Key(key,BoundKeyState.Down);
                try { await pump(MathF.Abs(delta)>.40f?5:1); }
                finally { await Key(key,BoundKeyState.Up); }
                await pump(5);
            }
            Assert.Fail($"Native authored station walking did not reach coordinate {goal} (horizontal={horizontal}); last {pos}.");
        }
    }
}
