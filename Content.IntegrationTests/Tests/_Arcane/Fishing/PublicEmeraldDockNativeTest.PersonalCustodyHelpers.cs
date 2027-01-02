// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using System.Linq;
using System.Numerics;
using Content.Arcane.Common.Bitrunning.Components;
using Content.Arcane.Server.Bitrunning.Components;
using Content.Arcane.Server.Bitrunning.Systems;
using Content.Arcane.Server.Fishing;
using Content.Arcane.Server.Fishing.Workbench;
using Content.Arcane.Shared.Bitrunning;
using Content.Arcane.Shared.Bitrunning.Components;
using Content.Arcane.Shared.Bitrunning.Systems;
using Content.Client.Interaction;
using Content.Server.Power.EntitySystems;
using Content.Server.Power.Components;
using Content.Shared.ActionBlocker;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Doors.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Input;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Mind;
using Content.Shared.Movement.Components;
using Content.Shared.PDA;
using Content.Shared.Storage;
using Robust.Client.Input;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Input;
using Robust.Shared.Map;
using Robust.Shared.Player;

namespace Content.IntegrationTests.Tests._Arcane.Fishing;

public sealed partial class PublicEmeraldDockNativeTest
{
    private sealed record PaidCustodyDomain(EntityUid Map,EntityUid Grid,EntityUid Divider,EntityUid Avatar,
        HashSet<EntityUid> OriginalStock,EntityUid Crate,EntityUid[] CrateContents);

    // A real native inventory migration after the existing actual PDA purchase witness:
    // only the same earned account and two original paid passes, no new card or receipt.
    // R1a's separate dry private craft fixture still explicitly requires a bare worn ID.
    private async Task CarryPaidCustodyOriginals(FundedStation f,EntityUid rodPass,EntityUid baitPass,bool bareCard)
    {
        await Server.WaitAssertion(()=>
        {
            var inventory=SEntMan.System<InventorySystem>();var hands=SEntMan.System<SharedHandsSystem>();
            var permits=SEntMan.System<FishingPersonalPermitSystem>();
            Assert.That(inventory.TryGetSlotEntity(f.Body,"id",out var pda)&&SComp<PdaComponent>(pda.Value).ContainedId==f.Card,Is.True);
            if(bareCard)
            {
                Assert.That(SEntMan.System<ItemSlotsSystem>().TryEject(pda!.Value,PdaComponent.PdaIdSlotId,null,out var original,doAfter:false)&&original==f.Card,Is.True);
                Assert.That(inventory.TryUnequip(f.Body,"id",out var removed)&&removed==pda,Is.True);
                Assert.That(inventory.TryEquip(f.Body,f.Card,"id"),Is.True);
            }
            Assert.That(hands.IsHolding(f.Body,rodPass)&&hands.IsHolding(f.Body,baitPass),Is.True);
            Assert.That(inventory.TryEquip(f.Body,rodPass,"pocket1"),Is.True);
            Assert.That(inventory.TryEquip(f.Body,baitPass,"pocket2"),Is.True);
            Assert.That(hands.EnumerateHeld(f.Body),Is.Empty);
            Assert.That(permits.TryCaptureAdmissionPermit(f.Body,FishingPersonalPermitKind.Rod,out var rp)&&rp.Receipt.Permit==rodPass,Is.True);
            Assert.That(permits.TryCaptureAdmissionPermit(f.Body,FishingPersonalPermitKind.Bait,out var bp)&&bp.Receipt.Permit==baitPass,Is.True);
        });
        await Pair.RunTicksSync(3);await Pair.RunUntilSynced();
    }

