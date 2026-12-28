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
    public DeviceTelemetry? ReadLocalTelemetry() => telemetry?.Read();
    private readonly DeviceRole role;
    private readonly ScreenPermission screenPermission = new();
    private readonly ControlPermission controlPermission = new();
    private readonly AVSystem.Desktop.Devices.RemoteInputInjector input = new();
    private readonly SemaphoreSlim shareLock = new(1, 1);
    private ScreenViewHost? screenHost;
    private string? screenPeer;
    private readonly List<ScreenViewClient> viewers = [];
    public string ScreenStatus => screenHost == null || !screenPermission.Granted ? "Screen viewing is OFF. Pairing does not grant permission." :
        $"SCREEN VIEWING PERMISSION ON — {screenHost.Active} active viewer(s), {screenHost.Frames} captured replies, {screenHost.PayloadBytes} payload bytes. Only explicitly selected monitors are authorized. Terminate locally at any time.";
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
        if (Registry != null) Registry.AccessRevoked += id => {
            if (id == screenPeer) { screenPermission.Revoke(); _ = Task.Run(StopScreenSharingAsync); }
        };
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
            next = new(identity, role, Registry, telemetry.Read, () => screenPermission.Granted ? screenHost?.Address?.Port : null); await next.StartAsync(bind, port);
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
    public async Task AllowScreenSharingAsync(string peer, ScreenMonitor[] monitors, ScreenOptions options, int port)
    {
        if (role != DeviceRole.Podium || management == null || identity == null || Registry == null || !Registry.Trusted(peer) || !Registry.Snapshot().Any(p => p.Device.Id == peer && p.Device.Role == DeviceRole.MediaServer))
            throw new InvalidOperationException("Start Podium management and select its paired Media Server first.");
        options.Validate();
        if (port is < 1 or > 65535 || port == Port) throw new ArgumentException("Choose an unused screen TLS port, separate from management and timers.");
        await shareLock.WaitAsync().ConfigureAwait(false);
        try
        {
            screenPermission.Revoke(); if (screenHost != null) { await screenHost.DisposeAsync().ConfigureAwait(false); screenHost = null; }
            var capture = new AVSystem.Desktop.Devices.PhysicalScreenCapture(screenPermission);
            var next = new ScreenViewHost(Registry, screenPermission, controlPermission, capture.CaptureAsync, input.ApplyAsync);
            try { await next.StartAsync(Bind, port, identity).ConfigureAwait(false); if (!Registry.Trusted(peer)) throw new UnauthorizedAccessException("Device was revoked."); screenPermission.Allow(peer, monitors, options); screenPeer = peer; screenHost = next; }
            catch { await next.DisposeAsync().ConfigureAwait(false); throw; }
        }
        finally { shareLock.Release(); }
    }
    public async Task StopScreenSharingAsync()
    {
        screenPermission.Revoke(); controlPermission.Revoke(); await shareLock.WaitAsync().ConfigureAwait(false);
        try { if (screenHost != null) await screenHost.DisposeAsync().ConfigureAwait(false); screenHost = null; screenPeer = null; }
        finally { shareLock.Release(); }
    }
    public async Task AllowRemoteControlAsync(string peer, string[] monitors)
    {
        if (role != DeviceRole.Podium || screenHost == null || !screenPermission.Granted || Registry == null || !Registry.Trusted(peer)) throw new InvalidOperationException("Enable screen viewing first and select a trusted Media Server.");
        controlPermission.Allow(peer, monitors); await input.ApplyAsync(new(RemoteInputKind.ReleaseAll, ""), CancellationToken.None);
    }
    public void StopRemoteControl() { controlPermission.Revoke(); input.ApplyAsync(new(RemoteInputKind.ReleaseAll, ""), CancellationToken.None).GetAwaiter().GetResult(); }
    public string ControlStatus => controlPermission.Granted ? "REMOTE CONTROL ENABLED — local operator can terminate immediately." : "Remote control OFF — view-only by default.";
    public AVSystem.Desktop.Views.RemoteScreenWindow OpenRemoteView(string id)
    {
        if (role != DeviceRole.MediaServer || management == null || identity == null || Registry == null || !Registry.Trusted(id)) throw new InvalidOperationException("Start Media Server management and select a trusted Podium.");
        var peer = Registry.Snapshot().Single(p => p.Device.Id == id && p.Device.Role == DeviceRole.Podium);
        lock (viewers)
        {
            if (viewers.Count >= 4) throw new InvalidOperationException("Close a remote view before opening another (four-view budget).");
            var ownedIdentity = new X509Certificate2(identity);
            var client = new ScreenViewClient(ownedIdentity, id, () => management?.ScreenEndpoint(id), () => management != null && Registry.Trusted(id)); viewers.Add(client);
            var window = new AVSystem.Desktop.Views.RemoteScreenWindow(client, peer.Device.Name);
            window.Closed += (_, _) => { lock (viewers) viewers.Remove(client); ownedIdentity.Dispose(); }; return window;
        }
    }
    public string State(TrustedDevice peer) => peer.Revoked ? "Revoked" : Running && peer.LastSeenUtc >= started && DateTimeOffset.UtcNow - peer.LastSeenUtc < TimeSpan.FromSeconds(8) ? "Connected" : "Disconnected";
    public async Task StopAsync()
    {
        Busy = true;
        try { ScreenViewClient[] open; lock (viewers) open = viewers.ToArray(); await Task.WhenAll(open.Select(v => v.StopAsync())); await StopScreenSharingAsync(); if (discovery != null) await discovery.DisposeAsync(); discovery = null; if (management != null) await management.DisposeAsync(); management = null; if (telemetry != null) await telemetry.DisposeAsync(); telemetry = null; Status = "Stopped. Trust retained; all presence is disconnected. Presentation operation is unaffected."; }
        finally { Busy = false; }
    }
    public void Dispose()
    {
        // WPF exit is synchronous: all listener teardown runs off the UI synchronization context.
        Task.Run(StopAsync).GetAwaiter().GetResult(); identity?.Dispose();
    }
}
