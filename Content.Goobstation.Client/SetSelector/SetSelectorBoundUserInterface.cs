// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Goobstation.Shared.SetSelector;
// Arcane-Start
using System.Linq;
using Content.Client._Arcane.SwkWebUI;
using Content.Client._Arcane.SwkWebUI.Windows;
// Arcane-End

namespace Content.Goobstation.Client.SetSelector;

public sealed class SetSelectorBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private SetSelectorMenu? _window;

    // Arcane-Start
    private SwkChoiceWindow? _swk;
    private SetSelectorBoundUserInterfaceState? _latest;

    private void Refresh()
    {
        if (_latest is not { } current)
            return;
        if (_swk == null)
        {
            _window?.UpdateState(current);
            return;
        }

        var selected = current.Sets.Values.Count(set => set.Selected);
        _swk.Title = Loc.GetString("set-selector-window-title");
        _swk.SetEntries(current.Sets.Select(pair => new SwkChoiceWindow.Entry(
                pair.Key.ToString(), Loc.GetString(pair.Value.Name), Loc.GetString(pair.Value.Description),
                pair.Value.Sprite, pair.Value.Selected,
                Loc.GetString(pair.Value.Selected ? "set-selector-button-deselect" : "set-selector-button-select"))),
            Loc.GetString("set-selector-window-description", ("maxCount", current.MaxSelectedSets)),
            count: Loc.GetString("set-selector-window-selected",
                ("selectedCount", selected), ("maxCount", current.MaxSelectedSets)),
            approve: Loc.GetString("set-selector-window-approve-button"),
            canApprove: selected == current.MaxSelectedSets);
    }
    // Arcane-End

    protected override void Open()
    {
        base.Open();

        // Arcane-Start
        if (SwkWebUiSupport.IsSwkEnabled())
        {
            _swk = this.OpenSwk<SwkChoiceWindow>(() => OpenLegacy(true));
            _swk.SetSize = new System.Numerics.Vector2(570, 600);
            _swk.Approved += SendApprove;
            _swk.OnChoice += value =>
            {
                if (int.TryParse(value, out var index))
                    SendChangeSelected(index);
            };
            Refresh();
            return;
        }

        OpenLegacy();
    }

    private void OpenLegacy(bool fallback = false)
    {
        _swk = null;
        // Arcane-End
        _window = fallback ? this.CreateFallbackWindow<SetSelectorMenu>() : this.CreateWindow<SetSelectorMenu>(); // Arcane-Edit: CreateWindow > fallback-aware creation
        _window.OnApprove += SendApprove;
        _window.OnSetChange += SendChangeSelected;
        Refresh(); // Arcane
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);

        if (state is not SetSelectorBoundUserInterfaceState current)
            return;

        _latest = current; // Arcane
        Refresh(); // Arcane-Edit: _window?.UpdateState(current) > Refresh()
    }

    private void SendChangeSelected(int setNumber)
    {
        SendMessage(new SetSelectorChangeSetMessage(setNumber));
    }

    private void SendApprove()
    {
        SendMessage(new SetSelectorApproveMessage());
    }
}
