using AVSystem.Infrastructure.Events;
using AVSystem.Infrastructure.Persistence.Local;
using Microsoft.EntityFrameworkCore;

namespace AVSystem.Core.Tests;

public sealed class DemoAgendaAssignmentTests
{
    [Fact]
    public async Task AssignmentsSurviveReopenWithoutDuplicatingSpeakersOrPendingOperations()
    {
        var path = Path.Combine(Path.GetTempPath(), $"agenda-{Guid.NewGuid():N}.sqlite");
        try
        {
            var catalog = (await StaticEventCatalogProvider.ForLovableReference().GetDetailsAsync("EVT-2026-042"))!;
            var store = new DemoAgendaAssignments(path);
            await store.ReadAsync(catalog.Id);
            var first = catalog.Talks[0].Id;
            var second = catalog.Talks[1].Id;
            await store.SaveAsync(catalog, first, null, "Demo speaker");
            var reopened = new DemoAgendaAssignments(path);
            var speaker = Assert.Single((await reopened.ReadAsync(catalog.Id))[first]);
            await Assert.ThrowsAsync<InvalidOperationException>(() => reopened.SaveAsync(catalog, first, speaker.Id, ""));
            await Assert.ThrowsAsync<InvalidOperationException>(() => reopened.SaveAsync(catalog, second, null, " demo SPEAKER "));
            await reopened.SaveAsync(catalog, second, speaker.Id, "");
            await using var db = new LocalDbContextFactory().CreateDbContext([path]);
            Assert.Equal(1, await db.Speakers.CountAsync());
            Assert.Equal(2, await db.TalkSpeakers.CountAsync());
            Assert.Equal(2, await db.PendingOperations.CountAsync(o => o.State == "Pending" && o.OperationType == "DemoAgendaAssignment"));
            var operation = await db.PendingOperations.FirstAsync();
            var api = new LostReceiptTransport();
            var dispatcher = new AgendaMetadataSynchronization(() => new LocalDbContextFactory().CreateDbContext([path]), api);
            await dispatcher.ProcessAsync(operation.Id);
            Assert.Equal(0, api.Submissions);
            // Explicitly create a website-type fixture in this disposable database; never dispatch the Demo row.
            var website = new AVSystem.Core.Domain.LocalPendingOperation { LocalEventId = operation.LocalEventId,
                OperationType = "WebsiteAgendaAssignment", EntityType = operation.EntityType, EntityId = operation.EntityId };
            db.PendingOperations.Add(website); await db.SaveChangesAsync();
            await Assert.ThrowsAsync<IOException>(() => dispatcher.ProcessAsync(website.Id));
            await dispatcher.ProcessAsync(website.Id);
            await dispatcher.ProcessAsync(website.Id);
            Assert.Equal(1, api.Submissions);
            Assert.Equal("Accepted", await db.PendingOperations.Where(o => o.Id == website.Id).Select(o => o.State).SingleAsync());
            Assert.Equal("verified-test-id", await db.Speakers.Select(s => s.ExternalSpeakerId).SingleAsync());
        }
        finally { Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools(); File.Delete(path); }
    }

    private sealed class LostReceiptTransport : IAgendaMetadataTransport
    {
        public int Submissions { get; private set; }
        public Task<bool> MaySubmitAsync(AgendaSubmission submission, CancellationToken ct) => Task.FromResult(true);
        public Task<AgendaReply> SubmitAsync(AgendaSubmission submission, CancellationToken ct)
        {
            Submissions++;
            throw new IOException("Test: receipt lost after acceptance");
        }
        public Task<AgendaReply> LookupAsync(AgendaSubmission submission, CancellationToken ct) =>
            Task.FromResult(new AgendaReply(submission.OperationId, AgendaDecision.Accepted, "verified-test-id", "revision-2"));
    }
}
