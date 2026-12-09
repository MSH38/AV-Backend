using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using AVSystem.Core.Domain;
using AVSystem.Infrastructure.Persistence.Local;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

// Independent QA caller. Never opens existing event packages. Fixtures are retained,
// and snapshots deliberately do not follow junctions. No production source changes.
var evidence = Path.GetFullPath(args.Single());
var root = Directory.CreateTempSubdirectory("technite-independent-batch1-").FullName;
var results = new List<object>();
var failed = 0;
var jsonOptions = new JsonSerializerOptions { WriteIndented = true };
foreach (var scenario in new[] {
    "source-parent", "source-absolute", "source-unc", "source-drive-relative",
    "source-contained-parent", "source-root", "version-parent", "version-absolute",
    "version-unc", "version-sibling-prefix", "version-ads", "second-version-unsafe",
    "junction-source", "junction-destination", "junction-version", "junction-root-ancestor",
    "invalid-root-volume", "invalid-root-file", "invalid-root-relative",
    "persisted-prepared", "persisted-live", "tracked-prepared", "tracked-live",
    "mixed-presentations", "unsaved-new-protected-version", "stale-persisted-live",
    "tracked-cleared-persisted-prepared", "protected-same-day",
    "day-zero", "day-negative", "day-minimum", "valid-move", "valid-noop", "valid-max-day"
})
{
    var caseRoot = Path.Combine(root, scenario);
    Directory.CreateDirectory(caseRoot);
    object? before = null, after = null;
    try
    {
        await using var f = await Fixture.Seed(caseRoot);
        var packageArg = f.Package;
        var day = 1;
        Type? expected = typeof(ArgumentException);
        var valid = scenario.StartsWith("valid-");
        switch (scenario)
        {
            case "source-parent":
                Directory.CreateDirectory(Path.Combine(caseRoot, "package-sibling"));
                File.WriteAllText(Path.Combine(caseRoot, "package-sibling", "talk.bin"), "outside sentinel");
                f.Folder.RelativePath = "../package-sibling"; break;
            case "source-absolute": f.Folder.RelativePath = f.Source; break;
            case "source-unc": f.Folder.RelativePath = @"\\qa-invalid-host\share\folder"; break;
            case "source-drive-relative": f.Folder.RelativePath = "C:folder"; break;
            case "source-contained-parent": f.Folder.RelativePath = "Days/../" + f.Relative; break;
            case "source-root": f.Folder.RelativePath = "."; break;
            case "version-parent": f.Version.RelativePath = "../package-sibling/talk.bin"; break;
            case "version-absolute": f.Version.RelativePath = Path.Combine(f.Source, "talk.bin"); break;
            case "version-unc": f.Version.RelativePath = @"\\qa-invalid-host\share\talk.bin"; break;
            case "version-sibling-prefix": f.Version.RelativePath = f.Relative + "-sibling/talk.bin"; break;
            case "version-ads": f.Version.RelativePath += ":alternate"; break;
            case "second-version-unsafe": f.AddVersion(f.Version.Presentation, "../bad.bin", LocalFileState.Available); break;
            case "junction-source":
                f.Link(Path.Combine(f.Package, "linked"), f.Outside);
                f.Folder.RelativePath = "linked"; expected = typeof(IOException); break;
            case "junction-destination":
                f.Link(Path.Combine(f.Package, "Days", "Day-01"), f.Outside);
                expected = typeof(IOException); break;
            case "junction-version":
                f.Link(Path.Combine(f.Source, "linked"), f.Outside);
                f.Version.RelativePath = f.Relative + "/linked/sentinel.bin";
                expected = typeof(IOException); break;
            case "junction-root-ancestor":
                f.Link(Path.Combine(caseRoot, "alias"), caseRoot);
                packageArg = Path.Combine(caseRoot, "alias", "package");
                expected = typeof(IOException); break;
            case "invalid-root-volume": packageArg = Path.GetPathRoot(f.Package)!; break;
            case "invalid-root-file": packageArg = Path.Combine(f.Source, "talk.bin"); expected = typeof(DirectoryNotFoundException); break;
            case "invalid-root-relative": packageArg = "package"; break;
            case "persisted-prepared": f.Version.State = LocalFileState.Prepared; break;
            case "persisted-live": f.Version.State = LocalFileState.Live; break;
            case "mixed-presentations":
                var p = new LocalPresentation { LocalEventId = f.Folder.LocalEventId,
                    SpeakerFolder = f.Folder, StablePresentationId = "second-presentation", Title = "Second" };
                f.Db.Add(p);
                File.WriteAllText(Path.Combine(f.Source, "second.bin"), "second presentation bytes");
                f.AddVersion(p, f.Relative + "/second.bin", LocalFileState.Prepared); break;
            case "protected-same-day": f.Version.State = LocalFileState.Live; day = 2; break;
            case "day-zero": day = 0; expected = typeof(ArgumentOutOfRangeException); break;
            case "day-negative": day = -7; expected = typeof(ArgumentOutOfRangeException); break;
            case "day-minimum": day = int.MinValue; expected = typeof(ArgumentOutOfRangeException); break;
            case "valid-noop": day = 2; break;
            case "valid-max-day": day = int.MaxValue; break;
        }
        await f.Db.SaveChangesAsync();
        if (scenario == "tracked-prepared") f.Version.State = LocalFileState.Prepared;
        if (scenario == "tracked-live") f.Version.State = LocalFileState.Live;
        if (scenario == "unsaved-new-protected-version")
            f.AddVersion(f.Version.Presentation, f.Relative + "/unpersisted.bin", LocalFileState.Live);
        if (scenario is "stale-persisted-live" or "tracked-cleared-persisted-prepared")
        {
            await using var writer = f.Context();
            var v = await writer.PresentationVersions.SingleAsync();
            v.State = scenario == "stale-persisted-live" ? LocalFileState.Live : LocalFileState.Prepared;
            await writer.SaveChangesAsync();
            f.Version.State = LocalFileState.Available;
        }
        if (scenario.Contains("prepared") || scenario.Contains("live") || scenario is "mixed-presentations" or "unsaved-new-protected-version" or "protected-same-day")
            expected = typeof(InvalidOperationException);

        before = f.Snapshot();
        Exception? rejection = null;
        try { await new DoctorFolderMoveService().MoveAsync(f.Db, packageArg, f.Folder.Id, day); }
        catch (Exception error) { rejection = error; }
        after = f.Snapshot();
        var unchanged = JsonSerializer.Serialize(before) == JsonSerializer.Serialize(after);
        bool passed;
        string detail;
        if (!valid)
        {
            passed = rejection is not null && expected!.IsInstanceOfType(rejection) && unchanged;
            detail = $"Expected {expected!.Name}; observed {rejection?.GetType().Name ?? "no rejection"}; unchanged={unchanged}";
        }
        else
        {
            await using var reader = f.Context(readOnly: true);
            var version = await reader.PresentationVersions.SingleAsync();
            var folder = await reader.SpeakerFolders.SingleAsync();
            var destination = Path.Combine(f.Package, version.RelativePath);
            passed = rejection is null && folder.DayNumber == day && version.Id == f.Version.Id
                && version.StableVersionId == "independent-version" && version.LocalPresentationId == f.Version.LocalPresentationId
                && File.Exists(destination) && Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(destination))) == f.PayloadHash
                && (day == 2 ? unchanged : !Directory.Exists(f.Source));
            detail = $"Move/no-op accepted={rejection is null}; bytes/identity/day verified={passed}; day={day}";
        }
        File.WriteAllText(Path.Combine(evidence, scenario + ".json"), JsonSerializer.Serialize(new { scenario, caseRoot, day, packageArg, passed, detail, rejection = rejection?.ToString(), before, after }, jsonOptions));
        results.Add(new { scenario, passed, unchanged, detail });
        if (!passed) failed++;
        Console.WriteLine($"{(passed ? "PASS" : "FAIL")} {scenario}: {detail}");
    }
    catch (Exception error)
    {
        failed++;
        results.Add(new { scenario, passed = false, harnessError = error.ToString() });
        Console.WriteLine($"HARNESS ERROR {scenario}: {error}");
    }
}
File.WriteAllText(Path.Combine(evidence, "independent-results.json"), JsonSerializer.Serialize(new { utc = DateTimeOffset.UtcNow, fixtureRoot = root, total = results.Count, failed, results }, jsonOptions));
return failed == 0 ? 0 : 1;

