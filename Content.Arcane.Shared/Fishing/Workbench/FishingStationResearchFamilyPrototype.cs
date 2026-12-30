using Content.Arcane.Shared.Bitrunning.Prototypes;
using Content.Shared.Research.Prototypes;
using Robust.Shared.Prototypes;

namespace Content.Arcane.Shared.Fishing.Workbench;

/// <summary>
/// Authored fishing research family schema. A definition is configuration only:
/// it neither registers a station nor grants a recipe, fragment or entitlement.
/// </summary>
[Prototype]
public sealed partial class FishingStationResearchFamilyPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>
    /// The exact ordered native recipes in this family.
    /// </summary>
    [DataField(required: true)]
    public List<ProtoId<LatheRecipePrototype>> Recipes { get; private set; } = new();

    /// <summary>
    /// The ordinary regional domain that can supply eligible completed-run evidence.
    /// </summary>
    [DataField(required: true)]
    public ProtoId<BitrunningVirtualDomainPrototype> Domain { get; private set; }

    /// <summary>
    /// Required distinct completed runs, to be authored only after pacing approval.
    /// </summary>
    [DataField(required: true)]
    public int RequiredDistinctReceipts { get; private set; }

    /// <summary>
    /// The physical fragment identity; the prototype itself is not evidence of issuance.
    /// </summary>
    [DataField(required: true)]
    public EntProtoId Fragment { get; private set; }

    /// <summary>
    /// The physical complete blueprint identity; not a generic research disk.
    /// </summary>
    [DataField(required: true)]
    public EntProtoId Blueprint { get; private set; }
}
