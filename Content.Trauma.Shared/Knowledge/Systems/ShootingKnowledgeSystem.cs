// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Goobstation.Common.Weapons.Ranged;
using Content.Shared.Mobs.Systems;
using Content.Shared.Projectiles;
using Content.Trauma.Common.Knowledge.Components;
using Content.Trauma.Shared.Knowledge.Components;
using Content.Trauma.Shared.Weapons.Classes; // Arcane

namespace Content.Trauma.Shared.Knowledge.Systems;

public sealed partial class ShootingKnowledgeSystem : EntitySystem
{
    [Dependency] private SharedKnowledgeSystem _knowledge = default!;
    [Dependency] private MobStateSystem _mobState = default!;

    [Dependency] private WeaponClassSystem _weaponClass = default!; // Arcane

    private static readonly EntProtoId ShootingKnowledge = "ShootingKnowledge";

    public override void Initialize()
    {
        base.Initialize();

        // TODO: change to aim speed
        SubscribeLocalEvent<AimSpeedKnowledgeComponent, GetRecoilModifiersEvent>(OnGetRecoilModifiers);

        SubscribeLocalEvent<KnowledgeHolderComponent, AmmoShotUserEvent>(OnAddShootingExperience);
        SubscribeLocalEvent<ProjectileComponent, ProjectileHitEvent>(OnHitShootingExperience);
    }

    private void OnGetRecoilModifiers(Entity<AimSpeedKnowledgeComponent> ent, ref GetRecoilModifiersEvent args)
    {
        if (args.Gun == args.User)
            return; // ignore laser eyes or whatever

        var level = _knowledge.GetLevel(ent);
        args.Modifier /= ent.Comp.Curve.GetCurve(level);
    }

    private void OnAddShootingExperience(Entity<KnowledgeHolderComponent> ent, ref AmmoShotUserEvent args)
    {
        // Arcane-Start
        if (!args.FiredHitscan && args.FiredProjectiles.Count == 0)
            return;
        // Arcane-End

        if (_knowledge.GetContainer(ent.Owner) is not { } brain)
            return;
        // TODO: scale it based on the gun, pistols are easier to shoot than railguns
        _knowledge.AddExperience(brain, ShootingKnowledge, 1); // Arcane-Edit: limit 20 > no limit
        // Arcane-Start
        if (args.Gun != ent.Owner && _weaponClass.GetKnowledge(args.Gun) is { } skill)
            _knowledge.AddExperience(brain, skill, 1);
        // Arcane-End
    }

    private void OnHitShootingExperience(Entity<ProjectileComponent> ent, ref ProjectileHitEvent args)
    {
        if (args.Shooter is not { } shooter || _knowledge.GetContainer(shooter) is not { } brain || !_mobState.IsAlive(args.Target))
            return;

        // TODO: higher caliber has higher limit
        _knowledge.AddExperience(brain, ShootingKnowledge, 1); // Arcane-Edit: limit 10 > no limit
    }
}
