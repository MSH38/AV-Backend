using AVSystem.Core.Timers;

namespace AVSystem.Core.Tests;

public sealed class TimerFlashTests
{
    private sealed class Clock : TimeProvider
    {
        public long Milliseconds;
        public override long TimestampFrequency => 1000;
        public override long GetTimestamp() => Milliseconds;
    }
    [Fact] public void Flash_begins_at_exactly_one_minute_and_alternates_without_UI_ticks()
    {
        var c = new Clock(); var t = new PresentationTimer(c);
        t.Configure(TimerSettings.Default with { Duration = TimeSpan.FromSeconds(61) }); t.Start();
        c.Milliseconds = 999; Assert.False(t.Read().ShouldFlash);
        c.Milliseconds = 1000; Assert.True(t.Read().ShouldFlash); Assert.False(t.Read().FlashDimmed);
        c.Milliseconds = 1500; Assert.True(t.Read().FlashDimmed);
        c.Milliseconds = 2000; Assert.False(t.Read().FlashDimmed);
    }
    [Fact] public void Pause_reset_and_expiry_stop_flashing_but_resume_restores_it()
    {
        var c = new Clock(); var t = new PresentationTimer(c);
        t.Configure(TimerSettings.Default with { Duration = TimeSpan.FromSeconds(10) });
        Assert.False(t.Read().ShouldFlash); t.Start(); c.Milliseconds = 500;
        Assert.True(t.Read().FlashDimmed); t.Pause(); Assert.False(t.Read().ShouldFlash);
        t.Resume(); Assert.True(t.Read().ShouldFlash); c.Milliseconds = 11000;
        Assert.Equal(TimerRunState.Expired, t.Read().State); Assert.False(t.Read().FlashDimmed);
        t.Reset(); Assert.False(t.Read().ShouldFlash);
    }
}
