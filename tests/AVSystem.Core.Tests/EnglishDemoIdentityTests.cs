using System.Text.Json;
using AVSystem.Core.Demo;
using AVSystem.Core.Events;
using AVSystem.Infrastructure.Events;
using Microsoft.Data.Sqlite;

namespace AVSystem.Core.Tests;

public sealed class EnglishDemoIdentityTests
{
    [Fact]
    public async Task Every_generated_catalog_uses_English_without_changing_relationships()
    {
        foreach (var provider in new[] { new StaticEventCatalogProvider(), StaticEventCatalogProvider.ForLovableReference() })
        foreach (var catalog in await provider.GetEventsAsync(new()))
        {
            Assert.DoesNotMatch(@"\p{IsArabic}", JsonSerializer.Serialize(catalog, new JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
            Assert.All(catalog.Talks, t => {
                Assert.Contains(catalog.Sessions, s => s.Id == t.SessionId);
                Assert.All(t.SpeakerIds, id => Assert.Contains(catalog.Speakers, s => s.Id == id));
            });
        }
    }

    [Fact]
    public async Task Legacy_identity_updates_only_the_seed_and_preserves_permissions_and_history()
    {
        var root = Path.Combine(Path.GetTempPath(), "english-demo-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var path = Path.Combine(root, "administration.json");
        try
        {
            var initial = new DemoAdministrationWorkspace(path); await initial.LoadAsync();
            var legacy = new { Users = initial.Users.Select(u => u.Id == "USR-001" ? u with { Name = "Mohamed Ali" } : u),
                Roles = initial.Roles, initial.Settings, Activity = new[] { new DemoAdminActivity("historical", "Mohamed Ali approved a fictional version", DateTimeOffset.UnixEpoch, "USR-001", "Mohamed Ali") }, CurrentUserId = "USR-001" };
            var original = JsonSerializer.Serialize(legacy); await File.WriteAllTextAsync(path, original);
            var current = new DemoAdministrationWorkspace(path); await current.LoadAsync();
            Assert.Equal("USR-001", current.CurrentUser.Id); Assert.Equal("Mahmoud Heikal", current.CurrentUser.Name);
            Assert.Equal("MH", current.CurrentUser.Initials); Assert.Equal("Media Server Operator", current.CurrentUser.ProfileRole);
            Assert.Equal("Super Admin", current.CurrentUser.Role); Assert.True(current.Can("Manage presentations"));
            Assert.Equal("Mohamed Ali", current.Activity.Single().ActorName);
            Assert.Equal(original, await File.ReadAllTextAsync(path)); // Loading never rewrites historical storage.
            await current.SaveSettingsAsync(current.Settings);
            var restored = new DemoAdministrationWorkspace(path); await restored.LoadAsync();
            Assert.Equal("Mahmoud Heikal", restored.Activity.First().ActorName);
            Assert.Equal("Mohamed Ali", restored.Activity.Single(a => a.Id == "historical").ActorName);
            await restored.SwitchUserAsync("USR-004"); Assert.False(restored.Can("Manage presentations"));
            await restored.SwitchUserAsync("USR-001");
            await restored.EditUserAsync("USR-001", "مستخدم عربي", "custom@example.test", "Super Admin");
            await restored.LoadAsync(); Assert.Equal("مستخدم عربي", restored.CurrentUser.Name);
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public async Task Legacy_seed_projection_does_not_translate_custom_Arabic_or_modify_audit_snapshots()
    {
        var catalog = (await new StaticEventCatalogProvider().GetDetailsAsync("TEST-EVT-001"))!;
        var seed = catalog.Speakers[1];
        var old = seed with { Name = "د. سامي نادر", Title = "أستاذ مساعد", Affiliation = "معهد آفاق الطب الافتراضي", Specialty = "طب القلب" };
        Assert.Equal(seed, StaticEventCatalogProvider.NormalizeLegacySpeaker(catalog, old));
        var custom = old with { Name = "اسم المستخدم", Title = "مسمى خاص" };
        Assert.Equal(custom, StaticEventCatalogProvider.NormalizeLegacySpeaker(catalog, custom));
        var slot = DemoAgendaSchedule.Effective(catalog, [], []).Values.First(s => s.Speakers.Any(p => p.Id == seed.Id));
        var historical = new AgendaEdit(1, Guid.NewGuid(), null, slot with { Speakers = [old], Notes = "ملاحظة المستخدم" }, "LocalOnly");
        var before = JsonSerializer.Serialize(historical);
        var projected = DemoAgendaSchedule.Effective(catalog, [], [historical])[slot.TalkId];
        Assert.Equal(seed, projected.Speakers.Single()); Assert.Equal("ملاحظة المستخدم", projected.Notes);
        Assert.Equal(before, JsonSerializer.Serialize(historical));
    }

    [Fact]
    public async Task New_agenda_and_activity_records_capture_current_identity_without_backfilling_legacy_rows()
    {
        var root = Path.Combine(Path.GetTempPath(), "english-agenda-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var admin = new DemoAdministrationWorkspace(Path.Combine(root, "admin.json")); await admin.LoadAsync();
            var catalog = (await StaticEventCatalogProvider.ForLovableReference().GetDetailsAsync("EVT-2026-042"))!;
            var database = Path.Combine(root, "agenda.sqlite");
            var slot = DemoAgendaSchedule.Effective(catalog, [], []).Values.Skip(1).First();
            new DemoAgendaSchedule(database).Save(catalog, [], 0, [slot with { Notes = "Historical" }], false, Guid.NewGuid());
            var schedule = new DemoAgendaSchedule(database, () => new(admin.CurrentUser.Id, admin.CurrentUser.Name));
            schedule.Save(catalog, [], 1, [slot with { Notes = "ملاحظة جديدة" }], false, Guid.NewGuid());
            var records = new DemoAgendaSchedule(database).History(catalog.Id);
            Assert.Null(records[0].ActorName); Assert.Equal("Mahmoud Heikal", records[1].ActorName);
            Assert.Equal("USR-001", records[1].ActorId); Assert.Equal("ملاحظة جديدة", records[1].After.Notes);
            var workspace = new DemoConferenceWorkspace(new StaticEventCatalogProvider(), Path.Combine(root, "state.json"), () => admin.CurrentUser);
            await workspace.LoadAsync(); await workspace.SetStatusAsync(workspace.Catalog.Talks[0].Id, "Prepared");
            Assert.Equal("Mahmoud Heikal", workspace.Activity.First().ActorName);
        }
        finally { SqliteConnection.ClearAllPools(); Directory.Delete(root, true); }
    }
}
