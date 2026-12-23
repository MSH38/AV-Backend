using AVSystem.Core.Events;
using AVSystem.Infrastructure.Events;
using Microsoft.Data.Sqlite;

namespace AVSystem.Core.Tests;

public sealed class AgendaInsertionTests
{
    [Theory]
    [InlineData(AgendaPositionKind.Beginning, -1, "09:45", 0)]
    [InlineData(AgendaPositionKind.AfterTalk, 3, "11:20", 4)]
    [InlineData(AgendaPositionKind.End, -1, "11:55", 5)]
    public async Task Available_position_adds_only_the_new_talk(AgendaPositionKind kind, int anchor, string time, int expectedIndex)
    {
        using var fixture = await Fixture.Create();
        var position = new AgendaPosition(kind, anchor < 0 ? null : fixture.Talks[anchor].TalkId);
        var start = AgendaInsertionPlanner.Suggest(fixture.Catalog.Sessions[0], fixture.Talks, position);
        Assert.Equal(TimeOnly.Parse(time), start);
        var proposed = fixture.TalkAt(time, 5);
        var plan = new AgendaInsertion(position, AgendaTiming.AvailableSlot);
        Assert.Equal(proposed, Assert.Single(fixture.Preview(proposed, plan)));
        Assert.Empty(fixture.Schedule.History(fixture.Catalog.Id)); // Preview/cancel does not write.
        fixture.Save(proposed, plan);
        Assert.Empty(new AgendaMetadataOutbox(fixture.Path).ReadPending());
        Assert.Equal(proposed.TalkId, fixture.Reopen()[expectedIndex].TalkId);
    }

    [Fact]
    public async Task Confirmed_shift_preserves_metadata_and_queues_one_correlated_operation()
    {
        using var fixture = await Fixture.Create();
        var proposed = fixture.TalkAt("10:20", 5);
        var plan = new AgendaInsertion(new(AgendaPositionKind.AfterTalk, fixture.Talks[0].TalkId), AgendaTiming.ShiftFollowing);
        var changes = fixture.Preview(proposed, plan);
        Assert.Equal(4, changes.Count);
        Assert.Equal(new TimeOnly(10, 25), changes[1].Start);
        Assert.Equal(new TimeOnly(11, 25), changes[^1].End);
        foreach (var changed in changes.Skip(1))
        {
            var original = fixture.Slots[changed.TalkId];
            Assert.Equal(original, changed with { Start = original.Start, End = original.End });
        }
        Assert.Throws<InvalidOperationException>(() => fixture.Save(proposed, plan, true));
        Assert.Empty(fixture.Schedule.History(fixture.Catalog.Id));
        var operation = fixture.Save(proposed, plan with { Confirmed = true }, true);
        var edits = fixture.Schedule.History(fixture.Catalog.Id);
        Assert.Equal(4, edits.Count);
        Assert.All(edits, e => Assert.Equal(operation, e.Operation));
        var pending = Assert.Single(new AgendaMetadataOutbox(fixture.Path).ReadPending());
        Assert.Equal(operation, pending.OperationId);
        Assert.Equal("DemoPending", pending.State);
        var saved = fixture.Reopen();
        Assert.Equal(proposed.TalkId, saved[1].TalkId);
        Assert.Equal(fixture.Talks[1].TalkId, saved[2].TalkId);
        Assert.Equal(fixture.Talks[^1].Start, saved[^1].Start); // Gap absorbed the displacement.
        Assert.Equal(fixture.Talks[^1].End, saved[^1].End);
        Assert.All(fixture.Catalog.Talks, talk => Assert.NotEmpty(talk.Presentations));
    }

    [Fact]
    public async Task Rejects_other_hall_co_speaker_conflicts_and_subsequent_session_windows()
    {
        using var fixture = await Fixture.Create();
        var original = fixture.Catalog.Sessions[0];
        var otherHall = original with { Id = "parallel", HallId = fixture.Catalog.Halls[1].Id };
        var later = original with { Id = "later", Start = new(12, 0), End = new(13, 0) };
        var catalog = fixture.Catalog with { Sessions = [original, otherHall, later] };
        var proposed = fixture.TalkAt("11:55", 10);
        var plan = new AgendaInsertion(new(AgendaPositionKind.End), AgendaTiming.Manual);
        Assert.Contains("another session", Assert.Throws<InvalidOperationException>(
            () => DemoAgendaSchedule.PreviewInsertion(catalog, fixture.Slots, proposed, plan, _ => true)).Message);
        var secondSpeaker = fixture.Catalog.Speakers[0];
        fixture.Slots.Add("parallel-talk", proposed with { TalkId = "parallel-talk", SessionId = otherHall.Id,
            Speakers = [secondSpeaker, proposed.Speakers[0]] });
        var withoutLater = catalog with { Sessions = [original, otherHall] };
        Assert.Contains("speaker conflict", Assert.Throws<InvalidOperationException>(
            () => DemoAgendaSchedule.PreviewInsertion(withoutLater, fixture.Slots, proposed, plan, _ => true)).Message);
    }

