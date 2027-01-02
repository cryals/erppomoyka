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
        var e3 = EntityManager.System<Content.Arcane.Server.Fishing.PrivateEmeraldE3LeaseSystem>();
        var projection=EntityManager.System<Content.Arcane.Server.Fishing.PrivateStationFloatProjectionSystem>();
        var typed=EntityManager.System<Content.Arcane.Server.Fishing.PublicTexasProjectionResultSystem>();
        if(typed.IsProtectedEntity(ent.Owner)||typed.IsRunForActor(args.User))return;
        if (e3.IsE3Evidence(ent.Owner) || e3.IsE3Evidence(args.User) || !HasComp<FishComponent>(ent.Owner) ||
            HasComp<Content.Arcane.Server.Fishing.PrivateStationFloatProjectionResultComponent>(ent.Owner) ||
            projection.InPrivateProjectionMap(ent.Owner)||projection.InPrivateProjectionMap(args.User))
            return;

        ProgressAll(args.User);
    }
    internal void ObservePublicTexasNativeFish(Content.Arcane.Server.Fishing.PublicTexasProjectionResultSystem.Landing t)
    {
        if(EntityManager.System<Content.Arcane.Server.Fishing.PublicTexasProjectionResultSystem>().TryClaimAchievement(t))ProgressAll(t.Owner.Avatar);
    }
}
