using System.Linq;
using Content.Goobstation.Shared.Fishing.Components;
using Content.Shared.EntityTable;
using Content.Shared.Item;
using Content.Shared.Popups;
using Content.Shared.Throwing;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Goobstation.Shared.Fishing.Systems;

public enum FishingCatchKind : byte
{
    Fish,
    Junk,
}

/// <summary>
/// Server-side settled catch identity; not sent to clients ahead of landing.
/// </summary>
public readonly record struct FishingCatchOutcome(FishingCatchKind Kind, EntProtoId Prototype);

[RegisterComponent, UnsavedComponent]
public sealed partial class PendingMixedLegacyFishingComponent : Component
{
    public FishingSpotComponent Spot = default!;
    public ProtoId<EntityTablePrototype>? Table;
    public float Struggle;
    public float LinePressure;
    public EntityUid Lure;
    public FishingCatchOutcome? Outcome;
}

/// <summary>
/// Queries the map authority about the lure at the instant of the bite. No responder means no catch.
/// </summary>
[ByRefEvent]
public record struct ValidateMixedFishingWaterEvent(FishingSpotComponent Expected,
    ProtoId<EntityTablePrototype> Table, bool Valid = false);

public abstract partial class SharedFishingSystem
{
    // Deliberate private pilot allow-list, not a component/tag-based admission of arbitrary items.
    private static bool IsPilotJunk(string id) => id is
        "FoodPacketChocolateTrash" or "FoodPacketBoritosTrash" or "FoodTinBeansTrash" or "Bucket" or "ScrapPAI";

    /// <summary>
    /// Run once at an authorized native bite. A mixed profile is never used as FishList.
    /// </summary>
    public bool TrySelectMixedCatch(FishingSpotComponent spot, out FishingCatchOutcome outcome)
    {
        outcome = default;
        if (_net.IsClient || !spot.ZoneWater || spot.MixedCatchTable is not { } key ||
            !ProtoMan.TryIndex(key, out EntityTablePrototype? table))
        {
            return false;
        }

        // Draw the one outcome from the root (category + leaf); never draw both alternatives.
        using var selection = _table.GetSpawns(table.Table).GetEnumerator();
        if (!selection.MoveNext())
            return false;
        var id = selection.Current;
        if (selection.MoveNext() || !ProtoMan.TryIndex(id, out EntityPrototype? proto) ||
            !proto.TryComp<ItemComponent>(out _, Factory))
        {
            return false;
        }

        if (proto.TryComp<FishComponent>(out _, Factory))
        {
            // Cold enumeration, not a second random draw.
            if (!_table.ListSpawns(spot.FishList).Any(entry => entry.Item1 == id))
                return false;
            outcome = new FishingCatchOutcome(FishingCatchKind.Fish, id);
            return true;
        }

        if (!IsPilotJunk(id.Id))
            return false;
        outcome = new FishingCatchOutcome(FishingCatchKind.Junk, id);
        return true;
    }

    private bool IsCurrentLegacyMixedLure(EntityUid rod, FishingRodComponent rodComp,
        EntityUid fisher, PendingMixedLegacyFishingComponent pending)
    {
        if (rodComp.FishingLure != pending.Lure ||
            TerminatingOrDeleted(fisher) || TerminatingOrDeleted(rod) || TerminatingOrDeleted(pending.Lure) ||
            EntityManager.IsQueuedForDeletion(pending.Lure) || EntityManager.IsQueuedForDeletion(rod) ||
            !_hands.IsHolding(fisher, rod) || !HasComp<ActorComponent>(fisher) ||
            HasComp<ThrownItemComponent>(pending.Lure) ||
            !_lureQuery.TryComp(pending.Lure, out var lure) || lure.ExternalCycle ||
            lure.FishingRod != rod || lure.Fisher != fisher || lure.AttachedEntity != null)
        {
            return false;
        }

        var from = _transform.GetMapCoordinates(fisher);
        var to = _transform.GetMapCoordinates(pending.Lure);
        return from.MapId == to.MapId &&
               (from.Position - to.Position).LengthSquared() <= rodComp.BreakOnDistance * rodComp.BreakOnDistance;
    }

    private bool TryLatchLegacyMixedCatch(EntityUid rod, FishingRodComponent rodComp,
        ActiveFishingRodComponent active, PendingMixedLegacyFishingComponent pending)
    {
        if (pending.Outcome != null || pending.Table is not { } table ||
            !IsCurrentLegacyMixedLure(rod, rodComp, active.Fisher, pending))
        {
            return false;
        }

        var check = new ValidateMixedFishingWaterEvent(pending.Spot, table);
        RaiseLocalEvent(pending.Lure, ref check);
        if (!check.Valid || !TrySelectMixedCatch(pending.Spot, out var outcome))
            return false;

        pending.Outcome = outcome;
        if (outcome.Kind == FishingCatchKind.Fish)
        {
            ProtoMan.Index(outcome.Prototype).TryComp<FishComponent>(_fishName, out var fish);
            pending.Struggle = (fish?.FishDifficulty ?? FishComponent.DefaultDifficulty) * (1f + pending.LinePressure);
        }
        else
        {
            // Keep the normal retrieval inputs; debris doesn't fight back.
            pending.Struggle = 0f;
        }
        return true;
    }

    private bool AwardSelectedFishingCatch(FishingCatchOutcome outcome, EntityCoordinates position, EntityUid actor,
        bool showJunkPopup = true, bool verifyPhysicalFish = false)
        => AwardSelectedFishingCatch(outcome, position, actor, out _, showJunkPopup, verifyPhysicalFish);

    private bool AwardSelectedFishingCatch(FishingCatchOutcome outcome, EntityCoordinates position, EntityUid actor,
        out EntityUid? verifiedFish, bool showJunkPopup = true, bool verifyPhysicalFish = false)
    {
        verifiedFish = null;
        if (_net.IsClient || TerminatingOrDeleted(actor) || !_transform.IsValid(position) ||
            _transform.GetMapId(position) != _transform.GetMapCoordinates(actor).MapId)
        {
            return false;
        }

        if (outcome.Kind == FishingCatchKind.Fish)
        {
            if (verifyPhysicalFish)
                return ThrowFishReward(outcome.Prototype, position, actor, out verifiedFish, verifyAuthoritative: true);

            ThrowFishReward(outcome.Prototype, position, actor);
            return true;
        }

        if (outcome.Kind != FishingCatchKind.Junk || !IsPilotJunk(outcome.Prototype.Id))
            return false;

        // Same server authority, one physical object on the angler's bank. Never raise FishCaughtEvent.
        var junk = PredictedSpawnAtPosition(outcome.Prototype, Transform(actor).Coordinates);
        if (TerminatingOrDeleted(junk) || EntityManager.IsQueuedForDeletion(junk))
            return false;

        if (showJunkPopup)
            _popup.PopupEntity(Loc.GetString("fishing-junk-landed"), actor, actor);
        return true;
    }
}
