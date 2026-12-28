using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Security.Cryptography.X509Certificates;
using AVSystem.Infrastructure.Devices;
using AVSystem.Infrastructure.Timers;

namespace AVSystem.Core.Tests;

public sealed class DeviceManagementTests
{
    private sealed class NonPumpingContext : SynchronizationContext { public override void Post(SendOrPostCallback callback, object? state) { } }
    private static HttpClient Client(X509Certificate2 identity, string pin)
    {
        var handler = new HttpClientHandler { UseProxy = false, AllowAutoRedirect = false };
        handler.ClientCertificates.Add(identity);
        handler.ServerCertificateCustomValidationCallback = (_, cert, _, _) => TimerIdentity.Trusted(cert, pin);
        return new(handler) { Timeout = TimeSpan.FromSeconds(4) };
    }
    private static async Task Until(Func<bool> condition)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        while (!condition()) await Task.Delay(100, timeout.Token);
    }
    [Fact]
    public async Task Real_mutual_tls_pairing_requires_local_approval_supports_multiple_podiums_reconnects_and_revokes()
    {
        var root = Path.Combine(Path.GetTempPath(), "d1-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
        using var mCert = TimerIdentity.Create("D1-test-media"); using var pCert = TimerIdentity.Create("D1-test-podium"); using var p2Cert = TimerIdentity.Create("D1-test-podium-2");
        var mFile = Path.Combine(root, "media.json"); var pFile = Path.Combine(root, "podium.json"); var p2File = Path.Combine(root, "podium2.json");
        var mReg = new DeviceRegistry(DeviceRole.MediaServer, mFile); var pReg = new DeviceRegistry(DeviceRole.Podium, pFile);
        await using var media = new DeviceManagement(mCert, DeviceRole.MediaServer, mReg);
        var podium = new DeviceManagement(pCert, DeviceRole.Podium, pReg);
        await using var podium2 = new DeviceManagement(p2Cert, DeviceRole.Podium, new(DeviceRole.Podium, p2File));
        try
        {
            await media.StartAsync(IPAddress.Loopback, 0); await podium.StartAsync(IPAddress.Loopback, 0); await podium2.StartAsync(IPAddress.Loopback, 0);
            var peer = await media.ProbeAsync(podium.Address!.AbsoluteUri);
            Assert.Equal(podium.Id, peer.Device.Id); Assert.False(mReg.Trusted(podium.Id)); Assert.Empty(podium.Pending);
            using var untrusted = Client(mCert, podium.Id);
            Assert.Equal(HttpStatusCode.Unauthorized, (await untrusted.GetAsync(new Uri(podium.Address, "d1/heartbeat"))).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await untrusted.GetAsync(new Uri(podium.Address, "remote-input"))).StatusCode);
            await media.RequestPairAsync(peer); Assert.Single(podium.Pending); Assert.False(pReg.Trusted(media.Id));
            podium.Reject(media.Id); Assert.Empty(podium.Pending);
            await media.RequestPairAsync(peer); podium.Approve(media.Id);
            await Until(() => mReg.Trusted(podium.Id) && mReg.Snapshot().Any(d => d.Device.Id == podium.Id && d.LastSeenUtc != null));
            var peer2 = await media.ProbeAsync(podium2.Address!.AbsoluteUri); await media.RequestPairAsync(peer2); podium2.Approve(media.Id);
            await Until(() => mReg.Trusted(podium2.Id)); Assert.Equal(2, mReg.Snapshot().Count(d => !d.Revoked));
            Assert.Equal(2, new DeviceRegistry(DeviceRole.MediaServer, mFile).Snapshot().Count(d => !d.Revoked));
            using (var wrongPin = Client(mCert, new string('0', 64))) await Assert.ThrowsAsync<HttpRequestException>(() => wrongPin.GetAsync(new Uri(podium.Address, "d1/identity")));
            var port = podium.Address.Port; await podium.DisposeAsync(); var restartAt = DateTimeOffset.UtcNow;
            pReg = new(DeviceRole.Podium, pFile); podium = new(pCert, DeviceRole.Podium, pReg); await podium.StartAsync(IPAddress.Loopback, port);
            await Until(() => mReg.Snapshot().Single(d => d.Device.Id == podium.Id).LastSeenUtc > restartAt);
            await media.UnpairAsync(podium.Id);
            Assert.True(mReg.Revoked(podium.Id)); Assert.True(new DeviceRegistry(DeviceRole.MediaServer, mFile).Revoked(podium.Id));
            using var revoked = Client(pCert, media.Id);
            Assert.Equal(HttpStatusCode.Unauthorized, (await revoked.GetAsync(new Uri(media.Address!, "d1/heartbeat"))).StatusCode);
            Assert.False(mReg.Trusted(podium.Id)); Assert.True(mReg.Trusted(podium2.Id));
        }
        finally
        {
            await podium.DisposeAsync();
            await podium2.DisposeAsync(); await media.DisposeAsync();
            // Each fixture owns these exact files; no broad recursive deletion.
            File.Delete(mFile); File.Delete(pFile); File.Delete(p2File); Directory.Delete(root);
        }
    }
    [Fact]
    public async Task Udp_discovery_is_nonce_scoped_and_never_creates_trust()
    {
        using var reserve = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0)); var port = ((IPEndPoint)reserve.Client.LocalEndPoint!).Port; reserve.Dispose();
        var descriptor = new DeviceDescriptor(new string('A', 64), "Fictional discovery receiver", DeviceRole.Podium, 7445);
        await using var discovery = new DeviceDiscovery(); discovery.Start(IPAddress.Loopback, () => descriptor, port);
        var found = await DeviceDiscovery.ScanAsync(IPAddress.Loopback, port: port);
        Assert.Equal(descriptor, Assert.Single(found).Device);
        Assert.False(DeviceDiscovery.Compatible(new("OTHER", 1, "reply", Guid.NewGuid().ToString("N"), descriptor)));
        Assert.False(DeviceDiscovery.Compatible(new("TECHNITE_AV_D1", 2, "reply", Guid.NewGuid().ToString("N"), descriptor)));
        Assert.False(DeviceDiscovery.SameSubnet(IPAddress.Parse("192.168.1.2"), IPAddress.Parse("192.168.2.3"), IPAddress.Parse("255.255.255.0")));
    }

    [Fact]
    public async Task Discovery_on_silent_loopback_is_bounded_and_can_be_canceled()
    {
        using var silent = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        int port = ((IPEndPoint)silent.Client.LocalEndPoint!).Port;
        using var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(150));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            DeviceDiscovery.ScanAsync(IPAddress.Loopback, cancellation.Token, port));
        Assert.Empty(await DeviceDiscovery.ScanAsync(IPAddress.Loopback, port: port).WaitAsync(TimeSpan.FromSeconds(5)));
        silent.Dispose();
        Assert.Empty(await DeviceDiscovery.ScanAsync(IPAddress.Loopback, port: port).WaitAsync(TimeSpan.FromSeconds(5)));
    }
    [Theory]
    [InlineData("http://192.168.1.1:7445")]
    [InlineData("https://example.com")]
    [InlineData("https://8.8.8.8:7445")]
    [InlineData("https://192.168.1.2:7445/timer")]
    [InlineData("https://user:secret@192.168.1.2:7445")]
    public void Manual_addresses_reject_internet_credentials_and_non_management_routes(string value) => Assert.Throws<ArgumentException>(() => DeviceRegistry.Address(value));
    [Fact]
    public void Persistent_registry_is_atomic_fail_closed_and_revocation_is_visible_to_existing_timer_instances()
    {
        var root = Path.Combine(Path.GetTempPath(), "d1-registry-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
        var file = Path.Combine(root, "devices.json");
        try
        {
            var registry = new DeviceRegistry(DeviceRole.MediaServer, file); registry.Rename("Hall A Media Server");
            var peer = new DeviceDescriptor(new string('B', 64), "Podium East", DeviceRole.Podium, 7445);
            registry.Trust(peer, "https://192.168.1.4:7445"); var timerView = new DeviceRegistry(DeviceRole.MediaServer, file);
            Assert.Equal("Hall A Media Server", timerView.Name); Assert.True(timerView.Trusted(peer.Id));
            registry.Seen(peer.Id, peer with { Name = "Podium East renamed" });
            Assert.Equal("Podium East renamed", registry.Snapshot().Single().Device.Name);
            Assert.Throws<InvalidDataException>(() => registry.Seen(peer.Id, peer with { Role = DeviceRole.MediaServer }));
            registry.Revoke(peer.Id); Assert.True(timerView.Revoked(peer.Id));
            File.WriteAllText(file, "broken"); Assert.True(timerView.Revoked(peer.Id));
            Assert.Throws<System.Text.Json.JsonException>(() => new DeviceRegistry(DeviceRole.MediaServer, file));
        }
        finally { File.Delete(file); Directory.Delete(root); }
    }
    [Fact]
    public async Task Revocation_stops_existing_timer_sender_before_any_network_or_timer_publication()
    {
        using var identity = TimerIdentity.Create("D1-revoked-source"); string? status = null;
        await TimerSender.Run(new Uri("wss://127.0.0.1:1/timer"), identity, new string('A', 64),
            () => throw new InvalidOperationException("Must not read timer state after revocation."), _ => throw new InvalidOperationException(), value => status = value,
            CancellationToken.None, accessAllowed: () => false);
        Assert.Contains("revoked", status!);
    }
    [Fact]
    public async Task Revoked_timer_receiver_rejects_even_the_previously_pinned_client_certificate()
    {
        using var server = TimerIdentity.Create("D1-revoked-receiver"); using var source = TimerIdentity.Create("D1-former-authority");
        await using var receiver = new TimerReceiverHost();
        await receiver.Start(IPAddress.Loopback, 0, server, TimerIdentity.Id(source),
            _ => throw new InvalidOperationException("A revoked client must not deliver timer state."),
            () => throw new InvalidOperationException("A revoked client must not establish a timer session."), () => { }, accessAllowed: () => false);
        using var socket = new System.Net.WebSockets.ClientWebSocket(); socket.Options.ClientCertificates.Add(source);
        socket.Options.RemoteCertificateValidationCallback = (_, cert, _, _) => TimerIdentity.Trusted(cert, TimerIdentity.Id(server));
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(6));
        var address = new UriBuilder(receiver.Addresses.Single()) { Scheme = "wss", Path = "/timer" }.Uri;
        await Assert.ThrowsAsync<System.Net.WebSockets.WebSocketException>(() => socket.ConnectAsync(address, timeout.Token));
    }
    [Fact]
    public async Task Management_shutdown_does_not_need_the_desktop_dispatcher_to_pump()
    {
        using var cert = TimerIdentity.Create("D1-shutdown");
        var root = Path.Combine(Path.GetTempPath(), "d1-exit-" + Guid.NewGuid().ToString("N")); var file = Path.Combine(root, "registry.json");
        var registry = new DeviceRegistry(DeviceRole.Podium, file); var service = new DeviceManagement(cert, DeviceRole.Podium, registry);
#pragma warning disable xUnit1031 // Intentionally models WPF's synchronous shutdown without pumping UI continuations.
        await Task.Run(() => {
            var previous = SynchronizationContext.Current; SynchronizationContext.SetSynchronizationContext(new NonPumpingContext());
            try { service.StartAsync(IPAddress.Loopback, 0).GetAwaiter().GetResult(); service.DisposeAsync().AsTask().GetAwaiter().GetResult(); }
            finally { SynchronizationContext.SetSynchronizationContext(previous); }
        }).WaitAsync(TimeSpan.FromSeconds(10));
#pragma warning restore xUnit1031
        File.Delete(file); Directory.Delete(root);
    }
}
