namespace AVSystem.Core.Domain;

public enum EventStatus { Draft, Preparing, ReadyForEvent, Live, Completed, Archived }
public enum AgendaItemStatus { Scheduled, Skipped, Absent, Completed }
public enum PresentationValidationStatus { Pending, Valid, Invalid }
public enum PresentationApprovalStatus { Pending, Approved, Rejected }
public enum DeviceRole { MediaServer, Podium, AvOperator, Other }
public enum DeviceFileStatus { NotRequired, Queued, Downloading, Verifying, Available, Failed, Retrying, Offline }
public enum ReadinessResult { Pending, Passed, Warning, Failed, Overridden }

public abstract class Entity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class User : Entity
{
    public string ExternalSubject { get; set; } = null!;
    public string DisplayName { get; set; } = null!;
    public string? Email { get; set; }
    public bool IsActive { get; set; } = true;
    public ICollection<UserRole> UserRoles { get; set; } = [];
}

public sealed class Role : Entity
{
    public string Name { get; set; } = null!;
    public string? Description { get; set; }
    public bool IsSystemRole { get; set; }
    public ICollection<UserRole> UserRoles { get; set; } = [];
    public ICollection<RolePermission> RolePermissions { get; set; } = [];
}

public sealed class Permission : Entity
{
    public string Code { get; set; } = null!;
    public string Description { get; set; } = null!;
    public ICollection<RolePermission> RolePermissions { get; set; } = [];
}

public sealed class UserRole : Entity
{
    public Guid UserId { get; set; }
    public Guid RoleId { get; set; }
    public User User { get; set; } = null!;
    public Role Role { get; set; } = null!;
}

public sealed class RolePermission : Entity
{
    public Guid RoleId { get; set; }
    public Guid PermissionId { get; set; }
    public Role Role { get; set; } = null!;
    public Permission Permission { get; set; } = null!;
}

public sealed class HallProductionSetup : Entity
{
    public string Name { get; set; } = null!;
    public string? HallName { get; set; }
    public string? Location { get; set; }
    public bool IsActive { get; set; } = true;
    public ICollection<Device> Devices { get; set; } = [];
    public ICollection<EventHallAssignment> EventAssignments { get; set; } = [];
}

