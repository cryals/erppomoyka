using Content.Arcane.Shared.Fishing;
using Content.Client.Gameplay;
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
    [Dependency] private IInputManager _input = default!;
    [Dependency] private IResourceCache _resources = default!;
    [UISystemDependency] private readonly FloatCycleClientSystem? _fishing = default!;
    [UISystemDependency] private readonly AudioSystem? _audio = default!;

    private static readonly SoundPathSpecifier BiteSound = new("/Audio/Effects/pop_high.ogg");
    private static readonly SoundPathSpecifier HighTensionSound = new("/Audio/Machines/twobeep.ogg");
    private static readonly SoundPathSpecifier StrikeSound = new("/Audio/Machines/high_tech_confirm.ogg");
    private static readonly TimeSpan StrikeCueDuration = TimeSpan.FromSeconds(0.65);
    private static readonly SoundPathSpecifier ReadySound = new("/Audio/Machines/quickbeep.ogg");
    private static readonly SoundPathSpecifier LostSound = new("/Audio/Effects/double_beep.ogg");

    private PanelContainer? _panel;
    private Label _phase = default!;
    private Label _reading = default!;
    private FloatTensionMeter _tension = default!;
    private BoxContainer _strikeRow = default!;
    private FloatStrikeMeter _strikeMeter = default!;
    private Label _strikeBind = default!;
    private BoxContainer _strikeCue = default!;
    private uint? _playedStrikeNonce;
    private FloatCycleViewEvent? _shown;
    private FloatOutcome? _previousOutcome;
    private TimeSpan _outcomeUntil;
    private bool _warnedHigh;
    private float _bottomGap;

    public void OnStateEntered(GameplayState state)
    {
        _phase = MakeLabel();
        _phase.Text = Loc.GetString("float-fishing-casting");
        _reading = MakeLabel();
        _reading.Text = Loc.GetString("float-fishing-readout", ("tension", 0), ("distance", 0f));
        _tension = new FloatTensionMeter(_resources);

        _strikeMeter = new FloatStrikeMeter(_resources);
        _strikeBind = MakeLabel();
        _strikeBind.ClipText = false;
        _strikeBind.Text = _input.GetKeyFunctionButtonString(ContentKeyFunctions.UseItemInHand);
        _strikeRow = new BoxContainer
        {
            MouseFilter = Control.MouseFilterMode.Ignore,
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            SeparationOverride = 8,
            Modulate = Color.Transparent,
            Children = { _strikeMeter, MakeKeycap() },
        };

        var strikeText = MakeLabel();
        strikeText.ClipText = false;
        strikeText.Text = Loc.GetString("float-fishing-strike-accepted");
        _strikeCue = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            HorizontalAlignment = Control.HAlignment.Center,
            SeparationOverride = 6,
            MouseFilter = Control.MouseFilterMode.Ignore,
            Modulate = Color.Transparent,
            Children =
            {
                new TextureRect
                {
                    Texture = FloatStrikeMeter.Load(_resources, "strike_check.png"),
                    Stretch = TextureRect.StretchMode.KeepCentered,
                    MouseFilter = Control.MouseFilterMode.Ignore,
                },
                strikeText,
            },
        };

        // Keep both alternatives measured/arranged before a phase arrives mid-frame.
        var heading = new Control
        {
            MouseFilter = Control.MouseFilterMode.Ignore,
            Children = { _phase, _strikeCue },
        };
        var meter = new Control
        {
            MouseFilter = Control.MouseFilterMode.Ignore,
            Children = { _tension, _strikeRow },
        };
        var body = new BoxContainer
        {
            MouseFilter = Control.MouseFilterMode.Ignore,
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 4,
            Children = { heading, meter, _reading },
        };
        _panel = new PanelContainer
        {
            Visible = false,
            MinWidth = 390,
            MouseFilter = Control.MouseFilterMode.Ignore,
            PanelOverride = new StyleBoxFlat
            {
                BackgroundColor = Color.FromHex("#10242FF5"),
                BorderColor = Color.FromHex("#72BFCC"),
                BorderThickness = new Thickness(1),
                ContentMarginLeftOverride = 12,
                ContentMarginRightOverride = 12,
                ContentMarginTopOverride = 8,
                ContentMarginBottomOverride = 8,
            },
            Children = { body },
        };
        UIManager.PopupRoot.AddChild(_panel);
        LayoutContainer.SetAnchorPreset(_panel, LayoutContainer.LayoutPreset.CenterBottom);
        LayoutContainer.SetMarginLeft(_panel, -195);
        LayoutContainer.SetMarginRight(_panel, 195);
        LayoutContainer.SetGrowHorizontal(_panel, LayoutContainer.GrowDirection.Both);
        LayoutContainer.SetGrowVertical(_panel, LayoutContainer.GrowDirection.Begin);
        _bottomGap = -1;
        PlaceAboveHands(_panel);
    }

    public void OnStateExited(GameplayState state)
    {
        _panel?.Dispose();
        _panel = null;
        _shown = null;
        _previousOutcome = null;
        _playedStrikeNonce = null;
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
            UpdateStrikeFeedback(view, _fishing.StrikeAcceptedAt);
            return;
        }

        _shown = null;
        _playedStrikeNonce = null;
        _phase.Modulate = Color.White;
        _strikeRow.Modulate = Color.Transparent;
        _strikeCue.Modulate = Color.Transparent;
        _tension.Modulate = Color.Transparent;
        _reading.Modulate = Color.Transparent;
        var outcome = _fishing.LastOutcome;
        if (outcome != null && _previousOutcome != outcome)
        {
            _previousOutcome = outcome;
            _outcomeUntil = _timing.RealTime + TimeSpan.FromSeconds(2);
            _phase.Text = Loc.GetString(outcome.Value switch
            {
                FloatOutcome.Landed => "float-fishing-caught",
                FloatOutcome.MissedBite => "float-fishing-missed",
                FloatOutcome.Escaped => "float-fishing-escaped",
                _ => "float-fishing-cancelled",
            });
            if (outcome is FloatOutcome.Escaped or FloatOutcome.MissedBite)
                PlayCue(LostSound);
        }

        _panel.Visible = outcome != null && _timing.RealTime < _outcomeUntil;
    }

    private void Display(FloatCycleViewEvent view)
    {
        if (_shown?.Phase != view.Phase || _shown?.Nonce != view.Nonce)
        {
            if (view.Phase == FloatPhase.Nibble)
                PlayCue(BiteSound);
            else if (view.Phase == FloatPhase.Ready)
                PlayCue(ReadySound);
        }

        if (_shown?.Nonce != view.Nonce || view.TensionPercent < 60)
            _warnedHigh = false;

        var high = view.TensionPercent >= 73;
        var low = view.TensionPercent <= 24;
        if (view.Phase == FloatPhase.Fight && high && !_warnedHigh)
        {
            _warnedHigh = true;
            PlayCue(HighTensionSound);
        }

        _shown = view;
        _previousOutcome = null;
        _phase.Text = Loc.GetString(view.Phase switch
        {
            FloatPhase.Cast => "float-fishing-casting",
            FloatPhase.Settled => "float-fishing-waiting",
            FloatPhase.Nibble => "float-fishing-bite",
            FloatPhase.Ready => "float-fishing-at-shore",
            _ when high => "float-fishing-high-tension",
            _ when low => "float-fishing-low-tension",
            _ => "float-fishing-playing",
        });
        var nibble = view.Phase == FloatPhase.Nibble;
        _tension.Modulate = nibble ? Color.Transparent : Color.White;
        _reading.Modulate = nibble ? Color.Transparent : Color.White;
        // Update the measured keycap in earlier states so the first bite frame needs no layout pass.
        var binding = _input.GetKeyFunctionButtonString(ContentKeyFunctions.UseItemInHand);
        if (_strikeBind.Text != binding)
            _strikeBind.Text = binding;

        if (!nibble)
        {
            _tension.Value = view.TensionPercent;
            _reading.Text = Loc.GetString("float-fishing-readout", ("tension", (int) view.TensionPercent),
                ("distance", view.DistanceTenths / 10.0));
        }
    }

    private void UpdateStrikeFeedback(FloatCycleViewEvent view, TimeSpan? acceptedAt)
    {
        var timeLeft = acceptedAt is { } time && _timing.RealTime - time < StrikeCueDuration;
        _phase.Modulate = timeLeft ? Color.Transparent : Color.White;
        _strikeCue.Modulate = timeLeft ? Color.White : Color.Transparent;
        if (timeLeft && _playedStrikeNonce != view.Nonce)
        {
            _playedStrikeNonce = view.Nonce;
            PlayCue(StrikeSound);
        }

        // Do not display a strike window after an accepted rod use while the next view is in flight.
        _strikeRow.Modulate = view.Phase == FloatPhase.Nibble && acceptedAt == null &&
            _strikeMeter.SetTiming(_timing.CurTime, view)
            ? Color.White
            : Color.Transparent;
    }

    private PanelContainer MakeKeycap()
    {
        var art = new StyleBoxTexture
        {
            Texture = FloatStrikeMeter.Load(_resources, "strike_keycap.png"),
            ContentMarginLeftOverride = 7,
            ContentMarginRightOverride = 7,
            ContentMarginTopOverride = 1,
            ContentMarginBottomOverride = 2,
        };
        art.SetPatchMargin(StyleBox.Margin.All, 4f);

        return new PanelContainer
        {
            MinWidth = 24f,
            MinHeight = 18f,
            MouseFilter = Control.MouseFilterMode.Ignore,
            PanelOverride = art,
            Children = { _strikeBind },
        };
    }

    private void PlaceAboveHands(PanelContainer panel)
    {
        const float spacing = 10f;
        var gap = 78f;
        if (UIManager.ActiveScreen?.GetWidget<HotbarGui>() is { VisibleInTree: true } hotbar &&
            hotbar.HandContainer is { VisibleInTree: true } hands && hands.PixelSize.Y > 0)
        {
            var top = hands.GlobalPixelPosition.Y;
            if (hotbar.SingleStorageContainer.ChildCount > 0)
                top = Math.Min(top, hotbar.SingleStorageContainer.GlobalPixelPosition.Y);
            if (hotbar.LeftStorageContainer.ChildCount > 0 || hotbar.RightStorageContainer.ChildCount > 0)
                top = Math.Min(top, hotbar.DoubleStorageContainer.GlobalPixelPosition.Y);

            var root = UIManager.PopupRoot;
            var bottom = root.GlobalPixelPosition.Y + root.PixelSize.Y;
            gap = Math.Max(spacing, (bottom - top) / panel.UIScale + spacing);
        }

        if (Math.Abs(_bottomGap - gap) < 0.5f)
            return;

        _bottomGap = gap;
        LayoutContainer.SetMarginTop(panel, -gap);
        LayoutContainer.SetMarginBottom(panel, -gap);
    }

    private static Label MakeLabel()
    {
        return new Label { MouseFilter = Control.MouseFilterMode.Ignore, Align = Label.AlignMode.Center, ClipText = true };
    }

    private void PlayCue(SoundSpecifier sound)
    {
        _audio?.PlayGlobal(sound, Filter.Local(), false, AudioParams.Default.AddVolume(-8));
    }
}
