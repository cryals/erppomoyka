using Content.Shared.Pinpointer;
using JetBrains.Annotations;
using Robust.Client.UserInterface;
// Arcane-Start
using Content.Client._Arcane.SwkWebUI;
using Content.Client._Arcane.SwkWebUI.Windows;
// Arcane-End

namespace Content.Client.Pinpointer.UI;

[UsedImplicitly]
public sealed class NavMapBeaconBoundUserInterface : BoundUserInterface
{
    [ViewVariables]
    private NavMapBeaconWindow? _window;

    public NavMapBeaconBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey)
    {
    }

    protected override void Open()
    {
        base.Open();
        // Arcane-Start
        if (SwkWebUiSupport.IsSwkEnabled() && EntMan.TryGetComponent<NavMapBeaconComponent>(Owner, out var component))
        {
            var swk = this.OpenSwk<SwkNavMapBeaconWindow>(() => OpenLegacy(true));
            swk.SetBeacon(component);
            swk.OnApply += message => SendMessage(message);
            return;
        }

        OpenLegacy();
    }

    private void OpenLegacy(bool fallback = false)
    {
        // Arcane-End
        _window = fallback ? this.CreateFallbackWindow<NavMapBeaconWindow>() : this.CreateWindow<NavMapBeaconWindow>(); // Arcane-Edit: CreateWindow > fallback-aware creation

        if (EntMan.TryGetComponent(Owner, out NavMapBeaconComponent? beacon))
        {
            _window.SetEntity(Owner, beacon);
        }

        _window.OnApplyButtonPressed += (label, enabled, color) =>
        {
            SendMessage(new NavMapBeaconConfigureBuiMessage(label, enabled, color));
        };
    }
}
