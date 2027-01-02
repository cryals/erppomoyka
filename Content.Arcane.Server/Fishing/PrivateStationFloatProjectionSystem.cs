// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using System.Linq;
using Content.Arcane.Common.Bitrunning.Components;
using Content.Arcane.Server.Bitrunning.Components;
using Content.Arcane.Server.Fishing.Preparation;
using Content.Arcane.Shared.Bitrunning;
using Content.Arcane.Shared.Bitrunning.Components;
using Content.Arcane.Shared.Fishing;
using Content.Goobstation.Shared.Fishing.Components;
using Content.Server.Power.EntitySystems;
using Content.Server.Station.Systems;
using Content.Shared.Actions.Components;
using Content.Shared.Construction.Components;
using Content.Shared.Destructible;
using Content.Shared.Storage.Components;
using Content.Shared.Storage.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Hands;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Item;
using Content.Shared.Mind;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Station.Components;
using Content.Shared.Storage;
using Robust.Shared.Containers;
using Robust.Shared.Enums;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;

namespace Content.Arcane.Server.Fishing;

// Deliberately separate private virtual-bitrunning prototype: no source original leaves
// the station, no duplicated rod/parts/portion, no public vendor SKU, price or entry hook.
// A single EXISTING issued basic Texas loaner is the avatar's domain-only display/carrier.
[RegisterComponent, UnsavedComponent, Access(typeof(PrivateStationFloatProjectionSystem))]
public sealed partial class PrivateStationFloatOriginalLockComponent : Component
{
    internal StationFloatProjectionScope? Scope;
}
[RegisterComponent, UnsavedComponent, Access(typeof(PrivateStationFloatProjectionSystem))]
public sealed partial class PrivateStationFloatCarrierComponent : Component
{
    internal StationFloatProjectionScope? Scope;
}
// Exact native station locker closure led by the original paid body, no automatic transfer.
[RegisterComponent, UnsavedComponent, Access(typeof(PrivateStationFloatProjectionSystem))]
public sealed partial class PrivateStationFloatEscrowComponent : Component
{
    internal StationFloatProjectionScope? Scope;
}
// Never an admission credential. Private scope cannot flow into generic cash/objective helpers,
// including during provisional output spawn or after the station source is independently lost.
[RegisterComponent, UnsavedComponent]
public sealed partial class PrivateStationFloatProjectionRunComponent : Component;
[RegisterComponent, UnsavedComponent]
public sealed partial class PrivateStationFloatProjectionResultComponent : Component;
internal sealed class StationFloatProjectionScope(EntityUid server, QuantumServerComponent run, EntityUid pod,
    NetpodComponent podIdentity, BaseContainer bodySlot, EntityUid body, EntityUid station,
    StationDataComponent stationIdentity, EntityUid stationMap, EntityUid stationGrid,
    EntityUid domainMap, EntityUid domainGrid, MapComponent mapIdentity, MapGridComponent gridIdentity,
    ICommonSession session, EntityUid mind, MindComponent mindIdentity,
    FishingPersonalAdmissionPermit rodPermit, EntityUid rod, FishingRigComponent rigIdentity,
    FishingRodComponent rodIdentity, BaseContainer sourceHand, FishingFloatRigSnapshot gear,
    Dictionary<EntityUid,BaseContainer> partSlots,EntityUid escrow,EntityStorageComponent escrowIdentity,BaseContainer escrowStorage,
    EntityUid? pouch, BaseContainer? pouchStorage,
    BaseContainer? belt, FishingPersonalAdmissionPermit? baitPermit,
    Dictionary<EntityUid,StationPreparedBaitEvidence> portions, bool publicProjection=false, PublicRodVenue? venue=null)
{
    internal readonly bool Public=publicProjection;
    internal readonly PublicRodVenue? Venue=venue;
    internal bool RecoveryReady;
    internal readonly Guid Generation=Guid.NewGuid();
    internal readonly EntityUid Server=server,Pod=pod,Body=body,Station=station,StationMap=stationMap,StationGrid=stationGrid,
        DomainMap=domainMap,DomainGrid=domainGrid,Mind=mind,Rod=rod;
    internal readonly QuantumServerComponent Run=run;
    internal readonly NetpodComponent PodIdentity=podIdentity;
    internal readonly BaseContainer BodySlot=bodySlot,SourceHand=sourceHand,EscrowStorage=escrowStorage;
    internal readonly EntityUid Escrow=escrow;
    internal readonly EntityStorageComponent EscrowIdentity=escrowIdentity;
    internal PrivateStationFloatEscrowComponent? EscrowMarker;
    internal bool Deposited;
    internal readonly StationDataComponent StationIdentity=stationIdentity;
    internal readonly MapComponent MapIdentity=mapIdentity;
    internal readonly MapGridComponent GridIdentity=gridIdentity;
    internal readonly TimeSpan DomainStarted=run.DomainStartTime;
    internal readonly ICommonSession Session=session;
    internal readonly MindComponent MindIdentity=mindIdentity;
    internal readonly FishingPersonalAdmissionPermit RodPermit=rodPermit;
    internal readonly FishingRigComponent RigIdentity=rigIdentity;
    internal readonly FishingRodComponent RodIdentity=rodIdentity;
    internal readonly FishingFloatRigSnapshot Gear=gear;
    internal readonly Dictionary<EntityUid,BaseContainer> Parts=partSlots;
    internal readonly EntityUid? Pouch=pouch;
    internal readonly BaseContainer? PouchStorage=pouchStorage,Belt=belt;
    internal readonly FishingPersonalAdmissionPermit? BaitPermit=baitPermit;
    internal readonly Dictionary<EntityUid,StationPreparedBaitEvidence> Portions=portions;
    internal readonly Dictionary<EntityUid,PrivateStationFloatOriginalLockComponent> Locks=[];
    internal readonly HashSet<EntityUid> Spent=[];
    internal readonly HashSet<EntityUid> Landed=[];
    internal EntityUid Avatar,Carrier;
    internal AvatarConnectionComponent? Connection;
    internal LoneStarLoanerRuntimeComponent? CarrierIssue;
    internal PrivateStationFloatCarrierComponent? CarrierMarker;
    internal StationFloatProjectionBinding? Active;
    internal ulong Revision;
    internal bool Uncertain;
}
internal readonly record struct StationFloatProjectionObservation(StationFloatProjectionScope Scope,Guid Generation,ulong Revision,
    EntityUid Carrier,EntityUid Avatar,FishingFloatRigSnapshot Gear,EntityUid? Portion,StationPreparedBaitEvidence? Evidence);
