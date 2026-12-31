// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using System.Linq;
using Content.Arcane.Shared.Bitrunning;
using Content.Arcane.Shared.Bitrunning.Components;
using Content.Arcane.Shared.Fishing;
using Content.Goobstation.Shared.Fishing.Components;
using Content.Shared.ActionBlocker;
using Content.Shared.Examine;
using Content.Shared.Hands;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Item;
using Content.Shared.Popups;
using Content.Shared.Stacks;
using Content.Shared.Storage.Components;
using Content.Shared.Storage.EntitySystems;
using Content.Shared.Tag;
using Content.Shared.Verbs;
using Robust.Shared.Audio.Components;
using Robust.Shared.Containers;
using Robust.Shared.Enums;
using Robust.Shared.Player;
using Robust.Shared.Spawners;

namespace Content.Arcane.Server.Fishing;

// Authored only on the original Mudwater cabin crate. A new cold boot, not opening a crate,
// is the one issuer of these domain-bound portions. No station origin or permit is implied.
[RegisterComponent]
public sealed partial class MudwaterBaitIssuerComponent : Component
{
    internal bool Attempted,Bound;
    internal EntityUid Server,Map,Grid,Crate;
    internal Guid Generation;
    internal readonly HashSet<EntityUid> Originals=[];
}
[RegisterComponent,UnsavedComponent]
public sealed partial class MudwaterIssuedBaitRuntimeComponent : Component
{
    internal EntityUid Server,Map,Grid;
    internal MudwaterBaitIssuerComponent? Issuer;
    internal Guid Generation;
    internal ulong Revision;
    internal MudwaterBaitMove? Move;
}
[RegisterComponent,UnsavedComponent]
public sealed partial class MudwaterBaitSlotComponent : Component
{
    internal MudwaterLoanerRuntimeComponent? Origin;
    internal FishingRodComponent? RodIdentity;
    internal ContainerSlot? NativeSlot;
    internal ulong BaitGeneration,HolderRevision;
    internal int OfferPriority;
    internal MudwaterBaitOffer? Offer;
    internal MudwaterBaitMove? Move;
    internal bool Invalid;
}
internal readonly record struct MudwaterBaitSlotState(EntityUid Rig,MudwaterBaitSlotComponent OptIn,
    MudwaterLoanerRuntimeComponent Origin,FishingRodComponent RodIdentity,ContainerSlot BaitSlot,
    EntityUid? Bait,MudwaterIssuedBaitRuntimeComponent? BaitIdentity,ulong BaitGeneration,ulong BaitRevision);
internal readonly record struct MudwaterBaitOffer(EntityUid Actor,ICommonSession Session,
    MudwaterBaitSlotState Observed,EntityUid Portion,MudwaterIssuedBaitRuntimeComponent Identity,ulong PortionRevision,
    ContainerSlot RodHand,ContainerSlot Source,ContainerSlot Destination,ulong HolderRevision,bool Mounting);
internal sealed class MudwaterBaitMove(MudwaterBaitOffer offer,int priority)
{
    internal readonly MudwaterBaitOffer Offer=offer;
    internal readonly int Priority=priority;
    internal bool Removed,Inserted;
}

/// <summary>Integral-hook Mudwater original rods only. No modular/fitted Texas or ordinary station fishing policy changes.</summary>
public sealed partial class MudwaterLoanerBaitSystem : EntitySystem
{
    internal const int Portions=24; // Local finite shared pilot, 12+12. Not a source odds claim.
    internal const string BaitContainerId="fishing-bait";
    private static readonly ProtoId<TagPrototype> BaitTag="ArcaneFishingBaitPortion";
    [Dependency] private SharedContainerSystem _containers=default!;
    [Dependency] private SharedEntityStorageSystem _storage=default!;
    [Dependency] private SharedHandsSystem _hands=default!;
    [Dependency] private ActionBlockerSystem _actions=default!;
    [Dependency] private SharedPopupSystem _popup=default!;
    [Dependency] private TagSystem _tags=default!;
    [Dependency] private MetaDataSystem _meta=default!;
    private int _nextOffer;

