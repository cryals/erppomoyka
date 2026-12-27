using System.Numerics;
using Content.Arcane.Shared.Fishing;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Shared.Maths;

namespace Content.Arcane.Client.Fishing;

/// <summary>
/// Native reel art with one normalized arc for the server-owned strike target and fish, or the real tension.
/// </summary>
internal sealed class FloatReelDial : Control
{
    private const string Art = "/Textures/_Arcane/Interface/Fishing/";
    private const float Diameter = 96f;
    private const float ArcRadius = 33f;
    private const float SweepDegrees = 280f;
    private const float PivotDegrees = -140f;
    private const int SafeIntervals = 20;
    private const int WarningIntervals = 8;
    public const string DefaultTheme = "SS14DefaultTheme";
    public const int HighTensionPercent = 73;

    private readonly IResourceCache _resources;
    private readonly Dictionary<string, ThemeArt> _themeArt = new(StringComparer.Ordinal);
    private readonly Texture _defaultZone;
    private Texture? _dial;
    private Texture _zone;
    private readonly Texture _tension;
    private readonly Texture _warning;
    private readonly Texture _tip;
    private readonly Texture _fishRight;
    private readonly Texture _fishLeft;
    private DialMode _mode;
    private float _fishPosition;
    private float _zoneMin;
    private float _zoneMax;
    private int _zonePips;
    private bool _movingRight;
    private bool _neutralContact;
    private float _tensionValue;

    public FloatReelDial(IResourceCache resources)
    {
        MinSize = new Vector2(Diameter);
        HorizontalAlignment = HAlignment.Center;
        VerticalAlignment = VAlignment.Center;
        MouseFilter = MouseFilterMode.Ignore;

        _resources = resources;
        _defaultZone = _zone = Load(resources, "strike_reel_zone_pip.png");
        SetTheme(Theme.ID);
        _tension = Load(resources, "strike_reel_tension_pip.png");
        _warning = Load(resources, "strike_reel_warning_pip.png");
        _tip = Load(resources, "strike_reel_tension_tip.png");
        _fishRight = Load(resources, "strike_fish_right.png");
        _fishLeft = Load(resources, "strike_fish_left.png");
    }

    internal static Texture Load(IResourceCache resources, string file)
    {
        // Standalone HUD sprites use the resource cache's default nearest-neighbor sampling.
        return resources.GetResource<TextureResource>(Art + file, useFallback: false).Texture;
    }

    public Texture? Keycap { get; private set; }
    internal Texture? DialTexture => _dial;
    internal Texture ZoneTexture => _zone;
    public event Action? ThemeArtChanged;

    protected override void OnThemeUpdated()
    {
        base.OnThemeUpdated();
        SetTheme(Theme.ID);
        ThemeArtChanged?.Invoke();
    }

    private void SetTheme(string theme)
    {
        // Follow the effective inherited UI theme, not a possibly stale/invalid CVar.
        var art = FindThemeArt(theme);
        var fallback = FindThemeArt(DefaultTheme);
        _dial = art.Dial ?? fallback.Dial;
        _zone = art.Zone ?? fallback.Zone ?? _defaultZone;
        Keycap = art.Keycap ?? fallback.Keycap;
    }

    private ThemeArt FindThemeArt(string theme)
    {
        if (_themeArt.TryGetValue(theme, out var art))
            return art;

        art = new ThemeArt(FindThemeTexture($"{theme}.png"),
            FindThemeTexture($"{theme}-zone.png"),
            FindThemeTexture($"{theme}-keycap.png"));
        _themeArt.Add(theme, art);
        return art;
    }

    private Texture? FindThemeTexture(string file)
    {
        return _resources.TryGetResource<TextureResource>($"{Art}ReelThemes/{file}", out var resource)
            ? resource.Texture
            : null;
    }

    public void ShowIdle() => _mode = DialMode.Idle;

    public void ShowTension(int percent)
    {
        _mode = DialMode.Tension;
        _tensionValue = Math.Clamp(percent, 0, 100) / 100f;
    }

