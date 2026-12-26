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
    // threshold. The only cast estimate is for the two rated starter Float layouts (no extras),
    // and is a neutral-skill Arcane calculation, not a Wiki range or permission to cast.
    internal static ((double Kgf, FishingRodFailure Part)? Limit, double? BaseCastTiles) MeasurePlan(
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
        if (blank is not ("ArcaneFishingBodyWood" or "ArcaneFishingBodyFloatTele") ||
            reel != "ArcaneFishingTackleReelOpenSpin" || line != "ArcaneFishingTackleLineMono" ||
            Model(FishingRigSlot.Terminal) != "ArcaneFishingTackleHookBarbed" ||
            Model(FishingRigSlot.Float) != "ArcaneFishingTackleFloatPear" ||
            !snapshot.Slots.Any(s => s.Slot == FishingRigSlot.Accessory &&
                (proposed ? s.Proposed : s.Installed) == null) ||
            Model(FishingRigSlot.Accessory) != null)
            return (limit, null);
        return (limit, FishingGearWikiRatings.Resolve(blank, reel, line)?.FloatCastTiles(0));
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
