using AVSystem.Core.Events;
using AVSystem.Infrastructure.Events;

namespace AVSystem.Core.Tests;

public sealed class EventCatalogTests
{
    private readonly StaticEventCatalogProvider provider = new();

    [Fact]
    public async Task Lovable_reference_fixture_matches_the_approved_event_shell_data()
    {
        var events = await StaticEventCatalogProvider.ForLovableReference().GetEventsAsync(new());
        Assert.Equal(new[] { "EVT-2026-042", "EVT-2026-043", "EVT-2026-044", "EVT-2026-039" }, events.Select(x => x.Id));
        var active = events[0];
        Assert.Equal("Egypt Innovation Summit 2026", active.Name);
        Assert.Equal("The Nile Ritz-Carlton, Cairo", active.Location);
        Assert.Equal(new[] { "Grand Ballroom", "Hall B", "Hall C" }, active.Halls.Select(x => x.Name));
        Assert.Equal(new[] { "Dr. Ahmed Hassan", "Sarah Mitchell", "Omar El-Sayed", "Dr. Layla Mahmoud", "James Wilson" }, active.Speakers.Select(x => x.Name));
        Assert.Contains(active.Talks, x => x.Title == "The Future of Digital Transformation in Egypt");
        Assert.All(active.Talks, talk => Assert.Contains(active.Sessions, session => session.Id == talk.SessionId));
    }
    [Fact] public async Task Rich_fictional_fixture_covers_phase3_metadata_and_all_participants()
    {
        var events = await provider.GetEventsAsync(new());
        Assert.Equal(16, events.Sum(e => e.Speakers.Length));
        foreach (var e in events)
        {
            Assert.All(e.Speakers, s => Assert.DoesNotMatch(@"\p{IsArabic}", $"{s.Name} {s.Title} {s.Affiliation} {s.Specialty}"));
            Assert.Contains(e.Speakers, s => s.Title != null && s.Affiliation != null && s.Specialty != null);
            Assert.Contains(e.Speakers, s => s.Title == null && s.Affiliation == null && s.Specialty == null);
            Assert.Contains(e.Speakers, s => s.Name.Length > 40);
            Assert.All(e.Sessions, session =>
            {
                Assert.NotEmpty(session.ChairpersonIds); Assert.NotEmpty(session.ModeratorIds);
                Assert.All(session.ChairpersonIds.Concat(session.ModeratorIds), id => Assert.Contains(e.Speakers, s => s.Id == id));
            });
            Assert.Contains(e.Talks, t => t.SpeakerIds.Count() > 1);
            Assert.All(e.Talks, t =>
            {
                Assert.InRange(t.DurationMinutes, 15, 30);
                Assert.All(t.SpeakerIds, id => Assert.Contains(e.Speakers, s => s.Id == id));
            });
            Assert.Contains(e.Speakers, s => e.Talks.Where(t => t.SpeakerIds.Contains(s.Id)).Select(t => t.SessionId).Distinct().Count() > 1);
        }
        Assert.Contains(events.SelectMany(e => e.Talks), t => t.Title.Length > 100);
    }

