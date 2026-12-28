using System.Globalization;
using System.Linq;
using Content.Arcane.Shared.Fishing;
using Content.Arcane.Shared.Fishing.Logistics;

namespace Content.Arcane.Client.Fishing.Workbench;

internal enum FishingDepotSortField : byte
{
    Name,
    ReelDrag,
    ReelPickup,
    LineBreak,
    LineDiameter,
    BlankLength,
}

/// <summary>
/// Read-only filtering and metric comparison. The opened depot snapshot owns which physical
/// items fit the selected slot; reference ratings never grant an edit or replace a missing value.
/// </summary>
internal static class FishingDepotInspectorModel
{
    internal static FishingDepotEntry[] Query(
        FishingDepotSnapshot snapshot,
        FishingRigSlot slot,
        string? text,
        FishingDepotSortField field,
        bool descending,
        bool onlyCompatible = true,
        CultureInfo? culture = null)
    {
        if (snapshot.DraftId == 0 || snapshot.SelectedRig == null)
            return [];

        var query = text?.Trim() ?? string.Empty;
        var sortCulture = culture ?? CultureInfo.CurrentCulture;
        var fieldAllowed = IsMetricForSlot(slot, field);
        return snapshot.Inventory
            .Where(item => item.Kind == FishingDepotKind.Part && item.FitSlot == slot)
            .Where(item => !onlyCompatible || IsCompatible(item))
            .Where(item => query.Length == 0 ||
                           item.Name.Contains(query, StringComparison.OrdinalIgnoreCase))
            .Select(item => (Item: item, Value: fieldAllowed ? Rating(item.Prototype, field) : null))
            .OrderBy(x => x, Comparer<(FishingDepotEntry Item, double? Value)>.Create((left, right) =>
            {
                if (fieldAllowed)
                {
                    var metric = CompareValues(left.Value, right.Value, descending);
                    if (metric != 0)
                        return metric;
                }

                var nameOrder = descending && field == FishingDepotSortField.Name
                    ? string.Compare(right.Item.Name, left.Item.Name, true, sortCulture)
                    : string.Compare(left.Item.Name, right.Item.Name, true, sortCulture);
                return nameOrder != 0 ? nameOrder : left.Item.Item.CompareTo(right.Item.Item);
            }))
            .Select(x => x.Item)
            .ToArray();
    }

    // Estimates use only the last server snapshot. An unknown reel cannot erase a known break
    // threshold. Estimates cover the established starter layouts and exact rated paired Float
    // layouts (no extras); they are neutral-skill Arcane calculations, not a Wiki range or permission to cast.
    internal static ((double Kgf, FishingRodFailure Part)? Limit, double? BaseCastTiles,
        bool RatedPairInvolved, double? LoadedLineM) MeasurePlan(
        FishingDepotSnapshot? snapshot, bool proposed, FishingDepotEntry? candidate = null)
    {
        if (snapshot == null || snapshot.DraftId == 0 || snapshot.SelectedRig == null)
            return default;

        string? Model(FishingRigSlot kind)
        {
            if (proposed && candidate is { } item && item.FitSlot == kind && IsCompatible(item))
                return item.Prototype;
            foreach (var state in snapshot.Slots)
                if (state.Slot == kind)
                    return proposed ? state.Proposed?.Prototype : state.Installed?.Prototype;
            return null;
        }

        var blank = Model(FishingRigSlot.Body);
        var line = Model(FishingRigSlot.Line);
        if (FishingGearWikiRatings.Rod(blank) is not { } rod || FishingGearWikiRatings.Line(line) is not { } filament)
            return default;

        var limit = FishingRigBalance.BreakThreshold(rod, filament);
        var reel = Model(FishingRigSlot.Reel);
        var displayFloat = Model(FishingRigSlot.Float);
        var balance = FishingGearWikiRatings.Resolve(blank, reel, line);
        var ratedPairInvolved = reel == "ArcaneFishingTackleReelRearSpin" ||
                               line is ("ArcaneFishingTackleLineMono018" or "ArcaneFishingTackleLineBraid");
        // Preserve established starter/rear estimates and the actual paid TeleFloat/FineSpin/Mono/Pencil
        // configuration witnessed by AdvancedTeleFloatResearchTest. A known spool alone does not grant a cast.
        var starter = blank is ("ArcaneFishingBodyWood" or "ArcaneFishingBodyFloatTele") &&
                      reel == "ArcaneFishingTackleReelOpenSpin" && line == "ArcaneFishingTackleLineMono" &&
                      displayFloat == "ArcaneFishingTackleFloatPear";
        var fineMonoPair = blank == "ArcaneFishingBodyFloatTele" && reel == "ArcaneFishingTackleReelFineSpin" &&
                           line == "ArcaneFishingTackleLineMono" && displayFloat == "ArcaneFishingTackleFloatPencil";
        var rearPair = blank == "ArcaneFishingBodyFloatTele" && reel == "ArcaneFishingTackleReelRearSpin" &&
                       line == "ArcaneFishingTackleLineMono018" &&
                       displayFloat is ("ArcaneFishingTackleFloatPear" or "ArcaneFishingTackleFloatPencil");
        var braidPair = FishingGearWikiRatings.IsAdaptedFloatBraidPair(blank, reel, line) &&
                        displayFloat is ("ArcaneFishingTackleFloatPear" or "ArcaneFishingTackleFloatPencil");
        if ((!starter && !fineMonoPair && !rearPair && !braidPair) ||
            Model(FishingRigSlot.Terminal) != "ArcaneFishingTackleHookBarbed" ||
            !snapshot.Slots.Any(s => s.Slot == FishingRigSlot.Accessory &&
                (proposed ? s.Proposed : s.Installed) == null) ||
            Model(FishingRigSlot.Accessory) != null)
            return (limit, null, ratedPairInvolved, balance?.LoadedLineM);
        return (limit, balance?.FloatCastTiles(0), ratedPairInvolved, balance?.LoadedLineM);
    }

    internal static bool IsCompatible(FishingDepotEntry item) =>
        item is { Availability: not FishingDepotAvailability.ReservedElsewhere, StageResult: FishingDepotResult.Success };

    internal static bool IsMetricForSlot(FishingRigSlot slot, FishingDepotSortField field) => (slot, field) switch
    {
        (FishingRigSlot.Reel, FishingDepotSortField.ReelDrag or FishingDepotSortField.ReelPickup) => true,
        (FishingRigSlot.Line, FishingDepotSortField.LineBreak or FishingDepotSortField.LineDiameter) => true,
        (FishingRigSlot.Body, FishingDepotSortField.BlankLength) => true,
        _ => false,
    };

    internal static double? Rating(string? prototype, FishingDepotSortField field) => field switch
    {
        FishingDepotSortField.ReelDrag => FishingGearWikiRatings.Reel(prototype)?.MaxDragKgf,
        FishingDepotSortField.ReelPickup => FishingGearWikiRatings.Reel(prototype)?.PickupCm,
        FishingDepotSortField.LineBreak => FishingGearWikiRatings.Line(prototype)?.BreakKgf,
        FishingDepotSortField.LineDiameter => FishingGearWikiRatings.Line(prototype)?.DiameterMm,
        FishingDepotSortField.BlankLength => FishingGearWikiRatings.Rod(prototype)?.LengthM,
        _ => null,
    };

    private static int CompareValues(double? left, double? right, bool descending)
    {
        if (left is not { } l)
            return right.HasValue ? 1 : 0;
        if (right is not { } r)
            return -1;

        return descending ? r.CompareTo(l) : l.CompareTo(r);
    }
}
