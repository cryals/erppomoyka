using Content.Shared.Materials;
using Robust.Shared.Prototypes;

namespace Content.Shared.Lathe;

/// <summary>
/// Server-local opt-in for machines requiring an all-or-nothing material return.
/// A refused transaction must preserve the paid native batch/current recipe.
/// </summary>
[ByRefEvent]
public record struct BeforeLatheRefundEvent(IReadOnlyDictionary<ProtoId<MaterialPrototype>, int> Amounts)
{
    public Func<Action, bool>? RefundAndRemove;
}
