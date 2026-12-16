using System.Runtime.InteropServices;
using AVSystem.Infrastructure.Devices;

namespace AVSystem.Desktop.Devices;

public sealed class RemoteInputInjector
{
    private readonly object gate = new();
    private readonly HashSet<ushort> keys = [];
    private readonly HashSet<RemoteMouseButton> buttons = [];
    public Task ApplyAsync(RemoteInput command, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        lock (gate)
        {
            if (command.Kind == RemoteInputKind.ReleaseAll) { ReleaseAll(); return Task.CompletedTask; }
            if (command.Kind is RemoteInputKind.Move or RemoteInputKind.ButtonDown or RemoteInputKind.ButtonUp or RemoteInputKind.DoubleClick or RemoteInputKind.Scroll)
            { Move(command.MonitorId, command.X, command.Y); }
            switch (command.Kind)
            {
                case RemoteInputKind.Move: break;
                case RemoteInputKind.ButtonDown: Mouse(command.Button, true); buttons.Add(command.Button); break;
                case RemoteInputKind.ButtonUp: Mouse(command.Button, false); buttons.Remove(command.Button); break;
                case RemoteInputKind.DoubleClick: Mouse(command.Button, true); Mouse(command.Button, false); Mouse(command.Button, true); Mouse(command.Button, false); break;
                case RemoteInputKind.Scroll: mouse_event(0x0800, 0, 0, command.Delta, UIntPtr.Zero); break;
                case RemoteInputKind.KeyDown: if (keys.Add(command.VirtualKey)) keybd_event((byte)command.VirtualKey, 0, 0, UIntPtr.Zero); break;
                case RemoteInputKind.KeyUp: if (keys.Remove(command.VirtualKey)) keybd_event((byte)command.VirtualKey, 0, 2, UIntPtr.Zero); break;
            }
        }
        return Task.CompletedTask;
    }
    private static void Move(string id, int x, int y)
    {
        var monitor = PhysicalScreenCapture.Monitors().SingleOrDefault(m => m.Id == id) ?? throw new UnauthorizedAccessException("Monitor is no longer available.");
        var vx = GetSystemMetrics(76); var vy = GetSystemMetrics(77); var vw = GetSystemMetrics(78); var vh = GetSystemMetrics(79);
        var px = Math.Clamp(monitor.Left + x, monitor.Left, monitor.Left + monitor.Width - 1); var py = Math.Clamp(monitor.Top + y, monitor.Top, monitor.Top + monitor.Height - 1);
        var ax = (uint)Math.Clamp((px - vx) * 65535L / Math.Max(1, vw - 1), 0, 65535); var ay = (uint)Math.Clamp((py - vy) * 65535L / Math.Max(1, vh - 1), 0, 65535);
        mouse_event(0x0001 | 0x8000 | 0x4000, ax, ay, 0, UIntPtr.Zero);
    }
    private static void Mouse(RemoteMouseButton button, bool down) => mouse_event((uint)(button switch { RemoteMouseButton.Left => down ? 2 : 4, RemoteMouseButton.Right => down ? 8 : 16, _ => down ? 32 : 64 }), 0, 0, 0, UIntPtr.Zero);
    private void ReleaseAll()
    { foreach (var key in keys.ToArray()) keybd_event((byte)key, 0, 2, UIntPtr.Zero); foreach (var button in buttons.ToArray()) Mouse(button, false); keys.Clear(); buttons.Clear(); }
    [DllImport("user32.dll")] private static extern void mouse_event(uint flags, uint dx, uint dy, int data, UIntPtr extraInfo);
    [DllImport("user32.dll")] private static extern void keybd_event(byte key, byte scan, uint flags, UIntPtr extraInfo);
    [DllImport("user32.dll")] private static extern int GetSystemMetrics(int index);
}
