using System.Numerics;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Shared.Configuration;
using Robust.Shared.Maths;
using Robust.Shared.Timing;

namespace Content.Client._Arcane.SwkWebUI;

/// <summary>
/// Native SS14 overlay rendered above WebViewControl during cold start and window resizing
/// so stale/mismatched CEF OSR texture strides are completely hidden behind a smooth SWK skeleton.
/// </summary>
public sealed partial class SwkSkeletonOverlay : Control
{
    [Dependency] private IConfigurationManager _cfg = default!;

    private bool _hiding;
    private float _alpha = 1f;
    private float _shimmerPhase;
    private const float FadeDurationSeconds = 0.08f;

    public SwkSkeletonOverlay()
    {
        IoCManager.InjectDependencies(this);
        HorizontalExpand = true;
        VerticalExpand = true;
        MouseFilter = MouseFilterMode.Stop;
    }

    public void ShowImmediately()
    {
        _hiding = false;
        _alpha = 1f;
        Visible = true;
        MouseFilter = MouseFilterMode.Stop;
    }

    public void BeginFadeOut()
    {
        if (!Visible)
            return;

        _hiding = true;
        MouseFilter = MouseFilterMode.Ignore;
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        if (!Visible)
            return;

        _shimmerPhase = (_shimmerPhase + args.DeltaSeconds * 2.4f) % (MathF.PI * 2f);

        if (_hiding)
        {
            _alpha = Math.Max(0f, _alpha - args.DeltaSeconds / FadeDurationSeconds);
            if (_alpha <= 0.001f)
            {
                _alpha = 0f;
                Visible = false;
                _hiding = false;
            }
        }
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);
        if (!Visible || _alpha <= 0.001f)
            return;

        var size = PixelSizeBox;
        if (size.Width <= 0 || size.Height <= 0)
            return;

        var isLight = string.Equals(
            SwkUiCVars.NormalizeColorMode(_cfg.GetCVar(SwkUiCVars.ColorMode)),
            SwkUiCVars.ColorLight,
            StringComparison.OrdinalIgnoreCase);

        var isCyan = string.Equals(
            SwkUiCVars.NormalizePalette(_cfg.GetCVar(SwkUiCVars.Palette)),
            SwkUiCVars.PaletteCyan,
            StringComparison.OrdinalIgnoreCase);

        var canvas = isLight
            ? Color.FromHex("#f2f4f8")
            : isCyan
                ? Color.FromHex("#131619")
                : Color.FromHex("#1e1e22");

        var surface = isLight
            ? Color.FromHex("#e3e7f0")
            : isCyan
                ? Color.FromHex("#1a1e23")
                : Color.FromHex("#25252a");

        var pulse = 0.5f + 0.5f * MathF.Sin(_shimmerPhase);
        var shimmer = isLight
            ? Color.InterpolateBetween(Color.FromHex("#d5dbe8"), Color.FromHex("#eceff6"), pulse)
            : isCyan
                ? Color.InterpolateBetween(Color.FromHex("#222830"), Color.FromHex("#2c3540"), pulse)
                : Color.InterpolateBetween(Color.FromHex("#30313c"), Color.FromHex("#464966"), pulse);

        var border = isLight
            ? Color.FromHex("#c6cddc")
            : Color.FromHex(isCyan ? "#2a3144" : "#46485a");

        handle.DrawRect(size, canvas.WithAlpha(_alpha));

        var pad = Math.Clamp((int) (14 * UIScale), 8, 20);
        var gap = Math.Clamp((int) (10 * UIScale), 6, 14);
        var w = size.Width - pad * 2;
        var h = size.Height - pad * 2;
        if (w < 40 || h < 40)
            return;

        // Top skeleton bar
        var topH = Math.Min((int) (34 * UIScale), h / 4);
        var topRect = UIBox2.FromDimensions(pad, pad, w, topH);
        DrawSkeletonCard(handle, topRect, surface, shimmer, border, _alpha);

        // Two-column body skeleton cards
        var bodyY = pad + topH + gap;
        var bodyH = h - topH - gap;
        if (bodyH < 30)
            return;

        if (w >= (int) (360 * UIScale))
        {
            var leftW = (w - gap) / 2;
            var rightW = w - gap - leftW;
            var leftRect = UIBox2.FromDimensions(pad, bodyY, leftW, bodyH);
            var rightRect = UIBox2.FromDimensions(pad + leftW + gap, bodyY, rightW, bodyH);
            DrawSkeletonCard(handle, leftRect, surface, shimmer, border, _alpha);
            DrawSkeletonCard(handle, rightRect, surface, shimmer, border, _alpha);
        }
        else
        {
            var singleRect = UIBox2.FromDimensions(pad, bodyY, w, bodyH);
            DrawSkeletonCard(handle, singleRect, surface, shimmer, border, _alpha);
        }
    }

    private static void DrawSkeletonCard(
        DrawingHandleScreen handle,
        UIBox2 rect,
        Color surface,
        Color shimmer,
        Color border,
        float alpha)
    {
        handle.DrawRect(rect, surface.WithAlpha(alpha));
        handle.DrawRect(rect, border.WithAlpha(alpha), filled: false);

        var inset = 10f;
        if (rect.Width <= inset * 2 + 12 || rect.Height <= inset * 2 + 12)
            return;

        var lineH = Math.Min(12f, (rect.Height - inset * 2) * 0.2f);
        var bar1 = UIBox2.FromDimensions(rect.Left + inset, rect.Top + inset, (rect.Width - inset * 2) * 0.55f, lineH);
        handle.DrawRect(bar1, shimmer.WithAlpha(alpha));

        if (rect.Height > inset * 2 + lineH * 3)
        {
            var bar2 = UIBox2.FromDimensions(rect.Left + inset, bar1.Bottom + 8f, (rect.Width - inset * 2) * 0.85f, lineH);
            handle.DrawRect(bar2, shimmer.WithAlpha(alpha * 0.85f));
        }

        if (rect.Height > inset * 2 + lineH * 5)
        {
            var bar3 = UIBox2.FromDimensions(rect.Left + inset, bar1.Bottom + 16f + lineH, (rect.Width - inset * 2) * 0.7f, lineH);
            handle.DrawRect(bar3, shimmer.WithAlpha(alpha * 0.7f));
        }
    }
}
