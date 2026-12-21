using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using AVSystem.Core.Events;

namespace AVSystem.Desktop.Views;

public sealed class EventsView : StackPanel
{
    // Events-only source-derived Lovable styles; shared shell resources stay unchanged.
    private readonly EventCatalogWorkspace? model;
    private readonly StackPanel catalog = new();
    private readonly StackPanel empty = new();
    private bool showDetails;
    private string detailTab = "Summary";
    private bool Compact => (Window.GetWindow(this)?.ActualWidth ?? 1360) > 1000 && (Window.GetWindow(this)?.ActualHeight ?? 820) <= 950;
    private readonly DataGrid events = new() { IsReadOnly = true, AutoGenerateColumns = false, Height = 180,
        SelectionMode = DataGridSelectionMode.Single, CanUserAddRows = false, Margin = new(0, 8, 0, 8) };
    private readonly StackPanel details = new();
    private readonly TextBlock message = Label("");
    private readonly TextBox search = new() { MinWidth = 170, Padding = new(6) };
    private readonly ComboBox status = new() { MinWidth = 100, ItemsSource = new[] { "All statuses", "Draft", "Preparing", "Ready for Event", "Live", "Completed", "Archived" } };

    public EventsView(EventCatalogWorkspace? workspace)
    {
        model = workspace;
        showDetails = model?.ActiveEvent != null;
        Children.Add(catalog); Children.Add(details);
        var heading = new DockPanel { Margin = new(0, 0, 0, 17) };
        var title = EventsDesign.Text("Events", 25, 800); title.LineHeight = 33.75;
        var headingDescription = EventsDesign.Text("Prepare, synchronize, and operate events across your hall setups.", 12, 400, EventsDesign.Muted); headingDescription.TextWrapping = TextWrapping.Wrap;
        var headingContent = EventsDesign.Stack(title, EventsDesign.Gap(headingDescription, 5));
        DockPanel.SetDock(headingContent, Dock.Left); heading.Children.Add(headingContent);
        heading.LastChildFill = false;
        var create = EventsDesign.Button("Create event", () => ShowCreateDialog(), "primary", "plus");
        DockPanel.SetDock(create, Dock.Right); heading.Children.Add(create); catalog.Children.Add(heading);
        Loaded += (_, _) => { title.FontSize = (Window.GetWindow(this)?.ActualWidth ?? 1360) <= 720 ? 21 : 25; title.LineHeight = title.FontSize * 1.35; heading.Margin = new(0, 0, 0, Compact ? 17 : 23); };
        var notice = EventsDesign.Text(model == null ? "Static Events test mode is disabled. No event service connected." : EventCatalogWorkspace.SafetyNotice, 11, 400, "#A36F00"); notice.TextWrapping = TextWrapping.Wrap;
        Children.Add(new Border { Background = EventsDesign.B("#FFF5D8"), BorderBrush = EventsDesign.B(EventsDesign.Line), BorderThickness = new(1), CornerRadius = new(6), Padding = new(12), Margin = new(0, 16, 0, 8), Child = notice });
        if (model == null) return;
        AutomationProperties.SetName(search, "Search by event, ID, date or venue…"); AutomationProperties.SetName(status, "Event status filter");
        search.Text = model.Search; status.SelectedItem = model.Status ?? "All statuses";
        search.FontFamily = EventsDesign.Font(400); search.FontSize = 13; search.Padding = new(0); search.BorderThickness = new(0); search.Background = Brushes.Transparent; search.Height = 36; search.VerticalContentAlignment = VerticalAlignment.Center;
        var searchContent = new DockPanel(); var icon = EventsDesign.Icon("search"); icon.Margin = new(0, 0, 8, 0); DockPanel.SetDock(icon, Dock.Left); searchContent.Children.Add(icon);
        var input = new Grid(); input.Children.Add(search); var hint = EventsDesign.Text("Search by event, ID, date or venue…", 13, 400, EventsDesign.Muted); hint.IsHitTestVisible = false; input.Children.Add(hint); searchContent.Children.Add(input); hint.Visibility = search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        search.TextChanged += (_, _) => hint.Visibility = search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        var searchWrap = new Border { Width = 260, MinWidth = 180, HorizontalAlignment = HorizontalAlignment.Left, Background = Brushes.White, BorderBrush = EventsDesign.B(EventsDesign.Line), BorderThickness = new(1), CornerRadius = new(6), Padding = new(11, 0, 11, 0), Child = searchContent, Margin = new(0, 0, 10, 0) };
        search.ToolTip = "Search by event name or ID";
        var filters = new StackPanel { Margin = new(0, 0, 0, 18) }; filters.Children.Add(searchWrap);
        EventsDesign.StyleCombo(status); status.HorizontalAlignment = HorizontalAlignment.Stretch; status.Margin = new(0, 10, 0, 0); filters.Children.Add(status);
        var count = EventsDesign.Text("", 12, 400, EventsDesign.Muted); count.HorizontalAlignment = HorizontalAlignment.Right; count.Margin = new(0, 10, 0, 0); filters.Children.Add(count); catalog.Children.Add(filters);
        model.PropertyChanged += UpdateCount;
        void UpdateCount(object? sender, PropertyChangedEventArgs args) => count.Text = $"{model.Events.Count} events";
        Unloaded += (_, _) => model.PropertyChanged -= UpdateCount;
        Loaded += (_, _) => { model.PropertyChanged -= UpdateCount; model.PropertyChanged += UpdateCount; UpdateCount(null, new("")); };
        status.SelectionChanged += async (_, _) => await Query();
        search.KeyDown += async (_, e) => { if (e.Key == System.Windows.Input.Key.Enter) await Query(); };
        EventsDesign.StyleLovableEventsTable(events, async e => { showDetails = true; await model.OpenAsync(e.Id); });
        AutomationProperties.SetName(events, "Test events list");
        var emptyIcon = EventsDesign.Icon("search", 32); emptyIcon.HorizontalAlignment = HorizontalAlignment.Center;
        var emptyTitle = EventsDesign.Text("No results found", 17, 700); emptyTitle.HorizontalAlignment = HorizontalAlignment.Center;
        var emptyDescription = EventsDesign.Text("Try changing your search or filters.", 13, 400, EventsDesign.Muted); emptyDescription.HorizontalAlignment = HorizontalAlignment.Center;
        empty.Children.Add(new Border { Padding = new(20, 70, 20, 70), Child = EventsDesign.Stack(emptyIcon, EventsDesign.Gap(emptyTitle, 15), EventsDesign.Gap(emptyDescription, 8)) });
        events.Margin = new(0); catalog.Children.Add(EventsDesign.Panel("Event workspace", EventsDesign.Stack(events, empty), true));
        Children.Add(message);
        Loaded += async (_, _) => { model.PropertyChanged += Changed; Render(); if (!model.HasLoaded) await model.LoadAsync(); };
        Unloaded += (_, _) => model.PropertyChanged -= Changed;
        search.TextChanged += async (_, _) => await Query();
    }
    private Task ShowCreateDialog()
    {
        var dialog = new Window { Title = "Create event", Width = 440, Height = 330, WindowStartupLocation = WindowStartupLocation.CenterOwner,
            ResizeMode = ResizeMode.NoResize, Owner = Window.GetWindow(this), Background = Brushes.White, ShowInTaskbar = false };
        var body = new StackPanel { Margin = new Thickness(24) };
        body.Children.Add(EventsDesign.Text("Create event", 18, 750));
        body.Children.Add(EventsDesign.Gap(EventsDesign.Text("New events start in Draft and must pass preparation before becoming ready.", 12, 400, EventsDesign.Muted), 6));
        var title = new TextBox { Height = 36, Margin = new Thickness(0, 18, 0, 10), Padding = new Thickness(10), ToolTip = "Event title" }; AutomationProperties.SetName(title, "Event title"); body.Children.Add(title);
        var date = new TextBox { Height = 36, Margin = new Thickness(0, 0, 0, 10), Padding = new Thickness(10), ToolTip = "Date" }; AutomationProperties.SetName(date, "Date"); body.Children.Add(date);
        var venue = new TextBox { Height = 36, Margin = new Thickness(0, 0, 0, 18), Padding = new Thickness(10), ToolTip = "Venue" }; AutomationProperties.SetName(venue, "Venue"); body.Children.Add(venue);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var cancel = EventsDesign.Button("Cancel", () => { dialog.DialogResult = false; return Task.CompletedTask; }, "outline");
        var create = EventsDesign.Button("Create draft event", () => { MessageBox.Show("Creating events is unavailable in static Demo Mode. No production event was created.", "Demo Mode", MessageBoxButton.OK, MessageBoxImage.Information); dialog.DialogResult = false; return Task.CompletedTask; }, "primary");
        actions.Children.Add(cancel); actions.Children.Add(create); body.Children.Add(actions); dialog.Content = body; dialog.ShowDialog();
        return Task.CompletedTask;
    }

