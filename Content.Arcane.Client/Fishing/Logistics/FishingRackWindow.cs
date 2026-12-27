using System.Globalization;
using System.Linq;
using System.Numerics;
using Content.Arcane.Shared.Fishing.Logistics;
using Content.Client.Localizations;
using Content.Client.UserInterface.ControlExtensions;
using Content.Client.UserInterface.Controls;
using Content.Shared.Input;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Input;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Input;

namespace Content.Arcane.Client.Fishing.Logistics;

/// <summary>
/// A compact physical inventory with exact-row selection. Filtering, sorting, paging and focus
/// belong to this window only; every transfer is an intent verified by the server.
/// </summary>
public sealed partial class FishingRackWindow : FancyWindow
{
    private const int CompactPageSize = 2;
    private static readonly Color TextColor = Color.FromHex("#EBEFEC");
    private static readonly Color HintColor = Color.FromHex("#CDD8D5");
    private static readonly Color Accent = Color.FromHex("#E6C58E");
    private static readonly Color Shell = Color.FromHex("#343D43");
    private static readonly Color Edge = Color.FromHex("#697E87");
    private static readonly StyleBoxFlat Surface = Frame(Shell, Edge);
    private static readonly StyleBoxFlat RowSurface = Frame(Color.FromHex("#45565D"), Color.FromHex("#778B94"));
    private static readonly StyleBoxFlat SelectedSurface = Frame(Color.FromHex("#655944"), Accent);

    [Dependency] private DynamicLocalizationManager _localization = default!;
    [Dependency] private ILocalizationManager _loc = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IEntitySystemManager _systems = default!;
    [Dependency] private IInputManager _input = default!;

    private readonly LineEdit _search = new() { HorizontalExpand = true, MinWidth = 108 };
    private readonly OptionButton _category = new() { MinWidth = 100, CanKeyboardFocus = true, KeyboardFocusOnClick = true };
    private readonly OptionButton _sort = new() { MinWidth = 100, CanKeyboardFocus = true, KeyboardFocusOnClick = true };
    private readonly Label _capacity = new() { FontColorOverride = HintColor };
    private readonly Label _pageLabel = new() { FontColorOverride = HintColor, HorizontalExpand = true, Align = Label.AlignMode.Center };
    private readonly BoxContainer _rows = new() { Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = 3 };
    private readonly ScrollContainer _rowScroll = new() { HScrollEnabled = false, VerticalExpand = true, HorizontalExpand = true };
    private readonly ScrollContainer _detailScroll = new()
    {
        HScrollEnabled = false,
        VerticalExpand = true,
        CanKeyboardFocus = true,
        KeyboardFocusOnClick = true,
    };
    private readonly TextureRect _preview = new()
    {
        SetSize = new Vector2(112),
        MaxSize = new Vector2(112),
        Stretch = TextureRect.StretchMode.KeepAspectCentered,
        CanShrink = true,
        Visible = false,
        HorizontalAlignment = HAlignment.Center,
        MouseFilter = MouseFilterMode.Ignore,
    };
    private readonly RichTextLabel _selection = new() { Name = "RackSelection", HorizontalExpand = true };
    private readonly RichTextLabel _feedback = new() { Name = "RackFeedback", HorizontalExpand = true };
    private readonly RichTextLabel _hint = new() { HorizontalExpand = true };

    internal readonly Button PreviousPage = ActionButton();
    internal readonly Button NextPage = ActionButton();
    internal readonly Button TakeSelected = ActionButton();
    internal readonly Button PutHeld = ActionButton();
    internal readonly Button CloseWindow = ActionButton();

    private readonly List<(NetEntity Item, RackRowButton Button)> _rowControls = [];
    private FishingRackSnapshotMessage? _snapshot;
    private FishingRackUiFeedback? _lastFeedback;
    private FishingRackUiRow? _requestedTake;
    private FishingRackUiRow? _lastTaken;
    private FishingRackHandDestination _takeDestination;
    private NetEntity? _selected;
    private int _page;
    private int _pageSize = CompactPageSize;
    private bool _fitAfterLayout;
    private Control? _resizeParent;
    private int _categoryId;
    private int _sortId;
    private bool _pending;

    internal FishingRackSnapshotMessage? CurrentSnapshot => _snapshot;
    internal FishingRackUiFeedback? LastFeedback => _lastFeedback;
    public event Action<NetEntity, ulong>? TakeRequested;
    public event Action<NetEntity>? DepositRequested;

