using AVSystem.Infrastructure.Timers;
namespace AVSystem.Core.Tests;
public sealed class AlarmPreferencesTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "av-audio-" + Guid.NewGuid().ToString("N"));
    [Fact] public void Selection_and_volume_survive_a_new_store_instance()
    {
        new AlarmPreferencesStore(root).Save(new("mechanical", null, .27));
        Assert.Equal(new AlarmPreferences("mechanical", null, .27), new AlarmPreferencesStore(root).Load());
    }
    [Fact] public void Corrupt_settings_fall_back_with_visible_warning()
    {
        Directory.CreateDirectory(root); File.WriteAllText(Path.Combine(root, "preferences.json"), "bad");
        var store = new AlarmPreferencesStore(root); Assert.Equal(new AlarmPreferences(), store.Load()); Assert.NotNull(store.LoadWarning);
    }
    [Theory] [InlineData(-1)] [InlineData(2)] [InlineData(double.NaN)]
    public void Invalid_volume_cannot_be_persisted(double volume) => Assert.Throws<ArgumentException>(() => new AlarmPreferencesStore(root).Save(new(Volume: volume)));
    [Theory] [InlineData("../escape.wav")] [InlineData("C:\\escape.wav")] [InlineData("custom-evil.txt")]
    public void Custom_paths_cannot_escape_settings_root(string name) => Assert.Throws<ArgumentException>(() => new AlarmPreferencesStore(root).Save(new("custom", name)));
    [Theory] [InlineData(".wav")] [InlineData(".mp3")]
    public void Imported_file_is_retained_when_original_is_removed(string extension)
    {
        Directory.CreateDirectory(root); var original = Path.Combine(root, "source" + extension);
        // Header fixtures test import mechanics only, not audio decoding.
        var bytes = extension == ".wav" ? "RIFF0000WAVEdatafixture"u8.ToArray() : "ID3fixturefixture"u8.ToArray();
        File.WriteAllBytes(original, bytes); var store = new AlarmPreferencesStore(root); var name = store.Import(original);
        store.Save(new("custom", name, .4)); File.Delete(original);
        var restored = new AlarmPreferencesStore(root).Load(); Assert.Equal(bytes, File.ReadAllBytes(store.Resolve(restored, root)));
    }
    [Fact] public void Disguised_non_audio_file_is_rejected()
    {
        Directory.CreateDirectory(root); var file = Path.Combine(root, "fake.wav"); File.WriteAllText(file, "not a wave file at all");
        Assert.Throws<ArgumentException>(() => new AlarmPreferencesStore(root).Import(file));
    }
    public void Dispose() { if (Directory.Exists(root)) Directory.Delete(root, true); }
}
