using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Shapes;
using AVSystem.Core.Demo;
using AVSystem.Core.Domain;
using AVSystem.Core.Events;
using AVSystem.Infrastructure.Events;

namespace AVSystem.Desktop.Views;

// Native Speakers surface matching the approved Lovable Speakers route. The page
// projects the existing agenda and presentation stores; it does not create a
// second scheduling or presentation workflow.
public sealed class SpeakersView : StackPanel
{
    private readonly DemoConferenceWorkspace model;
    private readonly DemoAdministrationWorkspace? admin;
    private readonly Action<string> navigate;
    private readonly Func<string, TalkNavigation, Task>? navigateTalk;
    private string? selectedTalkId;
    private IReadOnlyDictionary<Guid, Guid> defaults = new Dictionary<Guid, Guid>();
    private IReadOnlyDictionary<Guid, string> reviews = new Dictionary<Guid, string>();
    private readonly ComboBox day = new(), hall = new(), session = new();
    private readonly TextBox search = new();
    private readonly StackPanel cards = new();
    private bool loaded;
    private CatalogEvent catalog = null!;
    private Dictionary<string, AgendaSlot> slots = new(StringComparer.Ordinal);
    private List<LocalTalk> localTalks = [];
    private CatalogSpeaker? selected;

    public SpeakersView(DemoConferenceWorkspace model, DemoAdministrationWorkspace? admin, Action<string> navigate,
        Func<string, TalkNavigation, Task>? navigateTalk = null)
    {
        this.model = model;
        this.admin = admin;
        this.navigate = navigate;
        this.navigateTalk = navigateTalk;
        Margin = new(0, 0, 0, 20);
        Loaded += async (_, _) =>
        {
            if (loaded) return;
            loaded = true;
            try
            {
                if (model.Catalog is null) await model.LoadAsync();
                catalog = model.Catalog ?? throw new InvalidOperationException("Demo catalog unavailable.");
                await ReloadData();
                Render();
            }
            catch (Exception error)
            {
                System.Diagnostics.Trace.TraceError("Speakers load: {0}", error);
                Children.Add(EventsDesign.Text("Unable to load the local speaker roster.", 12));
            }
        };
    }

    private string AgendaDatabase => Environment.GetEnvironmentVariable("TECHNITE_DEMO_AGENDA_DB") is { Length: > 0 } db
        ? db : System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Technite", "Demo", "agenda-assignments.sqlite");

    private async Task ReloadData()
    {
        var assignments = File.Exists(AgendaDatabase) ? await new DemoAgendaAssignments(AgendaDatabase).ReadAsync(catalog.Id) : [];
        var history = File.Exists(AgendaDatabase) ? new DemoAgendaSchedule(AgendaDatabase).History(catalog.Id) : [];
        slots = DemoAgendaSchedule.Effective(catalog, assignments, history);
        var root = Environment.GetEnvironmentVariable("TECHNITE_DEMO_PRESENTATION_ROOT") is { Length: > 0 } value
            ? value : System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Technite", "Demo", "PresentationPackages");
        var package = new DemoPresentationWorkspace(root);
        await package.InitializeAsync(catalog, slots.Values);
        localTalks = await package.ReadAsync();
        defaults = package.ExplicitDefaults;
        reviews = package.ReviewStatus;
    }

