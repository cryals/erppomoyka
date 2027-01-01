using System.Linq;
using System.Numerics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Maths;
using Robust.Shared.Utility;

namespace Content.Client.Lathe.UI;

public sealed partial class LatheMenu
{
    private enum FishingCompactPage : byte
    {
        Recipes,
        Queue,
        Materials,
    }

    private sealed record FishingMovedControl(Control Control, Control Parent, int Index);

    private bool _fishingCompactMode;
    private Control? _fishingResizeParent;
    private Control? _fishingOriginalContent;
    private Control? _fishingOriginalCurrentPanel;
    private BoxContainer? _fishingCompactRoot;
    private Control[] _fishingPages = [];
    private Button[] _fishingPageButtons = [];
    private FishingCompactPage _fishingPage;
    private readonly List<FishingMovedControl> _fishingMoved = new();
    private Thickness _fishingDisplayMargin;
    private HAlignment _fishingDisplayAlignment;
    private float _fishingAmountMinWidth;
    private RichTextLabel? _fishingCompactCurrentName;
    private RichTextLabel? _fishingEmptyRecipes;
    private RichTextLabel? _fishingEmptyQueue;
    private Vector2? _fishingLastViewport;
    private Vector2? _fishingLastRequest;
    private bool _fishingFitPending;

    private void EnableFishingAdaptiveLayout()
    {
        if (!_fishingKeyboard || Parent is not { } parent || _fishingResizeParent != null)
            return;

        _fishingResizeParent = parent;
        parent.OnResized += FishingViewportChanged;
        FishingViewportChanged();
    }

    protected override void UIScaleChanged()
    {
        base.UIScaleChanged();
        if (_fishingKeyboard)
            FishingViewportChanged();
    }

    protected override void ExitedTree()
    {
        if (_fishingResizeParent is { } parent)
            parent.OnResized -= FishingViewportChanged;
        _fishingResizeParent = null;
        _fishingFitPending = false;
        base.ExitedTree();
    }

    private void FishingViewportChanged()
    {
        _fishingFitPending = true;
        UpdateFishingAdaptiveLayout();
        // BaseWindow can relocate using the previous size in the parent arrange pass.
        _fishingFitPending = true;
    }

    private Vector2? FishingViewport()
    {
        if (Root is not WindowRoot root || root.UIScale <= 0)
            return null;
        var viewport = root.Window.RenderTarget.Size / root.UIScale;
        return viewport.X > 0 && viewport.Y > 0 ? viewport : null;
    }

    private void UpdateFishingAdaptiveLayout()
    {
        if (!_fishingKeyboard || Parent != _fishingResizeParent ||
            FishingViewport() is not { } viewport)
            return;

        var available = Vector2.Max(viewport - new Vector2(18), Vector2.One);
        var desired = Vector2.Min(SetSize, available);
        // Hysteresis preserves a stable page/scroll layout during a typical window resize.
        // On 1152x620 at 175%, the actual logical height (~354) mandates the compact layout.
        var compact = desired.X <= (_fishingCompactMode ? 720 : 680) ||
                      desired.Y <= (_fishingCompactMode ? 480 : 460);
        if (compact != _fishingCompactMode &&
            !IsInside(UserInterfaceManager.ControlFocused, this))
        {
            if (compact)
                EnterFishingCompact();
            else
                ExitFishingCompact();
            _fishingFitPending = true;
        }

        if (!_fishingFitPending && _fishingLastViewport == viewport && _fishingLastRequest == SetSize)
            return;
        _fishingFitPending = false;
        _fishingLastViewport = viewport;
        _fishingLastRequest = SetSize;

        var minimum = Vector2.Min(_fishingCompactMode ? new Vector2(350, 240) : new Vector2(550, 450), available);
        if (MinSize != minimum)
            MinSize = minimum;
        if (MaxSize != available)
            MaxSize = available;

        // Constrain the actual native window, keeping the desktop request intact for scale
        // changes. The same saved-anchor clamp is used by the proven assembly editor.
        var fitted = Vector2.Clamp(SetSize, minimum, available);
        Measure(viewport);
        var left = GetValue<float>(LayoutContainer.MarginLeftProperty);
        var top = GetValue<float>(LayoutContainer.MarginTopProperty);
        var position = Vector2.Clamp(new Vector2(left, top), Vector2.Zero, Vector2.Max(viewport - fitted, Vector2.Zero));
        if (left != position.X)
            LayoutContainer.SetMarginLeft(this, position.X);
        if (top != position.Y)
            LayoutContainer.SetMarginTop(this, position.Y);
        if (GetValue<float>(LayoutContainer.MarginRightProperty) != position.X)
            LayoutContainer.SetMarginRight(this, position.X);
        if (GetValue<float>(LayoutContainer.MarginBottomProperty) != position.Y)
            LayoutContainer.SetMarginBottom(this, position.Y);
    }

