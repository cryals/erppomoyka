// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Trauma.Shared.Phones.Components;
// Arcane-Start
using System.Linq;
using Content.Client._Arcane.SwkWebUI;
using Content.Client._Arcane.SwkWebUI.Windows;
using Content.Trauma.Shared.Phones;
// Arcane-End

namespace Content.Trauma.Client.Phones.UI;

public sealed partial class PhoneNameChangeUI : BoundUserInterface
{
    private ChangePhoneName? _menu;

    public PhoneNameChangeUI(EntityUid owner, Enum uiKey) : base(owner, uiKey)
    {
    }

    protected override void Open()
    {
        base.Open();

        // Arcane-Start
        if (SwkWebUiSupport.IsSwkEnabled())
        {
            var window = this.OpenSwk<SwkSettingsWindow>(() => OpenLegacy(true));
            var categories = IoCManager.Resolve<IPrototypeManager>().EnumeratePrototypes<PhoneCategoryPrototype>()
                .OrderBy(category => category.Index)
                .ToDictionary(category => category.ID, category => Loc.GetString(category.Text));
            EntMan.TryGetComponent<RotaryPhoneComponent>(Owner, out var phone);
            window.Configure(Loc.GetString("phone-options"),
            [
                new("name", Loc.GetString("phone-name"), phone?.Name ?? string.Empty),
                new("category", Loc.GetString("phone-category"), phone?.Category?.Id ?? string.Empty, categories),
            ]);
            window.Changed += (key, value) =>
            {
                if (key == "name")
                    SendPredictedMessage(new PhoneNameChangedMessage(value));
                else if (key == "category")
                    SendPredictedMessage(new PhoneCategoryChangedMessage(value));
            };
            return;
        }

        OpenLegacy();
    }

    private void OpenLegacy(bool fallback = false)
    {
        // Arcane-End
        _menu = fallback ? this.CreateFallbackWindow<ChangePhoneName>() : this.CreateWindow<ChangePhoneName>(); // Arcane-Edit: CreateWindow > fallback-aware creation

        _menu.OnTextChanged += i =>
        {
            SendPredictedMessage(new PhoneNameChangedMessage(i));
        };
        _menu.OnCategoryChanged += i =>
        {
            SendPredictedMessage(new PhoneCategoryChangedMessage(i));
        };
    }
}
