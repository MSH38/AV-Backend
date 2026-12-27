using System.Security.Cryptography;
using AVSystem.Core.Domain;
using AVSystem.Infrastructure.Events;
using AVSystem.Infrastructure.Persistence.Local;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace AVSystem.Core.Tests;

public sealed class HistoricalPresentationReviewTests
{
    [Fact]
    public async Task Exact_historical_versions_open_independently_of_approval_and_preserve_default_and_hashes()
    {
        var root = Path.Combine(Path.GetTempPath(), "historical-review-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var catalog = (await StaticEventCatalogProvider.ForLovableReference().GetDetailsAsync("EVT-2026-042"))!;
            var slots = DemoAgendaSchedule.Effective(catalog, [], []).Values;
            var authorized = true;
            var workspace = new DemoPresentationWorkspace(root, () => authorized);
            await workspace.InitializeAsync(catalog, slots);
            var talk = (await workspace.ReadAsync()).Single(t => t.ExternalTalkId == "EVT-2026-042-TALK-02");
            var presentation = talk.Presentations.Single();
            var source = Path.Combine(root, "source.pdf");
            for (var number = 1; number <= 3; number++)
            {
                await File.WriteAllTextAsync(source, $"%PDF-1.4\nDISTINCT-VERSION-{number}\n%%EOF");
                await workspace.ImportAsync(talk.Id, presentation.StablePresentationId, source, "Historical fixture operator", $"Version {number} notes");
            }
            var database = Directory.GetFiles(root, "*.sqlite", SearchOption.AllDirectories).Single();
            var versions = (await workspace.ReadAsync()).Single(t => t.Id == talk.Id).Presentations.Single().Versions.OrderBy(v => v.VersionNumber).ToArray();
            await using (var db = new LocalDbContextFactory().CreateDbContext([database]))
                foreach (var version in versions) await new PresentationImportReadinessService(scanner: new FixtureScanner()).CompleteScanAsync(db, Path.GetDirectoryName(database)!, version.Id);
            await workspace.ReviewAsync(versions[1].Id, true, "Fixture reviewer", "Approved v2");
            await workspace.PromoteAsync(presentation.Id, versions[1].Id, "Fixture reviewer");
            foreach (var version in versions)
            {
                Assert.Null(await workspace.ReviewUnavailableReasonAsync(presentation.Id, version.Id));
                string? copy = null;
                try
                {
                    await workspace.OpenForReviewAsync(presentation.Id, version.Id, "Fixture reviewer", path => copy = path);
                    Assert.Contains($"DISTINCT-VERSION-{version.VersionNumber}", await File.ReadAllTextAsync(copy!));
                    Assert.True(File.GetAttributes(copy!).HasFlag(FileAttributes.ReadOnly));
                    Assert.Equal(version.ChecksumSha256, Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(copy!))), ignoreCase: true);
                }
                finally { if (copy is not null) { File.SetAttributes(copy, FileAttributes.Normal); File.Delete(copy); Directory.Delete(Path.GetDirectoryName(copy)!); } }
            }
            await workspace.ReadAsync();
            Assert.Equal(versions[1].Id, workspace.ExplicitDefaults[presentation.Id]);
            Assert.False(workspace.ReviewStatus.ContainsKey(versions[0].Id));
            Assert.False(workspace.ReviewStatus.ContainsKey(versions[2].Id));
            authorized = false;
            Assert.Contains("not authorized", await workspace.ReviewUnavailableReasonAsync(presentation.Id, versions[0].Id));
            authorized = true;
            await workspace.ReviewAsync(versions[0].Id, true, "Fixture reviewer", "Approved historical version");
            await workspace.PromoteAsync(presentation.Id, versions[0].Id, "Fixture reviewer");
            var restarted = new DemoPresentationWorkspace(root, () => true);
            await restarted.InitializeAsync(catalog, slots);
            await restarted.ReadAsync();
            Assert.Equal(versions[0].Id, restarted.ExplicitDefaults[presentation.Id]);
            Assert.Equal(3, (await restarted.ReadAsync()).Single(t => t.Id == talk.Id).Presentations.Single().Versions.Count);
        }
        finally { SqliteConnection.ClearAllPools(); Directory.Delete(root, true); }
    }

    [Theory]
    [InlineData("rejected")][InlineData("unscanned")][InlineData("failed")][InlineData("missing")][InlineData("corrupt")][InlineData("active")]
    public async Task Unsafe_version_is_disabled_and_cannot_reach_launcher(string condition)
    {
        var root = Path.Combine(Path.GetTempPath(), "historical-block-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var catalog = (await StaticEventCatalogProvider.ForLovableReference().GetDetailsAsync("EVT-2026-042"))!;
            var workspace = new DemoPresentationWorkspace(root, () => true);
            await workspace.InitializeAsync(catalog, DemoAgendaSchedule.Effective(catalog, [], []).Values);
            var talk = (await workspace.ReadAsync()).First(); var presentation = talk.Presentations.Single();
            var source = Path.Combine(root, "source.pdf"); await File.WriteAllTextAsync(source, "%PDF-1.4\nTEST\n%%EOF");
            await workspace.ImportAsync(talk.Id, presentation.StablePresentationId, source, "Fixture");
            var version = (await workspace.ReadAsync()).Single(t => t.Id == talk.Id).Presentations.Single().Versions.Single();
            var database = Directory.GetFiles(root, "*.sqlite", SearchOption.AllDirectories).Single();
            await using (var db = new LocalDbContextFactory().CreateDbContext([database]))
            {
                if (condition != "unscanned") await new PresentationImportReadinessService(scanner: new FixtureScanner()).CompleteScanAsync(db, Path.GetDirectoryName(database)!, version.Id);
                if (condition is "failed" or "active")
                {
                    var entity = await db.PresentationVersions.SingleAsync(v => v.Id == version.Id);
                    entity.State = condition == "active" ? LocalFileState.Live : LocalFileState.Failed;
                    await db.SaveChangesAsync();
                }
            }
            if (condition == "rejected") await workspace.ReviewAsync(version.Id, false, "Fixture", "Rejected fixture");
            var original = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(database)!, version.InternalRelativePath ?? version.RelativePath));
            if (condition is "missing" or "corrupt")
            {
                File.SetAttributes(original, FileAttributes.Normal);
                if (condition == "missing") File.Delete(original); else await File.AppendAllTextAsync(original, "CORRUPTION");
            }
            Assert.NotNull(await workspace.ReviewUnavailableReasonAsync(presentation.Id, version.Id));
            var launched = false;
            await Assert.ThrowsAsync<InvalidOperationException>(() => workspace.OpenForReviewAsync(presentation.Id, version.Id, "Fixture", _ => launched = true));
            Assert.False(launched);
        }
        finally { SqliteConnection.ClearAllPools(); Directory.Delete(root, true); }
    }

    private sealed class FixtureScanner : ILocalFileScanner
    {
        public Task<FileScanResult> ScanAsync(string absolutePath, CancellationToken cancellationToken = default) =>
            Task.FromResult(new FileScanResult(true, true, "ISOLATED TEST ONLY - scanner-success fixture"));
    }
}
