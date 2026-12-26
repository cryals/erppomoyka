using System.Numerics;
using Content.Arcane.Shared.Bitrunning;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Input;
using Robust.Shared.Maths;

namespace Content.Arcane.Client.Bitrunning.UI;

/// <summary>Read-only planning card; the curve is a relative activity index, never individual catch odds.</summary>
public sealed class FishingWeatherAdvicePanel : BoxContainer
{
    private readonly RichTextLabel _current = new() { HorizontalExpand = true };
    private readonly RichTextLabel _peak = new() { HorizontalExpand = true };
    private readonly RichTextLabel _axis = new() { HorizontalExpand = true };
    private readonly RichTextLabel _inspection = new() { HorizontalExpand = true };
    private readonly RichTextLabel _disclaimer = new() { HorizontalExpand = true };
    private readonly RichTextLabel[] _windows = new RichTextLabel[6];
    private FishingWeatherAdvice? _advice;
    public FishingWeatherActivityGraph Graph { get; } = new();

    public FishingWeatherAdvicePanel()
    {
        Orientation = LayoutOrientation.Vertical;
        SeparationOverride = 5;
        HorizontalExpand = true;
        Margin = new Thickness(8, 3, 4, 8);
        Visible = false;
        AddChild(_current);
        AddChild(_peak);
        AddChild(_axis);
        AddChild(Graph);
        Graph.SelectionChanged += UpdateInspection;
        AddChild(_inspection);
        var grid = new GridContainer { Columns = 2, HSeparationOverride = 6, VSeparationOverride = 4, HorizontalExpand = true };
        for (var i = 0; i < _windows.Length; i++)
        {
            var panel = new PanelContainer { HorizontalExpand = true };
            var label = new RichTextLabel { HorizontalExpand = true, Margin = new Thickness(4) };
            panel.AddChild(label);
            _windows[i] = label;
            grid.AddChild(panel);
        }
        AddChild(grid);
        AddChild(_disclaimer);
    }

    public void SetAdvice(FishingWeatherAdvice? advice)
    {
        Visible = advice is { Windows.Length: 6, Samples.Length: 25 };
        if (!Visible || advice == null)
        {
            _advice = null;
            Graph.SetAdvice(null);
            ClearText(_current);
            ClearText(_peak);
            ClearText(_axis);
            ClearText(_inspection);
            ClearText(_disclaimer);
            foreach (var label in _windows)
                ClearText(label);
            return;
        }

        _advice = advice;
        SetText(_current, Loc.GetString("bitrunning-fishing-advice-now",
            ("time", Clock(advice.LocalMinute)),
            ("dayphase", Loc.GetString(advice.Daylight ? "bitrunning-fishing-advice-day" : "bitrunning-fishing-advice-night")),
            ("weather", Loc.GetString(advice.WeatherKey))));
        SetText(_peak, advice.PeakDay is { } peakDay && advice.PeakMinute is { } peakMinute
            ? Loc.GetString("bitrunning-fishing-advice-peak", ("time", WindowTime(peakDay, peakMinute, advice.LocalDay)))
            : Loc.GetString("bitrunning-fishing-advice-no-peak"));
        SetText(_axis, Loc.GetString("bitrunning-fishing-advice-axis",
            ("start", Clock(advice.LocalMinute)),
            ("end", WindowTime(advice.Samples[^1].LocalDay, advice.Samples[^1].LocalMinute, advice.LocalDay)),
            ("sunrise", Clock(advice.SunriseMinute)), ("sunset", Clock(advice.SunsetMinute))));
        Graph.SetAdvice(advice);
        UpdateInspection();
        for (var i = 0; i < _windows.Length; i++)
        {
            var window = advice.Windows[i];
            SetText(_windows[i], Loc.GetString("bitrunning-fishing-advice-window",
                ("start", WindowTime(window.StartDay, window.StartMinute, advice.LocalDay)),
                ("end", WindowTime(window.EndDay, window.EndMinute, advice.LocalDay)),
                ("weather", Loc.GetString(window.WeatherKey))));
        }
        SetText(_disclaimer, Loc.GetString("bitrunning-fishing-advice-disclaimer"));
    }

