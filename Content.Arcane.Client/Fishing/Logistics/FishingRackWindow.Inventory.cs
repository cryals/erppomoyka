using System.Linq;
using System.Numerics;
using Content.Arcane.Shared.Fishing;
using Content.Arcane.Shared.Fishing.Logistics;
using Content.Client.Hands.Systems;
using Content.Shared.CCVar;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Configuration;
using Robust.Shared.Input;
using Robust.Shared.Map;
using Robust.Shared.Timing;

namespace Content.Arcane.Client.Fishing.Logistics;

public sealed partial class FishingRackWindow
{
    // These are view filters, not new stock classes or additional storage authority.
    private enum RackFilter : byte
    {
        All, Rod, Part, Bait, Ingredient, Body, Reel, Line, Terminal, Float, Accessory,
    }

    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IConfigurationManager _configuration = default!;

    private readonly BoxContainer _filters = new() { SeparationOverride = 5 };
    private readonly BoxContainer _filterChoices = new() { HorizontalExpand = true, SeparationOverride = 5 };
    private readonly CheckBox _onlyFree = new()
    {
        CanKeyboardFocus = true,
        KeyboardFocusOnClick = true,
    };
    private readonly PanelContainer _stockDropBorder = new()
    {
        PanelOverride = Surface,
        ModulateSelfOverride = Color.White,
        VerticalExpand = true,
        HorizontalExpand = true,
        MouseFilter = MouseFilterMode.Stop,
    };
    private readonly ContainerButton _handCard = new()
    {
        Name = "RackActiveHand",
        StyleBoxOverride = RowSurface,
        ModulateSelfOverride = Color.White,
        TooltipSupplier = RackTooltip,
        MinHeight = 32,
        HorizontalExpand = true,
    };
    private readonly TextureRect _handIcon = new()
    {
        SetSize = new Vector2(24, 24),
        Stretch = TextureRect.StretchMode.KeepAspectCentered,
        MouseFilter = MouseFilterMode.Ignore,
    };
    private readonly RichTextLabel _handName = new()
    {
        HorizontalExpand = true,
        MaxHeight = 48,
        RectClipContent = true,
        MouseFilter = MouseFilterMode.Ignore,
    };
    private readonly Label _handTitle = new()
    {
        FontColorOverride = HintColor,
        MouseFilter = MouseFilterMode.Ignore,
    };
    private bool _freeOnly;
    private NetEntity? _held;
    private string? _heldName;

    private sealed record DragIntent(NetEntity Item, ulong Binding, ulong Generation, bool FromHand,
        string Name, Texture? Icon);

    private DragIntent? _drag;
    private BaseButton? _dragSource;
    private ScreenCoordinates _dragStart;
    private PanelContainer? _dragGhost;

    private RackFilter RowFilter(FishingRackUiRow row)
    {
        if (row.Category != FishingRackUiCategory.Part)
            return row.Category switch
            {
                FishingRackUiCategory.Rod => RackFilter.Rod,
                FishingRackUiCategory.Bait => RackFilter.Bait,
                _ => RackFilter.Ingredient,
            };
        if (row.PrototypeId is not { } id || !_prototypes.TryIndex<EntityPrototype>(id, out var proto))
            return RackFilter.Part;
        if (proto.TryGetComponent<FishingRodBodyComponent>(out _))
            return RackFilter.Body;
        if (!proto.TryGetComponent<FishingTackleComponent>(out var part))
            return RackFilter.Part;
        return part.Slot switch
        {
            FishingRigSlot.Reel => RackFilter.Reel,
            FishingRigSlot.Line => RackFilter.Line,
            FishingRigSlot.Terminal => RackFilter.Terminal,
            FishingRigSlot.Float => RackFilter.Float,
            FishingRigSlot.Accessory => RackFilter.Accessory,
            _ => RackFilter.Part,
        };
    }

    private bool MatchesFilter(FishingRackUiRow row)
        => _categoryId == (int) RackFilter.All ||
           _categoryId == (int) RackFilter.Part && row.Category == FishingRackUiCategory.Part ||
           _categoryId == (int) RowFilter(row);

    private string SearchText(FishingRackUiRow row)
        => $"{DisplayName(row)} {FilterName(RowFilter(row))} {CategoryName(row.Category)} {TechniqueSummary(row)}";

    private static string FilterName(RackFilter kind) => Loc.GetString(kind switch
    {
        RackFilter.All => "arcane-fishing-rack-all",
        RackFilter.Rod => "arcane-fishing-rack-rods",
        RackFilter.Part => "arcane-fishing-rack-parts",
        RackFilter.Bait => "arcane-fishing-rack-bait",
        RackFilter.Ingredient => "arcane-fishing-rack-ingredients",
        RackFilter.Body => "arcane-fishing-rack-bodies",
        RackFilter.Reel => "arcane-fishing-rack-reels",
        RackFilter.Line => "arcane-fishing-rack-lines",
        RackFilter.Terminal => "arcane-fishing-rack-terminal",
        RackFilter.Float => "arcane-fishing-rack-floats",
        _ => "arcane-fishing-rack-accessory",
    });

