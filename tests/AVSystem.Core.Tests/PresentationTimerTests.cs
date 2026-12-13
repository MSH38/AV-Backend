using AVSystem.Core.Timers;
using AVSystem.Core.Events;
using AVSystem.Infrastructure.Events;

namespace AVSystem.Core.Tests;

public sealed class PresentationTimerTests
{
    private sealed class Clock : TimeProvider
    {
        private long ticks;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => ticks;
        public void Advance(double seconds) => ticks += TimeSpan.FromSeconds(seconds).Ticks;
        public override DateTimeOffset GetUtcNow() => DateTimeOffset.MinValue; // Never consulted by countdown.
    }
    [Fact] public void Start_uses_configured_duration_and_does_not_restart_running_timer()
    {
        var c = new Clock(); var t = new PresentationTimer(c);
        t.Configure(TimerSettings.Default with { Duration = TimeSpan.FromSeconds(650) });
        t.Start(); Assert.Equal(650, t.Read().Remaining.TotalSeconds);
        c.Advance(4); t.Start(); Assert.Equal(646, t.Read().Remaining.TotalSeconds);
    }
    [Fact] public void Pause_freezes_at_fractional_elapsed_time()
    {
        var c = new Clock(); var t = new PresentationTimer(c); t.Start(); c.Advance(1.25); t.Pause(); c.Advance(90);
        Assert.Equal(1.25, t.Read().Elapsed.TotalSeconds); Assert.Equal(TimerRunState.Paused, t.Read().State);
    }
    [Fact] public void Resume_excludes_paused_time()
    {
        var c = new Clock(); var t = new PresentationTimer(c); t.Start(); c.Advance(2); t.Pause(); c.Advance(90); t.Resume(); c.Advance(3);
        Assert.Equal(595, t.Read().Remaining.TotalSeconds);
    }
    [Fact] public void Reset_stops_and_clears_manual_cue()
    {
        var c = new Clock(); var t = new PresentationTimer(c); t.Start(); c.Advance(99); t.PreviewCue(TimerCue.Expired); t.Reset(); c.Advance(99);
        Assert.Equal(TimerRunState.Ready, t.Read().State); Assert.Equal(600, t.Read().Remaining.TotalSeconds); Assert.Null(t.ManualCue);
    }
    [Theory]
    [InlineData(0, TimerCue.Normal)] [InlineData(299, TimerCue.Normal)]
    [InlineData(300, TimerCue.Warning)] [InlineData(539, TimerCue.Warning)]
    [InlineData(540, TimerCue.Critical)] [InlineData(599, TimerCue.Critical)] [InlineData(600, TimerCue.Expired)]
    public void Exact_default_cue_boundaries(double seconds, TimerCue expected)
    {
        var c = new Clock(); var t = new PresentationTimer(c); t.Start(); c.Advance(seconds); Assert.Equal(expected, t.Read().Cue);
    }
    [Fact] public void Custom_thresholds_are_applied()
    {
        var c = new Clock(); var t = new PresentationTimer(c); t.Configure(new(TimeSpan.FromSeconds(20), TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(3)));
        t.Start(); c.Advance(10); Assert.Equal(TimerCue.Warning, t.Read().Cue); c.Advance(7); Assert.Equal(TimerCue.Critical, t.Read().Cue);
    }
    [Fact] public void No_render_ticks_required_while_minimized_or_navigation_away()
    {
        var c = new Clock(); var t = new PresentationTimer(c); t.Start(); c.Advance(123.5);
        Assert.Equal(476.5, t.Read().Remaining.TotalSeconds);
    }
    [Fact] public void Expiry_is_terminal_and_never_negative()
    {
        var c = new Clock(); var t = new PresentationTimer(c); t.Start(); c.Advance(99999);
        Assert.Equal(TimeSpan.Zero, t.Read().Remaining); Assert.Equal(TimerRunState.Expired, t.Read().State);
        t.Start(); t.Resume(); c.Advance(50); Assert.Equal(TimeSpan.Zero, t.Read().Remaining);
    }
    [Fact] public void Repeated_commands_are_safe()
    {
        var c = new Clock(); var t = new PresentationTimer(c);
        for (var i = 0; i < 20; i++) { t.Start(); t.Start(); c.Advance(1); t.Pause(); t.Pause(); t.Resume(); t.Resume(); c.Advance(1); t.Reset(); t.Reset(); }
        Assert.Equal(600, t.Read().Remaining.TotalSeconds); Assert.Equal(TimerRunState.Ready, t.Read().State);
    }
    [Fact] public void Invalid_settings_leave_original_state_untouched()
    {
        var t = new PresentationTimer();
        Assert.Throws<ArgumentException>(() => t.Configure(new(TimeSpan.Zero, TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(1))));
        Assert.Throws<ArgumentException>(() => t.Configure(new(TimeSpan.FromMinutes(10), TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(2))));
        Assert.Equal(TimerSettings.Default, t.Settings);
        t.Start(); Assert.Throws<InvalidOperationException>(() => t.Configure(TimerSettings.Default));
    }
    [Fact] public void Manual_preview_never_claims_delivery_or_changes_timer()
    {
        var t = new PresentationTimer(); t.PreviewCue(TimerCue.Expired);
        Assert.Equal(TimerRunState.Ready, t.Read().State); Assert.Equal(TimerCue.Normal, t.Read().Cue);
        Assert.False(t.PresenterCueDelivered); Assert.Contains("Unavailable", PresentationTimer.DeliveryStatus);
        t.PreviewCue(null); Assert.Null(t.ManualCue);
    }
    [Fact] public async Task Selection_never_starts_and_expiry_never_switches_talk()
    {
        var c = new Clock(); var catalog = new EventCatalogWorkspace(new StaticEventCatalogProvider()); var w = new TimerWorkspace(catalog, c);
        await catalog.OpenAsync("TEST-EVT-001"); var talk = catalog.ActiveEvent!.Talks[0]; catalog.SelectTalk(talk.Id);
        Assert.Equal(TimerRunState.Ready, w.Timer.Read().State); Assert.Equal(talk.DurationMinutes * 60, w.Timer.Read().Remaining.TotalSeconds);
        w.Timer.Start(); c.Advance(10000); Assert.Equal(TimerCue.Expired, w.Timer.Read().Cue);
        Assert.Same(talk, catalog.SelectedTalk);
    }
    [Fact] public async Task Event_talk_and_cleared_context_reset_single_authority_and_retain_settings()
    {
        var catalog = new EventCatalogWorkspace(new StaticEventCatalogProvider()); var w = new TimerWorkspace(catalog); var timer = w.Timer;
        await catalog.OpenAsync("TEST-EVT-001"); var id = catalog.ActiveEvent!.Talks[0].Id; catalog.SelectTalk(id);
        timer.Configure(TimerSettings.Default with { Duration = TimeSpan.FromMinutes(12) }); timer.Start();
        catalog.SelectTalk(catalog.ActiveEvent.Talks[1].Id);
        Assert.Same(timer, w.Timer); Assert.Equal(TimerRunState.Ready, timer.Read().State);
        catalog.SelectTalk(id); Assert.Equal(720, timer.Read().Remaining.TotalSeconds);
        timer.Start(); await catalog.OpenAsync("TEST-EVT-002"); Assert.Equal(TimerRunState.Ready, timer.Read().State);
        await catalog.OpenAsync("missing"); Assert.Equal(TimerRunState.Ready, timer.Read().State); Assert.Contains("no event", w.ContextLabel);
    }
    [Fact] public async Task Unrelated_catalog_refresh_does_not_reset_running_timer()
    {
        var c = new Clock(); var catalog = new EventCatalogWorkspace(new StaticEventCatalogProvider()); var w = new TimerWorkspace(catalog, c);
        await catalog.OpenAsync("TEST-EVT-001"); w.Timer.Start(); c.Advance(2); await catalog.LoadAsync(true);
        Assert.Equal(TimerRunState.Running, w.Timer.Read().State); Assert.Equal(598, w.Timer.Read().Remaining.TotalSeconds);
    }
}
