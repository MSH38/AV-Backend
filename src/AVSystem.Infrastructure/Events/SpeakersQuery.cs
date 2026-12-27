using AVSystem.Core.Domain;
using AVSystem.Core.Events;

namespace AVSystem.Infrastructure.Events;

public enum TalkNavigationAction { Locate, EditAgenda, OpenHistory }
public sealed record TalkNavigation(string EventId, string TalkId, TalkNavigationAction Action = TalkNavigationAction.Locate,
    string? SpeakerId = null);
public sealed record TalkLocation(AgendaSlot Talk, CatalogDay Day, CatalogHall Hall, CatalogSession Session);

// Shared read-only identity queries used by Speakers and its existing destinations.
public static class SpeakersQuery
{
    public static TalkLocation Resolve(CatalogEvent catalog, IEnumerable<AgendaSlot> current, TalkNavigation request,
        Func<string, string, bool> authorize)
    {
        if (request.EventId != catalog.Id) throw new InvalidOperationException("The requested event is no longer open.");
        var talk = current.SingleOrDefault(t => t.TalkId == request.TalkId)
            ?? throw new InvalidOperationException("The requested talk is no longer available.");
        var session = catalog.Sessions.SingleOrDefault(s => s.Id == talk.SessionId)
            ?? throw new InvalidOperationException("The requested session is no longer available.");
        if (!authorize(catalog.Id, session.HallId)) throw new UnauthorizedAccessException("This event or hall is not authorized.");
        if (request.SpeakerId is not null && !talk.Speakers.Any(s => s.Id == request.SpeakerId))
            throw new InvalidOperationException("This speaker is no longer assigned to the requested talk.");
        return new(talk, catalog.Days.Single(d => d.Id == session.DayId), catalog.Halls.Single(h => h.Id == session.HallId), session);
    }

    public static IEnumerable<CatalogSession> Sessions(CatalogEvent catalog, string? day, string? hall) =>
        catalog.Sessions.Where(s => (day is null || s.DayId == day) && (hall is null || s.HallId == hall));

    public static AgendaSlot[] ActionTalks(CatalogEvent catalog, IEnumerable<AgendaSlot> slots, string speakerId,
        string? day, string? hall, string? session, Func<string, string, bool> authorize)
    {
        var allowed = Sessions(catalog, day, hall).Where(s => (session is null || s.Id == session) && authorize(catalog.Id, s.HallId))
            .Select(s => s.Id).ToHashSet(StringComparer.Ordinal);
        return Talks(catalog, slots, speakerId).Where(t => allowed.Contains(t.SessionId)).ToArray();
    }

    public static AgendaSlot[] Talks(CatalogEvent catalog, IEnumerable<AgendaSlot> slots, string speakerId) =>
        slots.Where(t => t.Speakers.Any(s => s.Id == speakerId))
            .OrderBy(t => catalog.Days.Single(d => d.Id == catalog.Sessions.Single(s => s.Id == t.SessionId).DayId).Date)
            .ThenBy(t => t.Start).ThenBy(t => t.TalkId, StringComparer.Ordinal).ToArray();

    public static CatalogSpeaker[] Directory(CatalogEvent catalog, IEnumerable<AgendaSlot> slots, string search,
        string? day, string? hall, string? session)
    {
        var current = slots.ToArray();
        var sessions = Sessions(catalog, day, hall).Where(s => session is null || s.Id == session).Select(s => s.Id).ToHashSet();
        return catalog.Speakers.Concat(current.SelectMany(t => t.Speakers)).DistinctBy(s => s.Id)
            .Where(s => current.Any(t => sessions.Contains(t.SessionId) && t.Speakers.Any(p => p.Id == s.Id) &&
                ($"{s.Name} {s.Title} {s.Affiliation}".Contains(search.Trim(), StringComparison.OrdinalIgnoreCase) ||
                 t.Title.Contains(search.Trim(), StringComparison.OrdinalIgnoreCase))))
            .OrderBy(s => s.Name, StringComparer.OrdinalIgnoreCase).ThenBy(s => s.Id, StringComparer.Ordinal).ToArray();
    }

    public static LocalPresentationVersion? Default(LocalPresentation p, IReadOnlyDictionary<Guid, Guid> defaults,
        IReadOnlyDictionary<Guid, string> reviews) => defaults.TryGetValue(p.Id, out var id)
        ? p.Versions.SingleOrDefault(v => v.Id == id)
        : p.Versions.Where(v => v.IsEligible && v.IsLocallyAvailable && v.State != LocalFileState.Failed &&
            reviews.GetValueOrDefault(v.Id) != "Rejected").OrderByDescending(v => v.CreatedAtUtc).ThenByDescending(v => v.VersionNumber).FirstOrDefault();

    public static string Availability(IEnumerable<AgendaSlot> slots, IEnumerable<LocalTalk> talks,
        IReadOnlyDictionary<Guid, Guid> defaults, IReadOnlyDictionary<Guid, string> reviews)
    {
        var local = talks.ToDictionary(t => t.ExternalTalkId);
        var states = slots.Select(t => local.TryGetValue(t.TalkId, out var item) ? TalkAvailability(item, defaults, reviews) : "Missing").ToArray();
        return states.Length == 0 || states.Contains("Missing") ? "Missing" : states.Contains("Failed") ? "Failed" :
            states.Contains("Queued") ? "Queued" : states.All(s => s == "Available") ? "Available" : "Needs review";
    }

    public static string TalkAvailability(LocalTalk talk, IReadOnlyDictionary<Guid, Guid> defaults, IReadOnlyDictionary<Guid, string> reviews)
    {
        if (talk.Presentations.Count == 0 || talk.Presentations.Any(p => p.Versions.Count == 0)) return "Missing";
        var chosen = talk.Presentations.Select(p => Default(p, defaults, reviews) ?? p.Versions.MaxBy(v => v.VersionNumber)!).ToArray();
        if (chosen.Any(v => v.State == LocalFileState.Failed || v.ScanStatus is "Rejected" or "Failed" ||
            v.ValidationStatus is "Rejected" or "Failed" || reviews.GetValueOrDefault(v.Id) == "Rejected")) return "Failed";
        if (chosen.Any(v => !v.IsLocallyAvailable)) return "Missing";
        if (chosen.Any(v => v.ScanStatus is "Pending" or "Verifying" || v.ValidationStatus == "Pending")) return "Queued";
        return chosen.All(v => v.IsEligible && v.ValidationStatus == "Valid" && v.ScanStatus is "Passed" or "Complete" or "NotRequired") ? "Available" : "Needs review";
    }
}
