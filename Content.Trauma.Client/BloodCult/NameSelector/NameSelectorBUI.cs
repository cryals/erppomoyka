// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Trauma.Shared.BloodCult.UI;

// Arcane-Start
using Content.Client._Arcane.SwkWebUI;
using Content.Client._Arcane.SwkWebUI.Windows;
// Arcane-End

namespace Content.Trauma.Client.BloodCult.NameSelector;

public sealed class NameSelectorBUI : BoundUserInterface
{
    public NameSelectorBUI(EntityUid owner, Enum key) : base(owner, key)
    {
        // Arcane-Start
        if (SwkWebUiSupport.IsSwkEnabled())
        {
            var window = this.OpenSwk<SwkFieldWindow>(() => OpenLegacy(true));
            window.Configure(
                Loc.GetString("name-selector-title"),
                string.Empty,
                submit: Loc.GetString("name-selector-accept-button"));
            window.OnValue += name =>
            {
                SendPredictedMessage(new NameSelectedMessage(name));
                Close();
            };
            return;
        }

        OpenLegacy();
    }

    private void OpenLegacy(bool fallback = false)
    {
        // Arcane-End
        // Arcane-Edit-Start
        var window = fallback
            ? this.CreateFallbackWindow<NameSelectorWindow>()
            : this.CreateWindow<NameSelectorWindow>();
        // Arcane-Edit-End
        window.OnSelected += name =>
        {
            SendPredictedMessage(new NameSelectedMessage(name));
            Close();
        };
    }
}
