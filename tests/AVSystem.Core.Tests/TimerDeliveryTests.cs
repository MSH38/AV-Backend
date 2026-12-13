using AVSystem.Core.Timers;
namespace AVSystem.Core.Tests;

public sealed class TimerDeliveryTests
{
    private sealed class Clock : TimeProvider { public long Seconds; public override long TimestampFrequency => 1; public override long GetTimestamp() => Seconds; }
    private static TimerFrame Frame(long version = 1, Guid? session = null) => new("authority", session ?? Guid.NewGuid(), version, "event/hall", "talk", new(TimerRunState.Running, TimeSpan.FromSeconds(10), TimeSpan.Zero, TimerCue.Normal), TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(2), true, DateTimeOffset.UtcNow);
    [Fact] public void Replica_estimates_locally_but_does_not_become_authority_when_disconnected()
    {
        var clock = new Clock(); var receiver = new TimerReplica("event/hall", "authority", clock);
        Assert.True(receiver.Apply(Frame())); clock.Seconds = 6; receiver.Disconnect();
        var state = receiver.Read()!; Assert.True(state.Stale); Assert.Equal(4, state.Reading.Remaining.TotalSeconds); Assert.Equal(TimerCue.Warning, state.Reading.Cue);
        clock.Seconds = 100; Assert.Equal(TimeSpan.Zero, receiver.Read()!.Reading.Remaining);
    }
    [Fact] public void Wrong_identity_scope_protocol_and_old_or_duplicate_versions_are_rejected()
    {
        var receiver = new TimerReplica("event/hall", "authority"); var frame = Frame(4);
        Assert.False(receiver.Apply(frame with { Authority = "attacker" })); Assert.False(receiver.Apply(frame with { Channel = "other" })); Assert.False(receiver.Apply(frame with { Protocol = 99 }));
        Assert.True(receiver.Apply(frame)); Assert.False(receiver.Apply(frame)); Assert.False(receiver.Apply(frame with { Version = 3 }));
        Assert.Equal(4, receiver.Read()!.Version);
    }
    [Fact] public void Reconnection_reconciles_remaining_time_without_restarting_timer()
    {
        var clock = new Clock(); var receiver = new TimerReplica("event/hall", "authority", clock); var frame = Frame();
        Assert.True(receiver.Apply(frame)); clock.Seconds = 4; receiver.Disconnect(); receiver.BeginConnection();
        Assert.True(receiver.Apply(frame with { Version = 2, Reading = frame.Reading with { Remaining = TimeSpan.FromSeconds(3), Elapsed = TimeSpan.FromSeconds(7) } }));
        Assert.Equal(3, receiver.Read()!.Reading.Remaining.TotalSeconds); Assert.False(receiver.Read()!.Stale);
        Assert.False(receiver.Apply(frame));
    }
    [Fact] public void Session_cannot_change_inside_connection_but_can_change_after_authenticated_reconnect()
    {
        var receiver = new TimerReplica("event/hall", "authority"); var frame = Frame(); Assert.True(receiver.Apply(frame));
        Assert.False(receiver.Apply(Frame(2))); receiver.Disconnect(); receiver.BeginConnection(); Assert.True(receiver.Apply(Frame()));
    }
    [Fact] public void Paused_projection_does_not_advance_and_visibility_is_authoritative()
    {
        var clock = new Clock(); var receiver = new TimerReplica("event/hall", "authority", clock);
        var frame = Frame(); Assert.True(receiver.Apply(frame with { Reading = frame.Reading with { State = TimerRunState.Paused }, Visible = false }));
        clock.Seconds = 40; Assert.Equal(10, receiver.Read()!.Reading.Remaining.TotalSeconds); Assert.False(receiver.Read()!.Visible); Assert.True(receiver.Read()!.Stale);
    }
    [Fact] public void Negative_time_and_invalid_thresholds_are_rejected()
    {
        var receiver = new TimerReplica("event/hall", "authority"); var frame = Frame();
        Assert.False(receiver.Apply(frame with { Reading = frame.Reading with { Remaining = TimeSpan.FromSeconds(-1) } }));
        Assert.False(receiver.Apply(frame with { CriticalThreshold = TimeSpan.FromHours(1) })); Assert.Null(receiver.Read());
    }
}
