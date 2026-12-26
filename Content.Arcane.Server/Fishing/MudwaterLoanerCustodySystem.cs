// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Goobstation.Shared.Fishing.Components;
using Robust.Shared.Containers;

namespace Content.Arcane.Server.Fishing;

/// <summary>Physical custody of the two exact original Mudwater domain loaners, never ordinary station rods.</summary>
public sealed partial class MudwaterLoanerCustodySystem : EntitySystem
{
    [Dependency] private MetaDataSystem _meta = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<MudwaterLoanerRuntimeComponent, MapUidChangedEvent>(OnMoved);
        SubscribeLocalEvent<MudwaterLoanerRuntimeComponent, ContainerGettingInsertedAttemptEvent>(OnContainerAttempt);
        SubscribeLocalEvent<MudwaterLoanerRuntimeComponent, MetaFlagRemoveAttemptEvent>(OnMetaFlagRemoveAttempt);
    }

    /// <summary>ColdBoot only, after validating exact map path and both original anchors.</summary>
    internal bool TryBindOriginal(EntityUid server, EntityUid map, EntityUid grid, EntityUid rod)
    {
        if (!IsLive(server) || !IsLive(map) || !IsLive(grid) ||
            !InDomain(rod, map, grid) || Transform(rod).ParentUid != grid ||
            MetaData(rod).EntityPrototype?.ID != MudwaterLoanerRuntimeComponent.Prototype ||
            !TryComp<FishingRodComponent>(rod, out var fishing) || !fishing.ExternalCycle ||
            HasComp<MudwaterLoanerRuntimeComponent>(rod))
            return false;

        var issued = EnsureComp<MudwaterLoanerRuntimeComponent>(rod);
        issued.Server = server;
        issued.Map = map;
        issued.Grid = grid;
        _meta.AddFlag(rod, MetaDataFlags.ExtraTransformEvents);

        return InDomain(rod, map, grid) && Transform(rod).ParentUid == grid &&
               TryComp<MudwaterLoanerRuntimeComponent>(rod, out var current) &&
               ReferenceEquals(issued, current) &&
               (MetaData(rod).Flags & MetaDataFlags.ExtraTransformEvents) != 0;
    }

    private bool IsLive(EntityUid uid)
        => !TerminatingOrDeleted(uid) && !EntityManager.IsQueuedForDeletion(uid);

    private bool InDomain(EntityUid uid, EntityUid map, EntityUid grid)
        => IsLive(uid) && Transform(uid).MapUid == map && Transform(uid).GridUid == grid;

    private void OnContainerAttempt(Entity<MudwaterLoanerRuntimeComponent> item,
        ref ContainerGettingInsertedAttemptEvent args)
    {
        if (!InDomain(item.Owner, item.Comp.Map, item.Comp.Grid) ||
            !InDomain(args.Container.Owner, item.Comp.Map, item.Comp.Grid))
            args.Cancel();
    }

    private void OnMoved(Entity<MudwaterLoanerRuntimeComponent> item, ref MapUidChangedEvent args)
    {
        // Transform updates are in progress. Never reparent or synchronously delete;
        // queued deletion belongs to the exact original UID, including nested transport.
        if (args.OldMap == item.Comp.Map && args.NewMap != item.Comp.Map)
            QueueDel(item.Owner);
    }

    private void OnMetaFlagRemoveAttempt(Entity<MudwaterLoanerRuntimeComponent> item, ref MetaFlagRemoveAttemptEvent args)
    {
        if ((args.ToRemove & MetaDataFlags.ExtraTransformEvents) != 0 &&
            item.Comp.LifeStage <= ComponentLifeStage.Running)
            args.ToRemove &= ~MetaDataFlags.ExtraTransformEvents;
    }
}
