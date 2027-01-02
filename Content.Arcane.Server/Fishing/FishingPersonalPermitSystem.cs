// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using Content.Arcane.Shared.Bitrunning.Components;
using Content.Arcane.Shared.Bitrunning.Systems;
using Content.Server.GameTicking;
using Content.Server.Station.Systems;
using Content.Shared.Access.Components;
using Content.Shared.ActionBlocker;
using Content.Shared.GameTicking;
using Content.Shared.Hands;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Inventory;
using Content.Shared.Item;
using Content.Shared.Mind;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.PDA;
using Content.Shared.Pulling.Events;
using Content.Shared.Stacks;
using Content.Shared.Station.Components;
using Content.Trauma.Shared.VendingMachines;
using Robust.Shared.Containers;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;

namespace Content.Arcane.Server.Fishing;

// Equipment admission is not a fish-export license. Separate physical passes,
// no term, export quota, live price, station-rig cast or inventory transfer here.
internal enum FishingPersonalPermitKind : byte { Rod, Bait }

[RegisterComponent, UnsavedComponent, Access(typeof(FishingPersonalPermitSystem))]
public sealed partial class PendingFishingPersonalPermitComponent : Component
{
    internal bool Paid;
}

[RegisterComponent, UnsavedComponent, Access(typeof(FishingPersonalPermitSystem))]
public sealed partial class FishingPersonalPermitEvidenceComponent : Component
{
    internal FishingPersonalPermitReceipt? Receipt;
}

// This is an exact paid receipt and the current original connected session, never a fixture seed.
internal sealed record FishingPersonalAdmissionPermit(FishingPersonalPermitReceipt Receipt, ICommonSession Session);

internal sealed record FishingPersonalPermitReceipt(Guid Serial, FishingPersonalPermitKind Kind,
    EntityUid Permit, EntityUid Purchaser, NetUserId Owner, EntityUid Mind, MindComponent MindIdentity,
    EntityUid Card, IdCardComponent CardIdentity, BitrunningPointsComponent Account, uint PaidCost,
    EntityUid Vendor, EntityUid Station, StationDataComponent StationIdentity, EntityUid Map, MapComponent MapIdentity,
    EntityUid Grid, MapGridComponent GridIdentity,bool PublicRod=false);

/// <summary>
/// Real managed purchase provider for two exact physical passes if separately authored as
/// managed vendor listings. There is intentionally no live listing, price, player button,
/// admission/cast caller or forced-custody behavior introduced by this source.
/// Payment is the actual original worn ID account. The same guarded floor UID is prepared
/// before payment; no fallible physical placement, force, clone or inferred refund follows it.
/// </summary>
public sealed partial class FishingPersonalPermitSystem : EntitySystem
{
    internal const string RodPass="ArcaneFishingPersonalRodPass", BaitPass="ArcaneFishingPersonalBaitPass";
    [Dependency] private ServerGameTicker _ticker=default!;
    [Dependency] private ServerStationSystem _stations=default!;
    [Dependency] private SharedMapSystem _map=default!;
    [Dependency] private SharedTransformSystem _transform=default!;
    [Dependency] private SharedContainerSystem _containers=default!;
    [Dependency] private SharedMindSystem _minds=default!;
    [Dependency] private InventorySystem _inventory=default!;
    [Dependency] private MobStateSystem _mobs=default!;
    [Dependency] private BitrunningPointsSystem _points=default!;
    [Dependency] private SharedInteractionSystem _interaction=default!;
    [Dependency] private ActionBlockerSystem _actions=default!;
    [Dependency] private IPrototypeManager _protos=default!;
    [Dependency] private ISharedPlayerManager _players=default!;

