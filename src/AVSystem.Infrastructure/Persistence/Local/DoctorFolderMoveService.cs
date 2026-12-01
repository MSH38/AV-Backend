using AVSystem.Core.Domain;
using Microsoft.EntityFrameworkCore;

namespace AVSystem.Infrastructure.Persistence.Local;

public sealed class DoctorFolderMoveService
{
    public async Task MoveAsync(LocalDbContext db, string packageRoot, Guid speakerFolderId, int newDayNumber, CancellationToken cancellationToken = default)
    {
        var folder = await db.SpeakerFolders
            .Include(x => x.Presentations)
            .ThenInclude(x => x.Versions)
            .SingleAsync(x => x.Id == speakerFolderId, cancellationToken);
        if (folder.DayNumber == newDayNumber) return;

        var oldRelativePath = folder.RelativePath;
        var newRelativePath = EventPackageLayout.RelativeDoctorPath(newDayNumber, folder.StableSpeakerId, folder.DisplayName);
        var oldPath = Path.Combine(packageRoot, oldRelativePath);
        var newPath = Path.Combine(packageRoot, newRelativePath);
        var temporaryPath = oldPath + $".moving-{Guid.NewGuid():N}";

        if (!Directory.Exists(oldPath))
            throw new DirectoryNotFoundException($"Doctor folder does not exist: {oldPath}");
        if (Directory.Exists(newPath))
            throw new IOException($"Target doctor folder already exists: {newPath}");

        Directory.CreateDirectory(Path.GetDirectoryName(newPath)!);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            Directory.Move(oldPath, temporaryPath);
            Directory.Move(temporaryPath, newPath);

            folder.DayNumber = newDayNumber;
            folder.RelativePath = newRelativePath.Replace(Path.DirectorySeparatorChar, '/');
            foreach (var presentation in folder.Presentations)
            foreach (var version in presentation.Versions)
                version.RelativePath = RewritePath(version.RelativePath, oldRelativePath, folder.RelativePath);

            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch
        {
            await transaction.RollbackAsync(CancellationToken.None);
            if (Directory.Exists(newPath)) Directory.Move(newPath, oldPath);
            else if (Directory.Exists(temporaryPath)) Directory.Move(temporaryPath, oldPath);
            throw;
        }
    }

    private static string RewritePath(string path, string oldRoot, string newRoot)
    {
        var normalized = path.Replace('\\', '/');
        var oldNormalized = oldRoot.Replace('\\', '/').TrimEnd('/');
        return normalized.StartsWith(oldNormalized + '/', StringComparison.OrdinalIgnoreCase)
            ? newRoot.Replace('\\', '/').TrimEnd('/') + normalized[oldNormalized.Length..]
            : normalized;
    }
}
