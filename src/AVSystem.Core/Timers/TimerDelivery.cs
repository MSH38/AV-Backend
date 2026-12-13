namespace AVSystem.Core.Timers;

public sealed record TimerDisplayInfo(string Id, string Name, int Left, int Top, int Width, int Height, bool Primary, bool Mirrored,
    Guid LogicalId = default, bool Authorized = false, bool Presenter = true);
public sealed record TimerRoute(Guid LogicalId, string DisplayId, bool Presenter);
public sealed record TimerFrame(string Authority, Guid Session, long Version, string Channel, string Context,
    TimerReading Reading, TimeSpan WarningThreshold, TimeSpan CriticalThreshold, bool Visible, DateTimeOffset SentAtUtc, int Protocol = 1, IReadOnlyList<TimerRoute>? Routes = null);
public sealed record TimerReceiverReport(long Version, bool Accepted, string Result, IReadOnlyList<TimerDisplayInfo> Displays,
    int Renderers, DateTimeOffset ObservedAtUtc, string PresentationStatus = "Unknown: presentation adapter not connected", string ReadinessStatus = "Unknown: readiness not evaluated");
public sealed record TimerProjection(TimerReading Reading, bool Visible, bool Stale, string Context, long Version);

// A visual replica, never a command source. Its elapsed clock cannot start/reset authority.
public sealed class TimerReplica(string channel, string authority, TimeProvider? clock = null)
{
    private readonly TimeProvider time = clock ?? TimeProvider.System;
    private TimerFrame? latest;
    private long received;
    private Guid? session;
    private bool connected;
    public void BeginConnection() { session = null; connected = false; }
    public void Disconnect() => connected = false;
    public bool Apply(TimerFrame frame)
    {
        if (frame.Protocol != 1 || frame.Authority != authority || frame.Channel != channel || frame.Session == Guid.Empty || frame.Version <= 0 || frame.Reading is null
            || frame.Routes is { Count: > 32 } || frame.Routes?.Any(r => r == null || r.LogicalId == Guid.Empty || string.IsNullOrWhiteSpace(r.DisplayId)) == true
            || frame.CriticalThreshold <= TimeSpan.Zero || frame.WarningThreshold < frame.CriticalThreshold || frame.WarningThreshold > TimeSpan.FromHours(24)
            || frame.Reading.Remaining < TimeSpan.Zero || frame.Reading.Remaining > TimeSpan.FromHours(24)
            || frame.Reading.Elapsed < TimeSpan.Zero || frame.Reading.Elapsed > TimeSpan.FromHours(24)
            || !Enum.IsDefined(frame.Reading.State) || !Enum.IsDefined(frame.Reading.Cue)) return false;
        if (session is { } bound && bound != frame.Session) return false;
        if (latest is { } previous && previous.Session == frame.Session && frame.Version <= previous.Version) return false;
        session = frame.Session; latest = frame; received = time.GetTimestamp(); connected = true; return true;
    }
    public TimerProjection? Read()
    {
        if (latest is not { } frame) return null;
        var age = time.GetElapsedTime(received);
        var delta = frame.Reading.State == TimerRunState.Running ? age : TimeSpan.Zero;
        var remaining = frame.Reading.Remaining - delta;
        var elapsed = frame.Reading.Elapsed + (delta > frame.Reading.Remaining ? frame.Reading.Remaining : delta);
        if (remaining < TimeSpan.Zero) remaining = TimeSpan.Zero;
        var cue = remaining <= TimeSpan.Zero ? TimerCue.Expired : remaining <= frame.CriticalThreshold ? TimerCue.Critical : remaining <= frame.WarningThreshold ? TimerCue.Warning : TimerCue.Normal;
        var reading = frame.Reading with { Remaining = remaining, Elapsed = elapsed, Cue = cue };
        if (remaining == TimeSpan.Zero && frame.Reading.State == TimerRunState.Running) reading = reading with { State = TimerRunState.Expired, Cue = TimerCue.Expired };
        return new(reading, frame.Visible, !connected || age > TimeSpan.FromSeconds(3), frame.Context, frame.Version);
    }
}
