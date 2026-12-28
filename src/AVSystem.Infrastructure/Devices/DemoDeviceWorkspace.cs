namespace AVSystem.Infrastructure.Devices;

public sealed record DemoDeviceWorkspace(string Path, bool IsIsolated)
{
    public const string OverrideVariable = "TECHNITE_DEMO_DEVICE_SETTINGS";

    public static DemoDeviceWorkspace? Resolve(bool demoEnabled, string localAppData, string? overridePath)
    {
        if (!demoEnabled) return null;
        var ownerPath = System.IO.Path.GetFullPath(System.IO.Path.Combine(localAppData, "Technite", "Demo", "device-settings.json"));
        if (string.IsNullOrWhiteSpace(overridePath)) return new(ownerPath, false);
        var path = System.IO.Path.GetFullPath(overridePath);
        return new(path, !string.Equals(path, ownerPath, StringComparison.OrdinalIgnoreCase));
    }
}
