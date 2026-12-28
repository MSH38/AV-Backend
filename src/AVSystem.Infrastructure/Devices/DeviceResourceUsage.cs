namespace AVSystem.Infrastructure.Devices;

public enum DeviceResourceSeverity { Unavailable, Normal, Warning, Critical }

public sealed record DeviceResourceUsage(double? Cpu = null, double? Ram = null, double? Disk = null,
    string? MemoryCapacity = null, string? DiskCapacity = null)
{
    public static DeviceResourceSeverity Severity(double? value) => value switch
    {
        >= 90 and <= 100 => DeviceResourceSeverity.Critical,
        >= 70 and < 90 => DeviceResourceSeverity.Warning,
        >= 0 and < 70 => DeviceResourceSeverity.Normal,
        _ => DeviceResourceSeverity.Unavailable
    };

    public DeviceResourceSeverity Overall
    {
        get
        {
            var levels = new[] { Severity(Cpu), Severity(Ram), Severity(Disk) };
            var highest = levels.Max();
            return highest == DeviceResourceSeverity.Normal && levels.Contains(DeviceResourceSeverity.Unavailable)
                ? DeviceResourceSeverity.Unavailable : highest;
        }
    }

    public static DeviceResourceUsage From(DeviceTelemetry? sample, bool current)
    {
        if (!current || sample is null) return new();
        var disk = sample.InventoryUtc is { } inventory && sample.SampledUtc - inventory >= TimeSpan.Zero &&
            sample.SampledUtc - inventory < TimeSpan.FromSeconds(30) && sample.Disks is { Length: > 0 } disks
            ? disks.Where(d => d.TotalBytes > 0 && d.AvailableBytes >= 0 && d.AvailableBytes <= d.TotalBytes)
                .MaxBy(d => 1d - (double)d.AvailableBytes / d.TotalBytes)
            : null;
        var used = sample.RamUsedBytes;
        var total = sample.RamTotalBytes;
        bool memoryValid = used >= 0 && total > 0 && used <= total;
        return new(Severity(sample.CpuPercent) == DeviceResourceSeverity.Unavailable ? null : sample.CpuPercent,
            memoryValid ? 100d * used / total : null,
            disk is null ? null : 100d * (disk.TotalBytes - disk.AvailableBytes) / disk.TotalBytes,
            memoryValid ? Capacity(used!.Value, total!.Value) : null,
            disk is null ? null : $"{disk.Name} · {Capacity(disk.TotalBytes - disk.AvailableBytes, disk.TotalBytes)}");
    }

    private static string Capacity(long used, long total) => $"{used / 1073741824d:F1} / {total / 1073741824d:F1} GiB used";
}
