using AVSystem.Core.Domain;
using AVSystem.Core.Events;
using AVSystem.Infrastructure.Events;

namespace AVSystem.Core.Tests;

public sealed class SpeakersTests
{
    private static readonly CatalogSpeaker One = new("s1", "Same Name", "Engineer");
    private static readonly CatalogSpeaker Two = new("s2", "Same Name", "Physician");
    private static readonly CatalogEvent Catalog = new("event", "Fictional conference", 2026,
        new(2026, 12, 1), new(2026, 12, 2), "UTC", "Test", "Preparing",
        [new("d1", 1, new(2026, 12, 1)), new("d2", 2, new(2026, 12, 2))],
        [new("h1", "Hall One"), new("h2", "Hall Two")],
        [new("a", "d1", "h1", "Session A"), new("b", "d2", "h2", "Session B")], [One, Two], []);
    private static AgendaSlot[] Slots() =>
    [new("t2", "Second title", "b", new(9, 0), new(9, 20), [One, Two], ""),
     new("t1", "First title", "a", new(14, 0), new(14, 20), [One], "")];
    private static CatalogSpeaker[] Directory(string search = "", string? day = null, string? hall = null, string? session = null) =>
        SpeakersQuery.Directory(Catalog, Slots(), search, day, hall, session);

    [Fact] public void Directory_has_unique_stable_speaker_ids() => Assert.Equal(2, Directory().Select(s => s.Id).Distinct().Count());
    [Fact] public void Same_speaker_has_multiple_talks() => Assert.Equal(2, SpeakersQuery.Talks(Catalog, Slots(), "s1").Length);
    [Fact] public void Same_talk_has_multiple_speakers() => Assert.Equal(new[] { "s1", "s2" }, Slots()[0].Speakers.Select(s => s.Id));
    [Fact] public void Identical_names_are_not_merged() => Assert.Equal(2, Directory("Same Name").Length);
    [Fact] public void Talks_order_by_day_before_time() => Assert.Equal(new[] { "t1", "t2" }, SpeakersQuery.Talks(Catalog, Slots(), "s1").Select(t => t.TalkId));
    [Theory]
    [InlineData("d1", null, null, 1)] [InlineData(null, "h2", null, 2)] [InlineData(null, null, "b", 2)]
    [InlineData("d1", "h2", null, 0)] [InlineData("d2", "h2", "b", 2)]
    public void Filters_combine(string? day, string? hall, string? session, int count) => Assert.Equal(count, Directory(day: day, hall: hall, session: session).Length);
    [Theory] [InlineData("same", 2)] [InlineData("Engineer", 1)] [InlineData("Second title", 2)] [InlineData("absent", 0)]
    public void Search_matches_name_profession_and_talk(string search, int count) => Assert.Equal(count, Directory(search).Length);
    [Fact] public void Dependent_sessions_follow_day_and_hall()
    {
        Assert.Equal("b", Assert.Single(SpeakersQuery.Sessions(Catalog, "d2", "h2")).Id);
        Assert.Empty(SpeakersQuery.Sessions(Catalog, "d1", "h2"));
    }
    [Fact] public void Locally_created_speaker_is_not_lost()
    {
        var extra = new CatalogSpeaker("local", "New person");
        Assert.Contains(SpeakersQuery.Directory(Catalog, Slots().Append(Slots()[0] with { TalkId = "local-talk", Speakers = [extra] }), "", null, null, null), s => s.Id == "local");
    }
    [Fact] public void Navigation_uses_id_not_identical_titles()
    {
        var slots = Slots().Select(t => t with { Title = "Identical" });
        var location = SpeakersQuery.Resolve(Catalog, slots, new("event", "t2"), (_, _) => true);
        Assert.Equal("t2", location.Talk.TalkId); Assert.Equal("d2", location.Day.Id); Assert.Equal("h2", location.Hall.Id);
    }
    [Fact] public void Rescheduled_target_resolves_current_location()
    {
        var slots = Slots().Select(t => t.TalkId == "t1" ? t with { SessionId = "b" } : t);
        Assert.Equal("b", SpeakersQuery.Resolve(Catalog, slots, new("event", "t1"), (_, _) => true).Session.Id);
    }
    [Fact] public void Unauthorized_hall_is_rejected() => Assert.Throws<UnauthorizedAccessException>(() =>
        SpeakersQuery.Resolve(Catalog, Slots(), new("event", "t2"), (_, hall) => hall == "h1"));
    [Fact] public void Wrong_event_is_rejected() => Assert.Throws<InvalidOperationException>(() =>
        SpeakersQuery.Resolve(Catalog, Slots(), new("other", "t1"), (_, _) => true));
    [Fact] public void Stale_talk_never_falls_back() => Assert.Throws<InvalidOperationException>(() =>
        SpeakersQuery.Resolve(Catalog, Slots(), new("event", "deleted"), (_, _) => true));

