using AVSystem.Core.Demo;
using AVSystem.Infrastructure.Devices;
using AVSystem.Infrastructure.Events;
using DeviceRole = AVSystem.Core.Domain.DeviceRole;

namespace AVSystem.Core.Tests;

public sealed class DemoDeviceSettingsTests
{
    [Fact]
    public async Task Media_server_removal_requires_a_current_two_stage_confirmation_and_retires_only_the_selected_seed()
    {
        var root = Path.Combine(Path.GetTempPath(), "media-retirement-" + Guid.NewGuid());
        try
        {
            var admin = new DemoAdministrationWorkspace(Path.Combine(root, "admin.json"));
            await admin.LoadAsync();
            var catalog = (await StaticEventCatalogProvider.ForLovableReference().GetDetailsAsync("EVT-2026-042"))!;
            var path = Path.Combine(root, "settings.json");
            var hall = catalog.Halls[0].Id;
            DemoDeviceConfiguration[] seeds = [
                new("DEV-MS-001", "", "Media Server", DeviceRole.MediaServer, hall),
                new("DEV-PD-001", "", "Podium", DeviceRole.Podium, hall)];
            string? safetyBlock = null;
            DemoDeviceSettings Open() => new(path, admin, () => catalog, seeds, _ => safetyBlock);
            var store = Open();
            var media = store.Find("DEV-MS-001")!;
            var podium = store.Find("DEV-PD-001");
            Assert.Throws<InvalidOperationException>(() => store.RemoveMediaServer(Guid.Empty, true, "DELETE"));
            var token = store.BeginMediaServerRemoval(media);
            Assert.Throws<InvalidOperationException>(() => store.RemoveMediaServer(token, true, "DELETE"));
            store.CancelMediaServerRemoval(token);
            Assert.Throws<InvalidOperationException>(() => store.ContinueMediaServerRemoval(token));
            token = store.BeginMediaServerRemoval(media);
            store.ContinueMediaServerRemoval(token);
            Assert.Throws<InvalidOperationException>(() => store.RemoveMediaServer(token, false, "DELETE"));
            Assert.Throws<InvalidOperationException>(() => store.RemoveMediaServer(token, true, "delete"));
            store.CancelMediaServerRemoval(token);
            Assert.Throws<InvalidOperationException>(() => store.RemoveMediaServer(token, true, "DELETE"));
            Assert.False(File.Exists(path));

            var unknown = new DemoDeviceSettings(path, admin, () => catalog, seeds);
            Assert.Throws<InvalidOperationException>(() => unknown.BeginMediaServerRemoval(media));
            token = store.BeginMediaServerRemoval(media);
            store.ContinueMediaServerRemoval(token);
            await admin.SwitchUserAsync("USR-002");
            Assert.Throws<UnauthorizedAccessException>(() => store.BeginMediaServerRemoval(media));
            Assert.Throws<UnauthorizedAccessException>(() => store.RemoveMediaServer(token, true, "DELETE"));
            await admin.SwitchUserAsync("USR-001");
            store.CancelMediaServerRemoval(token);
            token = store.BeginMediaServerRemoval(media);
            store.ContinueMediaServerRemoval(token);
            media = store.Save(media with { Name = "Renamed Media Server" }, false);
            Assert.Throws<InvalidOperationException>(() => store.RemoveMediaServer(token, true, "DELETE"));

            foreach (var blocker in new[] { "Active presentation", "Active timer", "Active transfer", "Remote assistance", "Unknown trust" })
            {
                safetyBlock = null;
                token = store.BeginMediaServerRemoval(media);
                store.ContinueMediaServerRemoval(token);
                safetyBlock = blocker;
                Assert.Equal(blocker, Assert.Throws<InvalidOperationException>(() => store.RemoveMediaServer(token, true, "DELETE")).Message);
                Assert.Equal(media, store.Find(media.Id));
            }
            safetyBlock = null;
            token = store.BeginMediaServerRemoval(media);
            store.ContinueMediaServerRemoval(token);
            store.RemoveMediaServer(token, true, "DELETE");
            Assert.Throws<InvalidOperationException>(() => store.RemoveMediaServer(token, true, "DELETE"));
            Assert.Null(Open().Find(media.Id));
            Assert.Equal(podium, Assert.Single(Open().Configurations()));
            Assert.True(Open().HasVacantMediaServerAssignment());
            using var json = System.Text.Json.JsonDocument.Parse(await File.ReadAllTextAsync(path));
            var audit = json.RootElement.GetProperty("Audit");
            Assert.Equal(2, audit.GetArrayLength());
            Assert.Equal("Mahmoud Heikal", audit[1].GetProperty("ActorName").GetString());
            Assert.Equal(hall, audit[1].GetProperty("Before").GetProperty("HallId").GetString());
            Assert.Contains("no live authority", audit[1].GetProperty("AuthorityOutcome").GetString());
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }

    [Fact]
    public async Task Delete_is_scoped_protects_media_server_and_retires_seed_without_losing_audit()
    {
        var root = Path.Combine(Path.GetTempPath(), "device-retirement-" + Guid.NewGuid());
        try
        {
            var admin = new DemoAdministrationWorkspace(Path.Combine(root, "admin.json"));
            await admin.LoadAsync();
            var catalog = (await StaticEventCatalogProvider.ForLovableReference().GetDetailsAsync("EVT-2026-042"))!;
            var path = Path.Combine(root, "settings.json");
            DemoDeviceConfiguration[] seeds = [
                new("DEV-MS-001", "", "Media Server", DeviceRole.MediaServer, null),
                new("DEV-PD-001", "", "Podium", DeviceRole.Podium, null)];
            DemoDeviceSettings Open() => new(path, admin, () => catalog, seeds);
            var store = Open();
            Assert.True(store.CanDiscoverFixture);
            var custom = store.Register("Preview", DeviceRole.Other, catalog.Halls[0].Id, "Preview", null, DemoDeviceMonitoring.None);
            var original = await File.ReadAllTextAsync(path);
            Assert.Throws<InvalidOperationException>(() => store.Delete(custom.Id, catalog.Id, custom.HallId, custom.Revision, false));
            Assert.Throws<UnauthorizedAccessException>(() => store.Delete(custom.Id, "other-event", custom.HallId, custom.Revision, true));
            Assert.Throws<InvalidOperationException>(() => store.Delete(custom.Id, catalog.Id, catalog.Halls[1].Id, custom.Revision, true));
            Assert.Throws<InvalidOperationException>(() => store.Delete(custom.Id, catalog.Id, custom.HallId, 0, true));
            Assert.Throws<InvalidOperationException>(() => store.Delete("DEV-MS-001", catalog.Id, null, 0, true));
            await admin.SwitchUserAsync("USR-002");
            Assert.False(store.CanDiscoverFixture);
            Assert.Throws<UnauthorizedAccessException>(() => store.Delete(custom.Id, catalog.Id, custom.HallId, custom.Revision, true));
            Assert.Equal(original, await File.ReadAllTextAsync(path));
            await admin.SwitchUserAsync("USR-001");
            store.Delete("DEV-PD-001", catalog.Id, null, 0, true);
            Assert.Null(Open().Find("DEV-PD-001"));
            Assert.Equal(custom, Open().Find(custom.Id));
            Assert.Equal(2, Open().Configurations().Count);
            Assert.Throws<InvalidOperationException>(() => store.Delete("DEV-PD-001", catalog.Id, null, 0, true));
            using var oldJson = System.Text.Json.JsonDocument.Parse(original);
            using var newJson = System.Text.Json.JsonDocument.Parse(await File.ReadAllTextAsync(path));
            var audit = newJson.RootElement.GetProperty("Audit");
            Assert.Equal(oldJson.RootElement.GetProperty("Audit")[0].GetRawText(), audit[0].GetRawText());
            Assert.Equal("Removed locally", audit[1].GetProperty("Result").GetString());
            Assert.Equal("Mahmoud Heikal", audit[1].GetProperty("ActorName").GetString());
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }

    [Fact]
    public async Task Isolated_registration_cannot_change_the_owner_workspace_and_production_has_no_demo_store()
    {
        var root = Path.Combine(Path.GetTempPath(), "device-workspaces-" + Guid.NewGuid());
        try
        {
            var user = new DemoAdministrationWorkspace(Path.Combine(root, "admin.json"));
            await user.LoadAsync();
            var catalog = (await StaticEventCatalogProvider.ForLovableReference().GetDetailsAsync("EVT-2026-042"))!;
            var owner = DemoDeviceWorkspace.Resolve(true, root, null)!;
            var acceptance = DemoDeviceWorkspace.Resolve(true, root, Path.Combine(root, "acceptance", "devices.json"))!;
            Assert.False(owner.IsIsolated);
            Assert.True(acceptance.IsIsolated);
            Assert.Null(DemoDeviceWorkspace.Resolve(false, root, acceptance.Path));
            DemoDeviceSettings Open(DemoDeviceWorkspace workspace) => new(workspace.Path, user, () => catalog, []);
            var original = Open(owner).Register("Owner preview", DeviceRole.Other, null, "Preview", null, DemoDeviceMonitoring.None);
            var before = await File.ReadAllTextAsync(owner.Path);
            var test = Open(acceptance).Register("Acceptance only", DeviceRole.Other, null, "Preview", null, DemoDeviceMonitoring.None);
            Assert.Equal(test, Assert.Single(Open(acceptance).Configurations()));
            Assert.Equal(original, Assert.Single(Open(owner).Configurations()));
            Assert.Equal(before, await File.ReadAllTextAsync(owner.Path));
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }

    [Fact]
    public async Task Saved_overrides_and_multiple_registrations_preserve_the_full_collection_and_audit()
    {
        var root = Path.Combine(Path.GetTempPath(), "device-merge-" + Guid.NewGuid());
        try
        {
            var admin = new DemoAdministrationWorkspace(Path.Combine(root, "admin.json"));
            await admin.LoadAsync();
            var catalog = (await StaticEventCatalogProvider.ForLovableReference().GetDetailsAsync("EVT-2026-042"))!;
            var path = Path.Combine(root, "settings.json");
            DemoDeviceConfiguration[] seeds = [
                new("DEV-MS-001", "", "Media Server", DeviceRole.MediaServer, null),
                new("DEV-PD-001", "", "Podium Laptop", DeviceRole.Podium, null),
                new("DEV-AV-001", "", "AV Control Laptop", DeviceRole.AvOperator, null),
                new("DEV-PD-002", "", "Backup Podium Laptop", DeviceRole.Podium, null)];
            DemoDeviceSettings Open() => new(path, admin, () => catalog, seeds);
            var store = Open();
            Assert.Equal(seeds.Select(d => d.Id), store.Configurations().Select(d => d.Id));
            var prior = store.Save(store.Find("DEV-PD-001")! with { Name = "Prior local override" }, false);
            var hallA = catalog.Halls[0].Id;
            var hallB = catalog.Halls[1].Id;
            var custom = store.Register("Preview", DeviceRole.Other, hallA, "Speaker Preview", null, DemoDeviceMonitoring.Health);
            Assert.Equal(5, store.Configurations().Count);
            Assert.Equal(custom, Assert.Single(store.Configurations().Where(d => d.HallId == hallA)));
            var beforeEdit = await File.ReadAllTextAsync(path);
            var edit = custom with { HallId = hallB, CustomRole = "Backup Preview", Monitoring = DemoDeviceMonitoring.Network };
            Assert.Throws<InvalidOperationException>(() => store.Save(edit, false));
            Assert.Equal(beforeEdit, await File.ReadAllTextAsync(path));
            using (new FileStream(path + ".lock", FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                Assert.Throws<IOException>(() => store.Save(edit, true));
            Assert.Equal(beforeEdit, await File.ReadAllTextAsync(path));
            var moved = store.Save(edit, true);
            Assert.Empty(store.Configurations().Where(d => d.HallId == hallA));
            Assert.Equal(moved, Assert.Single(store.Configurations().Where(d => d.HallId == hallB)));
            var second = store.Register("Monitor", DeviceRole.Other, hallA, "Monitoring Station", null, DemoDeviceMonitoring.None);
            var restarted = Open().Configurations();
            Assert.Equal(seeds.Select(d => d.Id).Concat([custom.Id, second.Id]), restarted.Select(d => d.Id));
            Assert.Equal(restarted.Count, restarted.Select(d => d.Id).Distinct().Count());
            Assert.Equal(prior, restarted.Single(d => d.Id == prior.Id));
            Assert.Equal(moved, restarted.Single(d => d.Id == moved.Id));
            using var originalAudit = System.Text.Json.JsonDocument.Parse(beforeEdit);
            using var finalAudit = System.Text.Json.JsonDocument.Parse(await File.ReadAllTextAsync(path));
            var entries = finalAudit.RootElement.GetProperty("Audit");
            Assert.Equal(4, entries.GetArrayLength());
            Assert.Equal(originalAudit.RootElement.GetProperty("Audit")[0].GetRawText(), entries[0].GetRawText());
            Assert.Equal(originalAudit.RootElement.GetProperty("Audit")[1].GetRawText(), entries[1].GetRawText());
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }

    [Fact]
    public async Task Custom_registration_is_unpaired_local_only_and_scope_checked()
    {
        var root = Path.Combine(Path.GetTempPath(), "demo-custom-" + Guid.NewGuid());
        try
        {
            var actor = new DemoAdministrationWorkspace(Path.Combine(root, "admin.json"));
            await actor.LoadAsync();
            var catalog = (await StaticEventCatalogProvider.ForLovableReference().GetDetailsAsync("EVT-2026-042"))!;
            var path = Path.Combine(root, "settings.json");
            DemoDeviceSettings Open() => new(path, actor, () => catalog, []);
            var store = Open();
            Assert.Throws<ArgumentException>(() => store.Register("Preview", DeviceRole.Other, null, " ", null, DemoDeviceMonitoring.None));
            Assert.Throws<ArgumentException>(() => store.Register("Preview", DeviceRole.Other, "foreign-hall", "Preview", null, DemoDeviceMonitoring.None));
            Assert.Throws<ArgumentException>(() => store.Register("Preview", DeviceRole.Other, null, "Preview", null, (DemoDeviceMonitoring)8));
            Assert.False(File.Exists(path));
            var registered = store.Register("Preview", DeviceRole.Other, catalog.Halls[0].Id, "Speaker Preview", null, DemoDeviceMonitoring.None);
            Assert.Equal(DemoDeviceMonitoring.None, registered.Monitoring);
            var draft = registered with { Monitoring = DemoDeviceMonitoring.Health | DemoDeviceMonitoring.Network };
            Assert.Throws<InvalidOperationException>(() => store.Save(draft, false));
            await actor.SwitchUserAsync("USR-004");
            Assert.Throws<UnauthorizedAccessException>(() => store.Save(draft, true));
            Assert.Throws<UnauthorizedAccessException>(() => store.Register("Other", DeviceRole.Other, null, "Preview", null, DemoDeviceMonitoring.None));
            await actor.SwitchUserAsync("USR-001");
            var saved = store.Save(draft, true);
            Assert.Equal(saved, Assert.Single(Open().Configurations()));
            Assert.Equal(registered.Id, saved.Id);
            using var audit = System.Text.Json.JsonDocument.Parse(await File.ReadAllTextAsync(path));
            var entries = audit.RootElement.GetProperty("Audit");
            Assert.Equal(2, entries.GetArrayLength());
            Assert.Equal(System.Text.Json.JsonValueKind.Null, entries[0].GetProperty("Before").ValueKind);
            Assert.Equal("USR-001", entries[1].GetProperty("ActorId").GetString());
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }

    [Fact]
    public async Task Settings_require_current_permission_event_scope_and_confirmation_and_preserve_audit()
    {
        var root = Path.Combine(Path.GetTempPath(), "device-settings-" + Guid.NewGuid());
        try
        {
            var admin = new DemoAdministrationWorkspace(Path.Combine(root, "admin.json"));
            await admin.LoadAsync();
            var catalog = (await StaticEventCatalogProvider.ForLovableReference().GetDetailsAsync("EVT-2026-042"))!;
            string path = Path.Combine(root, "settings.json");
            DemoDeviceConfiguration[] seeds = [new("device-a", "", "Podium A", DeviceRole.Podium, null),
                new("device-b", "", "Backup Podium", DeviceRole.Podium, null)];
            DemoDeviceSettings Open() => new(path, admin, () => catalog, seeds);
            var store = Open();
            var before = store.Find("device-a")!;
            var draft = before with { Name = "Podium B", Role = DeviceRole.MediaServer, HallId = catalog.Halls[0].Id };
            Assert.Throws<InvalidOperationException>(() => store.Save(draft, false));
            Assert.False(File.Exists(path));
            Assert.Throws<UnauthorizedAccessException>(() => store.Save(draft with { EventId = "another-event" }, true));
            Assert.Throws<ArgumentException>(() => store.Save(draft with { HallId = "another-hall" }, true));
            Assert.Throws<ArgumentException>(() => store.Save(draft with { Name = " " }, true));
            Assert.Throws<ArgumentException>(() => store.Save(draft with { Role = (DeviceRole)99 }, true));
            Assert.Throws<InvalidOperationException>(() => store.Save(draft with { Id = "missing" }, true));
            Assert.Throws<InvalidOperationException>(() => store.Save(before, true));
            // Explicitly scoped isolated test identity; do not change the built-in role.
            var adminPath = Path.Combine(root, "admin.json");
            await File.WriteAllTextAsync(adminPath, System.Text.Json.JsonSerializer.Serialize(new
            {
                Users = admin.Users.Concat([new DemoUser("TEST-RENAME", "Rename Fixture", "rename@example.test", "Test rename only", "Unassigned", true)]),
                Roles = admin.Roles.Concat([new DemoRole("Test rename only", ["View events", "Manage devices"])]),
                admin.Settings, admin.Activity, CurrentUserId = "TEST-RENAME"
            }));
            await admin.LoadAsync();
            Assert.Throws<UnauthorizedAccessException>(() => store.Save(draft, true));
            var renamed = store.Save(before with { Name = "Rename only" }, false);
            await admin.SwitchUserAsync("USR-004");
            Assert.Throws<UnauthorizedAccessException>(() => store.Save(renamed with { Name = "Rejected" }, false));
            await admin.SwitchUserAsync("USR-001");
            Assert.Throws<InvalidOperationException>(() => store.Save(draft, true));
            var saved = store.Save(draft with { Revision = renamed.Revision }, true);
            Assert.Equal(before.Id, saved.Id);
            Assert.Equal(saved, Open().Find(saved.Id));
            Assert.Throws<InvalidOperationException>(() => store.Save(saved with { HallId = catalog.Halls[1].Id }, true));
            Assert.Throws<InvalidOperationException>(() => store.Save(saved with { Role = DeviceRole.AvOperator }, true));
            using var json = System.Text.Json.JsonDocument.Parse(await File.ReadAllTextAsync(path));
            var audit = json.RootElement.GetProperty("Audit");
            Assert.Equal(2, audit.GetArrayLength());
            Assert.Equal("TEST-RENAME", audit[0].GetProperty("ActorId").GetString());
            Assert.Equal("Mahmoud Heikal", audit[1].GetProperty("ActorName").GetString());
            Assert.Equal("Rename only", audit[1].GetProperty("Before").GetProperty("Name").GetString());
            Assert.Equal("Podium B", audit[1].GetProperty("After").GetProperty("Name").GetString());
            var avDraft = store.Find("device-b")! with { Role = DeviceRole.AvOperator, HallId = saved.HallId };
            var originalActor = admin.CurrentUser;
            await admin.SwitchUserAsync("TEST-RENAME");
            Assert.Throws<UnauthorizedAccessException>(() => store.Save(avDraft, true));
            await admin.SwitchUserAsync(originalActor.Id);
            Assert.Equal(DeviceRole.AvOperator, store.Save(avDraft, true).Role);
            Assert.Equal(DeviceRole.AvOperator, Open().Find(avDraft.Id)!.Role);
            Assert.Equal(originalActor, admin.CurrentUser);
            Assert.Equal(saved, Open().Find(saved.Id));
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }

    [Fact]
    public void Av_assignment_preserves_legacy_role_values_and_does_not_extend_the_lan_pairing_enum()
    {
        const string legacy = """{"Id":"stable-id","EventId":"event","Name":"Podium","Role":"Podium","HallId":null,"Revision":2}""";
        var existing = System.Text.Json.JsonSerializer.Deserialize<DemoDeviceConfiguration>(legacy)!;
        Assert.Equal(DeviceRole.Podium, existing.Role);
        var av = existing with { Role = DeviceRole.AvOperator };
        var json = System.Text.Json.JsonSerializer.Serialize(av);
        Assert.Contains("\"Role\":\"AvOperator\"", json);
        Assert.Equal(av, System.Text.Json.JsonSerializer.Deserialize<DemoDeviceConfiguration>(json));
        Assert.Equal(2, Enum.GetValues<AVSystem.Infrastructure.Devices.DeviceRole>().Length);
    }
}
