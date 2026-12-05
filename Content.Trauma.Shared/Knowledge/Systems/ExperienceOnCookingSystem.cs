// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Trauma.Common.Kitchen;
using Content.Trauma.Common.Knowledge.Components;
using Content.Trauma.Shared.Knowledge.Components;

namespace Content.Trauma.Shared.Knowledge.Systems;

public sealed partial class ExperienceOnCookingSystem : EntitySystem
{
    [Dependency] private SharedKnowledgeSystem _knowledge = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<KnowledgeHolderComponent, CookedFoodEvent>(_knowledge.RelayActiveEvent);
    }

    [SubscribeLocalEvent]
    private void OnCookedFood(Entity<ExperienceOnCookingComponent> ent, ref CookedFoodEvent args)
    {
        // Arcane-Edit: tracked unique recipes > practice is no longer capped by recipe variety

        // TODO: scale XP gain by the nutrition or something
        var xp = args.Count * ent.Comp.Scale;
        _knowledge.AddExperience(ent.Owner, args.User, xp); // Arcane-Edit: limit by unique recipes > no limit
    }
}
