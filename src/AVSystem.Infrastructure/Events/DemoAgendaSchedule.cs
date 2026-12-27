using System.Text.Json;
using AVSystem.Core.Events;
using Microsoft.Data.Sqlite;

namespace AVSystem.Infrastructure.Events;

public sealed record AgendaSlot(string TalkId, string Title, string SessionId, TimeOnly Start, TimeOnly End,
    CatalogSpeaker[] Speakers, string Notes);
public sealed record AgendaEdit(long Sequence, Guid Operation, AgendaSlot? Before, AgendaSlot After, string Intent,
    string? ActorId = null, string? ActorName = null);
public sealed record AgendaOperatorIdentity(string Id, string Name);

// Append-only operational overlays in the isolated Demo package. No network transport consumes this table.
public sealed class DemoAgendaSchedule(string databasePath, Func<AgendaOperatorIdentity>? currentOperator = null)
{
    private SqliteConnection Open()
    {
        var db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = databasePath }.ToString());
        db.Open();
        using var command = db.CreateCommand();
        command.CommandText = """
            CREATE TABLE IF NOT EXISTS DemoAgendaEdits(
                Sequence INTEGER PRIMARY KEY, EventId TEXT NOT NULL, Operation TEXT NOT NULL,
                BeforeSlot TEXT, AfterSlot TEXT NOT NULL, Intent TEXT NOT NULL,
                CreatedUtc TEXT NOT NULL DEFAULT CURRENT_TIMESTAMP);
            CREATE INDEX IF NOT EXISTS IX_DemoAgendaEdits_Event ON DemoAgendaEdits(EventId,Sequence);
            """;
        command.ExecuteNonQuery();
        var columns = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using (var inspect = db.CreateCommand())
        {
            inspect.CommandText = "PRAGMA table_info(DemoAgendaEdits)";
            using var reader = inspect.ExecuteReader();
            while (reader.Read()) columns.Add(reader.GetString(1));
        }
        foreach (var column in new[] { "ActorId", "ActorName" })
            if (!columns.Contains(column))
            {
                using var upgrade = db.CreateCommand();
                upgrade.CommandText = $"ALTER TABLE DemoAgendaEdits ADD COLUMN {column} TEXT";
                upgrade.ExecuteNonQuery();
            }
        return db;
    }

    public List<AgendaEdit> History(string eventId)
    {
        using var db = Open();
        return Read(db, null, eventId);
    }

    private static List<AgendaEdit> Read(SqliteConnection db, SqliteTransaction? tx, string eventId)
    {
        using var cmd = db.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = "SELECT Sequence,Operation,BeforeSlot,AfterSlot,Intent,ActorId,ActorName FROM DemoAgendaEdits WHERE EventId=$event ORDER BY Sequence";
        cmd.Parameters.AddWithValue("$event", eventId);
        using var reader = cmd.ExecuteReader();
        var rows = new List<AgendaEdit>();
        while (reader.Read()) rows.Add(new(reader.GetInt64(0), Guid.Parse(reader.GetString(1)),
            reader.IsDBNull(2) ? null : JsonSerializer.Deserialize<AgendaSlot>(reader.GetString(2)),
            JsonSerializer.Deserialize<AgendaSlot>(reader.GetString(3))!, reader.GetString(4),
            reader.IsDBNull(5) ? null : reader.GetString(5), reader.IsDBNull(6) ? null : reader.GetString(6)));
        return rows;
    }

    public static Dictionary<string,AgendaSlot> Effective(CatalogEvent catalog, Dictionary<string,List<CatalogSpeaker>> additions, IEnumerable<AgendaEdit> history)
    {
        var result = new Dictionary<string,AgendaSlot>();
        string[] times = ["10:00","10:20","10:45","11:05","11:35"];
        int[] durations = [20,25,20,15,20];
        foreach (var talk in catalog.Talks)
        {
            var i = catalog.Talks.IndexOf(talk);
            var reference = catalog.Id == "EVT-2026-042" && i < times.Length;
            var start = reference ? TimeOnly.Parse(times[i]) : talk.Start;
            var people = talk.SpeakerIds.Select(id => catalog.Speakers.Single(s => s.Id == id))
                .Concat(additions.GetValueOrDefault(talk.Id) ?? []).DistinctBy(s => s.Id).ToArray();
            result.Add(talk.Id, new(talk.Id, talk.Title, talk.SessionId, start, start.AddMinutes(reference ? durations[i] : talk.DurationMinutes), people, ""));
        }
        foreach (var change in history) result[change.After.TalkId] = StaticEventCatalogProvider.NormalizeLegacySlot(catalog, change.After);
        return result;
    }

    public void Save(CatalogEvent catalog, Dictionary<string,List<CatalogSpeaker>> additions, long expectedSequence,
        IReadOnlyList<AgendaSlot> changes, bool online, Guid operation)
        => Commit(catalog, additions, expectedSequence, online, operation, (_, _) => changes);

    public void AddSpeaker(CatalogEvent catalog, Dictionary<string,List<CatalogSpeaker>> additions, long expectedSequence,
        string sessionId, string? existingTalkId, AgendaSlot? newTalk, CatalogSpeaker speaker, bool createSpeaker,
        bool online, Guid operation, AgendaInsertion? insertion = null, Func<AgendaSlot, bool>? mayShift = null)
        => Commit(catalog, additions, expectedSequence, online, operation, (slots, history) =>
        {
            var roster = catalog.Speakers.Concat(additions.Values.SelectMany(s => s))
                .Concat(history.AsEnumerable().Reverse().SelectMany(edit => edit.After.Speakers)).DistinctBy(s => s.Id);
            if (createSpeaker)
            {
                if (string.IsNullOrWhiteSpace(speaker.Name) || string.IsNullOrWhiteSpace(speaker.Title))
                    throw new InvalidOperationException("Enter the speaker’s full name and professional title.");
                if (roster.Any(s => s.Id == speaker.Id || string.Equals(s.Name.Trim(), speaker.Name.Trim(), StringComparison.OrdinalIgnoreCase)))
                    throw new InvalidOperationException("This speaker already exists. Select Existing speaker.");
            }
            else
            {
                speaker = roster.FirstOrDefault(s => s.Id == speaker.Id)
                    ?? throw new InvalidOperationException("Select an existing speaker from this event.");
            }

            if (existingTalkId is not null)
            {
                if (!slots.TryGetValue(existingTalkId, out var talk) || talk.SessionId != sessionId)
                    throw new InvalidOperationException("Select an existing talk in this session.");
                if (talk.Speakers.Any(s => s.Id == speaker.Id))
                    throw new InvalidOperationException("This speaker is already assigned to the talk.");
                return [talk with { Speakers = [.. talk.Speakers, speaker] }];
            }

            if (newTalk is null || newTalk.SessionId != sessionId || slots.ContainsKey(newTalk.TalkId))
                throw new InvalidOperationException("Choose a valid session and a new talk.");
            var proposed = newTalk with { Speakers = [speaker] };
            if (insertion is null) return [proposed];
            var changes = PreviewInsertion(catalog, slots, proposed, insertion, mayShift ?? (_ => false));
            if (changes.Count > 1 && !insertion.Confirmed)
                throw new InvalidOperationException("Confirm the proposed changes to following talks before saving.");
            return changes;
        }, existingTalkId is not null);

    public static IReadOnlyList<AgendaSlot> PreviewInsertion(CatalogEvent catalog, Dictionary<string, AgendaSlot> current,
        AgendaSlot proposed, AgendaInsertion insertion, Func<AgendaSlot, bool> mayShift)
    {
        var changes = AgendaInsertionPlanner.Plan(catalog, current.Values, proposed, insertion, mayShift);
        Validate(catalog, current, changes, false);
        return changes;
    }

    private void Commit(CatalogEvent catalog, Dictionary<string,List<CatalogSpeaker>> additions, long expectedSequence,
        bool online, Guid operation, Func<Dictionary<string, AgendaSlot>, List<AgendaEdit>, IReadOnlyList<AgendaSlot>> prepare,
        bool assignmentOnly = false)
    {
        var actor = currentOperator?.Invoke();
        if (actor is not null)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(actor.Id);
            ArgumentException.ThrowIfNullOrWhiteSpace(actor.Name);
        }
        using var db = Open();
        using var tx = db.BeginTransaction();
        var history = Read(db, tx, catalog.Id);
        if (history.Any(h => h.Operation == operation)) return;
        if ((history.LastOrDefault()?.Sequence ?? 0) != expectedSequence)
            throw new InvalidOperationException("The local schedule changed. Reopen the form to review it.");
        var previous = Effective(catalog, additions, history);
        var changes = prepare(previous, history);
        Validate(catalog, previous, changes, assignmentOnly);
        foreach (var slot in changes)
        {
            previous.TryGetValue(slot.TalkId, out var old);
            using var cmd = db.CreateCommand(); cmd.Transaction = tx;
            cmd.CommandText = "INSERT INTO DemoAgendaEdits(EventId,Operation,BeforeSlot,AfterSlot,Intent,ActorId,ActorName) VALUES($e,$o,$b,$a,$i,$actorId,$actorName)";
            cmd.Parameters.AddWithValue("$e", catalog.Id); cmd.Parameters.AddWithValue("$o", operation.ToString());
            cmd.Parameters.AddWithValue("$b", old is not null ? JsonSerializer.Serialize(old) : DBNull.Value);
            cmd.Parameters.AddWithValue("$a", JsonSerializer.Serialize(slot)); cmd.Parameters.AddWithValue("$i", online ? "Pending Online Sync" : "Local Only");
            cmd.Parameters.AddWithValue("$actorId", (object?)actor?.Id ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$actorName", (object?)actor?.Name ?? DBNull.Value);
            cmd.ExecuteNonQuery();
        }
        if (online && changes.FirstOrDefault() is { } primary)
        {
            var session = catalog.Sessions.Single(s => s.Id == primary.SessionId);
            var person = assignmentOnly
                ? primary.Speakers.Single(s => previous[primary.TalkId].Speakers.All(p => p.Id != s.Id))
                : primary.Speakers[0];
            // Every before/after row shares this ID; the outbox references the
            // complete proposal, including any shifted talks, as one operation.
            AgendaMetadataOutbox.EnqueueDemo(db, tx, new AgendaSubmission(operation, catalog.Id, session.HallId, session.Id,
                primary.TalkId, person.Id, person.Name, catalog.Talks.FirstOrDefault(t => t.Id == primary.TalkId)?.AgendaRevision ?? "local"));
        }
        tx.Commit();
    }

    private static void Validate(CatalogEvent catalog, Dictionary<string, AgendaSlot> previous,
        IReadOnlyList<AgendaSlot> changes, bool assignmentOnly)
    {
        var effective = new Dictionary<string,AgendaSlot>(previous);
        foreach (var slot in changes) effective[slot.TalkId] = slot;
        foreach (var slot in changes)
        {
            if (!assignmentOnly && slot.TalkId == catalog.Talks.FirstOrDefault()?.Id) throw new InvalidOperationException("The live talk cannot be changed.");
            var session = catalog.Sessions.SingleOrDefault(s => s.Id == slot.SessionId)
                ?? throw new InvalidOperationException("Select a valid session.");
            var day = catalog.Days.Single(d => d.Id == session.DayId);
            if (!catalog.Halls.Any(h => h.Id == session.HallId) || slot.End <= slot.Start || string.IsNullOrWhiteSpace(slot.Title)
                || slot.Speakers.Length == 0 || slot.Speakers.Any(s => string.IsNullOrWhiteSpace(s.Name))
                || slot.Speakers.DistinctBy(s => s.Id).Count() != slot.Speakers.Length)
                throw new InvalidOperationException("Check the talk, speaker assignments and start/end times.");
            if (!assignmentOnly && (slot.Start < session.Start || slot.End > session.End))
                throw new InvalidOperationException("The talk must start and end within the session.");
            if (!assignmentOnly && catalog.Sessions.Any(s => s.Id != session.Id && s.DayId == session.DayId &&
                s.HallId == session.HallId && s.Start is { } otherStart && s.End is { } otherEnd &&
                slot.Start < otherEnd && otherStart < slot.End))
                throw new InvalidOperationException("The talk overlaps another session in this hall.");
            previous.TryGetValue(slot.TalkId, out var old);
            var changedSpeakers = assignmentOnly ? slot.Speakers.Where(s => old!.Speakers.All(p => p.Id != s.Id)).ToArray() : slot.Speakers;
            var zone = TimeZoneInfo.FindSystemTimeZoneById(catalog.Timezone);
            foreach (var t in new[]{slot.Start, slot.End})
                if (zone.IsInvalidTime(day.Date.ToDateTime(t)) || zone.IsAmbiguousTime(day.Date.ToDateTime(t)))
                    throw new InvalidOperationException("This time is not unique in the event timezone.");
            foreach (var other in effective.Values.Where(s => s.TalkId != slot.TalkId && s.Start < slot.End && slot.Start < s.End))
            {
                var otherSession = catalog.Sessions.Single(s => s.Id == other.SessionId);
                if (session.DayId == otherSession.DayId && ((!assignmentOnly && session.HallId == otherSession.HallId) ||
                    changedSpeakers.Select(s => s.Id).Intersect(other.Speakers.Select(s => s.Id)).Any()))
                    throw new InvalidOperationException($"Hall or speaker conflict with {other.Title}.");
            }
        }
    }

    public void Promote(string eventId, Guid operation)
    {
        using var db = Open(); using var cmd = db.CreateCommand();
        cmd.CommandText = "UPDATE DemoAgendaEdits SET Intent='Pending Online Sync' WHERE EventId=$e AND Operation=$o AND Intent='Local Only'";
        cmd.Parameters.AddWithValue("$e",eventId); cmd.Parameters.AddWithValue("$o",operation.ToString()); cmd.ExecuteNonQuery();
    }
}
