using System.Collections.Immutable;
using AVSystem.Core.Events;
using AVSystem.Infrastructure.Events;

namespace AVSystem.Core.Tests;

public sealed class AgendaScheduleTests
{
    [Fact]
    public async Task Local_only_survives_restart_without_outbox_and_online_save_is_explicitly_queued()
    {
        var path = Path.Combine(Path.GetTempPath(), $"agenda-schedule-{Guid.NewGuid():N}.sqlite");
        try
        {
            var catalog = (await StaticEventCatalogProvider.ForLovableReference().GetDetailsAsync("EVT-2026-042"))!;
            var schedule = new DemoAgendaSchedule(path);
            var original = DemoAgendaSchedule.Effective(catalog, [], []).Skip(1).First().Value;
            var moved = original with { SessionId = catalog.Sessions[0].Id, Start = new TimeOnly(12, 0), End = new TimeOnly(12, 30), Title = "Edited title" };
            schedule.Save(catalog, [], 0, [moved], false, Guid.NewGuid());
            Assert.Empty(new AgendaMetadataOutbox(path).ReadPending());
            Assert.Equal("Edited title", DemoAgendaSchedule.Effective(catalog, [], new DemoAgendaSchedule(path).History(catalog.Id))[moved.TalkId].Title);

            var onlineOperation = Guid.NewGuid();
            schedule.Save(catalog, [], 1, [moved with { Start = new TimeOnly(12, 35), End = new TimeOnly(13, 0) }], true, onlineOperation);
            var outbox = new AgendaMetadataOutbox(path);
            Assert.Equal(onlineOperation, Assert.Single(outbox.ReadPending()).OperationId);
            Assert.Equal(moved.TalkId, new DemoAgendaSchedule(path).History(catalog.Id)[0].After.TalkId);
            Assert.Equal(catalog.Talks[0].Presentations[0].Id, catalog.Talks[0].Presentations[0].Id); // schedule overlays never rewrite presentation identity
        }
        finally { Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools(); if (File.Exists(path)) File.Delete(path); }
    }

    [Fact]
    public async Task Four_workflows_keep_identity_and_schedule_and_queue_only_explicit_demo_intents()
    {
        var path = Path.Combine(Path.GetTempPath(), $"agenda-workflows-{Guid.NewGuid():N}.sqlite");
        try
        {
            var catalog = (await StaticEventCatalogProvider.ForLovableReference().GetDetailsAsync("EVT-2026-042"))!;
            var schedule = new DemoAgendaSchedule(path);
            var original = DemoAgendaSchedule.Effective(catalog, [], []).Values.Skip(2).First();
            var presentationRecords = catalog.Talks.Single(t => t.Id == original.TalkId).Presentations;
            var newPerson = new CatalogSpeaker("LOCAL-SPK-1", "Workflow speaker", "Engineer");
            var existingPerson = catalog.Speakers.First(s => original.Speakers.All(p => p.Id != s.Id));
            var session = original.SessionId;
            var onlineAssign = Guid.NewGuid();
            schedule.AddSpeaker(catalog, [], 0, session, original.TalkId, null, newPerson, true, false, Guid.NewGuid());
            schedule.AddSpeaker(catalog, [], 1, session, original.TalkId, null, existingPerson, false, true, onlineAssign);

            var newTalk = original with { TalkId = "LOCAL-TALK-1", Title = "New workshop", Start = new(13, 0), End = new(13, 20) };
            var otherPerson = new CatalogSpeaker("LOCAL-SPK-2", "Workshop speaker", "Engineer");
            schedule.AddSpeaker(catalog, [], 2, session, null, newTalk, otherPerson, true, false, Guid.NewGuid());
            var secondTalk = newTalk with { TalkId = "LOCAL-TALK-2", Title = "Follow-up", Start = new(13, 20), End = new(13, 40) };
            var onlineCreate = Guid.NewGuid();
            schedule.AddSpeaker(catalog, [], 3, session, null, secondTalk, existingPerson, false, true, onlineCreate);
            Assert.Throws<InvalidOperationException>(() => schedule.AddSpeaker(catalog, [], 4, session,
                original.TalkId, null, existingPerson, false, true, Guid.NewGuid()));
            Assert.Throws<InvalidOperationException>(() => schedule.AddSpeaker(catalog, [], 4, session,
                original.TalkId, null, newPerson with { Id = "another-id" }, true, true, Guid.NewGuid()));
            Assert.Throws<InvalidOperationException>(() => schedule.AddSpeaker(catalog, [], 4, session,
                null, newTalk with { TalkId = "overlap" }, newPerson, false, true, Guid.NewGuid()));
            var boundedCatalog = catalog with { Sessions = catalog.Sessions.Select(s => s.Id == session
                ? s with { Start = new TimeOnly(10, 0), End = new TimeOnly(14, 0) } : s).ToImmutableArray() };
            Assert.Throws<InvalidOperationException>(() => schedule.AddSpeaker(boundedCatalog, [], 4, session, null,
                newTalk with { TalkId = "past-session", Start = new(14, 0), End = new(14, 30) }, newPerson, false, true, Guid.NewGuid()));

            var edits = new DemoAgendaSchedule(path).History(catalog.Id);
            Assert.Equal(4, edits.Count);
            var effective = DemoAgendaSchedule.Effective(catalog, [], edits);
            var updated = effective[original.TalkId];
            Assert.Equal(original, updated with { Speakers = original.Speakers });
            Assert.Equal(original.Speakers.Concat([newPerson, existingPerson]), updated.Speakers);
            Assert.Equal(otherPerson, Assert.Single(effective[newTalk.TalkId].Speakers));
            Assert.Equal(existingPerson, Assert.Single(effective[secondTalk.TalkId].Speakers));
            Assert.Equal(presentationRecords, catalog.Talks.Single(t => t.Id == updated.TalkId).Presentations);
            var outbox = new AgendaMetadataOutbox(path);
            Assert.Equal(new[] { onlineAssign, onlineCreate }, outbox.ReadPending().Select(e => e.OperationId).OrderBy(e => e == onlineAssign ? 0 : 1));
            Assert.All(outbox.ReadPending(), e => Assert.Equal("DemoPending", e.State));
            Assert.Equal(0, await outbox.ProcessAsync(null!)); // Demo must never reach a transport.
        }
        finally { Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools(); if (File.Exists(path)) File.Delete(path); }
    }

    [Fact]
    public async Task Hall_or_speaker_overlap_is_rejected_without_writing_a_partial_edit()
    {
        var path = Path.Combine(Path.GetTempPath(), $"agenda-conflict-{Guid.NewGuid():N}.sqlite");
        try
        {
            var catalog = (await StaticEventCatalogProvider.ForLovableReference().GetDetailsAsync("EVT-2026-042"))!;
            var schedule = new DemoAgendaSchedule(path);
            var first = DemoAgendaSchedule.Effective(catalog, [], []).Values.Skip(1).First();
            var second = DemoAgendaSchedule.Effective(catalog, [], []).Values.Skip(2).First();
            var conflicting = second with { SessionId = first.SessionId, Start = first.Start.AddMinutes(5), End = first.End.AddMinutes(10) };
            Assert.Throws<InvalidOperationException>(() => schedule.Save(catalog, [], 0, [conflicting], false, Guid.NewGuid()));
            Assert.Empty(schedule.History(catalog.Id));
        }
        finally { Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools(); if (File.Exists(path)) File.Delete(path); }
    }
}
