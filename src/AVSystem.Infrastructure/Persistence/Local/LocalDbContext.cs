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

        modelBuilder.Entity<LocalPresentation>().HasOne<LocalPresentationVersion>().WithMany().HasForeignKey(x => x.DefaultVersionId).OnDelete(DeleteBehavior.SetNull);
        modelBuilder.Entity<LocalSpeakerFolder>().HasOne(x => x.LocalEvent).WithMany(x => x.SpeakerFolders).HasForeignKey(x => x.LocalEventId).OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<LocalPresentation>().HasOne(x => x.SpeakerFolder).WithMany(x => x.Presentations).HasForeignKey(x => x.LocalSpeakerFolderId).OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<LocalAgendaItem>().HasOne(x => x.SpeakerFolder).WithMany(x => x.AgendaItems).HasForeignKey(x => x.LocalSpeakerFolderId).OnDelete(DeleteBehavior.SetNull);
        modelBuilder.Entity<LocalPresentationVersion>().HasOne(x => x.Presentation).WithMany(x => x.Versions).HasForeignKey(x => x.LocalPresentationId).OnDelete(DeleteBehavior.Cascade);
    }
}
