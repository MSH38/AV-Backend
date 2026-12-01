using AVSystem.Core.Domain;
using Microsoft.EntityFrameworkCore;

namespace AVSystem.Infrastructure.Persistence.Cloud;

public sealed class CloudDbContext(DbContextOptions<CloudDbContext> options) : DbContext(options)
{
    public DbSet<User> Users => Set<User>();
    public DbSet<Role> Roles => Set<Role>();
    public DbSet<Permission> Permissions => Set<Permission>();
    public DbSet<UserRole> UserRoles => Set<UserRole>();
    public DbSet<RolePermission> RolePermissions => Set<RolePermission>();
    public DbSet<HallProductionSetup> HallProductionSetups => Set<HallProductionSetup>();
    public DbSet<Device> Devices => Set<Device>();
    public DbSet<Event> Events => Set<Event>();
    public DbSet<EventHallAssignment> EventHallAssignments => Set<EventHallAssignment>();
    public DbSet<AgendaSnapshot> AgendaSnapshots => Set<AgendaSnapshot>();
    public DbSet<AgendaItem> AgendaItems => Set<AgendaItem>();
    public DbSet<Speaker> Speakers => Set<Speaker>();
    public DbSet<EventSpeaker> EventSpeakers => Set<EventSpeaker>();
    public DbSet<Presentation> Presentations => Set<Presentation>();
    public DbSet<PresentationVersion> PresentationVersions => Set<PresentationVersion>();
    public DbSet<UploadLink> UploadLinks => Set<UploadLink>();
    public DbSet<DeviceFileState> DeviceFileStates => Set<DeviceFileState>();
    public DbSet<ReadinessCheck> ReadinessChecks => Set<ReadinessCheck>();
    public DbSet<AuditEvent> AuditEvents => Set<AuditEvent>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema("av");
        modelBuilder.Entity<Entity>().HasKey(x => x.Id);
        modelBuilder.Entity<Entity>().UseTpcMappingStrategy();

        foreach (var entity in modelBuilder.Model.GetEntityTypes())
        {
            if (typeof(Entity).IsAssignableFrom(entity.ClrType))
            {
                modelBuilder.Entity(entity.ClrType).Property<DateTimeOffset>(nameof(Entity.CreatedAt)).HasDefaultValueSql("now()");
                modelBuilder.Entity(entity.ClrType).Property<DateTimeOffset>(nameof(Entity.UpdatedAt)).HasDefaultValueSql("now()");
            }
        }

        modelBuilder.Entity<User>().HasIndex(x => x.ExternalSubject).IsUnique();
        modelBuilder.Entity<Permission>().HasIndex(x => x.Code).IsUnique();
        modelBuilder.Entity<Role>().HasIndex(x => x.Name).IsUnique();
        modelBuilder.Entity<Device>().HasIndex(x => x.ExternalDeviceId).IsUnique();
        modelBuilder.Entity<Event>().HasIndex(x => x.ExternalEventId).IsUnique();
        modelBuilder.Entity<Speaker>().HasIndex(x => x.ExternalSpeakerId).IsUnique();
        modelBuilder.Entity<UploadLink>().HasIndex(x => x.TokenHash).IsUnique();
        modelBuilder.Entity<PresentationVersion>().HasIndex(x => new { x.PresentationId, x.VersionNumber }).IsUnique();
        modelBuilder.Entity<PresentationVersion>().HasIndex(x => x.ChecksumSha256);
        modelBuilder.Entity<DeviceFileState>().HasIndex(x => new { x.DeviceId, x.PresentationVersionId }).IsUnique();
        modelBuilder.Entity<EventHallAssignment>().HasIndex(x => new { x.HallProductionSetupId, x.ReleasedAt });
        modelBuilder.Entity<AgendaSnapshot>().HasIndex(x => new { x.EventId, x.SnapshotNumber }).IsUnique();

        modelBuilder.Entity<UserRole>().HasIndex(x => new { x.UserId, x.RoleId }).IsUnique();
        modelBuilder.Entity<RolePermission>().HasIndex(x => new { x.RoleId, x.PermissionId }).IsUnique();

        modelBuilder.Entity<EventSpeaker>().HasOne(x => x.Speaker).WithMany(x => x.Events).HasForeignKey(x => x.SpeakerId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<Presentation>().HasOne<PresentationVersion>().WithMany().HasForeignKey(x => x.DefaultVersionId).OnDelete(DeleteBehavior.SetNull);
        modelBuilder.Entity<PresentationVersion>().HasOne<UploadLink>().WithMany().HasForeignKey(x => x.UploadLinkId).OnDelete(DeleteBehavior.SetNull);
        modelBuilder.Entity<Device>().HasOne(x => x.HallProductionSetup).WithMany(x => x.Devices).HasForeignKey(x => x.HallProductionSetupId).OnDelete(DeleteBehavior.SetNull);

        modelBuilder.Entity<Permission>().HasData(SeedPermissions());
        modelBuilder.Entity<Role>().HasData(SeedRoles());
    }

    private static IEnumerable<Permission> SeedPermissions() =>
    [
        PermissionSeed("events.view", "View events and agendas"),
        PermissionSeed("events.override", "Edit local event overrides"),
        PermissionSeed("presentations.manage", "Upload, download, and manage presentations"),
        PermissionSeed("presentations.approve", "Approve presentation versions"),
        PermissionSeed("presentations.select-default", "Select the default presentation version"),
        PermissionSeed("podium.control", "Control podium presentation operation"),
        PermissionSeed("timer.control", "Control timers and live cues"),
        PermissionSeed("devices.manage", "Manage devices and hall setups"),
        PermissionSeed("users.manage", "Manage users, roles, and permissions"),
        PermissionSeed("recovery.manage", "Export and restore recovery packages"),
        PermissionSeed("audit.view", "View audit events")
    ];

    private static IEnumerable<Role> SeedRoles() =>
    [
        RoleSeed("Super Administrator", "Full system administration"),
        RoleSeed("Event Administrator", "Event preparation and recovery"),
        RoleSeed("Media Server Operator", "Live supervision and timer control"),
        RoleSeed("AV Operator", "Presentation and readiness operations"),
        RoleSeed("Podium Operator", "Local podium operation"),
        RoleSeed("Speaker", "Speaker-scoped presentation access"),
        RoleSeed("Auditor", "Read-only operational access")
    ];

    private static Permission PermissionSeed(string code, string description) => new() { Id = DeterministicGuid(code), Code = code, Description = description };
    private static Role RoleSeed(string name, string description) => new() { Id = DeterministicGuid($"role:{name}"), Name = name, Description = description, IsSystemRole = true };
    private static Guid DeterministicGuid(string value) => new(System.Security.Cryptography.MD5.HashData(System.Text.Encoding.UTF8.GetBytes(value)));
}
