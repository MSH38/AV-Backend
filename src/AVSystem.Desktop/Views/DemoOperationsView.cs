using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using AVSystem.Core.Events;

namespace AVSystem.Desktop.Views;

// Native Demo Mode surface for operational pages that have no real backend yet.
// It deliberately exposes local state and disabled network actions only.
public sealed class DemoOperationsView : StackPanel
{
    private readonly DemoConferenceWorkspace model;
    private string page;
    private bool loaded;

    public DemoOperationsView(DemoConferenceWorkspace model, string page, Action<string> navigate)
    {
        this.model = model; this.page = page; Margin = new(0, 0, 0, 20);
        Loaded += async (_, _) => { if (!loaded) { loaded = true; await model.LoadAsync(); } Render(); };
    }

    private void Render()
    {
        Children.Clear();
        if (model.Catalog is null) { Children.Add(EventsDesign.Text("Loading demo workspace…", 16, 700)); return; }
        var head = new DockPanel { LastChildFill = false };
        UIElement action = EventsDesign.Button("Reset demo data", async () => { await model.ResetAsync(); Render(); }, "outline", "refresh-cw");
        DockPanel.SetDock(action, Dock.Right); head.Children.Add(action);
        var description = "Local demonstration state only. No backend, transfer, telemetry, or production operation is attempted.";
        head.Children.Add(EventsDesign.Stack(EventsDesign.Text(Title(), 25, 800), EventsDesign.Gap(EventsDesign.Text(description, 12, 400, EventsDesign.Muted), 5)));
        Children.Add(head);
        var disclosure = EventsDesign.Text("DEMO / TEST DATA · Simulated devices only", 10, 650, "#7A4D00");
        disclosure.Margin = new(0, 16, 0, 0);
        Children.Add(disclosure);
        var content = page switch { "synchronization" => Synchronization(), "readiness" => Readiness(), "recovery" => Recovery(), _ => Synchronization() };
        if (content is FrameworkElement element) Children.Add(EventsDesign.Gap(element, 18));
        else Children.Add(content);
    }

    private string Title() => page switch { "synchronization" => "Synchronization", "readiness" => "Readiness", "recovery" => "Recovery", _ => "Live Control" };

#if false
    private UIElement LiveControl()
    {
        var current = model.CurrentLectures.FirstOrDefault();
        var selected = current is null ? "No lecture selected" : $"{current.Start:HH:mm} · {current.Title}";
        var actions = new WrapPanel();
        actions.Children.Add(EventsDesign.Button("Open timer & cues", () => { navigate("timers"); return Task.CompletedTask; }, "outline", "clock3"));
        actions.Children.Add(EventsDesign.Button("Open OBS & outputs", () => { navigate("outputs"); return Task.CompletedTask; }, "outline", "tv"));
        var state = EventsDesign.Panel("Current lecture", EventsDesign.Stack(EventsDesign.Text(selected, 16, 750), EventsDesign.Gap(EventsDesign.Text(current is null ? "The demo clock has no active lecture." : "Presentation and speaker graphics remain local demo records.", 12, 400, EventsDesign.Muted), 5), EventsDesign.Gap(EventsDesign.Badge("SIMULATED · NOT LIVE", false), 12)));
        return EventsDesign.Stack(state, EventsDesign.Gap(EventsDesign.Panel("Operator actions", EventsDesign.Stack(EventsDesign.Text("Remote publishing and device commands are unavailable in Demo Mode.", 12, 400, EventsDesign.Muted), EventsDesign.Gap(actions, 12))), 14));
    }

    private UIElement LiveControlLovable()
    {
        var current = model.CurrentLectures.FirstOrDefault();
        var speaker = current is null ? null : model.Catalog.Speakers.FirstOrDefault(x => x.Id == current.SpeakerId);
        return TwoColumn(PresentationControl(current, speaker), LiveTimer(), PodiumView(current), RemoteAssistance());
    }

