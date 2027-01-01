using System.Linq;
using System.Numerics;
using Content.Shared.Lathe;
using Content.Shared.Research.Prototypes;
using Robust.Client.Graphics;
using Robust.Client.Input;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Input;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.Client.Lathe.UI;

public sealed partial class LatheMenu
{
    // Only the concrete fishing bench opts in. This client assembly cannot depend on
    // Arcane.Shared's server-only FishingWorkbench marker; no new network schema is needed.
    private const string FishingWorkbenchPrototype = "ArcaneFishingWorkbench";
    private bool _fishingKeyboard;
    private Button? _fishingAssemblyButton;
    private RichTextLabel? _fishingMudwaterCatalogue;
    internal event Action<Control, bool>? FishingAssemblyRequested;
    internal bool HasFishingAssemblyAction => _fishingAssemblyButton != null;
    private BaseButton? _fishingCloseButton;
    private (ProtoId<LatheRecipePrototype> Recipe, int Requested, int Printed)[] _fishingQueue = [];
    private ProtoId<LatheRecipePrototype>? _fishingCurrent;
    private ulong? _confirmedRecipeRevision;

    private bool TryGetFishingBatchQuantity(out int amount)
        => int.TryParse(AmountLineEdit.Text, out amount)
            && amount >= 1 && amount <= FishingWorkbenchBatchLimits.MaximumQuantity;

    private static string FishingBatchRangeText()
        => Loc.GetString("fishing-workbench-batch-range", ("maximum", FishingWorkbenchBatchLimits.MaximumQuantity));

    private void RememberRecipeMaterials(ulong? revision)
        => _confirmedRecipeRevision = revision;

    private void RefreshRecipeMaterials()
    {
        if (!VisibleInTree)
            return;

        // The native queue BUI and networked MaterialStorageComponent need not
        // be applied in the same order. Only refresh on changes to the exact
        // confirmed effective materials, including pending vs actual zero.
        if (MaterialsList.ConfirmedRevision == _confirmedRecipeRevision)
            return;

        PopulateRecipes(); // Preserves the existing fishing logical recipe focus or returns to search.
    }

    private void EnableFishingKeyboard(EntityUid uid)
    {
        if (_fishingKeyboard || !_entityManager.TryGetComponent(uid, out MetaDataComponent? metadata) ||
            metadata.EntityPrototype?.ID != FishingWorkbenchPrototype)
            return;

        _fishingKeyboard = true;
        // Created only for the opted-in bench; unrelated lathes retain their original control tree.
        _fishingAssemblyButton = new Button
        {
            Name = "FishingAssemblyButton",
            Text = Loc.GetString("fishing-depot-assembly-verb"),
            MinHeight = 28,
        };
        FishingRecipeColumn.AddChild(_fishingAssemblyButton);
        _fishingAssemblyButton.SetPositionInParent(0);
        _fishingMudwaterCatalogue = new RichTextLabel
        {
            Name = "FishingMudwaterCatalogue",
            HorizontalExpand = true,
            MouseFilter = MouseFilterMode.Ignore,
            Visible = false, // Wait for the real server catalogue, not the initial empty list.
        };
        FishingRecipeColumn.AddChild(_fishingMudwaterCatalogue);
        _fishingMudwaterCatalogue.SetPositionInParent(1);
        var assembly = _fishingAssemblyButton;
        assembly.OnPressed += _ => FishingAssemblyRequested?.Invoke(assembly, false);
        WireFishingRowAction(assembly, () => FishingAssemblyRequested?.Invoke(assembly, true));
        AmountLineEdit.PlaceHolder = FishingBatchRangeText();
        AmountLineEdit.ToolTip = FishingBatchRangeText();
        WireFishingNavigation(SearchBar);
        WireFishingNavigation(AmountLineEdit);

        // A keyboard selector changes the real native category. Opening the mouse-only
        // option popup with Enter would strand keyboard users.
        WireFishingAction(FilterOption, _ => StepFishingCategory(1));
        FilterOption.ToolTip = Loc.GetString("fishing-workbench-keyboard-category");
        FilterOption.Disabled = FilterOption.ItemCount <= 1;

        WireFishingAction(ServerListButton, args =>
            OnServerListButtonPressed?.Invoke(new BaseButton.ButtonEventArgs(ServerListButton, args)));
        WireFishingRowAction(ResetQueueList, () => OnResetQueueList?.Invoke());
        WireFishingRowAction(DeleteFabricating, () => DeleteFabricatingAction?.Invoke());
        WireFishingRowAction(MiningPointsClaimButton, () => OnClaimMiningPoints?.Invoke());
        WireFishingRowAction(HelpButton, Help);
        _fishingCloseButton = FindControl<TextureButton>("CloseButton");
        WireFishingRowAction(_fishingCloseButton, Close);
        ResetQueueList.Disabled = QueueList.ChildCount == 0;
        EnableFishingAdaptiveLayout();
        FocusFishingSafeControl();
    }

