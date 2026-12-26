// SPDX-License-Identifier: AGPL-3.0-or-later
using Content.Arcane.Shared.Bitrunning.Components;
using Content.Shared.Item;
using Content.Shared.Stacks;
using Content.Shared.Storage;
using Content.Shared.Tag;
using Robust.Shared.Containers;
using Robust.Shared.Audio.Components;
using Robust.Shared.Spawners;

namespace Content.Arcane.Server.Fishing;

/// <summary>Authoring marker for the exact station bait-only belt pouch. No admission receipt.</summary>
[RegisterComponent]
public sealed partial class FishingStationBaitPouchComponent : Component;

public sealed partial class FishingStationBaitPouchSystem : EntitySystem
{
    private static readonly ProtoId<TagPrototype> BaitTag = "ArcaneFishingBaitPortion";
    [Dependency] private TagSystem _tags = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<FishingStationBaitPouchComponent, ContainerIsInsertingAttemptEvent>(OnInsert);
    }

    private void OnInsert(Entity<FishingStationBaitPouchComponent> pouch, ref ContainerIsInsertingAttemptEvent args)
    {
        if (args.Cancelled || args.Container.ID != StorageComponent.ContainerId)
            return;

        if (!IsLive(pouch.Owner) || !IsLive(args.EntityUid) ||
            MetaData(pouch.Owner).EntityPrototype?.ID != "ArcaneFishingBaitBeltBag" ||
            !TryComp<StorageComponent>(pouch.Owner, out var storage) ||
            !ReferenceEquals(storage.Container, args.Container) ||
            MetaData(args.EntityUid).EntityPrototype?.ID is not ("ArcaneFishingBaitBread" or "ArcaneFishingBaitDough") ||
            !HasComp<ItemComponent>(args.EntityUid) || HasComp<StackComponent>(args.EntityUid) ||
            HasComp<ContainerManagerComponent>(args.EntityUid) ||
            !HasOnlyTransientAudioChildren(args.EntityUid) || !_tags.HasTag(args.EntityUid, BaitTag) ||
            HasComp<BitrunningDomainRuntimeComponent>(pouch.Owner) ||
            HasComp<BitrunningDomainRuntimeComponent>(args.EntityUid) ||
            HasComp<LoneStarIssuedBaitRuntimeComponent>(args.EntityUid) ||
            Transform(pouch.Owner).MapUid is not { } map || !IsLive(map) ||
            Transform(args.EntityUid).MapUid != map || HasComp<BitrunningDomainRuntimeComponent>(map))
            args.Cancel();
    }

    // Native pickup handling spawns an engine Audio child on the held item.
    // Permit only a non-looping, timed, non-persistent audio leaf.
    private bool HasOnlyTransientAudioChildren(EntityUid input)
    {
        using var children = Transform(input).ChildEnumerator;
        while (children.MoveNext(out var child))
        {
            if (!IsLive(child) || MetaData(child).EntityPrototype?.ID != "Audio" ||
                !TryComp<AudioComponent>(child, out var audio) || audio.Params.Loop ||
                !HasComp<TimedDespawnComponent>(child) || Transform(child).ParentUid != input ||
                Transform(child).ChildCount != 0)
                return false;

            foreach (var component in AllComps(child))
            {
                if (component is not (MetaDataComponent or TransformComponent or AudioComponent or TimedDespawnComponent))
                    return false;
            }
        }

        return true;
    }

    private bool IsLive(EntityUid uid)
        => !TerminatingOrDeleted(uid) && !EntityManager.IsQueuedForDeletion(uid);
}
