using System.Linq;
using Content.Arcane.Shared.Fishing;
using Content.Arcane.Shared.Fishing.Logistics;
using Content.Client.UserInterface.Controls;
using Robust.Client.ResourceManagement;
using Robust.Shared.Input;
using Robust.Shared.Map;

namespace Content.Arcane.Client.Fishing.Workbench;

/// <summary>
/// A read-only keyboard stop for the expanded comparison explanation. Pointer
/// input bubbles to the existing inspector; the reader introduces no drag surface.
/// </summary>
internal sealed class FishingDepotComparisonText : RichTextLabel
{
    private static readonly Color FocusInk = Color.FromHex("#E6C58E");

    public FishingDepotComparisonText()
    {
        // Robust's native _doGuiInput also skips Ignore controls for keyboard
        // events. Pass receives focused keys while allowing pointer input to bubble.
        MouseFilter = MouseFilterMode.Pass;
        CanKeyboardFocus = true;
        KeyboardFocusOnClick = false;
        // Room for an outline outside the actual glyph rectangle.
        Margin = new Thickness(2);
    }

    protected override void KeyboardFocusEntered()
    {
        base.KeyboardFocusEntered();
        if (FindScroll() is not { } scroll)
            return;

        var top = GlobalPosition.Y - scroll.GlobalPosition.Y;
        var bottom = top + Height;
        // A long paragraph begins at its first readable line, not at its bottom.
        if (Height > scroll.Height || top < 0)
            Move(scroll, top);
        else if (bottom > scroll.Height)
            Move(scroll, bottom - scroll.Height);
    }

    protected override void KeyBindDown(GUIBoundKeyEventArgs args)
    {
        if (HasKeyboardFocus())
        {
            if (FishingDepotBoardButton.IsTabNavigation(args.Function) &&
                FishingDepotBoardButton.StepFocus(this, FishingDepotBoardButton.IsPreviousTab(args.Function)))
            {
                args.Handle();
                return;
            }

            if (args.Function == EngineKeyFunctions.TextCursorUp ||
                args.Function == EngineKeyFunctions.TextCursorDown)
            {
                if (FindScroll() is { } scroll)
                {
                    var top = GlobalPosition.Y - scroll.GlobalPosition.Y;
                    var bottom = top + Height;
                    // Scroll a line at a time, keeping this read-only paragraph in
                    // view. Do not send focus to another button or move the draft.
                    var step = Math.Min(30f, Math.Max(1f, scroll.Height - 8f));
                    var delta = args.Function == EngineKeyFunctions.TextCursorUp
                        ? Math.Max(-step, Math.Min(0f, top))
                        : Math.Min(step, Math.Max(0f, bottom - scroll.Height));
                    Move(scroll, delta);
                }

                args.Handle();
                return;
            }
        }

        base.KeyBindDown(args);
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);
        if (HasKeyboardFocus() && PixelSize.X > 0 && PixelSize.Y > 0)
            handle.DrawRect(UIBox2.FromDimensions(new Vector2(-1), (Vector2) PixelSize + new Vector2(2)), FocusInk, false);
    }

    private ScrollContainer? FindScroll()
    {
        for (var parent = Parent; parent != null; parent = parent.Parent)
            if (parent is ScrollContainer { VScrollEnabled: true } scroll && scroll.Height > 0)
                return scroll;
        return null;
    }

    private static void Move(ScrollContainer scroll, float delta)
    {
        if (delta != 0)
            scroll.VScroll = scroll.VScrollTarget = Math.Max(0f, scroll.VScroll + delta);
    }
}

/// <summary>
/// Reserves the exact measured action footer before the catalogue receives any height.
/// The normal vertical BoxContainer measures children in order, even stretch children.
/// </summary>
internal sealed class FishingDepotFooterLayout : Control
{
    private const float Gap = 5;
    private readonly Control _content;
    private readonly Control _footer;

    public FishingDepotFooterLayout(Control content, Control footer)
    {
        _content = content;
        _footer = footer;
        // Input order stays catalogue before actions; measurement order is the opposite.
        AddChild(_content);
        AddChild(_footer);
    }

    protected override Vector2 MeasureOverride(Vector2 availableSize)
    {
        _footer.Measure(availableSize);
        var remaining = Math.Max(0, availableSize.Y - _footer.DesiredSize.Y - Gap);
        _content.Measure(new Vector2(availableSize.X, remaining));
        return new Vector2(Math.Max(_content.DesiredSize.X, _footer.DesiredSize.X),
            _content.DesiredSize.Y + Gap + _footer.DesiredSize.Y);
    }

    protected override Vector2 ArrangeOverride(Vector2 size)
    {
        _footer.Measure(size);
        var footerHeight = Math.Min(size.Y, _footer.DesiredSize.Y);
        var bodyHeight = Math.Max(0, size.Y - footerHeight - Gap);
        var bodySize = new Vector2(size.X, bodyHeight);
        _content.Measure(bodySize);
        _content.Arrange(UIBox2.FromDimensions(Vector2.Zero, bodySize));
        _footer.Arrange(UIBox2.FromDimensions(new Vector2(0, size.Y - footerHeight),
            new Vector2(size.X, footerHeight)));
        return size;
    }
}

/// <summary>
/// Paired layout of the real rig and the current slot inspector. At high UI scale they stack.
/// </summary>
internal sealed class FishingDepotBoardLayout : Control
{
    private readonly Control _rig;
    private readonly ScrollContainer _inspector;
    private const float Split = 650;
    private const float Gap = 8;

    internal bool IsStacked { get; private set; }
    internal float InspectorViewportHeight { get; private set; }

    public FishingDepotBoardLayout(Control rig, Control inspector)
    {
        _rig = rig;
        // The stock list still scrolls internally. This second surface is only needed when the
        // controls themselves cannot fit (compact/large UI scale); no action is cut off.
        _inspector = new ScrollContainer
        {
            HScrollEnabled = false,
            VScrollEnabled = true,
            Children = { inspector },
        };
        AddChild(_rig);
        AddChild(_inspector);
    }

    /// <summary>
    /// An unopened rig has no attachment targets. Give the entire work area to stock selection.
    /// </summary>
    internal void ShowRig(bool show, bool scrollInspector)
    {
        if (_rig.Visible != show)
            _rig.Visible = show;
        // The ordinary catalogue scrolls independently. Expanded details may need the
        // outer viewport, but the action buttons remain outside both scroll areas.
        var enabled = show || scrollInspector;
        if (_inspector.VScrollEnabled != enabled)
            _inspector.VScrollEnabled = enabled;
    }

    internal void ResetInspectorScroll()
    {
        _inspector.VScroll = _inspector.VScrollTarget = 0;
    }

    protected override Vector2 MeasureOverride(Vector2 availableSize)
    {
        var size = new Vector2(float.IsFinite(availableSize.X) ? availableSize.X : 960,
            float.IsFinite(availableSize.Y) ? availableSize.Y : 460);
        if (!_rig.Visible)
        {
            _inspector.Measure(size);
            return new Vector2(Math.Min(size.X, 390), Math.Min(size.Y, 176));
        }

        var (rig, pocket) = SplitPanels(size);
        _rig.Measure(rig);
        _inspector.Measure(pocket);
        return new Vector2(Math.Min(size.X, 390), Math.Min(size.Y, 176));
    }

