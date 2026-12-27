using System.Security.Cryptography;
using AVSystem.Core.Domain;
using Microsoft.EntityFrameworkCore;

namespace AVSystem.Infrastructure.Persistence.Local;

public sealed record PresentationRegistrationResult(
    LocalPresentation Presentation,
    LocalPresentationVersion Version,
    bool AlreadyRegistered);

public sealed class PresentationLifecycleService
{
    public async Task<PresentationRegistrationResult> RegisterAsync(
        LocalDbContext db,
        string packageRoot,
        Guid talkId,
        string sourceFilePath,
        string source,
        string? presentationKey = null,
        CancellationToken cancellationToken = default)
    {
        var root = ValidatePackageRoot(packageRoot);
        var sourcePath = ValidateSourceFile(sourceFilePath);
        ArgumentException.ThrowIfNullOrWhiteSpace(source);
        var talk = await LoadTalkAsync(db, talkId, cancellationToken);
        var fileInfo = new FileInfo(sourcePath);
        var checksum = await ComputeSha256Async(sourcePath, cancellationToken);

        var duplicate = talk.Presentations.SelectMany(x => x.Versions)
            .FirstOrDefault(x => x.ChecksumSha256.Equals(checksum, StringComparison.OrdinalIgnoreCase)
                && x.FileSizeBytes == fileInfo.Length);
        if (duplicate is not null)
            return new PresentationRegistrationResult(talk.Presentations.First(x => x.Id == duplicate.LocalPresentationId), duplicate, true);

        var title = Path.GetFileNameWithoutExtension(sourcePath);
        var stablePresentationId = string.IsNullOrWhiteSpace(presentationKey)
            ? $"{talk.ExternalTalkId}-PRES-{EventPackageLayout.Slugify(title)}"
            : presentationKey.Trim();
        var presentation = talk.Presentations.FirstOrDefault(x => x.StablePresentationId == stablePresentationId);
        if (presentation is null)
        {
            presentation = new LocalPresentation
            {
                LocalEventId = talk.LocalEventId,
                LocalTalkId = talk.Id,
                StablePresentationId = stablePresentationId,
                Title = title
            };
            db.Presentations.Add(presentation);
            talk.Presentations.Add(presentation);
        }

        var versionNumber = presentation.Versions.Count == 0 ? 1 : presentation.Versions.Max(x => x.VersionNumber) + 1;
        var versionId = $"{presentation.StablePresentationId}-V{versionNumber:000}";
        var extension = Path.GetExtension(sourcePath);
        var internalRelativePath = EventPackageLayout.RelativeInternalVersionPath(presentation.StablePresentationId, versionId, extension);
        var targetPath = ResolvePackagePath(root, internalRelativePath);
        var operation = new LocalPendingOperation
        {
            LocalEventId = talk.LocalEventId,
            OperationType = "RegisterPresentationVersion",
            EntityType = nameof(LocalPresentationVersion),
            EntityId = versionId,
            State = "Running",
            SourceRelativePath = sourcePath,
            TargetRelativePath = internalRelativePath
        };
        db.PendingOperations.Add(operation);
        await db.SaveChangesAsync(cancellationToken);

        try
        {
            await CopyAtomicallyAsync(sourcePath, targetPath, overwrite: false, cancellationToken);
            var version = new LocalPresentationVersion
            {
                LocalPresentationId = presentation.Id,
                StableVersionId = versionId,
                VersionNumber = versionNumber,
                R2ObjectKey = $"local/{talk.ExternalTalkId}/{versionId}{extension}",
                RelativePath = internalRelativePath,
                InternalRelativePath = internalRelativePath,
                ChecksumSha256 = checksum,
                FileSizeBytes = fileInfo.Length,
                OriginalFileName = Path.GetFileName(sourcePath),
                ContentType = GuessContentType(extension),
                ValidationStatus = "Pending",
                ScanStatus = "Pending",
                Source = source,
                IsEligible = false,
                IsLocallyAvailable = true,
                CreatedAtUtc = DateTime.UtcNow,
                State = LocalFileState.Available
            };
            db.PresentationVersions.Add(version);
            operation.EntityId = version.Id.ToString("D");
            operation.State = "Completed";
            await db.SaveChangesAsync(cancellationToken);
            return new PresentationRegistrationResult(presentation, version, false);
        }
        catch (Exception error)
        {
            operation.State = "Failed";
            operation.EntityId = versionId;
            await TrySaveOperationFailureAsync(db, operation, error, cancellationToken);
            throw;
        }
    }