internal sealed class StationFloatProjectionBinding(StationFloatProjectionObservation observation,EntityUid lure,uint nonce)
{
    internal readonly StationFloatProjectionObservation Observation=observation;
    internal readonly EntityUid Lure=lure;
    internal readonly uint Nonce=nonce;
    internal bool PendingDebit,Confirmed,Landing;
    internal EntityUid? Landed;
}
internal readonly record struct StationFloatProjectionReadback(Guid Generation,EntityUid Rod,EntityUid[] Parts,
    EntityUid? Pouch,EntityUid[] Unspent,EntityUid[] Spent,EntityUid[] Landed,EntityUid Avatar,EntityUid Carrier,bool Active,bool Uncertain);

public sealed partial class PrivateStationFloatProjectionSystem : EntitySystem
{
    [Dependency] private ServerStationSystem _stations=default!;
    [Dependency] private InventorySystem _inventory=default!;
    [Dependency] private SharedContainerSystem _containers=default!;
    [Dependency] private SharedHandsSystem _hands=default!;
    [Dependency] private SharedMindSystem _minds=default!;
    [Dependency] private ISharedPlayerManager _players=default!;
    [Dependency] private MobStateSystem _mobs=default!;
    [Dependency] private PowerReceiverSystem _power=default!;
    [Dependency] private FishingPersonalPermitSystem _permits=default!;
    [Dependency] private FishingRigSystem _rigs=default!;
    [Dependency] private FishingBaitPreparationSystem _prepared=default!;
    [Dependency] private LoneStarLoanerAuthoritySystem _loaners=default!;
    [Dependency] private SharedInteractionSystem _interaction=default!;
    private readonly Dictionary<EntityUid,StationFloatProjectionScope> _scopes=[];
    private static readonly string[] PartSlotIds=["fishing-body","fishing-reel","fishing-line","fishing-terminal","fishing-float"];