    protected override Vector2 ArrangeOverride(Vector2 size)
    {
        if (!_rig.Visible)
        {
            IsStacked = false;
            InspectorViewportHeight = size.Y;
            _inspector.Arrange(UIBox2.FromDimensions(Vector2.Zero, size));
            return size;
        }

        var (rig, pocket) = SplitPanels(size);
        _rig.Arrange(UIBox2.FromDimensions(Vector2.Zero, rig));
        IsStacked = size.X < Split;
        InspectorViewportHeight = pocket.Y;
        var origin = IsStacked ? new Vector2(0, rig.Y + Gap) : new Vector2(rig.X + Gap, 0);
        _inspector.Arrange(UIBox2.FromDimensions(origin, pocket));
        return size;
    }

    private static (Vector2 Rig, Vector2 Pocket) SplitPanels(Vector2 size)
    {
        if (size.X >= Split)
        {
            // Leave enough readable space for the actual comparison above the stock list.
            var pocketWidth = Math.Clamp(size.X * .36f, 290, 380);
            return (new Vector2(size.X - pocketWidth - Gap, size.Y), new Vector2(pocketWidth, size.Y));
        }

        // At very high UI scales give priority to reachable inspector actions, not a minimum
        // deck height that can consume almost the full view.
        var deck = Math.Min(size.Y * 0.35f, 242);
        return (new Vector2(size.X, deck), new Vector2(size.X, Math.Max(0, size.Y - deck - Gap)));
    }
}

/// <summary>
/// Draws authentic workbench-only side profile layers. Attachment targets share their art coordinates.
/// </summary>
internal sealed class FishingDepotBoard : Control
{
    private static readonly Color Ink = Color.FromHex("#CDD8D5");
    private static readonly Color Accent = Color.FromHex("#E6C58E");
    private static readonly Color Compatible = Color.FromHex("#A0E4BA");
    private static readonly Color Field = Color.FromHex("#39494F");
    private static readonly Color Edge = Color.FromHex("#697E87");
    private static readonly Color Grid = Color.FromHex("#465A63");
    private static readonly (FishingRigSlot Slot, Vector2 Pin)[] Pins =
    [
        (FishingRigSlot.Body, new(172, 65)),
        (FishingRigSlot.Reel, new(101, 91)),
        (FishingRigSlot.Line, new(242, 49)),
        (FishingRigSlot.Terminal, new(341, 127)),
        (FishingRigSlot.Float, new(331, 81)),
        (FishingRigSlot.Accessory, new(304, 112)),
    ];
    private static readonly Vector2 DetailedCanvas = new(576, 240);
    private static readonly Dictionary<FishingRigSlot, Vector2> DetailedPins = new()
    {
        [FishingRigSlot.Body] = new(305, 105),
        [FishingRigSlot.Reel] = new(177, 157),
        [FishingRigSlot.Line] = new(513, 96),
        [FishingRigSlot.Terminal] = new(490, 221),
        // Optional empty slots remain reachable in clear areas off the illustrated rig.
        [FishingRigSlot.Float] = new(351, 176),
        [FishingRigSlot.Accessory] = new(55, 197),
    };
    private readonly IResourceCache _resources = IoCManager.Resolve<IResourceCache>();
    private readonly Dictionary<string, Texture?> _cache = new();
    private readonly Dictionary<FishingRigSlot, FishingDepotBoardButton> _anchors = new();
    private readonly Dictionary<FishingRigSlot, FishingDepotBoardButton> _callouts = new();
    private static readonly FishingRigSlot[] UpperCallouts = [FishingRigSlot.Body, FishingRigSlot.Line, FishingRigSlot.Float];
    private static readonly FishingRigSlot[] LowerCallouts = [FishingRigSlot.Reel, FishingRigSlot.Accessory, FishingRigSlot.Terminal];
    private bool _showCallouts;
    private readonly TextureRect _lowCastCalloutPortrait = new()
    {
        SetSize = new Vector2(48),
        MaxSize = new Vector2(48),
        CanShrink = true,
        Stretch = TextureRect.StretchMode.KeepAspectCentered,
        MouseFilter = MouseFilterMode.Ignore,
        Visible = false,
    };
    private Texture? _lowCastPortrait;
    private bool _triedLowCastPortrait;
    private Texture? _fineSpinPortrait;
    private bool _triedFineSpinPortrait;
    private Texture? _rearSpinPortrait;
    private bool _triedRearSpinPortrait;
    private readonly Dictionary<FishingRigSlot, Vector2> _positions = new();
    private readonly RichTextLabel _message = new() { MouseFilter = MouseFilterMode.Ignore };
    private FishingRigSlot? _focused;
    private FishingRigSlot? _dropTarget;
    private bool _readyDrop;
    private bool _lowProfile;
    private bool _ultralight;
    private Vector2 _spinTerminalPin;
    private Vector2? _weightPin;
    private bool _nightFloatMounted;
    private bool _reinforced;
    private bool _fly;
    private bool _draft;
    private bool _ghost;
    private bool _detailedFeeder;
    private Texture? _blank;
    private Texture? _reel;
    private Texture? _line;
    private Texture? _hook;
    private Texture? _float;
    private Texture? _accessory;
    private UIBox2 _artBox;

    internal bool HasUsableProfile { get; private set; }
    internal bool HasPartialProfile { get; private set; }

    internal event Action<FishingRigSlot>? AnchorActivated;

    public FishingDepotBoard()
    {
        RectClipContent = true;
        AddChild(_message);
        foreach (var (slot, _) in Pins)
        {
            // The six labelled keyboard-accessible shortcuts in the window duplicate
            // these mouse targets. Do not make keyboard users tab through twelve slots.
            var button = new FishingDepotBoardButton
            {
                Pin = true,
                ToolTip = FishingDepotWindow.SlotName(slot),
                CanKeyboardFocus = false,
                KeyboardFocusOnClick = false,
            };
            button.Activated += () => AnchorActivated?.Invoke(slot);
            button.Label.Visible = false;
            _anchors.Add(slot, button);
            AddChild(button);

            // Real readable attachment target at the end of the corresponding leader.
            // Top shortcuts remain the sole keyboard traversal targets; this is their
            // direct hero/mouse equivalent, not a second selection or mutation path.
            var callout = new FishingDepotBoardButton
            {
                Text = FishingDepotWindow.SlotName(slot),
                ToolTip = FishingDepotWindow.SlotName(slot),
                CanKeyboardFocus = false,
                KeyboardFocusOnClick = false,
                ReservesSpace = true,
                Visible = false,
            };
            if (slot == FishingRigSlot.Reel)
            {
                // The exact portrait is a separate framed component callout, NOT an
                // oversized sprite placed at the reel socket or an aligned hero layer.
                var contents = new BoxContainer
                {
                    Orientation = BoxContainer.LayoutOrientation.Horizontal,
                    SeparationOverride = 5,
                    MouseFilter = MouseFilterMode.Ignore,
                    Children =
                    {
                        _lowCastCalloutPortrait,
                        new Label { Text = FishingDepotWindow.SlotName(slot), FontColorOverride = Ink,
                            VerticalAlignment = VAlignment.Center, MouseFilter = MouseFilterMode.Ignore },
                    },
                };
                callout.Label.Visible = false;
                callout.AddChild(contents);
            }
            callout.Activated += () => AnchorActivated?.Invoke(slot);
            _callouts.Add(slot, callout);
            AddChild(callout);
        }
    }