    public FishingRackWindow()
    {
        IoCManager.InjectDependencies(this);
        HelpGuidebookIds = new() { new("ArcaneFishingLoadingRack") };
        MinSize = new Vector2(435, 285);
        SetSize = new Vector2(620, 430);
        ApplyRackChrome();
        TakeSelected.HorizontalExpand = true;
        PutHeld.HorizontalExpand = true;

        var navigation = new BoxContainer
        {
            SeparationOverride = 4,
            Children = { PreviousPage, _pageLabel, NextPage },
        };
        _filterChoices.Children.Add(_category);
        _filterChoices.Children.Add(_sort);
        _filterChoices.Children.Add(_onlyFree);
        _filters.Children.Add(_search);
        _filters.Children.Add(_filterChoices);
        _rowScroll.AddChild(_rows);
        _stockDropBorder.AddChild(_rowScroll);
        _detailScroll.AddChild(new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            Margin = new Thickness(8),
            SeparationOverride = 6,
            Children = { _preview, _selection },
        });

        var list = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            HorizontalExpand = true,
            VerticalExpand = true,
            SeparationOverride = 6,
            Children = { _stockDropBorder, navigation },
        };
        var body = new BoxContainer
        {
            SeparationOverride = 12,
            VerticalExpand = true,
            Children =
            {
                list,
                _detailPanel,
            },
        };

        _detailPanel.AddChild(new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            VerticalExpand = true,
            Children = { _detailScroll, _handCard },
        });
        XamlChildren.Add(new PanelContainer
        {
            PanelOverride = Surface,
            ModulateSelfOverride = Color.White,
            Margin = new Thickness(5),
            Children =
            {
                new BoxContainer
                {
                    Orientation = BoxContainer.LayoutOrientation.Vertical,
                    Margin = new Thickness(6),
                    SeparationOverride = 4,
                    Children =
                    {
                        _capacity, _filters, body, _feedback,
                        new BoxContainer { SeparationOverride = 7, Children = { CloseWindow, PutHeld, TakeSelected } },
                        _hint,
                    },
                },
            },
        });

        _search.OnTextChanged += _ => { _page = 0; RedrawRows(); };
        _search.OnTabComplete += _ => MoveFocus(_search, _input.IsKeyDown(Keyboard.Key.Shift) ? -1 : 1);
        // LineEdit handles TextTabComplete itself. Handle the two actual navigation bindings too:
        // the Shift+Tab modifier combo takes precedence over the unmodified TextTabComplete binding.
        _search.OnKeyBindDown += args =>
        {
            if (!_search.HasKeyboardFocus() || !TryNavigationDirection(args.Function, out var direction))
                return;
            args.Handle();
            MoveFocus(_search, direction);
        };
        _category.OnItemSelected += args => { _categoryId = args.Id; _category.SelectId(args.Id); _page = 0; RedrawRows(); };
        _sort.OnItemSelected += args => { _sortId = args.Id; _sort.SelectId(args.Id); _page = 0; RedrawRows(); };
        _category.HorizontalExpand = true;
        _sort.HorizontalExpand = true;
        _onlyFree.OnToggled += args => { _freeOnly = args.Pressed; _page = 0; RedrawRows(); };
        WireFocus(_onlyFree);
        _onlyFree.OnKeyBindDown += args =>
        {
            if (args.Function != EngineKeyFunctions.TextSubmit || !_onlyFree.HasKeyboardFocus())
                return;
            args.Handle();
            _freeOnly = !_freeOnly;
            _onlyFree.Pressed = _freeOnly;
            _page = 0;
            RedrawRows();
        };
        ConfigureHandCard();
        WireFocus(_category);
        WireFocus(_sort);
        WireFocus(_detailScroll);
        _detailScroll.OnKeyBindDown += args =>
        {
            if (!_detailScroll.HasKeyboardFocus() ||
                args.Function != EngineKeyFunctions.TextCursorUp && args.Function != EngineKeyFunctions.TextCursorDown)
            {
                return;
            }

            var step = args.Function == EngineKeyFunctions.TextCursorUp ? -30 : 30;
            _detailScroll.VScrollTarget = Math.Max(0, _detailScroll.VScrollTarget + step);
            args.Handle();
        };
        _category.OnKeyBindDown += args => CycleOption(args, _category, category: true);
        _sort.OnKeyBindDown += args => CycleOption(args, _sort, category: false);

        WireAction(PreviousPage, () => { _page--; _rowScroll.SetScrollValue(Vector2.Zero); RedrawRows(); });
        WireAction(NextPage, () => { _page++; _rowScroll.SetScrollValue(Vector2.Zero); RedrawRows(); });
        WireAction(TakeSelected, RequestTake);
        WireAction(PutHeld, RequestDeposit);
        WireAction(CloseWindow, Close);

        // FancyWindow already wires the mouse click on HelpButton. Only add keyboard focus/Enter.
        HelpButton.CanKeyboardFocus = true;
        HelpButton.KeyboardFocusOnClick = true;
        WireFocus(HelpButton);
        HelpButton.OnKeyBindDown += args =>
        {
            if (args.Function != EngineKeyFunctions.TextSubmit || !HelpButton.HasKeyboardFocus() ||
                HelpButton.Disabled || !HelpButton.Visible)
            {
                return;
            }

            args.Handle();
            Help();
        };
        OnResized += QueueResponsiveRows;

        LocalizeControls();
        RedrawRows();
    }

    protected override void EnteredTree()
    {
        base.EnteredTree();
        _localization.CultureChanged += OnCultureChanged;
        _input.OnKeyBindingAdded += OnRackBindingChanged;
        _input.OnKeyBindingRemoved += OnRackBindingChanged;
        _input.OnInputModeChanged += LocalizeFeedback;
        _resizeParent = Parent;
        if (_resizeParent != null)
            _resizeParent.OnResized += QueueResponsiveRows;
        LocalizeControls();
        RedrawRows();
    }

    protected override void ExitedTree()
    {
        CancelDrag();
        _localization.CultureChanged -= OnCultureChanged;
        _input.OnKeyBindingAdded -= OnRackBindingChanged;
        _input.OnKeyBindingRemoved -= OnRackBindingChanged;
        _input.OnInputModeChanged -= LocalizeFeedback;
        if (_resizeParent != null)
            _resizeParent.OnResized -= QueueResponsiveRows;
        _resizeParent = null;
        _fitAfterLayout = false;
        base.ExitedTree();
    }

    protected override void Opened()
    {
        base.Opened();
        FitWindow();
        // BaseWindow.OpenCenteredAt reads DesiredSize before the next layout pass.
        if (ViewportSize() is { } viewport)
            Measure(viewport);
        QueueResponsiveRows();
        _search.GrabKeyboardFocus();
    }

    protected override void UIScaleChanged()
    {
        base.UIScaleChanged();
        QueueResponsiveRows();
    }

    private void QueueResponsiveRows()
    {
        FitWindow();
        // BaseWindow can relocate with the prior arrangement during parent resize.
        _fitAfterLayout = true;
    }

    private void UpdateResponsiveRows()
    {
        if (!_fitAfterLayout)
            return;

        _fitAfterLayout = false;
        FitWindow();
        if (!IsOpen || Size.X <= 0 || Size.Y <= 0)
            return;

        _filters.Orientation = Size.X < 550 ? BoxContainer.LayoutOrientation.Vertical : BoxContainer.LayoutOrientation.Horizontal;
        var compact = Size.X < 550 || Size.Y < 385;
        var inspectorWidth = compact ? 144 : 172;
        if (_detailPanel.MinWidth != inspectorWidth || _detailPanel.MaxWidth != inspectorWidth)
            _detailPanel.MinWidth = _detailPanel.MaxWidth = inspectorWidth;
        var portraitSize = new Vector2(compact ? 44 : 112);
        if (_preview.SetSize != portraitSize || _preview.MaxSize != portraitSize)
            _preview.SetSize = _preview.MaxSize = portraitSize;
        var pageSize = Math.Clamp((int) Math.Floor((_rowScroll.Size.Y + 3) / 32), CompactPageSize, 8);
        if (_pageSize == pageSize)
            return;

        _page = _page * _pageSize / pageSize;
        _pageSize = pageSize;
        RedrawRows(keepSelectedPage: true);
    }

    private void OnCultureChanged(CultureInfo before, CultureInfo after)
    {
        LocalizeControls();
        RedrawRows();
    }

    internal void SetSnapshot(FishingRackSnapshotMessage snapshot)
    {
        if (snapshot.Binding == 0)
            return;

        if (_snapshot is { } old)
        {
            if (snapshot.Binding < old.Binding || snapshot.Binding == old.Binding &&
                (snapshot.Generation < old.Generation || snapshot.Generation == old.Generation &&
                 snapshot.Capacity == old.Capacity && snapshot.Used == old.Used &&
                 snapshot.Rows.AsSpan().SequenceEqual(old.Rows)))
            {
                return;
            }

            if (snapshot.Binding > old.Binding)
            {
                // The old action was retired with its viewer, even if stock did not
                // change. Preserve the user's search/filter/sort, not stale selection.
                _pending = false;
                _lastFeedback = null;
                _requestedTake = _lastTaken = null;
                _takeDestination = FishingRackHandDestination.Unknown;
                _selected = null;
                _page = 0;
                LocalizeFeedback();
            }
        }

        _snapshot = snapshot;
        RedrawRows();
    }

    internal void SetFeedback(FishingRackFeedbackMessage feedback)
    {
        _pending = false;
        _lastFeedback = feedback.Feedback;
        // Bind the receipt to the exact row already visible to this viewer, even if a
        // refreshed snapshot has removed it. A stale/foreign UID cannot name another item.
        _lastTaken = feedback.Feedback == FishingRackUiFeedback.Taken &&
            _requestedTake is { } requested && feedback.TakenItem == requested.Item ? requested : null;
        _requestedTake = null;
        _takeDestination = _lastTaken != null ? feedback.Destination : FishingRackHandDestination.Unknown;
        LocalizeFeedback();
        UpdateSelection();
    }

    private void LocalizeControls()
    {
        Title = Loc.GetString("arcane-fishing-rack-title");
        _search.PlaceHolder = Loc.GetString("arcane-fishing-rack-search");
        _category.ToolTip = Loc.GetString("arcane-fishing-rack-filter");
        _sort.ToolTip = Loc.GetString("arcane-fishing-rack-sort");
        _category.Clear();
        _category.AddItem(Loc.GetString("arcane-fishing-rack-all"), 0);
        foreach (var category in Enum.GetValues<RackFilter>().Skip(1))
            _category.AddItem(FilterName(category), (int) category);
        _category.SelectId(_categoryId);
        _sort.Clear();
        _sort.AddItem(Loc.GetString("arcane-fishing-rack-sort-name"), 0);
        _sort.AddItem(Loc.GetString("arcane-fishing-rack-sort-free"), 1);
        _sort.AddItem(Loc.GetString("arcane-fishing-rack-sort-count"), 2);
        _sort.SelectId(_sortId);
        _onlyFree.Text = Loc.GetString("arcane-fishing-rack-only-free");
        _onlyFree.ToolTip = Loc.GetString("arcane-fishing-rack-only-free-tip");
        _onlyFree.Pressed = _freeOnly;
        RefreshHeld(force: true);
        PreviousPage.Text = Loc.GetString("arcane-fishing-rack-prev");
        NextPage.Text = Loc.GetString("arcane-fishing-rack-next");
        PutHeld.Text = Loc.GetString("arcane-fishing-rack-put");
        TakeSelected.Text = Loc.GetString("arcane-fishing-rack-take");
        CloseWindow.Text = Loc.GetString("arcane-fishing-rack-close");
        HelpButton.ToolTip = Loc.GetString("arcane-fishing-rack-help");
        SetText(_hint, Loc.GetString("arcane-fishing-rack-hint"), HintColor);
        LocalizeFeedback();
    }

    private void OnRackBindingChanged(IKeyBinding binding)
    {
        if (binding.Function == ContentKeyFunctions.SwapHands)
            LocalizeFeedback();
    }

    private string? SwapHandsBinding()
    {
        if (!_input.TryGetKeyBinding(ContentKeyFunctions.SwapHands, out var binding) || binding == null)
            return null;

        // Use the real chord, including modifier names. Headless/other backends can omit a
        // display name, so preserve the actual registered key IDs as the HUD already does.
        var names = new List<string>(4);
        var fallback = false;
        foreach (var key in new[] { binding.Mod3, binding.Mod2, binding.Mod1, binding.BaseKey })
        {
            if (key == Keyboard.Key.Unknown)
                continue;
            var name = _input.GetKeyName(key);
            if (string.IsNullOrWhiteSpace(name))
            {
                name = key.ToString();
                fallback = true;
            }
            names.Add(name);
        }
        return names.Count == 0 ? null : fallback ? string.Join("+", names) : binding.GetKeyString();
    }

    private void LocalizeFeedback()
    {
        if (!_pending && _lastFeedback == FishingRackUiFeedback.Taken && _lastTaken is { } row)
        {
            var name = DisplayName(row);
            if (_takeDestination == FishingRackHandDestination.Active)
            {
                SetText(_feedback, Loc.GetString("arcane-fishing-rack-taken-active", ("name", name)), TextColor);
                return;
            }
            if (_takeDestination == FishingRackHandDestination.Other)
            {
                var binding = SwapHandsBinding();
                SetText(_feedback, binding == null
                    ? Loc.GetString("arcane-fishing-rack-taken-other-unbound", ("name", name))
                    : Loc.GetString("arcane-fishing-rack-taken-other", ("name", name), ("key", binding)), TextColor);
                return;
            }
        }

        var key = _pending ? "arcane-fishing-rack-pending" : _lastFeedback switch
        {
            FishingRackUiFeedback.Taken => "arcane-fishing-rack-taken",
            FishingRackUiFeedback.Deposited => "arcane-fishing-rack-deposited",
            FishingRackUiFeedback.Unavailable => "arcane-fishing-rack-unavailable",
            FishingRackUiFeedback.Stale => "arcane-fishing-rack-stale",
            FishingRackUiFeedback.Reserved => "arcane-fishing-rack-reserved",
            FishingRackUiFeedback.NoFreeHand => "arcane-fishing-rack-no-hand",
            FishingRackUiFeedback.InvalidItem => "arcane-fishing-rack-invalid",
            FishingRackUiFeedback.Full => "arcane-fishing-rack-full",
            FishingRackUiFeedback.TransferFailed => "arcane-fishing-rack-failed",
            _ => "arcane-fishing-rack-ready",
        };
        SetText(_feedback, Loc.GetString(key), TextColor);
    }

    private void RedrawRows(bool keepSelectedPage = false)
    {
        // The dragged source may be disposed, hidden or reserved by a refreshed snapshot.
        CancelDrag();
        // Preserve keyboard focus by exact UID if a periodic snapshot refresh changes the list.
        NetEntity? focused = null;
        foreach (var row in _rowControls)
        {
            if (row.Button.HasKeyboardFocus())
                focused = row.Item;
        }
        _rowControls.Clear();
        _rows.DisposeAllChildren();

        var query = _search.Text.Trim();
        var matches = (_snapshot?.Rows ?? []).Where(row =>
            MatchesFilter(row) && (!_freeOnly || !row.Reserved) &&
            (query.Length == 0 || SearchText(row).Contains(query, StringComparison.CurrentCultureIgnoreCase)));
        var sorted = (_sortId switch
        {
            1 => matches.OrderBy(row => row.Reserved).ThenBy(DisplayName, StringComparer.CurrentCultureIgnoreCase),
            2 => matches.OrderByDescending(row => row.Count).ThenBy(DisplayName, StringComparer.CurrentCultureIgnoreCase),
            _ => matches.OrderBy(DisplayName, StringComparer.CurrentCultureIgnoreCase),
        }).ThenBy(row => row.Item.ToString(), StringComparer.Ordinal).ToArray();

        var pages = Math.Max(1, (sorted.Length + _pageSize - 1) / _pageSize);
        if (keepSelectedPage && _selected is { } selected)
        {
            var selectedIndex = Array.FindIndex(sorted, row => row.Item == selected);
            if (selectedIndex >= 0)
                _page = selectedIndex / _pageSize;
        }

        _page = Math.Clamp(_page, 0, pages - 1);
        var visible = sorted.Skip(_page * _pageSize).Take(_pageSize).ToArray();
        if (_selected != null && !visible.Any(row => row.Item == _selected))
            _selected = null;

        for (var index = 0; index < visible.Length; index++)
        {
            var row = visible[index];
            var button = CreateRow(row, index);
            _rows.AddChild(button);
            _rowControls.Add((row.Item, button));
        }

        if (visible.Length == 0)
        {
            // A missing snapshot is not an empty rack. Used counts the actual stock bins;
            // a nonempty rack with no visible rows may have a filter or inaccessible row.
            var key = _snapshot == null ? "arcane-fishing-rack-loading" :
                _snapshot.Used == 0 ? "arcane-fishing-rack-empty-storage" : "arcane-fishing-rack-empty";
            var empty = new RichTextLabel
            {
                HorizontalExpand = true,
                Margin = new Thickness(6, 4),
                MouseFilter = MouseFilterMode.Ignore,
            };
            empty.SetMessage(Loc.GetString(key), HintColor);
            _rows.AddChild(empty);
        }

        _capacity.Text = _snapshot is { } snapshot
            ? Loc.GetString("arcane-fishing-rack-capacity", ("used", snapshot.Used), ("capacity", snapshot.Capacity))
            : Loc.GetString("arcane-fishing-rack-loading");
        _pageLabel.Text = Loc.GetString("arcane-fishing-rack-page", ("page", _page + 1), ("count", pages));
        PreviousPage.Disabled = _page == 0;
        NextPage.Disabled = _page + 1 >= pages;
        UpdateSelection();

        if (focused is { } item)
        {
            var control = _rowControls.FirstOrDefault(row => row.Item == item).Button;
            if (control != null)
                FocusControl(control);
            else
                _search.GrabKeyboardFocus();
        }

        if (PreviousPage.Disabled && PreviousPage.HasKeyboardFocus() || NextPage.Disabled && NextPage.HasKeyboardFocus())
            FocusAvailableRow();
    }

    private RackRowButton CreateRow(FishingRackUiRow row, int index)
    {
        var item = DisplayName(row);
        var button = new RackRowButton
        {
            Name = $"RackStockRow{index}",
            StyleBoxOverride = RowSurface,
            ModulateSelfOverride = Color.White,
            CanKeyboardFocus = true,
            KeyboardFocusOnClick = true,
            DefaultCursorShape = CursorShape.Hand,
            MinHeight = 29,
            HorizontalExpand = true,
            ToolTip = Details(row),
            TooltipSupplier = RackTooltip,
            Children =
            {
                new BoxContainer
                {
                    MouseFilter = MouseFilterMode.Ignore,
                    Margin = new Thickness(5, 2),
                    SeparationOverride = 6,
                    Children =
                    {
                        new TextureRect
                        {
                            Texture = Icon(row),
                            SetSize = new Vector2(24, 24),
                            Stretch = TextureRect.StretchMode.KeepAspectCentered,
                            MouseFilter = MouseFilterMode.Ignore,
                        },
                        new Label
                        {
                            Text = item,
                            ClipText = true,
                            HorizontalExpand = true,
                            VerticalAlignment = VAlignment.Center,
                            MouseFilter = MouseFilterMode.Ignore,
                            FontColorOverride = TextColor,
                        },
                        new Label
                        {
                            Text = row.Reserved ? Loc.GetString("arcane-fishing-rack-reserved-short")
                                : Loc.GetString("arcane-fishing-rack-quantity", ("count", row.Count)),
                            VerticalAlignment = VAlignment.Center,
                            MouseFilter = MouseFilterMode.Ignore,
                            FontColorOverride = HintColor,
                        },
                    },
                },
            },
        };

        WireAction(button, () => Select(row.Item));
        WireDragSource(button, () => CreateStockDrag(row.Item));
        button.OnKeyBindDown += args =>
        {
            if (!button.HasKeyboardFocus() ||
                args.Function != EngineKeyFunctions.TextCursorUp && args.Function != EngineKeyFunctions.TextCursorDown)
            {
                return;
            }

            var focusedIndex = _rowControls.FindIndex(candidate => candidate.Item == row.Item);
            var next = focusedIndex + (args.Function == EngineKeyFunctions.TextCursorUp ? -1 : 1);
            if (next >= 0 && next < _rowControls.Count)
            {
                FocusControl(_rowControls[next].Button);
                Select(_rowControls[next].Item);
            }
            args.Handle();
        };
        return button;
    }

    private void Select(NetEntity item)
    {
        if (_selected != item)
            _detailScroll.SetScrollValue(Vector2.Zero);
        _selected = item;
        UpdateSelection();
    }

    private FishingRackUiRow? Selected()
        => _selected is { } item && _snapshot is { } snapshot
            ? snapshot.Rows.Where(row => row.Item == item).Select(row => (FishingRackUiRow?) row).FirstOrDefault()
            : null;

    private void UpdateSelection()
    {
        foreach (var row in _rowControls)
            row.Button.SetSelected(row.Item == _selected);

        var selection = Selected();
        _preview.Texture = selection is { } rowItem ? PreviewIcon(rowItem) : null;
        _preview.Visible = _preview.Texture != null;
        SetText(_selection, selection is { } rowItem2 ? Details(rowItem2) : Loc.GetString("arcane-fishing-rack-select"), TextColor);
        TakeSelected.Disabled = _pending || selection is not { Reserved: false };
        PutHeld.Disabled = _pending || _snapshot == null || _held == null;
        // Pending disables the action briefly; do not jump focus during the request. After a
        // real withdrawal the row may disappear and the now-disabled Take control must not trap focus.
        if (!_pending && (TakeSelected.Disabled && TakeSelected.HasKeyboardFocus() ||
                          PutHeld.Disabled && PutHeld.HasKeyboardFocus()))
            FocusAvailableRow();
    }

    private void RequestTake()
    {
        if (_pending || Selected() is not { Reserved: false } row || _snapshot is not { } snapshot)
            return;

        _requestedTake = row;
        _pending = true;
        LocalizeFeedback();
        UpdateSelection();
        TakeRequested?.Invoke(row.Item, snapshot.Generation);
    }

    private void RequestDeposit()
    {
        // The regular accessible button sends the same exact active-hand intent as drag.
        if (ActiveHand(out _) is not { } item)
            return;
        RequestDeposit(item);
    }

    private void RequestDeposit(NetEntity item)
    {
        if (_pending || _snapshot == null || ActiveHand(out _) != item)
            return;

        _requestedTake = null;
        _pending = true;
        LocalizeFeedback();
        UpdateSelection();
        DepositRequested?.Invoke(item);
    }

    private string Details(FishingRackUiRow row)
    {
        var detail = Loc.GetString("arcane-fishing-rack-details", ("name", DisplayName(row)),
            ("category", FilterName(RowFilter(row))), ("count", row.Count),
            ("availability", Loc.GetString(row.Reserved ? "arcane-fishing-rack-reserved-short" : "arcane-fishing-rack-free")));
        var pairing = TechniqueSummary(row);
        return pairing.Length == 0 ? detail : $"{detail}\n{pairing}";
    }

    private string DisplayName(FishingRackUiRow row)
        => row.LiteralName ?? (row.PrototypeId is { } id && _prototypes.TryIndex<EntityPrototype>(id, out _)
            ? _loc.GetEntityData(id).Name
            : Loc.GetString("arcane-fishing-rack-unknown"));

    private Texture? Icon(FishingRackUiRow row)
        => row.PrototypeId is { } id && _prototypes.TryIndex<EntityPrototype>(id, out var prototype)
            ? _systems.GetEntitySystem<SpriteSystem>().GetPrototypeIcon(prototype).Default
            : null;

    private static string CategoryName(FishingRackUiCategory category) => Loc.GetString(category switch
    {
        FishingRackUiCategory.Rod => "arcane-fishing-rack-rods",
        FishingRackUiCategory.Part => "arcane-fishing-rack-parts",
        FishingRackUiCategory.Bait => "arcane-fishing-rack-bait",
        _ => "arcane-fishing-rack-ingredients",
    });

    private static Button ActionButton() => new RackActionButton()
    {
        CanKeyboardFocus = true,
        KeyboardFocusOnClick = true,
        MinHeight = 27,
    };

    private void WireAction(BaseButton button, Action action)
    {
        button.OnPressed += _ => action();
        WireFocus(button);
        button.OnKeyBindDown += args =>
        {
            if (args.Function != EngineKeyFunctions.TextSubmit || button.Disabled || !button.HasKeyboardFocus())
                return;
            args.Handle();
            action();
        };
    }

    private static bool TryNavigationDirection(BoundKeyFunction function, out int direction)
    {
        if (function == EngineKeyFunctions.GuiTabNavigateNext)
        {
            direction = 1;
            return true;
        }

        if (function == EngineKeyFunctions.GuiTabNavigatePrev)
        {
            direction = -1;
            return true;
        }

        direction = 0;
        return false;
    }

    private void WireFocus(Control control)
    {
        control.OnKeyBindDown += args =>
        {
            if (!control.HasKeyboardFocus())
                return;

            if (!TryNavigationDirection(args.Function, out var direction))
            {
                if (args.Function != EngineKeyFunctions.TextTabComplete)
                    return;
                direction = _input.IsKeyDown(Keyboard.Key.Shift) ? -1 : 1;
            }

            args.Handle();
            MoveFocus(control, direction);
        };
    }

    private void MoveFocus(Control current, int direction)
    {
        var controls = new List<Control> { _search, _category, _sort, _onlyFree };
        controls.AddRange(_rowControls.Select(row => (Control) row.Button));
        controls.AddRange(new[] { PreviousPage, NextPage }.Where(button => !button.Disabled));
        controls.Add(_detailScroll);
        controls.AddRange(new[] { CloseWindow, PutHeld, TakeSelected }.Where(button => !button.Disabled));
        if (HelpButton.Visible && !HelpButton.Disabled)
            controls.Add(HelpButton);

        var index = controls.IndexOf(current);
        var next = index < 0 ? (direction > 0 ? 0 : controls.Count - 1)
            : (index + direction + controls.Count) % controls.Count;
        FocusControl(controls[next]);
    }

    private void FocusAvailableRow()
        => FocusControl(_rowControls.Count > 0 ? _rowControls[0].Button : _search);

    private void FocusControl(Control control)
    {
        control.GrabKeyboardFocus();
        if (control is not RackRowButton rowButton)
            return;

        // A resized list can require a scrollbar. Do not leave a keyboard-selected row offscreen.
        UserInterfaceManager.DeferAction(() =>
        {
            if (!IsOpen || !_rowControls.Any(row => ReferenceEquals(row.Button, rowButton)) ||
                rowButton.GetControlScrollPosition() is not { } position)
            {
                return;
            }

            var current = _rowScroll.GetScrollValue().Y;
            if (position.Y < current)
                _rowScroll.VScrollTarget = position.Y;
            else if (position.Y + rowButton.Size.Y > current + _rowScroll.Size.Y)
                _rowScroll.VScrollTarget = position.Y + rowButton.Size.Y - _rowScroll.Size.Y;
        });
    }

    private void CycleOption(GUIBoundKeyEventArgs args, OptionButton option, bool category)
    {
        if (!option.HasKeyboardFocus() ||
            args.Function != EngineKeyFunctions.TextCursorUp && args.Function != EngineKeyFunctions.TextCursorDown)
        {
            return;
        }

        var count = category ? Enum.GetValues<RackFilter>().Length : 3;
        var id = ((category ? _categoryId : _sortId) +
            (args.Function == EngineKeyFunctions.TextCursorUp ? -1 : 1) + count) % count;
        if (category)
            _categoryId = id;
        else
            _sortId = id;
        option.SelectId(id);
        _page = 0;
        RedrawRows();
        args.Handle();
    }

    private sealed class RackRowButton : ContainerButton
    {
        private static readonly StyleBoxFlat FocusedSurface = Frame(Color.FromHex("#53676F"), TextColor);
        private bool _selected;

        public void SetSelected(bool selected)
        {
            _selected = selected;
            UpdateSurface();
        }

        protected override void KeyboardFocusEntered()
        {
            base.KeyboardFocusEntered();
            UpdateSurface();
        }

        protected override void KeyboardFocusExited()
        {
            base.KeyboardFocusExited();
            UpdateSurface();
        }

        protected override void Draw(DrawingHandleScreen handle)
        {
            base.Draw(handle);
            // The selected surface and keyboard focus are independent. In particular,
            // arrow-key selection must not erase the indication of where Enter will act.
            if (HasKeyboardFocus() && PixelSize.X > 2 && PixelSize.Y > 2)
                handle.DrawRect(UIBox2.FromDimensions(Vector2.One, (Vector2) PixelSize - 2 * Vector2.One), TextColor, false);
        }

        private void UpdateSurface()
            => StyleBoxOverride = _selected ? SelectedSurface : HasKeyboardFocus() ? FocusedSurface : RowSurface;
    }

    private static void SetText(RichTextLabel label, string text, Color color)
    {
        var message = new FormattedMessage();
        message.PushColor(color);
        message.AddText(text);
        message.Pop();
        label.SetMessage(message);
    }
}