    private readonly Dictionary<(NetUserId Owner,FishingPersonalPermitKind Kind), FishingPersonalPermitReceipt> _issued=[];
    private readonly HashSet<(NetUserId Owner,FishingPersonalPermitKind Kind)> _busy=[];
    private readonly HashSet<(NetUserId Owner,FishingPersonalPermitKind Kind)> _uncertain=[];
    private readonly HashSet<Guid> _destroyedPublicReceipts=[];
    private PrivateStationFloatProjectionSystem PublicProjection=>EntityManager.System<PrivateStationFloatProjectionSystem>();
    // The concrete Trauma vendor server system derives from this unique shared system;
    // resolve lazily to avoid introducing a dependency from it back into Arcane.Server.
    private SharedShopVendorSystem Vendor => EntityManager.System<SharedShopVendorSystem>();

    public override void Initialize()
    {
        SubscribeLocalEvent<BitrunningPointsVendorComponent,ShopVendorManagedPurchaseEvent>(OnManagedPurchase);
        SubscribeLocalEvent<BitrunningPointsVendorComponent,ShopVendorManagedCatalogueEvent>(OnManagedCatalogue);
        SubscribeLocalEvent<PendingFishingPersonalPermitComponent,BeforeGettingEquippedHandEvent>(OnPendingPickup);
        SubscribeLocalEvent<PendingFishingPersonalPermitComponent,ContainerGettingInsertedAttemptEvent>(OnPendingInsert);
        SubscribeLocalEvent<PendingFishingPersonalPermitComponent,BeingPulledAttemptEvent>(OnPendingPull);
        SubscribeLocalEvent<PendingFishingPersonalPermitComponent,GettingInteractedWithAttemptEvent>(OnPendingInteract);
        SubscribeLocalEvent<PendingFishingPersonalPermitComponent,GettingUsedAttemptEvent>(OnPendingUsed);
        SubscribeLocalEvent<GameRunLevelChangedEvent>(OnRoundLevel);
        SubscribeLocalEvent<FishingPersonalPermitEvidenceComponent,EntityTerminatingEvent>(OnExactPublicPermitTerminating);
    }

    private void OnRoundLevel(GameRunLevelChangedEvent args)
    {
        if(args.New is not (GameRunLevel.PreRoundLobby or GameRunLevel.InRound))return;
        // Round-local evidence only. Native round teardown, not a compensating sale or recovery.
        _issued.Clear();_uncertain.Clear();_destroyedPublicReceipts.Clear();
    }

    private static void OnPendingPickup(Entity<PendingFishingPersonalPermitComponent> ent,ref BeforeGettingEquippedHandEvent args)
    {if(!ent.Comp.Paid)args.Cancelled=true;}
    private static void OnPendingInsert(Entity<PendingFishingPersonalPermitComponent> ent,ref ContainerGettingInsertedAttemptEvent args)
    {if(!ent.Comp.Paid)args.Cancel();}
    private static void OnPendingPull(EntityUid uid,PendingFishingPersonalPermitComponent pending,BeingPulledAttemptEvent args)
    {if(!pending.Paid)args.Cancel();}
    private static void OnPendingInteract(Entity<PendingFishingPersonalPermitComponent> ent,ref GettingInteractedWithAttemptEvent args)
    {if(!ent.Comp.Paid)args.Cancelled=true;}
    private static void OnPendingUsed(EntityUid uid,PendingFishingPersonalPermitComponent pending,GettingUsedAttemptEvent args)
    {if(!pending.Paid)args.Cancel();}

    private bool Live(EntityUid uid)=>!TerminatingOrDeleted(uid) && !EntityManager.IsQueuedForDeletion(uid);
    private bool StationItem(EntityUid uid)=>Live(uid) && !HasComp<BitrunningDomainRuntimeComponent>(uid) && !HasComp<AvatarConnectionComponent>(uid);
    private static bool TryKind(string prototype,out FishingPersonalPermitKind kind)
    {
        kind=prototype==BaitPass?FishingPersonalPermitKind.Bait:FishingPersonalPermitKind.Rod;
        return prototype is RodPass or BaitPass;
    }

