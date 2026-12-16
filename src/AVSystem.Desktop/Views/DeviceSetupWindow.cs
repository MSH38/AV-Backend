using System.Windows;
using System.Windows.Controls;
using AVSystem.Desktop.ViewModels;
using AVSystem.Infrastructure.Devices;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows.Threading;

namespace AVSystem.Desktop.Views;

public sealed class DeviceSetupWindow : Window
{
    private readonly DevicesController devices = new(DeviceRole.Podium);
    public DeviceSetupWindow()
    {
        Title = "Technite Podium — Devices (no timer authority)"; Width = 1050; Height = 850; MinWidth = 650; MinHeight = 480;
        Background = EventsDesign.B("#F5F7F9");
        var root = new DockPanel(); Content = root;
        var banner = new StackPanel { Margin = new(14) }; DockPanel.SetDock(banner, Dock.Top); root.Children.Add(banner);
        var state = EventsDesign.Text(devices.ScreenStatus, 12, 700); state.TextWrapping = TextWrapping.Wrap;
        System.Windows.Automation.AutomationProperties.SetAutomationId(state, "PinnedScreenPermissionStatus"); banner.Children.Add(state);
        var hotkey = EventsDesign.Text("Local emergency termination hotkey is being registered.", 11); banner.Children.Add(hotkey);
        banner.Children.Add(EventsDesign.Button("Terminate all screen viewing", async () => await devices.StopScreenSharingAsync(), "primary"));
        var page = new StackPanel { Margin = new(22) };
        page.Children.Add(EventsDesign.Button("Open visual timer receiver", () => { new Timers.TimerOutputSetup().Show(); return Task.CompletedTask; }, "outline"));
        page.Children.Add(new DevicesView(devices));
        root.Children.Add(new ScrollViewer { Content = page, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        var refresh = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) }; refresh.Tick += (_, _) => state.Text = devices.ScreenStatus; refresh.Start();
        IntPtr handle = IntPtr.Zero;
        SourceInitialized += (_, _) => {
            handle = new WindowInteropHelper(this).Handle;
            // Avoid Ctrl+Shift+F12 (PowerPoint print) and commonly reserved graphics-driver shortcuts.
            var registered = false;
            foreach (var key in new uint[] { 0x7B, 0x7A, 0x79 })
                if (RegisterHotKey(handle, 0xD3, 0x4007, key)) { hotkey.Text = $"Local emergency termination: Ctrl+Alt+Shift+F{key-0x6F}"; registered = true; break; }
            if (!registered) hotkey.Text = "Global hotkey unavailable (all choices reserved). Use the pinned Terminate button.";
            HwndSource.FromHwnd(handle)?.AddHook((IntPtr window, int message, IntPtr w, IntPtr l, ref bool handled) => {
                if (message == 0x312 && w.ToInt32() == 0xD3) { handled = true; _ = devices.StopScreenSharingAsync(); } return IntPtr.Zero;
            });
        };
        Closed += (_, _) => { refresh.Stop(); if (handle != IntPtr.Zero) UnregisterHotKey(handle, 0xD3); devices.Dispose(); };
    }
    [DllImport("user32.dll")] private static extern bool RegisterHotKey(IntPtr handle, int id, uint modifiers, uint key);
    [DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr handle, int id);
}
