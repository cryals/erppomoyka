using System.Globalization;
using System.Numerics;
using Content.Arcane.Common.CCVar;
using Content.Arcane.Common.Input;
using Content.Arcane.Shared.Fishing;
using Content.Arcane.Shared.Fishing.Weather;
using Content.Client.Gameplay;
using Content.Client.Localizations;
using Content.Client.UserInterface.Controls;
using Content.Client.UserInterface.Screens;
using Content.Client.UserInterface.Systems.Hotbar.Widgets;
using Content.Shared.Input;
using Robust.Client.Audio;
using Robust.Client.Graphics;
using Robust.Client.Input;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controllers;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Configuration;
using Robust.Shared.Localization;
using Robust.Shared.Maths;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Arcane.Client.Fishing;

/// <summary>
/// A passive owner HUD. It never receives mouse or keyboard events.
/// </summary>
public sealed partial class FloatCycleHudController : UIController, IOnStateEntered<GameplayState>, IOnStateExited<GameplayState>
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IConfigurationManager _configuration = default!;
    [Dependency] private IInputManager _input = default!;
    [Dependency] private DynamicLocalizationManager _localization = default!;
    [Dependency] private ILocalizationManager _loc = default!;
    [Dependency] private IResourceCache _resources = default!;
    [UISystemDependency] private readonly FloatCycleClientSystem? _fishing = default!;
    [UISystemDependency] private readonly AudioSystem? _audio = default!;

    private const double MetersPerTile = 2.0;

    private const byte LowTensionPercent = 24;
    private const byte LowTensionRecoveryPercent = 36;
    private static readonly TimeSpan LowTensionCueCooldown = TimeSpan.FromSeconds(1.5);

    private static readonly SoundPathSpecifier TargetEntrySound = new("/Audio/UserInterface/click.ogg");
    private static readonly SoundPathSpecifier BiteSound = new("/Audio/Effects/pop_high.ogg");
    private static readonly SoundPathSpecifier HighTensionSound = new("/Audio/Machines/twobeep.ogg");
    // One sustained neutral beep, distinct from the existing two short high-tension beeps.
    private static readonly SoundPathSpecifier LowTensionSound = new("/Audio/Machines/beep.ogg");
    private static readonly SoundPathSpecifier StrikeSound = new("/Audio/Machines/high_tech_confirm.ogg");
    private static readonly TimeSpan StrikeCueDuration = TimeSpan.FromSeconds(0.65);
    private static readonly SoundPathSpecifier ReadySound = new("/Audio/Machines/quickbeep.ogg");
    private static readonly SoundPathSpecifier LostSound = new("/Audio/Effects/double_beep.ogg");

    private BoxContainer? _panel;
    private Label _phase = default!;
    private Label _reading = default!;
    private Label _percent = default!;
    private RichTextLabel _fightControls = default!;
    private bool _fightControlsDirty = true;
    private FloatKeycapLabel _centerBind = default!;
    private FloatKeycapLabel _footerBind = default!;
    private Texture _fallbackKeycap = default!;
    private StyleBoxTexture _keycapArt = default!;
    private bool _requiresFooter;
    private PanelContainer _centerKeycap = default!;
    private PanelContainer _footerKeycap = default!;
    private TextureRect _strikeCue = default!;
    private FloatReelDial _dial = default!;
    private string _phaseKey = "float-fishing-casting";
    private readonly CaptionCache _caption = new();
    private CultureInfo? _readingCulture;
    private byte? _lastTension;
    private ushort? _lastDistance;
    private uint? _playedStrikeNonce;
    private (NetEntity Actor, uint Nonce)? _entryOwner;
    private bool _wasInside;
    private byte _entryLegs;
    private FloatCycleViewEvent? _shown;
    private FloatOutcome? _previousOutcome;
    private TimeSpan _outcomeUntil;
    private bool _warnedHigh;
    private (NetEntity Actor, uint Nonce)? _lowTensionOwner;
    private bool _warnedLow;
    private TimeSpan? _nextLowTensionCue;
    private float _bottomGap;
    private float _horizontalOffset;

    public void OnStateEntered(GameplayState state)
    {
        _caption.Clear();
        InvalidateReadings();
        _phase = MakeLabel("float-fishing-casting", contrast: true);
        _reading = MakeLabel(contrast: true);
        _reading.Name = "FloatCycleDistance";
        _percent = MakeLabel();
        _percent.Name = "FloatCycleTension";
        UpdateReadings(0, 0);
        _percent.HorizontalAlignment = Control.HAlignment.Center;
        _percent.VerticalAlignment = Control.VAlignment.Center;
        _percent.ClipText = false;
        _dial = new FloatReelDial(_resources);
        _fallbackKeycap = FloatReelDial.Load(_resources, "strike_keycap.png");
        _keycapArt = new StyleBoxTexture
        {
            Texture = _dial.Keycap ?? _fallbackKeycap,
            ContentMarginLeftOverride = 4,
            ContentMarginRightOverride = 4,
            ContentMarginTopOverride = 0,
            ContentMarginBottomOverride = 0,
        };
        _keycapArt.SetPatchMargin(StyleBox.Margin.All, 4f);
        _dial.ThemeArtChanged += UpdateKeycapArt;
        _centerBind = new FloatKeycapLabel();
        _footerBind = new FloatKeycapLabel();
        _centerKeycap = MakeKeycap(_centerBind);
        _centerKeycap.Name = "FloatCycleCenterKeycap";
        _footerKeycap = MakeKeycap(_footerBind);
        _footerKeycap.Name = "FloatCycleFooterKeycap";

        _strikeCue = new TextureRect
        {
            Name = "FloatCycleStrikeCue",
            Texture = FloatReelDial.Load(_resources, "strike_check.png"),
            Stretch = TextureRect.StretchMode.Keep,
            HorizontalAlignment = Control.HAlignment.Center,
            VerticalAlignment = Control.VAlignment.Center,
            MouseFilter = Control.MouseFilterMode.Ignore,
            Modulate = Color.Transparent,
        };
        _fightControls = new RichTextLabel
        {
            Name = "FloatCycleFightControls",
            Align = RichTextLabel.AlignMode.Center,
            MinHeight = 32,
            MaxWidth = 246,
            MouseFilter = Control.MouseFilterMode.Ignore,
            OutlineThicknessOverride = 1.35f,
            OutlineColorOverride = Color.FromHex("#14181B"),
            Modulate = Color.Transparent,
        };
        _fightControlsDirty = true;
        var dialArea = new Control
        {
            MouseFilter = Control.MouseFilterMode.Ignore,
            Children = { _dial, _centerKeycap, _percent, _strikeCue },
        };
        var footer = new Control
        {
            MouseFilter = Control.MouseFilterMode.Ignore,
            Children = { _reading, _footerKeycap },
        };

        // The circular instrument and its alternatives occupy the same slots in all phases.
        _panel = new BoxContainer
        {
            Name = "FloatCycleHud",
            Visible = false,
            MinWidth = 246,
            MouseFilter = Control.MouseFilterMode.Ignore,
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 2,
            Children = { _phase, dialArea, footer, _fightControls },
        };
        UIManager.PopupRoot.AddChild(_panel);
        _configuration.OnValueChanged(ArcaneCVars.FishingMouseWheel, OnFishingWheelChanged);
        _input.OnKeyBindingAdded += OnKeyBindingChanged;
        _input.OnKeyBindingRemoved += OnKeyBindingChanged;
        _input.OnInputModeChanged += UpdateBinding;
        _localization.CultureChanged += OnCultureChanged;
        UpdateBinding();
        LayoutContainer.SetAnchorPreset(_panel, LayoutContainer.LayoutPreset.CenterBottom);
        LayoutContainer.SetMarginLeft(_panel, -123);
        LayoutContainer.SetMarginRight(_panel, 123);
        LayoutContainer.SetGrowHorizontal(_panel, LayoutContainer.GrowDirection.Both);
        LayoutContainer.SetGrowVertical(_panel, LayoutContainer.GrowDirection.Begin);
        _bottomGap = -1;
        _horizontalOffset = float.NaN;
        PlaceAboveHands(_panel);
    }

    public void OnStateExited(GameplayState state)
    {
        _dial.ThemeArtChanged -= UpdateKeycapArt;
        _configuration.UnsubValueChanged(ArcaneCVars.FishingMouseWheel, OnFishingWheelChanged);
        _input.OnKeyBindingAdded -= OnKeyBindingChanged;
        _input.OnKeyBindingRemoved -= OnKeyBindingChanged;
        _input.OnInputModeChanged -= UpdateBinding;
        _localization.CultureChanged -= OnCultureChanged;
        _panel?.Dispose();
        _panel = null;
        _caption.Clear();
        InvalidateReadings();
        _shown = null;
        _previousOutcome = null;
        _playedStrikeNonce = null;
        ResetTargetEntry();
        ResetLowTension();
        _warnedHigh = false;
    }

    /// <inheritdoc />
    public override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        if (_panel == null || _fishing == null)
            return;

        PlaceAboveHands(_panel);
        var view = _fishing.CurrentView;
        if (view != null)
        {
            _panel.Visible = true;
            if (!ReferenceEquals(_shown, view))
                Display(view);
            UpdateReadings(view.TensionPercent, view.DistanceTenths);
            UpdateStrikeFeedback(view, _fishing.StrikeAcceptedAt);
            UpdateFightControls(view.Phase is FloatPhase.Strike or FloatPhase.Fight);
            return;
        }

        if (_shown != null)
        {
            _caption.Clear();
            InvalidateReadings();
        }
        _shown = null;
        _playedStrikeNonce = null;
        ResetTargetEntry();
        ResetLowTension();
        _dial.ShowIdle();
        _centerKeycap.Modulate = Color.Transparent;
        _footerKeycap.Modulate = Color.Transparent;
        _percent.Modulate = Color.Transparent;
        _reading.Modulate = Color.Transparent;
        _strikeCue.Modulate = Color.Transparent;
        UpdateFightControls(false);
        var outcome = _fishing.LastOutcome;
        if (outcome != null && _previousOutcome != outcome)
        {
            _previousOutcome = outcome;
            _outcomeUntil = _timing.RealTime + TimeSpan.FromSeconds(2);
            if (outcome is FloatOutcome.Escaped or FloatOutcome.MissedBite or FloatOutcome.RetrieveFailed)
                PlayCue(LostSound);
        }

        _panel.Visible = outcome != null && _timing.RealTime < _outcomeUntil;
        if (_panel.Visible && outcome is { } result)
        {
            var key = result switch
            {
                FloatOutcome.Landed => "float-fishing-caught",
                FloatOutcome.JunkLanded => "float-fishing-junk-retrieved",
                FloatOutcome.RetrieveFailed => "float-fishing-retrieve-failed",
                FloatOutcome.MissedBite => "float-fishing-missed",
                FloatOutcome.Escaped => "float-fishing-escaped",
                _ => "float-fishing-cancelled",
            };
            SetIfChanged(_phase, _caption.Resolve(key, null, _loc.DefaultCulture));
        }
        else
        {
            _caption.Clear();
        }
    }

    private void Display(FloatCycleViewEvent view)
    {
        if (_shown?.Phase != view.Phase || _shown?.Nonce != view.Nonce)
        {
            _caption.Clear();
            if (view.Phase == FloatPhase.Nibble)
                PlayCue(BiteSound);
            else if (view.Phase == FloatPhase.Ready)
                PlayCue(ReadySound);
        }

        if (_shown?.Nonce != view.Nonce || view.TensionPercent < 60)
            _warnedHigh = false;

        var passive = IsPassive(view);
        // An abstract passive retrieval is not a measured load or a fish score.
        var high = (!passive || HasPassiveLoad(view)) &&
            view.TensionPercent >= FloatReelDial.HighTensionPercent;
        var low = view.TensionPercent <= LowTensionPercent;
        if (view.Phase == FloatPhase.Fight && high && !_warnedHigh)
        {
            _warnedHigh = true;
            PlayCue(HighTensionSound);
        }
        UpdateLowTension(view, low);

        _shown = view;
        _previousOutcome = null;
        _phaseKey = view.Phase switch
        {
            FloatPhase.Cast => "float-fishing-casting",
            FloatPhase.Settled => "float-fishing-waiting",
            FloatPhase.Nibble when view.Presentation == FloatLinePresentation.NeutralContact => "float-fishing-line-contact",
            FloatPhase.Nibble => "float-fishing-bite",
            FloatPhase.Ready => "float-fishing-at-shore",
            _ when high => "float-fishing-high-tension",
            _ when passive => "float-fishing-reel-steadily",
            _ when low => "float-fishing-low-tension",
            _ => "float-fishing-playing",
        };
    }

    private void ResetLowTension()
    {
        _lowTensionOwner = null;
        _warnedLow = false;
        _nextLowTensionCue = null;
    }

    private void UpdateLowTension(FloatCycleViewEvent view, bool low)
    {
        // Passive objects do not escape because of slack. Use the same authoritative
        // presentation and threshold as the ordinary fight caption, not a local force.
        if (view.Phase != FloatPhase.Fight || view.Presentation != FloatLinePresentation.Ordinary)
        {
            ResetLowTension();
            return;
        }

        var owner = (view.Actor, view.Nonce);
        if (_lowTensionOwner != owner)
        {
            ResetLowTension();
            _lowTensionOwner = owner;
        }

        if (view.TensionPercent >= LowTensionRecoveryPercent)
            _warnedLow = false;
        if (!low || _warnedLow)
            return;

        // Consume an edge even if muted or inside the cooldown; staying slack must
        // not replay it when time or volume changes. Game time follows the fight.
        _warnedLow = true;
        var now = _timing.CurTime;
        if (_nextLowTensionCue is { } next && now < next)
            return;

        _nextLowTensionCue = now + LowTensionCueCooldown;
        PlayInterfaceCue(LowTensionSound);
    }

    private void InvalidateReadings()
    {
        _readingCulture = null;
        _lastTension = null;
        _lastDistance = null;
    }

    private void UpdateReadings(byte tension, ushort distance)
    {
        var culture = _loc.DefaultCulture;
        if (!Equals(_readingCulture, culture))
        {
            InvalidateReadings();
            _readingCulture = culture;
        }

        if (_lastTension != tension)
        {
            _lastTension = tension;
            SetIfChanged(_percent, Loc.GetString("float-fishing-tension-short", ("tension", (int) tension)));
        }
        if (_lastDistance != distance)
        {
            _lastDistance = distance;
            SetIfChanged(_reading, FormatDistance(distance));
        }
    }

    private static void SetIfChanged(Label label, string value)
    {
        if (label.Text != value)
            label.Text = value;
    }

    private static bool IsPassive(FloatCycleViewEvent view)
        => view.Phase is FloatPhase.Strike or FloatPhase.Fight or FloatPhase.Ready &&
           view.Presentation is FloatLinePresentation.PassiveRetrieve or FloatLinePresentation.PassiveMeasuredLoad;

    private static bool HasPassiveLoad(FloatCycleViewEvent view)
        => view.Phase == FloatPhase.Fight && view.Presentation == FloatLinePresentation.PassiveMeasuredLoad;

    private string FormatDistance(ushort distanceTenths)
    {
        var meters = distanceTenths * MetersPerTile / 10.0;
        var formatted = meters.ToString("0.#", _loc.DefaultCulture ?? CultureInfo.InvariantCulture);
        return Loc.GetString("float-fishing-distance", ("distance", formatted));
    }

    private void UpdateKeycapArt()
        => _keycapArt.Texture = _dial.Keycap ?? _fallbackKeycap;

    private void OnKeyBindingChanged(IKeyBinding binding)
    {
        if (binding.Function == ContentKeyFunctions.UseItemInHand)
            UpdateBinding();
        else if (binding.Function == ArcaneKeyFunctions.FishingPull ||
                 binding.Function == ArcaneKeyFunctions.FishingRelease)
            _fightControlsDirty = true;
    }

    private void OnCultureChanged(CultureInfo before, CultureInfo after)
    {
        _caption.Clear();
        InvalidateReadings();
        UpdateBinding();
        UpdateReadings(_shown?.TensionPercent ?? (byte) 0, _shown?.DistanceTenths ?? (ushort) 0);
    }

    private void UpdateBinding()
    {
        // Input method or locale changed; the fighting cue uses the same native key names.
        _fightControlsDirty = true;
        // The native lookup uses the first registered binding when an action has multiple keys.
        var hasBinding = _input.TryGetKeyBinding(ContentKeyFunctions.UseItemInHand, out var primary);
        var binding = hasBinding && primary is not null ? GetBindingDisplay(primary) : null;
        _requiresFooter = string.IsNullOrWhiteSpace(binding);
        if (_requiresFooter)
            binding = Loc.GetString("float-fishing-strike-unbound");

        if (_centerBind.Text == binding)
            return;

        _centerBind.Text = binding;
        _footerBind.Text = binding;
    }

    private string? GetBindingDisplay(IKeyBinding binding)
    {
        // Some input backends have no display name for a registered key. In that case use
        // the actual registered key IDs, not a hardcoded default or a false "not bound".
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

    private void OnFishingWheelChanged(bool enabled) => _fightControlsDirty = true;

    private void UpdateFightControls(bool fighting)
    {
        _fightControls.Modulate = fighting ? Color.White : Color.Transparent;
        // Prepare the reserved row even while transparent. A long rebound chord must
        // not first change the instrument height when Nibble becomes Fight.
        if (!_fightControlsDirty)
            return;

        _fightControlsDirty = false;
        // Release reduces line tension for both fish and passive load. Do not promise
        // that passive objects pay out line; only an actual fish can take line itself.
        var text = _configuration.GetCVar(ArcaneCVars.FishingMouseWheel)
            ? Loc.GetString("float-fishing-fight-wheel")
            : Loc.GetString("float-fishing-fight-keys",
                ("pull", FightBinding(ArcaneKeyFunctions.FishingPull)),
                ("release", FightBinding(ArcaneKeyFunctions.FishingRelease)));
        _fightControls.SetMessage(text, Color.FromHex("#F8EBD6"));
    }

    private string FightBinding(Robust.Shared.Input.BoundKeyFunction function)
        => _input.TryGetKeyBinding(function, out var bound) && bound != null &&
           GetBindingDisplay(bound) is { } display
            ? display
            : Loc.GetString("float-fishing-strike-unbound");

    private void UpdateStrikeFeedback(FloatCycleViewEvent view, TimeSpan? acceptedAt)
    {
        // A short legal fight can reach Ready before its strike cue expires.
        var cue = view.Phase != FloatPhase.Ready &&
                  acceptedAt is { } time && _timing.RealTime - time < StrikeCueDuration;
        // Replace the waiting caption, not the action, binding, tension, or timing sector.
        var key = cue ? "float-fishing-strike-accepted" : _phaseKey;
        (FishingWeather Weather, ushort Minute)? sample = null;
        // Sample actual map authority every frame, including loss of ownership or pause.
        // Cache only presentation text, never the source of weather or the strike clock.
        if (!cue && view.Phase == FloatPhase.Settled && _fishing != null &&
            _fishing.TryGetLocalFishingTime(out var weather, out var localMinute))
        {
            sample = (weather, localMinute);
        }
        SetIfChanged(_phase, _caption.Resolve(key, sample, _loc.DefaultCulture));
        if (cue && _playedStrikeNonce != view.Nonce)
        {
            _playedStrikeNonce = view.Nonce;
            PlayCue(StrikeSound);
        }

        var inside = false;
        var movingRight = false;
        var strike = view.Phase == FloatPhase.Nibble && acceptedAt == null &&
            _dial.ShowStrike(_timing.CurTime, view, out inside, out movingRight);
        UpdateTargetEntry(view, strike, inside, movingRight);
        var tension = view.Phase is FloatPhase.Strike or FloatPhase.Fight or FloatPhase.Ready;
        var passive = IsPassive(view);
        if (tension && (!passive || HasPassiveLoad(view)))
            _dial.ShowTension(view.TensionPercent);
        else if (!strike)
            _dial.ShowIdle();

        // Nibble and Ready both require the same real use-in-hand binding.
        // Wide chords occupy the existing footer; never overlap the distance reading.
        var useBinding = strike || view.Phase == FloatPhase.Ready;
        var wideBinding = _requiresFooter || _centerBind.InkSize.X > 30f;
        _centerKeycap.Modulate = useBinding && !wideBinding ? Color.White : Color.Transparent;
        _footerKeycap.Modulate = useBinding && wideBinding ? Color.White : Color.Transparent;
        _strikeCue.Modulate = cue ? Color.White : Color.Transparent;
        _percent.Modulate = tension && !passive && !cue && !useBinding ? Color.White : Color.Transparent;
        _reading.Modulate = tension && !(useBinding && wideBinding) ? Color.White : Color.Transparent;
    }

    private void ResetTargetEntry()
    {
        _entryOwner = null;
        _wasInside = false;
        _entryLegs = 0;
    }

    private void UpdateTargetEntry(FloatCycleViewEvent view, bool valid, bool inside, bool movingRight)
    {
        if (view.Phase != FloatPhase.Nibble || _fishing?.StrikeAcceptedAt != null)
        {
            ResetTargetEntry();
            return;
        }

        var owner = (view.Actor, view.Nonce);
        if (_entryOwner != owner)
        {
            ResetTargetEntry();
            _entryOwner = owner;
        }

        if (!valid)
        {
            _wasInside = false;
            return;
        }

        var entered = inside && !_wasInside;
        _wasInside = inside;
        // The shared marker overtakes the moving target once on each leg. Keep
        // one pulse per leg even if a prediction correction revisits a boundary.
        var leg = (byte) (movingRight ? 1 : 2);
        if (!entered || (_entryLegs & leg) != 0)
            return;

        _entryLegs |= leg;
        PlayInterfaceCue(TargetEntrySound);
    }

    // One-entry cache, bounded regardless of time/location/session changes. Only
    // localized strings are retained. The caller still samples the real map each frame.
    internal sealed class CaptionCache
    {
        private (string Key, (FishingWeather Weather, ushort Minute)? Sample, CultureInfo? Culture)? _key;
        private string? _value;

        public void Clear()
        {
            _key = null;
            _value = null;
        }

        public string Resolve(string key, (FishingWeather Weather, ushort Minute)? sample, CultureInfo? culture)
        {
            var current = (Key: key, Sample: sample, Culture: culture);
            if (_key == current && _value is { } cached)
                return cached;

            var value = sample is { } conditions
                ? FormatWaitingConditions(conditions.Weather, conditions.Minute) ?? Loc.GetString(key)
                : Loc.GetString(key);
            _key = current;
            _value = value;
            return value;
        }
    }

    // One concise caption, only while waiting. Weather here is the authoritative
    // fishing model, not an assertion about independent physical map effects.
    internal static string? FormatWaitingConditions(FishingWeather weather, ushort localMinute)
    {
        if (localMinute >= 1440)
            return null;
        var key = weather switch
        {
            FishingWeather.Clear => "float-fishing-current-calm",
            FishingWeather.Wind => "float-fishing-current-wind",
            FishingWeather.Rain => "float-fishing-current-rain",
            _ => null,
        };
        if (key == null)
            return null;
        var hours = (localMinute / 60).ToString("00", CultureInfo.InvariantCulture);
        var minutes = (localMinute % 60).ToString("00", CultureInfo.InvariantCulture);
        return Loc.GetString("float-fishing-waiting-conditions-time", ("time", $"{hours}:{minutes}"),
            ("weather", Loc.GetString(key)));
    }

    private PanelContainer MakeKeycap(FloatKeycapLabel label)
    {
        return new PanelContainer
        {
            MinWidth = 24f,
            MinHeight = 18f,
            HorizontalAlignment = Control.HAlignment.Center,
            VerticalAlignment = Control.VAlignment.Center,
            MouseFilter = Control.MouseFilterMode.Ignore,
            PanelOverride = _keycapArt,
            Children = { label },
        };
    }

    private void PlaceAboveHands(Control panel)
    {
        const float spacing = 10f;
        var root = UIManager.PopupRoot;
        var offset = 0f;
        // The separated-chat screen places the world and hands in the left split,
        // but the popup root covers the whole window. Anchor to the actual live
        // viewport center, including after layout reload, split resize or UI scaling.
        if (UIManager.ActiveScreen?.GetWidget<MainViewport>() is { VisibleInTree: true } viewport &&
            viewport.PixelSize.X > 0 && root.PixelSize.X > 0)
        {
            var world = viewport.GlobalPixelRect;
            var rootRect = root.GlobalPixelRect;
            var left = Math.Max(world.Left, rootRect.Left);
            var right = Math.Min(world.Right, rootRect.Right);
            var top = Math.Max(world.Top, rootRect.Top);
            var bottom = Math.Min(world.Bottom, rootRect.Bottom);

            // At high UI scale the split's minimum-size constraints can make its world
            // widget extend underneath the opaque right-hand chat. Position the fishing
            // instrument in the genuinely visible world; do not resize the global HUD.
            if (UIManager.ActiveScreen is SeparatedChatGameScreen separated &&
                separated.FindControl<PanelContainer>("SeparatedChatPanel") is { VisibleInTree: true } chat)
            {
                var chatRect = chat.GlobalPixelRect;
                if (chatRect.Left > left && chatRect.Left < right && chatRect.Right > chatRect.Left &&
                    chatRect.Bottom > top && chatRect.Top < bottom)
                {
                    right = chatRect.Left;
                }
            }

            if (right > left && bottom > top)
            {
                var worldCenter = (left + right) / 2f;
                var rootCenter = (rootRect.Left + rootRect.Right) / 2f;
                offset = (worldCenter - rootCenter) / panel.UIScale;
            }
        }
        if (!float.IsFinite(_horizontalOffset) || Math.Abs(_horizontalOffset - offset) >= 0.5f)
        {
            _horizontalOffset = offset;
            LayoutContainer.SetMarginLeft(panel, offset - 123f);
            LayoutContainer.SetMarginRight(panel, offset + 123f);
        }

        var gap = 78f;
        if (UIManager.ActiveScreen?.GetWidget<HotbarGui>() is { VisibleInTree: true } hotbar &&
            hotbar.HandContainer is { VisibleInTree: true } hands && hands.PixelSize.Y > 0)
        {
            var top = hands.GlobalPixelPosition.Y;
            if (hotbar.SingleStorageContainer.ChildCount > 0)
                top = Math.Min(top, hotbar.SingleStorageContainer.GlobalPixelPosition.Y);
            if (hotbar.LeftStorageContainer.ChildCount > 0 || hotbar.RightStorageContainer.ChildCount > 0)
                top = Math.Min(top, hotbar.DoubleStorageContainer.GlobalPixelPosition.Y);

            var bottom = root.GlobalPixelPosition.Y + root.PixelSize.Y;
            gap = Math.Max(spacing, (bottom - top) / panel.UIScale + spacing);
        }

        if (Math.Abs(_bottomGap - gap) < 0.5f)
            return;

        _bottomGap = gap;
        LayoutContainer.SetMarginTop(panel, -gap);
        LayoutContainer.SetMarginBottom(panel, -gap);
    }

    private static Label MakeLabel(string? key = null, bool contrast = false)
    {
        return new Label
        {
            Text = key == null ? string.Empty : Loc.GetString(key),
            MouseFilter = Control.MouseFilterMode.Ignore,
            Align = Label.AlignMode.Center,
            ClipText = true,
            FontColorOverride = Color.FromHex("#F8EBD6"),
            // Outline only glyphs: no empty panel or shape is drawn behind the reel.
            OutlineThicknessOverride = contrast ? 1.35f : null,
            OutlineColorOverride = contrast ? Color.FromHex("#14181B") : null,
        };
    }

    private void PlayInterfaceCue(SoundSpecifier sound)
    {
        // Only the two supplementary interface cues use this slider. The existing
        // bite, high tension, strike, ready and loss sounds retain their behavior.
        var gain = _configuration.GetCVar(Content.Shared.CCVar.CCVars.InterfaceVolume);
        if (!float.IsFinite(gain) || gain <= 0f)
            return;

        _audio?.PlayGlobal(sound, Filter.Local(), false,
            AudioParams.Default.AddVolume(-8f + SharedAudioSystem.GainToVolume(gain)));
    }

    private void PlayCue(SoundSpecifier sound)
    {
        _audio?.PlayGlobal(sound, Filter.Local(), false, AudioParams.Default.AddVolume(-8));
    }
}
