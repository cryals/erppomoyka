// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using System.Linq;
using System.Numerics;
using System.Security.Cryptography;
using Content.Arcane.Common.Bitrunning.Components;
using Content.Arcane.Server.Achievements.Conditions;
using Content.Arcane.Server.Bitrunning.Components;
using Content.Arcane.Server.Bitrunning.Systems;
using Content.Arcane.Shared.Bitrunning;
using Content.Arcane.Shared.Bitrunning.Components;
using Content.Arcane.Shared.Bitrunning.Prototypes;
using Content.Arcane.Shared.Bitrunning.Systems;
using Content.Arcane.Shared.Fishing;
using Content.Goobstation.Shared.Fishing.Components;
using Content.Goobstation.Shared.Fishing.Events;
using Content.Goobstation.Shared.Fishing.Systems;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.EntityTable;
using Content.Shared.GameTicking;
using Content.Shared.Item;
using Content.Shared.Mind;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Power.EntitySystems;
using Content.Shared.Storage.Components;
using Robust.Shared.Containers;
using Robust.Shared.ContentPack;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Dynamics;
using Robust.Shared.Physics.Events;
using Robust.Shared.Player;

namespace Content.Arcane.Server.Fishing;

// No prototype grants this authority. One original canonical run, and one registered UID
// before startup for every natural native catch of that run (ordinary rental or projected).
[RegisterComponent, UnsavedComponent, Access(typeof(PublicTexasProjectionResultSystem))]
public sealed partial class PublicTexasProjectionRunGateComponent : Component
{
    internal PublicTexasProjectionResultSystem.Gate? Authority;
}
[RegisterComponent, UnsavedComponent, Access(typeof(PublicTexasProjectionResultSystem))]
public sealed partial class PublicTexasProjectionResultComponent : Component
{
    internal PublicTexasProjectionResultSystem.Landing? Ticket;
}
[RegisterComponent, UnsavedComponent, Access(typeof(PublicTexasProjectionResultSystem))]
public sealed partial class PublicTexasProjectionTokenComponent : Component
{
    internal PublicTexasProjectionResultSystem.Gate? Authority;
}

public sealed partial class PublicTexasProjectionResultSystem : EntitySystem
{
    internal const string Domain = "LoneStarLake";
    internal const string MapPath = "/Maps/_Arcane/Bitrun/fishing/lone-star-lake.yml";
    internal const string TokenPrototype = "ArcaneTexasProjectionObjectiveCache";
    private const string MapSha = "E14E9A0177087A5CE77A8DBBA58D2691B7F151CCA4A357181BA841F4C634BEE9";
    private const string RewardPrototype = "CrateBitrunSecureReward";

    [Dependency] private IResourceManager _resources = default!;
    [Dependency] private IPrototypeManager _protos = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedFishingWaterSystem _water = default!;
    [Dependency] private EntityTableSystem _tables=default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedMindSystem _minds = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private ISharedPlayerManager _players = default!;
    [Dependency] private LoneStarLoanerAuthoritySystem _loaners = default!;
    [Dependency] private PrivateStationFloatProjectionSystem _projection = default!;
    [Dependency] private SharedPowerReceiverSystem _power = default!;
    [Dependency] private BitrunningPointsSystem _points=default!;
    [Dependency] private MetaDataSystem _meta=default!;

    internal sealed record Marker(EntityUid Uid, Component Identity, TransformComponent Transform, Vector2 Center);
    internal sealed record Sensor(EntityUid Uid, BitrunningObjectiveDeliveryPointComponent Identity, TransformComponent Transform,
        PhysicsComponent Body, FixturesComponent Fixtures, Fixture Fixture, Vector2 Center);
    internal sealed record Forge(EntityUid Uid, ByteforgeComponent Identity, TransformComponent Transform, EntityUid Map,
        EntityUid Grid, EntityCoordinates At);
    internal sealed record Token(EntityUid Uid, PublicTexasProjectionTokenComponent Marker, BitrunningObjectiveCargoComponent Cargo,
        TransformComponent Transform, PhysicsComponent Body, FixturesComponent Fixtures, Fixture Fixture);
    internal sealed record Owner(EntityUid Avatar, ActorComponent Actor, ICommonSession Player, EntityUid Mind, MindComponent MindIdentity,
        AvatarConnectionComponent Connection, EntityUid Body, EntityUid Pod, NetpodComponent PodIdentity, BaseContainer BodySlot);

    internal sealed record Account(Owner Owner,EntityUid? Uid,BitrunningPointsComponent? Component,uint Before);
    internal sealed record PaidAccount(Account Original,BitrunningPointsComponent Component,uint After);
    internal sealed class Gate(EntityUid server, QuantumServerComponent run, EntityUid map, EntityUid grid, MapComponent mapIdentity,
        MapGridComponent gridIdentity, BitrunningVirtualDomainPrototype definition, Marker spawn, Marker exit, Marker cache,
        Dictionary<EntityUid,Sensor> sensors, Forge forge)
    {
        internal readonly Guid Generation=Guid.NewGuid();
        internal readonly EntityUid Server=server,Map=map,Grid=grid;
        internal readonly QuantumServerComponent Run=run;
        internal readonly TimeSpan Started=run.DomainStartTime;
        internal readonly MapComponent MapIdentity=mapIdentity;
        internal readonly MapGridComponent GridIdentity=gridIdentity;
        internal readonly BitrunningVirtualDomainPrototype Definition=definition;
        internal readonly Marker Spawn=spawn,Exit=exit,Cache=cache;
        internal readonly Dictionary<EntityUid,Sensor> Sensors=sensors;
        internal readonly Forge Forge=forge;
        internal PublicTexasProjectionRunGateComponent? Marker;
        internal Landing? Pending,Advancing;
        internal readonly Dictionary<EntityUid,Landing> Committed=[];
        internal readonly HashSet<EntityUid> ObjectiveFish=[];
        internal bool AdvanceEntered,Failed,Completed,Delivered;
        internal Owner[] CompletionParticipants=[];
        internal Account[] CompletionAccounts=[];
        internal Dictionary<EntityUid,PaidAccount> PaidAccounts=[];
        internal int? ExpectedServerPoints;internal uint? ExpectedNp;
        internal int? CompletionPoints;
        internal EntityUid? ProvisionalToken;
        internal PublicTexasProjectionTokenComponent? TokenMarker;
        internal Token? Token;
        internal Delivery? Delivery;
    }

