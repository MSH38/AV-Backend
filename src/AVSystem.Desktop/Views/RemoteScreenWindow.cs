using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using AVSystem.Infrastructure.Devices;

namespace AVSystem.Desktop.Views;

public sealed class RemoteScreenWindow : Window
{
    private readonly ScreenViewClient client;
    private readonly Image image = new() { Stretch = Stretch.Uniform };
    private sealed record ViewFrame(BitmapSource? Image, ReceivedScreen Frame);
    private ViewFrame? latest;
    private readonly DispatcherTimer refresh = new() { Interval = TimeSpan.FromMilliseconds(50) };
    private readonly TextBlock status = EventsDesign.Text("Stopped", 12);
    private readonly TextBlock stats = EventsDesign.Text("No stream payload", 11);
    private ScreenManifest? manifest;
    private bool fullscreen;
    public RemoteScreenWindow(ScreenViewClient client, string name)
    {
        this.client = client; Title = "Remote View — " + name; Width = 1150; Height = 800; MinWidth = 650; MinHeight = 450; Background = EventsDesign.B("#F5F7F9");
        var root = new DockPanel(); Content = root; var controls = new StackPanel { Margin = new(14) }; DockPanel.SetDock(controls, Dock.Top); root.Children.Add(controls);
        controls.Children.Add(EventsDesign.Text("Remote screen — view only", 20, 750));
        var monitors = new ComboBox { DisplayMemberPath = "Name", MinWidth = 300 }; EventsDesign.StyleCombo(monitors); AutomationProperties.SetName(monitors, "Remote physical monitor"); controls.Children.Add(monitors);
        var settings = new WrapPanel(); controls.Children.Add(settings);
        TextBox Field(string label, string value) { var panel = new StackPanel { Margin = new(0, 8, 12, 0) }; panel.Children.Add(EventsDesign.Text(label, 11)); var box = new TextBox { Text = value, Width = 105 }; AutomationProperties.SetName(box, label); panel.Children.Add(box); settings.Children.Add(panel); return box; }
        var width = Field("View max width", "1280"); var fps = Field("View FPS", "5"); var quality = Field("View JPEG quality", "70");
        var requestedViewing = false;
        var actions = new WrapPanel(); controls.Children.Add(actions);
        async Task Safe(Func<Task> action) { try { await action(); } catch (Exception error) when (error is IOException or InvalidOperationException or ArgumentException or UnauthorizedAccessException or System.Net.Http.HttpRequestException or OperationCanceledException) { status.Text = error.Message; } }
        Button Action(string text, Func<Task> action) { var b = EventsDesign.Button(text, () => Safe(action), "outline"); b.Margin = new(0, 8, 8, 0); actions.Children.Add(b); return b; }
        Action("Refresh permitted monitors", async () => { manifest = await client.MonitorsAsync(); monitors.ItemsSource = manifest.Monitors; monitors.SelectedIndex = -1; status.Text = "Select an explicitly permitted physical monitor. No capture has started."; });
        Action("Start viewing", async () => {
            if (monitors.SelectedItem is not ScreenMonitor monitor || manifest == null) throw new InvalidOperationException("Refresh and select a permitted physical monitor first.");
            if (!int.TryParse(width.Text, out var w) || !int.TryParse(fps.Text, out var f) || !int.TryParse(quality.Text, out var q)) throw new ArgumentException("Use whole-number stream settings.");
            var options = new ScreenOptions(w, f, q); options.Validate(); await client.StartAsync(new(monitor.Id, options.Clamp(manifest.Limits))); requestedViewing = true;
        });
        Action("Stop viewing", async () => { await client.StopAsync(); requestedViewing = false; status.Text = client.Status; });
        Action("Toggle fullscreen", () => { fullscreen = !fullscreen; WindowStyle = fullscreen ? WindowStyle.None : WindowStyle.SingleBorderWindow; WindowState = fullscreen ? WindowState.Maximized : WindowState.Normal; return Task.CompletedTask; });
        KeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Escape && fullscreen) { fullscreen = false; WindowStyle = WindowStyle.SingleBorderWindow; WindowState = WindowState.Normal; } };
        AutomationProperties.SetAutomationId(status, "ScreenViewStatus"); AutomationProperties.SetAutomationId(stats, "ScreenViewStatistics");
        status.TextWrapping = stats.TextWrapping = TextWrapping.Wrap; controls.Children.Add(status); controls.Children.Add(stats);
        var guide = EventsDesign.Text("On the Podium, separately approve this Media Server and the intended physical monitor(s) in Devices. Pairing alone never permits viewing. Then refresh permitted monitors, select one and Start. Stop or close this window to end requests. The Podium can terminate immediately with its pinned button or the emergency hotkey shown in its banner. Fullscreen/Esc act only on this local viewer; no keyboard/mouse is sent remotely. Resolution/FPS/quality are capped by Podium limits. Connection recovery retains the selected monitor only; changed/disconnected targets need new local permission. Frames are memory-only. Protected/GPU-overlay content may not be capturable. Do not include this viewer in an OBS audience capture unless intentionally authorized.", 11); guide.TextWrapping = TextWrapping.Wrap;
        controls.Children.Add(new Expander { Header = "Remote viewing setup guide", Content = guide, Margin = new(0, 8, 0, 0) });
        var canvas = new Grid { Background = Brushes.Black }; canvas.Children.Add(image); root.Children.Add(canvas);
        var stale = new TextBlock { Text = "NO FRESH SCREEN — not a live image", Background = Brushes.DarkRed, Foreground = Brushes.White, Padding = new(14), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, FontSize = 20 }; canvas.Children.Add(stale);
        client.Received += frame => {
            var previous = Volatile.Read(ref latest); BitmapSource? bitmap = previous?.Image;
            if (frame.Packet.Jpeg.Length > 0)
            {
                using var data = new MemoryStream(frame.Packet.Jpeg); var decoded = new BitmapImage(); decoded.BeginInit(); decoded.CacheOption = BitmapCacheOption.OnLoad; decoded.DecodePixelWidth = frame.Packet.Width; decoded.StreamSource = data; decoded.EndInit(); decoded.Freeze();
                if (decoded.PixelWidth != frame.Packet.Width || decoded.PixelHeight != frame.Packet.Height) throw new InvalidDataException("Decoded frame dimensions differ from the bounded packet."); bitmap = decoded;
            }
            Volatile.Write(ref latest, new(bitmap, frame));
        };
        long lastBytes = 0, lastFrames = 0, lastImages = 0, imageUpdates = 0; var interval = Stopwatch.StartNew();
        (Guid, long) shown = default; double displayLatency = 0;
        refresh.Tick += (_, _) => {
            var current = client.Latest; var view = Volatile.Read(ref latest);
            var fresh = current != null && Stopwatch.GetElapsedTime(current.ReceivedTimestamp) < TimeSpan.FromSeconds(2);
            stale.Visibility = fresh ? Visibility.Collapsed : Visibility.Visible; image.Opacity = fresh ? 1 : .25;
            if (current == null) image.Source = null;
            else if (view != null && view.Frame.Connection == current.Connection && view.Frame.Packet.Sequence == current.Packet.Sequence && shown != (current.Connection, current.Packet.Sequence))
            { if (!ReferenceEquals(image.Source, view.Image)) { image.Source = view.Image; imageUpdates++; } shown = (current.Connection, current.Packet.Sequence); displayLatency = Stopwatch.GetElapsedTime(current.RequestedTimestamp).TotalMilliseconds; }
            if (interval.Elapsed.TotalSeconds >= 1)
            {
                var seconds = interval.Elapsed.TotalSeconds;
                stats.Text = $"Capture replies: {Math.Max(0,client.Frames-lastFrames)/seconds:F1}/s; image updates: {Math.Max(0,imageUpdates-lastImages)/seconds:F1}/s; stream payload: {Math.Max(0,client.PayloadBytes-lastBytes)*8/seconds/1_000_000:F3} Mbps; request-to-view update: {(fresh ? $"{displayLatency:F1} ms" : "Unavailable")} (includes capture/decode/UI; not one-way latency). Total frames: {client.Frames}; payload bytes: {client.PayloadBytes}.";
                lastBytes = client.PayloadBytes; lastFrames = client.Frames; lastImages = imageUpdates; interval.Restart();
            }
            if (requestedViewing) status.Text = client.Status + (fresh ? " FRESH" : " STALE / no current frame");
        };
        Loaded += (_, _) => refresh.Start();
        Closed += (_, _) => { refresh.Stop(); Task.Run(async () => await client.DisposeAsync()).GetAwaiter().GetResult(); };
    }
}
