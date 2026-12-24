using AVSystem.Infrastructure.Events;
using Microsoft.Data.Sqlite;
using AVSystem.Infrastructure.Persistence.Local;

namespace AVSystem.Core.Tests;

public sealed class DemoPresentationWorkspaceTests
{
    [Fact]
    public async Task Review_is_authorized_and_version_scoped_without_replacing_an_explicit_default()
    {
        var root = Path.Combine(Path.GetTempPath(), $"presentation-review-{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);
        try
        {
            var catalog = (await StaticEventCatalogProvider.ForLovableReference().GetDetailsAsync("EVT-2026-042"))!;
            var slots = DemoAgendaSchedule.Effective(catalog, [], []).Values.ToArray();
            var authorized = true;
            var workspace = new DemoPresentationWorkspace(root, () => authorized);
            await workspace.InitializeAsync(catalog, slots);
            var talk = (await workspace.ReadAsync())[1];
            var presentation = Assert.Single(talk.Presentations);
            var source = Path.Combine(root, "fixture.pdf");
            await File.WriteAllTextAsync(source, "%PDF-1.4\nfirst\n%%EOF");
            await workspace.ImportAsync(talk.Id, presentation.StablePresentationId, source, "Fixture operator", "Speaker's first version");
            var first = Assert.Single(Assert.Single((await workspace.ReadAsync()).Single(t => t.Id == talk.Id).Presentations).Versions);
            var blocked = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                workspace.OpenForReviewAsync(presentation.Id, first.Id, "Fixture operator", _ => throw new Exception("Unexpected launch")));
            Assert.Contains("Antivirus clearance is required", blocked.Message);
            await Assert.ThrowsAsync<InvalidOperationException>(() => workspace.ReviewAsync(first.Id, true, "Fixture operator", ""));
            authorized = false;
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => workspace.ReviewAsync(first.Id, false, "Fixture operator", "Rejected"));
            authorized = true;
            await Assert.ThrowsAsync<InvalidOperationException>(() => workspace.ReviewAsync(first.Id, false, "Fixture operator", " "));
            var file = Directory.GetFiles(root, "*.sqlite", SearchOption.AllDirectories).Single();
            await using (var db = new LocalDbContextFactory().CreateDbContext([file]))
                await new PresentationImportReadinessService(scanner: new FixtureScanner()).CompleteScanAsync(db, Path.GetDirectoryName(file)!, first.Id);
            string? reviewCopy = null;
            try
            {
                await workspace.OpenForReviewAsync(presentation.Id, first.Id, "Fixture operator", path => reviewCopy = path);
                Assert.NotNull(reviewCopy);
                Assert.True(File.GetAttributes(reviewCopy).HasFlag(FileAttributes.ReadOnly));
                Assert.Equal(await File.ReadAllBytesAsync(source), await File.ReadAllBytesAsync(reviewCopy));
                Assert.NotEqual(source, reviewCopy);
            }
            finally
            {
                if (reviewCopy != null)
                {
                    File.SetAttributes(reviewCopy, FileAttributes.Normal);
                    File.Delete(reviewCopy);
                    Directory.Delete(Path.GetDirectoryName(reviewCopy)!);
                }
            }
            await Assert.ThrowsAsync<InvalidOperationException>(() => workspace.PromoteAsync(presentation.Id, first.Id, "Fixture operator"));
            await workspace.ReviewAsync(first.Id, true, "Fixture operator", "Reviewed in the isolated fixture");
            await workspace.PromoteAsync(presentation.Id, first.Id, "Fixture operator");
            await File.WriteAllTextAsync(source, "%PDF-1.4\nsecond\n%%EOF");
            await workspace.ImportAsync(talk.Id, presentation.StablePresentationId, source, "Fixture operator");
            var second = (await workspace.ReadAsync()).Single(t => t.Id == talk.Id).Presentations.Single().Versions.Single(v => v.Id != first.Id);
            await workspace.ReviewAsync(second.Id, false, "Fixture operator", "Wrong deck");
            var reopened = new DemoPresentationWorkspace(root, () => true);
            await reopened.InitializeAsync(catalog, slots);
            await reopened.ReadAsync();
            Assert.Equal(first.Id, reopened.ExplicitDefaults[presentation.Id]);
            Assert.Equal("Approved", reopened.ReviewStatus[first.Id]);
            Assert.Equal("Rejected", reopened.ReviewStatus[second.Id]);
            Assert.Equal("Speaker's first version", reopened.VersionNotes[first.Id]);
        }
        finally { SqliteConnection.ClearAllPools(); Directory.Delete(root, recursive: true); }
    }

    private sealed class FixtureScanner : ILocalFileScanner
    {
        public Task<FileScanResult> ScanAsync(string absolutePath, CancellationToken cancellationToken = default) =>
            Task.FromResult(new FileScanResult(true, true, "Isolated test result"));
    }
    [Fact]
    public async Task Imports_are_talk_scoped_idempotent_and_fail_closed_after_reopen()
    {
        var root = Path.Combine(Path.GetTempPath(), $"presentations-{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);
        try
        {
            var catalog = (await StaticEventCatalogProvider.ForLovableReference().GetDetailsAsync("EVT-2026-042"))!;
            var slots = DemoAgendaSchedule.Effective(catalog, [], []).Values.ToArray();
            var workspace = new DemoPresentationWorkspace(root);
            await workspace.InitializeAsync(catalog, slots);
            var talk = (await workspace.ReadAsync())[1];
            var presentation = Assert.Single(talk.Presentations);
            var source = Path.Combine(root, "demo.pdf");
            await File.WriteAllTextAsync(source, "%PDF-1.4\n% Synthetic test fixture\n%%EOF");
            Assert.Contains("approval is pending", await workspace.ImportAsync(talk.Id, presentation.StablePresentationId, source, "Demo operator"));
            Assert.Contains("already registered", await workspace.ImportAsync(talk.Id, presentation.StablePresentationId, source, "Demo operator"));
            var before = Assert.Single(Assert.Single((await workspace.ReadAsync()).Single(t => t.Id == talk.Id).Presentations).Versions);
            Assert.Equal("Valid", before.ValidationStatus);
            Assert.False(before.IsEligible);
            Assert.Equal(64, before.ChecksumSha256.Length);
            Assert.Contains("No antivirus scanner", await workspace.ValidateAsync(before.Id));
            await Assert.ThrowsAsync<InvalidOperationException>(() => workspace.PromoteAsync(presentation.Id, before.Id, "Demo operator"));
            var dayTwo = new AVSystem.Core.Events.CatalogDay("fixture-day-two", 2, catalog.Days[0].Date.AddDays(1));
            var moved = catalog.Sessions[0] with { Id = "fixture-new-session", HallId = catalog.Halls[1].Id, DayId = dayTwo.Id, Title = "Afternoon session" };
            var updated = catalog with { Days = catalog.Days.Add(dayTwo), Sessions = catalog.Sessions.Add(moved) };
            var reopened = new DemoPresentationWorkspace(root);
            await reopened.InitializeAsync(updated, slots.Select(s => s.TalkId == talk.ExternalTalkId ? s with { SessionId = moved.Id } : s));
            var reopenedTalks = await reopened.ReadAsync();
            var persisted = Assert.Single(reopenedTalks.Single(t => t.Id == talk.Id).Presentations);
            Assert.Equal(presentation.Id, persisted.Id);
            Assert.Null(persisted.DefaultVersionId);
            var version = Assert.Single(persisted.Versions);
            Assert.Equal(before.Id, version.Id);
            Assert.Equal(before.ChecksumSha256, version.ChecksumSha256);
            Assert.False(version.IsEligible);
            Assert.Equal("Pending", version.ScanStatus);
            var groups = PresentationAgendaQuery.Group(updated, reopenedTalks, "", null, null, null, null).ToArray();
            Assert.Equal(new[] { 1, 2 }, groups.Select(g => g.Day.Number));
            Assert.Equal(groups[0].Rows.Select(r => r.Talk.ScheduledStartUtc).Order(), groups[0].Rows.Select(r => r.Talk.ScheduledStartUtc));
            Assert.Contains(groups[0].Rows, r => r.Talk.TalkSpeakers.Any(s => s.Speaker.DisplayName == "Dr. Ahmed Hassan"));
            Assert.Single(PresentationAgendaQuery.Sessions(updated, moved.HallId, dayTwo.Id));
            Assert.Empty(PresentationAgendaQuery.Sessions(updated, catalog.Halls[0].Id, dayTwo.Id));
            foreach (var query in new[] { "Sarah Mitchell", "Building Resilient", "demo.pdf" })
            {
                var match = Assert.Single(PresentationAgendaQuery.Group(updated, reopenedTalks, query, ".pdf", moved.HallId, dayTwo.Id, moved.Id));
                Assert.Equal(talk.Id, Assert.Single(match.Rows).Talk.Id);
                Assert.Equal(persisted.Id, Assert.Single(match.Rows).Presentation!.Id);
                Assert.Equal(moved.HallId, match.Hall.Id);
            }
            Assert.Empty(PresentationAgendaQuery.Group(updated, reopenedTalks, "demo.pdf", ".pptx", null, null, null));
            Assert.Empty(PresentationAgendaQuery.Group(updated, reopenedTalks, "demo.pdf", null, catalog.Halls[0].Id, null, null));
            Assert.Empty(PresentationAgendaQuery.Group(updated, reopenedTalks, "demo.pdf", null, null, catalog.Days[0].Id, null));
            Assert.Empty(PresentationAgendaQuery.Group(updated, reopenedTalks, "demo.pdf", null, null, null, catalog.Sessions[0].Id));
            await File.WriteAllTextAsync(source, "not a PDF");
            await Assert.ThrowsAsync<InvalidDataException>(() => reopened.ImportAsync(talk.Id, presentation.StablePresentationId, source, "Demo operator"));
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            Directory.Delete(root, recursive: true);
        }
    }
}
