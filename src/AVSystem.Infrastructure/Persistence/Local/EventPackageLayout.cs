using System.Text;
using System.Text.RegularExpressions;

namespace AVSystem.Infrastructure.Persistence.Local;

public sealed record EventPackageLayout(string RootPath)
{
    public string DatabasePath => Path.Combine(RootPath, $"{Path.GetFileName(RootPath)}.sqlite");
    public string AgendaPath => Path.Combine(RootPath, "Agenda");
    public string DaysPath => Path.Combine(RootPath, "Days");
    public string DesignsPath => Path.Combine(RootPath, "Designs");
    public string TimersPath => Path.Combine(RootPath, "Timers");
    public string SyncPath => Path.Combine(RootPath, "Sync");
    public string RecoveryPath => Path.Combine(RootPath, "Recovery");
    public string LogsPath => Path.Combine(RootPath, "Logs");
    public string InternalPath => Path.Combine(RootPath, ".internal");
    public string InternalPresentationsPath => Path.Combine(InternalPath, "Presentations");

    public string DayPath(int dayNumber)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(dayNumber);
        return Path.Combine(DaysPath, $"Day-{dayNumber:00}");
    }

    public static EventPackageLayout Create(string packagesRoot, string eventName, int year)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(packagesRoot);
        ArgumentException.ThrowIfNullOrWhiteSpace(eventName);
        var slug = Slugify(eventName);
        var yearSuffix = $"-{year}";
        var packageName = slug.EndsWith(yearSuffix, StringComparison.OrdinalIgnoreCase) ? slug : slug + yearSuffix;
        return new EventPackageLayout(Path.Combine(Path.GetFullPath(packagesRoot), packageName));
    }

    public static string DoctorFolderName(string stableSpeakerId, string displayName) =>
        $"Doctor-{Slugify(stableSpeakerId)}-{Slugify(displayName)}";

    public static string Slugify(string value)
    {
        var normalized = value.Normalize(NormalizationForm.FormKD);
        var builder = new StringBuilder();
        foreach (var character in normalized)
        {
            if (char.IsLetterOrDigit(character)) builder.Append(char.ToLowerInvariant(character));
            else if (builder.Length > 0 && builder[^1] != '-') builder.Append('-');
        }

        return Regex.Replace(builder.ToString().Trim('-'), "-+", "-") is { Length: > 0 } slug ? slug : "event";
    }

    public static string RelativeDoctorPath(int dayNumber, string stableSpeakerId, string displayName)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(dayNumber);
        return Path.Combine("Days", $"Day-{dayNumber:00}", DoctorFolderName(stableSpeakerId, displayName));
    }

    public static string RelativeTalkPath(int dayNumber, string hallName, IEnumerable<string> speakerNames, string talkId, string talkTitle)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(dayNumber);
        ArgumentException.ThrowIfNullOrWhiteSpace(talkId);
        var speakers = speakerNames
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Select(Slugify)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(x => x, StringComparer.OrdinalIgnoreCase)
            .ToArray();
        var speakerFolder = speakers.Length == 0 ? "Unassigned-Speaker" : string.Join("-and-", speakers);
        var talkFolder = $"{Slugify(talkId)} - {Slugify(talkTitle)}";
        return Path.Combine("Agenda", $"Day-{dayNumber:00}", Slugify(hallName), speakerFolder, talkFolder);
    }

    public static string RelativeInternalVersionPath(string presentationId, string versionId, string extension)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(presentationId);
        ArgumentException.ThrowIfNullOrWhiteSpace(versionId);
        var safeExtension = string.IsNullOrWhiteSpace(extension) ? ".bin" : extension.StartsWith('.') ? extension : "." + extension;
        return Path.Combine(".internal", "Presentations", Slugify(presentationId), Slugify(versionId) + safeExtension.ToLowerInvariant());
    }
}
