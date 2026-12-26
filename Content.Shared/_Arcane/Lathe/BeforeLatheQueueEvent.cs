using Content.Shared.Research.Prototypes;
using Robust.Shared.GameObjects;

namespace Content.Shared.Lathe;

/// <summary>
/// Allows a machine to reject a production request before its batch is admitted or materials are debited.
/// Raised on the lathe, server only, after validating native recipe availability and supply.
/// </summary>
[ByRefEvent]
public record struct BeforeLatheQueueEvent(LatheRecipePrototype Recipe, int RequestedQuantity)
{
    public bool Cancelled;

    /// <summary>
    /// Optional machine-specific payment transaction. The function must either debit all
    /// materials and admit the provided batch exactly once, or return false without either.
    /// Used only by the guarded fishing workbench; ordinary lathes use their existing path.
    /// </summary>
    public Func<Action, bool>? PayAndAdmit;
}
