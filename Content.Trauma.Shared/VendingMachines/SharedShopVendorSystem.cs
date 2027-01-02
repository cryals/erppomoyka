// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Access.Systems;
using Content.Shared.Advertise.Systems;
using Content.Shared.Destructible;
using Content.Shared.Popups;
using Content.Shared.Power;
using Content.Shared.Power.EntitySystems;
using Content.Shared.UserInterface;
using Content.Shared.VendingMachines;
using Content.Trauma.Common.VendingMachines;
using Content.Trauma.Shared.Salvage.Systems;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Trauma.Shared.VendingMachines;

public abstract partial class SharedShopVendorSystem : EntitySystem
{
    [Dependency] private AccessReaderSystem _access = default!;
    [Dependency] private MiningPointsSystem _points = default!;
    [Dependency] protected IGameTiming Timing = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedPointLightSystem _light = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedPowerReceiverSystem _power = default!;
    [Dependency] private SharedSpeakOnUIClosedSystem _speakOnUIClosed = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private SharedUserInterfaceSystem _managedUi = default!;

    // Server-only synchronous authority scope. Never a currency reservation or
    // grant. While a provider runs, another request on the same vendor is refused
    // rather than falling through to the ordinary debit/spawn path.
    private readonly Dictionary<EntityUid, ShopVendorManagedPurchaseOffer> _managedPurchases = new();

    public override void Initialize()
    {
        base.Initialize();

        Subs.BuiEvents<ShopVendorComponent>(VendingMachineUiKey.Key, subs =>
        {
            subs.Event<ShopVendorPurchaseMessage>(OnPurchase);
            subs.Event<ShopVendorManagedCatalogueRequest>(OnManagedCatalogueRequest);
            subs.Event<ShopVendorManagedSelectionMessage>(OnManagedSelection);
            subs.Event<BoundUIOpenedEvent>(OnManagedCatalogueOpened);
            subs.Event<BoundUIClosedEvent>(OnManagedCatalogueClosed);
        });
        if (_net.IsServer)
            InitializeManagedCatalogue();
    }

    #region Public API

    public uint GetBalance(EntityUid uid, EntityUid user)
    {
        var ev = new ShopVendorBalanceEvent(user);
        RaiseLocalEvent(uid, ref ev);
        return ev.Balance;
    }

    #endregion

    #region Balance adapters

    [SubscribeLocalEvent]
    private void OnPointsBalance(Entity<PointsVendorComponent> ent, ref ShopVendorBalanceEvent args)
    {
        args.Balance = _points.GetPointComp(args.User)?.Comp?.Points ?? 0;
    }

    [SubscribeLocalEvent]
    private void OnPointsPurchase(Entity<PointsVendorComponent> ent, ref ShopVendorPurchaseEvent args)
    {
        if (_points.GetPointComp(args.User) is {} idCard && _points.RemovePoints(idCard, args.Cost))
            args.Paid = true;
    }

    #endregion

    [SubscribeLocalEvent]
    private void OnPowerChanged(Entity<ShopVendorComponent> ent, ref PowerChangedEvent args)
    {
        UpdateVisuals(ent);
    }

    [SubscribeLocalEvent]
    private void OnBreak(Entity<ShopVendorComponent> ent, ref BreakageEventArgs args)
    {
        ent.Comp.Broken = true;
        UpdateVisuals(ent);
    }

    [SubscribeLocalEvent]
    private void OnOpenAttempt(Entity<ShopVendorComponent> ent, ref ActivatableUIOpenAttemptEvent args)
    {
        if (ent.Comp.Broken)
            args.Cancel();
    }

