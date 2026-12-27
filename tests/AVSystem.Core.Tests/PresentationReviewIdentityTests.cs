using System.Text.Json;
using AVSystem.Core.Domain;
using AVSystem.Core.Events;
using AVSystem.Infrastructure.Events;
using AVSystem.Infrastructure.Persistence.Local;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace AVSystem.Core.Tests;

public sealed class PresentationReviewIdentityTests
{
    [Fact]
    public async Task Central_demo_identity_is_snapshotted_for_new_upload_review_rejection_and_default_audits()
    {
        await using var f = await Fixture.Create();
        var admin = new AVSystem.Core.Demo.DemoAdministrationWorkspace(Path.Combine(f.Root, "admin.json"));
        await admin.LoadAsync();
        f.Operator = new(admin.CurrentUser.Id, admin.CurrentUser.Name, "Authorized Demo identity");
        var talk = (await f.Workspace.ReadAsync()).Single(t => t.Presentations.Any(p => p.Id == f.Version.LocalPresentationId));
        var source = Path.Combine(f.Root, "english-demo.pdf");
        await File.WriteAllTextAsync(source, "%PDF-1.4\n% English Demo identity fixture\n%%EOF");
        await f.Workspace.ImportAsync(talk.Id, talk.Presentations.Single().StablePresentationId, source, "Untrusted caller");
        await f.Workspace.ReviewAsync(f.Version.Id, false, "Untrusted caller", "Revise examples");
        await f.Workspace.ReviewAsync(f.Version.Id, true, "Untrusted caller", "Reviewed examples");
        await f.Workspace.PromoteAsync(f.Version.LocalPresentationId, f.Version.Id, "Untrusted caller");
        await f.Workspace.ReadAsync();
        Assert.Equal("Mahmoud Heikal", f.Workspace.ReviewDecisions[f.Version.Id].ReviewerName);
        Assert.Equal("USR-001", f.Workspace.DefaultSelections[f.Version.LocalPresentationId].UserId);
        Assert.Equal("Mahmoud Heikal", f.Workspace.DefaultSelections[f.Version.LocalPresentationId].UserName);
        Assert.Contains(f.Workspace.Uploaders.Values, u => u.Id == "USR-001" && u.DisplayName == "Mahmoud Heikal");
        await using var db = f.Open();
        var reviews = await db.AuditEvents.Where(a => a.Action == "PresentationHumanReview").ToListAsync();
        Assert.Equal(2, reviews.Count);
        Assert.All(reviews, a => Assert.Contains("Mahmoud Heikal", a.AfterJson!));
        Assert.Equal("Amir Fictional Operator", f.Workspace.Uploaders[f.Version.Id].DisplayName);
        Assert.Empty(await db.SyncQueue.ToListAsync());
    }