    internal void UseSnapshot(FishingDepotSnapshot? snapshot, FishingRigSlot? focused, FishingDepotEntry? alternative)
    {
        _focused = focused;

        _draft = snapshot is { DraftId: not 0 };
        var body = GetPart(snapshot, FishingRigSlot.Body, alternative);
        var reel = GetPart(snapshot, FishingRigSlot.Reel, alternative);
        var line = GetPart(snapshot, FishingRigSlot.Line, alternative);
        var hook = GetPart(snapshot, FishingRigSlot.Terminal, alternative);
        var displayFloat = GetPart(snapshot, FishingRigSlot.Float, alternative);
        var profile = body switch
        {
            "ArcaneFishingBodyFeeder" => "feeder",
            "ArcaneFishingBodyWood" => "ash",
            "ArcaneFishingBodyFloatTele" => "telescopic",
            "ArcaneFishingBodyUltralight" => "ultralight",
            "ArcaneFishingBodyReinforced" => "reinforced",
            "ArcaneFishingBodyFlyTaper" => "fly-taper",
            _ => null,
        };
        _ghost = profile == null;
        _ultralight = profile == "ultralight";
        _reinforced = profile == "reinforced";
        _fly = profile == "fly-taper";
        _lowProfile = reel == "ArcaneFishingTackleReelLowCast" && profile == "feeder";
        if (reel == "ArcaneFishingTackleReelLowCast" && !_triedLowCastPortrait)
        {
            const string path = "/Textures/_Arcane/Interface/Fishing/GearPreviews/reel/ArcaneFishingTackleReelLowCast.png";
            _lowCastPortrait = _resources.TryGetResource<TextureResource>(path, out var portrait) &&
                portrait.Texture.Size == new Vector2i(128, 128) ? portrait.Texture : null;
            _triedLowCastPortrait = true;
        }
        if (reel == "ArcaneFishingTackleReelFineSpin" && !_triedFineSpinPortrait)
        {
            const string path = "/Textures/_Arcane/Interface/Fishing/GearPreviews/reel/ArcaneFishingTackleReelFineSpin.png";
            _fineSpinPortrait = _resources.TryGetResource<TextureResource>(path, out var portrait) &&
                portrait.Texture.Size == new Vector2i(128, 128) ? portrait.Texture : null;
            _triedFineSpinPortrait = true;
        }
        if (reel == "ArcaneFishingTackleReelRearSpin" && !_triedRearSpinPortrait)
        {
            const string path = "/Textures/_Arcane/Interface/Fishing/GearPreviews/reel/ArcaneFishingTackleReelRearSpin.png";
            _rearSpinPortrait = _resources.TryGetResource<TextureResource>(path, out var portrait) &&
                portrait.Texture.Size == new Vector2i(128, 128) ? portrait.Texture : null;
            _triedRearSpinPortrait = true;
        }
        var accessory = GetPart(snapshot, FishingRigSlot.Accessory, alternative);
        var unknown = snapshot?.Slots.Any(state =>
            (alternative is { } choice && choice.FitSlot == state.Slot)
                ? choice.Prototype == null
                : state.Proposed is { Prototype: null }) == true;
        // The lower PowerDrum seat is illustrated only on the exact grade-2 Bottom
        // Feeder, not a generic blank or a rejected/unknown preview.
        var exactPowerDrum = profile == "feeder" && reel == "ArcaneFishingTackleReelPowerDrum" &&
            snapshot is { DraftId: not 0, Status: FishingDepotResult.Success } powerDraft &&
            Pins.All(pin => powerDraft.Slots.Count(state => state.Slot == pin.Slot) == 1) &&
            (alternative is not { } previewPower || FishingDepotInspectorModel.IsCompatible(previewPower)) &&
            !unknown && displayFloat == null;
        _blank = Resource(profile == null ? "empty-placement-ash" : "blank-" + profile);
        _reel = Resource(reel switch
        {
            // The recovered teal OpenSpin and the new dark/red LowCast side layers
            // correspond to their actual separate portraits. The new reel is aligned
            // only with the feeder blank; do not attach it to any other rod family.
            "ArcaneFishingTackleReelOpenSpin" when !_fly &&
                (!_ultralight && !_reinforced || Aligned(_blank)) => "reel-open-spin",
            // LowCast can be a compatible Spin part, but its illustrated
            // upper Feeder mount is not the Reinforced lower-guide geometry.
            // Retain the genuine standalone portrait there, never cross the blank.
            "ArcaneFishingTackleReelLowCast" when _lowProfile && Aligned(_blank) => "reel-lowcast-dark-red",
            // Exact lower Feeder seat, shared 384px coordinates and existing (101,91) pin.
            "ArcaneFishingTackleReelPowerDrum" when exactPowerDrum && Aligned(_blank) => "reel-power-drum-feeder",
            // The perforated FlyCenter uses its actual rear seat, not the
            // existing open-spinning or feeder mount. No art on other blanks.
            "ArcaneFishingTackleReelFlyCenter" when _fly && Aligned(_blank) => "reel-fly-center",
            _ => null,
        });
        if (_lowProfile && !Aligned(_reel))
            _reel = null;
        // A missing/unusable matching mounted layer falls back to the exact original
        // standalone 128px reel card, not the archived orange side layer.
        // FineSpin has real mounted game art, but no aligned 384px workbench layer yet.
        // Show its actual portrait at the reel callout instead of borrowing another reel.
        var lowCastPortrait = _reel == null ? reel switch
        {
            "ArcaneFishingTackleReelLowCast" => _lowCastPortrait,
            "ArcaneFishingTackleReelFineSpin" => _fineSpinPortrait,
            "ArcaneFishingTackleReelRearSpin" => _rearSpinPortrait,
            _ => null,
        } : null;
        _lowCastCalloutPortrait.Texture = lowCastPortrait;
        var showPortrait = lowCastPortrait != null;
        if (_lowCastCalloutPortrait.Visible != showPortrait)
        {
            _lowCastCalloutPortrait.Visible = showPortrait;
            InvalidateMeasure();
        }
        // The two exact lower-guide spinning bodies each have their own
        // native leads and share the recovered OpenSpin spool origin (132,86)
        // and the precise existing Willow joint (318,106). Their distinct
        // guide paths are never substituted. These are schematic UI layers.
        var exactSpinningLead = (_ultralight || _reinforced) && reel == "ArcaneFishingTackleReelOpenSpin" &&
            snapshot is { DraftId: not 0, Status: FishingDepotResult.Success } spinDraft &&
            Pins.All(pin => spinDraft.Slots.Count(state => state.Slot == pin.Slot) == 1) &&
            (alternative is not { } previewSpin || FishingDepotInspectorModel.IsCompatible(previewSpin)) &&
            !unknown && displayFloat == null && accessory == null &&
            (hook is null or "ArcaneFishingTackleHookTreble" or "ArcaneFishingTackleHookOffset" or
                "ArcaneFishingTackleHookWeedGuard" or "ArcaneFishingTackleMormyshkaDrop" or
                "ArcaneFishingTackleMormyshkaFlatBug" or "ArcaneFishingTackleSpoonWide" or "ArcaneFishingTackleSpoonWillow");

        // The Fly line is its own actual winding-bearing layer, separate
        // from the bare perforated reel. No line means no fictitious winding,
        // and no matching reel/known slots means no mounted lead or fly.
        var exactFlyLead = _fly && reel == "ArcaneFishingTackleReelFlyCenter" &&
            snapshot is { DraftId: not 0, Status: FishingDepotResult.Success } flyDraft &&
            Pins.All(pin => flyDraft.Slots.Count(state => state.Slot == pin.Slot) == 1) &&
            (alternative is not { } previewFly || FishingDepotInspectorModel.IsCompatible(previewFly)) &&
            !unknown && displayFloat == null && accessory == null &&
            (hook is null or "ArcaneFishingTackleFlyDry" or "ArcaneFishingTackleFlyNymph" or
                "ArcaneFishingTackleFlyStreamer");

        // For the recovered feeder lead, the corresponding mounted low reel
        // exits by (143,56). Never reuse that path for the new spinning blank.
        _line = Aligned(_blank) && Aligned(_reel) ? line switch
        {
            "ArcaneFishingTackleLineMono" => Resource(profile switch
            {
                "feeder" when _lowProfile => "line-feeder-low-profile",
                "feeder" when reel == "ArcaneFishingTackleReelOpenSpin" => "line-feeder-open-spin",
                "ash" => "line-ash",
                "telescopic" => "line-telescopic",
                "ultralight" when exactSpinningLead => "line-ultralight-open-spin-mono",
                "reinforced" when exactSpinningLead => "line-reinforced-open-spin-mono",
                _ => null,
            }),
            "ArcaneFishingTackleLineBraid" when exactSpinningLead =>
                Resource(_reinforced ? "line-reinforced-open-spin-braid" : "line-ultralight-open-spin-braid"),
            "ArcaneFishingTackleLineFly" when exactFlyLead => Resource("line-fly-tapered-center"),
            _ => null,
        } : null;
        // The actual Willow spoon has one integrated hook, as shown by its
        // stock sprite and exact portrait. Never draw the float/bottom Barbed
        // layer on a spinning rig, or substitute this spoon for another terminal.
        // The new native-size side layer joins only the exact spinning lead's
        // free end (318,106). Without that lead or art, stay partial.
        _hook = Resource(hook switch
        {
            "ArcaneFishingTackleHookBarbed" when !_ultralight && !_reinforced && !_fly => "hook-steel",
            "ArcaneFishingTackleSpoonWillow" when exactSpinningLead &&
                Aligned(_line) && (line is "ArcaneFishingTackleLineMono" or "ArcaneFishingTackleLineBraid")
                // Same actual terminal and shared verified endpoint, not
                // a new model or scaled sprite. Leave other terminals partial.
                => "terminal-spoon-willow-ultralight",
            // These are already accepted terminal slot IDs, not new compatibility or gameplay.
            // Every illustration ends at the physical line eye; no different slot or reel gets one.
            "ArcaneFishingTackleSpoonWide" when exactSpinningLead && Aligned(_line) => "spin-terminal-wide",
            "ArcaneFishingTackleHookTreble" when exactSpinningLead && Aligned(_line) => "spin-terminal-treble",
            "ArcaneFishingTackleHookOffset" when exactSpinningLead && Aligned(_line) => "spin-terminal-offset",
            // The actual DryFly includes one hook; no Nymph/Streamer or
            // independent Barbed is illustrated by this native layer.
            "ArcaneFishingTackleFlyDry" when exactFlyLead && Aligned(_line) &&
                line == "ArcaneFishingTackleLineFly" => "terminal-fly-dry",
            _ => null,
        });
        // A leader from the slot label must land ON the mounted part, not in the open gape.
        _spinTerminalPin = hook switch
        {
            "ArcaneFishingTackleHookTreble" => new Vector2(318, 119),
            "ArcaneFishingTackleHookOffset" => new Vector2(324, 119),
            "ArcaneFishingTackleSpoonWide" => new Vector2(315, 120),
            _ => new Vector2(313, 120), // existing Willow spoon
        };
        _float = Resource(_ultralight || _reinforced || _fly ? null : displayFloat switch
        {
            "ArcaneFishingTackleFloatPear" => "float-pear",
            "ArcaneFishingTackleFloatPencil" => "float-pencil",
            _ => null,
        });

        // Slip can be structurally fitted to a Float blank; this does not
        // establish a measured fishing cycle or an exact mounted illustration.
        // The exact telescopic profile requires a
        // pair of compatible 384px assets so the illustrative Mono path
        // enters (337,68) and exits (329,102) along the float's straight
        // channel without changing the guide, spool or terminal joints.
        var exactTelescopic = profile == "telescopic" &&
            snapshot is { DraftId: not 0, Status: FishingDepotResult.Success } slipDraft &&
            Pins.All(pin => slipDraft.Slots.Count(state => state.Slot == pin.Slot) == 1) &&
            (alternative is not { } previewSlip || FishingDepotInspectorModel.IsCompatible(previewSlip)) &&
            !unknown && reel == "ArcaneFishingTackleReelOpenSpin" &&
            line == "ArcaneFishingTackleLineMono" && hook == "ArcaneFishingTackleHookBarbed" &&
            accessory == null &&
            Aligned(_blank) && Aligned(_reel) && Aligned(_line) && Aligned(_hook);
        _nightFloatMounted = false;
        if (exactTelescopic && displayFloat == "ArcaneFishingTackleFloatNight" &&
            Resource("float-night-eye-tele") is { } nightTexture && Aligned(nightTexture))
        {
            _float = nightTexture;
            _nightFloatMounted = true;
        }
        var exactSlipRig = exactTelescopic && displayFloat == "ArcaneFishingTackleFloatSlip";
        var slip = exactSlipRig ? Resource("float-slip-telescopic") : null;
        var slipLine = exactSlipRig ? Resource("line-telescopic-slip") : null;
        var slipProfile = Aligned(slip) && Aligned(slipLine);
        if (slipProfile)
        {
            // Coherent opt-in pair or neither: a missing/wrong-size partner
            // leaves the old genuine lead and the unillustrated actual float.
            _float = slip;
            _line = slipLine;
        }

        // This accessory illustration is a schematic side branch from a single
        // verified destination point (338,74) common to the two exact feeder mono
        // leads. All six effective slots must be known, including an empty float;
        // never infer this topology on another blank, line, terminal or reel.
        var exactFeederBranch = snapshot is { DraftId: not 0, Status: FishingDepotResult.Success } cageDraft &&
            Pins.All(pin => cageDraft.Slots.Count(state => state.Slot == pin.Slot) == 1) &&
            (alternative is not { } preview || FishingDepotInspectorModel.IsCompatible(preview)) &&
            !unknown && profile == "feeder" &&
            (reel is "ArcaneFishingTackleReelOpenSpin" or "ArcaneFishingTackleReelLowCast") &&
            line == "ArcaneFishingTackleLineMono" && hook == "ArcaneFishingTackleHookBarbed" &&
            displayFloat == null &&
            Aligned(_blank) && Aligned(_reel) && Aligned(_line) && Aligned(_hook);
        // The olive lies over this same pair of Mono paths. The actual pyramid has an eye, so
        // it branches at (338,74). Never draw a dropper on an inline weight or in a different rig.
        _accessory = exactFeederBranch ? Resource(accessory switch
        {
            "ArcaneFishingTackleFeederCage" => "accessory-feeder-cage-feeder-mono",
            "ArcaneFishingTackleSinkerInlineOlive" => "accessory-feeder-inline-olive",
            "ArcaneFishingTackleSinkerPyramid" => "accessory-feeder-pyramid-branch",
            _ => null,
        }) : null;
        _accessory = Aligned(_accessory) ? _accessory : null;
        _weightPin = _accessory == null ? null : accessory switch
        {
            "ArcaneFishingTackleSinkerInlineOlive" => new Vector2(333, 88),
            "ArcaneFishingTackleSinkerPyramid" => new Vector2(304, 108),
            _ => null, // the cage already uses its original pin
        };

        // A separate 576px coordinate system may be restored later, but never
        // mix these 384px layers with it or scale one into the other.
        _detailedFeeder = _accessory == null && !_lowProfile &&
                          TryUseDetailedFeeder(snapshot, alternative, reel, line, hook);

        // A genuine aligned blank remains useful when e.g. an unsupported accessory
        // or braid has no large side layer. All unillustrated parts remain real
        // labelled slot icons; no substitute reel, line, hook or cage.
        if (!_detailedFeeder)
        {
            _blank = Aligned(_blank) ? _blank : null;
            _reel = Aligned(_reel) ? _reel : null;
            // Do not draw a line lead assigned to a different or missing reel.
            _line = reel != null && _reel != null && Aligned(_line) ? _line : null;
            _hook = _line != null && Aligned(_hook) ? _hook : null;
            _float = _line != null && Aligned(_float) ? _float : null;
        }
        HasUsableProfile = _draft && profile != null && _blank != null;
        HasPartialProfile = HasUsableProfile && (unknown || accessory != null && _accessory == null ||
            reel != null && _reel == null || line != null && _line == null ||
            hook != null && _hook == null || displayFloat != null && (_detailedFeeder || _float == null));
        var caption = Loc.GetString(!_draft ? "fishing-depot-pick-rig" :
            body == null ? "fishing-depot-empty-blank" :
            !HasUsableProfile ? "fishing-depot-profile-unavailable" :
            HasPartialProfile && reel == "ArcaneFishingTackleReelLowCast" && _reel == null
                ? "fishing-depot-profile-lowcast-partial" :
            HasPartialProfile ? "fishing-depot-profile-partial" :
            _nightFloatMounted ? "fishing-depot-profile-night-eye" :
            _accessory != null && accessory == "ArcaneFishingTackleSinkerInlineOlive" ? "fishing-depot-profile-inline-weight" :
            _accessory != null && accessory == "ArcaneFishingTackleSinkerPyramid" ? "fishing-depot-profile-pyramid-branch" :
            _accessory != null ? "fishing-depot-profile-feeder-schematic" :
            slipProfile ? "fishing-depot-profile-slip-schematic" :
            alternative != null ? "fishing-depot-preview-only" : "fishing-depot-select-detail");
        if ((HasPartialProfile || _accessory != null || _nightFloatMounted || slipProfile) && alternative != null)
            caption += "\n" + Loc.GetString("fishing-depot-preview-only");
        if ((_ultralight || _reinforced) && HasUsableProfile)
            caption += "\n" + Loc.GetString("fishing-depot-profile-ultralight-scale");
        if (_fly && HasUsableProfile)
            caption += "\n" + Loc.GetString("fishing-depot-profile-fly-scale");
        _message.SetMessage(caption, Ink);

        static bool Aligned(Texture? texture) => texture?.Size == new Vector2i(384, 144);
        foreach (var (slot, button) in _anchors)
        {
            button.Visible = _draft;
            _callouts[slot].Pressed = _focused == slot;
        }
        InvalidateArrange();
    }

