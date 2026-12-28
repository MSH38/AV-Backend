using System.Globalization;
using AVSystem.Core.Demo;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Xml.Linq;
using AVSystem.Desktop.ViewModels;

namespace AVSystem.Desktop;

/// <summary>Native WPF translation of Forntend-lovable's shell.tsx, overview.tsx and styles.css.
/// All dimensions are CSS pixels / 96-DPI WPF DIPs. Domain and persistence stay in their existing layers.</summary>
public sealed class LovableShell : Grid
{
    private const string Bg = "#F5F7F9", Fg = "#1B212F", Muted = "#69727F", Primary = "#005B66", Accent = "#DAF3F4",
        Line = "#DCE1E6", Sidebar = "#131626", SideText = "#EAEFF4", SideMuted = "#8D96A5", SideAccent = "#2C3243",
        Success = "#007049", SuccessSoft = "#E0F7EB", Warning = "#A36F00", WarningSoft = "#FFF5D8", Live = "#D3501F", LiveSoft = "#FFEEE0", Timer = "#181E2A";
    private static readonly Dictionary<string, string> Icons = LoadIcons();
    private bool collapsed, online = true, rebuilding;
    private int seconds = 754;
    private bool paused;
    private string hall = "Grand Ballroom";
    private double lastWidth, lastHeight;
    private ShellViewModel? vm;
    private ScrollViewer? workspace;
    private readonly AVSystem.Infrastructure.Obs.ObsMonitor obsMonitor = new();
    private readonly System.Windows.Threading.DispatcherTimer obsRefresh = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private readonly ObsConnectionController obsConnection;
    private readonly AVSystem.Desktop.Views.ObsConnectionSettingsView obsSettingsView;
    private AVSystem.Infrastructure.Obs.ObsSnapshot? displayedObs;
    private bool obsWasFresh;
    private Border? obsMonitoringHost, obsNavbarHost;
    private TextBlock? obsFreshnessText;
    private readonly List<Action<AVSystem.Infrastructure.Obs.ObsSnapshot>> obsTextUpdates = [];
    private readonly List<Action<AVSystem.Infrastructure.Obs.ObsSnapshot>> obsOverviewUpdates = [];
    private Border? obsOverviewBadge;
    private AVSystem.Infrastructure.Obs.ObsSnapshot? obsPanelSnapshot;
    private static bool SameObsStructure(AVSystem.Infrastructure.Obs.ObsSnapshot a, AVSystem.Infrastructure.Obs.ObsSnapshot b) =>
        a.Connected == b.Connected && a.ConnectionEpoch == b.ConnectionEpoch && a.Scenes.SequenceEqual(b.Scenes) && a.Capabilities.SequenceEqual(b.Capabilities) && a.Monitors.SequenceEqual(b.Monitors) &&
        a.Sources.Select(x => (x.Scene, x.Name, x.Kind, x.ItemId)).SequenceEqual(b.Sources.Select(x => (x.Scene, x.Name, x.Kind, x.ItemId))) &&
        a.Inputs.Select(x => (x.Name, x.Kind)).SequenceEqual(b.Inputs.Select(x => (x.Name, x.Kind)));
    private bool Compact => ActualHeight <= 950 && ActualWidth > 1000;
    private bool Narrow => ActualWidth <= 1250;
    private bool Mobile => ActualWidth <= 720;
    private bool Small => collapsed || ActualWidth <= 1000;
    private double Pad => Mobile ? 12 : ActualWidth >= 1600 ? 40 : Narrow ? 22 : 30;
    private double Gap => Compact ? 15 : 18;
    private double BodyPad => Mobile ? 15 : ActualWidth >= 1600 ? 23 : 20;

