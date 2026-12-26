using System;

namespace Content.Arcane.Shared.Fishing;

/// <summary>Rated range from a selected source model; not a maximum fish mass.</summary>
public readonly record struct FishingRodRating(
    double LengthM, double LineMinKgf, double LineMaxKgf, double? CastMinG = null, double? CastMaxG = null);

/// <summary>Source maximum drag and centimetres recovered per revolution of the handle.</summary>
public readonly record struct FishingReelRating(double MaxDragKgf, double PickupCm, double GearRatio);

public enum FishingLineMaterial
{
    Mono,
    Braid,
    Fluorocarbon,
}

/// <summary>Retail spool length; actual loaded length is also limited by the reel.</summary>
public readonly record struct FishingLineRating(
    FishingLineMaterial Material, double DiameterMm, double BreakKgf, double SpoolM);

public enum FishingRodFailure
{
    None,
    Rod,
    Line,
    RodAndLine,
}

public enum FishingCastLoad
{
    Unknown,
    TooLight,
    Rated,
    TooHeavy,
}

public readonly record struct FishingDragResponse(double LoadKgf, bool SpoolSlips, FishingRodFailure Failure);

/// <summary>
/// Pure measured-rig calculations, shared by authoritative gameplay and a preview built
/// from the same authoritative slot snapshot. This does not enable any fishing component.
/// </summary>
public readonly record struct FishingRigBalance(FishingRodRating Rod, FishingReelRating Reel, FishingLineRating Line,
    double? LoadedLineM)
{
    /// <summary>First physical break threshold for this blank and line, independent of reel drag.</summary>
    public static (double Kgf, FishingRodFailure Part) BreakThreshold(FishingRodRating rod, FishingLineRating line)
        => (Math.Min(rod.LineMaxKgf, line.BreakKgf), rod.LineMaxKgf < line.BreakKgf ? FishingRodFailure.Rod
            : rod.LineMaxKgf > line.BreakKgf ? FishingRodFailure.Line : FishingRodFailure.RodAndLine);

    public double FailureLimitKgf => BreakThreshold(Rod, Line).Kgf;

    public bool LineOutsideRecommendation => Line.BreakKgf < Rod.LineMinKgf || Line.BreakKgf > Rod.LineMaxKgf;

    // Scale existing B2 pickup by measured pickup, not gear ratio (already reflected in measured pickup).
    public double RetrieveTilesPerSecond => 1.7 * Reel.PickupCm / 50;

    // Server's physical line allowance is calibrated to the current Arcane water grid. It
    // is not the measured spool length in metres and does not promise a cast this far.
    public double? FloatLineTiles => LoadedLineM is { } loaded ? 15 * Math.Min(1, loaded / 65) : null;

    public double? FloatCastTiles(double skill)
    {
        if (FloatLineTiles is not { } lineLimit || !double.IsFinite(skill))
            return null;

        // Explicit Arcane tuning. Keep the 7-tile B2 calibration at the 4.5 m reference.
        return Math.Min(lineLimit, 7 * Rod.LengthM / 4.5 + 2 * Math.Clamp(skill, 0, 1));
    }

    /// <summary>Unknown mass/test is not equivalent to a weightless or compatible terminal load.</summary>
    public FishingCastLoad CheckCastLoad(double? totalTerminalG)
    {
        if (totalTerminalG is not { } grams || !double.IsFinite(grams) || grams < 0 ||
            Rod.CastMinG is not { } min || Rod.CastMaxG is not { } max)
        {
            return FishingCastLoad.Unknown;
        }

        return grams < min ? FishingCastLoad.TooLight : grams > max ? FishingCastLoad.TooHeavy : FishingCastLoad.Rated;
    }

    public double DragKgf(int click, int steps)
    {
        if (steps <= 0 || click < 0 || click > steps)
            throw new ArgumentOutOfRangeException(nameof(click));

        return Reel.MaxDragKgf * click / steps;
    }

    /// <summary>Highest discrete drag value strictly under both rated thresholds.</summary>
    public int HighestSafeDragClick(int steps)
    {
        if (steps <= 0)
            throw new ArgumentOutOfRangeException(nameof(steps));

        // Compare in the same arithmetic as DragKgf so a tie can never be recommended.
        var left = 0;
        var right = steps;
        while (left < right)
        {
            var next = left + (int) (((long) right - left + 1) / 2);
            if (DragKgf(next, steps) < FailureLimitKgf)
                left = next;
            else
                right = next - 1;
        }

        return left;
    }

    /// <summary>Applies reel slip before deciding whether the line or blank reaches its load limit.</summary>
    public FishingDragResponse ApplyDrag(double demandKgf, int click, int steps)
    {
        if (!double.IsFinite(demandKgf) || demandKgf < 0)
            throw new ArgumentOutOfRangeException(nameof(demandKgf));

        var drag = DragKgf(click, steps);
        var transmitted = Math.Min(demandKgf, drag);
        var threshold = BreakThreshold(Rod, Line);
        var failure = transmitted < threshold.Kgf ? FishingRodFailure.None : threshold.Part;
        return new FishingDragResponse(transmitted, demandKgf > drag && failure == FishingRodFailure.None, failure);
    }
}