    internal FishingRigSlot? SlotAt(Control? hit)
    {
        for (var current = hit; current != null; current = current.Parent)
        foreach (var (slot, control) in _anchors)
            if (current == control && control.VisibleInTree ||
                current == _callouts[slot] && _callouts[slot].VisibleInTree)
                return slot;
        return null;
    }

    internal void ShowDrop(FishingRigSlot? slot, bool ready)
    {
        _dropTarget = slot;
        _readyDrop = ready;
        foreach (var (kind, callout) in _callouts)
            callout.SetDropHighlight(kind == slot, kind == slot && ready);
    }

    protected override Vector2 MeasureOverride(Vector2 availableSize)
    {
        _message.Measure(Vector2.Max(Vector2.One, availableSize - new Vector2(16, 0)));
        foreach (var button in _anchors.Values)
            button.Measure(new Vector2(36, 34));
        // Natural text size, including full RU "Крючок или приманка". Never truncate a label.
        foreach (var callout in _callouts.Values)
            callout.Measure(new Vector2(float.PositiveInfinity));
        return Vector2.Zero;
    }

    protected override Vector2 ArrangeOverride(Vector2 size)
    {
        var messageHeight = Math.Min(size.Y, _message.DesiredSize.Y);
        _message.Arrange(UIBox2.FromDimensions(new Vector2(8, Math.Max(0, size.Y - messageHeight - 4)),
            new Vector2(Math.Max(1, size.X - 16), messageHeight)));
        // The large view receives two unobtrusive rails of readable labels, leaving both
        // the actual art and its measured caption clear. If a smaller viewport or a
        // translation cannot fit all six labels, retain the proven direct pins + top shortcuts.
        const float sidePad = 8;
        const float minGap = 4;
        float RequiredWidth(FishingRigSlot[] slots) => slots.Sum(slot => _callouts[slot].DesiredSize.X) +
            2 * sidePad + (slots.Length + 1) * minGap;
        float RailHeight(FishingRigSlot[] slots) => Math.Max(24, slots.Max(slot => _callouts[slot].DesiredSize.Y));
        var topRailHeight = RailHeight(UpperCallouts);
        var lowerRailHeight = RailHeight(LowerCallouts);
        _showCallouts = _draft && HasUsableProfile && size.X >= Math.Max(RequiredWidth(UpperCallouts), RequiredWidth(LowerCallouts)) &&
                        size.Y - messageHeight >= topRailHeight + lowerRailHeight + 118;
        foreach (var callout in _callouts.Values)
            callout.Visible = _showCallouts;

        var canvas = _detailedFeeder ? DetailedCanvas : new Vector2(384, 144);
        var topRailY = sidePad;
        var bottomRailY = size.Y - messageHeight - 12 - lowerRailHeight;
        var artTop = _showCallouts ? topRailY + topRailHeight + 6 : 0f;
        var artHeight = _showCallouts ? bottomRailY - artTop - 6 : size.Y - messageHeight - 18;
        var available = Vector2.Max(Vector2.One, new Vector2(size.X - 20, artHeight));
        var fitSize = _detailedFeeder || _showCallouts ? canvas : new Vector2(360, 119);
        var ratio = Math.Min(available.X / fitSize.X, available.Y / fitSize.Y);
        var artSize = canvas * ratio;
        var artY = _showCallouts ? artTop + (available.Y - artSize.Y) * 0.42f : (size.Y - artSize.Y) * 0.42f;
        var origin = new Vector2((size.X - artSize.X) / 2, artY);
        _artBox = UIBox2.FromDimensions(origin, artSize);
        foreach (var (slot, basePin) in Pins)
        {
            var pin = _detailedFeeder
                ? DetailedPins[slot]
                : slot == FishingRigSlot.Accessory && _weightPin is { } weightPin ? weightPin
                : slot == FishingRigSlot.Float && _nightFloatMounted ? new Vector2(319, 82)
                : _fly ? slot switch
                {
                    FishingRigSlot.Body => new Vector2(170, 65),
                    FishingRigSlot.Reel => new Vector2(44, 108),
                    FishingRigSlot.Line => new Vector2(244, 62),
                    FishingRigSlot.Terminal => _hook != null ? new Vector2(329, 108) : new Vector2(338, 106),
                    // The non-Fly optional targets must not sit on the
                    // actual rear reel, golden lead or integrated dry fly.
                    FishingRigSlot.Float => new Vector2(360, 76),
                    FishingRigSlot.Accessory => new Vector2(276, 115),
                    _ => basePin,
                }
                : _reinforced ? slot switch
                {
                    FishingRigSlot.Body => new Vector2(180, 61),
                    FishingRigSlot.Line => new Vector2(245, 61),
                    FishingRigSlot.Terminal => _hook != null ? _spinTerminalPin : new Vector2(318, 106),
                    // Reachable optional slots away from actual lower guides.
                    FishingRigSlot.Float => new Vector2(366, 65),
                    FishingRigSlot.Accessory => new Vector2(281, 113),
                    _ => basePin,
                }
                : _ultralight ? slot switch
                {
                    FishingRigSlot.Body => new Vector2(172, 63),
                    FishingRigSlot.Line => new Vector2(242, 59),
                    FishingRigSlot.Terminal => _hook != null ? _spinTerminalPin : new Vector2(318, 106),
                    // Optional unsupported slots remain reachable away from
                    // the actual spinning line and its distinct terminal end.
                    FishingRigSlot.Float => new Vector2(335, 65),
                    FishingRigSlot.Accessory => new Vector2(281, 113),
                    _ => basePin,
                }
                : slot == FishingRigSlot.Reel && _lowProfile
                    ? _reel != null ? new Vector2(105, 59) : new Vector2(115, 57)
                    : basePin;
            _positions[slot] = origin + pin * ratio;
        }

        if (_showCallouts)
        {
            ArrangeRail(UpperCallouts, topRailY, topRailHeight);
            ArrangeRail(LowerCallouts, bottomRailY, lowerRailHeight);
        }

        // Sort by actual profile coordinates (the optional accessory pin is left or
        // right depending on the genuine source art). Leader lines cannot swap labels.
        void ArrangeRail(FishingRigSlot[] slots, float y, float railHeight)
        {
            var ordered = slots.OrderBy(slot => _positions[slot].X).ToArray();
            var total = ordered.Sum(slot => _callouts[slot].DesiredSize.X);
            var gap = (size.X - 2 * sidePad - total) / (ordered.Length + 1);
            var x = sidePad + gap;
            foreach (var slot in ordered)
            {
                var button = _callouts[slot];
                var width = button.DesiredSize.X;
                button.Arrange(UIBox2.FromDimensions(new Vector2(x, y), new Vector2(width, railHeight)));
                x += width + gap;
            }
        }

        var inputScale = _detailedFeeder ? ratio * 1.5f : ratio;
        foreach (var (slot, _) in Pins)
        {
            var center = _positions[slot];
            var hitbox = PreferredHitbox(slot);
            var extent = 1f;
            foreach (var (other, _) in Pins)
            {
                if (other == slot)
                    continue;

                // Reserve the same separation on both sides so a later sibling cannot cover this pin.
                var halfSum = (hitbox + PreferredHitbox(other)) / 2;
                var delta = Vector2.Abs(center - _positions[other]);
                var horizontalRoom = (delta.X - 1f) / halfSum.X;
                var verticalRoom = (delta.Y - 1f) / halfSum.Y;
                extent = Math.Min(extent, Math.Max(horizontalRoom, verticalRoom));
            }

            hitbox *= Math.Max(0f, extent);
            _anchors[slot].Arrange(UIBox2.FromDimensions(center - hitbox / 2, hitbox));
        }

        Vector2 PreferredHitbox(FishingRigSlot slot)
        {
            var preferred = slot == FishingRigSlot.Reel ? new Vector2(44, 37) : new Vector2(32, 30);
            return preferred * Math.Clamp(inputScale * 1.25f, 0.7f, 1f);
        }

        return size;
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);
        handle.DrawRect(PixelSizeBox, Field);
        handle.DrawRect(PixelSizeBox, Edge, false);
        var step = Math.Max(10f, MathF.Round(21f * UIScale));
        for (var y = step; y < PixelHeight - step; y += step)
        for (var x = step; x < PixelWidth - step; x += step)
            handle.DrawRect(UIBox2.FromDimensions(new Vector2(x, y), Vector2.One), Grid);

