using Content.Shared.Weapons.Melee.Events;
using Content.Trauma.Common.Knowledge.Components;
using Content.Trauma.Shared.Knowledge.Systems;
using Content.Trauma.Shared.Weapons.Classes;

namespace Content.Arcane.Shared.MartialArts;

/// <summary>
/// Routes hits with unarmed-class weapons to the Capoeira parry handler without replaying
/// the martial art's ordinary melee effects.
/// </summary>
public sealed partial class UnarmedHitRelaySystem : EntitySystem
{
    [Dependency] private SharedKnowledgeSystem _knowledge = default!;
    [Dependency] private WeaponClassSystem _weaponClass = default!;
    [Dependency] private EntityQuery<KnowledgeHolderComponent> _holderQuery = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<MeleeHitEvent>(OnMeleeHit);
    }

    private void OnMeleeHit(MeleeHitEvent args)
    {
        if (!args.IsHit || args.Handled || args.HitEntities.Count == 0
            || args.Weapon == args.User
            || !_weaponClass.IsUnarmed(args.User, args.Weapon)
            || !_holderQuery.TryComp(args.User, out var holder))
            return;

        var hit = new CapoeiraUnarmedWeaponHitEvent(args);
        _knowledge.RelayMartialArt((args.User, holder), ref hit);
    }
}

[ByRefEvent]
internal readonly record struct CapoeiraUnarmedWeaponHitEvent(MeleeHitEvent Hit);
