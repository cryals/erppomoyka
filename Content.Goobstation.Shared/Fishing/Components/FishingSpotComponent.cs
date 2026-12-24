// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.EntityTable.EntitySelectors;

// Arcane-Start
using Content.Shared.EntityTable;
using Robust.Shared.Prototypes;
// Arcane-End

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

    // Arcane-Start
    /// <summary>
    /// Optional experimental mixed result source. Unset means ordinary fish only.
    /// </summary>
    [DataField]
    public ProtoId<EntityTablePrototype>? MixedCatchTable;
    // Arcane-End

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