    private EntityCoordinates PaidStationCell(FundedStation f,int x,int y)=>new(f.Grid,new Vector2(x+.5f,y+.5f));
    private HashSet<EntityUid> PaidOnMap(string id,EntityUid map)
    {
        HashSet<EntityUid> result=[];var query=SEntMan.AllEntityQueryEnumerator<MetaDataComponent,TransformComponent>();
        while(query.MoveNext(out var uid,out var meta,out var xform))if(xform.MapUid==map&&meta.EntityPrototype?.ID==id&&!SEntMan.IsQueuedForDeletion(uid))result.Add(uid);
        return result;
    }
    private HashSet<EntityUid> PaidNativeTexasStock(EntityUid map)
    {
        HashSet<EntityUid> result=[];var query=SEntMan.AllEntityQueryEnumerator<MetaDataComponent,TransformComponent>();
        while(query.MoveNext(out var uid,out _,out var xform))if(xform.MapUid==map &&
            (SEntMan.HasComponent<LoneStarLoanerRuntimeComponent>(uid)||SEntMan.HasComponent<LoneStarFittedGearRuntimeComponent>(uid)||SEntMan.HasComponent<LoneStarIssuedBaitRuntimeComponent>(uid)))result.Add(uid);
        return result;
    }
    private void CheckPaidCustodyEconomy(FundedStation f,uint paid,EntityUid? map=null)
    {
        var run=SComp<QuantumServerComponent>(f.Server);
        Assert.That(run.Points,Is.EqualTo(f.ServerPoints));Assert.That(run.ObjectivePoints,Is.Zero);
        Assert.That(run.ObjectiveCompleted||run.CompletionLootDelivered,Is.False);
        Assert.That(SComp<ByteforgeComponent>(f.Byteforge).VisualPulseSerial,Is.EqualTo(f.ForgePulse));
        Assert.That(PaidOnMap("CrateBitrunSecureReward",f.Map),Is.EquivalentTo(f.TexasCrates.Keys));
        foreach(var (crate,contents) in f.TexasCrates)
        {
            Assert.That(SEntMan.Deleted(crate),Is.False);
            Assert.That(SComp<Content.Shared.Storage.Components.EntityStorageComponent>(crate).Contents.ContainedEntities,Is.EquivalentTo(contents));
        }
        if(map is {} actual&&!SEntMan.Deleted(actual))Assert.That(PaidOnMap("CrateBitrunSecureReward",actual),Is.Empty);
        var account=SEntMan.System<BitrunningPointsSystem>().GetPointComp(f.Body);
        Assert.That(account?.Owner,Is.EqualTo(f.Card));Assert.That(account?.Comp?.Points,Is.EqualTo(f.Balance-paid));
        var lifecycle=SEntMan.System<FishingResearchLifecycleSystem>();
        Assert.That(lifecycle.TryGetStationRunReceipts(f.Station,out var receipts)&&receipts.IsEmpty,Is.True);
        Assert.That(lifecycle.TryGetRunReceiptProgress(f.Server,out _),Is.False);
    }

