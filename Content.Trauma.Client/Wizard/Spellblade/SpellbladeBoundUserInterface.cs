// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Trauma.Shared.Wizard.Spellblade;
using JetBrains.Annotations;
using Robust.Client.Input;
// Arcane-Start
using Content.Client._Arcane.SwkWebUI;
using Content.Client.UserInterface.Controls;
// Arcane-End

namespace Content.Trauma.Client.Wizard.Spellblade;

[UsedImplicitly]
public sealed partial class SpellbladeBoundUserInterface : BoundUserInterface
{
    [Dependency] private IClyde _displayManager = default!;
    [Dependency] private IInputManager _inputManager = default!;

    private SpellbladeMenu? _menu;

    public SpellbladeBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey)
    {
        IoCManager.InjectDependencies(this);
    }

    protected override void Open()
    {
        base.Open();

        // Arcane-Start
        if (SwkWebUiSupport.IsSwkEnabled() && EntMan.TryGetComponent<SpellbladeComponent>(Owner, out var blade))
        {
            var prototypes = IoCManager.Resolve<IPrototypeManager>();
            var options = new List<RadialMenuOptionBase>();
            foreach (var enchantment in blade.Prototypes)
            {
                if (!prototypes.TryIndex(enchantment, out var prototype))
                    continue;

                options.Add(new RadialMenuActionOption<ProtoId<SpellbladeEnchantmentPrototype>>(
                    SendSpellbladeSystemMessage, enchantment)
                {
                    Order = options.Count,
                    ToolTip = Loc.GetString(prototype.Desc),
                    IconSpecifier = new RadialMenuTextureIconSpecifier(prototype.Icon),
                });
            }

            var radial = this.CreateWindow<SimpleRadialMenu>();
            radial.SetButtons(options);
            radial.OpenOverMouseScreenPosition();
            return;
        }
        // Arcane-End

        _menu = this.CreateWindow<SpellbladeMenu>();
        _menu.SetEntity(Owner);
        _menu.SendSpellbladeSystemMessageAction += SendSpellbladeSystemMessage;

        var vpSize = _displayManager.ScreenSize;
        _menu.OpenCenteredAt(_inputManager.MouseScreenPosition.Position / vpSize);
    }

    public void SendSpellbladeSystemMessage(ProtoId<SpellbladeEnchantmentPrototype> protoId)
    {
        SendPredictedMessage(new SpellbladeEnchantMessage(protoId));
    }
}
