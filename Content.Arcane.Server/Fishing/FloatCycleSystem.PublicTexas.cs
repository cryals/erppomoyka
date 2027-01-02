// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using Content.Arcane.Shared.Fishing;
using Content.Goobstation.Shared.Fishing.Components;
using Content.Goobstation.Shared.Fishing.Systems;
using Robust.Shared.Map.Components;

namespace Content.Arcane.Server.Fishing;

public sealed partial class FloatCycleSystem
{
    // Same native Float session and selected physical result as ordinary fishing. A registered
    // public TX run must never fall back to the generic event, including an ordinary renter.
    private void LandPublicTexasTyped(Session session)
    {
        if(!IsCurrent(session)||!StillValid(session,out var distance)||!IsCurrent(session)||distance>LandingDistance)
        {Abort(session);return;}
        var actorAt=_transform.GetMapCoordinates(session.Actor);var lureAt=Transform(session.Lure).Coordinates;
        if(!HasClearFishingLine(session)||!IsCurrent(session)||_transform.GetMapCoordinates(session.Actor)!=actorAt||Transform(session.Lure).Coordinates!=lureAt||
           !TryComp<MapGridComponent>(session.Plan.Grid,out var grid)||!TryGetProfile((session.Plan.Grid,grid),lureAt,out var finalWater)||
           !SessionWaterMatches(session,(session.Plan.Grid,grid),lureAt,finalWater,false))
        {Abort(session);return;}
        var outcome=session.MixedOutcome; // Canonical TX has the actual mixed native table; no fallback or second draw.
        var projection=session.Plan.Projection;
        if(outcome==null||projection is {} observed&&(!_projection.IsPublicProjection(observed)||!_projection.BeginLanding(observed,session.Lure,session.Nonce)))
        {Abort(session);return;}
        var tile=_map.TileIndicesFor(session.Plan.Grid,grid,lureAt);var fishTable=finalWater.Comp.FishList;var mixed=finalWater.Comp.MixedCatchTable;
        _sessions.Remove(session.Actor);
        bool Authorize()=>!_sessions.ContainsKey(session.Actor)&&_transform.GetMapCoordinates(session.Actor)==actorAt&&
            !TerminatingOrDeleted(session.Rod)&&!EntityManager.IsQueuedForDeletion(session.Rod)&&
            (projection is {} p?_projection.LandingLive(p,session.Lure,session.Nonce):!_projection.RequiresPersonalProjection(session.Actor)&&_loanerAuthority.CanUse(session.Actor,session.Rod))&&
            TryComp<MapGridComponent>(session.Plan.Grid,out var nowGrid)&&ReferenceEquals(nowGrid,grid)&&
            _map.TileIndicesFor(session.Plan.Grid,nowGrid,lureAt)==tile&&TryGetProfile((session.Plan.Grid,nowGrid),lureAt,out var water)&&
            water.Owner==finalWater.Owner&&ReferenceEquals(water.Comp,finalWater.Comp)&&ReferenceEquals(water.Comp.FishList,fishTable)&&water.Comp.MixedCatchTable==mixed&&
            MetaData(water.Owner).EntityPrototype?.ID==session.Plan.Profile;
        PublicTexasProjectionResultSystem.Landing? active=null;bool awarded=false;
        try
        {
            if(_publicTexas.TryBeginLanding(session.Actor,session.Rod,session.Lure,session.Nonce,projection,outcome.Value,finalWater,lureAt,tile,actorAt,Authorize,out var ticket))
            {
                active=ticket;
                bool CommitProjection(EntityUid uid)=>projection is {} p&&_projection.CommitPublicLanding(p,session.Lure,session.Nonce,uid,outcome.Value.Prototype,Authorize);
                awarded=_fishing.EndExternalFishingTypedPublic(session.Rod,session.Lure,session.Actor,outcome.Value,Authorize,
                    uid=>_publicTexas.StageBeforeStartup(ticket,uid),uid=>_publicTexas.CommitLanding(ticket,uid,projection==null?null:CommitProjection),out var actual);
                if(awarded&&actual is {} physical)
                {
                    _publicTexas.DispatchCommitted(ticket);
                    if(outcome.Value.Kind==FishingCatchKind.Fish)RecordVerifiedCatch(session,outcome.Value.Prototype,physical,ticket);
                }
            }
            if(!awarded&&!TerminatingOrDeleted(session.Rod)&&TryComp<FishingRodComponent>(session.Rod,out var remaining)&&remaining.FishingLure==session.Lure)
                _fishing.EndExternalFishing(session.Rod,session.Lure,session.Actor);
        }
        finally
        {
            if(active!=null)_publicTexas.RetireLanding(active);
            if(projection is {} p)_projection.RetireCast(p,session.Lure,session.Nonce);
        }
        PublishEnd(session,!awarded?FloatOutcome.Cancelled:outcome.Value.Kind==FishingCatchKind.Junk?FloatOutcome.JunkLanded:FloatOutcome.Landed);
    }
}
