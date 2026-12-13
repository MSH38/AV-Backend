using System.Text.Json;
namespace AVSystem.Infrastructure.Timers;
public sealed record AlarmPreferences(string Selected = "digital", string? CustomFile = null, double Volume = .5);
public sealed class AlarmPreferencesStore(string? root = null)
{
    public string Root { get; } = root ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Technite", "AVSystem", "TimerAudio");
    public string? LoadWarning { get; private set; }
    public AlarmPreferences Load()
    {
        try {
            var path = Path.Combine(Root, "preferences.json"); if (!File.Exists(path)) return new();
            var value = JsonSerializer.Deserialize<AlarmPreferences>(File.ReadAllText(path)) ?? throw new InvalidDataException("Empty preferences.");
            Validate(value); return value;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or ArgumentException)
        { LoadWarning = "Audio preferences could not be loaded: " + e.Message; return new(); }
    }
    public void Save(AlarmPreferences value)
    {
        Validate(value); Directory.CreateDirectory(Root);
        var temporary = Path.Combine(Root, "preferences-" + Guid.NewGuid().ToString("N") + ".tmp");
        try { File.WriteAllText(temporary, JsonSerializer.Serialize(value)); File.Move(temporary, Path.Combine(Root, "preferences.json"), true); }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }
    public string Import(string source)
    {
        var extension = Path.GetExtension(source).ToLowerInvariant();
        if (extension is not (".wav" or ".mp3")) throw new ArgumentException("Choose a WAV or MP3 file.");
        using var input = File.OpenRead(source);
        if (input.Length < 12 || input.Length > 50 * 1024 * 1024) throw new ArgumentException("Audio must be between 12 bytes and 50 MB.");
        Span<byte> header = stackalloc byte[12]; input.ReadExactly(header);
        var valid = extension == ".wav" ? header[..4].SequenceEqual("RIFF"u8) && header[8..12].SequenceEqual("WAVE"u8)
            : header[..3].SequenceEqual("ID3"u8) || (header[0] == 0xff && (header[1] & 0xe0) == 0xe0);
        if (!valid) throw new ArgumentException("The selected file does not have a WAV/MP3 header.");
        Directory.CreateDirectory(Root); var name = "custom-" + Guid.NewGuid().ToString("N") + extension;
        input.Position = 0; using var output = File.Create(Path.Combine(Root, name)); input.CopyTo(output); return name;
    }
    public string Resolve(AlarmPreferences value, string applicationRoot)
    {
        Validate(value);
        return value.Selected switch { "digital" => Path.Combine(applicationRoot, "Assets", "Sounds", "DigitalAlarm.mp3"), "mechanical" => Path.Combine(applicationRoot, "Assets", "Sounds", "MechanicalAlarm.wav"), _ => Path.Combine(Root, value.CustomFile!) };
    }
    private static void Validate(AlarmPreferences value)
    {
        if (value.Selected is not ("digital" or "mechanical" or "custom") || !double.IsFinite(value.Volume) || value.Volume < 0 || value.Volume > 1) throw new ArgumentException("Invalid audio selection or volume.");
        if (value.CustomFile is { } name && (name != Path.GetFileName(name) || name.Contains(':') || name.Contains('\\') || name.Contains('/') || !name.StartsWith("custom-", StringComparison.Ordinal) || Path.GetExtension(name).ToLowerInvariant() is not (".wav" or ".mp3"))) throw new ArgumentException("Invalid managed audio filename.");
        if (value.Selected == "custom" && value.CustomFile == null) throw new ArgumentException("Custom audio file is missing.");
    }
}
