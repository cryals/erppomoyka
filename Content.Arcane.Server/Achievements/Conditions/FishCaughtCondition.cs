using Content.Goobstation.Shared.Fishing.Components;
using Content.Goobstation.Shared.Fishing.Events;

namespace Content.Arcane.Server.Achievements.Conditions;

public sealed partial class FishCaughtCondition : AchievementCondition;

public sealed partial class FishCaughtConditionSystem : AchievementConditionSystem<FishCaughtCondition>
{
    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<MetaDataComponent, FishCaughtEvent>(OnFishCaught);
    }

    private void OnFishCaught(Entity<MetaDataComponent> ent, ref FishCaughtEvent args)
    {
        // The legacy station award event also describes junk and other non-fish rewards.
        if (!HasComp<FishComponent>(ent.Owner))
            return;

        ProgressAll(args.User);
    }
}
