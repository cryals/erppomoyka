// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Trauma.Shared.Knowledge.Systems;

namespace Content.Trauma.Shared.Knowledge.Components;

/// <summary>
/// Knowledge component to gain XP whenever you cook food in a microwave etc.
/// </summary>
[RegisterComponent, NetworkedComponent, Access(typeof(ExperienceOnCookingSystem))]
// Arcane-Edit: removed AutoGenerateComponentState; recipe-cap state is no longer tracked
public sealed partial class ExperienceOnCookingComponent : Component
{
    /// <summary>
    /// How much XP you get per food cooked.
    /// </summary>
    [DataField]
    public int Scale = 15;

    // Arcane-Edit: removed Cooked and Limit, which only supported the former practice cap
}
