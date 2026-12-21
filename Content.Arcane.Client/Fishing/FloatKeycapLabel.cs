using System.Numerics;
using System.Text;
using Robust.Client.Graphics;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Maths;

namespace Content.Arcane.Client.Fishing;

/// <summary>
/// Centers the ink of the native binding, not the font's full ascender/descender line box.
/// </summary>
internal sealed class FloatKeycapLabel : Label
{
    private static readonly Color Ink = Color.FromHex("#F4F4F4");

    public FloatKeycapLabel()
    {
        VerticalAlignment = VAlignment.Stretch;
        MouseFilter = MouseFilterMode.Ignore;
    }

    private Font KeyFont => TryGetStyleProperty<Font>(StylePropertyFont, out var font)
        ? font
        : UserInterfaceManager.ThemeDefaults.LabelFont;

    public Vector2 InkSize => GetInkBounds(KeyFont, Text ?? string.Empty).Size / UIScale;

    protected override Vector2 MeasureOverride(Vector2 availableSize) => InkSize;

    protected override void Draw(DrawingHandleScreen handle)
    {
        var text = Text ?? string.Empty;
        var font = KeyFont;
        var bounds = GetInkBounds(font, text);
        // Pixel-snapped baseline, just like Label. Bearings preserve true optical centering at any UI scale.
        var origin = ((Vector2) PixelSize - bounds.TopLeft - bounds.BottomRight) / 2f;
        origin = new Vector2(MathF.Round(origin.X), MathF.Round(origin.Y));
        foreach (var rune in text.EnumerateRunes())
            origin.X += font.DrawChar(handle, rune, origin, UIScale, Ink);
    }

    private UIBox2 GetInkBounds(Font font, string text)
    {
        var pen = 0;
        var min = new Vector2(float.PositiveInfinity);
        var max = new Vector2(float.NegativeInfinity);
        foreach (var rune in text.EnumerateRunes())
        {
            if (font.GetCharMetrics(rune, UIScale) is not { } glyph)
                continue;

            if (glyph.Width > 0 && glyph.Height > 0)
            {
                var topLeft = new Vector2(pen + glyph.BearingX, -glyph.BearingY);
                min = Vector2.Min(min, topLeft);
                max = Vector2.Max(max, topLeft + new Vector2(glyph.Width, glyph.Height));
            }

            pen += glyph.Advance;
        }

        return float.IsFinite(min.X) ? new UIBox2(min, max) : new UIBox2(Vector2.Zero, Vector2.Zero);
    }
}
