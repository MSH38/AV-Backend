using System.Collections.Immutable;
using AVSystem.Core.Events;

namespace AVSystem.Infrastructure.Events;

// Pure, deterministic fictional data. No I/O, credentials, package or service dependencies.
public sealed class StaticEventCatalogProvider : IEventCatalogProvider
{
    private ImmutableArray<CatalogEvent> events;
    public StaticEventCatalogProvider() => events = CreateEvents();
    private StaticEventCatalogProvider(ImmutableArray<CatalogEvent> events) => this.events = events;
    public static StaticEventCatalogProvider ForLovableReference() => new(CreateLovableReferenceEvents());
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

    private static ImmutableArray<CatalogEvent> CreateLovableReferenceEvents() => [
        Build("EVT-2026-042", "Egypt Innovation Summit 2026", new(2026, 11, 26), 1,
            "The Nile Ritz-Carlton, Cairo", ["Grand Ballroom", "Hall B", "Hall C"],
            ["Dr. Ahmed Hassan", "Sarah Mitchell", "Omar El-Sayed", "Dr. Layla Mahmoud", "James Wilson"],
            ["Session 01 · Opening keynotes"],
            ["The Future of Digital Transformation in Egypt", "Building Resilient, Future-Ready Organizations", "AI in Action: From Strategy to Impact", "The Human Side of Innovation", "Connecting Ideas, Creating Opportunity"], false) with { Status = "Live" },
        Build("EVT-2026-043", "Healthcare Leaders Forum", new(2026, 11, 27), 1, "Cairo International Convention Centre", ["Hall B"],
            ["Dr. Ahmed Hassan", "Sarah Mitchell", "Omar El-Sayed", "Dr. Layla Mahmoud", "James Wilson"], ["Healthcare leadership"], ["Connected care leadership"], false) with { Status = "Preparing" },
        Build("EVT-2026-044", "MENA Technology Roundtable", new(2026, 11, 30), 1, "Four Seasons, Nile Plaza", ["Unassigned"],
            ["Dr. Ahmed Hassan", "Sarah Mitchell", "Omar El-Sayed", "Dr. Layla Mahmoud", "James Wilson"], ["Technology roundtable"], ["MENA technology outlook"], false) with { Status = "Draft" },
        Build("EVT-2026-039", "Sustainable Cities Conference", new(2026, 11, 22), 1, "New Administrative Capital", ["Hall C"],
            ["Dr. Ahmed Hassan", "Sarah Mitchell", "Omar El-Sayed", "Dr. Layla Mahmoud", "James Wilson"], ["Sustainable cities"], ["Building sustainable cities"], false) with { Status = "Completed" }
    ];

