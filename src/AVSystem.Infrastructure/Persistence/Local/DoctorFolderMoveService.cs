using AVSystem.Core.Domain;
using Microsoft.EntityFrameworkCore;

namespace AVSystem.Infrastructure.Persistence.Local;

public sealed class DoctorFolderMoveService
{
    public async Task MoveAsync(LocalDbContext db, string packageRoot, Guid speakerFolderId, int newDayNumber, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(newDayNumber);
        var folder = await db.SpeakerFolders
            .Include(x => x.Presentations)
            .ThenInclude(x => x.Versions)
            .SingleAsync(x => x.Id == speakerFolderId, cancellationToken);
        // Include tracked/unsaved protection and the persisted state: an existing
        // context may hold an older Available value after another context prepares it.
        if (folder.Presentations.SelectMany(p => p.Versions)
                .Any(v => v.State is LocalFileState.Prepared or LocalFileState.Live)
            || await db.PresentationVersions.AnyAsync(v =>
                v.Presentation.LocalSpeakerFolderId == speakerFolderId
                && (v.State == LocalFileState.Prepared || v.State == LocalFileState.Live), cancellationToken))
            throw new InvalidOperationException("A doctor folder containing a prepared or live presentation cannot be moved.");
        var root = ValidatePackageRoot(packageRoot);
        var oldPath = ResolvePackagePath(root, folder.RelativePath);
        var oldRelativePath = Path.GetRelativePath(root, oldPath).Replace('\\', '/');
        var newRelativePath = EventPackageLayout.RelativeDoctorPath(newDayNumber, folder.StableSpeakerId, folder.DisplayName);
        var newPath = ResolvePackagePath(root, newRelativePath);
        var temporaryPath = ResolvePackagePath(root, oldRelativePath + $".moving-{Guid.NewGuid():N}");
        // Validate every original and planned path before creating even a parent directory.
        // A version outside this doctor's folder is not silently repaired or reassigned.
        var versions = folder.Presentations.SelectMany(p => p.Versions).Select(version =>
        {
            var original = ResolvePackagePath(root, version.RelativePath);
            if (!IsDescendant(oldPath, original))
                throw new ArgumentException("A presentation version must be inside its doctor folder.");
            var suffix = Path.GetRelativePath(oldPath, original);
            var rewritten = Path.GetRelativePath(root, Path.Combine(newPath, suffix));
            ResolvePackagePath(root, rewritten);
            ResolvePackagePath(root, Path.GetRelativePath(root, Path.Combine(temporaryPath, suffix)));
            return (Version: version, RelativePath: rewritten.Replace('\\', '/'));
        }).ToArray();
        if (folder.DayNumber == newDayNumber) return;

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
            foreach (var item in versions)
                item.Version.RelativePath = item.RelativePath;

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

    private static string ValidatePackageRoot(string packageRoot)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(packageRoot);
        if (!Path.IsPathFullyQualified(packageRoot)
            || packageRoot.Replace('\\', '/').Split('/').Any(part => part is "." or ".."))
            throw new ArgumentException("The package root must be an absolute directory without traversal.", nameof(packageRoot));
        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(packageRoot));
        if (string.Equals(root, Path.TrimEndingDirectorySeparator(Path.GetPathRoot(root)!), PathComparison))
            throw new ArgumentException("A filesystem root is not an event package.", nameof(packageRoot));
        RejectReparseTraversal(root);
        if (!Directory.Exists(root)) throw new DirectoryNotFoundException("The event package directory does not exist.");
        return root;
    }

    private static string ResolvePackagePath(string root, string relativePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(relativePath);
        var normalized = relativePath.Replace('\\', Path.DirectorySeparatorChar).Replace('/', Path.DirectorySeparatorChar);
        var parts = normalized.Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries);
        if (Path.IsPathRooted(normalized) || parts.Length == 0
            || parts.Any(part => part is "." or ".." || part.EndsWith('.') || part.EndsWith(' ')
                || part.Contains(':') || part.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0))
            throw new ArgumentException("Package paths must be safe relative paths without traversal.", nameof(relativePath));
        var fullPath = Path.GetFullPath(Path.Combine(root, normalized));
        if (!IsDescendant(root, fullPath))
            throw new ArgumentException("The path must remain inside the event package.", nameof(relativePath));
        RejectReparseTraversal(fullPath);
        return fullPath;
    }

    private static bool IsDescendant(string parent, string path) =>
        path.StartsWith(Path.TrimEndingDirectorySeparator(parent) + Path.DirectorySeparatorChar, PathComparison);

    private static StringComparison PathComparison => OperatingSystem.IsWindows()
        ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    private static void RejectReparseTraversal(string path)
    {
        // Inspect existing components, including package-root ancestors. Missing planned
        // destinations are permitted, but access errors and reparse points fail closed.
        for (var current = path; current is not null; current = Path.GetDirectoryName(current))
        {
            FileAttributes attributes;
            try { attributes = File.GetAttributes(current); }
            catch (FileNotFoundException) { continue; }
            catch (DirectoryNotFoundException) { continue; }
            if ((attributes & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Package paths cannot traverse a junction, symbolic link or other reparse point.");
            if (current != path && (attributes & FileAttributes.Directory) == 0)
                throw new IOException("A package path ancestor is not a directory.");
        }
    }
}
