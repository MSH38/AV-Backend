using System.Security.Cryptography;
using System.Text.Json;
using AVSystem.Core.Domain;
using AVSystem.Core.Events;
using AVSystem.Infrastructure.Events;
using AVSystem.Infrastructure.Persistence.Local;
using Microsoft.EntityFrameworkCore;

internal static class HistoricalFixtures
{
    private static void Guard(string root)
    {
        var allowed = Path.GetFullPath(Path.Combine(Environment.CurrentDirectory, "testing", "speakers-functional-acceptance")) + Path.DirectorySeparatorChar;
        if (!root.StartsWith(allowed, StringComparison.OrdinalIgnoreCase) || !Path.GetFileName(root).StartsWith("actual-run-history-"))
            throw new InvalidOperationException("Scanner-success fixtures may only be created in the isolated historical acceptance directory.");
    }
    public static async Task Seed(string root, CatalogEvent catalog)
    {
        Guard(root);
        var manifest = Path.Combine(root, "historical-fixture.json");
        if (File.Exists(manifest)) throw new Exception("Refusing to overwrite an existing fixture.");
        var workspace = new DemoPresentationWorkspace(Path.Combine(root, "packages"), () => true);
        await workspace.InitializeAsync(catalog, DemoAgendaSchedule.Effective(catalog, [], []).Values);
        var talk = (await workspace.ReadAsync()).Single(t => t.ExternalTalkId == "EVT-2026-042-TALK-02");
        var presentation = talk.Presentations.Single();
        for (var n = 1; n <= 3; n++)
            await workspace.ImportAsync(talk.Id, presentation.StablePresentationId, Path.Combine(root, $"historical-v{n}.pptx"),
                "ISOLATED historical acceptance operator", $"UNIQUE-CONTENT-HISTORY-V{n}; fictional deck, no production content");
        var database = Directory.GetFiles(Path.Combine(root, "packages"), "*.sqlite", SearchOption.AllDirectories).Single();
        await using (var db = new LocalDbContextFactory().CreateDbContext([database]))
            foreach (var v in (await workspace.ReadAsync()).Single(t => t.Id == talk.Id).Presentations.Single().Versions)
                await new PresentationImportReadinessService(scanner: new IsolatedScanner()).CompleteScanAsync(db, Path.GetDirectoryName(database)!, v.Id);
        var versions = (await workspace.ReadAsync()).Single(t => t.Id == talk.Id).Presentations.Single().Versions.OrderBy(v => v.VersionNumber).ToArray();
        await workspace.ReviewAsync(versions[1].Id, true, "Isolated fixture reviewer", "Explicitly approved fixture v2");
        await workspace.PromoteAsync(presentation.Id, versions[1].Id, "Isolated fixture reviewer");
        var other = (await workspace.ReadAsync()).Single(t => t.ExternalTalkId == "EVT-2026-042-TALK-03");
        var unsafeVersions = new List<object>();
        foreach (var kind in new[] { "unscanned", "rejected", "corrupt", "missing", "quarantined" })
        {
            var file = Path.Combine(root, $"unsafe-{kind}.pdf");
            await File.WriteAllTextAsync(file, $"%PDF-1.4\nISOLATED unsafe fixture {kind}\n%%EOF");
            await workspace.ImportAsync(other.Id, other.Presentations.Single().StablePresentationId, file, "ISOLATED unsafe fixture");
            var version = (await workspace.ReadAsync()).Single(t => t.Id == other.Id).Presentations.Single().Versions.MaxBy(v => v.VersionNumber)!;
            if (kind != "unscanned")
                await using (var db = new LocalDbContextFactory().CreateDbContext([database]))
                    await new PresentationImportReadinessService(scanner: new IsolatedScanner()).CompleteScanAsync(db, Path.GetDirectoryName(database)!, version.Id);
            if (kind == "rejected") await workspace.ReviewAsync(version.Id, false, "ISOLATED reviewer", "Intentionally rejected acceptance fixture");
            var original = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(database)!, version.InternalRelativePath ?? version.RelativePath));
            if (kind is "corrupt" or "missing")
            {
                File.SetAttributes(original, FileAttributes.Normal);
                if (kind == "corrupt") await File.AppendAllTextAsync(original, "INTENTIONAL FIXTURE CORRUPTION"); else File.Delete(original);
            }
            if (kind == "quarantined")
            {
                await using var db = new LocalDbContextFactory().CreateDbContext([database]);
                (await db.PresentationVersions.SingleAsync(v => v.Id == version.Id)).State = LocalFileState.Failed;
                await db.SaveChangesAsync();
            }
            unsafeVersions.Add(new { Kind = kind, version.StableVersionId, version.Id, Reason = await workspace.ReviewUnavailableReasonAsync(other.Presentations.Single().Id, version.Id) });
        }
        var result = new { EventId = catalog.Id, TalkId = talk.ExternalTalkId, PresentationId = presentation.StablePresentationId,
            SpeakerId = "EVT-2026-042-SPK-01", Database = database,
            Versions = versions.Select(v => new { v.Id, v.StableVersionId, v.VersionNumber, v.ChecksumSha256,
                File = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(database)!, v.InternalRelativePath ?? v.RelativePath)),
                Marker = $"UNIQUE-CONTENT-HISTORY-V{v.VersionNumber}" }),
            UnsafeTalkId = other.ExternalTalkId, UnsafePresentationId = other.Presentations.Single().StablePresentationId, Unsafe = unsafeVersions };
        await File.WriteAllTextAsync(manifest, JsonSerializer.Serialize(result));
        Console.WriteLine("ISOLATED ONLY: 3 safe distinguishable versions, explicit default v2, 5 unsafe fixtures; no production scanner override installed.");
    }
    public static async Task Verify(string root, CatalogEvent catalog, int expectedDefault)
    {
        Guard(root);
        using var manifest = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(root, "historical-fixture.json")));
        var workspace = new DemoPresentationWorkspace(Path.Combine(root, "packages"), () => true);
        await workspace.InitializeAsync(catalog, DemoAgendaSchedule.Effective(catalog, [], []).Values);
        var talk = (await workspace.ReadAsync()).Single(t => t.ExternalTalkId == manifest.RootElement.GetProperty("TalkId").GetString());
        var presentation = talk.Presentations.Single();
        if (presentation.Versions.Count != 3) throw new Exception("Historical versions changed.");
        var selected = presentation.Versions.Single(v => v.Id == workspace.ExplicitDefaults[presentation.Id]);
        if (selected.VersionNumber != expectedDefault) throw new Exception("Explicit default changed unexpectedly.");
        foreach (var item in manifest.RootElement.GetProperty("Versions").EnumerateArray())
        {
            var path = item.GetProperty("File").GetString()!;
            if (!Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(path))).Equals(item.GetProperty("ChecksumSha256").GetString(), StringComparison.OrdinalIgnoreCase))
                throw new Exception("Immutable original hash changed: " + path);
        }
        await using var db = new LocalDbContextFactory().CreateDbContext([manifest.RootElement.GetProperty("Database").GetString()!]);
        var versionIds = presentation.Versions.Select(v => v.Id.ToString("D")).ToArray();
        var decisions = await db.AuditEvents.CountAsync(a => a.Action == "PresentationHumanReview" && versionIds.Contains(a.TargetId!));
        if (decisions != (expectedDefault == 2 ? 1 : 2)) throw new Exception("Human approval changed outside the explicit acceptance action.");
        if (await db.SyncQueue.AnyAsync()) throw new Exception("Review opening created synchronization work.");
        var result = new { ExplicitDefault = expectedDefault, Versions = 3, ImmutableOriginalHashesUnchanged = true, NoAutomaticSync = true, HumanDecisions = decisions };
        await File.WriteAllTextAsync(Path.Combine(root, $"integrity-default-v{expectedDefault}.json"), JsonSerializer.Serialize(result));
        Console.WriteLine(JsonSerializer.Serialize(result));
    }
    private sealed class IsolatedScanner : ILocalFileScanner
    {
        public Task<FileScanResult> ScanAsync(string absolutePath, CancellationToken cancellationToken = default) =>
            Task.FromResult(new FileScanResult(true, true, "ISOLATED ACCEPTANCE ONLY: simulated scanner success; not production antivirus"));
    }
}
