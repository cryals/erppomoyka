// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Goobstation.Shared.GPS;
using JetBrains.Annotations;
using Content.Client._Arcane.SwkWebUI; // Arcane

namespace Content.Goobstation.Client.GPS;

[UsedImplicitly]
public sealed class GpsBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private GpsWindow? _window;

    protected override void Open()
    {
        base.Open();

        // Arcane-Start
        if (SwkWebUiSupport.IsSwkEnabled())
        {
            _swk = this.OpenSwk<SwkGpsWindow>(() => OpenLegacy(true));
            _swk.Tracked += OnTrackedEntitySelected;
            _swk.Renamed += OnGpsNameChanged;
            _swk.Distress += OnDistressPressed;
            _swk.Visibility += OnEnabledPressed;
            UpdateWindow();
            return;
        }

        OpenLegacy();
    }

    private SwkGpsWindow? _swk;

    private void OpenLegacy(bool fallback = false)
    {
        _swk = null;
        // Arcane-End
        // Arcane-Edit-Start
        _window = fallback ? this.CreateFallbackWindow<GpsWindow>() : this.CreateWindow<GpsWindow>();
        // Arcane-Edit-End
        _window.TrackedEntitySelected += OnTrackedEntitySelected;
        _window.GpsNameChanged += OnGpsNameChanged;
        _window.DistressPressed += OnDistressPressed;
        _window.EnabledPressed += OnEnabledPressed;

        UpdateWindow();

        _window.UpdateGpsName(Owner); // Because of shitty logic i have to do that here
    }

    public void UpdateWindow()
    {
        _swk?.UpdateGps(Owner); // Arcane
        if (_window != null)
            _window.UpdateState(Owner);
    }

    private void OnTrackedEntitySelected(NetEntity? netEntity)
    {
        SendPredictedMessage(new GpsSetTrackedEntityMessage(netEntity));
    }

    private void OnGpsNameChanged(string newName)
    {
        SendPredictedMessage(new GpsSetGpsNameMessage(newName));
    }

    private void OnDistressPressed(bool distressed)
    {
        SendPredictedMessage(new GpsSetInDistressMessage(distressed));
    }

    private void OnEnabledPressed(bool enabled)
    {
        SendPredictedMessage(new GpsSetEnabledMessage(enabled));
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);

        if (disposing)
        {
            _window?.Close();
            _window = null;
        }
    }
}
