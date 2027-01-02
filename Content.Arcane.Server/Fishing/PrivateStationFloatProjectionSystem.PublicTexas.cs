// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using System.Linq;
using System.Numerics;
using Content.Arcane.Common.Bitrunning.Components;
using Content.Arcane.Server.Bitrunning.Components;
using Content.Arcane.Server.Fishing.Logistics;
using Content.Arcane.Shared.Bitrunning;
using Content.Arcane.Shared.Bitrunning.Components;
using Content.Arcane.Shared.Fishing;
using Content.Arcane.Shared.Fishing.Logistics;
using Content.Goobstation.Shared.Fishing.Components;
using Content.Shared.ActionBlocker;
using Content.Server.Lathe;
using Content.Server.Research.Systems;
using Content.Shared.DeviceLinking;
using Content.Shared.Examine;
using Content.Shared.GameTicking;
using Content.Shared.Pulling.Events;
using Content.Shared.Hands;
using Content.Shared.Item;
using Content.Shared.Mind.Components;
using Content.Shared.Popups;
using Content.Shared.Station.Components;
using Content.Shared.Storage.Components;
using Content.Shared.Storage.EntitySystems;
using Content.Shared.Verbs;
using Robust.Shared.Containers;
using Robust.Shared.Enums;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Arcane.Server.Fishing;

// Authored station equipment only. A map-local runtime/private marker is not a venue.
[RegisterComponent]
public sealed partial class PublicStationFloatEscrowVenueComponent : Component;
[RegisterComponent, UnsavedComponent, Access(typeof(PrivateStationFloatProjectionSystem))]
public sealed partial class PublicStationFloatIntentComponent : Component
{
    internal StationFloatProjectionScope? Scope;
}
internal sealed record PublicRodVenue(EntityUid Escrow,PublicStationFloatEscrowVenueComponent EscrowIdentity,
    DeviceLinkSourceComponent EscrowLink,EntityUid Pod,NetpodComponent PodIdentity,EntityUid Server,QuantumServerComponent Run,
    EntityUid Forge,ByteforgeComponent ForgeIdentity,EntityUid Console,QuantumConsoleComponent ConsoleIdentity,
    EntityUid Bench,FishingDepotBenchComponent BenchIdentity,EntityUid Rack,FishingTackleDepotComponent RackIdentity,
    EntityUid Station,StationDataComponent StationIdentity,EntityUid Map,EntityUid Grid);

public sealed partial class PrivateStationFloatProjectionSystem
{
    internal const string PublicEscrowPrototype="ArcaneFishingPublicRodEscrow",PublicVendorPrototype="VendingMachineBitrunning",
        PublicVendorPack="BitrunningVendorInventory",PublicEscrowSource="FishingProjectionEscrowSource",PublicEscrowSink="FishingProjectionEscrowSink";
    internal const uint PublicRodPrice=100;
    [Dependency] private SharedDeviceLinkSystem _publicProjectionLinks=default!;
    [Dependency] private ActionBlockerSystem _publicProjectionActions=default!;
    [Dependency] private SharedPopupSystem _publicProjectionPopups=default!;
    private PublicTexasProjectionResultSystem PublicResults=>EntityManager.System<PublicTexasProjectionResultSystem>();
    // Distinct per-pod original scope. Private test scope remains its existing server index.
    private readonly Dictionary<EntityUid,StationFloatProjectionScope> _publicScopes=[];
    private sealed record PublicRecoveryPickup(StationFloatProjectionScope Scope,EntityUid Actor,ICommonSession Session,string Hand,BaseContainer Destination);
    private PublicRecoveryPickup? _publicRecovery;
    private bool _checkingPublicRecovery;

    private void InitializePublicTexasProjection()
    {
        SubscribeLocalEvent<PublicStationFloatEscrowVenueComponent,GetVerbsEvent<InteractionVerb>>(OnPublicEscrowVerbs);
        SubscribeLocalEvent<PrivateStationFloatEscrowComponent,StorageCloseAttemptEvent>(OnPublicCloseAttempt);
        SubscribeLocalEvent<PrivateStationFloatEscrowComponent,StorageBeforeCloseEvent>(OnPublicBeforeClose);
        SubscribeLocalEvent<LoneStarLoanerRuntimeComponent,GetVerbsEvent<InteractionVerb>>(OnPublicCarrierVerbs);
        SubscribeLocalEvent<PrivateStationFloatCarrierComponent,BeforeGettingEquippedHandEvent>(OnPublicCarrierPickup);
        SubscribeLocalEvent<PrivateStationFloatCarrierComponent,ContainerGettingInsertedAttemptEvent>(OnPublicCarrierInsert);
        SubscribeLocalEvent<PrivateStationFloatCarrierComponent,BeingPulledAttemptEvent>(OnPublicCarrierPull);
        SubscribeLocalEvent<PublicStationFloatEscrowVenueComponent,ExaminedEvent>(OnPublicEscrowExamined);
        SubscribeLocalEvent<GameRunLevelChangedEvent>(OnPublicProjectionRoundChange);
    }
    private bool ExactPublicLink(EntityUid source,EntityUid target,string sourcePort,string sinkPort)
        =>TryComp<DeviceLinkSourceComponent>(source,out var link)&&_publicProjectionLinks.GetLinks(source,target,link).Contains((sourcePort,sinkPort))&&
          _publicProjectionLinks.GetLinkedSinks((source,link),sourcePort).Contains(target);
    private bool PublicStationEndpoint(EntityUid uid,EntityUid station,EntityUid map,EntityUid grid)
        =>At(uid,map,grid)&&Transform(uid).ParentUid==grid&&Transform(uid).Anchored&&_stations.GetOwningStation(uid)==station&&
          !HasComp<BitrunningDomainRuntimeComponent>(uid)&&!HasComp<AvatarConnectionComponent>(uid);
    private bool NearOnGrid(EntityUid a,EntityUid b,float distance)
        =>Vector2.DistanceSquared(Transform(a).Coordinates.Position,Transform(b).Coordinates.Position)<=distance*distance;

