// SPDX-License-Identifier: AGPL-3.0-or-later

namespace Content.Arcane.Server.Fishing;

/// <summary>Original Mudwater grid loaners only; runtime authority is never serialized.</summary>
[RegisterComponent, UnsavedComponent]
public sealed partial class MudwaterLoanerRuntimeComponent : Component
{
    internal const string Prototype = "ArcaneMudwaterLoanerRod";
    internal const string Domain = "MudwaterRiver";
    internal const string MapPath = "/Maps/_Arcane/Bitrun/fishing/mudwater-river.yml";

    internal static bool IsPublicWater(string? prototype)
        => prototype is "ArcaneMudwaterSummerBendFishingWater" or "ArcaneMudwaterPikeShoalFishingWater";

    internal EntityUid Server;
    internal EntityUid Map;
    internal EntityUid Grid;
    internal MudwaterBaitSlotComponent? BaitSlotIdentity;
}
