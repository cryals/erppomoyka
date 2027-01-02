using System.Globalization;
using Robust.Shared.Timing;
using Robust.Shared.Map;
using Robust.Client.ResourceManagement;
using System.Linq;
using Content.Arcane.Shared.Fishing;
using Content.Arcane.Shared.Fishing.Logistics;
using Content.Client.UserInterface.Controls;
using Content.Client.Localizations;

namespace Content.Arcane.Client.Fishing.Workbench;

/// <summary>
/// Per-opener depot editor. The right-hand inspector is scoped by clicking a real rig attachment.
/// Nothing here changes an item until the server confirms the exact draft command.
/// </summary>
public sealed partial class FishingDepotWindow : FancyWindow
{
    // Same approximate world scale used by the fishing HUD.
    private const double MetresPerTile = 2.0;
    private static readonly Color Ink = Color.FromHex("#EBEFEC");
    private static readonly Color Light = Color.FromHex("#CDD8D5");
    private static readonly Color Accent = Color.FromHex("#E6C58E");
    private static readonly Color Shell = Color.FromHex("#343D43");
    private static readonly Color Edge = Color.FromHex("#697E87");
    // Reserve room for the native header, shortcuts and persistent footer before
    // allowing a compact inspector to be shrunk to less than several text lines.
    private static readonly Vector2 ReadableMinimum = new(390, 390);
    private readonly FishingDepotBoard _board = new();
    private readonly FishingDepotDragOverlay _dragOverlay = new();
    private readonly IPrototypeManager _prototypes = IoCManager.Resolve<IPrototypeManager>();
    private readonly ILocalizationManager _localizer = IoCManager.Resolve<ILocalizationManager>();
    private readonly DynamicLocalizationManager _dynamicLocalization = IoCManager.Resolve<DynamicLocalizationManager>();
    private readonly SpriteSystem _sprites = IoCManager.Resolve<IEntityManager>().System<SpriteSystem>();
    private readonly IResourceCache _previews = IoCManager.Resolve<IResourceCache>();
    private readonly Dictionary<(FishingRigSlot Slot, string Id), Texture?> _previewCache = new();
    private readonly TextureRect _installedPortrait = Portrait(94);
    private readonly TextureRect _proposedPortrait = Portrait(60);
    private readonly RichTextLabel _portraitStatus = new();
    private readonly BoxContainer _installedRow;
    private readonly BoxContainer _proposalRow;
    private readonly RichTextLabel _title = new() { Name = "FishingDepotStockTitle" };
    private readonly RichTextLabel _entryHint = new() { MouseFilter = MouseFilterMode.Ignore };
    private readonly RichTextLabel _current = new();
    private readonly FishingDepotComparisonText _currentStats = new() { Name = "FishingDepotCurrentStats" };
    private readonly FishingDepotComparisonText _estimate = new() { Name = "FishingDepotSelectedComparison", CanKeyboardFocus = false };
    private readonly FishingDepotComparisonText _comparisonExplanation = new();
    private readonly FishingDepotBoardButton _comparisonInfo;
    private bool _comparisonInfoOpen;
    private bool _revealComparisonInfoAfterLayout;
    private (ulong Draft, uint Revision, FishingRigSlot Slot, NetEntity Item)? _previewRevealAfterLayout;
    private (ulong Draft, uint Revision, FishingRigSlot Slot)? _ownedRemovalRequest;
    private (ulong Draft, uint Revision, FishingRigSlot Slot)? _replacementFocusAfterLayout;
    private readonly RichTextLabel _status = new() { Name = "FishingDepotStatus" };
    private readonly LineEdit _search = new();
    private readonly BoxContainer _entries = Stack(3);
    private readonly WrapContainer _slots = Wrapped(4);
    private readonly Dictionary<FishingRigSlot, FishingDepotBoardButton> _shortcutButtons = new();
    private readonly Dictionary<FishingRigSlot, TextureRect> _shortcutIcons = new();
    private readonly RichTextLabel _profileHint = new();
    private readonly RichTextLabel _compactCurrent = new();
    private readonly ScrollContainer _listScroll;
    private readonly BoxContainer _filters;
    private readonly FishingDepotBoardLayout _body;
    private readonly FishingDepotBoardButton _detailsDisclosure;
    private readonly FishingDepotBoardButton _filtersDisclosure;
    private bool _compactCatalogue;
    private bool _detailsOpen;
    private bool _filtersOpen;
    private readonly FishingDepotBoardButton _compatible;
    private readonly FishingDepotBoardButton _sort;
    private readonly FishingDepotBoardButton _stage;
    private readonly FishingDepotBoardButton _remove;
    private readonly FishingDepotBoardButton _cancel;
    private readonly FishingDepotBoardButton _commit;
    private readonly FishingDepotBoardButton _collect;
    private readonly FishingDepotBoardButton _refresh;
    private readonly FishingDepotBoardButton _assemblyTab;
    private readonly FishingDepotBoardButton _recipesTab;
    private readonly FishingDepotBoardButton _openRecipes;
    private readonly Control _recipesPanel;
    private readonly RichTextLabel _recipeHint = new();
    private bool _showRecipes;
    private FishingDepotSnapshot? _snapshot;
    private FishingRigSlot? _focusedSlot;
    private FishingDepotEntry? _candidate;
    private FishingDepotSortField _sortBy;
    private bool _descending = true;
    private bool _onlyCompatible = true;
    private bool _pending;
    private Control? _resizeParent;
    private bool _fitAfterLayout;
    private FishingDepotResult? _result;
    private FishingDepotCommand? _completed;

    internal event Action<FishingDepotCommand, NetEntity?, FishingRigSlot?>? Command;