    private bool TryPublicVenue(EntityUid escrow,out PublicRodVenue venue)
    {
        venue=default!;
        if(!Live(escrow)||MetaData(escrow).EntityPrototype?.ID!=PublicEscrowPrototype||!TryComp<PublicStationFloatEscrowVenueComponent>(escrow,out var marker)||
           Transform(escrow).MapUid is not {} map||Transform(escrow).GridUid is not {} grid||!Live(grid)||!Live(map)||
           _stations.GetOwningStation(grid) is not {} station||!TryComp<StationDataComponent>(station,out var data)||_stations.GetLargestGrid(station)!=grid||
           !data.OwnedGrids.Contains(grid)||!PublicStationEndpoint(escrow,station,map,grid)||!TryComp<DeviceLinkSourceComponent>(escrow,out var escrowLink)||
           !TryComp<EntityStorageComponent>(escrow,out var locker)||!Native(locker.Contents))return false;
        var pods=_publicProjectionLinks.GetLinkedSinks((escrow,escrowLink),PublicEscrowSource);
        if(pods.Count!=1)return false;var pod=pods.Single();
        if(!PublicStationEndpoint(pod,station,map,grid)||!NearOnGrid(escrow,pod,3f)||MetaData(pod).EntityPrototype?.ID!="Netpod"||
           !TryComp<NetpodComponent>(pod,out var podComp)||!ExactPublicLink(escrow,pod,PublicEscrowSource,PublicEscrowSink)||!_power.IsPowered(pod)||
           podComp.LinkedServer is not {} server||!PublicStationEndpoint(server,station,map,grid)||MetaData(server).EntityPrototype?.ID!="QuantumServer"||
           !ExactPublicLink(server,pod,"BitrunningServerSource","BitrunningNetpodSink")||!TryComp<QuantumServerComponent>(server,out var run)||!_power.IsPowered(server)||
           run.LinkedByteforge is not {} forge||!PublicStationEndpoint(forge,station,map,grid)||!TryComp<ByteforgeComponent>(forge,out var forgeComp)||
           forgeComp.LinkedServer!=server||!_power.IsPowered(forge)||!ExactPublicLink(server,forge,"BitrunningServerSource","BitrunningByteforgeSink"))return false;
        var escrows=AllEntityQuery<PublicStationFloatEscrowVenueComponent,DeviceLinkSourceComponent>();
        while(escrows.MoveNext(out var other,out _,out var otherLink))
            if(other!=escrow&&Live(other)&&_publicProjectionLinks.GetLinkedSinks((other,otherLink),PublicEscrowSource).Contains(pod))return false;
        EntityUid console=default;QuantumConsoleComponent? consoleComp=null;
        var consoles=AllEntityQuery<QuantumConsoleComponent>();
        while(consoles.MoveNext(out var candidate,out var comp))
        {
            if(!PublicStationEndpoint(candidate,station,map,grid)||!_power.IsPowered(candidate)||
               !ExactPublicLink(server,candidate,"BitrunningServerSource","BitrunningConsoleSink"))continue;
            if(!console.IsValid()||candidate.Id<console.Id){console=candidate;consoleComp=comp;}
        }
        if(consoleComp==null)return false;
        EntityUid workbench=default,depot=default;FishingDepotBenchComponent? benchComp=null;FishingTackleDepotComponent? rackComp=null;
        var benches=AllEntityQuery<FishingDepotBenchComponent,DeviceLinkSourceComponent>();
        while(benches.MoveNext(out var bench,out var benchIdentity,out var link))
        {
            if(!PublicStationEndpoint(bench,station,map,grid)||MetaData(bench).EntityPrototype?.ID!="ArcaneFishingWorkbench"||!_power.IsPowered(bench)||!PublicBenchCanBuildStarter(bench))continue;
            var racks=_publicProjectionLinks.GetLinkedSinks((bench,link),FishingDepotSystem.SourcePort);
            if(racks.Count!=1)continue;var rack=racks.Single();
            if(!PublicStationEndpoint(rack,station,map,grid)||MetaData(rack).EntityPrototype?.ID!="ArcaneFishingTackleLoadingRack"||
               !TryComp<FishingTackleDepotComponent>(rack,out var rackIdentity)||!ExactPublicLink(bench,rack,FishingDepotSystem.SourcePort,FishingDepotSystem.SinkPort)||
               !float.IsFinite(link.Range)||link.Range<=0||!NearOnGrid(bench,rack,link.Range))continue;
            if(!workbench.IsValid()||bench.Id<workbench.Id){workbench=bench;depot=rack;benchComp=benchIdentity;rackComp=rackIdentity;}
        }
        if(benchComp==null||rackComp==null)return false;
        venue=new(escrow,marker,escrowLink,pod,podComp,server,run,forge,forgeComp,console,consoleComp,workbench,benchComp,depot,rackComp,station,data,map,grid);return true;
    }
    private bool PublicBenchCanBuildStarter(EntityUid bench)
    {
        var research=EntityManager.System<ResearchSystem>();var lathe=EntityManager.System<LatheSystem>();
        if(!research.TryGetClientServer(bench,out var science,out _)||science is not {} actualScience||!Live(actualScience)||!_power.IsPowered(actualScience)||
           !lathe.TryGetAvailableRecipes(bench,out var recipes))return false;
        return recipes.Contains("ArcaneFishingRig")&&recipes.Contains("ArcaneFishingBodyWood")&&recipes.Contains("ArcaneFishingTackleReelOpenSpin")&&
            recipes.Contains("ArcaneFishingTackleLineMono")&&recipes.Contains("ArcaneFishingTackleHookBarbed")&&recipes.Contains("ArcaneFishingTackleFloatPear");
    }
    internal bool TryReadPublicVenue(EntityUid escrow,out PublicRodVenue venue)=>TryPublicVenue(escrow,out venue);
    private bool PublicVenueCurrent(PublicRodVenue expected)=>TryPublicVenue(expected.Escrow,out var now)&&now==expected;
    // Once the original is registered, crafting machinery is no longer a cast dependency.
    // Keep checking only the actual independent locker, exact pod/server/forge and links.
    private bool LivePublicConnectionVenue(PublicRodVenue v)=>PublicStationEndpoint(v.Escrow,v.Station,v.Map,v.Grid)&&
        PublicStationEndpoint(v.Pod,v.Station,v.Map,v.Grid)&&PublicStationEndpoint(v.Server,v.Station,v.Map,v.Grid)&&PublicStationEndpoint(v.Forge,v.Station,v.Map,v.Grid)&&
        NearOnGrid(v.Escrow,v.Pod,3)&&TryComp<PublicStationFloatEscrowVenueComponent>(v.Escrow,out var marker)&&ReferenceEquals(marker,v.EscrowIdentity)&&
        TryComp<DeviceLinkSourceComponent>(v.Escrow,out var link)&&ReferenceEquals(link,v.EscrowLink)&&_publicProjectionLinks.GetLinkedSinks((v.Escrow,link),PublicEscrowSource).Count==1&&
        TryComp<NetpodComponent>(v.Pod,out var pod)&&ReferenceEquals(pod,v.PodIdentity)&&pod.LinkedServer==v.Server&&
        TryComp<QuantumServerComponent>(v.Server,out var run)&&ReferenceEquals(run,v.Run)&&run.LinkedByteforge==v.Forge&&
        TryComp<ByteforgeComponent>(v.Forge,out var forge)&&ReferenceEquals(forge,v.ForgeIdentity)&&forge.LinkedServer==v.Server&&
        ExactPublicLink(v.Escrow,v.Pod,PublicEscrowSource,PublicEscrowSink)&&ExactPublicLink(v.Server,v.Pod,"BitrunningServerSource","BitrunningNetpodSink")&&
        ExactPublicLink(v.Server,v.Forge,"BitrunningServerSource","BitrunningByteforgeSink")&&_power.IsPowered(v.Pod)&&_power.IsPowered(v.Server)&&_power.IsPowered(v.Forge);
    private bool PublicDomainLive(StationFloatProjectionScope s)=>s.Public&&!s.RecoveryReady&&s.Venue is {} venue&&LivePublicConnectionVenue(venue)&&
        !HasComp<PrivateStationFloatProjectionRunComponent>(s.DomainMap)&&PublicResults.IsCanonicalRunBound(s.Server,s.Run);
    internal bool TryFindPublicRodSaleVenue(EntityUid vendor,EntityUid body,EntityUid station,EntityUid map,EntityUid grid,out PublicRodVenue venue)
    {
        venue=default!;if(!Live(vendor)||MetaData(vendor).EntityPrototype?.ID!=PublicVendorPrototype||!PublicStationEndpoint(vendor,station,map,grid)||!_power.IsPowered(vendor)||!At(body,map,grid))return false;
        var query=AllEntityQuery<PublicStationFloatEscrowVenueComponent>();
        while(query.MoveNext(out var uid,out _))
        {
            if(!TryPublicVenue(uid,out var candidate)||candidate.Station!=station||candidate.Map!=map||candidate.Grid!=grid||
               _publicScopes.ContainsKey(candidate.Pod)||_publicScopes.Values.Any(s=>s.Body==body)||!TryComp<EntityStorageComponent>(candidate.Escrow,out var storage)||storage.Contents.ContainedEntities.Count!=0||candidate.PodIdentity.Occupant!=null||candidate.PodIdentity.DeployedAvatar||candidate.PodIdentity.Avatar!=null||
               candidate.Run.State!=BitrunningServerState.Ready&&!(candidate.Run.State==BitrunningServerState.Running&&candidate.Run.CurrentDomain==LoneStarLoanerRuntimeComponent.Domain&&PublicResults.IsCanonicalRunBound(candidate.Server,candidate.Run)))continue;
            if(venue==null||candidate.Escrow.Id<venue.Escrow.Id)venue=candidate;
        }
        return venue!=null;
    }
    internal bool PublicPermitInUse(FishingPersonalPermitReceipt receipt)=>_publicScopes.Values.Any(s=>ReferenceEquals(s.RodPermit.Receipt,receipt));
    internal void ObservePublicTexasBoot(EntityUid server,QuantumServerComponent run)
    {
        if(run.CurrentDomain!=LoneStarLoanerRuntimeComponent.Domain||run.WasRandomizedRun)return;
        var query=AllEntityQuery<PublicStationFloatEscrowVenueComponent>();
        while(query.MoveNext(out var escrow,out _))
            if(TryPublicVenue(escrow,out var venue)&&venue.Server==server&&ReferenceEquals(venue.Run,run))
            {PublicResults.TryBindCanonicalRun(server,run);return;}
    }

