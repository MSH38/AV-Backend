using System.Security.Cryptography;
using AVSystem.Core.Domain;
using Microsoft.EntityFrameworkCore;

namespace AVSystem.Infrastructure.Persistence.Local;

public sealed record PresentationImportOptions(
    long MaxFileSizeBytes = 500L * 1024 * 1024,
    bool AllowMacroEnabledFiles = false,
    IReadOnlySet<string>? AllowedExtensions = null)
{
    public static IReadOnlyList<string> SupportedExtensions { get; } = Array.AsReadOnly(new[] { ".pptx", ".pdf", ".ppt" });
}

public sealed record PresentationImportResult(
    PresentationRegistrationResult Registration,
    bool ValidationPassed,
    IReadOnlyList<string> ValidationMessages);

public sealed record FileScanResult(bool Passed, bool IsAvailable, string Details);

public interface ILocalFileScanner
{
    Task<FileScanResult> ScanAsync(string absolutePath, CancellationToken cancellationToken = default);
}

public sealed class UnavailableLocalFileScanner : ILocalFileScanner
{
    public Task<FileScanResult> ScanAsync(string absolutePath, CancellationToken cancellationToken = default) =>
        Task.FromResult(new FileScanResult(false, false, "No antivirus scanner is configured; server-side scanning remains pending."));
}

public sealed record ReadinessCheck(string Name, string Status, string Details);

public sealed record PresentationReadinessReport(
    Guid PresentationVersionId,
    bool IsReady,
    string Status,
    IReadOnlyList<ReadinessCheck> Checks);

public sealed record TalkReadinessReport(
    Guid TalkId,
    bool IsReady,
    string Status,
    IReadOnlyList<PresentationReadinessReport> Presentations,
    string Details);

