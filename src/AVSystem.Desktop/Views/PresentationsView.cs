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

    public PresentationsView(DemoConferenceWorkspace? demo, DemoAdministrationWorkspace? admin, CatalogEvent? activeEvent, string currentHall)
    {
        this.demo = demo;
        this.admin = admin;
        var demoRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Technite", "Demo");
        data = new(Environment.GetEnvironmentVariable("TECHNITE_DEMO_PRESENTATION_ROOT") is { Length: > 0 } root
            ? root : Path.Combine(demoRoot, "PresentationPackages"), () => MayManage);
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal);
        TextOptions.SetTextRenderingMode(this, TextRenderingMode.ClearType);
        Layout();
        Loaded += async (_, _) =>
        {
            if (loaded) return;
            loaded = true;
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
                    await data.InitializeAsync(catalog, DemoAgendaSchedule.Effective(catalog, assignments, history).Values);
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
            }
            catch (Exception error)
            {
                System.Diagnostics.Trace.TraceError("Presentations load: {0}", error);
                message = "The local presentation package could not be opened.";
                RenderRows();
            }
        };
    }

    private bool MayManage => admin is { Users.Count: > 0 } && admin.Can("Manage presentations");
    private string Actor => MayManage ? admin!.CurrentUser.Name : throw new UnauthorizedAccessException("The demo operator cannot manage presentations.");

    private void Layout()
    {
        var heading = new DockPanel();
        uploadButton = EventsDesign.Button("Upload presentation", () => { Upload(); return Task.CompletedTask; }, "primary");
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
                    foreach (var row in group.Rows) table.Children.Add(PresentationRow(row, zone));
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
            return TableRow(TableWidths, false, identity,
                Badge(selected is null ? "—" : $"v{selected.VersionNumber}", selected is null ? "" : "teal"),
                versions,
                EventsDesign.Stack(EventsDesign.Text(FileType(file), 11), EventsDesign.Gap(Sub(file is null ? "No local file" : Size(file)), 5)),
                EventsDesign.Stack(Badge(status == "Available" ? "Checksum verified" : status,
                    status == "Available" ? "success" : status == "Failed" ? "critical" : file is null ? "" : "warning"),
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

    private void History(LocalTalk talk, LocalPresentation presentation)
    {
        double[] widths = [170, 220, 160, 150];
        var body = new StackPanel();
        if (eventCatalog is { } catalog)
        {
            var session = catalog.Sessions.Single(s => s.Id == talk.Session.ExternalSessionId);
            var context = Sub($"{catalog.Name} · Day {catalog.Days.Single(d => d.Id == session.DayId).Number} · " +
                $"{catalog.Halls.Single(h => h.Id == session.HallId).Name} · {session.Title} · {TalkTime(talk, TimeZoneInfo.FindSystemTimeZoneById(catalog.Timezone))}");
            context.TextWrapping = TextWrapping.Wrap;
            body.Children.Add(context);
        }
        var selected = Default(presentation);
        body.Children.Add(EventsDesign.Gap(EventsDesign.Text(selected is null ? "Default presentation: None" :
            $"Default presentation: v{selected.VersionNumber} · {(data.ExplicitDefaults.ContainsKey(presentation.Id) ? "Explicit selection" : "Latest eligible")}", 12, 600), 8));
        body.Children.Add(Header(widths, "Immutable version", "File details", "Validation / devices", "Default"));
        var feedback = Sub("");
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
        foreach (var v in presentation.Versions.OrderByDescending(v => v.VersionNumber))
        {
            var review = data.ReviewStatus.GetValueOrDefault(v.Id, "Not reviewed");
            var action = new StackPanel();
            if (v.Id == selected?.Id) action.Children.Add(Badge("Current default", "teal"));
            if (v.Id != data.ExplicitDefaults.GetValueOrDefault(presentation.Id))
            {
                var button = EventsDesign.Button($"Set v{v.VersionNumber} as default", () =>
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
                    dismiss = Modal($"Promote version {v.VersionNumber}?", "This version will become the default for future preparation. The previous default is preserved.",
                        Sub($"Event: {demo?.Catalog.Name}"), new StackPanel { Orientation = Orientation.Horizontal, Children = { cancel, confirm } }, 512);
                    return Task.CompletedTask;
                }, "outline");
                button.IsEnabled = MayManage && review == "Approved" && v.IsEligible && v.IsLocallyAvailable && presentation.RuntimeState?.ActiveVersionId is null &&
                    presentation.RuntimeState?.OpenedVersionId is null && !presentation.Versions.Any(x => x.State == LocalFileState.Live);
                action.Children.Add(button);
            }
            var details = EventsDesign.Button("View details", () =>
            {
                var note = AgendaView.Input("Review note or rejection reason");
                var result = Sub("");
                result.TextWrapping = TextWrapping.Wrap;
                Action dismiss = () => { };
                var changes = new WrapPanel();
                async Task Review(bool approve)
                {
                    try
                    {
                        await data.ReviewAsync(v.Id, approve, Actor, note.Text);
                        await Reload();
                        dismiss();
                        close();
                        var fresh = talks.Single(t => t.Id == talk.Id);
                        History(fresh, fresh.Presentations.Single(p => p.Id == presentation.Id));
                    }
                    catch (Exception error) { result.Text = error.Message; }
                }
                var approve = EventsDesign.Button("Approve", () => Review(true), "primary");
                var reject = EventsDesign.Button("Reject", () => Review(false), "outline");
                var opening = false;
                var open = EventsDesign.Button("Open for review", async () =>
                {
                    if (opening) return;
                    opening = true;
                    try
                    {
                        await data.OpenForReviewAsync(presentation.Id, v.Id, Actor, PresentationReviewLauncher.Open);
                        result.Text = "Review copy sent to the viewer. Save changes as a new version through Upload.";
                    }
                    catch (Exception error) { result.Text = error.Message; }
                    finally { opening = false; }
                }, "outline");
                var protectedVersion = v.State == LocalFileState.Live ||
                    presentation.RuntimeState?.ActiveVersionId == v.Id || presentation.RuntimeState?.OpenedVersionId == v.Id;
                approve.IsEnabled = MayManage && !protectedVersion && v.IsEligible && v.IsLocallyAvailable;
                reject.IsEnabled = MayManage && !protectedVersion && data.ExplicitDefaults.GetValueOrDefault(presentation.Id) != v.Id;
                open.IsEnabled = MayManage;
                changes.Children.Add(open);
                changes.Children.Add(approve);
                changes.Children.Add(reject);
                var metadata = Sub($"SHA-256: {v.ChecksumSha256}\nValidation: {v.ValidationStatus}\nAntivirus: {v.ScanStatus}\nReview: {review}\n" +
                    $"Upload notes: {data.VersionNotes.GetValueOrDefault(v.Id, "None")}\n" +
                    $"Review history: {data.ReviewHistory.GetValueOrDefault(v.Id, "No decisions recorded")}\n" +
                    $"{(approve.IsEnabled ? "" : "Approval requires an eligible, scanned file and an authorized operator.")}");
                metadata.TextWrapping = TextWrapping.Wrap;
                dismiss = Modal($"Version v{v.VersionNumber} details", v.OriginalFileName ?? talk.Title,
                    EventsDesign.Stack(metadata, UploadField("Review note or rejection reason", note), result), changes, 600);
                return Task.CompletedTask;
            }, "outline");
            action.Children.Add(EventsDesign.Gap(details, 4));
            var hash = v.ChecksumSha256;
            var versionLabel = EventsDesign.Text(v.StableVersionId, 11, 700);
            versionLabel.TextWrapping = TextWrapping.Wrap;
            var versionCell = EventsDesign.Stack(versionLabel, Sub($"Imported {v.CreatedAtUtc.ToLocalTime():dd MMM · HH:mm}"), Sub(v.Source));
            if (v.Id == latest?.Id) versionCell.Children.Add(Sub("Latest version"));
            var fileLabel = EventsDesign.Text(v.OriginalFileName ?? "—", 11);
            fileLabel.TextWrapping = TextWrapping.Wrap;
            body.Children.Add(TableRow(widths, false,
                versionCell,
                EventsDesign.Stack(fileLabel, Sub(Size(v)),
                    Sub($"SHA-256: {hash[..Math.Min(8, hash.Length)]}…{hash[Math.Max(0, hash.Length - 8)..]}")),
                EventsDesign.Stack(Badge(Status(v), Status(v) == "Available" ? "success" : "warning"),
                    Sub($"Validation: {v.ValidationStatus}"),
                    Sub($"Antivirus: {v.ScanStatus}"),
                    Badge(review, review == "Approved" ? "success" : review == "Rejected" ? "critical" : ""),
                    Sub(data.DeviceStatus.GetValueOrDefault(v.Id, "Devices not connected"))), action));
        }
        if (presentation.Versions.Count == 0) body.Children.Add(EventsDesign.Gap(Sub("No local versions registered."), 16));
        var footer = EventsDesign.Stack(Sub("Default selection requires file validation, antivirus clearance, and human approval. Device delivery is separate."), feedback);
        if (presentation.Versions.OrderByDescending(v => v.VersionNumber).FirstOrDefault(v => !v.IsEligible) is { } pending)
        {
            var validate = EventsDesign.Button("Validate pending upload", () => Update(() => data.ValidateAsync(pending.Id)), "outline");
            validate.IsEnabled = MayManage;
            footer.Children.Add(EventsDesign.Gap(validate, 8));
        }
        close = Modal($"{Names(talk)} · Version history", $"{talk.Title} · Earlier versions are preserved. Live and prepared files are protected.",
            body, footer, 768, () => !busy);
    }

    private Action Modal(string title, string description, UIElement body, UIElement footer, double width, Func<bool>? canClose = null)
    {
        DependencyObject? ancestor = this;
        while (ancestor is not null && ancestor is not LovableShell) ancestor = VisualTreeHelper.GetParent(ancestor);
        if (ancestor is not LovableShell shell) return () => { };
        var focus = Keyboard.FocusedElement;
        var enabled = shell.Children.Cast<UIElement>().Where(e => e.IsEnabled).ToArray();
        foreach (var control in enabled) control.IsEnabled = false;
        var overlay = new Grid { Background = EventsDesign.B("#991B212F") };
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
        void Resize(object _, SizeChangedEventArgs args) => surface.Width = Math.Min(width, Math.Max(1, args.NewSize.Width - 32));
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
            if (focus is not null) Keyboard.Focus(focus);
        }
        overlay.Unloaded += (_, _) => Restore();
        var close = EventsDesign.Button("Close", () => { Close(); return Task.CompletedTask; }, "ghost");
        var cross = Icon("M6 6l12 12 M18 6L6 18");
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
        var actions = new Border { Margin = new(0, 16, 0, 0), Child = footer };
        DockPanel.SetDock(actions, Dock.Bottom);
        layout.Children.Add(actions);
        var scroll = new ScrollViewer { Margin = new(0, 16, 0, 0), Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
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