    public FishingDepotWindow()
    {
        Title = Loc.GetString("fishing-depot-title");
        MinSize = ReadableMinimum;
        SetSize = new Vector2(1040, 564);
        FindControl<PanelContainer>("WindowHeader").PanelOverride = Frame(Shell);
        var headerTitle = FindControl<Label>("WindowTitle");
        headerTitle.FontColorOverride = Ink;
        headerTitle.Margin = new Thickness(5, 3, 5, 3);

        _compatible = Button("fishing-depot-compatible", () =>
        {
            _onlyCompatible = !_onlyCompatible;
            RefreshEntries();
        });
        _compatible.ToggleMode = true;
        _compatible.Pressed = true;
        _sort = Button("fishing-depot-sort-name", () =>
        {
            (_sortBy, _descending) = NextSort(_focusedSlot, _sortBy, _descending);
            RefreshEntries();
        });
        _stage = Button("fishing-depot-stage", Stage, primary: true);
        _remove = Button("fishing-depot-remove", () => Send(FishingDepotCommand.Stage, null, _focusedSlot));
        _cancel = Button("fishing-depot-cancel", () => Send(FishingDepotCommand.Cancel));
        _commit = Button("fishing-depot-commit", () => Send(FishingDepotCommand.Commit), primary: true);
        _collect = Button("fishing-depot-collect", () => Send(FishingDepotCommand.Collect, _snapshot?.ReadyOutput), primary: true);
        _refresh = Button("fishing-depot-refresh", () => Send(FishingDepotCommand.Refresh));
        _search.PlaceHolder = Loc.GetString("fishing-depot-search");
        var close = FindControl<TextureButton>("CloseButton");
        // Preserve the active theme while making the two native header icons legible.
        var rules = new List<StyleRule>();
        if (UserInterfaceManager.Stylesheet is { } theme)
            rules.AddRange(theme.Rules);
        rules.Add(StylesheetHelpers.Element<LineEdit>()
            .Pseudo(LineEdit.StylePseudoClassPlaceholder)
            .Prop("font-color", Light));
        foreach (var styleClass in new[] { StyleClassWindowCloseButton, StyleClassWindowHelpButton })
        {
            rules.Add(StylesheetHelpers.Element<TextureButton>()
                .Class(styleClass)
                .Pseudo(TextureButton.StylePseudoClassNormal)
                .Prop(StylePropertyModulateSelf, Ink));
            rules.Add(StylesheetHelpers.Element<TextureButton>()
                .Class(styleClass)
                .Pseudo(TextureButton.StylePseudoClassHover)
                .Prop(StylePropertyModulateSelf, Accent));
            rules.Add(StylesheetHelpers.Element<TextureButton>()
                .Class(styleClass)
                .Pseudo(TextureButton.StylePseudoClassPressed)
                .Prop(StylePropertyModulateSelf, Light));
        }
        var legibleChrome = new Stylesheet(rules);
        _search.Stylesheet = legibleChrome;
        close.Stylesheet = HelpButton.Stylesheet = legibleChrome;
        HelpButton.ToolTip = Loc.GetString("guide-help-verb");
        WireHeaderKeys(HelpButton, Help);
        WireHeaderKeys(close, Close);
        _search.OnTextChanged += _ => RefreshEntries();
        _search.OnKeyBindDown += args =>
        {
            if (FishingDepotBoardButton.IsTabNavigation(args.Function) &&
                FishingDepotBoardButton.StepFocus(_search, FishingDepotBoardButton.IsPreviousTab(args.Function)))
                args.Handle();
        };
        _board.AnchorActivated += SelectSlot;

        var filters = Wrapped(6);
        filters.AddChild(_compatible);
        filters.AddChild(_sort);
        _filters = Stack(4);
        _filters.AddChild(_search);
        _filters.AddChild(filters);
        _listScroll = new ScrollContainer { MinHeight = 95, VerticalExpand = true, HScrollEnabled = false };
        _listScroll.AddChild(_entries);
        _detailsDisclosure = Button("fishing-depot-compact-details", () => ToggleDisclosure(details: true));
        _filtersDisclosure = Button("fishing-depot-compact-filters", () => ToggleDisclosure(details: false));
        _detailsDisclosure.ToggleMode = _filtersDisclosure.ToggleMode = true;
        // Native plain ToolTip is measured at unbounded width. Supply an explicitly
        // wrapped, locally styled popup and the same explanation as real keyboard content.
        _detailsDisclosure.TooltipSupplier = _estimate.TooltipSupplier = BoundedTooltip;
        _comparisonInfo = Button("fishing-depot-comparison-info", () =>
        {
            _comparisonInfoOpen = !_comparisonInfoOpen;
            UpdateDisclosures(ActiveSlot());
            _revealComparisonInfoAfterLayout = _comparisonInfoOpen;
        });
        _comparisonInfo.ToggleMode = true;
        _comparisonExplanation.SetMessage(Loc.GetString("fishing-depot-comparison-help"), Light);
        var inspectorHeader = Wrapped(5);
        _title.HorizontalExpand = true;
        inspectorHeader.AddChild(_title);
        inspectorHeader.AddChild(_detailsDisclosure);
        inspectorHeader.AddChild(_filtersDisclosure);

        var pocket = Stack(6);
        pocket.Margin = new Thickness(9);
        var installedText = Stack(3);
        installedText.HorizontalExpand = true;
        installedText.Children.Add(_current);
        installedText.Children.Add(_currentStats);
        _installedRow = Horizontal(6);
        _installedRow.Children.Add(_installedPortrait);
        _installedRow.Children.Add(installedText);
        _proposalRow = Horizontal(6);
        _proposalRow.Children.Add(_proposedPortrait);
        _estimate.HorizontalExpand = true;
        _proposalRow.Children.Add(_estimate);
        pocket.Children.Add(inspectorHeader);
        pocket.Children.Add(_entryHint);
        pocket.Children.Add(_compactCurrent);
        pocket.Children.Add(_installedRow);
        pocket.Children.Add(_portraitStatus);
        // Keep the selected comparison above the independently scrollable stock. A
        // candidate must not force the player to scroll past the catalogue to see its stats.
        pocket.Children.Add(_proposalRow);
        pocket.Children.Add(_comparisonInfo);
        pocket.Children.Add(_comparisonExplanation);
        pocket.Children.Add(_filters);
        pocket.Children.Add(_listScroll);
        var pocketFrame = new PanelContainer { PanelOverride = Frame(Color.FromHex("#45575E")), Children = { pocket } };
        _body = new FishingDepotBoardLayout(_board, pocketFrame) { VerticalExpand = true };
        var footer = Stack(3);
        _status.HorizontalExpand = true;
        footer.AddChild(_status);
        var footerButtons = Wrapped(6);
        // Stage/remove/commit must stay visible when the catalogue or details scroll.
        footerButtons.AddChild(_stage);
        footerButtons.AddChild(_remove);
        footerButtons.AddChild(_refresh);
        footerButtons.AddChild(_cancel);
        footerButtons.AddChild(_commit);
        footerButtons.AddChild(_collect);
        footer.AddChild(footerButtons);
        var wrap = Stack(5);
        wrap.Margin = new Thickness(7);
        _assemblyTab = Button("fishing-depot-tab-assembly", () => SwitchTab(false));
        _recipesTab = Button("fishing-depot-tab-recipes", () => SwitchTab(true));
        _assemblyTab.ToggleMode = _recipesTab.ToggleMode = true;
        var tabs = Horizontal(6);
        tabs.Children.Add(_assemblyTab);
        tabs.Children.Add(_recipesTab);
        wrap.Children.Add(tabs);
        foreach (var slot in Enum.GetValues<FishingRigSlot>())
        {
            var label = ShortSlotName(slot);
            var button = new FishingDepotBoardButton
            {
                Text = label,
                ToolTip = SlotName(slot),
                TooltipSupplier = BoundedTooltip,
                MinHeight = 28,
            };
            var icon = Portrait(20);
            var row = Horizontal(4);
            row.MouseFilter = MouseFilterMode.Ignore;
            row.Children.Add(icon);
            row.Children.Add(new Label { Text = label, FontColorOverride = Ink, MouseFilter = MouseFilterMode.Ignore });
            button.Label.Visible = false;
            button.Children.Add(row);
            button.Activated += () => SelectSlot(slot);
            WireReturnDrag(button, slot);
            _shortcutButtons.Add(slot, button);
            _shortcutIcons.Add(slot, icon);
            _slots.Children.Add(button);
        }
        wrap.Children.Add(_slots);
        wrap.Children.Add(_profileHint);

        _openRecipes = Button("fishing-depot-open-recipes", () => Send(FishingDepotCommand.OpenRecipes), primary: true);
        var recipeContents = Stack(6);
        recipeContents.Margin = new Thickness(9);
        recipeContents.Children.Add(_recipeHint);
        recipeContents.Children.Add(_openRecipes);
        _recipesPanel = new PanelContainer
        {
            PanelOverride = Frame(Color.FromHex("#45575E")),
            VerticalExpand = true,
            Children = { new ScrollContainer
            {
                HScrollEnabled = false,
                VerticalExpand = true,
                Children = { recipeContents },
            } },
        };
        var workArea = new Control { Children = { _body, _recipesPanel } };
        wrap.Children.Add(new FishingDepotFooterLayout(workArea, footer) { VerticalExpand = true });
        // PanelContainer overlays its children in the same arranged content rectangle.
        // Last child paints the ghost above both the compact catalogue and the large profile.
        ContentsContainer.AddChild(new PanelContainer { PanelOverride = Frame(Shell), Children = { wrap, _dragOverlay } });
        Render();
    }

    // Mouse activation stays with FancyWindow. Only mapped keyboard input is handled here.
    private static void WireHeaderKeys(TextureButton button, Action activate)
    {
        button.CanKeyboardFocus = true;
        button.KeyboardFocusOnClick = true;
        button.AddChild(new HeaderFocusRing(button));
        button.OnKeyBindDown += args =>
        {
            if (!button.HasKeyboardFocus() || button.Disabled || !button.VisibleInTree)
                return;
            if (FishingDepotBoardButton.IsTabNavigation(args.Function))
            {
                if (FishingDepotBoardButton.StepFocus(button, FishingDepotBoardButton.IsPreviousTab(args.Function)))
                    args.Handle();
            }
            else if (args.Function == Robust.Shared.Input.EngineKeyFunctions.TextSubmit)
            {
                args.Handle();
                activate();
            }
        };
    }

    private sealed class HeaderFocusRing : Control
    {
        private readonly TextureButton _button;

        public HeaderFocusRing(TextureButton button)
        {
            _button = button;
            MouseFilter = MouseFilterMode.Ignore;
        }

        protected override void Draw(DrawingHandleScreen handle)
        {
            base.Draw(handle);
            if (!_button.HasKeyboardFocus() || PixelSize.X < 5 || PixelSize.Y < 5)
                return;
            var size = (Vector2) PixelSize;
            handle.DrawRect(UIBox2.FromDimensions(Vector2.Zero, size), Shell, false);
            handle.DrawRect(UIBox2.FromDimensions(Vector2.One, size - 2 * Vector2.One), Accent, false);
        }
    }

    private void SwitchTab(bool recipes)
    {
        if (CatalogueHasPointerGesture())
            return;

        if (!recipes)
            CancelRecipeReturn();
        _showRecipes = recipes;
        Render();
        (recipes ? _recipesTab : _assemblyTab).GrabKeyboardFocus();
    }

    protected override void EnteredTree()
    {
        base.EnteredTree();
        _dynamicLocalization.CultureChanged += OnLinkCultureChanged;
        if (Parent is not { } parent)
            return;

        _resizeParent = parent;
        parent.OnResized += FitAfterParentResize;
    }

    protected override void Opened()
    {
        base.Opened();
        FitWindow();
        // OpenCenteredAt uses DesiredSize immediately after Opened, before the next layout pass.
        if (ViewportSize() is { } viewport)
            Measure(viewport);
        // Opening is an explicit player action; give keyboard users a stable first target.
        _assemblyTab.GrabKeyboardFocus();
    }

    internal void RestoreCatalogueEntranceFocus()
    {
        // Only the still-current, frontmost assembly may recover focus after the correlated
        // native catalogue close. Do not select another tab, raise a window, or steal later focus.
        if (Disposed || !IsOpen || !VisibleInTree || !IsAtFront() || _showRecipes || _pending ||
            _snapshot is not { DraftId: 0 } snapshot || snapshot.Status == FishingDepotResult.Unavailable ||
            CatalogueHasPointerGesture() || !CanFocus(_assemblyTab) ||
            UserInterfaceManager.KeyboardFocused != null || UserInterfaceManager.ControlFocused != null ||
            UserInterfaceManager.ModalRoot.Children.Any(control => control.VisibleInTree))
            return;
        _assemblyTab.GrabKeyboardFocus();
    }

    protected override void ExitedTree()
    {
        CancelRecipeReturn();
        _dynamicLocalization.CultureChanged -= OnLinkCultureChanged;
        if (_resizeParent is { } parent)
            parent.OnResized -= FitAfterParentResize;
        _fitAfterLayout = false;
        _previewRevealAfterLayout = null;
        _resizeParent = null;
        base.ExitedTree();
    }

    protected override void UIScaleChanged()
    {
        base.UIScaleChanged();
        FitAfterParentResize();
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        if (_fitAfterLayout)
        {
            _fitAfterLayout = false;
            FitWindow();
        }

        UpdateCatalogueLayout();
        ObserveRecipeReturn(args.DeltaSeconds);
        FocusReplacementAfterLayout();
        RevealPreviewAfterLayout();
        if (_revealComparisonInfoAfterLayout)
        {
            if (!_comparisonExplanation.VisibleInTree)
                _revealComparisonInfoAfterLayout = false;
            else if (_comparisonExplanation.IsArrangeValid && _comparisonExplanation.Height > 0)
            {
                _revealComparisonInfoAfterLayout = false;
                RevealComparisonExplanation();
            }
        }
    }

    private void FocusReplacementAfterLayout()
    {
        if (_replacementFocusAfterLayout is not { } request)
            return;

        // Only continue the same acknowledged removal while this window still
        // owns focus on its exact slot. Never steal focus after another gesture,
        // new server plan, disclosure/tab change or a user moving to chat.
        if (_pending || _showRecipes || _focusedSlot != request.Slot ||
            _snapshot is not { Status: FishingDepotResult.Success } state ||
            state.DraftId != request.Draft || state.Revision != request.Revision ||
            UserInterfaceManager.KeyboardFocused != _shortcutButtons[request.Slot] ||
            UserInterfaceManager.ControlFocused != null)
        {
            _replacementFocusAfterLayout = null;
            return;
        }

        var row = _entries.Children.OfType<FishingDepotBoardButton>().FirstOrDefault(CanFocus);
        if (row == null)
        {
            _replacementFocusAfterLayout = null;
            return;
        }

        // Snapshot rebuild creates fresh rows. Focusing unarranged controls
        // cannot scroll their real bounds into view. Wait for normal layout,
        // then let the existing button keyboard-focus path reveal nested scrolls.
        if (!row.IsArrangeValid || row.Height <= 0)
            return;
        for (var parent = row.Parent; parent != null && parent != this; parent = parent.Parent)
            if (parent is ScrollContainer scroll && (!scroll.IsArrangeValid || scroll.Height <= 0))
                return;

        _replacementFocusAfterLayout = null;
        row.GrabKeyboardFocus();
    }

