using System.Runtime.InteropServices;
using AVSystem.Core.Timers;
namespace AVSystem.Desktop.Timers;

public static class PhysicalDisplays
{
    [StructLayout(LayoutKind.Sequential)] public struct Rect { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] private struct MonitorInfo { public int Size; public Rect Monitor, Work; public uint Flags; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Device; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] private struct DisplayDevice { public int Size; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Description; public int Flags; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Id; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Key; }
    private delegate bool MonitorCallback(IntPtr monitor, IntPtr dc, IntPtr rect, IntPtr data);
    [DllImport("user32.dll")] private static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr clip, MonitorCallback callback, IntPtr data);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool EnumDisplayDevices(string device, int index, ref DisplayDevice result, uint flags);
    [DllImport("user32.dll")] private static extern int GetDisplayConfigBufferSizes(uint flags, out uint paths, out uint modes);
    [DllImport("user32.dll")] private static extern int QueryDisplayConfig(uint flags, ref uint paths, IntPtr pathData, ref uint modes, IntPtr modeData, IntPtr topology);
    private delegate bool WindowCallback(IntPtr window, IntPtr data);
    [DllImport("user32.dll")] private static extern bool EnumWindows(WindowCallback callback, IntPtr data);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr window);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr window, out Rect rect);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr window, System.Text.StringBuilder value, int count);
    public static IReadOnlyList<TimerDisplayInfo> Enumerate()
    {
        // Fail closed if Windows reports cloning or topology cannot be inspected.
        var mirrored = true;
        if (GetDisplayConfigBufferSizes(2, out var paths, out var modes) == 0 && paths is > 0 and < 128 && modes < 512) {
            var p = Marshal.AllocHGlobal((int)paths * 72); var m = Marshal.AllocHGlobal((int)modes * 64);
            try {
                if (QueryDisplayConfig(2, ref paths, p, ref modes, m, IntPtr.Zero) == 0) {
                    var sources = new HashSet<string>(); mirrored = false;
                    for (var i = 0; i < paths; i++) {
                        var entry = IntPtr.Add(p, i * 72);
                        var key = $"{Marshal.ReadInt64(entry):X}:{Marshal.ReadInt32(entry, 8)}";
                        if (!sources.Add(key)) mirrored = true;
                    }
                }
            } finally { Marshal.FreeHGlobal(p); Marshal.FreeHGlobal(m); }
        }
        var result = new List<TimerDisplayInfo>();
        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (handle, _, _, _) => {
            var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
            if (!GetMonitorInfo(handle, ref info)) return true;
            var device = new DisplayDevice { Size = Marshal.SizeOf<DisplayDevice>() };
            if (!EnumDisplayDevices(info.Device, 0, ref device, 1) || string.IsNullOrWhiteSpace(device.Id)) return true;
            var r = info.Monitor;
            result.Add(new(device.Id, $"{info.Device} — {device.Description} ({r.Right-r.Left} × {r.Bottom-r.Top})", r.Left, r.Top, r.Right-r.Left, r.Bottom-r.Top, (info.Flags & 1) != 0, mirrored)); return true;
        }, IntPtr.Zero);
        return result;
    }
    public static bool HasCoveringWindow(TimerDisplayInfo display, IReadOnlySet<IntPtr> ownWindows)
    {
        var blocked = false;
        EnumWindows((window, _) => {
            if (!IsWindowVisible(window) || IsIconic(window) || ownWindows.Contains(window)) return true;
            var name = new System.Text.StringBuilder(256); GetClassName(window, name, name.Capacity);
            if (name.ToString() is "Progman" or "WorkerW") return true;
            if (GetWindowRect(window, out var r) && r.Left <= display.Left + 4 && r.Top <= display.Top + 4
                && r.Right >= display.Left + display.Width - 4 && r.Bottom >= display.Top + display.Height - 4) blocked = true;
            return !blocked;
        }, IntPtr.Zero);
        return blocked;
    }
    public static bool ContainsOperatorControls(TimerDisplayInfo display)
    {
        foreach (System.Windows.Window window in System.Windows.Application.Current.Windows) {
            if (!window.IsVisible || window is TimerOutputWindow) continue;
            if (GetWindowRect(new System.Windows.Interop.WindowInteropHelper(window).Handle, out var r)
                && r.Right > display.Left && r.Left < display.Left + display.Width
                && r.Bottom > display.Top && r.Top < display.Top + display.Height) return true;
        }
        return false;
    }
}