    private void Render()
    {
        Children.Clear();
        var heading = new DockPanel { LastChildFill = false };
        heading.Children.Add(EventsDesign.Stack(EventsDesign.Text("Speakers", 25, 800),
            EventsDesign.Gap(EventsDesign.Text("Speaker roster, session assignments, and presentation availability.", 12, 400, EventsDesign.Muted), 5)));
        Children.Add(heading);

        var toolbar = new WrapPanel { Margin = new(0, 17, 0, 18) };
        var searchHost = SearchHost();
        toolbar.Children.Add(searchHost);
        Configure(day, "Day filter", 150); Configure(hall, "Hall filter", 150); Configure(session, "Session filter", 220);
        SetOptions(day, "All days", catalog.Days.OrderBy(x => x.Date).Select(x => new Choice(x.Id, $"Day {x.Number} · {x.Date:dd MMM}")), null);
        SetOptions(hall, "All halls", catalog.Halls.Select(x => new Choice(x.Id, x.Name)), null);
        SetOptions(session, "All sessions", catalog.Sessions.Select(x => new Choice(x.Id, x.Title)), null);
        toolbar.Children.Add(day); toolbar.Children.Add(hall); toolbar.Children.Add(session);
        void UpdateSessions()
        {
            var prior = (session.SelectedItem as Choice)?.Id;
            SetOptions(session, "All sessions", SpeakersQuery.Sessions(catalog, (day.SelectedItem as Choice)?.Id,
                (hall.SelectedItem as Choice)?.Id).Select(s => new Choice(s.Id, s.Title)), prior);
            RefreshCards();
        }
        day.SelectionChanged += (_, _) => UpdateSessions(); hall.SelectionChanged += (_, _) => UpdateSessions(); session.SelectionChanged += (_, _) => RefreshCards();
        Children.Add(toolbar);

        // Lovable renders the section-grid directly on the page background. Each
        // speaker card owns its header, divider, and padded content surface.
        Children.Add(cards);
        var footer = new DockPanel { Margin = new(0, 20, 0, 0) };
        footer.Children.Add(EventsDesign.Text("Local operation ready · " + (catalog.Halls.FirstOrDefault()?.Name ?? "No hall"), 9, 400, EventsDesign.Muted));
        var right = EventsDesign.Text("Technite AV Operations · Prototype", 9, 400, EventsDesign.Muted); DockPanel.SetDock(right, Dock.Right); footer.Children.Add(right);
        Children.Add(footer);
        RefreshCards();
    }

    private Border SearchHost()
    {
        const string placeholder = "Search speakers…";
        search.FontFamily = EventsDesign.Font(400); search.FontSize = 12; search.BorderThickness = new(0); search.Background = Brushes.Transparent;
        search.VerticalContentAlignment = VerticalAlignment.Center; AutomationProperties.SetName(search, placeholder);
        var hint = EventsDesign.Text(placeholder, 12, 400, EventsDesign.Muted); hint.IsHitTestVisible = false;
        var host = new Grid(); host.Children.Add(search); host.Children.Add(hint);
        search.TextChanged += (_, _) => { hint.Visibility = search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed; RefreshCards(); };
        search.GotKeyboardFocus += (_, _) => hint.Visibility = Visibility.Collapsed;
        search.LostKeyboardFocus += (_, _) => hint.Visibility = search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        var content = new DockPanel(); var icon = EventsDesign.Icon("search"); icon.Margin = new(0, 0, 8, 0); content.Children.Add(icon); content.Children.Add(host);
        return new Border { Width = 260, Height = 38, Margin = new(0, 0, 10, 8), Padding = new(11, 0, 11, 0), Background = Brushes.White, BorderBrush = EventsDesign.B(EventsDesign.Line), BorderThickness = new(1), CornerRadius = new(6), Child = content };
    }

    private void RefreshCards()
    {
        if (catalog is null) return;
        cards.Children.Clear();
        if (selected is not null) { RenderDetails(selected); return; }
        var selectedDay = (day.SelectedItem as Choice)?.Id; var selectedHall = (hall.SelectedItem as Choice)?.Id; var selectedSession = (session.SelectedItem as Choice)?.Id;
        var speakers = SpeakersQuery.Directory(catalog, slots.Values, search.Text, selectedDay, selectedHall, selectedSession);
        var grid = new UniformGrid { Columns = 3, HorizontalAlignment = HorizontalAlignment.Stretch };
        foreach (var speaker in speakers) grid.Children.Add(SpeakerCard(speaker));
        cards.Children.Add(grid);
        if (speakers.Length == 0) cards.Children.Add(new Border { Padding = new(20, 70, 20, 70), Child = EventsDesign.Text("No results found", 17, 700, EventsDesign.Fg), HorizontalAlignment = HorizontalAlignment.Stretch });
    }

