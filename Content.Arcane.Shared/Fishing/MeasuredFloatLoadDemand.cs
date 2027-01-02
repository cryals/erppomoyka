// SPDX-License-Identifier: AGPL-3.0-or-later
using System;

namespace Content.Arcane.Shared.Fishing;

/// <summary>
/// Arcane gameplay calibration of the authored FishDifficulty pressure, not fish
/// mass, a Wiki kilogram value, a catch-table weight, or a gear-dependent multiplier.
/// The normalized fight/strike and starter pressure remain unchanged.
/// </summary>
public static class MeasuredFloatLoadDemand
{
    public const float MaximumIndex = 1.2f;
    public const double StarterLineReferenceKgf = 0.90;
    public const double ReferenceDemandIndex = 0.95;
    public const double MaximumSpeciesScale = 1.6;

    // Preserve the established small-fish/stock calibration. The existing authored
    // stronger species occupy 0.031–0.036; clamp local strength, never extrapolate.
    public static double ScaleForDifficulty(float difficulty)
    {
        if (!float.IsFinite(difficulty) || difficulty <= 0.026f)
            return 1d;

        var stronger = Math.Clamp((difficulty - 0.026f) / (0.036f - 0.026f), 0f, 1f);
        return 1d + (MaximumSpeciesScale - 1d) * stronger;
    }

    /// <summary>Same demand for the same species and input; the clutch/weakest link is applied separately.</summary>
    public static double Kgf(float normalizedIndex, double speciesScale)
    {
        if (!float.IsFinite(normalizedIndex))
            throw new ArgumentOutOfRangeException(nameof(normalizedIndex));
        if (!double.IsFinite(speciesScale) || speciesScale < 1d || speciesScale > MaximumSpeciesScale)
            throw new ArgumentOutOfRangeException(nameof(speciesScale));

        return StarterLineReferenceKgf * Math.Clamp(normalizedIndex, 0f, MaximumIndex) /
               ReferenceDemandIndex * speciesScale;
    }
}
