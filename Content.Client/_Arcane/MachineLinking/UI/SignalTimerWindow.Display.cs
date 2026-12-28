using System.Globalization;
using Content.Client.Stylesheets;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;

namespace Content.Client.MachineLinking.UI;

public sealed partial class SignalTimerWindow
{
    private static readonly Color StandbySegments = Color.FromHex("#79D3BE");
    private static readonly Color RunningSegments = Color.FromHex("#9BF4D8");
    private static readonly TimeSpan DefaultMaxDelay = TimeSpan.FromSeconds(3599);

    private TimeSpan _configuredDelay;
    private long _shownSeconds = -1;
    private bool _canEditDelay;

    /// <summary>
    /// Initializes the countdown display and binds the minute and second fields to the configured delay.
    /// </summary>
    private void InitializeTimerDisplay()
    {
        var resources = IoCManager.Resolve<IResourceCache>();
        var font = new VectorFont(resources.GetResource<FontResource>(
            "/Fonts/_Arcane/DSEG/DSEG7Classic-Regular.ttf"), 43);
        Countdown.FontOverride = font;
        UnlitSegments.FontOverride = font;

        MinutesEdit.OnFocusExit += _ => CommitDelay();
        MinutesEdit.OnTextEntered += _ => CommitDelay();
        SecondsEdit.OnFocusExit += _ => CommitDelay();
        SecondsEdit.OnTextEntered += _ => CommitDelay();

        SetDelayFields(TimeSpan.Zero);
        UpdateCountdown(TimeSpan.Zero);
    }

    private void CommitDelay()
    {
        if (!_canEditDelay)
            return;

        var delay = ParseDelay(MinutesEdit.Text, SecondsEdit.Text, _configuredDelay);
        if (delay != _configuredDelay)
        {
            _configuredDelay = delay;
            OnCurrentDelayChanged?.Invoke(delay);
        }

        SetDelayFields(_configuredDelay);
    }

    internal static TimeSpan ParseDelay(string minuteText, string secondText, TimeSpan configuredDelay)
    {
        if (int.TryParse(minuteText, NumberStyles.None, CultureInfo.InvariantCulture, out var minutes) &&
            minutes <= 99999 &&
            decimal.TryParse(secondText.Replace(',', '.'), NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture, out var seconds) && seconds < 60)
        {
            var delay = TimeSpan.FromSeconds(minutes * 60d + (double) seconds);
            var maxDelay = configuredDelay > DefaultMaxDelay ? configuredDelay : DefaultMaxDelay;
            if (delay > maxDelay)
                delay = maxDelay;

            return delay;
        }

        return configuredDelay;
    }

    private void SetDelayFields(TimeSpan delay)
    {
        _configuredDelay = delay < TimeSpan.Zero ? TimeSpan.Zero : delay;
        var minutes = _configuredDelay.Ticks / TimeSpan.TicksPerMinute;
        var seconds = (decimal) (_configuredDelay.Ticks % TimeSpan.TicksPerMinute) / TimeSpan.TicksPerSecond;
        MinutesEdit.Text = minutes.ToString("00", CultureInfo.InvariantCulture);
        SecondsEdit.Text = seconds.ToString("00.#######", CultureInfo.InvariantCulture);
    }

    private void UpdateCountdown(TimeSpan remaining)
    {
        var seconds = Math.Max(0, (long) Math.Ceiling(remaining.TotalSeconds));
        if (_shownSeconds == seconds)
            return;

        _shownSeconds = seconds;
        var text = (seconds / 60).ToString("00", CultureInfo.InvariantCulture) + ":" +
            (seconds % 60).ToString("00", CultureInfo.InvariantCulture);
        var segments = new string('8', text.Length - 3) + ":88";
        if (UnlitSegments.Text != segments)
            UnlitSegments.Text = segments;
        Countdown.Text = text;
    }

    private void SetDisplayRunning(bool running)
    {
        Countdown.FontColorOverride = running ? RunningSegments : StandbySegments;
        StartTimer.Text = Loc.GetString(running ? "arcane-signal-timer-stop" : "signal-timer-menu-start");

        if (running)
            StartTimer.AddStyleClass(StyleClass.Negative);
        else
            StartTimer.RemoveStyleClass(StyleClass.Negative);

        UpdateCountdown(running && _triggerTime is { } trigger ? trigger - _timing.CurTime : TimeSpan.Zero);
    }
}
