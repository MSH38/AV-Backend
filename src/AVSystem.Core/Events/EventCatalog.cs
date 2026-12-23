using System.Collections.Immutable;

namespace AVSystem.Core.Events;

// In-process catalog read models, not an approved Laravel wire schema or EF entities.
// Existing persistence entities cannot express stable sessions/talk cardinality.
public sealed record CatalogDay(string Id, int Number, DateOnly Date);
public sealed record CatalogHall(string Id, string Name);
public sealed record CatalogSession(string Id, string DayId, string HallId, string Title,
    ImmutableArray<string> ChairpersonIds = default, ImmutableArray<string> ModeratorIds = default,
    TimeOnly? Start = null, TimeOnly? End = null);
public sealed record CatalogSpeaker(string Id, string Name, string? Title = null, string? Affiliation = null, string? Specialty = null);
public sealed record CatalogVersion(string Id, int Number);
public sealed record CatalogPresentation(string Id, string Title, ImmutableArray<CatalogVersion> Versions, string? DefaultVersionId = null);
public sealed record CatalogTalk(string Id, string SessionId, string SpeakerId, string Title,
    TimeOnly Start, int DurationMinutes, ImmutableArray<CatalogPresentation> Presentations, ImmutableArray<string> AdditionalSpeakerIds = default)
{
    public string AgendaRevision { get; init; } = "demo-revision-2";
    public IEnumerable<string> SpeakerIds => new[] { SpeakerId }.Concat(AdditionalSpeakerIds.IsDefault ? [] : AdditionalSpeakerIds).Distinct();
}
public sealed record CatalogEvent(string Id, string Name, int Year, DateOnly StartDate, DateOnly EndDate,
    string Timezone, string Location, string Status, ImmutableArray<CatalogDay> Days,
    ImmutableArray<CatalogHall> Halls, ImmutableArray<CatalogSession> Sessions,
    ImmutableArray<CatalogSpeaker> Speakers, ImmutableArray<CatalogTalk> Talks)
{
    public int Duration => EndDate.DayNumber - StartDate.DayNumber + 1;
    public int HallCount => Halls.Length;
    public int SessionCount => Sessions.Length;
    public string DateRange => $"{StartDate:yyyy-MM-dd} – {EndDate:yyyy-MM-dd}";
}
public sealed record CatalogQuery(string Search = "", string? Status = null);
public interface IEventCatalogProvider
{
    Task<IReadOnlyList<CatalogEvent>> GetEventsAsync(CatalogQuery query, CancellationToken ct = default);
    Task<CatalogEvent?> GetEventAsync(string id, CancellationToken ct = default);
    Task<CatalogEvent?> GetDetailsAsync(string id, CancellationToken ct = default);
    Task RefreshAsync(CancellationToken ct = default);
}