    private void OnPurchase(Entity<ShopVendorComponent> ent, ref ShopVendorPurchaseMessage args)
    {
        if (ent.Comp.Ejecting != null || ent.Comp.Broken || !_power.IsPowered(ent.Owner) ||
            _managedPurchases.ContainsKey(ent.Owner))
            return;

        var pack = ProtoMan.Index(ent.Comp.Pack);
        if (args.Index < 0 || args.Index >= pack.Listings.Count)
            return;

        var user = args.Actor;
        if (!_access.IsAllowed(user, ent))
        {
            Deny(ent, user);
            return;
        }

        var listing = pack.Listings[args.Index];
        if (listing.ManagedPurchase)
        {
            // The ordinary index-only wire message is never a managed offer.
            // Old, guessed or hidden managed indices cannot reach the provider.
            if (_net.IsServer)
                Deny(ent, user);
            return;
        }

        var ev = new ShopVendorPurchaseEvent(user, listing.Cost);
        RaiseLocalEvent(ent, ref ev);
        if (!ev.Paid)
        {
            Deny(ent, user);
            return;
        }

        ent.Comp.Ejecting = listing.Id;
        ent.Comp.NextEject = Timing.CurTime + ent.Comp.EjectDelay;
        Dirty(ent);

        _audio.PlayPvs(ent.Comp.PurchaseSound, ent);
        UpdateVisuals(ent);

        Log.Debug($"Player {ToPrettyString(user):user} purchased {listing.Id} from {ToPrettyString(ent):vendor}");

        _speakOnUIClosed.TrySetFlag(ent.Owner);
    }

    private void OnManagedPurchase(Entity<ShopVendorComponent> ent, ShopVendorManagedPurchaseOffer offer)
    {
        var listing = offer.Listing;
        if (offer.CatalogueEvidence == null || offer.Vendor != ent.Owner || !ReferenceEquals(offer.Component, ent.Comp) ||
            !_managedPurchases.TryAdd(ent.Owner, offer))
            return;

        try
        {
            if (!IsManagedPurchaseCurrent(offer))
            {
                DenyManagedIfLive(offer);
                return;
            }

            // Exact previously disclosed server offer and attached original actor.
            // The client supplied only its bound quote identity, never price or item fields.
            var result = new ShopVendorManagedPurchaseEvent(offer);
            RaiseLocalEvent(ent, ref result);
            if (!ReferenceEquals(result.Offer, offer))
            {
                Log.Error("Managed shop provider returned a different offer identity; no generic payment or delivery action follows.");
                return;
            }
            if (result.Outcome is ShopVendorManagedPurchaseOutcome.Unclaimed or ShopVendorManagedPurchaseOutcome.Refused)
            {
                // Only an unclaimed or conclusively unpaid/compensated result
                // may produce the normal refusal. Never guess a refund here.
                DenyManagedIfLive(offer);
                return;
            }

            if (result.Outcome != ShopVendorManagedPurchaseOutcome.Committed ||
                result.Delivered is not { } delivered ||
                TerminatingOrDeleted(delivered) || EntityManager.IsQueuedForDeletion(delivered) ||
                MetaData(delivered).EntityPrototype?.ID != listing.Id.Id)
            {
                // The provider may already own a real charge/serial. Do not
                // misreport an uncertain or invalid committed output as a
                // refusal or issue a second item/refund. The provider owns
                // exact original-account reconciliation and terminal outcome.
                Log.Error("Managed shop provider returned an uncertain or invalid committed delivery; no generic payment or delivery action follows.");
                return;
            }

            // Feedback only. The provider has already made its own authoritative
            // commit and delivered the actual physical item. Never turn a later
            // power/access change into a second purchase or an inferred rollback.
            if (ManagedVendorLive(offer))
            {
                _audio.PlayPvs(ent.Comp.PurchaseSound, ent);
                UpdateVisuals(ent);
                _speakOnUIClosed.TrySetFlag(ent.Owner);
            }
        }
        finally
        {
            _managedPurchases.Remove(offer.Vendor);
        }
    }

