using Content.Client.Cargo.UI;
using Content.Shared.Cargo.Components;
using JetBrains.Annotations;
using Robust.Client.UserInterface;
// Arcane-Start
using Content.Client._Arcane.SwkWebUI;
using Content.Client._Arcane.SwkWebUI.Windows;
// Arcane-End

namespace Content.Client.Cargo.BUI;

[UsedImplicitly]
public sealed class CargoBountyConsoleBoundUserInterface : BoundUserInterface
{
    [ViewVariables]
    private CargoBountyMenu? _menu;

    public CargoBountyConsoleBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey)
    {
    }

    protected override void Open()
    {
        base.Open();

        // Arcane-Start
        if (SwkWebUiSupport.IsSwkEnabled())
        {
            _swk = this.OpenSwk<SwkBountyWindow>(() => OpenLegacy(true));
            _swk.Print += id => SendMessage(new BountyPrintLabelMessage(id));
            _swk.Skip += id => SendMessage(new BountySkipMessage(id));
            Refresh();
            return;
        }

        OpenLegacy();
    }

    private SwkBountyWindow? _swk;
    private CargoBountyConsoleState? _latest;

    private void OpenLegacy(bool fallback = false)
    {
        _swk = null;
        // Arcane-End
        _menu = fallback ? this.CreateFallbackWindow<CargoBountyMenu>() : this.CreateWindow<CargoBountyMenu>(); // Arcane-Edit: CreateWindow > fallback-aware creation
        Refresh(); // Arcane

        _menu.OnLabelButtonPressed += id =>
        {
            SendMessage(new BountyPrintLabelMessage(id));
        };

        _menu.OnSkipButtonPressed += id =>
        {
            SendMessage(new BountySkipMessage(id));
        };
    }

    protected override void UpdateState(BoundUserInterfaceState message)
    {
        base.UpdateState(message);

        if (message is not CargoBountyConsoleState state)
            return;

        // Arcane-Start
        _latest = state;
        Refresh();
    }

    private void Refresh()
    {
        if (_latest is not { } state)
            return;
        if (_swk != null)
        {
            _swk.ShowBounties(state);
            return;
        }
        // Arcane-End
        _menu?.UpdateEntries(state.Bounties, state.History, state.UntilNextSkip);
    }
}
