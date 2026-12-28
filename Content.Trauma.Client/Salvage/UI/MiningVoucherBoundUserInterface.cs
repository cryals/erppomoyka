// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Trauma.Shared.Salvage;
// Arcane-Start
using Content.Client._Arcane.SwkWebUI;
using Content.Client.UserInterface.Controls;
using Content.Trauma.Shared.Salvage.Components;
// Arcane-End

namespace Content.Trauma.Client.Salvage.UI;

public sealed partial class MiningVoucherBoundUserInterface : BoundUserInterface
{
    [ViewVariables]
    private MiningVoucherMenu? _menu;

    public MiningVoucherBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey)
    {
    }

    protected override void Open()
    {
        base.Open();

        // Arcane-Start
        if (SwkWebUiSupport.IsSwkEnabled() && EntMan.TryGetComponent<MiningVendorComponent>(Owner, out var vendor))
        {
            var prototypes = IoCManager.Resolve<IPrototypeManager>();
            var options = new List<RadialMenuOptionBase>();
            for (var i = 0; i < vendor.Kits.Count; i++)
            {
                var kit = prototypes.Index(vendor.Kits[i]);
                options.Add(new RadialMenuActionOption<int>(index =>
                    SendMessage(new MiningVoucherSelectMessage(index)), i)
                {
                    Order = i,
                    ToolTip = Loc.GetString(kit.Description),
                    IconSpecifier = new RadialMenuTextureIconSpecifier(kit.Sprite),
                });
            }

            this.CreateWindow<SimpleRadialMenu>().SetButtons(options);
            return;
        }
        // Arcane-End

        _menu = this.CreateWindow<MiningVoucherMenu>();
        _menu.SetEntity(Owner);
        _menu.OnSelected += i =>
        {
            SendMessage(new MiningVoucherSelectMessage(i));
            Close();
        };
    }
}