        var art = new UIBox2(_artBox.Left * UIScale, _artBox.Top * UIScale, _artBox.Right * UIScale, _artBox.Bottom * UIScale);
        if (_ghost)
            Paint(_blank);
        else if (_detailedFeeder)
        {
            Paint(_blank);
            Paint(_reel);
            Paint(_line);
            Paint(_hook);
        }
        else
        {
            Paint(_line);
            Paint(_blank);
            Paint(_reel);
            Paint(_float);
            Paint(_hook);
            Paint(_accessory);
        }

        if (_draft)
        {
            foreach (var (slot, pos) in _positions)
            {
                var point = pos * UIScale;
                var live = _dropTarget != null ? slot == _dropTarget : slot == _focused ||
                    _anchors[slot].IsHovered || _showCallouts && _callouts[slot].IsHovered;
                // The required target is amber until the pointer is actually over that slot.
                var color = live ? _dropTarget != null && _readyDrop ? Compatible : Accent : Ink;
                // Keep the visible ring inside the input rectangle even when compact pins need tighter bounds.
                var pixels = _anchors[slot].PixelSize;
                var radius = Math.Min(Math.Max(3f, (live ? 7f : 4f) * UIScale),
                    (Math.Min(pixels.X, pixels.Y) * 0.5f) - 1f);
                if (radius > 0f)
                    handle.DrawCircle(point, radius, color, false);
                if (_showCallouts)
                {
                    var callout = _callouts[slot];
                    var upper = UpperCallouts.Contains(slot);
                    var endpoint = (callout.Position + new Vector2(callout.Width / 2, upper ? callout.Height : 0)) * UIScale;
                    var elbowY = point.Y + (endpoint.Y - point.Y) * 0.52f;
                    var first = new Vector2(point.X, elbowY);
                    var second = new Vector2(endpoint.X, elbowY);
                    var leader = live ? color : Edge;
                    handle.DrawLine(point, first, leader);
                    handle.DrawLine(first, second, leader);
                    handle.DrawLine(second, endpoint, leader);
                }
                else if (live || slot == FishingRigSlot.Reel)
                {
                    var elbow = point + new Vector2(19, 16) * UIScale;
                    handle.DrawLine(point, elbow, color);
                    var endpoint = elbow + new Vector2(_readyDrop && slot == _dropTarget ? 33 : 15, 0) * UIScale;
                    handle.DrawLine(elbow, endpoint, color);
                }
            }
        }

