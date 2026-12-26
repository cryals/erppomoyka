// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.Containers;

namespace Content.Arcane.Server.Fishing;

/// <summary>Origin of exactly one original fitted domain rig or one of its original mounted parts.</summary>
[RegisterComponent, UnsavedComponent]
public sealed partial class LoneStarFittedGearRuntimeComponent : Component
{
    internal EntityUid Server;
    internal EntityUid Map;
    internal EntityUid Grid;
    internal EntityUid OriginalRig;
}

public sealed partial class LoneStarFittedGearCustodySystem : EntitySystem
{
    [Dependency] private MetaDataSystem _meta = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<LoneStarFittedGearRuntimeComponent, MapUidChangedEvent>(OnMoved);
        SubscribeLocalEvent<LoneStarFittedGearRuntimeComponent, ContainerGettingInsertedAttemptEvent>(OnContainerAttempt);
        SubscribeLocalEvent<LoneStarFittedGearRuntimeComponent, MetaFlagRemoveAttemptEvent>(OnMetaFlagRemoveAttempt);
    }

    /// <summary>Called only by original Lone Star ColdBoot after native gear and bait-slot validation.</summary>
    internal bool TryBindFittedSet(EntityUid server, EntityUid map, EntityUid grid,
        EntityUid rig, FishingFloatRigSnapshot gear)
    {
        if (!IsLive(server) || !IsLive(map) || !IsLive(grid))
            return false;

        EntityUid[] items = [rig, gear.Body, gear.Reel, gear.Line, gear.Terminal, gear.Float];
        var distinct = new HashSet<EntityUid>();
        foreach (var item in items)
        {
            if (!distinct.Add(item) || !InDomain(item, map, grid) ||
                HasComp<LoneStarFittedGearRuntimeComponent>(item) ||
                Transform(item).ParentUid != (item == rig ? grid : rig))
                return false;
        }

        foreach (var item in items)
        {
            var origin = EnsureComp<LoneStarFittedGearRuntimeComponent>(item);
            origin.Server = server;
            origin.Map = map;
            origin.Grid = grid;
            origin.OriginalRig = rig;
            _meta.AddFlag(item, MetaDataFlags.ExtraTransformEvents);
        }

        return true;
    }

    internal bool MatchesFittedSet(EntityUid rig, FishingFloatRigSnapshot gear,
        LoneStarLoanerRuntimeComponent issued)
        => Matches(rig, rig, issued) &&
           Matches(gear.Body, rig, issued) && Matches(gear.Reel, rig, issued) &&
           Matches(gear.Line, rig, issued) && Matches(gear.Terminal, rig, issued) &&
           Matches(gear.Float, rig, issued);

    private bool Matches(EntityUid item, EntityUid rig, LoneStarLoanerRuntimeComponent issued)
        => InDomain(item, issued.Map, issued.Grid) &&
           TryComp<LoneStarFittedGearRuntimeComponent>(item, out var origin) &&
           origin.Server == issued.Server && origin.Map == issued.Map && origin.Grid == issued.Grid &&
           origin.OriginalRig == rig &&
           (MetaData(item).Flags & MetaDataFlags.ExtraTransformEvents) != 0;

    private bool IsLive(EntityUid uid)
        => !TerminatingOrDeleted(uid) && !EntityManager.IsQueuedForDeletion(uid);

    private bool InDomain(EntityUid uid, EntityUid map, EntityUid grid)
        => IsLive(uid) && Transform(uid).MapUid == map && Transform(uid).GridUid == grid;

    private void OnContainerAttempt(Entity<LoneStarFittedGearRuntimeComponent> item,
        ref ContainerGettingInsertedAttemptEvent args)
    {
        if (!InDomain(item.Owner, item.Comp.Map, item.Comp.Grid) ||
            !InDomain(args.Container.Owner, item.Comp.Map, item.Comp.Grid))
            args.Cancel();
    }

    private void OnMoved(Entity<LoneStarFittedGearRuntimeComponent> item, ref MapUidChangedEvent args)
    {
        // Transform updates are in progress and positional queries may be stale.
        // Never reparent or synchronously delete here. A later same-tick move cannot unqueue deletion.
        if (args.OldMap == item.Comp.Map && args.NewMap != item.Comp.Map)
            QueueDel(item.Owner);
    }

    private void OnMetaFlagRemoveAttempt(Entity<LoneStarFittedGearRuntimeComponent> item,
        ref MetaFlagRemoveAttemptEvent args)
    {
        if ((args.ToRemove & MetaDataFlags.ExtraTransformEvents) != 0 &&
            item.Comp.LifeStage <= ComponentLifeStage.Running)
            args.ToRemove &= ~MetaDataFlags.ExtraTransformEvents;
    }
}
