using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using AVSystem.Core.Events;

namespace AVSystem.Desktop.Views;

// Dedicated Lovable-derived Live Control surface. Demo data and capabilities are supplied
// by DemoConferenceWorkspace; the visual construction remains independent of the provider.
public sealed class LiveControlView : StackPanel
{
    private readonly DemoConferenceWorkspace model;
    private string liveState = "Live";
    private bool viewing;
    private bool consent;
    private int remainingSeconds = 754;
    private bool loaded;

    public LiveControlView(DemoConferenceWorkspace model)
    {
        this.model = model;
        Margin = new(0, 0, 0, 20);
        Loaded += async (_, _) => { if (!loaded) { loaded = true; await model.LoadAsync(); } Render(); };
    }

    private void Render()
    {
        Children.Clear();
        if (model.Catalog is null) { Children.Add(EventsDesign.Text("Loading demo workspace…", 16, 700)); return; }
        var head = new DockPanel { LastChildFill = false };
        var action = LiveStatus($"{liveState} · {CurrentSpeakerName()}", "live");
        DockPanel.SetDock(action, Dock.Right); head.Children.Add(action);
        head.Children.Add(EventsDesign.Stack(
            EventsDesign.Text("Live Control", 25, 800),
            EventsDesign.Gap(EventsDesign.Text("Prepare safely, promote deliberately, and supervise podium operation.", 12, 400, EventsDesign.Muted), 5)));
        Children.Add(head);
        Children.Add(EventsDesign.Gap(BuildControlGrid(), 18));
    }

    private Grid BuildControlGrid()
    {
        var current = model.CurrentLectures.FirstOrDefault();
        var grid = new Grid { Margin = new(0, 0, 0, 18) };
        grid.ColumnDefinitions.Add(new() { Width = new(1.55, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new() { Width = new(18) });
        grid.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star), MinWidth = 285 });
        grid.RowDefinitions.Add(new() { Height = GridLength.Auto, MinHeight = 381 });
        grid.RowDefinitions.Add(new() { Height = GridLength.Auto });