        void Paint(Texture? texture)
        {
            if (texture != null)
                handle.DrawTextureRect(texture, art);
        }
    }

    private bool TryUseDetailedFeeder(FishingDepotSnapshot? snapshot, FishingDepotEntry? alternative,
        string? reel, string? line, string? hook)
    {
        if (snapshot is not { DraftId: not 0, Status: FishingDepotResult.Success } draft ||
            hook != null && line == null ||
            !Matches(FishingRigSlot.Body, "ArcaneFishingBodyFeeder", allowEmpty: false) ||
            !Matches(FishingRigSlot.Reel, "ArcaneFishingTackleReelOpenSpin") ||
            !Matches(FishingRigSlot.Line, "ArcaneFishingTackleLineMono") ||
            !Matches(FishingRigSlot.Terminal, "ArcaneFishingTackleHookBarbed") ||
            !Matches(FishingRigSlot.Float, null))
        {
            return false;
        }

        // All layers belong to one coordinate system. Never mix detailed textures with fallback layers.
        var blank = Resource("feeder-detail/rod-blank");
        // The recovered detailed path may only accept a matching OpenSpin rig.
        // Do not assume a missing or inconsistent LowCast side-art pair is valid.
        var mountedReel = Resource("feeder-detail/rod-reel");
        var spooledLine = Resource("feeder-detail/rod-line");
        var looseLine = Resource("feeder-detail/rod-line-without-reel");
        var barbedHook = Resource("feeder-detail/rod-hook");
        if (!IsAligned(blank) || !IsAligned(mountedReel) || !IsAligned(spooledLine) ||
            !IsAligned(looseLine) || !IsAligned(barbedHook))
        {
            return false;
        }

        _blank = blank;
        _reel = reel == null ? null : mountedReel;
        _line = line == null ? null : reel == null ? looseLine : spooledLine;
        _hook = line != null && hook != null ? barbedHook : null;
        return true;

        // Preview replaces precisely its own slot. Null Prototype on an actual item is unknown,
        // not empty; missing slot data is likewise not permission to use this illustration.
        bool Matches(FishingRigSlot slot, string? exactPrototype, bool allowEmpty = true)
        {
            if (alternative is { } preview && preview.FitSlot == slot)
                return exactPrototype != null && preview.Prototype == exactPrototype;

            foreach (var state in draft.Slots)
            {
                if (state.Slot != slot)
                    continue;

                return state.Proposed is { } effective
                    ? exactPrototype != null && effective.Prototype == exactPrototype
                    : allowEmpty;
            }

            return false;
        }

        static bool IsAligned(Texture? texture) => texture?.Size == new Vector2i(576, 240);
    }

    private Texture? Resource(string? state)
    {
        if (state == null)
            return null;
        if (_cache.TryGetValue(state, out var cached))
            return cached;
        var path = "/Textures/_Arcane/Interface/Fishing/Workbench/Profiles/" + state + ".png";
        var texture = _resources.TryGetResource<TextureResource>(path, out var resource) ? resource.Texture : null;
        _cache.Add(state, texture);
        return texture;
    }

    private static string? GetPart(FishingDepotSnapshot? snapshot, FishingRigSlot slot, FishingDepotEntry? alternative)
    {
        if (alternative is { } preview && preview.FitSlot == slot)
            return preview.Prototype;
        if (snapshot == null)
            return null;
        foreach (var state in snapshot.Slots)
            if (state.Slot == slot)
                return state.Proposed?.Prototype;
        return null;
    }
}

