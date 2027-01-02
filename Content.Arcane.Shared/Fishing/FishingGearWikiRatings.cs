using System;

namespace Content.Arcane.Shared.Fishing;

/// <summary>
/// Explicit mappings from Arcane prototype IDs to representative rows in the user's wiki.
/// These are references, not claims that Arcane parts are branded equipment; gaps stay unknown.
/// </summary>
public static class FishingGearWikiRatings
{
    public const string SourceRevision = "88d31253318f33206726785a02c880b3415969011c6815a6621b3247971a6cb1";

    // The pinned mono, braid and fluorocarbon tables label the BASIC retail spool in yards.
    private const double BasicSpoolMetres = 150 * 0.9144;

    public static FishingRodRating? Rod(string? bodyId) => bodyId switch
    {
        // Telescopic rods, TeleFloat 4.50 and 6.50 m. The second value is not a casting-weight rating.
        "ArcaneFishingBodyWood" => new(4.5, 1, 2),
        "ArcaneFishingBodyFloatTele" => new(6.5, 1, 3),
        // Spinning rods, ValueSpin 2.60 m.
        "ArcaneFishingBodyReinforced" => new(2.6, 1.5, 3.5, 7, 21),
        // Feeder rods, AllRound 3.30 m.
        "ArcaneFishingBodyFeeder" => new(3.3, 1.5, 4, 20, 70),
        // Spinning rods, Elemental 2.00 m.
        "ArcaneFishingBodyUltralight" => new(2, 1.5, 3.2, 2, 9),
        _ => null,
    };

    // Representative shapes in Classic Bobbers.md at SourceRevision: Slim is a
    // gentle presentation; Pear is stable and buoyant. No numeric buoyancy, mass,
    // extra cast distance, catch odds or new bait compatibility are inferred.
    public static FishingFloatPresentation FloatPresentation(string? floatId) => floatId switch
    {
        "ArcaneFishingTackleFloatPencil" => FishingFloatPresentation.Gentle,
        "ArcaneFishingTackleFloatPear" => FishingFloatPresentation.Stable,
        _ => FishingFloatPresentation.Unknown,
    };

    public static FishingReelRating? Reel(string? reelId)
        => ResolveReelModel(reelId) is { } model ? Reel(model) : null;

    public static FishingWikiReelModel? ResolveReelModel(string? reelId) => reelId switch
    {
        "ArcaneFishingTackleReelOpenSpin" => FishingWikiReelModel.MiniSpin800,
        "ArcaneFishingTackleReelLowCast" => FishingWikiReelModel.LowDex1000S,
        "ArcaneFishingTackleReelFineSpin" => FishingWikiReelModel.CallistoXs1000,
        "ArcaneFishingTackleReelRearSpin" => FishingWikiReelModel.CallistoXsr1400,
        _ => null,
    };

    public static FishingReelRating? Reel(FishingWikiReelModel model) => model switch
    {
        // Spinning reels, MiniSpin 800 / Callisto XS 1000, and casting reels, LowDex 1000S.
        FishingWikiReelModel.MiniSpin800 => new(1.25, 50, 5.5),
        FishingWikiReelModel.LowDex1000S => new(3, 60, 7.4),
        FishingWikiReelModel.CallistoXs1000 => new(2.20, 60, 5.3),
        // Spinning reels, regular rear-drag Callisto XSR 1400 (not XS 1000).
        FishingWikiReelModel.CallistoXsr1400 => new(2.00, 70, 5.8),
        _ => null,
    };

    public static FishingLineRating? Line(string? lineId) => lineId switch
    {
        // BASIC retail listings with explicitly measured material and diameter rows.
        "ArcaneFishingTackleLineMono" => new(FishingLineMaterial.Mono, 0.12, 0.90, BasicSpoolMetres),
        "ArcaneFishingTackleLineMono018" => new(FishingLineMaterial.Mono, 0.18, 1.40, BasicSpoolMetres),
        "ArcaneFishingTackleLineBraid" => new(FishingLineMaterial.Braid, 0.12, 1.80, BasicSpoolMetres),
        "ArcaneFishingTackleLineFluorocarbon" => new(FishingLineMaterial.Fluorocarbon, 0.20, 2.70, BasicSpoolMetres),
        _ => null,
    };

    // Exact station Float adaptation, not a quoted complete setup from the Wiki.
    // The pinned source describes Callisto XS 1000 as float-capable and rates braid 0.12/100 m.
    public static bool IsAdaptedFloatBraidPair(string? bodyId, string? reelId, string? lineId)
        => bodyId == "ArcaneFishingBodyFloatTele" && reelId == "ArcaneFishingTackleReelFineSpin" &&
           lineId == "ArcaneFishingTackleLineBraid";

    public static FishingRigBalance? Resolve(string? bodyId, string? reelId, string? lineId)
        => ResolveWithReelModel(bodyId, ResolveReelModel(reelId), lineId);

    /// <summary>Assemble measured stats from a known wiki reel model; does not validate item slot fit.</summary>
    public static FishingRigBalance? ResolveWithReelModel(
        string? bodyId, FishingWikiReelModel? reelModel, string? lineId)
    {
        if (Rod(bodyId) is not { } rod || reelModel is not { } model || Reel(model) is not { } reel ||
            Line(lineId) is not { } line)
        {
            return null;
        }

        // Never extrapolate one material/diameter's measured capacity to another. Accordingly
        // fluorocarbon has measured strength but no verified casting range with these spools.
        double? capacity = (model, line.Material, line.DiameterMm) switch
        {
            (FishingWikiReelModel.MiniSpin800, FishingLineMaterial.Mono, 0.12) => 65,
            (FishingWikiReelModel.MiniSpin800, FishingLineMaterial.Braid, 0.12) => 80,
            (FishingWikiReelModel.LowDex1000S or FishingWikiReelModel.CallistoXs1000,
                FishingLineMaterial.Mono or FishingLineMaterial.Braid, 0.12) => 100,
            (FishingWikiReelModel.CallistoXsr1400, FishingLineMaterial.Mono, 0.18) => 75,
            _ => null,
        };

        return new FishingRigBalance(rod, reel, line, capacity is { } metres ? Math.Min(metres, line.SpoolM) : null);
    }
}

/// <summary>Qualitative reference presentation, not a measured bait capacity.</summary>
public enum FishingFloatPresentation : byte
{
    Unknown,
    Gentle,
    Stable,
}

/// <summary>Measured models selectable by trusted tackle prototypes.</summary>
public enum FishingWikiReelModel
{
    MiniSpin800,
    LowDex1000S,
    CallistoXs1000,
    CallistoXsr1400,
}
