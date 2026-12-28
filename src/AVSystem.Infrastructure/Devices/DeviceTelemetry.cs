using System.Diagnostics;

namespace AVSystem.Infrastructure.Devices;

public sealed record DeviceDiskTelemetry(string Name, long AvailableBytes, long TotalBytes);
public sealed record DeviceDisplayTelemetry(string Name, int Width, int Height, bool Primary);
/// <summary>Read-only OS observations, sent only on the existing trusted heartbeat. Null means unavailable, never zero.</summary>
public sealed record DeviceTelemetry(Guid Session, long Sequence, DateTimeOffset SampledUtc, string Hostname, string ApplicationVersion,
    double? CpuPercent, long? RamUsedBytes, long? RamTotalBytes, bool? PowerPointRunning,
    DateTimeOffset? InventoryUtc, DeviceDiskTelemetry[]? Disks, DeviceDisplayTelemetry[]? Displays, string Notes,
    DeviceConnectivity? Connectivity = null)
{
    public void Validate()
    {
        Connectivity?.Validate();
        if (Session == Guid.Empty || Sequence < 1 || string.IsNullOrWhiteSpace(Hostname) || Hostname.Length > 255 ||
            string.IsNullOrWhiteSpace(ApplicationVersion) || ApplicationVersion.Length > 128 || Notes == null || Notes.Length > 512 ||
            CpuPercent is { } cpu && (!double.IsFinite(cpu) || cpu is < 0 or > 100) ||
            RamUsedBytes < 0 || RamTotalBytes <= 0 || RamUsedBytes > RamTotalBytes ||
            Disks is { Length: > 16 } || Displays is { Length: > 32 } ||
            Disks?.Any(d => d == null || string.IsNullOrEmpty(d.Name) || d.Name.Length > 32 || d.AvailableBytes < 0 || d.TotalBytes <= 0 || d.AvailableBytes > d.TotalBytes) == true ||
            Displays?.Any(d => d == null || string.IsNullOrEmpty(d.Name) || d.Name.Length > 512 || d.Width is < 1 or > 32768 || d.Height is < 1 or > 32768) == true)
            throw new InvalidDataException("Invalid health observation.");
    }
}
public sealed record DeviceHealthReading(DeviceTelemetry? Sample, bool Fresh, string Status, DateTimeOffset? ReceivedUtc, double? RoundTripMilliseconds, double? AgeSeconds);

// Freshness uses local monotonic receipt AND sample progression, independent of remote wall-clock skew.
public sealed class DeviceHealthCache(TimeProvider? clock = null)
{
    private readonly TimeProvider time = clock ?? TimeProvider.System;
    private readonly object gate = new();
    private sealed record Entry(DeviceTelemetry Sample, long Received, long Progressed, DateTimeOffset ReceivedUtc, double RoundTrip, bool Failed);
    private readonly Dictionary<string, Entry> entries = [];
    public void Record(string id, DeviceTelemetry sample, double roundTripMilliseconds)
    {
        sample.Validate();
        if (!double.IsFinite(roundTripMilliseconds) || roundTripMilliseconds < 0) throw new InvalidDataException("Invalid round trip.");
        lock (gate)
        {
            entries.TryGetValue(id, out var prior);
            if (prior != null && prior.Sample.Session == sample.Session && sample.Sequence < prior.Sample.Sequence) return;
            var now = time.GetTimestamp();
            var progressed = prior == null || prior.Sample.Session != sample.Session || sample.Sequence > prior.Sample.Sequence ? now : prior.Progressed;
            entries[id] = new(sample, now, progressed, time.GetUtcNow(), roundTripMilliseconds, false);
        }
    }
    public void Failed(string id) { lock (gate) { if (entries.TryGetValue(id, out var prior)) entries[id] = prior with { Failed = true }; } }
    public void Remove(string id) { lock (gate) entries.Remove(id); }
    public DeviceHealthReading Read(string id)
    {
        lock (gate)
        {
            if (!entries.TryGetValue(id, out var value)) return new(null, false, "Unavailable — no authenticated telemetry", null, null, null);
            var age = time.GetElapsedTime(value.Received).TotalSeconds;
            var fresh = !value.Failed && age < 8 && time.GetElapsedTime(value.Progressed).TotalSeconds < 8;
            return new(value.Sample, fresh, fresh ? "Fresh" : value.Failed ? "Stale — health request failed" : "Stale — no advancing sample", value.ReceivedUtc, fresh ? value.RoundTrip : null, age);
        }
    }
}
