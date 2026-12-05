namespace Content.Arcane.Common.Medical.Skills;

/// <summary>
/// Raised on the user after restoring health with a healing item or injecting a patient.
/// </summary>
[ByRefEvent]
public readonly record struct UserAppliedHealingEvent
{
}