    private sealed record OwnerScope(EntityUid Body,ActorComponent Actor,ICommonSession Session,
        EntityUid Mind,MindComponent MindIdentity,EntityUid WornCarrier,BaseContainer WornSlot,
        PdaComponent? PdaIdentity,BaseContainer? PdaIdSlot,EntityUid Card,IdCardComponent CardIdentity,BitrunningPointsComponent Account);

    private sealed record SaleScope(ShopVendorManagedPurchaseOffer Offer,FishingPersonalPermitKind Kind,int Round,
        OwnerScope Owner,EntityUid Station,StationDataComponent StationIdentity,EntityUid Map,MapComponent MapIdentity,
        EntityUid Grid,MapGridComponent GridIdentity,EntityCoordinates Floor, uint Before,uint Cost,PublicRodVenue? PublicVenue);

    // No action/transfer: this is direct current original body/ID identity, not a cached grant.
    private bool TryOwner(EntityUid body,out OwnerScope owner) => TryOwner(body,body,out owner);

    // Accept an avatar only as the actual current attachment of the original buyer after
    // native pod admission. All original-body wallet/physical invariants below still apply.
    // Admission callers independently bind the exact run, pod, body, avatar and session.
    private bool TryOwner(EntityUid body,EntityUid actorUid,out OwnerScope owner)
    {
        owner=default!;
        if(_ticker.RunLevel!=GameRunLevel.InRound || !StationItem(body) || !_mobs.IsAlive(body) ||
            !Live(actorUid) || !_mobs.IsAlive(actorUid) ||
            !TryComp<ActorComponent>(actorUid,out var actor) || actor.PlayerSession.Status!=SessionStatus.InGame ||
            actor.PlayerSession.UserId.UserId==Guid.Empty || actor.PlayerSession.AttachedEntity!=actorUid ||
            !_minds.TryGetMind(actorUid,out var mindId,out var mind) || mind.OwnedEntity!=actorUid || mind.CurrentEntity!=actorUid || mind.IsVisitingEntity ||
            (actorUid!=body && (!TryComp<AvatarConnectionComponent>(actorUid,out var connection) || connection.OriginalBody!=body ||
                connection.RunnerMind!=mindId || connection.Netpod==null || connection.Server==null || connection.Disconnecting)) ||
            mind.UserId!=actor.PlayerSession.UserId || !_minds.TryGetMind(actor.PlayerSession.UserId,out var registered,out var identity) ||
            registered!=mindId || !ReferenceEquals(identity,mind) ||
            !_inventory.TryGetSlotEntity(body,"id",out var worn) || worn is not { } carrier || !StationItem(carrier) ||
            !_containers.TryGetContainer(body,"id",out var slot) || slot is not ContainerSlot || slot.ContainedEntities.Count!=1 || !slot.Contains(carrier) ||
            !_containers.TryGetContainingContainer(carrier,out var actual) || !ReferenceEquals(actual,slot) || Transform(carrier).ParentUid!=body)
            return false;
        // Ordinary station wear is either a direct ID or the actual ID inside a worn PDA.
        // A held alternate ID/PDA cannot silently redirect payment from the worn account.
        EntityUid card;PdaComponent? pda=null;BaseContainer? pdaSlot=null;
        if(HasComp<IdCardComponent>(carrier))card=carrier;
        else if(TryComp<PdaComponent>(carrier,out pda) && pda.ContainedId is { } stored && StationItem(stored) &&
            _containers.TryGetContainer(carrier,PdaComponent.PdaIdSlotId,out var inner) && inner is ContainerSlot &&
            inner.ContainedEntities.Count==1 && inner.Contains(stored) && Transform(stored).ParentUid==carrier &&
            _containers.TryGetContainingContainer(stored,out var found) && ReferenceEquals(found,inner))
        {card=stored;pdaSlot=inner;}
        else return false;
        if(!TryComp<IdCardComponent>(card,out var id) || !TryComp<BitrunningPointsComponent>(card,out var points) ||
            _points.GetPointComp(body) is not { } native || native.Owner!=card || !ReferenceEquals(native.Comp,points))return false;
        owner=new(body,actor,actor.PlayerSession,mindId,mind,carrier,slot,pda,pdaSlot,card,id,points);
        return true;
    }

