namespace AVSystem.Core.AvOperator;

// In-process module contracts, not EF entities or an invented backend wire schema.
public enum OperatorCapability { ViewAssignedWork, Upload, InitiateTransfer, SelectDefault, ViewHistory, ManageAssignments, Administer }
public enum TransferMethod { Auto, Cloud, DirectLan }
public enum UploadAvailability { Unknown, Missing, Uploading, Accepted, Rejected }
public enum VerificationState { Unknown, Missing, Staged, Verifying, Verified, Failed }
public enum PodiumConnection { Unknown, Online, Offline, Stale }
public enum PlaybackReadiness { Unknown, Ready, Blocked }
public enum VersionOrigin { Authoritative, Provisional }
public enum PresentationFilter { All, Missing, UploadedNotVerified, VerifiedFiles, Failures }

public sealed record OperatorGrant(
    string OperatorId, string SourceDeviceId, string EventId, string HallId,
    IReadOnlySet<OperatorCapability> Capabilities);

public sealed record OperatorContext(string OperatorId, string SourceDeviceId, IReadOnlyList<OperatorGrant> Grants);
public sealed record TalkIdentity(string EventId, string TalkId);
public sealed record VersionIdentity(Guid Id, VersionOrigin Origin);
public sealed record PresentationVersionReference(VersionIdentity Identity, string ChecksumSha256, long FileSizeBytes);
public sealed record VerificationEvidence(
    string DeviceId, VersionIdentity Version, VerificationState State,
    string ChecksumSha256, long FileSizeBytes, DateTimeOffset? VerifiedAt);

public sealed record TalkPresentation
{
    public required TalkIdentity Identity { get; init; }
    public required string EventName { get; init; }
    public required string DayId { get; init; }
    public required string DayName { get; init; }
    public required string HallId { get; init; }
    public required string HallName { get; init; }
    public required string SessionName { get; init; }
    public required string SpeakerId { get; init; }
    public required string SpeakerName { get; init; }
    public required string Title { get; init; }
    public DateTimeOffset? ScheduledAt { get; init; }
    public UploadAvailability Upload { get; init; }
    public PresentationVersionReference? SelectedVersion { get; init; }
    public string? TargetDeviceId { get; init; }
    public string? TargetDeviceName { get; init; }
    public PodiumConnection Connection { get; init; }
    public VerificationEvidence? Verification { get; init; }
    public PlaybackReadiness Playback { get; init; }
    public string? UploadedBy { get; init; }
    public DateTimeOffset? UploadedAt { get; init; }
    public DateTimeOffset? LastDeviceUpdate { get; init; }

    public bool HasVerifiedSelectedFile =>
        SelectedVersion is { Identity.Id: var id } selected && id != Guid.Empty &&
        selected.FileSizeBytes >= 0 && IsSha256(selected.ChecksumSha256) &&
        !string.IsNullOrWhiteSpace(TargetDeviceId) &&
        Verification is { State: VerificationState.Verified, VerifiedAt: not null } evidence &&
        string.Equals(evidence.DeviceId, TargetDeviceId, StringComparison.Ordinal) &&
        evidence.Version == selected.Identity && evidence.FileSizeBytes == selected.FileSizeBytes &&
        string.Equals(evidence.ChecksumSha256, selected.ChecksumSha256, StringComparison.OrdinalIgnoreCase);

    public bool HasFailure => Upload == UploadAvailability.Rejected || Verification?.State == VerificationState.Failed;
    public bool IsReadyForPlayback => HasVerifiedSelectedFile && Connection == PodiumConnection.Online && Playback == PlaybackReadiness.Ready;
    public string SelectedVersionLabel => SelectedVersion is null ? "Not selected" :
        $"{SelectedVersion.Identity.Origin}: {SelectedVersion.Identity.Id}";
    public string VerificationLabel => HasVerifiedSelectedFile ? "Selected file verified" :
        Verification?.State == VerificationState.Verified ? "Verification does not match selection" :
        Verification?.State.ToString() ?? "Unknown";

    private static bool IsSha256(string? value) => value is { Length: 64 } && value.All(Uri.IsHexDigit);
}

public sealed record TransferHistoryEntry(
    Guid AuditId, string OperatorId, string SourceDeviceId, TalkIdentity Talk,
    string HallId, string PresentationId, VersionIdentity Version, DateTimeOffset OccurredAt,
    TransferMethod Method, string TargetDeviceId, VerificationState Verification,
    int Attempt, string? ErrorCode, string ReconciliationStatus);

public sealed record OperatorWorkspaceSnapshot(
    bool IsAvailable, string Message, OperatorContext? Context,
    IReadOnlyList<TalkPresentation> Talks, IReadOnlyList<TransferHistoryEntry> History)
{
    public static OperatorWorkspaceSnapshot Unavailable(string reason) => new(false, reason, null, [], []);
}

public interface IAvOperatorWorkspaceSource
{
    Task<OperatorWorkspaceSnapshot> ReadAsync(CancellationToken cancellationToken = default);
}

// A future adapter must reauthorize at dispatch and obtain independent receiver authorization.
// This interface allocates no files or IDs and promises no delivery/verification outcome.
public sealed record TransferRequest(TalkIdentity Talk, string HallId, string TargetDeviceId, string LocalFilePath, TransferMethod Method);
public sealed record TransferStartResult(bool Started, string Message);
public interface IAvOperatorTransferService
{
    bool IsAvailable { get; }
    Task<TransferStartResult> StartAsync(TransferRequest request, CancellationToken cancellationToken = default);
}
