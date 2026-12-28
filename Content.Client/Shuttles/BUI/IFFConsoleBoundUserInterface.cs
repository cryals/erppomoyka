using Content.Client.Shuttles.UI;
using Content.Shared.Shuttles.BUIStates;
using Content.Shared.Shuttles.Events;
using JetBrains.Annotations;
using Robust.Client.UserInterface;
// Arcane-Start
using Content.Client._Arcane.SwkWebUI;
using Content.Client._Arcane.SwkWebUI.Windows;
using Content.Shared.Shuttles.Components;
// Arcane-End

namespace Content.Client.Shuttles.BUI;

[UsedImplicitly]
public sealed class IFFConsoleBoundUserInterface : BoundUserInterface
{
    [ViewVariables]
    private IFFConsoleWindow? _window;

    public IFFConsoleBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey)
    {
    }

    // Arcane-Start
    private SwkSettingsWindow? _swk;
    private IFFConsoleBoundUserInterfaceState? _latest;

    private void RefreshSettings()
    {
        const IFFFlags hidden = IFFFlags.HideLabel | IFFFlags.Hide;
        var allowed = _latest != null && (_latest.AllowedFlags & hidden) != 0;
        var value = _latest != null && (_latest.Flags & hidden) == 0 ? "on" : "off";
        _swk?.Configure(Loc.GetString("iff-console-window-title"),
        [
            new("iff", Loc.GetString("iff-console-show-iff-label"), value, new Dictionary<string, string>
            {
                ["on"] = Loc.GetString("iff-console-on"),
                ["off"] = Loc.GetString("iff-console-off"),
            }, !allowed),
        ]);
    }
    // Arcane-End

    protected override void Open()
    {
        base.Open();

        // Arcane-Start
        if (SwkWebUiSupport.IsSwkEnabled())
        {
            _swk = this.OpenSwk<SwkSettingsWindow>(() => OpenLegacy(true));
            _swk.Changed += (_, value) => SendIFFMessage(value == "on");
            RefreshSettings();
            _swk.OpenCenteredLeft();
            return;
        }

        OpenLegacy();
    }

    private void OpenLegacy(bool fallback = false)
    {
        // Arcane-End
        _window = fallback ? this.CreateFallbackWindow<IFFConsoleWindow>() : this.CreateWindowCenteredLeft<IFFConsoleWindow>(); // Arcane-Edit: CreateWindowCenteredLeft > fallback-aware creation
        _window.ShowIFF += SendIFFMessage;
        // Arcane-Start
        _swk = null;
        if (_latest != null)
            _window.UpdateState(_latest);
        // Arcane-End
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);

        if (state is not IFFConsoleBoundUserInterfaceState bState)
            return;

        // Arcane-Start
        _latest = bState;
        RefreshSettings();
        // Arcane-End
        _window?.UpdateState(bState);
    }

    private void SendIFFMessage(bool obj)
    {
        SendMessage(new IFFShowIFFMessage()
        {
            Show = obj,
        });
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
