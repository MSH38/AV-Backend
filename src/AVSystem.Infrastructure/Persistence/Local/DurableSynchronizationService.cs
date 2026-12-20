using System.Security.Cryptography;
using AVSystem.Core.Domain;
using Microsoft.EntityFrameworkCore;

namespace AVSystem.Infrastructure.Persistence.Local;

public sealed record SynchronizationRequest(
    Guid QueueItemId,
    Guid EventId,
    Guid VersionId,
    Guid DeviceId,
    Guid HallId,
    string SourceAbsolutePath,
    string FinalRelativePath,
    string StagingRelativePath,
    string ExpectedSha256,
    long ExpectedFileSizeBytes,
    Guid? TalkId = null,
    Guid? PresentationId = null,
    string? SourceDeviceIdentity = null,
    string? OriginalFileName = null);

public sealed record TransferStageResult(bool Succeeded, string? StagingRelativePath, long BytesTransferred, string? Sha256, long? FileSizeBytes, string? Error);
public sealed record TransferFinalizeResult(bool Completed, bool Acknowledged, string? AcknowledgementId, long BytesTransferred, string? Sha256, long? FileSizeBytes, string? Error);
public sealed record TransferReconciliationResult(string Status, string? AcknowledgementId, string? Error);

public interface IDurableSynchronizationTransport
{
    Task<TransferStageResult> StageAsync(SynchronizationRequest request, CancellationToken cancellationToken = default);
    Task<TransferFinalizeResult> FinalizeAsync(SynchronizationRequest request, string stagingRelativePath, CancellationToken cancellationToken = default);
    Task<TransferReconciliationResult> ReconcileAsync(SynchronizationRequest request, CancellationToken cancellationToken = default);
    Task CancelAsync(SynchronizationRequest request, string? stagingRelativePath, CancellationToken cancellationToken = default);
}

public sealed class ControlledLocalSynchronizationTransport(IReadOnlyDictionary<Guid, string> deviceRoots) : IDurableSynchronizationTransport
{
    public async Task<TransferStageResult> StageAsync(SynchronizationRequest request, CancellationToken cancellationToken = default)
    {
        var root = GetRoot(request.DeviceId);
        var staging = $"Sync/staging/{request.QueueItemId:N}.partial";
        var target = Resolve(root, staging);
        try
        {
            await CopyAtomicallyAsync(request.SourceAbsolutePath, target, overwrite: true, cancellationToken);
            var info = new FileInfo(target);
            var hash = await HashAsync(target, cancellationToken);
            return new TransferStageResult(info.Length == request.ExpectedFileSizeBytes && hash.Equals(request.ExpectedSha256, StringComparison.OrdinalIgnoreCase), staging, info.Length, hash, info.Length, info.Length == request.ExpectedFileSizeBytes && hash.Equals(request.ExpectedSha256, StringComparison.OrdinalIgnoreCase) ? null : "Staged file verification failed.");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return new TransferStageResult(false, staging, 0, null, null, error.Message);
        }
    }

    public async Task<TransferFinalizeResult> FinalizeAsync(SynchronizationRequest request, string stagingRelativePath, CancellationToken cancellationToken = default)
    {
        var root = GetRoot(request.DeviceId);
        var staging = Resolve(root, stagingRelativePath);
        var final = Resolve(root, request.FinalRelativePath);
        try
        {
            if (File.Exists(final))
            {
                var existingHash = await HashAsync(final, cancellationToken);
                var existingSize = new FileInfo(final).Length;
                if (existingSize == request.ExpectedFileSizeBytes && existingHash.Equals(request.ExpectedSha256, StringComparison.OrdinalIgnoreCase))
                {
                    if (File.Exists(staging)) File.Delete(staging);
                    return new TransferFinalizeResult(true, true, $"existing-{request.ExpectedSha256}", existingSize, existingHash, existingSize, null);
                }
                return new TransferFinalizeResult(false, false, null, 0, existingHash, existingSize, "Destination exists with different content.");
            }
            if (!File.Exists(staging)) return new TransferFinalizeResult(false, false, null, 0, null, null, "Staged file is missing.");
            Directory.CreateDirectory(Path.GetDirectoryName(final)!);
            File.Move(staging, final, overwrite: false);
            var info = new FileInfo(final);
            var hash = await HashAsync(final, cancellationToken);
            var valid = info.Length == request.ExpectedFileSizeBytes && hash.Equals(request.ExpectedSha256, StringComparison.OrdinalIgnoreCase);
            return new TransferFinalizeResult(valid, valid, valid ? $"local-{request.QueueItemId:N}" : null, info.Length, hash, info.Length, valid ? null : "Final file verification failed.");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return new TransferFinalizeResult(false, false, null, 0, null, null, error.Message);
        }
    }

