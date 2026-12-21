using Content.Arcane.Shared.Fishing;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Shared.Maths;

namespace Content.Arcane.Client.Fishing;

/// <summary>
/// A passive strike meter that uses the authoritative timing model and native pixel textures.
/// </summary>
internal sealed class FloatStrikeMeter : Control
{
    private const string Art = "/Textures/_Arcane/Interface/Fishing/";
    private readonly StyleBoxTexture _rail;
    private readonly Texture _hatch;
    private readonly Texture _targetLeft;
    private readonly Texture _targetRight;
    private readonly Texture _fishRight;
    private readonly Texture _fishLeft;
    private float _opens;
    private float _closes;
    private float _cursor;
    private bool _movingRight;

    public FloatStrikeMeter(IResourceCache resources)
    {
        HorizontalExpand = true;
        MinHeight = 18f;
        MouseFilter = MouseFilterMode.Ignore;

        _rail = MakeTrack(resources);
        _hatch = Load(resources, "strike_zone_tile.png");
        _targetLeft = Load(resources, "strike_zone_left.png");
        _targetRight = Load(resources, "strike_zone_right.png");
        _fishRight = Load(resources, "strike_fish_right.png");
        _fishLeft = Load(resources, "strike_fish_left.png");
    }

    internal static Texture Load(IResourceCache resources, string file)
    {
        // Standalone HUD sprites use the resource cache's default nearest-neighbor sampling.
        return resources.GetResource<TextureResource>(Art + file, useFallback: false).Texture;
    }

    internal static StyleBoxTexture MakeTrack(IResourceCache resources)
    {
        return new StyleBoxTexture
        {
            Texture = Load(resources, "strike_track.png"),
            PatchMarginLeft = 5f,
            PatchMarginRight = 5f,
            PatchMarginTop = 2f,
            PatchMarginBottom = 2f,
        };
    }

    internal static void DrawTiles(DrawingHandleScreen handle, Texture sprite, float left, float right,
        float center, float scale)
    {
        var tileWidth = sprite.Width * scale;
        var top = center - sprite.Height * scale / 2f;
        var bottom = center + sprite.Height * scale / 2f;
        for (var x = left; x < right; x += tileWidth)
        {
            var end = Math.Min(x + tileWidth, right);
            handle.DrawTextureRectRegion(sprite, new UIBox2(x, top, end, bottom),
                new UIBox2(0, 0, (end - x) / scale, sprite.Height));
        }
    }

    public bool SetTiming(TimeSpan now, FloatCycleViewEvent view)
    {
        if (now >= view.NibbleEndsAt || view.NibbleEndsAt <= view.NibbleStartedAt ||
            !float.IsFinite(view.StrikeZoneMin) || !float.IsFinite(view.StrikeZoneMax))
        {
            return false;
        }

        _opens = Math.Clamp(view.StrikeZoneMin, 0f, 1f);
        _closes = Math.Clamp(view.StrikeZoneMax, 0f, 1f);
        var (position, movingRight) = FloatStrikeTiming.Sample(now, view.NibbleStartedAt, view.NibbleEndsAt);
        _cursor = Math.Clamp(position, 0f, 1f);
        _movingRight = movingRight;
        return _closes > _opens;
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        var scale = UIScale;
        var fish = _movingRight ? _fishRight : _fishLeft;
        var halfWidth = fish.Width * scale / 2f;
        var halfHeight = fish.Height * scale / 2f;
        var left = Math.Max(5f * scale, halfWidth);
        var width = PixelWidth - 2f * left;
        if (width <= 0f)
            return;

        var center = PixelHeight / 2f;
        _rail.Draw(handle, new UIBox2(0, center - 7f * scale, PixelWidth, center + 7f * scale), scale);
        var targetLeft = MathF.Round(left + width * _opens);
        var targetRight = MathF.Round(left + width * _closes);
        var targetTop = center - 5f * scale;
        var targetBottom = center + 5f * scale;
        var cap = 2f * scale;

        if (targetRight - targetLeft >= 2f * cap)
        {
            DrawTiles(handle, _hatch, targetLeft + cap, targetRight - cap, center, scale);
            handle.DrawTextureRect(_targetLeft, new UIBox2(targetLeft, targetTop, targetLeft + cap, targetBottom));
            handle.DrawTextureRect(_targetRight, new UIBox2(targetRight - cap, targetTop, targetRight, targetBottom));
        }

        var cursor = MathF.Round(left + width * _cursor);
        handle.DrawTextureRect(fish, new UIBox2(cursor - halfWidth, center - halfHeight,
            cursor + halfWidth, center + halfHeight));
    }
}

/// <summary>
/// Renders the existing tension percentage using the same native rail, with a separate fill sprite.
/// </summary>
internal sealed class FloatTensionMeter : Control
{
    private readonly StyleBoxTexture _rail;
    private readonly Texture _fill;

    public int Value { get; set; }

    public FloatTensionMeter(IResourceCache resources)
    {
        MinHeight = 14f;
        MouseFilter = MouseFilterMode.Ignore;
        _rail = FloatStrikeMeter.MakeTrack(resources);
        _fill = FloatStrikeMeter.Load(resources, "strike_tension_tile.png");
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        var scale = UIScale;
        var left = 5f * scale;
        var width = PixelWidth - 2f * left;
        if (width <= 0f)
            return;

        var center = PixelHeight / 2f;
        _rail.Draw(handle, new UIBox2(0, center - 7f * scale, PixelWidth, center + 7f * scale), scale);
        var right = MathF.Round(left + width * Math.Clamp(Value, 0, 100) / 100f);
        FloatStrikeMeter.DrawTiles(handle, _fill, left, right, center, scale);
    }
}
