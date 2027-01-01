// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using System.Collections.Immutable;
using System.Linq;
using System.Security.Cryptography;
using Content.Arcane.Shared.Bitrunning.Prototypes;
using Robust.Shared.Map.Components;
using System.Numerics;
using System.Runtime.CompilerServices;
using Content.Arcane.Common.Bitrunning.Components;
using Content.Arcane.Server.Bitrunning.Components;
using Content.Arcane.Shared.Bitrunning;
using Content.Arcane.Shared.Bitrunning.Components;
using Content.Goobstation.Shared.Fishing.Components;
using Content.Shared.Item;
using Content.Shared.Power.EntitySystems;
using Content.Shared.Movement.Pulling.Components;
using Content.Arcane.Server.Bitrunning.Systems;
using Content.Shared.Storage;
using Content.Shared.Storage.Components;
using Robust.Shared.Map;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Dynamics;
using Robust.Shared.Physics.Events;

namespace Content.Arcane.Server.Fishing;

[RegisterComponent, UnsavedComponent]
public sealed partial class PublicEmeraldObjectiveTokenComponent : Component
{
    internal PrivateEmeraldE3LeaseSystem.PublicEmeraldReceiptGate? Gate;
}

public sealed partial class PrivateEmeraldE3LeaseSystem
{
    // Exact canonical public identity: approved provisional local 2/2 server, 60 NP,
    // standard native multiplier and one three-species local table. Historical private E3
    // remains distinct and never receives public objective/cache/currency authority.
    internal const string PublicEmeraldDomain = "EmeraldLake";
    internal const string PublicEmeraldMapPath = "/Maps/_Arcane/Bitrun/fishing/emerald-lake.yml";
    private const string PublicEmeraldMapSha = "0CD348D1EAF1808964F00C853A5832D3E0579C599F91E2D51466DF98E3BA561C";
    internal const string PublicTokenPrototype = "ArcaneEmeraldDockObjectiveCache";
    private const string PublicRewardPrototype = "CrateBitrunSecureReward";

    // One gate per actual immutable live scope. The registry does not keep a retired map alive.
    private readonly ConditionalWeakTable<PrivateEmeraldE3LeaseScope, PublicEmeraldReceiptGate> _publicReceiptGates = new();

    internal enum PublicCachePhase : byte { None, Reserved, Present, Failed }
    internal enum PublicDeliveryPhase : byte { None, Reserved, Delivered, Failed }

    internal sealed record PublicSensor(EntityUid Uid, BitrunningObjectiveDeliveryPointComponent Marker,
        TransformComponent Transform, PhysicsComponent Body, FixturesComponent Fixtures, Fixture Fixture, Vector2 Center);

    internal sealed record PublicEntryMarker(EntityUid Uid, Component Identity, TransformComponent Transform, Vector2 Center);

    internal sealed record PublicForge(EntityUid Uid, ByteforgeComponent Identity, TransformComponent Transform,
        EntityUid Map, EntityUid Grid, EntityCoordinates Coordinates);

    internal sealed record PublicToken(EntityUid Uid, BitrunningObjectiveCargoComponent Identity,
        TransformComponent Transform, PhysicsComponent Body, FixturesComponent Fixtures, Fixture Fixture,
        PublicEmeraldObjectiveTokenComponent Marker);

    // Tickets are matched by exact registered reference. Equal new records are not authority.
    internal sealed record PublicFinalTicket(PublicEmeraldReceiptGate Gate, PrivateEmeraldE3FinalCatch Final, int Ordinal,
        int PointsBefore, ImmutableArray<PrivateEmeraldE3LeaseAdmission> Participants, ImmutableHashSet<EntityUid> PriorTokens);
    internal sealed record PublicDeliveryTicket(PublicEmeraldReceiptGate Gate, PublicToken Token,
        PublicSensor Sensor, PublicForge Forge, int PulseBefore, int PointsBefore, ImmutableHashSet<EntityUid> PriorCrates);

    internal sealed class PublicEmeraldReceiptGate(PrivateEmeraldE3LeaseScope scope,
        PublicForge forge, ImmutableDictionary<EntityUid, PublicSensor> sensors, PublicEntryMarker spawn, PublicEntryMarker exit)
    {
        internal readonly PrivateEmeraldE3LeaseScope Scope = scope;
        internal readonly PublicForge Forge = forge;
        internal readonly ImmutableDictionary<EntityUid, PublicSensor> Sensors = sensors;
        internal readonly PublicEntryMarker Spawn = spawn;
        internal readonly PublicEntryMarker Exit = exit;
        internal readonly Dictionary<EntityUid, PrivateEmeraldE3FinalCatch> Credited = new();
        internal PublicFinalTicket? PendingFinal;
        internal PublicCachePhase CachePhase;
        internal PublicDeliveryPhase DeliveryPhase;
        internal PublicToken? Token;
        internal EntityUid? ProvisionalToken;
        internal BitrunningObjectiveCargoComponent? ProvisionalCargo;
        internal TransformComponent? ProvisionalTransform;
        internal PublicEmeraldObjectiveTokenComponent? ProvisionalMarker;
        internal bool FinalFailed;
        internal int? CompletedServerPoints;
        internal PublicDeliveryTicket? Delivery;
        internal EntityUid? ProvisionalReward;
        internal EntityStorageComponent? RewardStorage;
        internal ImmutableHashSet<EntityUid> InitialRewardContents = ImmutableHashSet<EntityUid>.Empty;
        internal ImmutableHashSet<EntityUid> FilledRewardContents = ImmutableHashSet<EntityUid>.Empty;
    }

