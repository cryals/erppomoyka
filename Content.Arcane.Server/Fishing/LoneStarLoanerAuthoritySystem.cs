// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Arcane.Shared.Bitrunning;
using Content.Arcane.Shared.Bitrunning.Components;
using Content.Goobstation.Shared.Fishing.Components;
using Robust.Shared.Containers;
using Robust.Shared.Enums;
using Robust.Shared.Player;

namespace Content.Arcane.Server.Fishing;

/// <summary>Original loaner identity and measured hardware checks, shared by casting and bait interaction.</summary>
public sealed partial class LoneStarLoanerAuthoritySystem : EntitySystem
{
    [Dependency] private FishingRigSystem _rigs = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private LoneStarFittedGearCustodySystem _gearCustody = default!;

    // Native slot and component identity survive legitimate occupant/generation changes;
    // replacement of the actual slot or marker is not a legitimate load/unload.
    internal bool TryCaptureFittedGear(EntityUid rod, out FishingFloatRigSnapshot gear)
    {
        gear = default;
        if (!IsLive(rod) ||
            MetaData(rod).EntityPrototype?.ID != LoneStarLoanerRuntimeComponent.FittedPrototype ||
            !_rigs.TryCaptureFloatRig(rod, out var captured) ||
            !HasLivePrototype(captured.Body, "ArcaneFishingBodyWood") ||
            !HasLivePrototype(captured.Reel, "ArcaneFishingTackleReelOpenSpin") ||
            !HasLivePrototype(captured.Line, "ArcaneFishingTackleLineMono") ||
            !HasLivePrototype(captured.Terminal, "ArcaneFishingTackleHookBarbed") ||
            !HasLivePrototype(captured.Float, "ArcaneFishingTackleFloatPear"))
            return false;

        gear = captured;
        return true;
    }

    /// <summary>Run/avatar authority, without prescribing hand role; callers separately authorize physical interaction.</summary>
    internal bool CanUse(EntityUid actor, EntityUid rod)
    {
        if (!IsLive(actor) || !IsLive(rod) ||
            !TryComp<ActorComponent>(actor, out var owner) || owner.PlayerSession.AttachedEntity != actor ||
            owner.PlayerSession.Status is not (SessionStatus.Connected or SessionStatus.InGame) ||
            !TryComp<LoneStarLoanerRuntimeComponent>(rod, out var issued) ||
            !IsLive(issued.Server) || !IsLive(issued.Map) || !IsLive(issued.Grid) ||
            !TryComp<AvatarConnectionComponent>(actor, out var connection) ||
            connection.Disconnecting || connection.Server != issued.Server ||
            !TryComp<QuantumServerComponent>(issued.Server, out var run) ||
            run.State != BitrunningServerState.Running ||
            run.CurrentDomain != LoneStarLoanerRuntimeComponent.Domain ||
            run.DomainMapUid != issued.Map || run.DomainGridUid != issued.Grid ||
            !run.ActiveConnections.Contains(actor))
            return false;

        var actorTransform = Transform(actor);
        var rodTransform = Transform(rod);
        if (actorTransform.MapUid != issued.Map || actorTransform.GridUid != issued.Grid ||
            rodTransform.MapUid != issued.Map || rodTransform.GridUid != issued.Grid)
            return false;

        var prototype = MetaData(rod).EntityPrototype?.ID;
        if (prototype == LoneStarLoanerRuntimeComponent.Prototype)
            return issued.IssuedGear is null && issued.IssuedBaitSlot is null;

        return prototype == LoneStarLoanerRuntimeComponent.FittedPrototype &&
               issued.IssuedGear is { } original && TryCaptureFittedGear(rod, out var actual) && actual == original &&
               _gearCustody.MatchesFittedSet(rod, original, issued) &&
               issued.IssuedBaitSlot is { } originalSlot &&
               TryComp<FishingBaitSlotComponent>(rod, out var baitScope) && ReferenceEquals(baitScope, originalSlot.OptIn) &&
               _containers.TryGetContainer(rod, "fishing-bait", out var baitSlot) && ReferenceEquals(baitSlot, originalSlot.BaitSlot) &&
               _containers.TryGetContainer(rod, "fishing-terminal", out var terminalSlot) && ReferenceEquals(terminalSlot, originalSlot.TerminalSlot);
    }

    private bool IsLive(EntityUid uid)
        => !TerminatingOrDeleted(uid) && !EntityManager.IsQueuedForDeletion(uid);

    private bool HasLivePrototype(EntityUid uid, string prototype)
        => IsLive(uid) && MetaData(uid).EntityPrototype?.ID == prototype;
}
