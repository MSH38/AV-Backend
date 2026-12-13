using AVSystem.Core.Events;

namespace AVSystem.Core.Timers;

// Session-only context coordinator. Catalog selection is not a playback command.
public sealed class TimerWorkspace
{
    private readonly EventCatalogWorkspace? catalog;
    private readonly Dictionary<(string Event, string Talk), TimerSettings> settings = [];
    private (string Event, string Talk)? identity;
    public PresentationTimer Timer { get; }
    public TimerTimeUnit DisplayUnit { get; set; } = TimerTimeUnit.Seconds;
    public string ContextLabel { get; private set; } = "Local operator timer — no event or talk selected";
    public string ContextNotice { get; private set; } = "Selecting a talk never starts the timer.";
    public TimerWorkspace(EventCatalogWorkspace? catalog = null, TimeProvider? clock = null)
    {
        this.catalog = catalog;
        Timer = new(clock);
        if (catalog != null) catalog.PropertyChanged += (_, _) => SynchronizeContext();
        SynchronizeContext();
    }
    private void SynchronizeContext()
    {
        var next = (catalog?.ActiveEvent?.Id ?? "local", catalog?.SelectedTalk?.Id ?? "manual");
        if (identity == next) return;
        if (identity is { } previous) settings[previous] = Timer.Settings;
        var changed = identity != null;
        identity = next;
        ContextLabel = catalog?.ActiveEvent is { } ev
            ? $"TEST DATA — {ev.Name} / {catalog.SelectedTalk?.Title ?? "Manual event timer (no talk selected)"}"
            : "Local operator timer — no event or talk selected";
        Timer.Reset();
        var initial = catalog?.SelectedTalk is { DurationMinutes: > 0 and <= 1440 } talk
            ? TimerSettings.Default with { Duration = TimeSpan.FromMinutes(talk.DurationMinutes) } : TimerSettings.Default;
        Timer.Configure(settings.GetValueOrDefault(next, initial));
        if (changed) ContextNotice = "Context changed: local timer stopped and reset. Press Start explicitly. Playback was not changed.";
    }
}
