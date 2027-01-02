
using Content.Goobstation.Shared.Fishing.Components;
using Content.Shared.Item;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using Robust.Shared.Player;

namespace Content.Arcane.Server.Fishing;

/// <summary>Historical server evidence of one original physical public fishing catch. Not an entitlement.</summary>
[RegisterComponent, UnsavedComponent, Access(typeof(FloatCycleSystem))]
public sealed partial class VerifiedFishingCatchComponent : Component
{
    internal VerifiedFishingCatch? Witness;
}

internal readonly record struct VerifiedFishingCatch(
    EntityUid Fish, EntProtoId Prototype, EntityUid Actor, EntityUid Rod, EntityUid Lure,
    uint Nonce, NetUserId User, EntityUid? Mind,
    MapId Map, EntityUid MapUid, EntityUid Grid, EntityUid Server, string Profile,
    string Domain, Guid ReceiptId, Guid? TypedResultKey = null, Guid? ProjectionGeneration = null, EntityUid? ProjectedOriginalRod = null);

/// <summary>Server-local notification only after an actual physical award and immutable receipt assignment.</summary>
[ByRefEvent]
internal readonly record struct VerifiedFishingCatchPublishedEvent(VerifiedFishingCatch Witness);

public sealed partial class FloatCycleSystem
{
    private readonly record struct LandingOrigin(EntityUid Server, EntityUid Map, EntityUid Grid,
        string Domain, Component Identity);

    private bool IsLiveCatchEntity(EntityUid uid)
        => !TerminatingOrDeleted(uid) && !EntityManager.IsQueuedForDeletion(uid);

    // Lure is retired before award; do not invoke StillValid or CanUseRod here.
    // These checks do not raise an interaction event that could reenter the award.
    private bool TryGetLandingOrigin(Session session, out LandingOrigin origin)
    {
        origin = default;
        if (LoneStarLoanerRuntimeComponent.IsLoanerPrototype(MetaData(session.Rod).EntityPrototype?.ID) &&
            session.Plan.Profile is ("ArcaneLoneStarCoveFishingWater" or "ArcaneLoneStarDamFishingWater") &&
            TryComp<LoneStarLoanerRuntimeComponent>(session.Rod, out var texas) &&
            _loanerAuthority.CanUse(session.Actor, session.Rod))
        {
            origin = new(texas.Server, texas.Map, texas.Grid, LoneStarLoanerRuntimeComponent.Domain, texas);
            return true;
        }

        if (MetaData(session.Rod).EntityPrototype?.ID == MudwaterLoanerRuntimeComponent.Prototype &&
            MudwaterLoanerRuntimeComponent.IsPublicWater(session.Plan.Profile) &&
            TryComp<MudwaterLoanerRuntimeComponent>(session.Rod, out var missouri) &&
            CanUseMudwaterLoaner(session.Actor, session.Rod))
        {
            origin = new(missouri.Server, missouri.Map, missouri.Grid, MudwaterLoanerRuntimeComponent.Domain, missouri);
            return true;
        }

        return false;
    }

    private bool MatchesCatchAtLanding(Session session, EntProtoId prototype, EntityUid fish,
        out LandingOrigin issued)
    {
        issued = default;
        if (_sessions.ContainsKey(session.Actor) ||
            !IsLiveCatchEntity(session.Actor) || !IsLiveCatchEntity(session.Rod) ||
            !IsLiveCatchEntity(session.Plan.Grid) || !IsLiveCatchEntity(fish) ||
            !HasComp<FishComponent>(fish) || !HasComp<ItemComponent>(fish) ||
            MetaData(fish).EntityPrototype?.ID != prototype.Id ||
            !TryComp<ActorComponent>(session.Actor, out var owner) ||
            !ReferenceEquals(owner.PlayerSession, session.Plan.Player) ||
            owner.PlayerSession.AttachedEntity != session.Actor ||
            owner.PlayerSession.Status is not (SessionStatus.Connected or SessionStatus.InGame) ||
            owner.PlayerSession.UserId.UserId == Guid.Empty || session.Plan.Mind is null ||
            GetMind(session.Actor) != session.Plan.Mind ||
            !_hands.TryGetActiveItem(session.Actor, out var active) || active != session.Rod ||
            !TryComp<FishingRodComponent>(session.Rod, out var rod) || rod.FishingLure != null ||
            !TryGetLandingOrigin(session, out var original) ||
            original.Grid != session.Plan.Grid ||
            Transform(session.Actor).GridUid != original.Grid || Transform(fish).GridUid != original.Grid ||
            Transform(session.Actor).MapUid != original.Map || Transform(fish).MapUid != original.Map ||
            _transform.GetMapCoordinates(session.Actor).MapId != session.Plan.Map ||
            _transform.GetMapCoordinates(fish).MapId != session.Plan.Map ||
            session.Plan.Gear is { } gear && !_rigs.MatchesFloatRig(session.Rod, gear))
            return false;

        issued = original;
        return true;
    }

    private void RecordVerifiedCatch(Session session, EntProtoId prototype, EntityUid fish, PublicTexasProjectionResultSystem.Landing? typed=null)
    {
        if ((_publicTexas.HasTypedResult(fish)||_publicTexas.IsRunForActor(session.Actor)||session.Plan.Projection!=null)&&
            (typed==null||!_publicTexas.TryClaimVerified(typed,fish,session.Actor,session.Rod,session.Lure,session.Nonce,prototype)) ||
            !MatchesCatchAtLanding(session, prototype, fish, out var issued) || HasComp<VerifiedFishingCatchComponent>(fish))
            return;

        var marker = AddComp<VerifiedFishingCatchComponent>(fish);
        if (!TryComp<VerifiedFishingCatchComponent>(fish, out var current) ||
            !ReferenceEquals(marker, current) || current.Witness != null ||
            !MatchesCatchAtLanding(session, prototype, fish, out var after) ||
            issued != after || !ReferenceEquals(issued.Identity, after.Identity))
            return;

        var witness = new VerifiedFishingCatch(fish, prototype, session.Actor,
            session.Rod, session.Lure, session.Nonce, session.Plan.Player.UserId,
            session.Plan.Mind, session.Plan.Map, issued.Map, issued.Grid, issued.Server, session.Plan.Profile,
            issued.Domain, Guid.NewGuid(),typed?.Key,typed?.Projection?.Generation,typed?.Projection?.Scope.Rod);
        current.Witness = witness;

        // The objective and delivery have already completed their existing path.
        // Consumers can deduplicate using ReceiptId; no account progress is granted here.
        var published = new VerifiedFishingCatchPublishedEvent(witness);
        RaiseLocalEvent(ref published);
    }

    /// <summary>Read historical physical origin; an export consumer must independently authorize the live run and custody.</summary>
    internal bool TryGetVerifiedCatch(EntityUid fish, out VerifiedFishingCatch witness)
    {
        witness = default;
        if (!IsLiveCatchEntity(fish) || !HasComp<FishComponent>(fish) || !HasComp<ItemComponent>(fish) ||
            !TryComp<VerifiedFishingCatchComponent>(fish, out var marker) ||
            marker.Witness is not { } actual || actual.Fish != fish ||
            MetaData(fish).EntityPrototype?.ID != actual.Prototype.Id)
            return false;

        witness = actual;
        return true;
    }
}
