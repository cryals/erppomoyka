// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Factory.Shared.Filters;

// Arcane-Start
using Content.Client._Arcane.SwkWebUI;
using Content.Factory.Client._Arcane.Filters;
// Arcane-End

namespace Content.Factory.Client.Filters.UI;

public sealed class PressureFilterBUI(EntityUid uid, Enum key) : BoundUserInterface(uid, key)
{
    private PressureFilterWindow? _window;

    protected override void Open()
    {
        base.Open();

        // Arcane-Start
        if (SwkWebUiSupport.IsSwkEnabled() && EntMan.TryGetComponent<PressureFilterComponent>(Owner, out var filter))
        {
            SwkFilterWindow.OpenFor(this, () => OpenLegacy(true)).ShowFilter(filter);
            return;
        }

        OpenLegacy();
    }

    private void OpenLegacy(bool fallback = false)
    {
        // Arcane-End
        // Arcane-Edit-Start
        _window = fallback
            ? this.CreateFallbackWindow<PressureFilterWindow>()
            : this.CreateWindow<PressureFilterWindow>();
        // Arcane-Edit-End
        _window.SetEntity(Owner);
        _window.OnSetMin += min => SendPredictedMessage(new PressureFilterSetMinMessage(min));
        _window.OnSetMax += max => SendPredictedMessage(new PressureFilterSetMaxMessage(max));
    }
}
