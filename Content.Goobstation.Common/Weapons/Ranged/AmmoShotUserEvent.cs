// SPDX-License-Identifier: AGPL-3.0-or-later

namespace Content.Goobstation.Common.Weapons.Ranged;

/// <summary>
/// Raised on a user when projectiles have been fired from gun.
/// </summary>
[ByRefEvent]
public record struct AmmoShotUserEvent(EntityUid Gun, List<EntityUid> FiredProjectiles, bool FiredHitscan = false); // Arcane-Edit: projectiles only > also track a confirmed hitscan