    private bool CanReachPublic(EntityUid actor,EntityUid site)=>Live(actor)&&Live(site)&&_mobs.IsAlive(actor)&&_publicProjectionActions.CanComplexInteract(actor)&&
        _publicProjectionActions.CanInteract(actor,site)&&_interaction.IsAccessible(actor,site)&&_interaction.InRangeUnobstructed(actor,site);
    private bool TryPreparePublic(EntityUid actor,EntityUid escrow,out StationFloatProjectionScope scope)
    {
        scope=default!;
        if(!TryPublicVenue(escrow,out var venue)||venue.Run.State!=BitrunningServerState.Running||venue.Run.CurrentDomain!=LoneStarLoanerRuntimeComponent.Domain||
           venue.Run.WasRandomizedRun||!PublicResults.IsCanonicalRunBound(venue.Server,venue.Run)||_publicScopes.ContainsKey(venue.Pod)||
           _publicScopes.Values.Any(s=>s.Body==actor)||venue.PodIdentity.Occupant!=null||venue.PodIdentity.Avatar!=null||venue.PodIdentity.DeployedAvatar||
           venue.Run.DomainMapUid is not {} domain||venue.Run.DomainGridUid is not {} dg||!TryComp<MapComponent>(domain,out var mapIdentity)||!TryComp<MapGridComponent>(dg,out var gridIdentity)||
           !_containers.TryGetContainer(venue.Pod,"netpod-body",out var bodySlot)||bodySlot is not ContainerSlot||bodySlot.ContainedEntities.Count!=0||
           !At(actor,venue.Map,venue.Grid)||!TryComp<ActorComponent>(actor,out var attached)||!_minds.TryGetMind(actor,out var mind,out var mindComp)||!CanReachPublic(actor,escrow)||
           !_permits.TryCaptureAdmissionPermit(actor,FishingPersonalPermitKind.Rod,out var permit)||!permit.Receipt.PublicRod||permit.Receipt.PaidCost!=PublicRodPrice||
           !_hands.TryGetActiveItem(actor,out var activeRod)||activeRod is not {} rod||!_hands.IsHolding(actor,rod,out var hand)||hand==null||!_containers.TryGetContainer(actor,hand,out var source)||source is not ContainerSlot||!In(rod,source)||
           !TryComp<FishingRigComponent>(rod,out var rig)||!TryComp<FishingRodComponent>(rod,out var fishing)||!_rigs.TryCaptureFloatRig(rod,out var gear)||
           !TryComp<EntityStorageComponent>(escrow,out var storage)||!storage.Open||storage.Contents.ContainedEntities.Count!=0||!Native(storage.Contents)||HasComp<PrivateStationFloatEscrowComponent>(escrow))return false;
        Dictionary<EntityUid,BaseContainer> parts=[];EntityUid[] originals=[gear.Body,gear.Reel,gear.Line,gear.Terminal,gear.Float];
        if(originals.Distinct().Count()!=5||originals.Contains(rod))return false;
        for(var i=0;i<5;i++)
        {if(!_containers.TryGetContainer(rod,PartSlotIds[i],out var slot)||slot is not ContainerSlot||!In(originals[i],slot))return false;parts.Add(originals[i],slot);}
        if(originals.Append(rod).Any(uid=>HasComp<PrivateStationFloatOriginalLockComponent>(uid)))return false;
        var s=new StationFloatProjectionScope(venue.Server,venue.Run,venue.Pod,venue.PodIdentity,bodySlot,actor,venue.Station,venue.StationIdentity,venue.Map,venue.Grid,
            domain,dg,mapIdentity,gridIdentity,attached.PlayerSession,mind,mindComp,permit,rod,rig,fishing,source,gear,parts,escrow,storage,storage.Contents,
            null,null,null,null,[],true,venue);
        if(!OriginalRig(s,false)||!OriginalPortions(s,false)||!Registered(s,actor)||!EscrowLocation(s)||!PublicVenueCurrent(venue))return false;
        scope=s;return true;
    }
    internal bool TryPreparePublicTexasDeposit(EntityUid actor,EntityUid escrow)
    {
        if(!TryPreparePublic(actor,escrow,out var s)||!_publicScopes.TryAdd(s.Pod,s))return false;
        bool success=false;
        try
        {
            var marker=AddComp<PrivateStationFloatEscrowComponent>(escrow);marker.Scope=s;s.EscrowMarker=marker;
            success=DomainLive(s)&&EscrowLocation(s)&&s.EscrowIdentity.Open&&s.EscrowStorage.ContainedEntities.Count==0&&OriginalRig(s,false)&&Registered(s,actor)&&
                _permits.MatchesCarriedAdmissionPermit(s.RodPermit,FishingPersonalPermitKind.Rod,s.Body,s.Body,s.Session);
            return success;
        }
        finally{if(!success)Clear(s);}
    }
    private void OnPublicCloseAttempt(Entity<PrivateStationFloatEscrowComponent> ent,ref StorageCloseAttemptEvent args)
    {if(ent.Comp.Scope is {Public:true} s&&Own(s)&&(!s.Deposited?args.User!=s.Body:true))args.Cancelled=true;}
    private void OnPublicBeforeClose(Entity<PrivateStationFloatEscrowComponent> ent,ref StorageBeforeCloseEvent args)
    {
        if(ent.Comp.Scope is not {Public:true} s||!Own(s)||s.Deposited)return;
        // Native proximity collection is restricted to the selected original; no force insert or foreign item.
        var user=args.User;args.Contents.RemoveWhere(uid=>user!=s.Body||uid!=s.Rod);
        args.BypassChecks.Clear();
    }
    private bool RecoverySite(StationFloatProjectionScope s)=>s.Public&&Own(s)&&Live(s.Station)&&Live(s.StationMap)&&Live(s.StationGrid)&&
        TryComp<StationDataComponent>(s.Station,out var stationary)&&ReferenceEquals(stationary,s.StationIdentity)&&stationary.OwnedGrids.Contains(s.StationGrid)&&
        _stations.GetOwningStation(s.StationGrid)==s.Station&&Transform(s.StationGrid).MapUid==s.StationMap&&At(s.Escrow,s.StationMap,s.StationGrid)&&
        Transform(s.Escrow).ParentUid==s.StationGrid&&MetaData(s.Escrow).EntityPrototype?.ID==PublicEscrowPrototype&&
        TryComp<EntityStorageComponent>(s.Escrow,out var storage)&&ReferenceEquals(storage,s.EscrowIdentity)&&ReferenceEquals(storage.Contents,s.EscrowStorage)&&Native(s.EscrowStorage)&&
        TryComp<PrivateStationFloatEscrowComponent>(s.Escrow,out var marker)&&ReferenceEquals(marker,s.EscrowMarker)&&ReferenceEquals(marker.Scope,s);
    private bool RecoveryOriginal(StationFloatProjectionScope s,bool requireLocks)=>RecoverySite(s)&&s.Deposited&&
        !s.EscrowIdentity.Open&&s.EscrowStorage.ContainedEntities.Count==1&&In(s.Rod,s.EscrowStorage)&&StationItem(s.Rod,s.StationMap,s.StationGrid)&&
        MetaData(s.Rod).EntityPrototype?.ID=="ArcaneFishingRig"&&TryComp<FishingRigComponent>(s.Rod,out var rig)&&ReferenceEquals(rig,s.RigIdentity)&&
        TryComp<FishingRodComponent>(s.Rod,out var fishing)&&ReferenceEquals(fishing,s.RodIdentity)&&fishing.FishingLure==null&&
        _rigs.MatchesFloatRig(s.Rod,s.Gear)&&(!requireLocks||Locks(s,s.Rod))&&s.Parts.Count==5&&s.Parts.All(pair=>
            StationItem(pair.Key,s.StationMap,s.StationGrid)&&In(pair.Key,pair.Value)&&pair.Value.Owner==s.Rod&&pair.Value.ContainedEntities.Count==1&&(!requireLocks||Locks(s,pair.Key)));
    private void OnPublicEscrowClosed(StationFloatProjectionScope s,EntityUid? user)
    {
        // If a valid original already crossed into the native cabinet, later entitlement failure
        // cannot turn that physical original into unprotected floor loot. Recovery is separate.
        if(!In(s.Rod,s.EscrowStorage)){Clear(s);return;}
        s.Deposited=true;
        if(!RecoveryOriginal(s,false)){s.Uncertain=true;s.RecoveryReady=true;return;}
        foreach(var uid in s.Parts.Keys.Append(s.Rod))
        {
            if(!Live(uid)||HasComp<PrivateStationFloatOriginalLockComponent>(uid)){s.Uncertain=true;s.RecoveryReady=true;return;}
            var marker=AddComp<PrivateStationFloatOriginalLockComponent>(uid);marker.Scope=s;s.Locks.Add(uid,marker);
        }
        if(!RecoveryOriginal(s,true)){s.Uncertain=true;s.RecoveryReady=true;return;}
        if(user!=s.Body||!DomainLive(s)||s.PodIdentity.Occupant!=null||!Registered(s,s.Body)||!OriginalRig(s,true)||
           !_permits.MatchesCarriedAdmissionPermit(s.RodPermit,FishingPersonalPermitKind.Rod,s.Body,s.Body,s.Session))MarkPublicRecovery(s);
    }