    /// <summary>
    /// Read-only current-offer witness for a future server provider while its
    /// synchronous handler is executing. Revalidate it after callbacks and
    /// before the provider's debit/physical commit. It never grants authority:
    /// the provider also needs exact body/mind/card, price, serial, destination,
    /// custody and no-loss/refund checks.
    /// </summary>
    public bool IsManagedPurchaseCurrent(ShopVendorManagedPurchaseOffer offer)
    {
        bool Structural() => _net.IsServer && _managedPurchases.TryGetValue(offer.Vendor, out var active) &&
            ReferenceEquals(active, offer) && offer.CatalogueEvidence != null && offer.CatalogueBinding!=0 &&
            TryManagedViewer(offer.Vendor,offer.User,out var view) && view.Binding==offer.CatalogueBinding &&
            ReferenceEquals(view.Session,offer.Session) && ManagedOfferStructural(offer);
        return Structural() && _access.IsAllowed(offer.User, offer.Vendor) && Structural();
    }

    private bool ManagedOfferStructural(ShopVendorManagedPurchaseOffer offer)
            => _net.IsServer && ManagedVendorLive(offer) &&
               !TerminatingOrDeleted(offer.User) && !EntityManager.IsQueuedForDeletion(offer.User) &&
               TryComp<ActorComponent>(offer.User, out var actor) && ReferenceEquals(actor.PlayerSession, offer.Session) &&
               offer.Session.AttachedEntity == offer.User && offer.Session.Status == SessionStatus.InGame &&
               offer.Component.Ejecting == null && !offer.Component.Broken &&
               _power.IsPowered(offer.Vendor) &&
               Transform(offer.Vendor).Coordinates == offer.VendorAt && Transform(offer.User).Coordinates == offer.UserAt &&
               _managedUi.IsUiOpen(offer.Vendor, VendingMachineUiKey.Key, offer.User) &&
               offer.Component.Pack == offer.Pack && ProtoMan.TryIndex(offer.Pack, out var inventory) &&
               ReferenceEquals(inventory, offer.Inventory) &&
               offer.Index >= 0 && offer.Index < inventory.Listings.Count &&
               inventory.Listings[offer.Index] == offer.Listing &&
               offer.Listing.ManagedPurchase && offer.Listing.Cost > 0;

    private bool ManagedVendorLive(ShopVendorManagedPurchaseOffer offer)
        => !TerminatingOrDeleted(offer.Vendor) && !EntityManager.IsQueuedForDeletion(offer.Vendor) &&
           TryComp<ShopVendorComponent>(offer.Vendor, out var component) && ReferenceEquals(component, offer.Component);

    private void DenyManagedIfLive(ShopVendorManagedPurchaseOffer offer)
    {
        if (ManagedVendorLive(offer) && !TerminatingOrDeleted(offer.User) &&
            !EntityManager.IsQueuedForDeletion(offer.User) &&
            TryComp<ActorComponent>(offer.User, out var actor) && ReferenceEquals(actor.PlayerSession, offer.Session) &&
            offer.Session.AttachedEntity == offer.User)
            Deny((offer.Vendor, offer.Component), offer.User);
    }

    private void Deny(Entity<ShopVendorComponent> ent, EntityUid user)
    {
        _popup.PopupEntity(Loc.GetString("vending-machine-component-try-eject-access-denied"), ent, user);
        if (ent.Comp.Denying)
            return;

        ent.Comp.Denying = true;
        ent.Comp.NextDeny = Timing.CurTime + ent.Comp.DenyDelay;
        Dirty(ent);

        _audio.PlayPvs(ent.Comp.DenySound, ent);
        UpdateVisuals(ent);
    }

    [SubscribeLocalEvent]
    protected void UpdateVisuals(Entity<ShopVendorComponent> ent)
    {
        var state = VendingMachineVisualState.Normal;
        var lit = true;
        if (ent.Comp.Broken)
        {
            state = VendingMachineVisualState.Broken;
            lit = false;
        }
        else if (ent.Comp.Ejecting != null)
        {
            state = VendingMachineVisualState.Eject;
        }
        else if (ent.Comp.Denying)
        {
            state = VendingMachineVisualState.Deny;
        }
        else if (!_power.IsPowered(ent.Owner))
        {
            state = VendingMachineVisualState.Off;
            lit = true;
        }

        _light.SetEnabled(ent, lit);
        if (ent.Comp.State == state)
            return;

        ent.Comp.State = state;
        Dirty(ent);
    }
}

