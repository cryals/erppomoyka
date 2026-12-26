// SPDX-License-Identifier: AGPL-3.0-or-later

namespace Content.Arcane.Server.Fishing;

/// <summary>
/// Runtime identity issued to rods loaded from the original Lone Star domain grid.
/// It is not a map editor or serialized authority.
/// </summary>
[RegisterComponent, UnsavedComponent]
public sealed partial class LoneStarLoanerRuntimeComponent : Component
{
    internal const string Prototype = "ArcaneLoneStarLoanerRod";
    internal const string Domain = "LoneStarLake";
    internal EntityUid Server;
    internal EntityUid Map;
    internal EntityUid Grid;
}
