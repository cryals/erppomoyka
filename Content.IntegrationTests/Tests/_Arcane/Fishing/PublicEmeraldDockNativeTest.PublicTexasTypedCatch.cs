// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using System.Diagnostics;
using System.Linq;
using System.Numerics;
using Content.Arcane.Client.Fishing;
using Content.Arcane.Common.Bitrunning.Components;
using Content.Arcane.Common.Input;
using Content.Arcane.Server.Achievements;
using Content.Arcane.Server.Bitrunning.Components;
using Content.Arcane.Server.Bitrunning.Systems;
using Content.Arcane.Server.Fishing;
using Content.Arcane.Server.Fishing.Weather;
using Content.Arcane.Server.Fishing.Workbench;
using Content.Arcane.Shared.Bitrunning;
using Content.Arcane.Shared.Bitrunning.Components;
using Content.Arcane.Shared.Bitrunning.Systems;
using Content.Arcane.Shared.Fishing;
using Content.Client.Gameplay;
using Content.Client.Interaction;
using Content.Goobstation.Shared.Fishing.Components;
using Content.Goobstation.Shared.Fishing.Events;
using Content.Goobstation.Shared.Fishing.Systems;
using Content.IntegrationTests.Pair;
using Content.Server.GameTicking;
using Content.Server.Power.EntitySystems;
using Content.Server.Station.Systems;
using Content.Shared.ActionBlocker;
using Content.Shared.Actions;
using Content.Shared.Actions.Components;
using Content.Shared.DeviceLinking;
using Content.Shared.Doors.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Input;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Item;
using Content.Shared.Mind;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Power.EntitySystems;
using Content.Shared.Roles;
using Content.Shared.Storage.Components;
using Content.Shared.Throwing;
using Robust.Client.Input;
using Robust.Client.State;
using Robust.Client.Timing;
using Robust.Server.Player;
using Robust.Shared.Containers;
using Robust.Shared.Enums;
using Robust.Shared.GameObjects;
using Robust.Shared.Input;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Network;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Player;
using Robust.UnitTesting;
using Robust.UnitTesting.Pool;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._Arcane.Fishing;

public sealed partial class PublicEmeraldDockNativeTest
{
    private sealed class TypedTxRunner(RobustIntegrationTest.ClientIntegrationInstance client,ICommonSession session,
        EntityUid body,EntityUid mind,EntityUid card,EntityUid pod,NetEntity netBody)
    {
        internal readonly RobustIntegrationTest.ClientIntegrationInstance Client=client;
        internal readonly ICommonSession Session=session;
        internal readonly EntityUid Body=body,Mind=mind,Card=card,Pod=pod;
        internal readonly NetEntity NetBody=netBody;
        internal EntityUid Avatar,Rod;
        internal NetEntity NetAvatar;
        internal bool InDomain;
        internal TimeSpan? LastRelease;
        internal EntityUid Controlled=>InDomain?Avatar:Body;
        internal NetEntity NetControlled=>InDomain?NetAvatar:NetBody;
    }