    public async Task<LocalPresentationVersion> SelectDefaultVersionAsync(
        LocalDbContext db,
        Guid presentationId,
        Guid versionId,
        string selectedBy,
        CancellationToken cancellationToken = default,
        string? selectedByUserId = null,
        string? identitySource = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(selectedBy);
        if (selectedByUserId is not null) ArgumentException.ThrowIfNullOrWhiteSpace(selectedByUserId);
        await using var transaction = db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(cancellationToken) : null;
        var presentation = await db.Presentations.Include(x => x.Versions).Include(x => x.Talk)
            .SingleAsync(x => x.Id == presentationId, cancellationToken);
        var version = presentation.Versions.SingleOrDefault(x => x.Id == versionId)
            ?? throw new InvalidOperationException("The selected version does not belong to the presentation.");
        EnsureOperationallyReady(version);
        var previous = (await ResolveDefaultVersionAsync(db, presentationId, cancellationToken))?.Id;
        // This relationship has a unique presentation key: it stores the current
        // explicit choice, not an append-only selection list. Preserve changes in
        // the audit journal while updating that choice in the same transaction.
        var selection = await db.DefaultVersionSelections.Where(x => x.LocalPresentationId == presentationId)
            .OrderByDescending(x => x.SelectedAtUtc).ThenByDescending(x => x.Id).FirstOrDefaultAsync(cancellationToken);
        if (selection is null)
            db.DefaultVersionSelections.Add(selection = new LocalDefaultVersionSelection { LocalPresentationId = presentationId });
        selection.LocalPresentationVersionId = versionId;
        selection.SelectedAtUtc = DateTime.UtcNow;
        selection.SelectedBy = selectedBy;
        selection.SelectionSource = "Explicit";
        db.AuditEvents.Add(new LocalAuditEvent { LocalEventId = presentation.LocalEventId,
            Action = "PresentationDefaultSelected", TargetType = nameof(LocalPresentation), TargetId = presentationId.ToString("D"),
            Result = "Selected", OccurredAtUtc = selection.SelectedAtUtc,
            BeforeJson = System.Text.Json.JsonSerializer.Serialize(new { versionId = previous }),
            AfterJson = System.Text.Json.JsonSerializer.Serialize(new { versionId, previousVersionId = previous,
                stableVersionId = version.StableVersionId, actor = selectedBy, actorId = selectedByUserId,
                actorDisplayName = selectedBy, identitySource, selectedAtUtc = selection.SelectedAtUtc,
                talkId = presentation.LocalTalkId, stableTalkId = presentation.Talk?.ExternalTalkId }) });
        presentation.DefaultVersionId = versionId;
        await db.SaveChangesAsync(cancellationToken);
        if (transaction is not null) await transaction.CommitAsync(cancellationToken);
        return version;
    }

    public async Task<LocalPresentationVersion?> ResolveDefaultVersionAsync(
        LocalDbContext db,
        Guid presentationId,
        CancellationToken cancellationToken = default)
    {
        var presentation = await db.Presentations.Include(x => x.Versions)
            .Include(x => x.DefaultVersionSelection)
            .SingleAsync(x => x.Id == presentationId, cancellationToken);
        var explicitSelection = await db.DefaultVersionSelections
            .Where(x => x.LocalPresentationId == presentationId)
            .OrderByDescending(x => x.SelectedAtUtc)
            .ThenByDescending(x => x.Id)
            .FirstOrDefaultAsync(cancellationToken);
        var reviewRows = await db.AuditEvents.Where(a => a.LocalEventId == presentation.LocalEventId &&
            a.Action == "PresentationHumanReview").OrderByDescending(a => a.OccurredAtUtc).ThenByDescending(a => a.Id)
            .Select(a => new { a.TargetId, a.Result }).ToListAsync(cancellationToken);
        var rejected = reviewRows.GroupBy(a => a.TargetId).Where(g => g.First().Result == "Rejected")
            .Select(g => g.Key).ToHashSet();
        var selected = explicitSelection is null
            ? presentation.Versions.Where(v => IsOperationallyReady(v) && !rejected.Contains(v.Id.ToString("D")))
                .OrderByDescending(x => x.CreatedAtUtc).ThenByDescending(x => x.VersionNumber).FirstOrDefault()
            : presentation.Versions.SingleOrDefault(x => x.Id == explicitSelection.LocalPresentationVersionId);
        if (presentation.DefaultVersionId != selected?.Id)
        {
            presentation.DefaultVersionId = selected?.Id;
            await db.SaveChangesAsync(cancellationToken);
        }
        return selected;
    }