sealed class Fixture : IAsyncDisposable
{
    public required string Root { get; init; }
    public string Package => Path.Combine(Root, "package");
    public string Outside => Path.Combine(Root, "outside");
    public string Relative => "Days/Day-02/Doctor-independent-independent-speaker";
    public string Source => Path.Combine(Package, Relative);
    public string DbPath => Path.Combine(Package, "qa.sqlite");
    public required LocalDbContext Db { get; init; }
    public required LocalSpeakerFolder Folder { get; init; }
    public required LocalPresentationVersion Version { get; init; }
    public required string PayloadHash { get; init; }
    public LocalDbContext Context(bool readOnly = false) => new(new DbContextOptionsBuilder<LocalDbContext>()
        .UseSqlite($"Data Source={DbPath};Pooling=False;Mode={(readOnly ? "ReadOnly" : "ReadWrite")}").Options);

    public static async Task<Fixture> Seed(string root)
    {
        var package = Path.Combine(root, "package");
        var relative = "Days/Day-02/Doctor-independent-independent-speaker";
        Directory.CreateDirectory(Path.Combine(package, relative));
        Directory.CreateDirectory(Path.Combine(root, "outside"));
        File.WriteAllText(Path.Combine(root, "outside", "sentinel.bin"), "independent outside sentinel");
        var payload = Enumerable.Range(0, 1024).Select(i => (byte)(i % 251)).ToArray();
        File.WriteAllBytes(Path.Combine(package, relative, "talk.bin"), payload);
        var hash = Convert.ToHexString(SHA256.HashData(payload));
        var db = new LocalDbContext(new DbContextOptionsBuilder<LocalDbContext>().UseSqlite($"Data Source={Path.Combine(package, "qa.sqlite")};Pooling=False").Options);
        await db.Database.EnsureCreatedAsync();
        var ev = new LocalEvent { ExternalEventId = "independent-event", EventName = "QA fixture", EventYear = 2026, PackageName = "package" };
        var folder = new LocalSpeakerFolder { LocalEvent = ev, StableSpeakerId = "independent", DisplayName = "Independent Speaker", DayNumber = 2, RelativePath = relative };
        var p = new LocalPresentation { LocalEvent = ev, SpeakerFolder = folder, StablePresentationId = "independent-presentation", Title = "QA only" };
        var v = new LocalPresentationVersion { Presentation = p, StableVersionId = "independent-version", VersionNumber = 1, RelativePath = relative + "/talk.bin", R2ObjectKey = "qa-only", ChecksumSha256 = hash, FileSizeBytes = payload.Length, State = LocalFileState.Available };
        db.AddRange(ev, folder, p, v,
            new LocalAgendaItem { LocalEvent = ev, SpeakerFolder = folder, ExternalAgendaItemId = "qa-agenda", DayNumber = 2, Title = "QA" },
            new LocalAuditEvent { LocalEvent = ev, Action = "fixture-only", Result = "seed" },
            new LocalSyncQueueItem { LocalEvent = ev, Operation = "fixture-only", EntityType = "QA", EntityId = "qa-only" });
        await db.SaveChangesAsync();
        return new Fixture { Root = root, Db = db, Folder = folder, Version = v, PayloadHash = hash };
    }

