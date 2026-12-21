// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.EntityTable.EntitySelectors;

namespace Content.Goobstation.Shared.Fishing.Components;

[RegisterComponent]
public sealed partial class FishingSpotComponent : Component
{
    // Arcane-Start
    /// <summary>
    /// This water tile can support a fishing zone but cannot start fishing on collision.
    /// </summary>
    [DataField]
    public bool ZoneWater;

    // Arcane-End
    /// <summary>
    /// All possible fishes to catch here
    /// </summary>
    [DataField(required: true)]
    public EntityTableSelector FishList;

    /// <summary>
    /// Default time for fish to occur
    /// </summary>
    [DataField]
    public float FishDefaultTimer;

    /// <summary>
    /// Variety number that FishDefaultTimer can go up or down to randomly
    /// </summary>
    [DataField]
    public float FishTimerVariety;
}