    public override void Initialize()
    {
        SubscribeLocalEvent<PrivateStationFloatOriginalLockComponent,ContainerGettingRemovedAttemptEvent>(OnRemove);
        SubscribeLocalEvent<PrivateStationFloatOriginalLockComponent,ContainerGettingInsertedAttemptEvent>(OnInsert);
        SubscribeLocalEvent<PrivateStationFloatOriginalLockComponent,ContainerIsRemovingAttemptEvent>(OnNestedRemove);
        SubscribeLocalEvent<PrivateStationFloatOriginalLockComponent,ContainerIsInsertingAttemptEvent>(OnNestedInsert);
        SubscribeLocalEvent<PrivateStationFloatOriginalLockComponent,BeforeGettingEquippedHandEvent>(OnPickup);
        SubscribeLocalEvent<PrivateStationFloatEscrowComponent,StorageAfterCloseEvent>(OnEscrowClosed);
        SubscribeLocalEvent<PrivateStationFloatEscrowComponent,StorageOpenAttemptEvent>(OnEscrowOpen);
        SubscribeLocalEvent<PrivateStationFloatEscrowComponent,StorageBeforeOpenEvent>(OnBeforeEscrowOpen);
        SubscribeLocalEvent<PrivateStationFloatEscrowComponent,UnanchorAttemptEvent>(OnEscrowUnanchor);
        SubscribeLocalEvent<PrivateStationFloatEscrowComponent,ContainerIsRemovingAttemptEvent>(OnEscrowRemove);
        SubscribeLocalEvent<PrivateStationFloatEscrowComponent,ContainerIsInsertingAttemptEvent>(OnEscrowInsert);
        SubscribeLocalEvent<PrivateStationFloatEscrowComponent,DestructionEventArgs>(OnEscrowDestruction,before:[typeof(Content.Server.Storage.EntitySystems.EntityStorageSystem)]);
        SubscribeLocalEvent<PrivateStationFloatEscrowComponent,EntityTerminatingEvent>(OnEscrowTerminating);
        InitializePublicTexasProjection();
    }
    // A component startup/cleanup failure cannot leave an inert marker that locks
    // a real station item forever: only the registered exact live scope guards it.
    private bool LockLive(Entity<PrivateStationFloatOriginalLockComponent> ent)=>ent.Comp.Scope is {} s&&Own(s)&&
        s.Locks.TryGetValue(ent.Owner,out var marker)&&ReferenceEquals(marker,ent.Comp);
    private void OnRemove(Entity<PrivateStationFloatOriginalLockComponent> ent,ref ContainerGettingRemovedAttemptEvent args){if(LockLive(ent)&&!AllowsPublicRecoveryTransfer(ent.Comp.Scope!,ent.Owner,args.Container,false))args.Cancelled=true;}
    private void OnInsert(Entity<PrivateStationFloatOriginalLockComponent> ent,ref ContainerGettingInsertedAttemptEvent args){if(LockLive(ent)&&!AllowsPublicRecoveryTransfer(ent.Comp.Scope!,ent.Owner,args.Container,true))args.Cancelled=true;}
    private void OnNestedRemove(Entity<PrivateStationFloatOriginalLockComponent> ent,ref ContainerIsRemovingAttemptEvent args)
    {if(LockLive(ent)&&ProtectedSlot(args.Container.ID))args.Cancel();}
    private void OnNestedInsert(Entity<PrivateStationFloatOriginalLockComponent> ent,ref ContainerIsInsertingAttemptEvent args)
    {if(LockLive(ent)&&ProtectedSlot(args.Container.ID))args.Cancel();}
    private static bool ProtectedSlot(string id)=>PartSlotIds.Contains(id)||id=="fishing-accessory"||id==StorageComponent.ContainerId;
    private void OnPickup(Entity<PrivateStationFloatOriginalLockComponent> ent,ref BeforeGettingEquippedHandEvent args){if(LockLive(ent)&&!AllowsPublicRecoveryPickup(ent.Comp.Scope!,ent.Owner,args.User))args.Cancelled=true;}
    internal bool IsLockedOriginal(EntityUid rod)=>TryComp<PrivateStationFloatOriginalLockComponent>(rod,out var marker)&&LockLive((rod,marker));
    internal bool HasCarrierEvidence(EntityUid rod)=>HasComp<PrivateStationFloatCarrierComponent>(rod);
    internal bool IsPrivateRun(QuantumServerComponent server)=>server.DomainMapUid is {} map&&HasComp<PrivateStationFloatProjectionRunComponent>(map);
    internal bool InPrivateProjectionMap(EntityUid entity)=>TryComp(entity,out TransformComponent? xform)&&xform.MapUid is {} map&&HasComp<PrivateStationFloatProjectionRunComponent>(map);
    private bool EscrowGuard(Entity<PrivateStationFloatEscrowComponent> ent)=>ent.Comp.Scope is {} s&&Own(s)&&s.Deposited&&
        s.Escrow==ent.Owner&&ReferenceEquals(s.EscrowMarker,ent.Comp);
    private void OnEscrowOpen(Entity<PrivateStationFloatEscrowComponent> ent,ref StorageOpenAttemptEvent args){if(EscrowGuard(ent))args.Cancelled=true;}
    private void OnBeforeEscrowOpen(Entity<PrivateStationFloatEscrowComponent> ent,ref StorageBeforeOpenEvent args){if(EscrowGuard(ent))args.SkipEmptyContents=true;}
    private void OnEscrowUnanchor(Entity<PrivateStationFloatEscrowComponent> ent,ref UnanchorAttemptEvent args){if(EscrowGuard(ent))args.Cancel();}
    private void OnEscrowRemove(Entity<PrivateStationFloatEscrowComponent> ent,ref ContainerIsRemovingAttemptEvent args){if(EscrowGuard(ent)&&args.Container.ID==SharedEntityStorageSystem.ContainerName&&!AllowsPublicRecoveryTransfer(ent.Comp.Scope!,args.EntityUid,args.Container,false))args.Cancel();}
    private void OnEscrowInsert(Entity<PrivateStationFloatEscrowComponent> ent,ref ContainerIsInsertingAttemptEvent args){if(EscrowGuard(ent)&&args.Container.ID==SharedEntityStorageSystem.ContainerName)args.Cancel();}
    // Ordinary station locker destruction is NOT a bitrun custody guarantee. Release
    // projection guards and leave the native destruction/spill behavior unchanged.
    private void OnEscrowDestruction(Entity<PrivateStationFloatEscrowComponent> ent,ref DestructionEventArgs args){if(ent.Comp.Scope is {} s)Clear(s);}
    private void OnEscrowTerminating(Entity<PrivateStationFloatEscrowComponent> ent,ref EntityTerminatingEvent args){if(ent.Comp.Scope is {} s)Clear(s);}
    private bool Live(EntityUid uid)=>!TerminatingOrDeleted(uid)&&!EntityManager.IsQueuedForDeletion(uid);
    private bool At(EntityUid uid,EntityUid map,EntityUid grid)=>Live(uid)&&Transform(uid).MapUid==map&&Transform(uid).GridUid==grid;
    private bool Native(BaseContainer container)=>Live(container.Owner)&&_containers.TryGetContainer(container.Owner,container.ID,out var current)&&ReferenceEquals(current,container);
    private bool In(EntityUid item,BaseContainer container)=>Live(item)&&Native(container)&&container.Contains(item)&&Transform(item).ParentUid==container.Owner&&
        _containers.TryGetContainingContainer(item,out var current)&&ReferenceEquals(current,container);
    private bool StationItem(EntityUid uid,EntityUid map,EntityUid grid)=>At(uid,map,grid)&&HasComp<ItemComponent>(uid)&&
        !HasComp<BitrunningDomainRuntimeComponent>(uid)&&!HasComp<LoneStarLoanerRuntimeComponent>(uid)&&!HasComp<LoneStarFittedGearRuntimeComponent>(uid)&&
        !HasComp<LoneStarIssuedBaitRuntimeComponent>(uid)&&!HasComp<MudwaterLoanerRuntimeComponent>(uid)&&!HasComp<MudwaterIssuedBaitRuntimeComponent>(uid)&&
        !HasComp<PrivateEmeraldE3StockComponent>(uid);
    private bool Own(StationFloatProjectionScope s)=>(s.Public?_publicScopes.TryGetValue(s.Pod,out var actual):_scopes.TryGetValue(s.Server,out actual))&&ReferenceEquals(actual,s);
    private bool Registered(StationFloatProjectionScope s,EntityUid actor)=>s.Session.Status==SessionStatus.InGame&&s.Session.AttachedEntity==actor&&
        _players.TryGetSessionById(s.Session.UserId,out var session)&&ReferenceEquals(session,s.Session)&&TryComp<ActorComponent>(actor,out var attached)&&ReferenceEquals(attached.PlayerSession,s.Session)&&
        _minds.TryGetMind(s.Session.UserId,out var mind,out var mindComp)&&mind==s.Mind&&ReferenceEquals(mindComp,s.MindIdentity)&&
        mindComp.OwnedEntity==actor&&mindComp.CurrentEntity==actor&&!mindComp.IsVisitingEntity;
    private bool Locks(StationFloatProjectionScope s,EntityUid uid)=>s.Locks.TryGetValue(uid,out var marker)&&
        TryComp<PrivateStationFloatOriginalLockComponent>(uid,out var now)&&ReferenceEquals(now,marker)&&ReferenceEquals(now.Scope,s);
    private bool DomainLive(StationFloatProjectionScope s)=>Own(s)&&Live(s.Server)&&Live(s.Pod)&&Live(s.Body)&&
        TryComp<QuantumServerComponent>(s.Server,out var server)&&ReferenceEquals(server,s.Run)&&server.State==BitrunningServerState.Running&&
        server.CurrentDomain==LoneStarLoanerRuntimeComponent.Domain&&!server.WasRandomizedRun&&server.DomainStartTime==s.DomainStarted&&
        server.DomainMapUid==s.DomainMap&&server.DomainGridUid==s.DomainGrid&&
        TryComp<MapComponent>(s.DomainMap,out var map)&&ReferenceEquals(map,s.MapIdentity)&&Live(s.DomainMap)&&
        TryComp<MapGridComponent>(s.DomainGrid,out var grid)&&ReferenceEquals(grid,s.GridIdentity)&&Live(s.DomainGrid)&&
        HasComp<BitrunningDomainRuntimeComponent>(s.DomainMap)&&(s.Public?PublicDomainLive(s):HasComp<PrivateStationFloatProjectionRunComponent>(s.DomainMap))&&Transform(s.DomainGrid).MapUid==s.DomainMap&&
        TryComp<NetpodComponent>(s.Pod,out var pod)&&ReferenceEquals(pod,s.PodIdentity)&&pod.LinkedServer==s.Server&&Native(s.BodySlot);
    private bool NativeRun(StationFloatProjectionScope s)=>DomainLive(s)&&s.PodIdentity.Occupant==s.Body&&s.BodySlot.ContainedEntities.Count==1&&In(s.Body,s.BodySlot);
    private bool NativeAvatar(StationFloatProjectionScope s)=>NativeRun(s)&&s.Avatar.IsValid()&&At(s.Avatar,s.DomainMap,s.DomainGrid)&&
        s.Run.ActiveConnections.Contains(s.Avatar)&&TryComp<AvatarConnectionComponent>(s.Avatar,out var connection)&&ReferenceEquals(connection,s.Connection)&&
        !connection.Disconnecting&&connection.Server==s.Server&&connection.OriginalBody==s.Body&&connection.Netpod==s.Pod&&connection.RunnerMind==s.Mind&&
        s.PodIdentity.Avatar==s.Avatar&&s.PodIdentity.DeployedAvatar;
    private bool Station(StationFloatProjectionScope s)=>Live(s.Station)&&Live(s.StationMap)&&Live(s.StationGrid)&&
        (s.Public||MetaData(s.Station).EntityPrototype?.ID=="TestStation")&&TryComp<StationDataComponent>(s.Station,out var stationary)&&ReferenceEquals(stationary,s.StationIdentity)&&
        stationary.OwnedGrids.Contains(s.StationGrid)&&_stations.GetOwningStation(s.StationGrid)==s.Station&&Transform(s.StationGrid).MapUid==s.StationMap&&
        At(s.Server,s.StationMap,s.StationGrid)&&At(s.Pod,s.StationMap,s.StationGrid)&&At(s.Body,s.StationMap,s.StationGrid);
    private bool EscrowLocation(StationFloatProjectionScope s)=>At(s.Escrow,s.StationMap,s.StationGrid)&&
        Transform(s.Escrow).Anchored&&Transform(s.Escrow).ParentUid==s.StationGrid&&MetaData(s.Escrow).EntityPrototype?.ID==(s.Public?PublicEscrowPrototype:"ClosetTool")&&
        TryComp<EntityStorageComponent>(s.Escrow,out var actual)&&ReferenceEquals(actual,s.EscrowIdentity)&&ReferenceEquals(actual.Contents,s.EscrowStorage)&&Native(s.EscrowStorage);
    private bool EscrowContents(StationFloatProjectionScope s)=>EscrowLocation(s)&&!s.EscrowIdentity.Open&&
        s.EscrowStorage.ContainedEntities.ToHashSet().SetEquals(s.Pouch is {} bag?new[]{s.Rod,bag}:new[]{s.Rod});
    private bool OriginalRig(StationFloatProjectionScope s,bool requireLocks)=>Station(s)&&StationItem(s.Rod,s.StationMap,s.StationGrid)&&
        MetaData(s.Rod).EntityPrototype?.ID=="ArcaneFishingRig"&&TryComp<FishingRigComponent>(s.Rod,out var rig)&&ReferenceEquals(rig,s.RigIdentity)&&
        TryComp<FishingRodComponent>(s.Rod,out var rod)&&ReferenceEquals(rod,s.RodIdentity)&&rod.ExternalCycle&&rod.FishingLure==null&&
        !HasComp<ActiveFishingRodComponent>(s.Rod)&&!HasComp<FishingBaitSlotComponent>(s.Rod)&&
        _rigs.MatchesFloatRig(s.Rod,s.Gear)&&
        (s.Deposited?EscrowContents(s)&&In(s.Rod,s.EscrowStorage):In(s.Rod,s.SourceHand)&&s.SourceHand.ContainedEntities.Count==1&&_hands.IsHolding(s.Body,s.Rod))&&
        (!requireLocks||Locks(s,s.Rod))&&s.Parts.All(pair=>StationItem(pair.Key,s.StationMap,s.StationGrid)&&In(pair.Key,pair.Value)&&pair.Value.Owner==s.Rod&&
            pair.Value.ContainedEntities.Count==1&&(!requireLocks||Locks(s,pair.Key)));
    private bool OriginalPortions(StationFloatProjectionScope s,bool requireLocks,EntityUid? pendingDeleted=null)
    {
        if(s.Pouch==null)return s.BaitPermit==null&&s.Parts.Count==5&&s.Portions.Count==0&&s.Spent.Count==0&&pendingDeleted==null;
        if(s.BaitPermit==null||s.Belt==null||s.PouchStorage==null||!StationItem(s.Pouch.Value,s.StationMap,s.StationGrid)||
           !HasComp<FishingStationBaitPouchComponent>(s.Pouch.Value)||
           !(s.Deposited?EscrowContents(s)&&In(s.Pouch.Value,s.EscrowStorage):In(s.Pouch.Value,s.Belt)&&s.Belt.Owner==s.Body)||
           !Native(s.PouchStorage)||s.PouchStorage.Owner!=s.Pouch.Value||requireLocks&&!Locks(s,s.Pouch.Value))return false;
        var expected=s.Portions.Keys.Where(uid=>!s.Spent.Contains(uid)&&uid!=pendingDeleted).ToHashSet();
        if(!s.PouchStorage.ContainedEntities.ToHashSet().SetEquals(expected))return false;
        foreach(var (uid,receipt) in s.Portions)
        {
            if(s.Spent.Contains(uid)||uid==pendingDeleted){if(!Deleted(uid))return false;continue;}
            if(!StationItem(uid,s.StationMap,s.StationGrid)||!In(uid,s.PouchStorage)||requireLocks&&!Locks(s,uid)||
               !_prepared.TryGetPreparedEvidence(uid,out var current)||current!=receipt)return false;
        }
        return true;
    }
    private bool Current(StationFloatProjectionScope s,EntityUid? pendingDeleted=null)=>s.Deposited&&!s.RecoveryReady&&!s.Uncertain&&NativeAvatar(s)&&Registered(s,s.Avatar)&&_mobs.IsAlive(s.Avatar)&&_mobs.IsAlive(s.Body)&&
        _power.IsPowered(s.Server)&&_power.IsPowered(s.Pod)&&OriginalRig(s,true)&&OriginalPortions(s,true,pendingDeleted)&&
        _permits.MatchesCarriedAdmissionPermit(s.RodPermit,FishingPersonalPermitKind.Rod,s.Body,s.Avatar,s.Session)&&
        (s.BaitPermit==null||_permits.MatchesCarriedAdmissionPermit(s.BaitPermit,FishingPersonalPermitKind.Bait,s.Body,s.Avatar,s.Session))&&
        s.Carrier.IsValid()&&At(s.Carrier,s.DomainMap,s.DomainGrid)&&MetaData(s.Carrier).EntityPrototype?.ID==LoneStarLoanerRuntimeComponent.Prototype&&
        TryComp<LoneStarLoanerRuntimeComponent>(s.Carrier,out var issue)&&ReferenceEquals(issue,s.CarrierIssue)&&_loaners.CanUse(s.Avatar,s.Carrier)&&
        TryComp<PrivateStationFloatCarrierComponent>(s.Carrier,out var marker)&&ReferenceEquals(marker,s.CarrierMarker)&&ReferenceEquals(marker.Scope,s)&&
        _hands.TryGetActiveItem(s.Avatar,out var active)&&active==s.Carrier;