    public async Task SetOpenedVersionAsync(LocalDbContext db, Guid presentationId, Guid versionId, CancellationToken cancellationToken = default)
    {
        var presentation = await db.Presentations.Include(x => x.Versions).Include(x => x.RuntimeState).SingleAsync(x => x.Id == presentationId, cancellationToken);
        var version = presentation.Versions.SingleOrDefault(x => x.Id == versionId)
            ?? throw new InvalidOperationException("The opened version does not belong to the presentation.");
        EnsureOperationallyReady(version);
        if (presentation.RuntimeState?.OpenedVersionId is Guid current && current != versionId)
            throw new InvalidOperationException("The currently opened version must be released before another version is opened.");
        var state = presentation.RuntimeState ?? new LocalPresentationRuntimeState { LocalPresentationId = presentationId };
        state.OpenedVersionId = versionId;
        state.UpdatedAtUtc = DateTime.UtcNow;
        if (presentation.RuntimeState is null) db.PresentationRuntimeStates.Add(state);
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task ReleaseVersionAsync(LocalDbContext db, Guid presentationId, CancellationToken cancellationToken = default)
    {
        var state = await db.PresentationRuntimeStates.SingleOrDefaultAsync(x => x.LocalPresentationId == presentationId, cancellationToken);
        if (state is null) return;
        state.OpenedVersionId = null;
        state.ActiveVersionId = null;
        state.UpdatedAtUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task SynchronizeTalkFolderAsync(LocalDbContext db, string packageRoot, Guid talkId, CancellationToken cancellationToken = default)
    {
        var root = ValidatePackageRoot(packageRoot);
        var talk = await LoadTalkAsync(db, talkId, cancellationToken);
        var dayNumber = talk.Session.EventDay.DayNumber;
        var speakerNames = talk.TalkSpeakers.Select(x => x.Speaker.DisplayName);
        var talkRelativePath = EventPackageLayout.RelativeTalkPath(dayNumber, talk.Session.Hall.Name, speakerNames, talk.ExternalTalkId, talk.Title);
        var talkPath = ResolvePackagePath(root, talkRelativePath);
        var runtimeStates = await db.PresentationRuntimeStates.Where(x => x.LocalPresentationId != Guid.Empty).ToListAsync(cancellationToken);
        var activeVersionIds = runtimeStates.SelectMany(x => new[] { x.ActiveVersionId, x.OpenedVersionId }).Where(x => x.HasValue).Select(x => x!.Value).ToHashSet();
        var selectedByPresentation = new Dictionary<Guid, LocalPresentationVersion?>();
        foreach (var presentation in talk.Presentations.OrderBy(x => x.StablePresentationId, StringComparer.OrdinalIgnoreCase))
            selectedByPresentation[presentation.Id] = await ResolveDefaultVersionAsync(db, presentation.Id, cancellationToken);

        var planned = new List<(LocalPresentationVersion Version, string RelativePath)>();
        var multiple = talk.Presentations.Count > 1;
        foreach (var presentation in talk.Presentations)
        {
            var selected = selectedByPresentation[presentation.Id];
            foreach (var version in presentation.Versions.OrderBy(x => x.VersionNumber))
            {
                var fileName = SafeFileName(version.OriginalFileName, version.StableVersionId);
                var relative = version == selected
                    ? Path.Combine(talkRelativePath, multiple ? $"Default Presentation - {EventPackageLayout.Slugify(presentation.StablePresentationId)}{Path.GetExtension(fileName)}" : $"Default Presentation{Path.GetExtension(fileName)}")
                    : Path.Combine(talkRelativePath, "old-versions", EventPackageLayout.Slugify(presentation.StablePresentationId), $"Version {version.VersionNumber:000}", fileName);
                planned.Add((version, relative.Replace('\\', '/')));
            }
        }

        if (planned.Any(x => activeVersionIds.Contains(x.Version.Id) && !string.Equals(x.Version.RelativePath, x.RelativePath, StringComparison.OrdinalIgnoreCase)))
        {
            await QueueFolderOperationAsync(db, talk.LocalEventId, talkId, "MoveTalkFolder", talkPath.ToString(), talkRelativePath, cancellationToken);
            return;
        }

        var operation = await QueueFolderOperationAsync(db, talk.LocalEventId, talkId, "MaterializeTalkFolder", null, talkRelativePath, cancellationToken);
        try
        {
            foreach (var item in planned)
            {
                if (!IsOperationallyReady(item.Version) && selectedByPresentation.Values.Contains(item.Version))
                    throw new InvalidOperationException("The selected default version is not operationally ready.");
                var internalRelative = item.Version.InternalRelativePath ?? item.Version.RelativePath;
                var source = ResolvePackagePath(root, internalRelative);
                var target = ResolvePackagePath(root, item.RelativePath);
                if (!File.Exists(source)) throw new FileNotFoundException("The immutable internal presentation file is missing.", source);
                await CopyAtomicallyAsync(source, target, overwrite: true, cancellationToken);
                item.Version.RelativePath = item.RelativePath;
            }
            operation.State = "Completed";
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (Exception error)
        {
            operation.State = "Failed";
            await TrySaveOperationFailureAsync(db, operation, error, cancellationToken);
            throw;
        }
    }

    public async Task RecoverPendingOperationsAsync(LocalDbContext db, string packageRoot, CancellationToken cancellationToken = default)
    {
        var root = ValidatePackageRoot(packageRoot);
        var operations = await db.PendingOperations.Where(x => x.State == "Pending" || x.State == "Running").ToListAsync(cancellationToken);
        foreach (var operation in operations)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(operation.SourceRelativePath) || string.IsNullOrWhiteSpace(operation.TargetRelativePath))
                    throw new InvalidOperationException("The pending operation has no recoverable paths.");
                var source = Path.IsPathFullyQualified(operation.SourceRelativePath) ? operation.SourceRelativePath : ResolvePackagePath(root, operation.SourceRelativePath);
                var target = ResolvePackagePath(root, operation.TargetRelativePath);
                if (!File.Exists(target)) await CopyAtomicallyAsync(source, target, overwrite: false, cancellationToken);
                operation.State = "Completed";
            }
            catch (Exception error)
            {
                operation.State = "Failed";
                db.RecoveryMetadata.Add(new LocalRecoveryMetadata { LocalEventId = operation.LocalEventId, OperationType = operation.OperationType, State = "ManualReview", SourcePath = operation.SourceRelativePath, TargetPath = operation.TargetRelativePath, Details = error.Message });
            }
        }
        await db.SaveChangesAsync(cancellationToken);
    }