    private bool SameOwner(OwnerScope a,OwnerScope b)=>a.Body==b.Body && a.Mind==b.Mind && a.Card==b.Card &&
        ReferenceEquals(a.Actor,b.Actor) && ReferenceEquals(a.Session,b.Session) && ReferenceEquals(a.MindIdentity,b.MindIdentity) &&
        a.WornCarrier==b.WornCarrier && ReferenceEquals(a.WornSlot,b.WornSlot) && ReferenceEquals(a.PdaIdentity,b.PdaIdentity) &&
        ReferenceEquals(a.PdaIdSlot,b.PdaIdSlot) && ReferenceEquals(a.CardIdentity,b.CardIdentity) && ReferenceEquals(a.Account,b.Account);

    private bool TryReadSale(ShopVendorManagedPurchaseOffer offer,FishingPersonalPermitKind kind,out SaleScope sale)
    {
        sale=default!;
        if(_ticker.RoundId<=0 || !offer.Listing.ManagedPurchase || offer.Listing.Cost==0 || !TryKind(offer.Listing.Id.Id,out var requested) || requested!=kind ||
            !StationItem(offer.Vendor) || !HasComp<BitrunningPointsVendorComponent>(offer.Vendor) ||
            !Transform(offer.Vendor).Anchored || !TryOwner(offer.User,out var owner) || !ReferenceEquals(owner.Session,offer.Session) ||
            owner.Account.Points<offer.Listing.Cost || _containers.TryGetContainingContainer(offer.Vendor,out _) || _containers.TryGetContainingContainer(offer.User,out _)) return false;
        var user=Transform(offer.User);var vendor=Transform(offer.Vendor);
        if(user.GridUid is not { } grid || !StationItem(grid) || !TryComp<MapGridComponent>(grid,out var gridIdentity) ||
            user.MapUid is not { } map || !StationItem(map) || !TryComp<MapComponent>(map,out var mapIdentity) ||
            user.ParentUid!=grid || vendor.ParentUid!=grid || vendor.GridUid!=grid || vendor.MapUid!=map || Transform(grid).MapUid!=map ||
            Transform(owner.Card).GridUid!=grid || Transform(owner.Card).MapUid!=map ||
            user.Coordinates!=offer.UserAt || vendor.Coordinates!=offer.VendorAt ||
            !_map.TryGetTileRef(grid,gridIdentity,user.Coordinates,out var floor) || floor.Tile.IsEmpty ||
            _stations.GetOwningStation(grid) is not { } station || !StationItem(station) || !TryComp<StationDataComponent>(station,out var stationIdentity) ||
            _stations.GetLargestGrid(station)!=grid || _stations.GetOwningStation(offer.User)!=station || _stations.GetOwningStation(offer.Vendor)!=station)
            return false;
        PublicRodVenue? publicVenue=null;
        if(offer.Pack==PrivateStationFloatProjectionSystem.PublicVendorPack)
        {
            if(kind!=FishingPersonalPermitKind.Rod||offer.Listing.Cost!=PrivateStationFloatProjectionSystem.PublicRodPrice||
               !PublicProjection.TryFindPublicRodSaleVenue(offer.Vendor,offer.User,station,map,grid,out publicVenue))return false;
        }
        // Previously reviewed private pair-local managed packs remain strictly fixture-only.
        else if(MetaData(station).EntityPrototype?.ID!="TestStation")return false;
        sale=new(offer,kind,_ticker.RoundId,owner,station,stationIdentity,map,mapIdentity,grid,gridIdentity,user.Coordinates,owner.Account.Points,offer.Listing.Cost,publicVenue);
        return true;
    }