    public async Task<TransferReconciliationResult> ReconcileAsync(SynchronizationRequest request, CancellationToken cancellationToken = default)
    {
        var root = GetRoot(request.DeviceId);
        var final = Resolve(root, request.FinalRelativePath);
        if (File.Exists(final))
        {
            var info = new FileInfo(final);
            var hash = await HashAsync(final, cancellationToken);
            if (info.Length == request.ExpectedFileSizeBytes && hash.Equals(request.ExpectedSha256, StringComparison.OrdinalIgnoreCase))
                return new TransferReconciliationResult("Succeeded", $"reconciled-{request.QueueItemId:N}", null);
            return new TransferReconciliationResult("Conflict", null, "The device contains a different file at the final path.");
        }
        var staging = Resolve(root, request.StagingRelativePath);
        return File.Exists(staging)
            ? new TransferReconciliationResult("Staged", null, "The device has a staged file but no finalized acknowledgement.")
            : new TransferReconciliationResult("Missing", null, "The device has no staged or finalized file.");
    }

    public Task CancelAsync(SynchronizationRequest request, string? stagingRelativePath, CancellationToken cancellationToken = default)
    {
        if (!string.IsNullOrWhiteSpace(stagingRelativePath))
        {
            var staging = Resolve(GetRoot(request.DeviceId), stagingRelativePath);
            if (File.Exists(staging)) File.Delete(staging);
        }
        return Task.CompletedTask;
    }

    private string GetRoot(Guid deviceId) => deviceRoots.TryGetValue(deviceId, out var root) ? ValidateRoot(root) : throw new InvalidOperationException("No controlled transport root is registered for the target device.");

    private static string ValidateRoot(string root)
    {
        var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        if (!Directory.Exists(full)) Directory.CreateDirectory(full);
        if (string.Equals(full, Path.GetPathRoot(full), StringComparison.OrdinalIgnoreCase)) throw new ArgumentException("A device root cannot be a filesystem root.");
        return full;
    }

    private static string Resolve(string root, string relative)
    {
        var normalized = relative.Replace('\\', Path.DirectorySeparatorChar).Replace('/', Path.DirectorySeparatorChar);
        if (Path.IsPathRooted(normalized) || normalized.Split(Path.DirectorySeparatorChar).Any(x => x is "" or "." or ".." || x.Contains(':') || x.EndsWith('.') || x.EndsWith(' '))) throw new ArgumentException("Unsafe transport path.");
        var full = Path.GetFullPath(Path.Combine(root, normalized));
        var prefix = Path.TrimEndingDirectorySeparator(root) + Path.DirectorySeparatorChar;
        if (!full.StartsWith(prefix, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal)) throw new ArgumentException("Transport path escapes the device root.");
        return full;
    }

    private static async Task CopyAtomicallyAsync(string source, string target, bool overwrite, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        var temporary = target + $".{Guid.NewGuid():N}.partial";
        try
        {
            await using (var input = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read, 128 * 1024, true))
            await using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 128 * 1024, true))
            {
                await input.CopyToAsync(output, cancellationToken);
                await output.FlushAsync(cancellationToken);
            }
            File.Move(temporary, target, overwrite);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }

    private static async Task<string> HashAsync(string path, CancellationToken cancellationToken)
    {
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 128 * 1024, true);
        return Convert.ToHexString(await SHA256.HashDataAsync(stream, cancellationToken)).ToLowerInvariant();
    }
}

public sealed record DurableSynchronizationOptions(int MaxConcurrentTransfers = 2, int MaxAttempts = 3, long MaxTransferBytes = 500L * 1024 * 1024, TimeSpan? RetryDelay = null)
{
    public TimeSpan EffectiveRetryDelay => RetryDelay ?? TimeSpan.FromSeconds(2);
}