    private void UpdateCatalogueLayout()
    {
        // Use the actually arranged height. Hysteresis avoids flip-flop at a resize boundary.
        if (_showRecipes || Width <= 0 || Height <= 0)
            return;

        // The outer window size does not depend on showing/hiding the hero or resizing
        // shortcut icons. Internal child reflow therefore cannot flip this decision.
        var compact = Width <= (_compactCatalogue ? 658 : 650) ||
            Height <= (_compactCatalogue ? 398 : 386);
        if (compact == _compactCatalogue || CatalogueHasPointerGesture())
            return;

        var focused = UserInterfaceManager.KeyboardFocused;
        _compactCatalogue = compact;
        _detailsOpen = _filtersOpen = false;
        UpdateDisclosures(ActiveSlot());
        UpdateShortcutPresentation();

        if (compact && _filtersDisclosure.Visible &&
            (focused == _search || focused == _compatible || focused == _sort))
            _filtersDisclosure.GrabKeyboardFocus();
        else if (compact && (focused == _comparisonInfo || focused == _comparisonExplanation || focused == _currentStats || focused == _estimate) &&
                 focused is { VisibleInTree: false } && _detailsDisclosure.VisibleInTree)
            _detailsDisclosure.GrabKeyboardFocus();
        else if (!compact && (focused == _detailsDisclosure || focused == _filtersDisclosure))
            _refresh.GrabKeyboardFocus();
    }

    private void UpdateShortcutPresentation()
    {
        var drafting = _snapshot is { DraftId: not 0 };
        _slots.Visible = drafting && !_showRecipes;
        _profileHint.Visible = _slots.Visible && (_compactCatalogue
            ? _focusedSlot == null
            : !_board.HasUsableProfile);
        _profileHint.SetMessage(Loc.GetString(_compactCatalogue ? "fishing-depot-compact-slot-hint" :
            "fishing-depot-slot-fallback-hint"), Light);
        UpdateInspectorScroll(drafting);

        foreach (var (slot, button) in _shortcutButtons)
        {
            var state = _snapshot?.Slots.FirstOrDefault(value => value.Slot == slot);
            var candidate = _candidate is { } preview && preview.FitSlot == slot ? preview : (FishingDepotEntry?) null;
            var id = candidate is { } proposed ? proposed.Prototype : state?.Proposed?.Prototype;
            var name = candidate is { } choice ? choice.Name : state?.Proposed?.Name;
            var icon = _shortcutIcons[slot];
            // At 13pt the six RU labels need ~629 logical px with 18px icons;
            // 16px preserves a 28 physical pixel icon at 175% and fits the 624px row.
            var size = new Vector2(_compactCatalogue ? 16 : 32);
            if (icon.SetSize != size || icon.MaxSize != size)
                icon.SetSize = icon.MaxSize = size;
            icon.Texture = PartImage(id, slot).Image;
            // Reserve the icon footprint even for an empty slot; changing previews must
            // not move the labelled drop targets under the pointer.
            icon.Visible = true;
            button.Pressed = _focusedSlot == slot;
            var tip = SlotName(slot) + " · " + (name ?? Loc.GetString("fishing-depot-empty"));
            if (CanReturnDrag(slot, out _, out _))
                tip += "\n" + Loc.GetString("fishing-depot-drag-return-hint");
            SetTooltipText(button, tip);
        }
    }

    private void UpdateInspectorScroll(bool drafting)
    {
        // Compact has one vertical scroll surface, not nested scrollbars competing
        // for the same wheel/touchpad gesture. Let stock rows take their real height.
        if (_listScroll.ReturnMeasure != _compactCatalogue)
        {
            _listScroll.ReturnMeasure = _compactCatalogue;
            _listScroll.VScrollEnabled = !_compactCatalogue;
        }
        _body.ShowRig(drafting && !_compactCatalogue && _board.HasUsableProfile,
            _compactCatalogue || drafting);
    }

    private FishingRigSlot? DropSlotAt(Control? hit)
    {
        for (var control = hit; control != null; control = control.Parent)
        foreach (var (slot, shortcut) in _shortcutButtons)
            if (control == shortcut && shortcut.VisibleInTree)
                return slot;
        return _board.SlotAt(hit);
    }

    private void HighlightDrop(FishingRigSlot? expected, FishingRigSlot? target = null,
        ScreenCoordinates pointer = default, Texture? icon = null)
    {
        var ready = expected != null && target == expected;
        _board.ShowDrop(expected, ready);
        _remove.SetDropHighlight(false, false);
        _dragOverlay.UpdateGhost(icon, pointer, ready, target != null && target != expected);
        foreach (var (slot, button) in _shortcutButtons)
            button.SetDropHighlight(expected == slot, expected == slot && ready);
    }

    private bool CatalogueHasPointerGesture() =>
        UserInterfaceManager.ControlFocused is FishingDepotBoardButton button &&
        (button.Parent == _entries || _shortcutButtons.ContainsValue(button)) && button.HasPointerGesture;

    // Drag an actual proposed part, never a merely hovered catalogue preview. The
    // existing persistent footer is the return target even in compact scroll mode.
    private bool CanReturnDrag(FishingRigSlot slot, out FishingDepotSnapshot snapshot,
        out FishingDepotPartPreview part)
    {
        snapshot = default!;
        part = default;
        if (_pending || _showRecipes || _focusedSlot != slot || _candidate != null ||
            _snapshot is not { DraftId: not 0, Status: FishingDepotResult.Success } state ||
            state.Slots.FirstOrDefault(value => value.Slot == slot).Proposed is not { } proposed ||
            slot == FishingRigSlot.Body && state.Slots.Any(value => value.Slot != slot && value.Proposed != null))
            return false;
        snapshot = state;
        part = proposed;
        return true;
    }

    private void WireReturnDrag(FishingDepotBoardButton button, FishingRigSlot slot)
    {
        FishingDepotSnapshot? armed = null;
        FishingDepotPartPreview part = default;
        button.CanStartDrag = () => CanReturnDrag(slot, out _, out _);
        button.DragArmed += () =>
        {
            armed = CanReturnDrag(slot, out var state, out part) ? state : null;
        };
        bool StillCurrent() => armed != null && CanReturnDrag(slot, out var current, out var now) &&
            current.DraftId == armed.DraftId && current.Revision == armed.Revision &&
            current.Depot == armed.Depot && current.SelectedRig == armed.SelectedRig && now.Item == part.Item;
        bool ReturnTarget(ScreenCoordinates pointer)
        {
            if (!_remove.VisibleInTree || _remove.Disabled)
                return false;
            for (var hit = UserInterfaceManager.MouseGetControl(pointer); hit != null; hit = hit.Parent)
                if (hit == _remove)
                    return true;
            return false;
        }
        button.Dragged += pointer =>
        {
            var valid = StillCurrent();
            var ready = valid && ReturnTarget(pointer);
            HighlightDrop(null);
            _remove.SetDropHighlight(valid, ready);
            _dragOverlay.UpdateGhost(valid ? PartImage(part.Prototype, slot).Image : null, pointer, ready, false);
        };
        button.Dropped += pointer =>
        {
            var ready = StillCurrent() && ReturnTarget(pointer);
            armed = null;
            HighlightDrop(null);
            if (ready)
                Send(FishingDepotCommand.Stage, null, slot);
        };
        button.DragCancelled += () =>
        {
            armed = null;
            HighlightDrop(null);
        };
    }

    private void ToggleDisclosure(bool details)
    {
        if (!_compactCatalogue || CatalogueHasPointerGesture())
            return;

        if (details)
        {
            _detailsOpen = !_detailsOpen;
            _filtersOpen = false;
        }
        else
        {
            _filtersOpen = !_filtersOpen;
            _detailsOpen = false;
        }

        UpdateDisclosures(ActiveSlot());
        _body.ResetInspectorScroll();
    }

    private void UpdateDisclosures(FishingDepotSlotPreview? current)
    {
        var drafting = _snapshot is { DraftId: not 0 };
        var hasSlot = drafting && current != null;
        var hasStockFilter = !drafting && _snapshot is { Status: FishingDepotResult.Success } stock &&
            (stock.Inventory.Any(entry => entry.Kind == FishingDepotKind.Rod) ||
             !string.IsNullOrWhiteSpace(_search.Text));
        var hasComparison = hasSlot && (_candidate != null || current?.Proposed?.Item != current?.Installed?.Item);
        var showDetails = !_compactCatalogue || _detailsOpen;
        var hasMetrics = hasSlot && current?.Slot is (FishingRigSlot.Body or FishingRigSlot.Reel or FishingRigSlot.Line);
        var comparisonHelp = hasMetrics ? Loc.GetString("fishing-depot-comparison-help") : null;
        SetTooltipText(_detailsDisclosure, comparisonHelp);
        SetTooltipText(_estimate, comparisonHelp);
        _comparisonInfo.Visible = hasMetrics && showDetails;
        if (!_comparisonInfo.Visible)
            _comparisonInfoOpen = false;
        _comparisonInfo.Pressed = _comparisonInfoOpen;
        _comparisonExplanation.Visible = _comparisonInfo.Visible && _comparisonInfoOpen;
        _detailsDisclosure.Visible = _compactCatalogue && hasSlot;
        _detailsDisclosure.Pressed = _detailsOpen;
        _detailsDisclosure.Text = Loc.GetString(hasComparison ? "fishing-depot-compact-compare" : "fishing-depot-compact-details");
        _filtersDisclosure.Visible = _compactCatalogue && (hasStockFilter || hasSlot);
        _filtersDisclosure.Pressed = _filtersOpen;
        _installedRow.Visible = hasSlot && showDetails;
        _compactCurrent.Visible = _compactCatalogue && hasSlot && !showDetails;
        if (_compactCurrent.Visible && current is { } selected)
        {
            _compactCurrent.SetMessage(Loc.GetString("fishing-depot-compact-installed",
                ("name", selected.Installed?.Name ?? Loc.GetString("fishing-depot-empty")),
                ("stats", selected.Installed is { } part ? Describe(part.Prototype, selected.Slot, compact: true, actual: _snapshot?.InstalledStats) : "")), Light);
        }
        _filters.Visible = (hasStockFilter || hasSlot) && (!_compactCatalogue || _filtersOpen);
        _listScroll.Visible = !_compactCatalogue || !_detailsOpen;
        var listHeight = _compactCatalogue ? 42 : hasComparison ? 64 : 95;
        if (_listScroll.MinHeight != listHeight)
            _listScroll.MinHeight = listHeight;
        ResizePortrait(_installedPortrait, _compactCatalogue ? 36 : hasComparison ? 58 : 78);
        ResizePortrait(_proposedPortrait, _compactCatalogue ? 32 : 48);
        UpdatePortraits(current);
        _estimate.Visible = hasComparison && showDetails;
        _estimate.CanKeyboardFocus = _estimate.Visible;
        UpdateInspectorScroll(drafting);
    }

