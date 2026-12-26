// SPDX-License-Identifier: AGPL-3.0-or-later

namespace Content.Arcane.Server.Fishing;

/// <summary>Runtime identity issued only to original Lone Star domain loaners. Never serialized.</summary>
[RegisterComponent, UnsavedComponent]
public sealed partial class LoneStarLoanerRuntimeComponent : Component
{
    internal const string Prototype = "ArcaneLoneStarLoanerRod";
    internal const string FittedPrototype = "ArcaneLoneStarFittedLoanerRod";
    internal const string Domain = "LoneStarLake";

    internal static bool IsLoanerPrototype(string? prototype)
        => prototype is Prototype or FittedPrototype;

    internal EntityUid Server;
    internal EntityUid Map;
    internal EntityUid Grid;
    internal FishingFloatRigSnapshot? IssuedGear;
    internal FishingBaitSlotState? IssuedBaitSlot;
}
