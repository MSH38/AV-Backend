namespace AVSystem.Core.Timers;

public enum TimerRunState { Ready, Running, Paused, Expired }
public enum TimerCue { Normal, Warning, Critical, Expired }
public enum TimerSoundMode { Silent, WarningChime, WarningAndEndChime }
public sealed record TimerSettings(TimeSpan Duration, TimeSpan Warning, TimeSpan Critical)
{
    public TimerSoundMode SoundMode { get; init; } = TimerSoundMode.Silent;
    public static TimerSettings Default => new(TimeSpan.FromMinutes(10), TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(1));
    public void Validate()
    {
        if (Duration <= TimeSpan.Zero || Duration > TimeSpan.FromHours(24)
            || Critical <= TimeSpan.Zero || Warning < Critical || Warning > TimeSpan.FromHours(24) || !Enum.IsDefined(SoundMode))
            throw new ArgumentException("Duration must be between 0 and 24 hours; thresholds must satisfy 0 < critical <= warning <= 24 hours.");
    }
}
public sealed record TimerReading(TimerRunState State, TimeSpan Remaining, TimeSpan Elapsed, TimerCue Cue)
{
    public bool ShouldFlash => State == TimerRunState.Running && Remaining > TimeSpan.Zero && Remaining <= TimeSpan.FromMinutes(1);
    public bool FlashDimmed => ShouldFlash && (long)(Elapsed.TotalMilliseconds / 500) % 2 != 0;
}

// One instance owned by the desktop workspace; independent of UI rendering and wall time.
// No output, network, playback or persistence dependencies.
public sealed class PresentationTimer(TimeProvider? clock = null)
{
    private readonly TimeProvider time = clock ?? TimeProvider.System;
    private TimeSpan elapsed;
    private long started;
    private TimerRunState state = TimerRunState.Ready;
    private bool warningSoundIssued, endSoundIssued;
    public TimerSettings Settings { get; private set; } = TimerSettings.Default;
    public TimerCue? ManualCue { get; private set; }
    public long ResetVersion { get; private set; }
    public const string DeliveryStatus = "Presenter Cue Delivery — Unavailable";
    public bool PresenterCueDelivered => false;

    public TimerReading Read()
    {
        var used = elapsed + (state == TimerRunState.Running ? time.GetElapsedTime(started) : TimeSpan.Zero);
        if (used >= Settings.Duration)
        {
            used = Settings.Duration;
            elapsed = used;
            state = TimerRunState.Expired;
        }
        var remaining = Settings.Duration - used;
        var cue = remaining <= TimeSpan.Zero ? TimerCue.Expired : remaining <= Settings.Critical
            ? TimerCue.Critical : remaining <= Settings.Warning ? TimerCue.Warning : TimerCue.Normal;
        return new(state, remaining, used, cue);
    }
    public void Configure(TimerSettings settings)
    {
        settings.Validate();
        if (Read().State is TimerRunState.Running or TimerRunState.Paused)
            throw new InvalidOperationException("Reset the timer before changing its settings.");
        Settings = settings;
        Reset();
    }
    public void Start()
    {
        if (Read().State != TimerRunState.Ready) return;
        started = time.GetTimestamp(); state = TimerRunState.Running; ManualCue = null;
    }
    public void Pause()
    {
        var reading = Read();
        if (reading.State != TimerRunState.Running) return;
        elapsed = reading.Elapsed; state = TimerRunState.Paused;
    }
    public void Resume()
    {
        if (Read().State != TimerRunState.Paused) return;
        started = time.GetTimestamp(); state = TimerRunState.Running;
    }
    public void Reset() { elapsed = TimeSpan.Zero; state = TimerRunState.Ready; ManualCue = null; warningSoundIssued = endSoundIssued = false; ResetVersion++; }
    // Called by one application-owned audio adapter, not by page rendering.
    public TimerCue? TakeSoundCue()
    {
        var reading = Read();
        if (Settings.SoundMode == TimerSoundMode.Silent || reading.State is TimerRunState.Ready or TimerRunState.Paused) return null;
        if (reading.State == TimerRunState.Expired)
        {
            if (endSoundIssued) return null;
            endSoundIssued = true; warningSoundIssued = true;
            return Settings.SoundMode == TimerSoundMode.WarningAndEndChime ? TimerCue.Expired : null;
        }
        if (!warningSoundIssued && reading.Remaining <= Settings.Warning)
        { warningSoundIssued = true; return TimerCue.Warning; }
        return null;
    }
    public void PreviewCue(TimerCue? cue) => ManualCue = cue;
}