    private async Task Query()
    {
        if (model == null) return;
        model.Search = search.Text; model.Status = status.SelectedItem as string is "All statuses" ? null : status.SelectedItem as string;
        await model.LoadAsync();
    }
    private void Changed(object? sender, PropertyChangedEventArgs args) => Render();
    private void Render()
    {
        if (model == null) return;
        if (!ReferenceEquals(events.ItemsSource, model.Events)) events.ItemsSource = model.Events;
        empty.Visibility = model.Events.Count == 0 && !model.IsLoading ? Visibility.Visible : Visibility.Collapsed;
        search.IsEnabled = status.IsEnabled = !model.IsLoading;
        message.Text = model.IsLoading ? "Reading static provider…" : model.Message;
        message.Visibility = Visibility.Collapsed;
        catalog.Visibility = showDetails && model.ActiveEvent != null ? Visibility.Collapsed : Visibility.Visible;
        details.Visibility = showDetails && model.ActiveEvent != null ? Visibility.Visible : Visibility.Collapsed;
        details.Children.Clear();
        if (model.ActiveEvent is not { } ev || !showDetails) return;
        var detailHeading = new DockPanel { Margin = new(0, 0, 0, Compact ? 17 : 23) };
        var back = Action("Back to events", () => { showDetails = false; Render(); return Task.CompletedTask; }); DockPanel.SetDock(back, Dock.Right); detailHeading.Children.Add(back);
        var select = EventsDesign.Button("Select event", async () => await model.OpenAsync(ev.Id), "primary", "calendar"); DockPanel.SetDock(select, Dock.Right); detailHeading.Children.Add(select);
        var detailTitle = EventsDesign.Text(ev.Name, (Window.GetWindow(this)?.ActualWidth ?? 1360) <= 720 ? 21 : 25, 800); detailTitle.LineHeight = detailTitle.FontSize * 1.35; detailTitle.TextWrapping = TextWrapping.Wrap;
        var subtitle = EventsDesign.Text($"{ev.Id} · {ev.DateRange} · {ev.Location} · TEST DATA — STATIC API", 12, 400, EventsDesign.Muted); subtitle.TextWrapping = TextWrapping.Wrap;
        detailHeading.Children.Add(EventsDesign.Stack(detailTitle, EventsDesign.Gap(subtitle, 5))); details.Children.Add(detailHeading);
        var tabs = new WrapPanel { Margin = new(0, 0, 0, 20) };
        foreach (var tab in new[] { "Summary", "Agenda", "Speakers", "Presentations", "Devices", "Readiness", "Recovery", "Audit" })
        { var b = EventsDesign.Button(tab, () => { detailTab = tab; Render(); return Task.CompletedTask; }); AutomationProperties.SetName(b, "Event details " + tab); b.Margin = new(0, 0, 8, 0); if (detailTab == tab) { b.Background = EventsDesign.B(EventsDesign.Accent); b.Foreground = EventsDesign.B(EventsDesign.Primary); } tabs.Children.Add(b); }
        details.Children.Add(tabs);
        if (detailTab == "Summary") { details.Children.Add(Summary(ev)); return; }
        if (detailTab == "Speakers")
        { var speakers = new StackPanel(); foreach (var speaker in ev.Speakers) speakers.Children.Add(new Border { Padding = new(17, 15, 17, 15), BorderBrush = EventsDesign.B(EventsDesign.Line), BorderThickness = new(0, 0, 0, 1), Child = EventsDesign.Stack(EventsDesign.Text(speaker.Name, 12, 700), EventsDesign.Gap(EventsDesign.Text($"{speaker.Id} · {ev.Talks.Count(t => t.SpeakerId == speaker.Id)} talks", 10, 400, EventsDesign.Muted), 5)) }); details.Children.Add(EventsDesign.Panel(ev.Name + " · Speakers", speakers, Compact)); return; }
        var agenda = new StackPanel { Margin = new(20) }; details.Children.Add(EventsDesign.Panel(ev.Name + " · " + detailTab, agenda, Compact));
        var dayChoices = new[] { new Choice(null, "All days") }.Concat(ev.Days.Select(d => new Choice(d.Id, $"Day {d.Number} — {d.Date:yyyy-MM-dd}"))).ToArray();
        var hallChoices = new[] { new Choice(null, "All halls") }.Concat(ev.Halls.Select(h => new Choice(h.Id, h.Name))).ToArray();
        var day = Choices("Catalog day", dayChoices, model.DayId);
        var hall = Choices("Catalog hall", hallChoices, model.HallId);
        day.SelectionChanged += (_, _) => model.Filter((day.SelectedItem as Choice)?.Id, model.HallId);
        hall.SelectionChanged += (_, _) => model.Filter(model.DayId, (hall.SelectedItem as Choice)?.Id);
        var filters = new WrapPanel(); filters.Children.Add(Field("Day", day)); filters.Children.Add(Field("Hall", hall)); agenda.Children.Add(filters);
        var sessionChoices = new[] { new Choice(null, "All sessions") }.Concat(model.VisibleSessions.Select(s => new Choice(s.Id, s.Title))).ToArray();
        var session = Choices("Catalog session", sessionChoices, model.SessionId);
        session.SelectionChanged += (_, _) => model.SelectSession((session.SelectedItem as Choice)?.Id);
        agenda.Children.Add(Field("Session", session));
        var talks = model.VisibleTalks.ToArray();
        var list = new ListBox { ItemsSource = talks, DisplayMemberPath = "Title", MaxHeight = 180, MinHeight = 65, SelectedItem = model.SelectedTalk };
        list.FontFamily = EventsDesign.Font(400); list.FontSize = 12; list.BorderBrush = EventsDesign.B(EventsDesign.Line); list.Padding = new(8);
        AutomationProperties.SetName(list, "Catalog talks");
        list.SelectionChanged += (_, _) => model.SelectTalk((list.SelectedItem as CatalogTalk)?.Id);
        agenda.Children.Add(Label(talks.Length == 0 ? "No talks match the selected day, hall and session." : $"Talks: {talks.Length}. Select a talk for its schedule and presentation summaries."));
        agenda.Children.Add(list);
        if (model.SelectedTalk is { } talk)
        {
            var s = ev.Sessions.Single(s => s.Id == talk.SessionId);
            var d = ev.Days.Single(d => d.Id == s.DayId);
            agenda.Children.Add(Label($"{talk.Id} · {ev.Speakers.Single(p => p.Id == talk.SpeakerId).Name}"));
            agenda.Children.Add(Label($"{d.Date:yyyy-MM-dd} {talk.Start:HH:mm} ({ev.Timezone}), {talk.DurationMinutes} min · {ev.Halls.Single(h => h.Id == s.HallId).Name} · {s.Title}"));
            agenda.Children.Add(Label($"Logical presentations: {talk.Presentations.Length}. No default version selected. Podium readiness unavailable."));
            foreach (var p in talk.Presentations)
                agenda.Children.Add(Label($"{p.Id} · {p.Title} · Mock versions: {string.Join(", ", p.Versions.Select(v => v.Id))}"));
        }
    }
    private UIElement Summary(CatalogEvent ev)
    {
        var width = Window.GetWindow(this)?.ActualWidth ?? 1360;
        var grid = new Grid(); grid.ColumnDefinitions.Add(new() { Width = new(width >= 1600 ? 1.7 : 1.55, GridUnitType.Star) });
        if (width > 720) { grid.ColumnDefinitions.Add(new() { Width = new(18) }); grid.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star), MinWidth = 285 }); }
        var steps = new StackPanel(); var labels = new[] { "Select event", "Import agenda and metadata", "Assign hall production setup", "Assign devices", "Synchronize files", "Review agenda changes", "Run readiness checks", "Export recovery package", "Mark Ready for Event" };
        for (int i = 0; i < labels.Length; i++)
        {
            var row = new DockPanel(); var number = EventsDesign.Text((i + 1).ToString(), 13, 400, EventsDesign.Muted); number.TextAlignment = TextAlignment.Center;
            var circle = new Border { Width = 27, Height = 27, CornerRadius = new(14), Background = EventsDesign.B(EventsDesign.Soft), Margin = new(0, 0, 15, 0), Child = number }; DockPanel.SetDock(circle, Dock.Left); row.Children.Add(circle);
            var name = EventsDesign.Text(labels[i], 12, 700); name.LineHeight = 16;
            row.Children.Add(EventsDesign.Stack(name, EventsDesign.Gap(EventsDesign.Text(i == 0 ? "Test event selected · no package created" : "Unavailable · static catalog only", 10, 400, EventsDesign.Muted), 4)));
            steps.Children.Add(new Border { Padding = new(20, 14, 20, 14), BorderBrush = EventsDesign.B(EventsDesign.Line), BorderThickness = new(0, 0, 0, i < 8 ? 1 : 0), Child = row });
        }
        grid.Children.Add(EventsDesign.Panel("Preparation workflow", steps, Compact, EventsDesign.Badge("Unavailable", false)));
        var summary = new Grid { Margin = new(20) }; summary.ColumnDefinitions.Add(new()); summary.ColumnDefinitions.Add(new());
        var pairs = new[] { ("Lifecycle", ev.Status), ("Hall setup", string.Join(", ", ev.Halls.Select(h => h.Name))), ("Presentations", EventsDesign.LovablePresentationCount(ev).ToString()), ("Speakers", ev.Speakers.Length.ToString()), ("Official agenda", "Not connected"), ("Local overrides", "Unavailable"), ("Timezone", ev.Timezone), ("Days", string.Join("; ", ev.Days.Select(d => $"Day {d.Number}: {d.Date:MMM dd}"))) };
        for (int i = 0; i < pairs.Length; i++)
        {
            summary.RowDefinitions.Add(new() { Height = GridLength.Auto }); var key = EventsDesign.Text(pairs[i].Item1, 11, 400, EventsDesign.Muted); key.Margin = new(0, 0, 12, i < pairs.Length - 1 ? 12 : 0); Grid.SetRow(key, i); summary.Children.Add(key);
            var value = EventsDesign.Text(pairs[i].Item2, 11, 600); value.TextWrapping = TextWrapping.Wrap; value.TextAlignment = TextAlignment.Right; Grid.SetRow(value, i); Grid.SetColumn(value, 1); summary.Children.Add(value);
        }
        var text = EventsDesign.Text("Podium readiness and transfers unavailable. No real files verified.", 12, 400, EventsDesign.Muted); text.TextWrapping = TextWrapping.Wrap;
        var readiness = EventsDesign.Stack(EventsDesign.Badge("Unavailable", false), EventsDesign.Gap(text, 16)); readiness.Margin = new(20);
        var review = EventsDesign.Button("Review readiness", () => Task.CompletedTask, "outline"); review.IsEnabled = false; readiness.Children.Add(EventsDesign.Gap(review, 16));
        var side = EventsDesign.Stack(EventsDesign.Panel("Event summary", summary, Compact), EventsDesign.Gap(EventsDesign.Panel("Readiness", readiness, Compact), 16));
        if (width <= 720) { grid.RowDefinitions.Add(new()); grid.RowDefinitions.Add(new()); Grid.SetRow(side, 1); side.Margin = new(0, 18, 0, 0); } else Grid.SetColumn(side, 2);
        grid.Children.Add(side); return grid;
    }
    private static ComboBox Choices(string name, Choice[] choices, string? selected)
    {
        var combo = new ComboBox { ItemsSource = choices, DisplayMemberPath = "Name", MinWidth = 175, SelectedItem = choices.First(c => c.Id == selected) };
        EventsDesign.StyleCombo(combo);
        AutomationProperties.SetName(combo, name); return combo;
    }
    private static UIElement Field(string title, UIElement input)
    { var p = new StackPanel { Margin = new(0, 6, 14, 6) }; p.Children.Add(Label(title)); p.Children.Add(input); return p; }
    private static TextBlock Label(string text, double size = 12) { var t = EventsDesign.Text(text, size, 400, EventsDesign.Muted); t.TextWrapping = TextWrapping.Wrap; t.Margin = new(0, 5, 0, 5); return t; }
    private static Button Action(string name, Func<Task> action)
    {
        var b = EventsDesign.Button(name, action, "outline"); b.Margin = new(0, 0, 10, 0); return b;
    }
    private sealed record Choice(string? Id, string Name);
}
