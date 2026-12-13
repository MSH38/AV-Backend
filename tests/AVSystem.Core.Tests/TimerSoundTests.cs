using AVSystem.Core.Timers;

namespace AVSystem.Core.Tests;

public sealed class TimerSoundTests
{
    private sealed class Clock : TimeProvider
    {
        public long Seconds;
        public override long TimestampFrequency => 1;
        public override long GetTimestamp() => Seconds;
    }
    private static PresentationTimer Create(Clock clock, TimerSoundMode mode)
    {
        var timer = new PresentationTimer(clock);
        timer.Configure(new(TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(1)) { SoundMode = mode });
        return timer;
    }
    [Fact] public void Silent_never_emits_sound()
    {
        var c = new Clock(); var t = Create(c, TimerSoundMode.Silent); t.Start(); c.Seconds = 5; Assert.Null(t.TakeSoundCue()); c.Seconds = 10; Assert.Null(t.TakeSoundCue());
    }
    [Theory] [InlineData(TimerSoundMode.WarningChime)] [InlineData(TimerSoundMode.WarningAndEndChime)]
    public void Warning_once_at_threshold_not_on_ready_preview_or_pause(TimerSoundMode mode)
    {
        var c = new Clock(); var t = Create(c, mode); t.PreviewCue(TimerCue.Warning); Assert.Null(t.TakeSoundCue());
        t.Start(); c.Seconds = 4; Assert.Null(t.TakeSoundCue()); t.Pause(); c.Seconds = 50; Assert.Null(t.TakeSoundCue());
        t.Resume(); c.Seconds = 51; Assert.Equal(TimerCue.Warning, t.TakeSoundCue()); Assert.Null(t.TakeSoundCue());
        t.Pause(); t.Resume(); Assert.Null(t.TakeSoundCue());
    }
    [Theory] [InlineData(TimerSoundMode.WarningChime, false)] [InlineData(TimerSoundMode.WarningAndEndChime, true)]
    public void End_chime_is_optional_once_even_if_renderer_already_observed_expiry(TimerSoundMode mode, bool end)
    {
        var c = new Clock(); var t = Create(c, mode); t.Start(); c.Seconds = 100; t.Read();
        Assert.Equal(end ? TimerCue.Expired : (TimerCue?)null, t.TakeSoundCue()); Assert.Null(t.TakeSoundCue());
    }
    [Fact] public void Reset_rearms_sound_and_context_reset_does_not_sound()
    {
        var c = new Clock(); var t = Create(c, TimerSoundMode.WarningAndEndChime); t.Start(); c.Seconds = 5; Assert.Equal(TimerCue.Warning, t.TakeSoundCue());
        t.Reset(); Assert.Null(t.TakeSoundCue()); t.Start(); c.Seconds = 10; Assert.Equal(TimerCue.Warning, t.TakeSoundCue());
    }
}
