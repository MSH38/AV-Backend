using System.Text.Json;

namespace AVSystem.Core.Events;

public sealed record DemoTalkState(string TalkId, string? PresentationId, string Status, string FileName, string Version, string TargetDevice, DateTimeOffset UpdatedAt);
public sealed record DemoActivity(string Id, string Message, DateTimeOffset At, string? ActorId = null, string? ActorName = null);
public sealed record DemoStatistics(int Events, int Days, int Halls, int Sessions, int Lectures, int Speakers, int Presentations, int Ready, int Attention);

// Demo-only state layered over the gated static catalog. It is not an API, cloud sync, or transfer journal.
public sealed class DemoConferenceWorkspace
{
    private sealed record Persisted(Dictionary<string, DemoTalkState> States, List<DemoActivity> Activity);
    private readonly IEventCatalogProvider provider;
    private readonly string statePath;
    private readonly Func<AVSystem.Core.Demo.DemoUser>? currentOperator;
    private readonly object gate = new();
    private Dictionary<string, DemoTalkState> states = new(StringComparer.Ordinal);
    private List<DemoActivity> activity = [];
    public CatalogEvent Catalog { get; private set; } = null!;
    public IReadOnlyList<CatalogEvent> AvailableEvents { get; private set; } = [];
    public IReadOnlyDictionary<string, DemoTalkState> States { get { lock (gate) return new Dictionary<string, DemoTalkState>(states); } }
    public IReadOnlyList<DemoActivity> Activity { get { lock (gate) return activity.ToArray(); } }
    public DemoStatistics Statistics => new(1, Catalog.Days.Length, Catalog.Halls.Length, Catalog.Sessions.Length, Catalog.Talks.Length, Catalog.Speakers.Length,
        Catalog.Talks.Sum(t => t.Presentations.Length), States.Values.Count(s => s.Status is "Ready" or "Verified"), States.Values.Count(s => s.Status is "Needs attention" or "Missing"));
    public IEnumerable<CatalogTalk> CurrentLectures => Catalog.Talks.Take(2);
    public IEnumerable<CatalogTalk> UpcomingLectures => Catalog.Talks.Skip(2).Take(4);
    public DemoConferenceWorkspace(IEventCatalogProvider provider, string statePath, Func<AVSystem.Core.Demo.DemoUser>? currentOperator = null) { this.provider = provider; this.statePath = statePath; this.currentOperator = currentOperator; }
    private DemoActivity NewActivity(string id, string message)
    {
        var actor = currentOperator?.Invoke();
        return new(id, message, DateTimeOffset.UtcNow, actor?.Id, actor?.Name);
    }
    public async Task LoadAsync(CancellationToken ct = default)
    {
        AvailableEvents = await provider.GetEventsAsync(new CatalogQuery(), ct);
        Catalog = await provider.GetDetailsAsync("TEST-EVT-001", ct) ?? AvailableEvents.FirstOrDefault() ?? throw new InvalidOperationException("Demo catalog is unavailable.");
        EnsureSampleFiles(Catalog);
        lock (gate) { states = Defaults(Catalog); activity = [new("demo-loaded", $"Demo workspace loaded: {Catalog.Name}", DateTimeOffset.UtcNow), new("demo-audit", "Demo catalog, halls and conference relationships verified locally", DateTimeOffset.UtcNow.AddMinutes(-4)), new("demo-readiness", "Readiness preview calculated from fictional presentation records", DateTimeOffset.UtcNow.AddMinutes(-8))]; }
        try
        {
            if (File.Exists(statePath))
            {
                var saved = JsonSerializer.Deserialize<Persisted>(await File.ReadAllTextAsync(statePath, ct));
                if (saved is not null) { lock (gate) { foreach (var state in saved.States.Where(x => Catalog.Talks.Any(t => t.Id == x.Key))) states[state.Key] = state.Value; activity = saved.Activity.Take(20).ToList(); } }
            }
        }
        catch (IOException) { }
        catch (JsonException) { }
    }
    public async Task SelectEventAsync(string eventId, CancellationToken ct = default)
    {
        var selected = await provider.GetDetailsAsync(eventId, ct) ?? throw new InvalidOperationException("The selected demo event is unavailable.");
        Catalog = selected;
        lock (gate) { states = Defaults(selected); activity.Insert(0, NewActivity("event-" + Guid.NewGuid().ToString("N"), $"Demo event selected: {selected.Name}")); }
        await SaveAsync();
    }
    public async Task SetStatusAsync(string talkId, string status)
    {
        lock (gate) { if (!states.TryGetValue(talkId, out var state)) return; states[talkId] = state with { Status = status, UpdatedAt = DateTimeOffset.UtcNow }; activity.Insert(0, NewActivity("status-" + Guid.NewGuid().ToString("N"), $"Demo status changed: {Talk(talkId).Title} → {status}")); }
        await SaveAsync();
    }
    public async Task AssignAsync(string talkId, string presentationId, string fileName)
    {
        lock (gate) { if (!states.TryGetValue(talkId, out var state)) return; states[talkId] = state with { PresentationId = presentationId, FileName = fileName, Status = "Prepared", Version = "v2", UpdatedAt = DateTimeOffset.UtcNow }; activity.Insert(0, NewActivity("assign-" + Guid.NewGuid().ToString("N"), $"Demo presentation assigned: {Talk(talkId).Title}")); }
        await SaveAsync();
    }
    public async Task ResetAsync() { lock (gate) { states = Defaults(Catalog); activity = [new("demo-reset", "Demo data reset locally", DateTimeOffset.UtcNow)]; } await SaveAsync(); }
    private CatalogTalk Talk(string id) => Catalog.Talks.Single(t => t.Id == id);
    private static Dictionary<string, DemoTalkState> Defaults(CatalogEvent catalog) => catalog.Talks.ToDictionary(t => t.Id, t => {
        var presentation = t.Presentations.FirstOrDefault(); var index = catalog.Talks.IndexOf(t); var status = presentation is null ? "Missing" : index % 4 == 0 ? "Ready" : index % 4 == 1 ? "Verified" : index % 4 == 2 ? "Prepared" : "Needs attention";
        return new DemoTalkState(t.Id, presentation?.Id, status, presentation is null ? "No local file" : $"Samples\\{t.Id}.pptx", presentation?.Versions.LastOrDefault()?.Id ?? "No version", index % 3 == 0 ? "Podium A (simulated)" : "Podium B (simulated)", DateTimeOffset.UtcNow);
    }, StringComparer.Ordinal);
    private void EnsureSampleFiles(CatalogEvent catalog)
    {
        var root = Path.Combine(Path.GetDirectoryName(statePath)!, "Samples");
        try
        {
            Directory.CreateDirectory(root);
            foreach (var talk in catalog.Talks.Where(t => t.Presentations.Length > 0))
            {
                var file = Path.Combine(root, $"{talk.Id}.pptx");
                if (!File.Exists(file)) File.WriteAllText(file, $"Demo placeholder for {talk.Title}");
            }
        }
        catch (IOException) { }
    }
    private async Task SaveAsync()
    {
        Persisted snapshot; lock (gate) snapshot = new(new(states), activity.Take(20).ToList());
        try { Directory.CreateDirectory(Path.GetDirectoryName(statePath)!); await File.WriteAllTextAsync(statePath, JsonSerializer.Serialize(snapshot, new JsonSerializerOptions { WriteIndented = true })); } catch (IOException) { }
    }
}
