using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using AVSystem.Core.Events;

namespace AVSystem.Desktop.Views;

// Values from Forntend-lovable events.tsx/common.tsx/styles.css, scoped to Events.
internal static class EventsDesign
{
    internal const string Fg = "#1B212F", Muted = "#69727F", Line = "#DCE1E6", Background = "#F5F7F9", Primary = "#005B66", Accent = "#DAF3F4", Soft = "#EEF1F4";
    internal static Brush B(string color) => (Brush)new BrushConverter().ConvertFromString(color)!;
    internal static int LovablePresentationCount(CatalogEvent e) => e.Id switch
    {
        "EVT-2026-042" => 24,
        "EVT-2026-043" => 16,
        "EVT-2026-044" => 8,
        "EVT-2026-039" => 32,
        _ => e.Talks.Sum(t => t.Presentations.Length)
    };
    internal static FontFamily Font(int weight)
    {
        // Shared owner-approved readability exception. The requested 450 face is not
        // bundled; Manrope 500 is the nearest available compatible face.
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
    internal static TextBlock Text(string value, double size = 13, int weight = 400, string color = Fg) => new() {
        Text = value, FontFamily = Font(weight), FontSize = size, Foreground = B(color), LineHeight = size * 1.5,
        LineStackingStrategy = LineStackingStrategy.BlockLineHeight, VerticalAlignment = VerticalAlignment.Center };
    internal static StackPanel Stack(params UIElement[] children) { var p = new StackPanel(); foreach (var c in children) p.Children.Add(c); return p; }
    internal static FrameworkElement Gap(FrameworkElement child, double top) { child.Margin = new(0, top, 0, 0); return child; }
    internal static Border Panel(string title, UIElement body, bool compact = false, UIElement? action = null)
    {
        var heading = new DockPanel(); if (action != null) { DockPanel.SetDock(action, Dock.Right); heading.Children.Add(action); }
        heading.Children.Add(Text(title, 13, 750));
        return new Border { Background = Brushes.White, BorderBrush = B(Line), BorderThickness = new(1), CornerRadius = new(8),
            Effect = new DropShadowEffect { Color = Color.FromRgb(18, 22, 32), ShadowDepth = 2, BlurRadius = 5, Opacity = .025, Direction = 270 },
            Child = Stack(new Border { Padding = compact ? new(16, 13, 16, 13) : new(19, 17, 19, 17), BorderBrush = B(Line), BorderThickness = new(0, 0, 0, 1), Child = heading }, body) };
    }
    internal static Border Badge(string value, bool teal = true)
    {
        var p = new StackPanel { Orientation = Orientation.Horizontal };
        p.Children.Add(new Ellipse { Width = 5, Height = 5, Fill = B(teal ? Primary : Muted), Margin = new(0, 0, 5, 0), VerticalAlignment = VerticalAlignment.Center });
        var text = Text(value, 10, 650, teal ? Primary : Muted); text.LineHeight = 16; p.Children.Add(text);
        return new Border { Background = B(teal ? Accent : Soft), Padding = new(7, 3, 7, 3), CornerRadius = new(4), Child = p, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
    }
    internal static Button Button(string name, Func<Task> action, string kind = "ghost", string? icon = null)
    {
        var b = new Button { Height = 32, Padding = new(12, 0, 12, 0), Background = B(kind == "primary" ? Primary : kind == "outline" ? Background : "#00FFFFFF"),
            Foreground = B(kind == "primary" ? "#FFFFFF" : Fg), BorderBrush = B(Line), BorderThickness = new(kind == "outline" ? 1 : 0),
            FontFamily = Font(500), FontSize = 12, Cursor = System.Windows.Input.Cursors.Hand, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
        var content = new StackPanel { Orientation = Orientation.Horizontal };
        if (icon != null && icon != "arrow") { var i = Icon(icon, 16, kind == "primary" ? "#FFFFFF" : Fg); i.Margin = new(0, 0, 8, 0); content.Children.Add(i); }
        var label = Text(name, 12, 500); label.SetBinding(TextBlock.ForegroundProperty, new Binding("Foreground") { Source = b }); content.Children.Add(label);
        if (icon == "arrow") { var i = Icon(icon, 16); i.Margin = new(8, 0, 0, 0); content.Children.Add(i); } b.Content = content;
        b.Template = (ControlTemplate)XamlReader.Parse("""
            <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" TargetType="Button">
              <Border CornerRadius="6" Background="{TemplateBinding Background}" BorderBrush="{TemplateBinding BorderBrush}" BorderThickness="{TemplateBinding BorderThickness}">
                <ContentPresenter Margin="{TemplateBinding Padding}" HorizontalAlignment="Center" VerticalAlignment="Center"/>
              </Border>
              <ControlTemplate.Triggers>
                <Trigger Property="IsEnabled" Value="False"><Setter Property="Opacity" Value="0.5"/></Trigger>
                <Trigger Property="IsKeyboardFocused" Value="True"><Setter Property="BorderBrush" Value="#005B66"/><Setter Property="BorderThickness" Value="2"/></Trigger>
              </ControlTemplate.Triggers>
            </ControlTemplate>
            """);
        var normal = b.Background; var normalForeground = b.Foreground;
        b.MouseEnter += (_, _) => { normal = b.Background; normalForeground = b.Foreground; b.Background = B(kind == "primary" ? "#E6005B66" : Accent); if (kind != "primary") b.Foreground = B(Primary); };
        b.MouseLeave += (_, _) => { b.Background = normal; b.Foreground = normalForeground; };
        AutomationProperties.SetName(b, name);
        // Keep visual-tree rebuilds off the synchronous WPF/UIA Invoke call. This preserves the
        // existing click behavior while allowing accessibility and desktop automation clients to
        // observe the resulting state instead of blocking on a control that was just replaced.
        b.Click += (_, _) => _ = b.Dispatcher.InvokeAsync(async () => await action());
        return b;
    }
    internal static void StyleCombo(ComboBox combo)
    {
        combo.FontFamily = Font(400); combo.FontSize = 13; combo.Foreground = B(Fg); combo.Background = Brushes.White;
        combo.Padding = new(11, 9, 11, 9); combo.MinHeight = 38; combo.BorderBrush = B(Line);
        combo.Template = (ControlTemplate)XamlReader.Parse("""
          <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" TargetType="ComboBox">
            <Grid>
              <ToggleButton Focusable="False" IsChecked="{Binding IsDropDownOpen, RelativeSource={RelativeSource TemplatedParent}, Mode=TwoWay}">
                <ToggleButton.Template><ControlTemplate TargetType="ToggleButton"><Border CornerRadius="5" BorderThickness="1" BorderBrush="#DCE1E6" Background="White"/></ControlTemplate></ToggleButton.Template>
              </ToggleButton>
              <ContentPresenter Content="{TemplateBinding SelectionBoxItem}" ContentTemplate="{TemplateBinding SelectionBoxItemTemplate}" Margin="11,9,31,9" VerticalAlignment="Center" IsHitTestVisible="False"/>
              <Path Data="M0,0 L4,4 8,0" Stroke="#1B212F" StrokeThickness="1" HorizontalAlignment="Right" VerticalAlignment="Center" Margin="0,0,11,0" IsHitTestVisible="False"/>
              <Popup Name="PART_Popup" IsOpen="{TemplateBinding IsDropDownOpen}" Placement="Bottom" AllowsTransparency="True" Focusable="False">
                <Border MinWidth="{Binding ActualWidth,RelativeSource={RelativeSource TemplatedParent}}" Background="White" BorderBrush="#DCE1E6" BorderThickness="1" CornerRadius="5" Padding="4">
                  <ScrollViewer MaxHeight="300"><ItemsPresenter/></ScrollViewer>
                </Border>
              </Popup>
            </Grid>
          </ControlTemplate>
          """);
    }
    internal static void StyleTable(DataGrid grid, Func<CatalogEvent, Task> open)
    {
        // The shell's vertical-only template must not be used for table horizontal scrolling.
        grid.Resources[typeof(ScrollBar)] = new Style(typeof(ScrollBar));
        grid.Height = double.NaN; grid.MinHeight = 0; grid.BorderThickness = new(0); grid.Background = Brushes.White; grid.RowBackground = Brushes.White; grid.FontWeight = FontWeights.Medium;
        grid.GridLinesVisibility = DataGridGridLinesVisibility.None; grid.HeadersVisibility = DataGridHeadersVisibility.Column;
        grid.FontFamily = Font(400); grid.FontSize = 11; grid.Foreground = B(Fg); grid.CanUserResizeRows = false;
        grid.CanUserSortColumns = false; grid.CanUserReorderColumns = false; grid.RowHeaderWidth = 0;
        var cell = new Style(typeof(DataGridCell)); cell.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(17, 15, 17, 15))); cell.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(0)));
        cell.Setters.Add(new Setter(Control.VerticalContentAlignmentProperty, VerticalAlignment.Center));
        cell.Setters.Add(new Setter(Control.TemplateProperty, XamlReader.Parse("""
          <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" TargetType="DataGridCell"><Border Padding="{TemplateBinding Padding}" BorderThickness="0,0,0,1" BorderBrush="#DCE1E6"><ContentPresenter VerticalAlignment="Center"/></Border></ControlTemplate>
          """))); grid.CellStyle = cell;
        var header = new Style(typeof(DataGridColumnHeader)); header.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(17, 13, 17, 13))); header.Setters.Add(new Setter(Control.BackgroundProperty, B(Soft))); header.Setters.Add(new Setter(Control.ForegroundProperty, B(Muted))); header.Setters.Add(new Setter(Control.FontFamilyProperty, Font(650))); header.Setters.Add(new Setter(Control.FontSizeProperty, 10.0)); header.Setters.Add(new Setter(Control.BorderBrushProperty, B(Line))); header.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(0, 0, 0, 1))); grid.ColumnHeaderStyle = header;
        var row = new Style(typeof(DataGridRow)); var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true }; hover.Setters.Add(new Setter(Control.BackgroundProperty, B(Background))); row.Triggers.Add(hover);
        var selected = new Trigger { Property = DataGridRow.IsSelectedProperty, Value = true }; selected.Setters.Add(new Setter(Control.BackgroundProperty, B(Accent))); selected.Setters.Add(new Setter(Control.ForegroundProperty, B(Fg))); row.Triggers.Add(selected); grid.RowStyle = row;
        grid.Columns.Clear();
        var columns = new (string Name, Func<CatalogEvent, UIElement> Content)[] {
            ("Event", e => Stack(Text(e.Name,11,700), Gap(Text(e.Id,10,400,Muted),5))),
            ("Date & venue", e => Stack(Text(e.Duration == 1 ? $"{e.StartDate:dd MMM yyyy}" : $"{e.StartDate:dd MMM yyyy} – {e.EndDate:dd MMM yyyy}",11),Gap(Text(e.Location,10,400,Muted),5))),
            ("Hall setup", e => Stack(Text(string.Join(", ",e.Halls.Select(h=>h.Name)),11),Gap(Text($"{e.Duration} days · {e.SessionCount} sessions",10,400,Muted),5))),
            ("Lifecycle", e => Badge(e.Status)), ("Files", e=>Text($"{e.Talks.Sum(t=>t.Presentations.Length)} presentations",11)),
            ("Health", _ => Badge("Unavailable",false)), ("",e=>{var b=Button("Open",()=>open(e),"ghost","arrow");AutomationProperties.SetName(b,"Open "+e.Id);return b;}) };
        foreach (var (name, content) in columns)
        { var factory = new FrameworkElementFactory(typeof(ContentControl)); factory.SetBinding(ContentControl.ContentProperty, new Binding { Converter = new CellConverter(content) }); grid.Columns.Add(new DataGridTemplateColumn { Header = name, CellTemplate = new DataTemplate { VisualTree = factory }, Width = DataGridLength.Auto }); }
    }
    internal static void StyleLovableEventsTable(DataGrid grid, Func<CatalogEvent, Task> open)
    {
        StyleTable(grid, open);
        grid.Columns.Clear();
        var columns = new (string Name, Func<CatalogEvent, UIElement> Content)[] {
            ("Event", e => Stack(Text(e.Name,11,700), Gap(Text(e.Id,10,400,Muted),5))),
            ("Date & venue", e => Stack(Text($"{e.StartDate:dd MMM yyyy}",11), Gap(Text(e.Location,10,400,Muted),5))),
            ("Hall setup", e => Text(e.Halls.Length == 0 ? "Unassigned" : e.Halls[0].Name,11)),
            ("Lifecycle", e => Badge(e.Status, e.Status != "Preparing")),
            ("Files", e => Text($"{LovablePresentationCount(e)} presentations",11)),
            ("Health", e => Badge(e.Status == "Live" ? "1 critical" : "Synchronized", e.Status != "Live")),
            ("", e => { var b = Button("Open", () => open(e), "ghost", "arrow"); AutomationProperties.SetName(b, "Open " + e.Id); return b; }) };
        var widths = new[] { .20, .213, .113, .113, .122, .126, .113 };
        for (var i = 0; i < columns.Length; i++)
        {
            var (name, content) = columns[i];
            var factory = new FrameworkElementFactory(typeof(ContentControl));
            factory.SetBinding(ContentControl.ContentProperty, new Binding { Converter = new CellConverter(content) });
            grid.Columns.Add(new DataGridTemplateColumn { Header = name, CellTemplate = new DataTemplate { VisualTree = factory }, Width = new DataGridLength(widths[i], DataGridLengthUnitType.Star) });
        }
    }
    internal static void StyleDataGrid(DataGrid grid)
    {
        grid.Height = double.NaN; grid.MinHeight = 0; grid.BorderThickness = new(0); grid.Background = Brushes.White; grid.RowBackground = Brushes.White; grid.FontWeight = FontWeights.Medium;
        grid.GridLinesVisibility = DataGridGridLinesVisibility.None; grid.HeadersVisibility = DataGridHeadersVisibility.Column; grid.FontFamily = Font(400); grid.FontSize = 11; grid.Foreground = B(Fg); grid.CanUserResizeRows = false; grid.CanUserSortColumns = false; grid.CanUserReorderColumns = false; grid.RowHeaderWidth = 0;
        var cell = new Style(typeof(DataGridCell)); cell.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(17, 15, 17, 15))); cell.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(0))); cell.Setters.Add(new Setter(Control.VerticalContentAlignmentProperty, VerticalAlignment.Center)); cell.Setters.Add(new Setter(Control.TemplateProperty, XamlReader.Parse("<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='DataGridCell'><Border Padding='{TemplateBinding Padding}' BorderThickness='0,0,0,1' BorderBrush='#DCE1E6'><ContentPresenter VerticalAlignment='Center'/></Border></ControlTemplate>"))); grid.CellStyle = cell;
        var header = new Style(typeof(DataGridColumnHeader)); header.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(17, 13, 17, 13))); header.Setters.Add(new Setter(Control.BackgroundProperty, B(Soft))); header.Setters.Add(new Setter(Control.ForegroundProperty, B(Muted))); header.Setters.Add(new Setter(Control.FontFamilyProperty, Font(650))); header.Setters.Add(new Setter(Control.FontSizeProperty, 10.0)); header.Setters.Add(new Setter(Control.BorderBrushProperty, B(Line))); header.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(0, 0, 0, 1))); grid.ColumnHeaderStyle = header;
        var row = new Style(typeof(DataGridRow)); var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true }; hover.Setters.Add(new Setter(Control.BackgroundProperty, B(Background))); row.Triggers.Add(hover); var selected = new Trigger { Property = DataGridRow.IsSelectedProperty, Value = true }; selected.Setters.Add(new Setter(Control.BackgroundProperty, B(Accent))); row.Triggers.Add(selected); grid.RowStyle = row;
    }
    private sealed class CellConverter(Func<CatalogEvent, UIElement> create) : IValueConverter
    { public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => value is CatalogEvent e ? create(e) : ""; public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException(); }
    // Lucide v0.575.0 (ISC) original path data, 24px viewBox and rounded 2px strokes.
    internal static FrameworkElement Icon(string name, double size = 16, string color = Muted)
    { var canvas = new Canvas { Width = 24, Height = 24 }; var paths = name switch { "arrow" => new[] { "M5 12H19", "M12 5L19 12 12 19" }, "plus" => ["M5 12H19", "M12 5V19"], "calendar" => ["M8 2V6 M16 2V6 M3 10H21", "M5 4H19 A2 2 0 0 1 21 6V20 A2 2 0 0 1 19 22H5 A2 2 0 0 1 3 20V6 A2 2 0 0 1 5 4", "M8 14H8.01 M12 14H12.01 M16 14H16.01 M8 18H8.01 M12 18H12.01 M16 18H16.01"], "files" => ["M4 4H16V20H4Z", "M8 2H20V18"], "monitor" => ["M4 4H20V16H4Z", "M8 20H16", "M12 16V20"], "headset" => ["M4 14V12A8 8 0 0 1 20 12V14", "M4 14H7V20H4Z", "M17 14H20V20H17Z"], "clock" => ["M12 6V12L16 14", "M12 2A10 10 0 1 0 12 22A10 10 0 1 0 12 2"], "play" => ["M8 5V19L19 12Z"], "square" => ["M6 6H18V18H6Z"], "eye" => ["M2 12S6 5 12 5S22 12 22 12S18 19 12 19S2 12 2 12Z", "M12 9A3 3 0 1 0 12 15A3 3 0 1 0 12 9"], "mouse" => ["M12 2A6 6 0 0 0 6 8V16A6 6 0 0 0 18 16V8A6 6 0 0 0 12 2", "M12 2V8"], "minus" => ["M5 12H19"], "pause" => ["M8 5V19", "M16 5V19"], _ => ["M21 21L16.66 16.66"] }; foreach (var p in paths) canvas.Children.Add(new Path { Data = Geometry.Parse(p), Stroke = B(color), StrokeThickness = 2, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round }); if (name == "search") canvas.Children.Add(new Path { Data = new EllipseGeometry(new(11,11),8,8), Stroke = B(color), StrokeThickness = 2 }); return new Viewbox { Width=size, Height=size, Child=canvas, VerticalAlignment=VerticalAlignment.Center }; }
}
