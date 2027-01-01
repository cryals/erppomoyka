// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using Content.Arcane.Server.Fishing;
using Content.Arcane.Shared.Bitrunning.Components;
using Content.Shared.Popups;
using Robust.Shared.Map;
using System.Linq;

namespace Content.Arcane.Server.Bitrunning.Systems;

public sealed partial class QuantumServerSystem
{
    /// <summary>Actual native objective commit for the exact, reserved, physically finalized public Emerald receipt.
    /// The generic AddObjectiveProgress/CompleteObjective/SpawnRewardCache path never accepts this domain.
    /// No public policy is registered by this source; the native ColdBoot guard remains closed.</summary>
    internal bool TryCommitPublicEmeraldFinal(PrivateEmeraldE3LeaseSystem.PublicFinalTicket ticket)
    {
        var scope = ticket.Gate.Scope;
        var run = scope.Run;
        EntityUid? provisional = null;
        var committed = false;
        try
        {
            if (!_e3.CurrentPublicFinalTicket(ticket)) return false;
            if (ticket.Ordinal < 5)
            {
                run.ObjectivePoints = ticket.Ordinal;
                committed = _e3.TryObservePublicFinalCommit(ticket);
                Dirty(scope.Server, run);
                return committed;
            }

            // Use the ordinary server's actual multiplier, no special exchange rate or fake points.
            // The bound definition carries local base 2 server points and base 60 NP (same NP as TX/MO).
            var multiplier = CalculateBaseRewardMultiplier(run);
            var calculatedServer = MathF.Round(scope.Definition.ServerRewardPoints * multiplier);
            var calculatedNp = MathF.Round(scope.Definition.BitrunningRewardPoints * multiplier);
            if (!float.IsFinite(calculatedServer) || !float.IsFinite(calculatedNp) || calculatedServer < 0 ||
                calculatedNp < 0 || (double)calculatedServer > int.MaxValue || (double)calculatedNp > int.MaxValue ||
                run.Points < 0 || calculatedServer > int.MaxValue - (double)run.Points)
                return false;
            var serverReward = (int)calculatedServer;
            var npReward = (uint)calculatedNp;
            var expectedPoints = checked(run.Points + serverReward);
            // Freeze actual current admitted bodies and their existing native account identity before any spawn callback.
            var accounts = ticket.Participants.Select(owner =>
            {
                var account = _bitrunningPoints.GetPointComp(owner.Body);
                return (Owner: owner, Account: account?.Owner, Component: account?.Comp, Before: account?.Comp?.Points ?? 0u);
            }).ToArray();
            bool AccountLive(EntityUid uid) => Exists(uid) && !TerminatingOrDeleted(uid) && !EntityManager.IsQueuedForDeletion(uid);
            bool AccountCurrent(PrivateEmeraldE3LeaseAdmission owner, EntityUid? accountUid, BitrunningPointsComponent? component, uint points)
            {
                var actual = _bitrunningPoints.GetPointComp(owner.Body);
                return actual?.Owner == accountUid && ReferenceEquals(actual?.Comp, component) && (actual?.Comp?.Points ?? 0u) == points &&
                    (accountUid == null || AccountLive(accountUid.Value));
            }
            if (accounts.Where(a=>a.Account!=null).Select(a=>a.Account!.Value).Distinct().Count()!=accounts.Count(a=>a.Account!=null) ||
                accounts.Any(a => !AccountCurrent(a.Owner, a.Account, a.Component, a.Before))) return false;
            if (!_e3.CurrentPublicFinalTicket(ticket)) return false;

            // Create the exact inherited native cache in pre-init, reserve actual UID/marker before
            // coordinate placement and startup, then follow native SpawnAttachedTo ordering. The
            // distinct prototype identity denies generic delivery even during native component load.
            // No fallback location, fake fill, generic award or alternate token on failure.
            provisional = EntityManager.CreateEntityUninitialized(PrivateEmeraldE3LeaseSystem.PublicTokenPrototype);
            if (!_e3.TryStagePublicTokenBeforeStartup(ticket, provisional.Value)) return false;
            var coordinates = new EntityCoordinates(scope.Grid, scope.Policy.CacheCenter);
            EntityManager.System<SharedTransformSystem>().SetCoordinates(provisional.Value, Transform(provisional.Value), coordinates,
                rotation: Robust.Shared.Maths.Angle.Zero, unanchor: false);
            if (!_e3.CurrentStagedPublicToken(ticket, provisional.Value, true)) return false;
            EntityManager.InitializeAndStartEntity(provisional.Value, scope.MapId);
            if (!_e3.TryCapturePublicToken(ticket, provisional.Value) || !_e3.CurrentPublicFinalTicket(ticket) ||
                accounts.Any(a => !AccountCurrent(a.Owner, a.Account, a.Component, a.Before))) return false;

            // Establish the exact native component for a real ID which has not earned NP before.
            // Native EnsureComp may invoke callbacks; freeze the exact returned ref and verify zero
            // balance/real live owner before any score mutation, never accept a replacement equal balance.
            var readyAccounts = new Dictionary<EntityUid, BitrunningPointsComponent>();
            foreach (var snapshot in accounts)
            {
                if (snapshot.Account is not { } accountUid || npReward == 0) continue;
                if (!_e3.CurrentPublicFinalTicket(ticket) ||
                    !AccountCurrent(snapshot.Owner, accountUid, snapshot.Component, snapshot.Before)) return false;
                var component = snapshot.Component ?? EnsureComp<BitrunningPointsComponent>(accountUid);
                if (!AccountCurrent(snapshot.Owner, accountUid, component, snapshot.Before)) return false;
                readyAccounts.Add(accountUid, component);
            }
            BitrunningPointsComponent? ReadyComponent(EntityUid? uid, BitrunningPointsComponent? existing) =>
                uid is { } accountUid && readyAccounts.TryGetValue(accountUid, out var ready) ? ready : existing;
            if (!_e3.CurrentPublicFinalTicket(ticket) || accounts.Any(a =>
                !AccountCurrent(a.Owner, a.Account, ReadyComponent(a.Account, a.Component), a.Before))) return false;

            // Native objective timing: fifth finalized physical catch, before distinct real delivery/return.
            // Keep the reservation through all account mutations. The native points API is not a
            // transaction: any failure after an irreversible debit/credit is terminal and never replayed.
            // Public release still requires real adversarial native proof of this ordering.
            run.ObjectivePoints = 5;
            run.ObjectiveCompleted = true;
            run.Points = expectedPoints;
            var creditedByBody = new Dictionary<EntityUid, uint>();
            var credits = new Dictionary<EntityUid, (BitrunningPointsComponent Component, uint Points)>();
            foreach (var snapshot in accounts)
            {
                if (!_e3.CurrentPublicAwardCommit(ticket, expectedPoints)) return false;
                var owner = snapshot.Owner;
                var account = _bitrunningPoints.GetPointComp(owner.Body);
                var exactComponent = ReadyComponent(snapshot.Account, snapshot.Component);
                if (!AccountCurrent(owner, snapshot.Account, exactComponent, snapshot.Before) ||
                    account?.Owner != snapshot.Account || !ReferenceEquals(account?.Comp, exactComponent)) return false;
                if (account is not { } native || npReward == 0) continue; // normal native no-ID result
                if (exactComponent == null || !ReferenceEquals(native.Comp, exactComponent) ||
                    !_bitrunningPoints.AddPoints(native, npReward) ||
                    !AccountLive(native.Owner) || !TryComp<BitrunningPointsComponent>(native.Owner, out var actual) ||
                    !ReferenceEquals(actual, exactComponent) ||
                    actual.Points != Math.Min((ulong)uint.MaxValue, (ulong)snapshot.Before + npReward) ||
                    !AccountCurrent(owner, native.Owner, actual, actual.Points))
                    return false;
                creditedByBody[owner.Body] = actual.Points - snapshot.Before;
                credits.Add(native.Owner, (actual, actual.Points));
            }
            if (!_e3.CurrentPublicAwardCommit(ticket, expectedPoints) || accounts.Any(a =>
                a.Account is { } uid && credits.TryGetValue(uid, out var posted)
                    ? !AccountCurrent(a.Owner, uid, posted.Component, posted.Points)
                    : !AccountCurrent(a.Owner, a.Account, ReadyComponent(a.Account, a.Component), a.Before))) return false;
            committed = _e3.TryObservePublicFinalCommit(ticket);
            Dirty(scope.Server, run);
            if (!committed) return false;

            // Announce only the actual terminal committed result to the captured native participants.
            foreach (var owner in ticket.Participants)
            {
                if (!Exists(owner.Actor)) continue;
                var credited = creditedByBody.GetValueOrDefault(owner.Body);
                var text = credited > 0
                    ? Loc.GetString("bitrunning-objective-completed-rewards", ("server", serverReward), ("np", credited))
                    : Loc.GetString("bitrunning-objective-completed-server-only", ("server", serverReward));
                _popup.PopupEntity(text, owner.Actor, owner.Actor, PopupType.LargeCaution);
            }
            _audio.PlayPvs(run.ObjectiveRewardSound, scope.Server);
            _sparks.DoSparks(new EntityCoordinates(scope.Grid, scope.Policy.CacheCenter));
            return true;
        }
        finally
        {
            if (!committed)
            {
                _e3.FailPublicFinal(ticket);
                // Only this actual native returned UID, never another world token or prior crate.
                if (provisional is { } own && Exists(own) && !TerminatingOrDeleted(own) && !EntityManager.IsQueuedForDeletion(own)) QueueDel(own);
            }
        }
    }
}