    private bool SameSale(SaleScope a,SaleScope b)=>ReferenceEquals(a.Offer,b.Offer) && a.Kind==b.Kind && a.Round==b.Round && SameOwner(a.Owner,b.Owner) &&
        a.Station==b.Station && a.Map==b.Map && a.Grid==b.Grid && ReferenceEquals(a.StationIdentity,b.StationIdentity) &&
        ReferenceEquals(a.MapIdentity,b.MapIdentity) && ReferenceEquals(a.GridIdentity,b.GridIdentity) && a.Floor==b.Floor && a.Before==b.Before && a.Cost==b.Cost && a.PublicVenue==b.PublicVenue;

    private bool ValidateSale(ShopVendorManagedPurchaseOffer offer,FishingPersonalPermitKind kind,out SaleScope sale,bool catalogue=false)
    {
        sale=default!;
        bool Current()=>catalogue?Vendor.IsManagedCatalogueCurrent(offer):Vendor.IsManagedPurchaseCurrent(offer);
        if(!TryReadSale(offer,kind,out var before) || !Current() ||
            !_actions.CanComplexInteract(offer.User) || !_actions.CanInteract(offer.User,offer.Vendor) ||
            !_interaction.IsAccessible(offer.User,offer.Vendor) || !_interaction.InRangeUnobstructed(offer.User,offer.Vendor) ||
            !Current() || !TryReadSale(offer,kind,out sale) || !SameSale(before,sale)) return false;
        return true;
    }

    private bool FloorExists(SaleScope sale)=>StationItem(sale.Map) && StationItem(sale.Grid) &&
        TryComp<MapComponent>(sale.Map,out var map) && ReferenceEquals(map,sale.MapIdentity) &&
        TryComp<MapGridComponent>(sale.Grid,out var grid) && ReferenceEquals(grid,sale.GridIdentity) && Transform(sale.Grid).MapUid==sale.Map &&
        sale.Floor.EntityId==sale.Grid && _map.TryGetTileRef(sale.Grid,grid,sale.Floor,out var tile) && !tile.Tile.IsEmpty;

    private bool PendingOutput(EntityUid output,SaleScope sale,PendingFishingPersonalPermitComponent pending,FishingPersonalPermitEvidenceComponent evidence)=>
        StationItem(output) && MetaData(output).EntityPrototype?.ID==sale.Offer.Listing.Id.Id && HasComp<ItemComponent>(output) &&
        !HasComp<StackComponent>(output) && !HasComp<ContainerManagerComponent>(output) && Transform(output).ChildCount==0 &&
        TryComp<PendingFishingPersonalPermitComponent>(output,out var livePending) && ReferenceEquals(livePending,pending) && !pending.Paid &&
        TryComp<FishingPersonalPermitEvidenceComponent>(output,out var liveEvidence) && ReferenceEquals(liveEvidence,evidence) && evidence.Receipt==null &&
        !_containers.TryGetContainingContainer(output,out _);

    private bool OnOriginalFloor(EntityUid output,SaleScope sale,PendingFishingPersonalPermitComponent pending,FishingPersonalPermitEvidenceComponent evidence)=>
        PendingOutput(output,sale,pending,evidence) && FloorExists(sale) && Transform(output).ParentUid==sale.Grid &&
        Transform(output).MapUid==sale.Map && Transform(output).GridUid==sale.Grid && Transform(output).Coordinates==sale.Floor;

    // If a callback or exception leaves payment/identity uncertain, preserve the actual staged UID
    // in the locked state and refuse a future issue for that owner/kind this round. No blind refund.
    private bool ExactBalance(SaleScope sale,uint balance)=>Live(sale.Owner.Card) &&
        TryComp<IdCardComponent>(sale.Owner.Card,out var id) && ReferenceEquals(id,sale.Owner.CardIdentity) &&
        TryComp<BitrunningPointsComponent>(sale.Owner.Card,out var account) && ReferenceEquals(account,sale.Owner.Account) && account.Points==balance;