    private string TechniqueSummary(FishingRackUiRow row)
    {
        // A rack has no selected rig. Show declared techniques and grade, plus the exact
        // conditional Braid Float requirement; do not promise an arbitrary complete rig will fish.
        if (row.PrototypeId is not { } id || !_prototypes.TryIndex<EntityPrototype>(id, out var proto))
            return string.Empty;
        if (proto.TryGetComponent<FishingRodBodyComponent>(out var body))
            return Loc.GetString("arcane-fishing-rack-body-techniques", ("techniques", Techniques(body.Techniques)), ("grade", body.Grade));
        if (proto.TryGetComponent<FishingTackleComponent>(out var part))
            return Loc.GetString(id == "ArcaneFishingTackleLineBraid" ? "arcane-fishing-rack-braid-float-pair" : "arcane-fishing-rack-part-techniques",
                ("techniques", Techniques(part.Techniques)), ("grade", part.MinimumBodyGrade));
        return string.Empty;
    }

    private static string Techniques(IEnumerable<FishingTechnique> techniques)
    {
        var names = techniques.OrderBy(technique => technique).Select(technique => Loc.GetString(technique switch
        {
            FishingTechnique.Float => "arcane-fishing-rack-tech-float",
            FishingTechnique.Bottom => "arcane-fishing-rack-tech-bottom",
            FishingTechnique.Spin => "arcane-fishing-rack-tech-spin",
            FishingTechnique.Fly => "arcane-fishing-rack-tech-fly",
            _ => "arcane-fishing-rack-tech-unknown",
        })).ToArray();
        return names.Length == 0 ? Loc.GetString("arcane-fishing-rack-tech-unknown") : string.Join(", ", names);
    }

