// SPDX-License-Identifier: AGPL-3.0-or-later


namespace Content.Trauma.Shared.VendingMachines;

/// <summary>
/// Similar to <c>VendingMachineInventoryPrototype</c> but for <see cref="ShopVendorComponent"/>.
/// </summary>
[Prototype]
public sealed partial class ShopInventoryPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>
    /// The item listings for sale.
    /// </summary>
    [DataField(required: true)]
    public List<ShopListing> Listings = new();
}

[DataRecord, Serializable]
// Managed listings are not regular vending sales. The native actor-specific
// catalogue exposes only a current, explicitly authorized managed row; a listing
// without a server provider is hidden/refused. Existing inventories remain ordinary.
public partial record struct ShopListing(EntProtoId Id, uint Cost, LocId? OverrideName = null, bool ManagedPurchase = false);