    public override void Initialize()
    {
        SubscribeLocalEvent<MudwaterBaitIssuerComponent,ExaminedEvent>(OnCrateExamined);
        SubscribeLocalEvent<MudwaterBaitSlotComponent,ExaminedEvent>(OnRodExamined);
        SubscribeLocalEvent<MudwaterBaitSlotComponent,GetVerbsEvent<InteractionVerb>>(OnVerbs);
        SubscribeLocalEvent<MudwaterBaitSlotComponent,ContainerIsInsertingAttemptEvent>(OnSlotInsertAttempt);
        SubscribeLocalEvent<MudwaterBaitSlotComponent,ContainerIsRemovingAttemptEvent>(OnSlotRemoveAttempt);
        SubscribeLocalEvent<MudwaterBaitSlotComponent,EntInsertedIntoContainerMessage>(OnSlotInserted);
        SubscribeLocalEvent<MudwaterBaitSlotComponent,EntRemovedFromContainerMessage>(OnSlotRemoved);
        SubscribeLocalEvent<MudwaterBaitSlotComponent,EntGotInsertedIntoContainerMessage>(OnRodMovedIn);
        SubscribeLocalEvent<MudwaterBaitSlotComponent,EntGotRemovedFromContainerMessage>(OnRodMovedOut);
        SubscribeLocalEvent<MudwaterIssuedBaitRuntimeComponent,ContainerGettingInsertedAttemptEvent>(OnPortionInsertAttempt);
        SubscribeLocalEvent<MudwaterIssuedBaitRuntimeComponent,ContainerGettingRemovedAttemptEvent>(OnPortionRemoveAttempt);
        SubscribeLocalEvent<MudwaterIssuedBaitRuntimeComponent,BeforeGettingEquippedHandEvent>(OnPortionPickupAttempt);
        SubscribeLocalEvent<MudwaterIssuedBaitRuntimeComponent,EntGotInsertedIntoContainerMessage>(OnPortionInserted);
        SubscribeLocalEvent<MudwaterIssuedBaitRuntimeComponent,EntGotRemovedFromContainerMessage>(OnPortionRemoved);
        SubscribeLocalEvent<MudwaterIssuedBaitRuntimeComponent,MapUidChangedEvent>(OnMoved);
        SubscribeLocalEvent<MudwaterIssuedBaitRuntimeComponent,MetaFlagRemoveAttemptEvent>(OnFlagRemove);
    }
    private bool Live(EntityUid uid)=>!TerminatingOrDeleted(uid)&&!EntityManager.IsQueuedForDeletion(uid);
    private bool Here(EntityUid uid,EntityUid map,EntityUid grid)=>Live(uid)&&Transform(uid).MapUid==map&&Transform(uid).GridUid==grid;
    private bool NativeSlot(BaseContainer c)=>Live(c.Owner)&&_containers.TryGetContainer(c.Owner,c.ID,out var now)&&ReferenceEquals(now,c);
    private bool InSlot(EntityUid uid,BaseContainer c)=>Live(uid)&&NativeSlot(c)&&c.ContainedEntities.Count==1&&c.Contains(uid)&&Transform(uid).ParentUid==c.Owner&&_containers.TryGetContainingContainer(uid,out var now)&&ReferenceEquals(now,c);
    private bool Coldboot(EntityUid server,EntityUid map,EntityUid grid)=>Live(server)&&Live(map)&&Live(grid)&&Transform(grid).MapUid==map&&
        HasComp<BitrunningDomainRuntimeComponent>(map)&&TryComp<QuantumServerComponent>(server,out var s)&&s.State==BitrunningServerState.Ready&&s.CurrentDomain==null&&s.DomainMapUid==null;
    private bool Running(EntityUid server,EntityUid map,EntityUid grid)=>Live(server)&&Live(map)&&Live(grid)&&Transform(grid).MapUid==map&&
        HasComp<BitrunningDomainRuntimeComponent>(map)&&TryComp<QuantumServerComponent>(server,out var s)&&s.State==BitrunningServerState.Running&&
        s.CurrentDomain==MudwaterLoanerRuntimeComponent.Domain&&s.DomainMapUid==map&&s.DomainGridUid==grid;
    private bool CurrentAvatar(EntityUid actor,EntityUid server,EntityUid map,EntityUid grid)=>Running(server,map,grid)&&Here(actor,map,grid)&&
        TryComp<ActorComponent>(actor,out var owner)&&owner.PlayerSession.AttachedEntity==actor&&owner.PlayerSession.Status is (SessionStatus.Connected or SessionStatus.InGame)&&
        TryComp<AvatarConnectionComponent>(actor,out var connection)&&!connection.Disconnecting&&connection.Server==server&&
        TryComp<QuantumServerComponent>(server,out var run)&&run.ActiveConnections.Contains(actor);

