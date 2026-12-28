using Content.Shared.Implants;
using Content.Shared.Timing.Components;
using Content.Shared.Timing.Systems;
using JetBrains.Annotations;
using Robust.Client.UserInterface;
using Robust.Shared.Prototypes;

// Arcane-Start
using Content.Client._Arcane.SwkWebUI;
using Content.Client._Arcane.SwkWebUI.Windows;
// Arcane-End

namespace Content.Client.Implants.UI;

[UsedImplicitly]
public sealed class ChameleonControllerBoundUserInterface : BoundUserInterface
{
    private readonly UseDelaySystem _delay;

    [ViewVariables]
    private ChameleonControllerMenu? _menu;
    private SwkChameleonWindow? _swk; // Arcane

    public ChameleonControllerBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey)
    {
        _delay =  EntMan.System<UseDelaySystem>();
    }

    protected override void Open()
    {
        base.Open();

        // Arcane-Start
        if (SwkWebUiSupport.IsSwkEnabled())
        {
            _swk = this.OpenSwk<SwkChameleonWindow>(() => OpenLegacy(true));
            _swk.OnJobSelected += OnJobSelected;
            _swk.LoadOutfits();
            return;
        }

        OpenLegacy();
    }

    private void OpenLegacy(bool fallback = false)
    {
        _swk = null;
        // Arcane-End
        // Arcane-Edit-Start
        _menu = fallback
            ? this.CreateFallbackWindow<ChameleonControllerMenu>()
            : this.CreateWindow<ChameleonControllerMenu>();
        // Arcane-Edit-End
        _menu.OnJobSelected += OnJobSelected;
    }

    private void OnJobSelected(ProtoId<ChameleonOutfitPrototype> outfit)
    {
        if (!EntMan.TryGetComponent<UseDelayComponent>(Owner, out var useDelayComp))
            return;

        if (!_delay.TryResetDelay((Owner, useDelayComp), true))
            return;

        SendMessage(new ChameleonControllerSelectedOutfitMessage(outfit));

        if (!_delay.TryGetDelayInfo((Owner, useDelayComp), out var delay)) // Arcane-Edit: legacy menu only > both menus
            return;

        // Arcane-Start
        _swk?.LockFor(delay.Length);
        if (_menu == null)
            return;
        // Arcane-End

        _menu._lockedUntil = DateTime.Now.Add(delay.Length);
        _menu.UpdateGrid(true);
    }
}
