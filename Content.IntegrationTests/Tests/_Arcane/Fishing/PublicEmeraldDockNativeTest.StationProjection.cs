// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using System.Diagnostics;
using System.Linq;
using System.Numerics;
using Content.Arcane.Client.Fishing;
using Content.Arcane.Common.Bitrunning.Components;
using Content.Arcane.Server.Bitrunning.Systems;
using Content.Arcane.Server.Bitrunning.Components;
using Content.Arcane.Server.Fishing;
using Content.Arcane.Server.Fishing.Logistics;
using Content.Arcane.Server.Fishing.Preparation;
using Content.Arcane.Server.Fishing.Workbench;
using Content.Arcane.Shared.Bitrunning;
using Content.Arcane.Shared.Bitrunning.Components;
using Content.Arcane.Shared.Fishing;
using Content.Arcane.Shared.Fishing.Logistics;
using Content.Goobstation.Shared.Fishing.Components;
using Content.Goobstation.Shared.Fishing.Events;
using Content.Server.Lathe;
using Content.Server.Power.EntitySystems;
using Content.Server.Research.Systems;
using Content.Server.Storage.EntitySystems;
using Content.Shared.Construction.EntitySystems;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Storage.Components;
using Content.Shared.ActionBlocker;
using Content.Shared.Actions;
using Content.Shared.Actions.Components;
using Content.Shared.DeviceLinking;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Input;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Item;
using Content.Shared.Lathe;
using Content.Shared.Materials;
using Content.Shared.Mind;
using Content.Shared.Movement.Components;
using Content.Shared.Research.Components;
using Content.Shared.Research.Prototypes;
using Content.Shared.Storage;
using Content.Shared.Storage.EntitySystems;
using Content.Shared.Throwing;
using Content.Shared.Verbs;
using Robust.Client.Input;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Input;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._Arcane.Fishing;

public sealed partial class PublicEmeraldDockNativeTest
{
    // Same exact two genuine TX funding deliveries and hit-tested private paid SKU purchases.
    // Original physical gear and pouch are natively deposited in independent anchored station
    // escrow BEFORE pod admission; neither station body nor avatar owns their transform tree.
    // Normal 0: recall pre-Nibble, measured actual one landing, exact debit and native mapped
    // return/manual recovery. Harmful 1: native receiver power disconnect. Body Del 2: separate
    // native source-body termination while virtual shell is casting, no recovery for deleted body.
    [TestCase(0)]
    public async Task PrivatePaidStationProjectionTexasEscrowNative(int exitMode)
        => await RunEarnedPersonalPermitPurchase((f,rp,bp,paid)=>PlayPrivateProjection(f,rp,bp,paid,exitMode));

    // Separate actual NUnit identities; same native route/body and assertions.
    [Test]
    public Task PrivatePaidStationProjectionTexasEscrowHarmfulPowerExitNative()
        => PrivatePaidStationProjectionTexasEscrowNative(1);

    [Test]
    public Task PrivatePaidStationProjectionTexasEscrowSourceBodyTerminationNative()
        => PrivatePaidStationProjectionTexasEscrowNative(2);

