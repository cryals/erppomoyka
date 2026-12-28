// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Factory.Shared.Filters;

// Arcane-Start
using Content.Client._Arcane.SwkWebUI;
using Content.Factory.Client._Arcane.Filters;
// Arcane-End

namespace Content.Factory.Client.Filters.UI;

public sealed class MaterialFilterBUI(EntityUid uid, Enum key) : BoundUserInterface(uid, key)
{
    private MaterialFilterWindow? _window;

    protected override void Open()
    {
        base.Open();

        if (!EntMan.TryGetComponent<MaterialFilterComponent>(Owner, out var comp))
            return;

        // Arcane-Start
        if (SwkWebUiSupport.IsSwkEnabled())
        {
            SwkFilterWindow.OpenFor(this, () => OpenLegacy(comp, true)).ShowFilter(comp);
            return;
        }

        OpenLegacy(comp);
    }

    private void OpenLegacy(MaterialFilterComponent comp, bool fallback = false)
    {
        // Arcane-End
        // Arcane-Edit-Start
        _window = fallback
            ? this.CreateFallbackWindow<MaterialFilterWindow>()
            : this.CreateWindow<MaterialFilterWindow>();
        // Arcane-Edit-End
        _window.SetComp(comp);
        _window.OnInvert += () => SendPredictedMessage(new MaterialFilterInvertMessage());
        _window.OnToggle += material => SendPredictedMessage(new MaterialFilterToggleMessage(material));
    }
}
