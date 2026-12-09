using System.ComponentModel;

namespace AVSystem.Core.Events;

public sealed class EventCatalogWorkspace(IEventCatalogProvider provider) : INotifyPropertyChanged
{
    public const string SafetyNotice = "TEST DATA — STATIC API. Fictional events only. No Laravel API or official Technite data. No cloud synchronization. Podium readiness and transfers unavailable.";
    public event PropertyChangedEventHandler? PropertyChanged;
    public IReadOnlyList<CatalogEvent> Events { get; private set; } = [];
    public CatalogEvent? ActiveEvent { get; private set; }
    public string Search { get; set; } = "";
    public string? Status { get; set; }
    public string? DayId { get; private set; }
    public string? HallId { get; private set; }
    public string? SessionId { get; private set; }
    public CatalogTalk? SelectedTalk { get; private set; }
    public string Message { get; private set; } = "Refresh to load fictional events.";
    public bool IsLoading { get; private set; }
    public bool HasLoaded { get; private set; }
    public int RefreshCount { get; private set; }
    public DateTimeOffset? LastRefreshedAtUtc { get; private set; }
    public IEnumerable<CatalogSession> VisibleSessions => ActiveEvent?.Sessions.Where(s =>
        (DayId is null || s.DayId == DayId) && (HallId is null || s.HallId == HallId)) ?? [];
    public IEnumerable<CatalogTalk> VisibleTalks => ActiveEvent?.Talks.Where(t =>
        VisibleSessions.Any(s => s.Id == t.SessionId) && (SessionId is null || t.SessionId == SessionId)) ?? [];

    public async Task LoadAsync(bool refresh = false)
    {
        if (IsLoading) return;
        IsLoading = true; Changed();
        try
        {
            if (refresh) { await provider.RefreshAsync(); RefreshCount++; }
            Events = await provider.GetEventsAsync(new(Search, Status));
            if (refresh || !HasLoaded) LastRefreshedAtUtc = DateTimeOffset.UtcNow;
            HasLoaded = true;
            Message = Events.Count == 0 ? "No test events match your search and status filter." : $"{Events.Count} fictional events. Static provider refreshes: {RefreshCount}.";
        }
        catch { Events = []; Message = "Test catalog unavailable. No operational data loaded."; }
        finally { IsLoading = false; Changed(); }
    }
    public async Task OpenAsync(string id)
    {
        if (IsLoading) return;
        IsLoading = true; Changed();
        try
        {
            var next = await provider.GetDetailsAsync(id);
            ActiveEvent = next;
            DayId = HallId = SessionId = null; SelectedTalk = null;
            Message = next is null ? "Test event not found." : "Opened fictional event. No event package created.";
        }
        catch { ActiveEvent = null; DayId = HallId = SessionId = null; SelectedTalk = null; Message = "Test event unavailable."; }
        finally { IsLoading = false; PropertyChanged?.Invoke(this, new(nameof(ActiveEvent))); Changed(); }
    }
    public void Filter(string? day, string? hall)
    {
        DayId = ActiveEvent?.Days.Any(d => d.Id == day) == true ? day : null;
        HallId = ActiveEvent?.Halls.Any(h => h.Id == hall) == true ? hall : null;
        SessionId = null; SelectedTalk = null; Changed();
    }
    public void SelectSession(string? id) { SessionId = VisibleSessions.Any(s => s.Id == id) ? id : null; SelectedTalk = null; Changed(); }
    public void SelectTalk(string? id) { SelectedTalk = VisibleTalks.SingleOrDefault(t => t.Id == id); Changed(); }
    private void Changed() => PropertyChanged?.Invoke(this, new(""));
}
