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

    // Compatibility projection for verified old fictional seed values only.
    // These literals are migration fingerprints, never new seeded display content.
    private static readonly Dictionary<string, string> LegacySpeakerNames = new()
    {
        ["TEST-EVT-001-SPK-02"] = "د. سامي نادر", ["TEST-EVT-001-SPK-04"] = "د. طارق البحيري",
        ["TEST-EVT-001-SPK-06"] = "د. مريم عبد الرحمن الشافعي", ["TEST-EVT-001-SPK-08"] = "د. سلمى ربيع",
        ["TEST-EVT-002-SPK-01"] = "د. نور رامي", ["TEST-EVT-002-SPK-03"] = "د. داليا فوزي",
        ["TEST-EVT-002-SPK-06"] = "د. ياسمين مصطفى عبد اللطيف", ["TEST-EVT-002-SPK-08"] = "د. هناء عادل"
    };
    private static bool Fictional(CatalogEvent catalog) => catalog.Id is "TEST-EVT-001" or "TEST-EVT-002" or
        "EVT-2026-042" or "EVT-2026-043" or "EVT-2026-044" or "EVT-2026-039";
    public static string NormalizeLegacySpeakerName(CatalogEvent catalog, string id, string name) =>
        Fictional(catalog) && LegacySpeakerNames.GetValueOrDefault(id) == name
            ? catalog.Speakers.FirstOrDefault(s => s.Id == id)?.Name ?? name : name;

    public static CatalogSpeaker NormalizeLegacySpeaker(CatalogEvent catalog, CatalogSpeaker speaker)
    {
        if (!Fictional(catalog)) return speaker;
        var index = -1;
        for (var i = 0; i < catalog.Speakers.Length; i++) if (catalog.Speakers[i].Id == speaker.Id) { index = i; break; }
        if (index < 0) return speaker;
        var seed = catalog.Speakers[index];
        string? oldTitle = index == 7 ? null : new[] { "Consultant", "أستاذ مساعد", "Senior Research Fellow", "استشاري", "Professor", "مدرس", "Clinical Lecturer" }[index % 7];
        string? oldAffiliation = index is 6 or 7 ? null : new[] { "Fictional Nile Horizon Research Institute", "معهد آفاق الطب الافتراضي", "Fictional Eastshore University", "مركز الابتكار الصحي الافتراضي" }[index % 4];
        string? oldSpecialty = index == 7 ? null : new[] { "Clinical Medicine", "طب القلب", "Diagnostic Imaging", "الصحة الرقمية", "Translational Research", "المعلوماتية الصحية", "Medical Education" }[index % 7];
        if ((speaker.Name != seed.Name && speaker.Name != LegacySpeakerNames.GetValueOrDefault(speaker.Id)) ||
            (speaker.Title != oldTitle && speaker.Title != seed.Title) ||
            (speaker.Affiliation != oldAffiliation && speaker.Affiliation != seed.Affiliation) ||
            (speaker.Specialty != oldSpecialty && speaker.Specialty != seed.Specialty)) return speaker;
        return speaker with { Name = seed.Name, Title = seed.Title, Affiliation = seed.Affiliation, Specialty = seed.Specialty };
    }

    public static AgendaSlot NormalizeLegacySlot(CatalogEvent catalog, AgendaSlot slot)
    {
        if (!Fictional(catalog)) return slot;
        var replacement = slot.Title switch
        {
            "البحث العلمي عند سرير المريض" => "Bedside Clinical Research",
            "مختبرات سهولة استخدام الأجهزة الطبية" => "Medical Device Usability Labs",
            "الأدوات السريرية المستقبلية: تقييم التقنيات الحديثة وتطبيق نتائج البحث العلمي في المستشفيات والمراكز الصحية متعددة التخصصات" => "Future Clinical Tools: Evaluating Emerging Technologies and Applying Research Findings Across Multidisciplinary Hospitals and Community Health Centres",
            _ => slot.Title
        };
        return slot with { Speakers = slot.Speakers.Select(s => NormalizeLegacySpeaker(catalog, s)).ToArray(),
            Title = catalog.Talks.FirstOrDefault(t => t.Id == slot.TalkId)?.Title == replacement ? replacement : slot.Title };
    }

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
            "Cairo, Egypt", ["Main Hall", "Hall B"], ["Dr. Lina Farouk", "Dr. Sami Nader", "Dr. Mira Selim", "Dr. Tarek El-Beheiry", "Professor Alexandra Noor El-Masry Henderson", "Dr. Mariam Abdelrahman El-Shafei", "Dr. Karim Waleed", "Dr. Salma Rabie"],
            ["Clinical Discovery", "Diagnostics Workshop", "Evidence-Based Care Pathways", "Imaging Research", "Future Medicine", "Clinical Roundtable"],
            ["Safer Clinical Decisions", "Portable Diagnostics", "Bedside Clinical Research", "Accessible Imaging", "Connected Care Plans", "Diagnostic Study Design", "Precision Care Models", "Patient Experience Research: Designing Multilingual, Accessible, Patient-Centred Pathways Across Community and Specialist Services", "Future Clinical Tools: Evaluating Emerging Technologies and Applying Research Findings Across Multidisciplinary Hospitals and Community Health Centres", "Community Care Networks", "Measuring Care Outcomes", "Clinical Collaboration"], false),
        Build("TEST-EVT-002", "Technite Healthcare Technology Forum 2027", new(2027, 5, 20), 2,
            "Alexandria, Egypt", ["Conference Hall A", "Workshop Hall"], ["Dr. Nour Rami", "Dr. Adam Zaki", "Dr. Dalia Fawzi", "Dr. Basel Hani", "Professor Jonathan Elias Montgomery Ashford", "Dr. Yasmin Mostafa Abdellatif", "Dr. Omar Safwan", "Dr. Hanaa Adel"],
            ["Digital Care Platforms", "Prototype Workshop", "Health Data Methods", "Discussion without Slides"],
            ["Designing Care Interfaces", "Wearable Research Methods", "Clinical Data Quality", "Medical Device Usability Labs", "Responsible Health Analytics", "Interoperability Studies", "Technology Ethics Dialogue", "Open Discussion on Care Technology"], true)
    ];
    private static CatalogEvent Build(string id, string name, DateOnly start, int duration, string location,
        string[] hallNames, string[] speakerNames, string[] sessionTitles, string[] talkTitles, bool forum)
    {
        var days = Enumerable.Range(1, duration).Select(d => new CatalogDay($"{id}-DAY-{d:00}", d, start.AddDays(d - 1))).ToImmutableArray();
        var halls = hallNames.Select((h, i) => new CatalogHall($"{id}-HALL-{i + 1:00}", h)).ToImmutableArray();
        var speakers = speakerNames.Select((s, i) => new CatalogSpeaker($"{id}-SPK-{i + 1:00}", s,
            i == 7 ? null : new[] { "Consultant", "Associate Professor", "Senior Research Fellow", "Consultant", "Professor", "Lecturer", "Clinical Lecturer" }[i % 7],
            i is 6 or 7 ? null : new[] { "Fictional Nile Horizon Research Institute", "Fictional Medical Horizons Institute", "Fictional Eastshore University", "Fictional Health Innovation Centre" }[i % 4],
            i == 7 ? null : new[] { "Clinical Medicine", "Cardiology", "Diagnostic Imaging", "Digital Health", "Translational Research", "Health Informatics", "Medical Education" }[i % 7])).ToImmutableArray();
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