    private void RevealPreviewAfterLayout()
    {
        if (_previewRevealAfterLayout is not { } request)
            return;

        // Only the explicit preview may move its own viewport. Do not steal
        // keyboard focus or scroll later after another slot, tab, item or action.
        var focus = UserInterfaceManager.KeyboardFocused;
        if (!IsOpen || !IsAtFront() || _showRecipes || _pending || CatalogueHasPointerGesture() ||
            _snapshot is not { Status: FishingDepotResult.Success } state ||
            state.DraftId != request.Draft || state.Revision != request.Revision ||
            _focusedSlot != request.Slot || _candidate?.Item != request.Item ||
            !_estimate.VisibleInTree ||
            focus != null && focus != _stage &&
            (focus is not FishingDepotBoardButton row || row.Item != request.Item || !ContainsFocus(row)))
        {
            _previewRevealAfterLayout = null;
            return;
        }

        if (!_estimate.IsArrangeValid || _estimate.Height <= 0)
            return;

        for (var parent = _estimate.Parent; parent != null; parent = parent.Parent)
        {
            if (parent is not ScrollContainer { VScrollEnabled: true } scroll)
                continue;
            if (!scroll.IsArrangeValid || scroll.Height <= 0)
                return;

            var top = _estimate.GlobalPosition.Y - scroll.GlobalPosition.Y;
            var bottom = top + _estimate.Height;
            // Keep the first readable line onscreen even when the comparison is
            // taller than the viewport. The remaining lines keep native scrolling.
            var delta = _estimate.Height > scroll.Height || top < 0 ? top :
                bottom > scroll.Height ? bottom - scroll.Height : 0f;
            if (delta != 0)
                scroll.VScroll = scroll.VScrollTarget = Math.Max(0f, scroll.VScroll + delta);
            break;
        }
        _previewRevealAfterLayout = null;
    }

    private void RevealComparisonExplanation()
    {
        // Keyboard focus stays on the toggle. In the compact layout it may sit at
        // the bottom of the inspector before expansion; reveal the text as soon
        // as it has real arranged bounds. Do not steal focus or scroll later on idle.
        for (var parent = _comparisonExplanation.Parent; parent != null; parent = parent.Parent)
        {
            if (parent is not ScrollContainer { VScrollEnabled: true } scroll || scroll.Height <= 0)
                continue;
            var textTop = _comparisonExplanation.GlobalPosition.Y - scroll.GlobalPosition.Y;
            var bottom = textTop + _comparisonExplanation.Height;
            var topWithButton = _comparisonInfo.GlobalPosition.Y - scroll.GlobalPosition.Y;
            var top = bottom - topWithButton <= scroll.Height ? topWithButton : textTop;
            var delta = bottom - top > scroll.Height || top < 0 ? top :
                bottom > scroll.Height ? bottom - scroll.Height : 0f;
            if (delta != 0)
                scroll.VScroll = scroll.VScrollTarget = scroll.VScroll + delta;
        }
    }

    private static void SetTooltipText(Control control, string? text)
    {
        if (control.ToolTip == text)
            return;
        control.ToolTip = text;
        // A displayed native popup holds the previous text. Retire it when
        // the represented item changes, rather than leaving the former assembly name.
        control.HideTooltip();
    }

    private static Control? BoundedTooltip(Control source)
    {
        var message = source.ToolTip;
        if (source.Root is not { } root || string.IsNullOrWhiteSpace(message))
            return null;

        var width = Math.Max(1f, Math.Min(320f, root.Size.X - 8f));
        var text = new RichTextLabel
        {
            Margin = new Thickness(8, 6),
            MouseFilter = MouseFilterMode.Ignore,
        };
        text.SetMessage(message, Ink);
        return new PanelContainer
        {
            SetWidth = width,
            MaxWidth = width,
            PanelOverride = Frame(Shell),
            ModulateSelfOverride = Color.White,
            MouseFilter = MouseFilterMode.Ignore,
            Children = { text },
        };
    }

    private void FitAfterParentResize()
    {
        FitWindow();
        // BaseWindow can relocate using the previous size during the parent arrange pass.
        _fitAfterLayout = true;
    }

    private Vector2? ViewportSize()
    {
        if (Root is not WindowRoot root || root.UIScale <= 0)
            return null;

        var viewport = root.Window.RenderTarget.Size / root.UIScale;
        return viewport.X > 0 && viewport.Y > 0 ? viewport : null;
    }

