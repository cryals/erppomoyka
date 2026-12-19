// SPDX-License-Identifier: AGPL-3.0-or-later


namespace Content.Goobstation.Shared.Virology;

[RegisterComponent] // Arcane-Edit: generated network state > server-owned sample
public sealed partial class DiseaseSwabComponent : Component
{
    /// <summary>
    /// EntityUid of the sampled disease.
    /// </summary>
    [ViewVariables] // Arcane-Edit: replicated reference > server-only reference
    public EntityUid? DiseaseUid;
}
