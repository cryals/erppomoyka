// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using Content.Shared.Movement.Pulling.Components;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Content.Arcane.Client.Bitrunning.UI;
using Content.Arcane.Client.Fishing;
using Content.Arcane.Common.Input;
using Content.Arcane.Common.Bitrunning.Components;
using Content.Arcane.Server.Bitrunning.Components;
using Content.Arcane.Server.Bitrunning.Systems;
using Content.Arcane.Server.Fishing;
using Content.Arcane.Server.Fishing.Workbench;
using Content.Arcane.Shared.Bitrunning;
using Content.Arcane.Shared.Bitrunning.Components;
using Content.Arcane.Shared.Bitrunning.Systems;
using Content.Arcane.Shared.Fishing;
using Content.Client.Gameplay;
using Content.Client.Interaction;
using Content.Goobstation.Shared.Fishing.Components;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Pair;
using Content.Server.Atmos.EntitySystems;
using Content.Server.GameTicking;
using Content.Server.Power.Components;
using Content.Server.Power.EntitySystems;
using Content.Server.Station.Systems;
using Content.Server.Construction.Components;
using Content.Shared.Construction.Components;
using Content.Shared.ActionBlocker;
using Content.Shared.Actions;
using Content.Shared.Actions.Components;
using Content.Shared.Bed.Components;
using Content.Shared.Decals;
using Content.Shared.Atmos;
using Content.Shared.DeviceLinking;
using Content.Shared.DoAfter;
using Content.Shared.Doors.Components;
using Content.Shared.GameTicking;
using Content.Shared.Gravity;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Input;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Item;
using Content.Shared.Light.Components;
using Content.Shared.Mind;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Sound.Components;
using Content.Shared.Movement.Components;
using Content.Shared.Power.Components;
using Content.Shared.Power.EntitySystems;
using Content.Shared.Storage;
using Content.Shared.Storage.Components;
using Content.Shared.StatusEffectNew;
using Content.Shared.Throwing;
using Content.Shared.Station.Components;
using Content.Shared.Station;
using Content.Shared.Verbs;
using Content.Client.Verbs;
using Content.Arcane.Shared.Bitrunning.Prototypes;
using Robust.Client.Input;
using Robust.Client.State;
using Robust.Client.Timing;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Server.Player;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Components;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.ContentPack;
using Robust.Shared.EntitySerialization.Components;
using Robust.Shared.Enums;
using Robust.Shared.GameObjects;
using Robust.Shared.Input;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Physics.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Spawners;
using Robust.Shared.Utility;
using Robust.UnitTesting;
using Robust.UnitTesting.Pool;
using YamlDotNet.RepresentationModel;

namespace Content.IntegrationTests.Tests._Arcane.Fishing;

[NonParallelizable]
public sealed partial class PublicEmeraldDockNativeTest : GameTest
{
    private const string PublicDomain="EmeraldLake";
    // One connected client spans both Texas funding runs and paid Emerald; do not reset pacing between phases.
    private TimeSpan? _lastNativeDirectionReleasedReal;
    private int _nativeDirectionPaceChecks;
    public override PoolSettings PoolSettings => new()
    {
        Connected = true, InLobby = true, DummyTicker = false, Fresh = true, Destructive = true,
        Map = PoolManager.TestMap,
    };

    private sealed class Runner(RobustIntegrationTest.ClientIntegrationInstance client, ICommonSession session,
        EntityUid body, EntityUid mind, EntityUid card, EntityUid pod, NetEntity netBody)
    {
        internal readonly RobustIntegrationTest.ClientIntegrationInstance Client = client;
        internal readonly ICommonSession Session = session;
        internal readonly EntityUid Body = body, Mind = mind, Card = card, Pod = pod;
        internal readonly NetEntity NetBody = netBody;
        internal EntityUid Avatar;
        internal NetEntity NetAvatar;
        internal PrivateEmeraldE3LeaseAdmissionSnapshot Admission;
        internal bool InDomain;
        internal EntityUid Controlled => InDomain ? Avatar : Body;
        internal NetEntity NetControlled => InDomain ? NetAvatar : NetBody;
    }
    [Test]
    public async Task EarnedTexasTwiceThenPaidEmeraldSixPhysicalCatchesDeliveryAndMappedReentry()
    {
        _lastNativeDirectionReleasedReal=null;
        _nativeDirectionPaceChecks=0;
        try
        {
            var sameStation=await EarnTwoTexasRuns();
            await PlayEmerald(sameStation);
        }
        finally
        {
            await Client.WaitPost(()=>Client.ResolveDependency<IInputManager>().ReleaseAllKeys());
            var ticker=SEntMan.System<ServerGameTicker>();
            if(ticker.RunLevel==GameRunLevel.InRound) await Server.WaitPost(()=>ticker.RestartRound());
        }
    }

