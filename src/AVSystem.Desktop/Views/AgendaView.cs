using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media.Effects;
using AVSystem.Core.Events;
using AVSystem.Infrastructure.Events;

namespace AVSystem.Desktop.Views;

// Dedicated Agenda surface mapped to the Lovable AgendaPage. It consumes the gated
// catalog while keeping official agenda ownership outside the desktop application.
public sealed partial class AgendaView : StackPanel
{
    private readonly DemoConferenceWorkspace model;
    private readonly Func<bool> canShiftAgenda;
    private bool loaded;
    private string search = string.Empty;
    private TextBox? searchBox;
    private StackPanel? rowsHost;
    private readonly DemoAgendaAssignments assignments;
    private Dictionary<string,List<CatalogSpeaker>> additions = new();
    private readonly DemoAgendaSchedule schedule;
    private List<AgendaEdit> history = [];
    private string? selectedTalkId;
    private TalkLocation? navigationLocation;

    public AgendaView(DemoConferenceWorkspace model, Func<bool> canShiftAgenda,
        Func<TalkNavigation?>? consumeNavigation = null, Func<string, string, bool>? authorize = null,
        Action<TalkNavigation>? navigationCompleted = null, Func<AgendaOperatorIdentity>? currentOperator = null)
    {
        this.model = model;
        this.canShiftAgenda = canShiftAgenda;
        // This view is reachable only through the gated Demo catalog. The override
        // lets native acceptance runs use a disposable database, not operator data.
        var databasePath = Environment.GetEnvironmentVariable("TECHNITE_DEMO_AGENDA_DB");
        if (string.IsNullOrWhiteSpace(databasePath))
            databasePath = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Technite", "Demo", "agenda-assignments.sqlite");
        assignments = new(databasePath);
        schedule = new(databasePath, currentOperator);
        Margin = new(0, 0, 0, 20);
        Loaded += async (_, _) =>
        {
            if (loaded) return;
            loaded = true;
            var request = consumeNavigation?.Invoke();
            try
            {
                if (model.Catalog is null) await model.LoadAsync();
                if (model.Catalog is null) throw new InvalidOperationException("The requested event is unavailable.");
                additions = await assignments.ReadAsync(model.Catalog.Id);
                if (!IsLoaded) return; // A replacement page must retain the unacknowledged request.
                if (request is not null)
                {
                    navigationLocation = SpeakersQuery.Resolve(model.Catalog, DemoAgendaSchedule.Effective(model.Catalog,
                        additions, schedule.History(model.Catalog.Id)).Values, request, authorize ?? ((_, _) => false));
                    selectedTalkId = navigationLocation.Talk.TalkId;
                    search = "";
                }
                Render();
                AutomationProperties.SetItemStatus(this, selectedTalkId is null ? "" : "Selected talk " + selectedTalkId);
                if (request?.Action == TalkNavigationAction.EditAgenda && navigationLocation is { } editTarget)
                {
                    if (!canShiftAgenda()) throw new UnauthorizedAccessException("The operator is not authorized to edit agenda items.");
                    await EditSchedule(editTarget.Talk, request.SpeakerId);
                }
                if (request is not null) navigationCompleted?.Invoke(request);
            }
            catch (Exception error) when (request is not null && error is InvalidOperationException or UnauthorizedAccessException)
            {
                if (!IsLoaded) return;
                Children.Clear(); Children.Add(EventsDesign.Text(error.Message, 12));
                navigationCompleted?.Invoke(request!);
            }
            catch (Exception error)
            {
                if (!IsLoaded) return;
                System.Diagnostics.Trace.TraceError("Agenda action: {0}", error);
                Children.Add(EventsDesign.Text("Unable to open the local agenda: " + error.Message, 12));
                if (request is not null) navigationCompleted?.Invoke(request);
            }
        };
    }

    private void Render()
    {
        Children.Clear();
        if (model.Catalog is null) { Children.Add(EventsDesign.Text("Loading demo catalog…", 16, 700)); return; }

        var heading = new DockPanel { LastChildFill = false };
        var actions = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right };
        history = schedule.History(model.Catalog.Id);
        var review = EventsDesign.Button($"Review {history.Count} changes", ReviewChanges, "outline", "alert-triangle");
        var add = EventsDesign.Button("Add speaker", () => EditSchedule(null), "primary", "plus");
        var reviewCaption = (StackPanel)review.Content;
        reviewCaption.Children.RemoveAt(0);
        reviewCaption.Children.Insert(0, AgendaIcon("M10.3 3.9a2 2 0 0 1 3.4 0l8 14a2 2 0 0 1-1.7 3H4a2 2 0 0 1-1.7-3z M12 9v4 M12 17h.01"));
        review.Margin = new(0, 0, 8, 0);
        actions.VerticalAlignment = VerticalAlignment.Center;
        actions.Children.Add(review); actions.Children.Add(add);
        DockPanel.SetDock(actions, Dock.Right); heading.Children.Add(actions);
        heading.Children.Add(EventsDesign.Stack(EventsDesign.Text("Agenda", 25, 800), EventsDesign.Gap(EventsDesign.Text("Official agenda and local live-execution changes for the current event.", 12, 400, EventsDesign.Muted), 5)));
        Children.Add(heading);

        var toolbar = new WrapPanel { Margin = new(0, 17, 0, 18) };
        searchBox = new TextBox { Padding = new(0), VerticalContentAlignment = VerticalAlignment.Center, FontFamily = EventsDesign.Font(400), FontSize = 12, Foreground = EventsDesign.B(EventsDesign.Fg), Background = Brushes.Transparent, BorderThickness = new(0), Text = search };
        AutomationProperties.SetName(searchBox, "Search speakers or talks…");
        var searchHost = new Grid();
        searchHost.Children.Add(searchBox);
        var placeholder = EventsDesign.Text("Search speakers or talks…", 12, 400, EventsDesign.Muted);
        placeholder.VerticalAlignment = VerticalAlignment.Center; placeholder.IsHitTestVisible = false;
        searchHost.Children.Add(placeholder);
        void UpdatePlaceholder() => placeholder.Visibility = string.IsNullOrEmpty(searchBox.Text) ? Visibility.Visible : Visibility.Collapsed;
        searchBox.TextChanged += (_, _) => { search = searchBox.Text; UpdatePlaceholder(); RefreshRows(); };
        searchBox.GotKeyboardFocus += (_, _) => placeholder.Visibility = Visibility.Collapsed;
        searchBox.LostKeyboardFocus += (_, _) => UpdatePlaceholder();
        UpdatePlaceholder();
        var searchContents = new DockPanel();
        var magnifier = EventsDesign.Icon("search"); magnifier.Margin = new(0, 0, 8, 0);
        searchContents.Children.Add(magnifier); searchContents.Children.Add(searchHost);
        var field = new Border { Width = 260, Height = 38, Background = Brushes.White, BorderBrush = EventsDesign.B(EventsDesign.Line), BorderThickness = new(1), CornerRadius = new(6), Padding = new(11,0,11,0), Child = searchContents };
        toolbar.Children.Add(field);
        var snapshot = LiveStatus("Snapshot 04 · 09:45 EET", "teal"); snapshot.Height = 38; snapshot.Margin = new(10, 0, 0, 0); toolbar.Children.Add(snapshot);
        toolbar.SizeChanged += (_, _) => field.Width = Window.GetWindow(this)?.ActualWidth <= 720
            ? Math.Max(180, toolbar.ActualWidth - snapshot.DesiredSize.Width) : 260;
        Children.Add(toolbar);

