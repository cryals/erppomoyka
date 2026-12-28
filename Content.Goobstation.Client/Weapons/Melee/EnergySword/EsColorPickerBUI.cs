// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Weapons.Melee.EnergySword;
using JetBrains.Annotations;
using Content.Client._Arcane.SwkWebUI; // Arcane

namespace Content.Goobstation.Client.Weapons.Melee.EnergySword;

[UsedImplicitly]
public sealed class EsColorPickerBUI(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private EsColorPicker? _window;
    private EntityUid _prototypeView;

    protected override void Open()
    {
        base.Open();

        // Arcane-Start
        if (SwkWebUiSupport.IsSwkEnabled() &&
            EntMan.TryGetComponent<EnergySwordComponent>(Owner, out var sword) &&
            EntMan.GetComponent<MetaDataComponent>(Owner).EntityPrototype is { } prototype)
        {
            var window = this.OpenSwk<SwkSwordWindow>(() => OpenLegacy(true));
            _prototypeView = EntMan.Spawn(prototype.ID);
            window.Setup(_prototypeView, sword);
            window.Confirmed += (color, cycle) =>
            {
                SendPredictedMessage(new EsColorChangedMessage(color));
                SendPredictedMessage(new EsHackedStateChangedMessage(cycle));
            };
            return;
        }

        OpenLegacy();
    }

    private void ReleasePreview()
    {
        if (_prototypeView.IsValid() && !EntMan.Deleted(_prototypeView))
            EntMan.DeleteEntity(_prototypeView);
        _prototypeView = EntityUid.Invalid;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            ReleasePreview();
        base.Dispose(disposing);
    }

    private void OpenLegacy(bool fallback = false)
    {
        ReleasePreview();
        // Arcane-End
        _window = fallback ? this.CreateFallbackWindow<EsColorPicker>() : this.CreateWindow<EsColorPicker>(); // Arcane-Edit: CreateWindow > fallback-aware creation

        if (!EntMan.TryGetComponent<MetaDataComponent>(Owner, out var metadata) || metadata?.EntityPrototype?.ID is not {} proto)
            return;

        _prototypeView = EntMan.Spawn(proto);

        _window.SetEntity(_prototypeView, Owner);
        _window.SetLogoAndFlavor(_prototypeView);

        _window.OnConfirmButtonPressed += color =>
        {
            SendPredictedMessage(new EsColorChangedMessage(color));
        };
        _window.OnSecretButtonPressed += state =>
        {
            SendPredictedMessage(new EsHackedStateChangedMessage(state));
        };
    }
}
