using System.Security.Cryptography;
using System.Text.Json;
using AVSystem.Infrastructure.Events;
using Microsoft.Data.Sqlite;

var mode = args[0]; var root = Path.GetFullPath(args[1]);
var catalog = (await StaticEventCatalogProvider.ForLovableReference().GetDetailsAsync("EVT-2026-042"))!;
if (mode is "english-checkpoint" or "english-verify") { await EnglishIdentityFixtures.Run(root, mode == "english-checkpoint"); return; }
if (mode == "historical-seed") { await HistoricalFixtures.Seed(root, catalog); return; }
if (mode == "historical-verify") { await HistoricalFixtures.Verify(root, catalog, int.Parse(args[2])); return; }
if (mode == "review-checkpoint") { await ReviewFixtures.Checkpoint(root); return; }
if (mode == "review-verify") { await ReviewFixtures.Verify(root); return; }
if (mode == "default-inspect") { await DefaultSelectionFixtures.Inspect(root); return; }
if (mode == "default-checkpoint") { await DefaultSelectionFixtures.Checkpoint(root); return; }
if (mode == "default-verify") { await DefaultSelectionFixtures.Verify(root); return; }
if (mode == "layout-longname")
{
    if (!root.Contains(Path.Combine("testing", "speakers-functional-acceptance", "actual-run-history-"), StringComparison.OrdinalIgnoreCase))
        throw new InvalidOperationException("Isolated history fixture required.");
    var name = "FICTIONAL-Long-Filename-Conference-Presentation-Technical-Appendix-For-Responsive-Version-History-Layout-Verification-Without-Changing-Existing-Versions.pdf";
    var path = Path.Combine(root, name);
    if (!File.Exists(path)) await File.WriteAllTextAsync(path, "%PDF-1.4\n% FICTIONAL long filename layout-only fixture, antivirus remains Pending\n%%EOF");
    var workspace = new DemoPresentationWorkspace(Path.Combine(root, "packages"), () => true);
    await workspace.InitializeAsync(catalog, DemoAgendaSchedule.Effective(catalog, [], []).Values);
    var talk = (await workspace.ReadAsync()).Single(t => t.ExternalTalkId == "EVT-2026-042-TALK-04");
    Console.WriteLine(await workspace.ImportAsync(talk.Id, talk.Presentations.Single().StablePresentationId, path, "ISOLATED layout operator"));
    return;
}
var slots = DemoAgendaSchedule.Effective(catalog, [], []);
var package = new DemoPresentationWorkspace(Path.Combine(root, "packages"), () => true);
var manifestPath = Path.Combine(root, "fixture.json");
if (mode == "seed")
{
    if (File.Exists(manifestPath)) throw new InvalidOperationException("Refusing to replace an existing fixture.");
    Directory.CreateDirectory(root);
    await package.InitializeAsync(catalog, slots.Values);
    var talks = await package.ReadAsync();
    foreach (var id in new[] { "EVT-2026-042-TALK-04", "EVT-2026-042-TALK-02" })
    {
        var path = Path.Combine(root, id + ".pdf");
        await File.WriteAllTextAsync(path, "%PDF-1.4\n% Isolated fictional native-action fixture " + id + "\n%%EOF");
        var talk = talks.Single(t => t.ExternalTalkId == id);
        await package.ImportAsync(talk.Id, talk.Presentations.Single().StablePresentationId, path, "Isolated native fixture");
    }
    await File.WriteAllTextAsync(manifestPath, JsonSerializer.Serialize(new { EventId = catalog.Id, Before = Snapshot(), Files = Hashes() }));
    Console.WriteLine("Seeded fictional versions with antivirus Pending. No scanner success or approvals simulated.");
}
else if (mode == "verify")
{
    using var expected = JsonDocument.Parse(await File.ReadAllTextAsync(manifestPath));
    if (expected.RootElement.GetProperty("Before").GetString() != Snapshot()) throw new Exception("Presentation identities, versions, reviews or defaults changed.");
    var files = JsonSerializer.Deserialize<Dictionary<string, string>>(expected.RootElement.GetProperty("Files").GetRawText())!;
    if (files.Any(p => !File.Exists(p.Key) || Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(p.Key))) != p.Value)) throw new Exception("Presentation files changed.");
    var schedule = new DemoAgendaSchedule(Path.Combine(root, "agenda.sqlite"));
    var history = schedule.History(catalog.Id);
    var current = DemoAgendaSchedule.Effective(catalog, [], history);
    foreach (var talk in current.Values)
    {
        var original = slots[talk.TalkId];
        if (talk.TalkId == "EVT-2026-042-TALK-04")
        {
            if (talk.Start != new TimeOnly(11, 6) || talk.End != new TimeOnly(11, 21)) throw new Exception("Edited schedule did not persist.");
            if (!talk.Speakers.Select(s => s.Id).SequenceEqual(original.Speakers.Select(s => s.Id))) throw new Exception("Speaker association changed.");
        }
        else if (JsonSerializer.Serialize(talk) != JsonSerializer.Serialize(original)) throw new Exception("Unrelated talk changed: " + talk.TalkId);
    }
    if (history.Count != 1 || history[0].After.TalkId != "EVT-2026-042-TALK-04" || history[0].Intent != "Local Only")
        throw new Exception("Unexpected schedule edits or online intent: " + JsonSerializer.Serialize(history));
    var result = new { PresentationStateUnchanged = true, PresentationFilesUnchanged = true, EditedTalk = "EVT-2026-042-TALK-04", Start = "11:06", End = "11:21", UnrelatedTalksUnchanged = true, RestartPersistenceVerified = true };
    await File.WriteAllTextAsync(Path.Combine(root, "persistence-results.json"), JsonSerializer.Serialize(result));
    Console.WriteLine(JsonSerializer.Serialize(result));
}
else throw new ArgumentException("Expected seed or verify.");

string Snapshot()
{
    var db = Directory.GetFiles(Path.Combine(root, "packages"), "*.sqlite", SearchOption.AllDirectories).Single();
    using var connection = new SqliteConnection("Data Source=" + db); connection.Open();
    var state = new SortedDictionary<string, List<string[]>>();
    foreach (var name in new[] { "Presentations", "PresentationVersions", "DefaultVersionSelections", "AuditEvents" })
    {
        using var command = connection.CreateCommand(); command.CommandText = "SELECT * FROM \"" + name + "\" ORDER BY rowid";
        using var reader = command.ExecuteReader(); var rows = new List<string[]>();
        while (reader.Read()) rows.Add(Enumerable.Range(0, reader.FieldCount).Select(i => reader.IsDBNull(i) ? "<null>" : Convert.ToString(reader.GetValue(i), System.Globalization.CultureInfo.InvariantCulture)!).ToArray());
        state.Add(name, rows);
    }
    return JsonSerializer.Serialize(state);
}
Dictionary<string, string> Hashes() => Directory.GetFiles(root, "*.pdf", SearchOption.AllDirectories)
    .ToDictionary(p => p, p => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(p))));
