using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using AVSystem.Core.Timers;
using AVSystem.Desktop.Timers;
using AVSystem.Desktop.Views;
using AVSystem.Desktop.ViewModels;

// Inspection harness only: uses shipped WPF controls, no routes, no network, no live timer authority.
internal static class Program
{
    sealed class PreviewClock : TimeProvider {
        public double Seconds; public override long TimestampFrequency => 1000;
        public override long GetTimestamp() => (long)(Seconds * 1000);
    }
    static readonly string[] States = ["Normal 08:30", "Warning 03:00", "Last minute 00:45", "Paused 02:30", "Expired 00:00", "Stale receiver 02:30"];
    static TimerReading Reading(int state, bool dim = false) => new(state == 3 ? TimerRunState.Paused : state == 4 ? TimerRunState.Expired : TimerRunState.Running,
        TimeSpan.FromSeconds(state switch { 0 => 510, 1 => 180, 2 => 45, 4 => 0, _ => 150 }),
        TimeSpan.FromMilliseconds(dim ? 1500 : 1000), state switch { 0 => TimerCue.Normal, 2 => TimerCue.Critical, 4 => TimerCue.Expired, _ => TimerCue.Warning });
    static void Save(FrameworkElement visual, string path, int width=0, int height=0) {
        visual.UpdateLayout();
        width=width>0?width:(int)Math.Ceiling(visual.ActualWidth); height=height>0?height:(int)Math.Ceiling(visual.ActualHeight);
        var bitmap = new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);
        var drawing=new DrawingVisual(); using(var dc=drawing.RenderOpen()) dc.DrawRectangle(new VisualBrush(visual) { Stretch=Stretch.Fill },null,new Rect(0,0,width,height));
        bitmap.Render(drawing); var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = File.Create(path); encoder.Save(stream);
    }
    [STAThread] static void Main(string[] args) {
        var root = Path.GetFullPath(args[0]); Directory.CreateDirectory(root);
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.Startup += async (_, _) => {
            var sizes = new[] { (1920,1080), (1280,720), (1366,768) };
            foreach (var (width,height) in sizes) foreach (var presenter in new[] {true,false}) {
                var output = new TimerOutputWindow(new("inspection-fixture", "NOT A PHYSICAL ASSIGNMENT", -12000,-12000,width,height,false,false),presenter);
                output.Show(); await Task.Delay(100);
                for (var state=0;state<6;state++) {
                    output.Render(new(Reading(state),true,state==5,"isolated inspection fixture",state+1)); await Task.Delay(50);
                    Save(output,Path.Combine(root,$"{(presenter?"presenter":"timer-only")}-{width}x{height}-{state}.png"),width,height);
                    if(state==2) { output.Render(new(Reading(state,true),true,false,"fixture",99)); await Task.Delay(50); Save(output,Path.Combine(root,$"{(presenter?"presenter":"timer-only")}-{width}x{height}-2-dim.png"),width,height); }
                }
                output.Close();
            }
            var clock = new PreviewClock(); var workspace = new TimerWorkspace(clock:clock);
            using var audio = new TimerAudioController(workspace.Timer);
            var controller = new TimerOutputController(workspace);
            var view = new TimersView(workspace,audio,controller);
            var operatorWindow = new Window { Title="Actual Media Server TimersView — isolated preview fixture", Width=1100,Height=780,Left=40,Top=40,Content=new ScrollViewer { Content=view,VerticalScrollBarVisibility=ScrollBarVisibility.Auto },Background=Brushes.White };
            operatorWindow.Show();
            async Task OperatorState(int state) {
                workspace.Timer.Reset(); clock.Seconds=0;
                workspace.Timer.Configure(TimerSettings.Default); workspace.Timer.Start();
                clock.Seconds=600-Reading(state).Remaining.TotalSeconds;
                if(state==3) workspace.Timer.Pause();
                await Task.Delay(250);
            }
            for(var state=0;state<5;state++) {
                await OperatorState(state); Save(operatorWindow,Path.Combine(root,$"operator-{state}.png"));
            }
            await OperatorState(0);
            TimerOutputWindow MakeOutput(bool presenter) => new(new("windowed-inspection","NOT A PHYSICAL ASSIGNMENT",-12000,-12000,960,540,false,false),presenter);
            var renderer=MakeOutput(true); var content=(FrameworkElement)renderer.Content; renderer.Content=null;
            var preview=new Window {Title="Actual presenter renderer — safe windowed preview",Width=980,Height=580,Left=450,Top=150,Content=content};
            preview.Show();
            var states=new ComboBox {ItemsSource=States,SelectedIndex=0,Margin=new(8)};
            var role=new ComboBox {ItemsSource=new[]{"Presenter output (local / Podium / dedicated)","Explicit audience / projector timer-only output"},SelectedIndex=0,Margin=new(8)};
            var resolutions=new ComboBox {ItemsSource=new[]{"1920 × 1080","1280 × 720","1366 × 768"},SelectedIndex=0,Margin=new(8)};
            var note=new TextBlock {Text="Inspection fixtures, not remote delivery. Output content is the existing renderer. Resolutions shown at safe half size; PNG captures use full native dimensions.",TextWrapping=TextWrapping.Wrap,Margin=new(8)};
            var controls=new StackPanel(); controls.Children.Add(note);controls.Children.Add(states);controls.Children.Add(role);controls.Children.Add(resolutions);
            var close=new Button {Content="Close inspection previews",Margin=new(8)};controls.Children.Add(close);
            var panel=new Window {Title="Timer inspection controls — not presenter content",Width=410,Height=290,Left=20,Top=50,Content=controls};panel.Show();
            role.SelectionChanged+=(_,_)=> {preview.Content=null; renderer=MakeOutput(role.SelectedIndex==0);var c=renderer.Content;renderer.Content=null;preview.Content=c;};
            states.SelectionChanged+=async(_,_)=> {if(states.SelectedIndex>=0) await OperatorState(states.SelectedIndex);};
            resolutions.SelectionChanged+=(_,_)=> {var s=sizes[resolutions.SelectedIndex];preview.Width=s.Item1/2+20;preview.Height=s.Item2/2+40;};
            var tick=new DispatcherTimer {Interval=TimeSpan.FromMilliseconds(100)};
            tick.Tick+=(_,_)=> {if(states.SelectedIndex==2) clock.Seconds=555+(DateTime.UtcNow.Millisecond>=500?.5:0); renderer.Render(new(Reading(states.SelectedIndex,DateTime.UtcNow.Millisecond>=500),true,states.SelectedIndex==5,"fixture",1));};tick.Start();
            close.Click+=(_,_)=>app.Shutdown();
            app.Exit+=(_,_)=> {tick.Stop();controller.Dispose();};
            Console.WriteLine("CAPTURES_COMPLETE "+root);
        }; app.Run();
    }
}