    public void AddVersion(LocalPresentation p, string path, LocalFileState state) => Db.Add(new LocalPresentationVersion {
        Presentation = p, StableVersionId = Guid.NewGuid().ToString(), VersionNumber = 2,
        RelativePath = path, R2ObjectKey = "qa-only", ChecksumSha256 = PayloadHash, State = state });

    public object Snapshot()
    {
        var tables = new SortedDictionary<string, List<object?[]>>(StringComparer.Ordinal);
        using (var connection = new SqliteConnection($"Data Source={DbPath};Mode=ReadOnly;Pooling=False"))
        {
            connection.Open();
            foreach (var name in new[] { "Events", "SpeakerFolders", "Presentations", "PresentationVersions", "AgendaItems", "AuditEvents", "SyncQueue" })
            {
                using var cmd = connection.CreateCommand();
                cmd.CommandText = $"SELECT * FROM \"{name}\" ORDER BY Id";
                using var reader = cmd.ExecuteReader();
                var rows = new List<object?[]>();
                while (reader.Read()) rows.Add(Enumerable.Range(0, reader.FieldCount).Select(i => reader.IsDBNull(i) ? null : reader.GetValue(i)).ToArray());
                tables[name] = rows;
            }
        }
        var entries = new SortedDictionary<string, string>(StringComparer.Ordinal);
        void Scan(string dir)
        {
            foreach (var path in Directory.EnumerateFileSystemEntries(dir))
            {
                var attributes = File.GetAttributes(path);
                var key = Path.GetRelativePath(Root, path);
                if (attributes.HasFlag(FileAttributes.ReparsePoint)) entries[key] = "REPARSE:" + new DirectoryInfo(path).LinkTarget;
                else if (attributes.HasFlag(FileAttributes.Directory)) { entries[key] = "DIRECTORY"; Scan(path); }
                else entries[key] = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));
            }
        }
        Scan(Root);
        var tracked = Db.ChangeTracker.Entries().OrderBy(e => e.Metadata.Name).ThenBy(e => e.Property("Id").CurrentValue!.ToString())
            .Select(e => new { Type = e.Metadata.Name, State = e.State.ToString(), Values = e.Properties.OrderBy(p => p.Metadata.Name)
                .Select(p => new { Name = p.Metadata.Name, p.CurrentValue, p.OriginalValue, p.IsModified }).ToArray() }).ToArray();
        return new { tables, entries, tracked };
    }

    public void Link(string link, string target)
    {
        foreach (var path in new[] { link, target })
            if (!Path.GetFullPath(path).StartsWith(Root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) && path != Root)
                throw new InvalidOperationException("QA link escaped fixture");
        Directory.CreateDirectory(Path.GetDirectoryName(link)!);
        var start = new ProcessStartInfo("cmd.exe") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var arg in new[] { "/c", "mklink", "/J", link, target }) start.ArgumentList.Add(arg);
        using var process = Process.Start(start)!;
        var output = process.StandardOutput.ReadToEnd() + process.StandardError.ReadToEnd();
        process.WaitForExit();
        if (process.ExitCode != 0 || !File.GetAttributes(link).HasFlag(FileAttributes.ReparsePoint)) throw new IOException(output);
    }
    public ValueTask DisposeAsync() => Db.DisposeAsync();
}
