using Content.Goobstation.Shared.Fishing.Components;
using Content.Goobstation.Shared.Fishing.Events;
using Robust.Shared.Map;

namespace Content.Goobstation.Shared.Fishing.Systems;

public abstract partial class SharedFishingSystem
{
    private void TryExternalCast(Entity<FishingRodComponent> rod, EntityUid actor, EntityCoordinates target)
    {
        if (_net.IsClient)
            return;

        var attempt = new ExternalFishingCastAttemptEvent(actor, target);
        RaiseLocalEvent(rod, ref attempt);
        if (!attempt.Allowed || SpawnLure(rod, actor, target, external: true) is not { } lure)
            return;

        ToggleFishingActions(rod, actor, true);
        var started = new ExternalFishingCastEvent(actor, lure, target);
        RaiseLocalEvent(rod, ref started);
    }

    /// <summary>
    /// Cleans up only the external lure this call belongs to. A replaced lure cannot clear the new cast.
    /// The caller must retire its own session before awarding a fish.
    /// </summary>
    public bool EndExternalFishing(EntityUid rod, EntityUid lure, EntityUid actor, EntProtoId? reward = null)
    // Arcane-Start
        => EndExternalFishingOutcome(rod, lure, actor,
            reward is { } fish ? new FishingCatchOutcome(FishingCatchKind.Fish, fish) : null);

    public bool EndExternalFishing(EntityUid rod, EntityUid lure, EntityUid actor, EntProtoId? reward,
        out EntityUid? verifiedFish)
        => EndExternalFishingOutcome(rod, lure, actor,
            reward is { } fish ? new FishingCatchOutcome(FishingCatchKind.Fish, fish) : null, out verifiedFish);

    /// <summary>
    /// Retires the exact external session's lure before saying what was retrieved.
    /// </summary>
    public bool EndExternalFishingOutcome(EntityUid rod, EntityUid lure, EntityUid actor, FishingCatchOutcome? reward)
        => EndExternalFishingOutcome(rod, lure, actor, reward, out _);

    public bool EndExternalFishingOutcome(EntityUid rod, EntityUid lure, EntityUid actor, FishingCatchOutcome? reward,
        out EntityUid? verifiedFish)
    // Arcane-End
    {
        verifiedFish = null;
        if (_net.IsClient || !_rodQuery.TryComp(rod, out var rodComp) || !rodComp.ExternalCycle ||
            rodComp.FishingLure != lure)
        {
            return false;
        }

        EntityCoordinates? position = null;
        if (reward != null && !TerminatingOrDeleted(lure) && !TerminatingOrDeleted(actor) &&
            _lureQuery.TryComp(lure, out var lureComp) && lureComp.ExternalCycle &&
            lureComp.FishingRod == rod && lureComp.Fisher == actor)
        {
            position = Transform(lure).Coordinates;
        }

        rodComp.FishingLure = null;
        Dirty(rod, rodComp);
        QueueDel(lure);
        if (!TerminatingOrDeleted(rod))
        {
            var holder = Transform(rod).ParentUid;
            // Do not grant the cast action to the former holder of a moved rod.
            if (!TerminatingOrDeleted(holder) && _hands.IsHolding(holder, rod))
                ToggleFishingActions((rod, rodComp), holder, false);
            else
                _actions.RemoveAction(rodComp.PullLureActionEntity);
        }

        // Arcane-Edit-Start
        if (reward is { } outcome && position is { } at)
            return AwardSelectedFishingCatch(outcome, at, actor, out verifiedFish, showJunkPopup: false, verifyPhysicalFish: true);
        // Arcane-Edit-End

        return reward == null || position != null;
    }

