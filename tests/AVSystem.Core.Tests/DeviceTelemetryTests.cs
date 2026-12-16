using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography.X509Certificates;
using AVSystem.Infrastructure.Devices;
using AVSystem.Infrastructure.Timers;

namespace AVSystem.Core.Tests;

public sealed class DeviceTelemetryTests
{
    private sealed class Clock : TimeProvider
    {
        public long Ticks;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => Ticks;
        public void Advance(int seconds) => Ticks += TimeSpan.FromSeconds(seconds).Ticks;
    }
    // Synthetic samples exist only in test fixtures; the desktop always uses WindowsDeviceTelemetry.
    private static DeviceTelemetry Fixture(Guid session, long sequence, string host = "TEST-ONLY-HOST") =>
        new(session, sequence, DateTimeOffset.UtcNow, host, "TEST-ONLY-VERSION", 25, 1024, 4096, false, DateTimeOffset.UtcNow,
            [new("TEST-DRIVE", 1000, 2000)], [new("TEST-DISPLAY", 1920, 1080, true)], "Test fixture, not hardware evidence");
    [Fact]
    public void Freshness_requires_advancing_samples_and_monotonic_receipt_not_remote_clock()
    {
        var clock = new Clock(); var cache = new DeviceHealthCache(clock); var session = Guid.NewGuid();
        Assert.False(cache.Read("peer").Fresh); Assert.Null(cache.Read("peer").Sample);
        var sample = Fixture(session, 1) with { SampledUtc = DateTimeOffset.UtcNow.AddYears(3) };
        cache.Record("peer", sample, 12.5); Assert.True(cache.Read("peer").Fresh);
        clock.Advance(4); cache.Record("peer", sample, 10); clock.Advance(4); cache.Record("peer", sample, 10);
        Assert.False(cache.Read("peer").Fresh); Assert.Null(cache.Read("peer").RoundTripMilliseconds);
        cache.Record("peer", sample with { Sequence = 2 }, 8); Assert.True(cache.Read("peer").Fresh);
        cache.Record("peer", sample, 8); Assert.Equal(2, cache.Read("peer").Sample!.Sequence);
        cache.Failed("peer"); Assert.False(cache.Read("peer").Fresh);
        cache.Record("peer", sample with { Session = Guid.NewGuid(), Sequence = 1 }, 7); Assert.True(cache.Read("peer").Fresh);
        cache.Remove("peer"); Assert.Null(cache.Read("peer").Sample);
    }
    [Fact]
    public void Unavailable_is_not_zero_and_invalid_telemetry_is_rejected()
    {
        var sample = Fixture(Guid.NewGuid(), 1);
        var unknown = sample with { CpuPercent = null, RamUsedBytes = null, RamTotalBytes = null, PowerPointRunning = null, Disks = null, Displays = null };
        unknown.Validate(); Assert.Null(unknown.CpuPercent); Assert.Null(unknown.PowerPointRunning);
        Assert.Throws<InvalidDataException>(() => (sample with { CpuPercent = 101 }).Validate());
        Assert.Throws<InvalidDataException>(() => (sample with { RamUsedBytes = 5000 }).Validate());
        Assert.Throws<InvalidDataException>(() => (sample with { Displays = [new("invalid", 0, 0, false)] }).Validate());
        Assert.Throws<InvalidDataException>(() => (sample with { Disks = [new("invalid", 2001, 2000)] }).Validate());
    }
    private static HttpClient Client(X509Certificate2 cert, string pin)
    {
        var handler = new HttpClientHandler { UseProxy = false }; handler.ClientCertificates.Add(cert);
        handler.ServerCertificateCustomValidationCallback = (_, remote, _, _) => TimerIdentity.Trusted(remote, pin);
        return new(handler) { Timeout = TimeSpan.FromSeconds(4) };
    }
    private static async Task Until(Func<bool> ready)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        while (!ready()) await Task.Delay(100, timeout.Token);
    }
    [Fact]
    public async Task Existing_heartbeat_protects_health_and_isolates_multiple_podiums_with_reconnect_and_revocation()
    {
        var root = Path.Combine(Path.GetTempPath(), "d2-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
        using var mCert = TimerIdentity.Create("D2-media"); using var aCert = TimerIdentity.Create("D2-podium-a"); using var bCert = TimerIdentity.Create("D2-podium-b");
        var mFile = Path.Combine(root, "m.json"); var aFile = Path.Combine(root, "a.json"); var bFile = Path.Combine(root, "b.json");
        var mReg = new DeviceRegistry(DeviceRole.MediaServer, mFile); var aReg = new DeviceRegistry(DeviceRole.Podium, aFile); var bReg = new DeviceRegistry(DeviceRole.Podium, bFile);
        var sessionA = Guid.NewGuid(); var sessionB = Guid.NewGuid(); long aSequence = 0, bSequence = 0;
        await using var media = new DeviceManagement(mCert, DeviceRole.MediaServer, mReg);
        await using var a = new DeviceManagement(aCert, DeviceRole.Podium, aReg, () => Fixture(sessionA, Interlocked.Increment(ref aSequence), "TEST-PODIUM-A"));
        var b = new DeviceManagement(bCert, DeviceRole.Podium, bReg, () => Fixture(sessionB, Interlocked.Increment(ref bSequence), "TEST-PODIUM-B"));
        try
        {
            await media.StartAsync(IPAddress.Loopback, 0); await a.StartAsync(IPAddress.Loopback, 0); await b.StartAsync(IPAddress.Loopback, 0);
            using var untrusted = Client(mCert, a.Id);
            Assert.Equal(HttpStatusCode.Unauthorized, (await untrusted.GetAsync(new Uri(a.Address!, "d1/heartbeat"))).StatusCode);
            Assert.Null((await untrusted.GetFromJsonAsync<DeviceDescriptor>(new Uri(a.Address!, "d1/identity")))!.Health);
            // Explicit fixture trust: D1's human approval flow is covered by DeviceManagementTests.
            mReg.Trust(a.Description, a.Address!.AbsoluteUri); mReg.Trust(b.Description, b.Address!.AbsoluteUri);
            aReg.Trust(media.Description, media.Address!.AbsoluteUri); bReg.Trust(media.Description, media.Address!.AbsoluteUri);
            await Until(() => media.Health(a.Id).Fresh && media.Health(b.Id).Fresh);
            Assert.Equal("TEST-PODIUM-A", media.Health(a.Id).Sample!.Hostname); Assert.Equal("TEST-PODIUM-B", media.Health(b.Id).Sample!.Hostname);
            Assert.NotNull(media.Health(a.Id).RoundTripMilliseconds);
            Assert.DoesNotContain("TEST-PODIUM", File.ReadAllText(mFile)); Assert.DoesNotContain("\"Health\"", File.ReadAllText(mFile));
            Assert.False(a.Health(media.Id).Fresh); // A D1-only sender has no simulated health fallback.
            var port = b.Address.Port; await b.DisposeAsync(); await Until(() => !media.Health(b.Id).Fresh);
            Assert.True(media.Health(a.Id).Fresh); // One offline peer does not stall another.
            sessionB = Guid.NewGuid(); bSequence = 0;
            b = new(bCert, DeviceRole.Podium, bReg, () => Fixture(sessionB, Interlocked.Increment(ref bSequence), "TEST-PODIUM-B"));
            await b.StartAsync(IPAddress.Loopback, port);
            await Until(() => media.Health(b.Id).Fresh && media.Health(b.Id).Sample!.Session == sessionB);
            await media.UnpairAsync(a.Id); Assert.Null(media.Health(a.Id).Sample); Assert.True(media.Health(b.Id).Fresh);
        }
        finally
        {
            await b.DisposeAsync(); await a.DisposeAsync(); await media.DisposeAsync();
            File.Delete(mFile); File.Delete(aFile); File.Delete(bFile); Directory.Delete(root);
        }
    }
}
