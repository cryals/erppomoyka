// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Linq;
using Content.Arcane.Shared.Bitrunning;
using Content.Arcane.Shared.Bitrunning.Components;
using Content.Shared.Hands;
using Content.Shared.Storage.Components;
using Content.Shared.Storage.EntitySystems;
using Robust.Shared.Containers;

namespace Content.Arcane.Server.Fishing;

[RegisterComponent]
public sealed partial class LoneStarBaitIssuerComponent : Component
{
    internal bool IssuanceAttempted;
}

[RegisterComponent, UnsavedComponent]
public sealed partial class LoneStarIssuedBaitRuntimeComponent : Component
{
    internal EntityUid Server;
    internal EntityUid Map;
    internal EntityUid Grid;

    // Scoped to one synchronous native operation only. No saved/networked authority.
    internal Func<BaseContainer, bool>? NativeInsertGuard;
    internal Func<EntityUid, bool>? NativePickupGuard;
    internal bool EvaluatingGuard;
    internal Func<BaseContainer, bool>? NativeRemoveGuard;
}

/// <summary>Exact two cabin-issued boot pairs, separate from bait and station boots.</summary>
[RegisterComponent, UnsavedComponent]
public sealed partial class LoneStarCabinBootRuntimeComponent : Component
{
    internal EntityUid Server;
    internal EntityUid Map;
    internal EntityUid Grid;
}

