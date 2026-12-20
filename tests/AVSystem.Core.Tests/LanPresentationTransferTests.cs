using System.Net;
using System.Security.Cryptography.X509Certificates;
using AVSystem.Core.Domain;
using AVSystem.Infrastructure.Devices;
using AVSystem.Infrastructure.Persistence.Local;
using AVSystem.Infrastructure.Timers;
using Microsoft.EntityFrameworkCore;
using InfraDeviceRole = AVSystem.Infrastructure.Devices.DeviceRole;

namespace AVSystem.Core.Tests;

public sealed class LanPresentationTransferTests
{
    [Fact]
    public async Task Authenticated_loopback_transfer_verifies_bytes_and_persists_destination_readiness()
    {
        await using var fixture = await Fixture.CreateAsync(new PassingScanner());
        using var mediaCert = TimerIdentity.Create("D5-media");
        using var podiumCert = TimerIdentity.Create("D5-podium");
        var mediaRegistry = new DeviceRegistry(InfraDeviceRole.MediaServer, fixture.MediaRegistryPath);
        var podiumRegistry = new DeviceRegistry(InfraDeviceRole.Podium, fixture.PodiumRegistryPath);
        await fixture.SetDeviceIdentitiesAsync(TimerIdentity.Id(mediaCert), TimerIdentity.Id(podiumCert));
        var receiver = new LocalLanPresentationTransferReceiver(() => new LocalDbContext(fixture.Options), fixture.DestinationRoot, TimerIdentity.Id(podiumCert), new PassingScanner());
        await using var podium = new DeviceManagement(podiumCert, InfraDeviceRole.Podium, podiumRegistry, transferReceiver: receiver);
        await using var media = new DeviceManagement(mediaCert, InfraDeviceRole.MediaServer, mediaRegistry);
        await podium.StartAsync(IPAddress.Loopback, 0); await media.StartAsync(IPAddress.Loopback, 0);
        mediaRegistry.Trust(podium.Description, podium.Address!.AbsoluteUri); podiumRegistry.Trust(media.Description, media.Address!.AbsoluteUri);

        var transport = new LanPresentationTransferTransport(mediaCert, mediaRegistry, id => id == fixture.PodiumDeviceId ? (TimerIdentity.Id(podiumCert), podium.Address!.AbsoluteUri) : null);
        var sync = new DurableSynchronizationService(transport, new PresentationImportReadinessService(scanner: new PassingScanner()), new DurableSynchronizationOptions(MaxAttempts: 1));
        await using var db = new LocalDbContext(fixture.Options);
        var queue = await sync.EnqueueAsync(db, fixture.SourceRoot, fixture.VersionId, fixture.PodiumDeviceId, fixture.HallId);
        Assert.Equal(1, await sync.RunPendingAsync(db, fixture.SourceRoot));
        var completed = await db.SyncQueue.SingleAsync(x => x.Id == queue.Id);
        Assert.True(completed.State == LocalSyncState.Succeeded, completed.LastError);
        var destination = Path.Combine(fixture.DestinationRoot, fixture.RelativePath.Replace('/', Path.DirectorySeparatorChar));
        Assert.True(File.Exists(destination));
        Assert.Equal(fixture.Hash, await HashAsync(destination));
        Assert.Equal("Succeeded", (await db.TransferAttempts.SingleAsync(x => x.Id == queue.Id)).State);
    }

    [Fact]
    public async Task Receiver_rejects_transfer_without_explicit_transfer_permission_and_without_antivirus()
    {
        await using var fixture = await Fixture.CreateAsync(new PassingScanner());
        using var mediaCert = TimerIdentity.Create("D5-media-denied");
        using var podiumCert = TimerIdentity.Create("D5-podium-denied");
        await fixture.SetDeviceIdentitiesAsync(TimerIdentity.Id(mediaCert), TimerIdentity.Id(podiumCert), targetCanTransfer: false);
        var mediaRegistry = new DeviceRegistry(InfraDeviceRole.MediaServer, fixture.MediaRegistryPath);
        var podiumRegistry = new DeviceRegistry(InfraDeviceRole.Podium, fixture.PodiumRegistryPath);
        var receiver = new LocalLanPresentationTransferReceiver(() => new LocalDbContext(fixture.Options), fixture.DestinationRoot, TimerIdentity.Id(podiumCert), new PassingScanner());
        await using var podium = new DeviceManagement(podiumCert, InfraDeviceRole.Podium, podiumRegistry, transferReceiver: receiver);
        await using var media = new DeviceManagement(mediaCert, InfraDeviceRole.MediaServer, mediaRegistry);
        await podium.StartAsync(IPAddress.Loopback, 0); await media.StartAsync(IPAddress.Loopback, 0);
        mediaRegistry.Trust(podium.Description, podium.Address!.AbsoluteUri); podiumRegistry.Trust(media.Description, media.Address!.AbsoluteUri);
        var transport = new LanPresentationTransferTransport(mediaCert, mediaRegistry, id => (TimerIdentity.Id(podiumCert), podium.Address!.AbsoluteUri));
        var sync = new DurableSynchronizationService(transport, new PresentationImportReadinessService(scanner: new PassingScanner()), new DurableSynchronizationOptions(MaxAttempts: 1));
        await using var db = new LocalDbContext(fixture.Options);
        var queue = await sync.EnqueueAsync(db, fixture.SourceRoot, fixture.VersionId, fixture.PodiumDeviceId, fixture.HallId);
        Assert.Equal(1, await sync.RunPendingAsync(db, fixture.SourceRoot));
        Assert.Equal(LocalSyncState.Failed, (await db.SyncQueue.SingleAsync(x => x.Id == queue.Id)).State);
        Assert.False(File.Exists(Path.Combine(fixture.DestinationRoot, fixture.RelativePath.Replace('/', Path.DirectorySeparatorChar))));
    }