    // Presentation only: count the actual server recipe list, never the material/search filter,
    // station membership, a generic technology disk, or the client's possible recipe prototypes.
    internal void UpdateFishingResearchCatalogue()
    {
        if (_fishingMudwaterCatalogue is not { } status)
            return;

        var family = FishingWorkbenchResearchCatalogue.MudwaterRecipes;
        var available = family.Count(id => Recipes.Any(recipe => recipe.Id == id));
        status.SetMessage(Loc.GetString("fishing-research-catalogue", ("available", available), ("total", family.Count)));
        status.Visible = true;
    }

    private void WireFishingRowAction(BaseButton button, Action activate)
        => WireFishingAction(button, _ => activate());

    private void WireFishingAction(BaseButton button, Action<GUIBoundKeyEventArgs> activate)
    {
        button.CanKeyboardFocus = true;
        button.KeyboardFocusOnClick = true;
        button.AddChild(new FishingFocusOutline(button));
        WireFishingNavigation(button);
        button.OnKeyBindDown += args =>
        {
            if (!button.HasKeyboardFocus() || button.Disabled || !button.VisibleInTree)
                return;
            if (button == FilterOption && (args.Function == EngineKeyFunctions.TextCursorUp ||
                                           args.Function == EngineKeyFunctions.TextCursorDown))
            {
                args.Handle();
                StepFishingCategory(args.Function == EngineKeyFunctions.TextCursorUp ? -1 : 1);
            }
            else if (args.Function == EngineKeyFunctions.TextSubmit)
            {
                // Use the existing native callback once, without simulating a mouse event.
                args.Handle();
                activate(args);
            }
        };
    }

    private void WireFishingNavigation(Control control)
    {
        control.OnKeyBindDown += args =>
        {
            if (!control.HasKeyboardFocus())
                return;
            var direction = args.Function == EngineKeyFunctions.GuiTabNavigatePrev ? -1
                : args.Function == EngineKeyFunctions.GuiTabNavigateNext ? 1
                : args.Function == EngineKeyFunctions.TextTabComplete
                    ? IoCManager.Resolve<IInputManager>().IsKeyDown(Keyboard.Key.Shift) ? -1 : 1
                    : 0;
            if (direction == 0)
                return;

            // Both the text Tab binding and the explicit GUI bindings exist in the engine.
            // Mark this physical binding handled so it cannot step a second time.
            args.Handle();
            StepFishingFocus(control, direction);
        };
    }

    private void StepFishingCategory(int direction)
    {
        var count = FilterOption.ItemCount;
        if (count < 2)
            return;
        var index = -1;
        for (var i = 0; i < count; i++)
            if (FilterOption.GetItemId(i) == FilterOption.SelectedId)
                index = i;
        if (index < 0)
            index = direction > 0 ? count - 1 : 0;
        for (var i = 0; i < count; i++)
        {
            index = (index + direction + count) % count;
            if (FilterOption.IsItemDisabled(index))
                continue;
            OnItemSelected(new OptionButton.ItemSelectedEventArgs(FilterOption.GetItemId(index), FilterOption));
            return;
        }
    }

    private IEnumerable<Control> FishingFocusOrder()
    {
        // Compact tabs are ordinary native focus targets; the visibility filter below
        // prevents traversing any disabled or hidden page controls.
        if (_fishingCompactMode)
            foreach (var tab in _fishingPageButtons)
                yield return tab;
        if (_fishingAssemblyButton != null)
            yield return _fishingAssemblyButton;
        yield return SearchBar;
        yield return FilterOption;
        // Quantity before the recipe actions so the player never needs a mouse to set it.
        yield return AmountLineEdit;
        foreach (var row in RecipeList.Children.OfType<RecipeControl>())
            yield return row.FishingKeyboardButton;
        yield return ServerListButton;
        yield return DeleteFabricating;
        foreach (var row in QueueList.Children.OfType<QueuedRecipeControl>())
            foreach (var button in row.FishingKeyboardButtons)
                yield return button;
        yield return ResetQueueList;
        yield return MiningPointsClaimButton;
        yield return HelpButton;
        if (_fishingCloseButton != null)
            yield return _fishingCloseButton;
    }

    private static bool CanFishingFocus(Control? control)
        => control is { VisibleInTree: true, CanKeyboardFocus: true } && control is not BaseButton { Disabled: true };