    private void EnterFishingCompact()
    {
        var oldFocus = UserInterfaceManager.KeyboardFocused;
        var ownedFocus = IsInside(oldFocus, this);
        var previousPage = IsInside(oldFocus, QueueList) || IsInside(oldFocus, FabricatingContainer) ||
                           oldFocus == ResetQueueList ? FishingCompactPage.Queue
            : IsInside(oldFocus, MaterialsList) || IsInside(oldFocus, MiningPointsContainer)
                ? FishingCompactPage.Materials : FishingCompactPage.Recipes;

        _fishingOriginalContent = ContentsContainer.Children.Single();
        _fishingOriginalCurrentPanel = FabricatingContainer.Children.Single();
        _fishingDisplayMargin = FabricatingDisplayContainer.Margin;
        _fishingDisplayAlignment = FabricatingDisplayContainer.HorizontalAlignment;
        _fishingAmountMinWidth = AmountLineEdit.MinWidth;

        // Capture every native parent and original index BEFORE removing any sibling.
        // The existing controls retain their native state, events and named references;
        // the compact layout is presentation only, never a second production path.
        var moving = new Control[]
        {
            _fishingAssemblyButton!, _fishingMudwaterCatalogue!, SearchBar, FilterOption, AmountLineEdit, RecipeCount, RecipeList, ServerListButton,
            ResetQueueList, FabricatingContainer, QueueList, MaterialsList, MiningPointsContainer,
            FabricatingDisplayContainer, DeleteFabricating,
        };
        _fishingMoved.Clear();
        foreach (var control in moving)
            _fishingMoved.Add(new FishingMovedControl(control, control.Parent ??
                throw new InvalidOperationException("Native lathe control has no parent."), control.GetPositionInParent()));
        foreach (var control in moving)
            control.Orphan();

        _fishingOriginalContent.Visible = false;
        _fishingOriginalCurrentPanel.Visible = false;
        _fishingCompactMode = true;
        foreach (var row in QueueList.Children.OfType<QueuedRecipeControl>())
            row.SetFishingCompactLayout(true);

        var root = FishingStack(6);
        root.Margin = new Thickness(6);
        _fishingCompactRoot = root;
        var tabs = FishingWrap();
        _fishingPageButtons = new Button[3];
        foreach (var page in Enum.GetValues<FishingCompactPage>())
        {
            var key = page switch
            {
                FishingCompactPage.Recipes => "fishing-workbench-native-tab-recipes",
                FishingCompactPage.Queue => "fishing-workbench-native-tab-queue",
                _ => "fishing-workbench-native-tab-materials",
            };
            var button = new Button { Text = Loc.GetString(key), ToggleMode = true, MinHeight = 28 };
            button.OnPressed += _ => ShowFishingPage(page);
            WireFishingRowAction(button, () => ShowFishingPage(page));
            _fishingPageButtons[(int) page] = button;
            tabs.AddChild(button);
        }
        // Keep the same action reachable on every compact page; restore its original placement on resize.
        tabs.AddChild(_fishingAssemblyButton!);
        root.AddChild(tabs);

        var recipePage = FishingStack(5);
        recipePage.AddChild(_fishingMudwaterCatalogue!);
        var search = new BoxContainer { SeparationOverride = 5, Orientation = BoxContainer.LayoutOrientation.Horizontal };
        search.AddChild(SearchBar);
        search.AddChild(FilterOption);
        recipePage.AddChild(search);
        var quantity = FishingWrap();
        quantity.AddChild(new Label { Text = Loc.GetString("lathe-menu-amount") });
        AmountLineEdit.MinWidth = Math.Max(70, _fishingAmountMinWidth);
        quantity.AddChild(AmountLineEdit);
        quantity.AddChild(RecipeCount);
        quantity.AddChild(ServerListButton);
        recipePage.AddChild(quantity);
        _fishingEmptyRecipes = FishingHint("fishing-workbench-native-empty-recipes");
        recipePage.AddChild(_fishingEmptyRecipes);
        recipePage.AddChild(FishingList(RecipeList));

        var queuePage = FishingStack(5);
        // Native SetQueueInfo still updates the same icon and NameLabel. The name is
        // mirrored as plain wrapping text in compact, avoiding the old absolute margins.
        var current = FishingStack(3);
        current.AddChild(new Label { Text = Loc.GetString("lathe-menu-fabricating-message") });
        var currentRow = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, SeparationOverride = 5 };
        FabricatingDisplayContainer.Margin = new Thickness(0);
        FabricatingDisplayContainer.HorizontalAlignment = HAlignment.Center;
        currentRow.AddChild(FabricatingDisplayContainer);
        _fishingCompactCurrentName = new RichTextLabel { HorizontalExpand = true, MouseFilter = MouseFilterMode.Ignore };
        currentRow.AddChild(_fishingCompactCurrentName);
        currentRow.AddChild(DeleteFabricating);
        current.AddChild(currentRow);
        FabricatingContainer.AddChild(new PanelContainer { HorizontalExpand = true, StyleClasses = { "PanelDeep" }, Children = { current } });
        queuePage.AddChild(FabricatingContainer);
        var queueHeader = FishingWrap();
        queueHeader.AddChild(new Label { Text = Loc.GetString("lathe-menu-queue-title") });
        queueHeader.AddChild(ResetQueueList);
        queuePage.AddChild(queueHeader);
        _fishingEmptyQueue = FishingHint("fishing-workbench-native-empty-queue");
        queuePage.AddChild(_fishingEmptyQueue);
        queuePage.AddChild(FishingList(QueueList));

