// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Client.Lathe.UI;
using Content.Client.UserInterface.Controls;
using Content.Goobstation.Shared.ListViewSelector;
using JetBrains.Annotations;
// Arcane-Start
using Content.Client._Arcane.SwkWebUI;
using Content.Client._Arcane.SwkWebUI.Windows;
// Arcane-End

// ReSharper disable InconsistentNaming

namespace Content.Goobstation.Client.ListViewSelector;

[UsedImplicitly]
public sealed partial class ListViewSelectorBUI(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    [Dependency] private IPrototypeManager _proto = default!;

    // Arcane-Edit-Start
    private FancyWindow? _window;
    private SwkChoiceWindow? _swk;
    private ListViewSelectorState? _latest;
    // Arcane-Edit-End
    private BoxContainer? _itemsContainer;
    private Dictionary<string, object> _metaData = new();

    protected override void Open()
    {
        base.Open();

        // Arcane-Start
        if (SwkWebUiSupport.IsSwkEnabled())
        {
            _swk = this.OpenSwk<SwkChoiceWindow>(OpenLegacy);
            _swk.Title = "List selector";
            _swk.OnChoice += value =>
            {
                if (_latest == null || !int.TryParse(value, out var index) || index < 0 || index >= _latest.Items.Count)
                    return;
                SendPredictedMessage(new ListViewItemSelectedMessage(_latest.Items[index], index, _metaData));
                Close();
            };
            Refresh();
            return;
        }

        OpenLegacy();
    }

    private void OpenLegacy()
    {
        _swk = null;
        // Arcane-End
        _window = FormWindow();
        _window.OnClose += Close;
        _window.OpenCentered();
        Refresh(); // Arcane
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);
        if (state is not ListViewSelectorState listViewSelectorState)
            return;

        _latest = listViewSelectorState; // Arcane-Edit: immediate population > cache selector state
        _metaData = listViewSelectorState.MetaData;
        // Arcane-Start
        Refresh();
    }

    private void Refresh()
    {
        if (_latest == null)
            return;
        if (_swk == null)
        {
            PopulateWindow(_latest.Items);
            return;
        }

        var entries = new List<SwkChoiceWindow.Entry>();
        foreach (var item in _latest.Items)
        {
            _proto.TryIndex(item.Id, out var proto);
            entries.Add(new SwkChoiceWindow.Entry(entries.Count.ToString(),
                proto?.Name ?? item.Name, proto?.Description ?? item.Description));
        }
        _swk.SetEntries(entries);
        // Arcane-End
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);

        if (disposing)
            _window?.Close(); // Arcane-Edit: Close > null-safe Close
    }

    private FancyWindow FormWindow()
    {
        var window = new FancyWindow
        {
            HorizontalExpand = true,
            VerticalExpand = true,
            MinWidth = 350,
            MinHeight = 400,
            Title = "List selector"
        };

        var scrollContainer = new ScrollContainer
        {
            HorizontalExpand = true,
            VerticalExpand = true
        };

        var itemsContainer = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical
        };

        scrollContainer.AddChild(itemsContainer);
        window.AddChild(scrollContainer);

        _itemsContainer = itemsContainer;

        return window;
    }

    private void PopulateWindow(List<ListViewSelectorEntry> items)
    {
        if (_itemsContainer is null)
            return;

        _itemsContainer.Children.Clear();

        foreach (var item in items)
        {
            var itemName = item.Name;
            var itemDesc = item.Description;
            if (_proto.TryIndex(item.Id, out var proto))
            {
                itemName = proto.Name;
                itemDesc = proto.Description;
            }

            var button = new Button
            {
                Text = itemName,
            };

            if (!string.IsNullOrEmpty(itemDesc))
                button.TooltipSupplier = _ => new RecipeTooltip(itemDesc);

            button.OnButtonUp += _ =>
            {
                var msg = new ListViewItemSelectedMessage(item, items.IndexOf(item), _metaData);
                SendPredictedMessage(msg);
                Close();
            };

            _itemsContainer.AddChild(button);
        }
    }
}
