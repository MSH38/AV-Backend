using AVSystem.Core.Domain;
using AVSystem.Core.Events;

namespace AVSystem.Infrastructure.Events;

public sealed record PresentationAgendaRow(LocalTalk Talk, LocalPresentation? Presentation);
public sealed record PresentationSessionGroup(CatalogDay Day, CatalogHall Hall, CatalogSession Session,
    IReadOnlyList<PresentationAgendaRow> Rows);

public static class PresentationAgendaQuery
{
    public static IEnumerable<CatalogSession> Sessions(CatalogEvent catalog, string? hallId, string? dayId) =>
        catalog.Sessions.Where(s => (hallId is null || s.HallId == hallId) && (dayId is null || s.DayId == dayId));

    public static IEnumerable<PresentationSessionGroup> Group(CatalogEvent catalog, IEnumerable<LocalTalk> talks,
        string search, string? extension, string? hallId, string? dayId, string? sessionId)
    {
        var bySession = talks.ToLookup(t => t.Session.ExternalSessionId);
        var term = search.Trim();
        var zone = TimeZoneInfo.FindSystemTimeZoneById(catalog.Timezone);
        return Sessions(catalog, hallId, dayId)
            .Where(s => sessionId is null || s.Id == sessionId)
            .Select(s => new PresentationSessionGroup(
                catalog.Days.Single(d => d.Id == s.DayId), catalog.Halls.Single(h => h.Id == s.HallId), s,
                bySession[s.Id].OrderBy(t => t.ScheduledStartUtc is null).ThenBy(t => t.ScheduledStartUtc)
                    .ThenBy(t => t.ExternalTalkId, StringComparer.Ordinal)
                    .SelectMany(t => t.Presentations.OrderBy(p => p.StablePresentationId, StringComparer.Ordinal)
                        .Select(p => new PresentationAgendaRow(t, p)).DefaultIfEmpty(new(t, null)))
                    .Where(row => Matches(row, term, extension)).ToArray()))
            .Where(group => group.Rows.Count > 0)
            .OrderBy(group => group.Day.Date)
            .ThenBy(group => group.Session.Start ??
                (bySession[group.Session.Id].Min(t => t.ScheduledStartUtc) is { } utc
                    ? TimeOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(utc, zone))
                    : TimeOnly.MaxValue))
            .ThenBy(group => group.Session.Id, StringComparer.Ordinal);
    }

    private static bool Matches(PresentationAgendaRow row, string term, string? extension)
    {
        var versions = row.Presentation?.Versions ?? [];
        string FileName(LocalPresentationVersion version) => version.OriginalFileName ?? version.RelativePath;
        if (extension is not null && !versions.Any(v =>
            string.Equals(Path.GetExtension(FileName(v)), extension, StringComparison.OrdinalIgnoreCase))) return false;
        return row.Talk.Title.Contains(term, StringComparison.OrdinalIgnoreCase) ||
            row.Talk.TalkSpeakers.Any(s => s.Speaker.DisplayName.Contains(term, StringComparison.OrdinalIgnoreCase)) ||
            row.Presentation?.Title.Contains(term, StringComparison.OrdinalIgnoreCase) == true ||
            versions.Any(v => FileName(v).Contains(term, StringComparison.OrdinalIgnoreCase));
    }
}
