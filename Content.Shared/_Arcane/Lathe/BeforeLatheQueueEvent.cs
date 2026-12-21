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
}