    private bool PublicDefinitionFields(BitrunningVirtualDomainPrototype d) =>
        d.ID == PublicEmeraldDomain && d.MapPath.CanonPath == PublicEmeraldMapPath && d.IsFishing &&
        d.Difficulty == BitrunningDifficulty.Peaceful && d.HiddenUntilScanned && d.RequiredScannerTier == 1 && d.NameRevealPointBuffer == 5 &&
        d.Cost == 2 && d.ServerRewardPoints == 2 && d.BitrunningRewardPoints == 60 &&
        d.RandomServerBonusPoints == 0 && d.RandomBitrunningBonusPoints == 0 &&
        d.FishingEnvironmentProfile?.Id == PublicEmeraldDomain && d.FishingLighting == null &&
        d.RewardLootDifficulty == null && d.CompletionLoot.Count == 0 && d.ObjectiveType == BitrunningObjectiveType.CatchFish &&
        d.ObjectiveTypePool.Length == 0 && d.ObjectiveTargetByType.Count == 0 && d.ObjectiveTarget == 5 &&
        d.SpawnRewardCacheOnObjectiveComplete && !d.AutoStopOnObjectiveComplete && !d.AllowDiskModifications &&
        !d.AllowProfileLoad && !d.DeleteAvatarOnDisconnect && !d.IsModular && !d.HasSecondaryObjectives;

    internal bool MatchesPublicFixture(BitrunningVirtualDomainPrototype definition, bool randomized)
    {
        if (randomized || !PublicDefinitionFields(definition) ||
            !_protos.TryIndex<BitrunningVirtualDomainPrototype>(PublicEmeraldDomain, out var current) || !ReferenceEquals(current, definition) ||
            _resources.UserData.Exists(definition.MapPath) || !_resources.TryContentFileRead(definition.MapPath, out var stream)) return false;
        using (stream) return Convert.ToHexString(SHA256.HashData(stream)) == PublicEmeraldMapSha;
    }

    private bool PublicScopeCurrent(PrivateEmeraldE3LeaseScope s) =>
        Running(s) && ReferenceEquals(s.Policy, PublicEmeraldPolicy) && PublicDefinitionFields(s.Definition) && CurrentTable(s) &&
        !s.Run.WasRandomizedRun && s.Run.ObjectiveType == BitrunningObjectiveType.CatchFish && s.Run.ObjectiveGoal == 5 &&
        s.Run.CompletionRewardCachePrototype.Id == "BitrunningObjectiveCacheStructure" && s.Run.RewardCachePrototype.Id == PublicRewardPrototype &&
        s.Run.DeliveryPeacefulLootTable.Id == "BitrunningDeliveryPeacefulLoot" &&
        CurrentCacheAnchor(s) && s.Run.HasExplicitCacheMarker && s.Run.CacheCoordinates == new EntityCoordinates(s.Grid, s.Policy.CacheCenter);

    private bool RegisteredPublicGate(PublicEmeraldReceiptGate gate) =>
        _publicReceiptGates.TryGetValue(gate.Scope, out var actual) && ReferenceEquals(actual, gate) &&
        PublicScopeCurrent(gate.Scope) && CurrentPublicEntryMarkers(gate);

    private bool ReadyPublicScope(PrivateEmeraldE3LeaseScope s) => ReferenceEquals(s.Policy, PublicEmeraldPolicy) && s.Bound &&
        Live(s.Server) && Live(s.Map) && Live(s.Grid) && s.Run.State == BitrunningServerState.Ready &&
        s.Run.CurrentDomain == null && s.Run.DomainMapUid == null && s.Run.DomainGridUid == null && s.Run.ActiveConnections.Count == 0 &&
        _scopes.TryGetValue(s.Server, out var exact) && ReferenceEquals(exact, s) &&
        TryComp<QuantumServerComponent>(s.Server, out var current) && ReferenceEquals(current, s.Run) &&
        TryComp<PrivateEmeraldE3LeaseMapComponent>(s.Map, out var marker) && ReferenceEquals(marker, s.Marker) && ReferenceEquals(marker.Scope, s) &&
        TryComp<MapComponent>(s.Map, out var map) && map.MapId == s.MapId && Transform(s.Grid).MapUid == s.Map &&
        PublicDefinitionFields(s.Definition) && CurrentTable(s) && CurrentCacheAnchor(s) && s.Final.Count == 0 &&
        s.Run.CompletionRewardCachePrototype.Id == "BitrunningObjectiveCacheStructure" && s.Run.RewardCachePrototype.Id == PublicRewardPrototype &&
        s.Run.DeliveryPeacefulLootTable.Id == "BitrunningDeliveryPeacefulLoot" &&
        s.Admissions.Count == 0 && s.Casts.Count == 0 && s.Stock.Count == 48 &&
        s.Stock.Values.All(item => Original(s, item) && InSlot(item.Uid, item.Home, s)) && s.Waters.Values.All(w => CurrentWater(s, w));

    private bool CurrentPublicEntryMarkers(PublicEmeraldReceiptGate gate)
    {
        var s = gate.Scope;
        return Prototype(gate.Spawn.Uid, "BitrunningAvatarSpawnMarker", s) &&
            TryComp<BitrunningAvatarSpawnMarkerComponent>(gate.Spawn.Uid, out var spawn) && ReferenceEquals(spawn, gate.Spawn.Identity) &&
            TryComp(gate.Spawn.Uid, out TransformComponent? spawnTx) && ReferenceEquals(spawnTx, gate.Spawn.Transform) &&
            spawnTx.Coordinates == new EntityCoordinates(s.Grid, gate.Spawn.Center) &&
            Prototype(gate.Exit.Uid, "BitrunningExitMarker", s) &&
            TryComp<BitrunningExitMarkerComponent>(gate.Exit.Uid, out var exit) && ReferenceEquals(exit, gate.Exit.Identity) &&
            TryComp(gate.Exit.Uid, out TransformComponent? exitTx) && ReferenceEquals(exitTx, gate.Exit.Transform) &&
            exitTx.Coordinates == new EntityCoordinates(s.Grid, gate.Exit.Center) &&
            s.Run.SpawnCoordinates == spawnTx.Coordinates && s.Run.ExitCoordinates == exitTx.Coordinates && s.Run.GoalCoordinates == exitTx.Coordinates;
    }

    private bool CurrentSensor(PrivateEmeraldE3LeaseScope s, PublicSensor sensor) =>
        Prototype(sensor.Uid, "BitrunningObjectiveCacheDeliveryPointMarker", s) &&
        TryComp<BitrunningObjectiveDeliveryPointComponent>(sensor.Uid, out var marker) && ReferenceEquals(marker, sensor.Marker) &&
        TryComp(sensor.Uid, out TransformComponent? tx) && ReferenceEquals(tx, sensor.Transform) &&
        tx.Coordinates == new EntityCoordinates(s.Grid, sensor.Center) &&
        TryComp<PhysicsComponent>(sensor.Uid, out var body) && ReferenceEquals(body, sensor.Body) &&
        body.BodyType == BodyType.Static && TryComp<FixturesComponent>(sensor.Uid, out var fixtures) &&
        ReferenceEquals(fixtures, sensor.Fixtures) && fixtures.Fixtures.TryGetValue("sensor", out var fixture) &&
        ReferenceEquals(fixture, sensor.Fixture);

