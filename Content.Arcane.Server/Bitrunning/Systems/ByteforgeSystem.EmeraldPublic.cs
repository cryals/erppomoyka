// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using Content.Arcane.Server.Fishing;
using Content.Arcane.Shared.Bitrunning.Components;
using Content.Shared.EntityTable;
using Robust.Shared.Map;
using System.Linq;

namespace Content.Arcane.Server.Bitrunning.Systems;

public sealed partial class ByteforgeSystem
{
    /// <summary>Native physical cache delivery. The sole caller is the actual typed collision branch.
    /// No successful direct generic delivery or generic reward fill on Emerald, no caller-selected loot.</summary>
    internal bool TryDeliverPublicEmeraldObjectiveCargo(PrivateEmeraldE3LeaseSystem.PublicDeliveryTicket ticket)
    {
        var e3 = EntityManager.System<PrivateEmeraldE3LeaseSystem>();
        var scope = ticket.Gate.Scope;
        var run = scope.Run;
        EntityUid? ownReward = null;
        var spawned = new HashSet<EntityUid>();
        var inserted = new HashSet<EntityUid>();
        var irreversible = false;
        var committed = false;
        try
        {
            if (!e3.CurrentPublicDeliveryTicket(ticket) || !_power.IsPowered(ticket.Forge.Uid) ||
                !_domains.TryGetDomain(scope.Definition.ID, out var domain) || !ReferenceEquals(domain, scope.Definition) ||
                domain.CompletionLoot.Count != 0 || !_prototype.TryIndex(GetDifficultyLootTable(run), out var table)) return false;
            // Existing actual standard reward crate, at its own station's exact live linked forge pose.
            ownReward = Spawn(run.RewardCachePrototype, ticket.Forge.Coordinates);
            if (!e3.TryCapturePublicReward(ticket, ownReward.Value) || !e3.CurrentPublicDeliveryTicket(ticket)) return false;
            // Actual normal Peaceful table selection. Keep the native insertion path and exact owned UIDs.
            foreach (var prototype in _entityTable.GetSpawns(table))
            {
                if (!e3.CurrentPublicRewardStaging(ticket)) return false;
                var loot = Spawn(prototype, ticket.Forge.Coordinates);
                spawned.Add(loot);
                if (!e3.CurrentPublicRewardStaging(ticket)) return false;
                if (TryInsertLoot(ownReward.Value, loot)) inserted.Add(loot);
                else QueueDel(loot); // same native rejection semantics, no loose loot or replacement
            }
            if (!e3.TryObservePublicRewardFill(ticket, inserted) || !e3.CurrentPublicRewardStaging(ticket) ||
                !e3.CurrentPublicDeliveryTicket(ticket)) return false;

            // Claim this original token while the distinct native ticket remains reserved. No retry on uncertainty.
            EnsureComp<BitrunningDeliveredObjectiveCargoComponent>(ticket.Token.Uid);
            if (!e3.CurrentPublicDeliveryAfterNativeMark(ticket)) return false;
            run.CompletionLootDelivered = true;
            QueueDel(ticket.Token.Uid);
            irreversible = true; // once real cargo is consumed, never destroy the actual earned station reward
            PulseByteforge(ticket.Forge.Uid);
            committed = e3.TryObservePublicDeliveryCommit(ticket);
            Dirty(scope.Server, run);
            if (committed) _sparks.DoSparks(ticket.Forge.Coordinates);
            return committed;
        }
        finally
        {
            if (!committed)
            {
                e3.FailPublicDelivery(ticket);
                // Only the exact provisional crate and explicitly spawned UIDs from this ticket.
                // Once the original cargo has been committed, retain earned station reward; no replay.
                if (!irreversible)
                {
                    foreach (var own in spawned)
                        if (Exists(own) && !TerminatingOrDeleted(own) && !EntityManager.IsQueuedForDeletion(own)) QueueDel(own);
                    if (ownReward is { } reward && Exists(reward) && !TerminatingOrDeleted(reward) && !EntityManager.IsQueuedForDeletion(reward)) QueueDel(reward);
                }
                // A delivered marker without a completed commit must not become a second reward token.
                if (HasComp<BitrunningDeliveredObjectiveCargoComponent>(ticket.Token.Uid) && Exists(ticket.Token.Uid) &&
                    !TerminatingOrDeleted(ticket.Token.Uid) && !EntityManager.IsQueuedForDeletion(ticket.Token.Uid)) QueueDel(ticket.Token.Uid);
            }
        }
    }
}
