// SPDX-License-Identifier: AGPL-3.0-or-later


namespace Content.Trauma.Shared.VendingMachines;

[Serializable, NetSerializable]
public sealed class ShopVendorPurchaseMessage(int index) : BoundUserInterfaceMessage
{
    public readonly int Index = index;
}

// Managed catalogue data is server-unicast to the currently opened actor only.
// A row is an expiring current server offer, not an item or payment grant.
[Serializable, NetSerializable]
public readonly record struct ShopVendorManagedRow(int Index, EntProtoId Item, uint Cost, ulong Quote);

[Serializable, NetSerializable]
public sealed class ShopVendorManagedCatalogueRequest : BoundUserInterfaceMessage;

[Serializable, NetSerializable]
public sealed class ShopVendorManagedCatalogueMessage(ulong binding, ulong revision, ProtoId<ShopInventoryPrototype> pack,
    ShopVendorManagedRow[] rows) : BoundUserInterfaceMessage
{
    public readonly ulong Binding = binding;
    public readonly ulong Revision = revision;
    public readonly ProtoId<ShopInventoryPrototype> Pack = pack;
    public readonly ShopVendorManagedRow[] Rows = rows;
}

[Serializable, NetSerializable]
public sealed class ShopVendorManagedSelectionMessage(ulong binding, int index, ulong quote) : BoundUserInterfaceMessage
{
    public readonly ulong Binding = binding;
    public readonly int Index = index;
    public readonly ulong Quote = quote;
}
