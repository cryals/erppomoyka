using System.Linq;
using Content.Trauma.Common.Effects;
using Content.Goobstation.Shared.Fishing.Components;
using Content.Goobstation.Shared.Fishing.Events;
using Content.Arcane.Server.Bitrunning.Components;
using Content.Arcane.Server.Fishing.Workbench;
using Content.Arcane.Shared.Bitrunning;
using Content.Arcane.Shared.Bitrunning.Components;
using Content.Shared.Interaction;
using Content.Shared.Mobs;
using Content.Shared.Nutrition.Components;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.Nutrition.Prototypes;
using Content.Shared.Popups;
using Content.Shared.Storage;
using Content.Shared.Storage.Components;
using Robust.Server.Containers;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics.Events;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Arcane.Server.Bitrunning.Systems;

public sealed partial class BitrunningObjectiveSystem : EntitySystem
{
    /// <summary>
    ///     Satiation above this threshold counts as overfed or overhydrated.
    /// </summary>
    private static readonly SatiationValue FedThreshold = "Okay";

    [Dependency] private QuantumServerSystem _server = default!;
    [Dependency] private ByteforgeSystem _byteforge = default!;
    [Dependency] private FishingResearchLifecycleSystem _fishingReceipts = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SatiationSystem _satiation = default!;
    [Dependency] private CommonSparksSystem _sparks = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private ContainerSystem _container = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<BitrunningExitMarkerComponent, StartCollideEvent>(OnExitCollide);
        SubscribeLocalEvent<BitrunningObjectivePointComponent, InteractHandEvent>(OnInteract);
        SubscribeLocalEvent<BitrunningObjectiveDeliveryPointComponent, StartCollideEvent>(OnDeliveryCollide);
        SubscribeLocalEvent<BitrunningDomainEnemyObjectiveComponent, ComponentStartup>(OnEnemyObjectiveStartup);
        SubscribeLocalEvent<BitrunningDomainEnemyObjectiveComponent, MobStateChangedEvent>(OnEnemyStateChanged);
        SubscribeLocalEvent<BitrunningDomainEnemyObjectiveComponent, EntityTerminatingEvent>(OnEnemyTerminating);
        SubscribeLocalEvent<BitrunningDespawnOnOpenComponent, StorageAfterOpenEvent>(OnRewardCacheOpened);
        SubscribeLocalEvent<TransformComponent, FishCaughtEvent>(OnFishCaught);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var servers = EntityQueryEnumerator<QuantumServerComponent>();
        while (servers.MoveNext(out var serverUid, out var server))
        {
            if (server.State != BitrunningServerState.Running
                || server.ObjectiveCompleted
                || server.ObjectivePoints > 0
                || (server.ObjectiveType != BitrunningObjectiveType.FillStomach
                    && server.ObjectiveType != BitrunningObjectiveType.OverhydrateStomach))
                continue;

            if (_timing.CurTime < server.NextSatiationProgressTime)
                continue;

            foreach (var avatar in server.ActiveConnections)
            {
                if (!IsAvatarMeetingSatiationObjective(avatar, server.ObjectiveType))
                    continue;

                _server.AddObjectiveProgress(serverUid, 1);
                server.NextSatiationProgressTime = _timing.CurTime + TimeSpan.FromSeconds(1);
                break;
            }
        }
    }

    private void OnExitCollide(Entity<BitrunningExitMarkerComponent> ent, ref StartCollideEvent args)
    {
        if (!HasComp<AvatarConnectionComponent>(args.OtherEntity))
            return;

        if (!TryResolveDomainMapUid(ent.Owner, args.OtherEntity, out var mapUid))
            return;

        if (!_server.TryGetServerByDomainMap(mapUid, out _, out _))
            return;

        _server.TryRequestMappedDisconnectAvatar(args.OtherEntity, ent.Owner, args);
    }

    private void OnInteract(Entity<BitrunningObjectivePointComponent> ent, ref InteractHandEvent args)
    {
        if (args.Handled)
            return;

        if (!TryResolveDomainMapUid(ent.Owner, args.User, out var mapUid, out var coordinates))
            return;

        if (!_server.TryGetServerByDomainMap(mapUid, out var serverUid, out var server))
            return;

        if (server.ObjectiveType != BitrunningObjectiveType.CollectEncryptedCaches)
            return;

        _server.AddObjectiveProgress(serverUid, ent.Comp.Points);
        _audio.PlayPvs(ent.Comp.PickupSound, coordinates);
        if (ent.Comp.ConsumeOnUse)
            QueueDel(ent.Owner);

        args.Handled = true;
    }

    private void OnDeliveryCollide(Entity<BitrunningObjectiveDeliveryPointComponent> ent, ref StartCollideEvent args)
    {
        if (!TryResolveDomainMapUid(ent.Owner, args.OtherEntity, out var mapUid))
            return;

        if (!_server.TryGetServerByDomainMap(mapUid, out var serverUid, out var server))
            return;
        var e3 = EntityManager.System<Content.Arcane.Server.Fishing.PrivateEmeraldE3LeaseSystem>();
        if (server.CurrentDomain == Content.Arcane.Server.Fishing.PrivateEmeraldE3LeaseSystem.PublicEmeraldDomain)
        {
            if (e3.TryReservePublicDeliveryFromNativeSensor(serverUid, ent.Owner, args, out var ticket) &&
                _byteforge.TryDeliverPublicEmeraldObjectiveCargo(ticket))
                _sparks.DoSparks(Transform(ent).Coordinates);
            return;
        }
        if (server.CurrentDomain == Content.Arcane.Server.Fishing.PrivateEmeraldE3LeaseSystem.Domain ||
            e3.IsE3Map(mapUid) || e3.IsE3Evidence(args.OtherEntity))
            return;
        var publicTexas=EntityManager.System<Content.Arcane.Server.Fishing.PublicTexasProjectionResultSystem>();
        if(publicTexas.IsProtectedRun(server))
        {
            if(publicTexas.TryReserveDelivery(serverUid,ent.Owner,args,out var ticket)&&_byteforge.TryDeliverPublicTexasProjectionCargo(ticket))
                _sparks.DoSparks(Transform(ent).Coordinates);
            return;
        }
        if(publicTexas.IsProtectedEntity(args.OtherEntity))return;
        if (!HasComp<BitrunningObjectiveCargoComponent>(args.OtherEntity))
            return;

        if (HasComp<BitrunningDeliveredObjectiveCargoComponent>(args.OtherEntity))
            return;

        if (!_byteforge.HasLinkedByteforge(serverUid, server))
        {
            if (TryComp<MapComponent>(mapUid, out var mapComp))
                _popup.PopupEntity(Loc.GetString("bitrunning-delivery-byteforge-required"), ent, Filter.BroadcastMap(mapComp.MapId), true, PopupType.LargeCaution);

            return;
        }

        // Checked before the progress is added: the last delivery can stop the domain the crate takes its loot from.
        var points = server.ObjectiveType == BitrunningObjectiveType.DeliveryCacheCrate ? ent.Comp.Points : 0;
        var receiptDelivery = _fishingReceipts.PrepareReceiptDelivery(serverUid, server, ent.Owner, args);
        if (!_byteforge.TryDeliverObjectiveCargoToByteforge(serverUid, args.OtherEntity,
                _server.IsObjectiveDoneWith(server, points), out var physicalReward, out var actualByteforge))
        {
            if (receiptDelivery != null) _fishingReceipts.CancelReceiptDelivery(receiptDelivery);
            return;
        }

        if (receiptDelivery != null)
        {
            if (physicalReward is { } reward && actualByteforge is { } forge)
                _fishingReceipts.ObserveReceiptDelivery(receiptDelivery, reward, forge);
            else
                _fishingReceipts.CancelReceiptDelivery(receiptDelivery);
        }

        _sparks.DoSparks(Transform(ent).Coordinates);

        if (server.ObjectiveType == BitrunningObjectiveType.DeliveryCacheCrate)
            _server.AddObjectiveProgress(serverUid, points);
    }

    private void OnEnemyObjectiveStartup(Entity<BitrunningDomainEnemyObjectiveComponent> ent, ref ComponentStartup args)
    {
        if (ent.Comp.DomainMapUid != null)
            return;

        if (!TryComp(ent, out TransformComponent? xform) || xform.MapUid is not { } mapUid)
            return;

        ent.Comp.DomainMapUid = mapUid;
    }

    private void OnEnemyStateChanged(Entity<BitrunningDomainEnemyObjectiveComponent> ent, ref MobStateChangedEvent args)
    {
        if (args.NewMobState != MobState.Dead)
            return;

        TryAwardEnemyEliminationProgress(ent);
    }

    private void OnEnemyTerminating(Entity<BitrunningDomainEnemyObjectiveComponent> ent, ref EntityTerminatingEvent args)
    {
        TryAwardEnemyEliminationProgress(ent);
    }

    private void TryAwardEnemyEliminationProgress(Entity<BitrunningDomainEnemyObjectiveComponent> ent)
    {
        if (ent.Comp.Counted)
            return;

        var resolvedMapUid = ent.Comp.DomainMapUid;
        EntityUid mapUid;

        if (resolvedMapUid is { } storedMapUid)
            mapUid = storedMapUid;
        else if (!TryResolveDomainMapUid(ent.Owner, null, out mapUid))
            return;

        if (!_server.TryGetServerByDomainMap(mapUid, out var serverUid, out var server))
            return;

        if (server.State != BitrunningServerState.Running)
            return;

        if (resolvedMapUid == null)
            ent.Comp.DomainMapUid = mapUid;

        if (server.ObjectiveType != BitrunningObjectiveType.EliminateEnemies)
            return;

        ent.Comp.Counted = true;
        _server.AddObjectiveProgress(serverUid, ent.Comp.Points);
    }

    internal void ObservePublicTexasNativeFish(Content.Arcane.Server.Fishing.PublicTexasProjectionResultSystem.Landing t)
        => EntityManager.System<Content.Arcane.Server.Fishing.PublicTexasProjectionResultSystem>().TryAdvanceObjective(t);

    private void OnFishCaught(Entity<TransformComponent> fish, ref FishCaughtEvent args)
    {
        var publicTexas=EntityManager.System<Content.Arcane.Server.Fishing.PublicTexasProjectionResultSystem>();
        if(publicTexas.IsProtectedEntity(fish.Owner)||publicTexas.IsRunForActor(args.User))return;
        var e3 = EntityManager.System<Content.Arcane.Server.Fishing.PrivateEmeraldE3LeaseSystem>();
        if (e3.IsE3Evidence(fish.Owner) || e3.IsE3Evidence(args.User) ||
            HasComp<Content.Arcane.Server.Fishing.PrivateStationFloatProjectionResultComponent>(fish.Owner))
            return;
        if (fish.Owner != args.Fish
            || !HasComp<FishComponent>(fish)
            || HasComp<BitrunningFishObjectiveCreditedComponent>(fish)
            || TerminatingOrDeleted(fish.Owner)
            || EntityManager.IsQueuedForDeletion(fish.Owner)
            || !TryComp<AvatarConnectionComponent>(args.User, out var connection)
            || connection.Disconnecting
            || connection.Server is not { } serverUid
            || !TryComp<QuantumServerComponent>(serverUid, out var server)
            || !server.ActiveConnections.Contains(args.User))
            return;

        if (server.CurrentDomain == Content.Arcane.Server.Fishing.PrivateEmeraldE3LeaseSystem.PublicEmeraldDomain
            || EntityManager.System<Content.Arcane.Server.Fishing.PrivateStationFloatProjectionSystem>().IsPrivateRun(server)
            || server.State != BitrunningServerState.Running
            || server.ObjectiveCompleted
            || server.ObjectiveGoal <= 0
            || server.ObjectiveType != BitrunningObjectiveType.CatchFish
            || server.DomainMapUid is not { } domainMapUid
            || !TryResolveDomainMapUid(args.User, null, out var avatarMapUid)
            || avatarMapUid != domainMapUid
            || fish.Comp.MapUid != domainMapUid)
            return;

        // A genuine reward entity may be observed more than once. Claim it before incrementing
        // progress (which may synchronously complete the objective) and only after every
        // applicability check. A different physical fish is a different claim.
        AddComp<BitrunningFishObjectiveCreditedComponent>(fish.Owner);
        _server.AddObjectiveProgress(serverUid, 1);
    }

    private void OnRewardCacheOpened(Entity<BitrunningDespawnOnOpenComponent> ent, ref StorageAfterOpenEvent args)
    {
        var dropCoordinates = Transform(ent).Coordinates;
        EjectEntitiesFromStorage(ent, dropCoordinates);
        _sparks.DoSparks(dropCoordinates);
        QueueDel(ent);
    }

    private void EjectEntitiesFromStorage(EntityUid cargoUid, EntityCoordinates dropCoordinates)
    {
        if (TryComp<StorageComponent>(cargoUid, out var storage))
            _container.EmptyContainer(storage.Container, destination: dropCoordinates);

        if (!TryComp<EntityStorageComponent>(cargoUid, out var entityStorage))
            return;

        foreach (var contained in entityStorage.Contents.ContainedEntities.ToList())
        {
            _container.Remove(contained, entityStorage.Contents, destination: dropCoordinates, reparent: true);
        }
    }

    private bool TryResolveDomainMapUid(EntityUid primaryUid, EntityUid? fallbackUid, out EntityUid mapUid, out EntityCoordinates coordinates)
    {
        coordinates = default;
        if (TryComp(primaryUid, out TransformComponent? primaryXform) && primaryXform.MapUid is { } primaryMapUid)
        {
            mapUid = primaryMapUid;
            coordinates = primaryXform.Coordinates;
            return true;
        }

        if (fallbackUid != null && TryComp(fallbackUid.Value, out TransformComponent? fallbackXform) && fallbackXform.MapUid is { } fallbackMapUid)
        {
            mapUid = fallbackMapUid;
            coordinates = fallbackXform.Coordinates;
            return true;
        }

        mapUid = default;
        return false;
    }

    private bool TryResolveDomainMapUid(EntityUid primaryUid, EntityUid? fallbackUid, out EntityUid mapUid)
    {
        return TryResolveDomainMapUid(primaryUid, fallbackUid, out mapUid, out _);
    }

    private bool IsAvatarMeetingSatiationObjective(EntityUid avatarUid, BitrunningObjectiveType objectiveType)
    {
        return objectiveType switch
        {
            BitrunningObjectiveType.FillStomach => TryComp<SatiationComponent>(avatarUid, out var hunger) &&
                                                   _satiation.IsValueInRange((avatarUid, hunger), SatiationSystem.Hunger, above: FedThreshold),
            BitrunningObjectiveType.OverhydrateStomach => TryComp<SatiationComponent>(avatarUid, out var thirst) &&
                                                          _satiation.IsValueInRange((avatarUid, thirst), SatiationSystem.Thirst, above: FedThreshold),
            _ => false,
        };
    }
}
