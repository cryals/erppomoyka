// <Trauma>
using Content.Trauma.Common.Materials;
// </Trauma>
using System.Linq;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Components;
using Content.Shared.Stacks;
using Content.Shared.Whitelist;
using JetBrains.Annotations;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;
using Content.Shared.Research.Components;
using Robust.Shared.Network; // Arcane

namespace Content.Shared.Materials;

/// <summary>
/// This handles storing materials and modifying their amounts
/// <see cref="MaterialStorageComponent"/>
/// </summary>
public abstract partial class SharedMaterialStorageSystem : EntitySystem
{
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private EntityWhitelistSystem _whitelistSystem = default!;
    [Dependency] private INetManager _net = default!; // Arcane

    /// <summary>
    /// Default volume for a sheet if the material's entity prototype has no material composition.
    /// </summary>
    private const int DefaultSheetVolume = 100;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<MaterialStorageComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<MaterialStorageComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<MaterialStorageComponent, TechnologyDatabaseModifiedEvent>(OnDatabaseModified);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        // Arcane-Start
        // Clients display the confirmed state; only the server expires it.
        if (_net.IsClient)
            return;
        // Arcane-End
        var query = EntityQueryEnumerator<InsertingMaterialStorageComponent>();
        while (query.MoveNext(out var uid, out var inserting))
        {
            if (_timing.CurTime < inserting.EndTime)
                continue;

            _appearance.SetData(uid, MaterialStorageVisuals.Inserting, false);
            RemComp(uid, inserting);
        }
    }

    private void OnMapInit(EntityUid uid, MaterialStorageComponent component, MapInitEvent args)
    {
        _appearance.SetData(uid, MaterialStorageVisuals.Inserting, false);
    }

    /// <summary>
    /// Gets all the materials stored on this entity
    /// </summary>
    /// <param name="ent"></param>
    /// <param name="localOnly">Include only materials held "locally", as determined by event subscribers</param>
    /// <returns></returns>
    public Dictionary<ProtoId<MaterialPrototype>, int> GetStoredMaterials(Entity<MaterialStorageComponent?> ent, bool localOnly = false)
    {
        if (!Resolve(ent, ref ent.Comp, false))
            return new();

        // clone so we don't modify by accident.
        var mats = new Dictionary<ProtoId<MaterialPrototype>, int>(ent.Comp.Storage);
        var ev = new GetStoredMaterialsEvent((ent, ent.Comp), mats, localOnly);
        RaiseLocalEvent(ent, ref ev, true);

        return ev.Materials;
    }

    /// <summary>
    /// Gets the volume of a specified material contained in this storage.
    /// </summary>
    /// <param name="uid"></param>
    /// <param name="material"></param>
    /// <param name="component"></param>
    /// <param name="localOnly"></param>
    /// <returns>The volume of the material</returns>
    [PublicAPI]
    public int GetMaterialAmount(EntityUid uid, MaterialPrototype material, MaterialStorageComponent? component = null, bool localOnly = false)
    {
        return GetMaterialAmount(uid, material.ID, component, localOnly);
    }

    /// <summary>
    /// Gets the volume of a specified material contained in this storage.
    /// </summary>
    /// <param name="uid"></param>
    /// <param name="material"></param>
    /// <param name="component"></param>
    /// <param name="localOnly"></param>
    /// <returns>The volume of the material</returns>
    public int GetMaterialAmount(EntityUid uid, string material, MaterialStorageComponent? component = null, bool localOnly = false)
    {
        if (!Resolve(uid, ref component))
            return 0; //you have nothing
        return GetStoredMaterials((uid, component), localOnly).GetValueOrDefault(material, 0);
    }

    /// <summary>
    /// Gets the total volume of all materials in the storage.
    /// </summary>
    /// <param name="uid"></param>
    /// <param name="component"></param>
    /// <param name="localOnly"></param>
    /// <returns>The volume of all materials in the storage</returns>
    public int GetTotalMaterialAmount(EntityUid uid, MaterialStorageComponent? component = null, bool localOnly = false)
    {
        if (!Resolve(uid, ref component))
            return 0;
        return GetStoredMaterials((uid, component), localOnly).Values.Sum();
    }

    // TODO: Revisit this if we ever decide to do things with storage limits. As it stands, the feature is unused.
    /// <summary>
    /// Tests if a specific amount of volume will fit in the storage.
    /// </summary>
    /// <param name="uid"></param>
    /// <param name="volume"></param>
    /// <param name="component"></param>
    /// <param name="localOnly"></param>
    /// <returns>If the specified volume will fit</returns>
    public bool CanTakeVolume(EntityUid uid, int volume, MaterialStorageComponent? component = null, bool localOnly = false)
    {
        if (!Resolve(uid, ref component))
            return false;
        return component.StorageLimit == null || GetTotalMaterialAmount(uid, component, true) + volume <= component.StorageLimit;
    }

    /// <summary>
    /// Checks if a certain material prototype is supported by this entity.
    /// </summary>
    public bool IsMaterialWhitelisted(Entity<MaterialStorageComponent?> ent, ProtoId<MaterialPrototype> material)
    {
        if (!Resolve(ent, ref ent.Comp))
            return false;

        if (ent.Comp.MaterialWhiteList == null)
            return true;

        return ent.Comp.MaterialWhiteList.Contains(material);
    }

    // Arcane-Start
    public void SetStorageLimit(EntityUid uid, int? storageLimit, MaterialStorageComponent? component = null)
    {
        if (!Resolve(uid, ref component))
            return;

        component.StorageLimit = storageLimit;
        Dirty(uid, component);
    }
    // Arcane-End

    /// <summary>
    /// Checks if the specified material can be changed by the specified volume.
    /// </summary>
    /// <param name="uid"></param>
    /// <param name="materialId"></param>
    /// <param name="volume"></param>
    /// <param name="component"></param>
    /// <param name="localOnly"></param>
    /// <returns>If the amount can be changed</returns>
    public bool CanChangeMaterialAmount(EntityUid uid, string materialId, int volume, MaterialStorageComponent? component = null, bool localOnly = false)
    {
        if (!Resolve(uid, ref component))
            return false;

        if (!CanTakeVolume(uid, volume, component))
            return false;

        if (volume > 0 && !component.IgnoreMaterialWhiteList) // Trauma - add these conditions to disable the whitelist check
            if (!IsMaterialWhitelisted((uid, component), materialId))
                return false;

        var amount = GetMaterialAmount(uid, materialId, component, localOnly);
        return amount + volume >= 0;
    }

    /// <summary>
    /// Checks if the specified materials can be changed by the specified volumes.
    /// </summary>
    /// <param name="entity"></param>
    /// <param name="materials"></param>
    /// <returns>If the amount can be changed</returns>
    /// <param name="localOnly"></param>
    public bool CanChangeMaterialAmount(Entity<MaterialStorageComponent?> entity, Dictionary<string,int> materials, bool localOnly = false)
    {
        if (!Resolve(entity, ref entity.Comp))
            return false;

        var inVolume = materials.Values.Sum();
        var stored = GetStoredMaterials((entity, entity.Comp), localOnly);

        if (!CanTakeVolume(entity, inVolume, entity.Comp))
            return false;

        foreach (var (material, amount) in materials)
        {
            if (!IsMaterialWhitelisted(entity, material))
                return false;

            if (stored.GetValueOrDefault(material) + amount < 0)
                return false;
        }

        return true;
    }

    /// <summary>
    /// Changes the amount of a specific material in the storage.
    /// Still respects the filters in place.
    /// </summary>
    /// <param name="uid"></param>
    /// <param name="materialId"></param>
    /// <param name="volume"></param>
    /// <param name="component"></param>
    /// <param name="dirty"></param>
    /// <param name="localOnly"></param>
    /// <returns>If it was successful</returns>
    public bool TryChangeMaterialAmount(EntityUid uid, string materialId, int volume, MaterialStorageComponent? component = null, bool dirty = true, bool localOnly = false)
    {
        if (!Resolve(uid, ref component))
            return false;

        if (!CanChangeMaterialAmount(uid, materialId, volume, component, localOnly))
            return false;

        var changeEv = new ConsumeStoredMaterialsEvent((uid, component), new() {{materialId, volume}}, localOnly);
        RaiseLocalEvent(uid, ref changeEv);
        var remaining = changeEv.Materials.Values.First();

        var existing = component.Storage.GetOrNew(materialId);

        var localUpperLimit = component.StorageLimit == null ? int.MaxValue : component.StorageLimit.Value - existing;
        var localLowerLimit = -existing;
        var localChange = Math.Clamp(remaining, localLowerLimit, localUpperLimit);

        existing += localChange;

        if (existing == 0)
            component.Storage.Remove(materialId);
        else
            component.Storage[materialId] = existing;

        var ev = new MaterialAmountChangedEvent();
        RaiseLocalEvent(uid, ref ev);

        if (dirty)
            Dirty(uid, component);
        return true;
    }

    /// <summary>
    /// Changes the amount of a specific material in the storage.
    /// Still respects the filters in place.
    /// </summary>
    /// <returns>If the amount can be changed</returns>
    public bool TryChangeMaterialAmount(Entity<MaterialStorageComponent?> entity, Dictionary<string, int> materials, bool localOnly = false)
    {
        return TryChangeMaterialAmount(entity, materials.Select(p => (new ProtoId<MaterialPrototype>(p.Key), p.Value)).ToDictionary(), localOnly);
    }

    /// <summary>
    /// Changes the amount of a specific material in the storage.
    /// Still respects the filters in place.
    /// </summary>
    /// <returns>If the amount can be changed</returns>
    public bool TryChangeMaterialAmount(
        Entity<MaterialStorageComponent?> entity,
        Dictionary<ProtoId<MaterialPrototype>, int> materials,
        bool localOnly = false)
    {
        if (!Resolve(entity, ref entity.Comp))
            return false;

        foreach (var (material, amount) in materials)
        {
            if (!CanChangeMaterialAmount(entity, material, amount, entity))
                return false;
        }

        var changeEv = new ConsumeStoredMaterialsEvent((entity, entity.Comp), materials, localOnly);
        RaiseLocalEvent(entity, ref changeEv);

        foreach (var (material, remaining) in changeEv.Materials)
        {
            var existing = entity.Comp.Storage.GetOrNew(material);

            var localUpperLimit = entity.Comp.StorageLimit == null ? int.MaxValue : entity.Comp.StorageLimit.Value - existing;
            var localLowerLimit = -existing;
            var localChange = Math.Clamp(remaining, localLowerLimit, localUpperLimit);

            existing += localChange;

            if (existing == 0)
                entity.Comp.Storage.Remove(material);
            else
                entity.Comp.Storage[material] = existing;

        }

        var ev = new MaterialAmountChangedEvent();
        RaiseLocalEvent(entity, ref ev);

        Dirty(entity, entity.Comp);
        return true;
    }

    // Arcane-Start
    /// <summary>
    /// Validates and stages a complete debit across two explicitly resolved physical stores.
    /// The caller validates the remote connection. No storage callback runs until the paid
    /// batch has been admitted. A refused batch leaves both stores untouched; an exception
    /// from the admission action restores the exact original dictionaries.
    /// </summary>
    internal bool TryDebitPhysicalStores(EntityUid localUid, EntityUid? remoteUid,
        IReadOnlyDictionary<ProtoId<MaterialPrototype>, int> costs, Action admit)
    {
        if (costs.Count == 0 || !TryComp<MaterialStorageComponent>(localUid, out var local) ||
            TerminatingOrDeleted(localUid) || EntityManager.IsQueuedForDeletion(localUid))
        {
            return false;
        }

        MaterialStorageComponent? remote = null;
        if (remoteUid is { } remoteEntity)
        {
            if (remoteEntity == localUid || !TryComp<MaterialStorageComponent>(remoteEntity, out remote) ||
                TerminatingOrDeleted(remoteEntity) || EntityManager.IsQueuedForDeletion(remoteEntity) ||
                ReferenceEquals(local.Storage, remote.Storage))
            {
                return false;
            }
        }

        // Stage copies, not live balances. This is intentionally local-only: no MaterialStorage
        // change event, silo contribution callback or clamping can run between the two debits.
        var localBefore = local.Storage;
        var localAfter = new Dictionary<ProtoId<MaterialPrototype>, int>(localBefore, localBefore.Comparer);
        var remoteBefore = remote?.Storage;
        var remoteAfter = remoteBefore == null
            ? null
            : new Dictionary<ProtoId<MaterialPrototype>, int>(remoteBefore, remoteBefore.Comparer);

        var changedLocal = false;
        var changedRemote = false;
        foreach (var (material, cost) in costs)
        {
            if (cost <= 0 || !IsMaterialWhitelisted((localUid, local), material))
                return false;

            var inLocal = localAfter.GetValueOrDefault(material);
            var inRemote = remoteAfter?.GetValueOrDefault(material) ?? 0;
            if (inLocal < 0 || inRemote < 0)
                return false;

            // Prefer silo as the native path does, but consume only its physical contribution.
            var siloDebit = Math.Min(inRemote, cost);
            var machineDebit = cost - siloDebit;
            if (inLocal < machineDebit)
                return false;

            if (siloDebit > 0)
            {
                SetBalance(remoteAfter!, material, inRemote - siloDebit);
                changedRemote = true;
            }

            if (machineDebit > 0)
            {
                SetBalance(localAfter, material, inLocal - machineDebit);
                changedLocal = true;
            }
        }

        var changes = new List<PhysicalStoreChange>(2);
        if (changedLocal)
            changes.Add(new(localUid, local, localBefore, localAfter));
        if (changedRemote)
            changes.Add(new(remoteUid!.Value, remote!, remoteBefore!, remoteAfter!));
        return CommitPhysicalStores(localUid, changes, admit);

        static void SetBalance(Dictionary<ProtoId<MaterialPrototype>, int> store,
            ProtoId<MaterialPrototype> material, int amount)
        {
            if (amount == 0)
                store.Remove(material);
            else
                store[material] = amount;
        }
    }

    /// <summary>
    /// Credits a complete positive refund to the physical connected silo and/or machine.
    /// The caller validates the remote connection. No free slot means no credit and no
    /// queue removal; zero-volume entries are allowed for already-printed batch accounting.
    /// </summary>
    internal bool TryCreditPhysicalStores(EntityUid localUid, EntityUid? remoteUid,
        IReadOnlyDictionary<ProtoId<MaterialPrototype>, int> amounts, Action remove)
    {
        if (!TryComp<MaterialStorageComponent>(localUid, out var local) ||
            TerminatingOrDeleted(localUid) || EntityManager.IsQueuedForDeletion(localUid))
        {
            return false;
        }

        MaterialStorageComponent? remote = null;
        if (remoteUid is { } remoteEntity)
        {
            if (remoteEntity == localUid || !TryComp<MaterialStorageComponent>(remoteEntity, out remote) ||
                TerminatingOrDeleted(remoteEntity) || EntityManager.IsQueuedForDeletion(remoteEntity) ||
                ReferenceEquals(local.Storage, remote.Storage))
            {
                return false;
            }
        }

        var localBefore = local.Storage;
        var remoteBefore = remote?.Storage;
        if (localBefore.Values.Any(value => value < 0) || remoteBefore?.Values.Any(value => value < 0) == true)
            return false;

        var localAfter = new Dictionary<ProtoId<MaterialPrototype>, int>(localBefore, localBefore.Comparer);
        var remoteAfter = remoteBefore == null
            ? null
            : new Dictionary<ProtoId<MaterialPrototype>, int>(remoteBefore, remoteBefore.Comparer);
        var localRoom = Room(local);
        var remoteRoom = remote == null ? 0L : Room(remote);
        var changedLocal = false;
        var changedRemote = false;

        foreach (var (material, amount) in amounts)
        {
            if (amount < 0 || !IsMaterialWhitelisted((localUid, local), material))
                return false;
            if (amount == 0)
                continue;

            var inLocal = localAfter.GetValueOrDefault(material);
            var inRemote = remoteAfter?.GetValueOrDefault(material) ?? 0;
            var siloRoom = remote != null && IsMaterialWhitelisted((remoteUid!.Value, remote), material)
                ? Math.Min(remoteRoom, (long) int.MaxValue - inRemote)
                : 0L;
            var siloCredit = (int) Math.Min(amount, siloRoom);
            var localCredit = amount - siloCredit;
            if (localCredit > Math.Min(localRoom, (long) int.MaxValue - inLocal))
                return false;

            if (siloCredit > 0)
            {
                remoteAfter![material] = inRemote + siloCredit;
                remoteRoom -= siloCredit;
                changedRemote = true;
            }

            if (localCredit > 0)
            {
                localAfter[material] = inLocal + localCredit;
                localRoom -= localCredit;
                changedLocal = true;
            }
        }

        var changes = new List<PhysicalStoreChange>(2);
        if (changedLocal)
            changes.Add(new(localUid, local, localBefore, localAfter));
        if (changedRemote)
            changes.Add(new(remoteUid!.Value, remote!, remoteBefore!, remoteAfter!));
        return CommitPhysicalStores(localUid, changes, remove);

        static long Room(MaterialStorageComponent store)
            => store.StorageLimit is { } limit
                ? Math.Max(0L, (long) limit - store.Storage.Values.Sum(value => (long) value))
                : long.MaxValue;
    }

    private sealed record PhysicalStoreChange(EntityUid Uid, MaterialStorageComponent Component,
        Dictionary<ProtoId<MaterialPrototype>, int> Before, Dictionary<ProtoId<MaterialPrototype>, int> After);

    private bool CommitPhysicalStores(EntityUid client, List<PhysicalStoreChange> changes, Action commit)
    {
        foreach (var change in changes)
            change.Component.Storage = change.After;

        try
        {
            // Only a pure native queue operation is supplied here; no storage or UI event
            // runs until the physical changes and the corresponding queue mutation agree.
            commit();
        }
        catch
        {
            foreach (var change in changes)
                change.Component.Storage = change.Before;
            throw;
        }

        foreach (var change in changes)
            Dirty(change.Uid, change.Component);

        if (changes.Count > 0)
        {
            var changed = new MaterialAmountChangedEvent();
            RaiseLocalEvent(client, ref changed);
        }

        foreach (var change in changes)
        {
            if (change.Uid == client || TerminatingOrDeleted(change.Uid))
                continue;
            var changed = new MaterialAmountChangedEvent();
            RaiseLocalEvent(change.Uid, ref changed);
        }

        return true;
    }
    // Arcane-End

    /// <summary>
    /// Tries to set the amount of material in the storage to a specific value.
    /// Still respects the filters in place.
    /// </summary>
    /// <param name="uid">The entity to change the material storage on.</param>
    /// <param name="materialId">The ID of the material to change.</param>
    /// <param name="volume">The stored material volume to set the storage to.</param>
    /// <param name="component">The storage component on <paramref name="uid"/>. Resolved automatically if not given.</param>
    /// <returns>True if it was successful (enough space etc).</returns>
    [PublicAPI]
    public bool TrySetMaterialAmount(
        EntityUid uid,
        string materialId,
        int volume,
        MaterialStorageComponent? component = null)
    {
        if (!Resolve(uid, ref component))
            return false;

        var curAmount = GetMaterialAmount(uid, materialId, component);
        var delta = volume - curAmount;
        return TryChangeMaterialAmount(uid, materialId, delta, component);
    }

    // Arcane-Start: Let item-carrying NPCs check ordinary insertion without consuming the item.
    /// <summary>
    /// Checks ordinary material eligibility without raising insertion events or changing storage.
    /// A successful check does not reserve capacity; callers must still use TryInsertMaterialEntity.
    /// </summary>
    [PublicAPI]
    public bool CanInsertMaterialEntity(
        EntityUid toInsert,
        EntityUid receiver,
        MaterialStorageComponent? storage = null,
        MaterialComponent? material = null,
        PhysicalCompositionComponent? composition = null)
    {
        if (!Resolve(receiver, ref storage, false) ||
            !Resolve(toInsert, ref composition, false) ||
            composition.MaterialComposition.Count == 0 ||
            !ResolveMaterialInput(toInsert, storage, ref material) ||
            _whitelistSystem.IsWhitelistFail(storage.Whitelist, toInsert) ||
            HasComp<UnremoveableComponent>(toInsert))
            return false;

        var multiplier = TryComp<StackComponent>(toInsert, out var stack) ? stack.Count : 1;
        var totalVolume = 0;
        foreach (var (mat, vol) in composition.MaterialComposition)
        {
            if (!CanChangeMaterialAmount(receiver, mat, vol * multiplier, storage))
                return false;

            totalVolume += vol * multiplier;
        }

        return CanTakeVolume(receiver, totalVolume, storage, localOnly: true);
    }

    private bool ResolveMaterialInput(EntityUid item, MaterialStorageComponent storage, ref MaterialComponent? material)
    {
        material ??= CompOrNull<MaterialComponent>(item);
        return material != null || storage.CompositionWhitelist is { } whitelist &&
            _whitelistSystem.IsWhitelistPass(whitelist, item);
    }
    // Arcane-End

    /// <summary>
    /// Tries to insert an entity into the material storage.
    /// </summary>
    public virtual bool TryInsertMaterialEntity(EntityUid user,
        EntityUid toInsert,
        EntityUid receiver,
        MaterialStorageComponent? storage = null,
        MaterialComponent? material = null,
        PhysicalCompositionComponent? composition = null)
    {
        if (!Resolve(receiver, ref storage))
            return false;

        // Arcane-Edit-Start
        if (!Resolve(toInsert, ref composition, false) || !ResolveMaterialInput(toInsert, storage, ref material))
            return false;
        // Arcane-Edit-End

        // <Trauma>
        var attemptEv = new MaterialStorageInsertAttemptEvent(toInsert, user);
        RaiseLocalEvent(receiver, ref attemptEv);
        if (attemptEv.Handled)
            return !attemptEv.Cancelled;
        // </Trauma>

        // Arcane-Edit-Start: Share the ordinary eligibility check while retaining the insertion event above.
        if (!CanInsertMaterialEntity(toInsert, receiver, storage, material, composition))
            return false;

        var multiplier = TryComp<StackComponent>(toInsert, out var stackComponent) ? stackComponent.Count : 1;
        // Arcane-Edit-End

        foreach (var (mat, vol) in composition.MaterialComposition)
        {
            TryChangeMaterialAmount(receiver, mat, vol * multiplier, storage);
        }

        // Arcane-Edit-Start: machine feedback starts only after authoritative acceptance.
        if (_net.IsServer)
        {
            var insertingComp = EnsureComp<InsertingMaterialStorageComponent>(receiver);
            insertingComp.EndTime = _timing.CurTime + storage.InsertionTime;
            if (!storage.IgnoreColor)
            {
                ProtoMan.TryIndex<MaterialPrototype>(composition.MaterialComposition.Keys.First(), out var lastMat);
                insertingComp.MaterialColor = lastMat?.Color;
            }
            _appearance.SetData(receiver, MaterialStorageVisuals.Inserting, true);
            Dirty(receiver, insertingComp);
        }
        // Arcane-Edit-End

        // Arcane-Edit-Start: this event describes raw materials, not composition-only inputs.
        if (material != null)
        {
            var ev = new MaterialEntityInsertedEvent(toInsert, material, multiplier);
            RaiseLocalEvent(receiver, ref ev);
        }
        // Arcane-Edit-End
        return true;
    }

    /// <summary>
    /// Broadcasts an event that will collect a list of which materials
    /// are allowed to be inserted into the materialStorage.
    /// </summary>
    /// <param name="uid"></param>
    /// <param name="component"></param>
    public void UpdateMaterialWhitelist(EntityUid uid, MaterialStorageComponent? component = null)
    {
        if (!Resolve(uid, ref component, false))
            return;
        var ev = new GetMaterialWhitelistEvent(uid);
        RaiseLocalEvent(uid, ref ev);
        component.MaterialWhiteList = ev.Whitelist;
        Dirty(uid, component);
    }

    private void OnInteractUsing(EntityUid uid, MaterialStorageComponent component, InteractUsingEvent args)
    {
        if (args.Handled || !component.InsertOnInteract)
            return;
        args.Handled = TryInsertMaterialEntity(args.User, args.Used, uid, component);
    }

    private void OnDatabaseModified(Entity<MaterialStorageComponent> ent, ref TechnologyDatabaseModifiedEvent args)
    {
        UpdateMaterialWhitelist(ent);
    }

    public int GetSheetVolume(MaterialPrototype material)
    {
        if (material.StackEntity == null)
            return DefaultSheetVolume;

        var proto = ProtoMan.Index<EntityPrototype>(material.StackEntity);

        if (!proto.TryComp<PhysicalCompositionComponent>(out var composition, EntityManager.ComponentFactory))
            return DefaultSheetVolume;

        return composition.MaterialComposition.FirstOrDefault(kvp => kvp.Key == material.ID).Value;
    }
}