    // Explicit private native intake observation. The actual original body still holds the
    // chosen gear, pod empty, exact physical anchored station escrow open and empty.
    // Only the original player's subsequent native drop/close may commit a deposit.
    internal bool TryObservePrivateDeposit(EntityUid server,EntityUid pod,EntityUid body,EntityUid rod,EntityUid escrow,bool carryBait)
    {
        if(_scopes.ContainsKey(server)||!Live(server)||!Live(pod)||!Live(body)||!Live(rod)||MetaData(server).EntityPrototype?.ID!="QuantumServer"||MetaData(pod).EntityPrototype?.ID!="Netpod"||
           !TryComp<QuantumServerComponent>(server,out var run)||run.State!=BitrunningServerState.Running||run.CurrentDomain!=LoneStarLoanerRuntimeComponent.Domain||run.WasRandomizedRun||
           run.DomainMapUid is not {} domain||run.DomainGridUid is not {} dg||!TryComp<MapComponent>(domain,out var mapIdentity)||!TryComp<MapGridComponent>(dg,out var gridIdentity)||
           !TryComp<NetpodComponent>(pod,out var podComp)||podComp.LinkedServer!=server||podComp.Occupant!=null||podComp.Avatar!=null||podComp.DeployedAvatar||
           !_containers.TryGetContainer(pod,"netpod-body",out var bodySlot)||bodySlot is not ContainerSlot||bodySlot.ContainedEntities.Count!=0||
           !TryComp<ActorComponent>(body,out var actor)||actor.PlayerSession.AttachedEntity!=body||!_minds.TryGetMind(body,out var mind,out var mindComp)||
           Transform(body).MapUid is not {} map||Transform(body).GridUid is not {} grid||_stations.GetOwningStation(grid) is not {} station||
           !TryComp<StationDataComponent>(station,out var stationComp)||MetaData(station).EntityPrototype?.ID!="TestStation"||
           !At(escrow,map,grid)||MetaData(escrow).EntityPrototype?.ID!="ClosetTool"||!Transform(escrow).Anchored||Transform(escrow).ParentUid!=grid||
           !_interaction.InRangeUnobstructed(body,escrow)||!TryComp<EntityStorageComponent>(escrow,out var escrowIdentity)||!escrowIdentity.Open||
           !_containers.TryGetContainer(escrow,SharedEntityStorageSystem.ContainerName,out var escrowStorage)||!ReferenceEquals(escrowIdentity.Contents,escrowStorage)||escrowStorage.ContainedEntities.Count!=0||
           HasComp<PrivateStationFloatEscrowComponent>(escrow)||HasComp<PrivateStationFloatProjectionRunComponent>(domain)||
           !_permits.TryCaptureAdmissionPermit(body,FishingPersonalPermitKind.Rod,out var rodPermit)||
           !_hands.IsHolding(body,rod,out var hand)||hand==null||!_containers.TryGetContainer(body,hand,out var source)||source is not ContainerSlot||!In(rod,source)||
           !TryComp<FishingRigComponent>(rod,out var rig)||!TryComp<FishingRodComponent>(rod,out var fishing)||!_rigs.TryCaptureFloatRig(rod,out var gear))return false;
        Dictionary<EntityUid,BaseContainer> parts=[];EntityUid[] originals=[gear.Body,gear.Reel,gear.Line,gear.Terminal,gear.Float];
        if(originals.Distinct().Count()!=5)return false;
        for(var i=0;i<5;i++)
        {if(!_containers.TryGetContainer(rod,PartSlotIds[i],out var slot)||slot is not ContainerSlot||!In(originals[i],slot))return false;parts.Add(originals[i],slot);}
        EntityUid? pouch=null;BaseContainer? storage=null,belt=null;FishingPersonalAdmissionPermit? baitPermit=null;
        Dictionary<EntityUid,StationPreparedBaitEvidence> portions=[];
        if(carryBait)
        {
            if(!_permits.TryCaptureAdmissionPermit(body,FishingPersonalPermitKind.Bait,out baitPermit)||
               !_inventory.TryGetSlotEntity(body,"belt",out var item)||!HasComp<FishingStationBaitPouchComponent>(item.Value)||
               !_containers.TryGetContainer(body,"belt",out belt)||!In(item.Value,belt)||
               !TryComp<StorageComponent>(item.Value,out var pouchComp)||!_containers.TryGetContainer(item.Value,StorageComponent.ContainerId,out storage)||!ReferenceEquals(pouchComp.Container,storage)||
               storage.ContainedEntities.Count is <1 or >2)return false;
            pouch=item.Value;var ids=new HashSet<Guid>();
            foreach(var uid in storage.ContainedEntities)
            {
                if(!_prepared.TryGetPreparedEvidence(uid,out var receipt)||receipt.Preparer!=actor.PlayerSession.UserId||receipt.Mind!=mind||
                   receipt.Station!=station||receipt.Map!=map||receipt.Grid!=grid||!ids.Add(receipt.Receipt)||!portions.TryAdd(uid,receipt))return false;
            }
        }
        var s=new StationFloatProjectionScope(server,run,pod,podComp,bodySlot,body,station,stationComp,map,grid,domain,dg,mapIdentity,gridIdentity,actor.PlayerSession,mind,mindComp,
            rodPermit,rod,rig,fishing,source,gear,parts,escrow,escrowIdentity,escrowStorage,pouch,storage,belt,baitPermit,portions);
        if(!OriginalRig(s,false)||!OriginalPortions(s,false)||!Registered(s,body)||!_power.IsPowered(server)||!_power.IsPowered(pod)||!EscrowLocation(s))return false;
        var idsToLock=originals.Append(rod).Concat(portions.Keys).Concat(pouch is {} p?new[]{p}:Array.Empty<EntityUid>()).ToArray();
        if(idsToLock.Distinct().Count()!=idsToLock.Length||idsToLock.Any(uid=>HasComp<PrivateStationFloatOriginalLockComponent>(uid)))return false;
        // Observe native intake only. Private run marker denies generic payout even after
        // station-source failure/retirement until the exact disposable map is removed.
        _scopes.Add(server,s);bool success=false;
        try
        {
            AddComp<PrivateStationFloatProjectionRunComponent>(domain);
            var marker=AddComp<PrivateStationFloatEscrowComponent>(escrow);marker.Scope=s;s.EscrowMarker=marker;
            success=DomainLive(s)&&EscrowLocation(s)&&s.EscrowIdentity.Open&&s.EscrowStorage.ContainedEntities.Count==0&&OriginalRig(s,false)&&OriginalPortions(s,false)&&Registered(s,body)&&
                _permits.MatchesCarriedAdmissionPermit(rodPermit,FishingPersonalPermitKind.Rod,body,body,s.Session)&&
                (baitPermit==null||_permits.MatchesCarriedAdmissionPermit(baitPermit,FishingPersonalPermitKind.Bait,body,body,s.Session));
            return success;
        }
        finally{if(!success)Clear(s);}
    }