    private async Task PlayEmerald(FundedStation funding)
    {
        var ticker=SEntMan.System<ServerGameTicker>();
        var maps=SEntMan.System<SharedMapSystem>();
        var stations=SEntMan.System<ServerStationSystem>();
        var minds=SEntMan.System<SharedMindSystem>();
        var accounts=SEntMan.System<BitrunningPointsSystem>();
        var inventory=SEntMan.System<InventorySystem>();
        var batteries=SEntMan.System<BatterySystem>();
        var mobState=SEntMan.System<MobStateSystem>();
        var interactions=SEntMan.System<SharedInteractionSystem>();
        var ui=SEntMan.System<SharedUserInterfaceSystem>();
        var hands=SEntMan.System<SharedHandsSystem>();
        var containers=SEntMan.System<SharedContainerSystem>();
        var transform=SEntMan.System<SharedTransformSystem>();
        var cycle=SEntMan.System<FloatCycleSystem>();
        var baitSlots=SEntMan.System<FishingBaitSlotSystem>();
        var waters=SEntMan.System<SharedFishingWaterSystem>();

        var owner=ServerSession!;
        var (body,mind,card,station,grid,map,console,server,byteforge,pod,gravityGenerator,netBody,netConsole,netServer,apcs,cables,earnedNp,earnedPoints,pulseBefore,paidCrates)=funding;
        var first=new Runner(Client,owner,body,mind,card,pod,netBody);
        EntityUid domainMap=default,domainGrid=default,eastRack=default,baitBox=default,rod=default;
        EntityUid south=default,east=default,divider=default,originalStartUid=default;
        EntityUid? stationReward=null;
        HashSet<EntityUid> stationContents=[];
        int? awardPoints=null; uint? awardNp=null;
        InteractionVerb? staleRackOffer=null;
        ActionComponent originalStart=null!;
        NetEntity originalStartNet=default;
        HashSet<EntityUid> allFinalFish=[],allSpent=[];
        HashSet<uint> nonces=[];
        Dictionary<EntityUid,PrivateEmeraldE3LeaseItemSnapshot> originals=new();
        QuantumServerComponent run=null!;
        PublicEmeraldDockResources.ReadOnlyRoster roster=null!;
        var lease=SEntMan.System<PrivateEmeraldE3LeaseSystem>();
        var generic=SEntMan.System<VerifiedCatchPublicationProbeSystem>();
        var lifecycle=SEntMan.System<FishingResearchLifecycleSystem>();
        long requestId=0;
        await Server.WaitAssertion(()=>
        {
            run=SComp<QuantumServerComponent>(server);
            PublicEmeraldDockResources.AssertMapResource(Server.ResolveDependency<IResourceManager>());
            Assert.That(run.Points,Is.EqualTo(2)); Assert.That(earnedPoints,Is.EqualTo(2));
            Assert.That(run.ScannerTier,Is.EqualTo(1));
            Assert.That(AccountPoints(),Is.EqualTo(earnedNp));
            Assert.That(StationRewardCrates(),Is.EquivalentTo(paidCrates.Keys));
            StationOwner();
            generic.Arm(body); // Clear the passive Texas witness probe before the new run.
        });
        // Same already-earned two points, no extra TX run and no direct launch or fake funding.
        // Set the actual native forge receiver's disabled prerequisite, not its Powered field.
        await RejectUnpoweredForgeBeforePaidDeployment();
        // Use the real native Fishing category/control, not a direct restart, pointer packet to server,
        // fake balance or InvokeOnPressed. The visible affordable button must submit the native BUI request.
        await ClickCanonicalPaidDeployment(netConsole);
        await Pump(20);
        await Pair.RunUntilSynced();
        await Server.WaitAssertion(()=>
        {
            StationOwner();
            Assert.That(run.State,Is.EqualTo(BitrunningServerState.Running));
            Assert.That(run.CurrentDomain,Is.EqualTo(PublicDomain));
            Assert.That(run.ActiveConnections,Is.Empty);
            Assert.That(run.WasRandomizedRun,Is.False);
            domainMap=run.DomainMapUid!.Value;domainGrid=run.DomainGridUid!.Value;
            Assert.That(DomainMaps(),Is.EquivalentTo(new[]{domainMap}));
            // The very same actual owned clock/environment used by canonical gameplay must match
            // the NY model, and differ from the independently running TX regional clock by one hour.
            var environment=SEntMan.System<Content.Arcane.Server.Fishing.Weather.FishingMapEnvironmentSystem>();
            var weather=SEntMan.System<Content.Arcane.Server.Fishing.Weather.FishingWeatherSystem>();
            Assert.That(environment.TryGetConditions(SComp<MapComponent>(domainMap).MapId,out var ny),Is.True);
            Assert.That(weather.TryGetCurrent("EmeraldLake",out var nyModel),Is.True);
            Assert.That(ny,Is.EqualTo(nyModel));
            Assert.That(weather.TryGetCurrent("LoneStarLake",out var tx),Is.True);
            Assert.That((ny.LocalTime.Day-tx.LocalTime.Day)*1440d+ny.LocalTime.MinuteOfDay-tx.LocalTime.MinuteOfDay,
                Is.EqualTo(60d).Within(1e-6));
            roster=PublicEmeraldDockResources.Inspect(SEntMan,domainMap,domainGrid);
            foreach(var item in roster.Rods.Concat(roster.Parts).Concat(roster.Portions))
            {
                Assert.That(lease.TryReadItem(item,out var snapshot),Is.True);
                Assert.That(snapshot.Item,Is.EqualTo(item));
                Assert.That(snapshot.State,Is.EqualTo(PrivateEmeraldE3LeaseState.Available));
                Assert.That(snapshot.Owner,Is.Null);
                Assert.That(snapshot.Admission,Is.Null);
                originals.Add(item,snapshot);
            }
            Assert.That(originals,Has.Count.EqualTo(48));
            Assert.That(originals.Values.Select(x=>x.Generation).Distinct().Count(),Is.EqualTo(1));
            eastRack=roster.Racks[1];baitBox=roster.BaitBox;
            rod=containers.GetContainer(eastRack,"emerald-rod-1").ContainedEntities.Single();
            Assert.That(roster.Rods,Does.Contain(rod));
            originalStartUid=SComp<FishingRodComponent>(rod).ThrowLureActionEntity!.Value;
            originalStart=SComp<ActionComponent>(originalStartUid);
            originalStartNet=SEntMan.GetNetEntity(originalStartUid);
            Assert.That(SComp<MetaDataComponent>(originalStartUid).EntityPrototype?.ID,Is.EqualTo("ActionStartFishing"));
            Assert.That(originalStart.UseDelay,Is.EqualTo(TimeSpan.FromSeconds(2.5)));
            south=DomainAt("WoodDoor",5.5f,26.5f);
            east=DomainAt("WoodDoor",8.5f,29.5f);
            divider=DomainAt("WoodDoor",5.5f,31.5f);
            Assert.That(FishOnMap(domainMap),Is.Empty);
            CheckPublicEconomy();
            ReadProgress(0,0);
            Mark($"native canonical Emerald ColdBoot: 48 physical stock, 603 closed cells, 2 targets+2 transit, rod={rod}, no fish or cache");
        });
        await CloseConsole(first);
        await WalkCells(first,[(2,1),(3,1)]);
        await EnterPod(first);
        await Client.WaitAssertion(()=>
        {
            var input=Client.ResolveDependency<IInputManager>();
            Assert.That(input.TryGetKeyBinding(ContentKeyFunctions.UseItemInHand,out var z),Is.True);
            Assert.That(z!.BaseKey,Is.EqualTo(Keyboard.Key.Z));
            Assert.That(input.TryGetKeyBinding(ArcaneKeyFunctions.FishingPull,out var up),Is.True);
            Assert.That(up!.BaseKey,Is.EqualTo(Keyboard.Key.PageUp));
            Assert.That(up.Mod1,Is.EqualTo(Keyboard.Key.Control));
            Assert.That(input.TryGetKeyBinding(ArcaneKeyFunctions.FishingRelease,out var down),Is.True);
            Assert.That(down!.BaseKey,Is.EqualTo(Keyboard.Key.PageDown));
            Assert.That(down.Mod1,Is.EqualTo(Keyboard.Key.Control));
        });

        await Server.WaitAssertion(()=>generic.Arm(first.Avatar));
        await Take(eastRack,rod);
        await WalkCells(first,[(6,29),(5,29),(5,28),(4,28),(3,28)]);
        EntityUid portion=default;
        EntityUid? firstCache=null;
        int caught=0,spent=0,landed=0;
        // Each miss/escape is real. No replacement bait, no artificial selection, no guarantee.
        for(var attempt=0;attempt<24 && caught<5;attempt++)
        {
            if(!portion.IsValid())
            {
                await Server.WaitAssertion(()=>portion=roster.Portions.FirstOrDefault(x=>!allSpent.Contains(x)));
                if(!portion.IsValid())break;
                await Take(baitBox,portion);
                await EnsureActive(first,rod);
                if(attempt==0)
                {
                    // Same exact original UID, real native transfer both ways. A stale network
                    // offer must no longer match the regenerated verb after native revisions change.
                    var staleLoad=await Mount(portion,true);
                    var staleUnload=await Mount(portion,false);
                    await RejectOldMountOffer(portion,true,staleLoad);
                    await Mount(portion,true);
                    await RejectOldMountOffer(portion,false,staleUnload);
                }
                else await Mount(portion,true);
                await GoToStand();
            }
            // Every rejected transport leaves the exact original bait in the same slot.
            if(attempt==0)
            {
                await RejectCast(17.5f,25.5f,portion,"post-bite transit is not a cast target");
                await RejectCast(18.5f,26.5f,portion,"unchanged closed water is not a cast target");
                FishingBaitSlotState beforeRecall=default;
                PrivateEmeraldE3LeaseItemSnapshot originalBeforeRecall=default;
                await Server.WaitAssertion(()=>
                {
                    Assert.That(baitSlots.TryReadSlotState(rod,out beforeRecall),Is.True);
                    Assert.That(lease.TryReadItem(portion,out originalBeforeRecall),Is.True);
                });
                var before=await Cast(18.5f,25.5f);
                ActionCooldown retained=default;
                await Server.WaitAssertion(()=>retained=originalStart.Cooldown!.Value);
                await Recall();
                await Server.WaitAssertion(()=>
                {
                    Assert.That(SEntMan.Deleted(before.Lure),Is.True);
                    AssertMounted(portion);
                    Assert.That(baitSlots.TryReadSlotState(rod,out var afterRecall) && afterRecall==beforeRecall,Is.True);
                    Assert.That(lease.TryReadItem(portion,out var afterStock) && afterStock==originalBeforeRecall,Is.True);
                    ReadProgress(0,0);
                    Assert.That(FishOnMap(domainMap),Is.Empty);
                    Mark("actual early recall left initial original bait unconsumed");
                });
                await RejectImmediateRecastAfterRecall(portion,retained);
            }
            var result=await CatchAttempt(portion);
            if(result.Consumed)
            {
                spent++;
                Assert.That(allSpent.Add(portion),Is.True);
                await Server.WaitAssertion(()=>Assert.That(SEntMan.Deleted(portion),Is.True));
                portion=default;
            }
            if(result.Fish is {} fish)
            {
                landed++;
                caught++;
                Assert.That(allFinalFish.Add(fish),Is.True);
            }
            await Server.WaitAssertion(()=>
            {
                var cache=ReadProgress(caught,spent);
                CheckPublicEconomy();
                Assert.That(FishOnMap(domainMap),Is.EquivalentTo(allFinalFish));
                Assert.That(roster.Portions.Where(x=>SEntMan.Deleted(x)),Is.EquivalentTo(allSpent));
                if(caught==5) firstCache=cache;
                Mark($"physical attempts={attempt+1}, landed={landed}, spent={spent}, remaining originals={12-spent}, fish={result.Fish}, cache={cache}");
            });
            if(caught==5)break;
            if(!portion.IsValid())
            {
                await RejectEmptyHook();
                await BackToCrate();
            }
        }
        Assert.That(caught,Is.EqualTo(5),$"INCOMPLETE actual native E3: landed={landed}, spent={spent}/12, no forced fish or replenishment.");
        Assert.That(firstCache,Is.Not.Null,"Five genuine final fish are not enough unless the exact public cache exists.");
        // A sixth actual catch when stock remained at completion must not create another token.
        // Bounded natural retry on that same original if it retired before a nibble. No refill.
        var hadBaitForSixth=spent<12;
        if(hadBaitForSixth)
        {
            await BackToCrate();
            for(var attempt=0;attempt<24 && spent<12 && landed==5;attempt++)
            {
                if(!portion.IsValid())
                {
                    await Server.WaitAssertion(()=>portion=roster.Portions.First(x=>!allSpent.Contains(x)));
                    await Take(baitBox,portion);
                    await EnsureActive(first,rod);
                    await Mount(portion,true);
                    await GoToStand();
                }
                var result=await CatchAttempt(portion);
                if(!result.Consumed)
                {
                    await Server.WaitAssertion(()=>AssertMounted(portion));
                    continue;
                }
                spent++;
                Assert.That(allSpent.Add(portion),Is.True);
                portion=default;
                if(result.Fish is {} extra)
                {
                    landed++;
                    Assert.That(allFinalFish.Add(extra),Is.True);
                }
                await Server.WaitAssertion(()=>
                {
                    Assert.That(ReadProgress(5,spent),Is.EqualTo(firstCache));
                    Assert.That(FishOnMap(domainMap),Is.EquivalentTo(allFinalFish));
                    CheckPublicEconomy();
                });
                if(landed==5)await BackToCrate();
            }
            if(portion.IsValid())
            {
                await BackToCrate();
                await Mount(portion,false);
                await Return(baitBox,portion);
                portion=default;
            }
            Assert.That(landed,Is.EqualTo(6),"INCOMPLETE sixth-catch no-duplicate proof: actual remaining original bait did not produce another final fish in the bounded attempts.");
        }
        else
        {
            Mark("All twelve originals consumed to reach five; sixth requires another actual run, not a refill.");
        }

        Assert.That(hadBaitForSixth && landed==6,Is.True,
            "The public sixth-catch no-duplicate proof is incomplete; never refill the twelve portions.");
        await Server.WaitAssertion(()=>
        {
            Assert.That(ReadProgress(5,spent),Is.EqualTo(firstCache));
            Assert.That(landed,Is.InRange(5,6));
            Assert.That(FishOnMap(domainMap),Is.EquivalentTo(allFinalFish));
            CheckPublicEconomy();
        });
        // Preserve the actual consumed original ledger and final witnesses across native departure.
        // Available/Held material may retire; a physically consumed original cannot lose its historical owner,
        // admission, revision, or be counted again simply because the same body returns to station.
        PrivateEmeraldE3LeaseItemSnapshot[] spentBeforeExit=[];
        PrivateEmeraldE3FinalCatch[] finalBeforeExit=[];
        await Server.WaitAssertion(()=>
        {
            Assert.That(lease.TryReadE3PortionLedger(server,out var ledger),Is.True);
            spentBeforeExit=ledger.Where(x=>x.State==PrivateEmeraldE3LeaseState.Spent).ToArray();
            Assert.That(spentBeforeExit.Select(x=>x.Item),Is.EquivalentTo(allSpent));
            Assert.That(lease.TryReadE3Final(server,out finalBeforeExit),Is.True);
            Assert.That(finalBeforeExit.Select(x=>x.Fish),Is.EquivalentTo(allFinalFish));
            Assert.That(ReadProgress(5,spent),Is.EqualTo(firstCache));
        });
        // Actual route from current dry position to the native exit; no teleport or direct disconnect.

        // Leave the original rod physically in its authored rack before either mapped exit.
        if (MathF.Abs((await Position(first)).X-14.5f)<.2f) await BackToCrate();
        CheckAt(await Position(first),3,28);
        await WalkCells(first,[(4,28),(5,28),(5,29),(6,29),(7,29)]);
        await Return(eastRack,rod);
        // Keep the offer valid at acquisition: it should be rejected solely because this admission ends.
        staleRackOffer=await FindHolderOffer(eastRack,rod,true);
        var admissionBefore=first.Admission; var originalAvatar=first.Avatar;
        await WalkCells(first,[(6,29),(5,29),(5,28)]);
        await DeliverAtDock(firstCache!.Value);
        await WalkCells(first,[(5,29),(5,30)]);
        await OpenDoor(divider);
        await WalkCells(first,[(5,31),(5,32),(5,33),(5,34)]);
        await ObserveVoluntaryExit(first);
        await Server.WaitAssertion(()=>
        {
            CheckPublicEconomy();
            Assert.That(run.ActiveConnections,Is.Empty);
            Assert.That(lease.TryReadE3PortionLedger(server,out var afterLedger),Is.True);
            Assert.That(afterLedger.Where(x=>x.State==PrivateEmeraldE3LeaseState.Spent),Is.EquivalentTo(spentBeforeExit));
            Assert.That(lease.TryReadE3Final(server,out var afterFinal),Is.True);
            Assert.That(afterFinal,Is.EquivalentTo(finalBeforeExit));
            Assert.That(ReadProgress(5,spent),Is.EqualTo(firstCache));
            Assert.That(SComp<TransformComponent>(rod).MapUid,Is.EqualTo(domainMap));
            Assert.That(containers.GetContainer(eastRack,"emerald-rod-1").Contains(rod),Is.True);
            Assert.That(hands.IsHolding(body,rod) || roster.Portions.Any(uid=>hands.IsHolding(body,uid))
                || allFinalFish.Any(uid=>hands.IsHolding(body,uid)),Is.False);
        });
        // The native exit leaves the original body near its own pod; no coordinate substitution.
        first.Avatar=default; first.Admission=default;
        await EnterPod(first);
        await Server.WaitAssertion(()=>
        {
            Assert.That(first.Avatar,Is.EqualTo(originalAvatar));
            Assert.That(first.Admission.Generation,Is.EqualTo(admissionBefore.Generation));
            Assert.That(first.Admission.Admission,Is.Not.EqualTo(admissionBefore.Admission));
            CheckPublicEconomy();
        });
        // A kept shell re-enters at its actual old position (the exit), not the freshly authored spawn.
        var reentry=await Position(first);
        if (MathF.Abs(reentry.X-7.5f)<.14f && MathF.Abs(reentry.Y-29.5f)<.14f) { /* Fresh spawn reposition. */ }
        else
        {
            CheckAt(reentry,5,34);
            await WalkCells(first,[(5,33),(5,32)]);
            await OpenDoor(divider);
            await WalkCells(first,[(5,31),(5,30),(5,29),(6,29),(7,29)]);
        }
        var fresh=await FindHolderOffer(eastRack,rod,true);
        Assert.That(fresh.IconEntity,Is.EqualTo(staleRackOffer.IconEntity));
        Assert.That(fresh.Text,Is.EqualTo(staleRackOffer.Text));
        Assert.That(fresh.Priority,Is.GreaterThan(staleRackOffer.Priority));
        PrivateEmeraldE3LeaseItemSnapshot oldRack=default;
        await Server.WaitAssertion(()=>Assert.That(lease.TryReadItem(rod,out oldRack),Is.True));
        await Execute(eastRack,staleRackOffer);
        await Server.WaitAssertion(()=>
        {
            Assert.That(lease.TryReadItem(rod,out var unchanged) && unchanged==oldRack,Is.True);
            Assert.That(containers.GetContainer(eastRack,"emerald-rod-1").Contains(rod),Is.True);
            Assert.That(hands.IsHolding(first.Avatar,rod),Is.False);
            CheckPublicEconomy();
        });
        await WalkCells(first,[(6,29),(5,29),(5,30)]);
        await OpenDoor(divider);
        await WalkCells(first,[(5,31),(5,32),(5,33),(5,34)]);
        await ObserveVoluntaryExit(first);
        // The original actor walks back to its own console after the real mapped exit.
        _=await Position(first);
        // Use the ordinary walker one axis at a time; it does not relocate the player and checks map and mind.
        await Key(first,EngineKeyFunctions.Walk,BoundKeyState.Down);
        try { await WalkAxis(first,1.5f,false); await WalkAxis(first,1.5f,true); }
        finally { await Key(first,EngineKeyFunctions.Walk,BoundKeyState.Up); }
        await OpenConsole(first); CheckAt(await Position(first),1,1);
        await Client.WaitPost(()=>CEntMan.System<SharedUserInterfaceSystem>().ClientSendUiMessage(
            CEntMan.GetEntity(netConsole),QuantumConsoleUiKey.Key,new QuantumConsoleStopDomainMessage()));
        await Pump(20); await Pair.RunUntilSynced();
        await Server.WaitAssertion(()=>
        {
            StationOwner(); Assert.That(run.State,Is.EqualTo(BitrunningServerState.CoolingDown));
            Assert.That(run.DomainMapUid,Is.Null); Assert.That(run.DomainGridUid,Is.Null);
            Assert.That(SEntMan.Deleted(domainMap) && SEntMan.Deleted(domainGrid),Is.True);
            Assert.That(originals.Keys.Concat(allFinalFish).All(SEntMan.Deleted),Is.True);
            Assert.That(SEntMan.Deleted(firstCache.Value),Is.True);
            Assert.That(lease.TryReadPublicReceipt(server,out _),Is.False);
            VerifyStationRewards(); NoGenericProgress();
            Assert.That(run.Points,Is.EqualTo(awardPoints));
            Assert.That(AccountPoints(),Is.EqualTo(awardNp));
            Mark($"actual three-map runs: earned {earnedPoints} from two five-fish Texas caches; public Emerald paid two, landed {landed}, consumed {spent} of twelve, token={firstCache}, physical delivery={stationReward}; mapped return twice, normal Stop");
        });

        async Task RejectUnpoweredForgeBeforePaidDeployment()
        {
            var power=SEntMan.System<SharedPowerReceiverSystem>();
            object? ready=null,podState=null;
            ByteforgeComponent forgeComponent=null!;
            NetpodComponent podComponent=null!;
            BitrunningPointsComponent accountComponent=null!;
            HashSet<EntityUid> mapRoots=[],runtime=[],stock=[],holders=[],domainMarkers=[],environments=[],gear=[],granted=[];
            string refusal=null!;
            // Freeze actual state from the two completed TX runs, not a guessed fresh-round default.
            object ReadyFields() => (run.State,run.CurrentDomain,run.DomainMapUid,run.DomainGridUid,
                run.Points,run.ScannerTier,run.CooldownEndTime,run.DomainStartTime,run.ObjectivePoints,
                run.NextSatiationProgressTime,run.ObjectiveType,run.ObjectiveGoal,run.ObjectiveCompleted,
                run.CompletionLootDelivered,run.AllowDiskModifications,run.AllowProfileLoad,
                run.WasRandomizedRun,run.ExitCoordinates,run.GoalCoordinates,run.CacheCoordinates,
                run.HasExplicitCacheMarker,run.SpawnCoordinates,run.LinkedByteforge,
                run.CompletionRewardCachePrototype,run.RewardCachePrototype,run.DeliveryPeacefulLootTable);
            object PodFields() => (podComponent.Occupant,podComponent.Avatar,podComponent.DeployedAvatar,podComponent.LinkedServer);
            HashSet<EntityUid> WithComponent<T>() where T : IComponent
            {
                HashSet<EntityUid> found=[];
                var query=SEntMan.AllEntityQueryEnumerator<T>();
                while(query.MoveNext(out var uid,out _)) found.Add(uid);
                return found;
            }
            HashSet<EntityUid> CanonicalGear()
            {
                HashSet<EntityUid> found=[];
                var query=SEntMan.AllEntityQueryEnumerator<MetaDataComponent>();
                while(query.MoveNext(out var uid,out var meta))
                {
                    if(meta.EntityPrototype?.ID is not { } id) continue;
                    if(id.StartsWith("ArcaneEmerald",StringComparison.Ordinal) ||
                        id is "ArcaneFishingTackleHookOctopus1" or "ArcaneFishingBaitSmallMinnows")
                        found.Add(uid);
                }
                return found;
            }
            await Server.WaitAssertion(()=>
            {
                StationOwner();
                Assert.That(run.State,Is.EqualTo(BitrunningServerState.Ready));
                Assert.That(run.Points,Is.EqualTo(2)); Assert.That(run.ActiveConnections,Is.Empty);
                Assert.That(run.LinkedByteforge,Is.EqualTo(byteforge));
                forgeComponent=SComp<ByteforgeComponent>(byteforge);
                Assert.That(forgeComponent.LinkedServer,Is.EqualTo(server));
                podComponent=SComp<NetpodComponent>(pod);
                accountComponent=accounts.GetPointComp(body)!.Value.Comp!;
                Assert.That(accountComponent,Is.Not.Null);
                Assert.That(power.IsPowered(server) && power.IsPowered(console) && power.IsPowered(byteforge),Is.True);
                Assert.That(SComp<ApcPowerReceiverComponent>(byteforge).PowerDisabled,Is.False);
                ready=ReadyFields(); podState=PodFields(); granted=run.GrantedItemDisks.ToHashSet();
                mapRoots=WithComponent<MapComponent>(); runtime=DomainMaps();
                stock=WithComponent<PrivateEmeraldE3StockComponent>();
                holders=WithComponent<PrivateEmeraldE3LeaseHolderComponent>();
                domainMarkers=WithComponent<PrivateEmeraldE3LeaseMapComponent>();
                environments=WithComponent<Content.Arcane.Server.Fishing.Weather.FishingMapEnvironmentComponent>();
                gear=CanonicalGear();
                Assert.That(runtime,Is.Empty); Assert.That(stock,Is.Empty); Assert.That(holders,Is.Empty);
                Assert.That(domainMarkers,Is.Empty); Assert.That(environments,Is.Empty); Assert.That(gear,Is.Empty);
                refusal=Loc.GetString("bitrunning-ui-deploy-refused");
            });
            async Task WaitForgePower(bool powered)
            {
                var readyPower=false;
                for(var i=0;i<40 && !readyPower;i++)
                {
                    await Pump(8);
                    await Server.WaitAssertion(()=>readyPower=power.IsPowered(byteforge)==powered &&
                        SComp<ApcPowerReceiverComponent>(byteforge).Powered==powered &&
                        power.IsPowered(server) && power.IsPowered(console));
                }
                Assert.That(readyPower,Is.True,"Actual forge receiver did not reach requested state while server/console stay powered.");
            }
            void AssertExactNoBoot(bool forgePowered)
            {
                StationOwner(expectForgePowered:forgePowered);
                Assert.That(SComp<QuantumServerComponent>(server),Is.SameAs(run));
                Assert.That(ReadyFields(),Is.EqualTo(ready));
                Assert.That(run.ActiveConnections,Is.Empty); Assert.That(run.GrantedItemDisks,Is.EquivalentTo(granted));
                Assert.That(SComp<NetpodComponent>(pod),Is.SameAs(podComponent));
                Assert.That(PodFields(),Is.EqualTo(podState));
                Assert.That(SComp<ByteforgeComponent>(byteforge),Is.SameAs(forgeComponent));
                Assert.That(forgeComponent.LinkedServer,Is.EqualTo(server));
                Assert.That(accounts.GetPointComp(body)!.Value.Comp,Is.SameAs(accountComponent));
                Assert.That(AccountPoints(),Is.EqualTo(earnedNp));
                Assert.That(WithComponent<MapComponent>(),Is.EquivalentTo(mapRoots));
                Assert.That(DomainMaps(),Is.EquivalentTo(runtime));
                Assert.That(WithComponent<PrivateEmeraldE3StockComponent>(),Is.EquivalentTo(stock));
                Assert.That(WithComponent<PrivateEmeraldE3LeaseHolderComponent>(),Is.EquivalentTo(holders));
                Assert.That(WithComponent<PrivateEmeraldE3LeaseMapComponent>(),Is.EquivalentTo(domainMarkers));
                Assert.That(WithComponent<Content.Arcane.Server.Fishing.Weather.FishingMapEnvironmentComponent>(),Is.EquivalentTo(environments));
                Assert.That(CanonicalGear(),Is.EquivalentTo(gear));
                Assert.That(lease.TryReadPublicReceipt(server,out _),Is.False);
                Assert.That(lease.TryReadE3Progress(server,out _,out _,out _,out _),Is.False);
                VerifyStationRewards(); NoGenericProgress();
            }
            await Client.WaitPost(()=>CEntMan.System<MudwaterNoIdPayoutPopupProbeSystem>().Arm(netConsole));
            try
            {
                await Server.WaitPost(()=>power.SetPowerDisabled(byteforge,true));
                await WaitForgePower(false);
                // The normal UI availability is intentionally lightweight; an earned affordable,
                // hit-tested launch reaches the authoritative native binder and must be refused.
                await ClickCanonicalPaidDeployment(netConsole);
                await Pump(20);
                await Pair.RunUntilSynced();
                await Client.WaitAssertion(()=>Assert.That(
                    CEntMan.System<MudwaterNoIdPayoutPopupProbeSystem>().Messages,
                    Is.EqualTo(new[]{(netConsole,refusal)}),"The actual enabled button must elicit one native refusal."));
                await Server.WaitAssertion(()=>
                {
                    Assert.That(SComp<ApcPowerReceiverComponent>(byteforge).PowerDisabled,Is.True);
                    Assert.That(power.IsPowered(byteforge),Is.False);
                    AssertExactNoBoot(false);
                    Mark("earned-two canonical launch refused by native unpowered linked forge; exact Ready snapshot/balance, original account, map/stock roster, rewards and pulse unchanged");
                });
            }
            finally
            {
                await Server.WaitPost(()=>power.SetPowerDisabled(byteforge,false));
                await WaitForgePower(true);
                await Client.WaitPost(()=>CEntMan.System<MudwaterNoIdPayoutPopupProbeSystem>().Disarm());
            }
            await Server.WaitAssertion(()=>AssertExactNoBoot(true));
        }

        void NoGenericProgress()
        {
            Assert.That(generic.Observed,Is.Empty);
            Assert.That(lifecycle.TryGetStationRunReceipts(station,out var history),Is.True);
            Assert.That(history,Is.Empty);
            Assert.That(lifecycle.TryGetRunReceiptProgress(server,out _),Is.False);
        }
        void VerifyStationRewards()
        {
            foreach(var (orig,contents) in paidCrates)
                Assert.That(SComp<EntityStorageComponent>(orig).Contents.ContainedEntities,Is.EquivalentTo(contents));
            var expected=paidCrates.Keys.ToHashSet();
            if(stationReward is {} crate)
            {
                Assert.That(expected.Add(crate),Is.True);
                Assert.That(SComp<EntityStorageComponent>(crate).Contents.ContainedEntities,Is.EquivalentTo(stationContents));
            }
            Assert.That(StationRewardCrates(),Is.EquivalentTo(expected));
            Assert.That(SComp<ByteforgeComponent>(byteforge).VisualPulseSerial,Is.EqualTo(pulseBefore+(stationReward.HasValue?1:0)));
        }
        void CheckPublicEconomy()
        {
            Assert.That(lease.TryReadPublicReceipt(server,out var p),Is.True);
            Assert.That(p.FinalFailed,Is.False);
            Assert.That(p.Generation,Is.EqualTo(originals[rod].Generation));
            Assert.That(p.Map,Is.EqualTo(domainMap)); Assert.That(p.Grid,Is.EqualTo(domainGrid));
            Assert.That(p.Forge,Is.EqualTo(byteforge));
            Assert.That(run.ObjectiveType,Is.EqualTo(BitrunningObjectiveType.CatchFish));
            Assert.That(run.ObjectiveGoal,Is.EqualTo(5));
            Assert.That(run.ObjectivePoints,Is.EqualTo(p.Credited));
            Assert.That(run.ObjectiveCompleted,Is.EqualTo(p.Credited==5));
            if(p.Credited<5)
            {
                Assert.That(p.Token,Is.Null); Assert.That(p.CompletedServerPoints,Is.Null);
                Assert.That(run.Points,Is.Zero); Assert.That(AccountPoints(),Is.EqualTo(earnedNp));
            }
            else
            {
                if(awardPoints==null)
                {
                    Assert.That(first.InDomain,Is.True);
                    var multiplier=1f+run.QualityBonus+(SComp<AvatarConnectionComponent>(first.Avatar).NoHit ? .4f : 0f);
                    awardPoints=(int)MathF.Round(2*multiplier); awardNp=earnedNp+(uint)MathF.Round(60*multiplier);
                }
                Assert.That(p.CompletedServerPoints,Is.EqualTo(awardPoints));
                Assert.That(run.Points,Is.EqualTo(awardPoints)); Assert.That(AccountPoints(),Is.EqualTo(awardNp));
            }
            Assert.That(p.DeliveryComplete,Is.EqualTo(stationReward!=null));
            Assert.That(run.CompletionLootDelivered,Is.EqualTo(stationReward!=null));
            Assert.That(p.Reward,Is.EqualTo(stationReward));
            VerifyStationRewards(); NoGenericProgress();
        }
        EntityUid? ReadProgress(int expectedCaught,int expectedSpent)
        {
            Assert.That(lease.TryReadE3Progress(server,out var actualCaught,out var actualSpent,out var privateCache,out var failed),Is.True);
            Assert.That(actualCaught,Is.EqualTo(expectedCaught)); Assert.That(actualSpent,Is.EqualTo(expectedSpent));
            Assert.That(privateCache,Is.Null); Assert.That(failed,Is.False);
            Assert.That(lease.TryReadPublicReceipt(server,out var p),Is.True); Assert.That(p.FinalFailed,Is.False);
            Assert.That(p.Credited,Is.EqualTo(expectedCaught));
            Assert.That(lease.TryReadE3PortionLedger(server,out var ledger),Is.True);
            Assert.That(ledger.Select(x=>x.Item),Is.EquivalentTo(roster.Portions));
            Assert.That(ledger.Where(x=>x.State==PrivateEmeraldE3LeaseState.Spent).Select(x=>x.Item),Is.EquivalentTo(allSpent));
            Assert.That(lease.TryReadE3Final(server,out var final),Is.True);
            Assert.That(final.Select(x=>x.Fish),Is.EquivalentTo(allFinalFish));
            Assert.That(final.Select(x=>x.Portion).Distinct().Count(),Is.EqualTo(final.Length));
            Assert.That(DomainEntities("TestEmeraldE3PrivateCache"),Is.Empty);
            if(expectedCaught<5) { Assert.That(p.Token,Is.Null); Assert.That(DomainEntities(PublicEmeraldDockResources.Cache),Is.Empty); return null; }
            var uid=p.Token!.Value;
            if(p.DeliveryComplete) { Assert.That(SEntMan.Deleted(uid),Is.True); Assert.That(DomainEntities(PublicEmeraldDockResources.Cache),Is.Empty); }
            else
            {
                Assert.That(DomainEntities(PublicEmeraldDockResources.Cache),Is.EquivalentTo(new[]{uid}));
                Assert.That(SEntMan.HasComponent<BitrunningObjectiveCargoComponent>(uid),Is.True);
                Assert.That(SEntMan.HasComponent<PrivateEmeraldE3CacheComponent>(uid),Is.False);
                Assert.That(SComp<TransformComponent>(uid).Coordinates,Is.EqualTo(SComp<TransformComponent>(roster.CacheAnchor).Coordinates));
            }
            return uid;
        }
        async Task<InteractionVerb> FindHolderOffer(EntityUid holder,EntityUid item,bool take)
        {
            var offers=await QueryVerbs(holder,item);
            InteractionVerb? offer=null;
            await Client.WaitAssertion(()=>
            {
                var key=item==rod?(take?"fishing-emerald-rack-take":"fishing-emerald-rack-return"):(take?"fishing-emerald-bait-take":"fishing-emerald-bait-return");
                offer=offers.Single(v=>v.Text==Loc.GetString(key));
                Assert.That(offer.Priority,Is.Positive); Assert.That(offer.Icon,Is.TypeOf<SpriteSpecifier.Rsi>());
            }); return offer!;
        }
        async Task DeliverAtDock(EntityUid token)
        {
            EntityUid sensor=default,other=default;
            var probe=SEntMan.System<EarnedMudwaterCacheContactProbeSystem>();
            await Server.WaitAssertion(()=>
            {
                sensor=DomainAt("BitrunningObjectiveCacheDeliveryPointMarker",5.5f,27.5f);
                other=DomainAt("BitrunningObjectiveCacheDeliveryPointMarker",4.5f,28.5f);
                probe.Arm(sensor,other);
                Assert.That(interactions.InRangeUnobstructed(first.Avatar,token),Is.True);
                Assert.That(interactions.InRangeUnobstructed(first.Avatar,sensor),Is.True);
                Assert.That(SComp<PullerComponent>(first.Avatar).Pulling,Is.Null);
                CheckPublicEconomy();
            });
            await PressTarget(first,ContentKeyFunctions.TryPullObject,token);
            await Server.WaitAssertion(()=>
            {
                Assert.That(SComp<PullerComponent>(first.Avatar).Pulling,Is.EqualTo(token));
                Assert.That(SComp<PullableComponent>(token).Puller,Is.EqualTo(first.Avatar));
                Assert.That(probe.Observed,Is.Empty);
            });
            await PressTarget(first,ContentKeyFunctions.MovePulledObject,sensor);
            var delivered=false;
            for(var i=0;i<80 && !delivered;i++)
            {
                await Pump(3); await Server.WaitAssertion(()=>delivered=SEntMan.Deleted(token));
            }
            await Server.WaitAssertion(()=>
            {
                Assert.That(delivered,Is.True,"Original token never reached native objective sensor.");
                Assert.That(probe.Observed.Where(x=>x.Cargo==token && x.Sensor==sensor && x.CargoFixture=="fix1" && x.SensorFixture=="sensor").Any(),Is.True);
                Assert.That(lease.TryReadPublicReceipt(server,out var p) && p.DeliveryComplete && !p.FinalFailed,Is.True);
                Assert.That(p.Token,Is.EqualTo(token)); Assert.That(p.Reward,Is.Not.Null);
                stationReward=StationRewardCrates().Except(paidCrates.Keys).Single();
                Assert.That(stationReward,Is.EqualTo(p.Reward));
                Assert.That(Vector2.Distance(transform.GetWorldPosition(stationReward.Value),transform.GetWorldPosition(byteforge)),Is.LessThanOrEqualTo(1f));
                stationContents=SComp<EntityStorageComponent>(stationReward.Value).Contents.ContainedEntities.ToHashSet();
                Assert.That(stationContents,Is.Not.Empty);
                foreach(var uid in stationContents) Assert.That(SComp<TransformComponent>(uid).ParentUid,Is.EqualTo(stationReward));
                CheckPublicEconomy();
            });
        }
        async Task<InteractionVerb[]> QueryVerbs(EntityUid holder,EntityUid item)
        {
            NetEntity target=default, netItem=default;
            await Server.WaitAssertion(()=>
            {
                ActiveOwner(first);Assert.That(interactions.InRangeUnobstructed(first.Avatar,holder),Is.True);
                target=SEntMan.GetNetEntity(holder);netItem=SEntMan.GetNetEntity(item);
            });
            await Pump(4);
            var id=++requestId;
            VerbsResponseEvent? response=null;
            void Handler(VerbsResponseEvent value)
            {
                if(value.RequestId==id && value.Entity==target)response=value;
            }
            try
            {
                await Client.WaitPost(()=>
                {
                    var system=CEntMan.System<VerbSystem>();system.OnVerbsResponse+=Handler;
                    _=system.GetVerbs(target,CEntMan.GetEntity(first.NetAvatar),[typeof(InteractionVerb)],out _,force:false,requestId:id);
                });
                await WaitClient(first,()=>response!=null,"native non-forced verb response");
                InteractionVerb[] offers=[];
                await Client.WaitAssertion(()=>offers=response!.Verbs!.OfType<InteractionVerb>().Where(v=>v.IconEntity==netItem).ToArray());
                return offers;
            }
            finally { await Client.WaitPost(()=>CEntMan.System<VerbSystem>().OnVerbsResponse-=Handler); }
        }
        async Task Execute(EntityUid holder,InteractionVerb offer)
        {
            Assert.That(offer.Disabled || offer.ClientExclusive || offer.Act!=null,Is.False);
            NetEntity target=default;
            await Server.WaitAssertion(()=>target=SEntMan.GetNetEntity(holder));
            await Client.WaitPost(()=>CEntMan.System<VerbSystem>().ExecuteVerb(target,offer));
            await Pump(10);
        }
        async Task Take(EntityUid holder,EntityUid item)
        {
            PrivateEmeraldE3LeaseItemSnapshot before=default;
            await Server.WaitAssertion(()=>
            {
                Assert.That(lease.TryReadItem(item,out before),Is.True);
                Assert.That(before.State,Is.EqualTo(PrivateEmeraldE3LeaseState.Available));
                Assert.That(before.Owner,Is.Null);
                Assert.That(before.Holder,Is.EqualTo(holder));
                Assert.That(containers.GetContainer(holder,before.Slot).Contains(item),Is.True);
            });
            var offer=await FindHolderOffer(holder,item,true);
            await Execute(holder,offer);
            await Server.WaitAssertion(()=>
            {
                Assert.That(hands.IsHolding(first.Avatar,item),Is.True);
                Assert.That(lease.TryReadItem(item,out var after),Is.True);
                Assert.That(after.State,Is.EqualTo(PrivateEmeraldE3LeaseState.Held));
                Assert.That(after.Owner,Is.EqualTo(first.Avatar));
                Assert.That(after.Admission,Is.EqualTo(first.Admission.Admission));
                Assert.That(after.Revision,Is.EqualTo(before.Revision+1));
                Assert.That(after.Generation,Is.EqualTo(before.Generation));
                Assert.That(containers.GetContainer(holder,before.Slot).Contains(item),Is.False);
            });
        }
        async Task Return(EntityUid holder,EntityUid item)
        {
            PrivateEmeraldE3LeaseItemSnapshot before=default;
            await Server.WaitAssertion(()=>Assert.That(lease.TryReadItem(item,out before),Is.True));
            var offer=await FindHolderOffer(holder,item,false);
            await Execute(holder,offer);
            await Server.WaitAssertion(()=>
            {
                Assert.That(hands.IsHolding(first.Avatar,item),Is.False);
                Assert.That(lease.TryReadItem(item,out var after),Is.True);
                Assert.That(after.State,Is.EqualTo(PrivateEmeraldE3LeaseState.Available));
                Assert.That(after.Owner,Is.Null);
                Assert.That(after.Admission,Is.Null);
                Assert.That(containers.GetContainer(holder,before.Slot).Contains(item),Is.True);
            });
        }
        ContainerSlot BaitSlot()=> (ContainerSlot)containers.GetContainer(rod,"fishing-bait");
        void AssertMounted(EntityUid original)
        {
            Assert.That(SEntMan.Deleted(original),Is.False);
            Assert.That(BaitSlot().ContainedEntity,Is.EqualTo(original));
            Assert.That(SComp<TransformComponent>(original).ParentUid,Is.EqualTo(rod));
            Assert.That(containers.TryGetContainingContainer(original,out var actual),Is.True);
            Assert.That(actual,Is.SameAs(BaitSlot()));
            Assert.That(hands.IsHolding(first.Avatar,original),Is.False);
            Assert.That(lease.TryReadItem(original,out var stock),Is.True);
            Assert.That(stock.State,Is.EqualTo(PrivateEmeraldE3LeaseState.Mounted));
            Assert.That(stock.Owner,Is.EqualTo(first.Avatar));
            Assert.That(stock.Admission,Is.EqualTo(first.Admission.Admission));
        }
        async Task<(FishingBaitSlotState Slot,PrivateEmeraldE3LeaseItemSnapshot Rod,PrivateEmeraldE3LeaseItemSnapshot Portion)> MountState(EntityUid original,bool loading)
        {
            await EnsureActive(first,rod);
            FishingBaitSlotState slot=default;
            PrivateEmeraldE3LeaseItemSnapshot rodStock=default,portionStock=default;
            await Server.WaitAssertion(()=>
            {
                Assert.That(baitSlots.TryReadSlotState(rod,out slot),Is.True);
                Assert.That(lease.TryReadItem(rod,out rodStock),Is.True);
                Assert.That(lease.TryReadItem(original,out portionStock),Is.True);
                Assert.That(rodStock.State,Is.EqualTo(PrivateEmeraldE3LeaseState.Held));
                Assert.That(rodStock.Owner,Is.EqualTo(first.Avatar));
                Assert.That(portionStock.State,Is.EqualTo(loading?PrivateEmeraldE3LeaseState.Held:PrivateEmeraldE3LeaseState.Mounted));
                Assert.That(portionStock.Owner,Is.EqualTo(first.Avatar));
                Assert.That(portionStock.Admission,Is.EqualTo(first.Admission.Admission));
                if(loading)
                {
                    Assert.That(hands.IsHolding(first.Avatar,original),Is.True);
                    Assert.That(BaitSlot().ContainedEntity,Is.Null);
                }
                else AssertMounted(original);
            });
            return (slot,rodStock,portionStock);
        }
        async Task<InteractionVerb> CurrentMountOffer(EntityUid original,bool loading,
            FishingBaitSlotState slot,PrivateEmeraldE3LeaseItemSnapshot rodStock,PrivateEmeraldE3LeaseItemSnapshot portionStock)
        {
            var offers=await QueryVerbs(rod,original);
            InteractionVerb? offer=null;
            await Client.WaitAssertion(()=>
            {
                var label=Loc.GetString(loading?"fishing-loaner-bait-load":"fishing-loaner-bait-unload");
                offer=offers.Single(x=>x.Text==label);
                Assert.That(offer.Priority,Is.Positive);
                // Actual server-provided RSI and client resource resolution, same branch as
                // VerbMenuElement; never require a hidden mounted bait net entity to render icon.
                Assert.That(offer.Icon,Is.TypeOf<SpriteSpecifier.Rsi>());
                var icon=(SpriteSpecifier.Rsi)offer.Icon!;
                Assert.That(icon.RsiPath,Is.EqualTo(new ResPath("/Textures/_Arcane/Objects/Specific/Fishing/small_minnows.rsi")));
                Assert.That(icon.RsiState,Is.EqualTo("portion"));
                var sprites=CEntMan.System<Robust.Client.GameObjects.SpriteSystem>();
                var actualState=sprites.GetState(icon);
                Assert.That(actualState,Is.Not.SameAs(sprites.GetFallbackState()),"Actual existing RSI state, never the nonnull fallback error sprite.");
                Assert.That(sprites.Frame0(icon),Is.SameAs(actualState.Frame0));
            });
            return offer!;
        }
        async Task<InteractionVerb> Mount(EntityUid original,bool loading)
        {
            var (before,priorRod,priorStock)=await MountState(original,loading);
            var offer=await CurrentMountOffer(original,loading,before,priorRod,priorStock);
            await Execute(rod,offer);
            await Server.WaitAssertion(()=>
            {
                Assert.That(baitSlots.TryReadSlotState(rod,out var after),Is.True);
                Assert.That(after,Is.EqualTo(before with { Bait=loading?original:(EntityUid?)null, BaitGeneration=unchecked(before.BaitGeneration+1) }));
                Assert.That(lease.TryReadItem(rod,out var afterRod) && afterRod==priorRod,Is.True);
                Assert.That(lease.TryReadItem(original,out var afterStock),Is.True);
                Assert.That(afterStock.Revision,Is.EqualTo(priorStock.Revision+1));
                if(loading)AssertMounted(original);
                else
                {
                    Assert.That(BaitSlot().ContainedEntity,Is.Null);
                    Assert.That(hands.IsHolding(first.Avatar,original),Is.True);
                    Assert.That(afterStock.State,Is.EqualTo(PrivateEmeraldE3LeaseState.Held));
                }
            });
            return offer;
        }
        async Task RejectOldMountOffer(EntityUid original,bool loading,InteractionVerb stale)
        {
            var (slot,rodStock,portionStock)=await MountState(original,loading);
            var fresh=await CurrentMountOffer(original,loading,slot,rodStock,portionStock);
            Assert.That(stale.IconEntity,Is.EqualTo(fresh.IconEntity),"Same physical original, not a different bait decoy.");
            
            Assert.That(stale.Text,Is.EqualTo(fresh.Text));
            Assert.That(fresh.Priority,Is.GreaterThan(stale.Priority));
            // An old verb whose Text and IconEntity previously matched cannot consume this new offer.
            await Execute(rod,stale);
            await Server.WaitAssertion(()=>
            {
                Assert.That(baitSlots.TryReadSlotState(rod,out var after) && after==slot,Is.True);
                Assert.That(lease.TryReadItem(rod,out var afterRod) && afterRod==rodStock,Is.True);
                Assert.That(lease.TryReadItem(original,out var afterStock) && afterStock==portionStock,Is.True);
                if(loading)
                {
                    Assert.That(BaitSlot().ContainedEntity,Is.Null);
                    Assert.That(hands.IsHolding(first.Avatar,original),Is.True);
                }
                else AssertMounted(original);
                Assert.That(cycle.GetState(first.Avatar),Is.Null);
                CheckPublicEconomy();
                ReadProgress(0,0);
                Mark($"actual stale native {(loading?"mount":"unmount")} denied for same original {original} after real transition; rod/portion/slot exact unchanged");
            });
        }
        async Task OpenDoor(EntityUid door)
        {
            DoorState state=default;
            await Server.WaitAssertion(()=>state=SComp<DoorComponent>(door).State);
            if(state==DoorState.Closed)await Door(first,door,true);
            else Assert.That(state,Is.EqualTo(DoorState.Open));
        }
        async Task GoToStand()
        {
            CheckAt(await Position(first),3,28);
            await WalkCells(first,[(4,28),(5,28),(5,27)]);
            await OpenDoor(south);
            await WalkCells(first,[(5,26),(5,25),(6,25),(7,25),(8,25),(9,25),(10,25),(11,25),(12,25),(13,25),(14,25)]);
        }
        async Task BackToCrate()
        {
            CheckAt(await Position(first),14,25);
            await WalkCells(first,[(13,25),(12,25),(11,25),(10,25),(9,25),(8,25),(7,25),(6,25),(5,25)]);
            await OpenDoor(south);
            await WalkCells(first,[(5,26),(5,27),(5,28),(4,28),(3,28)]);
        }
        void CheckOriginalStart(bool attached)
        {
            Assert.That(SComp<FishingRodComponent>(rod).ThrowLureActionEntity,Is.EqualTo(originalStartUid));
            Assert.That(SComp<ActionComponent>(originalStartUid),Is.SameAs(originalStart));
            Assert.That(SEntMan.GetNetEntity(originalStartUid),Is.EqualTo(originalStartNet));
            Assert.That(originalStart.UseDelay,Is.EqualTo(TimeSpan.FromSeconds(2.5)));
            if(attached)
                Assert.That(originalStart.AttachedEntity,Is.EqualTo(first.Avatar));
        }
        async Task WaitOriginalCastReady()
        {
            ActionCooldown? retained=null;
            var budget=0;
            await Server.WaitAssertion(()=>
            {
                ActiveOwner(first);
                CheckOriginalStart(true);
                Assert.That(cycle.GetState(first.Avatar),Is.Null);
                Assert.That(SComp<FishingRodComponent>(rod).FishingLure,Is.Null);
                retained=originalStart.Cooldown;
                if(!SEntMan.System<SharedActionsSystem>().IsCooldownActive(originalStart))return;
                var remaining=retained!.Value.End-SGameTiming.CurTime;
                Assert.That(remaining,Is.GreaterThan(TimeSpan.Zero));
                budget=(int)Math.Ceiling(remaining.TotalSeconds/SGameTiming.TickPeriod.TotalSeconds)+2;
                Assert.That(budget,Is.InRange(1,(int)Math.Ceiling(originalStart.UseDelay!.Value.TotalSeconds/SGameTiming.TickPeriod.TotalSeconds)+2));
            });
            var ready=budget==0;
            for(var i=0;i<budget&&!ready;i++)
            {
                await Pump(1);
                await Server.WaitAssertion(()=>
                {
                    CheckOriginalStart(true);
                    Assert.That(originalStart.Cooldown,Is.EqualTo(retained));
                    Assert.That(cycle.GetState(first.Avatar),Is.Null);
                    Assert.That(SComp<FishingRodComponent>(rod).FishingLure,Is.Null);
                    ready=!SEntMan.System<SharedActionsSystem>().IsCooldownActive(originalStart);
                });
            }
            Assert.That(ready,Is.True,"Wait through the same actual native cast deadline; no cooldown clear or fabricated time.");
            await Server.WaitAssertion(()=>
            {
                CheckOriginalStart(true);
                Assert.That(originalStart.Cooldown,Is.EqualTo(retained));
                Assert.That(SEntMan.System<SharedActionsSystem>().IsCooldownActive(originalStart),Is.False);
            });
        }
        void AssertNativeCastDispatched(ActionCooldown? previous)
        {
            CheckOriginalStart(false);
            Assert.That(originalStart.Cooldown,Is.Not.Null,"The genuine action must dispatch, never be masked by a previous cooldown.");
            var actual=originalStart.Cooldown!.Value;
            if(previous is {} old)Assert.That(actual.End,Is.GreaterThan(old.End));
            Assert.That(actual.End-actual.Start,Is.EqualTo(originalStart.UseDelay!.Value));
            Assert.That(SEntMan.System<SharedActionsSystem>().IsCooldownActive(originalStart),Is.True);
        }
        async Task<ActionCooldown?> RequestCast(float x,float y)
        {
            await EnsureActive(first,rod);
            await WaitOriginalCastReady();
            ActionCooldown? previous=null;
            NetEntity action=default;NetCoordinates target=default;
            await Server.WaitAssertion(()=>
            {
                ActiveOwner(first);
                Assert.That(cycle.GetState(first.Avatar),Is.Null);
                Assert.That(SComp<FishingRodComponent>(rod).FishingLure,Is.Null);
                var start=SComp<FishingRodComponent>(rod).ThrowLureActionEntity!.Value;
                Assert.That(SComp<ActionComponent>(start).AttachedEntity,Is.EqualTo(first.Avatar));
                CheckOriginalStart(true);
                Assert.That(SEntMan.System<SharedActionsSystem>().IsCooldownActive(originalStart),Is.False);
                previous=originalStart.Cooldown;
                action=SEntMan.GetNetEntity(start);
                target=SEntMan.GetNetCoordinates(new EntityCoordinates(domainGrid,new Vector2(x,y)));
            });
            await Client.WaitPost(()=>CEntMan.EntityNetManager.SendSystemNetworkMessage(new RequestPerformActionEvent(action,target)));
            return previous;
        }
        async Task RejectImmediateRecastAfterRecall(EntityUid original,ActionCooldown retained)
        {
            NetCoordinates target=default;
            FishingBaitSlotState before=default;
            PrivateEmeraldE3LeaseItemSnapshot stock=default;
            await Server.WaitAssertion(()=>
            {
                ActiveOwner(first);
                CheckOriginalStart(true);
                Assert.That(originalStart.Cooldown,Is.EqualTo(retained));
                Assert.That(SEntMan.System<SharedActionsSystem>().IsCooldownActive(originalStart),Is.True);
                Assert.That(cycle.GetState(first.Avatar),Is.Null);
                AssertMounted(original);
                Assert.That(baitSlots.TryReadSlotState(rod,out before),Is.True);
                Assert.That(lease.TryReadItem(original,out stock),Is.True);
                target=SEntMan.GetNetCoordinates(new EntityCoordinates(domainGrid,new Vector2(18.5f,25.5f)));
            });
            await Client.WaitAssertion(()=>
            {
                var action=CEntMan.GetEntity(originalStartNet);
                Assert.That(CEntMan.System<SharedActionsSystem>().IsCooldownActive(CEntMan.GetComponent<ActionComponent>(action)),Is.True);
            });
            // Genuine immediate attempt during the retained cooldown; do not go through the ordinary ready helper.
            await Client.WaitPost(()=>CEntMan.EntityNetManager.SendSystemNetworkMessage(new RequestPerformActionEvent(originalStartNet,target)));
            for(var i=0;i<10;i++)
            {
                await Pump(1);
                await Server.WaitAssertion(()=>
                {
                    CheckOriginalStart(true);
                    Assert.That(originalStart.Cooldown,Is.EqualTo(retained));
                    Assert.That(SEntMan.System<SharedActionsSystem>().IsCooldownActive(originalStart),Is.True);
                    Assert.That(cycle.GetState(first.Avatar),Is.Null);
                    Assert.That(SComp<FishingRodComponent>(rod).FishingLure,Is.Null);
                    AssertMounted(original);
                    Assert.That(baitSlots.TryReadSlotState(rod,out var actual) && actual==before,Is.True);
                    Assert.That(lease.TryReadItem(original,out var after) && after==stock,Is.True);
                });
            }
            await Server.WaitAssertion(()=>Mark("actual immediate post-recall recast denied by same native action deadline; exact original bait remains mounted"));
            await WaitOriginalCastReady();
        }
        async Task RejectCast(float x,float y,EntityUid original,string why)
        {
            var previous=await RequestCast(x,y);await Pump(10);
            await Server.WaitAssertion(()=>
            {
                AssertNativeCastDispatched(previous);
                Assert.That(cycle.GetState(first.Avatar),Is.Null,why);
                Assert.That(SComp<FishingRodComponent>(rod).FishingLure,Is.Null,why);
                AssertMounted(original);
            });
        }
        async Task RejectEmptyHook()
        {
            var previous=await RequestCast(18.5f,25.5f);await Pump(10);
            await Server.WaitAssertion(()=>
            {
                AssertNativeCastDispatched(previous);
                Assert.That(BaitSlot().ContainedEntity,Is.Null);
                Assert.That(cycle.GetState(first.Avatar),Is.Null);
                Assert.That(SComp<FishingRodComponent>(rod).FishingLure,Is.Null);
            });
        }
        async Task<(EntityUid Lure,uint Nonce)> Cast(float x,float y)
        {
            EntityUid lure=default;uint nonce=0;
            var previous=await RequestCast(x,y);
            for(var i=0;i<20 && !lure.IsValid();i++)
            {
                await Pump(1);
                await Server.WaitAssertion(()=>
                {
                    if(SComp<FishingRodComponent>(rod).FishingLure is not {} actual)return;
                    lure=actual;
                    AssertNativeCastDispatched(previous);
                    Assert.That(SEntMan.HasComponent<ThrownItemComponent>(lure),Is.True);
                    var state=cycle.GetState(first.Avatar)!.Value;
                    Assert.That(state.Phase,Is.EqualTo(FloatPhase.Cast));
                    nonce=state.Nonce;
                    Assert.That(nonces.Add(nonce),Is.True);
                });
            }
            Assert.That(lure.IsValid(),Is.True,"Actual connected Cast refused, no authority or transport fallback.");
            return (lure,nonce);
        }
        async Task Recall()
        {
            NetEntity action=default;
            await Server.WaitAssertion(()=>
            {
                var a=SComp<FishingRodComponent>(rod).PullLureActionEntity!.Value;
                Assert.That(SComp<ActionComponent>(a).AttachedEntity,Is.EqualTo(first.Avatar));
                action=SEntMan.GetNetEntity(a);
            });
            await Client.WaitPost(()=>CEntMan.EntityNetManager.SendSystemNetworkMessage(new RequestPerformActionEvent(action)));
            await Pump(10);
            await Server.WaitAssertion(()=>
            {
                Assert.That(cycle.GetState(first.Avatar),Is.Null);
                Assert.That(SComp<FishingRodComponent>(rod).FishingLure,Is.Null);
            });
        }
        static bool Inside(TimeSpan now,FloatCycleSnapshot snap)
        {
            var marker=FloatStrikeTiming.Sample(now,snap.NibbleStartedAt,snap.NibbleEndsAt);
            var sector=FloatStrikeTiming.SampleZone(now,snap.NibbleStartedAt,snap.StrikeZoneMin,snap.StrikeZoneMax);
            return FloatStrikeTiming.IsInside(marker.Position,sector.Min,sector.Max);
        }
        void CheckLureWater(EntityUid lure,bool beforeDebit,bool ready=false)
        {
            var gridComp=SComp<MapGridComponent>(domainGrid);
            var tx=SComp<TransformComponent>(lure);
            Assert.That(tx.MapUid,Is.EqualTo(domainMap));
            Assert.That(tx.Coordinates.EntityId,Is.EqualTo(domainGrid));
            var cell=maps.LocalToTile(domainGrid,gridComp,tx.Coordinates);
            Assert.That(waters.TryGetWater((domainGrid,gridComp),cell,out var water,out _),Is.True);
            // Before debit only the exact row-25 target. After the genuine debit the
            // scoped four original waters may support normal authored side runs; a Ready
            // lure must actually have reached one of the two closer transit cells.
            if(beforeDebit)Assert.That(water,Is.EqualTo(roster.Targets[1]));
            else if(ready)Assert.That(roster.Transits,Does.Contain(water));
            else Assert.That(roster.Targets.Concat(roster.Transits),Does.Contain(water));
        }
        async Task<(bool Consumed,EntityUid? Fish)> CatchAttempt(EntityUid original)
        {
            HashSet<EntityUid> priorFinalFish=[];
            FishingBaitSlotState mountedSlot=default;
            PrivateEmeraldE3LeaseItemSnapshot mountedOriginal=default;
            await Server.WaitAssertion(()=>
            {
                AssertMounted(original);
                Assert.That(lease.TryReadE3Final(server,out var previous),Is.True);
                priorFinalFish=previous.Select(x=>x.Fish).ToHashSet();
                Assert.That(priorFinalFish,Is.EquivalentTo(allFinalFish));
                Assert.That(baitSlots.TryReadSlotState(rod,out mountedSlot),Is.True);
                Assert.That(lease.TryReadItem(original,out mountedOriginal),Is.True);
            });
            var (lure,nonce)=await Cast(18.5f,25.5f);
            bool nibble=false,retired=false,settled=false;
            for(var i=0;i<Pair.SecondsToTicks(48) && !nibble && !retired;i+=3)
            {
                await Pump(3);
                await Server.WaitAssertion(()=>
                {
                    var current=cycle.GetState(first.Avatar);
                    retired=current is null;
                    if(retired)return;
                    Assert.That(current!.Value.Nonce,Is.EqualTo(nonce));
                    Assert.That(SComp<FishingRodComponent>(rod).FishingLure,Is.EqualTo(lure));
                    if(current.Value.Phase==FloatPhase.Settled)
                    {
                        settled=true;
                        CheckLureWater(lure,beforeDebit:true);
                    }
                    nibble=current.Value.Phase==FloatPhase.Nibble;
                });
            }
            if(!nibble)
            {
                if(!retired)await Recall();
                await Server.WaitAssertion(()=>
                {
                    AssertMounted(original);
                    Assert.That(SEntMan.Deleted(lure),Is.True);
                    Assert.That(lease.TryReadE3Final(server,out var final),Is.True);
                    Assert.That(final.Select(x=>x.Fish),Is.EquivalentTo(priorFinalFish));
                });
                return (false,null);
            }
            await Pump(3);
            await Server.WaitAssertion(()=>
            {
                Assert.That(settled,Is.True);
                Assert.That(SEntMan.HasComponent<ThrownItemComponent>(lure),Is.False);
                CheckLureWater(lure,beforeDebit:true);
                Assert.That(SEntMan.Deleted(original),Is.True,"Original mounted bait must be irreversibly consumed at real nibble.");
                Assert.That(BaitSlot().ContainedEntity,Is.Null);
                Assert.That(baitSlots.TryReadSlotState(rod,out var debited),Is.True);
                Assert.That(debited,Is.EqualTo(mountedSlot with { Bait=null, BaitGeneration=unchecked(mountedSlot.BaitGeneration+1) }));
                Assert.That(lease.TryReadE3PortionLedger(server,out var ledger),Is.True);
                var consumed=ledger.Single(x=>x.Item==original);
                Assert.That(consumed.State,Is.EqualTo(PrivateEmeraldE3LeaseState.Spent));
                Assert.That(consumed.Revision,Is.EqualTo(mountedOriginal.Revision+1));
                Assert.That(consumed.Owner,Is.EqualTo(first.Avatar));
                Assert.That(consumed.Admission,Is.EqualTo(first.Admission.Admission));
                Assert.That(FishOnMap(domainMap),Is.EquivalentTo(allFinalFish));
                Assert.That(lease.TryReadE3Final(server,out var final),Is.True);
                Assert.That(final.Select(x=>x.Fish),Is.EquivalentTo(priorFinalFish));
                Mark($"actual Nibble, spent original={original}, lure={lure}, nonce={nonce}; no fish yet");
            });
            bool pressed=false;
            for(var i=0;i<Pair.SecondsToTicks(5.55f) && !pressed && !retired;i++)
            {
                bool inside=false;
                await Server.WaitAssertion(()=>
                {
                    var current=cycle.GetState(first.Avatar);retired=current is null;
                    if(retired)return;
                    Assert.That(current!.Value.Nonce,Is.EqualTo(nonce));
                    Assert.That(current.Value.Phase,Is.EqualTo(FloatPhase.Nibble));
                    var s=current.Value;
                    inside=Inside(SGameTiming.CurTime,s) && Inside(SGameTiming.CurTime+TimeSpan.FromSeconds(.10),s);
                });
                if(inside)
                {
                    await Client.WaitAssertion(()=>
                    {
                        var view=CEntMan.System<FloatCycleClientSystem>().CurrentView;
                        Assert.That(view?.Nonce,Is.EqualTo(nonce));
                        Assert.That(view?.Phase,Is.EqualTo(FloatPhase.Nibble));
                    });
                    await SendZ();pressed=true;
                }
                else if(!retired)await Pump(1);
            }
            bool accepted=false;
            await Server.WaitAssertion(()=>
            {
                var current=cycle.GetState(first.Avatar);retired=current is null;
                accepted=current is {} s && s.Nonce==nonce && (s.Phase is FloatPhase.Strike or FloatPhase.Fight);
            });
            if(!accepted)
            {
                if(!retired)await Recall();
                await NoLand();return (true,null);
            }
            await Pump(3);
            await Client.WaitAssertion(()=>Assert.That(CEntMan.System<FloatCycleClientSystem>().StrikeAcceptedAt,Is.Not.Null));
            bool ready=false,hadProgress=false;
            int pulls=0;
            for(var i=0;i<180 && !ready && !retired;i++)
            {
                bool pull=false;float remaining=0,distance=0;
                await Server.WaitAssertion(()=>
                {
                    var current=cycle.GetState(first.Avatar);retired=current is null;
                    if(retired)return;
                    var s=current!.Value;
                    Assert.That(s.Nonce,Is.EqualTo(nonce));
                    ready=s.Phase==FloatPhase.Ready;
                    CheckLureWater(lure,beforeDebit:false,ready:ready);
                    if(ready)return;
                    Assert.That(s.Phase,Is.EqualTo(FloatPhase.Strike).Or.EqualTo(FloatPhase.Fight));
                    pull=s.Tension<.65f;remaining=s.ReelRemaining;
                    distance=Vector2.Distance(transform.GetWorldPosition(first.Avatar),transform.GetWorldPosition(lure));
                });
                if(retired || ready)break;
                await Client.WaitAssertion(()=>
                {
                    Assert.That(CEntMan.System<FloatCycleClientSystem>().CurrentView?.Nonce,Is.EqualTo(nonce));
                    var manager=Client.ResolveDependency<IUserInterfaceManager>();
                    Assert.That(manager.KeyboardFocused,Is.Null);
                    Assert.That(manager.ControlFocused,Is.Null);
                });
                if(pull)pulls++;
                await NativeDirection(pull);
                await Server.WaitAssertion(()=>
                {
                    var current=cycle.GetState(first.Avatar);
                    if(current is {} after && after.Nonce==nonce &&
                        (after.ReelRemaining<remaining-.001f || Vector2.Distance(transform.GetWorldPosition(first.Avatar),transform.GetWorldPosition(lure))<distance-.001f))hadProgress=true;
                });
            }
            if(!ready)
            {
                if(!retired)await Recall();await NoLand();return (true,null);
            }
            Assert.That(pulls,Is.Positive);
            Assert.That(hadProgress,Is.True,"Actual client physical controls must change real reel or lure position.");
            await Pump(3);
            await Client.WaitAssertion(()=>Assert.That(CEntMan.System<FloatCycleClientSystem>().CurrentView?.Phase,Is.EqualTo(FloatPhase.Ready)));
            await Server.WaitAssertion(()=>CheckLureWater(lure,beforeDebit:false,ready:true));
            // Exactly the published physical Z comparator (3 pressed ticks, 3 released ticks),
            // but sample each actual native tick to observe the new fish's genuine native throw.
            EntityUid? observedThrow=null;
            await Client.WaitPost(()=>Client.ResolveDependency<IInputManager>().KeyDown(
                new KeyEventArgs(Keyboard.Key.Z,false,false,false,false,false,0)));
            try
            {
                for(var tick=0;tick<3;tick++) { await Pump(1); await SampleThrow(); }
            }
            finally
            {
                await Client.WaitPost(()=>Client.ResolveDependency<IInputManager>().KeyUp(
                    new KeyEventArgs(Keyboard.Key.Z,false,false,false,false,false,0)));
            }
            for(var tick=0;tick<3;tick++) { await Pump(1); await SampleThrow(); }
            EntityUid? newFish=null;
            await Server.WaitAssertion(()=>
            {
                Assert.That(cycle.GetState(first.Avatar),Is.Null);
                Assert.That(SComp<FishingRodComponent>(rod).FishingLure,Is.Null);
                Assert.That(SEntMan.Deleted(lure),Is.True);
                Assert.That(lease.TryReadE3Final(server,out var final),Is.True);
                var newRows=final.Where(x=>!priorFinalFish.Contains(x.Fish)).ToArray();
                Assert.That(final.Where(x=>priorFinalFish.Contains(x.Fish)).Select(x=>x.Fish),Is.EquivalentTo(priorFinalFish));
                if(newRows.Length==0)
                {
                    Assert.That(FishOnMap(domainMap),Is.EquivalentTo(allFinalFish));
                    return;
                }
                Assert.That(newRows,Has.Length.EqualTo(1));
                var row=newRows.Single();
                Assert.That(row.Generation,Is.EqualTo(first.Admission.Generation));
                Assert.That(row.Admission,Is.EqualTo(first.Admission.Admission));
                Assert.That(row.Actor,Is.EqualTo(first.Avatar));
                Assert.That(row.Rod,Is.EqualTo(rod));
                Assert.That(row.Portion,Is.EqualTo(original));
                Assert.That(row.Lure,Is.EqualTo(lure));
                Assert.That(row.Nonce,Is.EqualTo(nonce));
                Assert.That(SEntMan.Deleted(row.Fish),Is.False);
                Assert.That(SEntMan.HasComponent<FishComponent>(row.Fish),Is.True);
                Assert.That(SEntMan.HasComponent<ItemComponent>(row.Fish),Is.True);
                Assert.That(PublicEmeraldDockResources.FishIds,Does.Contain(SComp<MetaDataComponent>(row.Fish).EntityPrototype!.ID));
                Assert.That(SComp<TransformComponent>(row.Fish).MapUid,Is.EqualTo(domainMap));
                Assert.That(SEntMan.HasComponent<BitrunningFishObjectiveCreditedComponent>(row.Fish),Is.False);
                Assert.That(SEntMan.HasComponent<PrivateEmeraldE3FishComponent>(row.Fish),Is.True);
                Assert.That(row.Species.Id,Is.EqualTo(SComp<MetaDataComponent>(row.Fish).EntityPrototype!.ID));
                Assert.That(cycle.TryGetVerifiedCatch(row.Fish,out _),Is.False);
                Assert.That(allFinalFish,Does.Not.Contain(row.Fish));
                Assert.That(observedThrow,Is.EqualTo(row.Fish),"Exact final physical fish must have been observed in a genuine native throw.");
                newFish=row.Fish;
                Mark($"actual public Emerald final fish={row.Fish}, species={row.Species}, original portion={original}, nonce={nonce}");
            });
            if(newFish is {} physical)
            {
                bool grounded=false;
                for(var i=0;i<Pair.SecondsToTicks(8) && !grounded;i+=3)
                {
                    await Pump(3);
                    await Server.WaitAssertion(()=>
                    {
                        Assert.That(SEntMan.Deleted(physical),Is.False);
                        var physics=SComp<PhysicsComponent>(physical);
                        grounded=!SEntMan.HasComponent<ThrownItemComponent>(physical) &&
                            physics.BodyStatus==BodyStatus.OnGround && physics.LinearVelocity.LengthSquared()<=.01f;
                    });
                }
                await Server.WaitAssertion(()=>
                {
                    Assert.That(grounded,Is.True,"Actual awarded fish never settled on the map in the native interval.");
                    var at=SComp<TransformComponent>(physical);
                    Assert.That(at.MapUid,Is.EqualTo(domainMap));
                    Assert.That(at.Coordinates.EntityId,Is.EqualTo(domainGrid));
                    var gridComp=SComp<MapGridComponent>(domainGrid);
                    var cell=maps.LocalToTile(domainGrid,gridComp,at.Coordinates);
                    Assert.That(maps.TryGetTile(gridComp,cell,out var turf) && !turf.IsEmpty,Is.True);
                    Assert.That(maps.GetAnchoredEntities((domainGrid,gridComp),cell)
                        .Any(uid=>SEntMan.HasComponent<FishingSpotComponent>(uid)),Is.False,
                        "A counted physical fish must actually land on dry playable terrain, not inaccessible water.");
                    Mark($"actual same native fish {physical} landed naturally on dry tile {cell}");
                });
            }
            return (true,newFish);
            async Task SampleThrow()
            {
                await Server.WaitAssertion(()=>
                {
                    Assert.That(lease.TryReadE3Final(server,out var rows),Is.True);
                    var final=rows.SingleOrDefault(x=>!priorFinalFish.Contains(x.Fish));
                    if(final==null || !SEntMan.TryGetComponent<ThrownItemComponent>(final.Fish,out var thrown))return;
                    if(!thrown.Landed && thrown.ThrownTime is { } started && thrown.LandTime is { } land && land>started)
                    {
                        Assert.That(observedThrow==null || observedThrow==final.Fish,Is.True);
                        observedThrow=final.Fish;
                    }
                });
            }
            async Task NoLand()
            {
                await Server.WaitAssertion(()=>
                {
                    Assert.That(cycle.GetState(first.Avatar),Is.Null);
                    Assert.That(SComp<FishingRodComponent>(rod).FishingLure,Is.Null);
                    Assert.That(SEntMan.Deleted(lure),Is.True);
                    Assert.That(SEntMan.Deleted(original),Is.True);
                    Assert.That(lease.TryReadE3Final(server,out var final),Is.True);
                    Assert.That(final.Select(x=>x.Fish),Is.EquivalentTo(priorFinalFish));
                    Assert.That(FishOnMap(domainMap),Is.EquivalentTo(allFinalFish));
                    CheckPublicEconomy();
                });
            }
        }
        EntityUid[] HubDevices()=>[server,console,pod,byteforge,gravityGenerator];
        float CheckHubPower(bool expectForgePowered=true)
        {
            Assert.That(apcs,Has.Length.EqualTo(24));
            Assert.That(cables,Has.Length.EqualTo(29));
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
                if(uid==byteforge && !expectForgePowered)
                {
                    Assert.That(receiver.PowerDisabled,Is.True);
                    Assert.That(receiver.Powered,Is.False);
                    // The intentionally disabled receiver can have no load/provider.
                    // The identical powered assertions remain mandatory for the other
                    // four hub devices and for every original positive phase.
                    continue;
                }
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
            Assert.That(charges.Sum(c=>c.MaxCharge),Is.EqualTo(4_800_000f));
            var total=charges.Sum(c=>c.Charge);
            Assert.That(total,Is.GreaterThan(0f));
            return total;
        }
        HashSet<EntityUid> FishOnMap(EntityUid where)
        {
            HashSet<EntityUid> result=[];
            var q=SEntMan.AllEntityQueryEnumerator<FishComponent,TransformComponent>();
            while(q.MoveNext(out var uid,out _,out var tx))
                if(tx.MapUid==where && !SEntMan.IsQueuedForDeletion(uid)) result.Add(uid);
            return result;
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
        uint AccountPoints(Runner? r=null)
        {
            var target=r?.Body??body;
            var id=r?.Card??card;
            Assert.That(accounts.GetPointComp(target)?.Owner,Is.EqualTo(id));
            return accounts.GetPointComp(target)!.Value.Comp?.Points ?? 0u;
        }
        void StationOwner(Runner? selected=null,bool expectForgePowered=true)
        {
            var r=selected??first;
            Assert.That(r.Session.AttachedEntity,Is.EqualTo(r.Body));
            Assert.That(mobState.IsAlive(r.Body),Is.True);
            Assert.That(minds.TryGetMind(r.Body,out var actualMind,out var live),Is.True);
            Assert.That(actualMind,Is.EqualTo(r.Mind));
            Assert.That(live!.OwnedEntity,Is.EqualTo(r.Body));
            Assert.That(live.CurrentEntity,Is.EqualTo(r.Body));
            Assert.That(live.IsVisitingEntity,Is.False);
            Assert.That(stations.GetOwningStation(r.Body),Is.EqualTo(station));
            Assert.That(SComp<TransformComponent>(r.Body).GridUid,Is.EqualTo(grid));
            Assert.That(SComp<TransformComponent>(r.Body).MapUid,Is.EqualTo(map));
            Assert.That(accounts.TryFindIdCard(r.Body)?.Owner,Is.EqualTo(r.Card));
            Assert.That(inventory.TryGetSlotEntity(r.Body,"id",out var worn) && worn==r.Card,Is.True);
            _=AccountPoints(r);
            CheckHubPower(expectForgePowered);
        }
        void ActiveOwner(Runner r)
        {
            Assert.That(r.Session.AttachedEntity,Is.EqualTo(r.Avatar));
            Assert.That(mobState.IsAlive(r.Avatar) && mobState.IsAlive(r.Body),Is.True);
            Assert.That(run.ActiveConnections,Does.Contain(r.Avatar));
            Assert.That(run.DomainMapUid,Is.EqualTo(domainMap));
            Assert.That(run.DomainGridUid,Is.EqualTo(domainGrid));
            var connection=SComp<AvatarConnectionComponent>(r.Avatar);
            Assert.That(connection.OriginalBody,Is.EqualTo(r.Body));
            Assert.That(connection.RunnerMind,Is.EqualTo(r.Mind));
            Assert.That(connection.Netpod,Is.EqualTo(r.Pod));
            Assert.That(connection.Server,Is.EqualTo(server));
            Assert.That(connection.Disconnecting,Is.False);
            Assert.That(containers.GetContainer(r.Pod,"netpod-body").ContainedEntities,Is.EquivalentTo(new[]{r.Body}));
            Assert.That(SComp<TransformComponent>(r.Avatar).GridUid,Is.EqualTo(domainGrid));
            Assert.That(SComp<TransformComponent>(r.Avatar).MapUid,Is.EqualTo(domainMap));
            Assert.That(SEntMan.System<SharedGravitySystem>().IsWeightless(r.Avatar),Is.False);
            Assert.That(minds.TryGetMind(r.Avatar,out var actualMind,out _) && actualMind==r.Mind,Is.True);
            Assert.That(lease.TryReadAdmission(r.Avatar,out var a),Is.True);
            Assert.That(a.Actor,Is.EqualTo(r.Avatar));
            Assert.That(a.Body,Is.EqualTo(r.Body));
            Assert.That(a.Mind,Is.EqualTo(r.Mind));
            Assert.That(a.Pod,Is.EqualTo(r.Pod));
            Assert.That(a.Server,Is.EqualTo(server));
            Assert.That(a.Map,Is.EqualTo(domainMap));
            Assert.That(a.Grid,Is.EqualTo(domainGrid));
            Assert.That(a.Admission,Is.Not.EqualTo(Guid.Empty));
            Assert.That(a.Generation,Is.EqualTo(originals[rod].Generation));
            Assert.That(lease.TryReadAdmission(r.Body,out _),Is.False);
            if(r.Admission.Admission!=Guid.Empty) Assert.That(a,Is.EqualTo(r.Admission));
            CheckHubPower();
            _=AccountPoints(r);
        }
        async Task CloseConsole(Runner r)
        {
            await r.Client.WaitPost(()=>
            {
                Assert.That(Entities(r).System<SharedUserInterfaceSystem>().TryGetOpenUi(Entities(r).GetEntity(netConsole),
                    QuantumConsoleUiKey.Key,out var panel),Is.True);
                panel!.Close();
            });
            await Pump(10);
            await Server.WaitAssertion(()=>Assert.That(ui.IsUiOpen(console,QuantumConsoleUiKey.Key,r.Body),Is.False));
        }
        async Task OpenConsole(Runner r)
        {
            await PressTarget(r,ContentKeyFunctions.ActivateItemInWorld,console);
            await Pump(20);
            await WaitClient(r,()=>Entities(r).TryGetEntity(netConsole,out var local) && Entities(r).System<SharedUserInterfaceSystem>().TryGetOpenUi(local.Value,QuantumConsoleUiKey.Key,out _),
                "actual real console BUI open");
            await Server.WaitAssertion(()=>{StationOwner(r);Assert.That(ui.IsUiOpen(console,QuantumConsoleUiKey.Key,r.Body),Is.True);});
        }
        async Task EnterPod(Runner r)
        {
            EntityUid? keptShell=null;
            TimeSpan nativeConnectDelay=default;
            await Server.WaitAssertion(()=>
            {
                StationOwner(r);Assert.That(run.CurrentDomain,Is.Not.Null);
                Assert.That(interactions.InRangeUnobstructed(r.Body,r.Pod),Is.True);
                Assert.That(SComp<NetpodComponent>(r.Pod).Occupant,Is.Null);
                var podState=SComp<NetpodComponent>(r.Pod);
                keptShell=podState.Avatar;nativeConnectDelay=podState.AutoConnectDelay;
                if(stationReward.HasValue)
                {
                    Assert.That(keptShell,Is.Not.Null,"Healthy mapped return retains the original native shell.");
                    Assert.That(SComp<InputMoverComponent>(r.Body).CanMove,Is.True);
                    Assert.That(SEntMan.System<ActionBlockerSystem>().CanInteract(r.Body,r.Pod),Is.True);
                    Assert.That(nativeConnectDelay,Is.GreaterThan(TimeSpan.Zero));
                }
            });
            float sx=0;
            await r.Client.WaitAssertion(()=>sx=Entities(r).System<DragDropSystem>().Deadzone+1f);
            NetEntity net=default;
            await Server.WaitAssertion(()=>net=SEntMan.GetNetEntity(r.Pod));
            await Key(r,EngineKeyFunctions.Use,BoundKeyState.Down,r.NetBody,new ScreenCoordinates(sx,0f,WindowId.Main));
            try { await Pump(3); }
            finally { await Key(r,EngineKeyFunctions.Use,BoundKeyState.Up,net,new ScreenCoordinates(0f,0f,WindowId.Main)); }
            if(keptShell is {} expectedShell)
            {
                // Observe the actual one drag's native body insertion before the normal auto-connect timer.
                // A failed input is not repaired by a second action, direct insert or retry.
                var inserted=false;
                for(var tick=0;tick<Pair.SecondsToTicks((float)nativeConnectDelay.TotalSeconds) && !inserted;tick++)
                {
                    await Pump(1);
                    await Server.WaitAssertion(()=>
                    {
                        var actual=SComp<NetpodComponent>(r.Pod);
                        Assert.That(actual.Avatar,Is.EqualTo(expectedShell));
                        Assert.That(r.Session.AttachedEntity,Is.EqualTo(r.Body));
                        inserted=actual.Occupant==r.Body;
                        if(!inserted)return;
                        Assert.That(containers.GetContainer(r.Pod,"netpod-body").ContainedEntities,Is.EquivalentTo(new[]{r.Body}));
                        Assert.That(SComp<TransformComponent>(r.Body).ParentUid,Is.EqualTo(r.Pod));
                        Assert.That(run.ActiveConnections,Is.Empty);
                        Assert.That(lease.TryReadAdmission(expectedShell,out _),Is.False);
                        Mark($"single actual post-recovery drag inserted original body={r.Body} into original pod={r.Pod}, kept shell={expectedShell}, waiting native auto-connect");
                    });
                }
                Assert.That(inserted,Is.True,"Actual post-recovery drag did not insert the same body; no second drag or fallback.");
            }
            for(var i=0;i<60 && r.Avatar==default;i++)
            {
                await Pump(8);
                await Server.WaitAssertion(()=>{if(r.Session.AttachedEntity is {} a && a!=r.Body) r.Avatar=a;});
            }
            Assert.That(r.Avatar.IsValid(),Is.True,"Actual native pod admission did not create an avatar; no fallback.");
            await Server.WaitAssertion(()=>
            {
                r.InDomain=true;r.NetAvatar=SEntMan.GetNetEntity(r.Avatar);
                Assert.That(lease.TryReadAdmission(r.Avatar,out r.Admission),Is.True);
                ActiveOwner(r);
                Assert.That(hands.EnumerateHeld(r.Avatar),Is.Empty);
                Mark($"ordinary real native pod admission actor={r.Avatar} body={r.Body} card={r.Card}");
            });
            await WaitClient(r,()=>Entities(r).TryGetEntity(r.NetAvatar,out var local) && r.Client.AttachedEntity==local,"actual new avatar client attached");
            bool mobile=false;
            for(var i=0;i<10 && !mobile;i++)
            {
                await Pump(Pair.SecondsToTicks(1));
                await Server.WaitAssertion(()=>mobile=SComp<InputMoverComponent>(r.Avatar).CanMove);
            }
            Assert.That(mobile,Is.True);
            if (!stationReward.HasValue) CheckAt(await Position(r),7,29);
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
        EntityUid DomainAt(string proto,float x,float y)=>DomainEntities(proto).Single(uid=>
            SComp<TransformComponent>(uid).Coordinates.EntityId==domainGrid &&
            Vector2.DistanceSquared(SComp<TransformComponent>(uid).Coordinates.Position,new Vector2(x,y))<.000001f);
        async Task TapBinding(Runner r,BoundKeyFunction key)
        {
            await Key(r,key,BoundKeyState.Down);
            try { await Pump(3); }
            finally { await Key(r,key,BoundKeyState.Up); }
            await Pump(3);
        }
        async Task EnsureActive(Runner r,EntityUid wanted)
        {
            bool active=false;
            await Server.WaitAssertion(()=>
            {
                Assert.That(hands.IsHolding(r.Avatar,wanted),Is.True);
                active=hands.TryGetActiveItem(r.Avatar,out var held) && held==wanted;
            });
            if(!active) await TapBinding(r,ContentKeyFunctions.SwapHands);
            await Server.WaitAssertion(()=>Assert.That(hands.TryGetActiveItem(r.Avatar,out var held) && held==wanted,Is.True));
        }
        async Task WalkCells(Runner r,(int X,int Y)[] cells)
        {
            await Key(r,EngineKeyFunctions.Walk,BoundKeyState.Down);
            try
            {
                foreach(var c in cells)
                {
                    var from=await Position(r);
                    var goal=new Vector2(c.X+.5f,c.Y+.5f);
                    var dx=MathF.Abs(goal.X-from.X);var dy=MathF.Abs(goal.Y-from.Y);
                    Assert.That(dx<.22f || dy<.22f,Is.True,$"Non-cardinal native route {from} -> {goal}");
                    await WalkAxis(r,dx>dy?goal.X:goal.Y,dx>dy);
                    CheckAt(await Position(r),c.X,c.Y);
                }
            }
            finally { await Key(r,EngineKeyFunctions.Walk,BoundKeyState.Up); }
        }
        async Task Door(Runner r,EntityUid door,bool open)
        {
            await Server.WaitAssertion(()=>Assert.That(SComp<DoorComponent>(door).State,Is.EqualTo(open?DoorState.Closed:DoorState.Open)));
            await PressTarget(r,ContentKeyFunctions.ActivateItemInWorld,door);
            await Pump(Pair.SecondsToTicks(.8f));
            await Server.WaitAssertion(()=>
            {
                Assert.That(SComp<DoorComponent>(door).State,Is.EqualTo(open?DoorState.Open:DoorState.Closed));
                Assert.That(SComp<PhysicsComponent>(door).CanCollide,Is.EqualTo(!open));
            });
        }
        async Task ObserveVoluntaryExit(Runner r)
        {
            var exited=false;
            for(var i=0;i<Pair.SecondsToTicks(12) && !exited;i+=3)
            {
                await Pump(3);
                await Server.WaitAssertion(()=>exited=r.Session.AttachedEntity==r.Body);
            }
            await Server.WaitAssertion(()=>
            {
                Assert.That(exited,Is.True,"Actual original mapped exit must transfer body after ordinary DoAfter.");
                r.InDomain=false;
                StationOwner(r);
                Assert.That(SComp<NetpodComponent>(r.Pod).Occupant,Is.Null);
                Assert.That(containers.GetContainer(r.Pod,"netpod-body").ContainedEntities,Is.Empty);
                Assert.That(run.DomainMapUid,Is.EqualTo(domainMap));
                Assert.That(lease.TryReadAdmission(r.Avatar,out _),Is.False);
                Assert.That(SEntMan.HasComponent<ActorComponent>(r.Avatar),Is.False);
                Assert.That(SComp<AvatarConnectionComponent>(r.Avatar).Netpod,Is.Null);
                Assert.That(SComp<TransformComponent>(r.Avatar).MapUid,Is.EqualTo(domainMap));
                Mark("actual mapped voluntary exit returned same original body/card");
            });
            await AwaitNativeMappedReturnRecovery(r);
        }
        async Task AwaitNativeMappedReturnRecovery(Runner r)
        {
            // Normal DisconnectAvatar applies configured 3.5s exit paralysis and blindness to the
            // returned original body. A one-shot drag or movement before this naturally clears is
            // not a valid test of the kept-shell reconnect. The same wait is needed after both exits.
            var blockers=SEntMan.System<ActionBlockerSystem>();
            var effects=SEntMan.System<StatusEffectsSystem>();
            var shell=r.Avatar;
            NetEntity netPod=default;
            TimeSpan returnedAt=default;
            var limit=Pair.SecondsToTicks((float)Math.Max(run.ExitParalyzeTime.TotalSeconds,run.ExitBlindnessTime.TotalSeconds)+8f);
            void AssertRetiredShell()
            {
                Assert.That(r.Session.AttachedEntity,Is.EqualTo(r.Body));
                Assert.That(mobState.IsAlive(shell),Is.True);
                Assert.That(SComp<NetpodComponent>(r.Pod).Avatar,Is.EqualTo(shell));
                Assert.That(SComp<NetpodComponent>(r.Pod).DeployedAvatar,Is.True);
                Assert.That(SComp<NetpodComponent>(r.Pod).Occupant,Is.Null);
                var linked=SComp<AvatarConnectionComponent>(shell);
                Assert.That(linked.OriginalBody,Is.EqualTo(r.Body));
                Assert.That(linked.RunnerMind,Is.EqualTo(r.Mind));
                Assert.That(linked.Server,Is.EqualTo(server));
                Assert.That(linked.Netpod,Is.Null);
                Assert.That(linked.Disconnecting,Is.False);
                Assert.That(SEntMan.HasComponent<ActorComponent>(shell),Is.False);
                Assert.That(lease.TryReadAdmission(shell,out _),Is.False);
            }
            await Server.WaitAssertion(()=>
            {
                AssertRetiredShell();
                returnedAt=SGameTiming.CurTime;
                netPod=SEntMan.GetNetEntity(r.Pod);
                Mark($"native exit recovery start body={r.Body} shell={shell} movement={SComp<InputMoverComponent>(r.Body).CanMove} interact={blockers.CanInteract(r.Body,r.Pod)} blind={effects.TryGetStatusEffect(r.Body,"StatusEffectBitrunningExitBlindness",out _)}");
            });
            bool serverReady=false,clientReady=false;
            for(var ticks=0;ticks<=limit && !(serverReady&&clientReady);ticks+=3)
            {
                // Only ordinary engine ticks: never clear a status, change a coordinate or issue input.
                await Pump(3);
                await Server.WaitAssertion(()=>
                {
                    AssertRetiredShell();
                    serverReady=SComp<InputMoverComponent>(r.Body).CanMove && blockers.CanInteract(r.Body,r.Pod) &&
                        !effects.TryGetStatusEffect(r.Body,"StatusEffectBitrunningExitBlindness",out _);
                });
                await r.Client.WaitAssertion(()=>
                {
                    var em=Entities(r);
                    clientReady=em.TryGetEntity(r.NetBody,out var localBody) && r.Client.AttachedEntity==localBody &&
                        em.TryGetEntity(netPod,out var localPod) &&
                        em.TryGetComponent<InputMoverComponent>(localBody.Value,out var mover) && mover.CanMove &&
                        em.System<ActionBlockerSystem>().CanInteract(localBody.Value,localPod.Value);
                });
            }
            Assert.That(serverReady&&clientReady,Is.True,"Original body must recover naturally and synchronize before any further movement or native pod drag.");
            await Server.WaitAssertion(()=>
            {
                StationOwner(r);AssertRetiredShell();
                Assert.That(interactions.InRangeUnobstructed(r.Body,r.Pod),Is.True);
                CheckPublicEconomy();
                Mark($"native exit recovered after {(SGameTiming.CurTime-returnedAt).TotalSeconds:F2}s ordinary ticks; original body/card/mind and kept shell unchanged, both client/server ready");
            });
        }
        HashSet<EntityUid> DomainMaps()
        {
            HashSet<EntityUid> result=[];
            var query=SEntMan.AllEntityQueryEnumerator<BitrunningDomainRuntimeComponent>();
            while(query.MoveNext(out var uid,out _)) result.Add(uid);
            return result;
        }
        IEntityManager Entities(Runner r)=>r.Client.ResolveDependency<IEntityManager>();
        async Task Pump(int count)=>await Pair.RunTicksSync(count);
        void Mark(string message)
        {
            Assert.That(SGameTiming.TimeScale,Is.EqualTo(1f));
            TestContext.Progress.WriteLine($"{message}; round={ticker.RoundId} tick={SGameTiming.CurTick} time={SGameTiming.CurTime}");
        }
        async Task WaitClient(Runner r,Func<bool> predicate,string reason)
        {
            for(var i=0;i<120;i++)
            {
                await Pump(2);
                var done=false;
                await r.Client.WaitPost(()=>done=predicate());
                if(done)return;
            }
            Assert.Fail(reason);
        }
        async Task Key(Runner r,BoundKeyFunction key,BoundKeyState state,NetEntity? target=null,ScreenCoordinates screen=default)
        {
            await r.Client.WaitPost(()=>
            {
                var em=Entities(r);
                var actor=em.GetEntity(r.NetControlled);
                var inputManager=r.Client.ResolveDependency<IInputManager>();
                var input=em.System<Robust.Client.GameObjects.InputSystem>();
                var cursor=target is {} net?em.GetEntity(net):EntityUid.Invalid;
                var coords=em.GetComponent<TransformComponent>(target is null?actor:cursor).Coordinates;
                var timing=r.Client.ResolveDependency<IClientGameTiming>();
                var message=new ClientFullInputCmdMessage(timing.CurTick,timing.TickFraction,inputManager.NetworkBindMap.KeyFunctionID(key))
                {State=state,Coordinates=coords,Uid=cursor,ScreenCoordinates=screen};
                input.HandleInputCommand(r.Client.Session,key,message);
            });
        }
        async Task PressTarget(Runner r,BoundKeyFunction key,EntityUid target)
        {
            NetEntity net=default;
            await Server.WaitAssertion(()=>
            {
                Assert.That(interactions.InRangeUnobstructed(r.Controlled,target),Is.True);
                net=SEntMan.GetNetEntity(target);
            });
            await WaitClient(r,()=>Entities(r).TryGetEntity(net,out _),"actual targeted world entity replicates");
            await Pump(3);
            await Key(r,key,BoundKeyState.Down,net);
            try { await Pump(3); }
            finally { await Key(r,key,BoundKeyState.Up,net); }
            await Pump(3);
        }
        async Task<Vector2> Position(Runner r)
        {
            Vector2 actual=default;
            await Server.WaitAssertion(()=>
            {
                Assert.That(r.Session.AttachedEntity,Is.EqualTo(r.Controlled));
                Assert.That(mobState.IsAlive(r.Controlled),Is.True);
                var tx=SComp<TransformComponent>(r.Controlled);
                Assert.That(tx.MapUid,Is.EqualTo(r.InDomain?domainMap:map));
                Assert.That(tx.Coordinates.EntityId,Is.EqualTo(r.InDomain?domainGrid:grid));
                Assert.That(SComp<InputMoverComponent>(r.Controlled).CanMove,Is.True);
                actual=tx.Coordinates.Position;
            });
            return actual;
        }
        static void CheckAt(Vector2 actual,int x,int y)
        {
            Assert.That(actual.X,Is.EqualTo(x+.5f).Within(.13f));
            Assert.That(actual.Y,Is.EqualTo(y+.5f).Within(.13f));
        }
        async Task WalkAxis(Runner r,float goal,bool horizontal)
        {
            var pos=await Position(r);
            var lateral=horizontal?pos.Y:pos.X;
            for(var attempt=0;attempt<64;attempt++)
            {
                pos=await Position(r);
                var delta=goal-(horizontal?pos.X:pos.Y);
                if(MathF.Abs(delta)<=.13f)
                {
                    Assert.That(horizontal?pos.Y:pos.X,Is.EqualTo(lateral).Within(.20f));
                    return;
                }
                BoundKeyFunction key=horizontal?(delta>0?EngineKeyFunctions.MoveRight:EngineKeyFunctions.MoveLeft):
                    (delta>0?EngineKeyFunctions.MoveUp:EngineKeyFunctions.MoveDown);
                await Key(r,key,BoundKeyState.Down);
                try { await Pump(MathF.Abs(delta)>.40f?5:1); }
                finally { await Key(r,key,BoundKeyState.Up); }
                await Pump(5);
            }
            Assert.Fail($"Native authored station walking did not reach coordinate {goal} (horizontal={horizontal}); last {pos}.");
        }
        async Task SendZ()
        {
            await Client.WaitPost(()=>Client.ResolveDependency<IInputManager>().KeyDown(
                new KeyEventArgs(Keyboard.Key.Z,false,false,false,false,false,0)));
            try { await Pair.RunTicksSync(3); }
            finally
            {
                await Client.WaitPost(()=>Client.ResolveDependency<IInputManager>().KeyUp(
                    new KeyEventArgs(Keyboard.Key.Z,false,false,false,false,false,0)));
            }
            await Pair.RunTicksSync(3);
        }

        async Task NativeDirection(bool pull)
        {
            // Client input throttling uses genuine wall RealTime, not accelerated test game ticks.
            // Wait through the full real limiter interval after the preceding physical KeyUp, without
            // ticking either game, changing clock/limiter state or replacing the native input route.
            var interval=TimeSpan.FromMilliseconds(250);
            var previousReleased=_lastNativeDirectionReleasedReal;
            var wait=Stopwatch.StartNew();
            if(previousReleased is {} previous)
            {
                TimeSpan now=default;
                await Client.WaitAssertion(()=>now=CGameTiming.RealTime);
                while(now-previous<interval && wait.Elapsed<TimeSpan.FromSeconds(2))
                {
                    var remaining=interval-(now-previous);
                    await Task.Delay(TimeSpan.FromMilliseconds(Math.Max(1,Math.Ceiling(remaining.TotalMilliseconds))));
                    await Client.WaitAssertion(()=>now=CGameTiming.RealTime);
                }
                Assert.That(now-previous,Is.GreaterThanOrEqualTo(interval),"Native physical direction pacing must respect actual client RealTime; no limiter reset or fallback.");
            }
            var waited=wait.Elapsed;
            TimeSpan keyDownAt=default;
            var physical=pull?Keyboard.Key.PageUp:Keyboard.Key.PageDown;
            await Client.WaitPost(()=>
            {
                keyDownAt=CGameTiming.RealTime;
                var input=Client.ResolveDependency<IInputManager>();
                input.KeyDown(new KeyEventArgs(Keyboard.Key.Control,false,false,true,false,false,0));
                input.KeyDown(new KeyEventArgs(physical,false,false,true,false,false,0));
            });
            try { await Pair.RunTicksSync(Pair.SecondsToTicks(.25f)); }
            finally
            {
                await Client.WaitPost(()=>
                {
                    var input=Client.ResolveDependency<IInputManager>();
                    input.KeyUp(new KeyEventArgs(physical,false,false,true,false,false,0));
                    input.KeyUp(new KeyEventArgs(Keyboard.Key.Control,false,false,false,false,false,0));
                    _lastNativeDirectionReleasedReal=CGameTiming.RealTime;
                });
            }
            await Pair.RunTicksSync(2);
            if(previousReleased is {} previousKeyUp)
            {
                var elapsed=keyDownAt-previousKeyUp;
                Assert.That(elapsed,Is.GreaterThanOrEqualTo(interval),"Actual next physical KeyDown must follow the prior KeyUp by at least the native client limiter interval.");
                var observation=$"physical direction pace #{++_nativeDirectionPaceChecks}: prior client KeyUp={previousKeyUp}, next client KeyDown={keyDownAt}, elapsed={elapsed.TotalMilliseconds:F3}ms, wall wait={waited.TotalMilliseconds:F3}ms";
                // Preserve per-direction raw evidence without overflowing the original bounded 512-line stage trace.
                TestContext.WriteLine(observation);
                if(_nativeDirectionPaceChecks==1)
                    await Server.WaitAssertion(()=>Mark(observation));
            }
        }

    }
    // Same native pointer dispatch contract as the project's verified UI6 test, but with actual earned points.
    private async Task ClickCanonicalPaidDeployment(NetEntity netConsole)
    {
        IUserInterfaceManager Manager()=>Client.ResolveDependency<IUserInterfaceManager>();
        QuantumConsoleWindow Window()=>Manager().WindowRoot.Children.OfType<QuantumConsoleWindow>().Single(w=>w.IsOpen);
        QuantumConsoleBoundUiState State()
        {
            Assert.That(CEntMan.System<SharedUserInterfaceSystem>().TryGetUiState<QuantumConsoleBoundUiState>(
                CEntMan.GetEntity(netConsole),QuantumConsoleUiKey.Key,out var state),Is.True);
            return state!;
        }
        async Task Click(Func<Button> pick)
        {
            Button button=null!; ScreenCoordinates point=default; Vector2 rel=default,px=default;
            await Client.WaitAssertion(()=>
            {
                button=pick(); Assert.That(button.VisibleInTree && !button.Disabled,Is.True);
                Assert.That(button.Mode,Is.EqualTo(BaseButton.ActionMode.Release));
                point=new ScreenCoordinates(button.GlobalPixelPosition+button.PixelSize/2,button.Window!.Id);
                Assert.That(Manager().MouseGetControl(point),Is.SameAs(button));
                rel=point.Position/button.UIScale-button.GlobalPosition; px=point.Position-button.GlobalPixelPosition;
            });
            await Client.DoGuiEvent(button,new GUIBoundKeyEventArgs(EngineKeyFunctions.UIClick,BoundKeyState.Down,point,true,rel,px));
            await Client.WaitAssertion(()=>Assert.That(Manager().ControlFocused,Is.SameAs(button)));
            await Client.DoGuiEvent(button,new GUIBoundKeyEventArgs(EngineKeyFunctions.UIClick,BoundKeyState.Up,point,true,rel,px));
            await Client.WaitAssertion(()=>Assert.That(Manager().ControlFocused,Is.Null));
            await Pair.RunTicksSync(6); await Pair.RunUntilSynced();
        }
        bool fishingVisible=false;
        await Client.WaitAssertion(()=>
        {
            Assert.That(State().ServerPoints,Is.EqualTo(2)); Assert.That(State().ScannerTier,Is.EqualTo(1));
            var listing=State().Domains.Single(d=>d.Id==PublicDomain);
            Assert.That(listing.Cost,Is.EqualTo(2)); Assert.That(listing.IsFishing,Is.True);
            Assert.That(listing.DeployAvailability,Is.EqualTo(QuantumDeployAvailability.Available));
            fishingVisible=!Descendants<Button>(Window()).Single(b=>b.Name=="RandomButton").VisibleInTree;
        });
        if(!fishingVisible) await Click(()=>Descendants<Button>(Window()).Single(b=>b.Name=="FishingButton"));
        await Click(()=>
        {
            var name=State().Domains.Single(d=>d.Id==PublicDomain).Name;
            var rows=Descendants<BoxContainer>(Window()).Single(b=>b.Name=="DomainList").Children.OfType<BoxContainer>();
            var row=rows.Single(x=>Descendants<Button>(x).Any(b=>b.Text==$"▸ {name}"||b.Text==$"▾ {name}"));
            return Descendants<FishingConsoleActionButton>(row).Single();
        });
    }
    private static IEnumerable<T> Descendants<T>(Control parent) where T : Control
    {
        foreach (var child in parent.Children)
        {
            if (child is T match)
                yield return match;
            foreach (var matchChild in Descendants<T>(child))
                yield return matchChild;
        }
    }
}