public sealed class DurableSynchronizationService(
    IDurableSynchronizationTransport transport,
    PresentationImportReadinessService? readiness = null,
    DurableSynchronizationOptions? options = null)
{
    private readonly PresentationImportReadinessService readiness = readiness ?? new();
    private readonly DurableSynchronizationOptions options = options ?? new();
    private readonly SemaphoreSlim concurrency = new(Math.Max(1, options?.MaxConcurrentTransfers ?? 2));
    private readonly Dictionary<Guid, CancellationTokenSource> activeCancellations = [];
    private readonly object cancellationGate = new();

    public async Task<LocalSyncQueueItem> EnqueueAsync(LocalDbContext db, string packageRoot, Guid versionId, Guid deviceId, Guid hallId, CancellationToken cancellationToken = default)
    {
        var version = await db.PresentationVersions
            .Include(x => x.Presentation).ThenInclude(x => x.Talk).ThenInclude(x => x!.Session).ThenInclude(x => x.Hall)
            .SingleAsync(x => x.Id == versionId, cancellationToken);
        var talk = version.Presentation.Talk ?? throw new InvalidOperationException("Synchronization requires a talk-owned presentation.");
        if (talk.Session.LocalHallId != hallId) throw new InvalidOperationException("The requested hall is not the talk's authorized hall.");
        if (!await db.DeviceAssignments.AnyAsync(x => x.LocalEventId == version.Presentation.LocalEventId && x.LocalHallId == hallId && x.LocalDeviceId == deviceId && x.IsAuthorized, cancellationToken))
            throw new UnauthorizedAccessException("The target device is not authorized for this event and hall.");
        if (version.FileSizeBytes > options.MaxTransferBytes) throw new InvalidOperationException("The presentation exceeds the configured transfer limit.");
        var readinessReport = await readiness.EvaluateVersionAsync(db, packageRoot, versionId, cancellationToken);
        if (!readinessReport.IsReady) throw new InvalidOperationException("The presentation is not operationally ready for synchronization.");
        var runtime = await db.PresentationRuntimeStates.SingleOrDefaultAsync(x => x.LocalPresentationId == version.LocalPresentationId, cancellationToken);
        if (runtime is not null && (runtime.ActiveVersionId ?? runtime.OpenedVersionId) is Guid protectedVersion && protectedVersion != versionId)
            throw new InvalidOperationException("An active or opened version protects this presentation from replacement.");
        if (string.IsNullOrWhiteSpace(version.InternalRelativePath) || string.IsNullOrWhiteSpace(version.RelativePath) || version.RelativePath.StartsWith(".internal", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("The presentation must be materialized into its canonical folder before synchronization.");
        var existing = await db.SyncQueue.FirstOrDefaultAsync(x => x.LocalPresentationVersionId == versionId && x.LocalDeviceId == deviceId && x.LocalHallId == hallId && (x.State == LocalSyncState.Pending || x.State == LocalSyncState.Running || x.State == LocalSyncState.Succeeded), cancellationToken);
        if (existing is not null) return existing;
        var queue = new LocalSyncQueueItem
        {
            LocalEventId = version.Presentation.LocalEventId,
            LocalPresentationVersionId = versionId,
            LocalDeviceId = deviceId,
            LocalHallId = hallId,
            Operation = "SynchronizePresentationVersion",
            EntityType = nameof(LocalPresentationVersion),
            EntityId = versionId.ToString("D"),
            State = LocalSyncState.Pending,
            ExpectedSha256 = version.ChecksumSha256,
            ExpectedFileSizeBytes = version.FileSizeBytes,
            SourceRelativePath = version.InternalRelativePath,
            FinalRelativePath = version.RelativePath,
            StagingRelativePath = $"Sync/staging/{Guid.NewGuid():N}.partial"
        };
        db.SyncQueue.Add(queue);
        await db.SaveChangesAsync(cancellationToken);
        return queue;
    }

    public async Task<int> RunPendingAsync(LocalDbContext db, string packageRoot, CancellationToken cancellationToken = default)
    {
        await ReconcileInFlightAsync(db, cancellationToken);
        var processed = 0;
        while (!cancellationToken.IsCancellationRequested)
        {
            var next = await db.SyncQueue.Where(x => x.State == LocalSyncState.Pending && (x.NextAttemptAtUtc == null || x.NextAttemptAtUtc <= DateTime.UtcNow)).OrderBy(x => x.CreatedAtUtc).FirstOrDefaultAsync(cancellationToken);
            if (next is null) break;
            await ProcessAsync(db, packageRoot, next.Id, cancellationToken);
            processed++;
        }
        return processed;
    }

    public async Task CancelAsync(LocalDbContext db, Guid queueId, CancellationToken cancellationToken = default)
    {
        var item = await db.SyncQueue.SingleAsync(x => x.Id == queueId, cancellationToken);
        item.CancellationRequested = true;
        if (item.State == LocalSyncState.Pending) item.State = LocalSyncState.Cancelled;
        lock (cancellationGate) if (activeCancellations.TryGetValue(queueId, out var source)) source.Cancel();
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task ReconcileInFlightAsync(LocalDbContext db, CancellationToken cancellationToken = default)
    {
        var running = await db.SyncQueue.Where(x => x.State == LocalSyncState.Running || x.State == LocalSyncState.AwaitingReconciliation).ToListAsync(cancellationToken);
        foreach (var item in running)
        {
            if (!TryBuildRequest(item, out var request)) { item.State = LocalSyncState.Failed; item.LastError = "Incomplete synchronization request."; continue; }
            var result = await transport.ReconcileAsync(request, cancellationToken);
            if (result.Status == "Succeeded")
            {
                item.State = LocalSyncState.Succeeded; item.AcknowledgementId = result.AcknowledgementId; item.CompletedAtUtc = DateTime.UtcNow;
            }
            else if (result.Status == "Missing")
            {
                item.State = LocalSyncState.Pending; item.NextAttemptAtUtc = DateTime.UtcNow; item.LastError = result.Error;
            }
            else
            {
                if (result.Status == "Unknown")
                {
                    item.State = LocalSyncState.AwaitingReconciliation;
                    item.LastError = result.Error ?? "The receiver could not confirm the transfer outcome.";
                }
                else
                {
                    item.State = LocalSyncState.Failed;
                    item.LastError = result.Error ?? "Synchronization reconciliation failed.";
                }
            }
        }
        await db.SaveChangesAsync(cancellationToken);
    }

    private async Task ProcessAsync(LocalDbContext db, string packageRoot, Guid queueId, CancellationToken cancellationToken)
    {
        await concurrency.WaitAsync(cancellationToken);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        lock (cancellationGate) activeCancellations[queueId] = linked;
        try
        {
            var item = await db.SyncQueue.SingleAsync(x => x.Id == queueId, cancellationToken);
            if (item.CancellationRequested) { item.State = LocalSyncState.Cancelled; await db.SaveChangesAsync(cancellationToken); return; }
            if (!TryBuildRequest(item, out var request)) throw new InvalidOperationException("Incomplete synchronization request.");
            var version = await db.PresentationVersions.Include(x => x.Presentation).SingleAsync(x => x.Id == item.LocalPresentationVersionId, cancellationToken);
            var report = await readiness.EvaluateVersionAsync(db, packageRoot, version.Id, linked.Token);
            if (!report.IsReady) throw new InvalidOperationException("Readiness no longer permits synchronization.");
            var source = ResolvePackagePath(packageRoot, version.InternalRelativePath ?? version.RelativePath);
            var sourceInfo = new FileInfo(source);
            if (!sourceInfo.Exists || sourceInfo.Length != request.ExpectedFileSizeBytes || !string.Equals(await HashAsync(source, linked.Token), request.ExpectedSha256, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Source verification failed before synchronization.");
            item.State = LocalSyncState.Running; item.StartedAtUtc = DateTime.UtcNow; item.AttemptCount++;
            var attempt = new LocalTransferAttempt { LocalEventId = item.LocalEventId, LocalPresentationVersionId = item.LocalPresentationVersionId, LocalDeviceId = item.LocalDeviceId, LocalHallId = item.LocalHallId, Direction = "Outbound", State = "Staging", AttemptNumber = item.AttemptCount, ExpectedSha256 = request.ExpectedSha256, ExpectedFileSizeBytes = request.ExpectedFileSizeBytes, StagingRelativePath = request.StagingRelativePath, FinalRelativePath = request.FinalRelativePath };
            db.TransferAttempts.Add(attempt);
            await db.SaveChangesAsync(linked.Token);
            var wireRequest = request with
            {
                SourceAbsolutePath = source,
                TalkId = version.Presentation.LocalTalkId,
                PresentationId = version.Presentation.Id,
                OriginalFileName = version.OriginalFileName
            };
            var staged = await transport.StageAsync(wireRequest, linked.Token);
            attempt.BytesTransferred = staged.BytesTransferred; attempt.ObservedSha256 = staged.Sha256; attempt.ObservedFileSizeBytes = staged.FileSizeBytes;
            if (!staged.Succeeded || staged.Sha256 != request.ExpectedSha256 || staged.FileSizeBytes != request.ExpectedFileSizeBytes) throw new InvalidDataException(staged.Error ?? "Staged transfer verification failed.");
            attempt.State = "Finalizing"; await db.SaveChangesAsync(linked.Token);
            var finalized = await transport.FinalizeAsync(wireRequest, staged.StagingRelativePath!, linked.Token);
            attempt.AcknowledgementId = finalized.AcknowledgementId; attempt.ObservedSha256 = finalized.Sha256; attempt.ObservedFileSizeBytes = finalized.FileSizeBytes;
            if (!finalized.Completed) throw new IOException(finalized.Error ?? "Transfer finalization failed.");
            attempt.CompletedAtUtc = DateTime.UtcNow; attempt.State = finalized.Acknowledged ? "Succeeded" : "AwaitingReconciliation";
            item.AcknowledgementId = finalized.Acknowledged ? finalized.AcknowledgementId : null;
            item.State = finalized.Acknowledged ? LocalSyncState.Succeeded : LocalSyncState.AwaitingReconciliation;
            item.CompletedAtUtc = finalized.Acknowledged ? DateTime.UtcNow : null;
            await db.SaveChangesAsync(linked.Token);
        }
        catch (OperationCanceledException)
        {
            var item = await db.SyncQueue.SingleAsync(x => x.Id == queueId, CancellationToken.None);
            item.State = LocalSyncState.Cancelled; item.CancellationRequested = true;
            if (TryBuildRequest(item, out var request)) await transport.CancelAsync(request, item.StagingRelativePath, CancellationToken.None);
            await db.SaveChangesAsync(CancellationToken.None);
        }
        catch (Exception error)
        {
            var item = await db.SyncQueue.SingleAsync(x => x.Id == queueId, CancellationToken.None);
            item.LastError = error.Message;
            var latestAttempt = await db.TransferAttempts.Where(x => x.LocalPresentationVersionId == item.LocalPresentationVersionId && x.LocalDeviceId == item.LocalDeviceId && x.LocalHallId == item.LocalHallId).OrderByDescending(x => x.StartedAtUtc).FirstOrDefaultAsync(CancellationToken.None);
            if (error is IOException && latestAttempt?.State == "Finalizing")
            {
                item.State = LocalSyncState.AwaitingReconciliation;
                latestAttempt.State = "AwaitingReconciliation";
                latestAttempt.Error = error.Message;
                await db.SaveChangesAsync(CancellationToken.None);
                return;
            }
            if (item.AttemptCount < options.MaxAttempts)
            {
                item.State = LocalSyncState.Pending;
                item.NextAttemptAtUtc = DateTime.UtcNow + TimeSpan.FromTicks(options.EffectiveRetryDelay.Ticks * Math.Max(1, item.AttemptCount));
            }
            else item.State = LocalSyncState.Failed;
            await db.SaveChangesAsync(CancellationToken.None);
        }
        finally
        {
            lock (cancellationGate) activeCancellations.Remove(queueId);
            concurrency.Release();
        }
    }

    private static bool TryBuildRequest(LocalSyncQueueItem item, out SynchronizationRequest request)
    {
        if (item.LocalPresentationVersionId is not Guid version || item.LocalDeviceId is not Guid device || item.LocalHallId is not Guid hall || string.IsNullOrWhiteSpace(item.ExpectedSha256) || item.ExpectedFileSizeBytes is not long size || string.IsNullOrWhiteSpace(item.SourceRelativePath) || string.IsNullOrWhiteSpace(item.FinalRelativePath) || string.IsNullOrWhiteSpace(item.StagingRelativePath))
        {
            request = null!; return false;
        }
        request = new SynchronizationRequest(item.Id, item.LocalEventId, version, device, hall, string.Empty, item.FinalRelativePath, item.StagingRelativePath, item.ExpectedSha256, size);
        return true;
    }

    private static string ResolvePackagePath(string root, string relative)
    {
        var normalized = relative.Replace('\\', Path.DirectorySeparatorChar).Replace('/', Path.DirectorySeparatorChar);
        if (Path.IsPathRooted(normalized) || normalized.Split(Path.DirectorySeparatorChar).Any(x => x is "" or "." or ".." || x.Contains(':') || x.EndsWith('.') || x.EndsWith(' '))) throw new ArgumentException("Unsafe package path.");
        var full = Path.GetFullPath(Path.Combine(root, normalized));
        var prefix = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root)) + Path.DirectorySeparatorChar;
        if (!full.StartsWith(prefix, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal)) throw new ArgumentException("The source path escapes the event package.");
        return full;
    }

    private static async Task<string> HashAsync(string path, CancellationToken cancellationToken)
    {
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 128 * 1024, true);
        return Convert.ToHexString(await SHA256.HashDataAsync(stream, cancellationToken)).ToLowerInvariant();
    }
}
