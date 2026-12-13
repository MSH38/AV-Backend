using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using AVSystem.Core.Timers;

namespace AVSystem.Desktop.Views;

public sealed class TimersView : StackPanel
{
    private readonly TimerWorkspace workspace;
    private readonly ViewModels.TimerAudioController audio;
    private readonly AVSystem.Desktop.Timers.TimerOutputController outputs;
    private readonly TextBlock delivery = Text("", 11);
    private readonly ComboBox sound = new() { ItemsSource = new[] { "Silent", "Warning sound", "Warning and end alarm" }, Margin = new(0, 7, 0, 5) };
    private readonly TextBlock audioStatus = Text("", 11);
    private readonly TextBlock playbackInfo = Text("", 10);
    private readonly Button stopAlarm;
    private readonly Button stopSound, browseSound;
    private readonly ComboBox alarmChoice = new() { ItemsSource = new[] { "Digital alarm clock (recording)", "Mechanical alarm clock (recording)", "Custom WAV / MP3" }, Margin = new(0, 7, 0, 5) };
    private readonly Slider alarmVolume = new() { Minimum = 0, Maximum = 100, TickFrequency = 1, IsSnapToTickEnabled = true, Margin = new(0, 7, 0, 10) };
    private readonly TextBlock volumeLabel = Text("", 12);
    private readonly DispatcherTimer refresh = new() { Interval = TimeSpan.FromMilliseconds(200) };
    private readonly TextBlock remaining = Text("10:00", 62);
    private readonly TextBlock state = Text("");
    private readonly TextBlock elapsed = Text("");
    private readonly TextBlock runBadge = EventsDesign.Text("Ready", 10, 650, "#007049");
    private readonly TextBlock cueLabel = Text("", 22);
    private readonly TextBlock feedback = Text("");
    private readonly ComboBox timeUnits = new() { ItemsSource = new[] { "Seconds", "Minutes" }, SelectedIndex = 0, Margin = new(0, 7, 0, 12) };
    private readonly Dictionary<TextBox, TextBlock> timeLabels = [];
    private TimerTimeUnit displayUnit = TimerTimeUnit.Seconds;
    private bool updatingUnits;
    private readonly TextBox duration;
    private readonly TextBox warning;
    private readonly TextBox critical;
    private readonly Border preview;
    private readonly ProgressBar progress = new() { Height = 5, Minimum = 0, Maximum = 1, BorderThickness = new(0), Margin = new(0, 17, 0, 8) };
    private readonly Button start, pause, resume, reset, apply;