public sealed class PresentationImportReadinessService(
    PresentationLifecycleService? lifecycle = null,
    ILocalFileScanner? scanner = null)
{
    private readonly PresentationLifecycleService lifecycle = lifecycle ?? new();
    private readonly ILocalFileScanner scanner = scanner ?? new UnavailableLocalFileScanner();

    public async Task<PresentationImportResult> ImportAsync(
        LocalDbContext db,
        string packageRoot,
        Guid talkId,
        string sourceFilePath,
        string importedBy,
        PresentationImportOptions? options = null,
        string? presentationKey = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(importedBy);
        options ??= new PresentationImportOptions();
        var validation = await ValidateSourceAsync(sourceFilePath, options, cancellationToken);
        if (!validation.Passed)
            throw new InvalidDataException(string.Join(" ", validation.Messages));

        var registration = await lifecycle.RegisterAsync(db, packageRoot, talkId, sourceFilePath, "USBImport", presentationKey, cancellationToken);
        var version = registration.Version;
        if (registration.AlreadyRegistered)
            return new PresentationImportResult(registration, version.ValidationStatus == "Valid", validation.Messages);
        version.Source = $"USB:{importedBy}";
        version.ValidationStatus = "Pending";
        version.ScanStatus = "Pending";
        version.IsEligible = false;
        version.State = LocalFileState.Verifying;
        db.FileManifests.Add(new LocalFileManifest
        {
            LocalEventId = registration.Presentation.LocalEventId,
            LocalPresentationVersionId = version.Id,
            RelativePath = version.InternalRelativePath ?? version.RelativePath,
            Sha256 = version.ChecksumSha256,
            FileSizeBytes = version.FileSizeBytes
        });
        await db.SaveChangesAsync(cancellationToken);

        var validated = await ValidateImportedFileAsync(db, packageRoot, version.Id, cancellationToken);
        db.AuditEvents.Add(new LocalAuditEvent
        {
            LocalEventId = registration.Presentation.LocalEventId,
            Action = "PresentationImported",
            TargetType = nameof(LocalPresentationVersion),
            TargetId = version.Id.ToString("D"),
            Result = validated ? "Passed" : "Rejected",
            AfterJson = $"{{\"source\":\"USB\",\"operator\":\"{EscapeJson(importedBy)}\"}}"
        });
        await db.SaveChangesAsync(cancellationToken);
        return new PresentationImportResult(registration, validated, validation.Messages);
    }

    public async Task<bool> ValidateImportedFileAsync(
        LocalDbContext db,
        string packageRoot,
        Guid versionId,
        CancellationToken cancellationToken = default)
    {
        var version = await db.PresentationVersions.Include(x => x.Presentation).SingleAsync(x => x.Id == versionId, cancellationToken);
        try
        {
            var relative = version.InternalRelativePath ?? version.RelativePath;
            var path = ResolvePackagePath(packageRoot, relative);
            if (!File.Exists(path)) throw new FileNotFoundException("The imported file is missing.", path);
            var info = new FileInfo(path);
            var checksum = await ComputeSha256Async(path, cancellationToken);
            if (info.Length != version.FileSizeBytes) throw new InvalidDataException("The imported file size changed.");
            if (!checksum.Equals(version.ChecksumSha256, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("The imported file SHA-256 does not match the registered version.");
            version.ValidationStatus = "Valid";
            version.State = LocalFileState.Available;
            version.IsLocallyAvailable = true;
            version.IsEligible = version.ScanStatus is "Passed" or "Complete" or "NotRequired";
            return true;
        }
        catch
        {
            version.ValidationStatus = "Rejected";
            version.State = LocalFileState.Failed;
            version.IsLocallyAvailable = false;
            version.IsEligible = false;
            return false;
        }
        finally { await db.SaveChangesAsync(cancellationToken); }
    }

    public async Task<FileScanResult> CompleteScanAsync(
        LocalDbContext db,
        string packageRoot,
        Guid versionId,
        CancellationToken cancellationToken = default)
    {
        var version = await db.PresentationVersions.Include(x => x.Presentation).SingleAsync(x => x.Id == versionId, cancellationToken);
        var relative = version.InternalRelativePath ?? version.RelativePath;
        var result = await scanner.ScanAsync(ResolvePackagePath(packageRoot, relative), cancellationToken);
        version.ScanStatus = result.IsAvailable ? (result.Passed ? "Passed" : "Rejected") : "Pending";
        version.IsEligible = result.Passed && result.IsAvailable
            && version.ValidationStatus.Equals("Valid", StringComparison.OrdinalIgnoreCase)
            && version.IsLocallyAvailable;
        if (!result.Passed && result.IsAvailable) version.State = LocalFileState.Failed;
        else if (version.IsEligible) version.State = LocalFileState.Prepared;
        db.AuditEvents.Add(new LocalAuditEvent
        {
            LocalEventId = version.Presentation.LocalEventId,
            Action = "PresentationScanCompleted",
            TargetType = nameof(LocalPresentationVersion),
            TargetId = version.Id.ToString("D"),
            Result = result.IsAvailable ? (result.Passed ? "Passed" : "Rejected") : "Pending",
            AfterJson = $"{{\"details\":\"{EscapeJson(result.Details)}\"}}"
        });
        await db.SaveChangesAsync(cancellationToken);
        return result;
    }

    public async Task<PresentationReadinessReport> EvaluateVersionAsync(
        LocalDbContext db,
        string packageRoot,
        Guid versionId,
        CancellationToken cancellationToken = default)
    {
        var version = await db.PresentationVersions.Include(x => x.Presentation).SingleAsync(x => x.Id == versionId, cancellationToken);
        var checks = new List<ReadinessCheck>();
        var relative = version.InternalRelativePath ?? version.RelativePath;
        var path = ResolvePackagePath(packageRoot, relative);
        var exists = File.Exists(path);
        checks.Add(new ReadinessCheck("LocalFile", exists ? "Passed" : "Failed", exists ? "Immutable local file is available." : "Immutable local file is missing."));
        var hashMatches = false;
        if (exists)
        {
            var info = new FileInfo(path);
            var checksum = await ComputeSha256Async(path, cancellationToken);
            hashMatches = info.Length == version.FileSizeBytes && checksum.Equals(version.ChecksumSha256, StringComparison.OrdinalIgnoreCase);
        }
        checks.Add(new ReadinessCheck("SHA256", hashMatches ? "Passed" : "Failed", hashMatches ? "File hash and size match the manifest." : "File hash or size does not match the manifest."));
        var validationPassed = version.ValidationStatus.Equals("Valid", StringComparison.OrdinalIgnoreCase);
        checks.Add(new ReadinessCheck("Validation", validationPassed ? "Passed" : "Failed", version.ValidationStatus));
        var scanPassed = version.ScanStatus is "Passed" or "Complete" or "NotRequired";
        checks.Add(new ReadinessCheck("Scan", scanPassed ? "Passed" : "Pending", version.ScanStatus));
        var ready = exists && hashMatches && validationPassed && scanPassed && version.IsLocallyAvailable && version.IsEligible;
        var report = new PresentationReadinessReport(versionId, ready, ready ? "Ready" : "NotReady", checks);
        foreach (var check in checks)
            db.ReadinessResults.Add(new LocalReadinessResult { LocalEventId = version.Presentation.LocalEventId, LocalTalkId = version.Presentation.LocalTalkId, LocalPresentationVersionId = versionId, CheckType = check.Name, Status = check.Status, Details = check.Details });
        await db.SaveChangesAsync(cancellationToken);
        return report;
    }

    public async Task<TalkReadinessReport> EvaluateTalkAsync(
        LocalDbContext db,
        string packageRoot,
        Guid talkId,
        CancellationToken cancellationToken = default)
    {
        var talk = await db.Talks.Include(x => x.Presentations).ThenInclude(x => x.Versions).SingleAsync(x => x.Id == talkId, cancellationToken);
        var reports = new List<PresentationReadinessReport>();
        foreach (var presentation in talk.Presentations)
        {
            var selected = await lifecycle.ResolveDefaultVersionAsync(db, presentation.Id, cancellationToken);
            if (selected is null)
                continue;
            reports.Add(await EvaluateVersionAsync(db, packageRoot, selected.Id, cancellationToken));
        }
        var ready = talk.Presentations.Count > 0 && reports.Count == talk.Presentations.Count && reports.All(x => x.IsReady);
        db.ReadinessResults.Add(new LocalReadinessResult { LocalEventId = talk.LocalEventId, LocalTalkId = talkId, CheckType = "TalkPresentationReadiness", Status = ready ? "Ready" : "NotReady", Details = ready ? "All talk presentations have an operational default." : "One or more talk presentations are missing or not operationally ready." });
        await db.SaveChangesAsync(cancellationToken);
        return new TalkReadinessReport(talkId, ready, ready ? "Ready" : "NotReady", reports, ready ? "All talk presentations are ready." : "The talk is not ready for operational use.");
    }

    private static async Task<(bool Passed, IReadOnlyList<string> Messages)> ValidateSourceAsync(string sourceFilePath, PresentationImportOptions options, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceFilePath);
        var path = Path.GetFullPath(sourceFilePath);
        var messages = new List<string>();
        if (!Path.IsPathFullyQualified(sourceFilePath) || !File.Exists(path)) messages.Add("The selected import file does not exist.");
        if (messages.Count > 0) return (false, messages);
        if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0) messages.Add("Reparse-point files are not accepted.");
        var extension = Path.GetExtension(path).ToLowerInvariant();
        var allowed = options.AllowedExtensions ?? new HashSet<string>(PresentationImportOptions.SupportedExtensions, StringComparer.OrdinalIgnoreCase);
        if (!allowed.Contains(extension)) messages.Add($"The file extension '{extension}' is not allowed.");
        if (!options.AllowMacroEnabledFiles && extension is ".pptm" or ".ppsm" or ".potm") messages.Add("Macro-enabled presentation files are disabled by default.");
        var info = new FileInfo(path);
        if (info.Length <= 0) messages.Add("Empty files are not accepted.");
        if (info.Length > options.MaxFileSizeBytes) messages.Add("The selected file exceeds the configured size limit.");
        try
        {
            await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, useAsync: true);
            var header = new byte[8];
            var count = await stream.ReadAsync(header, cancellationToken);
            if ((extension is ".pptx" or ".pptm" or ".ppsm" or ".potm") && (count < 2 || header[0] != 0x50 || header[1] != 0x4B)) messages.Add("The file does not have a valid Office package header.");
            if (extension == ".pdf" && (count < 4 || header[0] != 0x25 || header[1] != 0x50 || header[2] != 0x44 || header[3] != 0x46)) messages.Add("The file does not have a valid PDF header.");
            if (extension == ".ppt" && (count < 4 || header[0] != 0xD0 || header[1] != 0xCF || header[2] != 0x11 || header[3] != 0xE0)) messages.Add("The file does not have a valid legacy PowerPoint header.");
        }
        catch (IOException error) { messages.Add($"The selected file could not be read safely: {error.Message}"); }
        return (messages.Count == 0, messages);
    }

    private static async Task<string> ComputeSha256Async(string path, CancellationToken cancellationToken)
    {
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 128 * 1024, useAsync: true);
        return Convert.ToHexString(await SHA256.HashDataAsync(stream, cancellationToken)).ToLowerInvariant();
    }

    internal static string ResolvePackagePath(string root, string relativePath)
    {
        var normalized = relativePath.Replace('\\', Path.DirectorySeparatorChar).Replace('/', Path.DirectorySeparatorChar);
        if (Path.IsPathRooted(normalized) || normalized.Split(Path.DirectorySeparatorChar).Any(x => x is "" or "." or ".." || x.Contains(':') || x.EndsWith('.') || x.EndsWith(' '))) throw new ArgumentException("Unsafe package path.");
        var full = Path.GetFullPath(Path.Combine(root, normalized));
        var prefix = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root)) + Path.DirectorySeparatorChar;
        if (!full.StartsWith(prefix, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal)) throw new ArgumentException("The file path escapes the event package.");
        return full;
    }

    private static string EscapeJson(string value) => value.Replace("\\", "\\\\").Replace("\"", "\\\"");
}