    private void UpdateInspection()
    {
        if (_advice is not { } advice || Graph.SelectedSample is not { } sample)
        {
            ClearText(_inspection);
            return;
        }
        var activity = sample.Activity switch
        {
            <= 5 => "bitrunning-fishing-advice-activity-low",
            <= 10 => "bitrunning-fishing-advice-activity-normal",
            <= 15 => "bitrunning-fishing-advice-activity-elevated",
            _ => "bitrunning-fishing-advice-activity-high",
        };
        SetText(_inspection, Loc.GetString("bitrunning-fishing-advice-inspection",
            ("time", WindowTime(sample.LocalDay, sample.LocalMinute, advice.LocalDay)),
            ("phase", Loc.GetString(!sample.Daylight ? "bitrunning-fishing-advice-night" :
                sample.LocalMinute < advice.SunriseMinute + (advice.SunsetMinute - advice.SunriseMinute) / 4
                    ? "bitrunning-fishing-advice-morning" : "bitrunning-fishing-advice-day")),
            ("weather", Loc.GetString(sample.WeatherKey)), ("activity", Loc.GetString(activity))));
    }

    private static void SetText(RichTextLabel label, string text)
    {
        if (label.Text != text)
            label.SetMessage(text);
    }

    private static void ClearText(RichTextLabel label)
    {
        if (label.Text != null)
            label.Clear();
    }

    private static string Clock(int minute) => $"{minute / 60:D2}:{minute % 60:D2}";

    private static string WindowTime(long day, int minute, long currentDay)
        => day == currentDay ? Clock(minute) : Loc.GetString("bitrunning-fishing-advice-next-day",
            ("days", day - currentDay), ("time", Clock(minute)));
}

/// <summary>Local native drawing and time inspection only. No UI messages, prediction or gameplay authority.</summary>
public sealed class FishingWeatherActivityGraph : Control
{
    private static readonly Color Canvas = Color.FromHex("#11191E");
    private static readonly Color MorningFill = Color.FromHex("#354039");
    private static readonly Color DayFill = Color.FromHex("#243038");
    private static readonly Color NightFill = Color.FromHex("#17212D");
    private static readonly Color Grid = Color.FromHex("#43545D");
    private static readonly Color Curve = Color.FromHex("#7DD8C6");
    private static readonly Color Accent = Color.FromHex("#E8BE81");
    private static readonly Color Selection = Color.FromHex("#E9F0F0");
    private FishingWeatherAdvice? _advice;
    private int _selected;
    public event Action? SelectionChanged;
    public event Action? Clicked;
    public int SampleCount => _advice?.Samples.Length ?? 0;
    public int SelectedIndex => _selected;
    public FishingWeatherAdviceSample? SelectedSample => _advice?.Samples[_selected];

    public FishingWeatherActivityGraph()
    {
        MinSize = new Vector2(0, 112);
        HorizontalExpand = true;
        MouseFilter = MouseFilterMode.Stop;
    }

    public void SetAdvice(FishingWeatherAdvice? advice)
    {
        var old = SelectedSample;
        _advice = advice is { Samples.Length: 25 } ? advice : null;
        _selected = 0;
        if (_advice != null && old != null && Absolute(old) >= Absolute(_advice.Samples[0]))
            _selected = Nearest(Absolute(old));
        ToolTip = _advice == null ? null : Loc.GetString("bitrunning-fishing-advice-chart-tooltip");
    }

    public void MoveSelection(int step)
    {
        if (_advice == null)
            return;
        _selected = Math.Clamp(_selected + step, 0, _advice.Samples.Length - 1);
        SelectionChanged?.Invoke();
    }

    protected override void KeyBindDown(GUIBoundKeyEventArgs args)
    {
        base.KeyBindDown(args);
        if (_advice == null || args.Function != EngineKeyFunctions.UIClick || Size.X <= 16)
            return;
        var samples = _advice.Samples;
        var t = Math.Clamp((args.RelativePosition.X - 8) / (Size.X - 16), 0f, 1f);
        var target = Absolute(samples[0]) + t * (Absolute(samples[^1]) - Absolute(samples[0]));
        _selected = Nearest((long) Math.Round(target));
        SelectionChanged?.Invoke();
        Clicked?.Invoke();
        args.Handle();
    }

    private int Nearest(long target)
    {
        var samples = _advice!.Samples;
        var selected = 0;
        for (var i = 1; i < samples.Length; i++)
            if (Math.Abs(Absolute(samples[i]) - target) < Math.Abs(Absolute(samples[selected]) - target))
                selected = i;
        return selected;
    }