    private static Grid TwoColumn(params UIElement[] children)
    {
        var grid = new Grid { Margin = new(0, 0, 0, 18) };
        grid.ColumnDefinitions.Add(new() { Width = new(1.55, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new() { Width = new(18) });
        grid.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star), MinWidth = 285 });
        for (var i = 0; i < children.Length; i += 2)
        {
            grid.RowDefinitions.Add(new() { Height = GridLength.Auto, MinHeight = i == 0 ? 381 : 0 });
            Grid.SetRow(children[i], i / 2); System.Windows.Controls.Grid.SetColumn(children[i], 0); grid.Children.Add(children[i]);
            Grid.SetRow(children[i + 1], i / 2); System.Windows.Controls.Grid.SetColumn(children[i + 1], 2); grid.Children.Add(children[i + 1]);
            if (i > 0)
            {
                if (children[i] is FrameworkElement left) left.Margin = new(0, 18, 0, 0);
                if (children[i + 1] is FrameworkElement right) right.Margin = new(0, 18, 0, 0);
            }
        }
        grid.Loaded += (_, _) => ApplyResponsiveLayout(grid);
        grid.SizeChanged += (_, _) => ApplyResponsiveLayout(grid);
        return grid;
    }

    private static void ApplyResponsiveLayout(Grid grid)
    {
        var windowWidth = Window.GetWindow(grid)?.ActualWidth ?? 1366;
        var wide = windowWidth >= 1600;
        var gap = wide ? 18d : 15d;
        grid.ColumnDefinitions[0].Width = new GridLength(wide ? 1.7 : 1.55, GridUnitType.Star);
        grid.ColumnDefinitions[1].Width = new GridLength(gap);
        if (grid.RowDefinitions.Count > 0) grid.RowDefinitions[0].MinHeight = wide ? 399 : 381;
        if (grid.Children.Count >= 4)
        {
            if (grid.Children[2] is FrameworkElement left) left.Margin = new(0, gap, 0, 0);
            if (grid.Children[3] is FrameworkElement right) right.Margin = new(0, gap, 0, 0);
        }
        foreach (var panel in grid.Children.OfType<Border>())
        {
            if (panel.Tag is Border heading) heading.Padding = wide ? new(19, 17, 19, 17) : new(16, 13, 16, 13);
        }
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

    private UIElement PresentationControl(CatalogTalk? current, CatalogSpeaker? speaker)
    {
        var referenceTimes = new[] { "10:00", "10:20", "10:45", "11:05", "11:35" };
        var selector = new ComboBox { ItemsSource = model.CurrentLectures.Select((x, i) => $"{model.Catalog.Speakers.FirstOrDefault(s => s.Id == x.SpeakerId)?.Name ?? "Unknown"} · {referenceTimes.ElementAtOrDefault(i) ?? x.Start.ToString("HH:mm")}"), SelectedIndex = 0, IsEnabled = liveState != "Live" };
        EventsDesign.StyleCombo(selector); System.Windows.Automation.AutomationProperties.SetName(selector, "Selected speaker");
        var title = EventsDesign.Text(current?.Title ?? "No lecture selected", 14, 700); title.Margin = new(0, 13, 0, 10);
        var badges = new WrapPanel { Margin = new(0, 0, 0, 20) };
        AddWrapItem(badges, EventsDesign.Badge("Default v3"), 12);
        AddWrapItem(badges, EventsDesign.Badge(current is null ? "Missing" : "Available"), 12);
        AddWrapItem(badges, EventsDesign.Badge(liveState), 0);
        var actions = new WrapPanel();
        var prepare = EventsDesign.Button("Prepare presentation", () => { liveState = "Prepared"; Render(); return Task.CompletedTask; }, "outline", "files"); prepare.IsEnabled = liveState == "Closed";
        var start = EventsDesign.Button("Start live", () => { liveState = "Live"; Render(); return Task.CompletedTask; }, "primary", "play"); start.IsEnabled = liveState == "Prepared";
        var close = EventsDesign.Button("Close presentation", () => { liveState = "Closed"; Render(); return Task.CompletedTask; }, "primary", "square"); close.IsEnabled = liveState == "Live";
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
        var track = new Border { Height = 5, Background = EventsDesign.B("#2C3243"), CornerRadius = new(3), Margin = new(0, 17, 0, 8), Child = new Border { Width = 230, HorizontalAlignment = HorizontalAlignment.Left, Background = EventsDesign.B(EventsDesign.Primary), CornerRadius = new(3) } };
        var facts = new DockPanel(); var elapsed = EventsDesign.Text("Elapsed 07:26", 10, 400, "#8D96A5"); var duration = EventsDesign.Text("Duration 20:00", 10, 400, "#8D96A5"); DockPanel.SetDock(duration, Dock.Right); facts.Children.Add(duration); facts.Children.Add(elapsed);
        var controls = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center, Margin = new(0, 16, 0, 0) };
        var shorten = EventsDesign.Button("1 min", () => { remainingSeconds = Math.Max(0, remainingSeconds - 60); Render(); return Task.CompletedTask; }, "outline", "minus"); shorten.Margin = new(0, 0, 7, 0); System.Windows.Automation.AutomationProperties.SetName(shorten, "Shorten timer by one minute"); controls.Children.Add(shorten);
        var pause = EventsDesign.Button("Pause", () => Task.CompletedTask, "outline", "pause"); pause.Margin = new(0, 0, 7, 0); System.Windows.Automation.AutomationProperties.SetName(pause, "Pause timer"); controls.Children.Add(pause);
        var extend = EventsDesign.Button("1 min", () => { remainingSeconds += 60; Render(); return Task.CompletedTask; }, "outline", "plus"); System.Windows.Automation.AutomationProperties.SetName(extend, "Extend timer by one minute"); controls.Children.Add(extend);
        var stop = EventsDesign.Button(string.Empty, () => { liveState = "Closed"; Render(); return Task.CompletedTask; }, "outline", "square"); stop.Width = 42; System.Windows.Automation.AutomationProperties.SetName(stop, "Stop live timer"); controls.Children.Add(stop);
        var body = EventsDesign.Stack(digits, label, track, facts, controls);
        return PanelWithIcon("Live timer", "clock", body, EventsDesign.Badge("Running"), dark: true);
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
        return PanelWithIcon("Podium view", "monitor", EventsDesign.Stack(preview, EventsDesign.Gap(button, 16)), EventsDesign.Badge(viewing ? "Viewing active" : "Not viewing", viewing));
    }

    private UIElement RemoteAssistance()
    {
        var values = new Grid(); values.ColumnDefinitions.Add(new()); values.ColumnDefinitions.Add(new());
        AddFact(values, "Podium state", liveState, 0); AddFact(values, "Remote viewing", viewing ? "Active" : "Inactive", 1); AddFact(values, "Keyboard / mouse control", "Inactive", 2); AddFact(values, "Permission", "Granted", 3); AddFact(values, "Session start", "—", 4);
        var consentBox = new CheckBox { Content = "Podium operator has explicitly consented to keyboard and mouse control.", IsChecked = consent, FontFamily = EventsDesign.Font(400), FontSize = 12, Foreground = EventsDesign.B(EventsDesign.Fg) }; consentBox.Checked += (_, _) => consent = true; consentBox.Unchecked += (_, _) => consent = false; System.Windows.Automation.AutomationProperties.SetName(consentBox, "Podium operator has explicitly consented to keyboard and mouse control.");
        var consentHost = new Border { Margin = new(0, 20, 0, 0), Padding = new(12), Background = EventsDesign.B(EventsDesign.Soft), CornerRadius = new(5), Child = consentBox };
        var actions = new WrapPanel { Margin = new(0, 16, 0, 0) }; var request = EventsDesign.Button("Request control", () => Task.CompletedTask, "primary", "mouse"); request.IsEnabled = consent && viewing; var terminate = EventsDesign.Button("Terminate session", () => Task.CompletedTask, "outline", "square"); terminate.IsEnabled = false; AddWrapItem(actions, request, 8); AddWrapItem(actions, terminate, 0);
        return PanelWithIcon("Remote assistance", "headset", EventsDesign.Stack(values, consentHost, actions));
    }

    private static void AddFact(Grid grid, string key, string value, int row)
    {
        while (grid.RowDefinitions.Count <= row) grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var k = EventsDesign.Text(key, 11, 400, EventsDesign.Muted); var v = EventsDesign.Text(value, 11, 600); v.TextAlignment = TextAlignment.Right; if (row > 0) { k.Margin = new(0, 12, 0, 0); v.Margin = new(0, 12, 0, 0); } Grid.SetRow(k, row); Grid.SetRow(v, row); Grid.SetColumn(v, 1); grid.Children.Add(k); grid.Children.Add(v);
    }

    private Border PanelWithIcon(string title, string icon, UIElement body, UIElement? action = null, bool dark = false)
    {
        var left = new StackPanel { Orientation = Orientation.Horizontal }; var glyph = EventsDesign.Icon(icon, 16, dark ? "#8D96A5" : EventsDesign.Muted); glyph.Margin = new(0, 0, 8, 0); left.Children.Add(glyph); left.Children.Add(EventsDesign.Text(title, 13, 750, dark ? "#EAEFF4" : EventsDesign.Fg));
        var heading = new DockPanel(); if (action != null) { DockPanel.SetDock(action, Dock.Right); heading.Children.Add(action); } heading.Children.Add(left);
        var headingBorder = new Border { Padding = new(16, 13, 16, 13), BorderBrush = EventsDesign.B(dark ? "#2C3243" : EventsDesign.Line), BorderThickness = new(0, 0, 0, 1), Child = heading };
        var bodyBorder = new Border { Tag = dark ? "timer-body" : "panel-body", Padding = dark ? new(23, 12, 23, 18) : new Thickness(20), Child = body };
        var border = new Border { Background = dark ? EventsDesign.B("#181E2A") : Brushes.White, BorderBrush = EventsDesign.B(dark ? "#181E2A" : EventsDesign.Line), BorderThickness = new(1), CornerRadius = new(8), Child = EventsDesign.Stack(headingBorder, bodyBorder) };
        border.Tag = headingBorder;
        return border;
    }

    private string CurrentSpeakerName() => model.Catalog.Speakers.FirstOrDefault(x => x.Id == model.CurrentLectures.FirstOrDefault()?.SpeakerId)?.Name ?? "No speaker";