/// <summary>
/// Carries the actual inventory portrait above the work area, even when the profile deck is hidden.
/// The overlay never takes input or changes measurement; the original row keeps pointer capture.
/// </summary>
internal sealed class FishingDepotDragOverlay : Control
{
    private static readonly Color Field = Color.FromHex("#39494F");
    private static readonly Color Accent = Color.FromHex("#E6C58E");
    private static readonly Color Compatible = Color.FromHex("#A0E4BA");
    private static readonly Color WrongSlot = Color.FromHex("#F1A899");
    private Texture? _portrait;
    private ScreenCoordinates _pointer;
    private bool _ready;
    private bool _wrongSlot;

    public FishingDepotDragOverlay()
    {
        MouseFilter = MouseFilterMode.Ignore;
        RectClipContent = true;
    }

    internal void UpdateGhost(Texture? portrait, ScreenCoordinates pointer, bool ready, bool wrongSlot)
    {
        _portrait = portrait;
        _pointer = pointer;
        _ready = ready;
        _wrongSlot = wrongSlot;
    }

    protected override Vector2 MeasureOverride(Vector2 availableSize) => Vector2.Zero;

    protected override void ExitedTree()
    {
        _portrait = null;
        base.ExitedTree();
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        if (_portrait == null || Window?.Id != _pointer.Window)
            return;

        var point = _pointer.Position - GlobalPixelPosition;
        if (!PixelSizeBox.Contains((Vector2i) point))
            return;

        var side = Math.Min(38 * UIScale, Math.Min(PixelSize.X, PixelSize.Y));
        if (side <= 0)
            return;

        // Flip/clamp near window edges so the portrait is not cut off at a top shortcut.
        var size = new Vector2(side);
        var offset = new Vector2(9, -46) * UIScale;
        if (point.Y + offset.Y < 0)
            offset.Y = 10 * UIScale;
        var origin = Vector2.Clamp(point + offset, Vector2.Zero, (Vector2) PixelSize - size);
        var rect = UIBox2.FromDimensions(origin, size);
        handle.DrawRect(rect, Field);
        var inset = new Vector2(3 * UIScale);
        if (side > 2 * inset.X)
            handle.DrawTextureRect(_portrait, UIBox2.FromDimensions(origin + inset, size - 2 * inset));
        handle.DrawRect(rect, _ready ? Compatible : _wrongSlot ? WrongSlot : Accent, false);
    }
}

/// <summary>Local high-contrast control; obtains normal pointer and keyboard focus from the engine.</summary>
internal sealed class FishingDepotBoardButton : Button
{
    private static readonly Color Accent = Color.FromHex("#E6C58E");
    private static readonly Color Ink = Color.FromHex("#EBEFEC");
    private static readonly Color Sheet = Color.FromHex("#343D43");
    private static readonly StyleBoxFlat NormalBox = Box(Color.FromHex("#45565D"), Color.FromHex("#778B94"));
    private static readonly StyleBoxFlat HoverBox = Box(Color.FromHex("#53676F"), Ink);
    private static readonly StyleBoxFlat PressedBox = Box(Color.FromHex("#655944"), Accent);
    private static readonly StyleBoxFlat PrimaryBox = Box(Accent, Accent);
    private static readonly StyleBoxFlat PrimaryHoverBox = Box(Color.FromHex("#F3D6A9"), Ink);
    private static readonly StyleBoxFlat PrimaryPressedBox = Box(Color.FromHex("#CFAD77"), Accent);
    private static readonly StyleBoxFlat DisabledBox = Box(Color.FromHex("#3B484E"), Color.FromHex("#667982"));
    private static readonly Color DisabledInk = Color.FromHex("#CDD8D5");
    private static readonly StyleBoxFlat EmptyBox = new(Color.Transparent);
    private static readonly StyleBoxFlat DropReadyBox = Box(Color.FromHex("#486A5D"), Color.FromHex("#A0E4BA"));
    private bool _ready;
    private bool _pin;
    private bool _primary;
    private bool _dropReady;
    private bool _dropHint;
    private Vector2? _pointerStart;
    private bool _drag;

    internal NetEntity? Item;
    internal bool HasPointerGesture => _pointerStart != null;
    internal bool Pin { set { _pin = value; DrawModeChanged(); } }
    internal bool Primary { set { _primary = value; DrawModeChanged(); } }

    internal void SetDropHighlight(bool expected, bool ready)
    {
        if (_dropHint == expected && _dropReady == ready)
            return;
        _dropHint = expected;
        _dropReady = ready;
        DrawModeChanged();
    }

    internal Func<bool>? CanStartDrag;
    internal event Action? DragArmed;
    internal event Action? Activated;
    internal event Action<ScreenCoordinates>? Dragged;
    internal event Action<ScreenCoordinates>? Dropped;
    internal event Action? DragCancelled;

    public FishingDepotBoardButton()
    {
        _ready = true;
        MuteSounds = true;
        CanKeyboardFocus = true;
        KeyboardFocusOnClick = true;
        OnPressed += _ => Activated?.Invoke();
        DrawModeChanged();
    }