        rowsHost = new StackPanel();
        var panel = EventsDesign.Panel("Session 01 · Opening keynotes", BuildAgendaTable(rowsHost), compact: true);
        if (navigationLocation is { } location)
        {
            var header = (DockPanel)((Border)((StackPanel)panel.Child).Children[0]).Child;
            ((TextBlock)header.Children[header.Children.Count - 1]).Text =
                $"Day {location.Day.Number} · {location.Hall.Name} · {location.Session.Title}";
        }
        var panelHeader = (DockPanel)((Border)((StackPanel)panel.Child).Children[0]).Child;
        panelHeader.Children.Insert(0, AgendaIcon("M10 6h11 M10 12h11 M10 18h11 M3 5l1-1v4 M3 8h2 M3 16a1 1 0 1 1 2 0l-2 3h2"));
        Children.Add(panel);
        var footer = new DockPanel { Margin = new(0,20,0,0) };
        footer.Children.Add(EventsDesign.Text("Local demo · " + model.Catalog.Name, 9, 400, EventsDesign.Muted));
        var brand = EventsDesign.Text("Technite AV Operations · Prototype", 9, 400, EventsDesign.Muted);
        DockPanel.SetDock(brand, Dock.Right); footer.Children.Add(brand);
        var sync = EventsDesign.Text("Not synchronized · " + model.Catalog.Timezone, 9, 400, EventsDesign.Muted);
        sync.HorizontalAlignment = HorizontalAlignment.Center; footer.Children.Add(sync); Children.Add(footer);
        RefreshRows();
    }

    private UIElement BuildAgendaTable(StackPanel host)
    {
        var header = RowGrid();
        header.MinHeight = 40.5;
        var headings = new[] { "Time", "Speaker & presentation", "Duration", "Execution", "File status", "Actions" };
        for (var i = 0; i < headings.Length; i++) AddCell(header, EventsDesign.Text(headings[i], 10, 650, EventsDesign.Muted), i, true);
        host.Children.Add(new Border { Background = EventsDesign.B(EventsDesign.Soft), BorderBrush = EventsDesign.B(EventsDesign.Line), BorderThickness = new(0, 0, 0, 1), Child = header });
        return host;
    }

    private void RefreshRows()
    {
        if (rowsHost is null || model.Catalog is null) return;
        while (rowsHost.Children.Count > 1) rowsHost.Children.RemoveAt(1);
        var slots = DemoAgendaSchedule.Effective(model.Catalog, additions, history);
        var talks = slots.Values.Where(t => (t.Title + " " + string.Join(" ",t.Speakers.Select(s=>s.Name))).Contains(search,StringComparison.OrdinalIgnoreCase))
            .OrderBy(t=>model.Catalog.Days.Single(d=>d.Id==model.Catalog.Sessions.Single(s=>s.Id==t.SessionId).DayId).Date).ThenBy(t=>t.Start).ToArray();
        foreach (var talk in talks)
        {
            var index = model.Catalog.Talks.IndexOf(model.Catalog.Talks.FirstOrDefault(t=>t.Id==talk.TalkId)!);
            var speaker = string.Join(", ",talk.Speakers.Select(s=>s.Name));
            var day = model.Catalog.Days.Single(d=>d.Id==model.Catalog.Sessions.Single(s=>s.Id==talk.SessionId).DayId);
            var (fileStatus, version) = index switch { 0 => ("Available", "v3"), 1 => ("Available", "v2"), 2 => ("Failed", "v1"), 3 => ("Available", "v1"), _ => ("Queued", "v2") };
            var execution = index == 0 ? "Live" : model.States.TryGetValue(talk.TalkId, out var saved) && saved.Status is "Absent" or "Skipped" ? saved.Status : "Planned";
            var row = RowGrid();
            AddCell(row, EventsDesign.Stack(EventsDesign.Text(talk.Start.ToString("HH:mm"), 11, 700), EventsDesign.Gap(EventsDesign.Text(day.Date.ToString("dd MMM"), 10, 400, EventsDesign.Muted), 5)), 0);
            AddCell(row, EventsDesign.Stack(EventsDesign.Text(speaker, 11, 700), EventsDesign.Gap(EventsDesign.Text(talk.Title, 10, 400, EventsDesign.Muted), 5)), 1);
            AddCell(row, EventsDesign.Text($"{(talk.End-talk.Start).TotalMinutes} min", 11), 2);
            AddCell(row, LiveStatus(execution, execution switch { "Live" => "live", "Planned" => "teal", _ => "neutral" }), 3);
            AddCell(row, index < 0 ? LiveStatus("No presentation","neutral") : LiveStatus($"{fileStatus} · {version}", fileStatus switch { "Failed" => "critical", "Queued" => "warning", _ => "success" }), 4);
            var actions = new WrapPanel();
            var edit = EventsDesign.Button("Edit", () => EditSchedule(talk), "ghost");
            AutomationProperties.SetAutomationId(edit, "AgendaTalk:" + talk.TalkId);
            AutomationProperties.SetItemStatus(edit, talk.TalkId == selectedTalkId ? "Selected" : "");
            var skip = EventsDesign.Button("Skip", async () => { await model.SetStatusAsync(talk.TalkId, "Skipped"); Render(); }, "outline");
            var absent = EventsDesign.Button("Absent", async () => { await model.SetStatusAsync(talk.TalkId, "Absent"); Render(); }, "outline");
            skip.IsEnabled = absent.IsEnabled = index >= 0;
            AutomationProperties.SetName(edit, "Edit agenda item " + talk.TalkId); AutomationProperties.SetName(skip, "Skip agenda item " + talk.TalkId); AutomationProperties.SetName(absent, "Mark agenda item absent " + talk.TalkId);
            edit.Margin = skip.Margin = absent.Margin = new(0, 0, 4, 0); actions.Children.Add(edit); actions.Children.Add(skip); actions.Children.Add(absent);
            AddCell(row, actions, 5);
            var container = new Border { BorderBrush = EventsDesign.B(EventsDesign.Line), BorderThickness = new(0, 0, 0, 1), Child = row };
            AutomationProperties.SetAutomationId(container, "AgendaTalk:" + talk.TalkId);
            if (talk.TalkId == selectedTalkId)
            {
                container.Background = EventsDesign.B(EventsDesign.Accent);
                AutomationProperties.SetItemStatus(container, "Selected");
                container.Loaded += (_, _) => container.Dispatcher.BeginInvoke(new Action(() => container.BringIntoView()));
            }
            rowsHost!.Children.Add(container);
        }
        if (talks.Length == 0) rowsHost!.Children.Add(new Border { Padding = new(20, 70, 20, 70), Child = EventsDesign.Text("No results found", 17, 700, EventsDesign.Fg), HorizontalAlignment = HorizontalAlignment.Stretch });
    }


    private static Grid RowGrid()
    {
        var grid = new Grid { MinHeight = 67.5 };
        foreach (var width in new[] { .081, .305, .094, .12, .147, .253 }) grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(width, GridUnitType.Star) });
        return grid;
    }

    private static void AddCell(Grid row, UIElement content, int column, bool header = false)
    {
        if (content is FrameworkElement element) { element.Margin = new(17, 13, 17, 13); element.VerticalAlignment = VerticalAlignment.Center; }
        Grid.SetColumn(content, column); row.Children.Add(content);
    }

    private static Viewbox AgendaIcon(string geometry, string color = EventsDesign.Fg)
    {
        var canvas = new Canvas { Width = 24, Height = 24 };
        canvas.Children.Add(new Path { Data = Geometry.Parse(geometry), Stroke = EventsDesign.B(color), StrokeThickness = 2, StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round });
        return new Viewbox { Width = 16, Height = 16, Margin = new(0,0,8,0), VerticalAlignment = VerticalAlignment.Center, Child = canvas };
    }

    private static Border LiveStatus(string value, string tone)
    {
        var (background, foreground) = tone switch
        {
            "success" => ("#E0F7EB", "#007049"), "critical" => ("#FFECE9", "#D03739"), "live" => ("#FFEEE0", "#D3501F"), "warning" => ("#FFF5D8", "#A36F00"), "teal" => ("#DAF3F4", "#005B66"), _ => ("#EEF1F4", "#69727F")
        };
        var content = new StackPanel { Orientation = Orientation.Horizontal };
        content.Children.Add(new Ellipse { Width = 5, Height = 5, Fill = EventsDesign.B(foreground), Margin = new(0, 0, 5, 0), VerticalAlignment = VerticalAlignment.Center });
        var text = EventsDesign.Text(value, 10, 650, foreground); text.LineHeight = 16; content.Children.Add(text);
        return new Border { Background = EventsDesign.B(background), Padding = new(7, 3, 7, 3), CornerRadius = new(4), Child = content, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
    }

    private Task ReviewChanges()
    {
        var items = new StackPanel { Margin = new(20) };
        if (history.Count == 0) items.Children.Add(EventsDesign.Text("No local agenda changes are waiting for review.", 12, 400, EventsDesign.Muted));
        foreach (var item in history)
        {
            var talk = item.After;
            items.Children.Add(new Border { Padding = new(0, 0, 0, 12), Margin = new(0, 0, 0, 12), BorderBrush = EventsDesign.B(EventsDesign.Line), BorderThickness = new(0, 0, 0, 1),
                Child = EventsDesign.Stack(EventsDesign.Text($"{talk.Start:HH\\:mm} · {talk.Title}", 12, 700),
                    EventsDesign.Text($"{string.Join(", ", talk.Speakers.Select(s => s.Name))} · {item.Intent}", 10, 400, EventsDesign.Muted)) });
        }
        var close = EventsDesign.Button("Close", () => Task.CompletedTask, "outline");
        var window = CreateDialog("Official agenda changes", items, close);
        close.Click += (_, _) => window.Close();
        window.ShowDialog();
        return Task.CompletedTask;
    }

    private Task EditSchedule(AgendaSlot? current, string? editingSpeakerId = null)
    {
        if (model.Catalog is null) return Task.CompletedTask;
        var isNew = current is null;
        var catalog = model.Catalog;
        var source = current ?? new AgendaSlot("LOCAL-TALK-" + Guid.NewGuid().ToString("N"), "", model.Catalog.Sessions[0].Id,
            new TimeOnly(10, 0), new TimeOnly(10, 20), [], "");
        var root = new StackPanel { Margin = new(24, 16, 24, 16) };
        var name = Input("Speaker full name");
        var professionalTitle = Input("Professional title");
        var presentation = Input("Presentation title");
        var originalSpeaker = source.Speakers.FirstOrDefault(s => s.Id == editingSpeakerId) ?? source.Speakers.FirstOrDefault();
        name.Text = originalSpeaker?.Name ?? "";
        professionalTitle.Text = originalSpeaker?.Title ?? "";
        AutomationProperties.SetItemStatus(presentation, source.TalkId);
        presentation.Text = source.Title;

        var speakerChoices = catalog.Speakers.Concat(additions.Values.SelectMany(x => x))
            .Concat(history.AsEnumerable().Reverse().SelectMany(edit => edit.After.Speakers))
            .Concat(source.Speakers).DistinctBy(s => s.Id).ToArray();
        var existing = Picker("Existing speaker", speakerChoices.Select(s => new Option<CatalogSpeaker>(s, s.Name)));
        existing.SelectedItem = existing.Items.Cast<Option<CatalogSpeaker>>().FirstOrDefault(s => s.Value.Id == originalSpeaker?.Id);
        AutomationProperties.SetItemStatus(existing, originalSpeaker?.Id ?? "");
        var newMode = Segment("New speaker");
        var existingMode = Segment("Existing speaker");
        newMode.IsChecked = isNew;
        existingMode.IsChecked = !isNew;
        var existingField = Field("Select existing speaker *", existing);
        var speakerSearch = Input("Search existing speakers");
        var searchField = Field("Search existing speakers", speakerSearch);
        speakerSearch.TextChanged += (_, _) =>
        {
            var selected = Selected<CatalogSpeaker>(existing);
            existing.ItemsSource = speakerChoices.Where(s => s.Name.Contains(speakerSearch.Text.Trim(), StringComparison.OrdinalIgnoreCase))
                .Select(s => new Option<CatalogSpeaker>(s, s.Name)).ToArray();
            existing.SelectedItem = existing.Items.Cast<Option<CatalogSpeaker>>().FirstOrDefault(s => s.Value.Id == selected?.Id);
        };
        void RefreshSpeaker()
        {
            var useExisting = existingMode.IsChecked == true;
            searchField.Visibility = existingField.Visibility = useExisting ? Visibility.Visible : Visibility.Collapsed;
            name.IsReadOnly = professionalTitle.IsReadOnly = useExisting;
            if (useExisting)
            {
                var person = Selected<CatalogSpeaker>(existing);
                name.Text = person?.Name ?? "";
                professionalTitle.Text = person?.Title ?? "";
            }
        }
        existing.SelectionChanged += (_, _) => RefreshSpeaker();
        existingMode.Checked += (_, _) => RefreshSpeaker();
        newMode.Checked += (_, _) => { name.Clear(); professionalTitle.Clear(); RefreshSpeaker(); };
        RefreshSpeaker();

        var day = Picker("Day", catalog.Days.Select(d => new Option<CatalogDay>(d, $"Day {d.Number} — {d.Date:dd MMM}")));
        var hall = Picker("Hall", catalog.Halls.Select(h => new Option<CatalogHall>(h, h.Name)));
        var session = Picker("Session", Array.Empty<Option<CatalogSession>>());
        var initialSession = catalog.Sessions.Single(s => s.Id == source.SessionId);
        day.SelectedItem = day.Items.Cast<Option<CatalogDay>>().Single(d => d.Value.Id == initialSession.DayId);
        hall.SelectedItem = hall.Items.Cast<Option<CatalogHall>>().Single(h => h.Value.Id == initialSession.HallId);
        void RefreshSessions()
        {
            var preferred = Selected<CatalogSession>(session)?.Id ?? source.SessionId;
            var sessions = catalog.Sessions.Where(s => s.DayId == Selected<CatalogDay>(day)?.Id && s.HallId == Selected<CatalogHall>(hall)?.Id)
                .Select(s => new Option<CatalogSession>(s, s.Title)).ToArray();
            session.ItemsSource = sessions;
            session.SelectedItem = sessions.FirstOrDefault(s => s.Value.Id == preferred) ?? sessions.FirstOrDefault();
            session.IsEnabled = sessions.Length > 0;
        }
        day.SelectionChanged += (_, _) => RefreshSessions(); hall.SelectionChanged += (_, _) => RefreshSessions(); RefreshSessions();
        var start = Input("Start time", source.Start.ToString("HH:mm"));
        var end = Input("End time", source.End.ToString("HH:mm"));
        var duration = EventsDesign.Text("Duration: --", 11, 650, EventsDesign.Primary);
        void RefreshDuration() { duration.Text = TimeOnly.TryParse(start.Text, out var a) && TimeOnly.TryParse(end.Text, out var b) && b > a ? $"Duration: {(b - a).TotalMinutes:0} minutes" : "Duration: --"; }
        start.TextChanged += (_, _) => RefreshDuration(); end.TextChanged += (_, _) => RefreshDuration(); RefreshDuration();
        var notes = Input("Notes", source.Notes);
        notes.AcceptsReturn = true;
        notes.TextWrapping = TextWrapping.Wrap;
        notes.VerticalContentAlignment = VerticalAlignment.Stretch;
        notes.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        notes.Height = 64;
        var eventField = Input("Event", catalog.Name);
        eventField.IsReadOnly = true;
        var feedback = EventsDesign.Text("", 12, 600, "#D03739");
        feedback.TextWrapping = TextWrapping.Wrap;
        feedback.Visibility = Visibility.Collapsed;
        root.Children.Add(EventsDesign.Text("Speaker information", 14, 700));
        var segments = Columns(newMode, existingMode, 4);
        root.Children.Add(new Border { Background = EventsDesign.B(EventsDesign.Soft), CornerRadius = new(6), Padding = new(4), Margin = new(0, 8, 0, 12), Child = segments });
        root.Children.Add(searchField);
        root.Children.Add(existingField);
        root.Children.Add(Field("Full name *", name));
        root.Children.Add(Field("Professional title *", professionalTitle));
        var titleField = Field("Talk title *", presentation);
        if (!isNew) root.Children.Add(titleField);
        root.Children.Add(new Border { Height = 1, Background = EventsDesign.B(EventsDesign.Line), Margin = new(0, 4, 0, 12) });
        root.Children.Add(EventsDesign.Gap(EventsDesign.Text("Agenda assignment", 14, 700), 0));
        root.Children.Add(Field("Event", eventField));
        root.Children.Add(Columns(Field("Day *", day), Field("Hall *", hall)));
        root.Children.Add(Field("Session", session));
        var timeFields = Columns(Field("Start time *", ClockField(start)), Field("End time *", ClockField(end)));
        var notesField = Field("Notes (optional)", notes);
        var existingTalk = Segment("Existing talk");
        var newTalk = Segment("New talk");
        newTalk.IsChecked = true;
        var talkPicker = Picker("Select existing talk", Array.Empty<Option<AgendaSlot>>());
        var talkField = Field("Select existing talk *", talkPicker);
        var assigned = Input("Current assigned speakers");
        assigned.IsReadOnly = true;
        var assignedField = Field("Current assigned speakers", assigned);
        var emptyTalks = EventsDesign.Text("No existing talks in this session. Select New talk to create one.", 12, 400, EventsDesign.Muted);
        var draft = (Title: presentation.Text, Start: start.Text, End: end.Text);
        var slots = DemoAgendaSchedule.Effective(catalog, additions, history);
        var insertion = Picker("Insert talk", Array.Empty<Option<AgendaPosition>>());
        var timing = Picker("Scheduling mode", new[]
        {
            new Option<AgendaTiming>(AgendaTiming.AvailableSlot, "Use available time slot"),
            new Option<AgendaTiming>(AgendaTiming.ShiftFollowing, "Shift following talks"),
            new Option<AgendaTiming>(AgendaTiming.Manual, "Set time manually")
        });
        timing.SelectedIndex = 0;
        var minutes = Input("Talk duration (minutes)", "20");
        var insertionFields = EventsDesign.Stack(Field("Insert talk", insertion),
            Columns(Field("Scheduling mode", timing), Field("Duration (minutes)", minutes)));
        var previewRows = new StackPanel();
        var previewError = EventsDesign.Text("", 11, 600, "#D03739");
        previewError.TextWrapping = TextWrapping.Wrap;
        var confirmShift = new CheckBox { Content = "I confirm the proposed shifts to following talks.",
            FontFamily = EventsDesign.Font(400), FontSize = 12, Margin = new(0, 8, 0, 0) };
        var preview = EventsDesign.Stack(EventsDesign.Text("Session order preview", 14, 700), previewRows, previewError, confirmShift);
        var updatingTiming = false;
        var previewSpeakerId = "LOCAL-SPK-" + Guid.NewGuid().ToString("N");
        var protectedStates = new HashSet<string>(["Active", "Live", "Running", "Presenting", "Completed", "Finished", "Closed"], StringComparer.OrdinalIgnoreCase);
        bool MayShift(AgendaSlot talk) => canShiftAgenda() && model.Catalog.Id == catalog.Id && catalog.Status != "Completed" &&
            (!model.States.TryGetValue(talk.TalkId, out var state) || !protectedStates.Contains(state.Status));
        AgendaTiming TimingMode() => ((Option<AgendaTiming>)timing.SelectedItem).Value;
        AgendaInsertion Proposal(bool confirmed = false) =>
            new(Selected<AgendaPosition>(insertion) ?? new(AgendaPositionKind.End), TimingMode(), confirmed);

        void RefreshPreview()
        {
            if (!isNew || updatingTiming || existingTalk.IsChecked == true) return;
            confirmShift.IsChecked = false;
            confirmShift.Visibility = Visibility.Collapsed;
            previewRows.Children.Clear();
            previewError.Text = "";
            if (Selected<CatalogSession>(session) is not { } selected)
            {
                previewError.Text = "Select a session to preview its talk order.";
                return;
            }
            IReadOnlyList<AgendaSlot> changes = [];
            AgendaSlot? proposed = null;
            var currentTalks = AgendaInsertionPlanner.InSession(slots.Values, selected.Id);
            try
            {
                if (!TimeOnly.TryParse(start.Text, out var begin) || !TimeOnly.TryParse(end.Text, out var finish) || finish <= begin)
                    throw new InvalidOperationException("Enter valid start and end times and a positive duration.");
                var speaker = Selected<CatalogSpeaker>(existing);
                if (existingMode.IsChecked != true || speaker is null)
                    speaker = new(previewSpeakerId, string.IsNullOrWhiteSpace(name.Text) ? "Speaker not entered" : name.Text.Trim());
                proposed = source with { SessionId = selected.Id, Start = begin, End = finish,
                    Title = string.IsNullOrWhiteSpace(presentation.Text) ? "Untitled talk" : presentation.Text.Trim(), Speakers = [speaker] };
                changes = DemoAgendaSchedule.PreviewInsertion(catalog, slots, proposed, Proposal(), MayShift);
                confirmShift.Visibility = changes.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
            }
            catch (InvalidOperationException error) { previewError.Text = error.Message; }
            var changed = changes.ToDictionary(t => t.TalkId);
            var ordered = AgendaInsertionPlanner.InSession(currentTalks.Select(t => changed.GetValueOrDefault(t.TalkId, t))
                .Concat(proposed is null ? [] : [proposed]), selected.Id);
            if (ordered.Length == 0) previewRows.Children.Add(EventsDesign.Text("No scheduled talks.", 11, 400, EventsDesign.Muted));
            for (var i = 0; i < ordered.Length; i++)
            {
                var talk = ordered[i];
                var isProposed = !slots.TryGetValue(talk.TalkId, out var original);
                var label = EventsDesign.Text($"{i + 1}. {talk.Title} · {string.Join(", ", talk.Speakers.Select(s => s.Name))}", 11, 600);
                label.TextWrapping = TextWrapping.Wrap;
                var times = $"{talk.Start:HH:mm}–{talk.End:HH:mm} · {(talk.End - talk.Start).TotalMinutes:0.##} min";
                var detail = isProposed ? (changed.ContainsKey(talk.TalkId) ? "New talk · " : "New talk (conflict) · ") + times : changed.ContainsKey(talk.TalkId)
                    ? $"Current {original!.Start:HH:mm}–{original.End:HH:mm} → Proposed {times}" : times;
                var timeLabel = EventsDesign.Text(detail, 11, 400, isProposed ? EventsDesign.Primary : EventsDesign.Muted);
                timeLabel.TextWrapping = TextWrapping.Wrap;
                previewRows.Children.Add(new Border { Padding = new(8, 4, 8, 4), Margin = new(0, 2, 0, 0), CornerRadius = new(4),
                    Background = isProposed ? EventsDesign.B(EventsDesign.Soft) : Brushes.Transparent,
                    Child = EventsDesign.Stack(label, timeLabel) });
            }
        }

        void SuggestTiming(bool usePosition)
        {
            if (updatingTiming || !isNew || existingTalk.IsChecked == true) return;
            updatingTiming = true;
            try
            {
                if (usePosition && Selected<CatalogSession>(session) is { } selected)
                {
                    var suggested = AgendaInsertionPlanner.Suggest(selected, AgendaInsertionPlanner.InSession(slots.Values, selected.Id), Proposal().Position);
                    start.Text = suggested?.ToString("HH:mm") ?? "";
                }
                if (TimeOnly.TryParse(start.Text, out var from) && int.TryParse(minutes.Text, out var length) && length is > 0 and < 1440)
                    end.Text = AgendaInsertionPlanner.AddDuration(from, TimeSpan.FromMinutes(length)).ToString("HH:mm");
                else end.Clear();
            }
            catch (InvalidOperationException) { end.Clear(); }
            finally { updatingTiming = false; }
            RefreshPreview();
        }
        void DisplayTalk()
        {
            var assigning = existingTalk.IsChecked == true;
            var picked = Selected<AgendaSlot>(talkPicker);
            var details = assigning && picked is null ? Visibility.Collapsed : Visibility.Visible;
            talkField.Visibility = assigning && talkPicker.HasItems ? Visibility.Visible : Visibility.Collapsed;
            emptyTalks.Visibility = assigning && !talkPicker.HasItems ? Visibility.Visible : Visibility.Collapsed;
            assignedField.Visibility = assigning ? details : Visibility.Collapsed;
            titleField.Visibility = timeFields.Visibility = duration.Visibility = details;
            notesField.Visibility = assigning ? Visibility.Collapsed : Visibility.Visible;
            insertionFields.Visibility = preview.Visibility = assigning ? Visibility.Collapsed : Visibility.Visible;
            presentation.IsReadOnly = start.IsReadOnly = end.IsReadOnly = assigning;
            updatingTiming = true;
            presentation.Text = assigning ? picked?.Title ?? "" : draft.Title;
            start.Text = assigning ? picked?.Start.ToString("HH:mm") ?? "" : draft.Start;
            end.Text = assigning ? picked?.End.ToString("HH:mm") ?? "" : draft.End;
            updatingTiming = false;
            assigned.Text = picked is null ? "" : string.Join(", ", picked.Speakers.Select(s => s.Name));
        }
        void RefreshTalks()
        {
            var previous = Selected<AgendaSlot>(talkPicker)?.TalkId;
            var selectedSessionId = Selected<CatalogSession>(session)?.Id;
            var choices = slots.Values.Where(t => t.SessionId == selectedSessionId).OrderBy(t => t.Start)
                .Select(t => new Option<AgendaSlot>(t, $"{t.Start:HH:mm}–{t.End:HH:mm} · {t.Title}")).ToArray();
            talkPicker.ItemsSource = choices;
            talkPicker.SelectedItem = choices.FirstOrDefault(t => t.Value.TalkId == previous);
            var oldPosition = Selected<AgendaPosition>(insertion);
            var positions = new List<Option<AgendaPosition>> { new(new(AgendaPositionKind.Beginning), "At the beginning of the session") };
            positions.AddRange(AgendaInsertionPlanner.InSession(slots.Values, selectedSessionId ?? "").Select(t =>
                new Option<AgendaPosition>(new(AgendaPositionKind.AfterTalk, t.TalkId),
                    $"After {t.Start:HH:mm}–{t.End:HH:mm} · {t.Title} · {string.Join(", ", t.Speakers.Select(s => s.Name))}")));
            positions.Add(new(new(AgendaPositionKind.End), "At the end of the session"));
            updatingTiming = true;
            insertion.ItemsSource = positions;
            insertion.SelectedItem = positions.FirstOrDefault(p => p.Value == oldPosition) ?? positions[^1];
            insertion.IsEnabled = selectedSessionId is not null;
            updatingTiming = false;
            if (existingTalk.IsChecked == true) DisplayTalk();
            else if (TimingMode() != AgendaTiming.Manual) SuggestTiming(true);
            else RefreshPreview();
        }
        if (isNew)
        {
            root.Children.Add(new Border { Height = 1, Background = EventsDesign.B(EventsDesign.Line), Margin = new(0, 4, 0, 12) });
            root.Children.Add(EventsDesign.Text("Talk information", 14, 700));
            root.Children.Add(new Border { Background = EventsDesign.B(EventsDesign.Soft), CornerRadius = new(6), Padding = new(4),
                Margin = new(0, 8, 0, 12), Child = Columns(existingTalk, newTalk, 4) });
            root.Children.Add(talkField);
            root.Children.Add(emptyTalks);
            root.Children.Add(titleField);
            root.Children.Add(assignedField);
            root.Children.Add(insertionFields);
            existingTalk.Checked += (_, _) =>
            {
                draft = (presentation.Text, start.Text, end.Text);
                DisplayTalk();
            };
            newTalk.Checked += (_, _) =>
            {
                DisplayTalk();
                if (TimingMode() == AgendaTiming.Manual) RefreshPreview();
                else SuggestTiming(true);
            };
            talkPicker.SelectionChanged += (_, _) => { if (existingTalk.IsChecked == true) DisplayTalk(); };
            session.SelectionChanged += (_, _) => RefreshTalks();
            RefreshTalks();
            DisplayTalk();
            insertion.SelectionChanged += (_, _) =>
            {
                if (updatingTiming) return;
                SuggestTiming(true);
            };
            timing.SelectionChanged += (_, _) =>
            {
                if (updatingTiming) return;
                if (TimingMode() == AgendaTiming.Manual) RefreshPreview();
                else SuggestTiming(true);
            };
            minutes.TextChanged += (_, _) => SuggestTiming(TimingMode() != AgendaTiming.Manual);
            void ManualTimeChanged(object sender, TextChangedEventArgs args)
            {
                if (updatingTiming || existingTalk.IsChecked == true) return;
                updatingTiming = true;
                timing.SelectedIndex = 2;
                if (TimeOnly.TryParse(start.Text, out var from) && TimeOnly.TryParse(end.Text, out var to) && to > from)
                    minutes.Text = ((int)(to - from).TotalMinutes).ToString(System.Globalization.CultureInfo.InvariantCulture);
                updatingTiming = false;
                RefreshPreview();
            }
            start.TextChanged += ManualTimeChanged;
            end.TextChanged += ManualTimeChanged;
            presentation.TextChanged += (_, _) => RefreshPreview();
            name.TextChanged += (_, _) => RefreshPreview();
            existing.SelectionChanged += (_, _) => RefreshPreview();
            newMode.Checked += (_, _) => RefreshPreview();
            existingMode.Checked += (_, _) => RefreshPreview();
            SuggestTiming(true);
        }
        root.Children.Add(timeFields);
        root.Children.Add(duration);
        if (isNew) root.Children.Add(EventsDesign.Gap(preview, 8));
        root.Children.Add(notesField);
        var scroll = new ScrollViewer { Content = root, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        var cancel = EventsDesign.Button("Cancel", () => Task.CompletedTask, "ghost");
        var local = EventsDesign.Button("Save locally only", () => Task.CompletedTask, "outline");
        var sync = EventsDesign.Button("Save & Sync Online", () => Task.CompletedTask, "primary");
        ((StackPanel)local.Content).Children.Insert(0, AgendaIcon("M19 21H5a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2h12l4 4v12a2 2 0 0 1-2 2z M7 3v6h10V3 M7 21v-8h10v8"));
        ((StackPanel)sync.Content).Children.Insert(0, AgendaIcon("M20 7v5h-5 M4 17v-5h5 M6 8a7 7 0 0 1 12-2l2 6 M4 12l2 6a7 7 0 0 0 12-2", "#FFFFFF"));
        sync.Margin = new(8, 0, 0, 0);
        var buttons = new DockPanel { LastChildFill = false };
        DockPanel.SetDock(cancel, Dock.Left);
        buttons.Children.Add(cancel);
        var saves = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right, Children = { local, sync } };
        DockPanel.SetDock(saves, Dock.Right);
        buttons.Children.Add(saves);
        var close = ShowAgendaModal(isNew ? "Add speaker to agenda" : "Edit agenda item",
            isNew ? "Add a speaker and schedule their presentation." : "Update the speaker and presentation schedule.",
            scroll, EventsDesign.Stack(feedback, buttons));
        cancel.Click += (_, _) => close();
        local.Click += (_, _) => Save(false);
        sync.Click += (_, _) => Save(true);
        void Save(bool online)
        {
            try
            {
                var speaker = existingMode.IsChecked == true
                    ? Selected<CatalogSpeaker>(existing) ?? throw new InvalidOperationException("Select an existing speaker.")
                    : new CatalogSpeaker(previewSpeakerId, name.Text.Trim(), professionalTitle.Text.Trim());
                if (newMode.IsChecked == true && string.IsNullOrWhiteSpace(speaker.Title))
                    throw new InvalidOperationException("Enter the speaker’s professional title.");
                var selectedSession = Selected<CatalogSession>(session) ?? throw new InvalidOperationException("Select a session.");
                var expectedSequence = history.LastOrDefault()?.Sequence ?? 0;
                var operation = Guid.NewGuid();
                if (isNew && existingTalk.IsChecked == true)
                {
                    var target = Selected<AgendaSlot>(talkPicker) ?? throw new InvalidOperationException("Select an existing talk in this session.");
                    schedule.AddSpeaker(catalog, additions, expectedSequence, selectedSession.Id, target.TalkId,
                        null, speaker, newMode.IsChecked == true, online, operation);
                    close();
                    Render();
                    return;
                }
                if (string.IsNullOrWhiteSpace(speaker.Name) || string.IsNullOrWhiteSpace(presentation.Text) || !TimeOnly.TryParse(start.Text, out var begin) || !TimeOnly.TryParse(end.Text, out var finish))
                    throw new InvalidOperationException("Enter a speaker, talk title, session, and valid start/end times.");
                if (finish <= begin) throw new InvalidOperationException("End time must be after start time.");
                var speakers = editingSpeakerId is not null
                    ? source.Speakers.Select(s => s.Id == editingSpeakerId ? speaker : s).DistinctBy(s => s.Id).ToArray()
                    : new[] { speaker }.Concat(source.Speakers.Skip(1).Where(s => s.Id != speaker.Id)).ToArray();
                var slot = source with { Title = presentation.Text.Trim(), SessionId = selectedSession.Id, Start = begin, End = finish, Speakers = speakers, Notes = notes.Text.Trim() };
                if (isNew)
                    schedule.AddSpeaker(catalog, additions, expectedSequence, selectedSession.Id, null, slot, speaker,
                        newMode.IsChecked == true, online, operation, Proposal(confirmShift.IsChecked == true), MayShift);
                else
                    schedule.Save(catalog, additions, expectedSequence, [slot], online, operation);
                close();
                Render();
            }
            catch (Exception error) { feedback.Text = error.Message; feedback.Visibility = Visibility.Visible; }
        }
        return Task.CompletedTask;
    }

    private sealed record Option<T>(T Value, string Label)
    {
        public override string ToString() => Label;
    }

    private static T? Selected<T>(ComboBox combo) where T : class => (combo.SelectedItem as Option<T>)?.Value;

    private static ComboBox Picker<T>(string name, IEnumerable<Option<T>> options)
    {
        var combo = new ComboBox { ItemsSource = options.ToArray() };
        EventsDesign.StyleCombo(combo);
        AutomationProperties.SetName(combo, name);
        return combo;
    }

    private static FrameworkElement Field(string label, UIElement input) =>
        EventsDesign.Stack(EventsDesign.Text(label, 12, 600), new Border { Margin = new(0, 4, 0, 12), Child = input });

    private static Grid Columns(UIElement left, UIElement right, double spacing = 12)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new() { Width = new(spacing) });
        grid.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star) });
        grid.Children.Add(left);
        Grid.SetColumn(right, 2);
        grid.Children.Add(right);
        return grid;
    }

    private static RadioButton Segment(string label)
    {
        var button = new RadioButton { Content = label, Height = 32, FontFamily = EventsDesign.Font(600), FontSize = 12 };
        button.Template = (ControlTemplate)XamlReader.Parse("""
            <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" TargetType="RadioButton">
              <Border Name="Surface" CornerRadius="5" BorderThickness="1" BorderBrush="Transparent" Background="Transparent">
                <ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center"/>
              </Border>
              <ControlTemplate.Triggers>
                <Trigger Property="IsMouseOver" Value="True"><Setter TargetName="Surface" Property="Background" Value="#DAF3F4"/></Trigger>
                <Trigger Property="IsChecked" Value="True"><Setter TargetName="Surface" Property="Background" Value="White"/><Setter TargetName="Surface" Property="BorderBrush" Value="#DCE1E6"/></Trigger>
                <Trigger Property="IsKeyboardFocused" Value="True"><Setter TargetName="Surface" Property="BorderBrush" Value="#005B66"/></Trigger>
              </ControlTemplate.Triggers>
            </ControlTemplate>
            """);
        return button;
    }

    internal static TextBox Input(string name, string text = "")
    {
        var box = new TextBox { Text = text, Height = 38, Padding = new(11, 7, 11, 7),
            FontFamily = EventsDesign.Font(400), FontSize = 13, VerticalContentAlignment = VerticalAlignment.Center,
            Foreground = EventsDesign.B(EventsDesign.Fg), Background = Brushes.White };
        // TextBoxBase forwards Padding to its ScrollViewer. The border must not
        // apply it again: two vertical insets leave only 8 DIP for the glyphs.
        box.Template = (ControlTemplate)XamlReader.Parse("""
            <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" TargetType="TextBox">
              <Border Name="Surface" CornerRadius="6" BorderThickness="1" BorderBrush="#DCE1E6" Background="{TemplateBinding Background}">
                <ScrollViewer Name="PART_ContentHost" VerticalAlignment="{TemplateBinding VerticalContentAlignment}"/>
              </Border>
              <ControlTemplate.Triggers>
                <Trigger Property="IsMouseOver" Value="True"><Setter TargetName="Surface" Property="BorderBrush" Value="#69727F"/></Trigger>
                <Trigger Property="IsReadOnly" Value="True"><Setter TargetName="Surface" Property="Background" Value="#EEF1F4"/></Trigger>
                <Trigger Property="IsKeyboardFocusWithin" Value="True"><Setter TargetName="Surface" Property="BorderBrush" Value="#005B66"/></Trigger>
              </ControlTemplate.Triggers>
            </ControlTemplate>
            """);
        AutomationProperties.SetName(box, name);
        return box;
    }

    private static Grid ClockField(TextBox input)
    {
        input.Padding = new(11, 7, 36, 7);
        var icon = AgendaIcon("M12 2a10 10 0 1 0 0 20a10 10 0 0 0 0-20z M12 6v6l4 2");
        icon.HorizontalAlignment = HorizontalAlignment.Right;
        icon.Margin = new(0, 0, 11, 0);
        icon.IsHitTestVisible = false;
        return new Grid { Children = { input, icon } };
    }

    private Action ShowAgendaModal(string title, string description, ScrollViewer body, UIElement footer)
    {
        DependencyObject? parent = this;
        while (parent is not null && parent is not LovableShell) parent = VisualTreeHelper.GetParent(parent);
        var shell = parent as LovableShell ?? Application.Current.MainWindow?.Content as LovableShell
            ?? throw new InvalidOperationException("The agenda editor has no active application shell. Reopen Agenda and try again.");
        var savedFocus = Keyboard.FocusedElement;
        var background = shell.Children.Cast<UIElement>().Where(element => element.IsEnabled).ToArray();
        var overlay = new Grid { Background = EventsDesign.B("#991B212F"), FlowDirection = FlowDirection.LeftToRight, Tag = "TalkWorkflowModal" };
        Grid.SetColumnSpan(overlay, Math.Max(1, shell.ColumnDefinitions.Count));
        Grid.SetRowSpan(overlay, Math.Max(1, shell.RowDefinitions.Count));
        Panel.SetZIndex(overlay, 50);
        KeyboardNavigation.SetTabNavigation(overlay, KeyboardNavigationMode.Cycle);
        TextOptions.SetTextFormattingMode(overlay, TextFormattingMode.Ideal);
        TextOptions.SetTextRenderingMode(overlay, TextRenderingMode.ClearType);
        var layout = new Grid();
        layout.RowDefinitions.Add(new() { Height = GridLength.Auto });
        layout.RowDefinitions.Add(new() { Height = new(1, GridUnitType.Star) });
        layout.RowDefinitions.Add(new() { Height = GridLength.Auto });
        var surface = new Border { MaxWidth = 680, Margin = new(16), HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center, Background = EventsDesign.B(EventsDesign.Background),
            BorderBrush = EventsDesign.B(EventsDesign.Line), BorderThickness = new(1), CornerRadius = new(8),
            Effect = new DropShadowEffect { BlurRadius = 24, ShadowDepth = 5, Opacity = .22 }, Child = layout };
        surface.Width = Math.Min(680, Math.Max(0, shell.ActualWidth - 32));
        void Resize(object sender, SizeChangedEventArgs args)
        {
            surface.Width = Math.Min(680, Math.Max(0, args.NewSize.Width - 32));
        }
        void Close()
        {
            if (!shell.Children.Contains(overlay)) return;
            shell.SizeChanged -= Resize;
            shell.Children.Remove(overlay);
            foreach (var element in background) element.IsEnabled = true;
            shell.ResumeTalkLayout();
            if (savedFocus is not null) Keyboard.Focus(savedFocus);
        }
        var close = EventsDesign.Button("Close", () => Task.CompletedTask, "ghost");
        close.Content = AgendaIcon("M18 6L6 18 M6 6l12 12");
        close.Width = 32;
        close.Padding = new(0);
        close.VerticalAlignment = VerticalAlignment.Top;
        close.Click += (_, _) => Close();
        var heading = new DockPanel();
        DockPanel.SetDock(close, Dock.Right);
        heading.Children.Add(close);
        var subtitle = EventsDesign.Text(description, 13, 400, EventsDesign.Muted);
        subtitle.TextWrapping = TextWrapping.Wrap;
        heading.Children.Add(EventsDesign.Stack(EventsDesign.Text(title, 18, 600), subtitle));
        var header = new Border { Padding = new(24, 18, 16, 16), BorderBrush = EventsDesign.B(EventsDesign.Line),
            BorderThickness = new(0, 0, 0, 1), Child = heading };
        var footerBorder = new Border { Padding = new(24, 12, 24, 12), BorderBrush = EventsDesign.B(EventsDesign.Line),
            BorderThickness = new(0, 1, 0, 0), Child = footer };
        Grid.SetRow(body, 1);
        Grid.SetRow(footerBorder, 2);
        layout.Children.Add(header);
        layout.Children.Add(body);
        layout.Children.Add(footerBorder);
        AutomationProperties.SetName(surface, title);
        overlay.Children.Add(surface);
        overlay.PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape || Keyboard.FocusedElement is ComboBox { IsDropDownOpen: true }) return;
            e.Handled = true;
            Close();
        };
        shell.SizeChanged += Resize;
        overlay.Unloaded += (_, _) =>
        {
            shell.SizeChanged -= Resize;
            foreach (var element in background) element.IsEnabled = true;
        };
        foreach (var element in background) element.IsEnabled = false;
        shell.Children.Add(overlay);
        close.Focus();
        return Close;
    }

    private static Window CreateDialog(string title, UIElement content, Button close)
    {
        var window = new Window { Title = title, Width = 720, SizeToContent = SizeToContent.Height, WindowStartupLocation = WindowStartupLocation.CenterOwner, Owner = Application.Current.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive), Background = EventsDesign.B(EventsDesign.Background), ResizeMode = ResizeMode.NoResize };
        window.Content = new Border { Background = Brushes.White, BorderBrush = EventsDesign.B(EventsDesign.Line), BorderThickness = new(1), Padding = new(4), Child = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = EventsDesign.Stack(EventsDesign.Text(title, 19, 800), content) } };
        return window;
    }
}
