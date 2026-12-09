using System.Collections.Immutable;
using AVSystem.Core.Events;

namespace AVSystem.Infrastructure.Events;

// Pure, deterministic fictional data. No I/O, credentials, package or service dependencies.
public sealed class StaticEventCatalogProvider : IEventCatalogProvider
{
    private ImmutableArray<CatalogEvent> events = CreateEvents();
    public Task<IReadOnlyList<CatalogEvent>> GetEventsAsync(CatalogQuery query, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var term = query.Search.Trim();
        return Task.FromResult<IReadOnlyList<CatalogEvent>>(events.Where(e =>
            (e.Name.Contains(term, StringComparison.OrdinalIgnoreCase) || e.Id.Contains(term, StringComparison.OrdinalIgnoreCase))
            && (string.IsNullOrEmpty(query.Status) || e.Status == query.Status)).ToArray());
    }
    public Task<CatalogEvent?> GetEventAsync(string id, CancellationToken ct = default)
    { ct.ThrowIfCancellationRequested(); return Task.FromResult(events.SingleOrDefault(e => e.Id == id)); }
    public Task<CatalogEvent?> GetDetailsAsync(string id, CancellationToken ct = default) => GetEventAsync(id, ct);
    public Task RefreshAsync(CancellationToken ct = default)
    { ct.ThrowIfCancellationRequested(); events = CreateEvents(); return Task.CompletedTask; }

    private static ImmutableArray<CatalogEvent> CreateEvents() => [
        Build("TEST-EVT-001", "Technite Medical Innovation Summit 2027", new(2027, 3, 15), 3,
            "Cairo, Egypt", ["Main Hall", "Hall B"], ["Dr. Lina Farouk", "Dr. Sami Nader", "Dr. Mira Selim", "Dr. Tarek Bahri"],
            ["Clinical Discovery", "Diagnostics Workshop", "Care Pathways", "Imaging Research", "Future Medicine", "Clinical Roundtable"],
            ["Safer Clinical Decisions", "Portable Diagnostics", "Research at the Bedside", "Accessible Imaging", "Connected Care Plans", "Diagnostic Study Design", "Precision Care Models", "Patient Experience Research", "Future Clinical Tools", "Community Care Networks", "Measuring Care Outcomes", "Clinical Collaboration"], false),
        Build("TEST-EVT-002", "Technite Healthcare Technology Forum 2027", new(2027, 5, 20), 2,
            "Alexandria, Egypt", ["Conference Hall A", "Workshop Hall"], ["Dr. Noor Rami", "Dr. Adam Zaki", "Dr. Dalia Fawzi", "Dr. Basel Hani"],
            ["Digital Care Platforms", "Prototype Workshop", "Health Data Methods", "Discussion without Slides"],
            ["Designing Care Interfaces", "Wearable Research Methods", "Clinical Data Quality", "Device Usability Labs", "Responsible Health Analytics", "Interoperability Studies", "Technology Ethics Dialogue", "Open Discussion on Care Technology"], true)
    ];
    private static CatalogEvent Build(string id, string name, DateOnly start, int duration, string location,
        string[] hallNames, string[] speakerNames, string[] sessionTitles, string[] talkTitles, bool forum)
    {
        var days = Enumerable.Range(1, duration).Select(d => new CatalogDay($"{id}-DAY-{d:00}", d, start.AddDays(d - 1))).ToImmutableArray();
        var halls = hallNames.Select((h, i) => new CatalogHall($"{id}-HALL-{i + 1:00}", h)).ToImmutableArray();
        var speakers = speakerNames.Select((s, i) => new CatalogSpeaker($"{id}-SPK-{i + 1:00}", s)).ToImmutableArray();
        var sessions = sessionTitles.Select((s, i) => new CatalogSession($"{id}-SES-{i + 1:00}", days[i / 2].Id, halls[i % 2].Id, s)).ToImmutableArray();
        var talks = talkTitles.Select((title, i) => {
            var talkId = $"{id}-TALK-{i + 1:00}";
            // Each session has two talks; speaker 1 recurs on successive days.
            var speaker = speakers[i % speakers.Length];
            var presentationCount = forum && i >= 6 ? 0 : forum && i == 0 ? 2 : 1;
            var presentations = Enumerable.Range(1, presentationCount).Select(p => {
                var pid = $"{talkId}-PRES-{p:00}";
                return new CatalogPresentation(pid, p == 1 ? title + " — Research Slides" : title + " — Case Studies",
                    p == 2 ? [] : [new CatalogVersion(pid + "-VER-01", 1), new CatalogVersion(pid + "-VER-02", 2)]);
            }).ToImmutableArray();
            return new CatalogTalk(talkId, sessions[i / 2].Id, speaker.Id, title, new TimeOnly(9 + i / 2 % 2 * 2, i % 2 * 30), 25, presentations);
        }).ToImmutableArray();
        return new(id, name, 2027, start, start.AddDays(duration - 1), "Africa/Cairo", location, "Upcoming", days, halls, sessions, speakers, talks);
    }
}
