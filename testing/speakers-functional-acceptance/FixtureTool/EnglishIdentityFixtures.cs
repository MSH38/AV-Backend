using System.Security.Cryptography;
using System.Text.Json;
using AVSystem.Infrastructure.Persistence.Local;
using Microsoft.EntityFrameworkCore;

internal static class EnglishIdentityFixtures
{
    private sealed record Snapshot(Dictionary<Guid, string> Audits, Dictionary<string, string> Hashes, Dictionary<Guid, Guid?> Defaults, string Relationships);
    public static async Task Run(string root, bool checkpoint)
    {
        var allowed = Path.GetFullPath(Path.Combine(Environment.CurrentDirectory, "testing", "speakers-functional-acceptance")) + Path.DirectorySeparatorChar;
        if (!root.StartsWith(allowed, StringComparison.OrdinalIgnoreCase) || !Path.GetFileName(root).StartsWith("actual-run-history-")) throw new Exception("Isolated history fixture required");
        using var manifest = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(root, "historical-fixture.json")));
        await using var db = new LocalDbContextFactory().CreateDbContext([manifest.RootElement.GetProperty("Database").GetString()!]);
        var audits = (await db.AuditEvents.AsNoTracking().ToListAsync()).ToDictionary(a => a.Id, a => JsonSerializer.Serialize(a));
        var hashes = new Dictionary<string, string>();
        foreach (var v in manifest.RootElement.GetProperty("Versions").EnumerateArray())
        {
            var file = v.GetProperty("File").GetString()!;
            hashes.Add(file, Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(file))));
        }
        var defaults = await db.Presentations.ToDictionaryAsync(p => p.Id, p => p.DefaultVersionId);
        var relations = JsonSerializer.Serialize(new { Talks = await db.Talks.AsNoTracking().OrderBy(t => t.Id).Select(t => new { t.Id, t.ExternalTalkId }).ToListAsync(),
            People = await db.Speakers.AsNoTracking().OrderBy(s => s.Id).Select(s => new { s.Id, s.ExternalSpeakerId }).ToListAsync(),
            Versions = await db.PresentationVersions.AsNoTracking().OrderBy(v => v.Id).Select(v => new { v.Id, v.LocalPresentationId, v.ChecksumSha256 }).ToListAsync() });
        var path = Path.Combine(root, "english-identity-before.json");
        if (checkpoint)
        {
            if (File.Exists(path)) throw new Exception("Checkpoint already exists; refusing overwrite");
            await File.WriteAllTextAsync(path, JsonSerializer.Serialize(new Snapshot(audits, hashes, defaults, relations)));
            Console.WriteLine("Captured existing immutable files, identities, defaults and complete historical audits."); return;
        }
        var before = JsonSerializer.Deserialize<Snapshot>(await File.ReadAllTextAsync(path))!;
        if (before.Audits.Any(a => !audits.TryGetValue(a.Key, out var now) || a.Value != now)) throw new Exception("Historical audit mismatch");
        if (before.Hashes.Any(h => hashes[h.Key] != h.Value)) throw new Exception("Immutable file mismatch");
        if (before.Relationships != relations) throw new Exception("Stable identity/relationship mismatch");
        if (before.Defaults.Any(d => defaults[d.Key] != d.Value)) throw new Exception("Original default not restored");
        var added = (await db.AuditEvents.ToListAsync()).Where(a => !before.Audits.ContainsKey(a.Id)).ToArray();
        foreach (var action in new[] { "PresentationHumanReview", "PresentationDefaultSelected" })
        {
            var entries = added.Where(a => a.Action == action).ToArray();
            if (entries.Length == 0) throw new Exception("No new " + action);
            foreach (var a in entries)
            {
                using var json = JsonDocument.Parse(a.AfterJson!);
                if (json.RootElement.GetProperty("actorId").GetString() != "USR-001" || json.RootElement.GetProperty("actorDisplayName").GetString() != "Mahmoud Heikal") throw new Exception("Wrong new actor");
            }
        }
        if (await db.SyncQueue.AnyAsync()) throw new Exception("Unexpected synchronization");
        Console.WriteLine($"PASS: {added.Length} new native audit records; actor Mahmoud Heikal/USR-001; all {before.Audits.Count} old audits, immutable hashes, stable identities and original defaults preserved.");
    }
}