    public LovableShell()
    {
        Background = B(Bg);
        TextElement.SetFontFamily(this, Font(400));
        UseLayoutRounding = true;
        SnapsToDevicePixels = true;
        // Lovable renders Manrope with browser fractional glyph metrics. Display formatting
        // plus root-level pixel snapping was making small text look thinner and rougher.
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal);
        TextOptions.SetTextRenderingMode(this, TextRenderingMode.ClearType);
        TextOptions.SetTextHintingMode(this, TextHintingMode.Fixed);
        Resources.Add(typeof(Button), ButtonStyle());
        Resources.Add(typeof(ScrollBar), ScrollbarStyle());
        Resources.Add(SystemParameters.VerticalScrollBarWidthKey, 15.0);
        obsConnection = new(obsMonitor);
        obsConnection.Load();
        obsSettingsView = new(obsConnection, obsMonitor);
        Loaded += (_, _) => Rebuild();
        Loaded += (_, _) => obsRefresh.Start();
        Unloaded += async (_, _) =>
        {
            obsRefresh.Stop();
            await obsConnection.StopAsync();
        };
        obsRefresh.Tick += (_, _) =>
        {
            var previous = displayedObs;
            displayedObs = obsMonitor.Snapshot;
            var freshnessChanged = obsWasFresh != displayedObs.IsFresh;
            obsWasFresh = displayedObs.IsFresh;
            if (vm?.CurrentPageKey == "outputs" && obsMonitoringHost is { IsLoaded: true })
            {
                // Refresh data/age without detaching the connection form or its focused input.
                if (obsPanelSnapshot == null || !SameObsStructure(obsPanelSnapshot, displayedObs) || freshnessChanged)
                {
                    obsMonitoringHost.Child = BuildObsMonitoringPanels();
                    if (obsNavbarHost != null) obsNavbarHost.Child = ObsConnectionBadge();
                }
                else
                {
                    if (previous != displayedObs) foreach (var update in obsTextUpdates) update(displayedObs);
                    else if (obsFreshnessText != null) obsFreshnessText.Text = ObsFreshnessValue(displayedObs);
                    obsPanelSnapshot = displayedObs;
                }
            }
            else if (vm?.CurrentPageKey == "overview")
            {
                if (previous != displayedObs || freshnessChanged) foreach (var update in obsOverviewUpdates) update(displayedObs);
                if ((previous?.Connected != displayedObs.Connected || freshnessChanged) && obsOverviewBadge != null)
                    obsOverviewBadge.Child = ObsConnectionBadge();
            }
        };
        DataContextChanged += (_, e) =>
        {
            if (vm?.Administration != null) vm.Administration.IdentityChanged -= DemoIdentityChanged;
            if (vm != null) vm.PropertyChanged -= PageChanged;
            vm = e.NewValue as ShellViewModel;
            if (vm != null) vm.PropertyChanged += PageChanged;
            if (vm?.Administration != null) vm.Administration.IdentityChanged += DemoIdentityChanged;
            Rebuild();
        };
        SizeChanged += (_, _) => { if (Math.Abs(lastWidth - ActualWidth) > .5 || Math.Abs(lastHeight - ActualHeight) > .5) Rebuild(); };
    }
    private void PageChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    { if (e.PropertyName is nameof(ShellViewModel.CurrentPageKey) or nameof(ShellViewModel.CurrentPageTitle) or nameof(ShellViewModel.CurrentPageDescription) or nameof(ShellViewModel.CurrentEventText)) Rebuild(); }
    private void Nav(string key) => vm?.NavigateCommand.Execute(key);
    private DemoUser? DemoIdentity => vm?.IsDemoMode == true && vm.Administration is { Users.Count: > 0 } admin ? admin.CurrentUser : null;
    private void DemoIdentityChanged() => _ = Dispatcher.InvokeAsync(Rebuild);
    private void ShowOperatorProfile()
    {
        var identity = DemoIdentity;
        Dialog(identity is null ? "Not authenticated" : $"Welcome, {identity.Name}", identity is null
            ? "No authenticated operator is connected."
            : $"Operator profile · TECHNITE-MS01\n{identity.ProfileRole}\nAuthorized Demo identity");
    }
    private static SolidColorBrush B(string hex) => (SolidColorBrush)new BrushConverter().ConvertFromString(hex)!;
    private static FontFamily Font(int weight)
    {
        // Owner-approved readability exception for the shared Lovable typography map:
        // 400 -> requested 450 (nearest bundled face 500), 500 -> 550,
        // 550 -> 600, and 600 -> 650. 700/750/800 remain unchanged.
        var resolvedWeight = weight switch
        {
            400 => 500,
            500 => 550,
            550 => 600,
            600 => 650,
            _ => weight
        };
        var family = resolvedWeight switch
        {
            500 => "Manrope 500 Medium",
            600 => "Manrope 600 SemiBold",
            800 => "Manrope 800 ExtraBold",
            _ => $"Manrope {weight}"
        };
        return new FontFamily(new Uri("pack://application:,,,/"), $"./Assets/Fonts/#{family}");
    }
    private static TextBlock T(string text, double size = 13, string color = Fg, int weight = 400, double? line = null)
    {
        var t = new TextBlock
        {
            Text = text,
            FontFamily = Font(weight),
            FontSize = size,
            Foreground = B(color),
            LineHeight = line ?? size * 1.5,
            LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
            VerticalAlignment = VerticalAlignment.Center,
            TextWrapping = TextWrapping.NoWrap
        };
        TextOptions.SetTextFormattingMode(t, TextFormattingMode.Ideal);
        TextOptions.SetTextRenderingMode(t, TextRenderingMode.ClearType);
        return t;
    }
    private static StackPanel V(params UIElement[] children) { var p = new StackPanel(); foreach (var c in children) p.Children.Add(c); return p; }
    private static StackPanel H(double gap, params UIElement[] children)
    { var p = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center }; for (var i = 0; i < children.Length; i++) { if (i > 0 && children[i] is FrameworkElement f) f.Margin = new Thickness(gap, 0, 0, 0); p.Children.Add(children[i]); } return p; }
    private static Border Wrap(double gap, params UIElement[] children)
    { var panel = new WrapPanel { Orientation = Orientation.Horizontal }; foreach (FrameworkElement child in children) { child.Margin = new(0, 0, gap, gap); panel.Children.Add(child); } return new Border { Child = panel, Margin = new(0, 0, -gap, -gap) }; }
    private static Border Space(UIElement child, double top = 0, double right = 0, double bottom = 0, double left = 0) => new() { Child = child, Margin = new Thickness(left, top, right, bottom) };
    private static Border Rule(string color = Line) => new() { Height = 1, Background = B(color) };
    private static Grid Between(UIElement left, UIElement right)
    { var g = new Grid(); g.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star) }); g.ColumnDefinitions.Add(new() { Width = GridLength.Auto }); g.Children.Add(left); Grid.SetColumn(right, 1); g.Children.Add(right); return g; }
    private static Grid Spread(params UIElement[] children)
    { var g = new Grid(); for (int i = 0; i < children.Length; i++) { if (i > 0) g.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star) }); g.ColumnDefinitions.Add(new() { Width = GridLength.Auto }); Grid.SetColumn(children[i], i * 2); g.Children.Add(children[i]); } return g; }
    private static Grid Columns(double[] ratios, double gap, params UIElement[] children)
    {
        var g = new Grid(); for (var i = 0; i < ratios.Length; i++) { if (i > 0) g.ColumnDefinitions.Add(new() { Width = new GridLength(gap) }); g.ColumnDefinitions.Add(new() { Width = new GridLength(ratios[i], GridUnitType.Star) }); }
        for (var i = 0; i < children.Length; i++) { Grid.SetColumn(children[i], i * 2); g.Children.Add(children[i]); }
        return g;
    }
    private static FrameworkElement Avatar(string initials, double size = 48, int weight = 750, string? color = null, string? bg = null, double? fontSize = null)
    { var text = T(initials, fontSize ?? 17, color ?? Primary, weight); text.HorizontalAlignment = HorizontalAlignment.Center; text.RenderTransform = null; return new Border { Width = size, Height = size, CornerRadius = new(size / 2), Background = B(bg ?? Accent), Child = text, VerticalAlignment = VerticalAlignment.Center }; }
    private static Border Pill(string text, string tone = "success", bool dot = true, double fontSize = 10)
    {
        var (fg, bg) = tone switch { "live" => (Live, LiveSoft), "warning" => (Warning, WarningSoft), "teal" => (Primary, Accent), "critical" => ("#D03739", "#FFECE9"), _ => (Success, SuccessSoft) };
        var content = H(5); if (dot) content.Children.Add(new Ellipse { Width = 5, Height = 5, Fill = B(fg), VerticalAlignment = VerticalAlignment.Center, Margin = new(0, 0, 5, 0) });
        content.Children.Add(T(text, fontSize, fg, 650, fontSize * 1.6));
        return new Border { Background = B(bg), CornerRadius = new(4), Padding = new(7, 3, 7, 3), Child = content, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
    }
    private static Style ButtonStyle()
    {
        var style = new Style(typeof(Button)); style.Setters.Add(new Setter(Button.CursorProperty, Cursors.Hand));
        var border = new FrameworkElementFactory(typeof(Border)); border.Name = "surface"; border.SetValue(Border.CornerRadiusProperty, new CornerRadius(6));
        border.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding("Background") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
        border.SetBinding(Border.BorderBrushProperty, new System.Windows.Data.Binding("BorderBrush") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
        border.SetBinding(Border.BorderThicknessProperty, new System.Windows.Data.Binding("BorderThickness") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
        border.SetBinding(Border.PaddingProperty, new System.Windows.Data.Binding("Padding") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
        var content = new FrameworkElementFactory(typeof(ContentPresenter)); content.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        content.SetBinding(FrameworkElement.HorizontalAlignmentProperty, new System.Windows.Data.Binding("HorizontalContentAlignment") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent }); border.AppendChild(content);
        var layers = new FrameworkElementFactory(typeof(Grid));
        var shadow = new FrameworkElementFactory(typeof(Border)); shadow.Name = "shadow"; shadow.SetValue(Border.CornerRadiusProperty, new CornerRadius(6));
        shadow.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding("Background") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
        shadow.SetValue(EffectProperty, new DropShadowEffect { Color = Colors.Black, Opacity = .10, BlurRadius = 3, ShadowDepth = 1, Direction = 270 });
        shadow.SetValue(VisibilityProperty, Visibility.Collapsed); layers.AppendChild(shadow); layers.AppendChild(border);
        var template = new ControlTemplate(typeof(Button)) { VisualTree = layers };
        var shadowTrigger = new Trigger { Property = TagProperty, Value = "shadow" }; shadowTrigger.Setters.Add(new Setter(VisibilityProperty, Visibility.Visible, "shadow")); template.Triggers.Add(shadowTrigger);
        var disabled = new Trigger { Property = IsEnabledProperty, Value = false }; disabled.Setters.Add(new Setter(OpacityProperty, .5, "surface")); template.Triggers.Add(disabled);
        style.Setters.Add(new Setter(Button.TemplateProperty, template)); return style;
    }
    private static Style ScrollbarStyle() =>
        (Style)System.Windows.Markup.XamlReader.Parse("""
        <Style xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="{x:Type ScrollBar}">
          <Style.Resources>
            <ControlTemplate x:Key="Page" TargetType="RepeatButton"><Border Background="Transparent"/></ControlTemplate>
          </Style.Resources>
          <Setter Property="Width" Value="{DynamicResource {x:Static SystemParameters.VerticalScrollBarWidthKey}}"/>
          <Setter Property="MinWidth" Value="0"/>
          <Setter Property="Template">
            <Setter.Value>
              <ControlTemplate TargetType="ScrollBar">
                <DockPanel Background="#F1F1F1">
                  <RepeatButton DockPanel.Dock="Top" Height="16" Command="{x:Static ScrollBar.LineUpCommand}">
                    <RepeatButton.Template><ControlTemplate TargetType="RepeatButton"><Grid Background="Transparent"><Path Data="M0,4 L6,4 3,0 Z" Fill="#888888" Width="6" Height="4" HorizontalAlignment="Center" VerticalAlignment="Center"/></Grid></ControlTemplate></RepeatButton.Template>
                  </RepeatButton>
                  <RepeatButton DockPanel.Dock="Bottom" Height="16" Command="{x:Static ScrollBar.LineDownCommand}">
                    <RepeatButton.Template><ControlTemplate TargetType="RepeatButton"><Grid Background="Transparent"><Path Data="M0,0 L6,0 3,4 Z" Fill="#888888" Width="6" Height="4" HorizontalAlignment="Center" VerticalAlignment="Center"/></Grid></ControlTemplate></RepeatButton.Template>
                  </RepeatButton>
                  <Track x:Name="PART_Track" Orientation="Vertical" IsDirectionReversed="True" Minimum="{TemplateBinding Minimum}" Maximum="{TemplateBinding Maximum}" Value="{Binding Value, RelativeSource={RelativeSource TemplatedParent}, Mode=TwoWay}" ViewportSize="{TemplateBinding ViewportSize}">
                    <Track.DecreaseRepeatButton><RepeatButton Command="{x:Static ScrollBar.PageUpCommand}" Template="{StaticResource Page}"/></Track.DecreaseRepeatButton>
                    <Track.Thumb><Thumb><Thumb.Template><ControlTemplate TargetType="Thumb"><Border Background="#8B8B8B" CornerRadius="5" Margin="3,2"/></ControlTemplate></Thumb.Template></Thumb></Track.Thumb>
                    <Track.IncreaseRepeatButton><RepeatButton Command="{x:Static ScrollBar.PageDownCommand}" Template="{StaticResource Page}"/></Track.IncreaseRepeatButton>
                  </Track>
                </DockPanel>
              </ControlTemplate>
            </Setter.Value>
          </Setter>
        </Style>
        """);
    private static Button Btn(string text, string? icon = null, Action? click = null, string kind = "outline", double size = 12)
    {
        string color = kind is "primary" or "live" ? "#FFFFFF" : kind == "link" ? Primary : Fg;
        var content = H(8); if (icon != null) content.Children.Add(I(icon, 16, color)); if (text.Length > 0) { var t = T(text, size, color, 500); if (icon != null) t.Margin = new(8, 0, 0, 0); content.Children.Add(t); }
        var b = new Button
        {
            Content = content,
            Height = 32,
            Padding = new(12, 0, 12, 0),
            BorderThickness = new(kind == "outline" ? 1 : 0),
            BorderBrush = B(Line),
            Background = B(kind switch { "primary" => Primary, "live" => Live, "outline" => Bg, _ => "#00FFFFFF" }),
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalContentAlignment = HorizontalAlignment.Center
        };
        if (kind is "link" or "ghost") { b.Padding = new(0); if (kind == "link") b.Height = double.NaN; }
        else b.Tag = "shadow";
        Brush? normalBackground = null; var normalText = new Dictionary<TextBlock, Brush>(); var normalPaths = new Dictionary<Path, Brush>();
        b.MouseEnter += (_, _) =>
        {
            if (b.Tag as string is "nav" or "timer") return; normalBackground = b.Background;
            if (kind == "link") { foreach (var t in Descendants<TextBlock>(b.Content as DependencyObject)) t.TextDecorations = TextDecorations.Underline; return; }
            b.Background = B(kind == "primary" ? "#E6005B66" : kind == "live" ? "#E6D3501F" : Accent);
            if (kind is "outline" or "ghost")
            { foreach (var t in Descendants<TextBlock>(b.Content as DependencyObject)) { normalText[t] = t.Foreground; t.Foreground = B(Primary); } foreach (var path in Descendants<Path>(b.Content as DependencyObject)) { normalPaths[path] = path.Stroke; path.Stroke = B(Primary); } }
        };
        b.MouseLeave += (_, _) =>
        {
            if (b.Tag as string is "nav" or "timer") return; if (normalBackground != null) b.Background = normalBackground;
            foreach (var t in Descendants<TextBlock>(b.Content as DependencyObject)) { t.TextDecorations = null; if (normalText.TryGetValue(t, out var original)) t.Foreground = original; }
            foreach (var path in Descendants<Path>(b.Content as DependencyObject)) if (normalPaths.TryGetValue(path, out var original)) path.Stroke = original;
            normalText.Clear(); normalPaths.Clear();
        };
        AutomationProperties.SetName(b, text.Length > 0 ? text : icon ?? "Button"); if (click != null) b.Click += (_, _) => click(); return b;
    }
    private static FrameworkElement I(string key, double size = 16, string color = Muted)
    {
        if (key == "chevron-down") { var down = I("chevron-right", size, color); down.RenderTransformOrigin = new(.5, .5); down.RenderTransform = new RotateTransform(90); return down; }
        var canvas = new Canvas { Width = 24, Height = 24 };
        if (Icons.TryGetValue("lucide-" + key, out var svg))
            foreach (var e in XElement.Parse(svg).Elements())
            {
                double A(string a) => double.Parse(e.Attribute(a)?.Value ?? "0", CultureInfo.InvariantCulture);
                Geometry? geometry = e.Name.LocalName switch
                {
                    "path" => Geometry.Parse(e.Attribute("d")!.Value),
                    "circle" => new EllipseGeometry(new(A("cx"), A("cy")), A("r"), A("r")),
                    "rect" => new RectangleGeometry(new(A("x"), A("y"), A("width"), A("height")), A("rx"), A("rx")),
                    "line" => new LineGeometry(new(A("x1"), A("y1")), new(A("x2"), A("y2"))),
                    _ => null
                };
                if (geometry != null) canvas.Children.Add(new Path { Data = geometry, Stroke = B(color), StrokeThickness = 2, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round });
            }
        return new Viewbox { Width = size, Height = size, Child = canvas, Stretch = Stretch.Uniform, VerticalAlignment = VerticalAlignment.Center };
    }
    private static Dictionary<string, string> LoadIcons()
    { using var s = Application.GetResourceStream(new Uri("Assets/LovableIcons.json", UriKind.Relative))!.Stream; return JsonSerializer.Deserialize<Dictionary<string, string>>(s)!; }

    internal void ResumeTalkLayout()
    {
        if (Math.Abs(lastWidth - ActualWidth) > .5 || Math.Abs(lastHeight - ActualHeight) > .5)
            Dispatcher.InvokeAsync(Rebuild, System.Windows.Threading.DispatcherPriority.Loaded);
    }

    private void Rebuild()
    {
        // Keep the existing talk chooser/editor/history alive through size and
        // related page-property notifications. Each modal already handles sizing.
        if (Children.OfType<FrameworkElement>().Any(e => Equals(e.Tag, "TalkWorkflowModal"))) return;
        if (rebuilding || ActualWidth < 100 || vm == null) return; rebuilding = true;
        try
        {
            lastWidth = ActualWidth; lastHeight = ActualHeight; var oldOffset = workspace?.VerticalOffset ?? 0;
            if (obsSettingsView.Parent is Panel oldObsPanel) oldObsPanel.Children.Remove(obsSettingsView);
            else if (obsSettingsView.Parent is Border oldObsBorder) oldObsBorder.Child = null;
            // Release controls and snapshot closures from the previous page/layout.
            obsTextUpdates.Clear(); obsOverviewUpdates.Clear(); obsPanelSnapshot = null;
            obsMonitoringHost = null; obsNavbarHost = null; obsOverviewBadge = null; obsFreshnessText = null;
            Children.Clear(); ColumnDefinitions.Clear(); ColumnDefinitions.Add(new() { Width = new(Small ? 72 : Narrow ? 205 : 226) }); ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star) });
            Children.Add(BuildSidebar());
            var content = V(BuildNavbar());
            if (!online && vm.CurrentPageKey is not ("events" or "timers" or "outputs")) content.Children.Add(new Border { Background = B(WarningSoft), Padding = new(22, 12, 22, 12), Child = H(10, I("wifi", 16, Warning), T("Offline mode · Synchronized presentations remain available. Transfers are queued until reconnection.", 12, Warning)) });
            if (vm.Events?.ActiveEvent != null && vm.CurrentPageKey is not ("events" or "av-operator" or "timers"))
                content.Children.Add(T(vm.CurrentPageKey == "presentations"
                    ? "TEST DATA — STATIC API: fictional event. Local file operations only."
                    : "TEST DATA — STATIC API: active event is session-only. This demo page is not connected to its data.", 12, Warning));
            var main = BuildOverview(); main.Margin = new(Pad, Compact ? 20 : Mobile ? 18 : ActualWidth >= 1600 ? 30 : Narrow ? 22 : 26, Pad, 20); main.MaxWidth = 1800 - 2 * Pad; content.Children.Add(main);
            workspace = new ScrollViewer { Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, CanContentScroll = false };
            Grid.SetColumn(workspace, 1); Children.Add(workspace); workspace.ScrollToVerticalOffset(oldOffset);
        }
        finally { rebuilding = false; }
    }
    private UIElement BuildSidebar()
    {
        var dock = new DockPanel();
        var logo = new Image { Source = new BitmapImage(new Uri("pack://application:,,,/Assets/" + (Small ? "LovableSymbol.png" : "LovableLogo.png"))), Height = Small ? 46 : 78, Width = Small ? 32 : double.NaN, Stretch = Stretch.Uniform };
        RenderOptions.SetBitmapScalingMode(logo, BitmapScalingMode.HighQuality);
        var brand = new Border { Background = Brushes.White, Height = 80, Padding = new(Small ? 0 : 15, 0, Small ? 0 : 15, 0), Margin = new(0, 0, 0, 18), Child = logo };
        var top = V(brand);
        if (!Small)
        {
            var operatorPage = vm!.CurrentPageKey == "av-operator" || (!vm.IsDemoMode && vm.CurrentPageKey is "events" or "timers" or "outputs");
            var head = Between(H(8, I("building2", 14, SideText), T(operatorPage ? "No hall authorized" : hall, 11, SideText, 700)), I("chevrons-up-down", 12, SideText));
            var body = V(head, Space(T(operatorPage ? "Assignments unavailable" : vm.CurrentEventText, 9, SideMuted), 8), Space(H(4, new Ellipse { Width = 6, Height = 6, Fill = B(operatorPage ? Warning : Success) }, T(operatorPage ? "Identity service unavailable" : online ? "Local network connected" : "Offline · local files available", 9, SideMuted)), 8));
            top.Children.Add(new Border { Child = body, Margin = new(15, 0, 15, 18), Padding = new(12), BorderThickness = new(1), BorderBrush = B(SideAccent), Background = B("#1C2030"), CornerRadius = new(6) });
        }
        DockPanel.SetDock(top, Dock.Top); dock.Children.Add(top);
        var bottom = V(); var collapse = Btn("", collapsed ? "chevron-right" : "chevron-left", () => { collapsed = !collapsed; Rebuild(); }, "ghost"); collapse.Width = 24; collapse.Height = 24;
        AutomationProperties.SetName(collapse, collapsed ? "Expand sidebar" : "Collapse sidebar");
        collapse.Content = I(collapsed ? "chevron-right" : "chevron-left", 16, SideMuted);
        bottom.Children.Add(Space(Between(Small ? new Border() : T("TECHNITE v1.0.0", 9, SideMuted), collapse), 0, 0, 16));
        var operatorWorkspace = vm!.CurrentPageKey == "av-operator" || !vm.IsDemoMode;
        var identity = operatorWorkspace ? null : DemoIdentity;
        var profile = Small ? H(0, Avatar(identity?.Initials ?? "?")) : H(8, Avatar(identity?.Initials ?? "?"), V(T(identity?.Name ?? "Not authenticated", 11, SideText, 700), Space(T(identity?.ProfileRole ?? "No operator role loaded", 9, SideMuted), 4)));
        var profileButton = Btn("", click: ShowOperatorProfile, kind: "ghost"); profileButton.Content = profile; profileButton.Height = 48; profileButton.HorizontalContentAlignment = HorizontalAlignment.Left;
        AutomationProperties.SetName(profileButton, "Sidebar user profile");
        if (operatorWorkspace) profileButton.IsEnabled = false;
        AutomationProperties.SetName(profileButton, "Operator profile"); bottom.Children.Add(profileButton);
        var foot = new Border { Child = bottom, Margin = new(14), BorderThickness = new(0, 1, 0, 0), BorderBrush = B(SideAccent), Padding = new(0, 16, 0, 0) };
        DockPanel.SetDock(foot, Dock.Bottom); dock.Children.Add(foot);
        var items = V(); string[] names = ["layout-dashboard", "calendar-days", "radio", "list-ordered", "files", "users", "monitor", "refresh-cw", "shield-check", "tv", "timer", "archive-restore", "scroll-text", "user-cog", "settings", "files"];
        for (int n = 0; n < vm!.NavigationItems.Count; n++)
        {
            var item = vm.NavigationItems[n];
            if (item.HasGroup && !Small) items.Children.Add(new Border { Padding = new(24, 8, 0, 8), Child = new TrackingLabel(item.Group!, Font(700), B(SideMuted)) });
            var row = new Grid { Height = 38 };
            row.Children.Add(new Border { Width = Small ? 17 : double.NaN, Margin = new(Small ? 0 : 13, 0, 0, 0), HorizontalAlignment = Small ? HorizontalAlignment.Center : HorizontalAlignment.Left, Child = Small ? I(names[n], 17, item.IsActive ? SideText : SideMuted) : H(11, I(names[n], 17, item.IsActive ? SideText : SideMuted), T(item.Title, 12, item.IsActive ? SideText : SideMuted, 550)) });
            if (!Small && item.HasBadge && !operatorWorkspace) { var badge = new Border { Background = B(Live), CornerRadius = new(4), Padding = new(6, 1, 6, 1), Child = T(item.Badge!, 10, "#FFFFFF"), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Margin = new(0, 0, 13, 0) }; row.Children.Add(badge); }
            if (item.IsActive) row.Children.Add(new Border { Width = 3, HorizontalAlignment = HorizontalAlignment.Left, Background = B(Primary), CornerRadius = new(3, 0, 0, 3) });
            var b = Btn(item.Title, click: () => Nav(item.Key), kind: "ghost"); b.Content = row; b.Height = 38; b.HorizontalContentAlignment = HorizontalAlignment.Stretch; b.Margin = new(12, 2, 12, 0); b.Background = B(item.IsActive ? SideAccent : "#00FFFFFF");
            // ContentPresenter must stretch to allow badges to align against the far edge.
            b.Width = Small ? 38 : Narrow ? 171 : 192; b.ToolTip = item.Title; b.Tag = "nav";
            b.MouseEnter += (_, _) => { b.Background = B(SideAccent); foreach (var t in Descendants<TextBlock>(row)) if (t.Text == item.Title) t.Foreground = B(SideText); foreach (var path in Descendants<Path>(row)) path.Stroke = B(SideText); };
            b.MouseLeave += (_, _) => { b.Background = B(item.IsActive ? SideAccent : "#00FFFFFF"); foreach (var t in Descendants<TextBlock>(row)) if (t.Text == item.Title) t.Foreground = B(item.IsActive ? SideText : SideMuted); foreach (var path in Descendants<Path>(row)) path.Stroke = B(item.IsActive ? SideText : SideMuted); }; items.Children.Add(b);
        }
        var navScroll = new ScrollViewer { Content = items, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled }; navScroll.Resources[SystemParameters.VerticalScrollBarWidthKey] = 10.0; dock.Children.Add(navScroll);
        return new Border { Background = B(Sidebar), Child = dock };
    }
    private UIElement BuildNavbar()
    {
        if (vm!.CurrentPageKey == "outputs")
        {
            obsNavbarHost = new Border { Child = ObsConnectionBadge() };
            return new Border { MinHeight = 66, Background = Brushes.White, Padding = new(20, 12, 20, 12),
                Child = Between(T("Workspace › OBS & Outputs", 13), obsNavbarHost) };
        }
        if (vm!.CurrentPageKey == "timers")
            return new Border { Height = 66, Background = Brushes.White, Padding = new(16, 8, 16, 8), Child = T("Timers & Cues · Media Server authority · Explicit local and paired receiver outputs", 12) };
        if ((vm!.CurrentPageKey == "events" && !vm.IsDemoMode) || vm.Events?.ActiveEvent != null && vm.CurrentPageKey != "av-operator")
            return new Border { MinHeight = 66, Background = Brushes.White, Padding = new(20, 12, 20, 12),
                Child = V(T("Workspace › " + vm.CurrentPageTitle, 13), T(vm.Events?.ActiveEvent is { } selected
                    ? selected.Name + " · " + selected.Id + " · TEST DATA — STATIC API"
                    : "No test event selected · Static test catalog only when explicitly enabled", 12, Muted)) };
        if (vm!.CurrentPageKey == "av-operator")
            return new Border { Height = 66, Background = Brushes.White, BorderBrush = B(Line), BorderThickness = new(0, 0, 0, 1), Padding = new(30, 0, 30, 0),
                Child = Between(H(10, T("Workspace", 13, Muted), I("chevron-right", 12), T("AV Operator", 13, Fg, 600)), T("Not authenticated · Services unavailable", 12, Muted)) };
        var crumbs = H(10, T("Workspace", 13, Muted), I("chevron-right", 12), T(vm!.CurrentPageTitle, 13, Fg, 600));
        var controls = H(Narrow ? 10 : 20);
        var eventButton = Btn(vm.CurrentEventText, "chevron-right", () => Nav("events"), "ghost", 13); var eventLabel = T(vm.CurrentEventText, 13, Fg, 600); eventLabel.MaxWidth = Small ? 165 : 195; eventLabel.TextTrimming = TextTrimming.CharacterEllipsis; eventButton.Content = H(3, eventLabel, I("chevron-down", 12, Fg)); eventButton.Width = Small ? 180 : 210;
        if (Mobile) { eventButton.Content = H(3, new TextBlock { Text = vm.CurrentEventText, FontFamily = Font(600), FontSize = 10, MaxWidth = 100, TextTrimming = TextTrimming.CharacterEllipsis }, I("chevron-down", 12, Fg)); eventButton.Width = 115; }
        controls.Children.Add(eventButton); if (!Mobile) controls.Children.Add(Divider());
        var hallButton = Btn(hall, click: () => ShowHallMenu(), kind: "ghost"); hallButton.Content = H(3, T(hall, 12, Fg, 600), I("chevron-down", 12, Fg)); hallButton.Width = 108;
        if (!Mobile) controls.Children.Add(hallButton);
        var network = Btn(online ? "Online" : "Offline", "wifi", () => { online = !online; Rebuild(); }, "ghost", 10); network.Width = 62.25; network.Content = Mobile ? I("wifi", 16, Success) : H(8, I("wifi", 16, Success), T(online ? "Online" : "Offline", 10, Success, 500)); controls.Children.Add(network); if (!Mobile) controls.Children.Add(Divider());
        var bell = Btn("", "bell", () => Dialog("Notification center", "2 agenda changes awaiting review\nReview official changes before applying them locally.\n\nPresentation checksum mismatch\nOmar El-Sayed · AV Control Laptop"), "ghost"); bell.Width = 36; bell.Height = 36; AutomationProperties.SetName(bell, "Notifications");
        var bellContent = new Grid(); bellContent.Children.Add(I("bell", 16, Fg)); bellContent.Children.Add(new Ellipse { Width = 6, Height = 6, Fill = B(Live), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new(12, -3, -1, 0) }); bell.Content = bellContent; controls.Children.Add(bell);
        var help = Btn("", "circle-question-mark", () => Dialog("Technite operations help", $"Operator support\n\nOperations desk: {DemoIdentity?.Name ?? "Unavailable"}\nHall: " + hall + "\nApplication: Technite AV Operations 1.0.0\nEnvironment: Simulated devices · local prototype"), "ghost"); help.Width = 36; help.Height = 36; AutomationProperties.SetName(help, "Help"); controls.Children.Add(help);
        var user = Btn("", click: ShowOperatorProfile, kind: "ghost"); user.Width = Mobile ? 30 : 36; user.Height = 36; user.Content = new OverflowAvatar { Width = Mobile ? 30 : 36, Height = 36, Initials = DemoIdentity?.Initials ?? "?" }; AutomationProperties.SetName(user, "User profile");
        AutomationProperties.SetItemStatus(user, $"Name={DemoIdentity?.Name ?? "Not authenticated"}; Initials={DemoIdentity?.Initials ?? "?"}; Role={DemoIdentity?.ProfileRole ?? "Unavailable"}");
        user.IsEnabled = DemoIdentity is not null; controls.Children.Add(user);
        for (var i = 1; i < controls.Children.Count; i++) ((FrameworkElement)controls.Children[i]).Margin = new(Mobile ? 1 : Narrow ? 10 : 20, 0, 0, 0);
        if (Mobile) foreach (var button in controls.Children.OfType<Button>()) if (button != eventButton) button.Width = 30;
        if (Mobile) controls.HorizontalAlignment = HorizontalAlignment.Left;
        return new Border { Height = 66, Background = Brushes.White, BorderBrush = B(Line), BorderThickness = new(0, 0, 0, 1), Padding = new(Mobile ? 12 : Narrow ? 22 : 30, 0, Mobile ? 12 : Narrow ? 22 : 30, 0), Child = Mobile ? controls : Between(crumbs, controls) };
    }
    private static Border Divider() => new() { Width = 1, Height = 24, Background = B(Line), VerticalAlignment = VerticalAlignment.Center };
    private void ShowHallMenu()
    { var menu = new ContextMenu(); foreach (var name in new[] { "Grand Ballroom", "Hall B", "Hall C" }) { var item = new MenuItem { Header = name }; item.Click += (_, _) => { hall = name; Rebuild(); }; menu.Items.Add(item); } menu.IsOpen = true; }
    private void Dialog(string title, string description)
    {
        // Radix's portal is a client-area overlay, not a separate OS window.
        var overlay = new Grid { Background = B("#991B212F"), Focusable = true }; Grid.SetColumnSpan(overlay, 2); Panel.SetZIndex(overlay, 50);
        var oldFocus = Keyboard.FocusedElement;
        void Close() { Children.Remove(overlay); if (oldFocus != null) Keyboard.Focus(oldFocus); }
        var close = Btn("", click: Close, kind: "ghost"); close.Width = 16; close.Height = 16; close.HorizontalAlignment = HorizontalAlignment.Right; close.VerticalAlignment = VerticalAlignment.Top; close.Margin = new(0, 16, 16, 0); AutomationProperties.SetName(close, "Close");
        var cross = new Canvas { Width = 24, Height = 24 }; cross.Children.Add(new Path { Data = Geometry.Parse("M18,6 L6,18 M6,6 L18,18"), Stroke = B(Fg), StrokeThickness = 2, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round }); close.Content = new Viewbox { Width = 16, Height = 16, Child = cross }; close.Opacity = .7;
        var details = T(description, 14, Muted); details.TextWrapping = TextWrapping.Wrap;
        var content = V(T(title, 18, Fg, 600, 18), Space(details, 16)); content.Margin = new(24);
        var surface = new Grid(); surface.Children.Add(content); surface.Children.Add(close);
        var dialog = new Border { Background = B(Bg), BorderBrush = B(Line), BorderThickness = new(1), CornerRadius = new(8), Width = Math.Min(512, ActualWidth), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Child = surface };
        AutomationProperties.SetName(dialog, title); overlay.Children.Add(dialog); Children.Add(overlay); close.Focus(); KeyboardNavigation.SetTabNavigation(overlay, KeyboardNavigationMode.Cycle);
        overlay.PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) { Close(); e.Handled = true; } };
        overlay.MouseDown += (_, e) => { if (ReferenceEquals(e.OriginalSource, overlay)) Close(); };
    }
    private Border Card(UIElement child, double radius = 8, string bg = "#FFFFFF", Thickness? border = null, string color = Line)
    {
        var layers = new Grid();
        layers.Children.Add(new Border { Background = B(bg), CornerRadius = new(radius), Effect = new DropShadowEffect { Color = (Color)ColorConverter.ConvertFromString("#12161F"), Opacity = .025, BlurRadius = 5, ShadowDepth = 2, Direction = 270 }, IsHitTestVisible = false });
        layers.Children.Add(new Border { Child = child, Background = B(bg), BorderBrush = B(color), BorderThickness = border ?? new Thickness(1), CornerRadius = new(radius) });
        return new Border { Child = layers, VerticalAlignment = VerticalAlignment.Stretch };
    }
    private UIElement PanelHeading(string title, string icon, UIElement action, bool timer = false, bool live = false, double headingSize = 13)
    {
        var p = Between(H(8, I(icon, 16, timer ? SideMuted : live ? Live : title == "Active alerts" ? Warning : Muted), T(title, Mobile ? headingSize - 1 : headingSize, timer ? SideText : Fg, 750)), action);
        return new Border { Child = p, Padding = new(Mobile ? 12 : Compact ? 16 : 19, Mobile ? 12 : Compact ? 13 : 17, Mobile ? 12 : Compact ? 16 : 19, live ? 10 : Mobile ? 12 : Compact ? 13 : 17), BorderBrush = B(timer ? SideAccent : Line), BorderThickness = new(0, 0, 0, live ? 0 : 1) };
    }
    private Button Link(string text, string key, double fontSize = 10)
    { var b = Btn(text, click: () => Nav(key), kind: "link", size: fontSize); b.Content = H(4, T(text, fontSize, Primary, 600), I("chevron-right", 12, Primary)); return b; }

    private StackPanel BuildOverview()
    {
        if (vm!.CurrentPageKey == "devices") return new AVSystem.Desktop.Views.DevicesDashboardView(vm.Devices, vm.IsDemoMode, hall, this,
            key => I(key, 16, Fg), () => Nav("synchronization"), vm.Administration, () => vm.Events?.ActiveEvent ?? vm.Demo?.Catalog,
            async () => { if (vm.Events?.ActiveEvent is null && vm.Demo is { Catalog: null } workspace) await workspace.LoadAsync(); });
        if (vm.Demo != null && vm.Administration != null && vm.CurrentPageKey is ("users" or "settings"))
            return V(new AVSystem.Desktop.Views.DemoAdministrationView(vm.Administration, vm.Devices, vm.CurrentPageKey, key => vm.NavigateCommand.Execute(key)));
        // Events has one approved visual implementation. Demo uses the same static catalog
        // through the production EventsView; only the provider is fictional/gated.
        if (vm!.Demo != null && vm.CurrentPageKey == "events" && vm.Events != null)
            return V(new AVSystem.Desktop.Views.EventsView(vm.Events));
        // Demo changes the data provider and capabilities, not the approved visual component.
        // Overview therefore uses this shared LovableShell dashboard in both modes.
        if (vm!.CurrentPageKey == "presentations")
            return V(new AVSystem.Desktop.Views.PresentationsView(vm.Demo, vm.Administration, vm.Events?.ActiveEvent, hall,
                vm.PendingTalkNavigation, vm.MayViewTalk, vm.CompleteTalkNavigation));
        if (vm!.Demo != null && vm.CurrentPageKey == "speakers")
            return V(new AVSystem.Desktop.Views.SpeakersView(vm.Demo, vm.Administration, key => vm.NavigateCommand.Execute(key), vm.NavigateToTalkAsync));
        if (vm!.Demo != null && vm.CurrentPageKey is ("events" or "speakers" or "av-operator" or "audit"))
        {
            var tab = vm.CurrentPageKey switch { "events" or "agenda" => "events", "speakers" => "speakers", "presentations" => "presentations", "av-operator" => "av-operator", "audit" => "audit", _ => "overview" };
            return V(new AVSystem.Desktop.Views.DemoConferenceView(vm.Demo, tab, key => vm.NavigateCommand.Execute(key)));
        }
        if (vm!.Demo != null && vm.CurrentPageKey == "live-control")
            return V(new AVSystem.Desktop.Views.LiveControlView(vm.Demo));
        if (vm!.Demo != null && vm.CurrentPageKey == "agenda")
            return V(new AVSystem.Desktop.Views.AgendaView(vm.Demo,
                () => vm.Administration is { Users.Count: > 0 } admin && admin.Can("Manage agenda"),
                vm.PendingTalkNavigation, vm.MayViewTalk, vm.CompleteTalkNavigation,
                () => vm.Administration is { Users.Count: > 0 } actor ? new(actor.CurrentUser.Id, actor.CurrentUser.Name) :
                    throw new UnauthorizedAccessException("The Demo operator identity is unavailable.")));
        if (vm!.Demo != null && vm.CurrentPageKey is ("synchronization" or "readiness" or "recovery"))
            return V(new AVSystem.Desktop.Views.DemoOperationsView(vm.Demo, vm.CurrentPageKey, key => vm.NavigateCommand.Execute(key)));
        if (vm!.CurrentPageKey == "events") return V(new AVSystem.Desktop.Views.EventsView(vm.Events));
        if (vm!.CurrentPageKey == "timers") return V(new AVSystem.Desktop.Views.TimersView(vm.Timers, vm.TimerAudio, vm.TimerOutputs));
        if (vm!.CurrentPageKey == "av-operator") return new AVSystem.Desktop.Views.AvOperatorView(vm.AvOperator);
        var title = V(T(vm!.CurrentPageKey == "overview" ? "Control Room Overview" : vm.CurrentPageTitle, Mobile ? 21 : 25, Fg, 800, Mobile ? 28.35 : 33.75), Space(T(vm.CurrentPageDescription, 12, Muted), 5));
        if (vm.CurrentPageKey == "outputs") return BuildObsOutputs();
        if (vm.CurrentPageKey != "overview") return V(title);
        var actions = H(8); if (!Narrow) actions.Children.Add(Space(H(6, I("refresh-cw", 12), T("Last sync 10:02:18", 10, Muted)), right: 8)); actions.Children.Add(Btn("Readiness check", "shield-check", () => Nav("readiness"))); actions.Children.Add(Space(Btn("Open live control", "radio", () => Nav("live-control"), "primary"), left: 8));
        var p = V(Space(Mobile ? V(title, Space(actions, 15)) : Between(title, actions), bottom: Compact ? 17 : 23));
        var meta = H(16, H(5, I("map-pin", 12), T("The Nile Ritz-Carlton, Cairo", 11, Muted)), H(5, I("calendar-days", 12), T("26 Nov 2026", 11, Muted)), H(5, I("monitor", 12), T(hall, 11, Muted)), H(5, I("hash", 12), T("EVT-2026-042", 11, Muted)));
        var details = Btn("Event details", click: () => Nav("events"), kind: "ghost"); details.Content = H(8, T("Event details", 12, Fg, 500), I("chevron-right", 16, Fg)); details.Padding = new(12, 0, 12, 0);
        var eventHead = H(12, T(vm.CurrentEventText, Mobile ? 16 : 18, Fg, 800), Pill("LIVE", "live"));
        UIElement eventContent;
        if (Mobile) { var spans = meta.Children.Cast<UIElement>().ToArray(); meta.Children.Clear(); eventContent = V(eventHead, Space(Wrap(16, spans), 8), Space(details, 16)); details.HorizontalAlignment = HorizontalAlignment.Left; }
        else eventContent = Between(V(eventHead, Space(meta, 8)), details);
        var strip = Card(new Border { Child = eventContent, Padding = Mobile ? new(15) : Compact ? new(18, 14, 18, 14) : new(20, 18, 20, 18) }, 6, border: new(3, 1, 1, 1));
        // Only the left event border is primary, exactly as in .event-strip.
        strip.BorderBrush = B(Line); var eventWrapper = new Grid(); eventWrapper.Children.Add(strip); eventWrapper.Children.Add(new Border { Width = 3, Background = B(Primary), HorizontalAlignment = HorizontalAlignment.Left, CornerRadius = new(5, 0, 0, 5) });
        p.Children.Add(Space(eventWrapper, bottom: Compact ? 15 : 20));
        var stats = new[] { ("monitor", online ? "3 / 3" : "0 / 3", "Devices connected", online ? "All devices on local network" : "Local files remain available", false), ("files", "3 / 5", "Presentations available", "2 files require attention", true), ("refresh-cw", "60%", "Synchronization", "2 transfers pending", false), ("shield-check", "6 / 9", "Readiness checks", "1 critical issues to resolve", true) };
        var statCards = stats.Select(s => { var icon = new Border { Width = Mobile ? 23 : Narrow ? 31 : 38, Height = Mobile ? 28 : Narrow ? 31 : 38, CornerRadius = new(6), Background = B(s.Item5 ? WarningSoft : Accent), Child = I(s.Item1, Mobile ? 16 : 20, s.Item5 ? Warning : Primary), VerticalAlignment = VerticalAlignment.Center }; var label = T(s.Item3, 11, Muted); label.TextWrapping = TextWrapping.Wrap; var detail = T(s.Item4, 10, Muted); detail.TextWrapping = TextWrapping.Wrap; var texts = V(label, T(s.Item2, Narrow ? 18 : 21, Fg, 800, (Narrow ? 18 : 21) * 1.35), Space(detail, 2)); var grid = new Grid(); grid.ColumnDefinitions.Add(new() { Width = GridLength.Auto }); grid.ColumnDefinitions.Add(new() { Width = new(Mobile ? 7 : Narrow ? 9 : 13) }); grid.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star) }); grid.Children.Add(icon); Grid.SetColumn(texts, 2); grid.Children.Add(texts); return (UIElement)Card(new Border { Padding = new(Mobile ? 10 : Narrow ? 12 : 18, Mobile ? 12 : Compact ? 12 : Narrow ? 13 : 16, Mobile ? 10 : Narrow ? 12 : 18, Mobile ? 12 : Compact ? 12 : Narrow ? 13 : 16), Child = grid }); }).ToArray();
        p.Children.Add(Space(Mobile ? V(Columns([1, 1], 9, statCards[0], statCards[1]), Space(Columns([1, 1], 9, statCards[2], statCards[3]), 9)) : Columns([1, 1, 1, 1], 15, statCards), bottom: Compact ? 15 : 20));
        var live = BuildLive(); var next = BuildNext(); var left = V(live, Space(next, Compact ? 13 : 18));
        var timer = V(BuildTimer(), Space(Between(H(6, I("monitor", 14), T("Target: Podium Screen", 10, Muted)), Link("Timer settings", "timers")), 16, 0, 0, 4));
        p.Children.Add(Space(Mobile ? V(left, Space(timer, 18)) : Columns([ActualWidth >= 1600 ? 1.7 : 1.55, 1], Gap, left, timer), bottom: Gap));
        var device = BuildDevices(); var obs = BuildObs(); var outputs = BuildOutputs();
        p.Children.Add(Space(Mobile ? V(device, Space(obs, 18), Space(outputs, 18)) : ActualWidth <= 1000 ? V(Columns([1, 1], 12, device, obs), Space(outputs, 12)) : Columns([1.1, .95, .95], Narrow ? 12 : 18, device, obs, outputs), bottom: Compact ? 15 : 18));
        p.Children.Add(Mobile ? V(BuildAlerts(), Space(BuildActivity(), 18)) : Columns([1, 1], 18, BuildAlerts(), BuildActivity()));
        var footerItems = new UIElement[] { H(8, new Ellipse { Width = 6, Height = 6, Fill = B(Success) }, T("Local operation ready · " + hall, 9, Muted)), T("Last synchronized 10:02:18 · All times EET (UTC+2)", 9, Muted), T("Technite AV Operations · Prototype", 9, Muted) };
        UIElement footer = Mobile ? Wrap(12, footerItems) : Spread(footerItems);
        p.Children.Add(Space(footer, 20));
        return p;
    }
    private Border BuildLive()
    {
        var ident = H(13, Avatar("AH", Compact ? 40 : 48, fontSize: Compact ? 14 : 17), V(T("Dr. Ahmed Hassan", Mobile ? 15 : Compact ? 16 : 18, Fg, 800), Space(T("Chief Innovation Officer · Nile Technologies", 11, Muted), 3)));
        var info = H(10, Pill("PPTX · v3", "teal", false), H(4, I("circle-check", 12, Success), T("Checksum verified", 10, Muted)), T("Session 01 · Opening keynotes", 10, Muted));
        var facts = Columns([1, 1, 1], Mobile ? 8 : 0, V(T("Started at", 10, Muted), Space(T("10:00:00 EET", Mobile ? 10 : 12, Fg, 700), 5)), V(T("Scheduled duration", 10, Muted), Space(T("20 minutes", Mobile ? 10 : 12, Fg, 700), 5)), V(T("Live device", 10, Muted), Space(H(4, I("laptop", 12), T("Podium Laptop", Mobile ? 10 : 12, Fg, 700)), 5)));
        var liveButton = Btn("Close presentation", "square", () => Dialog("Close live presentation?", "The active presentation will close on the podium. Confirm the speaker has finished before continuing."), "live");
        var remote = Btn("Remote assist", "headset", () => Nav("live-control"), "ghost"); remote.Padding = new(12, 0, 12, 0);
        var actions = Wrap(8, liveButton, Btn("Podium view", "external-link", () => Nav("live-control")), remote);
        var body = V(ident, Space(T("The Future of Digital Transformation in Egypt", 14, Fg, 700), Compact ? 13 : 17, 0, 10), info,
            Space(new Border { BorderThickness = new(0, 1, 0, 0), BorderBrush = B(Line), Padding = new(0, Compact ? 12 : 15, 0, 0), Child = facts }, Compact ? 15 : 20), Space(actions, Compact ? 14 : 20));
        var card = Card(V(PanelHeading("On stage now", "radio", Pill("LIVE", "live"), live: true), new Border { Padding = new(BodyPad, Compact ? 0 : BodyPad, BodyPad, Compact ? 15 : BodyPad), Child = body }), border: new(1, 2, 1, 1));
        // The CSS top border alone is live-colored; remaining sides retain the neutral token.
        ((Grid)card.Child).Children.Add(new Border { Height = 2, Background = B(Live), VerticalAlignment = VerticalAlignment.Top, CornerRadius = new(8, 8, 0, 0), IsHitTestVisible = false });
        return card;
    }
    private Border BuildNext()
    {
        var content = H(16, T("UP NEXT", 9, Muted, 700), Avatar("SM", 38, color: Muted, bg: "#EBF0F5", fontSize: 12), V(T("Sarah Mitchell", 12, Fg, 750), Space(T("Building Resilient, Future-Ready Organizations", 10, Muted), 4), Space(H(8, Pill("Prepared · v2", "teal"), H(4, I("circle-check", 12, Success), T("Podium synced", 9, Success))), 8)));
        var agenda = Btn("", "chevron-right", () => Nav("agenda"), "ghost"); agenda.Width = 36; agenda.Height = 36; AutomationProperties.SetName(agenda, "View agenda");
        var right = H(16, V(T("10:20", 12, Fg, 700), Space(T("25 min", 10, Muted), 4)), agenda);
        if (!Mobile) return Card(new Border { Padding = Compact ? new(17, 13, 17, 13) : new(20, 17, 20, 17), Child = Between(content, right) }, 7);
        var desc = T("Building Resilient, Future-Ready Organizations", 10, Muted); desc.TextWrapping = TextWrapping.Wrap;
        var synced = T("Podium synced", 9, Success); synced.TextWrapping = TextWrapping.Wrap;
        var status = Between(Pill("Prepared · v2", "teal"), H(4, I("circle-check", 12, Success), synced));
        var info = V(T("Sarah Mitchell", 12, Fg, 750), Space(desc, 4), Space(status, 8));
        var mobileGrid = new Grid(); for (int n = 0; n < 5; n++) { if (n > 0) mobileGrid.ColumnDefinitions.Add(new() { Width = new(10) }); mobileGrid.ColumnDefinitions.Add(new() { Width = n == 2 ? new GridLength(1, GridUnitType.Star) : GridLength.Auto }); }
        right.Children.Remove(agenda);
        UIElement[] children = [T("UP NEXT", 9, Muted, 700), Avatar("SM", 38, color: Muted, bg: "#EBF0F5", fontSize: 12), info, right, agenda];
        for (int n = 0; n < children.Length; n++) { ((FrameworkElement)children[n]).Margin = new(0); Grid.SetColumn(children[n], n * 2); mobileGrid.Children.Add(children[n]); }
        return Card(new Border { Padding = new(20, 17, 20, 17), Child = mobileGrid }, 7);
    }
    private Border BuildTimer()
    {
        var digit = T($"{seconds / 60:00}:{seconds % 60:00}", ActualWidth >= 1600 ? 72 : 62, SideText, 750, (ActualWidth >= 1600 ? 72 : 62) * 1.25); digit.HorizontalAlignment = HorizontalAlignment.Center; Typography.SetNumeralAlignment(digit, FontNumeralAlignment.Tabular);
        var label = T("REMAINING TIME", 10, SideMuted); label.HorizontalAlignment = HorizontalAlignment.Center;
        var track = new Grid { Height = 5, Background = B(SideAccent) }; track.ColumnDefinitions.Add(new() { Width = new(Math.Max(0, 1200 - seconds), GridUnitType.Star) }); track.ColumnDefinitions.Add(new() { Width = new(Math.Max(0, seconds), GridUnitType.Star) }); track.Children.Add(new Border { Background = B(Primary) });
        var controls = H(7, Btn("1 min", "minus", () => { seconds = Math.Max(0, seconds - 60); Rebuild(); }), Btn(paused ? "Resume" : "Pause", "pause", () => { paused = !paused; Rebuild(); }), Btn("1 min", "plus", () => { seconds += 60; Rebuild(); }), Btn("", "square", () => { paused = true; Rebuild(); }));
        foreach (Button b in controls.Children) { b.Background = B(SideAccent); b.BorderBrush = B(SideAccent); b.Tag = "timer"; foreach (var text in Descendants<TextBlock>(b.Content as DependencyObject)) text.Foreground = B(SideText); if (b.Content is StackPanel s && s.Children.Count > 0 && s.Children[0] is Viewbox vb) { var name = b == controls.Children[0] ? "minus" : b == controls.Children[1] ? "pause" : b == controls.Children[2] ? "plus" : "square"; s.Children.RemoveAt(0); s.Children.Insert(0, I(name, 16, SideText)); } }
        AutomationProperties.SetName(controls.Children[0], "Shorten timer by one minute"); AutomationProperties.SetName(controls.Children[1], "Pause timer"); AutomationProperties.SetName(controls.Children[2], "Extend timer by one minute"); AutomationProperties.SetName(controls.Children[3], "Stop live timer"); controls.HorizontalAlignment = HorizontalAlignment.Center;
        var body = V(Space(digit, 4), label, Space(track, 17, 0, 8), Between(T($"Elapsed {(1200 - seconds) / 60:00}:{(1200 - seconds) % 60:00}", 9, SideMuted), T("Duration 20:00", 9, SideMuted)), Space(controls, 16));
        return Card(V(PanelHeading("Live timer", "clock3", Pill(paused ? "Paused" : "Running", paused ? "warning" : "success"), timer: true), new Border { Padding = new(23, 12, 23, 18), Child = body }), bg: Timer, color: Timer);
    }
    private Border BuildDevices()
    {
        var p = V(PanelHeading("Device health", "monitor", Link("View all", "devices", 11), headingSize: 14));
        string[] names = ["Media Server", "Podium Laptop", "AV Control Laptop"], hosts = ["TECHNITE-MS01", "TECHNITE-PD01", "TECHNITE-AV01"], seen = ["Just now", "2 seconds ago", "4 seconds ago"];
        for (int i = 0; i < 3; i++) { var icon = I(i == 0 ? "monitor" : "laptop", 16); icon.VerticalAlignment = VerticalAlignment.Top; icon.Margin = new(0, 3, 0, 0); var status = Pill(online ? "Connected" : "Offline", fontSize: 11); status.VerticalAlignment = VerticalAlignment.Top; var content = Between(H(10, icon, V(T(names[i], 12, Fg, 750), Space(T(hosts[i] + " · v1.0.0", 10, Muted), Compact ? 3 : 5), Space(T((i == 2 ? "Verifying 1 file" : "Verified local files") + " · " + seen[i], 10, i == 2 ? Warning : Success), Compact ? 3 : 5))), status); p.Children.Add(new Border { Padding = new(Compact ? 16 : 18, Compact ? 11 : 14, Compact ? 16 : 18, Compact ? 11 : 14), Child = content, BorderBrush = B(Line), BorderThickness = new(0, 0, 0, i < 2 ? 1 : 0) }); }
        return Card(p);
    }
    private Border BuildObs()
    {
        var state = obsMonitor.Snapshot;
        var p = V(); string[] labels = ["OBS connection", "Program scene", "Preview scene", "Streaming", "Recording", "Last update (UTC)"];
        Func<AVSystem.Infrastructure.Obs.ObsSnapshot, string>[] values = [s => s.IsFresh ? "Connected" : "Unavailable / stale", s => s.Program ?? "Unknown", s => s.Preview ?? "Not available", s => s.Streaming?.ToString() ?? "Unknown", s => s.Recording?.ToString() ?? "Unknown", s => s.UpdatedAt?.ToString("HH:mm:ss") ?? "Never"];
        for (int i = 0; i < labels.Length; i++)
        {
            var value = values[i]; var text = T(value(state), 12, Fg, 600);
            obsOverviewUpdates.Add(next => { var content = value(next); if (text.Text != content) text.Text = content; });
            p.Children.Add(Space(Between(T(labels[i], 12, Muted), text), i == 0 ? 0 : 12));
        }
        p.Children.Add(Space(new Border { Padding = new(0, 12, 0, 0), BorderThickness = new(0, 1, 0, 0), BorderBrush = B(Line), Child = Between(T("Status monitoring only", 10, Muted), Link("Details", "outputs", 11)) }, 20));
        obsOverviewBadge = new Border { Child = ObsConnectionBadge() };
        return Card(V(PanelHeading("OBS status", "radio", obsOverviewBadge, headingSize: 14), new Border { Padding = new(BodyPad), Child = p }));
    }

    private StackPanel BuildObsOutputs()
    {
        // Keep field values (including masked, unsaved input) across monitoring refresh/navigation.
        if (obsSettingsView.Parent is Panel previousParent) previousParent.Children.Remove(obsSettingsView);
        else if (obsSettingsView.Parent is Border previousBorder) previousBorder.Child = null;
        var description = T("Read-only OBS visibility and physical monitor inventory. Production control remains in OBS Studio.", 12, Muted);
        description.TextWrapping = TextWrapping.Wrap;
        obsMonitoringHost = new Border { Child = BuildObsMonitoringPanels() };
        return V(T("OBS & Outputs", Mobile ? 21 : 25, Fg, 800), Space(description, 5),
            Space(new AVSystem.Desktop.Views.TimerSourcesView(vm!.TimerSources), 20), Space(new AVSystem.Desktop.Views.SpeakerSourcesView(vm.TimerSources, vm.Events), 20), Space(obsSettingsView, 20), Space(obsMonitoringHost, 22));
    }

    private Border ObsConnectionBadge() => Pill(obsMonitor.Snapshot.IsFresh ? "OBS connected" : "OBS unavailable / stale", obsMonitor.Snapshot.IsFresh ? "success" : "warning");

    private static string ObsFreshnessValue(AVSystem.Infrastructure.Obs.ObsSnapshot state)
    {
        var age = state.UpdatedAt is { } at ? $"{Math.Max(0, (DateTimeOffset.UtcNow - at).TotalSeconds):0}s since last successful snapshot" : "No successful snapshot";
        return (state.Connected ? state.IsFresh ? "Fresh · " : "Stale · " : "Disconnected · ") + age;
    }

    private StackPanel BuildObsMonitoringPanels()
    {
        var s = obsMonitor.Snapshot;
        obsPanelSnapshot = s;
        obsTextUpdates.Clear();
        static void Set(TextBlock text, string value) { if (text.Text != value) text.Text = value; }
        TextBlock Bound(Func<AVSystem.Infrastructure.Obs.ObsSnapshot, string> value, double size = 12, string color = Fg, int weight = 400)
        {
            var text = T(value(s), size, color, weight); text.TextWrapping = TextWrapping.Wrap;
            obsTextUpdates.Add(next => Set(text, value(next))); return text;
        }
        static string Bool(bool? value, string yes, string no) => value.HasValue ? value.Value ? yes : no : "Unknown";
        static string N(double? value, string unit = "") => value is { } number ? number.ToString("0.##", CultureInfo.InvariantCulture) + unit : "Unknown";
        TextBlock Copy(string value, double size = 12, string color = Fg, int weight = 400)
        { var text = T(value, size, color, weight); text.TextWrapping = TextWrapping.Wrap; return text; }
        Border Panel(string title, string icon, UIElement body, UIElement? badge = null) =>
            Card(V(PanelHeading(title, icon, badge ?? new Border()), new Border { Padding = new(BodyPad), Child = body }));
        StackPanel Fields(params (string Label, Func<AVSystem.Infrastructure.Obs.ObsSnapshot, string> Value)[] fields)
        {
            var panel = V();
            foreach (var (label, value) in fields)
            {
                var grid = new Grid(); grid.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star) }); grid.ColumnDefinitions.Add(new() { Width = new(1.3, GridUnitType.Star) });
                grid.Children.Add(Copy(label, 11, Muted)); var text = Bound(value, 11, Fg, 600); text.Margin = new(12, 0, 0, 0); Grid.SetColumn(text, 1); grid.Children.Add(text);
                if (label == "Freshness") obsFreshnessText = text;
                panel.Children.Add(Space(grid, panel.Children.Count == 0 ? 0 : 12));
            }
            return panel;
        }
        UIElement Table(string[] headers, Func<AVSystem.Infrastructure.Obs.ObsSnapshot, IEnumerable<string[]>> source)
        {
            var rows = source(s).ToArray();
            var cells = new List<TextBlock>();
            obsTextUpdates.Add(next => { var values = source(next).SelectMany(row => row).ToArray(); for (var i = 0; i < Math.Min(values.Length, cells.Count); i++) Set(cells[i], values[i]); });
            var grid = new Grid();
            for (var c = 0; c < headers.Length; c++) grid.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star) });
            var all = new[] { headers }.Concat(rows).ToArray();
            for (var r = 0; r < all.Length; r++)
            {
                grid.RowDefinitions.Add(new() { Height = GridLength.Auto });
                for (var c = 0; c < headers.Length; c++)
                {
                    var cell = new Border { Padding = new(8, 10, 8, 10), Background = r == 0 ? B(Bg) : Brushes.Transparent, BorderBrush = B(Line), BorderThickness = new(0, 0, 0, 1), Child = Copy(all[r][c], 11, r == 0 ? Muted : Fg, r == 0 ? 650 : 400) };
                    if (r > 0) cells.Add((TextBlock)cell.Child);
                    Grid.SetColumn(cell, c); Grid.SetRow(cell, r); grid.Children.Add(cell);
                }
            }
            return rows.Length == 0 ? V(grid, Space(Copy(s.Connected ? "No entries reported. Check monitoring notices for unsupported requests." : "Unknown — OBS is disconnected.", 11, Muted), 12)) : grid;
        }
        var page = V();
        var connection = Panel("OBS connection", "radio", Fields(
            ("OBS version", s => s.ObsVersion ?? "Unknown"), ("WebSocket version", s => s.WebSocketVersion ?? "Unknown"),
            ("Authentication", s => s.Connected ? s.Authenticated ? "Authenticated" : "Server authentication disabled" : "Not established"),
            ("RPC version", s => s.RpcVersion?.ToString() ?? "Unknown"),
            ("Last successful update", s => s.UpdatedAt?.ToString("yyyy-MM-dd HH:mm:ss 'UTC'") ?? "Never"),
            ("Freshness", s => ObsFreshnessValue(s)),
            ("Connection details", s => s.Message)), Pill(s.Connected ? s.IsFresh ? "Connected" : "Stale" : "Disconnected", s.IsFresh ? "success" : "warning"));
        var program = Panel("Program state", "monitor", V(
            new Border { Background = B(Sidebar), CornerRadius = new(6), Padding = new(20), Child = V(Copy("PROGRAM", 10, SideMuted, 700), Space(Bound(s => s.Program ?? "Unknown", 22, SideText, 750), 10), Space(Copy("State monitoring only · no video preview", 11, SideMuted), 10)) },
            Space(Fields(("Preview scene", s => s.Preview ?? (s.StudioMode == false ? "Not available — Studio Mode off" : "Unknown")),
                ("Studio Mode", s => Bool(s.StudioMode, "Enabled", "Disabled")),
                ("Streaming", s => Bool(s.Streaming, "Active", "Inactive")), ("Recording", s => Bool(s.Recording, "Active", "Inactive")),
                ("Recording paused", s => Bool(s.RecordingPaused, "Yes", "No"))), 18)));
        page.Children.Add(Mobile || ActualWidth < 1100 ? V(connection, Space(program, 18)) : Columns([1, 1], 18, connection, program));
        page.Children.Add(Space(Panel("OBS performance", "activity", Fields(
            ("CPU / memory", s => $"{N(s.Statistics?.CpuPercent, "%")} / {N(s.Statistics?.MemoryMb, " MB")}"),
            ("Active FPS / render time", s => $"{N(s.Statistics?.Fps)} / {N(s.Statistics?.RenderMs, " ms")}"),
            ("Render skipped / total frames", s => $"{N(s.Statistics?.RenderSkipped)} / {N(s.Statistics?.RenderTotal)}"),
            ("Output skipped / total frames", s => $"{N(s.Statistics?.OutputSkipped)} / {N(s.Statistics?.OutputTotal)}"),
            ("Available recording disk", s => N(s.Statistics?.DiskMb, " MB")))), 18));
        page.Children.Add(Space(Panel("Scene inventory", "list-ordered", Table(["Scene", "Program", "Preview"], s => s.Scenes.Select(x => new[] { x, x == s.Program ? "Current" : "—", x == s.Preview ? "Current" : "—" }))), 18));
        page.Children.Add(Space(Panel("Sources & visibility", "files", V(Copy("Visibility is the enabled flag of each scene/group item, not proof of audience routing or on-air pixels.", 11, Muted), Space(Table(["Scene / group", "Source", "Kind / item ID", "Visible"], s => s.Sources.Select(x => new[] { x.Scene, x.Name, $"{x.Kind ?? "Unknown"} / {x.ItemId?.ToString() ?? "?"}", Bool(x.Visible, "Enabled", "Hidden") })), 10))), 18));
        page.Children.Add(Space(Panel("Input inventory & audio", "volume-2", V(Copy("Volume and mute are observed settings, not a signal-level meter. Non-audio inputs have no audio status.", 11, Muted), Space(Table(["Input / kind", "Audio status", "Mute", "Volume"], s => s.Inputs.Select(x => new[] { x.Name + " · " + x.Kind, x.AudioStatus, Bool(x.Muted, "Muted", "Unmuted"), x.VolumeMultiplier == 0 ? "−∞ dB (0%)" : N(x.VolumeDb, " dB") + (x.VolumeMultiplier is { } mul ? $" ({mul * 100:0.#}%)" : "") })), 10))), 18));
        page.Children.Add(Space(Panel("Available physical monitors", "tv", V(Table(["Monitor", "Index", "Resolution"], s => s.Monitors.Select(x => new[] { x.Name, x.Index?.ToString() ?? "Unknown", x.Width is not null && x.Height is not null ? $"{x.Width} × {x.Height}" : "Unknown" })), Space(Copy("Detected by OBS. Physical presence does not establish Main, Chairperson or Podium output assignments or health; those mappings remain unknown.", 11, Muted), 12))), 18));
        page.Children.Add(Space(Panel("Runtime capabilities", "shield-check", V(Copy(s.Connected ? $"{s.Capabilities.Count} server-supported requests. AV System uses only its fixed monitoring allowlist." : "Unknown — connect to OBS to discover supported requests.", 11, Muted), Space(Copy(string.Join(" · ", s.Capabilities.Order(StringComparer.Ordinal)), 11), 12))), 18));
        page.Children.Add(Space(Panel("Monitoring notices", "triangle-alert", Bound(s => s.Issues.Count == 0 ? s.Connected ? "No monitoring request errors reported." : s.Message : string.Join("\n", s.Issues), 11, s.Issues.Count == 0 && s.Connected ? Muted : Warning)), 18));
        page.Children.Add(Space(Copy("State changes arrive through OBS events; performance refreshes every 5 seconds and inventory reconciles every 60 seconds. No scene, source, audio, streaming, recording or production-output commands are available here.", 11, Muted), 16));
        return page;
    }
    private Border BuildOutputs()
    {
        var p = V(); string[] names = ["Main Screen", "Chairperson Screen", "Podium Screen"];
        for (int i = 0; i < 3; i++) p.Children.Add(new Border { Padding = new(0, 12, 0, 12), BorderBrush = B(Line), BorderThickness = new(0, 0, 0, i < 2 ? 1 : 0), Child = Between(H(7, I("monitor", 14), T(names[i], 12)), Pill(i == 1 ? "Unknown" : "Healthy", i == 1 ? "warning" : "success", fontSize: 11)) });
        p.Children.Add(Space(T("Logical screen assignments · " + hall, 10, Muted), 20));
        var more = Btn("", "ellipsis", () => Nav("outputs"), "ghost"); more.Width = 20; more.Height = 20; AutomationProperties.SetName(more, "Output details");
        return Card(V(PanelHeading("Logical outputs", "tv", more, headingSize: 14), new Border { Padding = new(BodyPad), Child = p }));
    }
    private Border BuildAlerts()
    {
        var p = V(PanelHeading("Active alerts", "triangle-alert", Pill("2 attention required", "warning", false, 11), headingSize: 14));
        string[] titles = ["Presentation synchronization failed", "New agenda changes detected"], details = ["Omar El-Sayed · Checksum mismatch on AV Control Laptop", "2 updates awaiting review · Official agenda snapshot"];
        for (int i = 0; i < 2; i++) { int row = i; var icon = I(i == 0 ? "triangle-alert" : "calendar-days", 16, i == 0 ? "#D03739" : Warning); icon.VerticalAlignment = VerticalAlignment.Top; icon.Margin = new(0, 2, 0, 0); var time = T(i == 0 ? "10:05" : "10:03", 10, Muted); time.VerticalAlignment = VerticalAlignment.Top; var content = Between(H(11, icon, V(T(titles[i], 12, Fg, 750), Space(T(details[i], 11, Muted), 4))), time); var b = Btn(titles[i], click: () => Nav(row == 0 ? "synchronization" : "agenda"), kind: "ghost"); b.Content = content; b.HorizontalContentAlignment = HorizontalAlignment.Stretch; b.Height = double.NaN; b.Padding = new(18, 13, 18, 13); p.Children.Add(b); if (i == 0) p.Children.Add(Rule()); }
        return Card(p);
    }
    private Border BuildActivity()
    {
        var p = V(PanelHeading("Recent activity", "clock3", Link("View audit log", "audit", 11), headingSize: 14));
        string[] descriptions = ["Mohamed Ali started presentation live · Dr. Ahmed Hassan · v3", "Mohamed Ali prepared next presentation · Sarah Mitchell · v2", "System synchronization completed · Podium Laptop · 24 files"], times = ["10:00:00", "09:58:42", "09:55:18"];
        for (int i = 0; i < 3; i++) { var text = T("", 11, Fg, line: 17.6); var actor = i == 2 ? "System" : "Mohamed Ali"; text.Inlines.Add(new Run(actor) { FontFamily = Font(700) }); var rest = descriptions[i][actor.Length..]; var split = rest.IndexOf(" · ", StringComparison.Ordinal); text.Inlines.Add(new Run(split < 0 ? rest : rest[..split])); if (split >= 0) text.Inlines.Add(new Run(rest[split..]) { Foreground = B(Muted) }); var dot = new Ellipse { Width = 7, Height = 7, Fill = B(Primary), VerticalAlignment = VerticalAlignment.Top, Margin = new(0, 5, 0, 0) }; p.Children.Add(new Border { Padding = new(18, 12, 18, 12), Child = H(12, dot, V(text, T(times[i] + " · Media Server", 10, Muted, line: 15))) }); }
        return Card(p);
    }
    private static IEnumerable<T> Descendants<T>(DependencyObject? root) where T : DependencyObject
    { if (root == null) yield break; if (root is T value) yield return value; foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>()) foreach (var item in Descendants<T>(child)) yield return item; }

    private sealed class TrackingLabel(string text, FontFamily family, Brush brush) : FrameworkElement
    {
        private FormattedText Letter(char c) => new(c.ToString(), CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(family, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal), 9, brush, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        protected override Size MeasureOverride(Size availableSize) => new(text.Sum(c => Letter(c).WidthIncludingTrailingWhitespace) + 1.4 * Math.Max(0, text.Length - 1), 13.5);
        protected override void OnRender(DrawingContext dc) { double x = 0; foreach (var c in text) { var t = Letter(c); dc.DrawText(t, new Point(x, (13.5 - t.Height) / 2)); x += t.WidthIncludingTrailingWhitespace + 1.4; } }
    }
    // CSS .avatar is 48px even inside the navbar's smaller icon button. Draw the same overflow
    // without WPF's automatic layout clip on an oversized child control.
    private sealed class OverflowAvatar : FrameworkElement
    {
        public string Initials { get; init; } = "?";
        protected override void OnRender(DrawingContext dc)
        {
            var center = new Point(ActualWidth / 2, ActualHeight / 2); dc.DrawEllipse(B(Accent), null, center, 24, 24);
            var text = new FormattedText(Initials, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(Font(750), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal), 17, B(Primary), VisualTreeHelper.GetDpi(this).PixelsPerDip);
            dc.DrawText(text, new Point(center.X - text.Width / 2, center.Y - text.Height / 2));
        }
    }
}
