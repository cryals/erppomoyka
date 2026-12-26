// SPDX-License-Identifier: AGPL-3.0-or-later

namespace Content.Arcane.Server.Fishing.Preparation;

/// <summary>
/// Authored opt-in for the exact production station workbench.
/// The system separately validates real station, power, user and physical input.
/// </summary>
[RegisterComponent]
public sealed partial class FishingBaitPreparationComponent : Component;
