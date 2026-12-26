using Content.Arcane.Shared.Fishing.Logistics;
using Content.Server.Construction.Components;
using Content.Shared.Construction;
using Content.Shared.Examine;

namespace Content.Arcane.Server.Fishing.Logistics;

/// <summary>Native context-menu deconstruction is explicit for this fixed communal stock device.</summary>
[DataDefinition]
public sealed partial class FishingRackDismantleRequested : IGraphCondition
{
    public bool Condition(EntityUid uid, IEntityManager entityManager)
        => entityManager.HasComponent<FishingStationRackComponent>(uid) &&
           entityManager.TryGetComponent<ConstructionComponent>(uid, out var construction) &&
           construction.Graph.Id == "ArcaneFishingTackleLoadingRack" &&
           construction.Node == "rack" &&
           construction.DeconstructionNode == "start" &&
           construction.TargetNode == construction.DeconstructionNode;

    public bool DoExamine(ExaminedEvent args)
    {
        if (Condition(args.Examined, IoCManager.Resolve<IEntityManager>()))
            return false;

        args.PushMarkup(Loc.GetString("fishing-rack-dismantle-begin"));
        return true;
    }

    public IEnumerable<ConstructionGuideEntry> GenerateGuideEntry()
    {
        yield return new ConstructionGuideEntry
        {
            Localization = "fishing-rack-dismantle-begin",
        };
    }
}