    // Called only for each exact authored original after the existing native rod custody bind, before Running.
    internal bool TryBindOriginalSlot(EntityUid server,EntityUid map,EntityUid grid,EntityUid rod)
    {
        if(!Coldboot(server,map,grid)||!Here(rod,map,grid)||Transform(rod).ParentUid!=grid||MetaData(rod).EntityPrototype?.ID!=MudwaterLoanerRuntimeComponent.Prototype||
           HasComp<FishingRigComponent>(rod)||HasComp<FishingBaitSlotComponent>(rod)||HasComp<MudwaterBaitSlotComponent>(rod)||_containers.TryGetContainer(rod,BaitContainerId,out _)||
           !TryComp<MudwaterLoanerRuntimeComponent>(rod,out var original)||original.Server!=server||original.Map!=map||original.Grid!=grid||original.BaitSlotIdentity!=null||
           !TryComp<FishingRodComponent>(rod,out var fishing)||!fishing.ExternalCycle||fishing.FishingLure!=null||(MetaData(rod).Flags&MetaDataFlags.ExtraTransformEvents)==0)return false;
        var slot=_containers.EnsureContainer<ContainerSlot>(rod,BaitContainerId);
        var component=AddComp<MudwaterBaitSlotComponent>(rod);component.Origin=original;component.RodIdentity=fishing;component.NativeSlot=slot;original.BaitSlotIdentity=component;
        return TryReadSlotState(rod,out var state)&&state.Bait==null&&state.BaitGeneration==0;
    }
    internal bool TryIssueForRun(EntityUid server,EntityUid map,EntityUid grid)
    {
        if(!Coldboot(server,map,grid))return false;
        EntityUid? crate=null;MudwaterBaitIssuerComponent? issuer=null;
        var query=AllEntityQuery<MudwaterBaitIssuerComponent,TransformComponent>();
        while(query.MoveNext(out var uid,out var marker,out var tx))
        {
            if(tx.MapUid!=map)continue;
            if(crate!=null||tx.GridUid!=grid||tx.ParentUid!=grid||tx.Coordinates.Position!=new System.Numerics.Vector2(5.5f,25.5f)||MetaData(uid).EntityPrototype?.ID!="CrateWooden")return false;
            crate=uid;issuer=marker;
        }
        if(crate is not { } target||issuer==null||issuer.Attempted||!TryComp<EntityStorageComponent>(target,out var storage)||storage.Open||storage.Contents.ContainedEntities.Count!=0||storage.Capacity<Portions)return false;
        issuer.Attempted=true;issuer.Server=server;issuer.Map=map;issuer.Grid=grid;issuer.Crate=target;issuer.Generation=Guid.NewGuid();
        for(var i=0;i<Portions;i++)
        {
            if(!Here(target,map,grid)||storage.Open)return false;
            var uid=Spawn(i<Portions/2?"ArcaneFishingBaitBread":"ArcaneFishingBaitDough",Transform(target).Coordinates);
            var issue=EnsureComp<MudwaterIssuedBaitRuntimeComponent>(uid);issue.Server=server;issue.Map=map;issue.Grid=grid;issue.Issuer=issuer;issue.Generation=issuer.Generation;
            _meta.AddFlag(uid,MetaDataFlags.ExtraTransformEvents);
            if(!issuer.Originals.Add(uid)||!Here(uid,map,grid)||!_storage.CanInsert(uid,target,storage)||storage.Open||!_storage.Insert(uid,target,storage)||!InCrate(uid,target,storage,map,grid))return false;
        }
        issuer.Bound=Here(target,map,grid)&&!storage.Open&&storage.Contents.ContainedEntities.Count==Portions&&issuer.Originals.Count==Portions&&issuer.Originals.All(uid=>InCrate(uid,target,storage,map,grid));
        return issuer.Bound;
    }
    private bool InCrate(EntityUid uid,EntityUid crate,EntityStorageComponent c,EntityUid map,EntityUid grid)=>Here(uid,map,grid)&&Transform(uid).ParentUid==crate&&
        _containers.TryGetContainingContainer(uid,out var slot)&&ReferenceEquals(slot,c.Contents)&&TryComp<InsideEntityStorageComponent>(uid,out var inside)&&inside.Storage==crate;
    internal bool TryReadSlotState(EntityUid rod,out MudwaterBaitSlotState state)
    {
        state=default;
        if(!Live(rod)||MetaData(rod).EntityPrototype?.ID!=MudwaterLoanerRuntimeComponent.Prototype||HasComp<FishingRigComponent>(rod)||HasComp<FishingBaitSlotComponent>(rod)||
           !TryComp<MudwaterLoanerRuntimeComponent>(rod,out var origin)||!Here(rod,origin.Map,origin.Grid)||!Live(origin.Server)||(MetaData(rod).Flags&MetaDataFlags.ExtraTransformEvents)==0||
           !TryComp<MudwaterBaitSlotComponent>(rod,out var scope)||scope.Invalid||!ReferenceEquals(origin.BaitSlotIdentity,scope)||!ReferenceEquals(scope.Origin,origin)||
           !TryComp<FishingRodComponent>(rod,out var fishing)||!fishing.ExternalCycle||!ReferenceEquals(fishing,scope.RodIdentity)||
           !_containers.TryGetContainer(rod,BaitContainerId,out var native)||native is not ContainerSlot slot||!ReferenceEquals(slot,scope.NativeSlot))return false;
        MudwaterIssuedBaitRuntimeComponent? issue=null;var bait=slot.ContainedEntity;
        if(bait is { } uid&&(!InSlot(uid,slot)||!TryComp<MudwaterIssuedBaitRuntimeComponent>(uid,out issue)))return false;
        state=new(rod,scope,origin,fishing,slot,bait,issue,scope.BaitGeneration,issue?.Revision??0);return true;
    }
    internal bool MatchesOriginalSlot(EntityUid rod)=>TryReadSlotState(rod,out _);
    internal bool CanUse(EntityUid actor,EntityUid rod)=>TryReadSlotState(rod,out var s)&&CurrentAvatar(actor,s.Origin.Server,s.Origin.Map,s.Origin.Grid);
    internal bool TryCaptureUsable(EntityUid rod,out MudwaterBaitSlotState state)
    {if(TryReadSlotState(rod,out state)&&state.Bait is { } bait&&state.BaitIdentity is {} issue&&state.BaitGeneration<ulong.MaxValue&&Approved(state,bait,issue))return true;state=default;return false;}
    internal bool MatchesUsable(in MudwaterBaitSlotState expected)=>TryCaptureUsable(expected.Rig,out var actual)&&actual==expected;
    private bool Approved(in MudwaterBaitSlotState state,EntityUid uid,MudwaterIssuedBaitRuntimeComponent issue)=>
        Here(uid,state.Origin.Map,state.Origin.Grid)&&TryComp<MudwaterIssuedBaitRuntimeComponent>(uid,out var actual)&&ReferenceEquals(actual,issue)&&
        issue.Server==state.Origin.Server&&issue.Map==state.Origin.Map&&issue.Grid==state.Origin.Grid&&
        issue.Issuer is { Bound:true } issuer&&issuer.Server==issue.Server&&issuer.Map==issue.Map&&issuer.Grid==issue.Grid&&issue.Generation==issuer.Generation&&issue.Generation!=Guid.Empty&&issuer.Originals.Contains(uid)&&
        Running(issue.Server,issue.Map,issue.Grid)&&(MetaData(uid).Flags&MetaDataFlags.ExtraTransformEvents)!=0&&issue.Revision<ulong.MaxValue&&
        MetaData(uid).EntityPrototype?.ID is ("ArcaneFishingBaitBread" or "ArcaneFishingBaitDough")&&HasComp<ItemComponent>(uid)&&!HasComp<StackComponent>(uid)&&!HasComp<ContainerManagerComponent>(uid)&&_tags.HasTag(uid,BaitTag)&&PhysicalChildren(uid);
    private bool PhysicalChildren(EntityUid uid)
    {
        // Same exact non-persistent native pickup/drop sound leaf treatment as the existing fitted pilot. No nested physical items.
        using var e=Transform(uid).ChildEnumerator;
        while(e.MoveNext(out var child))
        {
            if(!Live(child)||MetaData(child).EntityPrototype?.ID!="Audio"||!TryComp<AudioComponent>(child,out var audio)||audio.Params.Loop||
               !HasComp<TimedDespawnComponent>(child)||Transform(child).ParentUid!=uid||Transform(child).ChildCount!=0)return false;
            foreach(var comp in AllComps(child))if(comp is not (MetaDataComponent or TransformComponent or AudioComponent or TimedDespawnComponent))return false;
        }
        return true;
    }
    private bool Held(EntityUid actor,EntityUid uid,out ContainerSlot slot)
    {slot=default!;if(!_hands.IsHolding(actor,uid,out var hand)||hand==null||!_containers.TryGetContainer(actor,hand,out var c)||c is not ContainerSlot native||!InSlot(uid,native))return false;slot=native;return true;}
    private bool Editable(EntityUid actor,in MudwaterBaitSlotState observed)=>CanUse(actor,observed.Rig)&&Held(actor,observed.Rig,out _)&&
        observed.RodIdentity.FishingLure==null&&!HasComp<ActiveFishingRodComponent>(observed.Rig)&&TryReadSlotState(observed.Rig,out var now)&&now==observed;
    private bool CanEdit(EntityUid actor,in MudwaterBaitSlotState s)=>Editable(actor,s)&&_actions.CanComplexInteract(actor)&&_actions.CanInteract(actor,s.Rig)&&Editable(actor,s);
    private bool OfferCurrent(in MudwaterBaitOffer o)=>TryComp<ActorComponent>(o.Actor,out var actor)&&ReferenceEquals(actor.PlayerSession,o.Session)&&
        Editable(o.Actor,o.Observed)&&o.Observed.OptIn.HolderRevision==o.HolderRevision&&Held(o.Actor,o.Observed.Rig,out var hand)&&ReferenceEquals(hand,o.RodHand)&&
        Approved(o.Observed,o.Portion,o.Identity)&&o.Identity.Revision==o.PortionRevision&&NativeSlot(o.Source)&&NativeSlot(o.Destination)&&InSlot(o.Portion,o.Source)&&o.Destination.ContainedEntities.Count==0&&
        (o.Mounting?o.Observed.Bait==null&&ReferenceEquals(o.Destination,o.Observed.BaitSlot)&&Held(o.Actor,o.Portion,out var from)&&ReferenceEquals(from,o.Source)&&!ReferenceEquals(from,o.RodHand):
             o.Observed.Bait==o.Portion&&ReferenceEquals(o.Source,o.Observed.BaitSlot)&&o.Destination.Owner==o.Actor&&_hands.TryGetEmptyHand(o.Actor,out var free)&&free==o.Destination.ID);
    private bool PublishOffer(Entity<MudwaterBaitSlotComponent> rod,ref GetVerbsEvent<InteractionVerb> args,MudwaterBaitOffer offer)
    {
        if(!OfferCurrent(offer)||rod.Comp.Move!=null||offer.Identity.Move!=null)return false;
        if(rod.Comp.Offer!=offer)
        {
            if(_nextOffer==int.MaxValue){rod.Comp.Invalid=true;return false;}
            rod.Comp.Offer=offer;rod.Comp.OfferPriority=++_nextOffer;
        }
        var priority=rod.Comp.OfferPriority;var text=offer.Mounting?"fishing-loaner-bait-load":"fishing-loaner-bait-unload";
        args.Verbs.Add(new InteractionVerb{Text=Loc.GetString(text),IconEntity=GetNetEntity(offer.Portion),Priority=priority,DoContactInteraction=false,Act=()=>MoveBait(offer,priority)});
        return true;
    }
    private void OnVerbs(Entity<MudwaterBaitSlotComponent> rod,ref GetVerbsEvent<InteractionVerb> args)
    {
        var actor=args.User;
        if(!args.CanAccess||!args.CanInteract||!args.CanComplexInteract||!TryReadSlotState(rod.Owner,out var s)||!CanEdit(actor,s)||!Held(actor,rod.Owner,out var rodHand)||!TryComp<ActorComponent>(actor,out var a))return;
        if(s.Bait==null)
        {
            foreach(var bait in _hands.EnumerateHeld(actor))
                if(bait!=rod.Owner&&TryComp<MudwaterIssuedBaitRuntimeComponent>(bait,out var b)&&Approved(s,bait,b)&&Held(actor,bait,out var hand)&&
                   PublishOffer(rod,ref args,new(actor,a.PlayerSession,s,bait,b,b.Revision,rodHand,hand,s.BaitSlot,s.OptIn.HolderRevision,true)))return;
            args.Verbs.Add(new InteractionVerb{Text=Loc.GetString("fishing-loaner-bait-load"),Disabled=true,Message=Loc.GetString("fishing-mudwater-bait-required"),DoContactInteraction=false});
        }
        else if(s.Bait is { } loaded&&s.BaitIdentity is { } issue&&Approved(s,loaded,issue)&&_hands.TryGetEmptyHand(actor,out var name)&&_containers.TryGetContainer(actor,name,out var dest)&&dest is ContainerSlot to)
            PublishOffer(rod,ref args,new(actor,a.PlayerSession,s,loaded,issue,issue.Revision,rodHand,s.BaitSlot,to,s.OptIn.HolderRevision,false));
    }
    private bool Preflight(MudwaterBaitMove t)=>ReferenceEquals(t.Offer.Observed.OptIn.Move,t)&&ReferenceEquals(t.Offer.Identity.Move,t)&&!t.Removed&&!t.Inserted&&
        t.Offer.Observed.OptIn.Offer==t.Offer&&t.Offer.Observed.OptIn.OfferPriority==t.Priority&&OfferCurrent(t.Offer);
    private void MoveBait(MudwaterBaitOffer offer,int priority)
    {
        var s=offer.Observed.OptIn;var item=offer.Identity;
        if(s.Move!=null||item.Move!=null||s.Offer!=offer||s.OfferPriority!=priority||offer.Observed.BaitGeneration==ulong.MaxValue||offer.PortionRevision>ulong.MaxValue-2||!CanEdit(offer.Actor,offer.Observed)||!OfferCurrent(offer))return;
        var t=new MudwaterBaitMove(offer,priority);s.Move=t;item.Move=t;
        try
        {
            var moved=offer.Mounting?(_hands.CanDrop(offer.Actor,offer.Portion)&&Preflight(t)&&_containers.Insert(offer.Portion,offer.Destination)):
                _hands.TryPickup(offer.Actor,offer.Portion,offer.Destination.ID,animate:false);
            if(moved&&t.Removed&&t.Inserted&&InSlot(offer.Portion,offer.Destination)&&offer.Source.ContainedEntities.Count==0&&TryReadSlotState(offer.Observed.Rig,out var after)&&
               after.OptIn==s&&after.Origin==offer.Observed.Origin&&after.RodIdentity==offer.Observed.RodIdentity&&ReferenceEquals(after.BaitSlot,offer.Observed.BaitSlot)&&after.BaitGeneration==offer.Observed.BaitGeneration+1&&
               after.Bait==(offer.Mounting?offer.Portion:null)&&item.Revision==offer.PortionRevision+2&&CanUse(offer.Actor,after.Rig)&&Held(offer.Actor,after.Rig,out var hand)&&ReferenceEquals(hand,offer.RodHand)&&
               (!offer.Mounting||Approved(after,offer.Portion,item)))return;
            // Native fit/blocked movement leaves the old source intact. No ground spill or retry. A partial unexplained move retires this slot.
            if(!t.Removed&&!t.Inserted&&InSlot(offer.Portion,offer.Source)&&TryReadSlotState(offer.Observed.Rig,out var now)&&now==offer.Observed)return;
            s.Invalid=true;
        }
        finally
        {if(ReferenceEquals(s.Move,t))s.Move=null;if(ReferenceEquals(item.Move,t))item.Move=null;s.Offer=null;}
    }
    private void OnSlotInsertAttempt(Entity<MudwaterBaitSlotComponent> e,ref ContainerIsInsertingAttemptEvent args)
    {if(args.Container.ID==BaitContainerId&&(e.Comp.Move is not {Offer.Mounting:true} t||args.EntityUid!=t.Offer.Portion||!ReferenceEquals(args.Container,t.Offer.Destination)||!Preflight(t)))args.Cancel();}
    private void OnSlotRemoveAttempt(Entity<MudwaterBaitSlotComponent> e,ref ContainerIsRemovingAttemptEvent args)
    {if(args.Container.ID==BaitContainerId&&(e.Comp.Move is not {Offer.Mounting:false} t||args.EntityUid!=t.Offer.Portion||!ReferenceEquals(args.Container,t.Offer.Source)||!Preflight(t)))args.Cancel();}
    private static void SlotChanged(MudwaterBaitSlotComponent s,BaseContainer container)
    {if(container.ID!=BaitContainerId)return;if(s.BaitGeneration==ulong.MaxValue){s.Invalid=true;return;}s.BaitGeneration++;}
    private static void OnSlotInserted(Entity<MudwaterBaitSlotComponent> e,ref EntInsertedIntoContainerMessage args)=>SlotChanged(e.Comp,args.Container);
    private static void OnSlotRemoved(Entity<MudwaterBaitSlotComponent> e,ref EntRemovedFromContainerMessage args)=>SlotChanged(e.Comp,args.Container);
    private static void OnRodMovedIn(Entity<MudwaterBaitSlotComponent> e,ref EntGotInsertedIntoContainerMessage args)=>RodChanged(e.Comp);
    private static void OnRodMovedOut(Entity<MudwaterBaitSlotComponent> e,ref EntGotRemovedFromContainerMessage args)=>RodChanged(e.Comp);
    private static void RodChanged(MudwaterBaitSlotComponent s){if(s.HolderRevision==ulong.MaxValue)s.Invalid=true;else s.HolderRevision++;s.Offer=null;}
    private static bool IsBaitSlot(BaseContainer c)=>c.ID==BaitContainerId;
    private void OnPortionInsertAttempt(Entity<MudwaterIssuedBaitRuntimeComponent> e,ref ContainerGettingInsertedAttemptEvent args)
    {
        if(!Here(e.Owner,e.Comp.Map,e.Comp.Grid)||!Here(args.Container.Owner,e.Comp.Map,e.Comp.Grid)||e.Comp.Revision==ulong.MaxValue){args.Cancel();return;}
        if(e.Comp.Move is { } t){if(t.Offer.Portion!=e.Owner||!ReferenceEquals(t.Offer.Destination,args.Container)||!Preflight(t))args.Cancel();return;}
        if(IsBaitSlot(args.Container)||e.Comp.Issuer is not {Bound:true}&&!(e.Comp.Issuer is {Attempted:true} issuer&&issuer.Crate==args.Container.Owner&&args.Container.ID=="entity_storage"))args.Cancel();
    }
    private void OnPortionRemoveAttempt(Entity<MudwaterIssuedBaitRuntimeComponent> e,ref ContainerGettingRemovedAttemptEvent args)
    {if(e.Comp.Move is { } t){if(t.Offer.Portion!=e.Owner||!ReferenceEquals(t.Offer.Source,args.Container)||!Preflight(t))args.Cancel();return;}if(IsBaitSlot(args.Container))args.Cancel();}
    private void OnPortionPickupAttempt(Entity<MudwaterIssuedBaitRuntimeComponent> e,ref BeforeGettingEquippedHandEvent args)
    {
        if(e.Comp.Move is { } t){if(t.Offer.Mounting||t.Offer.Actor!=args.User||!Preflight(t))args.Cancelled=true;return;}
        if(!CurrentAvatar(args.User,e.Comp.Server,e.Comp.Map,e.Comp.Grid)||_containers.TryGetContainingContainer(e.Owner,out var c)&&IsBaitSlot(c))args.Cancelled=true;
    }
    private static void AdvancePortion(MudwaterIssuedBaitRuntimeComponent s){if(s.Revision!=ulong.MaxValue)s.Revision++;}
    private void OnPortionRemoved(Entity<MudwaterIssuedBaitRuntimeComponent> e,ref EntGotRemovedFromContainerMessage args)
    {AdvancePortion(e.Comp);if(e.Comp.Move is not { } t)return;if(t.Removed||t.Inserted||e.Owner!=t.Offer.Portion||!ReferenceEquals(args.Container,t.Offer.Source)||t.Offer.Source.ContainedEntities.Count!=0){t.Offer.Observed.OptIn.Invalid=true;return;}t.Removed=true;}
    private void OnPortionInserted(Entity<MudwaterIssuedBaitRuntimeComponent> e,ref EntGotInsertedIntoContainerMessage args)
    {AdvancePortion(e.Comp);if(e.Comp.Move is not { } t)return;if(!t.Removed||t.Inserted||e.Owner!=t.Offer.Portion||!ReferenceEquals(args.Container,t.Offer.Destination)||!InSlot(e.Owner,t.Offer.Destination)){t.Offer.Observed.OptIn.Invalid=true;return;}t.Inserted=true;}
    private void OnMoved(Entity<MudwaterIssuedBaitRuntimeComponent> e,ref MapUidChangedEvent args){if(args.OldMap==e.Comp.Map&&args.NewMap!=e.Comp.Map&&Live(e.Owner))QueueDel(e.Owner);}
    private static void OnFlagRemove(Entity<MudwaterIssuedBaitRuntimeComponent> e,ref MetaFlagRemoveAttemptEvent args){if(e.Comp.LifeStage<=ComponentLifeStage.Running)args.ToRemove&=~MetaDataFlags.ExtraTransformEvents;}
    internal void PopupMissing(EntityUid actor,EntityUid rod){if(CanUse(actor,rod))_popup.PopupEntity(Loc.GetString("fishing-mudwater-bait-required"),actor,actor);}
    private void OnRodExamined(Entity<MudwaterBaitSlotComponent> e,ref ExaminedEvent args)
    {if(!args.IsInDetailsRange||!TryReadSlotState(e.Owner,out var s))return;args.PushMarkup(s.Bait is { } uid?Loc.GetString("fishing-mudwater-bait-mounted",("bait",Name(uid))):Loc.GetString("fishing-mudwater-bait-empty"));}
    private void OnCrateExamined(Entity<MudwaterBaitIssuerComponent> e,ref ExaminedEvent args)
    {if(!args.IsInDetailsRange||!e.Comp.Bound||!TryComp<EntityStorageComponent>(e.Owner,out var storage))return;var count=storage.Contents.ContainedEntities.Count(uid=>Live(uid)&&e.Comp.Originals.Contains(uid));args.PushMarkup(Loc.GetString("fishing-mudwater-bait-crate",("count",count)));}
}