    /// <summary>
    /// Separate private server-only completion. Restore the actual native action before a
    /// physical award, suppress public FishCaughtEvent, and require the exact final commit.
    /// There is no message handler or public gameplay admission in this method.
    /// </summary>
    public bool EndExternalFishingPrivateFish(EntityUid rod, EntityUid lure, EntityUid actor,
        EntProtoId fish, Func<bool> authorizeRetired, Func<EntityUid, bool> commitFinal,
        out EntityUid? verifiedFish)
    {
        verifiedFish = null;
        if (_net.IsClient || !authorizeRetired() || !_rodQuery.TryComp(rod, out var rodComp) ||
            !rodComp.ExternalCycle || rodComp.FishingLure != lure || TerminatingOrDeleted(lure) ||
            EntityManager.IsQueuedForDeletion(lure) || !_lureQuery.TryComp(lure, out var lureComp) ||
            !lureComp.ExternalCycle || lureComp.FishingRod != rod || lureComp.Fisher != actor ||
            lureComp.AttachedEntity != null)
            return false;
        var position = Transform(lure).Coordinates;
        if (!EndExternalFishing(rod, lure, actor) || !authorizeRetired() ||
            TerminatingOrDeleted(actor) || !_transform.IsValid(position) ||
            _transform.GetMapId(position) != _transform.GetMapCoordinates(actor).MapId)
            return false;
        EntityUid? provisional = null;
        try
        {
            if (!ThrowFishReward(fish, position, actor, out var actual, verifyAuthoritative: true,
                    authorizePrivate: authorizeRetired, observePrivateSpawn: uid => provisional = uid,
                    publishCaught: false) || actual is not { } native || native != provisional ||
                !authorizeRetired() || !commitFinal(native))
                return false;
            verifiedFish = native;
            return true;
        }
        finally
        {
            if (verifiedFish == null && provisional is { } rejected && !TerminatingOrDeleted(rejected) &&
                !EntityManager.IsQueuedForDeletion(rejected))
                QueueDel(rejected);
        }
    }

    /// <summary>Private virtual-carrier junk landing. No FishCaughtEvent or public payout;
    /// the exact native junk output must survive both authorization and final commit.</summary>
    public bool EndExternalFishingPrivateJunk(EntityUid rod,EntityUid lure,EntityUid actor,
        EntProtoId prototype,Func<bool> authorizeRetired,Func<EntityUid,bool> commitFinal)
    {
        if(_net.IsClient||!IsPilotJunk(prototype.Id)||!authorizeRetired()||!_rodQuery.TryComp(rod,out var rodComp)||
           !rodComp.ExternalCycle||rodComp.FishingLure!=lure||TerminatingOrDeleted(lure)||EntityManager.IsQueuedForDeletion(lure)||
           !_lureQuery.TryComp(lure,out var lureComp)||!lureComp.ExternalCycle||lureComp.FishingRod!=rod||lureComp.Fisher!=actor||lureComp.AttachedEntity!=null)return false;
        var saved=Transform(lure).Coordinates;
        if(!EndExternalFishing(rod,lure,actor)||!authorizeRetired()||TerminatingOrDeleted(actor)||!_transform.IsValid(saved)||
           _transform.GetMapId(saved)!=_transform.GetMapCoordinates(actor).MapId)return false;
        EntityUid? provisional=null;bool committed=false;
        try
        {
            if(!authorizeRetired())return false;
            var junk=PredictedSpawnAtPosition(prototype,Transform(actor).Coordinates);provisional=junk;
            committed=!TerminatingOrDeleted(junk)&&!EntityManager.IsQueuedForDeletion(junk)&&HasComp<Content.Shared.Item.ItemComponent>(junk)&&
                MetaData(junk).EntityPrototype?.ID==prototype.Id&&_transform.GetMapCoordinates(junk).MapId==_transform.GetMapId(saved)&&authorizeRetired()&&commitFinal(junk);
            return committed;
        }
        finally{if(!committed&&provisional is {} rejected&&!TerminatingOrDeleted(rejected)&&!EntityManager.IsQueuedForDeletion(rejected))QueueDel(rejected);}
    }

