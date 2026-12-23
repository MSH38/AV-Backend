using AVSystem.Infrastructure.Persistence.Local;
using Microsoft.EntityFrameworkCore;

namespace AVSystem.Infrastructure.Events;

// Internal adapter contract, not a proposed HTTP wire format. No production adapter is registered.
public sealed record AgendaSubmission(Guid OperationId, string EventId, string HallId, string SessionId,
    string TalkId, string SpeakerId, string DisplayName, string BaseRevision);
public enum AgendaDecision { Accepted, UnderReview, NotReceived, RetryableFailure, Forbidden, Invalid, Conflict }
public sealed record AgendaReply(Guid OperationId, AgendaDecision Decision, string? OfficialSpeakerId = null, string? Revision = null);
public interface IAgendaMetadataTransport
{
    Task<bool> MaySubmitAsync(AgendaSubmission submission, CancellationToken ct);
    Task<AgendaReply> SubmitAsync(AgendaSubmission submission, CancellationToken ct);
    Task<AgendaReply> LookupAsync(AgendaSubmission submission, CancellationToken ct);
}

public sealed class AgendaMetadataSynchronization(Func<LocalDbContext> open, IAgendaMetadataTransport transport)
{
    public async Task ProcessAsync(Guid operationId, CancellationToken ct = default)
    {
        using var db = open();
        var op = await db.PendingOperations.AsNoTracking().SingleOrDefaultAsync(x => x.Id == operationId &&
            x.OperationType == "WebsiteAgendaAssignment" && x.EntityType == "TalkSpeaker", ct);
        // Demo operations have a distinct type and cannot be dispatched, even by explicit ID.
        if (op == null || op.State is not ("Pending" or "Retryable" or "Running" or "AwaitingReconciliation" or "UnderReview")) return;
        var ids = op.EntityId.Split('/');
        if (ids.Length != 2 || !Guid.TryParse(ids[0], out var talkId) || !Guid.TryParse(ids[1], out var speakerId))
            throw new InvalidDataException("Invalid talk-speaker operation identity.");
        var pair = await db.TalkSpeakers.Include(a => a.Talk).ThenInclude(t => t.LocalEvent)
            .Include(a => a.Talk).ThenInclude(t => t.Session).ThenInclude(s => s.Hall)
            .Include(a => a.Speaker).SingleAsync(a => a.LocalTalkId == talkId && a.LocalSpeakerId == speakerId &&
                a.Talk.LocalEventId == op.LocalEventId && a.Speaker.LocalEventId == op.LocalEventId, ct);
        var request = new AgendaSubmission(op.Id, pair.Talk.LocalEvent.ExternalEventId, pair.Talk.Session.Hall.ExternalHallId,
            pair.Talk.Session.ExternalSessionId, pair.Talk.ExternalTalkId, pair.Speaker.ExternalSpeakerId,
            pair.Speaker.DisplayName, pair.Talk.LocalEvent.ActiveAgendaVersion);
        var current = db.PendingOperations.Where(o => o.Id == operationId && o.State == op.State);
        if (!await transport.MaySubmitAsync(request, ct))
        {
            await current.ExecuteUpdateAsync(s => s.SetProperty(o => o.State, "Forbidden"), ct);
            return;
        }
        var lookup = op.State is "Running" or "AwaitingReconciliation" or "UnderReview";
        if (!lookup && await current.ExecuteUpdateAsync(s => s.SetProperty(o => o.State, "Running"), ct) != 1) return;
        // The operation ID is the server idempotency key. After a crash or timeout, look up before retrying.
        var reply = lookup ? await transport.LookupAsync(request, ct) : await transport.SubmitAsync(request, ct);
        if (reply.OperationId != op.Id) throw new InvalidDataException("Receipt does not identify this operation.");
        var next = reply.Decision switch
        {
            AgendaDecision.Accepted when !string.IsNullOrWhiteSpace(reply.OfficialSpeakerId) && !string.IsNullOrWhiteSpace(reply.Revision) => "Accepted",
            AgendaDecision.UnderReview => "UnderReview",
            AgendaDecision.NotReceived when lookup => "Retryable",
            AgendaDecision.RetryableFailure when !lookup => "Retryable",
            AgendaDecision.Forbidden => "Forbidden",
            AgendaDecision.Invalid => "Invalid",
            AgendaDecision.Conflict => "Conflict",
            _ => "AwaitingReconciliation"
        };
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        if (next == "Accepted" && await db.Speakers.AnyAsync(s => s.LocalEventId == op.LocalEventId &&
            s.Id != speakerId && s.ExternalSpeakerId == reply.OfficialSpeakerId, ct)) next = "Conflict";
        if (await db.PendingOperations.Where(o => o.Id == operationId && o.State == (lookup ? op.State : "Running"))
            .ExecuteUpdateAsync(s => s.SetProperty(o => o.State, next), ct) != 1) return;
        if (next == "Accepted")
        {
            pair.Speaker.ExternalSpeakerId = reply.OfficialSpeakerId!;
            await db.SaveChangesAsync(ct);
        }
        await transaction.CommitAsync(ct);
    }
}