    private async Task WaitPaidBenchPower(params EntityUid[] machines)
    {
        bool powered=false;
        for(var i=0;i<60&&!powered;i++)
        {await Pair.RunTicksSync(8);await Server.WaitAssertion(()=>powered=machines.All(uid=>SComp<ApcPowerReceiverComponent>(uid).Powered));}
        Assert.That(powered,Is.True);
    }
    private async Task PaidCustodyKey(EntityUid actor,BoundKeyFunction key,BoundKeyState state,NetEntity? target=null,ScreenCoordinates screen=default)
    {
        NetEntity netActor=default;await Server.WaitAssertion(()=>netActor=SEntMan.GetNetEntity(actor));
        await Client.WaitPost(()=>
        {
            var local=CEntMan.GetEntity(netActor);Assert.That(Client.AttachedEntity,Is.EqualTo(local));
            var binds=Client.ResolveDependency<IInputManager>();var cursor=target is {} net?CEntMan.GetEntity(net):EntityUid.Invalid;
            var msg=new ClientFullInputCmdMessage(CGameTiming.CurTick,CGameTiming.TickFraction,binds.NetworkBindMap.KeyFunctionID(key))
            {State=state,Coordinates=CEntMan.GetComponent<TransformComponent>(target==null?local:cursor).Coordinates,Uid=cursor,ScreenCoordinates=screen};
            CEntMan.System<Robust.Client.GameObjects.InputSystem>().HandleInputCommand(Client.Session,key,msg);
        });
    }
    private async Task PaidCustodyPress(EntityUid actor,BoundKeyFunction key,EntityUid target)
    {
        NetEntity net=default;await Server.WaitAssertion(()=>
        {Assert.That(ServerSession!.AttachedEntity,Is.EqualTo(actor));Assert.That(SEntMan.System<SharedInteractionSystem>().InRangeUnobstructed(actor,target),Is.True);net=SEntMan.GetNetEntity(target);});
        await Pair.RunUntilSynced();await PaidCustodyKey(actor,key,BoundKeyState.Down,net);
        try{await Pair.RunTicksSync(3);}finally{await PaidCustodyKey(actor,key,BoundKeyState.Up,net);}
        await Pair.RunTicksSync(3);
    }
    private async Task<Vector2> PaidCustodyPosition(EntityUid actor,EntityUid grid)
    {
        Vector2 pos=default;await Server.WaitAssertion(()=>
        {Assert.That(ServerSession!.AttachedEntity,Is.EqualTo(actor));var tx=SComp<TransformComponent>(actor);Assert.That(tx.Coordinates.EntityId,Is.EqualTo(grid));Assert.That(SComp<InputMoverComponent>(actor).CanMove,Is.True);pos=tx.Coordinates.Position;});return pos;
    }
    private async Task PaidCustodyWalkAxis(EntityUid actor,EntityUid grid,float goal,bool horizontal)
    {
        var pos=await PaidCustodyPosition(actor,grid);var lateral=horizontal?pos.Y:pos.X;
        for(var i=0;i<64;i++)
        {
            pos=await PaidCustodyPosition(actor,grid);var delta=goal-(horizontal?pos.X:pos.Y);
            if(MathF.Abs(delta)<=.13f){Assert.That(horizontal?pos.Y:pos.X,Is.EqualTo(lateral).Within(.20f));return;}
            var key=horizontal?(delta>0?EngineKeyFunctions.MoveRight:EngineKeyFunctions.MoveLeft):(delta>0?EngineKeyFunctions.MoveUp:EngineKeyFunctions.MoveDown);
            await PaidCustodyKey(actor,key,BoundKeyState.Down);try{await Pair.RunTicksSync(MathF.Abs(delta)>.40f?5:1);}finally{await PaidCustodyKey(actor,key,BoundKeyState.Up);}await Pair.RunTicksSync(5);
        }
        Assert.Fail($"Native paid custody walk did not reach {goal}; actual {pos}.");
    }
    private async Task PaidCustodyWalk(EntityUid actor,EntityUid grid,params (int X,int Y)[] cells)
    {
        foreach(var (x,y) in cells)
        {
            var pos=await PaidCustodyPosition(actor,grid);var goal=new Vector2(x+.5f,y+.5f);
            var dx=MathF.Abs(goal.X-pos.X);var dy=MathF.Abs(goal.Y-pos.Y);Assert.That(dx<.22f||dy<.22f,Is.True);
            if(dx>dy)await PaidCustodyWalkAxis(actor,grid,goal.X,true);else await PaidCustodyWalkAxis(actor,grid,goal.Y,false);
            pos=await PaidCustodyPosition(actor,grid);Assert.That(pos.X,Is.EqualTo(goal.X).Within(.13f));Assert.That(pos.Y,Is.EqualTo(goal.Y).Within(.13f));
        }
    }
    private async Task PaidCustodyDoor(EntityUid avatar,EntityUid door,bool open)
    {
        await Server.WaitAssertion(()=>Assert.That(SComp<DoorComponent>(door).State,Is.EqualTo(open?DoorState.Closed:DoorState.Open)));
        await PaidCustodyPress(avatar,ContentKeyFunctions.ActivateItemInWorld,door);await Pair.RunTicksSync(Pair.SecondsToTicks(.8f));
        await Server.WaitAssertion(()=>Assert.That(SComp<DoorComponent>(door).State,Is.EqualTo(open?DoorState.Open:DoorState.Closed)));
    }
    // Real native BUI command, actual private test-only reservation hooks bracket native pod insertion.
    // No direct connection, actor relocation, point award or alternate map.
    private async Task<PaidCustodyDomain> EnterPaidCustodyTexas(FundedStation f,uint paid,Action<EntityUid,EntityUid>? afterBoot,
        Action? afterBodyInsertion,Action<EntityUid>? afterAdmission,Func<Task>? beforePod=null)
    {
        var ui=SEntMan.System<SharedUserInterfaceSystem>();QuantumServerComponent run=null!;
        EntityUid map=default,grid=default,avatar=default,divider=default,crate=default;HashSet<EntityUid> stock=[];EntityUid[] crateContents=[];
        await PaidCustodyPress(f.Body,ContentKeyFunctions.ActivateItemInWorld,f.Console);await Pair.RunTicksSync(20);await Pair.RunUntilSynced();
        await Server.WaitAssertion(()=>{run=SComp<QuantumServerComponent>(f.Server);Assert.That(ui.IsUiOpen(f.Console,QuantumConsoleUiKey.Key,f.Body),Is.True);Assert.That(run.State,Is.EqualTo(BitrunningServerState.Ready));CheckPaidCustodyEconomy(f,paid);});
        await Client.WaitPost(()=>
        {var cu=CEntMan.System<SharedUserInterfaceSystem>();var entity=CEntMan.GetEntity(f.NetConsole);Assert.That(cu.TryGetOpenUi(entity,QuantumConsoleUiKey.Key,out _),Is.True);cu.ClientSendUiMessage(entity,QuantumConsoleUiKey.Key,new QuantumConsoleLoadDomainMessage("LoneStarLake"));});
        await Pair.RunTicksSync(20);
        await Server.WaitAssertion(()=>
        {
            Assert.That(run.State,Is.EqualTo(BitrunningServerState.Running));Assert.That(run.CurrentDomain,Is.EqualTo("LoneStarLake"));Assert.That(run.WasRandomizedRun,Is.False);
            map=run.DomainMapUid!.Value;grid=run.DomainGridUid!.Value;Assert.That(run.SpawnCoordinates,Is.EqualTo(new EntityCoordinates(grid,new Vector2(5.5f,19.5f))));
            Assert.That(run.ExitCoordinates,Is.EqualTo(new EntityCoordinates(grid,new Vector2(11.5f,21.5f))));
            divider=PaidOnMap("WoodDoor",map).Single(x=>SComp<TransformComponent>(x).Coordinates==new EntityCoordinates(grid,new Vector2(8.5f,20.5f)));
            crate=PaidOnMap("CrateWooden",map).Single(x=>SComp<TransformComponent>(x).Coordinates==new EntityCoordinates(grid,new Vector2(4.5f,20.5f)));
            crateContents=SComp<Content.Shared.Storage.Components.EntityStorageComponent>(crate).Contents.ContainedEntities.ToArray();Assert.That(crateContents.Distinct().Count(),Is.EqualTo(20));
            stock=PaidNativeTexasStock(map);Assert.That(stock.Count,Is.Positive);afterBoot?.Invoke(map,grid);CheckPaidCustodyEconomy(f,paid,map);
        });
        await Client.WaitPost(()=>{Assert.That(CEntMan.System<SharedUserInterfaceSystem>().TryGetOpenUi(CEntMan.GetEntity(f.NetConsole),QuantumConsoleUiKey.Key,out var panel),Is.True);panel!.Close();});
        await Pair.RunTicksSync(20);await Server.WaitAssertion(()=>Assert.That(ui.IsUiOpen(f.Console,QuantumConsoleUiKey.Key,f.Body),Is.False));
        if(beforePod!=null)await beforePod(); // station-only actual native deposit, before pod drag
        await PaidCustodyKey(f.Body,EngineKeyFunctions.Walk,BoundKeyState.Down);
        try{await PaidCustodyWalk(f.Body,f.Grid,(2,1),(3,1));}finally{await PaidCustodyKey(f.Body,EngineKeyFunctions.Walk,BoundKeyState.Up);}
        NetEntity netPod=default;await Server.WaitAssertion(()=>{Assert.That(SEntMan.System<SharedInteractionSystem>().InRangeUnobstructed(f.Body,f.Pod),Is.True);Assert.That(SComp<NetpodComponent>(f.Pod).Occupant,Is.Null);netPod=SEntMan.GetNetEntity(f.Pod);});
        float screenX=0;await Client.WaitAssertion(()=>screenX=CEntMan.System<DragDropSystem>().Deadzone+1f);
        await PaidCustodyKey(f.Body,EngineKeyFunctions.Use,BoundKeyState.Down,f.NetBody,new ScreenCoordinates(screenX,0f,WindowId.Main));
        try{await Pair.RunTicksSync(3);}finally{await PaidCustodyKey(f.Body,EngineKeyFunctions.Use,BoundKeyState.Up,netPod,new ScreenCoordinates(0f,0f,WindowId.Main));}
        bool occupied=false;for(var i=0;i<30&&!occupied;i++){await Pair.RunTicksSync(1);await Server.WaitAssertion(()=>occupied=SComp<NetpodComponent>(f.Pod).Occupant==f.Body);}
        Assert.That(occupied,Is.True);await Server.WaitAssertion(()=>
        {Assert.That(ServerSession!.AttachedEntity,Is.EqualTo(f.Body));Assert.That(SComp<NetpodComponent>(f.Pod).Avatar,Is.Null);afterBodyInsertion?.Invoke();});
        for(var i=0;i<60&&avatar==default;i++){await Pair.RunTicksSync(8);await Server.WaitAssertion(()=>{if(ServerSession!.AttachedEntity is {} actor&&actor!=f.Body)avatar=actor;});}
        Assert.That(avatar.IsValid(),Is.True);
        await Server.WaitAssertion(()=>
        {
            Assert.That(SComp<NetpodComponent>(f.Pod).Avatar,Is.EqualTo(avatar));Assert.That(SComp<AvatarConnectionComponent>(avatar).OriginalBody,Is.EqualTo(f.Body));
            Assert.That(SComp<AvatarConnectionComponent>(avatar).RunnerMind,Is.EqualTo(f.Mind));Assert.That(run.ActiveConnections,Is.EquivalentTo(new[]{avatar}));
            Assert.That(SComp<TransformComponent>(avatar).MapUid,Is.EqualTo(map));Assert.That(SEntMan.System<SharedContainerSystem>().GetContainer(f.Pod,"netpod-body").ContainedEntities,Is.EquivalentTo(new[]{f.Body}));
            afterAdmission?.Invoke(avatar);CheckPaidCustodyEconomy(f,paid,map);
        });
        await Pair.RunTicksSync(Pair.SecondsToTicks(3));await Pair.ReallyBeIdle(5);await Pair.RunUntilSynced();
        var spawn=await PaidCustodyPosition(avatar,grid);Assert.That(spawn.X,Is.EqualTo(5.5f).Within(.13f));Assert.That(spawn.Y,Is.EqualTo(19.5f).Within(.13f));
        return new(map,grid,divider,avatar,stock,crate,crateContents);
    }
    private async Task ExitPaidCustodyTexas(FundedStation f,PaidCustodyDomain domain,uint paid,Action onReturned)
    {
        var avatar=domain.Avatar;var grid=domain.Grid;QuantumServerComponent run=null!;await Server.WaitAssertion(()=>run=SComp<QuantumServerComponent>(f.Server));
        await PaidCustodyKey(avatar,EngineKeyFunctions.Walk,BoundKeyState.Down);
        try
        {
            await PaidCustodyWalk(avatar,grid,(6,19),(6,20),(7,20));await PaidCustodyDoor(avatar,domain.Divider,true);
            await PaidCustodyWalk(avatar,grid,(8,20),(9,20));await PaidCustodyDoor(avatar,domain.Divider,false);
            await PaidCustodyWalk(avatar,grid,(10,20),(11,20),(11,21));
        }
        finally{await PaidCustodyKey(avatar,EngineKeyFunctions.Walk,BoundKeyState.Up);}
        bool returned=false;
        for(var i=0;i<12&&!returned;i++){await Pair.RunTicksSync(Pair.SecondsToTicks(1));await Server.WaitAssertion(()=>returned=ServerSession!.AttachedEntity==f.Body);}
        Assert.That(returned,Is.True,"Actual mapped exit must restore the same original station body; no generic/direct disconnect fallback.");
        await Pair.RunTicksSync(Pair.SecondsToTicks(3)); // Native item audio expiry and exact marker retirement.
        await Server.WaitAssertion(()=>
        {
            Assert.That(ServerSession!.AttachedEntity,Is.EqualTo(f.Body));Assert.That(SEntMan.System<SharedMindSystem>().TryGetMind(f.Body,out var mind,out var mindComp)&&mind==f.Mind&&mindComp.OwnedEntity==f.Body,Is.True);
            Assert.That(run.ActiveConnections,Is.Empty);Assert.That(SComp<NetpodComponent>(f.Pod).Occupant,Is.Null);
            Assert.That(SEntMan.System<SharedContainerSystem>().GetContainer(f.Pod,"netpod-body").ContainedEntities,Is.Empty);
            Assert.That(SEntMan.Deleted(avatar),Is.False);Assert.That(PaidNativeTexasStock(domain.Map),Is.EquivalentTo(domain.OriginalStock));
            Assert.That(SComp<Content.Shared.Storage.Components.EntityStorageComponent>(domain.Crate).Contents.ContainedEntities,Is.EquivalentTo(domain.CrateContents));
            onReturned();CheckPaidCustodyEconomy(f,paid,domain.Map);
        });
        // Observe native post-exit paralysis/blindness recovery, no status edit or arbitrary retry.
        bool awake=false;
        for(var i=0;i<Pair.SecondsToTicks(12)&&!awake;i++)
        {
            await Pair.RunTicksSync(1);await Pair.RunUntilSynced();bool server=false,client=false;
            await Server.WaitAssertion(()=>server=ServerSession!.AttachedEntity==f.Body&&SComp<InputMoverComponent>(f.Body).CanMove&&SEntMan.System<ActionBlockerSystem>().CanInteract(f.Body,f.Pod));
            await Client.WaitAssertion(()=>{var body=CEntMan.GetEntity(f.NetBody);client=Client.AttachedEntity==body&&CEntMan.GetComponent<InputMoverComponent>(body).CanMove;});
            awake=server&&client;
        }
        Assert.That(awake,Is.True);
        await PaidCustodyKey(f.Body,EngineKeyFunctions.Walk,BoundKeyState.Down);
        try{var stand=await PaidCustodyPosition(f.Body,f.Grid);if(MathF.Abs(stand.Y-1.5f)>.13f){Assert.That(stand.X,Is.EqualTo(3.5f).Within(.22f));await PaidCustodyWalkAxis(f.Body,f.Grid,1.5f,false);}await PaidCustodyWalk(f.Body,f.Grid,(2,1),(1,1));}
        finally{await PaidCustodyKey(f.Body,EngineKeyFunctions.Walk,BoundKeyState.Up);}
        await PaidCustodyPress(f.Body,ContentKeyFunctions.ActivateItemInWorld,f.Console);await Pair.RunTicksSync(20);await Pair.RunUntilSynced();
        await Client.WaitPost(()=>{var ui=CEntMan.System<SharedUserInterfaceSystem>();var console=CEntMan.GetEntity(f.NetConsole);Assert.That(ui.TryGetOpenUi(console,QuantumConsoleUiKey.Key,out _),Is.True);ui.ClientSendUiMessage(console,QuantumConsoleUiKey.Key,new QuantumConsoleStopDomainMessage());});
        await Pair.RunTicksSync(32);await Server.WaitAssertion(()=>
        {
            Assert.That(run.State,Is.EqualTo(BitrunningServerState.CoolingDown));Assert.That(run.DomainMapUid,Is.Null);Assert.That(SEntMan.Deleted(domain.Map)&&SEntMan.Deleted(avatar),Is.True);
            Assert.That(domain.OriginalStock.All(SEntMan.Deleted)&&domain.CrateContents.All(SEntMan.Deleted),Is.True);
            onReturned();CheckPaidCustodyEconomy(f,paid);
        });
    }
}

