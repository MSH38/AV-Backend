using AVSystem.Core.Domain;
using AVSystem.Core.Events;
using AVSystem.Infrastructure.Persistence.Local;
using Microsoft.EntityFrameworkCore;

namespace AVSystem.Infrastructure.Events;

// A separate Demo package: these provisional assignments must never reach a production transport.
public sealed class DemoAgendaAssignments(string databasePath)
{
    private LocalDbContext Open() => new LocalDbContextFactory().CreateDbContext([databasePath]);

    public async Task<Dictionary<string,List<CatalogSpeaker>>> ReadAsync(string eventId)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(databasePath))!);
        using var db = Open();
        await db.Database.MigrateAsync();
        var rows = await db.TalkSpeakers.Where(x => x.Talk.LocalEvent.ExternalEventId == eventId)
            .Select(x => new { x.Talk.ExternalTalkId, x.Speaker.ExternalSpeakerId, x.Speaker.DisplayName }).ToListAsync();
        return rows.GroupBy(x => x.ExternalTalkId).ToDictionary(g => g.Key,
            g => g.Select(x => new CatalogSpeaker(x.ExternalSpeakerId, x.DisplayName)).ToList());
    }

    public async Task SaveAsync(CatalogEvent catalog, string talkId, string? speakerId, string name)
    {
        var talk = catalog.Talks.Single(t => t.Id == talkId);
        var session = catalog.Sessions.Single(s => s.Id == talk.SessionId);
        var day = catalog.Days.Single(d => d.Id == session.DayId);
        var hall = catalog.Halls.Single(h => h.Id == session.HallId);
        using var db = Open();
        await using var transaction = await db.Database.BeginTransactionAsync();
        var ev = await db.Events.SingleOrDefaultAsync(e => e.ExternalEventId == catalog.Id)
            ?? db.Events.Add(new LocalEvent { ExternalEventId = catalog.Id, EventName = catalog.Name, EventYear = catalog.Year, PackageName = catalog.Id, ActiveAgendaVersion = talk.AgendaRevision }).Entity;
        var localSession = await db.Sessions.SingleOrDefaultAsync(s => s.LocalEventId == ev.Id && s.ExternalSessionId == session.Id);
        if (localSession == null)
        {
            var localDay = await db.EventDays.SingleOrDefaultAsync(d => d.LocalEventId == ev.Id && d.ExternalDayId == day.Id)
                ?? db.EventDays.Add(new LocalEventDay { LocalEvent = ev, ExternalDayId = day.Id, EventDate = day.Date, DayNumber = day.Number }).Entity;
            var localHall = await db.Halls.SingleOrDefaultAsync(h => h.LocalEventId == ev.Id && h.ExternalHallId == hall.Id)
                ?? db.Halls.Add(new LocalHall { LocalEvent = ev, ExternalHallId = hall.Id, Name = hall.Name }).Entity;
            localSession = db.Sessions.Add(new LocalSession { LocalEvent = ev, EventDay = localDay, Hall = localHall, ExternalSessionId = session.Id, Title = session.Title }).Entity;
        }
        var localTalk = await db.Talks.SingleOrDefaultAsync(t => t.LocalEventId == ev.Id && t.ExternalTalkId == talkId)
            ?? db.Talks.Add(new LocalTalk { LocalEvent = ev, Session = localSession, ExternalTalkId = talkId, Title = talk.Title, DurationMinutes = talk.DurationMinutes }).Entity;
        var speakers = await db.Speakers.Where(s => s.LocalEventId == ev.Id).ToListAsync();
        name = name.Trim();
        if (speakerId == null)
        {
            if (name.Length == 0) throw new InvalidOperationException("Enter a speaker name.");
            if (catalog.Speakers.Any(s => StringComparer.OrdinalIgnoreCase.Equals(s.Name, name)) ||
                speakers.Any(s => StringComparer.OrdinalIgnoreCase.Equals(s.DisplayName, name)))
                throw new InvalidOperationException("This name already exists. Select the existing speaker.");
            speakerId = "local-" + Guid.NewGuid().ToString("N");
        }
        else name = catalog.Speakers.SingleOrDefault(s => s.Id == speakerId)?.Name ??
            speakers.SingleOrDefault(s => s.ExternalSpeakerId == speakerId)?.DisplayName ??
            throw new InvalidOperationException("Speaker is outside this event.");
        var speaker = speakers.SingleOrDefault(s => s.ExternalSpeakerId == speakerId) ??
            db.Speakers.Add(new LocalSpeaker { LocalEvent = ev, ExternalSpeakerId = speakerId, DisplayName = name }).Entity;
        if (talk.SpeakerIds.Contains(speakerId) || await db.TalkSpeakers.AnyAsync(a => a.LocalTalkId == localTalk.Id && a.LocalSpeakerId == speaker.Id))
            throw new InvalidOperationException("This speaker is already assigned to this talk.");
        db.TalkSpeakers.Add(new LocalTalkSpeaker { Talk = localTalk, Speaker = speaker });
        db.PendingOperations.Add(new LocalPendingOperation { LocalEvent = ev, OperationType = "DemoAgendaAssignment", EntityType = "TalkSpeaker", EntityId = $"{localTalk.Id:D}/{speaker.Id:D}" });
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
    }
}