    // Continuation of exact paid fixture; no new run, points, fish/loot seeding, direct admission, RNG,
    // fishing-event substitute or position writes. Both real sessions coexist until the sole delivery.
    private async Task PlayTypedPublicTexasTwoClient(PublicRodOwnerRun ctx,Func<Task> connectOwner)
    {
        var f=ctx.Funding;var d=ctx.Domain;var owner=ServerSession!;
        var first=new TypedTxRunner(Client,owner,f.Body,f.Mind,f.Card,f.Pod,f.NetBody){Avatar=d.Avatar,Rod=ctx.Carrier,InDomain=true,LastRelease=_lastNativeDirectionReleasedReal};
        var cycle=SEntMan.System<FloatCycleSystem>();var projection=SEntMan.System<PrivateStationFloatProjectionSystem>();
        var typed=SEntMan.System<PublicTexasProjectionResultSystem>();var loaners=SEntMan.System<LoneStarLoanerAuthoritySystem>();
        var minds=SEntMan.System<SharedMindSystem>();var cards=SEntMan.System<BitrunningPointsSystem>();var inventory=SEntMan.System<InventorySystem>();
        var hands=SEntMan.System<SharedHandsSystem>();var containers=SEntMan.System<SharedContainerSystem>();var power=SEntMan.System<SharedPowerReceiverSystem>();
        var interaction=SEntMan.System<SharedInteractionSystem>();var blockers=SEntMan.System<ActionBlockerSystem>();var byteforge=SEntMan.System<ByteforgeSystem>();
        var manager=SEntMan.System<AchievementManager>();var ach=SEntMan.System<AchievementSystem>();var probe=SEntMan.System<PublicTexasTypedNativeProbeSystem>();
        var achievement=SProtoMan.Index<AchievementPrototype>("LegendaryFisher");var stationSystem=SEntMan.System<ServerStationSystem>();
        var ticker=SEntMan.System<ServerGameTicker>();QuantumServerComponent run=null!;PublicTexasProjectionResultSystem.Gate gate=null!;
        Guid generation=default;EntityUid otherPod=default,otherMind=default;uint ownerBefore=0,otherBefore=0;int pointsBefore=0,pulseBefore=0;
        EntityUid? cache=null;uint earned=0;int earnedServer=0;
        HashSet<EntityUid> fish=[],junk=[];HashSet<Guid> typedKeys=[];HashSet<(EntityUid,uint)> casts=[];
        Dictionary<TypedTxRunner,int> caught=[],achievementBefore=[];HashSet<EntityUid> rewardsBefore=[],fishBefore=[];
        await Server.WaitAssertion(()=>
        {
            run=SComp<QuantumServerComponent>(f.Server);gate=SComp<PublicTexasProjectionRunGateComponent>(d.Map).Authority!;
            Assert.That(typed.IsCanonicalRunBound(f.Server,run),Is.True);Assert.That(gate.Run,Is.SameAs(run));Assert.That(gate.Generation,Is.Not.EqualTo(Guid.Empty));
            Assert.That(run.ObjectivePoints,Is.Zero);Assert.That(run.ActiveConnections,Is.EquivalentTo(new[]{d.Avatar}));
            Assert.That(typed.IsRunForActor(d.Avatar)&&projection.RequiresPersonalProjection(d.Avatar),Is.True);
            Assert.That(projection.TryCapture(d.Avatar,ctx.Carrier,out _),Is.False,"Personal owner cannot fall back to ordinary basic cast before native carrier binding.");
            Assert.That(hands.GetActiveItem(d.Avatar),Is.EqualTo(ctx.Carrier));first.NetAvatar=SEntMan.GetNetEntity(d.Avatar);
            ownerBefore=Account(first);Assert.That(ownerBefore,Is.EqualTo(f.Balance-ctx.Paid));pointsBefore=run.Points;pulseBefore=SComp<ByteforgeComponent>(f.Byteforge).VisualPulseSerial;
            fishBefore=PhysicalFish();rewardsBefore=PaidOnMap("CrateBitrunSecureReward",f.Map);Assert.That(rewardsBefore,Is.EquivalentTo(f.TexasCrates.Keys));
            Assert.That(manager.IsLoaded(owner),Is.True);Assert.That(ach.CanProgress(d.Avatar,out var eligible)&&ReferenceEquals(eligible,owner),Is.True);
            achievementBefore[first]=manager.BuildData(owner,achievement).Progress;caught[first]=0;
            Assert.That(manager.IsUnlocked(owner,"LegendaryFisher"),Is.False);
            Assert.That(f.Apcs,Has.Length.EqualTo(144));Assert.That(PaidOnMap("APCHyperCapacity",f.Map),Is.EquivalentTo(f.Apcs));
        });
        // Allocate the independent pair without joining yet; the first negative is on the original client alone.
        await using var other=await PoolManager.GetServerClient(new PoolSettings{Connected=false,Fresh=true,Destructive=true,Map=PoolManager.TestMap});
        ICommonSession? otherSession=null;TypedTxRunner second=null!;bool otherConnected=false;
        try
        {
        var denied=await Request(first,new Vector2(11.5f,11.5f));await Pump(10);
        await Server.WaitAssertion(()=>
        {
            Assert.That(cycle.GetState(d.Avatar),Is.Null);Assert.That(SComp<FishingRodComponent>(ctx.Carrier).FishingLure,Is.Null);
            Assert.That(SComp<ActionComponent>(denied.Action),Is.SameAs(denied.Identity));Assert.That(denied.Identity.AttachedEntity,Is.EqualTo(first.Avatar));
            Assert.That(denied.Identity.Cooldown.HasValue,Is.True);var rejected=denied.Identity.Cooldown!.Value;
            Assert.That(rejected.Start,Is.GreaterThanOrEqualTo(denied.ReadyAt));Assert.That(rejected.End,Is.GreaterThan(SGameTiming.CurTime));Assert.That(rejected.End-rejected.Start,Is.EqualTo(TimeSpan.FromSeconds(2.5)));Assert.That(gate.Committed,Is.Empty);Assert.That(run.ObjectivePoints,Is.Zero);
            Assert.That(Account(first),Is.EqualTo(ownerBefore));Assert.That(manager.BuildData(owner,achievement).Progress,Is.EqualTo(achievementBefore[first]));
        });
        await connectOwner();
        await Server.WaitAssertion(()=>
        {
            Assert.That(projection.TryCapture(d.Avatar,ctx.Carrier,out var observed),Is.True);Assert.That(projection.IsPublicProjection(observed),Is.True);
            Assert.That(observed.Scope.Rod,Is.EqualTo(ctx.Original));Assert.That(observed.Gear,Is.EqualTo(ctx.Gear));Assert.That(observed.Portion,Is.Null);
            generation=observed.Generation;Assert.That(generation,Is.Not.EqualTo(Guid.Empty));Assert.That(generation,Is.EqualTo(ctx.Generation));
            Assert.That(SComp<TransformComponent>(ctx.Original).ParentUid,Is.EqualTo(ctx.Escrow));
        });
        // Independent real transport against this same server; second account starts at zero.
            await Server.WaitAssertion(()=>
            {
                _=SSpawnAtPosition("CableApcExtension",PaidStationCell(f,4,0));_=SSpawnAtPosition("CableApcExtension",PaidStationCell(f,5,0));
                otherPod=SSpawnAtPosition("Netpod",PaidStationCell(f,5,0));
                SEntMan.System<SharedDeviceLinkSystem>().SaveLinks(null,f.Server,otherPod,[("BitrunningServerSource","BitrunningNetpodSink")]);
                Assert.That(SComp<NetpodComponent>(otherPod).LinkedServer,Is.EqualTo(f.Server));
            });
            await WaitServer(()=>power.IsPowered(otherPod),"second actual pod powered",240);
            await other.Client.Connect(Server);otherConnected=true;
            await WaitServer(()=>{otherSession=Server.ResolveDependency<IPlayerManager>().Sessions.SingleOrDefault(p=>p.UserId!=owner.UserId&&p.Status==SessionStatus.InGame);return otherSession!=null;},"second actual late session",240);
            await Server.WaitAssertion(()=>{Assert.That(otherSession!.AttachedEntity,Is.Null);ticker.PlayerJoinGame(otherSession,silent:true);});await Pump(4);
            await Server.WaitAssertion(()=>
            {
                Assert.That(otherSession!.AttachedEntity,Is.Null);
                var body=SSpawnAtPosition("MobHuman",PaidStationCell(f,5,1));var card=SSpawnAtPosition("PassengerIDCard",PaidStationCell(f,5,1));
                var uniform=SSpawnAtPosition("ClothingUniformJumpsuitColorGrey",PaidStationCell(f,5,1));
                Assert.That(inventory.TryEquip(body,uniform,"jumpsuit"),Is.True);Assert.That(inventory.TryEquip(body,card,"id"),Is.True);
                var created=minds.CreateMind(otherSession.UserId,"Ordinary TX rental acceptance");otherMind=created.Owner;minds.TransferTo(otherMind,body,mind:created.Comp);
                SEntMan.System<SharedRoleSystem>().MindAddJobRole(otherMind,silent:true,jobPrototype:"Passenger");
                second=new(other.Client,otherSession,body,otherMind,card,otherPod,SEntMan.GetNetEntity(body));
                Assert.That(stationSystem.GetOwningStation(body),Is.EqualTo(f.Station));Assert.That(otherMind,Is.Not.EqualTo(f.Mind));Assert.That(card,Is.Not.EqualTo(f.Card));
                otherBefore=Account(second);Assert.That(otherBefore,Is.Zero);Assert.That(otherSession.UserId,Is.Not.EqualTo(owner.UserId));
            });
            await other.Client.WaitPost(()=>other.Client.ResolveDependency<IStateManager>().RequestStateChange<GameplayState>());
            await WaitClient(second,()=>Entities(second).TryGetEntity(second.NetBody,out var local)&&second.Client.AttachedEntity==local,"second original body replicates");
            await WaitServer(()=>manager.IsLoaded(second.Session)&&ach.CanProgress(second.Body,out var eligible)&&ReferenceEquals(eligible,second.Session),"actual second achievement account",240);
            await Server.WaitAssertion(()=>{achievementBefore[second]=manager.BuildData(second.Session,achievement).Progress;Assert.That(achievementBefore[second],Is.Zero);Assert.That(manager.IsUnlocked(second.Session,"LegendaryFisher"),Is.False);caught[second]=0;});
            NetEntity netPod=default;float screenX=0;
            await Server.WaitAssertion(()=>{Assert.That(interaction.InRangeUnobstructed(second.Body,second.Pod),Is.True);Assert.That(SComp<NetpodComponent>(second.Pod).Occupant,Is.Null);netPod=SEntMan.GetNetEntity(second.Pod);});
            await other.Client.WaitAssertion(()=>screenX=Entities(second).System<DragDropSystem>().Deadzone+1f);
            await Key(second,EngineKeyFunctions.Use,BoundKeyState.Down,second.NetBody,new ScreenCoordinates(screenX,0f,WindowId.Main));
            try{await Pump(3);}finally{await Key(second,EngineKeyFunctions.Use,BoundKeyState.Up,netPod,new ScreenCoordinates(0f,0f,WindowId.Main));}
            await WaitServer(()=>SComp<NetpodComponent>(second.Pod).Occupant==second.Body,"native second body insertion",60);
            await WaitServer(()=>{if(second.Session.AttachedEntity is {} a&&a!=second.Body)second.Avatar=a;return second.Avatar.IsValid();},"native second admission",240);
            await Server.WaitAssertion(()=>
            {
                second.InDomain=true;second.NetAvatar=SEntMan.GetNetEntity(second.Avatar);CheckActive(first);CheckActive(second);
                Assert.That(run.ActiveConnections,Is.EquivalentTo(new[]{first.Avatar,second.Avatar}));Assert.That(projection.RequiresPersonalProjection(second.Avatar),Is.False);
                Assert.That(ach.CanProgress(second.Avatar,out var eligible)&&ReferenceEquals(eligible,second.Session),Is.True);
                // West rack's exact untouched original basic loaner (owner selected the nearer east rack).
                second.Rod=PaidOnMap(LoneStarLoanerRuntimeComponent.Prototype,d.Map).Single(uid=>SComp<TransformComponent>(uid).Coordinates==new EntityCoordinates(d.Grid,new Vector2(4.52f,21.39f)));
                Assert.That(d.OriginalStock,Does.Contain(second.Rod));Assert.That(second.Rod,Is.Not.EqualTo(first.Rod));
                Assert.That(projection.HasCarrierEvidence(second.Rod),Is.False);
            });
            await WaitClient(second,()=>Entities(second).TryGetEntity(second.NetAvatar,out var local)&&second.Client.AttachedEntity==local,"second actual avatar attached");
            await WaitServer(()=>SComp<InputMoverComponent>(second.Avatar).CanMove&&blockers.CanInteract(second.Avatar,second.Avatar),"natural second mobility",240);
            At(await Position(second),5,19);await Walk(second,[(6,19),(6,20),(6,21)]);await Press(second,EngineKeyFunctions.Use,second.Rod);
            await Server.WaitAssertion(()=>{Assert.That(hands.GetActiveItem(second.Avatar),Is.EqualTo(second.Rod));Assert.That(loaners.CanUse(second.Avatar,second.Rod),Is.True);Assert.That(projection.TryCapture(second.Avatar,second.Rod,out _),Is.False);});
            await Walk(second,[(6,20),(6,19)]);await Door(second,ctx.South,true);await Walk(second,[(6,18),(6,17)]);await Door(second,ctx.South,false);
            await Walk(second,[(6,16),(6,15),(6,14),(6,13),(6,12),(6,11),(6,10),(7,10),(8,10)]);
            At(await Position(first),7,11);At(await Position(second),8,10);
            await Server.WaitAssertion(()=>
            {
                // Real foreign actor and original carrier; passive custody read must not grant other user.
                Assert.That(projection.TryCapture(second.Avatar,first.Rod,out _),Is.False);
                Assert.That(gate.Committed,Is.Empty);Assert.That(gate.Token,Is.Null);probe.Arm(d.Map);
                var originalContents=SComp<EntityStorageComponent>(d.Crate).Contents.ContainedEntities.ToHashSet();
                Assert.That(byteforge.TryFillRewardCacheWithLoot(d.Crate,run),Is.False,"Bound run can never fill an arbitrary original storage via the generic API.");
                Assert.That(SComp<EntityStorageComponent>(d.Crate).Contents.ContainedEntities,Is.EquivalentTo(originalContents));CheckEconomy();
            });
            await LegacyBoundNegative(second);
            // Adversarial Native RequestPerformAction from other actual session with the owner's action UID,
            // which is not the other actor's action. The denial must not touch the legitimate original cooldown.
            NetEntity foreignAction=default;NetCoordinates foreignTarget=default;ActionComponent originalAction=null!;TimeSpan? oldCooldown=null;
            await Server.WaitAssertion(()=>{var uid=SComp<FishingRodComponent>(first.Rod).ThrowLureActionEntity!.Value;originalAction=SComp<ActionComponent>(uid);Assert.That(originalAction.AttachedEntity,Is.EqualTo(first.Avatar));Assert.That(originalAction.Cooldown?.End is not {} until||until<=SGameTiming.CurTime,Is.True);oldCooldown=originalAction.Cooldown?.End;foreignAction=SEntMan.GetNetEntity(uid);foreignTarget=SEntMan.GetNetCoordinates(new EntityCoordinates(d.Grid,new Vector2(11.5f,11.5f)));});
            await second.Client.WaitPost(()=>Entities(second).EntityNetManager.SendSystemNetworkMessage(new RequestPerformActionEvent(foreignAction,foreignTarget)));await Pump(10);
            await Server.WaitAssertion(()=>{Assert.That(cycle.GetState(first.Avatar),Is.Null);Assert.That(cycle.GetState(second.Avatar),Is.Null);Assert.That(originalAction.Cooldown?.End,Is.EqualTo(oldCooldown));Assert.That(projection.TryCapture(second.Avatar,first.Rod,out _),Is.False);Assert.That(projection.TryCapture(first.Avatar,first.Rod,out var p)&&p.Generation==generation,Is.True);CheckEconomy();});
            // Bounded real core catch acceptance: qualify both actors and a fish beyond the objective cap.
            // Any natural junk must pass Catch's separate typed-outcome checks; its appearance is stochastic.
            // Do not hold the native delivery/return path open solely to obtain a mixed witness.
            // No seed/selected species/retry of the same lure.
            for(var n=0;n<40&&(fish.Count<6||caught[first]<2||caught[second]<2);n++)
                await Catch(n%2==0?first:second,n);
            await Server.WaitAssertion(()=>
            {
                Assert.That(fish.Count,Is.GreaterThanOrEqualTo(6));
                Assert.That(caught[first],Is.GreaterThanOrEqualTo(2));Assert.That(caught[second],Is.GreaterThanOrEqualTo(2));Assert.That(gate.ObjectiveFish.Count,Is.EqualTo(5));Assert.That(cache,Is.Not.Null);
                Assert.That(caught[first]+caught[second],Is.EqualTo(fish.Count));
                Assert.That(gate.Committed.Keys,Is.EquivalentTo(fish.Concat(junk)));
                Assert.That(junk.Count,Is.EqualTo(gate.Committed.Values.Count(t=>t.Outcome.Kind==FishingCatchKind.Junk)));
                TestContext.WriteLine($"Actual TX core catch acceptance: {fish.Count} physical fish ({caught[first]}/{caught[second]}); natural junk witness: {junk.Count} ({(junk.Count==0?"not witnessed in this run; no junk coverage claimed":"witnessed; per-catch junk assertions passed")}).");
                Assert.That(gate.PaidAccounts.Keys,Is.EquivalentTo(new[]{first.Card,second.Card}));CheckEconomy();
                Assert.That(projection.TryReadPublicEscrow(ctx.Escrow,out var r,out var ready)&&!ready,Is.True);Assert.That(r.Landed,Is.EquivalentTo(gate.Committed.Values.Where(t=>t.Owner.Avatar==first.Avatar).Select(t=>t.Result!.Value)));
                Assert.That(r.Unspent,Is.Empty);Assert.That(r.Spent,Is.Empty);Assert.That(r.Active||r.Uncertain,Is.False);Assert.That(r.Rod,Is.EqualTo(ctx.Original));Assert.That(r.Parts,Is.EquivalentTo(ctx.Parts));
            });
            // Sole real mapped cache; actual native pull, walking, pointer physics + sensor.
            await Walk(first,[(6,11),(6,12),(6,13),(6,14),(6,15),(6,16),(6,17)]);await Door(first,ctx.South,true);
            await Walk(first,[(6,18),(6,19)]);await Door(first,ctx.South,false);
            var token=cache!.Value;
            PublicTexasProjectionResultSystem.Sensor west=null!,east=null!;
            PublicTexasProjectionResultSystem.Token originalToken=null!;
            PublicTexasProjectionResultSystem.Forge originalForge=null!;
            await Server.WaitAssertion(()=>
            {
                // Both mapped fixtures are legitimate contacts; freeze their original identities before pulling.
                Assert.That(gate.Sensors.Count,Is.EqualTo(2));
                west=gate.Sensors.Values.Single(s=>s.Center==new Vector2(5.5f,21.5f));
                east=gate.Sensors.Values.Single(s=>s.Center==new Vector2(6.5f,21.5f));
                Assert.That(west.Uid,Is.Not.EqualTo(east.Uid));CheckOriginalSensor(west);CheckOriginalSensor(east);
                Assert.That(gate.Delivery,Is.Null);originalToken=gate.Token!;
                Assert.That(originalToken.Uid,Is.EqualTo(token));Assert.That(SComp<PhysicsComponent>(token),Is.SameAs(originalToken.Body));
                Assert.That(SComp<FixturesComponent>(token).Fixtures["fix1"],Is.SameAs(originalToken.Fixture));
                originalForge=gate.Forge;Assert.That(originalForge.Uid,Is.EqualTo(f.Byteforge));
                Assert.That(SComp<ByteforgeComponent>(f.Byteforge),Is.SameAs(originalForge.Identity));
            });
            await Press(first,ContentKeyFunctions.TryPullObject,token);
            string? originalJoint=null;
            await Server.WaitAssertion(()=>{originalJoint=SComp<PullableComponent>(token).PullJointId;Assert.That(originalJoint,Is.Not.Null);CheckPull();});
            await Walk(first,[(5,19),(5,20)],token,originalJoint);await Pump(15);
            await Server.WaitAssertion(()=>
            {
                CheckPull();
                Assert.That(gate.Sensors.Count,Is.EqualTo(2));Assert.That(SComp<PhysicsComponent>(first.Avatar).LinearVelocity.Length(),Is.LessThan(.05f));
                Assert.That(byteforge.TryDeliverObjectiveCargoToByteforge(f.Server,token,true),Is.False,"Direct helper may not redeem original token before a native sensor encounter.");CheckEconomy();
            });
            await Press(first,ContentKeyFunctions.MovePulledObject,west.Uid);
            await WaitServer(()=>SEntMan.Deleted(token),"original cache reached native sensor by real pull physics",60);
            await Server.WaitAssertion(()=>
            {
                Assert.That(gate.Delivered&&run.CompletionLootDelivered&&!gate.Failed,Is.True);
                var delivery=gate.Delivery!;Assert.That(delivery,Is.Not.Null);
                Assert.That(delivery.Gate,Is.SameAs(gate));Assert.That(delivery.Token,Is.SameAs(originalToken));
                Assert.That(delivery.Gate.Forge,Is.SameAs(originalForge));Assert.That(SComp<ByteforgeComponent>(f.Byteforge),Is.SameAs(originalForge.Identity));
                Assert.That(delivery.PulseBefore,Is.EqualTo(pulseBefore));
                // The pointer addresses the west marker, but the pulled token may first touch its east neighbor.
                CheckOriginalSensor(west);CheckOriginalSensor(east);
                Assert.That(ReferenceEquals(delivery.Sensor,west)||ReferenceEquals(delivery.Sensor,east),Is.True,
                    "The native collision ticket must name one of the two original mapped fixtures.");
                Assert.That(SComp<ByteforgeComponent>(f.Byteforge).VisualPulseSerial,Is.EqualTo(pulseBefore+1));
                var reward=PaidOnMap("CrateBitrunSecureReward",f.Map).Except(rewardsBefore).Single();Assert.That(delivery.Reward,Is.EqualTo(reward));
                Assert.That(SComp<TransformComponent>(reward).GridUid,Is.EqualTo(f.Grid));Assert.That(SComp<EntityStorageComponent>(reward).Contents.ContainedEntities,Is.EquivalentTo(delivery.Initial.Concat(delivery.Inserted)));
                Assert.That(delivery.Inserted,Is.Not.Empty);Assert.That(byteforge.TryFillRewardCacheWithLoot(reward,run),Is.False);CheckEconomy();
                TestContext.WriteLine($"Actual projected+ordinary TX: {fish.Count} physical fish ({caught[first]}/{caught[second]}) + {junk.Count} junk, one token {token}, pointer {west.Uid}, original sensors {west.Uid}/{east.Uid}, physical contact {delivery.Sensor.Uid}, reward {reward}; two exact station accounts.");
            });
            // Ordinary renter's real mapped exit; owner remains in same active run and later claims escrow.
            await Walk(second,[(7,10),(6,10),(6,11),(6,12),(6,13),(6,14),(6,15),(6,16),(6,17)]);await Door(second,ctx.South,true);
            await Walk(second,[(6,18),(6,19)]);await Door(second,ctx.South,false);await Walk(second,[(6,20),(7,20)]);
            await Door(second,d.Divider,true);await Walk(second,[(8,20),(9,20)]);await Door(second,d.Divider,false);await Walk(second,[(10,20),(11,20),(11,21)]);
            // Same native mapped exit DoAfter as the existing funded Texas route: stand on the marker and wait.
            await WaitServer(()=>second.Session.AttachedEntity==second.Body,"ordinary native mapped return",Pair.SecondsToTicks(12)/2);
            second.InDomain=false;
            await WaitServer(()=>blockers.CanMove(second.Body)&&blockers.CanInteract(second.Body,second.Pod),"ordinary true body recovery",240);
            await WaitClient(second,()=>Entities(second).TryGetEntity(second.NetBody,out var local)&&second.Client.AttachedEntity==local,"ordinary original body reattached");
            await Server.WaitAssertion(()=>
            {
                Assert.That(second.Session.AttachedEntity,Is.EqualTo(second.Body));Assert.That(minds.TryGetMind(second.Body,out var actual,out var m)&&actual==second.Mind&&m.OwnedEntity==second.Body,Is.True);
                Assert.That(inventory.TryGetSlotEntity(second.Body,"id",out var card)&&card==second.Card,Is.True);Assert.That(run.ActiveConnections,Is.EquivalentTo(new[]{first.Avatar}));
                Assert.That(hands.IsHolding(second.Body,second.Rod),Is.False);Assert.That(SComp<TransformComponent>(second.Rod).MapUid,Is.EqualTo(d.Map));
                Assert.That(projection.RequiresPersonalProjection(second.Avatar),Is.False);
                Assert.That(PaidOnMap(LoneStarLoanerRuntimeComponent.Prototype,f.Map),Is.Empty);Assert.That(PaidOnMap(LoneStarLoanerRuntimeComponent.FittedPrototype,f.Map),Is.Empty);
                // The exact caught object is still in the live domain; replay addressed to the returned body must remain evidence-denied as well.
                var oldFish=gate.Committed.Values.First(t=>t.Owner.Avatar==second.Avatar&&t.Outcome.Kind==FishingCatchKind.Fish).Result!.Value;
                var returnedReplay=new FishCaughtEvent(oldFish,second.Body);SEntMan.EventBus.RaiseLocalEvent(oldFish,ref returnedReplay);Assert.That(probe.Generic.Count(uid=>uid==oldFish),Is.EqualTo(2));CheckEconomy();
            });
            await Walk(first,[(5,19),(6,19)]);At(await Position(first),6,19);
            _lastNativeDirectionReleasedReal=first.LastRelease;
            void CheckOriginalSensor(PublicTexasProjectionResultSystem.Sensor s)
            {
                Assert.That(gate.Sensors[s.Uid],Is.SameAs(s));
                Assert.That(SComp<BitrunningObjectiveDeliveryPointComponent>(s.Uid),Is.SameAs(s.Identity));
                var tx=SComp<TransformComponent>(s.Uid);Assert.That(tx,Is.SameAs(s.Transform));Assert.That(tx.MapUid,Is.EqualTo(d.Map));
                Assert.That(tx.Coordinates,Is.EqualTo(new EntityCoordinates(d.Grid,s.Center)));
                Assert.That(SComp<PhysicsComponent>(s.Uid),Is.SameAs(s.Body));
                var fixtures=SComp<FixturesComponent>(s.Uid);Assert.That(fixtures,Is.SameAs(s.Fixtures));
                Assert.That(fixtures.Fixtures["sensor"],Is.SameAs(s.Fixture));
            }
            void CheckPull(){Assert.That(SComp<PullerComponent>(first.Avatar).Pulling,Is.EqualTo(token));Assert.That(SComp<PullableComponent>(token).Puller,Is.EqualTo(first.Avatar));Assert.That(SComp<PullableComponent>(token).PullJointId,Is.EqualTo(originalJoint));Assert.That(run.CompletionLootDelivered,Is.False);}
        }
        finally
        {
            await Client.WaitPost(()=>Client.ResolveDependency<IInputManager>().ReleaseAllKeys());
            if(otherConnected)
            {
                await other.Client.WaitPost(()=>{other.Client.ResolveDependency<IInputManager>().ReleaseAllKeys();var net=other.Client.ResolveDependency<IClientNetManager>();if(net.ServerChannel is {IsConnected:true})net.ClientDisconnect("Typed TX ordinary client cleanup");});
                if(otherSession!=null)await WaitServer(()=>otherSession.Status==SessionStatus.Disconnected,"second real disconnect",240);
                await Server.WaitPost(()=>{if(otherMind.IsValid()&&SEntMan.EntityExists(otherMind))minds.WipeMind(otherMind,SComp<MindComponent>(otherMind));});
                await other.Client.WaitAssertion(()=>Assert.That(other.Client.Session,Is.Null));await other.Server.WaitAssertion(()=>Assert.That(other.Server.ResolveDependency<IPlayerManager>().Sessions,Is.Empty));other.Client.SetConnectTarget(other.Server);otherConnected=false;
            }
            await other.CleanReturnAsync();
        }

        IEntityManager Entities(TypedTxRunner r)=>r.Client.ResolveDependency<IEntityManager>();
        async Task Pump(int count){if(!otherConnected){await Pair.RunTicksSync(count);return;}for(var i=0;i<count;i++){await Pair.RunTicksSync(1);await other.Client.WaitRunTicks(1);await other.Client.WaitIdleAsync();}}
        async Task WaitServer(Func<bool> test,string why,int limit){for(var i=0;i<limit;i++){await Pump(2);var done=false;await Server.WaitAssertion(()=>done=test());if(done)return;}Assert.Fail(why);}
        async Task WaitClient(TypedTxRunner r,Func<bool> test,string why){for(var i=0;i<120;i++){await Pump(2);var done=false;await r.Client.WaitAssertion(()=>done=test());if(done)return;}Assert.Fail(why);}
        HashSet<EntityUid> PhysicalFish(){HashSet<EntityUid> result=[];var q=SEntMan.AllEntityQueryEnumerator<FishComponent,TransformComponent>();while(q.MoveNext(out var uid,out _,out var tx))if(tx.MapUid==d.Map&&!SEntMan.IsQueuedForDeletion(uid))result.Add(uid);return result;}
        uint Account(TypedTxRunner r){var actual=cards.GetPointComp(r.Body);Assert.That(actual?.Owner,Is.EqualTo(r.Card));return actual?.Comp?.Points??0u;}
        void CheckActive(TypedTxRunner r){Assert.That(r.Session.AttachedEntity,Is.EqualTo(r.Avatar));Assert.That(run.ActiveConnections,Does.Contain(r.Avatar));var c=SComp<AvatarConnectionComponent>(r.Avatar);Assert.That(c.OriginalBody,Is.EqualTo(r.Body));Assert.That(c.RunnerMind,Is.EqualTo(r.Mind));Assert.That(c.Netpod,Is.EqualTo(r.Pod));Assert.That(c.Server,Is.EqualTo(f.Server));Assert.That(containers.GetContainer(r.Pod,"netpod-body").ContainedEntities,Is.EquivalentTo(new[]{r.Body}));Assert.That(SComp<TransformComponent>(r.Avatar).MapUid,Is.EqualTo(d.Map));}
        void CheckEconomy(){Assert.That(run.ObjectivePoints,Is.EqualTo(Math.Min(fish.Count,5)));Assert.That(run.ObjectiveCompleted,Is.EqualTo(fish.Count>=5));Assert.That(run.Points,Is.EqualTo(pointsBefore+earnedServer));Assert.That(Account(first),Is.EqualTo(ownerBefore+earned));if(second!=null)Assert.That(Account(second),Is.EqualTo(otherBefore+earned));Assert.That(gate.Failed,Is.False);Assert.That(PhysicalFish(),Is.EquivalentTo(fishBefore.Concat(fish)));Assert.That(PaidOnMap("BitrunningObjectiveCacheStructure",d.Map),Is.Empty);foreach(var (r,count) in caught)Assert.That(manager.BuildData(r.Session,achievement).Progress,Is.EqualTo(achievementBefore[r]+count));
            // TX awards normal account points; MO-only station fragment receipts must remain untouched.
            var lifecycle=SEntMan.System<FishingResearchLifecycleSystem>();Assert.That(lifecycle.TryGetStationRunReceipts(f.Station,out var receipts)&&receipts.IsEmpty,Is.True);Assert.That(lifecycle.TryGetRunReceiptProgress(f.Server,out _),Is.False);
            foreach(var (crate,contents) in f.TexasCrates){Assert.That(SEntMan.Deleted(crate),Is.False);Assert.That(SComp<EntityStorageComponent>(crate).Contents.ContainedEntities,Is.EquivalentTo(contents));}
            Assert.That(SComp<TransformComponent>(ctx.Original).ParentUid,Is.EqualTo(ctx.Escrow));Assert.That(ctx.Parts.All(uid=>!SEntMan.Deleted(uid)&&SComp<TransformComponent>(uid).ParentUid==ctx.Original),Is.True);
        }
        async Task Key(TypedTxRunner r,BoundKeyFunction key,BoundKeyState state,NetEntity? target=null,ScreenCoordinates screen=default)
        {
            await r.Client.WaitPost(()=>{var em=Entities(r);var actor=em.GetEntity(r.NetControlled);var binds=r.Client.ResolveDependency<IInputManager>();var cursor=target is {} net?em.GetEntity(net):EntityUid.Invalid;var timing=r.Client.ResolveDependency<IClientGameTiming>();var msg=new ClientFullInputCmdMessage(timing.CurTick,timing.TickFraction,binds.NetworkBindMap.KeyFunctionID(key)){State=state,Coordinates=em.GetComponent<TransformComponent>(target==null?actor:cursor).Coordinates,Uid=cursor,ScreenCoordinates=screen};em.System<Robust.Client.GameObjects.InputSystem>().HandleInputCommand(r.Client.Session,key,msg);});
        }
        async Task Press(TypedTxRunner r,BoundKeyFunction key,EntityUid target){NetEntity net=default;await Server.WaitAssertion(()=>{Assert.That(interaction.InRangeUnobstructed(r.Controlled,target),Is.True);net=SEntMan.GetNetEntity(target);});await WaitClient(r,()=>Entities(r).TryGetEntity(net,out _),"original target replication");await Key(r,key,BoundKeyState.Down,net);try{await Pump(3);}finally{await Key(r,key,BoundKeyState.Up,net);}await Pump(3);}
        async Task<Vector2> Position(TypedTxRunner r){Vector2 p=default;await Server.WaitAssertion(()=>{Assert.That(r.Session.AttachedEntity,Is.EqualTo(r.Controlled));var tx=SComp<TransformComponent>(r.Controlled);Assert.That(tx.Coordinates.EntityId,Is.EqualTo(r.InDomain?d.Grid:f.Grid));Assert.That(SComp<InputMoverComponent>(r.Controlled).CanMove,Is.True);p=tx.Coordinates.Position;});return p;}
        static void At(Vector2 p,int x,int y){Assert.That(p.X,Is.EqualTo(x+.5f).Within(.13f));Assert.That(p.Y,Is.EqualTo(y+.5f).Within(.13f));}
        async Task Axis(TypedTxRunner r,float goal,bool horizontal){var p=await Position(r);var lateral=horizontal?p.Y:p.X;for(var i=0;i<64;i++){p=await Position(r);var delta=goal-(horizontal?p.X:p.Y);if(MathF.Abs(delta)<=.13f){Assert.That(horizontal?p.Y:p.X,Is.EqualTo(lateral).Within(.20f));return;}var key=horizontal?(delta>0?EngineKeyFunctions.MoveRight:EngineKeyFunctions.MoveLeft):(delta>0?EngineKeyFunctions.MoveUp:EngineKeyFunctions.MoveDown);await Key(r,key,BoundKeyState.Down);try{await Pump(MathF.Abs(delta)>.40f?5:1);}finally{await Key(r,key,BoundKeyState.Up);}await Pump(5);}Assert.Fail($"Native TX movement could not reach {goal}; actual {p}");}
        async Task Walk(TypedTxRunner r,(int X,int Y)[] cells,EntityUid? pulled=null,string? joint=null)
        {
            bool corrected=false;await Key(r,EngineKeyFunctions.Walk,BoundKeyState.Down);
            try{foreach(var (x,y) in cells){var p=await Position(r);var goal=new Vector2(x+.5f,y+.5f);var dx=MathF.Abs(goal.X-p.X);var dy=MathF.Abs(goal.Y-p.Y);Assert.That(dx<.22f||dy<.22f,Is.True);var horizontal=dx>dy;await Axis(r,horizontal?goal.X:goal.Y,horizontal);p=await Position(r);
                if(pulled is {} token&&MathF.Abs(horizontal?p.Y-goal.Y:p.X-goal.X)>.13f){Assert.That(corrected,Is.False);corrected=true;await Server.WaitAssertion(()=>CheckOriginalJoint(token));Assert.That(((int)MathF.Floor(p.X),(int)MathF.Floor(p.Y)),Is.EqualTo((x,y)));Assert.That(horizontal?p.Y:p.X,Is.EqualTo(horizontal?goal.Y:goal.X).Within(.20f));await Pump(15);p=await Position(r);Assert.That(((int)MathF.Floor(p.X),(int)MathF.Floor(p.Y)),Is.EqualTo((x,y)));Assert.That(horizontal?p.Y:p.X,Is.EqualTo(horizontal?goal.Y:goal.X).Within(.20f));await Server.WaitAssertion(()=>{CheckOriginalJoint(token);Assert.That(SComp<PhysicsComponent>(r.Avatar).LinearVelocity.Length(),Is.LessThan(.05f));});if(MathF.Abs(horizontal?p.Y-goal.Y:p.X-goal.X)>.13f)await Axis(r,horizontal?goal.Y:goal.X,!horizontal);await Pump(15);await Server.WaitAssertion(()=>CheckOriginalJoint(token));}
                At(await Position(r),x,y);}}
            finally{await Key(r,EngineKeyFunctions.Walk,BoundKeyState.Up);}
            void CheckOriginalJoint(EntityUid token){Assert.That(SComp<PullerComponent>(r.Avatar).Pulling,Is.EqualTo(token));Assert.That(SComp<PullableComponent>(token).Puller,Is.EqualTo(r.Avatar));Assert.That(SComp<PullableComponent>(token).PullJointId,Is.EqualTo(joint));Assert.That(run.CompletionLootDelivered,Is.False);}
        }
        async Task Door(TypedTxRunner r,EntityUid door,bool open){await Server.WaitAssertion(()=>Assert.That(SComp<DoorComponent>(door).State,Is.EqualTo(open?DoorState.Closed:DoorState.Open)));await Press(r,ContentKeyFunctions.ActivateItemInWorld,door);await Pump(Pair.SecondsToTicks(.8f));await Server.WaitAssertion(()=>Assert.That(SComp<DoorComponent>(door).State,Is.EqualTo(open?DoorState.Open:DoorState.Closed)));}
        // Controlled extra base rod is a fixture, not issued gear or a granted entitlement. The
        // ordinary runner really casts through their attached client on the same bound TX; prove
        // the nonexternal lure naturally settles in real Cove water, without beginning legacy fishing.
        async Task LegacyBoundNegative(TypedTxRunner r)
        {
            EntityUid ordinary=default,lure=default,originalAction=default;ActionComponent originalIdentity=null!;
            TimeSpan? originalCooldown=null;NetEntity throwNet=default,pullNet=default;NetCoordinates target=default;
            var zones=SEntMan.System<FishingZoneSystem>();
            await Server.WaitAssertion(()=>
            {
                CheckActive(r);CheckEconomy();At(SComp<TransformComponent>(r.Avatar).Coordinates.Position,8,10);
                Assert.That(projection.RequiresPersonalProjection(r.Avatar),Is.False);
                Assert.That(typed.IsRunForActor(r.Avatar),Is.True);
                Assert.That(loaners.CanUse(r.Avatar,r.Rod),Is.True);
                Assert.That(hands.GetActiveItem(r.Avatar),Is.EqualTo(r.Rod));
                Assert.That(hands.TryGetEmptyHand(r.Avatar,out _),Is.True);
                originalAction=SComp<FishingRodComponent>(r.Rod).ThrowLureActionEntity!.Value;
                originalIdentity=SComp<ActionComponent>(originalAction);originalCooldown=originalIdentity.Cooldown?.End;
                ordinary=SSpawnAtPosition("FishingRod",SComp<TransformComponent>(r.Avatar).Coordinates);
                Assert.That(d.OriginalStock,Does.Not.Contain(ordinary));
                Assert.That(SComp<FishingRodComponent>(ordinary).ExternalCycle,Is.False);
                Assert.That(typed.IsProtectedEntity(ordinary),Is.True);
            });
            await Tap(ContentKeyFunctions.SwapHands);
            await Server.WaitAssertion(()=>{Assert.That(hands.ActiveHandIsEmpty(r.Avatar),Is.True);Assert.That(hands.IsHolding(r.Avatar,r.Rod),Is.True);});
            await Press(r,EngineKeyFunctions.Use,ordinary);
            await Server.WaitAssertion(()=>
            {
                Assert.That(hands.GetActiveItem(r.Avatar),Is.EqualTo(ordinary));Assert.That(hands.IsHolding(r.Avatar,r.Rod),Is.True);
                var action=SComp<FishingRodComponent>(ordinary).ThrowLureActionEntity!.Value;var native=SComp<ActionComponent>(action);
                Assert.That(action,Is.Not.EqualTo(originalAction));Assert.That(native.AttachedEntity,Is.EqualTo(r.Avatar));
                Assert.That(native.Cooldown?.End is not {} deadline||deadline<=SGameTiming.CurTime,Is.True);
                throwNet=SEntMan.GetNetEntity(action);target=SEntMan.GetNetCoordinates(new EntityCoordinates(d.Grid,new Vector2(11.5f,10.5f)));
            });
            await WaitClient(r,()=>Entities(r).TryGetEntity(throwNet,out _),"ordinary native throw action replication");
            await r.Client.WaitPost(()=>Entities(r).EntityNetManager.SendSystemNetworkMessage(new RequestPerformActionEvent(throwNet,target)));
            await WaitServer(()=>SComp<FishingRodComponent>(ordinary).FishingLure is not null,"ordinary native request spawned physical lure",10);
            await Server.WaitAssertion(()=>
            {
                lure=SComp<FishingRodComponent>(ordinary).FishingLure!.Value;
                var native=SComp<FishingLureComponent>(lure);Assert.That(native.ExternalCycle,Is.False);
                Assert.That(native.Fisher,Is.EqualTo(r.Avatar));Assert.That(native.FishingRod,Is.EqualTo(ordinary));
                Assert.That(SEntMan.HasComponent<ThrownItemComponent>(lure),Is.True);
                Assert.That(typed.IsProtectedEntity(lure),Is.True);CheckNoLegacy();
            });
            bool settled=false;
            for(var n=0;n<Pair.SecondsToTicks(10f)&&!settled;n++)
            {
                await Pump(1);
                await Server.WaitAssertion(()=>
                {
                    var physics=SComp<PhysicsComponent>(lure);
                    settled=!SEntMan.HasComponent<ThrownItemComponent>(lure)&&
                        !SEntMan.HasComponent<PendingFishingZoneLandingComponent>(lure)&&
                        physics.BodyStatus==BodyStatus.OnGround&&physics.LinearVelocity.LengthSquared()<=.01f;
                    CheckNoLegacy();
                });
            }
            Assert.That(settled,Is.True,"Exact ordinary lure must naturally settle, not be cancelled before the guarded old path.");
            await Server.WaitAssertion(()=>
            {
                Assert.That(zones.TryGetZone(lure,out var zone),Is.True);
                Assert.That(SComp<MetaDataComponent>(zone.Owner).EntityPrototype?.ID,Is.EqualTo("ArcaneLoneStarCoveFishingWater"));
                Assert.That(SEntMan.HasComponent<ItemComponent>(lure),Is.True,"Legacy zone start removes the original physical lure's Item component; guarded settlement must not do so.");
                CheckNoLegacy();
                var action=SComp<FishingRodComponent>(ordinary).PullLureActionEntity!.Value;
                Assert.That(SComp<ActionComponent>(action).AttachedEntity,Is.EqualTo(r.Avatar));pullNet=SEntMan.GetNetEntity(action);
            });
            // Legacy TryStartZoneFishing synchronously attaches ActiveFishingRod (before its long
            // bite delay). Sample another real second without that state or physical reward.
            await Pump(Pair.SecondsToTicks(1f));await Server.WaitAssertion(()=>CheckNoLegacy());
            await WaitClient(r,()=>Entities(r).TryGetEntity(pullNet,out _),"ordinary native reel action replication");
            await r.Client.WaitPost(()=>Entities(r).EntityNetManager.SendSystemNetworkMessage(new RequestPerformActionEvent(pullNet)));
            await WaitServer(()=>SEntMan.Deleted(lure)&&SComp<FishingRodComponent>(ordinary).FishingLure==null,"ordinary original reel action recovery",60);
            await Server.WaitAssertion(()=>{Assert.That(hands.GetActiveItem(r.Avatar),Is.EqualTo(ordinary));Assert.That(hands.IsHolding(r.Avatar,r.Rod),Is.True);CheckEconomy();});
            await Tap(ContentKeyFunctions.Drop);
            await Server.WaitAssertion(()=>
            {
                Assert.That(hands.IsHolding(r.Avatar,ordinary),Is.False);Assert.That(hands.IsHolding(r.Avatar,r.Rod),Is.True);
                Assert.That(SComp<TransformComponent>(ordinary).MapUid,Is.EqualTo(d.Map));
                // Dispose just the controlled additional test fixture after native drop.
                SEntMan.DeleteEntity(ordinary);Assert.That(SEntMan.Deleted(ordinary),Is.True);
            });
            await Tap(ContentKeyFunctions.SwapHands);
            await Server.WaitAssertion(()=>
            {
                Assert.That(hands.GetActiveItem(r.Avatar),Is.EqualTo(r.Rod));Assert.That(loaners.CanUse(r.Avatar,r.Rod),Is.True);
                Assert.That(SComp<FishingRodComponent>(r.Rod).ThrowLureActionEntity,Is.EqualTo(originalAction));
                Assert.That(SComp<ActionComponent>(originalAction),Is.SameAs(originalIdentity));Assert.That(originalIdentity.Cooldown?.End,Is.EqualTo(originalCooldown));
                Assert.That(SComp<FishingRodComponent>(r.Rod).FishingLure,Is.Null);
                Assert.That(gate.Committed,Is.Empty);Assert.That(gate.Token,Is.Null);CheckEconomy();
                TestContext.WriteLine($"Actual bound TX legacy negative: original fixture {ordinary}, natural lure {lure}, no active legacy/Float state, fish, score, token, or original carrier cooldown change.");
            });
            void CheckNoLegacy()
            {
                Assert.That(SComp<FishingRodComponent>(ordinary).FishingLure,Is.EqualTo(lure));
                Assert.That(SEntMan.HasComponent<ActiveFishingRodComponent>(ordinary),Is.False);
                Assert.That(SEntMan.HasComponent<ActiveFisherComponent>(r.Avatar),Is.False);
                Assert.That(cycle.GetState(r.Avatar),Is.Null);
                Assert.That(gate.Committed,Is.Empty);Assert.That(gate.Token,Is.Null);CheckEconomy();
            }
            async Task Tap(BoundKeyFunction key)
            {
                await Key(r,key,BoundKeyState.Down);try{await Pump(3);}finally{await Key(r,key,BoundKeyState.Up);}await Pump(3);
            }
        }
        async Task<(EntityUid Action,ActionComponent Identity,TimeSpan ReadyAt)> Request(TypedTxRunner r,Vector2 target)
        {
            EntityUid action=default;ActionComponent identity=null!;TimeSpan readyAt=default;NetEntity net=default;NetCoordinates at=default;
            await Server.WaitAssertion(()=>{action=SComp<FishingRodComponent>(r.Rod).ThrowLureActionEntity!.Value;identity=SComp<ActionComponent>(action);Assert.That(identity.AttachedEntity,Is.EqualTo(r.Avatar));net=SEntMan.GetNetEntity(action);at=SEntMan.GetNetCoordinates(new EntityCoordinates(d.Grid,target));});
            await WaitServer(()=>identity.Cooldown?.End is not {} deadline||deadline<=SGameTiming.CurTime,"original cast action natural cooldown",240);
            await Server.WaitAssertion(()=>{Assert.That(SComp<ActionComponent>(action),Is.SameAs(identity));Assert.That(hands.GetActiveItem(r.Avatar),Is.EqualTo(r.Rod));readyAt=SGameTiming.CurTime;});
            await r.Client.WaitPost(()=>Entities(r).EntityNetManager.SendSystemNetworkMessage(new RequestPerformActionEvent(net,at)));return(action,identity,readyAt);
        }
        async Task Z(TypedTxRunner r){await r.Client.WaitPost(()=>r.Client.ResolveDependency<IInputManager>().KeyDown(new KeyEventArgs(Keyboard.Key.Z,false,false,false,false,false,0)));try{await Pump(3);}finally{await r.Client.WaitPost(()=>r.Client.ResolveDependency<IInputManager>().KeyUp(new KeyEventArgs(Keyboard.Key.Z,false,false,false,false,false,0)));}await Pump(3);}
        async Task Direction(TypedTxRunner r,bool pull)
        {
            var interval=TimeSpan.FromMilliseconds(250);var previous=r.LastRelease;var wall=Stopwatch.StartNew();TimeSpan now=default,down=default;var timing=r.Client.ResolveDependency<IClientGameTiming>();
            if(previous is {} released){await r.Client.WaitAssertion(()=>now=timing.RealTime);while(now-released<interval&&wall.Elapsed<TimeSpan.FromSeconds(2)){await Task.Delay(TimeSpan.FromMilliseconds(Math.Max(1,Math.Ceiling((interval-(now-released)).TotalMilliseconds))));await r.Client.WaitAssertion(()=>now=timing.RealTime);}Assert.That(now-released,Is.GreaterThanOrEqualTo(interval));}
            var key=pull?Keyboard.Key.PageUp:Keyboard.Key.PageDown;await r.Client.WaitPost(()=>{down=timing.RealTime;var input=r.Client.ResolveDependency<IInputManager>();input.KeyDown(new KeyEventArgs(Keyboard.Key.Control,false,false,true,false,false,0));input.KeyDown(new KeyEventArgs(key,false,false,true,false,false,0));});
            try{await Pump(Pair.SecondsToTicks(.25f));}finally{await r.Client.WaitPost(()=>{var input=r.Client.ResolveDependency<IInputManager>();input.KeyUp(new KeyEventArgs(key,false,false,true,false,false,0));input.KeyUp(new KeyEventArgs(Keyboard.Key.Control,false,false,false,false,false,0));r.LastRelease=timing.RealTime;});}await Pump(2);if(previous is {} p){Assert.That(down-p,Is.GreaterThanOrEqualTo(interval));++_nativeDirectionPaceChecks;}
        }
        static bool Inside(TimeSpan now,FloatCycleSnapshot snap){var marker=FloatStrikeTiming.Sample(now,snap.NibbleStartedAt,snap.NibbleEndsAt);var sector=FloatStrikeTiming.SampleZone(now,snap.NibbleStartedAt,snap.StrikeZoneMin,snap.StrikeZoneMax);return FloatStrikeTiming.IsInside(marker.Position,sector.Min,sector.Max);}
        async Task Catch(TypedTxRunner r,int attempt)
        {
            EntityUid lure=default;uint nonce=0;int preResults=0;bool nibble=false,settled=false,ready=false,struck=false;
            await Server.WaitAssertion(()=>{CheckActive(r);CheckEconomy();Assert.That(cycle.GetState(r.Avatar),Is.Null);preResults=gate.Committed.Count;});
            await Request(r,ReferenceEquals(r,first)?new(11.5f,11.5f):new(11.5f,10.5f));
            await WaitServer(()=>{if(SComp<FishingRodComponent>(r.Rod).FishingLure is not {} actual)return false;lure=actual;var s=cycle.GetState(r.Avatar);Assert.That(s,Is.Not.Null);Assert.That(s!.Value.Phase,Is.EqualTo(FloatPhase.Cast));nonce=s.Value.Nonce;return true;},"real original cast",10);
            await Server.WaitAssertion(()=>{Assert.That(SEntMan.HasComponent<ThrownItemComponent>(lure),Is.True);Assert.That(casts.Add((r.Avatar,nonce)),Is.True);});
            // The real cast timeout is 8s; the independently authored settled delay (including
            // the one optional cautious extension) is at most 45s AFTER settlement. Observe actual
            // authority rather than timing the entire cycle by the old fixed 48s. No recast,
            // time override, power refill or selector draw is allowed after a cancelled attempt.
            var battery=SEntMan.System<BatterySystem>();var environment=SEntMan.System<FishingMapEnvironmentSystem>();
            TimeSpan castAt=default,settledAt=default,deadline=default,tickMargin=default;
            bool extended=false,interrupted=false;string lastEvidence="no authoritative observation";
            await Server.WaitAssertion(()=>
            {
                castAt=SGameTiming.CurTime;tickMargin=SGameTiming.TickPeriod*3;
                Assert.That(tickMargin,Is.GreaterThan(TimeSpan.Zero));
                LogBite("Cast");
            });
            for(var n=0;n<Pair.SecondsToTicks(53)+6&&!nibble&&!interrupted;n+=2)
            {
                await Pump(2);
                await Server.WaitAssertion(()=>
                {
                    var now=SGameTiming.CurTime;var s=cycle.GetState(r.Avatar);
                    if(s==null||r.Session.AttachedEntity!=r.Avatar||!run.ActiveConnections.Contains(r.Avatar)||
                       !power.IsPowered(f.Server)||!power.IsPowered(first.Pod)||!power.IsPowered(second.Pod)||!power.IsPowered(f.Byteforge))
                    {
                        interrupted=true;LogBite("native connection/power/session interrupted");return;
                    }
                    Assert.That(s.Value.Nonce,Is.EqualTo(nonce));Assert.That(SComp<FishingRodComponent>(r.Rod).FishingLure,Is.EqualTo(lure));
                    Assert.That(SEntMan.Deleted(lure),Is.False);var original=SComp<FishingLureComponent>(lure);
                    Assert.That(original.Fisher,Is.EqualTo(r.Avatar));Assert.That(original.FishingRod,Is.EqualTo(r.Rod));
                    Assert.That(SComp<TransformComponent>(lure).MapUid,Is.EqualTo(d.Map));
                    switch(s.Value.Phase)
                    {
                        case FloatPhase.Cast:
                            Assert.That(settled,Is.False,"An already settled native lure cannot revert to Cast.");
                            if(now>castAt+TimeSpan.FromSeconds(8)+tickMargin){interrupted=true;LogBite("native Cast exceeded its authored timeout");}
                            break;
                        case FloatPhase.Settled:
                            var actual=cycle.GetSettledBiteDeadline(r.Avatar);
                            Assert.That(actual,Is.Not.Null,"A real Settled session must have the authoritative read-only bite deadline.");
                            if(!settled)
                            {
                                settled=true;settledAt=now;deadline=actual!.Value;
                                Assert.That(settledAt,Is.LessThanOrEqualTo(castAt+TimeSpan.FromSeconds(8)+tickMargin));
                                Assert.That(deadline,Is.GreaterThan(now));Assert.That(deadline,Is.LessThanOrEqualTo(settledAt+TimeSpan.FromSeconds(45)));
                                LogBite("Settled original deadline");
                            }
                            else if(actual!.Value!=deadline)
                            {
                                // Production may extend the existing deadline ONCE, by <=.6s, for a
                                // naturally selected cautious fish. It still cannot exceed 45s total.
                                Assert.That(extended,Is.False);Assert.That(actual.Value,Is.GreaterThan(deadline));
                                Assert.That(actual.Value-deadline,Is.LessThanOrEqualTo(TimeSpan.FromSeconds(.6f)));
                                extended=true;deadline=actual.Value;
                                Assert.That(deadline,Is.LessThanOrEqualTo(settledAt+TimeSpan.FromSeconds(45)));
                                LogBite("Settled genuine cautious deadline extension");
                            }
                            if(now>deadline+tickMargin){interrupted=true;LogBite("native Settled exceeded its actual deadline");}
                            break;
                        case FloatPhase.Nibble:
                            Assert.That(settled,Is.True);Assert.That(s.Value.NibbleStartedAt,Is.GreaterThanOrEqualTo(deadline));
                            Assert.That(s.Value.NibbleStartedAt,Is.LessThanOrEqualTo(deadline+tickMargin));
                            Assert.That(s.Value.NibbleStartedAt,Is.LessThanOrEqualTo(settledAt+TimeSpan.FromSeconds(45)+tickMargin));
                            nibble=true;LogBite("Nibble reached on original native deadline");break;
                        default:
                            interrupted=true;LogBite($"unexpected native phase {s.Value.Phase}");break;
                    }
                });
            }
            if(!nibble&&!interrupted)await Server.WaitAssertion(()=>LogBite("whole native Cast+Settled hard bound expired"));
            Assert.That(interrupted,Is.False,lastEvidence);Assert.That(nibble,Is.True,lastEvidence);

            void LogBite(string label)
            {
                // Only real server values; never replace the sampled conditions, charge, or RNG.
                var charges=f.Apcs.Where(uid=>!SEntMan.Deleted(uid)).Select(uid=>battery.GetCharge(uid)).ToArray();
                var actualApcs=PaidOnMap("APCHyperCapacity",f.Map);
                var weather="actual domain weather unavailable";
                if(SEntMan.TryGetComponent(d.Map,out MapComponent? map)&&environment.TryGetConditions(map.MapId,out var conditions))
                    weather=$"actual weather={conditions.Weather}, local={conditions.LocalTime}, activity={conditions.BiteMultiplier:F4}, pressure={conditions.LinePressure:F4}";
                var state=cycle.GetState(r.Avatar);
                lastEvidence=$"Typed TX {attempt+1}/40 {label}: actor={r.Avatar}, rod={r.Rod}, lure={lure}/{nonce}, session={state?.Phase.ToString()??"none"}, actual nonce={state?.Nonce}, now={SGameTiming.CurTime}, cast={castAt}, settle={settledAt}, deadline={deadline}, native read deadline={cycle.GetSettledBiteDeadline(r.Avatar)}, extended={extended}, {weather}; receiver server={power.IsPowered(f.Server)} forge={power.IsPowered(f.Byteforge)} ownerPod={power.IsPowered(first.Pod)} rentalPod={power.IsPowered(second.Pod)}, finite APCs={charges.Length}/{f.Apcs.Length}, physical APC count={actualApcs.Count}, charge={charges.Sum(c=>c.Charge):F0}J/{charges.Sum(c=>c.MaxCharge):F0}J, ownerAttached={first.Session.AttachedEntity}, rentalAttached={second.Session.AttachedEntity}, run={run.State}, active={string.Join(',',run.ActiveConnections)}";
                TestContext.WriteLine(lastEvidence);
                Assert.That(actualApcs,Is.EquivalentTo(f.Apcs),"No physical supply source added, removed or substituted after the paid boot.");
            }
            Assert.That(settled,Is.True);Assert.That(nibble,Is.True,"Native cast must reach actual bite; no forced roll.");
            await Pump(3);
            for(var n=0;n<Pair.SecondsToTicks(5.55f)&&!struck;n++){bool inside=false,ended=false;await Server.WaitAssertion(()=>{var s=cycle.GetState(r.Avatar);if(s==null){ended=true;return;}Assert.That(s.Value.Nonce,Is.EqualTo(nonce));if(s.Value.Phase==FloatPhase.Nibble)inside=Inside(SGameTiming.CurTime,s.Value)&&Inside(SGameTiming.CurTime+TimeSpan.FromSeconds(.10),s.Value);});if(ended)break;if(inside){await r.Client.WaitAssertion(()=>Assert.That(Entities(r).System<FloatCycleClientSystem>().CurrentView?.Nonce,Is.EqualTo(nonce)));await Z(r);struck=true;}else await Pump(1);}
            Assert.That(struck,Is.True);await r.Client.WaitAssertion(()=>Assert.That(Entities(r).System<FloatCycleClientSystem>().StrikeAcceptedAt,Is.Not.Null));
            bool measured=false;for(var n=0;n<180&&!ready;n++){bool ended=false,pull=false;await Server.WaitAssertion(()=>{var s=cycle.GetState(r.Avatar);if(s==null){ended=true;return;}Assert.That(s.Value.Nonce,Is.EqualTo(nonce));ready=s.Value.Phase==FloatPhase.Ready;if(ready)return;Assert.That(s.Value.Phase,Is.EqualTo(FloatPhase.Strike).Or.EqualTo(FloatPhase.Fight));pull=s.Value.Tension<.65f;if(ReferenceEquals(r,first)){var drag=cycle.GetMeasuredDragState(r.Avatar);Assert.That(drag,Is.Not.Null);measured|=drag!.Value.Load!=null;if(drag.Value.Load is {} load)pull=load.LoadKgf<0.90*0.65/0.95;}});if(ended||ready)break;await Direction(r,pull);}
            if(!ready){await Server.WaitAssertion(()=>{Assert.That(cycle.GetState(r.Avatar),Is.Null,"Bounded live fight cannot be silently retried.");Assert.That(gate.Committed.Count,Is.EqualTo(preResults));CheckEconomy();});return;}
            if(ReferenceEquals(r,first))Assert.That(measured,Is.True);
            float multiplier=0;await Server.WaitAssertion(()=>multiplier=1f+run.QualityBonus+.5f*(run.ActiveConnections.Count-1)+.4f*run.ActiveConnections.Count(uid=>SComp<AvatarConnectionComponent>(uid).NoHit));
            await Pump(3);await r.Client.WaitAssertion(()=>Assert.That(Entities(r).System<FloatCycleClientSystem>().CurrentView?.Phase,Is.EqualTo(FloatPhase.Ready)));await Z(r);
            await Server.WaitAssertion(()=>
            {
                Assert.That(cycle.GetState(r.Avatar),Is.Null);Assert.That(gate.Committed.Count,Is.EqualTo(preResults+1));
                var t=gate.Committed.Values.Single(t=>t.Owner.Avatar==r.Avatar&&t.Nonce==nonce);var item=t.Result!.Value;var marker=SComp<PublicTexasProjectionResultComponent>(item);
                Assert.That(t.Marker,Is.SameAs(marker));Assert.That(marker.Ticket,Is.SameAs(t));Assert.That(t.Committed,Is.True);Assert.That(typedKeys.Add(t.Key),Is.True);
                Assert.That(t.Gate,Is.SameAs(gate));Assert.That(t.Rod,Is.EqualTo(r.Rod));Assert.That(t.Lure,Is.EqualTo(lure));Assert.That(t.Owner.Body,Is.EqualTo(r.Body));Assert.That(t.Owner.Mind,Is.EqualTo(r.Mind));Assert.That(t.Owner.Player,Is.SameAs(r.Session));
                Assert.That(SComp<TransformComponent>(item).MapUid,Is.EqualTo(d.Map));Assert.That(SEntMan.HasComponent<ItemComponent>(item),Is.True);Assert.That(SComp<MetaDataComponent>(item).EntityPrototype?.ID,Is.EqualTo(t.Outcome.Prototype.Id));
                Assert.That(SEntMan.System<SharedFishingWaterSystem>().TryGetWater((d.Grid,SComp<MapGridComponent>(d.Grid)),t.Tile,out var source,out var profile)&&source==t.Water&&ReferenceEquals(profile,t.RegistryProfile),Is.True);Assert.That(SComp<FishingSpotComponent>(source),Is.SameAs(t.Spot));Assert.That(SComp<TransformComponent>(source).Coordinates,Is.EqualTo(t.WaterAt));Assert.That(SComp<MetaDataComponent>(source).EntityPrototype?.ID,Is.EqualTo("ArcaneLoneStarCoveFishingWater"));
                Assert.That(probe.Startups.Count(x=>x.Uid==item&&x.Marker==marker&&x.Pending&&x.Nonce==nonce),Is.EqualTo(1));Assert.That(probe.Generic.Count(x=>x==item),Is.Zero);
                if(ReferenceEquals(r,first)){Assert.That(t.Projection,Is.Not.Null);Assert.That(t.Projection!.Value.Generation,Is.EqualTo(generation));Assert.That(t.Projection.Value.Scope.Rod,Is.EqualTo(ctx.Original));Assert.That(t.Projection.Value.Carrier,Is.EqualTo(ctx.Carrier));Assert.That(t.Projection.Value.Portion,Is.Null);}else Assert.That(t.Projection,Is.Null);
                if(t.Outcome.Kind==FishingCatchKind.Fish)
                {
                    Assert.That(SEntMan.HasComponent<FishComponent>(item),Is.True);Assert.That(fish.Add(item),Is.True);caught[r]++;
                    Assert.That(cycle.TryGetVerifiedCatch(item,out var witness),Is.True);Assert.That(witness.TypedResultKey,Is.EqualTo(t.Key));Assert.That(witness.Fish,Is.EqualTo(item));Assert.That(witness.Lure,Is.EqualTo(lure));Assert.That(witness.Nonce,Is.EqualTo(nonce));Assert.That(witness.User,Is.EqualTo(r.Session.UserId));Assert.That(witness.Server,Is.EqualTo(f.Server));Assert.That(witness.MapUid,Is.EqualTo(d.Map));Assert.That(witness.Profile,Is.EqualTo("ArcaneLoneStarCoveFishingWater"));Assert.That(t.AchievementClaimed&&t.VerifiedClaimed&&t.ObjectiveClaimed,Is.True);Assert.That(witness.ProjectedOriginalRod,Is.EqualTo(ReferenceEquals(r,first)?(EntityUid?)ctx.Original:null));Assert.That(witness.ProjectionGeneration,Is.EqualTo(ReferenceEquals(r,first)?(Guid?)generation:null));
                    Assert.That(SEntMan.HasComponent<BitrunningFishObjectiveCreditedComponent>(item),Is.EqualTo(fish.Count<=5));
                    if(fish.Count==5){earnedServer=(int)MathF.Round(multiplier);earned=(uint)MathF.Round(60*multiplier);cache=gate.Token!.Uid;Assert.That(PaidOnMap(PublicTexasProjectionResultSystem.TokenPrototype,d.Map),Is.EquivalentTo(new[]{cache.Value}));Assert.That(SComp<TransformComponent>(cache.Value).Coordinates,Is.EqualTo(new EntityCoordinates(d.Grid,new Vector2(7.5f,19.5f))));}
                    CheckEconomy();var replay=new FishCaughtEvent(item,r.Avatar);SEntMan.EventBus.RaiseLocalEvent(item,ref replay);Assert.That(probe.Generic.Count(x=>x==item),Is.EqualTo(1));CheckEconomy();SEntMan.System<QuantumServerSystem>().AddObjectiveProgress(f.Server,1);CheckEconomy();
                }
                else{Assert.That(t.Outcome.Kind,Is.EqualTo(FishingCatchKind.Junk));Assert.That(SEntMan.HasComponent<FishComponent>(item),Is.False);Assert.That(junk.Add(item),Is.True);Assert.That(t.AchievementClaimed||t.VerifiedClaimed||t.ObjectiveClaimed,Is.False);Assert.That(cycle.TryGetVerifiedCatch(item,out _),Is.False);Assert.That(SEntMan.HasComponent<BitrunningFishObjectiveCreditedComponent>(item),Is.False);CheckEconomy();}
                Assert.That(byteforge.TryDeliverObjectiveCargoToByteforge(f.Server,item,false),Is.False);Assert.That(byteforge.TryFillRewardCacheWithLoot(item,run),Is.False);
                Assert.That(PaidOnMap("CrateBitrunSecureReward",f.Map),Is.EquivalentTo(rewardsBefore));Assert.That(SComp<ByteforgeComponent>(f.Byteforge).VisualPulseSerial,Is.EqualTo(pulseBefore));
                if(cache is {} exact)Assert.That(PaidOnMap(PublicTexasProjectionResultSystem.TokenPrototype,d.Map),Is.EquivalentTo(new[]{exact}));else Assert.That(PaidOnMap(PublicTexasProjectionResultSystem.TokenPrototype,d.Map),Is.Empty);
                Assert.That(SComp<TransformComponent>(ctx.Original).ParentUid,Is.EqualTo(ctx.Escrow));CheckEconomy();
                TestContext.WriteLine($"Actual typed TX {attempt+1}/40 {t.Outcome.Kind}: item={item} actor={r.Avatar} original={t.Projection?.Scope.Rod} lure={lure}/{nonce} counts={fish.Count}/{junk.Count} native score={run.ObjectivePoints}");
            });
        }
    }
}