    internal void FitWindow()
    {
        if (_resizeParent is not { } parent || Parent != parent || ViewportSize() is not { } viewport)
            return;

        var available = Vector2.Max(viewport - new Vector2(18), Vector2.One);
        var minimum = Vector2.Min(ReadableMinimum, available);
        if (MinSize != minimum)
            MinSize = minimum;
        if (MaxSize != available)
            MaxSize = available;

        // MaxSize constrains measurement and arrangement without overwriting the user's requested size.
        var fitted = Vector2.Clamp(SetSize, minimum, available);
        // This BaseWindow is anchored top-left. Use its saved anchor position rather than the
        // possibly stale arranged Position; a relative SetPosition can leave stale attached margins.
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

    internal void UpdateState(FishingDepotSnapshot snapshot, bool pending, FishingDepotResult? result,
        FishingDepotCommand? completed, bool completionJustArrived = false, bool resetCatalogue = false)
    {
        var ownedKeyboard = ContainsFocus(UserInterfaceManager.KeyboardFocused);
        var requestedRemoval = _ownedRemovalRequest;
        if (completionJustArrived || resetCatalogue)
        {
            _ownedRemovalRequest = null;
            _replacementFocusAfterLayout = null;
        }

        // Match the exact outgoing removal, not any unrelated changed slot in a
        // periodic snapshot. The user may have moved focus while it was pending.
        var removalCompleted = completionJustArrived && completed == FishingDepotCommand.Stage &&
                               requestedRemoval != null;
        FishingRigSlot? clearedSlot = null;
        FishingRigSlot? replacementSlot = null;
        if (ownedKeyboard && !resetCatalogue && !pending && !_showRecipes &&
            !CatalogueHasPointerGesture() && removalCompleted && requestedRemoval is { } request &&
            result == FishingDepotResult.Success && snapshot.Status == FishingDepotResult.Success &&
            _snapshot is { DraftId: not 0 } previous && previous.DraftId == request.Draft &&
            previous.Revision == request.Revision && snapshot.DraftId == request.Draft &&
            snapshot.Revision > request.Revision && _focusedSlot == request.Slot &&
            UserInterfaceManager.KeyboardFocused == _shortcutButtons[request.Slot] &&
            previous.Slots.Any(state => state.Slot == request.Slot && state.Proposed != null) &&
            snapshot.Slots.Any(state => state.Slot == request.Slot && state.Proposed == null))
        {
            clearedSlot = request.Slot;
            // Keep the search/filter/sort. Only reveal if actual compatible
            // stock exists; otherwise keep the meaningful selected slot anchor.
            if (FishingDepotInspectorModel.Query(snapshot, request.Slot, _search.Text, _sortBy, _descending,
                    _onlyCompatible, _localizer.DefaultCulture).Any(FishingDepotInspectorModel.IsCompatible))
            {
                replacementSlot = request.Slot;
                _revealComparisonInfoAfterLayout = false;
                if (_compactCatalogue)
                    _detailsOpen = false;
            }
        }

        if (resetCatalogue)
        {
            // The first real body is already selected visually on Begin; this is a
            // client-only slot focus, not a physical installation or a draft command.
            _focusedSlot = snapshot.DraftId != 0 ? FishingRigSlot.Body : null;
            _candidate = null;
            _detailsOpen = _filtersOpen = false;
            // A rod-name search must not filter Body parts after Begin; a part-name search
            // must not hide physical rods after Cancel, Commit or an involuntary link loss.
            // LineEdit.Text does not invoke OnTextChanged; Render below uses the new snapshot.
            _search.Text = string.Empty;
            _sortBy = _focusedSlot is { } slot ? DefaultSort(slot) : FishingDepotSortField.Name;
            _descending = true;
            HighlightDrop(null);
        }
        else if (_candidate is { } preview)
        {
            _candidate = snapshot.Inventory.Where(item => item.Item == preview.Item && item.FitSlot == _focusedSlot &&
                FishingDepotInspectorModel.IsCompatible(item)).Select(item => (FishingDepotEntry?) item).FirstOrDefault();
        }

        if (completionJustArrived && result == FishingDepotResult.Success &&
            completed is FishingDepotCommand.Stage or FishingDepotCommand.Commit)
        {
            _candidate = null;
        }
        if (UserInterfaceManager.ControlFocused is FishingDepotBoardButton captured &&
            _shortcutButtons.ContainsValue(captured) && captured.HasPointerGesture &&
            (resetCatalogue || pending || snapshot.Status != FishingDepotResult.Success ||
             _snapshot?.Revision != snapshot.Revision))
            HighlightDrop(null);
        _snapshot = snapshot;
        _pending = pending;
        if (snapshot.Status == FishingDepotResult.Unavailable || snapshot.DraftId != 0)
            CancelRecipeReturn();
        _result = result;
        _completed = completed;
        Render();
        if (resetCatalogue)
        {
            _body.ResetInspectorScroll();
            _listScroll.VScroll = _listScroll.VScrollTarget = 0;
        }

        // The list is rebuilt on each server reply. Hidden/removed controls release
        // keyboard focus in Robust, so carry it across explicit successful actions.
        // Never pull focus back from chat or another window after an unrelated snapshot.
        if (!ownedKeyboard)
            return;

        if (completionJustArrived && result == FishingDepotResult.Success && !_showRecipes &&
            (!removalCompleted || clearedSlot != null))
        {
            var next = completed switch
            {
                FishingDepotCommand.Begin => _shortcutButtons[FishingRigSlot.Body],
                FishingDepotCommand.Stage when clearedSlot is { } slotToReplace => _shortcutButtons[slotToReplace],
                FishingDepotCommand.Stage => NextAssemblyAction(),
                FishingDepotCommand.Commit => _collect,
                FishingDepotCommand.Collect or FishingDepotCommand.Cancel => _assemblyTab,
                _ => null,
            };
            if (CanFocus(next))
            {
                next!.GrabKeyboardFocus();
                if (replacementSlot is { } replacement)
                    _replacementFocusAfterLayout = (snapshot.DraftId, snapshot.Revision, replacement);
            }
        }
        if (!CanFocus(UserInterfaceManager.KeyboardFocused))
        {
            var fallback = _showRecipes ? _recipesTab : _assemblyTab;
            fallback.GrabKeyboardFocus();
        }
    }

    private bool ContainsFocus(Control? control)
    {
        for (var current = control; current != null; current = current.Parent)
            if (current == this)
                return true;
        return false;
    }

    // The server alone knows whether the exact versioned proposed combination is complete.
    // Guide keyboard focus to a missing attachment without replacing the existing tab layout.
    private FishingRigSlot? NextRequiredSlot()
        => _snapshot is { Status: FishingDepotResult.Success, DraftId: not 0, DraftComplete: false } state
            ? state.DraftMissingSlot : null;

    private Control NextAssemblyAction()
        => _snapshot is { DraftComplete: true } ? _commit :
            _shortcutButtons[NextRequiredSlot() ?? _focusedSlot ?? FishingRigSlot.Body];

    private string? IncompleteAssemblyStatus()
        => _snapshot is { Status: FishingDepotResult.Success, DraftId: not 0, DraftComplete: false }
            ? NextRequiredSlot() is { } slot
                ? Loc.GetString("fishing-depot-draft-missing", ("part", SlotName(slot)))
                : Loc.GetString("fishing-depot-draft-incomplete")
            : null;

    private static bool CanFocus(Control? control)
        => control is { VisibleInTree: true, CanKeyboardFocus: true } && control is not BaseButton { Disabled: true };

    private void SelectSlot(FishingRigSlot slot)
    {
        if (_snapshot is not { DraftId: not 0 } || _focusedSlot == slot)
            return;
        _detailsOpen = _filtersOpen = false;

        _focusedSlot = slot;
        _candidate = null;
        _search.Text = string.Empty;
        _sortBy = DefaultSort(slot);
        _descending = true;
        Render();
        _body.ResetInspectorScroll();
    }

    private void Send(FishingDepotCommand action, NetEntity? item = null, FishingRigSlot? slot = null)
    {
        if (_pending)
            return;

        _ownedRemovalRequest = null;
        if (action == FishingDepotCommand.Stage && item == null && slot is { } removing &&
            _focusedSlot == removing && _snapshot is { DraftId: not 0, Status: FishingDepotResult.Success } state &&
            state.Slots.Any(part => part.Slot == removing && part.Proposed != null) &&
            ContainsFocus(UserInterfaceManager.KeyboardFocused) && CanFocus(_shortcutButtons[removing]))
        {
            // Sending updates the local pending view immediately and disables
            // Remove. Give that explicit action a stable slot focus witness
            // before the reply, rather than misidentifying a later user focus.
            _ownedRemovalRequest = (state.DraftId, state.Revision, removing);
            _shortcutButtons[removing].GrabKeyboardFocus();
        }
        Command?.Invoke(action, item, slot);
    }

    private void Stage()
    {
        if (_focusedSlot is { } slot && _candidate is { } candidate &&
            FishingDepotInspectorModel.IsCompatible(candidate))
            Send(FishingDepotCommand.Stage, candidate.Item, slot);
    }

    private void Render()
    {
        var drafting = _snapshot is { DraftId: not 0 };
        _board.UseSnapshot(_snapshot, _focusedSlot, _candidate);
        UpdateShortcutPresentation();
        _cancel.Visible = drafting;
        _commit.Visible = drafting;
        _cancel.Disabled = _pending || _snapshot?.Status != FishingDepotResult.Success;
        _commit.Disabled = _pending || _snapshot is not { Status: FishingDepotResult.Success, DraftComplete: true };
        _collect.Visible = !_showRecipes && _snapshot is { ReadyOutput: not null, ReadyTicket: not 0 };
        // A ready drawer belongs to its recipient even if the bench lost power or the input link.
        _collect.Disabled = _pending || _snapshot is not { ReadyOutput: not null, ReadyTicket: not 0 };
        _refresh.Disabled = _pending;
        RefreshStatus();
        _assemblyTab.Pressed = !_showRecipes;
        _recipesTab.Pressed = _showRecipes;
        _body.Visible = !_showRecipes;
        _recipesPanel.Visible = _showRecipes;
        _cancel.Visible = _commit.Visible = drafting && !_showRecipes;
        _openRecipes.Disabled = _pending || drafting || _snapshot == null ||
            _snapshot.Status == FishingDepotResult.Unavailable;
        _recipeHint.SetMessage(Loc.GetString(drafting
            ? "fishing-depot-recipes-draft"
            : "fishing-depot-recipes-native"), Light);
        RefreshEntries();
    }

    private string? NamedStockLabel()
    {
        if (_snapshot is not { Status: FishingDepotResult.Success, Depot: not null } snapshot)
            return null;

        var name = snapshot.DepotLiteralName;
        if (string.IsNullOrWhiteSpace(name) && snapshot.DepotPrototype is { } id && _prototypes.TryIndex<EntityPrototype>(id, out _))
            name = _localizer.GetEntityData(id).Name;
        return string.IsNullOrWhiteSpace(name) ? null : Loc.GetString("fishing-depot-linked-stock-name", ("name", name));
    }

    private void RefreshStatus()
    {
        var status = _snapshot == null ? Loc.GetString("fishing-depot-loading")
            : FormatResult(_snapshot.Status)
              ?? (_pending ? Loc.GetString("fishing-depot-pending") : FormatResult(_result))
              ?? (_result == FishingDepotResult.Success ? CompletionLabel(_completed) : null);
        // Replace the ordinary draft acknowledgement, never a pending/error/recovery state.
        // Report only the first needed part in the existing single status line.
        if (!_pending && (_result is null or FishingDepotResult.Success) && IncompleteAssemblyStatus() is { } incomplete)
            status = incomplete;
        if (_snapshot?.RecoverAtDepot == true)
            status = Loc.GetString("fishing-depot-recover-origin");
        var linked = NamedStockLabel();
        _status.SetMessage(status == null ? linked ?? Loc.GetString("fishing-depot-linked-stock")
            : linked == null ? status : $"{status}\n{linked}", Light);
    }

    private void OnLinkCultureChanged(CultureInfo before, CultureInfo after)
    {
        // Refresh only the linked-stock text, not the catalogue tree or keyboard focus.
        RefreshStatus();
        if (_snapshot is not { DraftId: not 0 } || ActiveSlot() == null)
            _title.SetMessage(NamedStockLabel() ?? Loc.GetString("fishing-depot-linked-stock"), Ink);
    }

    private void RefreshEntries()
    {
        var current = ActiveSlot();
        var drafting = _snapshot is { DraftId: not 0 };
        var hasSlot = drafting && current != null;
        var parts = _snapshot != null && hasSlot && _focusedSlot is { } active
            ? FishingDepotInspectorModel.Query(_snapshot, active, _search.Text, _sortBy, _descending, _onlyCompatible,
                _localizer.DefaultCulture)
            : Array.Empty<FishingDepotEntry>();
        if (_candidate is { } old)
        {
            // Periodic server snapshots may update the actual projected stats under the
            // same item UID. Never retain a previous revision's calculation.
            var latest = parts.Where(item => item.Item == old.Item && FishingDepotInspectorModel.IsCompatible(item))
                .Select(item => (FishingDepotEntry?) item).FirstOrDefault();
            if (latest != old)
            {
                _candidate = latest;
                _board.UseSnapshot(_snapshot, _focusedSlot, _candidate);
                UpdateShortcutPresentation();
            }
        }
        _title.SetMessage(hasSlot ? SlotName(current!.Value.Slot) : NamedStockLabel() ?? Loc.GetString("fishing-depot-linked-stock"), Ink);
        _entryHint.Visible = !drafting && _snapshot is { Status: FishingDepotResult.Success };
        if (_entryHint.Visible)
            _entryHint.SetMessage(Loc.GetString(_snapshot is { ReadyOutput: not null, ReadyTicket: not 0 }
                ? "fishing-depot-ready-entry-hint" : "fishing-depot-start-entry-hint"), Light);
        _current.Visible = hasSlot;
        _current.SetMessage(current?.Installed?.Name ?? Loc.GetString("fishing-depot-empty"), Ink);
        _currentStats.Visible = hasSlot;
        _currentStats.CanKeyboardFocus = _currentStats.Visible;
        _currentStats.SetMessage(DescribeCurrent(current), Light);
        UpdateDisclosures(current);
        _compatible.Visible = hasSlot;
        _compatible.Pressed = _onlyCompatible;
        _sort.Visible = hasSlot;
        _sort.Text = SortLabel(_sortBy, _descending);
        _remove.Visible = !_showRecipes && current?.Proposed is not null;
        _remove.Disabled = _pending || _snapshot?.Status != FishingDepotResult.Success;
        _stage.Visible = !_showRecipes && _candidate != null && hasSlot;
        _stage.Disabled = _pending || _snapshot?.Status != FishingDepotResult.Success;
        _estimate.SetMessage(Compare(current, _candidate), Accent);
        var keepFocus = _entries.Children.OfType<FishingDepotBoardButton>().FirstOrDefault(b => b.HasKeyboardFocus())?.Item;
        _entries.RemoveAllChildren();
        if (_snapshot == null)
            return;

        if (!drafting)
        {
            foreach (var item in _snapshot.Inventory.Where(e => e.Kind == FishingDepotKind.Rod)
                         .Where(e => string.IsNullOrWhiteSpace(_search.Text) ||
                                     e.Name.Contains(_search.Text.Trim(), StringComparison.CurrentCultureIgnoreCase)))
                AddEntry(item, selectingRig: true);
        }
        else if (hasSlot)
        {
            foreach (var item in parts)
                AddEntry(item, selectingRig: false);
        }
        if (_entries.ChildCount == 0)
        {
            // The footer already explains unavailable links and power. Do not call them empty stock.
            if (_snapshot.Status != FishingDepotResult.Success)
                return;
            var guidance = new RichTextLabel { MouseFilter = MouseFilterMode.Ignore };
            guidance.SetMessage(Loc.GetString(drafting && !hasSlot ? "fishing-depot-click-attachment" :
                drafting ? "fishing-depot-no-matching-parts" :
                _snapshot.Inventory.Any(entry => entry.Kind == FishingDepotKind.Rod)
                    ? "fishing-depot-no-matching-rods"
                    : "fishing-depot-no-rods"), Light);
            _entries.AddChild(guidance);
        }
        else if (keepFocus is { } id && _entries.Children.OfType<FishingDepotBoardButton>()
                     .FirstOrDefault(button => button.Item == id && !button.Disabled) is { } focus)
            focus.GrabKeyboardFocus();
    }

    private void AddEntry(FishingDepotEntry item, bool selectingRig)
    {
        var compatible = FishingDepotInspectorModel.IsCompatible(item);
        var button = new FishingDepotBoardButton { Item = item.Item, MinHeight = selectingRig ? 50 : 56 };
        var texts = Stack(2);
        texts.HorizontalExpand = true;
        texts.MouseFilter = MouseFilterMode.Ignore;
        var icon = PartImage(item.Prototype, item.FitSlot ?? (selectingRig ? FishingRigSlot.Body : null)).Image;
        var row = Horizontal(6);
        row.MouseFilter = MouseFilterMode.Ignore;
        row.AddChild(new TextureRect
        {
            Texture = icon,
            SetSize = new Vector2(selectingRig || _compactCatalogue ? 32 : 40),
            CanShrink = true,
            Stretch = TextureRect.StretchMode.KeepAspectCentered,
            MouseFilter = MouseFilterMode.Ignore,
        });
        row.AddChild(texts);
        // Plain text is measured and wrapped to the actual scroll viewport, not parsed as markup.
        if (selectingRig && item.Availability == FishingDepotAvailability.ReservedElsewhere)
        {
            // A disabled rod is not an actionable command. Its named, read-only
            // status remains in the existing keyboard traversal and can be scrolled.
            var reserved = new FishingDepotComparisonText { Name = "FishingDepotReservedRodStatus" };
            reserved.SetMessage(Loc.GetString("fishing-depot-rod-reserved", ("name", item.Name)),
                Color.FromHex("#DCB29A"));
            texts.AddChild(reserved);
        }
        else if (!selectingRig && !compatible)
        {
            // Showing all parts must expose the exact disabled row reason through
            // the same read-only keyboard traversal as a reserved rod. The parent
            // stays disabled, so reading this cannot preview, stage or drag a part.
            var reason = FormatResult(item.StageResult) ?? Loc.GetString("fishing-depot-reserved");
            var unavailable = new FishingDepotComparisonText { Name = "FishingDepotUnavailablePartStatus" };
            unavailable.SetMessage($"{item.Name}\n{reason}", Color.FromHex("#DCB29A"));
            texts.AddChild(unavailable);
        }
        else
        {
            var name = new RichTextLabel { MouseFilter = MouseFilterMode.Ignore };
            name.SetMessage(item.Name, Ink);
            texts.AddChild(name);
            if (!selectingRig)
            {
                var rating = new RichTextLabel { MouseFilter = MouseFilterMode.Ignore };
                rating.SetMessage(Loc.GetString("fishing-depot-compatible-row",
                    ("stats", Describe(item.Prototype, _focusedSlot, compact: true, actual: item.CandidateStats))) +
                    " · " + Loc.GetString(item.Availability == FishingDepotAvailability.OwnDraft
                        ? "fishing-depot-row-own-draft" : "fishing-depot-row-in-stock"), Light);
                texts.AddChild(rating);
            }
        }
        button.Label.Visible = false;
        button.AddChild(row);
        button.Disabled = _pending || (selectingRig ? item.Availability != FishingDepotAvailability.Free : !compatible);
        button.Activated += () =>
        {
            if (selectingRig)
                Send(FishingDepotCommand.Begin, item.Item);
            else
                Preview(item);
        };
        if (!selectingRig && compatible && item.FitSlot is { } fit)
        {
            button.Dragged += pointer =>
            {
                HighlightDrop(fit, DropSlotAt(UserInterfaceManager.MouseGetControl(pointer)), pointer, icon);
            };
            button.Dropped += pointer =>
            {
                var target = DropSlotAt(UserInterfaceManager.MouseGetControl(pointer));
                HighlightDrop(null);
                if (target == fit && _focusedSlot == fit && _snapshot is { Status: FishingDepotResult.Success } state &&
                    state.Inventory.Any(row => row.Item == item.Item && row.FitSlot == fit &&
                        FishingDepotInspectorModel.IsCompatible(row)))
                {
                    Send(FishingDepotCommand.Stage, item.Item, fit);
                }
            };
            button.DragCancelled += () => HighlightDrop(null);
        }
        button.ToggleMode = !selectingRig;
        button.Pressed = item.Item == _candidate?.Item;
        _entries.AddChild(button);
    }

    private void Preview(FishingDepotEntry entry)
    {
        _candidate = entry;
        var current = ActiveSlot();
        _stage.Visible = true;
        _stage.Disabled = _pending || _snapshot?.Status != FishingDepotResult.Success;
        if (_compactCatalogue)
        {
            _detailsOpen = true;
            _filtersOpen = false;
        }
        _estimate.SetMessage(Compare(current, _candidate), Accent);
        UpdateDisclosures(current);
        _board.UseSnapshot(_snapshot, _focusedSlot, _candidate);
        UpdateShortcutPresentation();
        if (_compactCatalogue)
        {
            _body.ResetInspectorScroll();
            if (!_stage.Disabled)
                _stage.GrabKeyboardFocus();
        }
        foreach (var candidate in _entries.Children.OfType<FishingDepotBoardButton>())
            candidate.Pressed = candidate.Item == entry.Item;

        if (_snapshot is { Status: FishingDepotResult.Success, DraftId: not 0 } state &&
            current is { } selected && entry.FitSlot == selected.Slot)
            _previewRevealAfterLayout = (state.DraftId, state.Revision, selected.Slot, entry.Item);
    }

    private void UpdatePortraits(FishingDepotSlotPreview? slot)
    {
        if (slot is not { } pair)
        {
            _installedPortrait.Texture = null;
            _proposedPortrait.Texture = null;
            _portraitStatus.Visible = false;
            _proposalRow.Visible = false;
            return;
        }

        var installed = PartImage(pair.Installed?.Prototype, pair.Slot);
        _installedPortrait.Texture = installed.Image;
        _installedPortrait.Visible = installed.Image != null;
        var proposed = PartImage(_candidate is { } preview ? preview.Prototype : pair.Proposed?.Prototype, pair.Slot);
        _proposedPortrait.Texture = proposed.Image;
        _proposedPortrait.Visible = proposed.Image != null;
        var showDetails = !_compactCatalogue || _detailsOpen;
        _proposalRow.Visible = showDetails && (_candidate != null || pair.Installed?.Item != pair.Proposed?.Item);

        _portraitStatus.Visible = showDetails && (installed.Image != null && !installed.Detailed ||
            _proposalRow.Visible && proposed.Image != null && !proposed.Detailed);
        _portraitStatus.SetMessage(Loc.GetString("fishing-depot-stock-icon-fallback"), Light);
    }

    private (Texture? Image, bool Detailed) PartImage(string? prototype, FishingRigSlot? slot)
    {
        if (prototype == null || !_prototypes.TryIndex<EntityPrototype>(prototype, out var item))
            return default;

        var category = slot switch
        {
            FishingRigSlot.Body when prototype.StartsWith("ArcaneFishingBody", StringComparison.Ordinal) => "rod",
            FishingRigSlot.Reel when prototype.StartsWith("ArcaneFishingTackleReel", StringComparison.Ordinal) => "reel",
            FishingRigSlot.Terminal when prototype.StartsWith("ArcaneFishingTackleHook", StringComparison.Ordinal) => "hook",
            FishingRigSlot.Line when prototype.StartsWith("ArcaneFishingTackleLine", StringComparison.Ordinal) => "line",
            FishingRigSlot.Float when prototype.StartsWith("ArcaneFishingTackleFloat", StringComparison.Ordinal) => "float",
            FishingRigSlot.Terminal when prototype == "ArcaneFishingTackleCastingSpoonSilver7g" ||
                                         prototype.StartsWith("ArcaneFishingTackleMormyshka", StringComparison.Ordinal) ||
                                         prototype.StartsWith("ArcaneFishingTackleSpoon", StringComparison.Ordinal) ||
                                         prototype.StartsWith("ArcaneFishingTackleFly", StringComparison.Ordinal) => "terminal",
            FishingRigSlot.Accessory when prototype.StartsWith("ArcaneFishingTackleSinker", StringComparison.Ordinal) ||
                                          prototype.StartsWith("ArcaneFishingTackleFeeder", StringComparison.Ordinal) => "accessory",
            _ => null,
        };
        // Build a path only from a real owned prototype identifier, never from a display name or a network path.
        if (category != null && prototype.Length <= 80 && prototype.All(char.IsAsciiLetterOrDigit) &&
            slot is { } knownSlot)
        {
            var key = (knownSlot, prototype);
            if (!_previewCache.TryGetValue(key, out var picture))
            {
                var path = "/Textures/_Arcane/Interface/Fishing/GearPreviews/" + category + "/" + prototype + ".png";
                picture = _previews.TryGetResource<TextureResource>(path, out var file) &&
                    file.Texture.Size == new Vector2i(128, 128) ? file.Texture : null;
                _previewCache.Add(key, picture);
            }
            if (picture != null)
                return (picture, true);
        }
        return (_sprites.GetPrototypeIcon(item).Default, false);
    }

    private static void ResizePortrait(TextureRect portrait, float size)
    {
        var desired = new Vector2(size);
        if (portrait.SetSize != desired || portrait.MaxSize != desired)
            portrait.SetSize = portrait.MaxSize = desired;
    }

    private static TextureRect Portrait(float size) => new()
    {
        SetSize = new Vector2(size),
        MaxSize = new Vector2(size),
        Stretch = TextureRect.StretchMode.KeepAspectCentered,
        CanShrink = true,
        MouseFilter = MouseFilterMode.Ignore,
    };

    private FishingDepotSlotPreview? ActiveSlot()
    {
        if (_snapshot == null || _focusedSlot == null)
            return null;
        foreach (var value in _snapshot.Slots)
            if (value.Slot == _focusedSlot)
                return value;
        return null;
    }

    // Pass Fluent a localized string so its numeric conversion cannot round off the reference value.
    private string DisplayNumber(double value) => value.ToString("G", _localizer.DefaultCulture ?? CultureInfo.InvariantCulture);

    private string Describe(string? id, FishingRigSlot? slot, bool compact = false, FishingDepotRigStats? actual = null)
    {
        // Source-backed physical component reference only (Casting Spoon Silver, modular_tackle.yml).
        // This is not a measured cast, catch chance or a generic terminal rating.
        if (slot == FishingRigSlot.Terminal && id == "ArcaneFishingTackleCastingSpoonSilver7g")
            return Loc.GetString("fishing-depot-silver-spoon-reference");

        if (slot == FishingRigSlot.Float)
        {
            var presentation = FishingGearWikiRatings.FloatPresentation(id);
            if (presentation != FishingFloatPresentation.Unknown)
                return Loc.GetString(presentation == FishingFloatPresentation.Gentle
                    ? "fishing-depot-float-gentle-presentation"
                    : "fishing-depot-float-stable-presentation");
        }

        if (slot == FishingRigSlot.Reel)
        {
            var reference = actual is null ? FishingGearWikiRatings.Reel(id) : null;
            var drag = actual?.MaxDragKgf ?? reference?.MaxDragKgf;
            var pickup = actual?.PickupCm ?? reference?.PickupCm;
            if (drag is { } kgf && pickup is { } cm)
                return Loc.GetString(compact ? "fishing-depot-reel-values-compact" : "fishing-depot-reel-values",
                    ("drag", DisplayNumber(kgf)), ("pickup", DisplayNumber(cm)));
        }
        if (slot == FishingRigSlot.Line && FishingGearWikiRatings.Line(id) is { } line)
        {
            var values = Loc.GetString("fishing-depot-line-values", ("mm", DisplayNumber(line.DiameterMm)),
                ("force", DisplayNumber(line.BreakKgf)));
            if (!compact)
                values += "\n" + Loc.GetString("fishing-depot-line-spool", ("length", DisplayNumber(Math.Round(line.SpoolM, 2))));
            return values;
        }
        if (slot == FishingRigSlot.Body && FishingGearWikiRatings.Rod(id) is { } rod)
        {
            var values = Loc.GetString("fishing-depot-body-values", ("length", DisplayNumber(rod.LengthM)));
            if (!compact)
            {
                values += "\n" + Loc.GetString("fishing-depot-body-line-rating",
                    ("min", DisplayNumber(rod.LineMinKgf)), ("max", DisplayNumber(rod.LineMaxKgf)));
                if (rod.CastMinG is { } min && rod.CastMaxG is { } max)
                    values += "\n" + Loc.GetString("fishing-depot-body-cast-rating",
                        ("min", DisplayNumber(min)), ("max", DisplayNumber(max)));
            }
            return values;
        }
        return Loc.GetString("fishing-depot-no-rating");
    }

    // Current stats remain readable on the installed-detail page before the user selects a replacement.
    // The full inspector scrolls; the compact catalogue rows still use only the short part rating.
    private string DescribeCurrent(FishingDepotSlotPreview? slot)
    {
        if (slot is not { } pair)
            return string.Empty;
        var installed = FishingDepotInspectorModel.MeasurePlan(_snapshot, proposed: false);
        var draft = FishingDepotInspectorModel.MeasurePlan(_snapshot, proposed: true);
        var values = pair.Installed is { } item
            ? Describe(item.Prototype, pair.Slot, actual: installed)
            : Loc.GetString("fishing-depot-empty");
        values += "\n" + Aggregate(installed);
        if (installed != draft)
            values += "\n" + Loc.GetString("fishing-depot-rig-draft-heading") + "\n" + Aggregate(draft, installed);
        return values;
    }

    private static string LimitPartName(FishingDepotLimitPart part) => Loc.GetString(part switch
    {
        FishingDepotLimitPart.Line => "fishing-depot-break-line",
        FishingDepotLimitPart.Blank => "fishing-depot-break-blank",
        _ => "fishing-depot-break-both",
    });

    private static string SupportName(FishingDepotFloatSupport support) => Loc.GetString(support switch
    {
        FishingDepotFloatSupport.Supported => "fishing-depot-float-supported",
        FishingDepotFloatSupport.OtherTechnique => "fishing-depot-float-other-technique",
        FishingDepotFloatSupport.UnsupportedAttachment => "fishing-depot-float-attachment",
        FishingDepotFloatSupport.UnknownRatings => "fishing-depot-float-unknown-ratings",
        FishingDepotFloatSupport.UnknownSpoolCapacity => "fishing-depot-float-unknown-spool",
        _ => "fishing-depot-float-incomplete",
    });

    // Every attachment shows the same whole-rig metrics. Unknown is never equivalent to zero.
    private string Aggregate(FishingDepotRigStats next, FishingDepotRigStats? before = null)
    {
        var values = Loc.GetString("fishing-depot-rig-support", ("status", SupportName(next.Support)));
        if (before is { } prior && prior.Support != next.Support)
            values = Loc.GetString("fishing-depot-rig-support-change", ("from", SupportName(prior.Support)),
                ("to", SupportName(next.Support)));

        if (next.LimitKgf is { } last)
        {
            var part = LimitPartName(next.LimitPart);
            var known = Loc.GetString("fishing-depot-break-known", ("value", DisplayNumber(last)), ("part", part));
            values += "\n" + (before?.LimitKgf is not { } first
                ? before is null ? known : Loc.GetString("fishing-depot-rig-from-unknown", ("value", known))
                : first == last && before?.LimitPart == next.LimitPart
                ? Loc.GetString("fishing-depot-break-unchanged", ("value", DisplayNumber(last)), ("part", part))
                : Loc.GetString("fishing-depot-break-changed", ("from", DisplayNumber(first)),
                    ("to", DisplayNumber(last)), ("part", part)));
        }
        else
        {
            var unknown = Loc.GetString(before is null ? "fishing-depot-break-current-unknown" : "fishing-depot-break-unknown");
            values += "\n" + (before is { LimitKgf: { } limit } old
                ? Loc.GetString("fishing-depot-rig-to-unknown", ("value", Loc.GetString("fishing-depot-break-known",
                    ("value", DisplayNumber(limit)), ("part", LimitPartName(old.LimitPart)))), ("unknown", unknown))
                : unknown);
        }

        if (next.LoadedLineM is { } loaded)
        {
            var known = Loc.GetString("fishing-depot-rear-pair-capacity", ("length", DisplayNumber(loaded)));
            values += "\n" + (before is { } old && old.LoadedLineM is null
                ? Loc.GetString("fishing-depot-rig-from-unknown", ("value", known))
                : before?.LoadedLineM is { } oldLoaded && oldLoaded != loaded
                ? Loc.GetString("fishing-depot-rear-pair-capacity-change",
                    ("from", DisplayNumber(oldLoaded)), ("to", DisplayNumber(loaded)))
                : known);
        }
        else
        {
            var unknown = Loc.GetString(next.RatedPairInvolved || before?.RatedPairInvolved == true
                ? "fishing-depot-rear-pair-capacity-unknown" : "fishing-depot-loaded-line-unknown");
            values += "\n" + (before?.LoadedLineM is { } oldLoaded
                ? Loc.GetString("fishing-depot-rig-to-unknown", ("value", Loc.GetString("fishing-depot-rear-pair-capacity",
                    ("length", DisplayNumber(oldLoaded)))), ("unknown", unknown))
                : unknown);
        }

        var cast = DescribeCast(next.BaseCastTiles, before?.BaseCastTiles);
        values += "\n" + (before is { BaseCastTiles: null } && next.BaseCastTiles is not null
            ? Loc.GetString("fishing-depot-rig-from-unknown", ("value", cast))
            : before?.BaseCastTiles is { } oldCast && next.BaseCastTiles is null
                ? Loc.GetString("fishing-depot-rig-to-unknown", ("value", DescribeCast(oldCast)), ("unknown", cast))
                : cast);
        values += "\n" + Metric("fishing-depot-rig-max-drag", next.MaxDragKgf, before?.MaxDragKgf, before != null);
        values += "\n" + Metric("fishing-depot-rig-pickup", next.PickupCm, before?.PickupCm, before != null);
        values += "\n" + Metric("fishing-depot-rig-retrieve", next.RetrieveTilesPerSecond, before?.RetrieveTilesPerSecond, before != null);
        var safe = SafeDrag(next);
        var previousSafe = before is { } earlier ? SafeDrag(earlier) : null;
        values += "\n" + (previousSafe != null && previousSafe != safe
            ? Loc.GetString("fishing-depot-rig-value-change", ("label", Loc.GetString("fishing-depot-rig-safe-drag")),
                ("from", previousSafe), ("to", safe))
            : Loc.GetString("fishing-depot-rig-value", ("label", Loc.GetString("fishing-depot-rig-safe-drag")), ("value", safe)));
        return values;

        string SafeDrag(FishingDepotRigStats stats) => stats.SafeDragClick is { } click && stats.SafeDragKgf is { } kgf
            ? Loc.GetString("fishing-depot-rig-drag-setting", ("click", click), ("steps", stats.DragSteps),
                ("kgf", DisplayNumber(Math.Round(kgf, 3))))
            : Loc.GetString("fishing-depot-rig-unknown");
    }

    private string Metric(string label, double? next, double? before, bool compare)
    {
        var name = Loc.GetString(label);
        string Format(double? value) => value is { } known
            ? DisplayNumber(Math.Round(known, 3)) : Loc.GetString("fishing-depot-rig-unknown");
        return compare && next != before
            ? Loc.GetString("fishing-depot-rig-value-change", ("label", name), ("from", Format(before)), ("to", Format(next)))
            : Loc.GetString("fishing-depot-rig-value", ("label", name), ("value", Format(next)));
    }

    private string DescribeCast(double? next, double? before = null)
    {
        if (next is not { } cast)
            return Loc.GetString("fishing-depot-base-cast-unknown");
        if (before is { } oldCast && oldCast != cast)
            return Loc.GetString("fishing-depot-base-cast",
                ("from", DisplayNumber(Math.Round(oldCast, 1))), ("to", DisplayNumber(Math.Round(cast, 1))),
                ("fromM", DisplayNumber(Math.Round(oldCast * MetresPerTile, 1))), ("toM", DisplayNumber(Math.Round(cast * MetresPerTile, 1))));
        return Loc.GetString("fishing-depot-base-cast-known",
            ("tiles", DisplayNumber(Math.Round(cast, 1))), ("metres", DisplayNumber(Math.Round(cast * MetresPerTile, 1))));
    }

    private string Compare(FishingDepotSlotPreview? slot, FishingDepotEntry? candidate)
    {
        if (slot is not { } pair)
            return string.Empty;
        // A hover/selection previews one change against the accepted draft, not the
        // original installed rod. With no candidate show the accumulated draft change.
        var previous = FishingDepotInspectorModel.MeasurePlan(_snapshot, proposed: candidate != null);
        var next = FishingDepotInspectorModel.MeasurePlan(_snapshot, proposed: true, candidate: candidate);
        var baseline = candidate != null ? pair.Proposed : pair.Installed;
        var before = baseline?.Prototype;
        var after = candidate is { } preview ? preview.Prototype : pair.Proposed?.Prototype;
        var comparison = Loc.GetString("fishing-depot-compare-other",
            ("first", baseline?.Name ?? Loc.GetString("fishing-depot-empty")),
            ("second", candidate is { } choice ? choice.Name : pair.Proposed?.Name ?? Loc.GetString("fishing-depot-empty")));

        // Reel pickup and drag already appear once in the authoritative aggregate below.
        if (pair.Slot == FishingRigSlot.Body && FishingGearWikiRatings.Rod(before) is { } oldRod &&
            FishingGearWikiRatings.Rod(after) is { } newRod)
            comparison += "\n" + Loc.GetString("fishing-depot-compare-blank",
                ("oldLength", DisplayNumber(oldRod.LengthM)), ("newLength", DisplayNumber(newRod.LengthM)),
                ("oldMin", DisplayNumber(oldRod.LineMinKgf)), ("oldMax", DisplayNumber(oldRod.LineMaxKgf)),
                ("newMin", DisplayNumber(newRod.LineMinKgf)), ("newMax", DisplayNumber(newRod.LineMaxKgf)));
        else if (pair.Slot == FishingRigSlot.Line && FishingGearWikiRatings.Line(before) is { } oldLine &&
            FishingGearWikiRatings.Line(after) is { } nextLine)
            comparison += "\n" + Loc.GetString("fishing-depot-compare-line",
                ("oldDiameter", DisplayNumber(oldLine.DiameterMm)), ("nextDiameter", DisplayNumber(nextLine.DiameterMm)),
                ("oldBreak", DisplayNumber(oldLine.BreakKgf)), ("nextBreak", DisplayNumber(nextLine.BreakKgf)));
        else if (pair.Slot != FishingRigSlot.Reel)
            comparison += "\n" + Loc.GetString("fishing-depot-compare-values",
                ("first", baseline == null ? Loc.GetString("fishing-depot-empty") : Describe(before, pair.Slot, true, previous)),
                ("second", after == null && candidate == null && pair.Proposed == null
                    ? Loc.GetString("fishing-depot-empty") : Describe(after, pair.Slot, true, next)));

        if (pair.Slot == FishingRigSlot.Line && FishingGearWikiRatings.Line(after) is { } lineRating)
        {
            comparison += "\n" + (FishingGearWikiRatings.Line(before) is { } priorLine && priorLine.SpoolM != lineRating.SpoolM
                ? Loc.GetString("fishing-depot-line-spool-change", ("from", DisplayNumber(Math.Round(priorLine.SpoolM, 2))),
                    ("to", DisplayNumber(Math.Round(lineRating.SpoolM, 2))))
                : Loc.GetString("fishing-depot-line-spool", ("length", DisplayNumber(Math.Round(lineRating.SpoolM, 2)))));
        }

        return comparison + "\n" + Aggregate(next, previous);
    }

    private static FishingDepotSortField DefaultSort(FishingRigSlot slot) => slot switch
    {
        FishingRigSlot.Reel => FishingDepotSortField.ReelDrag,
        FishingRigSlot.Line => FishingDepotSortField.LineBreak,
        FishingRigSlot.Body => FishingDepotSortField.BlankLength,
        _ => FishingDepotSortField.Name,
    };

    private static (FishingDepotSortField, bool) NextSort(FishingRigSlot? slot, FishingDepotSortField value, bool desc)
    {
        FishingDepotSortField[] fields = slot switch
        {
            FishingRigSlot.Reel => [FishingDepotSortField.ReelDrag, FishingDepotSortField.ReelPickup, FishingDepotSortField.Name],
            FishingRigSlot.Line => [FishingDepotSortField.LineBreak, FishingDepotSortField.LineDiameter, FishingDepotSortField.Name],
            FishingRigSlot.Body => [FishingDepotSortField.BlankLength, FishingDepotSortField.Name],
            _ => [FishingDepotSortField.Name],
        };
        var index = Array.IndexOf(fields, value);
        if (index < 0)
            return (fields[0], true);
        return desc ? (value, false) : (fields[(index + 1) % fields.Length], true);
    }

    private static string SortLabel(FishingDepotSortField field, bool desc)
    {
        var label = Loc.GetString(field switch
        {
            FishingDepotSortField.ReelDrag => "fishing-depot-sort-drag",
            FishingDepotSortField.ReelPickup => "fishing-depot-sort-pickup",
            FishingDepotSortField.LineBreak => "fishing-depot-sort-break",
            FishingDepotSortField.LineDiameter => "fishing-depot-sort-diameter",
            FishingDepotSortField.BlankLength => "fishing-depot-sort-length",
            _ => "fishing-depot-sort-name",
        });
        return label + (desc ? " ↓" : " ↑");
    }

    private static string ShortSlotName(FishingRigSlot slot)
        => slot == FishingRigSlot.Terminal ? Loc.GetString("fishing-depot-slot-terminal-short") : SlotName(slot);

    internal static string SlotName(FishingRigSlot slot) => Loc.GetString(slot switch
    {
        FishingRigSlot.Body => "fishing-depot-slot-body",
        FishingRigSlot.Reel => "fishing-depot-slot-reel",
        FishingRigSlot.Line => "fishing-depot-slot-line",
        FishingRigSlot.Terminal => "fishing-depot-slot-terminal",
        FishingRigSlot.Float => "fishing-depot-slot-float",
        _ => "fishing-depot-slot-accessory",
    });

    private static string? CompletionLabel(FishingDepotCommand? command) => command switch
    {
        FishingDepotCommand.Stage => Loc.GetString("fishing-depot-draft-updated"),
        FishingDepotCommand.Cancel => Loc.GetString("fishing-depot-draft-cancelled"),
        FishingDepotCommand.Commit => Loc.GetString("fishing-depot-output-ready"),
        FishingDepotCommand.Collect => Loc.GetString("fishing-depot-output-collected"),
        _ => null,
    };

    private static string? FormatResult(FishingDepotResult? result) => result switch
    {
        null or FishingDepotResult.Success => null,
        FishingDepotResult.MissingLink => Loc.GetString("fishing-depot-missing-link"),
        FishingDepotResult.AmbiguousLink => Loc.GetString("fishing-depot-ambiguous-link"),
        FishingDepotResult.Reserved => Loc.GetString("fishing-depot-reserved"),
        FishingDepotResult.Incompatible => Loc.GetString("fishing-depot-incompatible"),
        FishingDepotResult.Stale => Loc.GetString("fishing-depot-stale"),
        FishingDepotResult.Full => Loc.GetString("fishing-depot-full"),
        FishingDepotResult.OutputOccupied => Loc.GetString("fishing-depot-output-occupied"),
        FishingDepotResult.NoFreeHand => Loc.GetString("fishing-depot-no-hand"),
        _ => Loc.GetString("fishing-depot-unavailable"),
    };

    private static FishingDepotBoardButton Button(string key, Action action, bool primary = false)
    {
        var button = new FishingDepotBoardButton { Text = Loc.GetString(key), Primary = primary, MinHeight = 25 };
        button.Activated += action;
        return button;
    }

    private static BoxContainer Stack(int gap) =>
        new() { Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = gap };

    private static BoxContainer Horizontal(int gap) =>
        new() { Orientation = BoxContainer.LayoutOrientation.Horizontal, SeparationOverride = gap };

    private static WrapContainer Wrapped(int gap) =>
        new() { LayoutAxis = Axis.Horizontal, SeparationOverride = gap, CrossSeparationOverride = gap };

    private static StyleBoxFlat Frame(Color fill) =>
        new(fill) { BorderColor = Edge, BorderThickness = new Thickness(1) };
}
