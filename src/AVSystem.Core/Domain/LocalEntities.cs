namespace AVSystem.Core.Domain;

public enum LocalFileState { Pending, Downloading, Verifying, Available, Failed, Live, Prepared }
public enum LocalSyncState { Pending, Running, Succeeded, Failed, Cancelled, AwaitingReconciliation }

public sealed class LocalEvent
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string ExternalEventId { get; set; } = null!;
    public string EventName { get; set; } = null!;
    public int EventYear { get; set; }
    public string PackageName { get; set; } = null!;
    public string ActiveAgendaVersion { get; set; } = "current";
    public DateTime LastSynchronizedAtUtc { get; set; }
    public List<LocalSpeakerFolder> SpeakerFolders { get; set; } = [];
    public List<LocalPresentation> Presentations { get; set; } = [];
    public List<LocalEventDay> Days { get; set; } = [];
    public List<LocalHall> Halls { get; set; } = [];
    public List<LocalSession> Sessions { get; set; } = [];
    public List<LocalTalk> Talks { get; set; } = [];
    public List<LocalSpeaker> Speakers { get; set; } = [];
    public List<LocalDeviceAssignment> DeviceAssignments { get; set; } = [];
}

public sealed class LocalEventDay
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid LocalEventId { get; set; }
    public string ExternalDayId { get; set; } = null!;
    public int DayNumber { get; set; }
    public DateOnly? EventDate { get; set; }
    public LocalEvent LocalEvent { get; set; } = null!;
    public List<LocalSession> Sessions { get; set; } = [];
}

public sealed class LocalHall
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid LocalEventId { get; set; }
    public string ExternalHallId { get; set; } = null!;
    public string Name { get; set; } = null!;
    public LocalEvent LocalEvent { get; set; } = null!;
    public List<LocalSession> Sessions { get; set; } = [];
    public List<LocalDeviceAssignment> DeviceAssignments { get; set; } = [];
}

public sealed class LocalSession
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid LocalEventId { get; set; }
    public Guid LocalEventDayId { get; set; }
    public Guid LocalHallId { get; set; }
    public string ExternalSessionId { get; set; } = null!;
    public string Title { get; set; } = null!;
    public LocalEvent LocalEvent { get; set; } = null!;
    public LocalEventDay EventDay { get; set; } = null!;
    public LocalHall Hall { get; set; } = null!;
    public List<LocalTalk> Talks { get; set; } = [];
}

public sealed class LocalTalk
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid LocalEventId { get; set; }
    public Guid LocalSessionId { get; set; }
    public string ExternalTalkId { get; set; } = null!;
    public string Title { get; set; } = null!;
    public DateTime? ScheduledStartUtc { get; set; }
    public int DurationMinutes { get; set; }
    public LocalEvent LocalEvent { get; set; } = null!;
    public LocalSession Session { get; set; } = null!;
    public List<LocalTalkSpeaker> TalkSpeakers { get; set; } = [];
    public List<LocalPresentation> Presentations { get; set; } = [];
}

public sealed class LocalSpeaker
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid LocalEventId { get; set; }
    public string ExternalSpeakerId { get; set; } = null!;
    public string DisplayName { get; set; } = null!;
    public LocalEvent LocalEvent { get; set; } = null!;
    public List<LocalTalkSpeaker> TalkSpeakers { get; set; } = [];
}

public sealed class LocalTalkSpeaker
{
    public Guid LocalTalkId { get; set; }
    public Guid LocalSpeakerId { get; set; }
    public bool IsPrimary { get; set; }
    public LocalTalk Talk { get; set; } = null!;
    public LocalSpeaker Speaker { get; set; } = null!;
}

public sealed class LocalDevice
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string ExternalDeviceId { get; set; } = null!;
    public string DisplayName { get; set; } = null!;
    public string Role { get; set; } = null!;
    public List<LocalDeviceAssignment> Assignments { get; set; } = [];
}