    private void ConfigureHandCard()
    {
        _handCard.AddChild(new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            Margin = new Thickness(5, 3),
            SeparationOverride = 2,
            MouseFilter = MouseFilterMode.Ignore,
            Children =
            {
                new BoxContainer
                {
                    SeparationOverride = 4,
                    HorizontalExpand = true,
                    MouseFilter = MouseFilterMode.Ignore,
                    Children = { _handIcon, _handTitle },
                },
                // Full-width wrapped name, not a narrow Label next to the stock icon.
                _handName,
            },
        });
        WireDragSource(_handCard, CreateHandDrag);
    }

    private NetEntity? ActiveHand(out MetaDataComponent? metadata)
    {
        metadata = null;
        if (_systems.GetEntitySystem<HandsSystem>().GetActiveHandEntity() is not { } uid ||
            !_entities.TryGetNetEntity(uid, out var net) || !_entities.TryGetComponent<MetaDataComponent>(uid, out metadata))
        {
            return null;
        }
        return net;
    }

    private void RefreshHeld(bool force = false)
    {
        var item = ActiveHand(out var metadata);
        var name = metadata?.EntityName;
        if (!force && item == _held && name == _heldName)
            return;
        if (_drag is { FromHand: true } && item != _held)
            CancelDrag();
        _held = item;
        _heldName = name;
        _handTitle.Text = Loc.GetString("arcane-fishing-rack-active-hand");
        var displayName = name ?? Loc.GetString("arcane-fishing-rack-empty-hand");
        SetText(_handName, displayName, TextColor);
        _handCard.ToolTip = Loc.GetString("arcane-fishing-rack-hand-tip", ("name", displayName));
        // A visible engine Tooltip is a snapshot, not bound to ToolTip. Retire stale
        // "Empty" (or a previous item) when the native active hand changes.
        _handCard.HideTooltip();
        _handIcon.Texture = metadata?.EntityPrototype is { } proto
            ? _systems.GetEntitySystem<SpriteSystem>().GetPrototypeIcon(proto).Default : null;
        _handIcon.Visible = _handIcon.Texture != null;
        UpdateSelection();
    }

    private DragIntent? CreateStockDrag(NetEntity item)
    {
        if (_pending || _snapshot is not { } snapshot)
            return null;
        var found = snapshot.Rows.Where(row => row.Item == item && !row.Reserved)
            .Select(row => (FishingRackUiRow?) row).FirstOrDefault();
        return found is { } row ? new DragIntent(row.Item, snapshot.Binding, snapshot.Generation,
            false, DisplayName(row), Icon(row)) : null;
    }

    private DragIntent? CreateHandDrag()
    {
        if (_pending || _snapshot is not { } snapshot || ActiveHand(out var metadata) is not { } item)
            return null;
        var texture = metadata?.EntityPrototype is { } proto
            ? _systems.GetEntitySystem<SpriteSystem>().GetPrototypeIcon(proto).Default : null;
        return new DragIntent(item, snapshot.Binding, snapshot.Generation, true,
            metadata?.EntityName ?? Loc.GetString("arcane-fishing-rack-unknown"), texture);
    }

    private bool DragStillCurrent(DragIntent intent)
    {
        if (!IsOpen || _pending || _snapshot is not { } snapshot ||
            snapshot.Binding != intent.Binding || snapshot.Generation != intent.Generation)
            return false;
        return intent.FromHand ? ActiveHand(out _) == intent.Item :
            snapshot.Rows.Any(row => row.Item == intent.Item && !row.Reserved);
    }

    private void WireDragSource(BaseButton button, Func<DragIntent?> start)
    {
        button.OnButtonDown += args =>
        {
            if (args.Event.Function != EngineKeyFunctions.UIClick)
                return;
            CancelDrag();
            if (start() is not { } intent)
                return;
            _drag = intent;
            _dragSource = button;
            _dragStart = args.Event.PointerLocation;
        };
        button.OnButtonUp += args =>
        {
            if (args.Event.Function != EngineKeyFunctions.UIClick || !ReferenceEquals(_dragSource, button))
                return;
            var intent = _drag;
            var position = args.Event.PointerLocation;
            // Compare captured native pointer endpoints too: low-FPS drags should not
            // depend on a FrameUpdate arriving between pointer down and release.
            var moved = MovedPastDeadzone(position);
            var valid = intent != null && moved && DragStillCurrent(intent) &&
                InsideDrop(position, intent.FromHand ? _stockDropBorder : _handCard);
            CancelDrag();
            if (!valid || intent == null)
                return;
            args.Event.Handle();
            if (intent.FromHand)
                RequestDeposit(intent.Item);
            else
            {
                Select(intent.Item);
                RequestTake();
            }
        };
    }

    private bool MovedPastDeadzone(ScreenCoordinates position)
        => position.Window == _dragStart.Window && (position.Position - _dragStart.Position).Length() >
           _configuration.GetCVar(CCVars.DragDropDeadZone);

    private bool InsideDrop(ScreenCoordinates position, Control target)
    {
        if (!target.VisibleInTree || target.Window?.Id != position.Window)
            return false;
        var top = target.GlobalPixelPosition;
        var bottom = top + target.PixelSize;
        if (position.X < top.X || position.X >= bottom.X || position.Y < top.Y || position.Y >= bottom.Y)
            return false;
        // Match native inventory behavior: a covered target cannot accept a drop.
        // The drag ghost and its children ignore mouse hit testing.
        for (var hit = UserInterfaceManager.MouseGetControl(position); hit != null; hit = hit.Parent)
        {
            if (ReferenceEquals(hit, target))
                return true;
        }
        return false;
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        UpdateResponsiveRows();
        RefreshHeld();
        if (_drag is not { } intent)
            return;
        if (!DragStillCurrent(intent) || !ReferenceEquals(UserInterfaceManager.ControlFocused, _dragSource))
        {
            CancelDrag();
            return;
        }

        var position = _input.MouseScreenPosition;
        if (_dragGhost == null && !MovedPastDeadzone(position))
            return;
        if (_dragGhost == null)
        {
            _dragGhost = new PanelContainer
            {
                PanelOverride = RowSurface,
                MouseFilter = MouseFilterMode.Ignore,
                Children =
                {
                    new BoxContainer
                    {
                        Margin = new Thickness(5),
                        SeparationOverride = 5,
                        MouseFilter = MouseFilterMode.Ignore,
                        Children =
                        {
                            new TextureRect { Texture = intent.Icon, SetSize = new Vector2(32, 32),
                                Stretch = TextureRect.StretchMode.KeepAspectCentered, MouseFilter = MouseFilterMode.Ignore },
                            new Label { Text = intent.Name, FontColorOverride = TextColor, ClipText = true,
                                MaxWidth = 145, MouseFilter = MouseFilterMode.Ignore },
                        },
                    },
                },
            };
            UserInterfaceManager.PopupRoot.AddChild(_dragGhost);
        }
        LayoutContainer.SetPosition(_dragGhost, UserInterfaceManager.MousePositionScaled.Position + new Vector2(10));
        _handCard.StyleBoxOverride = !intent.FromHand && InsideDrop(position, _handCard) ? SelectedSurface : RowSurface;
        _stockDropBorder.PanelOverride = intent.FromHand && InsideDrop(position, _stockDropBorder) ? SelectedSurface : Surface;
    }

    private void CancelDrag()
    {
        _drag = null;
        _dragSource = null;
        _dragGhost?.Dispose();
        _dragGhost = null;
        _handCard.StyleBoxOverride = RowSurface;
        _stockDropBorder.PanelOverride = Surface;
    }
}