public sealed partial class FishingLoanerBaitIssueSystem : EntitySystem
{
    private const int Portions = 12;
    private const int BootPairs = 2;
    internal const string CabinBootPrototype = "ArcaneLoneStarCabinFishingBoots";
    [Dependency] private SharedEntityStorageSystem _storage = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private MetaDataSystem _meta = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<LoneStarIssuedBaitRuntimeComponent, MapUidChangedEvent>(OnMoved);
        SubscribeLocalEvent<LoneStarIssuedBaitRuntimeComponent, ContainerGettingInsertedAttemptEvent>(OnContainerAttempt);
        SubscribeLocalEvent<LoneStarIssuedBaitRuntimeComponent, BeforeGettingEquippedHandEvent>(OnBeforePickup);
        SubscribeLocalEvent<LoneStarIssuedBaitRuntimeComponent, ContainerGettingRemovedAttemptEvent>(OnContainerRemovalAttempt);
        SubscribeLocalEvent<LoneStarIssuedBaitRuntimeComponent, MetaFlagRemoveAttemptEvent>(OnMetaFlagRemoveAttempt);
        SubscribeLocalEvent<LoneStarCabinBootRuntimeComponent, MapUidChangedEvent>(OnBootMoved);
        SubscribeLocalEvent<LoneStarCabinBootRuntimeComponent, ContainerGettingInsertedAttemptEvent>(OnBootContainerAttempt);
        SubscribeLocalEvent<LoneStarCabinBootRuntimeComponent, MetaFlagRemoveAttemptEvent>(OnBootMetaFlagRemoveAttempt);
    }

    // Only the real coldboot loader calls this, before activation/debit.
    internal bool TryIssueForRun(EntityUid server, EntityUid map, EntityUid grid)
    {
        if (!IsLive(server) || !IsLive(map) || !IsLive(grid) ||
            !TryComp<QuantumServerComponent>(server, out var run) ||
            run.State != BitrunningServerState.Ready || run.CurrentDomain != null || run.DomainMapUid != null ||
            !HasComp<BitrunningDomainRuntimeComponent>(map) || Transform(grid).MapUid != map)
            return false;

        EntityUid? crate = null;
        LoneStarBaitIssuerComponent? issuer = null;
        var query = AllEntityQuery<LoneStarBaitIssuerComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var marker, out var xform))
        {
            if (xform.MapUid != map)
                continue;
            if (crate != null || xform.GridUid != grid ||
                MetaData(uid).EntityPrototype?.ID != "CrateWooden")
                return false;
            crate = uid;
            issuer = marker;
        }

        if (crate is not { } target || issuer == null || issuer.IssuanceAttempted ||
            !TryComp<EntityStorageComponent>(target, out var storage) || storage.Open ||
            storage.Contents.ContainedEntities.Count != 6 ||
            storage.Capacity - storage.Contents.ContainedEntities.Count < Portions + BootPairs)
            return false;

        // Even a failed attempt is not retried on this grid. Caller deletes failed map.
        issuer.IssuanceAttempted = true;
        var original = storage.Contents.ContainedEntities.ToArray();
        var originalIds = original.Select(x => MetaData(x).EntityPrototype?.ID).ToArray();
        if (originalIds.Count(x => x == "ClothingHeadFishCap") != 2 ||
            originalIds.Count(x => x == "DrinkWaterBottleFull") != 2 ||
            originalIds.Count(x => x == "FoodBreadPlainSlice") != 2)
            return false;
        var issued = new List<EntityUid>(Portions);
        for (var i = 0; i < Portions; i++)
        {
            if (!IsLive(target) || storage.Open || !InDomain(target, map, grid))
                return false;

            var bait = Spawn(i < 6 ? "ArcaneFishingBaitBread" : "ArcaneFishingBaitDough",
                Transform(target).Coordinates);
            var receipt = EnsureComp<LoneStarIssuedBaitRuntimeComponent>(bait);
            receipt.Server = server;
            receipt.Map = map;
            receipt.Grid = grid;
            _meta.AddFlag(bait, MetaDataFlags.ExtraTransformEvents);
            issued.Add(bait);

            if (!InDomain(bait, map, grid) || !_storage.CanInsert(bait, target, storage) ||
                storage.Open || !_storage.Insert(bait, target, storage) ||
                !ContainedExactly(bait, target, storage, map, grid))
                return false;
        }

        // The same one coldboot attempt owns the two boot originals. Never issue
        // clothing on crate open, avatar connection, or subsequent retry.
        var boots = new List<EntityUid>(BootPairs);
        for (var i = 0; i < BootPairs; i++)
        {
            if (!IsLive(target) || storage.Open || !InDomain(target, map, grid))
                return false;

            var boot = Spawn(CabinBootPrototype, Transform(target).Coordinates);
            var receipt = EnsureComp<LoneStarCabinBootRuntimeComponent>(boot);
            receipt.Server = server;
            receipt.Map = map;
            receipt.Grid = grid;
            _meta.AddFlag(boot, MetaDataFlags.ExtraTransformEvents);
            boots.Add(boot);

            if (!InDomain(boot, map, grid) || !_storage.CanInsert(boot, target, storage) ||
                storage.Open || !_storage.Insert(boot, target, storage) ||
                !ContainedExactly(boot, target, storage, map, grid))
                return false;
        }

        return IsLive(target) && !storage.Open &&
               storage.Contents.ContainedEntities.Count == original.Length + issued.Count + boots.Count &&
               original.All(x => IsLive(x) && InDomain(x, map, grid) && Transform(x).ParentUid == target &&
                   _containers.TryGetContainingContainer(x, out var current) && ReferenceEquals(current, storage.Contents)) &&
               issued.All(x => ContainedExactly(x, target, storage, map, grid)) &&
               boots.All(x => ContainedExactly(x, target, storage, map, grid) &&
                   TryComp<LoneStarCabinBootRuntimeComponent>(x, out var receipt) &&
                   receipt.Server == server && receipt.Map == map && receipt.Grid == grid &&
                   (MetaData(x).Flags & MetaDataFlags.ExtraTransformEvents) != 0);
    }

    internal bool IsIssuedForRig(EntityUid bait, EntityUid rig)
    {
        if (!IsLive(bait) || !IsLive(rig) ||
            MetaData(rig).EntityPrototype?.ID != LoneStarLoanerRuntimeComponent.FittedPrototype ||
            !TryComp<LoneStarIssuedBaitRuntimeComponent>(bait, out var stock) ||
            !TryComp<LoneStarLoanerRuntimeComponent>(rig, out var rod) ||
            !IsLive(stock.Server) || !IsLive(stock.Map) || !IsLive(stock.Grid) ||
            (MetaData(bait).Flags & MetaDataFlags.ExtraTransformEvents) == 0 ||
            stock.Server != rod.Server || stock.Map != rod.Map || stock.Grid != rod.Grid ||
            !TryComp<QuantumServerComponent>(stock.Server, out var run) ||
            run.State != BitrunningServerState.Running ||
            run.CurrentDomain != LoneStarLoanerRuntimeComponent.Domain ||
            run.DomainMapUid != stock.Map || run.DomainGridUid != stock.Grid)
            return false;

        return InDomain(bait, stock.Map, stock.Grid) && InDomain(rig, stock.Map, stock.Grid);
    }

    private bool ContainedExactly(EntityUid item, EntityUid crate, EntityStorageComponent storage, EntityUid map, EntityUid grid)
        => IsLive(item) && InDomain(item, map, grid) && Transform(item).ParentUid == crate &&
           _containers.TryGetContainingContainer(item, out var current) &&
           ReferenceEquals(current, storage.Contents) &&
           TryComp<InsideEntityStorageComponent>(item, out var inside) && inside.Storage == crate;

    private bool IsLive(EntityUid uid)
        => !TerminatingOrDeleted(uid) && !EntityManager.IsQueuedForDeletion(uid);

    private bool InDomain(EntityUid uid, EntityUid map, EntityUid grid)
        => IsLive(uid) && Transform(uid).MapUid == map && Transform(uid).GridUid == grid;

    private void OnContainerAttempt(Entity<LoneStarIssuedBaitRuntimeComponent> bait, ref ContainerGettingInsertedAttemptEvent args)
    {
        if (!InDomain(bait.Owner, bait.Comp.Map, bait.Comp.Grid) ||
            !InDomain(args.Container.Owner, bait.Comp.Map, bait.Comp.Grid))
        {
            args.Cancel();
            return;
        }

        // Item-side event runs after the destination's native attempt event.
        var destination = args.Container;
        if (bait.Comp.NativeInsertGuard is { } guard &&
            !EvaluateGuard(bait.Comp, () => guard(destination)))
            args.Cancel();
    }

    private void OnBeforePickup(Entity<LoneStarIssuedBaitRuntimeComponent> bait, ref BeforeGettingEquippedHandEvent args)
    {
        // User-side BeforeEquippingHandEvent already ran. Cancel before DoPickup
        // if authority changed; the final native CanInsert still rechecks.
        var user = args.User;
        if (bait.Comp.NativePickupGuard is { } guard &&
            !EvaluateGuard(bait.Comp, () => guard(user)))
            args.Cancelled = true;
    }

    private static bool EvaluateGuard(LoneStarIssuedBaitRuntimeComponent receipt, Func<bool> test)
    {
        if (receipt.EvaluatingGuard)
            return false;
        receipt.EvaluatingGuard = true;
        try
        {
            return test();
        }
        finally
        {
            receipt.EvaluatingGuard = false;
        }
    }

    private void OnContainerRemovalAttempt(Entity<LoneStarIssuedBaitRuntimeComponent> bait, ref ContainerGettingRemovedAttemptEvent args)
    {
        if (bait.Comp.NativeRemoveGuard is not { } guard)
            return;

        var source = args.Container;
        if (!EvaluateGuard(bait.Comp, () => guard(source)))
            args.Cancel();
    }

    private void OnMoved(Entity<LoneStarIssuedBaitRuntimeComponent> bait, ref MapUidChangedEvent args)
    {
        // Transform is still propagating; only queue deletion, never reparent or delete synchronously.
        if (args.OldMap == bait.Comp.Map && args.NewMap != bait.Comp.Map && IsLive(bait.Owner))
            QueueDel(bait.Owner);
    }

    private void OnBootContainerAttempt(Entity<LoneStarCabinBootRuntimeComponent> item, ref ContainerGettingInsertedAttemptEvent args)
    {
        if (!InDomain(item.Owner, item.Comp.Map, item.Comp.Grid) ||
            !InDomain(args.Container.Owner, item.Comp.Map, item.Comp.Grid))
            args.Cancel();
    }

    private void OnBootMoved(Entity<LoneStarCabinBootRuntimeComponent> item, ref MapUidChangedEvent args)
    {
        if (args.OldMap == item.Comp.Map && args.NewMap != item.Comp.Map && IsLive(item.Owner))
            QueueDel(item.Owner);
    }

    private void OnBootMetaFlagRemoveAttempt(Entity<LoneStarCabinBootRuntimeComponent> item, ref MetaFlagRemoveAttemptEvent args)
    {
        if ((args.ToRemove & MetaDataFlags.ExtraTransformEvents) != 0 && item.Comp.LifeStage <= ComponentLifeStage.Running)
            args.ToRemove &= ~MetaDataFlags.ExtraTransformEvents;
    }

    private void OnMetaFlagRemoveAttempt(Entity<LoneStarIssuedBaitRuntimeComponent> bait, ref MetaFlagRemoveAttemptEvent args)
    {
        if ((args.ToRemove & MetaDataFlags.ExtraTransformEvents) != 0 && bait.Comp.LifeStage <= ComponentLifeStage.Running)
            args.ToRemove &= ~MetaDataFlags.ExtraTransformEvents;
    }
}