    [Fact] public async Task Co_speaker_can_be_selected_and_published_without_leaking_other_participants()
    {
        var e = (await provider.GetEventAsync("TEST-EVT-001"))!;
        var talk = e.Talks.First(t => t.SpeakerIds.Count() > 1);
        var id = talk.AdditionalSpeakerIds[0];
        var c = new AVSystem.Core.Speakers.SpeakerContent();
        c.Select(e, talk, id); c.Publish(); c.Heartbeat();
        var published = c.Read().Speaker;
        Assert.Equal(e.Speakers.Single(s => s.Id == id).Name, published!.Name);
        Assert.Equal(talk.Title, published.Lecture);
        c.Select(e, e.Talks[0], e.Speakers[7].Id);
        Assert.Null(c.Selected); Assert.Equal(published, c.Read().Speaker);
        c.Clear(); Assert.Null(c.Read().Speaker);
    }
    [Fact] public async Task Exactly_two_fictional_events_have_expected_metadata()
    {
        var all = await provider.GetEventsAsync(new());
        Assert.Equal(new[] { "TEST-EVT-001", "TEST-EVT-002" }, all.Select(e => e.Id));
        Assert.Equal(new DateOnly(2027, 3, 15), all[0].StartDate);
        Assert.Equal(new DateOnly(2027, 3, 17), all[0].EndDate);
        Assert.Equal(new DateOnly(2027, 5, 20), all[1].StartDate);
        Assert.Equal(new DateOnly(2027, 5, 21), all[1].EndDate);
        Assert.Equal(new[] { 3, 2 }, all.Select(e => e.Duration));
        Assert.All(all, e => { Assert.Equal("Africa/Cairo", e.Timezone); Assert.Equal("Upcoming", e.Status); Assert.Equal(e.Duration, e.Days.Length); });
    }
    [Fact] public async Task All_identities_are_unique_stable_and_relationships_resolve()
    {
        var all = await provider.GetEventsAsync(new());
        string[] Ids(IEnumerable<CatalogEvent> es) => es.SelectMany(e => new[] { e.Id }.Concat(e.Days.Select(x => x.Id))
            .Concat(e.Halls.Select(x => x.Id)).Concat(e.Sessions.Select(x => x.Id)).Concat(e.Speakers.Select(x => x.Id))
            .Concat(e.Talks.Select(x => x.Id)).Concat(e.Talks.SelectMany(t => t.Presentations.SelectMany(p => new[] { p.Id }.Concat(p.Versions.Select(v => v.Id)))))).ToArray();
        var ids = Ids(all); Assert.Equal(ids.Length, ids.Distinct().Count());
        await provider.RefreshAsync(); Assert.Equal(ids, Ids(await new StaticEventCatalogProvider().GetEventsAsync(new())));
        Assert.Equal(ids, Ids(await provider.GetEventsAsync(new())));
        Assert.All(all, e => {
            Assert.All(e.Sessions, s => { Assert.Contains(e.Days, d => d.Id == s.DayId); Assert.Contains(e.Halls, h => h.Id == s.HallId); });
            Assert.All(e.Talks, t => { Assert.Contains(e.Sessions, s => s.Id == t.SessionId); Assert.Contains(e.Speakers, s => s.Id == t.SpeakerId); });
            Assert.All(e.Days, d => Assert.True(e.Talks.Count(t => e.Sessions.Single(s => s.Id == t.SessionId).DayId == d.Id) >= 3));
        });
    }
    [Theory]
    [InlineData("medical", null, 1)] [InlineData("test-evt-002", null, 1)]
    [InlineData("", "Upcoming", 2)] [InlineData("", "Completed", 0)] [InlineData("no-such-event", null, 0)]
    public async Task Search_and_status_filter(string term, string? status, int count) =>
        Assert.Equal(count, (await provider.GetEventsAsync(new(term, status))).Count);

    [Theory] [InlineData("TEST-EVT-001", 3)] [InlineData("TEST-EVT-002", 2)]
    public async Task Open_details_and_filter_day_hall_session_talk(string id, int days)
    {
        var w = new EventCatalogWorkspace(provider); await w.OpenAsync(id);
        Assert.Equal(id, w.ActiveEvent!.Id); Assert.Equal(days, w.ActiveEvent.Days.Length);
        var e = w.ActiveEvent; var s = e.Sessions[0];
        w.Filter(s.DayId, s.HallId); Assert.Single(w.VisibleSessions);
        w.SelectSession(s.Id); Assert.All(w.VisibleTalks, t => Assert.Equal(s.Id, t.SessionId));
        w.SelectTalk(w.VisibleTalks.First().Id); Assert.NotNull(w.SelectedTalk);
        w.Filter(e.Days[1].Id, null); Assert.Null(w.SelectedTalk); Assert.Null(w.SessionId);
        Assert.All(w.VisibleSessions, x => Assert.Equal(e.Days[1].Id, x.DayId));
    }
    [Fact] public async Task Switching_events_clears_all_dependent_context()
    {
        var w = new EventCatalogWorkspace(provider); await w.OpenAsync("TEST-EVT-001");
        var e = w.ActiveEvent!; w.Filter(e.Days[0].Id, e.Halls[0].Id); w.SelectSession(e.Sessions[0].Id); w.SelectTalk(w.VisibleTalks.First().Id);
        await w.OpenAsync("TEST-EVT-002");
        Assert.Null(w.DayId); Assert.Null(w.HallId); Assert.Null(w.SessionId); Assert.Null(w.SelectedTalk);
        Assert.All(w.VisibleTalks, t => Assert.StartsWith("TEST-EVT-002-", t.Id));
        w.SelectTalk(e.Talks[0].Id); Assert.Null(w.SelectedTalk);
        w.Filter(e.Days[0].Id, e.Halls[0].Id); Assert.Null(w.DayId); Assert.Null(w.HallId);
    }
    [Fact] public async Task Same_speaker_has_multiple_talks_and_multiple_days()
    {
        var e = (await provider.GetEventAsync("TEST-EVT-001"))!;
        var talks = e.Talks.Where(t => t.SpeakerId == e.Speakers[0].Id).ToArray();
        Assert.True(talks.Length >= 2);
        Assert.True(talks.Select(t => e.Sessions.Single(s => s.Id == t.SessionId).DayId).Distinct().Count() >= 2);
    }
    [Fact] public async Task Cardinality_includes_missing_presentations_multiple_presentations_and_empty_versions()
    {
        var e = (await provider.GetDetailsAsync("TEST-EVT-002"))!;
        Assert.Contains(e.Sessions, s => e.Talks.Where(t => t.SessionId == s.Id).All(t => t.Presentations.IsEmpty));
        Assert.Contains(e.Talks, t => t.Presentations.Length == 2);
        Assert.Contains(e.Talks.SelectMany(t => t.Presentations), p => p.Versions.IsEmpty);
    }
    [Fact] public async Task Missing_event_clears_previous_event_and_reports_not_found()
    {
        Assert.Null(await provider.GetEventAsync("missing"));
        var w = new EventCatalogWorkspace(provider); await w.OpenAsync("TEST-EVT-001"); await w.OpenAsync("missing");
        Assert.Null(w.ActiveEvent); Assert.Empty(w.VisibleTalks); Assert.Equal("Test event not found.", w.Message);
    }
    [Fact] public async Task Refresh_requeries_provider_preserving_active_event_and_search()
    {
        var spy = new CountingProvider(); var w = new EventCatalogWorkspace(spy);
        await w.OpenAsync("TEST-EVT-001"); w.Search = "002"; await w.LoadAsync(true); await w.LoadAsync(true);
        Assert.Equal(2, spy.Refreshes); Assert.Equal(2, spy.Reads); Assert.Equal(2, w.RefreshCount);
        Assert.Equal("TEST-EVT-001", w.ActiveEvent!.Id); Assert.Equal("TEST-EVT-002", Assert.Single(w.Events).Id);
        w.Search = "not-found"; await w.LoadAsync(); Assert.Empty(w.Events); Assert.Contains("No test events", w.Message);
    }
    [Theory] [InlineData(false, "Static", false)] [InlineData(true, null, false)]
    [InlineData(true, "Production", false)] [InlineData(true, "static", false)] [InlineData(true, "Static", true)]
    public void Test_mode_requires_two_explicit_opt_ins(bool compiled, string? setting, bool enabled) =>
        Assert.Equal(enabled, EventCatalogTestMode.IsEnabled(compiled, setting));