    private static async Task<LocalTalk> LoadTalkAsync(LocalDbContext db, Guid talkId, CancellationToken cancellationToken) =>
        await db.Talks.Include(x => x.Session).ThenInclude(x => x.EventDay)
            .Include(x => x.Session).ThenInclude(x => x.Hall)
            .Include(x => x.TalkSpeakers).ThenInclude(x => x.Speaker)
            .Include(x => x.Presentations).ThenInclude(x => x.Versions)
            .SingleAsync(x => x.Id == talkId, cancellationToken);

    private static bool IsOperationallyReady(LocalPresentationVersion version) =>
        version.IsLocallyAvailable && version.IsEligible && version.State is not (LocalFileState.Pending or LocalFileState.Failed or LocalFileState.Downloading or LocalFileState.Verifying)
        && version.ValidationStatus.Equals("Valid", StringComparison.OrdinalIgnoreCase)
        && version.ScanStatus is "Passed" or "Complete" or "NotRequired";

    private static void EnsureOperationallyReady(LocalPresentationVersion version)
    {
        if (!IsOperationallyReady(version)) throw new InvalidOperationException("Only a locally available, eligible, validated and scanned version can be selected or opened.");
    }

    private static string SafeFileName(string? originalFileName, string fallback)
    {
        var extension = Path.GetExtension(originalFileName ?? string.Empty);
        var stem = Path.GetFileNameWithoutExtension(originalFileName ?? fallback);
        return EventPackageLayout.Slugify(stem) + extension.ToLowerInvariant();
    }

