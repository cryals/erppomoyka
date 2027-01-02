// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Linq;
using Content.Shared.VendingMachines;
using Robust.Shared.Enums;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Trauma.Shared.VendingMachines;

public abstract partial class SharedShopVendorSystem
{
    private const float ManagedRefreshInterval = 0.5f;
    [Dependency] private ISharedPlayerManager _managedPlayers = default!;
    private sealed class ManagedViewer(ulong binding, ICommonSession session, ShopVendorComponent vendor)
    {
        internal readonly ulong Binding = binding;
        internal readonly ICommonSession Session = session;
        internal readonly ShopVendorComponent Vendor = vendor;
        internal Dictionary<int, ManagedQuote> Quotes = [];
        internal ulong Revision;
        internal ProtoId<ShopInventoryPrototype> Pack;
        internal TimeSpan NextRequest;
    }
    private sealed record ManagedQuote(ulong Id, ShopVendorManagedPurchaseOffer Offer);
    private readonly Dictionary<(EntityUid Vendor, EntityUid Actor), ManagedViewer> _managedViewers = [];
    private readonly Dictionary<(EntityUid Vendor, EntityUid Actor), ShopVendorManagedPurchaseOffer> _catalogueQueries = [];
    private ulong _nextManagedBinding, _nextManagedQuote;
    private float _managedRefreshElapsed;

    private void InitializeManagedCatalogue()
    {
        SubscribeLocalEvent<ShopVendorComponent, EntityTerminatingEvent>(OnManagedVendorTerminating);
        SubscribeLocalEvent<ShopVendorComponent, ComponentShutdown>(OnManagedVendorShutdown);
        SubscribeLocalEvent<PlayerDetachedEvent>(OnManagedPlayerDetached);
    }

    private bool LiveManagedActor(EntityUid actor, ICommonSession session)
        => !TerminatingOrDeleted(actor) && !EntityManager.IsQueuedForDeletion(actor) &&
           session.Status == SessionStatus.InGame && session.AttachedEntity == actor &&
           TryComp<ActorComponent>(actor, out var attached) && ReferenceEquals(attached.PlayerSession, session) &&
           _managedPlayers.TryGetSessionById(session.UserId, out var current) && ReferenceEquals(current, session);

    private bool TryManagedViewer(EntityUid vendor, EntityUid actor, out ManagedViewer viewer)
    {
        viewer = default!;
        if (!_net.IsServer || !_managedViewers.TryGetValue((vendor,actor), out var active) ||
            TerminatingOrDeleted(vendor) || EntityManager.IsQueuedForDeletion(vendor) ||
            !TryComp<ShopVendorComponent>(vendor, out var component) || !ReferenceEquals(component, active.Vendor) ||
            !LiveManagedActor(actor, active.Session) || !_managedUi.IsUiOpen(vendor, VendingMachineUiKey.Key, actor))
            return false;
        viewer=active;
        return true;
    }

    private void OnManagedCatalogueOpened(Entity<ShopVendorComponent> vendor, ref BoundUIOpenedEvent args)
    {
        if (!_net.IsServer) return;
        var key=(vendor.Owner,args.Actor);
        _managedViewers.Remove(key); // Native reopening retires any old row identities.
        if (_nextManagedBinding==ulong.MaxValue || !ProtoMan.TryIndex(vendor.Comp.Pack,out var pack) ||
            !pack.Listings.Any(x=>x.ManagedPurchase) || !TryComp<ActorComponent>(args.Actor,out var actor) ||
            !LiveManagedActor(args.Actor,actor.PlayerSession)) return;
        _managedViewers.Add(key,new(++_nextManagedBinding,actor.PlayerSession,vendor.Comp));
        // Refresh sends the first snapshot after actual native membership is visible.
    }

