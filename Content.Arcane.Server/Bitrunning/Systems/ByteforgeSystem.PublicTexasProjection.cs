// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using Content.Arcane.Server.Fishing;
using Content.Arcane.Shared.Bitrunning.Components;
using System.Linq;

namespace Content.Arcane.Server.Bitrunning.Systems;

public sealed partial class ByteforgeSystem
{
    /// <summary>One actual native sensor contact and one original registered cache. No direct generic helper.</summary>
    internal bool TryDeliverPublicTexasProjectionCargo(PublicTexasProjectionResultSystem.Delivery ticket)
    {
        var typed=EntityManager.System<PublicTexasProjectionResultSystem>();var g=ticket.Gate;var run=g.Run;
        EntityUid? reward=null;HashSet<EntityUid> spawned=[],inserted=[];bool irreversible=false,committed=false;
        try
        {
            if(!typed.CurrentDelivery(ticket)||!_power.IsPowered(g.Forge.Uid)||!_domains.TryGetDomain(g.Definition.ID,out var domain)||!ReferenceEquals(domain,g.Definition)||
                domain.CompletionLoot.Count!=0||!_prototype.TryIndex(GetDifficultyLootTable(run),out var table))return false;
            reward=Spawn(run.RewardCachePrototype,g.Forge.At);
            if(!typed.CaptureReward(ticket,reward.Value)||!typed.CurrentDelivery(ticket))return false;
            foreach(var prototype in _entityTable.GetSpawns(table))
            {
                if(!typed.CurrentReward(ticket,false,false))return false;
                var loot=Spawn(prototype,g.Forge.At);spawned.Add(loot);
                if(!typed.CurrentReward(ticket,false,false))return false;
                if(TryInsertLoot(reward.Value,loot))inserted.Add(loot);else QueueDel(loot);
            }
            if(!typed.ObserveFilled(ticket,inserted)||!typed.CurrentReward(ticket,false,true))return false;
            EnsureComp<BitrunningDeliveredObjectiveCargoComponent>(ticket.Token.Uid);
            if(!typed.CurrentReward(ticket,true,true))return false;
            run.CompletionLootDelivered=true;
            QueueDel(ticket.Token.Uid);irreversible=true;
            PulseByteforge(g.Forge.Uid);
            committed=typed.ObserveDelivered(ticket);Dirty(g.Server,run);
            if(committed)_sparks.DoSparks(g.Forge.At);
            return committed;
        }
        finally
        {
            if(!committed)
            {
                typed.FailDelivery(ticket);
                if(!irreversible)
                {
                    foreach(var own in spawned)if(Exists(own)&&!TerminatingOrDeleted(own)&&!EntityManager.IsQueuedForDeletion(own))QueueDel(own);
                    if(reward is {} ownReward&&Exists(ownReward)&&!TerminatingOrDeleted(ownReward)&&!EntityManager.IsQueuedForDeletion(ownReward))QueueDel(ownReward);
                }
                if(HasComp<BitrunningDeliveredObjectiveCargoComponent>(ticket.Token.Uid)&&Exists(ticket.Token.Uid)&&!TerminatingOrDeleted(ticket.Token.Uid)&&!EntityManager.IsQueuedForDeletion(ticket.Token.Uid))QueueDel(ticket.Token.Uid);
            }
        }
    }
}