    private static string GuessContentType(string extension) => extension.ToLowerInvariant() switch
    {
        ".ppt" => "application/vnd.ms-powerpoint",
        ".pptx" => "application/vnd.openxmlformats-officedocument.presentationml.presentation",
        ".pdf" => "application/pdf",
        _ => "application/octet-stream"
    };

    private static async Task<string> ComputeSha256Async(string path, CancellationToken cancellationToken)
    {
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 128 * 1024, useAsync: true);
        var hash = await SHA256.HashDataAsync(stream, cancellationToken);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    private static async Task CopyAtomicallyAsync(string source, string target, bool overwrite, CancellationToken cancellationToken)
    {
        if (string.Equals(Path.GetFullPath(source), Path.GetFullPath(target), StringComparison.OrdinalIgnoreCase)) return;
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        var temporary = target + $".partial-{Guid.NewGuid():N}";
        try
        {
            await using (var input = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read, 128 * 1024, useAsync: true))
            await using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 128 * 1024, useAsync: true))
                await input.CopyToAsync(output, cancellationToken);
            File.Move(temporary, target, overwrite);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }

    private static async Task<LocalPendingOperation> QueueFolderOperationAsync(LocalDbContext db, Guid eventId, Guid talkId, string operationType, string? source, string target, CancellationToken cancellationToken)
    {
        var operation = new LocalPendingOperation { LocalEventId = eventId, OperationType = operationType, EntityType = nameof(LocalTalk), EntityId = talkId.ToString("D"), State = "Running", SourceRelativePath = source, TargetRelativePath = target };
        db.PendingOperations.Add(operation);
        await db.SaveChangesAsync(cancellationToken);
        return operation;
    }

    private static async Task TrySaveOperationFailureAsync(LocalDbContext db, LocalPendingOperation operation, Exception error, CancellationToken cancellationToken)
    {
        operation.State = "Failed";
        db.RecoveryMetadata.Add(new LocalRecoveryMetadata { LocalEventId = operation.LocalEventId, OperationType = operation.OperationType, State = "ManualReview", SourcePath = operation.SourceRelativePath, TargetPath = operation.TargetRelativePath, Details = error.Message });
        try { await db.SaveChangesAsync(cancellationToken); } catch { /* preserve the original filesystem/database error */ }
    }

    private static string ValidateSourceFile(string sourceFilePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceFilePath);
        var path = Path.GetFullPath(sourceFilePath);
        if (!Path.IsPathFullyQualified(sourceFilePath) || !File.Exists(path)) throw new FileNotFoundException("The source presentation file does not exist.", sourceFilePath);
        if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0) throw new IOException("Source presentation files cannot be reparse points.");
        return path;
    }

    private static string ValidatePackageRoot(string packageRoot)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(packageRoot);
        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(packageRoot));
        if (!Path.IsPathFullyQualified(packageRoot) || !Directory.Exists(root) || string.Equals(root, Path.GetPathRoot(root), StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("The package root must be an existing absolute event directory.", nameof(packageRoot));
        return root;
    }

    private static string ResolvePackagePath(string root, string relativePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(relativePath);
        var normalized = relativePath.Replace('\\', Path.DirectorySeparatorChar).Replace('/', Path.DirectorySeparatorChar);
        if (Path.IsPathRooted(normalized) || normalized.Split(Path.DirectorySeparatorChar).Any(x => x is "" or "." or ".." || x.Contains(':') || x.EndsWith('.') || x.EndsWith(' ')))
            throw new ArgumentException("Package paths must be safe relative paths without traversal.", nameof(relativePath));
        var full = Path.GetFullPath(Path.Combine(root, normalized));
        var prefix = Path.TrimEndingDirectorySeparator(root) + Path.DirectorySeparatorChar;
        if (!full.StartsWith(prefix, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
            throw new ArgumentException("The path must remain inside the event package.", nameof(relativePath));
        return full;
    }
}
