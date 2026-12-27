using System.Security.Cryptography;
using System.Text.Json;
using AVSystem.Core.Demo;
using AVSystem.Infrastructure.Persistence.Local;
using Microsoft.EntityFrameworkCore;

internal static class ReviewFixtures
{
    private sealed record Audit(Guid Id, string Action, string? TargetId, string Result, string? AfterJson, DateTime OccurredAtUtc);
    private sealed record Snapshot(string ReviewerId, string ReviewerName, Guid? Default, List<Audit> Audits);
    private static JsonDocument Manifest(string root)
    {
        var allowed = Path.GetFullPath(Path.Combine(Environment.CurrentDirectory, "testing", "speakers-functional-acceptance")) + Path.DirectorySeparatorChar;
        if (!Path.GetFullPath(root).StartsWith(allowed, StringComparison.OrdinalIgnoreCase) || !Path.GetFileName(root).StartsWith("actual-run-history-"))
            throw new InvalidOperationException("Existing isolated history fixture required.");
        return JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "historical-fixture.json")));
    }
    public static async Task Checkpoint(string root)
    {
        using var manifest = Manifest(root);
        var path = Path.Combine(root, "review-checkpoint.json");
        if (File.Exists(path)) throw new InvalidOperationException("Refusing to replace a prior review checkpoint.");
        var admin = new DemoAdministrationWorkspace(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Technite", "Demo", "administration.json"));
        await admin.LoadAsync();
        if (!admin.Can("Manage presentations")) throw new Exception("The selected Demo operator is not authorized.");
        await using var db = new LocalDbContextFactory().CreateDbContext([manifest.RootElement.GetProperty("Database").GetString()!]);
        var pres = manifest.RootElement.GetProperty("PresentationId").GetString();
        var presentation = await db.Presentations.SingleAsync(p => p.StablePresentationId == pres);
        var records = await db.AuditEvents.OrderBy(a => a.Id).Select(a => new Audit(a.Id, a.Action, a.TargetId, a.Result, a.AfterJson, a.OccurredAtUtc)).ToListAsync();
        await File.WriteAllTextAsync(path, JsonSerializer.Serialize(new Snapshot(admin.CurrentUser.Id, admin.CurrentUser.Name, presentation.DefaultVersionId, records)));
        Console.WriteLine("Preserved audit/default checkpoint and current authorized Demo identity; no production data changed.");
    }
    public static async Task Verify(string root)
    {
        using var manifest = Manifest(root);
        var before = JsonSerializer.Deserialize<Snapshot>(await File.ReadAllTextAsync(Path.Combine(root, "review-checkpoint.json")))!;
        await using var db = new LocalDbContextFactory().CreateDbContext([manifest.RootElement.GetProperty("Database").GetString()!]);
        var current = await db.AuditEvents.ToDictionaryAsync(a => a.Id);
        foreach (var old in before.Audits)
            if (!current.TryGetValue(old.Id, out var item) || item.Action != old.Action || item.TargetId != old.TargetId || item.Result != old.Result || item.AfterJson != old.AfterJson || item.OccurredAtUtc != old.OccurredAtUtc)
                throw new Exception("Existing audit provenance was changed.");
        var expected = new[] { (Number: 3, Status: "Approved", Note: "Slides checked for audience readability."), (Number: 2, Status: "Rejected", Note: "Please enlarge the charts before presenting.") };
        var added = current.Values.Where(a => a.Action == "PresentationHumanReview" && before.Audits.All(b => b.Id != a.Id)).ToArray();
        if (added.Length != 2) throw new Exception("Unexpected number of review decisions.");
        foreach (var e in expected)
        {
            var version = manifest.RootElement.GetProperty("Versions").EnumerateArray().Single(v => v.GetProperty("VersionNumber").GetInt32() == e.Number);
            var decision = added.Single(a => a.TargetId == version.GetProperty("Id").GetString());
            using var payload = JsonDocument.Parse(decision.AfterJson!);
            if (decision.Result != e.Status || payload.RootElement.GetProperty("actorId").GetString() != before.ReviewerId ||
                payload.RootElement.GetProperty("actorDisplayName").GetString() != before.ReviewerName || payload.RootElement.GetProperty("notes").GetString() != e.Note ||
                payload.RootElement.GetProperty("identitySource").GetString() != "Authorized Demo identity") throw new Exception("Wrong version, reviewer, decision or saved note.");
        }
        foreach (var version in manifest.RootElement.GetProperty("Versions").EnumerateArray())
            if (!Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(version.GetProperty("File").GetString()!))).Equals(version.GetProperty("ChecksumSha256").GetString(), StringComparison.OrdinalIgnoreCase))
                throw new Exception("Immutable original file changed.");
        var pres = manifest.RootElement.GetProperty("PresentationId").GetString();
        if ((await db.Presentations.SingleAsync(p => p.StablePresentationId == pres)).DefaultVersionId != before.Default || await db.SyncQueue.AnyAsync())
            throw new Exception("Review changed the default or queued synchronization.");
        var result = new { Reviews = 2, before.ReviewerId, before.ReviewerName, AuditHistoryPreserved = true, DefaultPreserved = true, ImmutableHashesPreserved = true, NoSync = true };
        await File.WriteAllTextAsync(Path.Combine(root, "review-sqlite-verification.json"), JsonSerializer.Serialize(result));
        Console.WriteLine(JsonSerializer.Serialize(result));
    }
}