// Deliberate adverse QA callback: the exact real paid pass is moved by one ordinary no-force
// native container Insert into an existing physical station box at the exact successful crossing.
// This models an outside synchronous entitlement loss. It is not a new game action or player UI.
[RegisterComponent]
public sealed partial class PaidCustodyLatePermitLossProbeComponent : Component
{
    public EntityUid Body,Server,Permit,Receiver;
    public string SourceSlot=string.Empty;
    public bool Observed,Removed;
}
public sealed partial class PaidCustodyLatePermitLossProbeSystem : EntitySystem
{
    [Dependency] private SharedContainerSystem _containers=default!;
    public override void Initialize()=>SubscribeLocalEvent<PaidCustodyLatePermitLossProbeComponent,EntGotInsertedIntoContainerMessage>(OnInserted);
    private void OnInserted(Entity<PaidCustodyLatePermitLossProbeComponent> ent,ref EntGotInsertedIntoContainerMessage args)
    {
        var comp=ent.Comp;if(comp.Observed||args.Entity!=ent.Owner||!TryComp<AvatarConnectionComponent>(args.Container.Owner,out var conn)||conn.OriginalBody!=comp.Body||conn.Server!=comp.Server)return;
        comp.Observed=true;
        if(!_containers.TryGetContainer(comp.Body,comp.SourceSlot,out var from)||!from.Contains(comp.Permit)||
           !_containers.TryGetContainer(comp.Receiver,StorageComponent.ContainerId,out var destination)||destination.ContainedEntities.Count!=0||
           !_containers.TryGetContainingContainer(comp.Permit,out var actual)||!ReferenceEquals(actual,from))return;
        comp.Removed=_containers.Insert(comp.Permit,destination)&&!from.Contains(comp.Permit)&&destination.Contains(comp.Permit);
    }
}