    private void OnEscrowClosed(Entity<PrivateStationFloatEscrowComponent> ent,ref StorageAfterCloseEvent args)
    {
        if(ent.Comp.Scope is not {} s||!Own(s)||s.Deposited||s.Escrow!=ent.Owner||!ReferenceEquals(s.EscrowMarker,ent.Comp))return;
        if(s.Public){OnPublicEscrowClosed(s,args.User);return;}
        bool success=false;s.Deposited=true;
        try
        {
            // Exactly the observed paid body closes this separate native station locker
            // after physically dropping the original rig and pouch. No automatic transfer.
            if(args.User!=s.Body||!DomainLive(s)||s.PodIdentity.Occupant!=null||!Registered(s,s.Body)||!EscrowContents(s)||!OriginalRig(s,false)||!OriginalPortions(s,false)||
               !_permits.MatchesCarriedAdmissionPermit(s.RodPermit,FishingPersonalPermitKind.Rod,s.Body,s.Body,s.Session)||
               s.BaitPermit is {} bait&&!_permits.MatchesCarriedAdmissionPermit(bait,FishingPersonalPermitKind.Bait,s.Body,s.Body,s.Session))return;
            var ids=s.Parts.Keys.Append(s.Rod).Concat(s.Portions.Keys).Concat(s.Pouch is {} p?new[]{p}:Array.Empty<EntityUid>()).ToArray();
            foreach(var uid in ids)
            {
                if(!Live(uid)||HasComp<PrivateStationFloatOriginalLockComponent>(uid))return;
                var marker=AddComp<PrivateStationFloatOriginalLockComponent>(uid);marker.Scope=s;s.Locks.Add(uid,marker);
            }
            success=DomainLive(s)&&Registered(s,s.Body)&&EscrowContents(s)&&OriginalRig(s,true)&&OriginalPortions(s,true)&&
                _permits.MatchesCarriedAdmissionPermit(s.RodPermit,FishingPersonalPermitKind.Rod,s.Body,s.Body,s.Session)&&
                (s.BaitPermit==null||_permits.MatchesCarriedAdmissionPermit(s.BaitPermit,FishingPersonalPermitKind.Bait,s.Body,s.Body,s.Session));
        }
        finally{if(!success)Clear(s);}
    }