    private static LocalTalk Talk(string id, string scan = "Passed") => new()
    {
        ExternalTalkId = id, Presentations = [new() { StablePresentationId = "presentation-" + id,
            Versions = [new() { VersionNumber = 1, IsEligible = true, IsLocallyAvailable = true,
                ValidationStatus = "Valid", ScanStatus = scan, State = LocalFileState.Available }] }]
    };
    [Fact] public void Independent_statuses_are_not_execution_statuses()
    {
        Assert.Equal("Available", SpeakersQuery.TalkAvailability(Talk("t1"), new Dictionary<Guid, Guid>(), new Dictionary<Guid, string>()));
        Assert.Equal("Queued", SpeakersQuery.TalkAvailability(Talk("t2", "Pending"), new Dictionary<Guid, Guid>(), new Dictionary<Guid, string>()));
        Assert.Equal("Failed", SpeakersQuery.TalkAvailability(Talk("t3", "Rejected"), new Dictionary<Guid, Guid>(), new Dictionary<Guid, string>()));
    }
    [Fact] public void Aggregate_does_not_hide_missing_or_ineligible_talks()
    {
        Assert.Equal("Missing", SpeakersQuery.Availability(Slots(), [Talk("t1")], new Dictionary<Guid, Guid>(), new Dictionary<Guid, string>()));
        Assert.Equal("Queued", SpeakersQuery.Availability(Slots(), [Talk("t1"), Talk("t2", "Pending")], new Dictionary<Guid, Guid>(), new Dictionary<Guid, string>()));
    }
    [Fact] public void Missing_presentation_is_truthful() => Assert.Equal("Missing", SpeakersQuery.TalkAvailability(
        new() { ExternalTalkId = "empty" }, new Dictionary<Guid, Guid>(), new Dictionary<Guid, string>()));
    [Fact] public void Navigation_preserves_presentation_identity_and_explicit_default()
    {
        var talk = Talk("t1"); var p = talk.Presentations[0]; var first = p.Versions[0];
        p.Versions.Add(new() { VersionNumber = 2, ScanStatus = "Pending" });
        var defaults = new Dictionary<Guid, Guid> { [p.Id] = first.Id };
        var request = new TalkNavigation("event", "t1");
        _ = SpeakersQuery.Resolve(Catalog, Slots(), request, (_, _) => true);
        Assert.Same(first, SpeakersQuery.Default(p, defaults, new Dictionary<Guid, string>()));
        Assert.Equal("presentation-t1", p.StablePresentationId); Assert.Equal(first.Id, defaults[p.Id]);
        Assert.Equal("Available", SpeakersQuery.TalkAvailability(talk, defaults, new Dictionary<Guid, string>()));
    }
    [Fact] public void Rejected_default_is_not_available()
    {
        var talk = Talk("t1"); var p = talk.Presentations[0]; var v = p.Versions[0];
        Assert.Equal("Failed", SpeakersQuery.TalkAvailability(talk, new Dictionary<Guid, Guid> { [p.Id] = v.Id }, new Dictionary<Guid, string> { [v.Id] = "Rejected" }));
    }

    [Fact] public void Direct_action_respects_combined_context_before_counting_talks()
    {
        var talk = Assert.Single(SpeakersQuery.ActionTalks(Catalog, Slots(), "s1", "d2", "h2", "b", (_, _) => true));
        Assert.Equal("t2", talk.TalkId);
    }
    [Fact] public void Multiple_action_talks_require_a_choice_and_remain_chronological() =>
        Assert.Equal(new[] { "t1", "t2" }, SpeakersQuery.ActionTalks(Catalog, Slots(), "s1", null, null, null, (_, _) => true).Select(t => t.TalkId));
    [Fact] public void Unauthorized_action_talks_are_not_offered() =>
        Assert.Empty(SpeakersQuery.ActionTalks(Catalog, Slots(), "s1", null, null, null, (_, _) => false));
    [Fact] public void Direct_action_retains_stable_speaker_and_action_intent()
    {
        var request = new TalkNavigation("event", "t2", TalkNavigationAction.EditAgenda, "s2");
        var target = SpeakersQuery.Resolve(Catalog, Slots(), request, (_, _) => true);
        Assert.Equal("t2", target.Talk.TalkId); Assert.Equal("s2", request.SpeakerId);
        Assert.Equal(TalkNavigationAction.EditAgenda, request.Action);
    }
    [Fact] public void Removed_speaker_assignment_rejects_a_stale_direct_action() =>
        Assert.Throws<InvalidOperationException>(() => SpeakersQuery.Resolve(Catalog, Slots(),
            new("event", "t1", TalkNavigationAction.OpenHistory, "s2"), (_, _) => true));
}