    internal sealed class Landing(Gate gate,Owner owner,EntityUid rod,EntityUid lure,uint nonce,
        LoneStarLoanerRuntimeComponent issued,StationFloatProjectionObservation? projection,FishingCatchOutcome outcome,
        EntityUid water,FishingSpotComponent spot,FishingWaterProfileComponent profile,FishingWaterProfileComponent registryProfile,EntityCoordinates waterAt,EntityTablePrototype mixedTable,EntityCoordinates lureAt,
        Vector2i tile,MapCoordinates actorAt,Func<bool> authorize)
    {
        internal readonly Guid Key=Guid.NewGuid();
        internal readonly Gate Gate=gate;
        internal readonly Owner Owner=owner;
        internal readonly EntityUid Rod=rod,Lure=lure,Water=water;
        internal readonly uint Nonce=nonce;
        internal readonly LoneStarLoanerRuntimeComponent Issued=issued;
        internal readonly StationFloatProjectionObservation? Projection=projection;
        internal readonly FishingCatchOutcome Outcome=outcome;
        internal readonly FishingSpotComponent Spot=spot;
        internal readonly FishingWaterProfileComponent Profile=profile,RegistryProfile=registryProfile;
        internal readonly EntityCoordinates WaterAt=waterAt;
        internal readonly object FishTable=spot.FishList;
        internal readonly object? MixedTable=spot.MixedCatchTable;
        internal readonly EntityTablePrototype MixedPrototype=mixedTable;
        internal readonly object MixedRoot=mixedTable.Table;
        internal readonly EntityCoordinates LureAt=lureAt;
        internal readonly Vector2i Tile=tile;
        internal readonly MapCoordinates ActorAt=actorAt;
        internal Func<bool>? Authorize=authorize;
        internal EntityUid? Result;
        internal PublicTexasProjectionResultComponent? Marker;
        internal bool Committed,ObjectiveClaimed,AchievementClaimed,VerifiedClaimed;
        internal int? PointsBefore;
    }
    internal sealed class Delivery(Gate gate, Token token, Sensor sensor, int pulseBefore,int pointsBefore,HashSet<EntityUid> priorRewards)
    {
        internal readonly Gate Gate=gate;
        internal readonly Token Token=token;
        internal readonly Sensor Sensor=sensor;
        internal readonly int PulseBefore=pulseBefore,PointsBefore=pointsBefore;
        internal readonly HashSet<EntityUid> PriorRewards=priorRewards;
        internal EntityUid? Reward;
        internal EntityStorageComponent? Storage;
        internal HashSet<EntityUid> Initial=[];
        internal HashSet<EntityUid> Inserted=[];
    }