    [Fact]
    public async Task Rejects_live_or_denied_shift_and_invalid_time_without_persisting()
    {
        using var fixture = await Fixture.Create();
        var beginning = new AgendaInsertion(new(AgendaPositionKind.Beginning), AgendaTiming.ShiftFollowing, true);
        Assert.Throws<InvalidOperationException>(() => fixture.Save(fixture.TalkAt("09:45", 20), beginning));
        var after = beginning with { Position = new(AgendaPositionKind.AfterTalk, fixture.Talks[0].TalkId) };
        Assert.Throws<InvalidOperationException>(() => fixture.Save(fixture.TalkAt("10:20", 5), after, mayShift: _ => false));
        Assert.Throws<InvalidOperationException>(() => fixture.Save(fixture.TalkAt("10:20", 5), after with { Timing = AgendaTiming.AvailableSlot }));
        var manual = after with { Timing = AgendaTiming.Manual };
        Assert.Throws<InvalidOperationException>(() => fixture.Save(fixture.TalkAt("09:40", 5), manual));
        Assert.Throws<InvalidOperationException>(() => fixture.Save(fixture.TalkAt("14:55", 10), manual));
        Assert.Throws<InvalidOperationException>(() => fixture.Save(fixture.TalkAt("10:30", 5), manual));
        Assert.Empty(fixture.Schedule.History(fixture.Catalog.Id));
    }

    [Fact]
    public async Task Storage_error_rolls_back_new_talk_shifts_and_online_intent()
    {
        using var fixture = await Fixture.Create();
        Assert.Empty(fixture.Schedule.History(fixture.Catalog.Id));
        using (var db = new SqliteConnection($"Data Source={fixture.Path}"))
        {
            db.Open();
            using var cmd = db.CreateCommand();
            cmd.CommandText = """
                CREATE TRIGGER abort_shift BEFORE INSERT ON DemoAgendaEdits
                WHEN NEW.BeforeSlot IS NOT NULL BEGIN SELECT RAISE(ABORT, 'test storage failure'); END;
                """;
            cmd.ExecuteNonQuery();
        }
        var plan = new AgendaInsertion(new(AgendaPositionKind.AfterTalk, fixture.Talks[0].TalkId), AgendaTiming.ShiftFollowing, true);
        Assert.Throws<SqliteException>(() => fixture.Save(fixture.TalkAt("10:20", 5), plan, true));
        Assert.Empty(fixture.Schedule.History(fixture.Catalog.Id));
        Assert.Empty(new AgendaMetadataOutbox(fixture.Path).ReadPending());
    }

    private sealed class Fixture(CatalogEvent catalog) : IDisposable
    {
        public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"agenda-insert-{Guid.NewGuid():N}.sqlite");
        public CatalogEvent Catalog { get; } = catalog;
        public DemoAgendaSchedule Schedule => new(Path);
        public Dictionary<string, AgendaSlot> Slots { get; } = DemoAgendaSchedule.Effective(catalog, [], []);
        public AgendaSlot[] Talks => AgendaInsertionPlanner.InSession(Slots.Values, Catalog.Sessions[0].Id);
        private readonly CatalogSpeaker speaker = new("LOCAL-SPK-INSERT", "Insertion test speaker", "Engineer");
        public static async Task<Fixture> Create() => new((await StaticEventCatalogProvider.ForLovableReference().GetDetailsAsync("EVT-2026-042"))!);
        public AgendaSlot TalkAt(string time, int length)
        {
            var start = TimeOnly.Parse(time);
            return new("LOCAL-TALK-INSERT", "Insertion test", Catalog.Sessions[0].Id, start, start.AddMinutes(length), [speaker], "");
        }
        public IReadOnlyList<AgendaSlot> Preview(AgendaSlot talk, AgendaInsertion plan) =>
            DemoAgendaSchedule.PreviewInsertion(Catalog, Slots, talk, plan, _ => true);
        public Guid Save(AgendaSlot talk, AgendaInsertion plan, bool online = false, Func<AgendaSlot, bool>? mayShift = null)
        {
            var operation = Guid.NewGuid();
            Schedule.AddSpeaker(Catalog, [], 0, talk.SessionId, null, talk, speaker, true, online, operation, plan, mayShift ?? (_ => true));
            return operation;
        }
        public AgendaSlot[] Reopen() => AgendaInsertionPlanner.InSession(
            DemoAgendaSchedule.Effective(Catalog, [], Schedule.History(Catalog.Id)).Values, Catalog.Sessions[0].Id);
        public void Dispose() { SqliteConnection.ClearAllPools(); File.Delete(Path); }
    }
}
