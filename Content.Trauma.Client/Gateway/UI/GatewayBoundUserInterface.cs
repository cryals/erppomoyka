// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Trauma.Shared.Gateway;
using Content.Client._Arcane.SwkWebUI; // Arcane

namespace Content.Trauma.Client.Gateway.UI;

public sealed class GatewayBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private GatewayWindow? _window;

    protected override void Open()
    {
        base.Open();

        // Arcane-Start
        if (SwkWebUiSupport.IsSwkEnabled())
        {
            _swk = this.OpenSwk<SwkGatewayWindow>(() => OpenLegacy(true));
            _swk.OpenPortal += target => SendPredictedMessage(new GatewayOpenPortalMessage(target));
            if (_latest != null)
                _swk.SetDestinations(Owner, _latest);
            return;
        }

        OpenLegacy();
    }

    private SwkGatewayWindow? _swk;
    private GatewayBoundUserInterfaceState? _latest;

    private void OpenLegacy(bool fallback = false)
    {
        _swk = null;
        // Arcane-End
        _window = fallback ? this.CreateFallbackWindow<GatewayWindow>() : this.CreateWindow<GatewayWindow>(); // Arcane-Edit: CreateWindow > fallback-aware creation
        _window.NetOwner = EntMan.GetNetEntity(Owner);
        _window.Owner = Owner;
        // Arcane-Start
        if (_latest != null)
            _window.UpdateState(_latest);
        // Arcane-End

        _window.OpenPortal += destination =>
        {
            SendPredictedMessage(new GatewayOpenPortalMessage(destination));
        };
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);

        if (state is not GatewayBoundUserInterfaceState current)
            return;

        // Arcane-Start
        _latest = current;
        _swk?.SetDestinations(Owner, current);
        // Arcane-End
        _window?.UpdateState(current);
    }
}