    private async Task PlayPrivateProjection(FundedStation f,EntityUid rodPass,EntityUid baitPass,uint paid,int exitMode)
    {
        await CarryPaidCustodyOriginals(f,rodPass,baitPass,bareCard:false);
        var projection=SEntMan.System<PrivateStationFloatProjectionSystem>();var hands=SEntMan.System<SharedHandsSystem>();var inv=SEntMan.System<InventorySystem>();
        var containers=SEntMan.System<SharedContainerSystem>();var rigSystem=SEntMan.System<FishingRigSystem>();var prep=SEntMan.System<FishingBaitPreparationSystem>();
        var storage=SEntMan.System<SharedStorageSystem>();var verbs=SEntMan.System<SharedVerbSystem>();var permits=SEntMan.System<FishingPersonalPermitSystem>();
        var cycle=SEntMan.System<FloatCycleSystem>();var power=SEntMan.System<PowerReceiverSystem>();
        var (bench,original,parts,gear,sourceHand)=await MakeProjectedRod(f);
        EntityUid pouch=default,carrier=default,south=default,escrow=default;BaseContainer pouchStorage=null!,handSlot=null!,beltSlot=null!,escrowStorage=null!;
        EntityStorageComponent escrowIdentity=null!;bool deposited=false,recovered=false;var entityStorage=SEntMan.System<EntityStorageSystem>();
        LoneStarLoanerRuntimeComponent? carrierIssue=null;List<EntityUid> portions=[];List<StationPreparedBaitEvidence> receipts=[];Guid generation=default;
        await Server.WaitAssertion(()=>
        {
            handSlot=containers.GetContainer(f.Body,sourceHand);Assert.That(handSlot.ContainedEntities,Is.EquivalentTo(new[]{original}));
            pouch=SSpawnAtPosition("ArcaneFishingBaitBeltBag",PaidStationCell(f,1,1));Assert.That(inv.TryEquip(f.Body,pouch,"belt",silent:true),Is.True);
            beltSlot=containers.GetContainer(f.Body,"belt");pouchStorage=containers.GetContainer(pouch,StorageComponent.ContainerId);
            // Actual two ordinary physical preparation ingredients, controlled supply rather than normal-shop claim.
            for(var i=0;i<2;i++)
            {
                var ingredient=SSpawnAtPosition("FoodDoughSlice",PaidStationCell(f,1,1));Assert.That(hands.TryPickupAnyHand(f.Body,ingredient,animate:false),Is.True);
                // Preparation uses the actual active held ingredient rather than a synthetic recipe output.
                Assert.That(hands.IsHolding(f.Body,ingredient,out var ingredientHand),Is.True);hands.TrySetActiveHand(f.Body,ingredientHand);
                var before=PaidOnMap("ArcaneFishingBaitDough",f.Map);var prepare=verbs.GetLocalVerbs(bench,f.Body,typeof(AlternativeVerb)).Single(v=>v.Text==Loc.GetString("fishing-bait-prepare-dough"));
                Assert.That(prepare.Disabled,Is.False);verbs.ExecuteVerb(prepare,f.Body,bench);var portion=PaidOnMap("ArcaneFishingBaitDough",f.Map).Except(before).Single();
                Assert.That(SEntMan.Deleted(ingredient),Is.True);Assert.That(prep.TryGetPreparedEvidence(portion,out var receipt),Is.True);
                Assert.That(receipt.Portion,Is.EqualTo(portion));Assert.That(receipt.Ingredient,Is.EqualTo(ingredient));Assert.That(receipt.Mind,Is.EqualTo(f.Mind));
                Assert.That(receipt.Station,Is.EqualTo(f.Station));Assert.That(receipt.Map,Is.EqualTo(f.Map));Assert.That(receipt.Grid,Is.EqualTo(f.Grid));
                Assert.That(hands.TryPickupAnyHand(f.Body,portion,animate:false),Is.True);Assert.That(storage.Insert(pouch,portion,out _,user:f.Body,playSound:false),Is.True);
                portions.Add(portion);receipts.Add(receipt);
            }
            hands.TrySetActiveHand(f.Body,sourceHand);Assert.That(hands.GetActiveItem(f.Body),Is.EqualTo(original));Assert.That(receipts.Select(r=>r.Receipt).Distinct().Count(),Is.EqualTo(2));
            // Existing ordinary station cabinet and actual native anchor API; no new public
            // prototype or direct Transform flags. It is an independent grid sibling.
            escrow=SSpawnAtPosition("ClosetTool",PaidStationCell(f,3,2));
            Assert.That(SComp<TransformComponent>(escrow).ParentUid,Is.EqualTo(f.Grid));
            escrowIdentity=SComp<EntityStorageComponent>(escrow);escrowStorage=escrowIdentity.Contents;
            Assert.That(escrowStorage.ContainedEntities,Is.Empty);Assert.That(escrowIdentity.Open,Is.False);
            CheckOriginals(null,false);
        });
        bool settled=false;for(var i=0;i<Pair.SecondsToTicks(10)&&!settled;i++){await Pair.RunTicksSync(1);await Server.WaitAssertion(()=>settled=portions.All(x=>SComp<TransformComponent>(x).ChildCount==0));}Assert.That(settled,Is.True);
        var expectedConsumed=portions.OrderBy(x=>x.Id).First();
        var domain=await EnterPaidCustodyTexas(f,paid,afterBoot:(map,grid)=>
        {
            Assert.That(projection.TryObservePrivateDeposit(f.Server,f.Pod,f.Body,original,escrow,true),Is.False,"Wrong phase: escrow not opened for actual deposit.");
            var rods=PaidOnMap(LoneStarLoanerRuntimeComponent.Prototype,map);Assert.That(rods,Has.Count.EqualTo(6));
            carrier=rods.OrderBy(uid=>Vector2.DistanceSquared(SComp<TransformComponent>(uid).Coordinates.Position,new Vector2(6.5f,21.5f))).ThenBy(uid=>uid.Id).First();
            carrierIssue=SComp<LoneStarLoanerRuntimeComponent>(carrier);Assert.That(carrierIssue.IssuedGear,Is.Null);
            south=PaidOnMap("WoodDoor",map).Single(x=>SComp<TransformComponent>(x).Coordinates==new EntityCoordinates(grid,new Vector2(6.5f,18.5f)));
        },afterBodyInsertion:()=>
        {
            Assert.That(deposited,Is.True);Assert.That(projection.TryObservePrivateDeposit(f.Server,f.Pod,f.Body,original,escrow,true),Is.False);
            CheckOriginals(null,true);
        },afterAdmission:avatar=>
        {
            Assert.That(projection.TryBindPrivate(f.Server,avatar,original),Is.False);
            CheckOriginals(null,true);
        },beforePod:async()=>
        {
            // Reach adjacent clear cell (3,1), then actually anchor and open the ordinary
            // station cabinet. No direct transform, fixture anchoring flags or blocked aisle.
            await PaidCustodyKey(f.Body,EngineKeyFunctions.Walk,BoundKeyState.Down);
            try{await PaidCustodyWalk(f.Body,f.Grid,(2,1),(3,1));}finally{await PaidCustodyKey(f.Body,EngineKeyFunctions.Walk,BoundKeyState.Up);}
            await Server.WaitAssertion(()=>{Assert.That(SEntMan.System<AnchorableSystem>().TryAnchor(escrow,f.Body),Is.True);Assert.That(SComp<TransformComponent>(escrow).Anchored,Is.True);Assert.That(SComp<TransformComponent>(escrow).ParentUid,Is.EqualTo(f.Grid));});
            // True owner client opens the existing native station locker, then normal native
            // hand/drop/inventory operations physically place the two original UIDs at it.
            await PaidCustodyPress(f.Body,ContentKeyFunctions.ActivateItemInWorld,escrow);
            await Server.WaitAssertion(()=>
            {
                Assert.That(escrowIdentity.Open,Is.True);Assert.That(escrowStorage.ContainedEntities,Is.Empty);
                Assert.That(projection.TryObservePrivateDeposit(f.Server,f.Pod,f.Body,carrier,escrow,true),Is.False);
                Assert.That(projection.TryObservePrivateDeposit(f.Server,f.Pod,f.Body,original,escrow,true),Is.True);
                var target=SComp<TransformComponent>(escrow).Coordinates;
                Assert.That(hands.TryDrop(f.Body,original,target,playSound:false),Is.True);
                Assert.That(inv.TryUnequip(f.Body,"belt",out var bag)&&bag==pouch,Is.True);
                Assert.That(hands.TryPickupAnyHand(f.Body,pouch,animate:false),Is.True);Assert.That(hands.TryDrop(f.Body,pouch,target,playSound:false),Is.True);
                Assert.That(SComp<TransformComponent>(original).ParentUid,Is.EqualTo(f.Grid));Assert.That(SComp<TransformComponent>(pouch).ParentUid,Is.EqualTo(f.Grid));
            });
            // Native StorageAfterCloseEvent(User) observes actual containment and commits locks;
            // no direct container insertion/force or fake actor deposit receipt.
            await PaidCustodyPress(f.Body,ContentKeyFunctions.ActivateItemInWorld,escrow);await Pair.RunTicksSync(3);
            await Server.WaitAssertion(()=>
            {
                deposited=true;Assert.That(projection.TryRead(f.Server,out var opened),Is.True);generation=opened.Generation;
                Assert.That(opened.Rod,Is.EqualTo(original));Assert.That(opened.Parts,Is.EquivalentTo(parts));Assert.That(opened.Pouch,Is.EqualTo(pouch));Assert.That(opened.Unspent,Is.EquivalentTo(portions));
                Assert.That(escrowIdentity.Open,Is.False);Assert.That(escrowStorage.ContainedEntities,Is.EquivalentTo(new[]{original,pouch}));
                Assert.That(entityStorage.CanOpen(f.Body,escrow,silent:true),Is.False);CheckOriginals(null,true);
            });
        });
        await WalkAvatar((6,19),(6,20),(6,21));
        await PaidCustodyPress(domain.Avatar,EngineKeyFunctions.Use,carrier);
        await Server.WaitAssertion(()=>
        {
            Assert.That(hands.IsHolding(domain.Avatar,carrier),Is.True);if(hands.GetActiveItem(domain.Avatar)!=carrier)
            {Assert.That(hands.IsHolding(domain.Avatar,carrier,out var name),Is.True);hands.TrySetActiveHand(domain.Avatar,name);}
            Assert.That(hands.GetActiveItem(domain.Avatar),Is.EqualTo(carrier));Assert.That(SComp<LoneStarLoanerRuntimeComponent>(carrier),Is.SameAs(carrierIssue));
            Assert.That(projection.TryCapture(domain.Avatar,carrier,out _),Is.False);CheckOriginals(null,true);
        });
        await WalkAvatar((6,20),(6,19));await PaidCustodyDoor(domain.Avatar,south,true);await WalkAvatar((6,18),(6,17));await PaidCustodyDoor(domain.Avatar,south,false);
        await WalkAvatar((6,16),(6,15),(6,14),(6,13),(6,12),(6,11),(7,11));
        // Actual same native basic carrier at the same legal bank/water, before the
        // private original proof is bound, must not inherit normal public Texas use.
        await RejectUnboundCast(true);
        await Server.WaitAssertion(()=>
        {
            Assert.That(projection.TryBindPrivate(f.Server,domain.Avatar,carrier),Is.True);
            Assert.That(projection.TryBindPrivate(f.Server,domain.Avatar,carrier),Is.False);
            Assert.That(projection.TryCapture(domain.Avatar,carrier,out var proof),Is.True);
            Assert.That(proof.Gear,Is.EqualTo(gear));Assert.That(proof.Portion,Is.EqualTo(expectedConsumed));CheckOriginals(null,true);
        });
        var first=await Cast();await WaitSettled(first);
        // Pre-bite actual native settlement with no deletion or synthetic owner receipt.
        await Server.WaitAssertion(()=>CheckOriginals(null,true));
        if(exitMode==2)
        {
            // Actual engine source-body deletion while the original virtual cast is settled.
            // Independent locker and original UIDs are station-grid siblings, not body children.
            // Do not infer restored body/account or pretend station-wide destruction is safe.
            await Server.WaitAssertion(()=>
            {
                CheckOriginals(null,true);Assert.That(SComp<TransformComponent>(escrow).ParentUid,Is.EqualTo(f.Grid));
                Assert.That(SComp<TransformComponent>(original).ParentUid,Is.EqualTo(escrow));Assert.That(SComp<TransformComponent>(pouch).ParentUid,Is.EqualTo(escrow));
                // Actual minor native damage to the real station body, then true entity termination.
                // Neither operation follows the independent locker transform graph.
                var before=SEntMan.System<DamageableSystem>().GetTotalDamage(f.Body);
                Assert.That(SEntMan.System<DamageableSystem>().TryChangeDamage(f.Body,new DamageSpecifier{DamageDict={ ["Blunt"]=5 }},ignoreResistances:true),Is.True);
                Assert.That(SEntMan.System<DamageableSystem>().GetTotalDamage(f.Body),Is.GreaterThan(before));CheckOriginals(null,true);
                SEntMan.DeleteEntity(f.Body);
            });
            await Pair.RunTicksSync(12);
            bool stillAvatar=false;await Server.WaitAssertion(()=>stillAvatar=ServerSession!.AttachedEntity==domain.Avatar&&hands.GetActiveItem(domain.Avatar)==carrier);
            if(stillAvatar)await RejectUnboundCast(false); // actual surviving shell must still fail closed
            await Server.WaitAssertion(()=>
            {
                Assert.That(SEntMan.Deleted(f.Body),Is.True);Assert.That(projection.TryRead(f.Server,out _),Is.False);
                Assert.That(cycle.GetState(domain.Avatar),Is.Null);CheckOriginals(null,false);
                var run=SComp<QuantumServerComponent>(f.Server);Assert.That(run.Points,Is.EqualTo(f.ServerPoints));Assert.That(run.ObjectivePoints,Is.Zero);
                Assert.That(SEntMan.System<QuantumServerSystem>().StopDomain((f.Server,run)),Is.True);
            });
            await Pair.RunTicksSync(32);await Server.WaitAssertion(()=>
            {
                Assert.That(SEntMan.Deleted(domain.Map)&&SEntMan.Deleted(carrier),Is.True);CheckOriginals(null,false);
                Assert.That(SComp<ByteforgeComponent>(f.Byteforge).VisualPulseSerial,Is.EqualTo(f.ForgePulse));
                Assert.That(PaidOnMap("CrateBitrunSecureReward",f.Map),Is.EquivalentTo(f.TexasCrates.Keys));
                TestContext.WriteLine($"Actual source body termination {f.Body}: no source-body return/account claim; exact station escrow {escrow}, rod {original}, pouch {pouch}, two original prepared UIDs {string.Join(',',portions)} survive domain delete.");
            });
            return;
        }
        if(exitMode==1)
        {
            // Real quantum receiver power loss emits the existing harmful disconnect event.
            // No direct call to disconnect, force move, or fake exit/receipt.
            await Server.WaitAssertion(()=>{Assert.That(power.IsPowered(f.Server),Is.True);power.SetPowerDisabled(f.Server,true);});
            bool returned=false;
            for(var i=0;i<Pair.SecondsToTicks(12)&&!returned;i++)
            {await Pair.RunTicksSync(1);await Server.WaitAssertion(()=>returned=ServerSession!.AttachedEntity==f.Body&&!power.IsPowered(f.Server)&&!projection.TryRead(f.Server,out _));}
            Assert.That(returned,Is.True);
            await Server.WaitAssertion(()=>
            {
                Assert.That(SComp<QuantumServerComponent>(f.Server).ActiveConnections,Is.Empty);Assert.That(SComp<NetpodComponent>(f.Pod).Occupant,Is.Null);
                Assert.That(cycle.GetState(domain.Avatar),Is.Null);CheckOriginals(null,false);CheckPaidCustodyEconomy(f,paid,domain.Map);
                Assert.That(SEntMan.System<SharedMindSystem>().TryGetMind(f.Body,out var m,out var mc)&&m==f.Mind&&mc.OwnedEntity==f.Body,Is.True);
                Assert.That(!projection.HasCarrierEvidence(carrier),Is.True);
                power.SetPowerDisabled(f.Server,false);
            });
            await WaitPaidBenchPower(f.Server);await StopAfterHarmful();
            await Server.WaitAssertion(()=>CheckOriginals(null,false));await RecoverNative(null);
            TestContext.WriteLine($"Native harmful power loss/Stop: original rig {original} five parts, pouch {pouch}, both station portions preserved. Existing carrier {carrier} retired; no copy.");
            return;
        }
        await Recall();await Server.WaitAssertion(()=>
        {Assert.That(cycle.GetState(domain.Avatar),Is.Null);Assert.That(projection.TryRead(f.Server,out var idle)&&!idle.Active&&idle.Spent.Length==0,Is.True);CheckOriginals(null,true);});
        // Same actor, exact same untouched physical original on station, new real lure/nonce.
        var actual=await Cast();Assert.That(actual.Nonce,Is.Not.EqualTo(first.Nonce));Assert.That(actual.Lure,Is.Not.EqualTo(first.Lure));await WaitSettled(actual);
        bool nibble=false;for(var i=0;i<Pair.SecondsToTicks(48)&&!nibble;i+=2)
        {await Pair.RunTicksSync(2);await Server.WaitAssertion(()=>{var state=cycle.GetState(domain.Avatar);Assert.That(state,Is.Not.Null);Assert.That(state!.Value.Nonce,Is.EqualTo(actual.Nonce));nibble=state.Value.Phase==FloatPhase.Nibble;});}
        Assert.That(nibble,Is.True,"Actual timed Nibble must debit exactly one real prepared station UID.");
        await Server.WaitAssertion(()=>
        {
            CheckOriginals(expectedConsumed,true);Assert.That(projection.TryRead(f.Server,out var debited),Is.True);Assert.That(debited.Spent,Is.EquivalentTo(new[]{expectedConsumed}));
            Assert.That(debited.Unspent,Is.EquivalentTo(portions.Where(x=>x!=expectedConsumed)));Assert.That(debited.Landed,Is.Empty);
        });
        await Pair.RunTicksSync(3);bool struck=false;
        for(var i=0;i<Pair.SecondsToTicks(5.55f)&&!struck;i++)
        {
            bool inside=false;await Server.WaitAssertion(()=>
            {var state=cycle.GetState(domain.Avatar);Assert.That(state,Is.Not.Null);Assert.That(state!.Value.Phase,Is.EqualTo(FloatPhase.Nibble));inside=Inside(SGameTiming.CurTime,state.Value)&&Inside(SGameTiming.CurTime+TimeSpan.FromSeconds(.10),state.Value);});
            if(inside){await Client.WaitAssertion(()=>Assert.That(CEntMan.System<FloatCycleClientSystem>().CurrentView?.Nonce,Is.EqualTo(actual.Nonce)));await SendZ();struck=true;}else await Pair.RunTicksSync(1);
        }
        Assert.That(struck,Is.True);await Server.WaitAssertion(()=>Assert.That(cycle.GetState(domain.Avatar)?.Phase,Is.EqualTo(FloatPhase.Strike).Or.EqualTo(FloatPhase.Fight)));
        await Pair.RunTicksSync(3);await Client.WaitAssertion(()=>Assert.That(CEntMan.System<FloatCycleClientSystem>().StrikeAcceptedAt,Is.Not.Null));
        bool ready=false,measured=false;int pulls=0;
        for(var i=0;i<180&&!ready;i++)
        {
            bool pull=false;await Server.WaitAssertion(()=>
            {
                var state=cycle.GetState(domain.Avatar);Assert.That(state,Is.Not.Null);Assert.That(state!.Value.Nonce,Is.EqualTo(actual.Nonce));ready=state.Value.Phase==FloatPhase.Ready;
                if(ready)return;Assert.That(state.Value.Phase,Is.EqualTo(FloatPhase.Strike).Or.EqualTo(FloatPhase.Fight));pull=state.Value.Tension<.65f;
                var drag=cycle.GetMeasuredDragState(domain.Avatar);Assert.That(drag,Is.Not.Null,"Measured station gear, never legacy carrier balance.");measured|=drag!.Value.Load!=null;
            });
            if(ready)break;if(pull)pulls++;await NativeDirection(pull);
        }
        Assert.That(ready&&measured&&pulls>0,Is.True,"Measured private cast must land by real native controls; no reroll or direct input fallback.");
        await Pair.RunTicksSync(3);await Client.WaitAssertion(()=>Assert.That(CEntMan.System<FloatCycleClientSystem>().CurrentView?.Phase,Is.EqualTo(FloatPhase.Ready)));await SendZ();
        bool genuineFish=false;
        await Server.WaitAssertion(()=>
        {
            Assert.That(cycle.GetState(domain.Avatar),Is.Null);Assert.That(projection.TryRead(f.Server,out var landed),Is.True);
            Assert.That(landed.Landed,Has.Length.EqualTo(1));var item=landed.Landed.Single();Assert.That(SEntMan.Deleted(item),Is.False);
            Assert.That(SComp<TransformComponent>(item).MapUid,Is.EqualTo(domain.Map));Assert.That(HasItem(item),Is.True);Assert.That(landed.Spent,Is.EquivalentTo(new[]{expectedConsumed}));
            Assert.That(cycle.TryGetVerifiedCatch(item,out _),Is.False,"Conditional private landing cannot emit a public receipt.");
            Assert.That(SEntMan.HasComponent<PrivateStationFloatProjectionResultComponent>(item),Is.True);
            var run=SComp<QuantumServerComponent>(f.Server);var byteforge=SEntMan.System<ByteforgeSystem>();
            Assert.That(byteforge.TryDeliverObjectiveCargoToByteforge(f.Server,item,false),Is.False);
            Assert.That(byteforge.TryFillRewardCacheWithLoot(item,run),Is.False);Assert.That(SEntMan.Deleted(item),Is.False);
            genuineFish=SEntMan.HasComponent<FishComponent>(item);
            if(genuineFish){var replay=new FishCaughtEvent(item,domain.Avatar);SEntMan.EventBus.RaiseLocalEvent(item,ref replay);Assert.That(run.ObjectivePoints,Is.Zero);Assert.That(SEntMan.HasComponent<BitrunningFishObjectiveCreditedComponent>(item),Is.False);}
            CheckOriginals(expectedConsumed,true);CheckPaidCustodyEconomy(f,paid,domain.Map);
            TestContext.WriteLine($"Actual projected measured private {(genuineFish?"FISH":"JUNK")}={item}, prototype={SComp<MetaDataComponent>(item).EntityPrototype?.ID}, original station rig={original}, carrier={carrier}, real spent station portion={expectedConsumed}, real physical directions={pulls} pulls. Generic payout denied.");
        });
        await WalkAvatar((6,11),(6,12),(6,13),(6,14),(6,15),(6,16),(6,17));await PaidCustodyDoor(domain.Avatar,south,true);
        await WalkAvatar((6,18),(6,19));await PaidCustodyDoor(domain.Avatar,south,false);await WalkAvatar((5,19));
        await ExitPaidCustodyTexas(f,domain,paid,()=>
        {
            Assert.That(projection.TryRead(f.Server,out _),Is.False);CheckOriginals(expectedConsumed,false);Assert.That(SEntMan.Deleted(carrier)||!projection.HasCarrierEvidence(carrier),Is.True);
        });
        await RecoverNative(expectedConsumed);
        // Never conflate natural junk with a fish success, or reroll a failed actual outcome.
        Assert.That(genuineFish,Is.True,"Actual natural outcome was junk: custody/debit/landing/return observed, fish acceptance remains HOLD; no reroll.");

        bool HasItem(EntityUid uid)=>SEntMan.HasComponent<ItemComponent>(uid);
        void CheckOriginals(EntityUid? consumed,bool locked)
        {
            Assert.That(SComp<TransformComponent>(original).MapUid,Is.EqualTo(f.Map));Assert.That(rigSystem.MatchesFloatRig(original,gear),Is.True);
            if(deposited&&!recovered)
            {
                Assert.That(SComp<TransformComponent>(escrow).ParentUid,Is.EqualTo(f.Grid));Assert.That(SComp<TransformComponent>(escrow).Anchored,Is.True);
                Assert.That(escrowIdentity.Open,Is.False);Assert.That(escrowIdentity.Contents,Is.SameAs(escrowStorage));Assert.That(escrowStorage.ContainedEntities,Is.EquivalentTo(new[]{original,pouch}));
                Assert.That(SComp<TransformComponent>(original).ParentUid,Is.EqualTo(escrow));Assert.That(SComp<TransformComponent>(pouch).ParentUid,Is.EqualTo(escrow));
                if(!SEntMan.Deleted(f.Body)){Assert.That(hands.IsHolding(f.Body,original),Is.False);Assert.That(!inv.TryGetSlotEntity(f.Body,"belt",out var worn)||worn!=pouch,Is.True);}
                Assert.That(SEntMan.HasComponent<PrivateStationFloatEscrowComponent>(escrow),Is.EqualTo(locked));
            }
            else
            {
                Assert.That(SComp<TransformComponent>(original).ParentUid,Is.EqualTo(f.Body));Assert.That(hands.IsHolding(f.Body,original,out var hand),Is.True);
                if(!recovered){Assert.That(hand,Is.EqualTo(sourceHand));Assert.That(containers.GetContainer(f.Body,sourceHand),Is.SameAs(handSlot));Assert.That(handSlot.ContainedEntities,Is.EquivalentTo(new[]{original}));}
                Assert.That(inv.TryGetSlotEntity(f.Body,"belt",out var bag)&&bag==pouch,Is.True);Assert.That(containers.GetContainer(f.Body,"belt"),Is.SameAs(beltSlot));
            }
            Assert.That(containers.GetContainer(pouch,StorageComponent.ContainerId),Is.SameAs(pouchStorage));Assert.That(pouchStorage.ContainedEntities,Is.EquivalentTo(portions.Where(uid=>uid!=consumed)));
            Assert.That(SComp<TransformComponent>(pouch).MapUid,Is.EqualTo(f.Map));
            foreach(var uid in parts.Append(original).Append(pouch).Concat(portions))
            {
                if(uid==consumed){Assert.That(SEntMan.Deleted(uid),Is.True);continue;}
                Assert.That(SEntMan.Deleted(uid),Is.False);Assert.That(SComp<TransformComponent>(uid).MapUid,Is.EqualTo(f.Map));Assert.That(SComp<TransformComponent>(uid).GridUid,Is.EqualTo(f.Grid));
                Assert.That(SEntMan.HasComponent<PrivateStationFloatOriginalLockComponent>(uid),Is.EqualTo(locked));
                if(locked){Assert.That(containers.TryGetContainingContainer(uid,out var native),Is.True);Assert.That(containers.CanRemove(uid,native!),Is.False);}
            }
            foreach(var uid in portions.Where(uid=>uid!=consumed))Assert.That(prep.TryGetPreparedEvidence(uid,out var evidence)&&evidence==receipts[portions.IndexOf(uid)],Is.True);
            if(locked){Assert.That(projection.TryRead(f.Server,out var read)&&read.Generation==generation,Is.True);}
        }
        async Task RecoverNative(EntityUid? consumed)
        {
            await PaidCustodyKey(f.Body,EngineKeyFunctions.Walk,BoundKeyState.Down);
            try{await PaidCustodyWalk(f.Body,f.Grid,(2,1),(3,1));}finally{await PaidCustodyKey(f.Body,EngineKeyFunctions.Walk,BoundKeyState.Up);}
            // Actual same original body returns and opens its station-side native locker.
            // Real normal pickup/equip APIs, no auto-transfer or replacement fallback.
            await PaidCustodyPress(f.Body,ContentKeyFunctions.ActivateItemInWorld,escrow);
            await Server.WaitAssertion(()=>
            {
                Assert.That(escrowIdentity.Open,Is.True);Assert.That(escrowStorage.ContainedEntities,Is.Empty);
                var interaction=SEntMan.System<SharedInteractionSystem>();Assert.That(interaction.InRangeUnobstructed(f.Body,original)&&interaction.InRangeUnobstructed(f.Body,pouch),Is.True);
                Assert.That(hands.TryPickupAnyHand(f.Body,original,animate:false),Is.True);Assert.That(hands.TryPickupAnyHand(f.Body,pouch,animate:false),Is.True);
                Assert.That(inv.TryEquip(f.Body,pouch,"belt",silent:true),Is.True);recovered=true;CheckOriginals(consumed,false);
                Assert.That(permits.TryReadPersonalPermit(f.Body,FishingPersonalPermitKind.Rod,out var rp)&&rp==rodPass,Is.True);
                Assert.That(permits.TryReadPersonalPermit(f.Body,FishingPersonalPermitKind.Bait,out var bp)&&bp==baitPass,Is.True);
                TestContext.WriteLine($"Native owner recovery from independent station escrow: exact original rod {original} five parts, pouch {pouch}, remaining original portions {string.Join(',',portions.Where(x=>x!=consumed))}.");
            });
        }
        async Task WalkAvatar(params (int X,int Y)[] cells)
        {await PaidCustodyKey(domain.Avatar,EngineKeyFunctions.Walk,BoundKeyState.Down);try{await PaidCustodyWalk(domain.Avatar,domain.Grid,cells);}finally{await PaidCustodyKey(domain.Avatar,EngineKeyFunctions.Walk,BoundKeyState.Up);}}
        // The real handled-but-rejected throw still starts the normal native 2.5s
        // use delay. Never reset it, advance an artificial clock, or retry a dispatch.
        async Task<(EntityUid Action,ActionComponent Identity,TimeSpan ReadyAt,TimeSpan? PreviousEnd)> WaitThrowActionReady()
        {
            EntityUid action=default;ActionComponent identity=null!;TimeSpan readyAt=default;TimeSpan? previousEnd=null;bool ready=false;
            await Server.WaitAssertion(()=>
            {
                Assert.That(ServerSession!.AttachedEntity,Is.EqualTo(domain.Avatar));Assert.That(hands.GetActiveItem(domain.Avatar),Is.EqualTo(carrier));
                action=SComp<FishingRodComponent>(carrier).ThrowLureActionEntity!.Value;identity=SComp<ActionComponent>(action);
                Assert.That(identity.AttachedEntity,Is.EqualTo(domain.Avatar));Assert.That(identity.Enabled,Is.True);Assert.That(identity.UseDelay,Is.EqualTo(TimeSpan.FromSeconds(2.5)));
            });
            for(var i=0;i<=Pair.SecondsToTicks(5)&&!ready;i++)
            {
                await Server.WaitAssertion(()=>
                {
                    Assert.That(ServerSession!.AttachedEntity,Is.EqualTo(domain.Avatar));Assert.That(hands.GetActiveItem(domain.Avatar),Is.EqualTo(carrier));
                    Assert.That(SComp<FishingRodComponent>(carrier).ThrowLureActionEntity,Is.EqualTo(action));Assert.That(SComp<ActionComponent>(action),Is.SameAs(identity));
                    Assert.That(identity.AttachedEntity,Is.EqualTo(domain.Avatar));Assert.That(identity.Enabled,Is.True);
                    previousEnd=identity.Cooldown?.End;readyAt=SGameTiming.CurTime;ready=previousEnd is not {} end||end<=readyAt;
                });
                if(!ready)await Pair.RunTicksSync(1);
            }
            Assert.That(ready,Is.True,"Wait for the original native throw action's actual cooldown, without clearing it.");
            return(action,identity,readyAt,previousEnd);
        }
        async Task RejectUnboundCast(bool sourceAlive)
        {
            var ready=await WaitThrowActionReady();
            NetEntity netAction=default;NetCoordinates target=default;
            await Server.WaitAssertion(()=>
            {
                Assert.That(ServerSession!.AttachedEntity,Is.EqualTo(domain.Avatar));Assert.That(projection.TryCapture(domain.Avatar,carrier,out _),Is.False);
                Assert.That(cycle.GetState(domain.Avatar),Is.Null);Assert.That(SComp<FishingRodComponent>(carrier).FishingLure,Is.Null);
                var action=SComp<FishingRodComponent>(carrier).ThrowLureActionEntity!.Value;Assert.That(SComp<ActionComponent>(action).AttachedEntity,Is.EqualTo(domain.Avatar));
                netAction=SEntMan.GetNetEntity(action);target=SEntMan.GetNetCoordinates(new EntityCoordinates(domain.Grid,new Vector2(11.5f,11.5f)));
                Assert.That(action,Is.EqualTo(ready.Action));Assert.That(SComp<ActionComponent>(action),Is.SameAs(ready.Identity));
                Assert.That(ready.Identity.Cooldown?.End is not {} deadline||deadline<=SGameTiming.CurTime,Is.True);
            });
            await Client.WaitPost(()=>CEntMan.EntityNetManager.SendSystemNetworkMessage(new RequestPerformActionEvent(netAction,target)));await Pair.RunTicksSync(10);
            await Server.WaitAssertion(()=>
            {
                Assert.That(cycle.GetState(domain.Avatar),Is.Null);Assert.That(SComp<FishingRodComponent>(carrier).FishingLure,Is.Null);
                Assert.That(SComp<ActionComponent>(ready.Action),Is.SameAs(ready.Identity));Assert.That(ready.Identity.AttachedEntity,Is.EqualTo(domain.Avatar));
                // Positive witness that legitimate native action was dispatched/handled;
                // denial must not be attributable to a stale cooldown or missing action.
                Assert.That(ready.Identity.Cooldown.HasValue,Is.True);var cooldown=ready.Identity.Cooldown!.Value;
                Assert.That(cooldown.Start,Is.GreaterThanOrEqualTo(ready.ReadyAt));Assert.That(cooldown.End,Is.GreaterThan(SGameTiming.CurTime));
                Assert.That(cooldown.End-cooldown.Start,Is.EqualTo(TimeSpan.FromSeconds(2.5)));
                if(ready.PreviousEnd is {} previous)Assert.That(cooldown.End,Is.GreaterThan(previous));
                CheckOriginals(null,sourceAlive);
                if(sourceAlive)CheckPaidCustodyEconomy(f,paid,domain.Map);
            });
        }
        async Task<(EntityUid Lure,uint Nonce)> Cast()
        {
            var ready=await WaitThrowActionReady();
            NetEntity netAction=default;NetCoordinates target=default;EntityUid lure=default;uint nonce=0;
            await Server.WaitAssertion(()=>
            {
                Assert.That(projection.TryCapture(domain.Avatar,carrier,out var proof)&&proof.Gear==gear,Is.True);Assert.That(cycle.GetState(domain.Avatar),Is.Null);
                var action=SComp<FishingRodComponent>(carrier).ThrowLureActionEntity!.Value;Assert.That(SComp<ActionComponent>(action).AttachedEntity,Is.EqualTo(domain.Avatar));
                netAction=SEntMan.GetNetEntity(action);target=SEntMan.GetNetCoordinates(new EntityCoordinates(domain.Grid,new Vector2(11.5f,11.5f)));
                Assert.That(action,Is.EqualTo(ready.Action));Assert.That(SComp<ActionComponent>(action),Is.SameAs(ready.Identity));
                Assert.That(ready.Identity.Cooldown?.End is not {} deadline||deadline<=SGameTiming.CurTime,Is.True);
            });
            await Client.WaitPost(()=>CEntMan.EntityNetManager.SendSystemNetworkMessage(new RequestPerformActionEvent(netAction,target)));
            for(var i=0;i<20&&!lure.IsValid();i++){await Pair.RunTicksSync(1);await Server.WaitAssertion(()=>{if(SComp<FishingRodComponent>(carrier).FishingLure is not {} actual)return;lure=actual;Assert.That(SEntMan.HasComponent<ThrownItemComponent>(lure),Is.True);var state=cycle.GetState(domain.Avatar)!.Value;Assert.That(state.Phase,Is.EqualTo(FloatPhase.Cast));nonce=state.Nonce;});}
            Assert.That(lure.IsValid()&&nonce!=0,Is.True);return(lure,nonce);
        }
        async Task WaitSettled((EntityUid Lure,uint Nonce) cast)
        {
            bool landed=false;for(var i=0;i<Pair.SecondsToTicks(8)&&!landed;i++)
            {await Pair.RunTicksSync(1);await Server.WaitAssertion(()=>{var state=cycle.GetState(domain.Avatar);Assert.That(state,Is.Not.Null);Assert.That(state!.Value.Nonce,Is.EqualTo(cast.Nonce));landed=state.Value.Phase==FloatPhase.Settled;});}
            Assert.That(landed,Is.True);await Server.WaitAssertion(()=>{Assert.That(SEntMan.System<FishingZoneSystem>().TryGetZone(cast.Lure,out var zone),Is.True);Assert.That(SComp<MetaDataComponent>(zone.Owner).EntityPrototype?.ID,Is.EqualTo("ArcaneLoneStarCoveFishingWater"));});
        }
        async Task Recall()
        {NetEntity net=default;await Server.WaitAssertion(()=>net=SEntMan.GetNetEntity(SComp<FishingRodComponent>(carrier).PullLureActionEntity!.Value));await Client.WaitPost(()=>CEntMan.EntityNetManager.SendSystemNetworkMessage(new RequestPerformActionEvent(net)));await Pair.RunTicksSync(10);}
        static bool Inside(TimeSpan now,FloatCycleSnapshot snap)
        {var marker=FloatStrikeTiming.Sample(now,snap.NibbleStartedAt,snap.NibbleEndsAt);var sector=FloatStrikeTiming.SampleZone(now,snap.NibbleStartedAt,snap.StrikeZoneMin,snap.StrikeZoneMax);return FloatStrikeTiming.IsInside(marker.Position,sector.Min,sector.Max);}
        async Task SendZ()
        {
            await Client.WaitPost(()=>Client.ResolveDependency<IInputManager>().KeyDown(new KeyEventArgs(Keyboard.Key.Z,false,false,false,false,false,0)));
            try{await Pair.RunTicksSync(3);}finally{await Client.WaitPost(()=>Client.ResolveDependency<IInputManager>().KeyUp(new KeyEventArgs(Keyboard.Key.Z,false,false,false,false,false,0)));}await Pair.RunTicksSync(3);
        }
        async Task NativeDirection(bool pull)
        {
            // Same proven genuine RealTime guard as existing native funding. No reset here.
            var interval=TimeSpan.FromMilliseconds(250);var previous=_lastNativeDirectionReleasedReal;var wall=Stopwatch.StartNew();TimeSpan now=default,down=default;
            if(previous is {} released){await Client.WaitAssertion(()=>now=CGameTiming.RealTime);while(now-released<interval&&wall.Elapsed<TimeSpan.FromSeconds(2)){await Task.Delay(TimeSpan.FromMilliseconds(Math.Max(1,Math.Ceiling((interval-(now-released)).TotalMilliseconds))));await Client.WaitAssertion(()=>now=CGameTiming.RealTime);}Assert.That(now-released,Is.GreaterThanOrEqualTo(interval));}
            var key=pull?Keyboard.Key.PageUp:Keyboard.Key.PageDown;
            await Client.WaitPost(()=>{down=CGameTiming.RealTime;var input=Client.ResolveDependency<IInputManager>();input.KeyDown(new KeyEventArgs(Keyboard.Key.Control,false,false,true,false,false,0));input.KeyDown(new KeyEventArgs(key,false,false,true,false,false,0));});
            try{await Pair.RunTicksSync(Pair.SecondsToTicks(.25f));}finally{await Client.WaitPost(()=>{var input=Client.ResolveDependency<IInputManager>();input.KeyUp(new KeyEventArgs(key,false,false,true,false,false,0));input.KeyUp(new KeyEventArgs(Keyboard.Key.Control,false,false,false,false,false,0));_lastNativeDirectionReleasedReal=CGameTiming.RealTime;});}await Pair.RunTicksSync(2);
            if(previous is {} prior){Assert.That(down-prior,Is.GreaterThanOrEqualTo(interval));++_nativeDirectionPaceChecks;}
        }
        async Task StopAfterHarmful()
        {
            bool awake=false;
            for(var i=0;i<Pair.SecondsToTicks(12)&&!awake;i++){await Pair.RunTicksSync(1);await Pair.RunUntilSynced();bool server=false,client=false;await Server.WaitAssertion(()=>server=ServerSession!.AttachedEntity==f.Body&&SComp<InputMoverComponent>(f.Body).CanMove&&SEntMan.System<ActionBlockerSystem>().CanInteract(f.Body,f.Pod));await Client.WaitAssertion(()=>{var body=CEntMan.GetEntity(f.NetBody);client=Client.AttachedEntity==body&&CEntMan.GetComponent<InputMoverComponent>(body).CanMove;});awake=server&&client;}
            Assert.That(awake,Is.True);await PaidCustodyKey(f.Body,EngineKeyFunctions.Walk,BoundKeyState.Down);
            try{var stand=await PaidCustodyPosition(f.Body,f.Grid);if(MathF.Abs(stand.Y-1.5f)>.13f){Assert.That(stand.X,Is.EqualTo(3.5f).Within(.22f));await PaidCustodyWalkAxis(f.Body,f.Grid,1.5f,false);}await PaidCustodyWalk(f.Body,f.Grid,(2,1),(1,1));}finally{await PaidCustodyKey(f.Body,EngineKeyFunctions.Walk,BoundKeyState.Up);}
            await PaidCustodyPress(f.Body,ContentKeyFunctions.ActivateItemInWorld,f.Console);await Pair.RunTicksSync(20);await Pair.RunUntilSynced();
            await Client.WaitPost(()=>{var ui=CEntMan.System<SharedUserInterfaceSystem>();var entity=CEntMan.GetEntity(f.NetConsole);Assert.That(ui.TryGetOpenUi(entity,QuantumConsoleUiKey.Key,out _),Is.True);ui.ClientSendUiMessage(entity,QuantumConsoleUiKey.Key,new QuantumConsoleStopDomainMessage());});
            await Pair.RunTicksSync(32);await Server.WaitAssertion(()=>{Assert.That(SEntMan.Deleted(domain.Map)&&SEntMan.Deleted(carrier),Is.True);Assert.That(SComp<QuantumServerComponent>(f.Server).State,Is.EqualTo(BitrunningServerState.CoolingDown));Assert.That(projection.TryRead(f.Server,out _),Is.False);CheckPaidCustodyEconomy(f,paid);});
        }
    }