public sealed class LocalDeviceAssignment
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid LocalEventId { get; set; }
    public Guid LocalHallId { get; set; }
    public Guid LocalDeviceId { get; set; }
    public DateTime AssignedAtUtc { get; set; } = DateTime.UtcNow;
    public bool IsAuthorized { get; set; } = true;
    // Pairing and presence do not grant presentation delivery. This is an explicit event/hall permission.
    public bool CanTransferPresentations { get; set; }
    public LocalEvent LocalEvent { get; set; } = null!;
    public LocalHall Hall { get; set; } = null!;
    public LocalDevice Device { get; set; } = null!;
}

public sealed class LocalAgendaItem
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid LocalEventId { get; set; }
    public Guid? LocalSpeakerFolderId { get; set; }
    public Guid? LocalTalkId { get; set; }
    public string ExternalAgendaItemId { get; set; } = null!;
    public int DayNumber { get; set; }
    public string? SessionName { get; set; }
    public string Title { get; set; } = null!;
    public DateTime? ScheduledStartUtc { get; set; }
    public int DurationMinutes { get; set; }
    public int Sequence { get; set; }
    public bool IsSkipped { get; set; }
    public LocalEvent LocalEvent { get; set; } = null!;
    public LocalSpeakerFolder? SpeakerFolder { get; set; }
    public LocalTalk? Talk { get; set; }
}

public sealed class LocalSpeakerFolder
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid LocalEventId { get; set; }
    public string StableSpeakerId { get; set; } = null!;
    public string DisplayName { get; set; } = null!;
    public int DayNumber { get; set; }
    public string RelativePath { get; set; } = null!;
    public LocalEvent LocalEvent { get; set; } = null!;
    public List<LocalAgendaItem> AgendaItems { get; set; } = [];
    public List<LocalPresentation> Presentations { get; set; } = [];
}

public sealed class LocalPresentation
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid LocalEventId { get; set; }
    public Guid? LocalSpeakerFolderId { get; set; }
    public Guid? LocalTalkId { get; set; }
    public string StablePresentationId { get; set; } = null!;
    public string Title { get; set; } = null!;
    public Guid? DefaultVersionId { get; set; }
    public LocalEvent LocalEvent { get; set; } = null!;
    public LocalSpeakerFolder SpeakerFolder { get; set; } = null!;
    public LocalTalk? Talk { get; set; }
    public List<LocalPresentationVersion> Versions { get; set; } = [];
    public LocalDefaultVersionSelection? DefaultVersionSelection { get; set; }
    public LocalPresentationRuntimeState? RuntimeState { get; set; }
}

public sealed class LocalPresentationVersion
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid LocalPresentationId { get; set; }
    public string StableVersionId { get; set; } = null!;
    public int VersionNumber { get; set; }
    public string R2ObjectKey { get; set; } = null!;
    public string RelativePath { get; set; } = null!;
    public string? InternalRelativePath { get; set; }
    public string ChecksumSha256 { get; set; } = null!;
    public long FileSizeBytes { get; set; }
    public string? OriginalFileName { get; set; }
    public string? ContentType { get; set; }
    public string ValidationStatus { get; set; } = "Pending";
    public string ScanStatus { get; set; } = "NotRequired";
    public string Source { get; set; } = "Unknown";
    public bool IsEligible { get; set; }
    public bool IsLocallyAvailable { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public LocalFileState State { get; set; } = LocalFileState.Pending;
    public LocalPresentation Presentation { get; set; } = null!;
}

public sealed class LocalDefaultVersionSelection
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid LocalPresentationId { get; set; }
    public Guid LocalPresentationVersionId { get; set; }
    public DateTime SelectedAtUtc { get; set; } = DateTime.UtcNow;
    public string? SelectedBy { get; set; }
    public string? SelectionSource { get; set; }
    public LocalPresentation Presentation { get; set; } = null!;
    public LocalPresentationVersion Version { get; set; } = null!;
}

public sealed class LocalPresentationRuntimeState
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid LocalPresentationId { get; set; }
    public Guid? ActiveVersionId { get; set; }
    public Guid? OpenedVersionId { get; set; }
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
    public LocalPresentation Presentation { get; set; } = null!;
    public LocalPresentationVersion? ActiveVersion { get; set; }
    public LocalPresentationVersion? OpenedVersion { get; set; }
}