    private void OnManagedCatalogueClosed(Entity<ShopVendorComponent> vendor, ref BoundUIClosedEvent args)
    {
        if (_net.IsServer && !_managedUi.IsUiOpen(vendor.Owner,VendingMachineUiKey.Key,args.Actor))
            _managedViewers.Remove((vendor.Owner,args.Actor));
    }
    private void OnManagedVendorTerminating(Entity<ShopVendorComponent> vendor,ref EntityTerminatingEvent args)
        => RetireManagedVendor(vendor.Owner,false);
    private void OnManagedVendorShutdown(Entity<ShopVendorComponent> vendor,ref ComponentShutdown args)
        => RetireManagedVendor(vendor.Owner,!TerminatingOrDeleted(vendor.Owner));
    private void RetireManagedVendor(EntityUid vendor,bool closeUi)
    {
        foreach(var key in _managedViewers.Keys.Where(x=>x.Vendor==vendor).ToArray())
        {
            _managedViewers.Remove(key);
            if(closeUi)_managedUi.CloseUi(vendor,VendingMachineUiKey.Key,key.Actor);
        }
    }
    private void OnManagedPlayerDetached(PlayerDetachedEvent args)
    {
        foreach(var (key,viewer) in _managedViewers.ToArray())
        {
            if(key.Actor!=args.Entity || !ReferenceEquals(viewer.Session,args.Player) ||
                !_managedViewers.TryGetValue(key,out var current) || !ReferenceEquals(current,viewer)) continue;
            _managedViewers.Remove(key);
            _managedUi.CloseUi(key.Vendor,VendingMachineUiKey.Key,key.Actor);
        }
    }

    private void OnManagedCatalogueRequest(Entity<ShopVendorComponent> vendor,ref ShopVendorManagedCatalogueRequest args)
    {
        if (!TryManagedViewer(vendor.Owner,args.Actor,out var viewer) || Timing.CurTime<viewer.NextRequest) return;
        viewer.NextRequest=Timing.CurTime+TimeSpan.FromSeconds(ManagedRefreshInterval);
        RefreshManagedCatalogue(vendor.Owner,args.Actor,true);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (!_net.IsServer) return;
        _managedRefreshElapsed+=frameTime;
        if(_managedRefreshElapsed<ManagedRefreshInterval)return;
        _managedRefreshElapsed=0;
        foreach(var key in _managedViewers.Keys.ToArray())RefreshManagedCatalogue(key.Vendor,key.Actor,false);
    }

    // Only the synchronous query currently raised by this native viewer can
    // establish a provider proof; no purchase/currency event occurs here.
    public bool IsManagedCatalogueCurrent(ShopVendorManagedPurchaseOffer offer)
    {
        bool Structural()=>_net.IsServer && !_managedPurchases.ContainsKey(offer.Vendor) &&
            _catalogueQueries.TryGetValue((offer.Vendor,offer.User),out var current) && ReferenceEquals(current,offer) &&
            TryManagedViewer(offer.Vendor,offer.User,out var view) && offer.CatalogueBinding!=0 && view.Binding==offer.CatalogueBinding &&
            ReferenceEquals(view.Session,offer.Session) && ManagedOfferStructural(offer);
        return Structural() && _access.IsAllowed(offer.User,offer.Vendor) && Structural();
    }

    private bool ReadManagedProof(ShopVendorManagedPurchaseOffer offer)
    {
        var key=(offer.Vendor,offer.User);
        if (!_catalogueQueries.TryAdd(key,offer))return false;
        try
        {
            if(!IsManagedCatalogueCurrent(offer))return false;
            var query=new ShopVendorManagedCatalogueEvent(offer);
            RaiseLocalEvent(offer.Vendor,ref query);
            if(!ReferenceEquals(query.Offer,offer) || query.Evidence==null || !IsManagedCatalogueCurrent(offer))return false;
            if(offer.CatalogueEvidence!=null && !ReferenceEquals(offer.CatalogueEvidence,query.Evidence))return false;
            offer.CatalogueEvidence=query.Evidence;
            return true;
        }
        finally { _catalogueQueries.Remove(key); }
    }