    protected override void DrawModeChanged()
    {
        base.DrawModeChanged();
        if (!_ready)
            return;
        // This local control supplies its own state palette; avoid also tinting it with the theme's disabled modulation.
        ModulateSelfOverride = Color.White;
        StyleBoxOverride = _pin ? EmptyBox : Disabled ? DisabledBox : _dropReady ? DropReadyBox :
            _dropHint ? PressedBox : _primary ? DrawMode switch
        {
            DrawModeEnum.Pressed => PrimaryPressedBox,
            DrawModeEnum.Hover => PrimaryHoverBox,
            _ => PrimaryBox,
        } : DrawMode switch
        {
            DrawModeEnum.Pressed => PressedBox,
            DrawModeEnum.Hover => HoverBox,
            _ => NormalBox,
        };
        Label.FontColorOverride = Disabled ? DisabledInk : _primary ? Sheet : Ink;
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);
        if (HasKeyboardFocus())
            handle.DrawRect(UIBox2.FromDimensions(Vector2.One, (Vector2) PixelSize - 2 * Vector2.One), Ink, false);
    }

    protected override void KeyBindDown(GUIBoundKeyEventArgs args)
    {
        if (args.Function == EngineKeyFunctions.UIClick && Dragged != null && !Disabled &&
            CanStartDrag?.Invoke() != false)
        {
            UserInterfaceManager.ControlFocused = this;
            _pointerStart = args.PointerLocation.Position;
            DragArmed?.Invoke();
            args.Handle();
            return;
        }

        if (_pointerStart != null && args.Function == EngineKeyFunctions.CloseModals)
        {
            StopDrag();
            args.Handle();
            return;
        }

        if (HasKeyboardFocus() && args.Function == EngineKeyFunctions.TextSubmit && !Disabled)
        {
            args.Handle();
            Activated?.Invoke();
            return;
        }
        if (HasKeyboardFocus() && (IsTabNavigation(args.Function) ||
             args.Function == EngineKeyFunctions.TextCursorDown || args.Function == EngineKeyFunctions.TextCursorUp))
        {
            if (StepFocus(this, args.Function == EngineKeyFunctions.TextCursorUp || IsPreviousTab(args.Function)))
            {
                args.Handle();
                return;
            }
        }
        base.KeyBindDown(args);
    }

    protected override void MouseMove(GUIMouseMoveEventArgs args)
    {
        base.MouseMove(args);
        if (_pointerStart is not { } start)
            return;
        if (!_drag && Vector2.DistanceSquared(start, args.GlobalPixelPosition.Position) < 36 * UIScale * UIScale)
            return;
        _drag = true;
        DefaultCursorShape = CursorShape.Move;
        Dragged?.Invoke(args.GlobalPixelPosition);
        args.Handle();
    }

    protected override void KeyBindUp(GUIBoundKeyEventArgs args)
    {
        if (args.Function != EngineKeyFunctions.UIClick || _pointerStart == null)
        {
            base.KeyBindUp(args);
            return;
        }
        args.Handle();
        var wasDrag = _drag;
        _pointerStart = null;
        _drag = false;
        DefaultCursorShape = CursorShape.Arrow;
        if (Disabled || UserInterfaceManager.ControlFocused != this)
        {
            if (wasDrag)
                DragCancelled?.Invoke();
            return;
        }

        if (wasDrag)
        {
            // SDL may synthesize a key release during focus loss. A drop can send a draft command.
            // SDL reports exactly the main window focus through IClyde.IsFocused.
            // Headless reports that focus only at the main-window backend, not its dummy window.
            var clyde = IoCManager.Resolve<Robust.Client.Graphics.IClyde>();
            if (Window is { } window && (window.IsFocused ||
                ReferenceEquals(window, clyde.MainWindow) && clyde.IsFocused))
                Dropped?.Invoke(args.PointerLocation);
            else
                DragCancelled?.Invoke();
            return;
        }

        // A captured click over this row or its content only shows a local preview.
        for (var hit = UserInterfaceManager.MouseGetControl(args.PointerLocation); hit != null; hit = hit.Parent)
        {
            if (hit != this)
                continue;
            Activated?.Invoke();
            return;
        }
    }

    protected override void ControlFocusExited()
    {
        base.ControlFocusExited();
        StopDrag();
    }

    protected override void ExitedTree()
    {
        StopDrag();
        base.ExitedTree();
    }

    private void StopDrag()
    {
        _pointerStart = null;
        DefaultCursorShape = CursorShape.Arrow;
        if (!_drag)
            return;
        _drag = false;
        DragCancelled?.Invoke();
    }

    protected override void KeyboardFocusEntered()
    {
        base.KeyboardFocusEntered();
        MakeVisible(this);
    }

    private static void MakeVisible(Control control)
    {
        for (var parent = control.Parent; parent != null; parent = parent.Parent)
        {
            if (parent is not ScrollContainer { VScrollEnabled: true } scroll || scroll.Height <= 0 || control.Height <= 0)
                continue;
            var y = control.GlobalPosition.Y - scroll.GlobalPosition.Y;
            if (y < 0)
                scroll.VScrollTarget = scroll.VScroll + y;
            else if (y + control.Height > scroll.Height)
                scroll.VScrollTarget = scroll.VScroll + y + control.Height - scroll.Height;
        }
    }

    internal static bool IsTabNavigation(BoundKeyFunction function)
        => function == EngineKeyFunctions.TextTabComplete || function == EngineKeyFunctions.GuiTabNavigateNext ||
           function == EngineKeyFunctions.GuiTabNavigatePrev;

    internal static bool IsPreviousTab(BoundKeyFunction function)
        => function == EngineKeyFunctions.GuiTabNavigatePrev ||
           function == EngineKeyFunctions.TextTabComplete && ShiftHeld();

    private static bool ShiftHeld()
        => IoCManager.Resolve<Robust.Client.Input.IInputManager>().IsKeyDown(Robust.Client.Input.Keyboard.Key.Shift);

    internal static bool StepFocus(Control start, bool previous)
    {
        Control? window = start.Parent;
        while (window != null && window is not FancyWindow)
            window = window.Parent;
        if (window == null)
            return false;

        var controls = Ordered(window).ToArray();
        if (controls.Length == 0)
            return false;
        var idx = Array.IndexOf(controls, start);
        var next = idx < 0 ? 0 : (idx + (previous ? controls.Length - 1 : 1)) % controls.Length;
        controls[next].GrabKeyboardFocus();
        if (controls[next] is LineEdit)
            MakeVisible(controls[next]);
        return true;
    }

    private static IEnumerable<Control> Ordered(Control root)
    {
        foreach (var control in root.Children)
        {
            if (!control.VisibleInTree)
                continue;
            if (control is FishingDepotBoardButton { Disabled: false, CanKeyboardFocus: true } or LineEdit or
                FishingDepotComparisonText { CanKeyboardFocus: true } ||
                control is TextureButton { Disabled: false, CanKeyboardFocus: true } header &&
                (header.StyleClasses.Contains(FancyWindow.StyleClassWindowHelpButton) ||
                 header.StyleClasses.Contains(FancyWindow.StyleClassWindowCloseButton)))
                yield return control;
            foreach (var child in Ordered(control))
                yield return child;
        }
    }

    private static StyleBoxFlat Box(Color fill, Color edge) =>
        new(fill)
        {
            BorderColor = edge,
            BorderThickness = new Thickness(1),
            ContentMarginLeftOverride = 8,
            ContentMarginRightOverride = 8,
            ContentMarginTopOverride = 4,
            ContentMarginBottomOverride = 4,
        };
}
