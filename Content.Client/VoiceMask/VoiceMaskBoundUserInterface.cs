// <Trauma>
using Content.Goobstation.Common.VoiceMask;
using Content.Shared.StatusIcon;
// </Trauma>
using Content.Shared.VoiceMask;
using Robust.Client.UserInterface;
using Robust.Shared.Prototypes;

// Arcane-Start
using Content.Client._Arcane.SwkWebUI;
using Content.Client._Arcane.SwkWebUI.Windows;
// Arcane-End

namespace Content.Client.VoiceMask;

public sealed partial class VoiceMaskBoundUserInterface : BoundUserInterface
{
    [Dependency] private IPrototypeManager _protomanager = default!;

    [ViewVariables]
    private VoiceMaskNameChangeWindow? _window;

    // Arcane-Start
    private SwkVoiceMaskWindow? _swk;
    private VoiceMaskBuiState? _state;
    // Arcane-End

    public VoiceMaskBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey)
    {
    }

    protected override void Open()
    {
        base.Open();

        // Arcane-Start
        if (SwkWebUiSupport.IsSwkEnabled())
        {
            _swk = this.OpenSwk<SwkVoiceMaskWindow>(() => OpenLegacy(true));
            _swk.LoadOptions(_protomanager);
            _swk.OnNameChange += OnNameSelected;
            _swk.OnVerbChange += verb => SendMessage(new VoiceMaskChangeVerbMessage(verb));
            _swk.OnJobIconChanged += id => SendMessage(new VoiceMaskChangeJobIconMessage(id));
            _swk.OnToggle += OnToggle;
            _swk.OnAccentToggle += OnAccentToggle;
            if (_state != null)
                _swk.SetState(_state);
            return;
        }

        OpenLegacy();
    }

    private void OpenLegacy(bool fallback = false)
    {
        _swk = null;
        // Arcane-End
        // Arcane-Edit-Start
        _window = fallback
            ? this.CreateFallbackWindow<VoiceMaskNameChangeWindow>()
            : this.CreateWindow<VoiceMaskNameChangeWindow>();
        // Arcane-Edit-End
        _window.ReloadVerbs(_protomanager);
        _window.AddVerbs();

        // <Trauma>
        _window.ReloadJobIcons();
        _window.AddJobIcons();
        _window.OnJobIconChanged += id => SendMessage(new VoiceMaskChangeJobIconMessage(id));
        // </Trauma>

        _window.OnNameChange += OnNameSelected;
        _window.OnVerbChange += verb => SendMessage(new VoiceMaskChangeVerbMessage(verb));
        _window.OnToggle += OnToggle;
        _window.OnAccentToggle += OnAccentToggle;
        // Arcane-Start
        if (_state != null)
            UpdateState(_state);
        // Arcane-End
    }

    private void OnNameSelected(string name)
    {
        SendMessage(new VoiceMaskChangeNameMessage(name));
    }

    private void OnToggle()
    {
        SendMessage(new VoiceMaskToggleMessage());
    }

    private void OnAccentToggle()
    {
        SendMessage(new VoiceMaskAccentToggleMessage());
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        // Arcane-Start
        if (state is VoiceMaskBuiState current)
        {
            _state = current;
            _swk?.SetState(current);
        }
        // Arcane-End

        if (state is not VoiceMaskBuiState cast || _window == null)
        {
            return;
        }

        _window.UpdateState(cast.Name, cast.Verb, cast.Active, cast.AccentHide);
        _window.SetCurrentJobIcon(cast.JobIcon); // Trauma
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);

        _window?.Close();
        _swk?.Close(); // Arcane
    }
}