    private void OnExactPublicPermitTerminating(Entity<FishingPersonalPermitEvidenceComponent> ent,ref EntityTerminatingEvent args)
    {
        if(ent.Comp.Receipt is not {PublicRod:true} receipt||receipt.Permit!=ent.Owner||receipt.Serial==Guid.Empty||
           !_issued.TryGetValue((receipt.Owner,receipt.Kind),out var actual)||!ReferenceEquals(actual,receipt))return;
        _destroyedPublicReceipts.Add(receipt.Serial);
    }
    private bool PublicReplacementAllowed((NetUserId Owner,FishingPersonalPermitKind Kind) key,SaleScope sale)
        =>!_issued.TryGetValue(key,out var old)||sale.PublicVenue!=null&&old.PublicRod&&_destroyedPublicReceipts.Contains(old.Serial)&&Deleted(old.Permit)&&!PublicProjection.PublicPermitInUse(old);
    private void OnManagedCatalogue(Entity<BitrunningPointsVendorComponent> vendor,ref ShopVendorManagedCatalogueEvent args)
    {
        if(args.Evidence!=null || args.Offer.Vendor!=vendor.Owner ||
            !TryKind(args.Offer.Listing.Id.Id,out var kind) || !ValidateSale(args.Offer,kind,out var sale,catalogue:true))return;
        var key=(sale.Owner.Session.UserId,kind);
        if(!PublicReplacementAllowed(key,sale) || _uncertain.Contains(key) || _busy.Contains(key))return;
        if(args.Offer.CatalogueEvidence==null)args.Evidence=sale;
        else if(args.Offer.CatalogueEvidence is SaleScope prior && SameSale(prior,sale))args.Evidence=prior;
        // A replaced owner/card/balance/price/site cannot reuse the previous opaque quote.
    }

    private void OnManagedPurchase(Entity<BitrunningPointsVendorComponent> vendor,ref ShopVendorManagedPurchaseEvent args)
    {
        if(args.Outcome!=ShopVendorManagedPurchaseOutcome.Unclaimed || args.Offer.Vendor!=vendor.Owner ||
            !TryKind(args.Offer.Listing.Id.Id,out var kind)) return;
        args.Outcome=TryIssue(args.Offer,kind,out var output);
        args.Delivered=output;
    }