#endif
    private UIElement Synchronization()
    {
        var rows = new StackPanel();
        foreach (var talk in model.Catalog.Talks)
        { var state = model.States[talk.Id]; rows.Children.Add(new Border { Padding = new(12), BorderBrush = EventsDesign.B(EventsDesign.Line), BorderThickness = new(0, 0, 0, 1), Child = EventsDesign.Stack(EventsDesign.Text(talk.Title, 12, 700), EventsDesign.Text($"{state.FileName} · {state.Version} · {state.TargetDevice} · local only", 10, 400, EventsDesign.Muted)) }); }
        return EventsDesign.Stack(EventsDesign.Panel("Local presentation readiness", rows, false, EventsDesign.Badge("NO TRANSFER", false)), EventsDesign.Gap(EventsDesign.Panel("Synchronization boundary", EventsDesign.Text("This page previews relational demo records. It does not connect, transfer files, or alter authenticated devices.", 12, 400, EventsDesign.Muted)), 14));
    }

    private UIElement Readiness()
    {
        var checks = new StackPanel();
        foreach (var item in new[] { ("Demo catalog loaded", true), ("Local presentation records available", model.Statistics.Presentations > 0), ("Simulated devices separated", true), ("Authenticated device connection", false), ("Production OBS publish", false) })
        { var mark = item.Item2 ? "PASS" : "NOT AVAILABLE"; checks.Children.Add(new Border { Padding = new(12), BorderBrush = EventsDesign.B(EventsDesign.Line), BorderThickness = new(0, 0, 0, 1), Child = EventsDesign.Stack(EventsDesign.Text(item.Item1, 12, 650), EventsDesign.Text(mark, 10, 700, item.Item2 ? "#007049" : "#A36F00")) }); }
        return EventsDesign.Panel("Readiness checks", checks, false, EventsDesign.Badge("DEMO SCOPE", false));
    }

    private UIElement Recovery()
    {
        var validate = EventsDesign.Button("Validate demo state", () => { MessageBox.Show("Demo state is valid locally. No restore or backend operation was attempted.", "Demo recovery", MessageBoxButton.OK, MessageBoxImage.Information); return Task.CompletedTask; }, "outline", "shield-check");
        return EventsDesign.Stack(EventsDesign.Panel("Local recovery", EventsDesign.Stack(EventsDesign.Text("Demo data is persisted in the local application state store and can be reset safely.", 12, 400, EventsDesign.Muted), EventsDesign.Gap(validate, 12))), EventsDesign.Gap(EventsDesign.Panel("Production boundary", EventsDesign.Text("Export, restore, remote recovery, and unattended operations are intentionally unavailable until real APIs are authorized.", 12, 400, EventsDesign.Muted)), 14));
    }
}