    internal bool CanConnectPublicTexas(EntityUid server,EntityUid pod,EntityUid body)
    {
        if(!_publicScopes.TryGetValue(pod,out var s))return !_publicScopes.Values.Any(v=>v.Body==body);
        if(s.RecoveryReady)return s.Body!=body&&!_publicScopes.Values.Any(v=>v.Body==body); // other ordinary pods/users do not inherit this locker
        if(s.Body!=body||s.Server!=server||!s.Deposited||s.Avatar.IsValid()||s.PodIdentity.Avatar!=null||s.PodIdentity.DeployedAvatar||
           !NativeRun(s)||!Registered(s,body)||!OriginalRig(s,true)||!OriginalPortions(s,true)||s.Uncertain||
           !_permits.MatchesCarriedAdmissionPermit(s.RodPermit,FishingPersonalPermitKind.Rod,body,body,s.Session))
        {if(s.Body==body&&s.Deposited)MarkPublicRecovery(s);return false;}
        return true;
    }
    internal bool ObservePublicTexasAdmission(EntityUid server,EntityUid pod,EntityUid body,EntityUid avatar)
    {
        if(!_publicScopes.TryGetValue(pod,out var s)||s.RecoveryReady&&s.Body!=body)
        {
            // A deliberate later native ordinary admission after recovery retires old actor intent.
            if(TryComp<PublicStationFloatIntentComponent>(avatar,out var stale)&&stale.Scope is {} prior&&(!Own(prior)||prior.RecoveryReady))RemComp<PublicStationFloatIntentComponent>(avatar);
            return true;
        }
        if(s.Body!=body||s.Server!=server||s.RecoveryReady||s.Avatar.IsValid()||!TryComp<AvatarConnectionComponent>(avatar,out var connection)||
           connection.OriginalBody!=body||connection.Server!=server||connection.Netpod!=pod||connection.RunnerMind!=s.Mind)return false;
        s.Avatar=avatar;s.Connection=connection;
        if(HasComp<PublicStationFloatIntentComponent>(avatar))return false;
        var marker=AddComp<PublicStationFloatIntentComponent>(avatar);marker.Scope=s;
        return NativeAvatar(s)&&Registered(s,avatar)&&OriginalRig(s,true)&&OriginalPortions(s,true)&&
            _permits.MatchesCarriedAdmissionPermit(s.RodPermit,FishingPersonalPermitKind.Rod,body,avatar,s.Session);
    }
    internal bool RequiresPersonalProjection(EntityUid actor)=>TryComp<PublicStationFloatIntentComponent>(actor,out var marker)&&marker.Scope is {Public:true} s&&s.Avatar==actor;
    private bool TryPublicCarrierScope(EntityUid actor,EntityUid carrier,out StationFloatProjectionScope s)
    {
        s=default!;
        if(!TryComp<PublicStationFloatIntentComponent>(actor,out var marker)||marker.Scope is not {Public:true} current||!Own(current)||current.RecoveryReady||current.Uncertain||
           current.Avatar!=actor||current.Carrier.IsValid()||!NativeAvatar(current)||!Registered(current,actor)||!OriginalRig(current,true)||
           !_permits.MatchesCarriedAdmissionPermit(current.RodPermit,FishingPersonalPermitKind.Rod,current.Body,actor,current.Session)||
           !At(carrier,current.DomainMap,current.DomainGrid)||MetaData(carrier).EntityPrototype?.ID!=LoneStarLoanerRuntimeComponent.Prototype||
           !_loaners.CanUse(actor,carrier)||!_hands.TryGetActiveItem(actor,out var held)||held!=carrier||HasComp<PrivateStationFloatCarrierComponent>(carrier))return false;
        s=current;return true;
    }
    internal bool TryBindPublicTexasCarrier(EntityUid actor,EntityUid carrier)
    {
        if(!TryPublicCarrierScope(actor,carrier,out var s)||!TryComp<LoneStarLoanerRuntimeComponent>(carrier,out var issue))return false;
        s.Carrier=carrier;s.CarrierIssue=issue;bool success=false;
        try
        {
            var marker=AddComp<PrivateStationFloatCarrierComponent>(carrier);marker.Scope=s;s.CarrierMarker=marker;
            success=Current(s);return success;
        }
        finally{if(!success)s.Uncertain=true;}
    }
    // Public projection is a single owner lease on the native virtual carrier. A floor drop may
    // be picked up by that owner only; never insert it into another avatar, bag or container.
    private void OnPublicCarrierPickup(Entity<PrivateStationFloatCarrierComponent> ent,ref BeforeGettingEquippedHandEvent args)
    {if(ent.Comp.Scope is {Public:true} s&&Own(s)&&s.Carrier==ent.Owner&&args.User!=s.Avatar)args.Cancelled=true;}
    private void OnPublicCarrierInsert(Entity<PrivateStationFloatCarrierComponent> ent,ref ContainerGettingInsertedAttemptEvent args)
    {if(ent.Comp.Scope is {Public:true} s&&Own(s)&&s.Carrier==ent.Owner&&(args.Container.Owner!=s.Avatar||!_hands.TryGetHand(s.Avatar,args.Container.ID,out _)))args.Cancel();}
    private void OnPublicCarrierPull(EntityUid uid,PrivateStationFloatCarrierComponent marker,BeingPulledAttemptEvent args)
    {if(marker.Scope is {Public:true} s&&Own(s)&&s.Carrier==uid)args.Cancel();}
    internal bool IsPublicProjection(in StationFloatProjectionObservation p)=>p.Scope.Public&&Own(p.Scope)&&!p.Scope.RecoveryReady&&p.Generation==p.Scope.Generation&&p.Avatar==p.Scope.Avatar&&p.Carrier==p.Scope.Carrier;
    internal bool CommitPublicLanding(in StationFloatProjectionObservation p,EntityUid lure,uint nonce,EntityUid result,EntProtoId prototype,Func<bool> authorizeFinalGeometry)
    {
        if(!IsPublicProjection(p)||!authorizeFinalGeometry()||!LandingLive(p,lure,nonce)||!Binding(p,lure,nonce,out var a)||a.Landed!=null||
           !PublicResults.IsPending(result,p,lure,nonce,prototype)||!At(result,p.Scope.DomainMap,p.Scope.DomainGrid)||!HasComp<ItemComponent>(result)||
           MetaData(result).EntityPrototype?.ID!=prototype.Id||HasComp<PrivateStationFloatProjectionResultComponent>(result)||!p.Scope.Landed.Add(result))return false;
        a.Landed=result;return true;
    }