        var materialPage = FishingStack(5);
        materialPage.AddChild(new Label { Text = Loc.GetString("lathe-menu-materials-title") });
        // MaterialsList is ALREADY a native ScrollContainer. Do not nest another.
        materialPage.AddChild(MaterialsList);
        materialPage.AddChild(MiningPointsContainer);

        _fishingPages = [recipePage, queuePage, materialPage];
        var pageArea = new Control { HorizontalExpand = true, VerticalExpand = true };
        foreach (var page in _fishingPages)
            pageArea.AddChild(page);
        root.AddChild(pageArea);
        ContentsContainer.AddChild(root);

        RefreshFishingCompactState();
        ShowFishingPage(previousPage, false);
        if (ownedFocus)
        {
            if (oldFocus != null && CanFishingFocus(oldFocus) && IsInside(oldFocus, this))
                FocusFishingControl(oldFocus);
            else
                FocusFishingSafeControl();
        }
    }

    private void ExitFishingCompact()
    {
        var oldFocus = UserInterfaceManager.KeyboardFocused;
        var ownedFocus = IsInside(oldFocus, this);
        foreach (var row in QueueList.Children.OfType<QueuedRecipeControl>())
            row.SetFishingCompactLayout(false);
        foreach (var moved in _fishingMoved)
            moved.Control.Orphan();
        // Remove the compact-only panel from the reused current container.
        foreach (var child in FabricatingContainer.Children.ToArray())
            if (child != _fishingOriginalCurrentPanel)
                FabricatingContainer.RemoveChild(child);

        foreach (var moved in _fishingMoved.OrderBy(m => m.Index))
        {
            moved.Parent.AddChild(moved.Control);
            moved.Control.SetPositionInParent(moved.Index);
        }
        _fishingMoved.Clear();
        FabricatingDisplayContainer.Margin = _fishingDisplayMargin;
        FabricatingDisplayContainer.HorizontalAlignment = _fishingDisplayAlignment;
        AmountLineEdit.MinWidth = _fishingAmountMinWidth;
        if (_fishingOriginalCurrentPanel != null)
            _fishingOriginalCurrentPanel.Visible = true;
        if (_fishingOriginalContent != null)
            _fishingOriginalContent.Visible = true;
        _fishingCompactRoot?.Orphan();
        _fishingCompactRoot = null;
        _fishingOriginalCurrentPanel = _fishingOriginalContent = null;
        _fishingPages = [];
        _fishingPageButtons = [];
        _fishingCompactCurrentName = _fishingEmptyRecipes = _fishingEmptyQueue = null;
        _fishingCompactMode = false;
        if (ownedFocus)
        {
            if (oldFocus != null && CanFishingFocus(oldFocus) && IsInside(oldFocus, this))
                FocusFishingControl(oldFocus);
            else
                FocusFishingSafeControl();
        }
    }

    private void ShowFishingPage(FishingCompactPage page, bool focus = true)
    {
        if (!_fishingCompactMode)
            return;
        _fishingPage = page;
        for (var i = 0; i < _fishingPages.Length; i++)
        {
            _fishingPages[i].Visible = i == (int) page;
            _fishingPageButtons[i].Pressed = i == (int) page;
        }
        if (focus)
            FocusFishingControl(_fishingPageButtons[(int) page]);
    }

    private void RefreshFishingCompactState()
    {
        if (!_fishingCompactMode)
            return;
        if (_fishingEmptyRecipes != null)
            _fishingEmptyRecipes.Visible = RecipeList.ChildCount == 0;
        if (_fishingEmptyQueue != null)
            _fishingEmptyQueue.Visible = QueueList.ChildCount == 0;
        _fishingCompactCurrentName?.SetMessage(FormattedMessage.FromUnformatted(NameLabel.Text ?? string.Empty));
    }

    private void FocusFishingSafeControl()
    {
        if (CanFishingFocus(SearchBar))
            FocusFishingControl(SearchBar);
        else if (_fishingCompactMode && _fishingPageButtons.Length > (int) _fishingPage)
            FocusFishingControl(_fishingPageButtons[(int) _fishingPage]);
    }

    private static BoxContainer FishingStack(int gap) => new()
    {
        Orientation = BoxContainer.LayoutOrientation.Vertical,
        SeparationOverride = gap,
        HorizontalExpand = true,
        VerticalExpand = true,
    };

    private static WrapContainer FishingWrap() => new()
    {
        LayoutAxis = Axis.Horizontal,
        SeparationOverride = 5,
        CrossSeparationOverride = 4,
    };

    private static ScrollContainer FishingList(Control list) => new()
    {
        HorizontalExpand = true,
        VerticalExpand = true,
        HScrollEnabled = false,
        Children = { list },
    };

    private static RichTextLabel FishingHint(string key)
    {
        var label = new RichTextLabel { MouseFilter = MouseFilterMode.Ignore };
        label.SetMessage(FormattedMessage.FromUnformatted(Loc.GetString(key)));
        return label;
    }
}
