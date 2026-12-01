namespace AVSystem.Core.Domain;

public enum LocalFileState { Pending, Downloading, Verifying, Available, Failed, Live, Prepared }
public enum LocalSyncState { Pending, Running, Succeeded, Failed }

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
}

public sealed class LocalAgendaItem
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid LocalEventId { get; set; }
    public Guid? LocalSpeakerFolderId { get; set; }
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
    public Guid LocalSpeakerFolderId { get; set; }
    public string StablePresentationId { get; set; } = null!;
    public string Title { get; set; } = null!;
    public Guid? DefaultVersionId { get; set; }
    public LocalEvent LocalEvent { get; set; } = null!;
    public LocalSpeakerFolder SpeakerFolder { get; set; } = null!;
    public List<LocalPresentationVersion> Versions { get; set; } = [];
}

public sealed class LocalPresentationVersion
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid LocalPresentationId { get; set; }
    public string StableVersionId { get; set; } = null!;
    public int VersionNumber { get; set; }
    public string R2ObjectKey { get; set; } = null!;
    public string RelativePath { get; set; } = null!;
    public string ChecksumSha256 { get; set; } = null!;
    public long FileSizeBytes { get; set; }
    public LocalFileState State { get; set; } = LocalFileState.Pending;
    public LocalPresentation Presentation { get; set; } = null!;
}

public sealed class LocalSyncQueueItem
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid LocalEventId { get; set; }
    public string Operation { get; set; } = null!;
    public string EntityType { get; set; } = null!;
    public string EntityId { get; set; } = null!;
    public LocalSyncState State { get; set; } = LocalSyncState.Pending;
    public int AttemptCount { get; set; }
    public string? LastError { get; set; }
    public DateTime? NextAttemptAtUtc { get; set; }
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