    internal bool TryReadPublicEscrow(EntityUid escrow,out StationFloatProjectionReadback read,out bool recoveryReady)
    {
        read=default;recoveryReady=false;
        if(!TryComp<PrivateStationFloatEscrowComponent>(escrow,out var marker)||marker.Scope is not {Public:true} s||!Own(s)||s.Escrow!=escrow)return false;
        read=new(s.Generation,s.Rod,s.Parts.Keys.ToArray(),null,[],[],s.Landed.ToArray(),s.Avatar,s.Carrier,s.Active!=null,s.Uncertain);
        recoveryReady=s.RecoveryReady;return true;
    }
    private bool RecoveryOwner(StationFloatProjectionScope s,EntityUid actor,out ICommonSession session)
    {
        session=default!;
        if(actor!=s.Body||!RecoverySite(s)||!At(actor,s.StationMap,s.StationGrid)||!_mobs.IsAlive(actor)||
           !TryComp<ActorComponent>(actor,out var attached)||attached.PlayerSession.UserId!=s.Session.UserId||attached.PlayerSession.Status!=SessionStatus.InGame||
           attached.PlayerSession.AttachedEntity!=actor||!_players.TryGetSessionById(s.Session.UserId,out var actual)||!ReferenceEquals(actual,attached.PlayerSession)||
           !_minds.TryGetMind(s.Session.UserId,out var mind,out var mc)||mind!=s.Mind||!ReferenceEquals(mc,s.MindIdentity)||mc.OwnedEntity!=actor||mc.CurrentEntity!=actor||mc.IsVisitingEntity)return false;
        session=attached.PlayerSession;return true;
    }
    private bool CheckPublicRecovery(PublicRecoveryPickup pickup)
    {
        if(_checkingPublicRecovery||!ReferenceEquals(_publicRecovery,pickup)||!pickup.Scope.RecoveryReady||!RecoveryOriginal(pickup.Scope,true)||
           !RecoveryOwner(pickup.Scope,pickup.Actor,out var session)||!ReferenceEquals(session,pickup.Session)||!Native(pickup.Destination)||
           pickup.Destination.Owner!=pickup.Actor||pickup.Destination.ID!=pickup.Hand||pickup.Destination.ContainedEntities.Count!=0)return false;
        _checkingPublicRecovery=true;
        try{return CanReachPublic(pickup.Actor,pickup.Scope.Escrow)&&ReferenceEquals(_publicRecovery,pickup)&&RecoveryOriginal(pickup.Scope,true)&&
            RecoveryOwner(pickup.Scope,pickup.Actor,out session)&&ReferenceEquals(session,pickup.Session)&&Native(pickup.Destination)&&pickup.Destination.ContainedEntities.Count==0;}
        finally{_checkingPublicRecovery=false;}
    }
    private bool AllowsPublicRecoveryTransfer(StationFloatProjectionScope s,EntityUid item,BaseContainer container,bool inserting)
        =>s.Public&&item==s.Rod&&_publicRecovery is {} pickup&&ReferenceEquals(pickup.Scope,s)&&
        ReferenceEquals(container,inserting?pickup.Destination:s.EscrowStorage)&&CheckPublicRecovery(pickup);
    private bool AllowsPublicRecoveryPickup(StationFloatProjectionScope s,EntityUid item,EntityUid actor)
        =>s.Public&&item==s.Rod&&_publicRecovery is {} pickup&&ReferenceEquals(pickup.Scope,s)&&pickup.Actor==actor&&CheckPublicRecovery(pickup);
    private void MarkPublicRecovery(StationFloatProjectionScope s)
    {
        if(!s.Public||!Own(s)||!s.Deposited)return;s.RecoveryReady=true;s.Active=null;
        // No release of originals. The actor marker remains fail-closed until deliberate later native admission.
        if(s.Carrier.IsValid()&&Live(s.Carrier)&&TryComp<PrivateStationFloatCarrierComponent>(s.Carrier,out var carrier)&&ReferenceEquals(carrier,s.CarrierMarker))RemComp<PrivateStationFloatCarrierComponent>(s.Carrier);
    }
    internal bool TryRecoverPublicTexasOriginal(EntityUid actor,EntityUid escrow,Guid generation)
    {
        if(_publicRecovery!=null||!TryComp<PrivateStationFloatEscrowComponent>(escrow,out var marker)||marker.Scope is not {Public:true,Deposited:true} s||s.Generation!=generation||
           !RecoveryOwner(s,actor,out var session)||!RecoveryOriginal(s,true)||!CanReachPublic(actor,escrow))return false;
        // Pre-entry owner may cancel, but a live virtual actor is never an owner physically here.
        if(!s.RecoveryReady)
        {if(s.Avatar.IsValid()||s.PodIdentity.Occupant!=null)return false;MarkPublicRecovery(s);}
        if(!RecoveryOwner(s,actor,out session)||!_hands.TryGetEmptyHand(actor,out var hand)||!_containers.TryGetContainer(actor,hand,out var destination))return false;
        var pickup=new PublicRecoveryPickup(s,actor,session,hand,destination);_publicRecovery=pickup;
        try
        {
            if(!CheckPublicRecovery(pickup))return false;
            return _hands.TryPickup(actor,s.Rod,hand,animate:false)&&In(s.Rod,destination)&&_hands.IsHolding(actor,s.Rod)&&!s.EscrowStorage.Contains(s.Rod);
        }
        finally
        {
            _publicRecovery=null;_checkingPublicRecovery=false;
            // Actual successful custody releases original graph; veto retains exact closed original. If an external
            // exceptional callback moved/destroyed the UID, never infer replacement or retry a forced insertion.
            if(!s.EscrowStorage.Contains(s.Rod))Clear(s);
        }
    }
    private void OnPublicEscrowVerbs(Entity<PublicStationFloatEscrowVenueComponent> ent,ref GetVerbsEvent<InteractionVerb> args)
    {
        if(!args.CanAccess||!args.CanInteract||!args.CanComplexInteract)return;var actor=args.User;var escrow=ent.Owner;
        if(TryComp<PrivateStationFloatEscrowComponent>(escrow,out var marker)&&marker.Scope is {Public:true,Deposited:true} s&&RecoveryOwner(s,actor,out _)&&
           (s.RecoveryReady||!s.Avatar.IsValid()&&s.PodIdentity.Occupant==null))
        {var g=s.Generation;args.Verbs.Add(new InteractionVerb{Text=Loc.GetString("fishing-public-rod-escrow-recover"),DoContactInteraction=false,Act=()=>{if(!TryRecoverPublicTexasOriginal(actor,escrow,g))_publicProjectionPopups.PopupEntity(Loc.GetString("fishing-public-rod-escrow-unavailable"),escrow,actor);}});return;}
        if(marker?.Scope is {Public:true,Deposited:false} pending&&Own(pending)&&pending.Body==actor&&Registered(pending,actor))
        {var g=pending.Generation;args.Verbs.Add(new InteractionVerb{Text=Loc.GetString("fishing-public-rod-escrow-cancel"),DoContactInteraction=false,Act=()=>CancelPublicPreparation(actor,escrow,g)});return;}
        if(TryPreparePublic(actor,escrow,out _))args.Verbs.Add(new InteractionVerb{Text=Loc.GetString("fishing-public-rod-escrow-prepare"),DoContactInteraction=false,Act=()=>
        {if(!TryPreparePublicTexasDeposit(actor,escrow))_publicProjectionPopups.PopupEntity(Loc.GetString("fishing-public-rod-escrow-unavailable"),escrow,actor);}});
    }
    private void CancelPublicPreparation(EntityUid actor,EntityUid escrow,Guid generation)
    {
        if(TryComp<PrivateStationFloatEscrowComponent>(escrow,out var marker)&&marker.Scope is {Public:true,Deposited:false} s&&Own(s)&&s.Generation==generation&&s.Body==actor&&
           Registered(s,actor)&&CanReachPublic(actor,escrow)&&!s.EscrowStorage.Contains(s.Rod))Clear(s);
    }
    private void OnPublicEscrowExamined(Entity<PublicStationFloatEscrowVenueComponent> ent,ref ExaminedEvent args)
    {
        if(!args.IsInDetailsRange)return;
        if(TryComp<PrivateStationFloatEscrowComponent>(ent.Owner,out var marker)&&marker.Scope is {Public:true} s&&Own(s))
        {
            var owner=RecoveryOwner(s,args.Examiner,out _);
            args.PushMarkup(Loc.GetString(owner?s.RecoveryReady?"fishing-public-rod-escrow-ready":s.Deposited?"fishing-public-rod-escrow-locked":"fishing-public-rod-escrow-preparing":"fishing-public-rod-escrow-reserved"));return;
        }
        args.PushMarkup(Loc.GetString(TryPublicVenue(ent.Owner,out var v)&&v.Run.State==BitrunningServerState.Running&&PublicResults.IsCanonicalRunBound(v.Server,v.Run)?
            "fishing-public-rod-escrow-available":"fishing-public-rod-escrow-offline"));
    }
    private void OnPublicCarrierVerbs(Entity<LoneStarLoanerRuntimeComponent> ent,ref GetVerbsEvent<InteractionVerb> args)
    {
        if(!args.CanAccess||!args.CanInteract||!args.CanComplexInteract||!TryPublicCarrierScope(args.User,ent.Owner,out _))return;
        var actor=args.User;var carrier=ent.Owner;args.Verbs.Add(new InteractionVerb{Text=Loc.GetString("fishing-public-rod-escrow-connect"),DoContactInteraction=false,Act=()=>
        {if(!TryBindPublicTexasCarrier(actor,carrier))_publicProjectionPopups.PopupEntity(Loc.GetString("fishing-public-rod-escrow-unavailable"),carrier,actor);}});
    }
    private void OnPublicProjectionRoundChange(GameRunLevelChangedEvent args)
    {
        if(args.New is not (GameRunLevel.PreRoundLobby or GameRunLevel.InRound))return;
        foreach(var s in _publicScopes.Values.ToArray())Clear(s); // native round retirement, not compensation or a new claim
    }
    private void UpdatePublicTexasProjection()
    {
        foreach(var s in _publicScopes.Values.ToArray())
        {
            if(!Live(s.Escrow)){Clear(s);continue;}
            if(s.RecoveryReady)continue;
            if(!s.Deposited)
            {if(!DomainLive(s)||!Registered(s,s.Body)||!EscrowLocation(s))Clear(s);continue;}
            if(!DomainLive(s)||s.Avatar.IsValid()&&!NativeAvatar(s)||!s.Avatar.IsValid()&&s.PodIdentity.Occupant is {} occupant&&occupant!=s.Body)
            {MarkPublicRecovery(s);continue;}
            // Keep the actual native scope/lock until exit; no entitlement revocation unlocks another player's gear.
            if(!RecoveryOriginal(s,true)||!OriginalRig(s,true))s.Uncertain=true;
        }
    }
}