    public TimersView(TimerWorkspace workspace, ViewModels.TimerAudioController audio, AVSystem.Desktop.Timers.TimerOutputController outputs)
    {
        this.workspace = workspace;
        this.audio = audio;
        this.outputs = outputs;
        var heading = new DockPanel { Margin = new(0, 0, 0, 20) };
        apply = Button("Apply timer settings", ApplySettings);
        apply.Background = EventsDesign.B(EventsDesign.Primary); apply.Foreground = Brushes.White;
        DockPanel.SetDock(apply, Dock.Right); heading.Children.Add(apply);
        var title = Text("Timers & Cues", 25); title.FontFamily = EventsDesign.Font(800); title.LineHeight = 33.75; title.Margin = new(0);
        var description = Text("Saved event configuration and temporary live-session overrides.", 12); description.Margin = new(0, 5, 0, 0);
        heading.Children.Add(EventsDesign.Stack(title, description));
        Children.Add(heading);
        var notice = EventsDesign.Stack(Text(workspace.ContextLabel, 12), Text("Media Server timer authority. Display isolation and physical visibility require operator verification.", 12), Text(workspace.ContextNotice, 11));
        var safety = new Border { Child = notice, Background = EventsDesign.B("#FFF5D8"), BorderBrush = EventsDesign.B("#F0DDA6"), BorderThickness = new(1), CornerRadius = new(6), Padding = new(14, 8, 14, 8), Margin = new(0, 18, 0, 0) };
        AutomationProperties.SetAutomationId(remaining, "TimerRemaining");
        AutomationProperties.SetAutomationId(state, "TimerState");
        AutomationProperties.SetAutomationId(cueLabel, "TimerCue");
        var form = new StackPanel { Margin = new(20) };
        form.Children.Add(Text("Time units", 12)); EventsDesign.StyleCombo(timeUnits); AutomationProperties.SetName(timeUnits, "Time units"); form.Children.Add(timeUnits);
        form.Children.Add(Text("Choose Minutes or Seconds for all three fields. Switching units converts your values without changing the actual time. For example, 10 minutes = 600 seconds; 1.5 minutes = 90 seconds. Thresholds mean time remaining.", 11));
        var inputs = new Grid(); inputs.ColumnDefinitions.Add(new()); inputs.ColumnDefinitions.Add(new() { Width = new(16) }); inputs.ColumnDefinitions.Add(new());
        inputs.RowDefinitions.Add(new() { Height = GridLength.Auto }); inputs.RowDefinitions.Add(new() { Height = GridLength.Auto });
        duration = Input(inputs, "Duration (seconds)", workspace.Timer.Settings.Duration.TotalSeconds, "Total presentation time. For example, 600 gives a 10-minute countdown. It starts only when you press Start.");
        warning = Input(inputs, "Warning (seconds)", workspace.Timer.Settings.Warning.TotalSeconds, "Shows an amber warning when this much time remains. For example, 300 warns with 5 minutes left. Plays the selected warning sound if enabled.");
        critical = Input(inputs, "Critical (seconds)", workspace.Timer.Settings.Critical.TotalSeconds, "Shows a red critical cue when this much time remains. For example, 60 means 1 minute left. This value must not exceed the warning threshold.");
        timeUnits.SelectionChanged += (_, _) => {
            if (updatingUnits) return;
            try { ChangeUnits((TimerTimeUnit)timeUnits.SelectedIndex); }
            catch (ArgumentException e) { feedback.Text = e.Message + " Fix the values before switching units."; updatingUnits = true; timeUnits.SelectedIndex = (int)displayUnit; updatingUnits = false; }
        };
        timeUnits.SelectedIndex = (int)workspace.DisplayUnit;
        Grid.SetColumn(inputs.Children[1], 2); Grid.SetRow(inputs.Children[2], 1);
        foreach (FrameworkElement field in inputs.Children) field.Margin = new(0, 0, 0, 16);
        form.Children.Add(inputs);
        form.Children.Add(Text("Timer output routing", 12));
        form.Children.Add(Button("Configure timer outputs", () => new AVSystem.Desktop.Timers.TimerOutputSetup(outputs).Show()));
        form.Children.Add(delivery);
        form.Children.Add(Text("Assign real displays explicitly. Remote receivers require paired certificates and an agreed event/hall channel. No OBS or remote-input commands are sent.", 11));
        form.Children.Add(ReadOnlyField("Overtime behavior", "Hold at zero"));
        form.Children.Add(Text("At the end, the display stays at 00:00. It does not count into negative time or switch the presentation.", 11));
        form.Children.Add(Text("Sound behavior", 12));
        EventsDesign.StyleCombo(sound); sound.SelectedIndex = (int)workspace.Timer.Settings.SoundMode;
        AutomationProperties.SetName(sound, "Sound behavior"); form.Children.Add(sound);
        form.Children.Add(Text("Silent: no automatic sound. Warning sound: play once at the warning threshold. Warning and end alarm: warn once, then repeat the alarm at zero until stopped or reset.", 11));
        form.Children.Add(Text("Alarm sound", 12));
        EventsDesign.StyleCombo(alarmChoice); AutomationProperties.SetName(alarmChoice, "Alarm sound");
        int SelectionIndex() => audio.Preferences.Selected switch { "mechanical" => 1, "custom" => 2, _ => 0 };
        alarmChoice.SelectedIndex = SelectionIndex(); var updatingChoice = false;
        alarmChoice.SelectionChanged += (_, _) => {
            if (updatingChoice) return;
            try { audio.Select(alarmChoice.SelectedIndex switch { 1 => "mechanical", 2 => "custom", _ => "digital" }); }
            catch (Exception e) when (e is ArgumentException or IOException or UnauthorizedAccessException) {
                feedback.Text = e.Message; updatingChoice = true; alarmChoice.SelectedIndex = SelectionIndex(); updatingChoice = false;
            }
        };
        form.Children.Add(alarmChoice);
        form.Children.Add(Text("Choose the recording used for warning and expiry sounds. Browse audio file imports your own WAV or MP3 for offline use.", 11));
        browseSound = Button("Browse audio file", () => {
            var picker = new Microsoft.Win32.OpenFileDialog { Filter = "Audio files (*.wav;*.mp3)|*.wav;*.mp3", Title = "Choose alarm audio", CheckFileExists = true };
            if (picker.ShowDialog(Window.GetWindow(this)) != true) return;
            audio.Browse(picker.FileName); updatingChoice = true; alarmChoice.SelectedIndex = 2; updatingChoice = false;
            feedback.Text = "Custom audio copied into local app settings for offline use.";
        }); form.Children.Add(browseSound);
        form.Children.Add(volumeLabel); alarmVolume.Value = audio.Preferences.Volume * 100;
        AutomationProperties.SetName(alarmVolume, "Alarm volume");
        alarmVolume.ValueChanged += (_, _) => {
            try { audio.SetVolume(alarmVolume.Value / 100); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { feedback.Text = "Volume could not be saved: " + e.Message; }
        };
        form.Children.Add(alarmVolume);
        form.Children.Add(Text("Controls only this app's alarm loudness. 0% is muted; 100% is full app volume. Windows volume and the selected speaker also affect what you hear.", 11));
        form.Children.Add(Button("Test Sound", () => audio.Test((TimerSoundMode)sound.SelectedIndex)));
        stopSound = Button("Stop Sound", () => audio.StopPreview()); form.Children.Add(stopSound);
        stopAlarm = Button("Stop alarm", () => audio.StopAlarm()); form.Children.Add(stopAlarm);
        form.Children.Add(Text("Explicit preview plays even in Silent mode. Silent suppresses automatic timer sounds. Sound and volume are saved across restarts.", 11));
        form.Children.Add(Text("Warning and end alarm: the end alarm repeats until stopped or reset.", 11));
        form.Children.Add(Text("The timer flashes during the last minute while running. Pausing, resetting or expiry stops flashing.", 11));
        form.Children.Add(Text("Plays on this PC's audio output only. Apply settings before starting the timer.", 11));
        form.Children.Add(audioStatus);
        form.Children.Add(playbackInfo);
        form.Children.Add(Text("Timer colors", 11));
        var legend = new WrapPanel { Margin = new(0, 4, 0, 12) };
        foreach (var item in new[] { ("Normal", "#007049", "#E0F7EB"), ("Warning", "#A36F00", "#FFF5D8"), ("Critical / Expired", "#B42318", "#FFEEE0") })
            legend.Children.Add(new Border { Background = EventsDesign.B(item.Item3), CornerRadius = new(4), Padding = new(7, 2, 7, 2), Margin = new(0, 0, 7, 5), Child = EventsDesign.Text(item.Item1, 10, 650, item.Item2) });
        form.Children.Add(legend);
        form.Children.Add(Text("Reset before editing settings. Defaults: warning at 05:00, critical at 01:00.", 11));
        form.Children.Add(Text("Apply timer settings resets the countdown to the chosen duration; press Start to run it. Duration and thresholds last for this app session. Alarm recording and volume are saved across restarts.", 11));
        var configuration = EventsDesign.Panel("Event timer configuration", form, action: EventsDesign.Badge("Session only")); configuration.VerticalAlignment = VerticalAlignment.Top;
        var timerBody = new StackPanel { Margin = new(23, 12, 23, 18) };
        remaining.FontFamily = EventsDesign.Font(750); remaining.LineHeight = 77.5;
        remaining.HorizontalAlignment = state.HorizontalAlignment = elapsed.HorizontalAlignment = HorizontalAlignment.Center;
        state.Foreground = EventsDesign.B("#8D96A5"); state.FontSize = 10;
        elapsed.Foreground = EventsDesign.B("#8D96A5"); elapsed.FontSize = 9;
        timerBody.Children.Add(remaining);
        var remainingLabel = Text("REMAINING TIME", 10); remainingLabel.Foreground = EventsDesign.B("#8D96A5"); remainingLabel.HorizontalAlignment = HorizontalAlignment.Center;
        timerBody.Children.Add(remainingLabel);
        progress.Background = EventsDesign.B("#2C3243"); progress.Foreground = EventsDesign.B("#005B66"); timerBody.Children.Add(progress);
        timerBody.Children.Add(elapsed);
        var controls = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center };
        start = Button("Start timer", () => workspace.Timer.Start());
        pause = Button("Pause timer", () => workspace.Timer.Pause());
        resume = Button("Resume timer", () => workspace.Timer.Resume());
        reset = Button("Reset timer", () => workspace.Timer.Reset());
        foreach (var item in new[] { (start, "Start", "play"), (pause, "Pause", "pause"), (resume, "Resume", "play"), (reset, "Reset", "rotate-ccw") })
        {
            var b = item.Item1; b.Background = EventsDesign.B("#2C3243"); b.Foreground = EventsDesign.B("#EAEFF4"); b.BorderBrush = EventsDesign.B("#2C3243");
            b.Padding = new(9, 0, 9, 0); b.Margin = new(0, 8, 7, 0);
            var label = new StackPanel { Orientation = Orientation.Horizontal }; var icon = TimerIcon(item.Item3, 14, "#EAEFF4"); icon.Margin = new(0, 0, 5, 0); label.Children.Add(icon); label.Children.Add(EventsDesign.Text(item.Item2, 11, 500, "#EAEFF4")); b.Content = label;
            controls.Children.Add(b);
        }
        timerBody.Children.Add(controls);
        var timerTitle = Text("Live timer", 13); timerTitle.Foreground = EventsDesign.B("#EAEFF4"); timerTitle.FontFamily = EventsDesign.Font(750);
        var header = new DockPanel(); var badge = new Border { Child = runBadge, Background = EventsDesign.B("#E0F7EB"), Padding = new(7, 3, 7, 3), CornerRadius = new(4), HorizontalAlignment = HorizontalAlignment.Right }; DockPanel.SetDock(badge, Dock.Right); header.Children.Add(badge);
        var clockIcon = TimerIcon("clock3", 16, "#8D96A5"); clockIcon.Margin = new(0, 0, 8, 0); DockPanel.SetDock(clockIcon, Dock.Left); header.Children.Add(clockIcon); header.Children.Add(timerTitle);
        var timerHeading = new Border { Child = header, Padding = new(19, 17, 19, 17), BorderBrush = EventsDesign.B("#2C3243"), BorderThickness = new(0, 0, 0, 1) };
        var timerCard = new Border { Background = EventsDesign.B("#181E2A"), CornerRadius = new(8), Child = EventsDesign.Stack(timerHeading, timerBody) };
        timerBody.Children.Add(state);
        var overrideBody = new StackPanel { Margin = new(20) };
        overrideBody.Children.Add(Text("Temporary visual cues do not change timer settings or presentation playback.", 12));
        cueLabel.FontSize = 16; cueLabel.FontFamily = EventsDesign.Font(700);
        var previewBody = new StackPanel(); previewBody.Children.Add(Text("LOCAL CUE PREVIEW ONLY", 10)); previewBody.Children.Add(cueLabel);
        preview = Panel(previewBody); overrideBody.Children.Add(preview);
        var cues = new WrapPanel();
        foreach (var cue in Enum.GetValues<TimerCue>()) cues.Children.Add(Button("Preview " + cue.ToString().ToUpperInvariant(), () => workspace.Timer.PreviewCue(cue)));
        cues.Children.Add(Button("Clear manual cue", () => workspace.Timer.PreviewCue(null))); overrideBody.Children.Add(cues);
        overrideBody.Children.Add(Text("These manual previews are operator-only. Assigned outputs follow timer state, not preview buttons. Reset restores duration; presentation playback is unchanged.", 11));
        var overrides = EventsDesign.Panel("Temporary live override", overrideBody, action: EventsDesign.Badge("Preview only", false));
        var right = EventsDesign.Stack(timerCard, EventsDesign.Gap(overrides, 18));
        var layout = new Grid(); layout.ColumnDefinitions.Add(new()); layout.ColumnDefinitions.Add(new()); layout.ColumnDefinitions.Add(new());
        layout.RowDefinitions.Add(new() { Height = GridLength.Auto }); layout.RowDefinitions.Add(new() { Height = GridLength.Auto });
        layout.Children.Add(configuration); layout.Children.Add(right); Children.Add(layout); Children.Add(safety);
        void Arrange()
        {
            var narrow = (Window.GetWindow(this)?.ActualWidth ?? 1360) <= 720;
            layout.ColumnDefinitions[0].Width = new(1.55, GridUnitType.Star);
            layout.ColumnDefinitions[1].Width = new(narrow ? 0 : 18);
            layout.ColumnDefinitions[2].Width = narrow ? new(0) : new(1, GridUnitType.Star);
            layout.ColumnDefinitions[2].MinWidth = narrow ? 0 : 285;
            Grid.SetColumn(right, narrow ? 0 : 2); Grid.SetRow(right, narrow ? 1 : 0);
            right.Margin = new(0, narrow ? 18 : 0, 0, 0);
            remaining.FontSize = narrow ? 54 : 62;
        }
        SizeChanged += (_, _) => Arrange(); Loaded += (_, _) => Arrange();
        Children.Add(feedback);
        refresh.Tick += (_, _) => Render();
        Loaded += (_, _) => { Render(); refresh.Start(); };
        Unloaded += (_, _) => refresh.Stop();
        Render();
    }
    private void ApplySettings()
    {
        double Seconds(TextBox box) => TimerTimeInput.Seconds(box.Text, displayUnit);
        workspace.Timer.Configure(new(TimeSpan.FromSeconds(Seconds(duration)), TimeSpan.FromSeconds(Seconds(warning)), TimeSpan.FromSeconds(Seconds(critical))) { SoundMode = (TimerSoundMode)sound.SelectedIndex });
        feedback.Text = "Local settings applied. Timer remains ready; press Start.";
    }
    private void ChangeUnits(TimerTimeUnit next)
    {
        var boxes = new[] { duration, warning, critical };
        var converted = boxes.Select(box => TimerTimeInput.Convert(box.Text, displayUnit, next)).ToArray();
        for (var i = 0; i < boxes.Length; i++) {
            var box = boxes[i]; box.Text = converted[i];
            var label = timeLabels[box]; label.Text = label.Text.Split('(')[0].Trim() + $" ({next.ToString().ToLowerInvariant()})";
            AutomationProperties.SetName(box, label.Text);
        }
        displayUnit = next; workspace.DisplayUnit = next;
    }
    private void Render()
    {
        var value = workspace.Timer.Read();
        delivery.Text = outputs.Summary;
        audioStatus.Text = audio.Status;
        playbackInfo.Text = audio.PlaybackInfo;
        stopAlarm.IsEnabled = audio.IsAlarmRinging;
        stopSound.IsEnabled = audio.IsPreviewPlaying;
        alarmChoice.IsEnabled = browseSound.IsEnabled = !audio.IsAlarmRinging;
        volumeLabel.Text = $"Alarm volume: {audio.Preferences.Volume * 100:0}% (independent of Windows volume)";
        sound.IsEnabled = value.State is TimerRunState.Ready or TimerRunState.Expired;
        timeUnits.IsEnabled = value.State is TimerRunState.Ready or TimerRunState.Expired;
        progress.Value = value.Elapsed.TotalSeconds / workspace.Timer.Settings.Duration.TotalSeconds;
        runBadge.Text = value.State.ToString();
        var seconds = (int)Math.Ceiling(value.Remaining.TotalSeconds);
        remaining.Text = $"{seconds / 60:00}:{seconds % 60:00}";
        remaining.Opacity = value.FlashDimmed ? .35 : 1;
        state.Text = $"{value.State.ToString().ToUpperInvariant()} — {value.Cue.ToString().ToUpperInvariant()}" + (value.Cue == TimerCue.Expired ? " — TIME IS UP" : "");
        if (value.ShouldFlash) state.Text += " — LAST MINUTE FLASHING";
        elapsed.Text = $"Elapsed {value.Elapsed:mm\\:ss}                         Duration {workspace.Timer.Settings.Duration:mm\\:ss}";
        var cue = workspace.Timer.ManualCue ?? value.Cue;
        cueLabel.Text = cue.ToString().ToUpperInvariant() + (cue == TimerCue.Expired ? " — TIME IS UP" : "")
            + (workspace.Timer.ManualCue != null ? " (manual preview)" : " (timer)");
        var color = cue switch { TimerCue.Normal => "#007049", TimerCue.Warning => "#A36F00", _ => "#B42318" };
        cueLabel.Foreground = (Brush)new BrushConverter().ConvertFromString(color)!;
        preview.BorderBrush = cueLabel.Foreground;
        remaining.Foreground = EventsDesign.B(value.Cue switch { TimerCue.Normal => "#EAEFF4", TimerCue.Warning => "#F2C56B", _ => "#FF8A80" });
        state.Foreground = EventsDesign.B(value.Cue switch { TimerCue.Normal => "#65D6A4", TimerCue.Warning => "#F2C56B", _ => "#FF8A80" });
        start.IsEnabled = value.State == TimerRunState.Ready;
        pause.IsEnabled = value.State == TimerRunState.Running;
        resume.IsEnabled = value.State == TimerRunState.Paused;
        duration.IsEnabled = warning.IsEnabled = critical.IsEnabled = apply.IsEnabled = value.State is TimerRunState.Ready or TimerRunState.Expired;
    }
    private Button Button(string name, Action action)
    {
        var b = EventsDesign.Button(name, () => { try { action(); } catch (Exception e) when (e is ArgumentException or InvalidOperationException or IOException or UnauthorizedAccessException) { feedback.Text = e.Message; } Render(); return Task.CompletedTask; }, "outline");
        var help = name switch {
            "Start timer" => "Begin counting down from the configured presentation duration.",
            "Pause timer" => "Freeze the remaining time and stop flashing. Presentation playback is unchanged.",
            "Resume timer" => "Continue counting down from the paused time.",
            "Reset timer" => "Stop the countdown and alarm, then restore the full configured duration. This does not change presentation playback.",
            "Test Sound" => "Preview the selected recording on this computer, even in Silent mode. Use Stop Sound to end the preview.",
            "Stop Sound" => "Stop only the sound preview. This does not reset or stop the countdown.",
            "Stop alarm" => "Silence the time-expired alarm without resetting the timer.",
            "Clear manual cue" => "Remove the manual visual preview and show the cue calculated from remaining time.",
            "Apply timer settings" => "Apply duration, thresholds and sound behavior, and return the timer to Ready. Press Start explicitly.",
            "Configure timer outputs" => "Assign physical displays and configure authenticated visual-only Podium receivers. No remote keyboard, mouse or presentation commands are enabled.",
            _ when name.StartsWith("Preview ", StringComparison.Ordinal) => "Show this cue in the operator preview only. Does not change the countdown or send anything to the presenter.",
            _ => "Choose a WAV or MP3 recording to copy into this computer's local alarm settings."
        };
        b.ToolTip = help; AutomationProperties.SetHelpText(b, help);
        b.Margin = new(0, 5, 8, 5); return b;
    }
    private TextBox Input(Panel panel, string name, double value, string description)
    {
        var stack = new StackPanel { Margin = new(0, 0, 16, 16) }; var label = Text(name, 12); label.FontFamily = EventsDesign.Font(600); label.Foreground = EventsDesign.B(EventsDesign.Fg); label.Margin = new(0, 0, 0, 7); stack.Children.Add(label);
        var input = new TextBox { Text = value.ToString(CultureInfo.InvariantCulture), Padding = new(11, 9, 11, 9), FontSize = 13, FontFamily = EventsDesign.Font(400), BorderBrush = EventsDesign.B(EventsDesign.Line), BorderThickness = new(1), Background = Brushes.White, Foreground = EventsDesign.B(EventsDesign.Fg) };
        input.BorderThickness = new(0); AutomationProperties.SetName(input, name);
        timeLabels[input] = label;
        input.ToolTip = description; AutomationProperties.SetHelpText(input, description);
        stack.Children.Add(new Border { Child = input, CornerRadius = new(5), BorderBrush = EventsDesign.B(EventsDesign.Line), BorderThickness = new(1), Background = Brushes.White });
        stack.Children.Add(Text(description, 11)); panel.Children.Add(stack); return input;
    }
    private static TextBlock Text(string text, double size = 13)
    {
        var t = EventsDesign.Text(text, size, 400, size <= 12 ? EventsDesign.Muted : EventsDesign.Fg);
        t.TextWrapping = TextWrapping.Wrap; t.Margin = new(0, 3, 0, 3); return t;
    }
    private static UIElement ReadOnlyField(string title, string value)
    {
        var label = Text(title, 12); label.FontFamily = EventsDesign.Font(600); label.Foreground = EventsDesign.B(EventsDesign.Fg); label.Margin = new(0, 0, 0, 7);
        var text = Text(value, 13); text.Margin = new(0);
        return EventsDesign.Stack(label, new Border { Background = Brushes.White, BorderBrush = EventsDesign.B(EventsDesign.Line), BorderThickness = new(1), CornerRadius = new(5), Padding = new(11, 9, 11, 9), Margin = new(0, 0, 0, 16), Child = text });
    }
    private static Border Panel(UIElement content) => new() { Child = content, Background = EventsDesign.B(EventsDesign.Background), Padding = new(12), Margin = new(0, 10, 0, 10), CornerRadius = new(6), BorderThickness = new(1), BorderBrush = EventsDesign.B(EventsDesign.Line) };
    private static FrameworkElement TimerIcon(string name, double size, string color)
    {
        var data = name switch { "play" => "M6,3 L20,12 6,21 Z", "pause" => "M6,4 H9 V20 H6 Z M15,4 H18 V20 H15 Z", "rotate-ccw" => "M3,11 A9,9 0 1 1 5.6,18 M3,4 V11 H10", _ => "M12,3 A9,9 0 1 1 11.99,3 M12,7 V12 H16" };
        var canvas = new Canvas { Width = 24, Height = 24 };
        canvas.Children.Add(new System.Windows.Shapes.Path { Data = Geometry.Parse(data), Stroke = EventsDesign.B(color), StrokeThickness = 2, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round });
        return new Viewbox { Width = size, Height = size, Child = canvas, VerticalAlignment = VerticalAlignment.Center };
    }
}