    [Fact] public async Task Catalog_requires_no_files_network_or_database_and_has_no_readiness_evidence()
    {
        // Provider has no injected infrastructure or operational state; explicit demo defaults are catalog data only.
        Assert.Empty(typeof(StaticEventCatalogProvider).GetConstructors().Single().GetParameters());
        await provider.RefreshAsync(); Assert.Equal(2, (await provider.GetEventsAsync(new())).Count);
        var presentations = (await provider.GetDetailsAsync("TEST-EVT-001"))!.Talks.SelectMany(x => x.Presentations);
        Assert.All(presentations, p => Assert.True(p.DefaultVersionId is null || p.Versions.Any(v => v.Id == p.DefaultVersionId)));
        Assert.Contains("No cloud synchronization", EventCatalogWorkspace.SafetyNotice);
        Assert.Contains("Podium readiness and transfers unavailable", EventCatalogWorkspace.SafetyNotice);
    }
    [Fact] public async Task Cancellation_is_observed()
    {
        using var c = new CancellationTokenSource(); c.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => provider.GetEventsAsync(new(), c.Token));
    }
    [Fact] public async Task Refresh_time_tracks_successful_loads_not_searches_or_failures()
    {
        var source = new CountingProvider(); var w = new EventCatalogWorkspace(source);
        Assert.Null(w.LastRefreshedAtUtc);
        var before = DateTimeOffset.UtcNow; await w.LoadAsync();
        Assert.InRange(w.LastRefreshedAtUtc!.Value, before, DateTimeOffset.UtcNow);
        var first = w.LastRefreshedAtUtc;
        w.Search = "001"; await w.LoadAsync(); Assert.Equal(first, w.LastRefreshedAtUtc);
        before = DateTimeOffset.UtcNow; await w.LoadAsync(true);
        Assert.InRange(w.LastRefreshedAtUtc!.Value, before, DateTimeOffset.UtcNow);
        var last = w.LastRefreshedAtUtc;
        source.FailReads = true; await w.LoadAsync(true); Assert.Equal(last, w.LastRefreshedAtUtc);
        var failed = new EventCatalogWorkspace(source); await failed.LoadAsync(); Assert.Null(failed.LastRefreshedAtUtc);
    }
    private sealed class CountingProvider : IEventCatalogProvider
    {
        private readonly StaticEventCatalogProvider inner = new();
        public int Reads, Refreshes;
        public bool FailReads;
        public Task<IReadOnlyList<CatalogEvent>> GetEventsAsync(CatalogQuery q, CancellationToken ct = default) { Reads++; if (FailReads) throw new InvalidOperationException("Test failure"); return inner.GetEventsAsync(q, ct); }
        public Task<CatalogEvent?> GetEventAsync(string id, CancellationToken ct = default) => inner.GetEventAsync(id, ct);
        public Task<CatalogEvent?> GetDetailsAsync(string id, CancellationToken ct = default) => inner.GetDetailsAsync(id, ct);
        public Task RefreshAsync(CancellationToken ct = default) { Refreshes++; return inner.RefreshAsync(ct); }
    }
}