    private bool Matches(AgendaSlot talk, string? dayId, string? hallId, string? sessionId)
    {
        var s = catalog.Sessions.Single(x => x.Id == talk.SessionId);
        return (dayId is null || s.DayId == dayId) && (hallId is null || s.HallId == hallId) && (sessionId is null || s.Id == sessionId);
    }

    private Border SpeakerCard(CatalogSpeaker speaker)
    {
        var talks = SpeakersQuery.Talks(catalog, slots.Values, speaker.Id);
        var first = talks.FirstOrDefault();
        var state = Availability(speaker, talks);
        var status = StatusBadge(state); status.Margin = new(8, 0, 0, 0);
        var initials = Initials(speaker.Name);
        var avatarText = EventsDesign.Text(initials, 17, 750, EventsDesign.Primary);
        avatarText.HorizontalAlignment = HorizontalAlignment.Center;
        avatarText.VerticalAlignment = VerticalAlignment.Center;
        var avatar = new Border { Width = 48, Height = 48, CornerRadius = new(24), Background = EventsDesign.B(EventsDesign.Accent), Child = avatarText, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
        var professional = EventsDesign.Text($"{speaker.Title ?? "Speaker"}{(string.IsNullOrWhiteSpace(speaker.Affiliation) ? "" : " · " + speaker.Affiliation)}", 11, 400, EventsDesign.Muted);
        professional.TextWrapping = TextWrapping.Wrap;
        professional.Margin = new(13, 0, 0, 0);
        var ident = new Grid { Margin = new(0, 0, 0, 14) };
        ident.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        ident.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        ident.Children.Add(avatar); Grid.SetColumn(professional, 1); ident.Children.Add(professional);
        var talkTitle = EventsDesign.Text(first?.Title ?? "No scheduled talk", 14, 700); talkTitle.TextWrapping = TextWrapping.Wrap; talkTitle.Margin = new(0, 0, 0, 10);
        var presentation = first is null ? null : localTalks.FirstOrDefault(x => x.ExternalTalkId == first.TalkId)?.Presentations.FirstOrDefault();
        var defaultVersion = presentation is null ? null : SpeakersQuery.Default(presentation, defaults, reviews)?.VersionNumber;
        var schedule = first is null ? "No scheduled presentation" : $"{first.Start:HH:mm} EET · {(first.End - first.Start).TotalMinutes:0} minutes · Default {(defaultVersion is null ? "—" : "v" + defaultVersion)}";
        var scheduleText = EventsDesign.Text(schedule, 10, 400, EventsDesign.Muted); scheduleText.TextWrapping = TextWrapping.Wrap;
        if (talks.Length > 1) scheduleText.Text += $" · {talks.Length} talks";
        var actions = new WrapPanel { Margin = new(0, 16, 0, 0) };
        var edit = EventsDesign.Button("Edit agenda", () => BeginCardAction(speaker, TalkNavigationAction.EditAgenda), "outline", "calendar");
        var open = EventsDesign.Button("Open presentations", () => BeginCardAction(speaker, TalkNavigationAction.OpenHistory), "outline", "files");
        edit.Margin = new(0, 0, 8, 0);
        edit.IsEnabled = admin is { Users.Count: > 0 } && admin.Can("Manage agenda");
        open.IsEnabled = admin is { Users.Count: > 0 } && admin.Can("View events");
        AutomationProperties.SetAutomationId(edit, "EditSpeakerAgenda:" + speaker.Id);
        AutomationProperties.SetAutomationId(open, "OpenSpeakerPresentations:" + speaker.Id);
        actions.Children.Add(edit); actions.Children.Add(open);
        var body = new Border { Padding = new(20), Child = EventsDesign.Stack(ident, talkTitle, scheduleText, actions) };
        var panel = EventsDesign.Panel(speaker.Name, body, compact: false, action: status);
        var header = (DockPanel)((Border)((StackPanel)panel.Child).Children[0]).Child;
        var name = (TextBlock)header.Children[header.Children.Count - 1];
        header.Children.Remove(name);
        var details = new Button { Content = name, Background = Brushes.Transparent, BorderThickness = new(0), Padding = new(0),
            HorizontalContentAlignment = HorizontalAlignment.Left, Cursor = System.Windows.Input.Cursors.Hand };
        details.Template = (ControlTemplate)System.Windows.Markup.XamlReader.Parse("<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='Button'><Border Background='{TemplateBinding Background}'><ContentPresenter/></Border></ControlTemplate>");
        details.Click += (_, _) => { selected = speaker; selectedTalkId = null; RefreshCards(); };
        AutomationProperties.SetName(details, "Speaker details " + speaker.Name);
        AutomationProperties.SetAutomationId(details, "Speaker:" + speaker.Id);
        header.Children.Add(details);
        panel.Margin = new(0, 0, 18, 18);
        return panel;
    }

    private bool openingCardAction;
    private async Task BeginCardAction(CatalogSpeaker speaker, TalkNavigationAction action)
    {
        if (openingCardAction) return;
        openingCardAction = true;
        try
        {
            if (action == TalkNavigationAction.EditAgenda && !(admin is { Users.Count: > 0 } && admin.Can("Manage agenda")))
                throw new UnauthorizedAccessException("The operator is not authorized to edit agenda items.");
            await ReloadData();
            bool Authorized(string eventId, string hallId) => eventId == model.Catalog.Id && catalog.Halls.Any(h => h.Id == hallId) &&
                admin is { Users.Count: > 0 } && admin.Can("View events");
            var candidates = SpeakersQuery.ActionTalks(catalog, slots.Values, speaker.Id, (day.SelectedItem as Choice)?.Id,
                (hall.SelectedItem as Choice)?.Id, (session.SelectedItem as Choice)?.Id, Authorized);
            if (candidates.Length == 0) throw new InvalidOperationException("No authorized talks are available for this speaker in the current filters.");
            async Task Open(AgendaSlot talk)
            {
                try
                {
                    if (navigateTalk is null) throw new InvalidOperationException("Talk navigation is unavailable.");
                    await navigateTalk(action == TalkNavigationAction.EditAgenda ? "agenda" : "presentations",
                        new(catalog.Id, talk.TalkId, action, speaker.Id));
                }
                catch (Exception error) { ShowActionError(error); }
            }
            if (candidates.Length == 1) { await Open(candidates[0]); return; }
            var choices = new StackPanel();
            Action close = () => { };
            foreach (var group in candidates.GroupBy(t => catalog.Days.Single(d => d.Id == catalog.Sessions.Single(s => s.Id == t.SessionId).DayId)))
            {
                choices.Children.Add(EventsDesign.Gap(EventsDesign.Text($"Day {group.Key.Number} · {group.Key.Date:dd MMMM yyyy}", 13, 750), 8));
                foreach (var talk in group)
                {
                    var location = SpeakersQuery.Resolve(catalog, slots.Values, new(catalog.Id, talk.TalkId, action, speaker.Id), Authorized);
                    var local = localTalks.SingleOrDefault(t => t.ExternalTalkId == talk.TalkId);
                    var availability = local is null ? "Missing" : SpeakersQuery.TalkAvailability(local, defaults, reviews);
                    var button = EventsDesign.Button("Select talk " + talk.TalkId, async () => { close(); await Open(talk); }, "outline");
                    button.Height = double.NaN; button.Padding = new(12, 10, 12, 10); button.Margin = new(0, 8, 0, 0);
                    button.HorizontalAlignment = HorizontalAlignment.Stretch; button.HorizontalContentAlignment = HorizontalAlignment.Left;
                    var title = EventsDesign.Text(talk.Title, 12, 700); title.TextWrapping = TextWrapping.Wrap;
                    var context = EventsDesign.Text($"{location.Hall.Name} · {location.Session.Title}\n{talk.Start:HH:mm}–{talk.End:HH:mm} · Presentation: {availability}", 11, 400, EventsDesign.Muted);
                    context.TextWrapping = TextWrapping.Wrap;
                    button.Content = EventsDesign.Stack(title, EventsDesign.Gap(context, 4));
                    AutomationProperties.SetAutomationId(button, "ChooseTalk:" + talk.TalkId);
                    choices.Children.Add(button);
                }
            }
            var cancel = EventsDesign.Button("Cancel", () => { close(); return Task.CompletedTask; }, "outline");
            close = PresentationsView.ShowModal(this, "Choose a talk", speaker.Name + " · " +
                (action == TalkNavigationAction.EditAgenda ? "Edit agenda" : "Open presentations"), choices, cancel, 512);
        }
        catch (Exception error)
        {
            ShowActionError(error);
        }
        finally { openingCardAction = false; }
    }

    private void ShowActionError(Exception error)
    {
        System.Diagnostics.Trace.TraceError("Speakers card action failed: {0}", error);
        try { PresentationsView.ShowModal(this, "Unable to open speaker action", error.Message, new Border(), new Border(), 512); }
        catch (InvalidOperationException)
        {
            MessageBox.Show(Application.Current.MainWindow, error.Message, "Unable to open speaker action", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private string Availability(CatalogSpeaker speaker, IReadOnlyList<AgendaSlot> talks)
    {
        return SpeakersQuery.Availability(talks, localTalks, defaults, reviews);
    }

    private static string Initials(string name)
    {
        var honorifics = new HashSet<string>(["dr", "prof", "mr", "mrs", "ms", "mx"], StringComparer.OrdinalIgnoreCase);
        var letters = name.Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(x => !honorifics.Contains(x.TrimEnd('.'))).Take(2).Select(x => x[0]);
        return string.Concat(letters).ToUpperInvariant();
    }

    private static Border StatusBadge(string value)
    {
        var (foreground, background) = value switch
        {
            "Available" => ("#2B8A57", "#E7F6EC"),
            "Failed" => ("#D03739", "#FFECE9"),
            "Queued" => ("#A36F00", "#FFF4D6"),
            _ => (EventsDesign.Muted, EventsDesign.Soft)
        };
        var content = new StackPanel { Orientation = Orientation.Horizontal };
        content.Children.Add(new Ellipse { Width = 5, Height = 5, Fill = EventsDesign.B(foreground), Margin = new(0, 0, 5, 0), VerticalAlignment = VerticalAlignment.Center });
        content.Children.Add(EventsDesign.Text(value, 10, 650, foreground));
        return new Border { Background = EventsDesign.B(background), Padding = new(7, 3, 7, 3), CornerRadius = new(4), Child = content, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
    }

    private void RenderDetails(CatalogSpeaker speaker)
    {
        var back = EventsDesign.Button("Back to speakers", () => { selected = null; RefreshCards(); return Task.CompletedTask; }, "ghost", "arrow-left");
        var heading = new DockPanel { LastChildFill = false }; DockPanel.SetDock(back, Dock.Right); heading.Children.Add(back); heading.Children.Add(EventsDesign.Stack(EventsDesign.Text(speaker.Name, 25, 800), EventsDesign.Gap(EventsDesign.Text("Speaker details and associated talks", 12, 400, EventsDesign.Muted), 5))); cards.Children.Add(heading);
        var actions = new WrapPanel { Margin = new(0, 18, 0, 18) };
        async Task Open(string page)
        {
            if (selectedTalkId is null) return;
            if (navigateTalk is not null) await navigateTalk(page, new(catalog.Id, selectedTalkId));
        }
        var agenda = EventsDesign.Button("Edit agenda", () => Open("agenda"), "outline");
        var presentations = EventsDesign.Button("Open presentations", () => Open("presentations"), "outline");
        agenda.IsEnabled = presentations.IsEnabled = selectedTalkId is not null;
        actions.Children.Add(agenda); actions.Children.Add(presentations); cards.Children.Add(actions);
        foreach (var group in slots.Values.Where(t => t.Speakers.Any(x => x.Id == speaker.Id)).GroupBy(t => catalog.Days.Single(d => d.Id == catalog.Sessions.Single(s => s.Id == t.SessionId).DayId)).OrderBy(g => g.Key.Date))
        {
            var rows = new StackPanel(); rows.Children.Add(EventsDesign.Text($"Day {group.Key.Number} · {group.Key.Date:dd MMMM}", 14, 750));
            foreach (var talk in group.OrderBy(t => t.Start))
            {
                var sessionInfo = catalog.Sessions.Single(s => s.Id == talk.SessionId); var hallInfo = catalog.Halls.Single(h => h.Id == sessionInfo.HallId);
                var local = localTalks.FirstOrDefault(x => x.ExternalTalkId == talk.TalkId); var presentation = local?.Presentations.FirstOrDefault();
                var status = local is null ? "Missing" : SpeakersQuery.TalkAvailability(local, defaults, reviews);
                if (presentation is not null)
                    status += " · " + string.Join("; ", local!.Presentations.SelectMany(p => p.Versions).Select(v =>
                        $"v{v.VersionNumber}: approval {reviews.GetValueOrDefault(v.Id, "Not reviewed")}, validation {v.ValidationStatus}, scan {v.ScanStatus}"));
                var item = new Border { Padding = new(0, 12, 0, 12), BorderBrush = EventsDesign.B(EventsDesign.Line), BorderThickness = new(0, 0, 0, 1), Child = EventsDesign.Stack(EventsDesign.Text($"{talk.Start:HH:mm}–{talk.End:HH:mm} · {talk.Title}", 12, 700), EventsDesign.Text($"{sessionInfo.Title} · {hallInfo.Name} · Co-speakers: {string.Join(", ", talk.Speakers.Where(x => x.Id != speaker.Id).Select(x => x.Name).DefaultIfEmpty("None"))}", 10, 400, EventsDesign.Muted), EventsDesign.Text($"Presentation: {status}", 10, 400, EventsDesign.Muted)) };
                var selection = new Button { Content = item, Background = selectedTalkId == talk.TalkId ? EventsDesign.B(EventsDesign.Accent) : Brushes.Transparent,
                    BorderThickness = new(0), Padding = new(0), HorizontalContentAlignment = HorizontalAlignment.Stretch };
                selection.Template = (ControlTemplate)System.Windows.Markup.XamlReader.Parse("<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='Button'><Border Background='{TemplateBinding Background}'><ContentPresenter/></Border></ControlTemplate>");
                AutomationProperties.SetAutomationId(selection, "SpeakerTalk:" + talk.TalkId);
                AutomationProperties.SetName(selection, "Select talk " + talk.TalkId);
                AutomationProperties.SetItemStatus(selection, selectedTalkId == talk.TalkId ? "Selected" : "");
                selection.Click += (_, _) => { selectedTalkId = talk.TalkId; RefreshCards(); };
                rows.Children.Add(selection);
            }
            cards.Children.Add(EventsDesign.Panel("", rows, compact: true));
        }
    }

    private static void Configure(ComboBox combo, string name, double width) { EventsDesign.StyleCombo(combo); combo.Width = width; combo.Height = 38; combo.Margin = new(0, 0, 10, 8); AutomationProperties.SetName(combo, name); }
    private static void SetOptions(ComboBox combo, string all, IEnumerable<Choice> values, string? selected) { var options = new[] { new Choice(null, all) }.Concat(values).ToArray(); combo.ItemsSource = options; combo.SelectedItem = options.FirstOrDefault(x => x.Id == selected) ?? options[0]; }
    private sealed record Choice(string? Id, string Label) { public override string ToString() => Label; }
}
