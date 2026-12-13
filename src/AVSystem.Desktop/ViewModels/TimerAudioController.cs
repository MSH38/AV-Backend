using System.IO;
using System.Windows.Media;
using System.Windows.Threading;
using AVSystem.Core.Timers;
using AVSystem.Infrastructure.Timers;
namespace AVSystem.Desktop.ViewModels;

// One local file player shared by all timer views. No synthesis or remote delivery.
public sealed class TimerAudioController : IDisposable
{
    private readonly PresentationTimer timer;
    private readonly AlarmPreferencesStore store = new();
    private readonly DispatcherTimer poll = new() { Interval = TimeSpan.FromMilliseconds(100) };
    private MediaPlayer? player;
    private long resetVersion;
    private bool active, preview;
    public AlarmPreferences Preferences { get; private set; }
    public bool IsAlarmRinging { get; private set; }
    public bool IsPreviewPlaying => active && preview;
    public string PlaybackInfo => player == null ? "Playback idle." : $"File: {Path.GetFileName(player.Source?.LocalPath)} | Position: {player.Position.TotalSeconds:0.0}s | Duration: {(player.NaturalDuration.HasTimeSpan ? player.NaturalDuration.TimeSpan.TotalSeconds.ToString("0.0") : "loading")}s | Volume: {player.Volume * 100:0}%";
    public string Status { get; private set; }
    public TimerAudioController(PresentationTimer timer)
    {
        this.timer = timer; Preferences = store.Load();
        Status = store.LoadWarning ?? "Local audio ready. No playback requested.";
        resetVersion = timer.ResetVersion;
        poll.Tick += (_, _) => {
            if (resetVersion != timer.ResetVersion) { resetVersion = timer.ResetVersion; StopAll(); }
            if (timer.TakeSoundCue() is { } cue) Play(cue == TimerCue.Expired, false);
        };
        poll.Start();
    }
    public void Select(string id) { StopAll(); Save(Preferences with { Selected = id }); }
    public void Browse(string path)
    {
        StopAll(); var name = store.Import(path); Save(Preferences with { Selected = "custom", CustomFile = name });
    }
    public void SetVolume(double volume)
    {
        var value = Math.Clamp(volume, 0, 1); Save(Preferences with { Volume = value });
        if (player != null) player.Volume = value;
    }
    private void Save(AlarmPreferences preferences)
    {
        store.Save(preferences); Preferences = preferences;
        if (!active) Status = "Alarm selection and volume saved on this PC.";
    }
    public void Test(TimerSoundMode mode)
    {
        if (IsAlarmRinging) { Status = "Stop Alarm before previewing another sound."; return; }
        resetVersion = timer.ResetVersion;
        // Explicit preview is allowed even when automatic sounds are Silent.
        Play(true, true);
    }
    private void Play(bool loop, bool isPreview)
    {
        StopAll();
        try
        {
            var path = store.Resolve(Preferences, AppContext.BaseDirectory);
            if (!File.Exists(path)) throw new FileNotFoundException("Selected audio is missing. Choose another alarm.", path);
            var current = new MediaPlayer(); player = current;
            active = true; preview = isPreview; IsAlarmRinging = loop && !isPreview;
            var loops = 0; current.Volume = Preferences.Volume;
            current.MediaOpened += (_, _) => {
                if (!ReferenceEquals(player, current) || !active) return;
                current.Play(); Status = isPreview ? "Preview playback started locally. Not physically confirmed." : "Alarm file playback started locally. Not physically confirmed.";
            };
            current.MediaEnded += (_, _) => {
                if (!ReferenceEquals(player, current) || !active) return;
                if (loop) { current.Position = TimeSpan.Zero; current.Play(); Status = $"Local audio loop restarted: {++loops}. Not physically confirmed."; }
                else StopAll();
            };
            current.MediaFailed += (_, e) => {
                if (!ReferenceEquals(player, current)) return;
                StopAll(); Status = "Audio playback failed: " + e.ErrorException.Message;
            };
            Status = "Loading selected local audio file..."; current.Open(new Uri(path, UriKind.Absolute));
        }
        catch (Exception e) when (e is IOException or ArgumentException or InvalidOperationException or UnauthorizedAccessException)
        { StopAll(); Status = "Audio playback failed: " + e.Message; }
    }
    public void StopPreview() { if (IsPreviewPlaying) { StopAll(); Status = "Sound preview stopped."; } }
    public void StopAlarm() { if (IsAlarmRinging) { StopAll(); Status = "Timer alarm stopped."; } }
    private void StopAll()
    {
        active = false; preview = false; IsAlarmRinging = false;
        var old = player; player = null; old?.Stop(); old?.Close();
    }
    public void Dispose() { poll.Stop(); StopAll(); }
}
