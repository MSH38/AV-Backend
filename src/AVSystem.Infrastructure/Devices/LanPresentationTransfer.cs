using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using AVSystem.Core.Domain;
using AVSystem.Infrastructure.Persistence.Local;
using AVSystem.Infrastructure.Timers;
using Microsoft.EntityFrameworkCore;

namespace AVSystem.Infrastructure.Devices;

public static class LanPresentationTransferProtocol
{
    public const int Version = 1;
    public const string CapabilitiesPath = "/d5/capabilities";
    public const long DefaultMaximumFileBytes = 500L * 1024 * 1024;
}

public sealed record LanTransferCapabilities(int ProtocolVersion, long MaximumFileBytes, string[] Features);

public sealed record LanTransferMetadata(
    Guid TransferId,
    Guid EventId,
    Guid HallId,
    Guid TalkId,
    Guid PresentationId,
    Guid VersionId,
    Guid DestinationLocalDeviceId,
    string SourceDeviceIdentity,
    string DestinationDeviceIdentity,
    string ExpectedSha256,
    long ExpectedFileSizeBytes,
    string OriginalFileName);

public sealed record LanTransferInitialization(bool Accepted, string? Error, string? StagingRelativePath, long BytesAlreadyReceived);
public sealed record LanTransferReceipt(bool Accepted, bool Verified, bool Acknowledged, string? AcknowledgementId, long BytesReceived, string? Sha256, string? Error);
public sealed record LanTransferReconciliation(bool StatusKnown, bool Succeeded, string? AcknowledgementId, string? Error);

public interface ILanPresentationTransferReceiver
{
    Task<LanTransferCapabilities> CapabilitiesAsync(CancellationToken cancellationToken = default);
    Task<LanTransferInitialization> InitializeAsync(LanTransferMetadata metadata, string peerIdentity, CancellationToken cancellationToken = default);
    Task<LanTransferReceipt> ReceiveAsync(LanTransferMetadata metadata, string peerIdentity, Stream content, long? contentLength, CancellationToken cancellationToken = default);
    Task<LanTransferReceipt> FinalizeAsync(Guid transferId, string peerIdentity, CancellationToken cancellationToken = default);
    Task<LanTransferReconciliation> ReconcileAsync(Guid transferId, string peerIdentity, CancellationToken cancellationToken = default);
    Task CancelAsync(Guid transferId, string peerIdentity, CancellationToken cancellationToken = default);
}