// Durable metadata outbox for agenda edits. It is deliberately separate from the
// Demo tables: Local Only never calls Enqueue, and no transport is implied by the
// presence of a queued row.
public sealed record AgendaOutboxEntry(Guid OperationId, string EventId, string HallId, string SessionId,
    string TalkId, string SpeakerId, string DisplayName, string BaseRevision, string State);

public sealed class AgendaMetadataOutbox(string databasePath)
{
    private Microsoft.Data.Sqlite.SqliteConnection Open()
    {
        var db = new Microsoft.Data.Sqlite.SqliteConnection(new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder { DataSource = databasePath }.ToString());
        db.Open();
        EnsureTable(db, null);
        return db;
    }

    private static void EnsureTable(Microsoft.Data.Sqlite.SqliteConnection db, Microsoft.Data.Sqlite.SqliteTransaction? transaction)
    {
        using var command = db.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            CREATE TABLE IF NOT EXISTS AgendaMetadataOutbox(
                OperationId TEXT PRIMARY KEY, EventId TEXT NOT NULL, HallId TEXT NOT NULL,
                SessionId TEXT NOT NULL, TalkId TEXT NOT NULL, SpeakerId TEXT NOT NULL,
                DisplayName TEXT NOT NULL, BaseRevision TEXT NOT NULL,
                State TEXT NOT NULL, CreatedUtc TEXT NOT NULL DEFAULT CURRENT_TIMESTAMP);
            CREATE INDEX IF NOT EXISTS IX_AgendaMetadataOutbox_State ON AgendaMetadataOutbox(State, CreatedUtc);
            """;
        command.ExecuteNonQuery();
    }

    public void Enqueue(AgendaSubmission submission)
    {
        using var db = Open();
        Insert(db, null, submission, "Pending");
    }

    internal static void EnqueueDemo(Microsoft.Data.Sqlite.SqliteConnection db, Microsoft.Data.Sqlite.SqliteTransaction transaction, AgendaSubmission submission)
    {
        EnsureTable(db, transaction);
        Insert(db, transaction, submission, "DemoPending");
    }

    private static void Insert(Microsoft.Data.Sqlite.SqliteConnection db, Microsoft.Data.Sqlite.SqliteTransaction? transaction, AgendaSubmission submission, string state)
    {
        using var command = db.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "INSERT INTO AgendaMetadataOutbox(OperationId,EventId,HallId,SessionId,TalkId,SpeakerId,DisplayName,BaseRevision,State) VALUES($o,$e,$h,$s,$t,$p,$n,$r,$state)";
        command.Parameters.AddWithValue("$state", state);
        command.Parameters.AddWithValue("$o", submission.OperationId.ToString("D")); command.Parameters.AddWithValue("$e", submission.EventId);
        command.Parameters.AddWithValue("$h", submission.HallId); command.Parameters.AddWithValue("$s", submission.SessionId);
        command.Parameters.AddWithValue("$t", submission.TalkId); command.Parameters.AddWithValue("$p", submission.SpeakerId);
        command.Parameters.AddWithValue("$n", submission.DisplayName); command.Parameters.AddWithValue("$r", submission.BaseRevision);
        command.ExecuteNonQuery();
    }

    public IReadOnlyList<AgendaOutboxEntry> ReadPending()
    {
        using var db = Open(); using var command = db.CreateCommand();
        command.CommandText = "SELECT OperationId,EventId,HallId,SessionId,TalkId,SpeakerId,DisplayName,BaseRevision,State FROM AgendaMetadataOutbox WHERE State IN ('Pending','Retryable','AwaitingReconciliation','UnderReview','DemoPending') ORDER BY CreatedUtc";
        using var reader = command.ExecuteReader(); var result = new List<AgendaOutboxEntry>();
        while (reader.Read()) result.Add(new(Guid.Parse(reader.GetString(0)), reader.GetString(1), reader.GetString(2), reader.GetString(3), reader.GetString(4), reader.GetString(5), reader.GetString(6), reader.GetString(7), reader.GetString(8)));
        return result;
    }

    public async Task<int> ProcessAsync(IAgendaMetadataTransport transport, CancellationToken ct = default)
    {
        // Legacy Demo databases may contain old, unmarked rows, so gate the entire store.
        using (var db = Open())
        using (var command = db.CreateCommand())
        {
            command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name='DemoAgendaEdits'";
            if ((long)command.ExecuteScalar()! > 0) return 0;
        }
        var processed = 0;
        foreach (var entry in ReadPending().Where(entry => entry.State != "DemoPending"))
        {
            ct.ThrowIfCancellationRequested();
            var request = new AgendaSubmission(entry.OperationId, entry.EventId, entry.HallId, entry.SessionId, entry.TalkId, entry.SpeakerId, entry.DisplayName, entry.BaseRevision);
            if (!await transport.MaySubmitAsync(request, ct)) { SetState(entry.OperationId, "Forbidden"); processed++; continue; }
            var lookup = entry.State is "AwaitingReconciliation" or "UnderReview";
            SetState(entry.OperationId, lookup ? entry.State : "Running");
            try
            {
                var reply = lookup ? await transport.LookupAsync(request, ct) : await transport.SubmitAsync(request, ct);
                if (reply.OperationId != entry.OperationId) throw new InvalidDataException("Receipt does not identify this operation.");
                var next = reply.Decision switch
                {
                    AgendaDecision.Accepted when !string.IsNullOrWhiteSpace(reply.OfficialSpeakerId) && !string.IsNullOrWhiteSpace(reply.Revision) => "Accepted",
                    AgendaDecision.UnderReview => "UnderReview", AgendaDecision.NotReceived => "Retryable",
                    AgendaDecision.RetryableFailure => "Retryable", AgendaDecision.Forbidden => "Forbidden",
                    AgendaDecision.Invalid => "Invalid", AgendaDecision.Conflict => "Conflict", _ => "AwaitingReconciliation"
                };
                SetState(entry.OperationId, next); processed++;
            }
            catch (IOException) { SetState(entry.OperationId, "Retryable"); }
        }
        return processed;
    }

    private void SetState(Guid operationId, string state)
    {
        using var db = Open(); using var command = db.CreateCommand(); command.CommandText = "UPDATE AgendaMetadataOutbox SET State=$s WHERE OperationId=$o";
        command.Parameters.AddWithValue("$s", state); command.Parameters.AddWithValue("$o", operationId.ToString("D")); command.ExecuteNonQuery();
    }
}
