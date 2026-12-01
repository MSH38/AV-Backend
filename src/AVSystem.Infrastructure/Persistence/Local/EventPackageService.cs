using AVSystem.Core.Domain;
using Microsoft.EntityFrameworkCore;

namespace AVSystem.Infrastructure.Persistence.Local;

public sealed class EventPackageService
{
    public async Task<EventPackageLayout> CreateAsync(string packagesRoot, string eventName, int year, string externalEventId, CancellationToken cancellationToken = default)
    {
        var layout = EventPackageLayout.Create(packagesRoot, eventName, year);
        Directory.CreateDirectory(layout.RootPath);
        foreach (var directory in new[] { layout.AgendaPath, layout.DaysPath, layout.DesignsPath, layout.TimersPath, layout.SyncPath, Path.Combine(layout.SyncPath, "staging"), Path.Combine(layout.SyncPath, "failed"), layout.RecoveryPath, layout.LogsPath })
            Directory.CreateDirectory(directory);

        var options = new DbContextOptionsBuilder<LocalDbContext>().UseSqlite($"Data Source={layout.DatabasePath}").Options;
        await using var db = new LocalDbContext(options);
        await db.Database.MigrateAsync(cancellationToken);
        if (!await db.Events.AnyAsync(x => x.ExternalEventId == externalEventId, cancellationToken))
        {
            db.Events.Add(new LocalEvent
            {
                ExternalEventId = externalEventId,
                EventName = eventName,
                EventYear = year,
                PackageName = Path.GetFileName(layout.RootPath),
                LastSynchronizedAtUtc = DateTime.UtcNow
            });
            await db.SaveChangesAsync(cancellationToken);
        }

        return layout;
    }
}
