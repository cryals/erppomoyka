// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Factory.Shared.Filters;

// Arcane-Start
using Content.Client._Arcane.SwkWebUI;
using Content.Factory.Client._Arcane.Filters;
// Arcane-End

namespace Content.Factory.Client.Filters.UI;

public sealed class LabelFilterBUI(EntityUid uid, Enum key) : BoundUserInterface(uid, key)
{
    private LabelFilterWindow? _window;

    protected override void Open()
    {
        base.Open();

        // Arcane-Start
        if (SwkWebUiSupport.IsSwkEnabled() && EntMan.TryGetComponent<LabelFilterComponent>(Owner, out var filter))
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
            ? this.CreateFallbackWindow<LabelFilterWindow>()
            : this.CreateWindow<LabelFilterWindow>();
        // Arcane-Edit-End
        _window.SetEntity(Owner);
        _window.OnSetLabel += label => SendPredictedMessage(new LabelFilterSetLabelMessage(label));
    }
}