/// <summary>
/// Raised on a shop vendor to get its current balance.
/// A currency component sets Balance to whatever it is.
/// </summary>
[ByRefEvent]
public record struct ShopVendorBalanceEvent(EntityUid User, uint Balance = 0);

/// <summary>
/// Raised on a shop vendor when trying to purchase an item.
/// A currency component sets Paid to true if the user successfully paid for it.
/// </summary>
[ByRefEvent]
public record struct ShopVendorPurchaseEvent(EntityUid User, uint Cost, bool Paid = false);


/// <summary>
/// Server-issued, synchronous, reference-identity snapshot of the real BUI offer.
/// Cannot be activated by deserializing a network message or copied into a later
/// offer. A future provider must independently validate the exact paid account
/// and physical custody before committing.
/// </summary>
public sealed class ShopVendorManagedPurchaseOffer
{
    internal ShopVendorManagedPurchaseOffer(EntityUid vendor, ShopVendorComponent component, EntityUid user,
        ICommonSession session, ShopInventoryPrototype inventory, int index, ShopListing listing,
        EntityCoordinates vendorAt, EntityCoordinates userAt)
    {
        Vendor = vendor;
        Component = component;
        User = user;
        Session = session;
        Inventory = inventory;
        Index = index;
        Listing = listing;
        VendorAt = vendorAt;
        UserAt = userAt;
    }

    public EntityUid Vendor { get; }
    public EntityUid User { get; }
    public ICommonSession Session { get; }
    public ProtoId<ShopInventoryPrototype> Pack => Inventory.ID;
    public int Index { get; }
    public ShopListing Listing { get; }
    public EntityCoordinates VendorAt { get; }
    public EntityCoordinates UserAt { get; }
    internal ShopVendorComponent Component { get; }
    internal ShopInventoryPrototype Inventory { get; }
    // Opaque server-provider object. Never serialized or supplied by the client.
    public object? CatalogueEvidence { get; internal set; }
    internal ulong CatalogueBinding { get; set; }
}

public enum ShopVendorManagedPurchaseOutcome : byte
{
    Unclaimed,
    /// <summary>No payment, or the exact original charge conclusively compensated.</summary>
    Refused,
    /// <summary>Provider has not resolved the exact authoritative account/physical item outcome.</summary>
    Uncertain,
    /// <summary>Exact payment and physical/serial commit already succeeded.</summary>
    Committed,
}

/// <summary>
/// Raised only on the server for an explicit managed listing. Default refusal.
/// The future provider exclusively owns the real account reservation/debit,
/// unique item identity and delivery, and any compensation on failure. Only
/// return Committed with the exact still-live delivered original after successful
/// authoritative payment and physical/serial commit. Refused requires no paid
/// balance or exact original-account compensation; Uncertain requires provider
/// reconciliation rather than an implied refusal. The generic vendor never
/// deducts ordinary currency, creates an item or guesses a refund here.
/// This event is not a network event and conveys no personal admission by itself.
/// </summary>
[ByRefEvent]
public record struct ShopVendorManagedPurchaseEvent(ShopVendorManagedPurchaseOffer Offer,
    ShopVendorManagedPurchaseOutcome Outcome = ShopVendorManagedPurchaseOutcome.Unclaimed,
    EntityUid? Delivered = null);

/// <summary>Read-only server query for a current actor-specific managed offer.
/// A provider may return its opaque exact account/ownership proof, not a payment or grant.
/// For a recheck, retain the exact existing proof only if still current.</summary>
[ByRefEvent]
public record struct ShopVendorManagedCatalogueEvent(ShopVendorManagedPurchaseOffer Offer, object? Evidence = null);
