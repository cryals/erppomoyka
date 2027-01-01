// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using System.Numerics;
using Content.Arcane.Common.Bitrunning.Components;
using Content.Arcane.Server.Bitrunning.Components;
using Content.Arcane.Server.Fishing;
using Content.Arcane.Server.Fishing.Weather;
using Content.Arcane.Shared.Bitrunning;
using Content.Arcane.Shared.Bitrunning.Components;
using Content.Arcane.Shared.Bitrunning.Prototypes;
using Content.Shared.Emag.Components;
using Content.Shared.Parallax;
using Robust.Shared.Map;

namespace Content.Arcane.Server.Bitrunning.Systems;

public sealed partial class QuantumServerSystem
{
    // Synchronous reservation of one real server during the canonical map's pre-debit boot.
    // Other maps keep the native path byte-for-byte; no second boot or admission during our callbacks.
    private readonly HashSet<EntityUid> _publicEmeraldBoots = new();

    private bool TryColdBootPublicEmerald(EntityUid serverUid, QuantumServerComponent server,
        BitrunningVirtualDomainPrototype domain, bool randomized)
    {
        if (!_e3.MatchesPublicFixture(domain, randomized) || !_power.IsPowered(serverUid) ||
            !CanAccessDomain(server, domain) || server.Points < domain.Cost || server.State != BitrunningServerState.Ready ||
            server.CurrentDomain != null || server.DomainMapUid != null || server.DomainGridUid != null || server.ActiveConnections.Count != 0 ||
            !_fishingEnvironment.TryPrepare(domain, out var environment) || environment.Conditions == null ||
            !_publicEmeraldBoots.Add(serverUid)) return false;

        // Capture every field changed before the economic commit. A failed setup restores the
        // actual Ready snapshot, never assumes previous round defaults or refunds unspent points.
        var pointsBefore = server.Points;
        var before = (server.State, server.CurrentDomain, server.DomainMapUid, server.DomainGridUid,
            server.DomainStartTime, server.ObjectivePoints, server.NextSatiationProgressTime,
            server.ObjectiveType, server.ObjectiveGoal, server.ObjectiveCompleted, server.CompletionLootDelivered,
            server.AllowDiskModifications, server.AllowProfileLoad, server.WasRandomizedRun,
            server.ExitCoordinates, server.GoalCoordinates, server.CacheCoordinates, server.HasExplicitCacheMarker, server.SpawnCoordinates);
        EntityUid? mapEntity = null;
        EntityUid? gridUid = null;
        MapId mapId = default;
        var staged = false;
        var charged = false;
        bool SameServer() => Exists(serverUid) && !TerminatingOrDeleted(serverUid) && !EntityManager.IsQueuedForDeletion(serverUid) &&
            TryComp<QuantumServerComponent>(serverUid, out var current) && ReferenceEquals(current, server);
        bool StillReady() => SameServer() && _publicEmeraldBoots.Contains(serverUid) && _power.IsPowered(serverUid) &&
            server.Points == pointsBefore && server.State == before.State && server.CurrentDomain == before.CurrentDomain &&
            server.DomainMapUid == before.DomainMapUid && server.DomainGridUid == before.DomainGridUid && server.ActiveConnections.Count == 0 &&
            CanAccessDomain(server, domain);
        try
        {
            var actualMap = _map.CreateMap(out mapId, runMapInit: false);
            mapEntity = actualMap;
            if (!_fishingEnvironment.TryInitializeMap(serverUid, actualMap, mapId, domain.ID, environment) || !StillReady()) return false;
            EnsureComp<BitrunningDomainRuntimeComponent>(actualMap);
            _metaData.SetEntityName(actualMap, Loc.GetString(domain.Name));
            var parallax = EnsureComp<ParallaxComponent>(actualMap);
            parallax.Parallax = HasComp<EmaggedComponent>(serverUid) ? "CyberRed" : "Cyber";
            Dirty(actualMap, parallax);
            if (!_mapLoader.TryLoadGrid(mapId, domain.MapPath, out var grid, offset: Vector2.Zero) || !StillReady()) return false;
            gridUid = grid.Value.Owner;

            // Native ContainerFill/MapInit stock and exact map/marker/forge identities before
            // any running state, score mutation, disk/pod reset or deployment charge.
            if (!_e3.TryBindBeforeRun(serverUid, actualMap, gridUid.Value, domain) || !StillReady() ||
                !_e3.TryPreparePublicReceiptGate(serverUid, actualMap, gridUid.Value, domain, out var gate) || !StillReady()) return false;
            var objective = PickObjectiveType(domain);
            if (objective != BitrunningObjectiveType.CatchFish) return false;

            // The real native marker resolver reads CatchFish coordinates without spawning an
            // objective artifact. No dirty/network event is sent for this provisional state.
            staged = true;
            server.DomainMapUid = actualMap;
            server.DomainGridUid = gridUid;
            server.CurrentDomain = domain.ID;
            server.State = BitrunningServerState.Running;
            server.DomainStartTime = _timing.CurTime;
            _e3.OnNativeRunStarted(serverUid);
            server.ObjectivePoints = 0;
            server.NextSatiationProgressTime = _timing.CurTime;
            server.ObjectiveType = objective;
            server.ObjectiveGoal = ResolveObjectiveGoal((serverUid, server), domain, objective);
            server.ObjectiveCompleted = false;
            server.CompletionLootDelivered = false;
            server.AllowDiskModifications = domain.AllowDiskModifications;
            server.AllowProfileLoad = domain.AllowProfileLoad;
            server.WasRandomizedRun = false;
            ResolveDomainMarkers((serverUid, server));
            _fishingEnvironment.BindInitializedMap(actualMap);
            if (!SameServer() || !_power.IsPowered(serverUid) || server.Points != pointsBefore || server.ActiveConnections.Count != 0 ||
                !CanAccessDomain(server, domain) || !_fishingEnvironment.TryGetConditions(mapId, out _) ||
                !_e3.TryActivatePreparedPublicReceiptGate(gate)) return false;

            // All native setup/identity/weather gates succeeded synchronously. Exactly one
            // cost debit. Original generic server cache prototype is never mutated.
            server.Points -= domain.Cost;
            charged = true;
            server.CooldownEndTime = TimeSpan.Zero;
            server.GrantedItemDisks.Clear();
            var pods = EntityQueryEnumerator<NetpodComponent>();
            while (pods.MoveNext(out _, out var pod))
            {
                if (pod.LinkedServer != serverUid) continue;
                pod.DeployedAvatar = false;
                pod.Avatar = null;
            }
            CleanupObjectiveArtifacts((serverUid, server));
            _audio.PlayPvs(server.DomainStartSound, serverUid);
            _audio.PlayPvs(server.DomainLoadedSound, serverUid);
            UpdateServerVisuals((serverUid, server));
            Dirty(serverUid, server);
            return true;
        }
        finally
        {
            try
            {
                if (!charged)
                {
                    // No money was charged. Invalidate exact own scope first, then restore only
                    // fields this provisional boot changed; do not overwrite unrelated points.
                    if (mapEntity is { } own && gridUid is { } ownGrid)
                        _e3.CancelPublicBoot(serverUid, own, ownGrid);
                    if (staged && SameServer() && server.CurrentDomain == domain.ID && server.DomainMapUid == mapEntity && server.DomainGridUid == gridUid)
                    {
                        server.State = before.State;
                        server.CurrentDomain = before.CurrentDomain;
                        server.DomainMapUid = before.DomainMapUid;
                        server.DomainGridUid = before.DomainGridUid;
                        server.DomainStartTime = before.DomainStartTime;
                        server.ObjectivePoints = before.ObjectivePoints;
                        server.NextSatiationProgressTime = before.NextSatiationProgressTime;
                        server.ObjectiveType = before.ObjectiveType;
                        server.ObjectiveGoal = before.ObjectiveGoal;
                        server.ObjectiveCompleted = before.ObjectiveCompleted;
                        server.CompletionLootDelivered = before.CompletionLootDelivered;
                        server.AllowDiskModifications = before.AllowDiskModifications;
                        server.AllowProfileLoad = before.AllowProfileLoad;
                        server.WasRandomizedRun = before.WasRandomizedRun;
                        server.ExitCoordinates = before.ExitCoordinates;
                        server.GoalCoordinates = before.GoalCoordinates;
                        server.CacheCoordinates = before.CacheCoordinates;
                        server.HasExplicitCacheMarker = before.HasExplicitCacheMarker;
                        server.SpawnCoordinates = before.SpawnCoordinates;
                    }
                    if (mapEntity is { } failed && _map.TryGetMap(mapId, out var mapped) && mapped == failed)
                        _map.DeleteMap(mapId);
                }
            }
            finally { _publicEmeraldBoots.Remove(serverUid); }
        }
    }
}