    private bool CurrentForge(PrivateEmeraldE3LeaseScope s, PublicForge forge) =>
        Live(forge.Uid) && s.Run.LinkedByteforge == forge.Uid &&
        TryComp<ByteforgeComponent>(forge.Uid, out var live) && ReferenceEquals(live, forge.Identity) &&
        live.LinkedServer == s.Server && TryComp(forge.Uid, out TransformComponent? tx) &&
        ReferenceEquals(tx, forge.Transform) && tx.MapUid == forge.Map && tx.GridUid == forge.Grid && tx.Coordinates == forge.Coordinates &&
        Transform(s.Server).MapUid == forge.Map && Transform(s.Server).GridUid == forge.Grid && forge.Map != s.Map;

    private bool CurrentForgePowered(PrivateEmeraldE3LeaseScope s, PublicForge forge) =>
        CurrentForge(s, forge) && EntityManager.System<SharedPowerReceiverSystem>().IsPowered(forge.Uid);

    // Prepare the actual native marker/forge/sensor references while the host is still Ready.
    // This local object has no authority until native boot resolves actual marker coordinates and activates it.
    internal bool TryPreparePublicReceiptGate(EntityUid server, EntityUid map, EntityUid grid,
        BitrunningVirtualDomainPrototype definition, out PublicEmeraldReceiptGate gate)
    {
        gate = default!;
        if (!_scopes.TryGetValue(server, out var s) || s.Map != map || s.Grid != grid || !ReferenceEquals(s.Definition, definition) ||
            !ReadyPublicScope(s) || _publicReceiptGates.TryGetValue(s, out _) ||
            s.Run.LinkedByteforge is not { } forgeUid || !Live(forgeUid) ||
            !TryComp<ByteforgeComponent>(forgeUid, out var forgeComp) || !TryComp(forgeUid, out TransformComponent? forgeTx) ||
            forgeTx.MapUid is not { } forgeMap || forgeTx.GridUid is not { } forgeGrid)
            return false;
        var forge = new PublicForge(forgeUid, forgeComp, forgeTx, forgeMap, forgeGrid, forgeTx.Coordinates);
        if (!CurrentForgePowered(s, forge)) return false;
        var sensors = ImmutableDictionary.CreateBuilder<EntityUid, PublicSensor>();
        var centers = new HashSet<Vector2> { new(4.5f, 28.5f), new(5.5f, 27.5f) };
        var query = AllEntityQuery<BitrunningObjectiveDeliveryPointComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var marker, out var tx))
        {
            if (tx.MapUid != s.Map) continue;
            if (!centers.Remove(tx.Coordinates.Position) || !TryComp<PhysicsComponent>(uid, out var body) ||
                !TryComp<FixturesComponent>(uid, out var fixtures) || !fixtures.Fixtures.TryGetValue("sensor", out var fixture)) return false;
            var sensor = new PublicSensor(uid, marker, tx, body, fixtures, fixture, tx.Coordinates.Position);
            if (!CurrentSensor(s, sensor)) return false;
            sensors.Add(uid, sensor);
        }
        PublicEntryMarker? spawn = null;
        PublicEntryMarker? exit = null;
        var spawnMarkers = AllEntityQuery<BitrunningAvatarSpawnMarkerComponent, TransformComponent>();
        while (spawnMarkers.MoveNext(out var uid, out var marker, out var tx))
        {
            if (tx.MapUid != s.Map) continue;
            if (spawn != null || !Prototype(uid, "BitrunningAvatarSpawnMarker", s) ||
                tx.Coordinates != new EntityCoordinates(s.Grid, new Vector2(7.5f, 29.5f))) return false;
            spawn = new(uid, marker, tx, tx.Coordinates.Position);
        }
        var exitMarkers = AllEntityQuery<BitrunningExitMarkerComponent, TransformComponent>();
        while (exitMarkers.MoveNext(out var uid, out var marker, out var tx))
        {
            if (tx.MapUid != s.Map) continue;
            if (exit != null || !Prototype(uid, "BitrunningExitMarker", s) ||
                tx.Coordinates != new EntityCoordinates(s.Grid, new Vector2(5.5f, 34.5f))) return false;
            exit = new(uid, marker, tx, tx.Coordinates.Position);
        }
        if (centers.Count != 0 || sensors.Count != 2 || spawn == null || exit == null ||
            !PublicMarkerRoster(s) || !ReadyPublicScope(s)) return false;
        gate = new(s, forge, sensors.ToImmutable(), spawn, exit);
        return true;
    }

    private bool PublicMarkerRoster(PrivateEmeraldE3LeaseScope s)
    {
        int Count<T>() where T : IComponent
        {
            var count = 0;
            var query = AllEntityQuery<T, TransformComponent>();
            while (query.MoveNext(out var uid, out _, out var tx))
                if (tx.MapUid == s.Map && Live(uid)) count++;
            return count;
        }
        return Count<BitrunningAvatarSpawnMarkerComponent>() == 1 && Count<BitrunningExitMarkerComponent>() == 1 &&
            Count<BitrunningRewardCacheSpawnMarkerComponent>() == 1 && Count<BitrunningObjectiveDeliveryPointComponent>() == 2 &&
            Count<BitrunningGoalMarkerComponent>() == 0 && Count<BitrunningObjectivePointComponent>() == 0 &&
            Count<BitrunningObjectiveCargoComponent>() == 0;
    }

    internal bool TryActivatePreparedPublicReceiptGate(PublicEmeraldReceiptGate gate)
    {
        var s = gate.Scope;
        if (!PublicScopeCurrent(s) || !CurrentPublicEntryMarkers(gate) || !PublicMarkerRoster(s) ||
            !CurrentForgePowered(s, gate.Forge) || gate.Sensors.Count != 2 || !gate.Sensors.Values.All(v => CurrentSensor(s, v)) ||
            s.Run.ObjectivePoints != 0 || s.Run.ObjectiveCompleted || s.Run.CompletionLootDelivered || s.Run.ActiveConnections.Count != 0 ||
            s.Final.Count != 0 || s.Admissions.Count != 0 || s.Casts.Count != 0 || s.Stock.Count != 48 ||
            !s.Stock.Values.All(item => Original(s, item) && InSlot(item.Uid, item.Home, s)) || !s.Waters.Values.All(w => CurrentWater(s, w)) ||
            _publicReceiptGates.TryGetValue(s, out _)) return false;
        _publicReceiptGates.Add(s, gate);
        return RegisteredPublicGate(gate);
    }

    internal void CancelPublicBoot(EntityUid server, EntityUid map, EntityUid grid)
    {
        if (!_scopes.TryGetValue(server, out var s) || !ReferenceEquals(s.Policy, PublicEmeraldPolicy) || s.Map != map || s.Grid != grid) return;
        s.Bound = false;
        _publicReceiptGates.Remove(s);
        _scopes.Remove(server);
    }

    internal readonly record struct PublicEmeraldReceiptSnapshot(Guid Generation, EntityUid Map, EntityUid Grid, int Credited,
        EntityUid? Token, bool FinalFailed, bool DeliveryComplete, EntityUid? Reward, int? CompletedServerPoints,
        EntityUid Forge, PublicCachePhase CachePhase, PublicDeliveryPhase DeliveryPhase);

    // Native QA/diagnostics observation only, no action/authority path. Historical actual UID remains after deletion.
    internal bool TryReadPublicReceipt(EntityUid server, out PublicEmeraldReceiptSnapshot snapshot)
    {
        snapshot = default;
        if (!_scopes.TryGetValue(server, out var s) || !_publicReceiptGates.TryGetValue(s, out var gate) || !RegisteredPublicGate(gate)) return false;
        snapshot = new(s.Generation, s.Map, s.Grid, gate.Credited.Count, gate.Token?.Uid ?? gate.ProvisionalToken,
            gate.FinalFailed, gate.DeliveryPhase == PublicDeliveryPhase.Delivered, gate.ProvisionalReward,
            gate.CompletedServerPoints, gate.Forge.Uid, gate.CachePhase, gate.DeliveryPhase);
        return true;
    }

    // The existing guarded physical finalizer adds the exact immutable original record only
    // after accepted native TryThrow. We never accept a synthetic event or a caller's copy.
    private bool PublicFinalEvidence(PublicEmeraldReceiptGate gate, PrivateEmeraldE3FinalCatch final)
    {
        var s = gate.Scope;
        return RegisteredPublicGate(gate) && final.Generation == s.Generation &&
            s.Final.TryGetValue(final.Fish, out var recorded) && ReferenceEquals(recorded, final) &&
            s.Admissions.TryGetValue(final.Actor, out var owner) && owner.Key == final.Admission && CurrentOwner(s, owner) &&
            s.Stock.TryGetValue(final.Portion, out var portion) && portion.Kind == PrivateEmeraldE3LeaseKind.Portion &&
            portion.State == PrivateEmeraldE3LeaseState.Spent && ReferenceEquals(portion.Owner, owner) && Deleted(final.Portion) &&
            s.Stock.TryGetValue(final.Rod, out var rod) && rod.Kind == PrivateEmeraldE3LeaseKind.Rod &&
            ReferenceEquals(rod.Owner, owner) && Original(s, rod) &&
            Prototype(final.Fish, final.Species.Id, s) && HasComp<FishComponent>(final.Fish) && HasComp<ItemComponent>(final.Fish) &&
            TryComp<PrivateEmeraldE3FishComponent>(final.Fish, out var fishMarker) && ReferenceEquals(fishMarker.Scope, s);
    }

    // Reserve BEFORE any objective/cache callback. This is only a typed fact reservation,
    // not a call to AddObjectiveProgress, CompleteObjective, Spawn, or AwardParticipants.
    internal bool TryReservePublicFinal(PublicEmeraldReceiptGate gate, PrivateEmeraldE3FinalCatch final,
        out PublicFinalTicket ticket)
    {
        ticket = default!;
        var s = gate.Scope;
        var ordinal = gate.Credited.Count + 1;
        if (gate.FinalFailed || gate.PendingFinal != null || gate.CachePhase != PublicCachePhase.None ||
            ordinal > 5 || s.Final.Count != ordinal || s.Run.ObjectivePoints != ordinal - 1 || s.Run.ObjectiveCompleted ||
            !PublicFinalEvidence(gate, final) || gate.Credited.ContainsKey(final.Fish) ||
            gate.Credited.Values.Any(f => f.Portion == final.Portion || f.Lure == final.Lure || f.Nonce == final.Nonce))
            return false;
        var participants = ImmutableArray<PrivateEmeraldE3LeaseAdmission>.Empty;
        var priorTokens = ImmutableHashSet<EntityUid>.Empty;
        if (ordinal == 5)
        {
            var owners = ImmutableArray.CreateBuilder<PrivateEmeraldE3LeaseAdmission>();
            foreach (var actor in s.Run.ActiveConnections)
            {
                if (!s.Admissions.TryGetValue(actor, out var owner) || !CurrentOwner(s, owner)) return false;
                owners.Add(owner);
            }
            participants = owners.ToImmutable();
            if (participants.IsEmpty || participants.Select(a => a.Body).Distinct().Count() != participants.Length) return false;
            var tokens = ImmutableHashSet.CreateBuilder<EntityUid>();
            var query = AllEntityQuery<MetaDataComponent, TransformComponent>();
            while (query.MoveNext(out var uid, out var meta, out var tx))
                if (tx.MapUid == s.Map && tx.GridUid == s.Grid && meta.EntityPrototype?.ID == PublicTokenPrototype)
                    tokens.Add(uid);
            priorTokens = tokens.ToImmutable();
            if (!priorTokens.IsEmpty) return false;
        }
        ticket = new PublicFinalTicket(gate, final, ordinal, s.Run.Points, participants, priorTokens);
        gate.PendingFinal = ticket;
        if (ordinal == 5) gate.CachePhase = PublicCachePhase.Reserved;
        return true;
    }

    private bool PendingPublicFinal(PublicFinalTicket ticket) =>
        RegisteredPublicGate(ticket.Gate) && !ticket.Gate.FinalFailed &&
        ReferenceEquals(ticket.Gate.PendingFinal, ticket) && PublicFinalEvidence(ticket.Gate, ticket.Final);

    private bool PublicParticipantsCurrent(PublicFinalTicket ticket) => ticket.Ordinal == 5 &&
        ticket.Participants.Length == ticket.Gate.Scope.Run.ActiveConnections.Count &&
        ticket.Participants.Select(a => a.Actor).ToHashSet().SetEquals(ticket.Gate.Scope.Run.ActiveConnections) &&
        ticket.Participants.Select(a => a.Body).Distinct().Count() == ticket.Participants.Length &&
        ticket.Participants.All(a => CurrentOwner(ticket.Gate.Scope, a));

    internal bool CurrentPublicFinalTicket(PublicFinalTicket ticket) => PendingPublicFinal(ticket) &&
        ticket.Gate.Scope.Run.ObjectivePoints == ticket.Ordinal - 1 && !ticket.Gate.Scope.Run.ObjectiveCompleted &&
        ticket.Gate.Scope.Run.Points == ticket.PointsBefore &&
        (ticket.Ordinal < 5 || PublicParticipantsCurrent(ticket) && CurrentForge(ticket.Gate.Scope, ticket.Gate.Forge) &&
            (ticket.Gate.CachePhase == PublicCachePhase.Reserved || ticket.Gate.CachePhase == PublicCachePhase.Present &&
                ticket.Gate.Token is { } token && CurrentPublicToken(ticket.Gate, token)));

    internal bool CurrentPublicAwardCommit(PublicFinalTicket ticket, int expectedPoints) => PendingPublicFinal(ticket) &&
        PublicParticipantsCurrent(ticket) && CurrentForge(ticket.Gate.Scope, ticket.Gate.Forge) &&
        ticket.Gate.Scope.Run.ObjectiveCompleted && ticket.Gate.Scope.Run.ObjectivePoints == 5 &&
        ticket.Gate.Scope.Run.Points == expectedPoints && ticket.Gate.CachePhase == PublicCachePhase.Present &&
        ticket.Gate.Token is { } token && CurrentPublicToken(ticket.Gate, token);

    // This is the actual post-physical-final caller in LandE3. Public evidence can never fall
    // back to the private cache or generic objective; additional physical sixth+ fish earn no second reward.
    internal void CompleteAfterPhysicalFinal(PrivateEmeraldE3CastPlan p, EntityUid actualFish)
    {
        var s = p.Scope;
        if (s.Policy.Domain != PublicEmeraldDomain)
        {
            CompletePrivateCache(p);
            return;
        }
        if (!_publicReceiptGates.TryGetValue(s, out var gate) || !RegisteredPublicGate(gate) ||
            gate.Credited.Count == 5 || gate.FinalFailed || !s.Final.TryGetValue(actualFish, out var final)) return;
        if (!TryReservePublicFinal(gate, final, out var ticket))
        {
            gate.FinalFailed = true;
            return;
        }
        if (!EntityManager.System<QuantumServerSystem>().TryCommitPublicEmeraldFinal(ticket)) FailPublicFinal(ticket);
    }

    private bool CurrentPublicToken(PublicEmeraldReceiptGate gate, PublicToken token, bool marked = false) =>
        RegisteredPublicGate(gate) && Prototype(token.Uid, PublicTokenPrototype, gate.Scope) &&
        MetaData(token.Uid).EntityLifeStage == EntityLifeStage.MapInitialized &&
        TryComp<BitrunningObjectiveCargoComponent>(token.Uid, out var cargo) && ReferenceEquals(cargo, token.Identity) &&
        HasComp<BitrunningDeliveredObjectiveCargoComponent>(token.Uid) == marked &&
        TryComp<PublicEmeraldObjectiveTokenComponent>(token.Uid, out var marker) && ReferenceEquals(marker, token.Marker) &&
        ReferenceEquals(marker.Gate, gate) && (MetaData(token.Uid).Flags & MetaDataFlags.ExtraTransformEvents) != 0 &&
        !HasComp<StorageComponent>(token.Uid) && !HasComp<EntityStorageComponent>(token.Uid) &&
        TryComp(token.Uid, out TransformComponent? tx) && ReferenceEquals(tx, token.Transform) && !tx.Anchored &&
        TryComp<PhysicsComponent>(token.Uid, out var body) && ReferenceEquals(body, token.Body) && body.BodyType == BodyType.Dynamic &&
        HasComp<PullableComponent>(token.Uid) && TryComp<FixturesComponent>(token.Uid, out var fixtures) &&
        ReferenceEquals(fixtures, token.Fixtures) && fixtures.Fixtures.TryGetValue("fix1", out var fixture) &&
        ReferenceEquals(fixture, token.Fixture);

    // Actual native CreateEntityUninitialized returns before insertion/startup. Register the
    // exact provisional UID and its native component references BEFORE SetCoordinates and startup.
    // The dedicated inherited prototype already denies generic cargo during component loading.
    internal bool TryStagePublicTokenBeforeStartup(PublicFinalTicket ticket, EntityUid cargo)
    {
        var gate = ticket.Gate;
        if (!ReferenceEquals(gate.PendingFinal, ticket) || ticket.Ordinal != 5 ||
            gate.CachePhase != PublicCachePhase.Reserved || gate.ProvisionalToken != null) return false;
        gate.ProvisionalToken = cargo;
        if (!PendingPublicFinal(ticket) || gate.Scope.Run.ObjectivePoints != 4 || gate.Scope.Run.ObjectiveCompleted ||
            ticket.PriorTokens.Contains(cargo) || !Live(cargo) || !TryComp(cargo, out MetaDataComponent? meta) ||
            meta.EntityPrototype?.ID != PublicTokenPrototype || meta.EntityLifeStage != EntityLifeStage.PreInit ||
            HasComp<PublicEmeraldObjectiveTokenComponent>(cargo) ||
            !TryComp<BitrunningObjectiveCargoComponent>(cargo, out var identity) ||
            !TryComp(cargo, out TransformComponent? tx) || tx.ParentUid.IsValid() || tx.MapUid != null || tx.GridUid != null)
        {
            FailPublicFinal(ticket);
            return false;
        }
        var marker = AddComp<PublicEmeraldObjectiveTokenComponent>(cargo);
        marker.Gate = gate;
        _meta.AddFlag(cargo, MetaDataFlags.ExtraTransformEvents);
        gate.ProvisionalCargo = identity;
        gate.ProvisionalTransform = tx;
        gate.ProvisionalMarker = marker;
        if (!CurrentStagedPublicToken(ticket, cargo, false))
        {
            FailPublicFinal(ticket);
            return false;
        }
        return true;
    }

    internal bool CurrentStagedPublicToken(PublicFinalTicket ticket, EntityUid cargo, bool placed)
    {
        var gate = ticket.Gate;
        var s = gate.Scope;
        if (!PendingPublicFinal(ticket) || gate.CachePhase != PublicCachePhase.Reserved || gate.ProvisionalToken != cargo ||
            !Live(cargo) || !TryComp(cargo, out MetaDataComponent? meta) ||
            meta.EntityPrototype?.ID != PublicTokenPrototype || meta.EntityLifeStage != EntityLifeStage.PreInit ||
            !TryComp<BitrunningObjectiveCargoComponent>(cargo, out var identity) || !ReferenceEquals(identity, gate.ProvisionalCargo) ||
            !TryComp<PublicEmeraldObjectiveTokenComponent>(cargo, out var marker) || !ReferenceEquals(marker, gate.ProvisionalMarker) ||
            !ReferenceEquals(marker.Gate, gate) || (meta.Flags & MetaDataFlags.ExtraTransformEvents) == 0 ||
            !TryComp(cargo, out TransformComponent? tx) || !ReferenceEquals(tx, gate.ProvisionalTransform)) return false;
        return placed ? tx.ParentUid == s.Grid && tx.Coordinates == new EntityCoordinates(s.Grid, s.Policy.CacheCenter) :
            !tx.ParentUid.IsValid() && tx.MapUid == null && tx.GridUid == null;
    }

    // The same native initialized UID, never allocate/retry an alternative crate.
    internal bool TryCapturePublicToken(PublicFinalTicket ticket, EntityUid cargo)
    {
        var gate = ticket.Gate;
        var s = gate.Scope;
        if (!ReferenceEquals(gate.PendingFinal, ticket) || ticket.Ordinal != 5 ||
            gate.CachePhase != PublicCachePhase.Reserved || gate.ProvisionalToken != cargo) return false;
        gate.CachePhase = PublicCachePhase.Failed;
        if (!PendingPublicFinal(ticket) || s.Run.ObjectivePoints != 4 || s.Run.ObjectiveCompleted ||
            !Prototype(cargo, PublicTokenPrototype, s) || MetaData(cargo).EntityLifeStage != EntityLifeStage.MapInitialized ||
            !TryComp<BitrunningObjectiveCargoComponent>(cargo, out var identity) || !ReferenceEquals(identity, gate.ProvisionalCargo) ||
            !TryComp(cargo, out TransformComponent? tx) || !ReferenceEquals(tx, gate.ProvisionalTransform) ||
            tx.Coordinates != new EntityCoordinates(s.Grid, s.Policy.CacheCenter) ||
            !TryComp<PhysicsComponent>(cargo, out var body) || !TryComp<FixturesComponent>(cargo, out var fixtures) ||
            !fixtures.Fixtures.TryGetValue("fix1", out var fixture) ||
            !TryComp<PublicEmeraldObjectiveTokenComponent>(cargo, out var marker) || !ReferenceEquals(marker, gate.ProvisionalMarker))
        {
            gate.FinalFailed = true;
            return false;
        }
        var token = new PublicToken(cargo, identity, tx, body, fixtures, fixture, marker);
        if (!CurrentPublicToken(gate, token) || !PendingPublicFinal(ticket))
        {
            gate.FinalFailed = true;
            return false;
        }
        gate.Token = token;
        gate.CachePhase = PublicCachePhase.Present;
        return true;
    }

    // Called only AFTER the separately approved native objective/award commit. It never
    // performs or validates an invented reward amount. Until that integration is supplied,
    // no actual public objective or station currency is granted.
    internal bool TryObservePublicFinalCommit(PublicFinalTicket ticket)
    {
        var gate = ticket.Gate;
        var s = gate.Scope;
        if (!ReferenceEquals(gate.PendingFinal, ticket)) return false;
        if (!PendingPublicFinal(ticket))
        {
            FailPublicFinal(ticket);
            return false;
        }
        if (s.Run.ObjectivePoints != ticket.Ordinal || s.Run.ObjectiveCompleted != (ticket.Ordinal == 5) ||
            (ticket.Ordinal == 5 && (gate.CachePhase != PublicCachePhase.Present ||
                gate.Token is not { } token || !CurrentPublicToken(gate, token))) ||
            !gate.Credited.TryAdd(ticket.Final.Fish, ticket.Final))
        {
            gate.FinalFailed = true;
            if (ticket.Ordinal == 5) gate.CachePhase = PublicCachePhase.Failed;
            return false;
        }
        gate.PendingFinal = null;
        if (ticket.Ordinal == 5) gate.CompletedServerPoints = s.Run.Points;
        return true;
    }

    internal void FailPublicFinal(PublicFinalTicket ticket)
    {
        if (!ReferenceEquals(ticket.Gate.PendingFinal, ticket)) return;
        ticket.Gate.FinalFailed = true;
        if (ticket.Ordinal == 5) ticket.Gate.CachePhase = PublicCachePhase.Failed;
    }

    // Actual native sensor only. The caller must pass the native event, not a generic cargo request.
    internal bool TryReservePublicDeliveryFromNativeSensor(EntityUid server, EntityUid sensorUid,
        in StartCollideEvent collision, out PublicDeliveryTicket ticket)
    {
        ticket = default!;
        return _scopes.TryGetValue(server, out var scope) && _publicReceiptGates.TryGetValue(scope, out var gate) &&
            TryReservePublicDelivery(gate, sensorUid, collision, out ticket);
    }

    // Only the native sensor handler may call here. StartCollideEvent's constructor
    // is engine-internal: compare actual body and fixture references as well as native IDs.
    internal bool TryReservePublicDelivery(PublicEmeraldReceiptGate gate, EntityUid sensorUid,
        in StartCollideEvent collision, out PublicDeliveryTicket ticket)
    {
        ticket = default!;
        var s = gate.Scope;
        if (!RegisteredPublicGate(gate) || gate.FinalFailed || gate.PendingFinal != null ||
            gate.Credited.Count != 5 || s.Run.ObjectivePoints != 5 || !s.Run.ObjectiveCompleted ||
            gate.CompletedServerPoints != s.Run.Points || s.Run.CompletionLootDelivered ||
            gate.CachePhase != PublicCachePhase.Present || gate.DeliveryPhase != PublicDeliveryPhase.None ||
            gate.Delivery != null || gate.Token is not { } token || !CurrentPublicToken(gate, token) ||
            !gate.Sensors.TryGetValue(sensorUid, out var sensor) || !CurrentSensor(s, sensor) || !CurrentForgePowered(s, gate.Forge) ||
            !s.Admissions.Values.Any(owner => CurrentOwner(s, owner)) ||
            collision.OurEntity != sensor.Uid || collision.OtherEntity != token.Uid ||
            collision.OurFixtureId != "sensor" || collision.OtherFixtureId != "fix1" ||
            !ReferenceEquals(collision.OurBody, sensor.Body) || !ReferenceEquals(collision.OtherBody, token.Body) ||
            !ReferenceEquals(collision.OurFixture, sensor.Fixture) || !ReferenceEquals(collision.OtherFixture, token.Fixture))
            return false;
        var prior = ImmutableHashSet.CreateBuilder<EntityUid>();
        var query = AllEntityQuery<MetaDataComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var meta, out var tx))
            if (tx.MapUid == gate.Forge.Map && tx.GridUid == gate.Forge.Grid && meta.EntityPrototype?.ID == PublicRewardPrototype)
                prior.Add(uid);
        ticket = new(gate, token, sensor, gate.Forge, gate.Forge.Identity.VisualPulseSerial, s.Run.Points, prior.ToImmutable());
        gate.Delivery = ticket;
        gate.DeliveryPhase = PublicDeliveryPhase.Reserved;
        return true;
    }

    internal bool CurrentPublicDeliveryTicket(PublicDeliveryTicket ticket) => CurrentPublicDeliveryTicketCore(ticket, false);

    private bool CurrentPublicDeliveryTicketCore(PublicDeliveryTicket ticket, bool marked)
    {
        var gate = ticket.Gate;
        var s = gate.Scope;
        return RegisteredPublicGate(gate) && gate.DeliveryPhase == PublicDeliveryPhase.Reserved &&
            !gate.FinalFailed && gate.PendingFinal == null && gate.Credited.Count == 5 &&
            gate.CachePhase == PublicCachePhase.Present && s.Run.ObjectiveCompleted && s.Run.ObjectivePoints == 5 &&
            gate.CompletedServerPoints == ticket.PointsBefore && s.Admissions.Values.Any(owner => CurrentOwner(s, owner)) &&
            ReferenceEquals(gate.Delivery, ticket) && ReferenceEquals(gate.Token, ticket.Token) &&
            ReferenceEquals(gate.Forge, ticket.Forge) && CurrentPublicToken(gate, ticket.Token, marked) &&
            CurrentSensor(s, ticket.Sensor) && CurrentForgePowered(s, ticket.Forge) && s.Run.Points == ticket.PointsBefore &&
            ticket.Forge.Identity.VisualPulseSerial == ticket.PulseBefore && !s.Run.CompletionLootDelivered;
    }

    internal bool CurrentPublicRewardStaging(PublicDeliveryTicket ticket) =>
        CurrentPublicDeliveryTicket(ticket) && PublicRewardCurrent(ticket, out _);

    internal bool CurrentPublicDeliveryAfterNativeMark(PublicDeliveryTicket ticket) =>
        CurrentPublicDeliveryTicketCore(ticket, true) && PublicRewardCurrent(ticket, out var storage) &&
        !ticket.Gate.FilledRewardContents.IsEmpty && ticket.Gate.FilledRewardContents.SetEquals(storage.Contents.ContainedEntities);

    // The existing real reward crate inherits native clothing fill. Record the initial
    // contents so "nonempty" alone cannot masquerade as actual approved table output.
    internal bool TryCapturePublicReward(PublicDeliveryTicket ticket, EntityUid reward)
    {
        var gate = ticket.Gate;
        if (!ReferenceEquals(gate.Delivery, ticket) || gate.DeliveryPhase != PublicDeliveryPhase.Reserved ||
            gate.ProvisionalReward != null) return false;
        gate.ProvisionalReward = reward;
        if (!CurrentPublicDeliveryTicket(ticket) || !Live(reward) || ticket.PriorCrates.Contains(reward) || reward == ticket.Token.Uid ||
            MetaData(reward).EntityPrototype?.ID != PublicRewardPrototype ||
            Transform(reward).MapUid != ticket.Forge.Map || Transform(reward).GridUid != ticket.Forge.Grid ||
            Transform(reward).Coordinates != ticket.Forge.Transform.Coordinates ||
            !TryComp<EntityStorageComponent>(reward, out var storage) || !PublicRewardContentsExact(reward, storage))
        {
            gate.DeliveryPhase = PublicDeliveryPhase.Failed;
            return false;
        }
        gate.RewardStorage = storage;
        gate.InitialRewardContents = storage.Contents.ContainedEntities.ToImmutableHashSet();
        return true;
    }

    private bool PublicRewardCurrent(PublicDeliveryTicket ticket, out EntityStorageComponent storage)
    {
        var gate = ticket.Gate;
        storage = default!;
        if (gate.ProvisionalReward is not { } reward || !Live(reward) ||
            MetaData(reward).EntityPrototype?.ID != PublicRewardPrototype ||
            Transform(reward).MapUid != ticket.Forge.Map || Transform(reward).GridUid != ticket.Forge.Grid ||
            Transform(reward).Coordinates != ticket.Forge.Coordinates ||
            !TryComp<EntityStorageComponent>(reward, out var current) || !ReferenceEquals(current, gate.RewardStorage) ||
            !PublicRewardContentsExact(reward, current)) return false;
        storage = current;
        return true;
    }

    private bool PublicRewardContentsExact(EntityUid reward, EntityStorageComponent storage) =>
        NativeSlot(reward, storage.Contents) && storage.Contents.ContainedEntities.All(uid =>
            Live(uid) && Transform(uid).ParentUid == reward &&
            _containers.TryGetContainingContainer(uid, out var actual) && ReferenceEquals(actual, storage.Contents));

    // Future typed Byteforge fill supplies exact actual accepted native loot UIDs it created;
    // no pre-existing clothing, no forced insert, no caller-selected extra economy or empty fill.
    internal bool TryObservePublicRewardFill(PublicDeliveryTicket ticket, IReadOnlyCollection<EntityUid> originalInserted)
    {
        var gate = ticket.Gate;
        if (!ReferenceEquals(gate.Delivery, ticket) || gate.DeliveryPhase != PublicDeliveryPhase.Reserved ||
            !gate.FilledRewardContents.IsEmpty) return false;
        if (!CurrentPublicDeliveryTicket(ticket) || !PublicRewardCurrent(ticket, out var storage))
        {
            gate.DeliveryPhase = PublicDeliveryPhase.Failed;
            return false;
        }
        var actual = storage.Contents.ContainedEntities.ToImmutableHashSet();
        var additions = actual.Except(gate.InitialRewardContents);
        if (!actual.IsSupersetOf(gate.InitialRewardContents) || additions.IsEmpty ||
            originalInserted.Count != additions.Count || !additions.SetEquals(originalInserted))
        {
            gate.DeliveryPhase = PublicDeliveryPhase.Failed;
            return false;
        }
        gate.FilledRewardContents = actual;
        return true;
    }

    // Native completion observer after the future authorized Byteforge's actual mark,
    // queue-delete and pulse. Reserve remains held through all eventful operations.
    internal bool TryObservePublicDeliveryCommit(PublicDeliveryTicket ticket)
    {
        var gate = ticket.Gate;
        var s = gate.Scope;
        if (!ReferenceEquals(gate.Delivery, ticket) || gate.DeliveryPhase != PublicDeliveryPhase.Reserved) return false;
        if (!RegisteredPublicGate(gate) || !ReferenceEquals(gate.Token, ticket.Token) ||
            !ReferenceEquals(gate.Forge, ticket.Forge) || gate.FinalFailed || gate.PendingFinal != null ||
            gate.Credited.Count != 5 || gate.CachePhase != PublicCachePhase.Present ||
            s.Run.ObjectivePoints != 5 || !s.Run.ObjectiveCompleted || gate.CompletedServerPoints != ticket.PointsBefore ||
            !s.Admissions.Values.Any(owner => CurrentOwner(s, owner)) ||
            !CurrentForge(s, ticket.Forge) || !CurrentSensor(s, ticket.Sensor) ||
            s.Run.Points != ticket.PointsBefore || !s.Run.CompletionLootDelivered ||
            ticket.Forge.Identity.VisualPulseSerial != unchecked(ticket.PulseBefore + 1) ||
            !HasComp<BitrunningDeliveredObjectiveCargoComponent>(ticket.Token.Uid) ||
            !TryComp<BitrunningObjectiveCargoComponent>(ticket.Token.Uid, out var cargo) || !ReferenceEquals(cargo, ticket.Token.Identity) ||
            !TryComp<PublicEmeraldObjectiveTokenComponent>(ticket.Token.Uid, out var marker) ||
            !ReferenceEquals(marker, ticket.Token.Marker) || !ReferenceEquals(marker.Gate, gate) ||
            !TryComp(ticket.Token.Uid, out TransformComponent? tx) || !ReferenceEquals(tx, ticket.Token.Transform) ||
            tx.MapUid != s.Map || tx.GridUid != s.Grid ||
            !EntityManager.IsQueuedForDeletion(ticket.Token.Uid) || !PublicRewardCurrent(ticket, out var storage) ||
            gate.FilledRewardContents.IsEmpty || !gate.FilledRewardContents.SetEquals(storage.Contents.ContainedEntities))
        {
            gate.DeliveryPhase = PublicDeliveryPhase.Failed;
            return false;
        }
        gate.DeliveryPhase = PublicDeliveryPhase.Delivered;
        return true;
    }

    // Runtime provenance survives arbitrary container movement through the native transform events.
    // Never allow the public virtual cargo to become ordinary cargo on another map/grid.
    private bool IsKnownPublicToken(EntityUid uid)
    {
        if (HasComp<PublicEmeraldObjectiveTokenComponent>(uid) ||
            TryComp(uid, out MetaDataComponent? meta) && meta.EntityPrototype?.ID == PublicTokenPrototype) return true;
        foreach (var s in _scopes.Values)
            if (_publicReceiptGates.TryGetValue(s, out var gate) && gate.ProvisionalToken == uid) return true;
        return false;
    }

    private void OnPublicTokenMapMoved(Entity<PublicEmeraldObjectiveTokenComponent> ent, ref MapUidChangedEvent args)
    {
        if (ent.Comp.Gate is not { } gate || args.NewMap != gate.Scope.Map) QueueDel(ent.Owner);
    }
    private void OnPublicTokenGridMoved(Entity<PublicEmeraldObjectiveTokenComponent> ent, ref GridUidChangedEvent args)
    {
        if (ent.Comp.Gate is not { } gate || args.NewGrid != gate.Scope.Grid) QueueDel(ent.Owner);
    }
    private void OnPublicTokenFlags(Entity<PublicEmeraldObjectiveTokenComponent> ent, ref MetaFlagRemoveAttemptEvent args)
    {
        if ((args.ToRemove & MetaDataFlags.ExtraTransformEvents) != 0 && ent.Comp.LifeStage <= ComponentLifeStage.Running)
            args.ToRemove &= ~MetaDataFlags.ExtraTransformEvents;
    }

    internal void FailPublicDelivery(PublicDeliveryTicket ticket)
    {
        if (ReferenceEquals(ticket.Gate.Delivery, ticket) && ticket.Gate.DeliveryPhase == PublicDeliveryPhase.Reserved)
            ticket.Gate.DeliveryPhase = PublicDeliveryPhase.Failed;
    }
}