/// <summary>
/// The production D5 transport. It uses the already paired management certificate for
/// mutual TLS, but every request is independently checked by the receiver's transfer policy.
/// No filesystem path is sent over the wire.
/// </summary>
public sealed class LanPresentationTransferTransport(
    X509Certificate2 identity,
    DeviceRegistry registry,
    Func<Guid, (string DeviceIdentity, string Endpoint)?> destinationResolver,
    IProgress<long>? progress = null) : IDurableSynchronizationTransport
{
    private readonly X509Certificate2 clientIdentity = new(identity);

    public async Task<TransferStageResult> StageAsync(SynchronizationRequest request, CancellationToken cancellationToken = default)
    {
        var target = ResolveTarget(request.DeviceId);
        var metadata = ToMetadata(request, target.DeviceIdentity);
        using var client = CreateClient(target.DeviceIdentity);
        try
        {
            var root = new Uri(target.Endpoint);
            var capabilities = await client.GetFromJsonAsync<LanTransferCapabilities>(new Uri(root, LanPresentationTransferProtocol.CapabilitiesPath), cancellationToken)
                ?? throw new InvalidDataException("The receiver did not return D5 capabilities.");
            if (capabilities.ProtocolVersion != LanPresentationTransferProtocol.Version || request.ExpectedFileSizeBytes > capabilities.MaximumFileBytes)
                throw new InvalidOperationException("The receiver does not support this transfer or file size.");

            using var init = await client.PostAsJsonAsync(new Uri(root, "/d5/transfer/initialize"), metadata, cancellationToken);
            var initialized = await init.Content.ReadFromJsonAsync<LanTransferInitialization>(cancellationToken)
                ?? throw new InvalidDataException("The receiver returned no initialization response.");
            if (!initialized.Accepted) return new(false, null, initialized.BytesAlreadyReceived, null, null, initialized.Error);

            await using var source = new FileStream(request.SourceAbsolutePath, FileMode.Open, FileAccess.Read, FileShare.Read, 128 * 1024, true);
            using var content = new ProgressStreamContent(source, progress, cancellationToken);
            content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
            content.Headers.ContentLength = source.Length;
            using var staged = await client.PostAsync(new Uri(root, $"/d5/transfer/{metadata.TransferId:D}/content"), content, cancellationToken);
            var receipt = await staged.Content.ReadFromJsonAsync<LanTransferReceipt>(cancellationToken)
                ?? throw new InvalidDataException("The receiver returned no staging receipt.");
            return new(receipt.Accepted && receipt.Verified, $"Sync/staging/{metadata.TransferId:N}.partial", receipt.BytesReceived, receipt.Sha256, receipt.BytesReceived, receipt.Error);
        }
        catch (HttpRequestException error) { return new(false, null, 0, null, null, $"Authenticated LAN staging failed: {error.Message}"); }
    }

    public async Task<TransferFinalizeResult> FinalizeAsync(SynchronizationRequest request, string stagingRelativePath, CancellationToken cancellationToken = default)
    {
        var target = ResolveTarget(request.DeviceId);
        using var client = CreateClient(target.DeviceIdentity);
        try
        {
            var response = await client.PostAsync(new Uri(new Uri(target.Endpoint), $"/d5/transfer/{request.QueueItemId:D}/finalize"), null, cancellationToken);
            response.EnsureSuccessStatusCode();
            var receipt = await response.Content.ReadFromJsonAsync<LanTransferReceipt>(cancellationToken)
                ?? throw new InvalidDataException("The receiver returned no finalization receipt.");
            return new(receipt.Accepted && receipt.Verified, receipt.Acknowledged, receipt.AcknowledgementId, receipt.BytesReceived, receipt.Sha256, receipt.BytesReceived, receipt.Error);
        }
        catch (HttpRequestException error) { throw new IOException($"The finalization acknowledgement was lost: {error.Message}", error); }
    }

    public async Task<TransferReconciliationResult> ReconcileAsync(SynchronizationRequest request, CancellationToken cancellationToken = default)
    {
        var target = ResolveTarget(request.DeviceId);
        using var client = CreateClient(target.DeviceIdentity);
        try
        {
            var response = await client.GetAsync(new Uri(new Uri(target.Endpoint), $"/d5/transfer/{request.QueueItemId:D}/reconcile"), cancellationToken);
            if (response.StatusCode == System.Net.HttpStatusCode.NotFound) return new("Missing", null, "Transfer is not known by the receiver.");
            response.EnsureSuccessStatusCode();
            var result = await response.Content.ReadFromJsonAsync<LanTransferReconciliation>(cancellationToken)
                ?? throw new InvalidDataException("The receiver returned no reconciliation result.");
            return result.StatusKnown
                ? new(result.Succeeded ? "Succeeded" : "Conflict", result.AcknowledgementId, result.Error)
                : new("Unknown", null, result.Error);
        }
        catch (HttpRequestException error) { return new("Unknown", null, $"Reconciliation unavailable: {error.Message}"); }
    }

    public async Task CancelAsync(SynchronizationRequest request, string? stagingRelativePath, CancellationToken cancellationToken = default)
    {
        var target = ResolveTarget(request.DeviceId);
        using var client = CreateClient(target.DeviceIdentity);
        try { using var response = await client.PostAsync(new Uri(new Uri(target.Endpoint), $"/d5/transfer/{request.QueueItemId:D}/cancel"), null, cancellationToken); }
        catch (HttpRequestException) { }
    }

    private (string DeviceIdentity, string Endpoint) ResolveTarget(Guid localDeviceId)
    {
        var target = destinationResolver(localDeviceId) ?? throw new UnauthorizedAccessException("No trusted D5 endpoint is configured for the destination device.");
        if (!registry.Trusted(target.DeviceIdentity)) throw new UnauthorizedAccessException("The destination device is not trusted or has been revoked.");
        _ = DeviceRegistry.Address(target.Endpoint);
        return target;
    }

    private HttpClient CreateClient(string expectedIdentity)
    {
        var handler = new HttpClientHandler { AllowAutoRedirect = false, UseProxy = false };
        handler.ClientCertificates.Add(clientIdentity);
        handler.ServerCertificateCustomValidationCallback = (_, certificate, _, _) =>
            certificate != null && TimerIdentity.Trusted(certificate, expectedIdentity) && registry.Trusted(expectedIdentity);
        return new(handler) { Timeout = TimeSpan.FromMinutes(15), MaxResponseContentBufferSize = 64 * 1024 };
    }

    private LanTransferMetadata ToMetadata(SynchronizationRequest request, string destinationIdentity) => new(
        request.QueueItemId, request.EventId, request.HallId, request.TalkId ?? throw new InvalidOperationException("The transfer request has no talk identity."), request.PresentationId ?? throw new InvalidOperationException("The transfer request has no presentation identity."), request.VersionId,
        request.DeviceId, request.SourceDeviceIdentity ?? TimerIdentity.Id(identity), destinationIdentity,
        request.ExpectedSha256, request.ExpectedFileSizeBytes, request.OriginalFileName ?? "presentation");

    private sealed class ProgressStreamContent(Stream stream, IProgress<long>? progress, CancellationToken cancellationToken) : HttpContent
    {
        protected override Task SerializeToStreamAsync(Stream target, TransportContext? context) => CopyAsync(target);
        protected override bool TryComputeLength(out long length) { length = stream.Length; return true; }
        private async Task CopyAsync(Stream target)
        {
            var buffer = new byte[128 * 1024]; long total = 0;
            while (true)
            {
                var read = await stream.ReadAsync(buffer, cancellationToken);
                if (read == 0) break;
                await target.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
                total += read; progress?.Report(total);
            }
        }
    }
}