    private void RefreshManagedCatalogue(EntityUid vendor,EntityUid actor,bool force)
    {
        if (!TryManagedViewer(vendor,actor,out var view))
        {
            _managedViewers.Remove((vendor,actor));return;
        }
        if (_catalogueQueries.ContainsKey((vendor,actor)) || _managedPurchases.ContainsKey(vendor))return;
        var packId=view.Vendor.Pack;
        Dictionary<int,ManagedQuote> next=[];
        if(ProtoMan.TryIndex(packId,out var pack))
        {
            for(var i=0;i<pack.Listings.Count;i++)
            {
                var listing=pack.Listings[i];
                if(!listing.ManagedPurchase || listing.Cost==0)continue;
                if(view.Quotes.TryGetValue(i,out var old) && ReferenceEquals(old.Offer.Inventory,pack) &&
                    old.Offer.Listing==listing && ReadManagedProof(old.Offer))
                {next.Add(i,old);continue;}
                if(_nextManagedQuote==ulong.MaxValue)continue;
                if(!TryManagedViewer(vendor,actor,out var current) || !ReferenceEquals(current,view))return;
                var offer=new ShopVendorManagedPurchaseOffer(vendor,view.Vendor,actor,view.Session,pack,i,listing,
                    Transform(vendor).Coordinates,Transform(actor).Coordinates) { CatalogueBinding=view.Binding };
                if(ReadManagedProof(offer))next.Add(i,new(++_nextManagedQuote,offer));
            }
        }
        if(!TryManagedViewer(vendor,actor,out var alive) || !ReferenceEquals(alive,view) || view.Vendor.Pack!=packId)return;
        var changed=view.Pack!=packId || next.Count!=view.Quotes.Count || next.Any(x=>!view.Quotes.TryGetValue(x.Key,out var old) || !ReferenceEquals(old,x.Value));
        if(!force && !changed && view.Revision!=0)return;
        if(view.Revision==ulong.MaxValue)
        {
            _managedViewers.Remove((vendor,actor));_managedUi.CloseUi(vendor,VendingMachineUiKey.Key,actor);return;
        }
        view.Pack=packId;view.Quotes=next;
        var rows=next.OrderBy(x=>x.Key).Select(x=>new ShopVendorManagedRow(x.Key,x.Value.Offer.Listing.Id,x.Value.Offer.Listing.Cost,x.Value.Id)).ToArray();
        _managedUi.ServerSendUiMessage(vendor,VendingMachineUiKey.Key,new ShopVendorManagedCatalogueMessage(view.Binding,++view.Revision,packId,rows),actor);
    }

    private void OnManagedSelection(Entity<ShopVendorComponent> vendor,ref ShopVendorManagedSelectionMessage args)
    {
        var actor=args.Actor;
        if(!TryManagedViewer(vendor.Owner,actor,out var view))return;
        if(_managedPurchases.ContainsKey(vendor.Owner) || _catalogueQueries.ContainsKey((vendor.Owner,actor)))return;
        if(args.Binding!=view.Binding || !view.Quotes.TryGetValue(args.Index,out var quote) || quote.Id!=args.Quote ||
            !ReadManagedProof(quote.Offer) || !TryManagedViewer(vendor.Owner,actor,out var current) || !ReferenceEquals(current,view) ||
            !view.Quotes.TryGetValue(args.Index,out var live) || !ReferenceEquals(live,quote))
        {
            if(TryManagedViewer(vendor.Owner,actor,out var still) && ReferenceEquals(still,view))
            {
                Deny(vendor,actor);RefreshManagedCatalogue(vendor.Owner,actor,true);
            }
            return;
        }
        // A disclosed quote is one-use, even on conclusively unpaid refusal.
        // Retire it before the provider's synchronous actual native purchase.
        view.Quotes.Remove(args.Index);
        OnManagedPurchase(vendor,quote.Offer);
        if(TryManagedViewer(vendor.Owner,actor,out var after) && ReferenceEquals(after,view))
            RefreshManagedCatalogue(vendor.Owner,actor,true);
    }
}
