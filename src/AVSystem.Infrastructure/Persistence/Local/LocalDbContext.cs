using AVSystem.Core.Domain;
using Microsoft.EntityFrameworkCore;

namespace AVSystem.Infrastructure.Persistence.Local;

public sealed class LocalDbContext(DbContextOptions<LocalDbContext> options) : DbContext(options)
{
    public DbSet<LocalEvent> Events => Set<LocalEvent>();
    public DbSet<LocalAgendaItem> AgendaItems => Set<LocalAgendaItem>();
    public DbSet<LocalSpeakerFolder> SpeakerFolders => Set<LocalSpeakerFolder>();
    public DbSet<LocalPresentation> Presentations => Set<LocalPresentation>();
    public DbSet<LocalPresentationVersion> PresentationVersions => Set<LocalPresentationVersion>();
    public DbSet<LocalSyncQueueItem> SyncQueue => Set<LocalSyncQueueItem>();
    public DbSet<LocalAuditEvent> AuditEvents => Set<LocalAuditEvent>();
    public DbSet<LocalEventDay> EventDays => Set<LocalEventDay>();
    public DbSet<LocalHall> Halls => Set<LocalHall>();
    public DbSet<LocalSession> Sessions => Set<LocalSession>();
    public DbSet<LocalTalk> Talks => Set<LocalTalk>();
    public DbSet<LocalSpeaker> Speakers => Set<LocalSpeaker>();
    public DbSet<LocalTalkSpeaker> TalkSpeakers => Set<LocalTalkSpeaker>();
    public DbSet<LocalDevice> Devices => Set<LocalDevice>();
    public DbSet<LocalDeviceAssignment> DeviceAssignments => Set<LocalDeviceAssignment>();
    public DbSet<LocalDefaultVersionSelection> DefaultVersionSelections => Set<LocalDefaultVersionSelection>();
    public DbSet<LocalPresentationRuntimeState> PresentationRuntimeStates => Set<LocalPresentationRuntimeState>();
    public DbSet<LocalFileManifest> FileManifests => Set<LocalFileManifest>();
    public DbSet<LocalTransferAttempt> TransferAttempts => Set<LocalTransferAttempt>();
    public DbSet<LocalReadinessResult> ReadinessResults => Set<LocalReadinessResult>();
    public DbSet<LocalPendingOperation> PendingOperations => Set<LocalPendingOperation>();
    public DbSet<LocalRecoveryMetadata> RecoveryMetadata => Set<LocalRecoveryMetadata>();

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        ValidateVersionOwnership();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        ValidateVersionOwnership();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    private void ValidateVersionOwnership()
    {
        foreach (var entry in ChangeTracker.Entries<LocalDefaultVersionSelection>().Where(x => x.State is EntityState.Added or EntityState.Modified))
        {
            var version = PresentationVersions.Local.FirstOrDefault(x => x.Id == entry.Entity.LocalPresentationVersionId)
                ?? PresentationVersions.Find(entry.Entity.LocalPresentationVersionId);
            if (version is null || version.LocalPresentationId != entry.Entity.LocalPresentationId)
                throw new InvalidOperationException("The selected default version must belong to the same presentation.");
        }

        foreach (var entry in ChangeTracker.Entries<LocalPresentationRuntimeState>().Where(x => x.State is EntityState.Added or EntityState.Modified))
        {
            foreach (var versionId in new[] { entry.Entity.ActiveVersionId, entry.Entity.OpenedVersionId }.Where(x => x.HasValue).Select(x => x!.Value))
            {
                var version = PresentationVersions.Local.FirstOrDefault(x => x.Id == versionId)
                    ?? PresentationVersions.Find(versionId);
                if (version is null || version.LocalPresentationId != entry.Entity.LocalPresentationId)
                    throw new InvalidOperationException("The active or opened version must belong to the same presentation.");
            }
        }
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<LocalEvent>().HasIndex(x => x.ExternalEventId).IsUnique();
        modelBuilder.Entity<LocalEvent>().HasIndex(x => x.PackageName).IsUnique();
        modelBuilder.Entity<LocalSpeakerFolder>().HasIndex(x => new { x.LocalEventId, x.StableSpeakerId }).IsUnique();
        modelBuilder.Entity<LocalSpeakerFolder>().HasIndex(x => new { x.LocalEventId, x.RelativePath }).IsUnique();
        modelBuilder.Entity<LocalAgendaItem>().HasIndex(x => new { x.LocalEventId, x.ExternalAgendaItemId }).IsUnique();
        modelBuilder.Entity<LocalPresentation>().HasIndex(x => new { x.LocalEventId, x.StablePresentationId }).IsUnique();
        modelBuilder.Entity<LocalPresentationVersion>().HasIndex(x => new { x.LocalPresentationId, x.StableVersionId }).IsUnique();
        modelBuilder.Entity<LocalPresentationVersion>().HasIndex(x => new { x.LocalPresentationId, x.VersionNumber }).IsUnique();
        modelBuilder.Entity<LocalSyncQueueItem>().HasIndex(x => new { x.LocalEventId, x.State, x.NextAttemptAtUtc });
        modelBuilder.Entity<LocalSyncQueueItem>().HasIndex(x => new { x.LocalDeviceId, x.LocalPresentationVersionId, x.State });
        modelBuilder.Entity<LocalTransferAttempt>().HasIndex(x => new { x.LocalEventId, x.LocalDeviceId, x.LocalPresentationVersionId, x.StartedAtUtc });
        modelBuilder.Entity<LocalEventDay>().HasIndex(x => new { x.LocalEventId, x.ExternalDayId }).IsUnique();
        modelBuilder.Entity<LocalEventDay>().HasIndex(x => new { x.LocalEventId, x.DayNumber }).IsUnique();
        modelBuilder.Entity<LocalHall>().HasIndex(x => new { x.LocalEventId, x.ExternalHallId }).IsUnique();
        modelBuilder.Entity<LocalSession>().HasIndex(x => new { x.LocalEventId, x.ExternalSessionId }).IsUnique();
        modelBuilder.Entity<LocalTalk>().HasIndex(x => new { x.LocalEventId, x.ExternalTalkId }).IsUnique();
        modelBuilder.Entity<LocalSpeaker>().HasIndex(x => new { x.LocalEventId, x.ExternalSpeakerId }).IsUnique();
        modelBuilder.Entity<LocalDevice>().HasIndex(x => x.ExternalDeviceId).IsUnique();
        modelBuilder.Entity<LocalDeviceAssignment>().HasIndex(x => new { x.LocalEventId, x.LocalHallId, x.LocalDeviceId }).IsUnique();
        modelBuilder.Entity<LocalDefaultVersionSelection>().HasIndex(x => new { x.LocalPresentationId, x.SelectedAtUtc });
        modelBuilder.Entity<LocalPresentationRuntimeState>().HasIndex(x => x.LocalPresentationId).IsUnique();
        modelBuilder.Entity<LocalFileManifest>().HasIndex(x => new { x.LocalEventId, x.RelativePath }).IsUnique();
        modelBuilder.Entity<LocalReadinessResult>().HasIndex(x => new { x.LocalEventId, x.LocalTalkId, x.LocalPresentationVersionId, x.CheckType, x.CheckedAtUtc });
        modelBuilder.Entity<LocalTalkSpeaker>().HasKey(x => new { x.LocalTalkId, x.LocalSpeakerId });

        modelBuilder.Entity<LocalEventDay>().HasAlternateKey(x => new { x.Id, x.LocalEventId });
        modelBuilder.Entity<LocalHall>().HasAlternateKey(x => new { x.Id, x.LocalEventId });
        modelBuilder.Entity<LocalSession>().HasAlternateKey(x => new { x.Id, x.LocalEventId });
        modelBuilder.Entity<LocalTalk>().HasAlternateKey(x => new { x.Id, x.LocalEventId });
        modelBuilder.Entity<LocalSpeaker>().HasAlternateKey(x => new { x.Id, x.LocalEventId });

        modelBuilder.Entity<LocalPresentation>().HasOne<LocalPresentationVersion>().WithMany().HasForeignKey(x => x.DefaultVersionId).OnDelete(DeleteBehavior.SetNull);
        modelBuilder.Entity<LocalSpeakerFolder>().HasOne(x => x.LocalEvent).WithMany(x => x.SpeakerFolders).HasForeignKey(x => x.LocalEventId).OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<LocalPresentation>().HasOne(x => x.SpeakerFolder).WithMany(x => x.Presentations).HasForeignKey(x => x.LocalSpeakerFolderId).OnDelete(DeleteBehavior.SetNull);
        modelBuilder.Entity<LocalPresentation>().HasOne(x => x.Talk).WithMany(x => x.Presentations).HasForeignKey(x => new { x.LocalTalkId, x.LocalEventId }).HasPrincipalKey(x => new { Id = (Guid?)x.Id, x.LocalEventId }).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<LocalAgendaItem>().HasOne(x => x.SpeakerFolder).WithMany(x => x.AgendaItems).HasForeignKey(x => x.LocalSpeakerFolderId).OnDelete(DeleteBehavior.SetNull);
        modelBuilder.Entity<LocalAgendaItem>().HasOne(x => x.Talk).WithMany().HasForeignKey(x => new { x.LocalTalkId, x.LocalEventId }).HasPrincipalKey(x => new { Id = (Guid?)x.Id, x.LocalEventId }).OnDelete(DeleteBehavior.SetNull);
        modelBuilder.Entity<LocalPresentationVersion>().HasOne(x => x.Presentation).WithMany(x => x.Versions).HasForeignKey(x => x.LocalPresentationId).OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<LocalEventDay>().HasOne(x => x.LocalEvent).WithMany(x => x.Days).HasForeignKey(x => x.LocalEventId).OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<LocalHall>().HasOne(x => x.LocalEvent).WithMany(x => x.Halls).HasForeignKey(x => x.LocalEventId).OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<LocalSession>().HasOne(x => x.LocalEvent).WithMany(x => x.Sessions).HasForeignKey(x => x.LocalEventId).OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<LocalSession>().HasOne(x => x.EventDay).WithMany(x => x.Sessions).HasForeignKey(x => new { x.LocalEventDayId, x.LocalEventId }).HasPrincipalKey(x => new { x.Id, x.LocalEventId }).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<LocalSession>().HasOne(x => x.Hall).WithMany(x => x.Sessions).HasForeignKey(x => new { x.LocalHallId, x.LocalEventId }).HasPrincipalKey(x => new { x.Id, x.LocalEventId }).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<LocalTalk>().HasOne(x => x.LocalEvent).WithMany(x => x.Talks).HasForeignKey(x => x.LocalEventId).OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<LocalTalk>().HasOne(x => x.Session).WithMany(x => x.Talks).HasForeignKey(x => new { x.LocalSessionId, x.LocalEventId }).HasPrincipalKey(x => new { x.Id, x.LocalEventId }).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<LocalSpeaker>().HasOne(x => x.LocalEvent).WithMany(x => x.Speakers).HasForeignKey(x => x.LocalEventId).OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<LocalTalkSpeaker>().HasOne(x => x.Talk).WithMany(x => x.TalkSpeakers).HasForeignKey(x => x.LocalTalkId).OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<LocalTalkSpeaker>().HasOne(x => x.Speaker).WithMany(x => x.TalkSpeakers).HasForeignKey(x => x.LocalSpeakerId).OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<LocalDeviceAssignment>().HasOne(x => x.LocalEvent).WithMany(x => x.DeviceAssignments).HasForeignKey(x => x.LocalEventId).OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<LocalDeviceAssignment>().HasOne(x => x.Hall).WithMany(x => x.DeviceAssignments).HasForeignKey(x => new { x.LocalHallId, x.LocalEventId }).HasPrincipalKey(x => new { x.Id, x.LocalEventId }).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<LocalDeviceAssignment>().HasOne(x => x.Device).WithMany(x => x.Assignments).HasForeignKey(x => x.LocalDeviceId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<LocalDefaultVersionSelection>().HasOne(x => x.Presentation).WithOne(x => x.DefaultVersionSelection).HasForeignKey<LocalDefaultVersionSelection>(x => x.LocalPresentationId).OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<LocalDefaultVersionSelection>().HasOne(x => x.Version).WithMany().HasForeignKey(x => x.LocalPresentationVersionId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<LocalPresentationRuntimeState>().HasOne(x => x.Presentation).WithOne(x => x.RuntimeState).HasForeignKey<LocalPresentationRuntimeState>(x => x.LocalPresentationId).OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<LocalPresentationRuntimeState>().HasOne(x => x.ActiveVersion).WithMany().HasForeignKey(x => x.ActiveVersionId).OnDelete(DeleteBehavior.SetNull);
        modelBuilder.Entity<LocalPresentationRuntimeState>().HasOne(x => x.OpenedVersion).WithMany().HasForeignKey(x => x.OpenedVersionId).OnDelete(DeleteBehavior.SetNull);
        foreach (var entity in new[] { typeof(LocalFileManifest), typeof(LocalTransferAttempt), typeof(LocalReadinessResult), typeof(LocalPendingOperation), typeof(LocalRecoveryMetadata) })
            modelBuilder.Entity(entity).HasOne(typeof(LocalEvent), "LocalEvent").WithMany().HasForeignKey("LocalEventId").OnDelete(DeleteBehavior.Cascade);
    }
}