    private static ImmutableArray<CatalogEvent> CreateEvents() => [
        Build("TEST-EVT-001", "Technite Medical Innovation Summit 2027", new(2027, 3, 15), 3,
            "Cairo, Egypt", ["Main Hall", "Hall B"], ["Dr. Lina Farouk", "د. سامي نادر", "Dr. Mira Selim", "د. طارق البحيري", "Professor Alexandra Noor El-Masry Henderson", "د. مريم عبد الرحمن الشافعي", "Dr. Karim Waleed", "د. سلمى ربيع"],
            ["Clinical Discovery", "Diagnostics Workshop", "مسارات الرعاية المبنية على الدليل", "Imaging Research", "Future Medicine", "Clinical Roundtable"],
            ["Safer Clinical Decisions", "Portable Diagnostics", "البحث العلمي عند سرير المريض", "Accessible Imaging", "Connected Care Plans", "Diagnostic Study Design", "Precision Care Models", "Patient Experience Research: Designing Multilingual, Accessible, Patient-Centred Pathways Across Community and Specialist Services", "الأدوات السريرية المستقبلية: تقييم التقنيات الحديثة وتطبيق نتائج البحث العلمي في المستشفيات والمراكز الصحية متعددة التخصصات", "Community Care Networks", "Measuring Care Outcomes", "Clinical Collaboration"], false),
        Build("TEST-EVT-002", "Technite Healthcare Technology Forum 2027", new(2027, 5, 20), 2,
            "Alexandria, Egypt", ["Conference Hall A", "Workshop Hall"], ["د. نور رامي", "Dr. Adam Zaki", "د. داليا فوزي", "Dr. Basel Hani", "Professor Jonathan Elias Montgomery Ashford", "د. ياسمين مصطفى عبد اللطيف", "Dr. Omar Safwan", "د. هناء عادل"],
            ["Digital Care Platforms", "Prototype Workshop", "منهجيات البيانات الصحية", "Discussion without Slides"],
            ["Designing Care Interfaces", "Wearable Research Methods", "Clinical Data Quality", "مختبرات سهولة استخدام الأجهزة الطبية", "Responsible Health Analytics", "Interoperability Studies", "Technology Ethics Dialogue", "Open Discussion on Care Technology"], true)
    ];
    private static CatalogEvent Build(string id, string name, DateOnly start, int duration, string location,
        string[] hallNames, string[] speakerNames, string[] sessionTitles, string[] talkTitles, bool forum)
    {
        var days = Enumerable.Range(1, duration).Select(d => new CatalogDay($"{id}-DAY-{d:00}", d, start.AddDays(d - 1))).ToImmutableArray();
        var halls = hallNames.Select((h, i) => new CatalogHall($"{id}-HALL-{i + 1:00}", h)).ToImmutableArray();
        var speakers = speakerNames.Select((s, i) => new CatalogSpeaker($"{id}-SPK-{i + 1:00}", s,
            i == 7 ? null : new[] { "Consultant", "أستاذ مساعد", "Senior Research Fellow", "استشاري", "Professor", "مدرس", "Clinical Lecturer" }[i % 7],
            i is 6 or 7 ? null : new[] { "Fictional Nile Horizon Research Institute", "معهد آفاق الطب الافتراضي", "Fictional Eastshore University", "مركز الابتكار الصحي الافتراضي" }[i % 4],
            i == 7 ? null : new[] { "Clinical Medicine", "طب القلب", "Diagnostic Imaging", "الصحة الرقمية", "Translational Research", "المعلوماتية الصحية", "Medical Education" }[i % 7])).ToImmutableArray();
        var sessions = sessionTitles.Select((s, i) => new CatalogSession($"{id}-SES-{i + 1:00}", days[i / 2].Id, halls[i % 2].Id, s,
            [speakers[(i + 4) % speakers.Length].Id], [speakers[(i + 5) % speakers.Length].Id])).ToImmutableArray();
        // Explicit fictional window for the Lovable keynote fixture. Never infer
        // official session boundaries from the first or last scheduled talk.
        if (id == "EVT-2026-042")
            sessions = sessions.SetItem(0, sessions[0] with { Start = new(9, 45), End = new(15, 0) });
        var talks = talkTitles.Select((title, i) => {
            var talkId = $"{id}-TALK-{i + 1:00}";
            // Each session has two talks; speaker 1 recurs on successive days.
            var speaker = speakers[i % speakers.Length];
            // Primary speaker IDs are preserved; invited co-speakers include a recurring speaker across days.
            ImmutableArray<string> coSpeakers = i % 3 == 1
                ? [speakers[(i + 3) % speakers.Length].Id, speakers[0].Id]
                : [];
            coSpeakers = coSpeakers.Where(x => x != speaker.Id).Distinct().ToImmutableArray();
            var presentationCount = forum && i >= 6 ? 0 : forum && i == 0 ? 2 : 1;
            var presentations = Enumerable.Range(1, presentationCount).Select(p => {
                var pid = $"{talkId}-PRES-{p:00}";
                ImmutableArray<CatalogVersion> versions = p == 2 ? [] : [new CatalogVersion(pid + "-VER-01", 1), new CatalogVersion(pid + "-VER-02", 2)];
                return new CatalogPresentation(pid, title, versions, versions.Length == 0 ? null : versions[^1].Id);
            }).ToImmutableArray();
            var session = sessions[Math.Min(i / 2, sessions.Length - 1)];
            return new CatalogTalk(talkId, session.Id, speaker.Id, title, new TimeOnly(9 + i / 2 % 2 * 2, i % 2 * 30), new[] { 20, 25, 30, 15 }[i % 4], presentations, coSpeakers);
        }).ToImmutableArray();
        return new(id, name, 2027, start, start.AddDays(duration - 1), "Africa/Cairo", location, "Upcoming", days, halls, sessions, speakers, talks);
    }
}
