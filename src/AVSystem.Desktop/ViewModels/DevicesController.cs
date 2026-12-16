using System.Net;
using System.Security.Cryptography.X509Certificates;
using AVSystem.Infrastructure.Devices;
using AVSystem.Infrastructure.Timers;

namespace AVSystem.Desktop.ViewModels;

public sealed class DevicesController : IDisposable
{
    private X509Certificate2? identity;
    private DeviceDiscovery? discovery;
    private DeviceManagement? management;
    private WindowsDeviceTelemetry? telemetry;
    private readonly DeviceRole role;
    private DateTimeOffset started;
    public DeviceRegistry? Registry { get; private set; }
    public DeviceRole Role => role;
    public string Name => Registry?.Name ?? Environment.MachineName + " " + role;
    public string Identity => identity == null ? "Start device management to load this device's existing certificate identity." : TimerIdentity.Id(identity);
    public string Status { get; private set; } = "Stopped. Start explicitly on a selected local IP. No firewall rules are changed.";
    public bool Running => management != null;
    public bool Busy { get; private set; }
    public bool GuideExpanded { get; set; }
    public IPAddress Bind { get; private set; } = IPAddress.Loopback;
    public int Port { get; private set; } = 7445;
    public IReadOnlyList<DeviceCandidate> Candidates { get; private set; } = [];
    public IReadOnlyList<PendingDevice> Pending => management?.Pending ?? [];
    public IReadOnlyList<DeviceCandidate> Awaiting => management?.AwaitingApproval ?? [];
    public DeviceHealthReading Health(string id) => management?.Health(id) ?? new(null, false, "Offline — management stopped", null, null, null);
    public DevicesController(DeviceRole role = DeviceRole.MediaServer)
    {
        this.role = role;
        try { Registry = new(role); } catch (Exception e) when (e is System.IO.IOException or System.Text.Json.JsonException or UnauthorizedAccessException or ArgumentException) { Status = "Device registry could not be loaded. No trust granted; repair local storage before starting."; }
    }
    public async Task StartAsync(string name, IPAddress bind, int port)
    {
        if (Running || Busy) return;
        Busy = true;
        DeviceManagement? next = null;
        try
        {
            if (Registry == null) throw new InvalidOperationException("Registry unavailable.");
            Registry.Rename(name); identity ??= TimerIdentity.Local(role == DeviceRole.Podium ? "Podium" : "MediaServer");
            telemetry = new(typeof(DevicesController).Assembly.GetName().Version?.ToString() ?? "Unknown", () => {
                var displays = AVSystem.Desktop.Timers.PhysicalDisplays.Enumerate();
                return displays.Count == 0 ? null : displays.Select(d => new DeviceDisplayTelemetry(d.Name, d.Width, d.Height, d.Primary)).ToArray();
            });
            next = new(identity, role, Registry, telemetry.Read); await next.StartAsync(bind, port);
            management = next; next = null; Bind = bind; Port = management.Address!.Port; started = DateTimeOffset.UtcNow;
            try { discovery = new(); discovery.Start(bind, () => management!.Description); Status = "Management and LAN discovery listening. Untrusted announcements never grant access."; }
            catch (System.Net.Sockets.SocketException) { discovery = null; Status = "Secure management online; discovery UDP port unavailable. Use manual IP connection."; }
        }
        catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException or System.Security.Cryptography.CryptographicException or System.Net.Sockets.SocketException)
        { Status = "Could not start management: " + e.Message; }
        finally { if (next != null) await next.DisposeAsync(); if (management == null && telemetry != null) { await telemetry.DisposeAsync(); telemetry = null; } Busy = false; }
    }
    public void Rename(string name) { if (Registry == null) throw new InvalidOperationException("Registry unavailable."); Registry.Rename(name); }
    public async Task DiscoverAsync()
    {
        if (Busy || !Running) return; Busy = true;
        try { Candidates = (await DeviceDiscovery.ScanAsync(Bind)).Where(c => c.Device.Id != Identity && c.Device.Role != role).ToArray(); Status = $"{Candidates.Count} unverified discovery hints. Inspect TLS identity before pairing. Manual IP works across routed LANs."; }
        finally { Busy = false; }
    }
    public async Task<DeviceCandidate> InspectAsync(string address)
    {
        if (management == null) throw new InvalidOperationException("Start management first.");
        var peer = await management.ProbeAsync(address);
        Candidates = Candidates.Where(c => c.Device.Id != peer.Device.Id).Append(peer).ToArray();
        Status = "TLS identity inspected, but NOT trusted. Compare the full fingerprint on the other device before requesting pairing.";
        return peer;
    }
    public async Task RequestAsync(DeviceCandidate peer) { if (management == null) throw new InvalidOperationException("Start management first."); await management.RequestPairAsync(peer); Status = management.Status; }
    public void Approve(string id) { if (management == null) throw new InvalidOperationException("Start management first."); management.Approve(id); Status = "Approved locally. Awaiting authenticated heartbeat from the peer."; }
    public void Reject(string id) => management?.Reject(id);
    public async Task UnpairAsync(string id)
    {
        if (management != null) { await management.UnpairAsync(id); Status = management.Status; }
        else { Registry?.Revoke(id); Status = "Access revoked locally."; }
    }
    public string State(TrustedDevice peer) => peer.Revoked ? "Revoked" : Running && peer.LastSeenUtc >= started && DateTimeOffset.UtcNow - peer.LastSeenUtc < TimeSpan.FromSeconds(8) ? "Connected" : "Disconnected";
    public async Task StopAsync()
    {
        Busy = true;
        try { if (discovery != null) await discovery.DisposeAsync(); discovery = null; if (management != null) await management.DisposeAsync(); management = null; if (telemetry != null) await telemetry.DisposeAsync(); telemetry = null; Status = "Stopped. Trust retained; all presence is disconnected. Presentation operation is unaffected."; }
        finally { Busy = false; }
    }
    public void Dispose()
    {
        // WPF exit is synchronous: all listener teardown runs off the UI synchronization context.
        Task.Run(StopAsync).GetAwaiter().GetResult(); identity?.Dispose();
    }
}