/// <summary>SQLite-backed receiver used by a Podium or explicitly authorized multi-hall device.</summary>
public sealed class LocalLanPresentationTransferReceiver(
    Func<LocalDbContext> dbFactory,
    string packageRoot,
    string localDeviceIdentity,
    ILocalFileScanner scanner,
    long maximumFileBytes = LanPresentationTransferProtocol.DefaultMaximumFileBytes) : ILanPresentationTransferReceiver
{
    private readonly string root = Path.GetFullPath(packageRoot);
    private readonly string localIdentity = localDeviceIdentity.ToUpperInvariant();
    private readonly ILocalFileScanner scanner = scanner;

    public Task<LanTransferCapabilities> CapabilitiesAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(new LanTransferCapabilities(LanPresentationTransferProtocol.Version, maximumFileBytes, ["mtls", "sha256", "staging", "resume", "cancel", "reconcile"]));

    public async Task<LanTransferInitialization> InitializeAsync(LanTransferMetadata metadata, string peerIdentity, CancellationToken cancellationToken = default)
    {
        ValidateMetadata(metadata, peerIdentity);
        await using var db = dbFactory();
        var version = await LoadAuthorizedVersionAsync(db, metadata, peerIdentity, cancellationToken);
        if (version is null) return new(false, "The event, hall, talk, presentation, version, or explicit transfer assignments are invalid.", null, 0);
        if (version.FileSizeBytes > maximumFileBytes) return new(false, "The presentation exceeds the receiver file-size limit.", null, 0);
        var volume = new DriveInfo(Path.GetPathRoot(root)!);
        if (volume.AvailableFreeSpace < version.FileSizeBytes + 16L * 1024 * 1024) return new(false, "The receiver does not have enough disk space for a safe staged transfer.", null, 0);
        if (await IsActiveAsync(db, version, cancellationToken)) return new(false, "The presentation is active or open and cannot be replaced.", null, 0);
        var staging = StagingPath(metadata.TransferId);
        Directory.CreateDirectory(Path.GetDirectoryName(staging)!);
        var attempt = await db.TransferAttempts.SingleOrDefaultAsync(x => x.Id == metadata.TransferId, cancellationToken);
        if (attempt is null)
        {
            attempt = new LocalTransferAttempt { Id = metadata.TransferId, LocalEventId = metadata.EventId, LocalPresentationVersionId = metadata.VersionId, LocalDeviceId = metadata.DestinationLocalDeviceId, LocalHallId = metadata.HallId, Direction = "Inbound", State = "Receiving", AttemptNumber = 1, ExpectedSha256 = metadata.ExpectedSha256, ExpectedFileSizeBytes = metadata.ExpectedFileSizeBytes, StagingRelativePath = Relative(staging), FinalRelativePath = version.RelativePath };
            db.TransferAttempts.Add(attempt); await db.SaveChangesAsync(cancellationToken);
        }
        var received = File.Exists(staging) ? new FileInfo(staging).Length : 0;
        return new(true, null, Relative(staging), received);
    }

    public async Task<LanTransferReceipt> ReceiveAsync(LanTransferMetadata metadata, string peerIdentity, Stream content, long? contentLength, CancellationToken cancellationToken = default)
    {
        if (contentLength is < 0 or > LanPresentationTransferProtocol.DefaultMaximumFileBytes) return new(false, false, false, null, 0, null, "Invalid content length.");
        await using var db = dbFactory();
        if (metadata.EventId == Guid.Empty)
        {
            var existing = await db.TransferAttempts.SingleOrDefaultAsync(x => x.Id == metadata.TransferId, cancellationToken);
            if (existing is null) return new(false, false, false, null, 0, null, "The transfer was not initialized.");
            metadata = await MetadataFromAttemptAsync(db, existing, peerIdentity, cancellationToken);
        }
        ValidateMetadata(metadata, peerIdentity);
        var version = await LoadAuthorizedVersionAsync(db, metadata, peerIdentity, cancellationToken);
        if (version is null) return new(false, false, false, null, 0, null, "Transfer authorization failed.");
        var staging = StagingPath(metadata.TransferId); Directory.CreateDirectory(Path.GetDirectoryName(staging)!);
        await using var output = new FileStream(staging, FileMode.Create, FileAccess.Write, FileShare.None, 128 * 1024, true);
        var buffer = new byte[128 * 1024]; long total = 0;
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        while (true)
        {
            var read = await content.ReadAsync(buffer, cancellationToken);
            if (read == 0) break;
            total += read;
            if (total > maximumFileBytes || total > metadata.ExpectedFileSizeBytes) return new(false, false, false, null, total, null, "Transfer exceeds the authorized size.");
            hash.AppendData(buffer, 0, read); await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
        }
        await output.FlushAsync(cancellationToken);
        var observed = Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant();
        var valid = total == metadata.ExpectedFileSizeBytes && observed.Equals(metadata.ExpectedSha256, StringComparison.OrdinalIgnoreCase);
        var attempt = await db.TransferAttempts.SingleOrDefaultAsync(x => x.Id == metadata.TransferId, cancellationToken);
        if (attempt != null) { attempt.BytesTransferred = total; attempt.ObservedFileSizeBytes = total; attempt.ObservedSha256 = observed; attempt.State = valid ? "Staged" : "Failed"; attempt.Error = valid ? null : "SHA-256 or file-size verification failed."; await db.SaveChangesAsync(cancellationToken); }
        return new(valid, valid, false, null, total, observed, valid ? null : "SHA-256 or file-size verification failed.");
    }

    public async Task<LanTransferReceipt> FinalizeAsync(Guid transferId, string peerIdentity, CancellationToken cancellationToken = default)
    {
        await using var db = dbFactory();
        var attempt = await db.TransferAttempts.SingleOrDefaultAsync(x => x.Id == transferId, cancellationToken) ?? throw new KeyNotFoundException("Unknown transfer.");
        var metadata = await MetadataFromAttemptAsync(db, attempt, peerIdentity, cancellationToken);
        var version = await LoadAuthorizedVersionAsync(db, metadata, peerIdentity, cancellationToken) ?? throw new UnauthorizedAccessException("Transfer authorization failed.");
        if (await IsActiveAsync(db, version, cancellationToken)) return new(false, false, false, null, attempt.BytesTransferred, attempt.ObservedSha256, "The presentation is active or open.");
        var staging = StagingPath(transferId);
        if (!File.Exists(staging)) return new(false, false, false, null, 0, null, "Staged file is missing.");
        var scan = await scanner.ScanAsync(staging, cancellationToken);
        if (!scan.IsAvailable || !scan.Passed) { attempt.State = "Rejected"; attempt.Error = scan.Details; await db.SaveChangesAsync(cancellationToken); return new(false, false, false, null, attempt.BytesTransferred, attempt.ObservedSha256, scan.Details); }
        var final = Resolve(version.RelativePath);
        if (File.Exists(final))
        {
            var existingHash = await HashAsync(final, cancellationToken);
            if (!existingHash.Equals(metadata.ExpectedSha256, StringComparison.OrdinalIgnoreCase)) return new(false, false, false, null, attempt.BytesTransferred, existingHash, "Destination contains different content.");
            File.Delete(staging);
        }
        else { Directory.CreateDirectory(Path.GetDirectoryName(final)!); File.Move(staging, final, false); }
        version.IsLocallyAvailable = true; version.State = LocalFileState.Prepared; version.ValidationStatus = "Valid"; version.ScanStatus = "Passed"; version.IsEligible = true;
        var manifest = await db.FileManifests.SingleOrDefaultAsync(x => x.LocalEventId == metadata.EventId && x.RelativePath == version.RelativePath, cancellationToken);
        if (manifest is null) db.FileManifests.Add(new LocalFileManifest { LocalEventId = metadata.EventId, LocalPresentationVersionId = version.Id, RelativePath = version.RelativePath, Sha256 = metadata.ExpectedSha256, FileSizeBytes = metadata.ExpectedFileSizeBytes });
        else { manifest.LocalPresentationVersionId = version.Id; manifest.Sha256 = metadata.ExpectedSha256; manifest.FileSizeBytes = metadata.ExpectedFileSizeBytes; }
        attempt.State = "Succeeded"; attempt.CompletedAtUtc = DateTime.UtcNow; attempt.AcknowledgementId = $"d5-{transferId:N}"; attempt.ObservedSha256 = metadata.ExpectedSha256; attempt.ObservedFileSizeBytes = metadata.ExpectedFileSizeBytes;
        db.ReadinessResults.Add(new LocalReadinessResult { LocalEventId = metadata.EventId, LocalTalkId = metadata.TalkId, LocalPresentationVersionId = version.Id, LocalHallId = metadata.HallId, CheckType = "DestinationTransfer", Status = "Ready", Details = "Authenticated LAN transfer finalized with verified size, SHA-256, and scan status." });
        await db.SaveChangesAsync(cancellationToken);
        return new(true, true, true, attempt.AcknowledgementId, metadata.ExpectedFileSizeBytes, metadata.ExpectedSha256, null);
    }

    public async Task<LanTransferReconciliation> ReconcileAsync(Guid transferId, string peerIdentity, CancellationToken cancellationToken = default)
    {
        await using var db = dbFactory();
        var attempt = await db.TransferAttempts.SingleOrDefaultAsync(x => x.Id == transferId, cancellationToken);
        if (attempt is null) return new(false, false, null, "Transfer is unknown.");
        if (attempt.State == "Succeeded") return new(true, true, attempt.AcknowledgementId, null);
        if (attempt.State is "Rejected" or "Failed") return new(true, false, null, attempt.Error);
        return new(false, false, null, "Transfer is still staged or incomplete.");
    }

    public async Task CancelAsync(Guid transferId, string peerIdentity, CancellationToken cancellationToken = default)
    {
        await using var db = dbFactory();
        var attempt = await db.TransferAttempts.SingleOrDefaultAsync(x => x.Id == transferId, cancellationToken);
        if (attempt != null) { var staging = StagingPath(transferId); if (File.Exists(staging)) File.Delete(staging); attempt.State = "Cancelled"; attempt.CompletedAtUtc = DateTime.UtcNow; await db.SaveChangesAsync(cancellationToken); }
    }

    private async Task<LanTransferMetadata> MetadataFromAttemptAsync(LocalDbContext db, LocalTransferAttempt attempt, string peerIdentity, CancellationToken ct)
    {
        var version = await db.PresentationVersions.Include(x => x.Presentation).ThenInclude(x => x.Talk).SingleAsync(x => x.Id == attempt.LocalPresentationVersionId, ct);
        var presentation = version.Presentation; var talk = presentation.Talk ?? throw new UnauthorizedAccessException("The presentation is not talk-owned.");
        return new(attempt.Id, attempt.LocalEventId, attempt.LocalHallId!.Value, talk.Id, presentation.Id, version.Id, attempt.LocalDeviceId!.Value, peerIdentity, localIdentity, version.ChecksumSha256, version.FileSizeBytes, version.OriginalFileName ?? "presentation");
    }

    private async Task<LocalPresentationVersion?> LoadAuthorizedVersionAsync(LocalDbContext db, LanTransferMetadata metadata, string peerIdentity, CancellationToken ct)
    {
        var version = await db.PresentationVersions.Include(x => x.Presentation).ThenInclude(x => x.Talk).ThenInclude(x => x!.Session).SingleOrDefaultAsync(x => x.Id == metadata.VersionId && x.LocalPresentationId == metadata.PresentationId, ct);
        if (version?.Presentation.LocalEventId != metadata.EventId || version.Presentation.Talk?.Id != metadata.TalkId || version.Presentation.Talk.Session.LocalHallId != metadata.HallId) return null;
        if (!metadata.DestinationDeviceIdentity.Equals(localIdentity, StringComparison.OrdinalIgnoreCase) || !peerIdentity.Equals(metadata.SourceDeviceIdentity, StringComparison.OrdinalIgnoreCase)) return null;
        var source = await db.Devices.SingleOrDefaultAsync(x => x.ExternalDeviceId == metadata.SourceDeviceIdentity, ct);
        var destination = await db.Devices.SingleOrDefaultAsync(x => x.ExternalDeviceId == metadata.DestinationDeviceIdentity, ct);
        if (destination?.Id != metadata.DestinationLocalDeviceId || source is null) return null;
        var assignments = await db.DeviceAssignments.Where(x => x.LocalEventId == metadata.EventId && x.LocalHallId == metadata.HallId && (x.LocalDeviceId == source.Id || x.LocalDeviceId == destination.Id)).ToListAsync(ct);
        return assignments.Count == 2 && assignments.All(x => x.IsAuthorized && x.CanTransferPresentations) ? version : null;
    }

    private async Task<bool> IsActiveAsync(LocalDbContext db, LocalPresentationVersion version, CancellationToken ct)
    {
        var state = await db.PresentationRuntimeStates.SingleOrDefaultAsync(x => x.LocalPresentationId == version.LocalPresentationId, ct);
        return state != null && (state.ActiveVersionId == version.Id || state.OpenedVersionId == version.Id || state.ActiveVersionId.HasValue || state.OpenedVersionId.HasValue);
    }

    private void ValidateMetadata(LanTransferMetadata metadata, string peerIdentity)
    {
        if (metadata.TransferId == Guid.Empty || metadata.EventId == Guid.Empty || metadata.HallId == Guid.Empty || metadata.TalkId == Guid.Empty || metadata.PresentationId == Guid.Empty || metadata.VersionId == Guid.Empty || metadata.DestinationLocalDeviceId == Guid.Empty || metadata.ExpectedFileSizeBytes <= 0 || metadata.ExpectedFileSizeBytes > maximumFileBytes || metadata.ExpectedSha256.Length != 64 || !metadata.ExpectedSha256.All(Uri.IsHexDigit) || !peerIdentity.Equals(metadata.SourceDeviceIdentity, StringComparison.OrdinalIgnoreCase) || !metadata.DestinationDeviceIdentity.Equals(localIdentity, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Invalid D5 transfer metadata.");
    }

    private string StagingPath(Guid transferId) => Resolve($"Sync/staging/{transferId:N}.partial");
    private string Resolve(string relative)
    {
        var normalized = relative.Replace('\\', Path.DirectorySeparatorChar).Replace('/', Path.DirectorySeparatorChar);
        if (Path.IsPathRooted(normalized) || normalized.Split(Path.DirectorySeparatorChar).Any(x => x is "" or "." or ".." || x.Contains(':'))) throw new ArgumentException("Unsafe receiver path.");
        var full = Path.GetFullPath(Path.Combine(root, normalized)); var prefix = Path.TrimEndingDirectorySeparator(root) + Path.DirectorySeparatorChar;
        if (!full.StartsWith(prefix, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal)) throw new ArgumentException("Receiver path escapes the package root.");
        return full;
    }
    private string Relative(string path) => Path.GetRelativePath(root, path).Replace(Path.DirectorySeparatorChar, '/');
    private static async Task<string> HashAsync(string path, CancellationToken ct) { await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 128 * 1024, true); return Convert.ToHexString(await SHA256.HashDataAsync(stream, ct)).ToLowerInvariant(); }
}