    // Native server spawn ordering: exact UID exists in PreInit/nullspace. The independently
    // registered proof marker and pending ticket precede placement, initialization and startup.
    // Only the typed public caller uses this; legacy predicted and all existing private spawns
    // keep their original path. No new network message or client-selected reward.
    private bool TrySpawnTypedBeforeStartup(EntProtoId prototype,EntityCoordinates at,Func<bool> authorize,Func<EntityUid,bool> stage,
        Action<EntityUid>? observe,out EntityUid uid)
    {
        uid=default;
        if(_net.IsClient||!authorize()||!_transform.IsValid(at))return false;
        uid=EntityManager.CreateEntityUninitialized(prototype.Id);
        observe?.Invoke(uid); // the exact allocated provisional object is retired on any rejection
        if(!stage(uid)||!authorize()||TerminatingOrDeleted(uid)||EntityManager.IsQueuedForDeletion(uid))return false;
        var tx=Transform(uid);
        _transform.SetCoordinates(uid,tx,at,rotation:Robust.Shared.Maths.Angle.Zero,unanchor:false);
        if(!authorize()||TerminatingOrDeleted(uid)||EntityManager.IsQueuedForDeletion(uid)||!_transform.IsValid(at)||
            _transform.GetMapCoordinates(uid).MapId!=_transform.GetMapId(at))return false;
        EntityManager.InitializeAndStartEntity(uid,_transform.GetMapId(at));
        return !TerminatingOrDeleted(uid)&&!EntityManager.IsQueuedForDeletion(uid);
    }

    public bool EndExternalFishingTypedPublic(EntityUid rod,EntityUid lure,EntityUid actor,FishingCatchOutcome outcome,
        Func<bool> authorizeRetired,Func<EntityUid,bool> stageBeforeStartup,Func<EntityUid,bool> commitFinal,out EntityUid? verified)
    {
        verified=null;
        if(_net.IsClient||outcome.Kind is not(FishingCatchKind.Fish or FishingCatchKind.Junk)||
           outcome.Kind==FishingCatchKind.Junk&&!IsPilotJunk(outcome.Prototype.Id)||!authorizeRetired()||
           !_rodQuery.TryComp(rod,out var rodComp)||!rodComp.ExternalCycle||rodComp.FishingLure!=lure||TerminatingOrDeleted(lure)||EntityManager.IsQueuedForDeletion(lure)||
           !_lureQuery.TryComp(lure,out var lureComp)||!lureComp.ExternalCycle||lureComp.Fisher!=actor||lureComp.FishingRod!=rod||lureComp.AttachedEntity!=null)return false;
        var saved=Transform(lure).Coordinates;
        if(!EndExternalFishing(rod,lure,actor)||!authorizeRetired()||TerminatingOrDeleted(actor)||!_transform.IsValid(saved)||
           _transform.GetMapId(saved)!=_transform.GetMapCoordinates(actor).MapId)return false;
        EntityUid? provisional=null;
        try
        {
            EntityUid result;
            if(outcome.Kind==FishingCatchKind.Fish)
            {
                if(!ThrowFishReward(outcome.Prototype,saved,actor,out var actual,verifyAuthoritative:true,
                     authorizePrivate:authorizeRetired,observePrivateSpawn:uid=>provisional=uid,publishCaught:false,stageBeforeStartup:stageBeforeStartup)||actual is not {} fish)return false;
                result=fish;
            }
            else if(!TrySpawnTypedBeforeStartup(outcome.Prototype,Transform(actor).Coordinates,authorizeRetired,stageBeforeStartup,uid=>provisional=uid,out result))return false;
            if(result!=provisional||TerminatingOrDeleted(result)||EntityManager.IsQueuedForDeletion(result)||!HasComp<Content.Shared.Item.ItemComponent>(result)||
                HasComp<FishComponent>(result)!=(outcome.Kind==FishingCatchKind.Fish)||MetaData(result).EntityPrototype?.ID!=outcome.Prototype.Id||
                _transform.GetMapCoordinates(result).MapId!=_transform.GetMapId(saved)||!authorizeRetired()||!commitFinal(result))return false;
            verified=result;return true;
        }
        finally
        {
            if(verified==null&&provisional is {} rejected&&!TerminatingOrDeleted(rejected)&&!EntityManager.IsQueuedForDeletion(rejected))QueueDel(rejected);
        }
    }
}