// Read-only listener: one actual native Item startup must see the exact marker staged earlier;
// a native public catch must never emit generic FishCaughtEvent. Replay is a separate negative probe.
public sealed class PublicTexasTypedNativeProbeSystem : EntitySystem
{
    internal readonly List<(EntityUid Uid,PublicTexasProjectionResultComponent Marker,bool Pending,uint Nonce)> Startups=[];
    internal readonly List<EntityUid> Generic=[];
    [Dependency] private INetManager _net=default!;
    private EntityUid? _map;
    public override void Initialize()
    {
        // The result marker is a server-only component. It is staged on the exact physical UID
        // before startup, so the real directed FishCaughtEvent reaches this unique subscriber.
        if(_net.IsClient)return;
        SubscribeLocalEvent<ItemComponent,ComponentStartup>(OnStartup);
        SubscribeLocalEvent<PublicTexasProjectionResultComponent,FishCaughtEvent>(OnCaught);
    }
    internal void Arm(EntityUid map){_map=map;Startups.Clear();Generic.Clear();}
    private void OnStartup(Entity<ItemComponent> ent,ref ComponentStartup args){var uid=ent.Owner;if(_map==null||!TryComp<PublicTexasProjectionResultComponent>(uid,out var marker)||marker.Ticket is not {} ticket||ticket.Gate.Map!=_map)return;Startups.Add((uid,marker,!ticket.Committed&&ticket.Result==uid&&ReferenceEquals(ticket.Marker,marker),ticket.Nonce));}
    private void OnCaught(Entity<PublicTexasProjectionResultComponent> ent,ref FishCaughtEvent args){if(_map!=null&&ent.Comp.Ticket?.Gate.Map==_map)Generic.Add(ent.Owner);}
}
