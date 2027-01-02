// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Trauma.Shared.VendingMachines;

namespace Content.Trauma.Client.VendingMachines.UI;

public sealed partial class ShopVendorBoundUserInterface : BoundUserInterface
{
    [ViewVariables]
    private ShopVendorWindow? _window;

    public ShopVendorBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey)
    {
    }

    protected override void Open()
    {
        base.Open();

        _window = this.CreateWindow<ShopVendorWindow>();
        _window.SetEntity(Owner);
        _window.OpenCenteredLeft();
        _window.Title = EntMan.GetComponent<MetaDataComponent>(Owner).EntityName;
        _window.OnItemSelected += index => SendMessage(new ShopVendorPurchaseMessage(index));
        _window.OnManagedItemSelected += (binding,index,quote) => SendMessage(new ShopVendorManagedSelectionMessage(binding,index,quote));
        if(_window.HasManagedListings)SendMessage(new ShopVendorManagedCatalogueRequest());
    }

    protected override void ReceiveMessage(BoundUserInterfaceMessage message)
    {
        base.ReceiveMessage(message);
        if(message is ShopVendorManagedCatalogueMessage catalogue)_window?.SetManagedCatalogue(catalogue);
    }
}
