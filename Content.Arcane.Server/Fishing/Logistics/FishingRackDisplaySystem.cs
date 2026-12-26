using Content.Arcane.Shared.Fishing;
using Content.Arcane.Shared.Fishing.Logistics;
using Content.Shared.Stacks;
using Robust.Shared.Containers;

namespace Content.Arcane.Server.Fishing.Logistics;

/// <summary>
/// Projects the physical contents of the rack onto its two display layers.
/// Neither the public appearance flags nor the workbench output control item access.
/// </summary>
public sealed partial class FishingRackDisplaySystem : EntitySystem
{
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private FishingRigSystem _rig = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<FishingRackDisplayComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<FishingRackDisplayComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<FishingRackDisplayComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<FishingRackDisplayComponent, EntInsertedIntoContainerMessage>(OnRackInserted);
        SubscribeLocalEvent<FishingRackDisplayComponent, EntRemovedFromContainerMessage>(OnRackRemoved);
        SubscribeLocalEvent<FishingRigComponent, EntInsertedIntoContainerMessage>(OnRigInserted);
        SubscribeLocalEvent<FishingRigComponent, EntRemovedFromContainerMessage>(OnRigRemoved);
        SubscribeLocalEvent<FishingDepotIngredientComponent, StackCountChangedEvent>(OnBaitCount);
    }

    private void OnStartup(Entity<FishingRackDisplayComponent> rack, ref ComponentStartup args) => Refresh(rack);
    private void OnMapInit(Entity<FishingRackDisplayComponent> rack, ref MapInitEvent args) => Refresh(rack);

    private void OnShutdown(Entity<FishingRackDisplayComponent> rack, ref ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(rack))
            SetLayers(rack, false, false);
    }

    private void OnRackInserted(Entity<FishingRackDisplayComponent> rack, ref EntInsertedIntoContainerMessage args)
    {
        if (args.Container.ID is FishingDepotSystem.RodsContainer or FishingDepotSystem.StockContainer)
            Refresh(rack);
    }

    private void OnRackRemoved(Entity<FishingRackDisplayComponent> rack, ref EntRemovedFromContainerMessage args)
    {
        if (args.Container.ID is FishingDepotSystem.RodsContainer or FishingDepotSystem.StockContainer)
            Refresh(rack);
    }

    private void OnRigInserted(Entity<FishingRigComponent> rig, ref EntInsertedIntoContainerMessage args)
    {
        if (args.Container.ID is "fishing-body" or "fishing-reel")
            RefreshParent(rig, FishingDepotSystem.RodsContainer);
    }

    private void OnRigRemoved(Entity<FishingRigComponent> rig, ref EntRemovedFromContainerMessage args)
    {
        if (args.Container.ID is "fishing-body" or "fishing-reel")
            RefreshParent(rig, FishingDepotSystem.RodsContainer);
    }

    private void OnBaitCount(EntityUid item, FishingDepotIngredientComponent ingredient, StackCountChangedEvent args)
    {
        if (ingredient.Kind == FishingDepotKind.Bait && (args.OldCount > 0) != (args.NewCount > 0))
            RefreshParent(item, FishingDepotSystem.StockContainer);
    }

    private void RefreshParent(EntityUid item, string expectedContainer)
    {
        if (!TerminatingOrDeleted(item) && _containers.TryGetContainingContainer(item, out var parent) &&
            parent.ID == expectedContainer && HasComp<FishingRackDisplayComponent>(parent.Owner))
        {
            Refresh(parent.Owner);
        }
    }

    private void Refresh(EntityUid rack)
    {
        if (TerminatingOrDeleted(rack))
            return;

        var mounted = false;
        var stocked = false;
        if (HasComp<FishingTackleDepotComponent>(rack))
        {
            if (_containers.TryGetContainer(rack, FishingDepotSystem.RodsContainer, out var rods))
            {
                foreach (var rig in rods.ContainedEntities)
                {
                    if (TerminatingOrDeleted(rig) || !HasComp<FishingRigComponent>(rig))
                        continue;

                    var body = _rig.GetInstalledPart(rig, FishingRigSlot.Body);
                    var reel = _rig.GetInstalledPart(rig, FishingRigSlot.Reel);
                    if (HasComp<FishingRodBodyComponent>(body) &&
                        TryComp<FishingTackleComponent>(reel, out var tackle) && tackle.Slot == FishingRigSlot.Reel)
                    {
                        mounted = true;
                        break;
                    }
                }
            }

            if (_containers.TryGetContainer(rack, FishingDepotSystem.StockContainer, out var stock))
            {
                foreach (var item in stock.ContainedEntities)
                {
                    if (!TerminatingOrDeleted(item) && TryComp<FishingDepotIngredientComponent>(item, out var ingredient) &&
                        ingredient.Kind == FishingDepotKind.Bait && (!TryComp<StackComponent>(item, out var stack) || stack.Count > 0))
                    {
                        stocked = true;
                        break;
                    }
                }
            }
        }

        SetLayers(rack, mounted, stocked);
    }

    private void SetLayers(EntityUid rack, bool mounted, bool stocked)
    {
        _appearance.SetData(rack, FishingRackVisuals.MountedRod, mounted);
        _appearance.SetData(rack, FishingRackVisuals.StockedTray, stocked);
    }
}
