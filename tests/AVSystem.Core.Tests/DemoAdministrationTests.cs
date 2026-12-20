using AVSystem.Core.Demo;

namespace AVSystem.Core.Tests;

public sealed class DemoAdministrationTests
{
    [Fact]
    public async Task Demo_admin_persists_switches_and_protects_last_administrator()
    {
        var root = Path.Combine(Path.GetTempPath(), "av-admin-" + Guid.NewGuid().ToString("N"));
        var path = Path.Combine(root, "administration.json");
        try
        {
            var workspace = new DemoAdministrationWorkspace(path);
            await workspace.LoadAsync();
            await workspace.SwitchUserAsync("USR-002");
            await workspace.AddUserAsync("Demo Reviewer", "reviewer@example.test", "Viewer");
            Assert.Equal("USR-002", workspace.CurrentUserId);
            await workspace.SetUserEnabledAsync("USR-001", false);
            await Assert.ThrowsAsync<InvalidOperationException>(() => workspace.SetUserEnabledAsync("USR-002", false));
            var restored = new DemoAdministrationWorkspace(path);
            await restored.LoadAsync();
            Assert.Contains(restored.Users, x => x.Email == "reviewer@example.test");
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }
}