        AddGridChild(grid, PresentationControl(current), 0, 0);
        AddGridChild(grid, LiveTimer(), 0, 2);
        AddGridChild(grid, PodiumView(current), 1, 0, 18);
        AddGridChild(grid, RemoteAssistance(), 1, 2, 18);
        grid.Loaded += (_, _) => ApplyResponsiveLayout(grid);
        grid.SizeChanged += (_, _) => ApplyResponsiveLayout(grid);
        return grid;
    }

    private static void AddGridChild(Grid grid, UIElement child, int row, int column, double top = 0)
    {
        Grid.SetRow(child, row); Grid.SetColumn(child, column);
        if (child is FrameworkElement element) element.Margin = new(0, top, 0, 0);
        grid.Children.Add(child);
    }

    private static void ApplyResponsiveLayout(Grid grid)
    {
        var windowWidth = Window.GetWindow(grid)?.ActualWidth ?? 1366;
        var wide = windowWidth >= 1600;
        var gap = wide ? 18d : 15d;
        grid.ColumnDefinitions[0].Width = new GridLength(wide ? 1.7 : 1.55, GridUnitType.Star);
        grid.ColumnDefinitions[1].Width = new GridLength(gap);
        grid.RowDefinitions[0].MinHeight = wide ? 399 : 381;
        if (grid.Children.Count >= 4)
        {
            if (grid.Children[2] is FrameworkElement left) left.Margin = new(0, gap, 0, 0);
            if (grid.Children[3] is FrameworkElement right) right.Margin = new(0, gap, 0, 0);
        }
        foreach (var panel in grid.Children.OfType<Border>())
            if (panel.Tag is Border heading) heading.Padding = wide ? new(19, 17, 19, 17) : new(16, 13, 16, 13);
        foreach (var body in FindVisualChildren<Border>(grid).Where(x => x.Tag is "timer-body" or "panel-body"))
            body.Padding = body.Tag is "timer-body" ? new(23, 12, 23, 18) : new Thickness(wide ? 23 : 20);
        foreach (var element in FindVisualChildren<FrameworkElement>(grid))
        {
            if (element.Tag is string tag && tag == "live-timer-digits" && element is TextBlock digits)
            {
                digits.FontSize = wide ? 72 : 62;
                digits.LineHeight = wide ? 90 : 77.5;
            }
            if (element.Tag is string previewTag && previewTag == "podium-preview")
            {
                var height = element.ActualWidth * 9 / 16;
                if (height > 0 && Math.Abs(element.Height - height) > 0.5) element.Height = height;
            }
        }
    }

    private static IEnumerable<T> FindVisualChildren<T>(DependencyObject root) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T match) yield return match;
            foreach (var nested in FindVisualChildren<T>(child)) yield return nested;
        }
    }

    private UIElement PresentationControl(CatalogTalk? current)
    {
        var referenceTimes = new[] { "10:00", "10:20", "10:45", "11:05", "11:35" };
        var selector = new ComboBox { ItemsSource = model.CurrentLectures.Select((x, i) => $"{model.Catalog!.Speakers.FirstOrDefault(s => s.Id == x.SpeakerId)?.Name ?? "Unknown"} · {referenceTimes.ElementAtOrDefault(i) ?? x.Start.ToString("HH:mm")}"), SelectedIndex = 0, IsEnabled = liveState != "Live" };
        EventsDesign.StyleCombo(selector); AutomationProperties.SetName(selector, "Selected speaker");
        var title = EventsDesign.Text(current?.Title ?? "No lecture selected", 14, 700); title.Margin = new(0, 13, 0, 10);
        var badges = new WrapPanel { Margin = new(0, 0, 0, 20) };
        AddWrapItem(badges, LiveStatus("Default v3", "teal"), 12);
        AddWrapItem(badges, LiveStatus(current is null ? "Missing" : "Available", current is null ? "critical" : "success"), 12);
        AddWrapItem(badges, LiveStatus(liveState, "live"), 0);
        var actions = new WrapPanel();
        var prepare = EventsDesign.Button("Prepare presentation", () => { liveState = "Prepared"; Render(); return Task.CompletedTask; }, "outline", "files"); prepare.IsEnabled = liveState == "Closed";
        var start = LiveActionButton("Start live", () => { liveState = "Live"; Render(); return Task.CompletedTask; }, "play"); start.IsEnabled = liveState == "Prepared";
        var close = LiveActionButton("Close presentation", () => { liveState = "Closed"; Render(); return Task.CompletedTask; }, "square"); close.IsEnabled = liveState == "Live";
        AddWrapItem(actions, prepare, 8); AddWrapItem(actions, start, 8); AddWrapItem(actions, close, 0);
        var facts = new Grid(); facts.ColumnDefinitions.Add(new()); facts.ColumnDefinitions.Add(new());
        AddFact(facts, "Prepared file", liveState == "Prepared" ? "Digital_Transformation_v3.pptx" : "Sarah Mitchell · v2", 0);
        AddFact(facts, "Live file", liveState == "Live" ? "Digital_Transformation_v3.pptx" : "None", 1);
        AddFact(facts, "Podium availability", "Local network connected", 2);
        var factsBorder = new Border { Margin = new(0, 20, 0, 0), Padding = new(0, 16, 0, 0), BorderBrush = EventsDesign.B(EventsDesign.Line), BorderThickness = new(0, 1, 0, 0), Child = facts };
        var body = EventsDesign.Stack(EventsDesign.Text("Selected speaker", 12, 600), selector, title, badges, actions, factsBorder);
        return PanelWithIcon("Presentation control", "files", body);
    }

    private static void AddWrapItem(WrapPanel panel, UIElement child, double rightMargin)
    {
        if (child is FrameworkElement element) element.Margin = new(0, 0, rightMargin, 0);
        panel.Children.Add(child);
    }

    private UIElement LiveTimer()
    {
        var digits = EventsDesign.Text($"{remainingSeconds / 60:00}:{remainingSeconds % 60:00}", 62, 750, "#EAEFF4"); digits.Tag = "live-timer-digits"; digits.Margin = new(0, 4, 0, 0); digits.HorizontalAlignment = HorizontalAlignment.Center; digits.TextAlignment = TextAlignment.Center; digits.LineHeight = 77.5;
        var label = EventsDesign.Text("REMAINING TIME", 10, 400, "#8D96A5"); label.HorizontalAlignment = HorizontalAlignment.Center;
        var fill = new Border { Width = 0, HorizontalAlignment = HorizontalAlignment.Left, Background = EventsDesign.B(EventsDesign.Primary), CornerRadius = new(3) };
        var track = new Border { Height = 5, Background = EventsDesign.B("#2C3243"), CornerRadius = new(3), Margin = new(0, 17, 0, 8), Child = fill };
        void ResizeTrack() => fill.Width = Math.Max(0, Math.Min(track.ActualWidth, track.ActualWidth * remainingSeconds / 1200d));
        track.SizeChanged += (_, _) => ResizeTrack();
        track.Loaded += (_, _) => ResizeTrack();
        var facts = new DockPanel(); var elapsed = EventsDesign.Text("Elapsed 07:26", 10, 400, "#8D96A5"); var duration = EventsDesign.Text("Duration 20:00", 10, 400, "#8D96A5"); DockPanel.SetDock(duration, Dock.Right); facts.Children.Add(duration); facts.Children.Add(elapsed);
        // Lovable keeps the four timer controls in one centered desktop row; wrapping is only
        // introduced by its mobile breakpoint, which is outside this desktop surface.
        var controls = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new(0, 16, 0, 0) };
        var shorten = TimerButton("1 min", () => { remainingSeconds = Math.Max(0, remainingSeconds - 60); Render(); return Task.CompletedTask; }, "minus"); shorten.Margin = new(0, 0, 7, 0); AutomationProperties.SetName(shorten, "Shorten timer by one minute"); controls.Children.Add(shorten);
        var pause = TimerButton("Pause", () => Task.CompletedTask, "pause"); pause.Margin = new(0, 0, 7, 0); AutomationProperties.SetName(pause, "Pause timer"); controls.Children.Add(pause);
        var extend = TimerButton("1 min", () => { remainingSeconds += 60; Render(); return Task.CompletedTask; }, "plus"); AutomationProperties.SetName(extend, "Extend timer by one minute"); controls.Children.Add(extend);
        var stop = TimerButton(string.Empty, () => { liveState = "Closed"; Render(); return Task.CompletedTask; }, "square"); stop.Width = 42; AutomationProperties.SetName(stop, "Stop live timer"); controls.Children.Add(stop);
        return PanelWithIcon("Live timer", "clock", EventsDesign.Stack(digits, label, track, facts, controls), LiveStatus("Running", "success"), true);
    }

    private UIElement PodiumView(CatalogTalk? current)
    {
        var previewBody = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        previewBody.Children.Add(EventsDesign.Icon("monitor", 40, "#69727F"));
        var previewTitle = EventsDesign.Text("PODIUM SCREEN", 24, 700, "#EAEFF4"); previewTitle.Margin = new(0, 15, 0, 0); previewBody.Children.Add(previewTitle);
        var previewDescription = EventsDesign.Text(viewing ? current?.Title ?? "" : "Screen preview not connected", 13, 400, "#8D96A5"); previewDescription.Margin = new(0, 15, 0, 0); previewBody.Children.Add(previewDescription);
        var previewMeta = EventsDesign.Text("Simulated podium preview", 12, 400, "#8D96A5"); previewMeta.Margin = new(0, 15, 0, 0); previewBody.Children.Add(previewMeta);
        var preview = new Border { Height = 335, Tag = "podium-preview", Background = EventsDesign.B("#181E2A"), CornerRadius = new(5), Child = previewBody };
        var button = EventsDesign.Button(viewing ? "Stop viewing" : "Start viewing", () => { viewing = !viewing; Render(); return Task.CompletedTask; }, "outline", "eye");
        return PanelWithIcon("Podium view", "monitor", EventsDesign.Stack(preview, EventsDesign.Gap(button, 16)), LiveStatus(viewing ? "Viewing active" : "Not viewing", viewing ? "teal" : "neutral"));
    }

    private UIElement RemoteAssistance()
    {
        var values = new Grid(); values.ColumnDefinitions.Add(new()); values.ColumnDefinitions.Add(new());
        AddFact(values, "Podium state", liveState, 0); AddFact(values, "Remote viewing", viewing ? "Active" : "Inactive", 1); var keyboardStatus = LiveStatus("Inactive", "neutral"); keyboardStatus.HorizontalAlignment = HorizontalAlignment.Right; AddFactElement(values, "Keyboard / mouse control", keyboardStatus, 2); AddFact(values, "Permission", "Granted", 3); AddFact(values, "Session start", "—", 4);
        var consentBox = new CheckBox { Content = "Podium operator has explicitly consented to keyboard and mouse control.", IsChecked = consent, FontFamily = EventsDesign.Font(400), FontSize = 12, Foreground = EventsDesign.B(EventsDesign.Fg) }; consentBox.Checked += (_, _) => consent = true; consentBox.Unchecked += (_, _) => consent = false; AutomationProperties.SetName(consentBox, "Podium operator has explicitly consented to keyboard and mouse control.");
        var consentHost = new Border { Margin = new(0, 20, 0, 0), Padding = new(12), Background = EventsDesign.B(EventsDesign.Soft), CornerRadius = new(5), Child = consentBox };
        var actions = new WrapPanel { Margin = new(0, 16, 0, 0) }; var request = LiveActionButton("Request control", () => Task.CompletedTask, "mouse"); request.IsEnabled = consent && viewing; var terminate = EventsDesign.Button("Terminate session", () => Task.CompletedTask, "outline", "square"); terminate.IsEnabled = false; AddWrapItem(actions, request, 8); AddWrapItem(actions, terminate, 0);
        return PanelWithIcon("Remote assistance", "headset", EventsDesign.Stack(values, consentHost, actions));
    }

    private static void AddFact(Grid grid, string key, string value, int row)
    {
        while (grid.RowDefinitions.Count <= row) grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var k = EventsDesign.Text(key, 11, 400, EventsDesign.Muted); var v = EventsDesign.Text(value, 11, 600); v.TextAlignment = TextAlignment.Right; if (row > 0) { k.Margin = new(0, 12, 0, 0); v.Margin = new(0, 12, 0, 0); } Grid.SetRow(k, row); Grid.SetRow(v, row); Grid.SetColumn(v, 1); grid.Children.Add(k); grid.Children.Add(v);
    }

    private static void AddFactElement(Grid grid, string key, UIElement value, int row)
    {
        while (grid.RowDefinitions.Count <= row) grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var k = EventsDesign.Text(key, 11, 400, EventsDesign.Muted); k.Margin = new(0, 12, 0, 0);
        if (value is FrameworkElement element) element.Margin = new(0, 12, 0, 0);
        Grid.SetRow(k, row); Grid.SetRow(value, row); Grid.SetColumn(value, 1); grid.Children.Add(k); grid.Children.Add(value);
    }

    private static Border LiveStatus(string value, string tone)
    {
        var (background, foreground) = tone switch
        {
            "success" => ("#E0F6EB", "#007049"),
            "critical" => ("#FFECE9", "#C53D32"),
            "live" => ("#FFEEE0", "#D3501F"),
            "teal" => ("#DAF3F4", "#005B66"),
            _ => ("#EEF1F4", "#69727F")
        };
        var content = new StackPanel { Orientation = Orientation.Horizontal };
        content.Children.Add(new Ellipse { Width = 5, Height = 5, Fill = EventsDesign.B(foreground), Margin = new(0, 0, 5, 0), VerticalAlignment = VerticalAlignment.Center });
        var text = EventsDesign.Text(value, 10, 650, foreground); text.LineHeight = 16; content.Children.Add(text);
        return new Border { Background = EventsDesign.B(background), Padding = new(7, 3, 7, 3), CornerRadius = new(4), Child = content, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
    }

    private static Button TimerButton(string name, Func<Task> action, string icon)
    {
        var button = EventsDesign.Button(name, action, "primary", icon);
        button.Background = EventsDesign.B("#2C3243");
        button.BorderBrush = EventsDesign.B("#2C3243");
        button.Foreground = EventsDesign.B("#EAEFF4");
        return button;
    }

    private static Button LiveActionButton(string name, Func<Task> action, string icon)
    {
        var button = EventsDesign.Button(name, action, "primary", icon);
        button.Background = EventsDesign.B("#D3501F");
        button.BorderBrush = EventsDesign.B("#D3501F");
        button.Foreground = EventsDesign.B("#FFFFFF");
        return button;
    }

    private Border PanelWithIcon(string title, string icon, UIElement body, UIElement? action = null, bool dark = false)
    {
        var left = new StackPanel { Orientation = Orientation.Horizontal }; var glyph = EventsDesign.Icon(icon, 16, dark ? "#8D96A5" : EventsDesign.Muted); glyph.Margin = new(0, 0, 8, 0); left.Children.Add(glyph); left.Children.Add(EventsDesign.Text(title, 13, 750, dark ? "#EAEFF4" : EventsDesign.Fg));
        var heading = new DockPanel(); if (action != null) { DockPanel.SetDock(action, Dock.Right); heading.Children.Add(action); } heading.Children.Add(left);
        var headingBorder = new Border { Padding = new(16, 13, 16, 13), BorderBrush = EventsDesign.B(dark ? "#2C3243" : EventsDesign.Line), BorderThickness = new(0, 0, 0, 1), Child = heading };
        var bodyBorder = new Border { Tag = dark ? "timer-body" : "panel-body", Padding = dark ? new(23, 12, 23, 18) : new Thickness(20), Child = body };
        var border = new Border { Background = dark ? EventsDesign.B("#181E2A") : Brushes.White, BorderBrush = EventsDesign.B(dark ? "#181E2A" : EventsDesign.Line), BorderThickness = new(1), CornerRadius = new(8), Effect = new DropShadowEffect { Color = Color.FromRgb(18, 22, 32), ShadowDepth = 2, BlurRadius = 5, Opacity = .025, Direction = 270 }, Child = EventsDesign.Stack(headingBorder, bodyBorder) };
        border.Tag = headingBorder;
        return border;
    }

    private string CurrentSpeakerName() => model.Catalog!.Speakers.FirstOrDefault(x => x.Id == model.CurrentLectures.FirstOrDefault()?.SpeakerId)?.Name ?? "No speaker";
}
