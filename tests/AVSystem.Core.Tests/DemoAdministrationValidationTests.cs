using AVSystem.Core.Demo;

namespace AVSystem.Core.Tests;

public sealed class DemoAdministrationValidationTests
{
    [Fact]
    public async Task Settings_validation_and_simulated_device_filter_are_local()
    {
        var root = Path.Combine(Path.GetTempPath(), "av-admin-validation-" + Guid.NewGuid().ToString("N"));
        try
        {
            var workspace = new DemoAdministrationWorkspace(Path.Combine(root, "state.json"));
            await workspace.LoadAsync();
            await Assert.ThrowsAsync<ArgumentException>(() => workspace.SaveSettingsAsync(new("45")));
            Assert.Single(DemoAdministrationWorkspace.FilterSimulatedDevices("podium a"));
            Assert.Empty(DemoAdministrationWorkspace.FilterSimulatedDevices("real-authenticated-device"));
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }
}