    // ONE existing original native Texas basic loaner, actually picked up by native avatar.
    // Does not spawn/move a gear copy, consume the wardrobe or edit loaner prototype/stats.
    internal bool TryBindPrivate(EntityUid server,EntityUid avatar,EntityUid carrier)
    {
        if(!_scopes.TryGetValue(server,out var s)||!s.Deposited||s.Avatar.IsValid()||s.Carrier.IsValid()||!NativeRun(s)||
           !TryComp<AvatarConnectionComponent>(avatar,out var connection)||s.PodIdentity.Avatar!=avatar||!s.PodIdentity.DeployedAvatar||
           connection.OriginalBody!=s.Body||connection.RunnerMind!=s.Mind||connection.Netpod!=s.Pod||connection.Server!=server||
           !Registered(s,avatar)||!OriginalRig(s,true)||!OriginalPortions(s,true)||!At(carrier,s.DomainMap,s.DomainGrid)||
           MetaData(carrier).EntityPrototype?.ID!=LoneStarLoanerRuntimeComponent.Prototype||!TryComp<LoneStarLoanerRuntimeComponent>(carrier,out var issue)||
           !_loaners.CanUse(avatar,carrier)||!_hands.TryGetActiveItem(avatar,out var held)||held!=carrier||HasComp<PrivateStationFloatCarrierComponent>(carrier))return false;
        s.Avatar=avatar;s.Connection=connection;s.Carrier=carrier;s.CarrierIssue=issue;bool success=false;
        try
        {
            var marker=AddComp<PrivateStationFloatCarrierComponent>(carrier);marker.Scope=s;s.CarrierMarker=marker;
            success=Current(s);return success;
        }
        finally
        {
            // No physics changes, so retiring a failed private label never loses gear.
            if(!success)Clear(s);
        }
    }
    internal bool TryRead(EntityUid server,out StationFloatProjectionReadback read)
    {
        read=default;if(!_scopes.TryGetValue(server,out var s))return false;
        read=new(s.Generation,s.Rod,s.Parts.Keys.ToArray(),s.Pouch,s.Portions.Keys.Where(x=>!s.Spent.Contains(x)).ToArray(),s.Spent.ToArray(),s.Landed.ToArray(),s.Avatar,s.Carrier,s.Active!=null,s.Uncertain);return true;
    }
    internal bool TryCapture(EntityUid actor,EntityUid carrier,out StationFloatProjectionObservation observation)
    {
        observation=default;if(!TryComp<PrivateStationFloatCarrierComponent>(carrier,out var marker)||marker.Scope is not {} s||s.Avatar!=actor||s.Carrier!=carrier||s.Active!=null||!Current(s))return false;
        EntityUid? portion=null;StationPreparedBaitEvidence? evidence=null;
        if(s.BaitPermit!=null)
        {
            if(s.Revision==ulong.MaxValue)return false;
            var next=s.Portions.Keys.Where(uid=>!s.Spent.Contains(uid)).OrderBy(uid=>uid.Id).FirstOrDefault();
            if(!next.IsValid()||!s.Portions.TryGetValue(next,out var receipt))return false;portion=next;evidence=receipt;
        }
        observation=new(s,s.Generation,s.Revision,carrier,actor,s.Gear,portion,evidence);return true;
    }
    private bool ObservationLive(in StationFloatProjectionObservation p,StationFloatProjectionBinding? active,EntityUid? missing=null)
    {
        var s=p.Scope;return p.Generation==s.Generation&&p.Avatar==s.Avatar&&p.Carrier==s.Carrier&&p.Gear==s.Gear&&
            s.Revision==p.Revision+(active?.Confirmed==true?1UL:0UL)&&Current(s,missing)&&
            (p.Portion is {} uid?p.Evidence is {} receipt&&s.Portions.TryGetValue(uid,out var actual)&&actual==receipt&&s.Spent.Contains(uid)==(active?.Confirmed==true):s.BaitPermit==null&&p.Evidence==null);
    }
    private bool NativeLure(in StationFloatProjectionObservation p,EntityUid lure)=>Live(lure)&&TryComp<FishingRodComponent>(p.Carrier,out var rod)&&rod.FishingLure==lure&&
        TryComp<FishingLureComponent>(lure,out var comp)&&comp.ExternalCycle&&comp.Fisher==p.Avatar&&comp.FishingRod==p.Carrier&&comp.AttachedEntity==null;
    internal bool BindCast(in StationFloatProjectionObservation p,EntityUid lure,uint nonce)
    {
        if(nonce==0||p.Scope.Active!=null||!ObservationLive(p,null)||!NativeLure(p,lure))return false;
        p.Scope.Active=new(p,lure,nonce);return true;
    }
    private bool Binding(in StationFloatProjectionObservation p,EntityUid lure,uint nonce,out StationFloatProjectionBinding active)
    {active=default!;if(p.Scope.Active is not {} a||a.Observation!=p||a.Lure!=lure||a.Nonce!=nonce)return false;active=a;return true;}
    internal bool CastLive(in StationFloatProjectionObservation p,EntityUid lure,uint nonce)
        => Binding(p,lure,nonce,out var a)&&!a.Landing&&NativeLure(p,lure)&&ObservationLive(p,a,a.PendingDebit&&p.Portion is {} uid&&Deleted(uid)?uid:null);
    internal bool BeginDebit(in StationFloatProjectionObservation p,EntityUid lure,uint nonce)
    {
        if(!CastLive(p,lure,nonce)||!Binding(p,lure,nonce,out var a)||a.PendingDebit||a.Confirmed||p.Portion==null||p.Scope.Revision==ulong.MaxValue)return false;
        a.PendingDebit=true;return true;
    }
    internal bool CommitDebit(in StationFloatProjectionObservation p,EntityUid lure,uint nonce)
    {
        if(!Binding(p,lure,nonce,out var a)||!a.PendingDebit||a.Confirmed||p.Portion is not {} uid||!Deleted(uid)||!CastLive(p,lure,nonce)||
           !p.Scope.Spent.Add(uid))return false;
        // Only the real native deletion with exact untouched remaining source is committed.
        a.PendingDebit=false;a.Confirmed=true;p.Scope.Revision++;return true;
    }
    internal void FinishDebitAttempt(in StationFloatProjectionObservation p,EntityUid lure,uint nonce)
    {if(Binding(p,lure,nonce,out var a)&&a.PendingDebit){a.PendingDebit=false;p.Scope.Uncertain=true;}}
    internal bool BeginLanding(in StationFloatProjectionObservation p,EntityUid lure,uint nonce)
    {
        if(!CastLive(p,lure,nonce)||!Binding(p,lure,nonce,out var a)||a.PendingDebit||(p.Portion!=null&&!a.Confirmed))return false;
        a.Landing=true;return true;
    }
    internal bool LandingLive(in StationFloatProjectionObservation p,EntityUid lure,uint nonce)=>Binding(p,lure,nonce,out var a)&&a.Landing&&
        !a.PendingDebit&&ObservationLive(p,a)&&TryComp<FishingRodComponent>(p.Carrier,out var rod)&&(rod.FishingLure==lure||rod.FishingLure==null);
    internal bool CommitLanding(in StationFloatProjectionObservation p,EntityUid lure,uint nonce,EntityUid result,EntProtoId prototype,Func<bool> authorizeFinalGeometry)
    {
        if(p.Scope.Public||!authorizeFinalGeometry()||!LandingLive(p,lure,nonce)||!Binding(p,lure,nonce,out var a)||a.Landed!=null||!At(result,p.Scope.DomainMap,p.Scope.DomainGrid)||
           !HasComp<ItemComponent>(result)||MetaData(result).EntityPrototype?.ID!=prototype.Id||HasComp<PrivateStationFloatProjectionResultComponent>(result))return false;
        var marker=AddComp<PrivateStationFloatProjectionResultComponent>(result);
        if(!authorizeFinalGeometry()||!LandingLive(p,lure,nonce)||!At(result,p.Scope.DomainMap,p.Scope.DomainGrid)||!HasComp<ItemComponent>(result)||
           MetaData(result).EntityPrototype?.ID!=prototype.Id||!TryComp<PrivateStationFloatProjectionResultComponent>(result,out var exact)||
           !ReferenceEquals(marker,exact)||!p.Scope.Landed.Add(result))return false;
        a.Landed=result;return true;
    }
    internal void RetireCast(in StationFloatProjectionObservation p,EntityUid lure,uint nonce)
    {if(Binding(p,lure,nonce,out _)){FinishDebitAttempt(p,lure,nonce);p.Scope.Active=null;}}
    public override void Update(float frameTime)
    {
        UpdatePublicTexasProjection();
        foreach(var s in _scopes.Values.ToArray())
        {
            // Native pod/domain retirement is authoritative. Never reparent the station
            // originals to a dying avatar/map or force-insert anywhere. Normal/harmful
            // domain exit, pod destruction, power loss or deletion merely clears a lock
            // when the original native connection is truly gone. Detached live shell
            // retains its lock but cannot act without the original current session.
            if(!DomainLive(s)||!Live(s.Escrow)||
               s.Avatar.IsValid()&&!NativeAvatar(s)||!s.Avatar.IsValid()&&s.PodIdentity.Occupant is {} occupant&&occupant!=s.Body||
               !s.Avatar.IsValid()&&s.PodIdentity.Occupant==null&&!Registered(s,s.Body)){Clear(s);continue;}
            // An already-started unanchor or unexpected open/move can invalidate the
            // projection but must not silently unlock user's gear while the native
            // connection lives. Before deposit there is no lock to retain.
            if(!s.Deposited&&!EscrowLocation(s)){Clear(s);continue;}
            // Once closed and registered, all originals are station-grid siblings of
            // the body: actual source-body termination cannot recursively delete them.
            if(s.Deposited&&(!EscrowLocation(s)||!OriginalRig(s,true)||!OriginalPortions(s,true,s.Active is {PendingDebit:true,Observation.Portion: {} uid}&&Deleted(uid)?uid:null)))s.Uncertain=true;
        }
    }
    private void Clear(StationFloatProjectionScope s)
    {
        if(!Own(s))return;if(s.Public)_publicScopes.Remove(s.Pod);else _scopes.Remove(s.Server);s.Active=null;
        if(s.Carrier.IsValid()&&Live(s.Carrier)&&TryComp<PrivateStationFloatCarrierComponent>(s.Carrier,out var carrier)&&ReferenceEquals(carrier,s.CarrierMarker))RemComp<PrivateStationFloatCarrierComponent>(s.Carrier);
        if(Live(s.Escrow)&&TryComp<PrivateStationFloatEscrowComponent>(s.Escrow,out var escrow)&&ReferenceEquals(escrow,s.EscrowMarker))RemComp<PrivateStationFloatEscrowComponent>(s.Escrow);
        foreach(var (uid,expected) in s.Locks)
            if(Live(uid)&&TryComp<PrivateStationFloatOriginalLockComponent>(uid,out var current)&&ReferenceEquals(current,expected))RemComp<PrivateStationFloatOriginalLockComponent>(uid);
    }
}