    // Same ordinary starter recipes, true native paid print event and actual native depot
    // API from the independent R1a proof. No private R1a marker/seed/transfer dependency.
    private async Task<(EntityUid Bench,EntityUid Rod,EntityUid[] Parts,FishingFloatRigSnapshot Gear,string Hand)> MakeProjectedRod(FundedStation f)
    {
        string[] recipes=["ArcaneFishingRig","ArcaneFishingBodyWood","ArcaneFishingTackleReelOpenSpin","ArcaneFishingTackleLineMono","ArcaneFishingTackleHookBarbed","ArcaneFishingTackleFloatPear"];
        FishingRigSlot[] slots=[FishingRigSlot.Body,FishingRigSlot.Reel,FishingRigSlot.Line,FishingRigSlot.Terminal,FishingRigSlot.Float];
        var material=SEntMan.System<SharedMaterialStorageSystem>();var lathe=SEntMan.System<LatheSystem>();var research=SEntMan.System<ResearchSystem>();var depot=SEntMan.System<FishingDepotSystem>();var hands=SEntMan.System<SharedHandsSystem>();
        EntityUid bench=default,rack=default,science=default;NetEntity net=default;FishingWorkbenchBoardPrintProbeComponent probe=null!;List<EntityUid> printed=[],inputs=[];
        var remaining=new Dictionary<string,int>{{"Steel",400},{"Plastic",400},{"Wood",200}};
        await Server.WaitAssertion(()=>
        {
            SSpawnAtPosition("CableApcExtension",PaidStationCell(f,1,1));SSpawnAtPosition("CableApcExtension",PaidStationCell(f,1,2));
            bench=SSpawnAtPosition("ArcaneFishingWorkbench",PaidStationCell(f,1,2));rack=SSpawnAtPosition("ArcaneFishingTackleLoadingRack",PaidStationCell(f,2,2));science=SSpawnAtPosition("ResearchAndDevelopmentServer",PaidStationCell(f,-1,0));net=SEntMan.GetNetEntity(bench);
            Assert.That(SEntMan.System<SharedDeviceLinkSystem>().ToggleLink(f.Body,bench,rack,FishingDepotSystem.SourcePort,FishingDepotSystem.SinkPort),Is.True);probe=SEntMan.AddComponent<FishingWorkbenchBoardPrintProbeComponent>(bench);
        });
        await WaitPaidBenchPower(bench,science);await Pair.RunTicksSync(32);
        await Server.WaitAssertion(()=>
        {
            Assert.That(research.TryGetClientServer(bench,out var linked,out _)&&linked==science,Is.True);Assert.That(SComp<TechnologyDatabaseComponent>(science).ResearchedTechnologies.Any(t=>t.Id=="FishingEquip"),Is.True);
            Assert.That(lathe.GetAvailableRecipes(bench,SComp<LatheComponent>(bench)).Select(x=>x.Id),Does.Contain(recipes[0]).And.Contain(recipes[1]).And.Contain(recipes[2]).And.Contain(recipes[3]).And.Contain(recipes[4]).And.Contain(recipes[5]));
            foreach(var (id,count) in new[]{("SheetSteel1",4),("SheetPlastic1",4),("MaterialWoodPlank1",2)})for(var i=0;i<count;i++){var item=SSpawnAtPosition(id,PaidStationCell(f,1,1));inputs.Add(item);Assert.That(material.TryInsertMaterialEntity(f.Body,item,bench),Is.True);}Assert.That(inputs.Distinct().Count(),Is.EqualTo(10));CheckMaterial();
        });
        await PaidCustodyPress(f.Body,ContentKeyFunctions.ActivateItemInWorld,bench);await Pair.RunTicksSync(20);await Pair.RunUntilSynced();BoundUserInterface panel=null!;
        await Client.WaitAssertion(()=>{Assert.That(CEntMan.System<SharedUserInterfaceSystem>().TryGetOpenUi(CEntMan.GetEntity(net),LatheUiKey.Key,out var actual),Is.True);panel=actual!;});
        foreach(var recipe in recipes)
        {
            await Server.WaitAssertion(()=>{var def=Server.ProtoMan.Index<LatheRecipePrototype>(recipe);Assert.That(def.ApplyMaterialDiscount,Is.False);Assert.That(def.Result?.Id,Is.EqualTo(recipe));foreach(var (mat,cost) in def.Materials)remaining[mat.Id]-=cost;Assert.That(probe.Count,Is.EqualTo(printed.Count));});
            await Client.WaitPost(()=>{var ui=CEntMan.System<SharedUserInterfaceSystem>();Assert.That(ui.TryGetOpenUi(CEntMan.GetEntity(net),LatheUiKey.Key,out var actual)&&ReferenceEquals(actual,panel),Is.True);ui.ClientSendUiMessage(CEntMan.GetEntity(net),LatheUiKey.Key,new LatheQueueRecipeMessage(recipe,1));});
            bool complete=false;var count=printed.Count+1;for(var i=0;i<40&&!complete;i++){await Pair.RunTicksSync(16);await Server.WaitAssertion(()=>complete=probe.Count>=count);}Assert.That(complete,Is.True);
            await Server.WaitAssertion(()=>{Assert.That(probe.Count,Is.EqualTo(count));var output=probe.Output;Assert.That(printed,Does.Not.Contain(output));Assert.That(SComp<MetaDataComponent>(output).EntityPrototype?.ID,Is.EqualTo(recipe));printed.Add(output);CheckMaterial();Assert.That(hands.TryPickupAnyHand(f.Body,output,animate:false),Is.True);Assert.That(depot.TryDeposit(f.Body,rack,output),Is.EqualTo(FishingDepotResult.Success));});
        }
        await Client.WaitPost(()=>panel.Close());await Pair.RunTicksSync(20);FishingFloatRigSnapshot gear=default;string? hand=null;
        await Server.WaitAssertion(()=>
        {
            Assert.That(printed.Distinct().Count(),Is.EqualTo(6));Assert.That(inputs.All(SEntMan.Deleted),Is.True);Assert.That(remaining.Values.All(x=>x==0),Is.True);CheckMaterial();
            var rod=printed[0];var view=depot.GetSnapshot(f.Body,bench);Assert.That(depot.Begin(f.Body,bench,rod,view.InventoryGeneration),Is.EqualTo(FishingDepotResult.Success));
            for(var i=0;i<5;i++){view=depot.GetSnapshot(f.Body,bench);Assert.That(depot.Stage(f.Body,bench,view.DraftId,view.Revision,slots[i],printed[i+1]),Is.EqualTo(FishingDepotResult.Success));}
            view=depot.GetSnapshot(f.Body,bench);Assert.That(depot.Commit(f.Body,bench,view.DraftId,view.Revision,requireOwnerReady:true),Is.EqualTo(FishingDepotResult.Success));
            Assert.That(depot.CollectReady(f.Body,bench,rod,depot.GetSnapshot(f.Body,bench).ReadyTicket),Is.EqualTo(FishingDepotResult.Success));
            Assert.That(hands.IsHolding(f.Body,rod,out hand),Is.True);hands.TrySetActiveHand(f.Body,hand);Assert.That(hands.GetActiveItem(f.Body),Is.EqualTo(rod));
            Assert.That(SEntMan.System<FishingRigSystem>().TryCaptureFloatRig(rod,out gear),Is.True);Assert.That(new[]{gear.Body,gear.Reel,gear.Line,gear.Terminal,gear.Float},Is.EqualTo(printed.Skip(1)));
        });
        await Pair.RunTicksSync(Pair.SecondsToTicks(3));return(bench,printed[0],printed.Skip(1).ToArray(),gear,hand!);
        void CheckMaterial(){foreach(var (mat,count) in remaining)Assert.That(material.GetMaterialAmount(bench,mat,localOnly:true),Is.EqualTo(count));}
    }
}
