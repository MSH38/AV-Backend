using System.IO;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using AVSystem.Core.Demo;
using AVSystem.Core.Domain;
using AVSystem.Core.Events;
using AVSystem.Infrastructure.Events;
using Path = System.IO.Path;

namespace AVSystem.Desktop.Views;

public sealed class PresentationsView : StackPanel
{
    private static readonly double[] TableWidths = [300.828125, 84.5625, 129.84375, 86.09375, 223.59375, 123.171875, 203.90625];
    private readonly DemoConferenceWorkspace? demo;
    private readonly DemoAdministrationWorkspace? admin;
    private readonly DemoPresentationWorkspace data;
    private readonly StackPanel rows = new();
    private readonly TextBox search = new();
    private readonly ComboBox filter = new();
    private readonly ComboBox hallFilter = new(), dayFilter = new(), sessionFilter = new();
    private CatalogEvent? eventCatalog;
    private Func<Task>? refreshAgenda;
    private bool updatingFilters;
    private List<LocalTalk> talks = [];
    private string? message;
    private bool loaded;
    private Button? uploadButton;
    private TalkLocation? navigationLocation;
    private readonly Func<string, string, bool> authorizeNavigation;

    public PresentationsView(DemoConferenceWorkspace? demo, DemoAdministrationWorkspace? admin, CatalogEvent? activeEvent, string currentHall,
        Func<TalkNavigation?>? consumeNavigation = null, Func<string, string, bool>? authorizeNavigation = null,
        Action<TalkNavigation>? navigationCompleted = null)
    {
        this.demo = demo;
        this.admin = admin;
        this.authorizeNavigation = authorizeNavigation ?? ((_, _) => false);
        var demoRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Technite", "Demo");
        data = new(Environment.GetEnvironmentVariable("TECHNITE_DEMO_PRESENTATION_ROOT") is { Length: > 0 } root
            ? root : Path.Combine(demoRoot, "PresentationPackages"), () => MayManage,
            () => MayManage ? new(admin!.CurrentUser.Id, admin.CurrentUser.Name, "Authorized Demo identity") :
                throw new UnauthorizedAccessException("The current operator cannot manage presentations."));
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal);
        TextOptions.SetTextRenderingMode(this, TextRenderingMode.ClearType);
        Layout();
        Loaded += async (_, _) =>
        {
            if (loaded) return;
            loaded = true;
            var request = consumeNavigation?.Invoke();
            if (demo is null) { message = "No authorized event package is connected."; RenderRows(); return; }
            message = "Loading presentations…";
            RenderRows();
            try
            {
                if (demo.Catalog is null) await demo.LoadAsync();
                var catalog = activeEvent ?? demo.Catalog ?? throw new InvalidOperationException("Demo catalog unavailable.");
                var agendaPath = Environment.GetEnvironmentVariable("TECHNITE_DEMO_AGENDA_DB") is { Length: > 0 } db
                    ? db : Path.Combine(demoRoot, "agenda-assignments.sqlite");
                refreshAgenda = async () =>
                {
                    var assignments = File.Exists(agendaPath) ? await new DemoAgendaAssignments(agendaPath).ReadAsync(catalog.Id) : [];
                    var history = File.Exists(agendaPath) ? new DemoAgendaSchedule(agendaPath).History(catalog.Id) : [];
                    var current = DemoAgendaSchedule.Effective(catalog, assignments, history).Values;
                    if (request is not null)
                        navigationLocation = SpeakersQuery.Resolve(catalog, current, request, this.authorizeNavigation);
                    await data.InitializeAsync(catalog, current);
                };
                await refreshAgenda();
                eventCatalog = catalog;
                updatingFilters = true;
                SetOptions(hallFilter, "All halls", catalog.Halls.Select(h => new FilterOption(h.Id, h.Name)),
                    catalog.Halls.FirstOrDefault(h => h.Name == currentHall)?.Id);
                SetOptions(dayFilter, "All days", catalog.Days.OrderBy(d => d.Date)
                    .Select(d => new FilterOption(d.Id, $"Day {d.Number} — {d.Date.ToString("dd MMMM", CultureInfo.InvariantCulture)}")), null);
                UpdateSessions();
                updatingFilters = false;
                await Reload();
                if (!IsLoaded) return; // Do not consume a request in a superseded visual tree.
                if (navigationLocation is { } location)
                {
                    updatingFilters = true;
                    search.Clear(); filter.SelectedIndex = 0;
                    hallFilter.SelectedItem = hallFilter.Items.Cast<FilterOption>().Single(x => x.Id == location.Hall.Id);
                    dayFilter.SelectedItem = dayFilter.Items.Cast<FilterOption>().Single(x => x.Id == location.Day.Id);
                    UpdateSessions();
                    sessionFilter.SelectedItem = sessionFilter.Items.Cast<FilterOption>().Single(x => x.Id == location.Session.Id);
                    updatingFilters = false;
                    if (!talks.Any(t => t.ExternalTalkId == location.Talk.TalkId)) throw new InvalidOperationException("The requested presentation talk is unavailable.");
                    AutomationProperties.SetItemStatus(this, "Selected talk " + location.Talk.TalkId);
                    RenderRows();
                    if (request?.Action == TalkNavigationAction.OpenHistory)
                    {
                        var target = talks.Single(t => t.ExternalTalkId == location.Talk.TalkId);
                        if (!target.Presentations.Any(p => p.Versions.Count > 0)) Upload();
                        else History(target, target.Presentations.First());
                    }
                }
                if (request is not null) navigationCompleted?.Invoke(request);
            }
            catch (Exception error)
            {
                if (!IsLoaded) return;
                System.Diagnostics.Trace.TraceError("Presentations load: {0}", error);
                message = request is not null ? error.Message : "The local presentation package could not be opened.";
                eventCatalog = null;
                RenderRows();
                if (request is not null) navigationCompleted?.Invoke(request);
            }
        };
    }

    private bool MayManage => admin is { Users.Count: > 0 } && admin.Can("Manage presentations");
    private string Actor => MayManage ? admin!.CurrentUser.Name : throw new UnauthorizedAccessException("The demo operator cannot manage presentations.");

    private void Layout()
    {
        var heading = new DockPanel();
        uploadButton = EventsDesign.Button("Upload presentation", async () =>
        {
            try
            {
                if (refreshAgenda is not null) await refreshAgenda();
                await Reload();
                Upload();
            }
            catch (Exception error) { message = error.Message; eventCatalog = null; RenderRows(); }
        }, "primary");
        ((StackPanel)uploadButton.Content).Children.Insert(0, Icon("M12 3v12 M17 8l-5-5-5 5 M21 15v4a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2v-4", "#FFFFFF"));
        uploadButton.IsEnabled = false;
        DockPanel.SetDock(uploadButton, Dock.Right);
        heading.Children.Add(uploadButton);
        var title = EventsDesign.Text("Presentations", 25, 800);
        title.LineHeight = 33.75;
        heading.Children.Add(EventsDesign.Stack(title,
            EventsDesign.Gap(EventsDesign.Text("Verified files, immutable version history, and explicit default promotion.", 12, 400, EventsDesign.Muted), 5)));
        Children.Add(heading);

        const string placeholder = "Search speaker, presentation or filename…";
        search.FontFamily = EventsDesign.Font(400);
        search.FontSize = 12;
        search.Padding = new(0);
        search.VerticalContentAlignment = VerticalAlignment.Center;
        search.BorderThickness = new(0);
        search.Background = Brushes.Transparent;
        AutomationProperties.SetName(search, placeholder);
        var hint = EventsDesign.Text(placeholder, 12, 400, EventsDesign.Muted);
        hint.IsHitTestVisible = false;
        hint.TextTrimming = TextTrimming.CharacterEllipsis;
        var searchInput = new Grid { Children = { search, hint } };
        var searchContents = new DockPanel { Children = { Icon("M21 21l-5-5 M18 11a7 7 0 1 1-14 0a7 7 0 0 1 14 0"), searchInput } };
        var box = new Border { Width = 260, Height = 38, HorizontalAlignment = HorizontalAlignment.Left,
            Padding = new(11, 0, 11, 0), Background = Brushes.White, BorderBrush = EventsDesign.B(EventsDesign.Line),
            BorderThickness = new(1), CornerRadius = new(6), Child = searchContents };
        search.TextChanged += (_, _) => { hint.Visibility = search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed; RenderRows(); };
        search.GotKeyboardFocus += (_, _) => hint.Visibility = Visibility.Collapsed;
        search.LostKeyboardFocus += (_, _) => hint.Visibility = search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        SetOptions(filter, "All files", AVSystem.Infrastructure.Persistence.Local.PresentationImportOptions.SupportedExtensions
            .Select(ext => new FilterOption(ext, ext.TrimStart('.').ToUpperInvariant())), null);
        SetOptions(hallFilter, "All halls", [], null);
        SetOptions(dayFilter, "All days", [], null);
        SetOptions(sessionFilter, "All sessions", [], null);
        ConfigureFilter(filter, "File filter", 108);
        ConfigureFilter(hallFilter, "Hall filter", 164);
        ConfigureFilter(dayFilter, "Day filter", 160);
        ConfigureFilter(sessionFilter, "Session filter", 238);
        filter.SelectionChanged += (_, _) => FiltersChanged();
        hallFilter.SelectionChanged += (_, _) => FiltersChanged(rebuildSessions: true);
        dayFilter.SelectionChanged += (_, _) => FiltersChanged(rebuildSessions: true);
        sessionFilter.SelectionChanged += (_, _) => FiltersChanged();
        box.Margin = new(0, 0, 10, 8);
        SizeChanged += (_, e) => box.Width = Math.Min(260, Math.Max(1, e.NewSize.Width - 10));
        var toolbar = new WrapPanel { Margin = new(0, 17, 0, 10), Children = { box, filter, hallFilter, dayFilter, sessionFilter } };
        Children.Add(toolbar);
        var panel = EventsDesign.Panel("Event presentations", rows, compact: true);
        var header = (DockPanel)((Border)((StackPanel)panel.Child).Children[0]).Child;
        header.Children.Insert(0, Icon("M15 2h-4a2 2 0 0 0-2 2v11a2 2 0 0 0 2 2h8a2 2 0 0 0 2-2V8 M16.706 2.706A2.4 2.4 0 0 0 15 2v5a1 1 0 0 0 1 1h5a2.4 2.4 0 0 0-.706-1.706z M5 7a2 2 0 0 0-2 2v11a2 2 0 0 0 2 2h8a2 2 0 0 0 1.732-1"));
        ((FrameworkElement)header.Children[0]).Margin = new(0, 0, 10, 0);
        var panelHeading = (Border)((StackPanel)panel.Child).Children[0];
        SizeChanged += (_, args) =>
        {
            var wide = args.NewSize.Width >= 1300;
            toolbar.Margin = new(0, wide ? 23 : 17, 0, 10);
            panelHeading.Padding = wide ? new(19, 17, 19, 17) : new(16, 13, 16, 13);
        };
        Children.Add(panel);
        var footer = new Grid { Margin = new(0, 20, 0, 0) };
        var left = EventsDesign.Text(demo is null ? "No authorized event package" : "Local Demo · Fictional event data", 9, 400, EventsDesign.Muted);
        var middle = EventsDesign.Text("Online synchronization unavailable", 9, 400, EventsDesign.Muted);
        middle.HorizontalAlignment = HorizontalAlignment.Center;
        var right = EventsDesign.Text("Technite AV Operations · Prototype", 9, 400, EventsDesign.Muted);
        right.HorizontalAlignment = HorizontalAlignment.Right;
        footer.Children.Add(left);
        footer.Children.Add(middle);
        footer.Children.Add(right);
        footer.SizeChanged += (_, e) => middle.Visibility = e.NewSize.Width < 520 ? Visibility.Collapsed : Visibility.Visible;
        Children.Add(footer);
    }

    private void ConfigureFilter(ComboBox combo, string name, double width)
    {
        EventsDesign.StyleCombo(combo);
        combo.Height = 38;
        combo.Width = width;
        combo.Margin = new(0, 0, 10, 8);
        AutomationProperties.SetName(combo, name);
        SizeChanged += (_, e) => combo.Width = Math.Min(width, Math.Max(1, e.NewSize.Width - 10));
    }

    private static string? SelectedId(ComboBox combo) => (combo.SelectedItem as FilterOption)?.Id;

    private static void SetOptions(ComboBox combo, string all, IEnumerable<FilterOption> options, string? selectedId)
    {
        var choices = new[] { new FilterOption(null, all) }.Concat(options).ToArray();
        combo.ItemsSource = choices;
        combo.SelectedItem = choices.FirstOrDefault(x => x.Id == selectedId) ?? choices[0];
    }

    private void UpdateSessions()
    {
        if (eventCatalog is null) return;
        SetOptions(sessionFilter, "All sessions",
            PresentationAgendaQuery.Sessions(eventCatalog, SelectedId(hallFilter), SelectedId(dayFilter))
                .Select(s => new FilterOption(s.Id, s.Title)), SelectedId(sessionFilter));
    }

    private void FiltersChanged(bool rebuildSessions = false)
    {
        if (updatingFilters) return;
        if (rebuildSessions)
        {
            updatingFilters = true;
            UpdateSessions();
            updatingFilters = false;
        }
        RenderRows();
    }

    private sealed record FilterOption(string? Id, string Label)
    {
        public override string ToString() => Label;
    }

    private async Task Reload()
    {
        talks = await data.ReadAsync();
        message = null;
        uploadButton!.IsEnabled = MayManage && talks.Count > 0;
        RenderRows();
    }

    private static string Names(LocalTalk t) => string.Join(", ", t.TalkSpeakers.OrderByDescending(s => s.IsPrimary).Select(s => s.Speaker.DisplayName));
    private LocalPresentationVersion? Default(LocalPresentation p) => data.ExplicitDefaults.TryGetValue(p.Id, out var id)
        ? p.Versions.SingleOrDefault(v => v.Id == id)
        : p.Versions.Where(v => v.IsEligible && v.IsLocallyAvailable && v.State != LocalFileState.Failed &&
            data.ReviewStatus.GetValueOrDefault(v.Id) != "Rejected")
            .OrderByDescending(v => v.CreatedAtUtc).ThenByDescending(v => v.VersionNumber).FirstOrDefault();
    private static string FileType(LocalPresentationVersion? v) => v is null ? "—" : Path.GetExtension(v.OriginalFileName ?? v.RelativePath).TrimStart('.').ToUpperInvariant();
    private static string Status(LocalPresentationVersion? v) => v switch
    {
        null => "Missing", { State: LocalFileState.Failed } => "Failed", { IsLocallyAvailable: false } => "Missing",
        { ValidationStatus: "Valid", ScanStatus: "Passed" or "Complete" or "NotRequired", IsLocallyAvailable: true } => "Available",
        { ValidationStatus: "Valid", IsLocallyAvailable: true } => "Scan pending",
        _ => "Queued"
    };
    private static string Size(LocalPresentationVersion v) => v.FileSizeBytes >= 1048576
        ? $"{v.FileSizeBytes / 1048576d:0.0} MB" : $"{v.FileSizeBytes / 1024d:0.0} KB";
    private static TextBlock Sub(string text) => EventsDesign.Text(text, 10, 400, EventsDesign.Muted);
    private static Border Badge(string text, string tone)
    {
        var (background, foreground) = tone switch
        {
            "success" => ("#E0F7EB", "#007049"), "critical" => ("#FFECE9", "#D03739"),
            "warning" => ("#FFF5D8", "#A36F00"), "teal" => (EventsDesign.Accent, EventsDesign.Primary),
            _ => (EventsDesign.Soft, EventsDesign.Muted)
        };
        var label = EventsDesign.Text(text, 10, 650, foreground);
        label.LineHeight = 16;
        return new Border { CornerRadius = new(4), Padding = new(7, 3, 7, 3), Background = EventsDesign.B(background),
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center,
            Child = new StackPanel { Orientation = Orientation.Horizontal, Children = {
                new Ellipse { Width = 5, Height = 5, VerticalAlignment = VerticalAlignment.Center, Fill = EventsDesign.B(foreground), Margin = new(0, 0, 5, 0) }, label } } };
    }

    private static Border TableRow(double[] widths, bool header, params UIElement[] cells)
    {
        var grid = new Grid { MinHeight = header ? 40.5 : 72 };
        for (var i = 0; i < widths.Length; i++)
        {
            grid.ColumnDefinitions.Add(new() { Width = new(widths[i], GridUnitType.Star) });
            var cell = new Border { Padding = header ? new(17, 13, 17, 13) : new(17, 15, 17, 15),
                Child = cells[i], VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(cell, i);
            grid.Children.Add(cell);
        }
        var row = new Border { Background = header ? EventsDesign.B(EventsDesign.Soft) : Brushes.White, Child = grid,
            BorderBrush = EventsDesign.B(EventsDesign.Line), BorderThickness = new(0, 0, 0, 1) };
        if (!header)
        {
            row.MouseEnter += (_, _) => row.Background = EventsDesign.B(EventsDesign.Background);
            row.MouseLeave += (_, _) => row.Background = Brushes.White;
        }
        return row;
    }

    private static Border Header(double[] widths, params string[] labels) =>
        TableRow(widths, true, labels.Select(x => (UIElement)EventsDesign.Text(x, 10, 650, EventsDesign.Muted)).ToArray());

    private void RenderRows()
    {
        rows.Children.Clear();
        if (eventCatalog is { } catalog)
        {
            var zone = TimeZoneInfo.FindSystemTimeZoneById(catalog.Timezone);
            var groups = PresentationAgendaQuery.Group(catalog, talks, search.Text, SelectedId(filter),
                SelectedId(hallFilter), SelectedId(dayFilter), SelectedId(sessionFilter));
            foreach (var day in groups.GroupBy(g => g.Day))
            {
                var date = day.Key.Date.ToString("dd MMMM", CultureInfo.InvariantCulture);
                rows.Children.Add(new Border { Padding = new(17, 10, 17, 8),
                    Child = EventsDesign.Text($"Day {day.Key.Number} — {date}", 13, 750) });
                foreach (var group in day)
                {
                    var sessionLabel = EventsDesign.Text($"{group.Session.Title} · {group.Hall.Name} · {SessionRange(group, zone)}", 13, 750);
                    sessionLabel.TextWrapping = TextWrapping.Wrap;
                    var heading = new DockPanel { Children = {
                        Icon("M10 6h11 M10 12h11 M10 18h11 M3 5l1-1v4 M3 8h2 M3 16a1 1 0 1 1 2 0l-2 3h2"), sessionLabel } };
                    rows.Children.Add(new Border { Padding = new(17, 13, 17, 13), BorderBrush = EventsDesign.B(EventsDesign.Line),
                        BorderThickness = new(0, 1, 0, 1), Child = heading });
                    var table = new StackPanel { MinWidth = 946 };
                    table.Children.Add(Header(TableWidths, "Speaker & presentation", "Default", "Versions", "File", "Verification", "Devices", ""));
                    foreach (var row in group.Rows)
                    {
                        var element = PresentationRow(row, zone);
                        AutomationProperties.SetAutomationId(element, "PresentationTalk:" + row.Talk.ExternalTalkId + ":" + row.Presentation?.StablePresentationId);
                        if (row.Talk.ExternalTalkId == navigationLocation?.Talk.TalkId)
                        {
                            element.Background = EventsDesign.B(EventsDesign.Accent);
                            AutomationProperties.SetItemStatus(element, "Selected");
                            element.Loaded += (_, _) => element.Dispatcher.BeginInvoke(new Action(() => element.BringIntoView()));
                        }
                        table.Children.Add(element);
                    }
                    var scroll = new ScrollViewer { HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                        VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = table };
                    scroll.Resources[typeof(ScrollBar)] = new Style(typeof(ScrollBar));
                    // Browser tables share a column grid. Independent WPF row grids
                    // must use the same widths rather than measuring their own content.
                    var measuredTotal = TableWidths.Sum();
                    void AlignColumns(double viewportWidth)
                    {
                        var width = Math.Max(table.MinWidth, viewportWidth);
                        table.Width = width;
                        foreach (Border border in table.Children)
                        {
                            var grid = (Grid)border.Child;
                            for (var i = 0; i < TableWidths.Length; i++)
                                grid.ColumnDefinitions[i].Width = new GridLength(width * TableWidths[i] / measuredTotal);
                        }
                    }
                    scroll.SizeChanged += (_, e) => AlignColumns(e.NewSize.Width);
                    AlignColumns(ActualWidth > 2 ? ActualWidth - 2 : table.MinWidth);
                    rows.Children.Add(scroll);
                }
            }
        }
        if (rows.Children.Count == 0)
            rows.Children.Add(new Border { Padding = new(24, 64, 24, 64), Child = EventsDesign.Stack(
                EventsDesign.Text(message ?? "No results found", 17, 700),
                Sub(message is null ? "Try adjusting your search or filters." : "")) });
    }

    private static DateTime? LocalStart(LocalTalk talk, TimeZoneInfo zone) =>
        talk.ScheduledStartUtc is { } utc ? TimeZoneInfo.ConvertTimeFromUtc(utc, zone) : null;

    private string SessionRange(PresentationSessionGroup group, TimeZoneInfo zone)
    {
        if (group.Session.Start is { } start && group.Session.End is { } end) return $"{start:HH:mm}–{end:HH:mm}";
        var scheduled = talks.Where(t => t.Session.ExternalSessionId == group.Session.Id && t.ScheduledStartUtc.HasValue).ToArray();
        if (scheduled.Length > 0)
        {
            var first = scheduled.Min(t => LocalStart(t, zone)!.Value);
            var last = scheduled.Max(t => LocalStart(t, zone)!.Value.AddMinutes(t.DurationMinutes));
            return $"Talks {first:HH:mm}–{last:HH:mm}";
        }
        return "Session time not specified";
    }

    private Border PresentationRow(PresentationAgendaRow row, TimeZoneInfo zone)
    {
            var (talk, presentation) = row;
            var names = EventsDesign.Text(Names(talk), 11, 700);
            AutomationProperties.SetAutomationId(names, "PresentationTalk:" + talk.ExternalTalkId + ":" + presentation?.StablePresentationId);
            AutomationProperties.SetItemStatus(names, talk.ExternalTalkId == navigationLocation?.Talk.TalkId ? "Selected" : "");
            names.TextTrimming = TextTrimming.CharacterEllipsis;
            names.ToolTip = names.Text;
            var scheduled = LocalStart(talk, zone);
            var secondary = new DockPanel();
            if (scheduled is { } time)
            {
                var schedule = Sub($"{time:HH:mm}–{time.AddMinutes(talk.DurationMinutes):HH:mm}");
                schedule.Margin = new(8, 0, 0, 0);
                DockPanel.SetDock(schedule, Dock.Right);
                secondary.Children.Add(schedule);
            }
            var title = Sub(talk.Title);
            title.TextTrimming = TextTrimming.CharacterEllipsis;
            title.ToolTip = talk.Title;
            secondary.Children.Add(title);
            var identity = EventsDesign.Stack(names, EventsDesign.Gap(secondary, 5));
            if (presentation is null)
                return TableRow(TableWidths, false, identity, Sub("—"), Sub("0"), Sub("No local file"),
                    Badge("Missing", ""), Sub("Not connected"), Sub(""));
            var selected = Default(presentation);
            var type = SelectedId(filter);
            var file = type is null ? selected ?? presentation.Versions.MaxBy(v => v.VersionNumber) :
                presentation.Versions.Where(v => string.Equals(Path.GetExtension(v.OriginalFileName ?? v.RelativePath), type,
                    StringComparison.OrdinalIgnoreCase)).MaxBy(v => v.VersionNumber);
            var status = Status(file);
            var versions = EventsDesign.Stack(EventsDesign.Text(presentation.Versions.Count.ToString(), 11));
            if (file is not null && (selected is null || file.VersionNumber > selected.VersionNumber ||
                presentation.Versions.Any(v => v.VersionNumber > selected.VersionNumber)))
                versions.Children.Add(EventsDesign.Text("Pending update", 10, 400, "#A36F00"));
            var open = EventsDesign.Button("Version history", () => { History(talk, presentation); return Task.CompletedTask; }, "outline", "arrow");
            AutomationProperties.SetAutomationId(open, "History:" + talk.ExternalTalkId + ":" + presentation.StablePresentationId);
            return TableRow(TableWidths, false, identity,
                Badge(selected is null ? "—" : $"v{selected.VersionNumber}", selected is null ? "" : "teal"),
                versions,
                EventsDesign.Stack(EventsDesign.Text(FileType(file), 11), EventsDesign.Gap(Sub(file is null ? "No local file" : Size(file)), 5)),
                EventsDesign.Stack(Badge(status == "Available" ? "Checksum verified" : status,
                    status == "Available" ? "success" : status == "Failed" ? "critical" : file is null ? "" : "warning"),
                    file is null ? Sub("") : Badge(data.ReviewStatus.GetValueOrDefault(file.Id, "Not reviewed"),
                        data.ReviewStatus.GetValueOrDefault(file.Id) == "Approved" ? "success" : data.ReviewStatus.GetValueOrDefault(file.Id) == "Rejected" ? "critical" : ""),
                    EventsDesign.Gap(Sub(file is null ? "No registered version" : status == "Scan pending" ? "Checksum verified" :
                        $"Imported {file.CreatedAtUtc.ToLocalTime():dd MMM · HH:mm}"), 5)),
                EventsDesign.Text(file is null ? "Not connected" : data.DeviceStatus.GetValueOrDefault(file.Id, "Not connected"), 11), open);
    }

    private void Upload()
    {
        if (eventCatalog is not { } catalog) return;
        var zone = TimeZoneInfo.FindSystemTimeZoneById(catalog.Timezone);
        var eventField = AgendaView.Input("Upload event", catalog.Name);
        eventField.IsReadOnly = true;
        var day = new ComboBox();
        var hall = new ComboBox();
        var session = new ComboBox();
        var choices = new ComboBox();
        AutomationProperties.SetAutomationId(choices, "UploadTalkChoice");
        var notes = AgendaView.Input("Version notes");
        var context = Sub("");
        context.TextWrapping = TextWrapping.Wrap;
        foreach (var (control, name) in new[] { (day, "Upload day"), (hall, "Upload hall"), (session, "Upload session"), (choices, "Speaker and talk") })
        {
            EventsDesign.StyleCombo(control);
            AutomationProperties.SetName(control, name);
        }
        var filename = EventsDesign.Text("No file chosen", 12, 400, EventsDesign.Muted);
        var feedback = Sub("");
        feedback.TextWrapping = TextWrapping.Wrap;
        string? file = null;
        var busy = false;
        Button? save = null;
        save = EventsDesign.Button("Add pending version", async () =>
        {
            if (busy || file is null || choices.SelectedItem is not TalkChoice choice) return;
            busy = true;
            try
            {
                var actor = Actor;
                await refreshAgenda!();
                var result = await data.ImportAsync(choice.Talk.Id, choice.PresentationKey, file, actor, notes.Text,
                    choice.Talk.Session.ExternalSessionId, choice.Talk.ScheduledStartUtc);
                await Reload();
                feedback.Text = result;
                file = null;
                filename.Text = "No file chosen";
                save!.IsEnabled = false;
            }
            catch (Exception error) { feedback.Text = error.Message; }
            finally { busy = false; }
        }, "primary");
        ((StackPanel)save.Content).Children.Insert(0, Icon("M12 16V3 M7 8l5-5 5 5 M4 16v4h16v-4", "#FFFFFF"));
        save.IsEnabled = false;
        var choose = EventsDesign.Button("Choose File", () =>
        {
            if (busy) return Task.CompletedTask;
            var patterns = string.Join(";", AVSystem.Infrastructure.Persistence.Local.PresentationImportOptions.SupportedExtensions.Select(ext => "*" + ext));
            var picker = new Microsoft.Win32.OpenFileDialog { CheckFileExists = true, Filter = "Presentation files|" + patterns };
            if (picker.ShowDialog(Window.GetWindow(this)) == true)
            {
                file = picker.FileName;
                filename.Text = Path.GetFileName(file);
                save.IsEnabled = MayManage && choices.SelectedItem is TalkChoice;
            }
            return Task.CompletedTask;
        }, "outline");
        void RefreshContext()
        {
            save.IsEnabled = file is not null && choices.SelectedItem is TalkChoice && MayManage;
            if (choices.SelectedItem is not TalkChoice choice || SelectedId(session) is not { } sessionId)
            {
                context.Text = "Select a talk to verify the upload assignment.";
                return;
            }
            var target = choice.Talk.Presentations.SingleOrDefault(p => p.StablePresentationId == choice.PresentationKey);
            var slot = catalog.Sessions.Single(s => s.Id == sessionId);
            var date = catalog.Days.Single(d => d.Id == slot.DayId);
            context.Text = $"Day {date.Number} — {date.Date:dd MMMM} · {catalog.Halls.Single(h => h.Id == slot.HallId).Name}\n" +
                $"{slot.Title} · {TalkTime(choice.Talk, zone)}\n{Names(choice.Talk)} · {choice.Talk.Title}\n" +
                $"Current default: {(target is null || Default(target) is not { } selected ? "None" : $"v{selected.VersionNumber}")} · " +
                $"Proposed version: v{(target?.Versions.Select(v => v.VersionNumber).DefaultIfEmpty().Max() ?? 0) + 1}";
        }
        bool updating = false;
        void RefreshAssignment()
        {
            if (updating) return;
            updating = true;
            var dayId = SelectedId(day);
            var halls = catalog.Halls.Where(h => catalog.Sessions.Any(s => s.DayId == dayId && s.HallId == h.Id));
            SetOptions(hall, "Select hall", halls.Select(h => new FilterOption(h.Id, h.Name)), SelectedId(hall) ?? SelectedId(hallFilter));
            var hallId = SelectedId(hall);
            SetOptions(session, "Select session", catalog.Sessions.Where(s => s.DayId == dayId && s.HallId == hallId)
                .Select(s => new FilterOption(s.Id, s.Title)), SelectedId(session));
            if (session.SelectedIndex == 0 && session.Items.Count == 2) session.SelectedIndex = 1;
            var prior = choices.SelectedItem as TalkChoice;
            var options = talks.Where(t => t.Session.ExternalSessionId == SelectedId(session))
                .OrderBy(t => t.ScheduledStartUtc).ThenBy(t => t.ExternalTalkId)
                .SelectMany(t => t.Presentations.Count == 0
                    ? new[] { new TalkChoice(t, null, $"{TalkTime(t, zone)} · {Names(t)} · {t.Title}") }
                    : t.Presentations.Select(p => new TalkChoice(t, p.StablePresentationId,
                        $"{TalkTime(t, zone)} · {Names(t)} · {t.Title}" + (t.Presentations.Count > 1 ? $" · {p.Title}" : "")))).ToArray();
            choices.ItemsSource = options;
            choices.SelectedItem = options.FirstOrDefault(o => o.Talk.Id == prior?.Talk.Id && o.PresentationKey == prior.PresentationKey)
                ?? options.FirstOrDefault();
            updating = false;
            RefreshContext();
        }
        SetOptions(day, "Select day", catalog.Days.OrderBy(d => d.Date)
            .Select(d => new FilterOption(d.Id, $"Day {d.Number} — {d.Date:dd MMMM}")),
            SelectedId(dayFilter) ?? catalog.Days.OrderBy(d => d.Date).FirstOrDefault()?.Id);
        day.SelectionChanged += (_, _) => RefreshAssignment();
        hall.SelectionChanged += (_, _) => RefreshAssignment();
        session.SelectionChanged += (_, _) => RefreshAssignment();
        choices.SelectionChanged += (_, _) => { if (!updating) RefreshContext(); };
        RefreshAssignment();
        if (navigationLocation is { } target)
        {
            // An explicit Upload click uses the current stable target, never a row index.
            var selectedTalk = talks.SingleOrDefault(t => t.ExternalTalkId == target.Talk.TalkId);
            if (selectedTalk is null || !authorizeNavigation(catalog.Id, target.Hall.Id)) return;
            updating = true;
            day.SelectedItem = day.Items.Cast<FilterOption>().Single(x => x.Id == target.Day.Id);
            SetOptions(hall, "Select hall", catalog.Halls.Select(h => new FilterOption(h.Id, h.Name)), target.Hall.Id);
            SetOptions(session, "Select session", catalog.Sessions.Where(s => s.DayId == target.Day.Id && s.HallId == target.Hall.Id)
                .Select(s => new FilterOption(s.Id, s.Title)), target.Session.Id);
            updating = false;
            RefreshAssignment();
            choices.SelectedItem = choices.Items.Cast<TalkChoice>().FirstOrDefault(x => x.Talk.ExternalTalkId == target.Talk.TalkId);
            AutomationProperties.SetItemStatus(choices, "Selected talk " + target.Talk.TalkId);
            RefreshContext();
        }
        var filePicker = new DockPanel { Children = { choose, new Border { Padding = new(8, 0, 0, 0), Child = filename } } };
        Modal("Upload a new presentation version", "Uploads create a new immutable version. Existing files and active presentations are never overwritten.",
            EventsDesign.Stack(UploadField("Event", eventField), UploadField("Day", day), UploadField("Hall", hall),
                UploadField("Session", session), UploadField("Speaker and talk", choices), context,
                UploadField("Presentation file", filePicker), UploadField("Version notes (optional)", notes)),
            EventsDesign.Stack(feedback, save), 512, () => !busy);
    }

    private static FrameworkElement UploadField(string label, UIElement control) => EventsDesign.Gap(
        EventsDesign.Stack(EventsDesign.Text(label, 12, 600), control), 8);

    private static string TalkTime(LocalTalk talk, TimeZoneInfo zone) => LocalStart(talk, zone) is { } start
        ? $"{start:HH:mm}–{start.AddMinutes(talk.DurationMinutes):HH:mm}" : "Time not specified";

    private void History(LocalTalk talk, LocalPresentation presentation, Guid? openDetails = null)
    {
        // Owner-authorized history-only layout: metadata above a full-width action strip.
        double[] widths = [170, 330, 230, 150];
        var body = new StackPanel();
        AutomationProperties.SetAutomationId(body, "HistoryContext:" + talk.ExternalTalkId + ":" + presentation.StablePresentationId);
        AutomationProperties.SetItemStatus(body, string.Join(";", presentation.Versions.Select(v => v.StableVersionId)));
        if (eventCatalog is { } catalog)
        {
            var session = catalog.Sessions.Single(s => s.Id == talk.Session.ExternalSessionId);
            var context = Sub($"{catalog.Name} · Day {catalog.Days.Single(d => d.Id == session.DayId).Number} · " +
                $"{catalog.Halls.Single(h => h.Id == session.HallId).Name} · {session.Title} · {TalkTime(talk, TimeZoneInfo.FindSystemTimeZoneById(catalog.Timezone))}");
            context.TextWrapping = TextWrapping.Wrap;
            AutomationProperties.SetAutomationId(context, "HistoryContext:" + talk.ExternalTalkId + ":" + presentation.StablePresentationId);
            AutomationProperties.SetItemStatus(context, string.Join(";", presentation.Versions.Select(v => v.StableVersionId)));
            body.Children.Add(context);
        }
        var selected = Default(presentation);
        body.Children.Add(EventsDesign.Gap(EventsDesign.Text(selected is null ? "Default presentation: None" :
            $"Default presentation: v{selected.VersionNumber} · {(data.ExplicitDefaults.ContainsKey(presentation.Id) ? "Explicit selection" : "Latest eligible")}", 12, 600), 8));
        var historyHeader = Header(widths, "Immutable version", "File details", "Validation / devices", "Default");
        body.SizeChanged += (_, _) => historyHeader.Visibility = body.ActualWidth < 640 ? Visibility.Collapsed : Visibility.Visible;
        body.Children.Add(historyHeader);
        var feedback = Sub("");
        feedback.TextWrapping = TextWrapping.Wrap;
        var busy = false;
        Action close = () => { };
        async Task Update(Func<Task<string>> action)
        {
            if (busy) return;
            busy = true;
            try { _ = Actor; feedback.Text = await action(); await Reload(); }
            catch (Exception error) { feedback.Text = error.Message; }
            finally { busy = false; }
        }

        var latest = presentation.Versions.MaxBy(v => v.VersionNumber);
        var reviewActions = new List<(Guid Id, Button Button, TextBlock Reason)>();
        foreach (var v in presentation.Versions.OrderByDescending(v => v.VersionNumber))
        {
            var review = data.ReviewStatus.GetValueOrDefault(v.Id, "Not reviewed");
            var action = new WrapPanel { Margin = new(0, 12, 0, 0) };
            var unavailable = Sub("Checking file eligibility…");
            unavailable.TextWrapping = TextWrapping.Wrap;
            Button? openPresentation = null;
            openPresentation = HistoryButton("Open presentation", async () =>
            {
                if (busy) return;
                busy = true;
                openPresentation!.IsEnabled = false;
                try
                {
                    await data.OpenForReviewAsync(presentation.Id, v.Id, Actor, PresentationReviewLauncher.Open);
                    feedback.Text = $"Opened v{v.VersionNumber} as a verified read-only review copy. Upload edits as a new version.";
                }
                catch (Exception error) { feedback.Text = $"Unable to open v{v.VersionNumber}: {HistoryReviewMessage(error.Message)}"; }
                finally
                {
                    busy = false;
                    await CheckReviewAction(v.Id, openPresentation!, unavailable);
                }
            }, "primary", "eye");
            openPresentation.IsEnabled = false;
            AutomationProperties.SetAutomationId(openPresentation, "OpenVersion:" + v.StableVersionId);
            AutomationProperties.SetName(openPresentation, $"Open presentation v{v.VersionNumber}");
            action.Children.Add(openPresentation);
            reviewActions.Add((v.Id, openPresentation, unavailable));
            FrameworkElement? defaultAction = null;
            if (v.Id != selected?.Id)
            {
                var button = HistoryButton("Set as default", () =>
                {
                    Action dismiss = () => { };
                    var confirm = EventsDesign.Button("Confirm", async () =>
                    {
                        dismiss();
                        await Update(async () => { await data.PromoteAsync(presentation.Id, v.Id, Actor); return "Default version updated."; });
                        if (Default(talks.SelectMany(t => t.Presentations).Single(p => p.Id == presentation.Id))?.Id == v.Id)
                        {
                            close();
                            var fresh = talks.Single(t => t.Id == talk.Id);
                            History(fresh, fresh.Presentations.Single(p => p.Id == presentation.Id));
                        }
                    }, "primary");
                    var cancel = EventsDesign.Button("Cancel", () => { dismiss(); return Task.CompletedTask; }, "outline");
                    cancel.Margin = new(0, 0, 12, 0);
                    // This confirmation's existing modal footer supplies 16 DIP above the row.
                    dismiss = ShowModal(this, $"Promote version {v.VersionNumber}?", "This version will become the default for future preparation. The previous default is preserved.",
                        Sub($"Event: {demo?.Catalog.Name}"), new StackPanel { Orientation = Orientation.Horizontal, Children = { cancel, confirm } },
                        512, historyStyle: true, scope: "PromoteVersion");
                    return Task.CompletedTask;
                }, "teal-outline", "star");
                button.IsEnabled = MayManage && review == "Approved" && v.IsEligible && v.IsLocallyAvailable && presentation.RuntimeState?.ActiveVersionId is null &&
                    presentation.RuntimeState?.OpenedVersionId is null && !presentation.Versions.Any(x => x.State == LocalFileState.Live);
                AutomationProperties.SetAutomationId(button, "DefaultVersion:" + v.StableVersionId);
                defaultAction = button;
            }
            var details = HistoryButton("View details", () =>
            {
                ShowDetails(v);
                return Task.CompletedTask;
            }, "secondary", "info");
            AutomationProperties.SetAutomationId(details, "DetailsVersion:" + v.StableVersionId);
            action.Children.Add(details);
            if (defaultAction is not null) { defaultAction.Margin = new(0, 0, 8, 8); action.Children.Add(defaultAction); }
            var versionLabel = EventsDesign.Text($"v{v.VersionNumber}", 11, 700);
            versionLabel.ToolTip = v.StableVersionId;
            versionLabel.TextWrapping = TextWrapping.Wrap;
            var versionCell = EventsDesign.Stack(versionLabel, Sub($"Imported {v.CreatedAtUtc.ToLocalTime():dd MMM · HH:mm}"));
            if (v.Id == latest?.Id) versionCell.Children.Add(Sub("Latest version"));
            else versionCell.Children.Add(Sub("Historical version"));
            var fileLabel = EventsDesign.Text(v.OriginalFileName ?? "—", 11);
            fileLabel.TextWrapping = TextWrapping.Wrap;
            var row = new StackPanel();
            var statusBadges = new WrapPanel();
            var availability = Badge(Status(v), Status(v) == "Available" ? "success" : "warning");
            availability.Margin = new(0, 0, 8, 0); statusBadges.Children.Add(availability);
            statusBadges.Children.Add(Badge(review, review == "Approved" ? "success" : review == "Rejected" ? "critical" : ""));
            var metadataRow = TableRow(widths, false,
                versionCell,
                EventsDesign.Stack(fileLabel, Sub(FileType(v) + " · " + Size(v))),
                EventsDesign.Stack(statusBadges,
                    WrappedSub($"Validation: {v.ValidationStatus} · Antivirus: {v.ScanStatus}"),
                    Sub(data.DeviceStatus.GetValueOrDefault(v.Id, "Devices not connected"))),
                DefaultSelectionCell(presentation, v.Id == selected?.Id));
            foreach (Border cell in ((Grid)metadataRow.Child).Children) cell.Padding = new(17, 8, 17, 8);
            var metadataGrid = (Grid)metadataRow.Child;
            metadataGrid.RowDefinitions.Add(new() { Height = GridLength.Auto });
            metadataGrid.RowDefinitions.Add(new() { Height = GridLength.Auto });
            bool? narrowMetadata = null;
            metadataRow.SizeChanged += (_, _) =>
            {
                var narrow = metadataRow.ActualWidth < 640;
                if (narrowMetadata == narrow) return;
                narrowMetadata = narrow;
                metadataGrid.ColumnDefinitions.Clear();
                foreach (var weight in narrow ? new double[] { 1, 1.5 } : widths)
                    metadataGrid.ColumnDefinitions.Add(new() { Width = new(weight, GridUnitType.Star) });
                for (var index = 0; index < metadataGrid.Children.Count; index++)
                {
                    Grid.SetColumn(metadataGrid.Children[index], narrow ? index % 2 : index);
                    Grid.SetRow(metadataGrid.Children[index], narrow ? index / 2 : 0);
                }
            };
            row.Children.Add(metadataRow);
            // Long eligibility explanations never split the horizontal button group.
            row.Children.Add(new Border { Padding = new(17, 0, 17, 8), Child = EventsDesign.Stack(action, unavailable) });
            body.Children.Add(new Border { BorderBrush = EventsDesign.B(EventsDesign.Line), BorderThickness = new(0, 0, 0, 1), Child = row });
        }
        if (presentation.Versions.Count == 0) body.Children.Add(EventsDesign.Gap(Sub("No local versions registered."), 16));
        var footer = EventsDesign.Stack(WrappedSub("Default selection requires file validation, antivirus clearance, and human approval. Device delivery is separate."), feedback);
        if (presentation.Versions.OrderByDescending(v => v.VersionNumber).FirstOrDefault(v => !v.IsEligible) is { } pending)
        {
            var validate = EventsDesign.Button("Validate pending upload", () => Update(() => data.ValidateAsync(pending.Id)), "outline");
            validate.IsEnabled = MayManage;
            footer.Children.Add(EventsDesign.Gap(validate, 8));
        }
        close = ShowModal(this, $"{Names(talk)} · Version history", $"{talk.Title} · Earlier versions are preserved. Live and prepared files are protected.",
            body, footer, 1040, () => !busy, historyStyle: true);
        _ = CheckAllReviewActions();
        if (openDetails is { } requested) ShowDetails(presentation.Versions.Single(v => v.Id == requested));

        void ShowDetails(LocalPresentationVersion version) => VersionDetails(talk, presentation, version, () =>
        {
            close();
            var fresh = talks.Single(t => t.Id == talk.Id);
            History(fresh, fresh.Presentations.Single(p => p.Id == presentation.Id), version.Id);
        });

        async Task CheckReviewAction(Guid id, Button button, TextBlock reason)
        {
            string? blocked;
            try { blocked = await data.ReviewUnavailableReasonAsync(presentation.Id, id); }
            catch (Exception error) { blocked = "Eligibility check unavailable: " + error.Message; }
            button.IsEnabled = blocked is null && MayManage;
            reason.Text = blocked is not null ? HistoryReviewMessage(blocked) :
                MayManage ? "" : "The operator is not authorized to open presentations.";
            reason.Visibility = string.IsNullOrEmpty(reason.Text) ? Visibility.Collapsed : Visibility.Visible;
            button.ToolTip = blocked is null && MayManage ? "Ready for read-only review" : reason.Text;
            AutomationProperties.SetItemStatus(button, blocked ?? "Eligible for read-only review");
        }
        async Task CheckAllReviewActions()
        {
            foreach (var item in reviewActions) await CheckReviewAction(item.Id, item.Button, item.Reason);
        }
    }

    private void VersionDetails(LocalTalk talk, LocalPresentation presentation, LocalPresentationVersion version, Action refreshHistory)
    {
        var body = new StackPanel();
        AutomationProperties.SetAutomationId(body, "VersionDetailsContent");
        var note = AgendaView.Input("Review note / Rejection reason");
        AutomationProperties.SetAutomationId(note, "VersionReviewNote");
        AutomationProperties.SetName(note, "Review note / Rejection reason");
        var feedback = WrappedSub("");
        AutomationProperties.SetAutomationId(feedback, "VersionReviewFeedback");
        var eligibility = WrappedSub("");
        var busy = false;
        string? openBlocked = "Checking file eligibility…";
        Action dismiss = () => { };
        Button open = null!, approve = null!, reject = null!;
        bool Active() => presentation.RuntimeState is { ActiveVersionId: not null } or { OpenedVersionId: not null } ||
            presentation.Versions.Any(v => v.State == LocalFileState.Live);
        void Controls()
        {
            open.IsEnabled = !busy && MayManage && openBlocked is null;
            approve.IsEnabled = !busy && MayManage && !Active() && version.IsEligible && version.IsLocallyAvailable &&
                version.State != LocalFileState.Failed && version.ValidationStatus == "Valid" && version.ScanStatus is "Passed" or "Complete";
            reject.IsEnabled = !busy && MayManage && !Active() && !string.IsNullOrWhiteSpace(note.Text) &&
                data.ExplicitDefaults.GetValueOrDefault(presentation.Id) != version.Id && presentation.DefaultVersionId != version.Id;
            note.IsEnabled = !busy;
            open.ToolTip = openBlocked ?? "Open a protected read-only review copy";
        }
        async Task Review(bool accepted)
        {
            if (busy) return;
            busy = true; Controls();
            var saved = false;
            try
            {
                await data.ReviewAsync(version.Id, accepted, Actor, note.Text);
                saved = true;
                await Reload();
                busy = false;
                dismiss();
                refreshHistory(); // Reopens this exact version with freshly persisted state and badges.
            }
            catch (Exception error)
            {
                feedback.Text = saved ? "The decision was saved, but the display could not refresh. Reopen Version Details." : ReviewFeedback(error);
            }
            finally { busy = false; Controls(); }
        }
        open = HistoryButton("Open for review", async () =>
        {
            if (busy) return;
            busy = true; Controls();
            try
            {
                await data.OpenForReviewAsync(presentation.Id, version.Id, Actor, PresentationReviewLauncher.Open);
                feedback.Text = "Opened a protected review copy. Upload any edits as a new version.";
            }
            catch (Exception error) { feedback.Text = ReviewFeedback(error); }
            finally { busy = false; Controls(); }
        }, "secondary", "eye");
        approve = HistoryButton("Approve", () => Review(true), "success", "check");
        reject = HistoryButton("Reject", () => Review(false), "danger", "close");
        AutomationProperties.SetAutomationId(open, "VersionReviewOpen");
        AutomationProperties.SetAutomationId(approve, "VersionReviewApprove");
        AutomationProperties.SetAutomationId(reject, "VersionReviewReject");
        var actions = new WrapPanel { Margin = new(0, 16, 0, 0), Children = { open, approve, reject } };
        note.TextChanged += (_, _) => Controls();
        Controls();

        var presentationInfo = new List<UIElement> {
            DetailValue("Speaker", Names(talk)), DetailValue("Version", $"v{version.VersionNumber}"),
            DetailValue("Uploaded by", UploaderName(version)),
            DetailValue("Uploaded at", version.CreatedAtUtc.ToLocalTime().ToString("f", CultureInfo.CurrentCulture)) };
        if (Default(presentation)?.Id == version.Id)
        {
            presentationInfo.Add(DetailValue("Default", "Current default"));
            if (data.ExplicitDefaults.ContainsKey(presentation.Id))
            {
                var selection = data.DefaultSelections.GetValueOrDefault(presentation.Id);
                presentationInfo.Add(DetailValue("Set by", DefaultSelectorName(selection)));
                if (selection is { SelectedAtUtc: var at } && at != default)
                    presentationInfo.Add(DetailValue("Selected at", at.ToLocalTime().ToString("f", CultureInfo.CurrentCulture)));
            }
            else presentationInfo.Add(DetailValue("Default selection", "Automatically selected"));
        }
        body.Children.Add(DetailSection("Presentation information", presentationInfo.ToArray()));
        body.Children.Add(DetailSection("Validation status",
            DetailValue("File validation", version.ValidationStatus), DetailValue("Antivirus scan", version.ScanStatus), eligibility));
        var decision = data.ReviewDecisions.GetValueOrDefault(version.Id);
        var review = decision?.Status ?? "Not reviewed";
        var reviewInfo = new List<UIElement> { Badge(review, review == "Approved" ? "success" : review == "Rejected" ? "critical" : "") };
        if (decision is not null)
        {
            var approved = review == "Approved";
            reviewInfo.Add(DetailValue(approved ? "Approved by" : "Rejected by", IdentityName(decision.ReviewerName, decision.IdentitySource)));
            reviewInfo.Add(DetailValue(approved ? "Approved at" : "Rejected at", decision.ReviewedAtUtc.ToLocalTime().ToString("f", CultureInfo.CurrentCulture)));
            if (!string.IsNullOrWhiteSpace(decision.Notes)) reviewInfo.Add(DetailValue(approved ? "Review note" : "Reason", decision.Notes));
        }
        body.Children.Add(DetailSection("Review information", reviewInfo.ToArray()));
        var reviewActionSection = DetailSection("Review actions", UploadField("Review note / Rejection reason", note),
            WrappedSub("A rejection reason is required. Approval does not change the default presentation."));
        reviewActionSection.Padding = new(0, 12, 0, 0);
        body.Children.Add(reviewActionSection);
        dismiss = ShowModal(this, $"Version v{version.VersionNumber} details",
            $"{version.OriginalFileName ?? "Filename unavailable"}\n{FileType(version)} · {Size(version)}", body,
            EventsDesign.Stack(actions, feedback), 680, () => !busy, historyStyle: true, scope: "VersionDetails");
        _ = CheckOpening();
        async Task CheckOpening()
        {
            try { openBlocked = await data.ReviewUnavailableReasonAsync(presentation.Id, version.Id); }
            catch (Exception error) { openBlocked = ReviewFeedback(error); }
            eligibility.Text = openBlocked is null ? "" : HistoryReviewMessage(openBlocked);
            eligibility.Visibility = openBlocked is null ? Visibility.Collapsed : Visibility.Visible;
            Controls();
        }
    }

    private static Border DetailSection(string title, params UIElement[] fields) => new()
    {
        BorderBrush = EventsDesign.B(EventsDesign.Line), BorderThickness = new(0, 1, 0, 0), Padding = new(0, 12, 0, 12),
        Child = EventsDesign.Stack(EventsDesign.Text(title, 13, 600), EventsDesign.Gap(EventsDesign.Stack(fields), 8))
    };

    private FrameworkElement DefaultSelectionCell(LocalPresentation presentation, bool selected)
    {
        if (!selected) return Badge("Not default", "");
        var cell = EventsDesign.Stack(Badge("Current default", "teal"));
        if (!data.ExplicitDefaults.ContainsKey(presentation.Id))
            cell.Children.Add(EventsDesign.Gap(WrappedSub("Automatically selected"), 4));
        else
        {
            var selection = data.DefaultSelections.GetValueOrDefault(presentation.Id);
            var actor = WrappedSub("Set by: " + DefaultSelectorName(selection));
            AutomationProperties.SetAutomationId(actor, "DefaultSelectedBy");
            cell.Children.Add(EventsDesign.Gap(actor, 4));
            if (selection is { SelectedAtUtc: var at } && at != default)
            {
                var date = WrappedSub(at.ToLocalTime().ToString("dd MMM yyyy · HH:mm", CultureInfo.CurrentCulture));
                AutomationProperties.SetAutomationId(date, "DefaultSelectedAt");
                cell.Children.Add(date);
            }
        }
        return cell;
    }

    private string DefaultSelectorName(PresentationDefaultSelection? selection)
    {
        var name = selection?.UserName;
        if (name is not null && (Guid.TryParse(name, out _) || name.StartsWith("USR-", StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith("operator-", StringComparison.OrdinalIgnoreCase) || name.Contains('@')))
        {
            // A current profile cannot supply a missing historical name snapshot.
            return "Unavailable";
        }
        return IdentityName(name, null);
    }

    private static TextBlock DetailValue(string label, string value)
    {
        var text = EventsDesign.Text($"{label}: {value}", 12);
        text.TextWrapping = TextWrapping.Wrap;
        return text;
    }

    private string UploaderName(LocalPresentationVersion version)
    {
        if (data.Uploaders.TryGetValue(version.Id, out var uploader)) return IdentityName(uploader.DisplayName, uploader.Kind);
        // Legacy local uploads carry a name in Source, but never infer the uploader
        // from associated speakers or expose unknown/internal source identifiers.
        var legacy = version.Source.StartsWith("USB:", StringComparison.Ordinal) ? version.Source[4..] : "";
        if (legacy == DemoAdministrationWorkspace.LegacyOperatorName) return legacy;
        var matches = admin?.Users.Where(u => u.Id == legacy || u.Name == legacy).ToArray();
        return matches is { Length: 1 } ? matches[0].Name : "Unavailable";
    }

    private static string IdentityName(string? name, string? source)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Contains("ISOLATED", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("fixture", StringComparison.OrdinalIgnoreCase)) return "Unavailable";
        return name + (source == "Authorized Demo identity" ? " (Demo operator)" : "");
    }

    private static string ReviewFeedback(Exception error) => error switch
    {
        Microsoft.EntityFrameworkCore.DbUpdateException => "The decision could not be saved to the local database. Please retry.",
        Microsoft.Data.Sqlite.SqliteException => "The local database is unavailable. The decision was not saved.",
        IOException => "The required local file could not be read. Check file availability and try again.",
        _ => HistoryReviewMessage(error.Message)
    };

    private static TextBlock WrappedSub(string value)
    { var text = Sub(value); text.TextWrapping = TextWrapping.Wrap; return text; }

    private static string HistoryReviewMessage(string value) =>
        value.Replace("SHA-256", "File integrity", StringComparison.OrdinalIgnoreCase)
            .Replace("SHA256", "File integrity", StringComparison.OrdinalIgnoreCase);

    internal static Button HistoryButton(string label, Func<Task> action, string variant, string icon)
    {
        // sRGB values measured from the original Lovable CSS tokens in Chromium:
        // --primary, --secondary, --destructive, --primary-foreground.
        var fill = variant == "danger" ? "#D03739" : variant == "success" ? "#007049" : variant == "primary" ? EventsDesign.Primary :
            variant == "secondary" ? "#EBF0F5" : EventsDesign.Background;
        var ink = variant is "primary" or "danger" or "success" ? "#FFFFFF" : variant == "teal-outline" ? EventsDesign.Primary : EventsDesign.Fg;
        var button = EventsDesign.Button(label, action, variant is "primary" or "danger" or "success" ? "primary" : "outline");
        var path = icon switch
        {
            "eye" => "M2 12C6 4 18 4 22 12C18 20 6 20 2 12 M15 12A3 3 0 1 1 9 12A3 3 0 1 1 15 12",
            "star" => "M12 3L14.8 8.7L21 9.6L16.5 14L17.6 20.2L12 17.3L6.4 20.2L7.5 14L3 9.6L9.2 8.7Z",
            "close" => "M6 6L18 18 M18 6L6 18",
            "check" => "M5 12L9 16L19 6",
            _ => "M12 22A10 10 0 1 1 12 2A10 10 0 1 1 12 22 M12 11V17 M12 7V7.1"
        };
        var text = EventsDesign.Text(label, 12, 500, ink);
        button.Content = new StackPanel { Orientation = Orientation.Horizontal, Children = { Icon(path, ink), text } };
        void Colors(bool hover)
        {
            button.Background = EventsDesign.B(hover && variant == "teal-outline" ? EventsDesign.Accent : fill);
            button.Foreground = EventsDesign.B(ink);
            button.BorderBrush = EventsDesign.B(variant == "teal-outline" ? EventsDesign.Primary : variant == "secondary" ? EventsDesign.Line : fill);
            button.BorderThickness = new(variant is "teal-outline" or "secondary" ? 1 : 0);
        }
        Colors(false);
        button.MouseEnter += (_, _) => Colors(true);
        button.MouseLeave += (_, _) => Colors(false);
        button.Margin = new(0, 0, 8, 8);
        return button;
    }

    private Action Modal(string title, string description, UIElement body, UIElement footer, double width, Func<bool>? canClose = null) =>
        ShowModal(this, title, description, body, footer, width, canClose);

    internal static Action ShowModal(FrameworkElement owner, string title, string description, UIElement body, UIElement footer,
        double width, Func<bool>? canClose = null, bool historyStyle = false, string scope = "History")
    {
        DependencyObject? ancestor = owner;
        while (ancestor is not null && ancestor is not LovableShell) ancestor = VisualTreeHelper.GetParent(ancestor);
        var shell = ancestor as LovableShell ?? Application.Current.MainWindow?.Content as LovableShell
            ?? throw new InvalidOperationException("No active application shell is available for this dialog. Reopen the page and try again.");
        var focus = Keyboard.FocusedElement;
        var enabled = shell.Children.Cast<UIElement>().Where(e => e.IsEnabled).ToArray();
        foreach (var control in enabled) control.IsEnabled = false;
        var overlay = new Grid { Background = EventsDesign.B("#991B212F"), Tag = "TalkWorkflowModal" };
        Panel.SetZIndex(overlay, 100 + shell.Children.Count);
        Grid.SetColumnSpan(overlay, Math.Max(1, shell.ColumnDefinitions.Count));
        Grid.SetRowSpan(overlay, Math.Max(1, shell.RowDefinitions.Count));
        KeyboardNavigation.SetTabNavigation(overlay, KeyboardNavigationMode.Cycle);
        TextOptions.SetTextFormattingMode(overlay, TextFormattingMode.Ideal);
        TextOptions.SetTextRenderingMode(overlay, TextRenderingMode.ClearType);
        var layout = new DockPanel { Margin = new(24) };
        var surface = new Border { Width = Math.Min(width, shell.ActualWidth - 32), CornerRadius = new(8), Margin = new(16),
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Child = layout,
            Background = EventsDesign.B(EventsDesign.Background), BorderBrush = EventsDesign.B(EventsDesign.Line), BorderThickness = new(1),
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 24, ShadowDepth = 5, Opacity = .18 } };
        if (historyStyle) surface.MaxHeight = Math.Max(1, shell.ActualHeight - 32);
        void Resize(object _, SizeChangedEventArgs args)
        {
            surface.Width = Math.Min(width, Math.Max(1, args.NewSize.Width - 32));
            if (historyStyle) surface.MaxHeight = Math.Max(1, args.NewSize.Height - 32);
        }
        shell.SizeChanged += Resize;
        void Restore()
        {
            shell.SizeChanged -= Resize;
            foreach (var control in enabled) control.IsEnabled = true;
        }
        void Close()
        {
            if (canClose?.Invoke() == false || !shell.Children.Contains(overlay)) return;
            shell.Children.Remove(overlay);
            shell.ResumeTalkLayout();
            if (focus is not null) Keyboard.Focus(focus);
        }
        overlay.Unloaded += (_, _) => Restore();
        var close = historyStyle ? HistoryButton("Close", () => { Close(); return Task.CompletedTask; }, "danger", "close") :
            EventsDesign.Button("Close", () => { Close(); return Task.CompletedTask; }, "ghost");
        if (historyStyle) AutomationProperties.SetAutomationId(close, scope + "CloseTop");
        var cross = Icon("M6 6l12 12 M18 6L6 18", historyStyle ? "#FFFFFF" : EventsDesign.Fg);
        cross.Margin = new(0);
        close.Content = cross;
        close.Width = 30;
        close.Padding = new(0);
        close.VerticalAlignment = VerticalAlignment.Top;
        var heading = new DockPanel();
        DockPanel.SetDock(close, Dock.Right);
        heading.Children.Add(close);
        var detail = EventsDesign.Text(description, 13, 400, EventsDesign.Muted);
        detail.TextWrapping = TextWrapping.Wrap;
        var caption = EventsDesign.Text(title, 18, 600);
        caption.TextWrapping = TextWrapping.Wrap;
        heading.Children.Add(EventsDesign.Stack(caption, EventsDesign.Gap(detail, 6)));
        DockPanel.SetDock(heading, Dock.Top);
        layout.Children.Add(heading);
        var actions = new Border { Margin = scope == "VersionDetails" ? new(0) : new(0, 16, 0, 0), Child = footer };
        DockPanel.SetDock(actions, Dock.Bottom);
        layout.Children.Add(actions);
        var scroll = new ScrollViewer { Margin = new(0, 16, 0, 0), Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        if (historyStyle)
        {
            // ScrollViewer's default keyboard FocusVisualStyle draws a dotted
            // rectangle around the whole viewport. Keep keyboard scrolling and
            // button/input focus indicators, suppress only this container adorner.
            scroll.FocusVisualStyle = null;
            AutomationProperties.SetAutomationId(scroll, scope + "ScrollBody");
        }
        layout.Children.Add(scroll);
        overlay.Children.Add(surface);
        overlay.PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) { Close(); e.Handled = true; } };
        shell.Children.Add(overlay);
        close.Focus();
        return Close;
    }

    private static Viewbox Icon(string path, string color = EventsDesign.Fg)
    {
        var canvas = new Canvas { Width = 24, Height = 24 };
        canvas.Children.Add(new System.Windows.Shapes.Path { Data = Geometry.Parse(path), Stroke = EventsDesign.B(color), StrokeThickness = 2,
            StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round });
        return new Viewbox { Width = 16, Height = 16, Margin = new(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center, Child = canvas };
    }

    private sealed record TalkChoice(LocalTalk Talk, string? PresentationKey, string Label)
    {
        public override string ToString() => Label;
    }
}