public sealed class LocalFileManifest
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid LocalEventId { get; set; }
    public Guid? LocalPresentationVersionId { get; set; }
    public string RelativePath { get; set; } = null!;
    public string Sha256 { get; set; } = null!;
    public long FileSizeBytes { get; set; }
    public DateTime RecordedAtUtc { get; set; } = DateTime.UtcNow;
    public LocalEvent LocalEvent { get; set; } = null!;
}

public sealed class LocalTransferAttempt
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid LocalEventId { get; set; }
    public Guid? LocalPresentationVersionId { get; set; }
    public Guid? LocalDeviceId { get; set; }
    public Guid? LocalHallId { get; set; }
    public string Direction { get; set; } = null!;
    public string State { get; set; } = "Pending";
    public int AttemptNumber { get; set; }
    public string? Error { get; set; }
    public long BytesTransferred { get; set; }
    public string? ExpectedSha256 { get; set; }
    public string? ObservedSha256 { get; set; }
    public long? ExpectedFileSizeBytes { get; set; }
    public long? ObservedFileSizeBytes { get; set; }
    public string? StagingRelativePath { get; set; }
    public string? FinalRelativePath { get; set; }
    public string? AcknowledgementId { get; set; }
    public DateTime StartedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime? CompletedAtUtc { get; set; }
    public LocalEvent LocalEvent { get; set; } = null!;
}

public sealed class LocalReadinessResult
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid LocalEventId { get; set; }
    public Guid? LocalTalkId { get; set; }
    public Guid? LocalPresentationVersionId { get; set; }
    public Guid? LocalHallId { get; set; }
    public string CheckType { get; set; } = null!;
    public string Status { get; set; } = null!;
    public string? Details { get; set; }
    public DateTime CheckedAtUtc { get; set; } = DateTime.UtcNow;
    public LocalEvent LocalEvent { get; set; } = null!;
}

public sealed class LocalPendingOperation
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid LocalEventId { get; set; }
    public string OperationType { get; set; } = null!;
    public string EntityType { get; set; } = null!;
    public string EntityId { get; set; } = null!;
    public string State { get; set; } = "Pending";
    public string? SourceRelativePath { get; set; }
    public string? TargetRelativePath { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public LocalEvent LocalEvent { get; set; } = null!;
}

public sealed class LocalRecoveryMetadata
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid LocalEventId { get; set; }
    public string OperationType { get; set; } = null!;
    public string State { get; set; } = null!;
    public string? SourcePath { get; set; }
    public string? TargetPath { get; set; }
    public string? Details { get; set; }
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
    public LocalEvent LocalEvent { get; set; } = null!;
}

public sealed class LocalSyncQueueItem
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid LocalEventId { get; set; }
    public Guid? LocalPresentationVersionId { get; set; }
    public Guid? LocalDeviceId { get; set; }
    public Guid? LocalHallId { get; set; }
    public string Operation { get; set; } = null!;
    public string EntityType { get; set; } = null!;
    public string EntityId { get; set; } = null!;
    public LocalSyncState State { get; set; } = LocalSyncState.Pending;
    public int AttemptCount { get; set; }
    public string? LastError { get; set; }
    public DateTime? NextAttemptAtUtc { get; set; }
    public string? ExpectedSha256 { get; set; }
    public long? ExpectedFileSizeBytes { get; set; }
    public string? SourceRelativePath { get; set; }
    public string? FinalRelativePath { get; set; }
    public string? StagingRelativePath { get; set; }
    public string? AcknowledgementId { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime? StartedAtUtc { get; set; }
    public DateTime? CompletedAtUtc { get; set; }
    public bool CancellationRequested { get; set; }
    public LocalEvent LocalEvent { get; set; } = null!;
}

public sealed class LocalAuditEvent
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid LocalEventId { get; set; }
    public string Action { get; set; } = null!;
    public string? TargetType { get; set; }
    public string? TargetId { get; set; }
    public string Result { get; set; } = null!;
    public string? BeforeJson { get; set; }
    public string? AfterJson { get; set; }
    public DateTime OccurredAtUtc { get; set; } = DateTime.UtcNow;
    public LocalEvent LocalEvent { get; set; } = null!;
}
