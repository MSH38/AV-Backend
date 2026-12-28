using AVSystem.Infrastructure.Devices;

namespace AVSystem.Core.Tests;

public sealed class DeviceResourceUsageTests
{
    [Theory]
    [InlineData(null, DeviceResourceSeverity.Unavailable)]
    [InlineData(69.99, DeviceResourceSeverity.Normal)]
    [InlineData(70d, DeviceResourceSeverity.Warning)]
    [InlineData(89.99, DeviceResourceSeverity.Warning)]
    [InlineData(90d, DeviceResourceSeverity.Critical)]
    [InlineData(101d, DeviceResourceSeverity.Unavailable)]
    public void Thresholds_are_inclusive_at_warning_and_critical(double? sample, DeviceResourceSeverity expected)
        => Assert.Equal(expected, DeviceResourceUsage.Severity(sample));

    [Fact]
    public void Stale_samples_are_hidden_and_disk_status_reports_the_most_utilized_volume()
    {
        var now = DateTimeOffset.UtcNow;
        var sample = new DeviceTelemetry(Guid.NewGuid(), 1, now, "podium", "1.0", 30, 9, 10, false,
            now, [new("C", 6, 100), new("D", 500, 1000)], null, "");
        var usage = DeviceResourceUsage.From(sample, true);
        Assert.Equal(90d, usage.Ram);
        Assert.Equal(94d, usage.Disk);
        Assert.Equal(DeviceResourceSeverity.Critical, usage.Overall);
        Assert.Null(DeviceResourceUsage.From(sample with { InventoryUtc = now.AddMinutes(-1) }, true).Disk);
        Assert.Equal(new DeviceResourceUsage(), DeviceResourceUsage.From(sample, false));
        Assert.Equal(DeviceResourceSeverity.Unavailable, new DeviceResourceUsage(10, 20).Overall);
    }
}
