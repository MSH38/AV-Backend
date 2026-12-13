using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using AVSystem.Core.Timers;
namespace AVSystem.Desktop.Timers;

public sealed class TimerOutputWindow : Window
{
    private readonly TextBlock time = new() { Foreground = Brushes.White, FontWeight = FontWeights.Bold, TextAlignment = TextAlignment.Center, FontSize = 130 };
    private readonly TextBlock cue = new() { FontSize = 32, TextAlignment = TextAlignment.Center };
    private readonly TextBlock connection = new() { Foreground = Brushes.Goldenrod, FontSize = 20, TextAlignment = TextAlignment.Center };
    private readonly TimerDisplayInfo display;
    private readonly bool presenter;
    [StructLayout(LayoutKind.Sequential)] private struct WindowPosition { public IntPtr Window, After; public int X,Y,Width,Height; public uint Flags; }
    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")] private static extern int GetStyle(IntPtr window, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongW")] private static extern int SetStyle(IntPtr window, int index, int value);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);
    public TimerOutputWindow(TimerDisplayInfo display, bool presenter)
    {
        this.display = display; this.presenter = presenter;
        Title = "Technite timer output"; WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize;
        ShowActivated = false; ShowInTaskbar = false; Focusable = false; WindowStartupLocation = WindowStartupLocation.Manual;
        Background = new SolidColorBrush(Color.FromRgb(24,30,42));
        Left = display.Left; Top = display.Top; Width = display.Width; Height = display.Height;
        var content = new StackPanel { VerticalAlignment = VerticalAlignment.Center }; content.Children.Add(time); content.Children.Add(cue); content.Children.Add(connection);
        Content = new Viewbox { Child = content, Stretch = Stretch.Uniform, Margin = new(40) };
        SourceInitialized += (_, _) => {
            var handle = new WindowInteropHelper(this).Handle;
            SetStyle(handle, -20, GetStyle(handle, -20) | 0x08000000 | 0x00000080 | 0x00000020);
            HwndSource.FromHwnd(handle).AddHook((IntPtr _, int message, IntPtr _, IntPtr parameter, ref bool handled) => {
                if (message == 0x21) { handled = true; return (IntPtr)3; }
                if (message == 0x46) { var position = Marshal.PtrToStructure<WindowPosition>(parameter); position.X=display.Left; position.Y=display.Top; position.Width=display.Width; position.Height=display.Height; position.Flags |= 0x10; Marshal.StructureToPtr(position, parameter, false); }
                return IntPtr.Zero;
            });
            SetWindowPos(handle, IntPtr.Zero, display.Left, display.Top, display.Width, display.Height, 0x14);
        };
    }
    public void Render(TimerProjection state)
    {
        var seconds = (int)Math.Ceiling(state.Reading.Remaining.TotalSeconds);
        time.Text = $"{seconds/60:00}:{seconds%60:00}";
        time.Opacity = state.Reading.FlashDimmed && presenter ? .35 : 1;
        cue.Text = presenter ? state.Reading.Cue.ToString().ToUpperInvariant() + (state.Reading.Cue == TimerCue.Expired ? " — TIME IS UP" : "") : "";
        cue.Foreground = state.Reading.Cue switch { TimerCue.Normal => Brushes.LightGreen, TimerCue.Warning => Brushes.Orange, _ => Brushes.Salmon };
        connection.Text = presenter && state.Stale ? "STALE — last synchronized timer state" : "";
        Visibility = state.Visible ? Visibility.Visible : Visibility.Hidden;
    }
}
