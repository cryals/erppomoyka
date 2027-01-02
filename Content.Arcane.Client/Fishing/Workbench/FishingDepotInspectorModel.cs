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
            .Select(item => (Item: item, Value: fieldAllowed ? Rating(item, field) : null))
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

    // Actual server estimates belong to this exact actor, stock generation and draft revision.
    // No client prototype-based layout whitelist or calculated gameplay authority.
    internal static FishingDepotRigStats MeasurePlan(FishingDepotSnapshot? snapshot, bool proposed,
        FishingDepotEntry? candidate = null)
    {
        if (snapshot is not { DraftId: not 0, SelectedRig: not null })
            return default;
        if (proposed && candidate is { } item)
        {
            foreach (var row in snapshot.Inventory)
                if (row.Item == item.Item && row.FitSlot == item.FitSlot && IsCompatible(row))
                    return row.CandidateStats ?? default;
            return default;
        }
        return (proposed ? snapshot.DraftStats : snapshot.InstalledStats) ?? default;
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

    private static double? Rating(FishingDepotEntry item, FishingDepotSortField field)
        => item.CandidateStats is { } stats && field is (FishingDepotSortField.ReelDrag or FishingDepotSortField.ReelPickup)
            ? field == FishingDepotSortField.ReelDrag ? stats.MaxDragKgf : stats.PickupCm
            : Rating(item.Prototype, field);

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