    private ShopVendorManagedPurchaseOutcome TryIssue(ShopVendorManagedPurchaseOffer offer,FishingPersonalPermitKind kind,out EntityUid? delivered)
    {
        delivered=null;
        if(!ValidateSale(offer,kind,out var sale) || offer.CatalogueEvidence is not SaleScope disclosed || !SameSale(disclosed,sale) ||
            !_protos.TryIndex(offer.Listing.Id,out EntityPrototype? proto) || proto.Abstract)
            return ShopVendorManagedPurchaseOutcome.Refused;
        var key=(Owner:sale.Owner.Session.UserId,Kind:kind);
        if(_uncertain.Contains(key) || !PublicReplacementAllowed(key,sale) || !_busy.Add(key))return ShopVendorManagedPurchaseOutcome.Refused;
        EntityUid? staged=null;
        var attempted=false;var certainlyUnpaid=false;var committed=false;
        try
        {
            // Only a proven native termination AND deletion of a prior paid public original permits retirement.
            // No receipt retirement on lost/missing component/queued deletion or a live custody scope.
            if(_issued.TryGetValue(key,out var prior))
            {
                if(!PublicReplacementAllowed(key,sale))return ShopVendorManagedPurchaseOutcome.Refused;
                _issued.Remove(key);_destroyedPublicReceipts.Remove(prior.Serial);
            }
            // No generic spawn/grant. The physical pass and guard are created before startup,
            // then placed on the exact live station floor while no NP have been deducted.
            staged=EntityManager.CreateEntityUninitialized(offer.Listing.Id.Id,MapCoordinates.Nullspace);
            var pending=AddComp<PendingFishingPersonalPermitComponent>(staged.Value);
            var marker=AddComp<FishingPersonalPermitEvidenceComponent>(staged.Value);
            EntityManager.InitializeAndStartEntity(staged.Value,MapId.Nullspace);
            if(!PendingOutput(staged.Value,sale,pending,marker) || Transform(staged.Value).MapID!=MapId.Nullspace ||
                !ValidateSale(offer,kind,out var beforePlacement) || !SameSale(sale,beforePlacement)) return ShopVendorManagedPurchaseOutcome.Refused;
            _transform.SetCoordinates(staged.Value,sale.Floor);
            if(!OnOriginalFloor(staged.Value,sale,pending,marker) || !ValidateSale(offer,kind,out var final) || !SameSale(sale,final) ||
                !OnOriginalFloor(staged.Value,sale,pending,marker) || !ExactBalance(sale,sale.Before) || _issued.ContainsKey(key))
                return ShopVendorManagedPurchaseOutcome.Refused;
            // Real account API, once; no fake balance mutation, generic vendor debit or delayed eject.
            attempted=true;
            if(!_points.RemovePoints((sale.Owner.Card,sale.Owner.Account),sale.Cost))
            {
                certainlyUnpaid=ExactBalance(sale,sale.Before);
                return certainlyUnpaid?ShopVendorManagedPurchaseOutcome.Refused:ShopVendorManagedPurchaseOutcome.Uncertain;
            }
            // A paid output never moves/deletes, and no new output or balance refund is inferred
            // even if an external catastrophic callback destroys the original site/UID/account.
            if(!ExactBalance(sale,sale.Before-sale.Cost) || !OnOriginalFloor(staged.Value,sale,pending,marker))
                return ShopVendorManagedPurchaseOutcome.Uncertain;
            var receipt=new FishingPersonalPermitReceipt(Guid.NewGuid(),kind,staged.Value,sale.Owner.Body,key.Owner,sale.Owner.Mind,sale.Owner.MindIdentity,
                sale.Owner.Card,sale.Owner.CardIdentity,sale.Owner.Account,sale.Cost,offer.Vendor,sale.Station,sale.StationIdentity,sale.Map,sale.MapIdentity,sale.Grid,sale.GridIdentity,sale.PublicVenue!=null);
            _issued.Add(key,receipt);
            marker.Receipt=receipt;pending.Paid=true;committed=true;delivered=staged;
            RemCompDeferred<PendingFishingPersonalPermitComponent>(staged.Value);
            return ShopVendorManagedPurchaseOutcome.Committed;
        }
        finally
        {
            try
            {
                if(!committed)
                {
                    if(attempted && !certainlyUnpaid)_uncertain.Add(key);
                    // Only delete a known unpaid provisional UID; never a paid/uncertain original.
                    else if(staged is { } own && Live(own))Del(own);
                }
            }
            finally{_busy.Remove(key);}
        }
    }

    /// <summary>
    /// Original attached buyer, exact real paid physical pass inside the same original body's
    /// ordinary inventory tree and exact still-worn account. Only a readback for a later admission
    /// seam, never a transfer, debit, cast or export entitlement. A replacement pass is not authority.
    /// </summary>
    internal bool TryReadPersonalPermit(EntityUid body,FishingPersonalPermitKind kind,out EntityUid permit)
    {
        permit=default;
        if(!TryOwner(body,out var owner) || !TryReadOriginalReceipt(body,kind,owner,out var receipt))return false;
        permit=receipt.Permit;return true;
    }

    /// <summary>Capture the exact paid original carried by the connected station body.</summary>
    internal bool TryCaptureAdmissionPermit(EntityUid body,FishingPersonalPermitKind kind,out FishingPersonalAdmissionPermit proof)
    {
        proof=default!;
        if(!TryOwner(body,out var owner) || !_players.TryGetSessionById(owner.Session.UserId,out var current) || !ReferenceEquals(current,owner.Session) ||
            !TryReadOriginalReceipt(body,kind,owner,out var receipt))return false;
        proof=new(receipt,owner.Session);return true;
    }

