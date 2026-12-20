using AVSystem.Core.Domain;
using AVSystem.Infrastructure.Persistence.Local;
using Microsoft.EntityFrameworkCore;

namespace AVSystem.Core.Tests;

public sealed class DurableSynchronizationTests
{
    [Fact]
    public async Task Authorized_queue_transfers_to_staging_then_finalizes_with_verified_hash()
    {
        var fixture = await CreateFixtureAsync();
        try
        {
            var transport = new ControlledLocalSynchronizationTransport(new Dictionary<Guid, string> { [fixture.DeviceId] = fixture.DeviceRoot });
            var sync = new DurableSynchronizationService(transport, options: new DurableSynchronizationOptions(MaxAttempts: 1));
            await using var db = new LocalDbContext(fixture.Options);
            var queue = await sync.EnqueueAsync(db, fixture.PackageRoot, fixture.VersionId, fixture.DeviceId, fixture.HallId);
            Assert.Equal(LocalSyncState.Pending, queue.State);
            Assert.Equal(1, await sync.RunPendingAsync(db, fixture.PackageRoot));
            var completed = await db.SyncQueue.SingleAsync(x => x.Id == queue.Id);
            Assert.True(completed.State == LocalSyncState.Succeeded, completed.LastError);
            Assert.Equal(fixture.VersionHash, completed.ExpectedSha256);
            Assert.Equal("Succeeded", (await db.TransferAttempts.SingleAsync()).State);
            Assert.True(File.Exists(Path.Combine(fixture.DeviceRoot, completed.FinalRelativePath!.Replace('/', Path.DirectorySeparatorChar))));
            Assert.Empty(Directory.EnumerateFiles(Path.Combine(fixture.DeviceRoot, "Sync", "staging")));
        }
        finally { fixture.Dispose(); }
    }

