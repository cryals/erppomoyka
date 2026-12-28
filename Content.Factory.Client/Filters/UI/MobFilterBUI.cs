// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Factory.Shared.Filters;

// Arcane-Start
using Content.Client._Arcane.SwkWebUI;
using Content.Factory.Client._Arcane.Filters;
// Arcane-End

namespace Content.Factory.Client.Filters.UI;

public sealed class MobFilterBUI(EntityUid uid, Enum key) : BoundUserInterface(uid, key)
{
    private MobFilterWindow? _window;

    protected override void Open()
    {
        base.Open();

        // Arcane-Start
        if (SwkWebUiSupport.IsSwkEnabled() && EntMan.TryGetComponent<MobFilterComponent>(Owner, out var filter))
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
            ? this.CreateFallbackWindow<MobFilterWindow>()
            : this.CreateWindow<MobFilterWindow>();
        // Arcane-Edit-End
        if (EntMan.TryGetComponent<MobFilterComponent>(Owner, out var comp))
            _window.SelectValues(comp.States);
        _window.OnToggle += state => SendPredictedMessage(new MobFilterToggleMessage(state));
    }
}
