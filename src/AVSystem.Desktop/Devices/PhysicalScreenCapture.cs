using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using AVSystem.Infrastructure.Devices;

namespace AVSystem.Desktop.Devices;

// Read-only GDI capture. No session creation, window activation, input, clipboard or presentation automation.
public sealed class PhysicalScreenCapture(ScreenPermission permission)
{
    private readonly SemaphoreSlim captureSlot = new(1, 1);
    private long previous;
    public static ScreenMonitor[] Monitors()
    {
        var prior = SetThreadDpiAwarenessContext(new IntPtr(-4));
        try { return Timers.PhysicalDisplays.Enumerate().Select(d => new ScreenMonitor(d.Id, d.Name, d.Left, d.Top, d.Width, d.Height, d.Primary)).ToArray(); }
        finally { if (prior != IntPtr.Zero) SetThreadDpiAwarenessContext(prior); }
    }
    public async Task<CapturedScreen> CaptureAsync(ScreenMonitor monitor, ScreenOptions options, CancellationToken ct)
    {
        await captureSlot.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (previous != 0) { var delay = TimeSpan.FromSeconds(1d / 15) - Stopwatch.GetElapsedTime(previous); if (delay > TimeSpan.Zero) await Task.Delay(delay, ct).ConfigureAwait(false); }
            previous = Stopwatch.GetTimestamp();
            return await Task.Run(() => Capture(monitor, options, ct), ct).ConfigureAwait(false);
        }
        finally { captureSlot.Release(); }
    }
    private CapturedScreen Capture(ScreenMonitor monitor, ScreenOptions options, CancellationToken ct)
    {
        var originalPriority = Thread.CurrentThread.Priority;
        var dpi = SetThreadDpiAwarenessContext(new IntPtr(-4));
        IntPtr screen = IntPtr.Zero, memory = IntPtr.Zero, bitmap = IntPtr.Zero, previousBitmap = IntPtr.Zero;
        try
        {
            Thread.CurrentThread.Priority = ThreadPriority.BelowNormal;
            ct.ThrowIfCancellationRequested();
            if (!Monitors().Any(m => m == monitor)) { permission.Revoke(); throw new System.IO.InvalidDataException("Selected monitor changed or disconnected. Local permission must be renewed; no fallback."); }
            var scale = Math.Min(1d, Math.Min((double)options.Width / monitor.Width, 1080d / monitor.Height));
            var width = Math.Max(1, (int)(monitor.Width * scale)); var height = Math.Max(1, (int)(monitor.Height * scale));
            screen = GetDC(IntPtr.Zero); memory = CreateCompatibleDC(screen); bitmap = CreateCompatibleBitmap(screen, width, height);
            if (screen == IntPtr.Zero || memory == IntPtr.Zero || bitmap == IntPtr.Zero) throw new System.IO.IOException("Windows screen capture is unavailable.");
            previousBitmap = SelectObject(memory, bitmap); SetStretchBltMode(memory, 4);
            if (!StretchBlt(memory, 0, 0, width, height, screen, monitor.Left, monitor.Top, monitor.Width, monitor.Height, 0x40CC0020)) throw new System.IO.IOException("Windows could not capture the selected monitor.");
            var image = Imaging.CreateBitmapSourceFromHBitmap(bitmap, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions()); image.Freeze();
            var encoder = new JpegBitmapEncoder { QualityLevel = options.Quality }; encoder.Frames.Add(BitmapFrame.Create(image));
            using var data = new System.IO.MemoryStream(); encoder.Save(data); ct.ThrowIfCancellationRequested();
            if (data.Length > ScreenWire.MaxJpeg) throw new System.IO.IOException("Compressed frame exceeds the stream limit; lower resolution/quality.");
            return new(data.ToArray(), width, height);
        }
        catch (COMException error) { throw new System.IO.IOException("Windows screen encoding is unavailable.", error); }
        finally
        {
            if (previousBitmap != IntPtr.Zero) SelectObject(memory, previousBitmap);
            if (bitmap != IntPtr.Zero) DeleteObject(bitmap); if (memory != IntPtr.Zero) DeleteDC(memory); if (screen != IntPtr.Zero) ReleaseDC(IntPtr.Zero, screen);
            if (dpi != IntPtr.Zero) SetThreadDpiAwarenessContext(dpi); Thread.CurrentThread.Priority = originalPriority;
        }
    }
    [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr window);
    [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr window, IntPtr dc);
    [DllImport("user32.dll")] private static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleBitmap(IntPtr dc, int width, int height);
    [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr obj);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")] private static extern int SetStretchBltMode(IntPtr dc, int mode);
    [DllImport("gdi32.dll")] private static extern bool StretchBlt(IntPtr destination, int x, int y, int width, int height, IntPtr source, int sourceX, int sourceY, int sourceWidth, int sourceHeight, uint operation);
}