    [Fact]
    public async Task Default_selection_records_selector_not_reviewer_and_preserves_the_version_chain_after_restart()
    {
        await using var f = await Fixture.Create();
        var talk = (await f.Workspace.ReadAsync()).Single(t => t.Presentations.Any(p => p.Id == f.Version.LocalPresentationId));
        var source = Path.Combine(f.Root, "second.pdf");
        await File.WriteAllTextAsync(source, "%PDF-1.4\n% A distinct fictional default selection version\n%%EOF");
        await f.Workspace.ImportAsync(talk.Id, talk.Presentations.Single().StablePresentationId, source, "Uploader");
        var second = (await f.Workspace.ReadAsync()).Single(t => t.Id == talk.Id).Presentations.Single().Versions.MaxBy(v => v.VersionNumber)!;
        await using (var db = f.Open())
            await new PresentationImportReadinessService(scanner: new IsolatedScanner()).CompleteScanAsync(db, Path.GetDirectoryName(db.Database.GetDbConnection().DataSource)!, second.Id);
        await f.Workspace.ReviewAsync(f.Version.Id, true, "Reviewer", "Approved first");
        await f.Workspace.ReviewAsync(second.Id, true, "Reviewer", "Approved second");
        f.Operator = new("selector-2", "Lina Fictional Selector", "Authorized test identity");
        await f.Workspace.PromoteAsync(f.Version.LocalPresentationId, f.Version.Id, "Untrusted caller label");
        f.Operator = new("selector-3", "Omar Fictional Selector", "Authorized test identity");
        await f.Workspace.PromoteAsync(f.Version.LocalPresentationId, second.Id, "Untrusted caller label");
        var restarted = new DemoPresentationWorkspace(f.Root, () => true);
        await restarted.InitializeAsync(f.Catalog, DemoAgendaSchedule.Effective(f.Catalog, [], []).Values);
        await restarted.ReadAsync();
        var selection = restarted.DefaultSelections[f.Version.LocalPresentationId];
        Assert.Equal("selector-3", selection.UserId);
        Assert.Equal("Omar Fictional Selector", selection.UserName);
        Assert.Equal(second.Id, selection.VersionId);
        await using var check = f.Open();
        var history = await check.AuditEvents.Where(a => a.Action == "PresentationDefaultSelected").OrderBy(a => a.OccurredAtUtc).ToListAsync();
        Assert.Equal(2, history.Count);
        using var first = JsonDocument.Parse(history[0].AfterJson!);
        using var last = JsonDocument.Parse(history[1].AfterJson!);
        Assert.Equal(second.Id, first.RootElement.GetProperty("previousVersionId").GetGuid());
        Assert.Equal("selector-2", first.RootElement.GetProperty("actorId").GetString());
        Assert.Equal(f.Version.Id, last.RootElement.GetProperty("previousVersionId").GetGuid());
        Assert.Equal(talk.Id, last.RootElement.GetProperty("talkId").GetGuid());
        Assert.Equal(talk.ExternalTalkId, last.RootElement.GetProperty("stableTalkId").GetString());
        Assert.Equal(history[1].OccurredAtUtc, selection.SelectedAtUtc);
        Assert.Equal(2, await check.AuditEvents.CountAsync(a => a.Action == "PresentationHumanReview"));
        Assert.Empty(await check.SyncQueue.ToListAsync());
    }

    [Fact]
    public async Task Default_and_audit_roll_back_together_when_audit_persistence_fails()
    {
        await using var f = await Fixture.Create();
        await f.Workspace.ReviewAsync(f.Version.Id, true, "Reviewer", "Eligible");
        await using (var db = f.Open())
            await db.Database.ExecuteSqlRawAsync("CREATE TRIGGER reject_default_audit BEFORE INSERT ON AuditEvents WHEN NEW.Action='PresentationDefaultSelected' BEGIN SELECT RAISE(ABORT, 'isolated selection failure'); END;");
        await Assert.ThrowsAnyAsync<Exception>(() => f.Workspace.PromoteAsync(f.Version.LocalPresentationId, f.Version.Id, "Selector"));
        await using var check = f.Open();
        Assert.Null((await check.Presentations.SingleAsync(p => p.Id == f.Version.LocalPresentationId)).DefaultVersionId);
        Assert.Empty(await check.DefaultVersionSelections.ToListAsync());
        Assert.Equal(0, await check.AuditEvents.CountAsync(a => a.Action == "PresentationDefaultSelected"));
    }

    [Fact]
    public async Task Historical_missing_selector_stays_unknown_and_automatic_fallback_creates_no_explicit_actor()
    {
        await using var f = await Fixture.Create();
        await f.Workspace.ReadAsync();
        Assert.Empty(f.Workspace.DefaultSelections);
        await using (var db = f.Open())
        {
            db.DefaultVersionSelections.Add(new() { LocalPresentationId = f.Version.LocalPresentationId,
                LocalPresentationVersionId = f.Version.Id, SelectedBy = null, SelectionSource = "Explicit", SelectedAtUtc = DateTime.UtcNow });
            await db.SaveChangesAsync();
        }
        await f.Workspace.ReadAsync();
        Assert.Null(f.Workspace.DefaultSelections[f.Version.LocalPresentationId].UserId);
        Assert.Null(f.Workspace.DefaultSelections[f.Version.LocalPresentationId].UserName);
    }

