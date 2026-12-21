using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Automation;
using System.Windows.Media;
using AVSystem.Core.Events;

namespace AVSystem.Desktop.Views;

public sealed class DemoConferenceView : StackPanel
{
    private readonly DemoConferenceWorkspace model;
    private readonly Action<string> navigate;
    private string tab;
    private bool loaded;
    private string? operatorFeedback;
    private string eventDetailTab = "Summary";
    public DemoConferenceView(DemoConferenceWorkspace model, string initialTab, Action<string> navigate)
    { this.model = model; this.tab = initialTab; this.navigate = navigate; Margin = new(0, 0, 0, 20); Loaded += async (_, _) => { if (!loaded) { loaded = true; await model.LoadAsync(); Render(); } }; }
    private void Render()
    {
        Children.Clear();
        if (model.Catalog is null) { Children.Add(EventsDesign.Text("Loading demo catalog…", 16, 700)); return; }
        var page = tab switch { "events" => Events(), "agenda" => Agenda(), "speakers" => Speakers(), "presentations" => Presentations(), "av-operator" => Operator(), "audit" => Activity(), _ => Overview() };
        Children.Add(Heading(tab));
        Children.Add(EventsDesign.Gap(EventsDesign.Text("DEMO / TEST DATA · Fictional catalog · Simulated devices only", 10, 650, "#7A4D00"), 16));
        if (page is FrameworkElement element) Children.Add(EventsDesign.Gap(element, 22));
        else Children.Add(page);
    }
    private UIElement Heading(string key)
    {
        var title = key switch { "events" => "Events", "agenda" => "Agenda", "speakers" => "Speakers", "presentations" => "Presentations", "audit" => "Audit Log", "av-operator" => "Live Control", _ => "Overview" };
        var description = key switch { "events" => "Search and open an event from the AV System API.", "agenda" => "The latest synchronized agenda will appear here.", "speakers" => "Speakers and their assigned agenda sessions will appear here.", "presentations" => "Presentation versions and local file availability will appear here.", "audit" => "Local audit events waiting for cloud submission will appear here.", _ => "Your live event, devices, and operations — at a glance." };
        var titleBlock = EventsDesign.Stack(EventsDesign.Text(title, 25, 800), EventsDesign.Gap(EventsDesign.Text(description, 12, 400, EventsDesign.Muted), 5));
        var reset = EventsDesign.Button("Reset demo data", async () => { await model.ResetAsync(); Render(); }, "outline", "refresh-cw");
        var head = new DockPanel(); DockPanel.SetDock(reset, Dock.Right); head.Children.Add(reset); head.Children.Add(titleBlock);
        return head;
    }
    private UIElement Overview()
    {
        var s = model.Statistics; var stats = new[] { ("Events", s.Events), ("Days", s.Days), ("Halls", s.Halls), ("Sessions", s.Sessions), ("Lectures", s.Lectures), ("Speakers", s.Speakers), ("Presentations", s.Presentations), ("Ready", s.Ready) }; var wrap = new WrapPanel(); foreach (var x in stats) wrap.Children.Add(new Border { Width = 145, Margin = new(0, 0, 10, 10), Padding = new(15), Background = Brushes.White, BorderBrush = EventsDesign.B(EventsDesign.Line), BorderThickness = new(1), CornerRadius = new(7), Child = EventsDesign.Stack(EventsDesign.Text(x.Item1, 11, 400, EventsDesign.Muted), EventsDesign.Text(x.Item2.ToString(), 24, 800, EventsDesign.Primary)) });
        var current = model.CurrentLectures.ToArray(); var upcoming = model.UpcomingLectures.ToArray(); var live = EventsDesign.Panel("Current lecture", current.Length == 0 ? EventsDesign.Text("No lecture is active in the demo clock.", 12, 400, EventsDesign.Muted) : LectureList(current), true, EventsDesign.Badge("SIMULATED LIVE")); var next = EventsDesign.Panel("Upcoming lectures", LectureList(upcoming), true, EventsDesign.Badge("NEXT"));
        var actions = new WrapPanel(); actions.Children.Add(EventsDesign.Button("Open timer & cues", () => { navigate("timers"); return Task.CompletedTask; }, "primary", "clock3")); actions.Children.Add(EventsDesign.Button("Open OBS & speaker graphics", () => { navigate("outputs"); return Task.CompletedTask; }, "outline", "radio")); actions.Children.Add(EventsDesign.Button("Open simulated devices", () => { navigate("devices"); return Task.CompletedTask; }, "outline", "monitor"));
        return EventsDesign.Stack(EventsDesign.Panel("Calculated conference statistics", wrap), EventsDesign.Gap(EventsDesign.Stack(live, EventsDesign.Gap(next, 12)), 15), EventsDesign.Gap(EventsDesign.Panel("Connected demo workflow", EventsDesign.Stack(EventsDesign.Text("Timer delivery and OBS speaker graphics remain the existing functional local features. Demo records only select fictional talks and never claim network success.", 12), EventsDesign.Gap(actions, 12))), 15));
    }
    private UIElement Events()
    {
        var ev = model.Catalog; var controls = new WrapPanel(); var day = new ComboBox { ItemsSource = new[] { "All days" }.Concat(ev.Days.Select(d => $"Day {d.Number} · {d.Date:dd MMM}")), SelectedIndex = 0, MinWidth = 180 }; EventsDesign.StyleCombo(day); var hall = new ComboBox { ItemsSource = new[] { "All halls" }.Concat(ev.Halls.Select(h => h.Name)), SelectedIndex = 0, MinWidth = 180 }; EventsDesign.StyleCombo(hall); controls.Children.Add(day); controls.Children.Add(hall); var rows = new StackPanel(); void RefreshRows() { rows.Children.Clear(); var dayIndex = day.SelectedIndex - 1; var hallName = hall.SelectedIndex == 0 ? null : hall.SelectedItem?.ToString(); foreach (var talk in ev.Talks) { var session = ev.Sessions.Single(s => s.Id == talk.SessionId); var dayMatch = dayIndex < 0 || session.DayId == ev.Days[dayIndex].Id; var hallMatch = hallName == null || session.HallId == ev.Halls.Single(h => h.Name == hallName).Id; if (dayMatch && hallMatch) rows.Children.Add(Row(talk, session)); } } day.SelectionChanged += (_, _) => RefreshRows(); hall.SelectionChanged += (_, _) => RefreshRows(); RefreshRows();
        var search = new TextBox { MinWidth = 260, Height = 36, Padding = new(11, 8, 11, 8), FontFamily = EventsDesign.Font(400), FontSize = 12, BorderBrush = EventsDesign.B(EventsDesign.Line), Text = "Search by event, ID, date or venue…" };
        var status = new ComboBox { ItemsSource = new[] { "All statuses", "Draft", "Preparing", "Ready for Event", "Live", "Completed", "Archived" }, SelectedIndex = 0, MinWidth = 220 };
        AutomationProperties.SetName(search, "Search events");
        AutomationProperties.SetName(status, "Event status filter");
        EventsDesign.StyleCombo(status);
        var source = new System.Windows.Data.ListCollectionView(model.AvailableEvents.ToList());
        bool Matches(object item)
        {
            if (item is not CatalogEvent candidate) return false;
            var query = search.Text.Equals("Search by event, ID, date or venue…", StringComparison.OrdinalIgnoreCase) ? "" : search.Text;
            var textMatch = string.IsNullOrWhiteSpace(query) || $"{candidate.Name} {candidate.Id} {candidate.DateRange} {candidate.Location}".Contains(query, StringComparison.OrdinalIgnoreCase);
            var statusMatch = status.SelectedIndex == 0 || string.Equals(candidate.Status, status.SelectedItem?.ToString(), StringComparison.OrdinalIgnoreCase);
            return textMatch && statusMatch;
        }
        source.Filter = Matches;
        var count = EventsDesign.Text($"{model.AvailableEvents.Count} events", 11, 400, EventsDesign.Muted); count.HorizontalAlignment = HorizontalAlignment.Right;
        search.GotFocus += (_, _) => { if (search.Text.StartsWith("Search by event", StringComparison.Ordinal)) search.Clear(); };
        search.TextChanged += (_, _) => { source.Refresh(); count.Text = $"{source.Cast<object>().Count()} events"; };
        status.SelectionChanged += (_, _) => { source.Refresh(); count.Text = $"{source.Cast<object>().Count()} events"; };
        var table = new DataGrid { AutoGenerateColumns = false, IsReadOnly = true, CanUserAddRows = false, CanUserResizeRows = false, HeadersVisibility = DataGridHeadersVisibility.Column, MinHeight = 260, MaxHeight = 410, ItemsSource = source };
        EventsDesign.StyleTable(table, async selected => { await model.SelectEventAsync(selected.Id); Render(); });
        var toolbar = new WrapPanel { Children = { search, status, count } };
        count.Margin = new(12, 9, 0, 0);
        var tabs = new WrapPanel { Margin = new(0, 0, 0, 18) };
        foreach (var name in new[] { "Summary", "Agenda", "Speakers", "Presentations", "Devices", "Readiness", "Recovery", "Audit" })
        {
            var button = EventsDesign.Button(name, () => { eventDetailTab = name; Render(); return Task.CompletedTask; }, "ghost");
            AutomationProperties.SetName(button, "Event details " + name);
            if (name == eventDetailTab) { button.Background = EventsDesign.B(EventsDesign.Accent); button.Foreground = EventsDesign.B(EventsDesign.Primary); }
            tabs.Children.Add(button);
        }
        var detail = eventDetailTab switch
        {
            "Agenda" => EventsDesign.Panel($"{ev.Name} · Agenda", rows),
            "Speakers" => EventsDesign.Panel($"{ev.Name} · Speakers", EventsDesign.Text($"{ev.Speakers.Length} fictional speakers are assigned to this event.", 12)),
            "Presentations" => EventsDesign.Panel($"{ev.Name} · Presentations", EventsDesign.Text($"{ev.Talks.Sum(t => t.Presentations.Length)} fictional presentation records are available locally.", 12)),
            "Devices" => EventsDesign.Panel($"{ev.Name} · Devices", EventsDesign.Text("Device assignments are simulated in Demo Mode and do not alter the trusted-device registry.", 12)),
            "Readiness" => EventsDesign.Panel($"{ev.Name} · Readiness", EventsDesign.Text("Readiness results are local Demo records only.", 12)),
            "Recovery" => EventsDesign.Panel($"{ev.Name} · Recovery", EventsDesign.Text("Recovery packages are unavailable in Demo Mode.", 12)),
            "Audit" => EventsDesign.Panel($"{ev.Name} · Audit", EventsDesign.Text("Audit records are local Demo records only.", 12)),
            _ => EventsDesign.Panel($"{ev.Name} · Summary", EventsDesign.Stack(EventsDesign.Text($"{ev.Name} · {ev.DateRange} · {ev.Location}", 16, 750), EventsDesign.Gap(EventsDesign.Text($"{ev.Days.Length} days · {ev.Halls.Length} halls · {ev.Sessions.Length} sessions · {ev.Talks.Length} lectures", 12, 400, EventsDesign.Muted), 4), EventsDesign.Gap(controls, 12)))
        };
        return EventsDesign.Stack(toolbar, EventsDesign.Gap(EventsDesign.Panel("Event workspace", table), 16), EventsDesign.Gap(tabs, 16), detail);
    }
    private UIElement Agenda()
    {
        var ev = model.Catalog;
        var search = new TextBox { MinWidth = 260, Height = 36, Padding = new(11, 8, 11, 8), FontFamily = EventsDesign.Font(400), FontSize = 12, BorderBrush = EventsDesign.B(EventsDesign.Line) };
        search.TextChanged += (_, _) => { };
        var toolbar = new WrapPanel { Children = { search, EventsDesign.Button("Snapshot", () => Task.CompletedTask, "outline", "calendar") } };
        var rows = new StackPanel();
        foreach (var day in ev.Days)
        {
            rows.Children.Add(EventsDesign.Gap(EventsDesign.Text($"Day {day.Number} · {day.Date:dd MMM yyyy}", 13, 750), 8));
            foreach (var talk in ev.Talks.Where(t => ev.Sessions.Single(s => s.Id == t.SessionId).DayId == day.Id)) rows.Children.Add(Row(talk, ev.Sessions.Single(s => s.Id == talk.SessionId)));
        }
        return EventsDesign.Stack(toolbar, EventsDesign.Gap(EventsDesign.Panel("Agenda", rows), 16));
    }
    private UIElement Speakers()
    {
        var search = new TextBox { MinWidth = 260, Height = 36, Padding = new(11, 8, 11, 8), FontFamily = EventsDesign.Font(400), FontSize = 12, BorderBrush = EventsDesign.B(EventsDesign.Line) };
        var cards = new UniformGrid { Columns = 3 };
        foreach (var speaker in model.Catalog.Speakers)
        {
            var talk = model.Catalog.Talks.FirstOrDefault(t => t.SpeakerIds.Contains(speaker.Id));
            var talkCount = model.Catalog.Talks.Count(t => t.SpeakerIds.Contains(speaker.Id));
            var initials = string.Concat(speaker.Name.Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(2).Select(x => x[0]));
            var avatar = new Border { Width = 48, Height = 48, CornerRadius = new(24), Background = EventsDesign.B(EventsDesign.Accent), Child = new TextBlock { Text = initials, Foreground = EventsDesign.B(EventsDesign.Primary), FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
            var content = EventsDesign.Stack(EventsDesign.Badge("Confirmed"), EventsDesign.Gap(new StackPanel { Orientation = Orientation.Horizontal, Children = { avatar, new Border { Width = 12 }, EventsDesign.Stack(EventsDesign.Text(speaker.Name, 13, 750), EventsDesign.Text(speaker.Title ?? "Conference speaker", 10, 400, EventsDesign.Muted)) } }, 12));
            if (talk is not null)
            {
                var state = model.States[talk.Id];
                content.Children.Add(EventsDesign.Gap(EventsDesign.Text(talk.Title, 11, 600), 10));
                content.Children.Add(EventsDesign.Gap(EventsDesign.Text($"{talk.Start:HH:mm} EET · {talk.DurationMinutes} minutes · {state.Version}", 10, 400, EventsDesign.Muted), 4));
            }
            content.Children.Add(EventsDesign.Gap(EventsDesign.Text($"{(talkCount == 0 ? 0 : talkCount)} talks · Fictional demo data", 10, 400, EventsDesign.Muted), 8));
            content.Children.Add(EventsDesign.Gap(EventsDesign.Button("Select speaker", () => Task.CompletedTask, "outline"), 12));
            cards.Children.Add(new Border { Margin = new(0, 0, 18, 18), Padding = new(16), Background = Brushes.White, BorderBrush = EventsDesign.B(EventsDesign.Line), BorderThickness = new(1), CornerRadius = new(8), Child = content });
        }
        return EventsDesign.Stack(new WrapPanel { Children = { search } }, EventsDesign.Gap(cards, 16));
    }
    private UIElement Presentations()
    {
        var rows = new StackPanel(); foreach (var talk in model.Catalog.Talks) { var state = model.States[talk.Id]; var presentation = talk.Presentations.FirstOrDefault(p => p.Id == state.PresentationId); var body = new Grid(); body.ColumnDefinitions.Add(new() { Width = new(2, GridUnitType.Star) }); body.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star) }); body.Children.Add(EventsDesign.Stack(EventsDesign.Text(talk.Title, 12, 700), EventsDesign.Gap(EventsDesign.Text($"{model.Catalog.Speakers.Single(s => s.Id == talk.SpeakerId).Name} · {state.FileName}", 10, 400, EventsDesign.Muted), 3))); var right = new StackPanel { HorizontalAlignment = HorizontalAlignment.Right }; right.Children.Add(EventsDesign.Badge(state.Status, state.Status is "Ready" or "Verified")); right.Children.Add(EventsDesign.Text($"{presentation?.Title ?? "No presentation assigned"} · {state.Version}", 10, 400, EventsDesign.Muted)); Grid.SetColumn(right, 1); body.Children.Add(right); rows.Children.Add(new Border { Padding = new(14), BorderBrush = EventsDesign.B(EventsDesign.Line), BorderThickness = new(0, 0, 0, 1), Child = body }); } return EventsDesign.Panel("Presentation records · versions · readiness", rows, false, EventsDesign.Badge($"{model.Statistics.Attention} need attention", false));
    }
    private UIElement Operator()
    {
        var talks = model.Catalog.Talks.ToArray(); var selector = new ComboBox { ItemsSource = talks, DisplayMemberPath = "Title", SelectedIndex = 0, MinWidth = 380 }; EventsDesign.StyleCombo(selector); var file = new TextBox { Text = "Samples\\selected-lecture.pptx", MinWidth = 300, Padding = new(8) }; var status = new ComboBox { ItemsSource = new[] { "Missing", "Prepared", "Verified", "Ready", "Needs attention" }, SelectedItem = "Prepared", MinWidth = 180 }; EventsDesign.StyleCombo(status); var feedback = EventsDesign.Text(operatorFeedback ?? "Choose a fictional lecture, assign a local sample file and update its demo readiness status. No transfer is started.", 11, 400, EventsDesign.Muted); var assign = EventsDesign.Button("Assign presentation locally", async () => { if (selector.SelectedItem is CatalogTalk t) { await model.AssignAsync(t.Id, t.Presentations.FirstOrDefault()?.Id ?? "", file.Text); await model.SetStatusAsync(t.Id, (string)status.SelectedItem); operatorFeedback = "Saved locally in Demo Mode. No backend or device operation was attempted."; Render(); } }, "primary", "files"); var reset = EventsDesign.Button("Release assignment", async () => { if (selector.SelectedItem is CatalogTalk t) { await model.SetStatusAsync(t.Id, "Missing"); operatorFeedback = "Demo assignment cleared locally."; Render(); } }, "outline"); var panel = new StackPanel(); panel.Children.Add(EventsDesign.Text("Interactive AV Operator workspace", 17, 750)); panel.Children.Add(EventsDesign.Text("Fictional event, simulated Podium A/B devices, local sample PowerPoint records, and explicit status transitions.", 12, 400, EventsDesign.Muted)); panel.Children.Add(Field("Lecture", selector)); panel.Children.Add(Field("Sample local PowerPoint file", file)); panel.Children.Add(Field("Demo readiness", status)); panel.Children.Add(new WrapPanel { Children = { assign, reset } }); panel.Children.Add(EventsDesign.Gap(feedback, 10)); panel.Children.Add(EventsDesign.Gap(EventsDesign.Text("Simulated devices: Podium A (online) · Podium B (online) · AV Control Laptop (attention). These never enter the authenticated device registry or telemetry.", 11, 400, EventsDesign.Muted), 14)); return EventsDesign.Panel("Select, assign and prepare", panel);
    }
    private UIElement Activity() { var p = new StackPanel(); foreach (var item in model.Activity) p.Children.Add(new Border { Padding = new(12), BorderBrush = EventsDesign.B(EventsDesign.Line), BorderThickness = new(0, 0, 0, 1), Child = EventsDesign.Stack(EventsDesign.Text(item.Message, 12, 600), EventsDesign.Text(item.At.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss"), 10, 400, EventsDesign.Muted)) }); return EventsDesign.Panel("Demo activity log", p); }
    private UIElement LectureList(IEnumerable<CatalogTalk> talks) { var p = new StackPanel(); foreach (var t in talks) p.Children.Add(Row(t, model.Catalog.Sessions.Single(s => s.Id == t.SessionId))); return p; }
    private UIElement Row(CatalogTalk t, CatalogSession session) { var speaker = model.Catalog.Speakers.Single(s => s.Id == t.SpeakerId); var state = model.States[t.Id]; return new Border { Padding = new(12), BorderBrush = EventsDesign.B(EventsDesign.Line), BorderThickness = new(0, 0, 0, 1), Child = EventsDesign.Stack(EventsDesign.Text($"{t.Start:HH:mm} · {t.Title}", 12, 700), EventsDesign.Gap(EventsDesign.Text($"{speaker.Name} · {session.Title} · {state.Status} · {state.TargetDevice}", 10, 400, EventsDesign.Muted), 3)) }; }
    private static StackPanel Field(string label, UIElement input) => new() { Margin = new(0, 9, 0, 0), Children = { EventsDesign.Text(label, 11, 650), input } };
}
