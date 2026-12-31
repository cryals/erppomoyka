#nullable enable
using System.Linq;
using Content.Arcane.Server.Fishing;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Storage;
using Content.Shared.Storage.Components;
using Content.Shared.Storage.EntitySystems;
using Content.Shared.Verbs;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._Arcane.Fishing;

/// <summary>Source-level native test helper: existing crate, actual original issued UIDs, normal local verbs/hand/storage APIs.
/// No creation of a source entity, slot, permit, cast, event, or refund. Full authored F1 and new client gates separately use client transport.</summary>
internal static class MudwaterNativeBaitTestSupport
{
    internal static EntityUid[] OriginalCrate(IEntityManager em,EntityUid crate,EntityUid server,EntityUid map,EntityUid grid)
    {
        var issuer=em.GetComponent<MudwaterBaitIssuerComponent>(crate);var storage=em.GetComponent<EntityStorageComponent>(crate);
        Assert.That(issuer.Bound,Is.True);Assert.That(issuer.Server,Is.EqualTo(server));Assert.That(issuer.Map,Is.EqualTo(map));Assert.That(issuer.Grid,Is.EqualTo(grid));
        Assert.That(issuer.Originals,Has.Count.EqualTo(24));Assert.That(storage.Open,Is.False);Assert.That(storage.Contents.ContainedEntities,Is.EquivalentTo(issuer.Originals));
        var result=issuer.Originals.OrderBy(uid=>uid.Id).ToArray();
        Assert.That(result.Select(x=>em.GetComponent<MetaDataComponent>(x).EntityPrototype?.ID),Is.EquivalentTo(Enumerable.Repeat("ArcaneFishingBaitBread",12).Concat(Enumerable.Repeat("ArcaneFishingBaitDough",12))));
        foreach(var uid in result)
        {
            var issue=em.GetComponent<MudwaterIssuedBaitRuntimeComponent>(uid);var tx=em.GetComponent<TransformComponent>(uid);
            Assert.That(issue.Server,Is.EqualTo(server));Assert.That(issue.Map,Is.EqualTo(map));Assert.That(issue.Grid,Is.EqualTo(grid));Assert.That(issue.Issuer,Is.SameAs(issuer));Assert.That(issue.Generation,Is.EqualTo(issuer.Generation));
            Assert.That(tx.ParentUid,Is.EqualTo(crate));Assert.That(tx.MapUid,Is.EqualTo(map));Assert.That(tx.GridUid,Is.EqualTo(grid));Assert.That(em.GetComponent<InsideEntityStorageComponent>(uid).Storage,Is.EqualTo(crate));
        }
        return result;
    }
    internal static EntityUid[] OpenCabin(IEntityManager em,EntityUid actor,EntityUid grid)
    {
        var query=em.AllEntityQueryEnumerator<MudwaterBaitIssuerComponent,TransformComponent>();EntityUid crate=default;
        while(query.MoveNext(out var uid,out _,out var xform))if(xform.GridUid==grid){Assert.That(crate.IsValid(),Is.False);crate=uid;}
        Assert.That(crate.IsValid(),Is.True);var issuer=em.GetComponent<MudwaterBaitIssuerComponent>(crate);
        var result=OriginalCrate(em,crate,issuer.Server,issuer.Map,grid);var interactions=em.System<SharedInteractionSystem>();var verbs=em.System<SharedVerbSystem>();
        Assert.That(interactions.InRangeUnobstructed(actor,crate),Is.True);
        var open=verbs.GetLocalVerbs(crate,actor,typeof(InteractionVerb)).Single(v=>v.Text==Loc.GetString("verb-common-open")&&!v.Disabled);verbs.ExecuteVerb(open,actor,crate);
        Assert.That(em.GetComponent<EntityStorageComponent>(crate).Open,Is.True);Assert.That(em.GetComponent<EntityStorageComponent>(crate).Contents.ContainedEntities,Is.Empty);
        foreach(var uid in result){Assert.That(em.Deleted(uid),Is.False);Assert.That(em.GetComponent<TransformComponent>(uid).MapUid,Is.EqualTo(issuer.Map));Assert.That(em.GetComponent<TransformComponent>(uid).GridUid,Is.EqualTo(grid));Assert.That(em.System<SharedContainerSystem>().TryGetContainingContainer(uid,out _),Is.False);}
        return result;
    }
    internal static void Load(IEntityManager em,EntityUid actor,EntityUid rod,EntityUid portion)
    {
        var hands=em.System<SharedHandsSystem>();var bait=em.System<MudwaterLoanerBaitSystem>();var verbs=em.System<SharedVerbSystem>();
        Assert.That(hands.IsHolding(actor,rod),Is.True);Assert.That(bait.TryReadSlotState(rod,out var before),Is.True);Assert.That(before.Bait,Is.Null);
        if(!hands.IsHolding(actor,portion))
        {
            if(em.System<SharedContainerSystem>().TryGetContainingContainer(portion,out var stored))
            {Assert.That(em.System<InventorySystem>().TryGetSlotEntity(actor,"back",out var back)&&stored.Owner==back,Is.True,"Only an actual worn backpack source may provide a bank portion.");Assert.That(stored.Contains(portion),Is.True);}
            else Assert.That(em.System<SharedInteractionSystem>().InRangeUnobstructed(actor,portion),Is.True);
            Assert.That(hands.TryPickupAnyHand(actor,portion,animate:false),Is.True);
        }
        var net=em.GetNetEntity(portion);var offer=verbs.GetLocalVerbs(rod,actor,typeof(InteractionVerb)).Single(v=>v.Text==Loc.GetString("fishing-loaner-bait-load")&&v.IconEntity==net&&!v.Disabled);
        verbs.ExecuteVerb(offer,actor,rod);Assert.That(bait.TryCaptureUsable(rod,out var after),Is.True);
        Assert.That(after.Bait,Is.EqualTo(portion));Assert.That(after.BaitSlot,Is.SameAs(before.BaitSlot));Assert.That(after.OptIn,Is.SameAs(before.OptIn));Assert.That(after.RodIdentity,Is.SameAs(before.RodIdentity));Assert.That(after.BaitGeneration,Is.EqualTo(before.BaitGeneration+1));
        Assert.That(hands.IsHolding(actor,portion),Is.False);Assert.That(em.GetComponent<TransformComponent>(portion).ParentUid,Is.EqualTo(rod));
        Assert.That(hands.IsHolding(actor,rod,out var hand),Is.True);if(hands.GetActiveHand(actor)!=hand)Assert.That(hands.TrySetActiveHand(actor,hand!),Is.True);
    }
    internal static EntityUid[] Pack(IEntityManager em,EntityUid actor,EntityUid[] stock,int count)
    {
        Assert.That(stock.Length,Is.EqualTo(24));Assert.That(count,Is.InRange(1,24));var hands=em.System<SharedHandsSystem>();
        Assert.That(em.System<InventorySystem>().TryGetSlotEntity(actor,"back",out var back),Is.True);var bag=back!.Value;
        var source=em.System<SharedContainerSystem>().GetContainer(bag,StorageComponent.ContainerId);var result=stock.Take(count).ToArray();
        foreach(var portion in result)
        {
            Assert.That(em.System<SharedInteractionSystem>().InRangeUnobstructed(actor,portion),Is.True);Assert.That(hands.TryPickupAnyHand(actor,portion,animate:false),Is.True);
            Assert.That(em.System<SharedStorageSystem>().Insert(bag,portion,out _,user:actor,playSound:false),Is.True);Assert.That(source.Contains(portion),Is.True);Assert.That(hands.IsHolding(actor,portion),Is.False);
        }
        return result;
    }
    internal static void Debited(IEntityManager em,in MudwaterBaitSlotState before)
    {
        Assert.That(before.Bait,Is.Not.Null);Assert.That(em.Deleted(before.Bait!.Value),Is.True,"Real Nibble must delete exactly the reserved original portion.");
        var bait=em.System<MudwaterLoanerBaitSystem>();Assert.That(bait.TryReadSlotState(before.Rig,out var after),Is.True);
        Assert.That(after,Is.EqualTo(before with { Bait=null,BaitIdentity=null,BaitRevision=0,BaitGeneration=before.BaitGeneration+1 }));
    }
}