public sealed class Device : Entity
{
    public string ExternalDeviceId { get; set; } = null!;
    public string Hostname { get; set; } = null!;
    public string? IpAddress { get; set; }
    public string? OperatingSystemVersion { get; set; }
    public string? ApplicationVersion { get; set; }
    public DeviceRole DefaultRole { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTimeOffset? LastSeenAt { get; set; }
    public Guid? HallProductionSetupId { get; set; }
    public HallProductionSetup? HallProductionSetup { get; set; }
}

public sealed class Event : Entity
{
    public string ExternalEventId { get; set; } = null!;
    public string Title { get; set; } = null!;
    public DateTimeOffset StartsAt { get; set; }
    public DateTimeOffset EndsAt { get; set; }
    public string? Venue { get; set; }
    public string? Location { get; set; }
    public EventStatus Status { get; set; } = EventStatus.Draft;
    public int Version { get; set; } = 1;
    public ICollection<AgendaSnapshot> AgendaSnapshots { get; set; } = [];
    public ICollection<EventSpeaker> Speakers { get; set; } = [];
    public ICollection<Presentation> Presentations { get; set; } = [];
    public ICollection<EventHallAssignment> HallAssignments { get; set; } = [];
    public ICollection<ReadinessCheck> ReadinessChecks { get; set; } = [];
}

public sealed class EventHallAssignment : Entity
{
    public Guid EventId { get; set; }
    public Guid HallProductionSetupId { get; set; }
    public DateTimeOffset AssignedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? ReleasedAt { get; set; }
    public Event Event { get; set; } = null!;
    public HallProductionSetup HallProductionSetup { get; set; } = null!;
}

public sealed class AgendaSnapshot : Entity
{
    public Guid EventId { get; set; }
    public int SnapshotNumber { get; set; }
    public string SourceVersion { get; set; } = null!;
    public string RawPayloadJson { get; set; } = null!;
    public DateTimeOffset ImportedAt { get; set; } = DateTimeOffset.UtcNow;
    public Event Event { get; set; } = null!;
    public ICollection<AgendaItem> Items { get; set; } = [];
}

public sealed class AgendaItem : Entity
{
    public Guid AgendaSnapshotId { get; set; }
    public string ExternalAgendaItemId { get; set; } = null!;
    public Guid? EventSpeakerId { get; set; }
    public string? ExternalSessionId { get; set; }
    public string Title { get; set; } = null!;
    public DateTimeOffset? ScheduledStart { get; set; }
    public int DurationMinutes { get; set; }
    public int Sequence { get; set; }
    public AgendaSnapshot AgendaSnapshot { get; set; } = null!;
    public EventSpeaker? EventSpeaker { get; set; }
}

public sealed class Speaker : Entity
{
    public string ExternalSpeakerId { get; set; } = null!;
    public string DisplayName { get; set; } = null!;
    public string? Email { get; set; }
    public string? Organization { get; set; }
    public ICollection<EventSpeaker> Events { get; set; } = [];
}

public sealed class EventSpeaker : Entity
{
    public Guid EventId { get; set; }
    public Guid SpeakerId { get; set; }
    public string DisplayName { get; set; } = null!;
    public string? Title { get; set; }
    public bool IsAbsent { get; set; }
    public Event Event { get; set; } = null!;
    public Speaker Speaker { get; set; } = null!;
    public ICollection<AgendaItem> AgendaItems { get; set; } = [];
    public ICollection<Presentation> Presentations { get; set; } = [];
}

public sealed class Presentation : Entity
{
    public Guid EventSpeakerId { get; set; }
    public string Title { get; set; } = null!;
    public Guid? DefaultVersionId { get; set; }
    public EventSpeaker EventSpeaker { get; set; } = null!;
    public ICollection<PresentationVersion> Versions { get; set; } = [];
}

public sealed class PresentationVersion : Entity
{
    public Guid PresentationId { get; set; }
    public int VersionNumber { get; set; }
    public string OriginalFileName { get; set; } = null!;
    public string StorageFileName { get; set; } = null!;
    public string ContentType { get; set; } = null!;
    public long FileSizeBytes { get; set; }
    public string ChecksumSha256 { get; set; } = null!;
    public string R2ObjectKey { get; set; } = null!;
    public string? LocalRelativePath { get; set; }
    public PresentationValidationStatus ValidationStatus { get; set; } = PresentationValidationStatus.Pending;
    public PresentationApprovalStatus ApprovalStatus { get; set; } = PresentationApprovalStatus.Pending;
    public Guid? UploadedByUserId { get; set; }
    public Guid? UploadLinkId { get; set; }
    public Presentation Presentation { get; set; } = null!;
    public ICollection<DeviceFileState> DeviceFileStates { get; set; } = [];
}

public sealed class UploadLink : Entity
{
    public Guid EventSpeakerId { get; set; }
    public string TokenHash { get; set; } = null!;
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset? RevokedAt { get; set; }
    public EventSpeaker EventSpeaker { get; set; } = null!;
}

public sealed class DeviceFileState : Entity
{
    public Guid DeviceId { get; set; }
    public Guid PresentationVersionId { get; set; }
    public DeviceFileStatus Status { get; set; } = DeviceFileStatus.NotRequired;
    public long BytesTransferred { get; set; }
    public string? ErrorMessage { get; set; }
    public DateTimeOffset? VerifiedAt { get; set; }
    public Device Device { get; set; } = null!;
    public PresentationVersion PresentationVersion { get; set; } = null!;
}

public sealed class ReadinessCheck : Entity
{
    public Guid EventId { get; set; }
    public string Code { get; set; } = null!;
    public string Description { get; set; } = null!;
    public bool IsCritical { get; set; }
    public ReadinessResult Result { get; set; } = ReadinessResult.Pending;
    public string? DetailsJson { get; set; }
    public Guid? CheckedByUserId { get; set; }
    public Event Event { get; set; } = null!;
}

public sealed class AuditEvent : Entity
{
    public Guid? ActorUserId { get; set; }
    public Guid? DeviceId { get; set; }
    public Guid? EventId { get; set; }
    public string Action { get; set; } = null!;
    public string? TargetType { get; set; }
    public Guid? TargetId { get; set; }
    public string Result { get; set; } = null!;
    public string CorrelationId { get; set; } = null!;
    public string? BeforeJson { get; set; }
    public string? AfterJson { get; set; }
}
