using System.Security.Cryptography;
using System.Text.Json;
using AVSystem.Core.Demo;
using AVSystem.Infrastructure.Persistence.Local;
using Microsoft.EntityFrameworkCore;

internal static class DefaultSelectionFixtures
{
    private sealed record Audit(Guid Id, string Action, string? TargetId, string Result, string? BeforeJson, string? AfterJson, DateTime OccurredAtUtc);
    private sealed record Snapshot(string UserId, string UserName, Guid DefaultId, int OriginalVersion, int FirstVersion, List<Audit> Audits);
    private static JsonDocument Manifest(string root)
    {
        var allowed = Path.GetFullPath(Path.Combine(Environment.CurrentDirectory, "testing", "speakers-functional-acceptance")) + Path.DirectorySeparatorChar;
        if (!Path.GetFullPath(root).StartsWith(allowed, StringComparison.OrdinalIgnoreCase) || !Path.GetFileName(root).StartsWith("actual-run-history-"))
            throw new InvalidOperationException("Existing isolated history fixture required.");
        return JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "historical-fixture.json")));
    }
    public static async Task Inspect(string root)
    {
        using var manifest = Manifest(root);
        await using var db = new LocalDbContextFactory().CreateDbContext([manifest.RootElement.GetProperty("Database").GetString()!]);
        var rows = await db.AuditEvents.Where(a => a.Action == "PresentationDefaultSelected").OrderByDescending(a => a.OccurredAtUtc)
            .Take(3).Select(a => new { a.Action, a.BeforeJson, a.AfterJson, a.OccurredAtUtc }).ToListAsync();
        Console.WriteLine(JsonSerializer.Serialize(rows));
    }
    public static async Task Checkpoint(string root)
    {
        using var manifest = Manifest(root);
        var path = Path.Combine(root, "default-selection-before.json");
        if (File.Exists(path)) throw new InvalidOperationException("Refusing to overwrite an existing selection checkpoint.");
        var admin = new DemoAdministrationWorkspace(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Technite", "Demo", "administration.json"));
        await admin.LoadAsync();
        if (!admin.Can("Manage presentations")) throw new Exception("Current Demo user is not authorized.");
        await using var db = new LocalDbContextFactory().CreateDbContext([manifest.RootElement.GetProperty("Database").GetString()!]);
        var pres = manifest.RootElement.GetProperty("PresentationId").GetString();
        var presentation = await db.Presentations.Include(p => p.Versions).SingleAsync(p => p.StablePresentationId == pres);
        var original = presentation.Versions.Single(v => v.Id == presentation.DefaultVersionId);
        var first = presentation.Versions.OrderByDescending(v => v.VersionNumber).First(v => v.Id != original.Id && v.IsEligible && v.ScanStatus == "Passed");
        var audits = await db.AuditEvents.Select(a => new Audit(a.Id, a.Action, a.TargetId, a.Result, a.BeforeJson, a.AfterJson, a.OccurredAtUtc)).ToListAsync();
        await File.WriteAllTextAsync(path, JsonSerializer.Serialize(new Snapshot(admin.CurrentUser.Id, admin.CurrentUser.Name, original.Id, original.VersionNumber, first.VersionNumber, audits)));
        Console.WriteLine("Captured current actor, default and append-only audit baseline without changing fixture data.");
    }
    public static async Task Verify(string root)
    {
        using var manifest = Manifest(root);
        var before = JsonSerializer.Deserialize<Snapshot>(await File.ReadAllTextAsync(Path.Combine(root, "default-selection-before.json")))!;
        await using var db = new LocalDbContextFactory().CreateDbContext([manifest.RootElement.GetProperty("Database").GetString()!]);
        var current = await db.AuditEvents.ToDictionaryAsync(a => a.Id);
        foreach (var old in before.Audits)
            if (!current.TryGetValue(old.Id, out var a) || a.Action != old.Action || a.TargetId != old.TargetId || a.Result != old.Result || a.BeforeJson != old.BeforeJson || a.AfterJson != old.AfterJson || a.OccurredAtUtc != old.OccurredAtUtc)
                throw new Exception("Existing audit history was changed.");
        var added = current.Values.Where(a => a.Action == "PresentationDefaultSelected" && before.Audits.All(b => b.Id != a.Id)).OrderBy(a => a.OccurredAtUtc).ToArray();
        if (added.Length != 2 || current.Values.Any(a => a.Action == "PresentationHumanReview" && before.Audits.All(b => b.Id != a.Id)))
            throw new Exception("Unexpected selection count or human approval change.");
        var pres = manifest.RootElement.GetProperty("PresentationId").GetString();
        var presentation = await db.Presentations.Include(p => p.Talk).SingleAsync(p => p.StablePresentationId == pres);
        Guid previous = before.DefaultId;
        for (var i = 0; i < 2; i++)
        {
            var number = i == 0 ? before.FirstVersion : before.OriginalVersion;
            var version = manifest.RootElement.GetProperty("Versions").EnumerateArray().Single(v => v.GetProperty("VersionNumber").GetInt32() == number);
            using var payload = JsonDocument.Parse(added[i].AfterJson!);
            var j = payload.RootElement;
            if (j.GetProperty("versionId").GetGuid() != version.GetProperty("Id").GetGuid() || j.GetProperty("previousVersionId").GetGuid() != previous ||
                j.GetProperty("actorId").GetString() != before.UserId || j.GetProperty("actorDisplayName").GetString() != before.UserName ||
                j.GetProperty("talkId").GetGuid() != presentation.LocalTalkId || j.GetProperty("stableTalkId").GetString() != presentation.Talk!.ExternalTalkId ||
                j.GetProperty("selectedAtUtc").GetDateTime() != added[i].OccurredAtUtc)
                throw new Exception("Incorrect selected/previous version, actor, talk or timestamp.");
            previous = j.GetProperty("versionId").GetGuid();
        }
        var selection = await db.DefaultVersionSelections.SingleAsync(s => s.LocalPresentationId == presentation.Id);
        if (presentation.DefaultVersionId != before.DefaultId || selection.LocalPresentationVersionId != before.DefaultId || selection.SelectedAtUtc != added[1].OccurredAtUtc)
            throw new Exception("Current selection and audit disagree.");
        foreach (var version in manifest.RootElement.GetProperty("Versions").EnumerateArray())
            if (!Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(version.GetProperty("File").GetString()!))).Equals(version.GetProperty("ChecksumSha256").GetString(), StringComparison.OrdinalIgnoreCase))
                throw new Exception("Immutable file changed.");
        if (await db.SyncQueue.AnyAsync()) throw new Exception("Unexpected synchronization.");
        var result = new { Selections = 2, before.UserId, before.UserName, VersionChainVerified = true, AuditHistoryPreserved = true, ReviewsUnchanged = true, HashesUnchanged = true, NoSync = true };
        await File.WriteAllTextAsync(Path.Combine(root, "default-selection-sqlite-verification.json"), JsonSerializer.Serialize(result));
        Console.WriteLine(JsonSerializer.Serialize(result));
    }
}