    private static long Absolute(FishingWeatherAdviceSample sample) => sample.LocalDay * 1440 + sample.LocalMinute;

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);
        if (_advice is not { } advice || PixelWidth <= 0 || PixelHeight <= 0)
            return;
        var pad = 8 * UIScale;
        var right = PixelWidth - pad;
        var top = 14 * UIScale;
        var bottom = PixelHeight - pad;
        if (right <= pad || bottom <= top)
            return;
        var samples = advice.Samples;
        var start = Absolute(samples[0]);
        var end = Absolute(samples[^1]);
        if (end <= start)
            return;
        float X(long minute) => pad + (right - pad) * (minute - start) / (end - start);
        float Y(byte activity) => bottom - (bottom - top) * activity / 20f;
        void Vertical(float x, float y1, float y2, Color color) =>
            handle.DrawLine(new Vector2(x, y1), new Vector2(x, y2), color);

        handle.DrawRect(new UIBox2(0, 0, PixelWidth, PixelHeight), Canvas);
        // Actual dawn/dusk from the same authoritative location profile. Shade exact intervals.
        for (var day = start / 1440; day <= end / 1440; day++)
        {
            var dawn = day * 1440 + advice.SunriseMinute;
            var dusk = day * 1440 + advice.SunsetMinute;
            Fill(day * 1440, dawn, NightFill);
            var morningEnd = dawn + (dusk - dawn) / 4;
            Fill(dawn, morningEnd, MorningFill);
            Fill(morningEnd, dusk, DayFill);
            Fill(dusk, (day + 1) * 1440, NightFill);
            Boundary(dawn, true);
            Boundary(dusk, false);
        }
        for (byte level = 0; level <= 20; level += 5)
            handle.DrawLine(new Vector2(pad, Y(level)), new Vector2(right, Y(level)), Grid);

        foreach (var window in advice.Windows)
        {
            var boundary = window.StartDay * 1440 + window.StartMinute;
            if (boundary > start && boundary < end)
                Vertical(X(boundary), top, bottom, Grid);
        }
        // Do not connect samples across a weather-front change: the real simulation can step.
        for (var i = 1; i < samples.Length; i++)
        {
            var a = samples[i - 1];
            var b = samples[i];
            if (a.WeatherKey == b.WeatherKey)
                handle.DrawLine(new Vector2(X(Absolute(a)), Y(a.Activity)),
                    new Vector2(X(Absolute(b)), Y(b.Activity)), Curve);
        }
        foreach (var s in samples)
        {
            var x = X(Absolute(s));
            var y = Y(s.Activity);
            handle.DrawRect(new UIBox2(x - UIScale, y - UIScale, x + UIScale, y + UIScale), Curve);
        }
        if (advice.PeakDay is { } peakDay && advice.PeakMinute is { } peakMinute && advice.PeakActivity is { } peak)
        {
            var time = peakDay * 1440 + peakMinute;
            if (time >= start && time <= end)
            {
                var x = X(time);
                var y = Y(peak);
                var r = 4 * UIScale;
                Vertical(x, top, bottom, Accent);
                handle.DrawLine(new Vector2(x, y-r), new Vector2(x+r, y), Accent);
                handle.DrawLine(new Vector2(x+r, y), new Vector2(x, y+r), Accent);
                handle.DrawLine(new Vector2(x, y+r), new Vector2(x-r, y), Accent);
                handle.DrawLine(new Vector2(x-r, y), new Vector2(x, y-r), Accent);
            }
        }
        var selected = samples[_selected];
        var sx = X(Absolute(selected));
        var sy = Y(selected.Activity);
        Vertical(sx, top, bottom, Selection);
        var radius = 3 * UIScale;
        handle.DrawRect(new UIBox2(sx-radius, sy-radius, sx+radius, sy+radius), Selection, false);
        handle.DrawRect(new UIBox2(0, 0, PixelWidth, PixelHeight), Grid, false);

        void Fill(long from, long to, Color color)
        {
            var leftMinute = Math.Max(from, start);
            var rightMinute = Math.Min(to, end);
            if (rightMinute > leftMinute)
                handle.DrawRect(new UIBox2(X(leftMinute), top, X(rightMinute), bottom), color);
        }

        void Boundary(long minute, bool sunrise)
        {
            if (minute < start || minute > end)
                return;
            var x = X(minute);
            Vertical(x, top, bottom, Accent);
            var y = 6 * UIScale;
            var r = 2 * UIScale;
            // Small geometric sun, or sunset horizon, independent of OS emoji/fonts.
            handle.DrawRect(new UIBox2(x-r, y-r, x+r, y+r), Accent, false);
            handle.DrawLine(new Vector2(x-2*r, y), new Vector2(x-r, y), Accent);
            handle.DrawLine(new Vector2(x+r, y), new Vector2(x+2*r, y), Accent);
            if (sunrise)
                handle.DrawLine(new Vector2(x, y-2*r), new Vector2(x, y-r), Accent);
            else
                handle.DrawLine(new Vector2(x-2*r, y+2*r), new Vector2(x+2*r, y+2*r), Accent);
        }
    }
}