    public bool ShowStrike(TimeSpan now, FloatCycleViewEvent view, out bool inside, out bool movingRight)
    {
        inside = false;
        movingRight = false;
        if (now >= view.NibbleEndsAt || view.NibbleEndsAt <= view.NibbleStartedAt ||
            !float.IsFinite(view.StrikeZoneMin) || !float.IsFinite(view.StrikeZoneMax))
        {
            ShowIdle();
            return false;
        }

        // These are the same two simulation samples used in the authoritative strike check.
        var (zoneMin, zoneMax) = FloatStrikeTiming.SampleZone(now, view.NibbleStartedAt,
            view.StrikeZoneMin, view.StrikeZoneMax);
        var (position, sampledMovingRight) = FloatStrikeTiming.Sample(now, view.NibbleStartedAt, view.NibbleEndsAt);
        if (!float.IsFinite(zoneMin) || !float.IsFinite(zoneMax) ||
            zoneMin < 0f || zoneMax > 1f || zoneMax <= zoneMin)
        {
            ShowIdle();
            return false;
        }

        _mode = DialMode.Strike;
        _fishPosition = Math.Clamp(position, 0f, 1f);
        _movingRight = sampledMovingRight;
        _neutralContact = view.Presentation == FloatLinePresentation.NeutralContact;
        _zoneMin = zoneMin;
        _zoneMax = zoneMax;
        inside = FloatStrikeTiming.IsInside(_fishPosition, _zoneMin, _zoneMax);
        movingRight = _movingRight;
        // Count is derived only from the fixed base width, so translation cannot add/remove a pip.
        _zonePips = Math.Max(2, (int) MathF.Ceiling((view.StrikeZoneMax - view.StrikeZoneMin) * SweepDegrees / 8f) + 1);
        return true;
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        var center = PixelSize / 2f;
        if (_dial != null)
            DrawCentered(handle, _dial, center);

        switch (_mode)
        {
            case DialMode.Strike:
                for (var index = 0; index < _zonePips; index++)
                {
                    var position = _zoneMin + (_zoneMax - _zoneMin) * index / (_zonePips - 1);
                    DrawCentered(handle, _zone, Point(center, position));
                }

                var pointer = _neutralContact ? _tip : (_movingRight ? _fishRight : _fishLeft);
                DrawCentered(handle, pointer, Point(center, _fishPosition));
                break;
            case DialMode.Tension:
                const float warningStart = HighTensionPercent / 100f;
                for (var index = 0; index < SafeIntervals; index++)
                {
                    var position = warningStart * index / SafeIntervals;
                    if (position <= _tensionValue && _tensionValue > 0f)
                        DrawCentered(handle, _tension, Point(center, position));
                }

                for (var index = 0; index <= WarningIntervals; index++)
                {
                    var position = warningStart + (1f - warningStart) * index / WarningIntervals;
                    var ink = position <= _tensionValue ? Color.White : Color.White.WithAlpha(0.52f);
                    DrawCentered(handle, _warning, Point(center, position), ink);
                }

                DrawCentered(handle, _tip, Point(center, _tensionValue));
                break;
        }
    }

    private Vector2 Point(Vector2 center, float t)
    {
        // UI screen Y grows down, so this is clockwise from 12 o'clock with a bottom gap.
        var angle = (PivotDegrees + SweepDegrees * t) * (MathF.PI / 180f);
        return center + new Vector2(MathF.Sin(angle), -MathF.Cos(angle)) * (ArcRadius * UIScale);
    }

    private void DrawCentered(DrawingHandleScreen handle, Texture texture, Vector2 center, Color? color = null)
    {
        var size = texture.Size * UIScale;
        var upperLeft = center - size / 2f;
        // Snap only the sampled sprite's raster position, never the timing or target endpoints.
        upperLeft = new Vector2(MathF.Round(upperLeft.X), MathF.Round(upperLeft.Y));
        handle.DrawTextureRect(texture, UIBox2.FromDimensions(upperLeft, size), color);
    }

    private readonly record struct ThemeArt(Texture? Dial, Texture? Zone, Texture? Keycap);

    private enum DialMode : byte
    {
        Idle,
        Strike,
        Tension,
    }
}
