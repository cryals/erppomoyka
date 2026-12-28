using Content.Shared.CCVar;
using Content.Shared.Chat;
using Content.Shared.NukeOps;
using JetBrains.Annotations;
using Robust.Client.UserInterface;
using Robust.Shared.Configuration;
// Arcane-Start
using Content.Client._Arcane.SwkWebUI;
using Content.Client._Arcane.SwkWebUI.Windows;
// Arcane-End

namespace Content.Client.NukeOps;

[UsedImplicitly]
public sealed partial class WarDeclaratorBoundUserInterface : BoundUserInterface
{
    [Dependency] private IConfigurationManager _cfg = default!;

    [ViewVariables]
    private WarDeclaratorWindow? _window;

    public WarDeclaratorBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey) {}

    protected override void Open()
    {
        base.Open();

        // Arcane-Start
        if (SwkWebUiSupport.IsSwkEnabled())
        {
            _swk = this.OpenSwk<SwkWarDeclaratorWindow>(() => OpenLegacy(true));
            _swk.OnActivated += OnWarDeclaratorActivated;
            _swk.Update(_latest);
            return;
        }

        OpenLegacy();
    }

    private SwkWarDeclaratorWindow? _swk;
    private WarDeclaratorBoundUserInterfaceState? _latest;

    private void OpenLegacy(bool fallback = false)
    {
        _swk = null;
        // Arcane-End
        _window = fallback ? this.CreateFallbackWindow<WarDeclaratorWindow>() : this.CreateWindow<WarDeclaratorWindow>(); // Arcane-Edit: CreateWindow > fallback-aware creation
        _window.OnActivated += OnWarDeclaratorActivated;
        // Arcane-Start
        if (_latest != null)
            _window.UpdateState(_latest);
        // Arcane-End
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);
        if (state is not WarDeclaratorBoundUserInterfaceState cast || cast.Status == null) // Arcane-Edit: legacy window guard > state guard
            return;

        // Arcane-Start
        _latest = cast;
        _swk?.Update(cast);
        // Arcane-End
        _window?.UpdateState(cast);
    }

    private void OnWarDeclaratorActivated(string message)
    {
        var maxLength = _cfg.GetCVar(CCVars.ChatMaxAnnouncementLength);
        var msg = SharedChatSystem.SanitizeAnnouncement(message, maxLength);
        SendMessage(new WarDeclaratorActivateMessage(msg));
    }
}
