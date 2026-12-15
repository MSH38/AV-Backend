using System.Text.RegularExpressions;

namespace AVSystem.Core.Timers;

/// <summary>Visual settings only; they cannot change timer or OBS production state.</summary>
public sealed record TimerBrowserAppearance(int Width = 960, int Height = 320, int FontSize = 160,
    string Font = "Manrope", string Digits = "#FFFFFF", string Background = "#181E2A", bool Transparent = true,
    string Warning = "#FFA500", string Critical = "#FA8072")
{
    public void Validate()
    {
        if (Width is < 160 or > 3840 || Height is < 80 or > 2160 || FontSize is < 16 or > 600 ||
            Font is not ("Manrope" or "monospace" or "sans-serif") ||
            new[] { Digits, Background, Warning, Critical }.Any(x => x is null || !Regex.IsMatch(x, "\\A#[0-9a-fA-F]{6}\\z")))
            throw new ArgumentException("Use supported dimensions, font and six-digit #RRGGBB colors.");
    }
}

/// <summary>Public audience projection. No speaker/context, thresholds, cues or flash phase.</summary>
public sealed record AudienceTimerContent(Guid Session, long Version, int RemainingSeconds, string RunState,
    bool Visible, bool Stale, AudienceTimerAppearance Appearance);

/// <summary>Audience-safe visual options with no presenter warning or critical palette.</summary>
public sealed record AudienceTimerAppearance(int Width, int Height, int FontSize, string Font,
    string Digits, string Background, bool Transparent);

/// <summary>Presenter visual projection. Alarm audio remains on the Media Server.</summary>
public sealed record PresenterTimerContent(Guid Session, long Version, int RemainingSeconds, string RunState,
    bool Visible, bool Stale, TimerBrowserAppearance Appearance, string Cue, bool FlashDimmed);

/// <summary>Bounded visual mailbox. Only application-owned publications advance its freshness.</summary>
public sealed class TimerBrowserContent(TimeProvider? clock = null)
{
    public static readonly TimeSpan StaleAfter = TimeSpan.FromSeconds(2);
    private readonly TimeProvider time = clock ?? TimeProvider.System;
    private readonly object gate = new();
    private readonly Guid session = Guid.NewGuid();
    private TimerReading? reading;
    private long version, publishedAt;
    private bool visible;
    private TimerBrowserAppearance presenter = new(Digits: "#90EE90"), audience = new();

    public void Publish(TimerReading authoritativeReading, bool isVisible)
    {
        ArgumentNullException.ThrowIfNull(authoritativeReading);
        lock (gate) { reading = authoritativeReading; visible = isVisible; publishedAt = time.GetTimestamp(); version++; }
    }

    public void Configure(bool isPresenter, TimerBrowserAppearance appearance)
    {
        appearance.Validate();
        lock (gate) { if (isPresenter) presenter = appearance; else audience = appearance; }
    }

    public TimerBrowserAppearance Appearance(bool isPresenter) { lock (gate) return isPresenter ? presenter : audience; }

    public object Read(bool isPresenter)
    {
        lock (gate)
        {
            var stale = reading is null || time.GetElapsedTime(publishedAt) >= StaleAfter;
            var seconds = reading is null ? 0 : (int)Math.Ceiling(Math.Max(0, reading.Remaining.TotalSeconds));
            var state = reading?.State.ToString() ?? "Unavailable";
            return isPresenter
                ? new PresenterTimerContent(session, version, seconds, state, visible, stale, presenter,
                    reading?.Cue.ToString() ?? "Normal", reading?.FlashDimmed == true)
                : new AudienceTimerContent(session, version, seconds, state, visible && !stale, stale,
                    new(audience.Width, audience.Height, audience.FontSize, audience.Font,
                        audience.Digits, audience.Background, audience.Transparent));
        }
    }
}