    [Fact]
    public async Task Lost_acknowledgement_is_reconciled_after_restart_and_unauthorized_devices_are_rejected()
    {
        var fixture = await CreateFixtureAsync();
        try
        {
            var inner = new ControlledLocalSynchronizationTransport(new Dictionary<Guid, string> { [fixture.DeviceId] = fixture.DeviceRoot });
            var transport = new LostAcknowledgementTransport(inner);
            var sync = new DurableSynchronizationService(transport, options: new DurableSynchronizationOptions(MaxAttempts: 1));
            await using var db = new LocalDbContext(fixture.Options);
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => sync.EnqueueAsync(db, fixture.PackageRoot, fixture.VersionId, Guid.NewGuid(), fixture.HallId));
            var queue = await sync.EnqueueAsync(db, fixture.PackageRoot, fixture.VersionId, fixture.DeviceId, fixture.HallId);
            await sync.RunPendingAsync(db, fixture.PackageRoot);
            var awaiting = await db.SyncQueue.SingleAsync(x => x.Id == queue.Id);
            Assert.True(awaiting.State == LocalSyncState.AwaitingReconciliation, awaiting.LastError);
            await sync.ReconcileInFlightAsync(db);
            Assert.Equal(LocalSyncState.Succeeded, (await db.SyncQueue.SingleAsync(x => x.Id == queue.Id)).State);
        }
        finally { fixture.Dispose(); }
    }

    [Fact]
    public async Task Failed_stage_retries_with_bounded_attempts_and_pending_items_can_be_cancelled()
    {
        var fixture = await CreateFixtureAsync();
        try
        {
            var inner = new ControlledLocalSynchronizationTransport(new Dictionary<Guid, string> { [fixture.DeviceId] = fixture.DeviceRoot });
            var sync = new DurableSynchronizationService(new FlakyTransport(inner), options: new DurableSynchronizationOptions(MaxAttempts: 3, RetryDelay: TimeSpan.Zero));
            await using var db = new LocalDbContext(fixture.Options);
            var queue = await sync.EnqueueAsync(db, fixture.PackageRoot, fixture.VersionId, fixture.DeviceId, fixture.HallId);
            Assert.Equal(2, await sync.RunPendingAsync(db, fixture.PackageRoot));
            Assert.Equal(LocalSyncState.Succeeded, (await db.SyncQueue.SingleAsync(x => x.Id == queue.Id)).State);
            Assert.Equal(2, await db.TransferAttempts.CountAsync());

            var secondDevice = new LocalDevice { ExternalDeviceId = "DEVICE-2", DisplayName = "Podium 2", Role = "Podium" };
            db.Devices.Add(secondDevice);
            db.DeviceAssignments.Add(new LocalDeviceAssignment { LocalEventId = fixture.EventId, LocalHallId = fixture.HallId, LocalDeviceId = secondDevice.Id });
            await db.SaveChangesAsync();
            var cancelled = await sync.EnqueueAsync(db, fixture.PackageRoot, fixture.VersionId, secondDevice.Id, fixture.HallId);
            await sync.CancelAsync(db, cancelled.Id);
            Assert.Equal(LocalSyncState.Cancelled, (await db.SyncQueue.SingleAsync(x => x.Id == cancelled.Id)).State);
        }
        finally { fixture.Dispose(); }
    }

    private static async Task<Fixture> CreateFixtureAsync()
    {
        var root = Path.Combine(Path.GetTempPath(), $"av-sync-{Guid.NewGuid():N}");
        var deviceRoot = Path.Combine(Path.GetTempPath(), $"av-device-{Guid.NewGuid():N}");
        var source = Path.Combine(Path.GetTempPath(), $"av-source-{Guid.NewGuid():N}.pptx");
        Directory.CreateDirectory(root); Directory.CreateDirectory(deviceRoot);
        await File.WriteAllBytesAsync(source, [0x50, 0x4B, 0x03, 0x04, 21, 22, 23]);
        var options = new DbContextOptionsBuilder<LocalDbContext>().UseSqlite($"Data Source={Path.Combine(root, "event.sqlite")};Pooling=False").Options;
        Guid eventId, hallId, deviceId, talkId;
        await using (var db = new LocalDbContext(options))
        {
            await db.Database.MigrateAsync();
            var ev = new LocalEvent { ExternalEventId = $"E-{Guid.NewGuid():N}", EventName = "Sync", EventYear = 2027, PackageName = $"sync-{Guid.NewGuid():N}" };
            var day = new LocalEventDay { LocalEvent = ev, ExternalDayId = "D", DayNumber = 1 };
            var hall = new LocalHall { LocalEvent = ev, ExternalHallId = "H", Name = "Hall" };
            var session = new LocalSession { LocalEvent = ev, EventDay = day, Hall = hall, ExternalSessionId = "S", Title = "Session" };
            var talk = new LocalTalk { LocalEvent = ev, Session = session, ExternalTalkId = "TALK", Title = "Talk" };
            var speaker = new LocalSpeaker { LocalEvent = ev, ExternalSpeakerId = "SPK", DisplayName = "Speaker" };
            var device = new LocalDevice { ExternalDeviceId = "DEVICE", DisplayName = "Podium", Role = "Podium" };
            talk.TalkSpeakers = [new LocalTalkSpeaker { Talk = talk, Speaker = speaker, IsPrimary = true }];
            var assignment = new LocalDeviceAssignment { LocalEvent = ev, Hall = hall, Device = device };
            db.AddRange(ev, day, hall, session, talk, speaker, device, assignment);
            await db.SaveChangesAsync();
            eventId = ev.Id; hallId = hall.Id; deviceId = device.Id; talkId = talk.Id;
        }

        await using (var db = new LocalDbContext(options))
        {
            var import = new PresentationImportReadinessService(scanner: new PassingScanner());
            var result = await import.ImportAsync(db, root, talkId, source, "test");
            await import.CompleteScanAsync(db, root, result.Registration.Version.Id);
            await new PresentationLifecycleService().SynchronizeTalkFolderAsync(db, root, talkId);
            var version = await db.PresentationVersions.SingleAsync();
            var hash = version.ChecksumSha256;
            return new Fixture(root, deviceRoot, source, options, eventId, hallId, deviceId, talkId, version.Id, hash);
        }
    }

    private sealed record Fixture(string PackageRoot, string DeviceRoot, string Source, DbContextOptions<LocalDbContext> Options, Guid EventId, Guid HallId, Guid DeviceId, Guid TalkId, Guid VersionId, string VersionHash)
    {
        public void Dispose()
        {
            if (Directory.Exists(PackageRoot)) Directory.Delete(PackageRoot, true);
            if (Directory.Exists(DeviceRoot)) Directory.Delete(DeviceRoot, true);
            if (File.Exists(Source)) File.Delete(Source);
        }
    }

    private sealed class PassingScanner : ILocalFileScanner
    {
        public Task<FileScanResult> ScanAsync(string absolutePath, CancellationToken cancellationToken = default) => Task.FromResult(new FileScanResult(true, true, "Controlled test scan passed."));
    }

    private sealed class LostAcknowledgementTransport(IDurableSynchronizationTransport inner) : IDurableSynchronizationTransport
    {
        public Task<TransferStageResult> StageAsync(SynchronizationRequest request, CancellationToken cancellationToken = default) => inner.StageAsync(request, cancellationToken);
        public async Task<TransferFinalizeResult> FinalizeAsync(SynchronizationRequest request, string stagingRelativePath, CancellationToken cancellationToken = default)
        {
            var result = await inner.FinalizeAsync(request, stagingRelativePath, cancellationToken);
            return result with { Acknowledged = false, AcknowledgementId = null };
        }
        public Task<TransferReconciliationResult> ReconcileAsync(SynchronizationRequest request, CancellationToken cancellationToken = default) => inner.ReconcileAsync(request, cancellationToken);
        public Task CancelAsync(SynchronizationRequest request, string? stagingRelativePath, CancellationToken cancellationToken = default) => inner.CancelAsync(request, stagingRelativePath, cancellationToken);
    }

    private sealed class FlakyTransport(IDurableSynchronizationTransport inner) : IDurableSynchronizationTransport
    {
        private int stageCalls;
        public Task<TransferStageResult> StageAsync(SynchronizationRequest request, CancellationToken cancellationToken = default) =>
            Interlocked.Increment(ref stageCalls) == 1
                ? Task.FromResult(new TransferStageResult(false, request.StagingRelativePath, 0, null, null, "Controlled transient failure."))
                : inner.StageAsync(request, cancellationToken);
        public Task<TransferFinalizeResult> FinalizeAsync(SynchronizationRequest request, string stagingRelativePath, CancellationToken cancellationToken = default) => inner.FinalizeAsync(request, stagingRelativePath, cancellationToken);
        public Task<TransferReconciliationResult> ReconcileAsync(SynchronizationRequest request, CancellationToken cancellationToken = default) => inner.ReconcileAsync(request, cancellationToken);
        public Task CancelAsync(SynchronizationRequest request, string? stagingRelativePath, CancellationToken cancellationToken = default) => inner.CancelAsync(request, stagingRelativePath, cancellationToken);
    }
}