    /// <summary>Re-read the same receipt and carried original, never a replacement or a fixture seed.
    /// Call only after independently validating the exact original native source/admission scope.
    /// Neither this read nor loss of a permit disables an already-owned healthy return.</summary>
    internal bool MatchesCarriedAdmissionPermit(FishingPersonalAdmissionPermit proof,FishingPersonalPermitKind kind,
        EntityUid body,EntityUid actor,ICommonSession session)
        => ReferenceEquals(proof.Session,session) && _players.TryGetSessionById(session.UserId,out var current) && ReferenceEquals(current,session) &&
           TryOwner(body,actor,out var owner) && ReferenceEquals(owner.Session,session) &&
           TryReadOriginalReceipt(body,kind,owner,out var receipt) && ReferenceEquals(receipt,proof.Receipt);

    private bool TryReadOriginalReceipt(EntityUid body,FishingPersonalPermitKind kind,OwnerScope owner,out FishingPersonalPermitReceipt receipt)
    {
        receipt=default!;
        if(!_issued.TryGetValue((owner.Session.UserId,kind),out var issued) ||
            _uncertain.Contains((owner.Session.UserId,kind)) || issued.Serial==Guid.Empty || issued.Kind!=kind || issued.Owner!=owner.Session.UserId ||
            issued.Purchaser!=body || issued.Mind!=owner.Mind || !ReferenceEquals(issued.MindIdentity,owner.MindIdentity) || issued.Card!=owner.Card ||
            !ReferenceEquals(issued.CardIdentity,owner.CardIdentity) || !ReferenceEquals(issued.Account,owner.Account) ||
            !StationItem(issued.Permit) || !TryComp<FishingPersonalPermitEvidenceComponent>(issued.Permit,out var marker) || !ReferenceEquals(marker.Receipt,issued) ||
            TryComp<PendingFishingPersonalPermitComponent>(issued.Permit,out var pending) && !pending.Paid ||
            !TryKind(MetaData(issued.Permit).EntityPrototype?.ID??string.Empty,out var actualKind) || actualKind!=kind ||
            !HasComp<ItemComponent>(issued.Permit) || HasComp<StackComponent>(issued.Permit) || HasComp<ContainerManagerComponent>(issued.Permit) ||
            !StationItem(issued.Station) || !TryComp<StationDataComponent>(issued.Station,out var station) || !ReferenceEquals(station,issued.StationIdentity) ||
            !StationItem(issued.Map) || !TryComp<MapComponent>(issued.Map,out var map) || !ReferenceEquals(map,issued.MapIdentity) ||
            !StationItem(issued.Grid) || !TryComp<MapGridComponent>(issued.Grid,out var grid) || !ReferenceEquals(grid,issued.GridIdentity) ||
            _stations.GetLargestGrid(issued.Station)!=issued.Grid || Transform(issued.Grid).MapUid!=issued.Map ||
            _stations.GetOwningStation(body)!=issued.Station || Transform(body).MapUid!=issued.Map || Transform(body).GridUid!=issued.Grid ||
            Transform(issued.Permit).MapUid!=issued.Map || Transform(issued.Permit).GridUid!=issued.Grid || !InOriginalInventory(issued.Permit,body))return false;
        receipt=issued;return true;
    }

    private bool InOriginalInventory(EntityUid item,EntityUid body)
    {
        var seen=new HashSet<EntityUid>();var current=item;
        while(current!=body)
        {
            if(!StationItem(current) || !seen.Add(current) || !_containers.TryGetContainingContainer(current,out var slot) ||
                !StationItem(slot.Owner) || !_containers.TryGetContainer(slot.Owner,slot.ID,out var exact) || !ReferenceEquals(exact,slot) ||
                !slot.Contains(current) || Transform(current).ParentUid!=slot.Owner)return false;
            current=slot.Owner;
        }
        return true;
    }
}
