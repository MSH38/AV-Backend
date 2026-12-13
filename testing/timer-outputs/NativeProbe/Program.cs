using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using AVSystem.Core.Timers;
using AVSystem.Desktop.Timers;

internal static class Program
{
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr window, out PhysicalDisplays.Rect rect);
    [STAThread] public static int Main(string[] args)
    {
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown }; var failed = false;
        app.Startup += async (_, _) => {
            var results = new List<object>(); TimerOutputWindow? output = null;
            try {
                var displays = PhysicalDisplays.Enumerate();
                var before = GetForegroundWindow();
                // Deliberately off-desktop: this tests HWND behavior, NOT physical delivery.
                output = new TimerOutputWindow(new("qa-off-desktop", "QA fixture", -12000, -12000, 640, 480, false, false), true);
                output.Opacity = 0;
                output.Show();
                if (!GetWindowRect(new System.Windows.Interop.WindowInteropHelper(output).Handle, out var bounds) || bounds.Left > -10000) throw new Exception("QA output did not remain off-desktop.");
                output.Opacity = 1;
                var reading = new TimerReading(TimerRunState.Running, TimeSpan.FromSeconds(30), TimeSpan.FromMilliseconds(1500), TimerCue.Critical);
                output.Render(new(reading, true, true, "qa", 42)); await Task.Delay(300);
                if (GetForegroundWindow() != before) throw new Exception("Output changed foreground focus.");
                results.Add(new { test = "Off-desktop output did not steal foreground focus", passed = true });
                var texts = (StackPanel)((Viewbox)output.Content).Child;
                if (((TextBlock)texts.Children[0]).Text != "00:30" || ((TextBlock)texts.Children[0]).Opacity != .35
                    || !((TextBlock)texts.Children[2]).Text.Contains("STALE")) throw new Exception("Renderer did not show projected countdown, flashing or stale label.");
                results.Add(new { test = "Actual WPF renderer shows countdown, flashing and stale state", passed = true });
                output.Render(new(reading, false, true, "qa", 43)); await Task.Delay(100);
                if (output.IsVisible) throw new Exception("Authoritative hide was ignored.");
                results.Add(new { test = "Authoritative visibility hides output", passed = true });
                var target = new TimerDisplayInfo("qa-assigned", "QA fixture only", -12000, -12000, 640, 480, false, false);
                var available = new List<TimerDisplayInfo> { target, target with { Id = "qa-unassigned", Left = -11000 } };
                using var manager = new LocalTimerOutputs(() => available);
                manager.Open(target.Id, true); available.RemoveAt(0);
                manager.Update(new(reading, true, false, "qa", 44));
                if (manager.Count != 0 || !manager.Status.Contains("no fallback")) throw new Exception("Removed assigned fixture redirected output.");
                available.Add(target);
                var rejected = false; try { manager.Open(target.Id, true); } catch (InvalidOperationException) { rejected = true; }
                if (!rejected) throw new Exception("Changed target was reopened without explicit reauthorization.");
                manager.Rearm(target.Id); manager.Open(target.Id, true); manager.Stop();
                results.Add(new { test = "Removed assigned fixture closes without fallback; explicit reauthorization required", passed = true });
                File.WriteAllText(args[0], JsonSerializer.Serialize(new { physicalDeliveryVerified = false, displays, results }, new JsonSerializerOptions { WriteIndented = true }));
                Console.WriteLine(JsonSerializer.Serialize(results));
            }
            catch (Exception error) { failed = true; Console.WriteLine(error); }
            finally { output?.Close(); app.Shutdown(); }
        };
        app.Run(); return failed ? 1 : 0;
    }
}