    [Fact]
    public async Task Unauthorized_default_selection_does_not_add_an_audit_or_change_the_default()
    {
        await using var f = await Fixture.Create();
        await f.Workspace.ReviewAsync(f.Version.Id, true, "Reviewer", "Eligible");
        f.Authorized = false;
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => f.Workspace.PromoteAsync(f.Version.LocalPresentationId, f.Version.Id, "Selector"));
        await using var check = f.Open();
        Assert.Empty(await check.DefaultVersionSelections.ToListAsync());
        Assert.Equal(0, await check.AuditEvents.CountAsync(a => a.Action == "PresentationDefaultSelected"));
    }

    [Fact]
    public async Task Decisions_keep_stable_identity_name_timestamp_notes_and_append_only_history_after_restart()
    {
        await using var fixture = await Fixture.Create();
        await fixture.Workspace.ReviewAsync(fixture.Version.Id, true, "Ignored caller display", "Approval note");
        var approvedAt = DateTime.UtcNow;
        fixture.Operator = new("test-reviewer-2", "Lina Fictional Reviewer", "Authorized test identity");
        await fixture.Workspace.ReviewAsync(fixture.Version.Id, false, "Ignored caller display", "Revise the slide order");
        var restarted = new DemoPresentationWorkspace(fixture.Root, () => true);
        await restarted.InitializeAsync(fixture.Catalog, DemoAgendaSchedule.Effective(fixture.Catalog, [], []).Values);
        await restarted.ReadAsync();
        var decision = restarted.ReviewDecisions[fixture.Version.Id];
        Assert.Equal("Rejected", decision.Status);
        Assert.Equal("test-reviewer-2", decision.ReviewerId);
        Assert.Equal("Lina Fictional Reviewer", decision.ReviewerName);
        Assert.Equal("Revise the slide order", decision.Notes);
        Assert.True(decision.ReviewedAtUtc >= approvedAt.AddSeconds(-1));
        await using var db = fixture.Open();
        var records = await db.AuditEvents.Where(a => a.Action == "PresentationHumanReview").OrderBy(a => a.OccurredAtUtc).ToListAsync();
        Assert.Equal(2, records.Count);
        using var first = JsonDocument.Parse(records[0].AfterJson!);
        Assert.Equal("test-reviewer-1", first.RootElement.GetProperty("actorId").GetString());
        Assert.Equal("Amir Fictional Operator", first.RootElement.GetProperty("actorDisplayName").GetString());
        Assert.Equal("Approval note", first.RootElement.GetProperty("notes").GetString());
        Assert.Empty(await db.DefaultVersionSelections.ToListAsync());
        Assert.Empty(await db.SyncQueue.ToListAsync());
        Assert.Equal("test-reviewer-1", restarted.Uploaders[fixture.Version.Id].Id);
    }

    [Theory]
    [InlineData("unauthorized")][InlineData("missing")][InlineData("pending")]
    [InlineData("not-required")][InlineData("failed")][InlineData("active")]
    [InlineData("default")][InlineData("blank-reason")][InlineData("database-failure")]
    public async Task Failed_review_never_records_a_success(string condition)
    {
        await using var fixture = await Fixture.Create();
        if (condition == "default")
        {
            await fixture.Workspace.ReviewAsync(fixture.Version.Id, true, "Caller", "Approved");
            await fixture.Workspace.PromoteAsync(fixture.Version.LocalPresentationId, fixture.Version.Id, "Caller");
        }
        await using (var db = fixture.Open())
        {
            var version = await db.PresentationVersions.SingleAsync(v => v.Id == fixture.Version.Id);
            if (condition == "pending") version.ScanStatus = "Pending";
            if (condition == "not-required") version.ScanStatus = "NotRequired";
            if (condition == "failed") version.State = LocalFileState.Failed;
            if (condition == "active") version.State = LocalFileState.Live;
            await db.SaveChangesAsync();
            if (condition == "database-failure")
                await db.Database.ExecuteSqlRawAsync("CREATE TRIGGER reject_test_review BEFORE INSERT ON AuditEvents WHEN NEW.Action='PresentationHumanReview' BEGIN SELECT RAISE(ABORT, 'isolated failure fixture'); END;");
        }
        fixture.Authorized = condition != "unauthorized";
        var id = condition == "missing" ? Guid.NewGuid() : fixture.Version.Id;
        var approve = condition is not ("default" or "blank-reason");
        await Assert.ThrowsAnyAsync<Exception>(() => fixture.Workspace.ReviewAsync(id, approve, "Caller", condition == "blank-reason" ? " " : "Reason"));
        await using var check = fixture.Open();
        Assert.Equal(condition == "default" ? 1 : 0, await check.AuditEvents.CountAsync(a => a.Action == "PresentationHumanReview"));
        Assert.Empty(await check.SyncQueue.ToListAsync());
    }

    private sealed class Fixture : IAsyncDisposable
    {
        public string Root { get; } = Path.Combine(Path.GetTempPath(), "review-identities-" + Guid.NewGuid().ToString("N"));
        public bool Authorized { get; set; } = true;
        public PresentationOperatorIdentity Operator { get; set; } = new("test-reviewer-1", "Amir Fictional Operator", "Authorized test identity");
        public CatalogEvent Catalog { get; private set; } = null!;
        public DemoPresentationWorkspace Workspace { get; private set; } = null!;
        public LocalPresentationVersion Version { get; private set; } = null!;
        private string database = "";
        public LocalDbContext Open() => new LocalDbContextFactory().CreateDbContext([database]);
        public static async Task<Fixture> Create()
        {
            var f = new Fixture();
            Directory.CreateDirectory(f.Root);
            f.Catalog = (await StaticEventCatalogProvider.ForLovableReference().GetDetailsAsync("EVT-2026-042"))!;
            f.Workspace = new(f.Root, () => f.Authorized, () => f.Operator);
            await f.Workspace.InitializeAsync(f.Catalog, DemoAgendaSchedule.Effective(f.Catalog, [], []).Values);
            var talk = (await f.Workspace.ReadAsync()).First();
            var source = Path.Combine(f.Root, "fictional.pdf");
            await File.WriteAllTextAsync(source, "%PDF-1.4\n% Fictional review identity test\n%%EOF");
            await f.Workspace.ImportAsync(talk.Id, talk.Presentations.Single().StablePresentationId, source, "Legacy raw source");
            f.Version = (await f.Workspace.ReadAsync()).Single(t => t.Id == talk.Id).Presentations.Single().Versions.Single();
            f.database = Directory.GetFiles(f.Root, "*.sqlite", SearchOption.AllDirectories).Single();
            await using var db = f.Open();
            await new PresentationImportReadinessService(scanner: new IsolatedScanner()).CompleteScanAsync(db, Path.GetDirectoryName(f.database)!, f.Version.Id);
            return f;
        }
        public ValueTask DisposeAsync()
        {
            SqliteConnection.ClearAllPools();
            Directory.Delete(Root, true);
            return ValueTask.CompletedTask;
        }
    }
    private sealed class IsolatedScanner : ILocalFileScanner
    {
        public Task<FileScanResult> ScanAsync(string path, CancellationToken cancellationToken = default) =>
            Task.FromResult(new FileScanResult(true, true, "Isolated unit-test scanner fixture only"));
    }
}