    private void StepFishingFocus(Control current, int direction)
    {
        var controls = FishingFocusOrder().Where(CanFishingFocus).ToArray();
        if (controls.Length == 0)
            return;
        var index = Array.IndexOf(controls, current);
        var next = index < 0 ? (direction > 0 ? 0 : controls.Length - 1)
            : (index + direction + controls.Length) % controls.Length;
        FocusFishingControl(controls[next]);
    }

    private void FocusFishingControl(Control control)
    {
        if (!CanFishingFocus(control))
            return;
        control.GrabKeyboardFocus();
        for (var parent = control.Parent; parent != null; parent = parent.Parent)
        {
            if (parent is not ScrollContainer { VScrollEnabled: true } scroll ||
                scroll.Height <= 0 || control.Height <= 0)
                continue;
            var y = control.GlobalPosition.Y - scroll.GlobalPosition.Y;
            if (y < 0)
                scroll.VScrollTarget = scroll.VScroll + y;
            else if (y + control.Height > scroll.Height)
                scroll.VScrollTarget = scroll.VScroll + y + control.Height - scroll.Height;
        }
    }

    private static bool IsInside(Control? control, Control parent)
    {
        for (; control != null; control = control.Parent)
            if (control == parent)
                return true;
        return false;
    }

    private ProtoId<LatheRecipePrototype>? CaptureFishingRecipeFocus()
        => _fishingKeyboard
            ? RecipeList.Children.OfType<RecipeControl>().FirstOrDefault(row => row.FishingKeyboardButton.HasKeyboardFocus())?.RecipeId
            : null;

    private void RestoreFishingRecipeFocus(ProtoId<LatheRecipePrototype>? prior)
    {
        if (prior is not { } recipe ||
            UserInterfaceManager.KeyboardFocused is { } current && !IsInside(current, RecipeList))
            return;

        // Native list recycling can otherwise leave Enter on a different recipe after a
        // material/research/search update. Preserve logical identity, not a row index.
        var button = RecipeList.Children.OfType<RecipeControl>()
            .FirstOrDefault(row => row.RecipeId == recipe && CanFishingFocus(row.FishingKeyboardButton))
            ?.FishingKeyboardButton;
        FocusFishingControl(button ?? (Control) SearchBar);
    }

    private bool CaptureFishingQueueChange(IReadOnlyCollection<LatheRecipeBatch> queue)
    {
        if (!_fishingKeyboard)
            return false;

        var next = queue.Select(row => (row.Recipe, row.ItemsRequested, row.ItemsPrinted)).ToArray();
        var changed = !_fishingQueue.SequenceEqual(next);
        _fishingQueue = next;
        // The native wire queue exposes only mutable indices, not stable IDs. Do not retain
        // focus on a different destructive action if a batch moved, completed or disappeared.
        return changed && (IsInside(UserInterfaceManager.KeyboardFocused, QueueList) ||
                           DeleteFabricating.HasKeyboardFocus() || ResetQueueList.HasKeyboardFocus());
    }

    private void UpdateFishingQueueFocus(int count, bool reset)
    {
        foreach (var row in QueueList.Children.OfType<QueuedRecipeControl>())
            row.UpdateFishingKeyboardBounds(count);
        ResetQueueList.Disabled = count == 0;
        if (reset && (UserInterfaceManager.KeyboardFocused == null ||
                      IsInside(UserInterfaceManager.KeyboardFocused, this)))
            FocusFishingSafeControl();
    }

    private void UpdateFishingCurrentFocus(ProtoId<LatheRecipePrototype>? current)
    {
        if (!_fishingKeyboard)
            return;
        if (_fishingCurrent != current && DeleteFabricating.HasKeyboardFocus())
            FocusFishingSafeControl();
        _fishingCurrent = current;
    }

    /// <summary>
    /// Draws a high-contrast, non-interactive focus indicator over the real native button,
    /// without changing its theme, desired size, contents or hit testing.
    /// </summary>
    private sealed class FishingFocusOutline : Control
    {
        private readonly BaseButton _owner;

        public FishingFocusOutline(BaseButton owner)
        {
            _owner = owner;
            MouseFilter = MouseFilterMode.Ignore;
        }

        protected override void Draw(DrawingHandleScreen handle)
        {
            base.Draw(handle);
            if (!_owner.HasKeyboardFocus() || PixelSize.X < 5 || PixelSize.Y < 5)
                return;
            var size = (Vector2) PixelSize;
            handle.DrawRect(UIBox2.FromDimensions(Vector2.Zero, size), Color.Black, false);
            handle.DrawRect(UIBox2.FromDimensions(Vector2.One, size - 2 * Vector2.One), Color.White, false);
        }
    }
}