    private readonly Dictionary<EntityUid,Gate> _runs=[];
    // Exact UIDs stay deny-only evidence even if their runtime marker is removed.
    private readonly HashSet<EntityUid> _resultEvidence=[],_tokenEvidence=[];
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PublicTexasProjectionTokenComponent,MapUidChangedEvent>(OnTokenMapChanged);
        SubscribeLocalEvent<PublicTexasProjectionTokenComponent,MetaFlagRemoveAttemptEvent>(OnTokenFlags);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundReset);
    }
    private void OnRoundReset(RoundRestartCleanupEvent ev)
    {
        _resultEvidence.RemoveWhere(uid=>!Exists(uid));_tokenEvidence.RemoveWhere(uid=>!Exists(uid));
        foreach(var pair in _runs.ToArray())if(!Live(pair.Value.Map))_runs.Remove(pair.Key);
    }
    private void OnTokenMapChanged(Entity<PublicTexasProjectionTokenComponent> ent,ref MapUidChangedEvent args)
    {
        if(ent.Comp.Authority is not {} g||g.Delivered||args.OldMap!=g.Map||args.NewMap==g.Map)return;
        g.Failed=true;if(Live(ent.Owner))QueueDel(ent.Owner);
    }
    private void OnTokenFlags(Entity<PublicTexasProjectionTokenComponent> ent,ref MetaFlagRemoveAttemptEvent args)
    {
        if((args.ToRemove&MetaDataFlags.ExtraTransformEvents)!=0&&ent.Comp.LifeStage<=ComponentLifeStage.Running)
            args.ToRemove&=~MetaDataFlags.ExtraTransformEvents;
    }
    private bool Live(EntityUid e)=>e.IsValid()&&!TerminatingOrDeleted(e)&&!EntityManager.IsQueuedForDeletion(e);
    private bool Here(EntityUid e,Gate g)=>Live(e)&&Transform(e).MapUid==g.Map&&Transform(e).GridUid==g.Grid;
    private bool Definition(BitrunningVirtualDomainPrototype d)=>d.ID==Domain&&d.MapPath.CanonPath==MapPath&&d.IsFishing&&
        d.Cost==0&&d.ServerRewardPoints==1&&d.BitrunningRewardPoints==60&&d.Difficulty==BitrunningDifficulty.Peaceful&&
        d.FishingEnvironmentProfile?.Id==Domain&&d.ObjectiveType==BitrunningObjectiveType.CatchFish&&d.ObjectiveTarget==5&&
        d.RandomServerBonusPoints==0&&d.RandomBitrunningBonusPoints==0&&d.ObjectiveTypePool.Length==0&&d.ObjectiveTargetByType.Count==0&&
        d.SpawnRewardCacheOnObjectiveComplete&&!d.AutoStopOnObjectiveComplete&&!d.IsModular&&!d.HasSecondaryObjectives&&
        d.CompletionLoot.Count==0&&d.RewardLootDifficulty==null&&_protos.TryIndex<BitrunningVirtualDomainPrototype>(Domain,out var actual)&&ReferenceEquals(d,actual);
    private bool RunFields(EntityUid server,QuantumServerComponent run,EntityUid map,EntityUid grid)=>Live(server)&&Live(map)&&Live(grid)&&
        TryComp<QuantumServerComponent>(server,out var exact)&&ReferenceEquals(run,exact)&&run.State==BitrunningServerState.Running&&run.CurrentDomain==Domain&&
        run.DomainMapUid==map&&run.DomainGridUid==grid&&!run.WasRandomizedRun&&run.ObjectiveType==BitrunningObjectiveType.CatchFish&&run.ObjectiveGoal==5&&
        run.HasExplicitCacheMarker&&run.CacheCoordinates==new EntityCoordinates(grid,new Vector2(7.5f,19.5f))&&
        run.SpawnCoordinates==new EntityCoordinates(grid,new Vector2(5.5f,19.5f))&&run.ExitCoordinates==new EntityCoordinates(grid,new Vector2(11.5f,21.5f))&&
        run.CompletionRewardCachePrototype.Id=="BitrunningObjectiveCacheStructure"&&run.RewardCachePrototype.Id==RewardPrototype&&
        HasComp<BitrunningDomainRuntimeComponent>(map)&&Transform(grid).MapUid==map;
    private bool CurrentMarker<T>(Gate g,Marker marker,string id) where T:Component => Here(marker.Uid,g)&&MetaData(marker.Uid).EntityPrototype?.ID==id&&
        TryComp<T>(marker.Uid,out var actual)&&ReferenceEquals(actual,marker.Identity)&&TryComp(marker.Uid,out TransformComponent? tx)&&
        ReferenceEquals(tx,marker.Transform)&&tx.Coordinates==new EntityCoordinates(g.Grid,marker.Center);
    private bool CurrentSensor(Gate g,Sensor s)=>Here(s.Uid,g)&&MetaData(s.Uid).EntityPrototype?.ID=="BitrunningObjectiveCacheDeliveryPointMarker"&&
        TryComp<BitrunningObjectiveDeliveryPointComponent>(s.Uid,out var marker)&&ReferenceEquals(marker,s.Identity)&&
        TryComp(s.Uid,out TransformComponent? tx)&&ReferenceEquals(tx,s.Transform)&&tx.Coordinates==new EntityCoordinates(g.Grid,s.Center)&&
        TryComp<PhysicsComponent>(s.Uid,out var body)&&ReferenceEquals(body,s.Body)&&body.BodyType==BodyType.Static&&
        TryComp<FixturesComponent>(s.Uid,out var fixtures)&&ReferenceEquals(fixtures,s.Fixtures)&&fixtures.Fixtures.TryGetValue("sensor",out var fixture)&&ReferenceEquals(fixture,s.Fixture);
    private bool CurrentForge(Gate g,bool powered)=>Live(g.Forge.Uid)&&g.Run.LinkedByteforge==g.Forge.Uid&&TryComp<ByteforgeComponent>(g.Forge.Uid,out var forge)&&
        ReferenceEquals(forge,g.Forge.Identity)&&forge.LinkedServer==g.Server&&TryComp(g.Forge.Uid,out TransformComponent? tx)&&ReferenceEquals(tx,g.Forge.Transform)&&
        tx.MapUid==g.Forge.Map&&tx.GridUid==g.Forge.Grid&&tx.Coordinates==g.Forge.At&&Transform(g.Server).MapUid==g.Forge.Map&&Transform(g.Server).GridUid==g.Forge.Grid&&g.Forge.Map!=g.Map&&(!powered||_power.IsPowered(g.Forge.Uid));
    private bool Registered(Gate g)=>_runs.TryGetValue(g.Server,out var actual)&&ReferenceEquals(actual,g)&&RunFields(g.Server,g.Run,g.Map,g.Grid)&&
        g.Run.DomainStartTime==g.Started&&Definition(g.Definition)&&TryComp<MapComponent>(g.Map,out var map)&&ReferenceEquals(map,g.MapIdentity)&&
        TryComp<MapGridComponent>(g.Grid,out var grid)&&ReferenceEquals(grid,g.GridIdentity)&&TryComp<PublicTexasProjectionRunGateComponent>(g.Map,out var m)&&
        ReferenceEquals(m,g.Marker)&&ReferenceEquals(m.Authority,g)&&CurrentMarker<BitrunningAvatarSpawnMarkerComponent>(g,g.Spawn,"BitrunningAvatarSpawnMarker")&&
        CurrentMarker<BitrunningExitMarkerComponent>(g,g.Exit,"BitrunningExitMarker")&&CurrentMarker<BitrunningRewardCacheSpawnMarkerComponent>(g,g.Cache,"BitrunningRewardCacheSpawnMarker")&&
        g.Sensors.Count==2&&g.Sensors.Values.All(s=>CurrentSensor(g,s))&&CurrentForge(g,false);

    // Called only by native canonical boot at a functional station venue, before any admission.
    // Unbound ordinary Texas still uses the original published route unchanged.
    internal bool TryBindCanonicalRun(EntityUid server,QuantumServerComponent run)
    {
        if(run.DomainMapUid is not {} map||run.DomainGridUid is not {} grid||!RunFields(server,run,map,grid)||run.ActiveConnections.Count!=0||run.ObjectivePoints!=0||run.ObjectiveCompleted||run.CompletionLootDelivered||
            HasComp<PublicTexasProjectionRunGateComponent>(map)||!TryComp<MapComponent>(map,out var mi)||!TryComp<MapGridComponent>(grid,out var gi)||
            !_protos.TryIndex<BitrunningVirtualDomainPrototype>(Domain,out var definition)||!Definition(definition)||_resources.UserData.Exists(definition.MapPath)||
            run.LinkedByteforge is not {} forgeUid||!Live(forgeUid)||!TryComp<ByteforgeComponent>(forgeUid,out var forgeComp)||!TryComp(forgeUid,out TransformComponent? forgeTx)||forgeTx.MapUid is not {} fm||forgeTx.GridUid is not {} fg||!_resources.TryContentFileRead(definition.MapPath,out var stream))return false;
        using(stream)if(Convert.ToHexString(SHA256.HashData(stream))!=MapSha)return false;
        if(_runs.TryGetValue(server,out var previous)&&Live(previous.Map))return false;
        // Scan actual native original markers, not coordinates invented by a caller.
        Marker? Find<T>(Vector2 center,string proto)where T:Component
        {
            Marker? result=null;var q=AllEntityQuery<T,TransformComponent>();while(q.MoveNext(out var uid,out var comp,out var tx))
            {if(tx.MapUid!=map)continue;if(result!=null||!Live(uid)||tx.GridUid!=grid||tx.Coordinates!=new EntityCoordinates(grid,center)||MetaData(uid).EntityPrototype?.ID!=proto)return null;result=new(uid,comp,tx,center);}return result;
        }
        var spawn=Find<BitrunningAvatarSpawnMarkerComponent>(new(5.5f,19.5f),"BitrunningAvatarSpawnMarker");var exit=Find<BitrunningExitMarkerComponent>(new(11.5f,21.5f),"BitrunningExitMarker");var cache=Find<BitrunningRewardCacheSpawnMarkerComponent>(new(7.5f,19.5f),"BitrunningRewardCacheSpawnMarker");
        if(spawn==null||exit==null||cache==null)return false;
        Dictionary<EntityUid,Sensor> sensors=[];HashSet<Vector2> expected=[new(5.5f,21.5f),new(6.5f,21.5f)];
        var sq=AllEntityQuery<BitrunningObjectiveDeliveryPointComponent,TransformComponent>();while(sq.MoveNext(out var uid,out var marker,out var tx))
        {if(tx.MapUid!=map)continue;if(!expected.Remove(tx.Coordinates.Position)||!TryComp<PhysicsComponent>(uid,out var body)||!TryComp<FixturesComponent>(uid,out var fixtures)||!fixtures.Fixtures.TryGetValue("sensor",out var fixture))return false;sensors.Add(uid,new(uid,marker,tx,body,fixtures,fixture,tx.Coordinates.Position));}
        var g=new Gate(server,run,map,grid,mi,gi,definition,spawn,exit,cache,sensors,new(forgeUid,forgeComp,forgeTx,fm,fg,forgeTx.Coordinates));
        if(expected.Count!=0||sensors.Count!=2||!sensors.Values.All(s=>CurrentSensor(g,s))||!CurrentForge(g,true))return false;
        // No preexisting live cargo after native objective cleanup. A shadow UID cannot be a new token.
        var cargo=AllEntityQuery<BitrunningObjectiveCargoComponent,TransformComponent>();while(cargo.MoveNext(out var uid,out _,out var tx))if(tx.MapUid==map&&Live(uid))return false;
        _runs[server]=g;var scope=AddComp<PublicTexasProjectionRunGateComponent>(map);scope.Authority=g;g.Marker=scope;
        if(Registered(g))return true;
        g.Failed=true;return false; // marker persists: no public or generic fallback on uncertainty
    }

    internal bool IsCanonicalRunBound(EntityUid server,QuantumServerComponent run)=>_runs.TryGetValue(server,out var g)&&ReferenceEquals(g.Run,run)&&Registered(g)&&!g.Failed;
    internal bool IsProtectedRun(QuantumServerComponent run)=>run.DomainMapUid is {} map&&(_runs.Values.Any(g=>ReferenceEquals(g.Run,run)&&g.Map==map)||HasComp<PublicTexasProjectionRunGateComponent>(map));
    private bool ProtectedMap(EntityUid map)=>HasComp<PublicTexasProjectionRunGateComponent>(map)||_runs.Values.Any(g=>g.Map==map);
    internal bool IsProtectedEntity(EntityUid uid)=>_resultEvidence.Contains(uid)||_tokenEvidence.Contains(uid)||HasComp<PublicTexasProjectionResultComponent>(uid)||HasComp<PublicTexasProjectionTokenComponent>(uid)||
        (TryComp(uid,out MetaDataComponent? metadata)&&metadata.EntityPrototype?.ID==TokenPrototype)||
        (TryComp(uid,out TransformComponent? tx)&&tx.MapUid is {} map&&ProtectedMap(map));
    internal bool HasTypedResult(EntityUid uid)=>_resultEvidence.Contains(uid)||HasComp<PublicTexasProjectionResultComponent>(uid);
    internal bool IsRunForActor(EntityUid actor)=>TryComp(actor,out TransformComponent? tx)&&tx.MapUid is {} map&&ProtectedMap(map);

    internal bool CanCast(EntityUid actor)=>TryComp<AvatarConnectionComponent>(actor,out var c)&&c.Server is {} server&&_runs.TryGetValue(server,out var g)&&Registered(g)&&!g.Failed&&CaptureOwner(g,actor,out _);

    private bool CaptureOwner(Gate g,EntityUid avatar,out Owner owner)
    {
        owner=default!;if(!Here(avatar,g)||!g.Run.ActiveConnections.Contains(avatar)||!TryComp<ActorComponent>(avatar,out var actor)||
            actor.PlayerSession.Status is not(SessionStatus.Connected or SessionStatus.InGame)||actor.PlayerSession.AttachedEntity!=avatar||actor.PlayerSession.UserId.UserId==Guid.Empty||
            !_players.TryGetSessionById(actor.PlayerSession.UserId,out var session)||!ReferenceEquals(session,actor.PlayerSession)||
            !TryComp<AvatarConnectionComponent>(avatar,out var connection)||connection.Disconnecting||connection.Server!=g.Server||connection.OriginalBody is not {} body||connection.Netpod is not {} pod||connection.RunnerMind is not {} mind||
            !Live(body)||!Live(pod)||!TryComp<NetpodComponent>(pod,out var podComp)||podComp.LinkedServer!=g.Server||podComp.Avatar!=avatar||podComp.Occupant!=body||!podComp.DeployedAvatar||
            !TryComp<NetpodContainerComponent>(pod,out var slot)||!_containers.TryGetContainer(pod,"netpod-body",out var registered)||registered is not ContainerSlot bodySlot||
            !ReferenceEquals(bodySlot,slot.BodyContainer)||bodySlot.Owner!=pod||bodySlot.ContainedEntity!=body||
            !_containers.TryGetContainingContainer(body,out var actual)||!ReferenceEquals(actual,bodySlot)||Transform(body).ParentUid!=pod||
            !_minds.TryGetMind(avatar,out var avatarMind,out var mindComp)||avatarMind!=mind||mindComp.OwnedEntity!=avatar||mindComp.IsVisitingEntity||
            !_minds.TryGetMind(actor.PlayerSession.UserId,out var accountMind,out var accountComp)||accountMind!=mind||!ReferenceEquals(accountComp,mindComp))return false;
        owner=new(avatar,actor,actor.PlayerSession,mind,mindComp,connection,body,pod,podComp,bodySlot);return true;
    }
    private bool OwnerCurrent(Gate g,Owner a)=>CaptureOwner(g,a.Avatar,out var actual)&&actual==a;
    private bool PhysicalOrigin(Landing t)=>Registered(t.Gate)&&!t.Gate.Failed&&OwnerCurrent(t.Gate,t.Owner)&&Here(t.Rod,t.Gate)&&
        TryComp<LoneStarLoanerRuntimeComponent>(t.Rod,out var issued)&&ReferenceEquals(issued,t.Issued)&&issued.Server==t.Gate.Server&&issued.Map==t.Gate.Map&&issued.Grid==t.Gate.Grid&&
        _hands.TryGetActiveItem(t.Owner.Avatar,out var active)&&active==t.Rod&&_loaners.CanUse(t.Owner.Avatar,t.Rod)&&
        _transform.GetMapCoordinates(t.Owner.Avatar)==t.ActorAt&&_map.TileIndicesFor(t.Gate.Grid,t.Gate.GridIdentity,t.LureAt)==t.Tile&&
        _water.TryGetWater((t.Gate.Grid,t.Gate.GridIdentity),t.Tile,out var water,out var registryProfile)&&water==t.Water&&ReferenceEquals(registryProfile,t.RegistryProfile)&&registryProfile.ExternalCycle&&
        Here(t.Water,t.Gate)&&Transform(t.Water).ParentUid==t.Gate.Grid&&Transform(t.Water).Anchored&&Transform(t.Water).Coordinates==t.WaterAt&&
        TryComp<FishingWaterProfileComponent>(t.Water,out var liveProfile)&&ReferenceEquals(liveProfile,t.Profile)&&liveProfile.ExternalCycle&&
        TryComp<FishingSpotComponent>(t.Water,out var spot)&&ReferenceEquals(spot,t.Spot)&&spot.ZoneWater&&
        (MetaData(t.Water).EntityPrototype?.ID is "ArcaneLoneStarCoveFishingWater" or "ArcaneLoneStarDamFishingWater")&&
        ReferenceEquals(spot.FishList,t.FishTable)&&Equals(spot.MixedCatchTable,t.MixedTable)&&CurrentSelected(t)&&
        (t.Projection is {} p?_projection.IsPublicProjection(p):!_projection.HasCarrierEvidence(t.Rod)&&!_projection.RequiresPersonalProjection(t.Owner.Avatar));

    private bool CurrentSelected(Landing t)
    {
        if(t.Spot.MixedCatchTable is not {} id||id.Id!=(MetaData(t.Water).EntityPrototype?.ID=="ArcaneLoneStarCoveFishingWater"?"ArcaneLoneStarCoveMixedCatchTable":"ArcaneLoneStarDamMixedCatchTable")||
            !_protos.TryIndex(id,out EntityTablePrototype? table)||!ReferenceEquals(table,t.MixedPrototype)||!ReferenceEquals(table.Table,t.MixedRoot)||
            !_tables.ListSpawns(table.Table).Any(entry=>entry.Item1==t.Outcome.Prototype)||!_protos.TryIndex(t.Outcome.Prototype,out EntityPrototype? prototype)||!prototype.TryComp<ItemComponent>(out _,Factory))return false;
        return t.Outcome.Kind==FishingCatchKind.Fish?prototype.TryComp<FishComponent>(out _,Factory)&&_tables.ListSpawns(t.Spot.FishList).Any(entry=>entry.Item1==t.Outcome.Prototype):
            !prototype.TryComp<FishComponent>(out _,Factory)&&(t.Outcome.Prototype.Id is "FoodPacketChocolateTrash" or "FoodPacketBoritosTrash" or "FoodTinBeansTrash" or "Bucket" or "ScrapPAI");
    }

    internal bool TryBeginLanding(EntityUid actor,EntityUid rod,EntityUid lure,uint nonce,in StationFloatProjectionObservation? projection,
        FishingCatchOutcome outcome,Entity<FishingSpotComponent> water,EntityCoordinates lureAt,Vector2i tile,MapCoordinates actorAt,Func<bool> authorize,out Landing t)
    {
        t=default!;if(nonce==0||!TryComp<AvatarConnectionComponent>(actor,out var connection)||connection.Server is not {} server||!_runs.TryGetValue(server,out var g)||!Registered(g)||g.Failed||g.Pending!=null||
            !CaptureOwner(g,actor,out var owner)||!Here(rod,g)||!Here(lure,g)||!TryComp<LoneStarLoanerRuntimeComponent>(rod,out var issued)||
            !TryComp<FishingRodComponent>(rod,out var rodComp)||rodComp.FishingLure!=lure||!TryComp<FishingLureComponent>(lure,out var lureComp)||!lureComp.ExternalCycle||lureComp.Fisher!=actor||lureComp.FishingRod!=rod||lureComp.AttachedEntity!=null||
            !TryComp<FishingWaterProfileComponent>(water.Owner,out var profile)||!profile.ExternalCycle||
            !_water.TryGetWater((g.Grid,g.GridIdentity),tile,out var registeredWater,out var registryProfile)||registeredWater!=water.Owner||registryProfile is null||!registryProfile.ExternalCycle||
            !Here(water.Owner,g)||!Transform(water.Owner).Anchored||Transform(water.Owner).ParentUid!=g.Grid||
            water.Comp.MixedCatchTable is not {} tableId||!_protos.TryIndex(tableId,out EntityTablePrototype? mixedTable)||outcome.Kind is not(FishingCatchKind.Fish or FishingCatchKind.Junk))return false;
        var candidate=new Landing(g,owner,rod,lure,nonce,issued,projection,outcome,water.Owner,water.Comp,profile,registryProfile,Transform(water.Owner).Coordinates,mixedTable,lureAt,tile,actorAt,authorize);
        if(!authorize()||!PhysicalOrigin(candidate))return false;
        g.Pending=candidate;t=candidate;return true;
    }
    private bool Pending(Landing t)=>ReferenceEquals(t.Gate.Pending,t)&&!t.Committed&&PhysicalOrigin(t)&&t.Authorize?.Invoke()==true;
    internal bool StageBeforeStartup(Landing t,EntityUid result)
    {
        if(t.Result!=null||!Pending(t)||!_resultEvidence.Add(result))return false;t.Result=result;
        if(!Live(result)||!TryComp(result,out MetaDataComponent? meta)||meta.EntityLifeStage!=EntityLifeStage.PreInit||meta.EntityPrototype?.ID!=t.Outcome.Prototype.Id||
            !TryComp(result,out TransformComponent? tx)||tx.ParentUid.IsValid()||tx.MapUid!=null||tx.GridUid!=null||!HasComp<ItemComponent>(result)||
            HasComp<FishComponent>(result)!=(t.Outcome.Kind==FishingCatchKind.Fish)||HasComp<PublicTexasProjectionResultComponent>(result))return false;
        var marker=AddComp<PublicTexasProjectionResultComponent>(result);marker.Ticket=t;t.Marker=marker;
        return Pending(t)&&TryComp<PublicTexasProjectionResultComponent>(result,out var exact)&&ReferenceEquals(exact,marker)&&ReferenceEquals(exact.Ticket,t);
    }
    private bool MarkerCurrent(Landing t,EntityUid result)=>t.Result==result&&Live(result)&&TryComp<PublicTexasProjectionResultComponent>(result,out var m)&&ReferenceEquals(m,t.Marker)&&ReferenceEquals(m.Ticket,t)&&
        MetaData(result).EntityPrototype?.ID==t.Outcome.Prototype.Id&&HasComp<ItemComponent>(result)&&HasComp<FishComponent>(result)==(t.Outcome.Kind==FishingCatchKind.Fish);
    internal bool IsPending(EntityUid result,in StationFloatProjectionObservation p,EntityUid lure,uint nonce,EntProtoId prototype)=>
        TryComp<PublicTexasProjectionResultComponent>(result,out var marker)&&marker.Ticket is {} ticket&&ticket.Projection is {} original&&original==p&&ticket.Lure==lure&&ticket.Nonce==nonce&&ticket.Outcome.Prototype==prototype&&Pending(ticket)&&MarkerCurrent(ticket,result)&&Here(result,ticket.Gate);
    internal bool CommitLanding(Landing t,EntityUid result,Func<EntityUid,bool>? commitProjection)
    {
        if(!Pending(t)||!MarkerCurrent(t,result)||!Here(result,t.Gate)||!TryComp<FishingRodComponent>(t.Rod,out var rod)||rod.FishingLure!=null||
            (t.Projection!=null&&(commitProjection==null||!commitProjection(result)))||!Pending(t)||!MarkerCurrent(t,result)||!Here(result,t.Gate)||!t.Gate.Committed.TryAdd(result,t))return false;
        t.Committed=true;t.Authorize=null;t.Gate.Pending=null;return true;
    }
    internal void RetireLanding(Landing t)
    {if(ReferenceEquals(t.Gate.Pending,t))t.Gate.Pending=null;t.Authorize=null;}
    private bool Committed(Landing t)=>t.Committed&&t.Result is {} result&&t.Gate.Committed.TryGetValue(result,out var original)&&ReferenceEquals(original,t)&&MarkerCurrent(t,result)&&Here(result,t.Gate)&&Registered(t.Gate)&&!t.Gate.Failed&&OwnerCurrent(t.Gate,t.Owner);

    // Independent typed claims. The generic FishCaughtEvent is always denied for these UIDs,
    // including the pre-start marker and replays after this receipt leaves the map.
    internal bool TryClaimAchievement(Landing t)
    {if(t.AchievementClaimed||t.Outcome.Kind!=FishingCatchKind.Fish||!Committed(t))return false;t.AchievementClaimed=true;return true;}
    internal bool TryClaimVerified(Landing t,EntityUid fish,EntityUid actor,EntityUid rod,EntityUid lure,uint nonce,EntProtoId prototype)
    {if(t.VerifiedClaimed||t.Outcome.Kind!=FishingCatchKind.Fish||t.Result!=fish||t.Owner.Avatar!=actor||t.Rod!=rod||t.Lure!=lure||t.Nonce!=nonce||t.Outcome.Prototype!=prototype||!Committed(t))return false;t.VerifiedClaimed=true;return true;}
    internal void DispatchCommitted(Landing t)
    {
        if(!Committed(t)||t.Outcome.Kind!=FishingCatchKind.Fish)return;
        EntityManager.System<BitrunningObjectiveSystem>().ObservePublicTexasNativeFish(t);
        EntityManager.System<FishCaughtConditionSystem>().ObservePublicTexasNativeFish(t);
    }
    internal bool TryAdvanceObjective(Landing t)
    {
        var g=t.Gate;if(t.ObjectiveClaimed||!Committed(t)||t.Outcome.Kind!=FishingCatchKind.Fish||t.Result is not {} result)return false;
        t.ObjectiveClaimed=true;
        if(g.Run.ObjectiveCompleted||g.Run.ObjectivePoints>=5)return false; // sixth is a real fish, never a second payout
        if(g.Advancing!=null||g.Run.ObjectivePoints!=g.ObjectiveFish.Count||!g.ObjectiveFish.Add(result)){g.Failed=true;return false;}
        if(HasComp<BitrunningFishObjectiveCreditedComponent>(result)){g.Failed=true;return false;}
        var credited=AddComp<BitrunningFishObjectiveCreditedComponent>(result);
        if(!Committed(t)||!TryComp<BitrunningFishObjectiveCreditedComponent>(result,out var exact)||!ReferenceEquals(credited,exact)){g.Failed=true;return false;}
        var before=g.Run.ObjectivePoints;t.PointsBefore=before;g.Advancing=t;g.AdvanceEntered=false;
        try
        {
            EntityManager.System<QuantumServerSystem>().AddObjectiveProgress(g.Server,1);
            var ok=g.AdvanceEntered&&g.Run.ObjectivePoints==before+1&&(before!=4||g.Completed&&g.Run.ObjectiveCompleted&&g.Token!=null);
            if(!ok)g.Failed=true;
            return ok;
        }
        finally{g.Advancing=null;g.AdvanceEntered=false;}
    }
    internal bool TryEnterNativeAdvance(EntityUid server,QuantumServerComponent run,int points)
    {
        if(!_runs.TryGetValue(server,out var g)||!ReferenceEquals(g.Run,run)||g.Advancing is not {} t||g.AdvanceEntered||points!=1||!Committed(t)||t.PointsBefore!=run.ObjectivePoints||g.ObjectiveFish.Count!=run.ObjectivePoints+1)return false;
        g.AdvanceEntered=true;return true;
    }
    internal bool WantsTypedCompletion(EntityUid server,QuantumServerComponent run)=>_runs.TryGetValue(server,out var g)&&ReferenceEquals(g.Run,run)&&g.AdvanceEntered&&g.Advancing is {} t&&t.PointsBefore==4&&run.ObjectivePoints==5&&g.ObjectiveFish.Count==5&&Committed(t)&&!g.Completed;
    internal bool TryStageNativeCompletion(EntityUid server,QuantumServerComponent run)
    {
        if(!WantsTypedCompletion(server,run)||!_runs.TryGetValue(server,out var g)||g.Token!=null||g.ProvisionalToken!=null||!CurrentForge(g,false)||run.ObjectiveCompleted)return false;
        var owners=new List<Owner>();foreach(var avatar in run.ActiveConnections){if(!CaptureOwner(g,avatar,out var owner))return false;owners.Add(owner);}
        if(owners.Count==0||owners.Select(a=>a.Body).Distinct().Count()!=owners.Count||owners.Select(a=>a.Mind).Distinct().Count()!=owners.Count)return false;
        g.CompletionParticipants=owners.ToArray();
        g.CompletionAccounts=owners.Select(a=>{var account=_points.GetPointComp(a.Body);return new Account(a,account?.Owner,account?.Comp,account?.Comp?.Points??0u);}).ToArray();
        if(g.CompletionAccounts.Where(a=>a.Uid!=null).Select(a=>a.Uid).Distinct().Count()!=g.CompletionAccounts.Count(a=>a.Uid!=null)||!g.CompletionAccounts.All(AccountBefore))return false;
        EntityUid? provisional=null;bool committed=false;
        try
        {
            provisional=EntityManager.CreateEntityUninitialized(TokenPrototype);g.ProvisionalToken=provisional;
            if(!_tokenEvidence.Add(provisional.Value))return false;
            var uid=provisional.Value;if(!WantsTypedCompletion(server,run)||!Live(uid)||!TryComp(uid,out MetaDataComponent? meta)||meta.EntityLifeStage!=EntityLifeStage.PreInit||meta.EntityPrototype?.ID!=TokenPrototype||
                !TryComp<BitrunningObjectiveCargoComponent>(uid,out var cargo)||!TryComp(uid,out TransformComponent? tx)||tx.ParentUid.IsValid()||tx.MapUid!=null)return false;
            var marker=AddComp<PublicTexasProjectionTokenComponent>(uid);marker.Authority=g;g.TokenMarker=marker;_meta.AddFlag(uid,MetaDataFlags.ExtraTransformEvents);
            _transform.SetCoordinates(uid,tx,new EntityCoordinates(g.Grid,g.Cache.Center),rotation:Angle.Zero,unanchor:false);
            if(!WantsTypedCompletion(server,run)||!Here(uid,g)||!ReferenceEquals(Comp<PublicTexasProjectionTokenComponent>(uid),marker))return false;
            EntityManager.InitializeAndStartEntity(uid,g.MapIdentity.MapId);
            if(!WantsTypedCompletion(server,run)||!Here(uid,g)||!TryComp<PhysicsComponent>(uid,out var body)||!TryComp<FixturesComponent>(uid,out var fixtures)||!fixtures.Fixtures.TryGetValue("fix1",out var fixture))return false;
            var token=new Token(uid,marker,cargo,tx,body,fixtures,fixture);if(!TokenCurrent(g,token,false)||tx.Coordinates!=new EntityCoordinates(g.Grid,g.Cache.Center)||!NativeParticipantsCurrent(g))return false;
            g.Token=token;committed=true;return true;
        }
        finally{if(!committed){g.Failed=true;if(provisional is {} uid&&Live(uid))QueueDel(uid);}}
    }
    private bool TokenCurrent(Gate g,Token t,bool marked)=>Here(t.Uid,g)&&MetaData(t.Uid).EntityPrototype?.ID==TokenPrototype&&
        TryComp<PublicTexasProjectionTokenComponent>(t.Uid,out var marker)&&ReferenceEquals(marker,t.Marker)&&ReferenceEquals(marker.Authority,g)&&(MetaData(t.Uid).Flags&MetaDataFlags.ExtraTransformEvents)!=0&&
        TryComp<BitrunningObjectiveCargoComponent>(t.Uid,out var cargo)&&ReferenceEquals(cargo,t.Cargo)&&HasComp<BitrunningDeliveredObjectiveCargoComponent>(t.Uid)==marked&&
        TryComp(t.Uid,out TransformComponent? tx)&&ReferenceEquals(tx,t.Transform)&&!tx.Anchored&&TryComp<PhysicsComponent>(t.Uid,out var body)&&ReferenceEquals(body,t.Body)&&body.BodyType==BodyType.Dynamic&&
        TryComp<FixturesComponent>(t.Uid,out var fixtures)&&ReferenceEquals(fixtures,t.Fixtures)&&fixtures.Fixtures.TryGetValue("fix1",out var fixture)&&ReferenceEquals(fixture,t.Fixture)&&HasComp<PullableComponent>(t.Uid)&&!HasComp<EntityStorageComponent>(t.Uid);
    private bool NativeParticipantsCurrent(Gate g)=>g.CompletionParticipants.Length>0&&g.Run.ActiveConnections.SetEquals(g.CompletionParticipants.Select(a=>a.Avatar))&&g.CompletionParticipants.All(a=>OwnerCurrent(g,a));
    private bool AccountBefore(Account a)
    {
        var actual=_points.GetPointComp(a.Owner.Body);
        return actual?.Owner==a.Uid&&ReferenceEquals(actual?.Comp,a.Component)&&(actual?.Comp?.Points??0u)==a.Before&&(a.Uid==null||Live(a.Uid.Value));
    }
    private bool PaidCurrent(PaidAccount a)
    {
        var actual=_points.GetPointComp(a.Original.Owner.Body);
        return actual?.Owner==a.Original.Uid&&ReferenceEquals(actual?.Comp,a.Component)&&a.Component.Points==a.After;
    }
    internal bool CanAwardNativeCompletion(EntityUid server,QuantumServerComponent run)=>_runs.TryGetValue(server,out var g)&&ReferenceEquals(g.Run,run)&&g.AdvanceEntered&&g.Advancing!=null&&!g.Failed&&g.Token is {} token&&TokenCurrent(g,token,false)&&Registered(g)&&NativeParticipantsCurrent(g)&&g.CompletionAccounts.All(AccountBefore);
    internal bool PrepareNativeScoring(EntityUid server,QuantumServerComponent run,int serverReward,uint npReward)
    {
        if(!CanAwardNativeCompletion(server,run)||!_runs.TryGetValue(server,out var g)||g.ExpectedServerPoints!=null||serverReward<0||run.Points<0||serverReward>int.MaxValue-run.Points||g.CompletionAccounts.Any(a=>a.Uid!=null&&npReward>uint.MaxValue-a.Before))return false;
        g.ExpectedServerPoints=run.Points+serverReward;g.ExpectedNp=npReward;return true;
    }
    // Same native points API and reward multiplier as unbound Texas. Exact existing account
    // identities are frozen before token startup; no duplicated body/account, no replay after failure.
    internal bool TryAwardNativeParticipants(EntityUid server,QuantumServerComponent run,uint reward,out Dictionary<EntityUid,uint> credited)
    {
        credited=[];if(!_runs.TryGetValue(server,out var g)||!ReferenceEquals(g.Run,run)||g.Failed||g.ExpectedNp!=reward||g.ExpectedServerPoints!=run.Points||!Registered(g)||!NativeParticipantsCurrent(g)||g.PaidAccounts.Count!=0)return false;
        foreach(var a in g.CompletionAccounts)
        {
            if(!Registered(g)||!NativeParticipantsCurrent(g)||g.PaidAccounts.Values.Any(p=>!PaidCurrent(p))||!AccountBefore(a)){g.Failed=true;return false;}
            if(a.Uid is not {} accountUid||reward==0)continue;
            if(!_points.AddPoints((accountUid,a.Component),reward)){g.Failed=true;return false;}
            var actual=_points.GetPointComp(a.Owner.Body);
            if(actual?.Owner!=accountUid||actual?.Comp is not {} points||a.Component!=null&&!ReferenceEquals(a.Component,points)||points.Points!=a.Before+reward||
                !g.PaidAccounts.TryAdd(accountUid,new(a,points,points.Points))){g.Failed=true;return false;}
            credited.Add(a.Owner.Body,reward);
        }
        if(!Registered(g)||!NativeParticipantsCurrent(g)||g.PaidAccounts.Values.Any(p=>!PaidCurrent(p))){g.Failed=true;return false;}
        return true;
    }
    internal bool ObserveNativeCompletion(EntityUid server,QuantumServerComponent run)
    {
        if(!_runs.TryGetValue(server,out var g)||!ReferenceEquals(g.Run,run)||!g.AdvanceEntered||g.Advancing==null||g.Failed||g.Completed||g.Token is not {} token||!Registered(g)||!TokenCurrent(g,token,false)||!run.ObjectiveCompleted||run.ObjectivePoints!=5||g.ObjectiveFish.Count!=5||g.ExpectedServerPoints!=run.Points||!NativeParticipantsCurrent(g)||g.PaidAccounts.Values.Any(p=>!PaidCurrent(p)))return false;
        g.Completed=true;g.CompletionPoints=run.Points;return true;
    }

    internal bool TryReserveDelivery(EntityUid server,EntityUid sensor,in StartCollideEvent collision,out Delivery ticket)
    {
        ticket=default!;if(!_runs.TryGetValue(server,out var g)||!Registered(g)||g.Failed||!g.Completed||g.Delivered||g.Delivery!=null||g.Advancing!=null||g.Run.CompletionLootDelivered||g.Run.ObjectivePoints!=5||!g.Run.ObjectiveCompleted||g.CompletionPoints!=g.Run.Points||g.Token is not {} token||!TokenCurrent(g,token,false)||
            !g.Sensors.TryGetValue(sensor,out var s)||!CurrentSensor(g,s)||!CurrentForge(g,true)||!g.Run.ActiveConnections.Any(a=>CaptureOwner(g,a,out _))||
            collision.OurEntity!=s.Uid||collision.OtherEntity!=token.Uid||collision.OurFixtureId!="sensor"||collision.OtherFixtureId!="fix1"||!ReferenceEquals(collision.OurBody,s.Body)||!ReferenceEquals(collision.OtherBody,token.Body)||!ReferenceEquals(collision.OurFixture,s.Fixture)||!ReferenceEquals(collision.OtherFixture,token.Fixture))return false;
        HashSet<EntityUid> prior=[];var q=AllEntityQuery<MetaDataComponent,TransformComponent>();while(q.MoveNext(out var uid,out var meta,out var tx))if(tx.MapUid==g.Forge.Map&&tx.GridUid==g.Forge.Grid&&meta.EntityPrototype?.ID==RewardPrototype)prior.Add(uid);
        ticket=new(g,token,s,g.Forge.Identity.VisualPulseSerial,g.Run.Points,prior);g.Delivery=ticket;return true;
    }
    internal bool CurrentDelivery(Delivery t,bool marked=false)=>Registered(t.Gate)&&!t.Gate.Failed&&t.Gate.Completed&&!t.Gate.Delivered&&ReferenceEquals(t.Gate.Delivery,t)&&
        t.Gate.Run.ObjectiveCompleted&&t.Gate.Run.ObjectivePoints==5&&!t.Gate.Run.CompletionLootDelivered&&t.Gate.Run.Points==t.PointsBefore&&
        t.Gate.Forge.Identity.VisualPulseSerial==t.PulseBefore&&CurrentForge(t.Gate,true)&&CurrentSensor(t.Gate,t.Sensor)&&TokenCurrent(t.Gate,t.Token,marked)&&
        t.Gate.Run.ActiveConnections.Any(a=>CaptureOwner(t.Gate,a,out _));
    internal bool CaptureReward(Delivery t,EntityUid reward)
    {
        if(t.Reward!=null||!CurrentDelivery(t))return false;t.Reward=reward;
        if(!Live(reward)||t.PriorRewards.Contains(reward)||MetaData(reward).EntityPrototype?.ID!=RewardPrototype||Transform(reward).Coordinates!=t.Gate.Forge.At||
            Transform(reward).MapUid!=t.Gate.Forge.Map||Transform(reward).GridUid!=t.Gate.Forge.Grid||!TryComp<EntityStorageComponent>(reward,out var storage)||!CurrentDelivery(t))return false;
        t.Storage=storage;t.Initial=storage.Contents.ContainedEntities.ToHashSet();return CurrentReward(t,false,false);
    }
    internal bool CurrentReward(Delivery t,bool marked,bool filled)=>CurrentDelivery(t,marked)&&t.Reward is {} reward&&Live(reward)&&MetaData(reward).EntityPrototype?.ID==RewardPrototype&&
        Transform(reward).Coordinates==t.Gate.Forge.At&&Transform(reward).MapUid==t.Gate.Forge.Map&&Transform(reward).GridUid==t.Gate.Forge.Grid&&TryComp<EntityStorageComponent>(reward,out var storage)&&ReferenceEquals(storage,t.Storage)&&
        _containers.TryGetContainer(reward,storage.Contents.ID,out var actual)&&ReferenceEquals(actual,storage.Contents)&&storage.Contents.ContainedEntities.All(uid=>Live(uid)&&Transform(uid).ParentUid==reward&&_containers.TryGetContainingContainer(uid,out var c)&&ReferenceEquals(c,storage.Contents))&&
        (!filled||t.Inserted.Count>0&&storage.Contents.ContainedEntities.ToHashSet().SetEquals(t.Initial.Concat(t.Inserted)));
    internal bool ObserveFilled(Delivery t,HashSet<EntityUid> inserted)
    {if(!CurrentReward(t,false,false)||inserted.Overlaps(t.Initial))return false;t.Inserted=inserted;return CurrentReward(t,false,true);}
    internal bool ObserveDelivered(Delivery t)
    {
        var g=t.Gate;if(!Registered(g)||g.Failed||g.Delivered||!ReferenceEquals(g.Delivery,t)||!g.Run.CompletionLootDelivered||g.Run.Points!=t.PointsBefore||g.Forge.Identity.VisualPulseSerial!=t.PulseBefore+1||!EntityManager.IsQueuedForDeletion(t.Token.Uid)||t.Reward is not {} reward||!Live(reward)||t.Storage==null||!t.Storage.Contents.ContainedEntities.ToHashSet().SetEquals(t.Initial.Concat(t.Inserted)))return false;
        g.Delivered=true;return true;
    }
    internal void FailDelivery(Delivery t){if(ReferenceEquals(t.Gate.Delivery,t))t.Gate.Failed=true;}
}
