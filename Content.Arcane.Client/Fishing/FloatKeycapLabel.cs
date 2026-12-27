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

    // The existing 246 logical-pixel instrument has eight pixels of cap padding.
    // Leave additional room so a real four-key chord never expands the dial.
    internal const float MaximumLineInkWidth = 226f;
    private const float LineGap = 2f;
    private Font? _layoutFont;
    private string? _layoutText;
    private float _layoutScale = float.NaN;
    private InkLine[] _lines = [];
    private Vector2 _singleInkSize;
    private Vector2 _blockInkSize;

    internal readonly record struct InkLine(string Text, UIBox2 Bounds);

    // Keep the *unwrapped* size for the controller's existing center/footer
    // decision. The full actual binding remains the Label's Text, too.
    public Vector2 InkSize
    {
        get
        {
            EnsureLayout();
            return _singleInkSize / UIScale;
        }
    }

    internal IReadOnlyList<InkLine> DisplayLines
    {
        get
        {
            EnsureLayout();
            return _lines;
        }
    }

    protected override Vector2 MeasureOverride(Vector2 availableSize)
    {
        EnsureLayout();
        return _blockInkSize / UIScale;
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        EnsureLayout();
        for (var index = 0; index < _lines.Length; index++)
        {
            var origin = BaselineForLine(index);
            foreach (var rune in _lines[index].Text.EnumerateRunes())
                origin.X += _layoutFont!.DrawChar(handle, rune, origin, UIScale, Ink);
        }
    }

    internal Vector2 BaselineForLine(int index)
    {
        EnsureLayout();
        var bounds = _lines[index].Bounds;
        var y = (PixelSize.Y - _blockInkSize.Y) / 2f;
        var gap = Math.Max(1f, LineGap * UIScale);
        for (var preceding = 0; preceding < index; preceding++)
            y += _lines[preceding].Bounds.Size.Y + gap;

        // Each line's actual ink is centered independently. The whole block
        // is vertically centered, retaining the original baseline for one line.
        return new Vector2(
            MathF.Round((PixelSize.X - bounds.Left - bounds.Right) / 2f),
            MathF.Round(y - bounds.Top));
    }

    private void EnsureLayout()
    {
        var font = KeyFont;
        var text = Text ?? string.Empty;
        if (ReferenceEquals(font, _layoutFont) && text == _layoutText && UIScale == _layoutScale)
            return;

        _layoutFont = font;
        _layoutText = text;
        _layoutScale = UIScale;
        var bounds = GetInkBounds(font, text);
        _singleInkSize = bounds.Size;
        _lines = Wrap(font, text, bounds, MaximumLineInkWidth * UIScale);
        _blockInkSize = Vector2.Zero;
        foreach (var line in _lines)
        {
            _blockInkSize.X = Math.Max(_blockInkSize.X, line.Bounds.Size.X);
            _blockInkSize.Y += line.Bounds.Size.Y;
        }
        _blockInkSize.Y += Math.Max(1f, LineGap * UIScale) * (_lines.Length - 1);
    }

    private InkLine[] Wrap(Font font, string text, UIBox2 bounds, float limit)
    {
        if (bounds.Size.X <= limit)
            return [new InkLine(text, bounds)];

        // Prefer a two-line balanced split immediately after a real '+'.
        // Do not discard separators or words, including a literal Numpad +.
        var split = FindBalancedSplit(font, text, limit, plusOnly: true);
        if (split < 0)
            split = FindBalancedSplit(font, text, limit, plusOnly: false);
        if (split > 0)
        {
            var first = text[..split];
            var second = text[split..];
            return [new InkLine(first, GetInkBounds(font, first)), new InkLine(second, GetInkBounds(font, second))];
        }

        // Defensive handling for a future exceptionally long native key name.
        // If it cannot fit two lines, keep every rune instead of clipping it.
        var lines = new List<InkLine>();
        var rest = text;
        while (rest.Length > 0)
        {
            var restBounds = GetInkBounds(font, rest);
            if (restBounds.Size.X <= limit)
            {
                lines.Add(new InkLine(rest, restBounds));
                break;
            }

            var index = 0;
            var fit = 0;
            var firstRune = 0;
            foreach (var rune in rest.EnumerateRunes())
            {
                index += rune.Utf16SequenceLength;
                if (firstRune == 0)
                    firstRune = index;
                if (GetInkBounds(font, rest[..index]).Size.X > limit)
                    break;
                fit = index;
            }
            // A single unusually large glyph still must be shown.
            fit = Math.Max(fit, firstRune);
            var part = rest[..fit];
            lines.Add(new InkLine(part, GetInkBounds(font, part)));
            rest = rest[fit..];
        }

        return lines.ToArray();
    }

    private int FindBalancedSplit(Font font, string text, float limit, bool plusOnly)
    {
        var best = -1;
        var bestWidth = float.PositiveInfinity;
        var index = 0;
        foreach (var rune in text.EnumerateRunes())
        {
            index += rune.Utf16SequenceLength;
            if (index >= text.Length || plusOnly && rune.Value != '+')
                continue;

            var first = GetInkBounds(font, text[..index]).Size.X;
            var second = GetInkBounds(font, text[index..]).Size.X;
            var width = Math.Max(first, second);
            if (width > limit || width >= bestWidth)
                continue;
            best = index;
            bestWidth = width;
        }

        return best;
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
