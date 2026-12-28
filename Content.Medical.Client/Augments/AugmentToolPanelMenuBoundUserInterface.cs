// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Medical.Shared.Augments;
using Robust.Client.Input;
// Arcane-Start
using Content.Client._Arcane.SwkWebUI;
using Content.Client.UserInterface.Controls;
using Content.Shared.Storage;
// Arcane-End

namespace Content.Medical.Client.Augments;

public sealed partial class AugmentToolPanelMenuBoundUserInterface : BoundUserInterface
{
    [Dependency] private IClyde _clyde = default!;
    [Dependency] private IInputManager _input = default!;
    [Dependency] private IEntityManager _ent = default!;

    private AugmentToolPanelMenu? _menu;

    public AugmentToolPanelMenuBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey)
    {
        IoCManager.InjectDependencies(this);
    }

    protected override void Open()
    {
        base.Open();

        // Arcane-Start
        if (SwkWebUiSupport.IsSwkEnabled() && _ent.TryGetComponent<StorageComponent>(Owner, out var storage))
        {
            var options = new List<RadialMenuOptionBase>();
            foreach (var tool in storage.StoredItems.Keys)
            {
                options.Add(new RadialMenuActionOption<EntityUid?>(SendSwitchMessage, tool)
                {
                    Order = options.Count,
                    ToolTip = _ent.GetComponent<MetaDataComponent>(tool).EntityName,
                    IconSpecifier = new RadialMenuEntityIconSpecifier(tool),
                });
            }

            options.Add(new RadialMenuActionOption<EntityUid?>(SendSwitchMessage, null)
            {
                Order = options.Count,
                ToolTip = "−",
            });
            var radial = this.CreateWindow<SimpleRadialMenu>();
            radial.SetButtons(options);
            radial.OpenOverMouseScreenPosition();
            return;
        }
        // Arcane-End

        _menu = this.CreateWindow<AugmentToolPanelMenu>();
        _menu.SetEntity(Owner);
        _menu.SendSwitchMessage += SendSwitchMessage;

        // Open the menu, centered on the mouse
        var vpSize = _clyde.ScreenSize;
        _menu.OpenCenteredAt(_input.MouseScreenPosition.Position / vpSize);
    }

    public void SendSwitchMessage(EntityUid? desiredTool)
    {
        SendPredictedMessage(new AugmentToolPanelSwitchMessage(_ent.GetNetEntity(desiredTool)));
    }
}