    [Fact]
    public async Task Receiver_rejects_replacement_when_a_presentation_is_open()
    {
        await using var fixture = await Fixture.CreateAsync(new PassingScanner());
        using var sourceCert = TimerIdentity.Create("D5-active-source");
        using var destinationCert = TimerIdentity.Create("D5-active-destination");
        await fixture.SetDeviceIdentitiesAsync(TimerIdentity.Id(sourceCert), TimerIdentity.Id(destinationCert));
        await using (var db = new LocalDbContext(fixture.Options))
        {
            db.PresentationRuntimeStates.Add(new LocalPresentationRuntimeState { LocalPresentationId = fixture.PresentationId, OpenedVersionId = fixture.VersionId });
            await db.SaveChangesAsync();
        }
        var receiver = new LocalLanPresentationTransferReceiver(() => new LocalDbContext(fixture.Options), fixture.DestinationRoot, TimerIdentity.Id(destinationCert), new PassingScanner());
        var metadata = new LanTransferMetadata(Guid.NewGuid(), fixture.EventId, fixture.HallId, fixture.TalkId, fixture.PresentationId, fixture.VersionId, fixture.PodiumDeviceId, TimerIdentity.Id(sourceCert), TimerIdentity.Id(destinationCert), fixture.Hash, fixture.Size, "talk.pptx");
        var result = await receiver.InitializeAsync(metadata, metadata.SourceDeviceIdentity);
        Assert.False(result.Accepted);
        Assert.Contains("active or open", result.Error!, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Receiver_keeps_file_unready_when_antivirus_is_unavailable()
    {
        await using var fixture = await Fixture.CreateAsync(new PassingScanner());
        using var sourceCert = TimerIdentity.Create("D5-scan-source");
        using var destinationCert = TimerIdentity.Create("D5-scan-destination");
        await fixture.SetDeviceIdentitiesAsync(TimerIdentity.Id(sourceCert), TimerIdentity.Id(destinationCert));
        var receiver = new LocalLanPresentationTransferReceiver(() => new LocalDbContext(fixture.Options), fixture.DestinationRoot, TimerIdentity.Id(destinationCert), new UnavailableLocalFileScanner());
        var metadata = new LanTransferMetadata(Guid.NewGuid(), fixture.EventId, fixture.HallId, fixture.TalkId, fixture.PresentationId, fixture.VersionId, fixture.PodiumDeviceId, TimerIdentity.Id(sourceCert), TimerIdentity.Id(destinationCert), fixture.Hash, fixture.Size, "talk.pptx");
        var initialized = await receiver.InitializeAsync(metadata, metadata.SourceDeviceIdentity);
        Assert.True(initialized.Accepted, initialized.Error);
        await using var content = new MemoryStream(await File.ReadAllBytesAsync(Path.Combine(fixture.SourceRoot, fixture.RelativePath.Replace('/', Path.DirectorySeparatorChar))));
        var staged = await receiver.ReceiveAsync(metadata, metadata.SourceDeviceIdentity, content, content.Length);
        Assert.True(staged.Verified, staged.Error);
        var finalized = await receiver.FinalizeAsync(metadata.TransferId, metadata.SourceDeviceIdentity);
        Assert.False(finalized.Accepted);
        Assert.Contains("scanner", finalized.Error!, StringComparison.OrdinalIgnoreCase);
        Assert.False(File.Exists(Path.Combine(fixture.DestinationRoot, fixture.RelativePath.Replace('/', Path.DirectorySeparatorChar))));
    }

    private static async Task<string> HashAsync(string path)
    {
        await using var stream = File.OpenRead(path);
        return Convert.ToHexString(await System.Security.Cryptography.SHA256.HashDataAsync(stream)).ToLowerInvariant();
    }

    private sealed class PassingScanner : ILocalFileScanner
    {
        public Task<FileScanResult> ScanAsync(string absolutePath, CancellationToken cancellationToken = default) => Task.FromResult(new FileScanResult(true, true, "Controlled test scanner passed."));
    }

    private sealed class Fixture : IAsyncDisposable
    {
        public required string SourceRoot { get; init; }
        public required string DestinationRoot { get; init; }
        public required string MediaRegistryPath { get; init; }
        public required string PodiumRegistryPath { get; init; }
        public required DbContextOptions<LocalDbContext> Options { get; init; }
        public required Guid EventId { get; init; }
        public required Guid HallId { get; init; }
        public required Guid TalkId { get; init; }
        public required Guid PresentationId { get; init; }
        public required Guid VersionId { get; init; }
        public required Guid PodiumDeviceId { get; init; }
        public required string RelativePath { get; init; }
        public required string Hash { get; init; }
        public required long Size { get; init; }
        private string dbPath = null!;

        public static async Task<Fixture> CreateAsync(ILocalFileScanner scanner)
        {
            var root = Path.Combine(Path.GetTempPath(), "d5-" + Guid.NewGuid().ToString("N"));
            var sourceRoot = Path.Combine(root, "source"); var destinationRoot = Path.Combine(root, "destination");
            Directory.CreateDirectory(sourceRoot); Directory.CreateDirectory(destinationRoot);
            var dbPath = Path.Combine(root, "event.sqlite"); var options = new DbContextOptionsBuilder<LocalDbContext>().UseSqlite($"Data Source={dbPath};Pooling=False").Options;
            var source = Path.Combine(root, "source.pptx"); await File.WriteAllBytesAsync(source, [0x50, 0x4B, 0x03, 0x04, 1, 2, 3, 4]);
            Guid eventId, hallId, talkId, presentationId, versionId, podiumId; string relative; string hash; long size;
            await using (var db = new LocalDbContext(options))
            {
                await db.Database.MigrateAsync();
                var ev = new LocalEvent { ExternalEventId = "D5-E-" + Guid.NewGuid().ToString("N"), EventName = "D5", EventYear = 2027, PackageName = "d5-" + Guid.NewGuid().ToString("N") };
                var day = new LocalEventDay { LocalEvent = ev, ExternalDayId = "D5-D", DayNumber = 1 };
                var hall = new LocalHall { LocalEvent = ev, ExternalHallId = "D5-H", Name = "Hall" };
                var session = new LocalSession { LocalEvent = ev, EventDay = day, Hall = hall, ExternalSessionId = "D5-S", Title = "Session" };
                var talk = new LocalTalk { LocalEvent = ev, Session = session, ExternalTalkId = "D5-T", Title = "Talk" };
                var speaker = new LocalSpeaker { LocalEvent = ev, ExternalSpeakerId = "D5-SPK", DisplayName = "Speaker" };
                var media = new LocalDevice { ExternalDeviceId = new string('M', 64), DisplayName = "Media", Role = "MediaServer" };
                var podium = new LocalDevice { ExternalDeviceId = new string('P', 64), DisplayName = "Podium", Role = "Podium" };
                talk.TalkSpeakers = [new LocalTalkSpeaker { Talk = talk, Speaker = speaker, IsPrimary = true }];
                db.AddRange(ev, day, hall, session, talk, speaker, media, podium,
                    new LocalDeviceAssignment { LocalEvent = ev, Hall = hall, Device = media, IsAuthorized = true, CanTransferPresentations = true },
                    new LocalDeviceAssignment { LocalEvent = ev, Hall = hall, Device = podium, IsAuthorized = true, CanTransferPresentations = true });
                await db.SaveChangesAsync(); eventId = ev.Id; hallId = hall.Id; talkId = talk.Id; podiumId = podium.Id;
                var import = new PresentationImportReadinessService(scanner: scanner); var imported = await import.ImportAsync(db, sourceRoot, talkId, source, "D5"); await import.CompleteScanAsync(db, sourceRoot, imported.Registration.Version.Id); await new PresentationLifecycleService().SynchronizeTalkFolderAsync(db, sourceRoot, talkId);
                var version = await db.PresentationVersions.SingleAsync(); presentationId = version.LocalPresentationId; versionId = version.Id; relative = version.RelativePath; hash = version.ChecksumSha256; size = version.FileSizeBytes;
            }
            return new Fixture { SourceRoot = sourceRoot, DestinationRoot = destinationRoot, MediaRegistryPath = Path.Combine(root, "media.json"), PodiumRegistryPath = Path.Combine(root, "podium.json"), Options = options, EventId = eventId, HallId = hallId, TalkId = talkId, PresentationId = presentationId, VersionId = versionId, PodiumDeviceId = podiumId, RelativePath = relative, Hash = hash, Size = size, dbPath = dbPath };
        }

        public ValueTask DisposeAsync()
        {
            var root = Path.GetDirectoryName(dbPath)!; try { if (Directory.Exists(root)) Directory.Delete(root, true); } catch { }
            return ValueTask.CompletedTask;
        }

        public async Task SetDeviceIdentitiesAsync(string sourceIdentity, string destinationIdentity, bool targetCanTransfer = true)
        {
            await using var db = new LocalDbContext(Options);
            var devices = await db.Devices.OrderBy(x => x.Role).ToListAsync();
            var media = devices.Single(x => x.Role == "MediaServer"); var podium = devices.Single(x => x.Role == "Podium");
            media.ExternalDeviceId = sourceIdentity; podium.ExternalDeviceId = destinationIdentity;
            var target = await db.DeviceAssignments.SingleAsync(x => x.LocalDeviceId == podium.Id); target.CanTransferPresentations = targetCanTransfer;
            await db.SaveChangesAsync();
        }
    }
}
