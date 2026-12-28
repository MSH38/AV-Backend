using System.Diagnostics;
using System.Runtime.InteropServices;

namespace AVSystem.Infrastructure.Devices;

// One background sampler per management service, shared by all authenticated peers; no WMI, COM or input control.
public sealed class WindowsDeviceTelemetry : IAsyncDisposable
{
    private readonly CancellationTokenSource stopping = new();
    private readonly Task sampling;
    private DeviceTelemetry? latest;
    private readonly Guid session = Guid.NewGuid();
    private long sequence;
    private ulong? priorIdle, priorKernel, priorUser;
    private DeviceDiskTelemetry[]? disks;
    private DeviceDisplayTelemetry[]? displays;
    private DateTimeOffset? inventoryUtc;
    private long inventoryTimestamp;
    public WindowsDeviceTelemetry(string applicationVersion, Func<DeviceDisplayTelemetry[]?> displaysProvider)
    {
        sampling = Task.Run(async () => {
            using var client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false });
            var internet = new DeviceConnection(Detail: "HTTPS probe not configured");
            Task<DeviceConnection>? pendingProbe = null;
            long probeStarted = 0;
            var configured = Uri.TryCreate(Environment.GetEnvironmentVariable("TECHNITE_CONNECTIVITY_PROBE"), UriKind.Absolute, out var endpoint);
            try
            {
            while (!stopping.IsCancellationRequested)
            {
                if (pendingProbe is { IsCompleted: true })
                {
                    internet = await pendingProbe.ConfigureAwait(false);
                    pendingProbe = null;
                }
                if (configured && pendingProbe is null && (probeStarted == 0 || Stopwatch.GetElapsedTime(probeStarted) >= TimeSpan.FromSeconds(30)))
                {
                    probeStarted = Stopwatch.GetTimestamp();
                    pendingProbe = DeviceConnectivity.ProbeInternetAsync(client, endpoint!, stopping.Token);
                }
                var notes = new List<string>(); double? cpu = null; long? used = null, total = null; bool? powerpoint = null;
                if (OperatingSystem.IsWindows())
                {
                    if (GetSystemTimes(out var idle, out var kernel, out var user))
                    {
                        var i = idle.Value; var k = kernel.Value; var u = user.Value;
                        if (priorIdle is { } pi && priorKernel is { } pk && priorUser is { } pu && i >= pi && k >= pk && u >= pu)
                        {
                            var delta = k - pk + u - pu; var idleDelta = i - pi;
                            if (delta > 0 && idleDelta <= delta) cpu = 100d * (delta - idleDelta) / delta;
                        }
                        priorIdle = i; priorKernel = k; priorUser = u;
                    }
                    var memory = new MemoryStatus { Length = (uint)Marshal.SizeOf<MemoryStatus>() };
                    if (GlobalMemoryStatusEx(ref memory) && memory.TotalPhysical > 0 && memory.AvailablePhysical <= memory.TotalPhysical && memory.TotalPhysical <= long.MaxValue)
                    { total = (long)memory.TotalPhysical; used = (long)(memory.TotalPhysical - memory.AvailablePhysical); }
                }
                if (cpu == null) notes.Add("CPU warming up or unavailable");
                if (used == null) notes.Add("System memory unavailable");
                try
                {
                    var processes = Process.GetProcessesByName("POWERPNT");
                    try { powerpoint = processes.Length != 0; } finally { foreach (var process in processes) process.Dispose(); }
                }
                catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException or NotSupportedException) { notes.Add("PowerPoint process status unavailable"); }
                var now = DateTimeOffset.UtcNow;
                if (inventoryUtc == null || Stopwatch.GetElapsedTime(inventoryTimestamp) >= TimeSpan.FromSeconds(10))
                {
                    try
                    {
                        var found = new List<DeviceDiskTelemetry>();
                        foreach (var drive in DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed).Take(16))
                        {
                            try { if (drive.IsReady) found.Add(new(drive.Name, drive.AvailableFreeSpace, drive.TotalSize)); }
                            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { notes.Add("A local disk is unavailable"); }
                        }
                        disks = found.ToArray();
                    }
                    catch (Exception e) when (e is IOException or UnauthorizedAccessException) { disks = null; }
                    try { displays = displaysProvider()?.Take(32).ToArray(); }
                    catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { displays = null; }
                    inventoryUtc = now;
                    inventoryTimestamp = Stopwatch.GetTimestamp();
                }
                if (disks == null) notes.Add("Disk inventory unavailable");
                if (displays == null) notes.Add("Display inventory unavailable");
                Volatile.Write(ref latest, new(session, ++sequence, now, Environment.MachineName, applicationVersion, cpu, used, total, powerpoint, inventoryUtc, disks, displays, string.Join("; ", notes),
                    new(DeviceConnectivity.LocalLink(), internet)));
                try { await Task.Delay(TimeSpan.FromSeconds(2), stopping.Token); } catch (OperationCanceledException) { }
            }
            }
            finally
            {
                if (pendingProbe != null)
                    try { await pendingProbe.ConfigureAwait(false); } catch (OperationCanceledException) when (stopping.IsCancellationRequested) { }
            }
        });
    }
    public DeviceTelemetry? Read() => Volatile.Read(ref latest);
    public async ValueTask DisposeAsync() { stopping.Cancel(); await sampling.ConfigureAwait(false); }
    [StructLayout(LayoutKind.Sequential)] private struct NativeTime { public uint Low, High; public readonly ulong Value => ((ulong)High << 32) | Low; }
    [StructLayout(LayoutKind.Sequential)] private struct MemoryStatus
    {
        public uint Length, Load;
        public ulong TotalPhysical, AvailablePhysical, TotalPage, AvailablePage, TotalVirtual, AvailableVirtual, AvailableExtended;
    }
    [DllImport("kernel32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool GetSystemTimes(out NativeTime idle, out NativeTime kernel, out NativeTime user);
    [DllImport("kernel32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);
}
