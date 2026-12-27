using System.IO;
using System.Text.Json;
using System.Windows;
using AVSystem.Core.Events;
using AVSystem.Core.Demo;
using AVSystem.Desktop;
using AVSystem.Desktop.ViewModels;
using AVSystem.Infrastructure.Events;
using AVSystem.Infrastructure.Persistence.Local;
using Microsoft.Data.Sqlite;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        var root = Path.GetFullPath(args[0]); Directory.CreateDirectory(root);
        Environment.SetEnvironmentVariable("TECHNITE_DEMO_AGENDA_DB", Path.Combine(root, "agenda.sqlite"));
        Environment.SetEnvironmentVariable("TECHNITE_DEMO_PRESENTATION_ROOT", Path.Combine(root, "packages"));
        var app = new Application();
        app.Startup += async (_, _) =>
        {
            try
            {
                var model = new DemoConferenceWorkspace(new StaticEventCatalogProvider(), Path.Combine(root, "state.json"));
                await model.LoadAsync();
                var admin = new DemoAdministrationWorkspace(Path.Combine(root, "admin.json")); await admin.LoadAsync();
                var catalog = model.Catalog;
                var slots = DemoAgendaSchedule.Effective(catalog, [], []);
                // Independent sessions/days, same fictional speaker, no synthetic scan success.
                var target = SpeakersQuery.Talks(catalog, slots.Values, catalog.Speakers[0].Id);
                var singleSpeaker = catalog.Speakers.First(s => SpeakersQuery.Talks(catalog, slots.Values, s.Id).Length == 1);
                var singleTalk = SpeakersQuery.Talks(catalog, slots.Values, singleSpeaker.Id).Single();
                var package = new DemoPresentationWorkspace(Path.Combine(root, "packages"), () => true);
                await package.InitializeAsync(catalog, slots.Values);
                var talks = await package.ReadAsync();
                foreach (var slot in target.Append(singleTalk).DistinctBy(t => t.TalkId))
                {
                    var talk = talks.Single(t => t.ExternalTalkId == slot.TalkId);
                    var file = Path.Combine(root, slot.TalkId + ".pdf");
                    await File.WriteAllTextAsync(file, "%PDF-1.4\n% Fictional isolated navigation fixture " + slot.TalkId + "\n%%EOF");
                    await package.ImportAsync(talk.Id, talk.Presentations.First().StablePresentationId, file, "Isolated native acceptance");
                }
                var db = Directory.GetFiles(root, "*.sqlite", SearchOption.AllDirectories).Single(p => p != Path.Combine(root, "agenda.sqlite"));
                string Snapshot()
                {
                    using var connection = new SqliteConnection("Data Source=" + db); connection.Open();
                    var state = new SortedDictionary<string, List<string[]>>();
                    foreach (var name in new[] { "Talks", "TalkSpeakers", "Presentations", "PresentationVersions", "DefaultVersionSelections", "AuditEvents" })
                    {
                        using var cmd = connection.CreateCommand(); cmd.CommandText = "SELECT * FROM \"" + name + "\" ORDER BY rowid";
                        using var reader = cmd.ExecuteReader(); var rows = new List<string[]>();
                        while (reader.Read()) rows.Add(Enumerable.Range(0, reader.FieldCount).Select(i => reader.IsDBNull(i) ? "<null>" : Convert.ToString(reader.GetValue(i), System.Globalization.CultureInfo.InvariantCulture)!).ToArray());
                        state.Add(name, rows);
                    }
                    return JsonSerializer.Serialize(state);
                }
                var before = Snapshot();
                var filesBefore = Directory.GetFiles(root, "*", SearchOption.AllDirectories).Where(p => p.EndsWith(".pdf")).ToDictionary(p => p, p => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(p))));
                object Describe(AgendaSlot t)
                {
                    var session = catalog.Sessions.Single(s => s.Id == t.SessionId);
                    return new { t.TalkId, t.SessionId, t.Title, Start = t.Start.ToString("HH:mm"), End = t.End.ToString("HH:mm"),
                        DayLabel = $"Day {catalog.Days.Single(d => d.Id == session.DayId).Number}", SessionTitle = session.Title,
                        HallName = catalog.Halls.Single(h => h.Id == session.HallId).Name,
                        PresentationId = talks.Single(x => x.ExternalTalkId == t.TalkId).Presentations.FirstOrDefault()?.StablePresentationId };
                }
                var imported = target.Append(singleTalk).Select(t => t.TalkId).ToHashSet();
                var missing = slots.Values.First(t => !imported.Contains(t.TalkId));
                var manifest = new { EventId = catalog.Id, SpeakerId = catalog.Speakers[0].Id, Talks = target.Select(Describe),
                    SingleSpeakerId = singleSpeaker.Id, Single = Describe(singleTalk), MissingSpeakerId = missing.Speakers[0].Id, Missing = Describe(missing) };
                await File.WriteAllTextAsync(Path.Combine(root, "manifest.json"), JsonSerializer.Serialize(manifest));
                var vm = new ShellViewModel(new AvOperatorViewModel(new AVSystem.Infrastructure.AvOperator.UnavailableAvOperatorServices()), null, model, admin);
                var window = new Window { Title = "Technite · Isolated Speakers Acceptance", Width = 1440, Height = 900, Content = new LovableShell { DataContext = vm } };
                window.Closed += (_, _) =>
                {
                    var unchanged = Snapshot() == before && filesBefore.All(p => File.Exists(p.Key) && p.Value == Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(p.Key))));
                    File.WriteAllText(Path.Combine(root, "navigation-invariance.json"), JsonSerializer.Serialize(new { Unchanged = unchanged }));
                };
                window.Show(); vm.NavigateCommand.Execute("speakers");
            }
            catch (Exception error) { File.WriteAllText(Path.Combine(root, "error.txt"), error.ToString()); app.Shutdown(1); }
        };
        app.Run();
    }
}
