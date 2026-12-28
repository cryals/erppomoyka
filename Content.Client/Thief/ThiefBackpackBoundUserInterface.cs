using Content.Shared.Thief;
using JetBrains.Annotations;
using Robust.Client.UserInterface;
// Arcane-Start
using System.Linq;
using Content.Client._Arcane.SwkWebUI;
using Content.Client._Arcane.SwkWebUI.Windows;
// Arcane-End

namespace Content.Client.Thief;

[UsedImplicitly]
public sealed class ThiefBackpackBoundUserInterface : BoundUserInterface
{
    private ThiefBackpackMenu? _window;

    public ThiefBackpackBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey) { }

    // Arcane-Start
    private SwkChoiceWindow? _swk;
    private ThiefBackpackBoundUserInterfaceState? _latest;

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
        _swk.Title = Loc.GetString(current.ToolName);
        _swk.SetEntries(current.Sets.Select(pair => new SwkChoiceWindow.Entry(
                pair.Key.ToString(), Loc.GetString(pair.Value.Name), Loc.GetString(pair.Value.Description),
                pair.Value.Sprite, pair.Value.Selected,
                Loc.GetString(pair.Value.Selected ? "thief-backpack-button-deselect" : "thief-backpack-button-select"))),
            Loc.GetString(current.ToolDesc, ("maxCount", current.MaxSelectedSets)),
            count: Loc.GetString("thief-backpack-window-selected",
                ("selectedCount", selected), ("maxCount", current.MaxSelectedSets)),
            approve: Loc.GetString("thief-backpack-window-approve-button"),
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
        _window = fallback ? this.CreateFallbackWindow<ThiefBackpackMenu>() : this.CreateWindow<ThiefBackpackMenu>(); // Arcane-Edit: CreateWindow > fallback-aware creation
        _window.OnApprove += SendApprove;
        _window.OnSetChange += SendChangeSelected;
        Refresh(); // Arcane
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);

        if (state is not ThiefBackpackBoundUserInterfaceState current)
            return;

        _latest = current; // Arcane
        Refresh(); // Arcane-Edit: _window?.UpdateState(current) > Refresh()
    }

    public void SendChangeSelected(int setNumber)
    {
        SendMessage(new ThiefBackpackChangeSetMessage(setNumber));
    }

    public void SendApprove()
    {
        SendMessage(new ThiefBackpackApproveMessage());
    }
}
