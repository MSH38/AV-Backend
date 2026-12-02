using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using AVSystem.Core.AvOperator;
using AVSystem.Desktop.ViewModels;

namespace AVSystem.Desktop.Views;

public sealed class AvOperatorView : StackPanel
{
    private readonly AvOperatorViewModel model;
    private readonly ComboBox events = new() { MinWidth = 170, DisplayMemberPath = "Label", SelectedValuePath = "Id" };
    private readonly ComboBox days = new() { MinWidth = 130, DisplayMemberPath = "Label", SelectedValuePath = "Id" };
    private readonly ListBox halls = new() { MinWidth = 170, MaxHeight = 90, SelectionMode = SelectionMode.Multiple, DisplayMemberPath = "Label", SelectedValuePath = "Id" };
    private readonly ComboBox talkSelector = new() { MinWidth = 260, DisplayMemberPath = nameof(TalkPresentation.Title) };
    private bool updating;
    private sealed record Choice(string? Id, string Label);

    public AvOperatorView(AvOperatorViewModel model)
    {
        this.model = model; DataContext = model;
        System.Windows.Documents.TextElement.SetFontFamily(this,
            new FontFamily(new Uri("pack://application:,,,/"), "./Assets/Fonts/#Manrope 400"));
        Children.Add(Text("AV Operator workspace", 25, 800));
        Children.Add(Text("Talk-specific presentation delivery across authorized events and halls. No live-control permission is implied.", 12));
        var status = Text("", 12, 600); status.SetBinding(TextBlock.TextProperty, nameof(model.StatusMessage));
        Children.Add(Panel(new StackPanel { Children = { status, Text("No authenticated operational source is connected. Empty tables do not mean that no presentations are missing.", 12) } }, "#FFF5D8"));
        var refresh = Button("Refresh assignments", async (_, _) => await model.RefreshAsync());
        refresh.SetBinding(IsEnabledProperty, new Binding(nameof(model.IsLoading)) { Converter = new NotConverter() });
        Children.Add(refresh);

        var tabs = new TabControl { Margin = new(0, 15, 0, 0), FontSize = 12 };
        AutomationProperties.SetName(tabs, "AV Operator screens");
        tabs.Items.Add(Tab("Event and hall selection", Selection()));
        tabs.Items.Add(Tab("Presentations", Dashboard()));
        tabs.Items.Add(Tab("Upload and transfer", Transfer()));
        tabs.Items.Add(Tab("Podium readiness", Readiness()));
        tabs.Items.Add(Tab("Upload and transfer history", History()));
        Children.Add(tabs);

        events.SelectionChanged += (_, _) => { if (updating) return; model.EventId = (events.SelectedItem as Choice)?.Id; UpdateChoices(); };
        days.SelectionChanged += (_, _) => { if (!updating) model.DayId = (days.SelectedItem as Choice)?.Id; };
        halls.SelectionChanged += (_, _) => { if (!updating) model.SelectHalls(halls.SelectedItems.Cast<Choice>().Select(h => h.Id!)); };
        talkSelector.SelectionChanged += (_, _) => model.SelectedTalk = talkSelector.SelectedItem as TalkPresentation;
        Unloaded += (_, _) => model.PropertyChanged -= ModelChanged;
        UpdateChoices();
        Loaded += async (_, _) => { model.PropertyChanged += ModelChanged; await model.RefreshAsync(); };
    }

    private void ModelChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    { if (e.PropertyName == nameof(model.AssignedTalks)) UpdateChoices(); }

    private UIElement Selection()
    {
        var panel = new StackPanel(); panel.Children.Add(Text("Authorized event and hall selection", 16, 700));
        AutomationProperties.SetName(events, "Authorized event"); AutomationProperties.SetName(days, "Event day"); AutomationProperties.SetName(halls, "Assigned halls");
        panel.Children.Add(Field("Conference", events)); panel.Children.Add(Field("Day", days)); panel.Children.Add(Field("Halls — select one or multiple", halls));
        panel.Children.Add(Text("Assignments must match the signed-in operator, this workstation, event, hall and authorized podium. No permanent single-hall workstation binding is introduced.", 12));
        panel.Children.Add(Text("Assigned podiums appear only when an authenticated assignment provider is connected.", 12));
        return panel;
    }

    private UIElement Dashboard()
    {
        var panel = new StackPanel(); panel.Children.Add(Text("Presentation dashboard", 16, 700));
        var search = new TextBox { MinWidth = 230, Padding = new(6), Margin = new(0, 8, 0, 8) };
        AutomationProperties.SetName(search, "Search speaker or presentation");
        search.SetBinding(TextBox.TextProperty, new Binding(nameof(model.Search)) { Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged });
        panel.Children.Add(Field("Search speaker or talk title", search));
        var filter = new ComboBox { ItemsSource = Enum.GetValues<PresentationFilter>(), MinWidth = 220 };
        AutomationProperties.SetName(filter, "Presentation status filter");
        filter.SetBinding(ComboBox.SelectedItemProperty, new Binding(nameof(model.Filter)) { Mode = BindingMode.TwoWay });
        panel.Children.Add(Field("Status — VerifiedFiles means bytes verified, not playback ready", filter));
        panel.Children.Add(Text("Day and hall filters are shared with Event and hall selection. Unknown is not Missing or Ready.", 12));
        panel.Children.Add(Table(nameof(model.VisibleTalks),
            ("Conference", "EventName"), ("Day", "DayName"), ("Hall", "HallName"), ("Session", "SessionName"),
            ("Speaker", "SpeakerName"), ("Talk", "Title"), ("Scheduled time", "ScheduledAt"),
            ("Upload", "Upload"), ("Selected version", "SelectedVersionLabel"), ("Target podium", "TargetDeviceName"),
            ("File verification", "VerificationLabel"), ("Playback evidence", "Playback"),
            ("Uploaded by", "UploadedBy"), ("Upload time", "UploadedAt"), ("Last device update", "LastDeviceUpdate")));
        return panel;
    }

    private UIElement Transfer()
    {
        var panel = new StackPanel(); panel.Children.Add(Text("Upload and transfer", 16, 700));
        AutomationProperties.SetName(talkSelector, "Presentation talk");
        panel.Children.Add(Field("Talk — never infer a talk from speaker name or filename", talkSelector));
        var target = Text("No authorized target selected", 12);
        target.SetBinding(TextBlock.TextProperty, new Binding("SelectedTalk.TargetDeviceName") { TargetNullValue = "No authorized target selected", FallbackValue = "No authorized target selected" });
        panel.Children.Add(Field("Target podium from authorized talk assignment", target));
        var route = new ComboBox { ItemsSource = Enum.GetValues<TransferMethod>(), MinWidth = 160 };
        AutomationProperties.SetName(route, "Transfer method");
        route.SetBinding(ComboBox.SelectedItemProperty, new Binding(nameof(model.TransferMethod)) { Mode = BindingMode.TwoWay });
        panel.Children.Add(Field("Route — Auto / Cloud / Direct LAN", route));
        var browse = Button("Select local file", null); browse.Command = model.BrowseFileCommand; panel.Children.Add(browse);
        var file = Text("", 12); file.SetBinding(TextBlock.TextProperty, new Binding(nameof(model.SelectedFilePath)) { TargetNullValue = "No file selected" }); panel.Children.Add(file);
        var start = Button("Start upload / transfer", null); start.Command = model.StartTransferCommand; panel.Children.Add(start);
        panel.Children.Add(Text(model.TransferBlockedReason, 12));
        panel.Children.Add(Text("Progress: unavailable. Version: not created. Retries: unavailable until a durable transfer adapter is connected.", 12));
        return panel;
    }

    private UIElement Readiness()
    {
        var panel = new StackPanel(); panel.Children.Add(Text("Podium readiness", 16, 700));
        panel.Children.Add(Text("Required and verified counts are unavailable until complete authorized talk/device data is loaded. File presence is not checksum verification; checksum verification alone is not playback readiness.", 12));
        panel.Children.Add(Table(nameof(model.VisibleTalks), ("Podium", "TargetDeviceName"), ("Hall", "HallName"), ("Talk", "Title"),
            ("Connection", "Connection"), ("Last communication", "LastDeviceUpdate"), ("Required version", "SelectedVersionLabel"),
            ("File evidence", "VerificationLabel"), ("Playback ready", "IsReadyForPlayback")));
        return panel;
    }

    private UIElement History()
    {
        var panel = new StackPanel(); panel.Children.Add(Text("Upload and transfer history", 16, 700));
        panel.Children.Add(Text("No durable audit provider is connected. This screen does not generate synthetic upload or transfer history.", 12));
        panel.Children.Add(Table(nameof(model.History), ("Operator", "OperatorId"), ("Source device", "SourceDeviceId"), ("Conference", "Talk.EventId"),
            ("Talk", "Talk.TalkId"), ("Presentation", "PresentationId"), ("Version", "Version"), ("Time", "OccurredAt"),
            ("Method", "Method"), ("Target", "TargetDeviceId"), ("Verification", "Verification"), ("Attempt", "Attempt"),
            ("Error", "ErrorCode"), ("Reconciliation", "ReconciliationStatus")));
        return panel;
    }

    private void UpdateChoices()
    {
        updating = true;
        try
        {
            var talks = model.AssignedTalks;
            events.ItemsSource = new[] { new Choice(null, "All authorized events") }.Concat(talks.Select(t => new Choice(t.Identity.EventId, t.EventName)).Distinct()).ToArray();
            events.SelectedValue = model.EventId;
            if (model.EventId is null) events.SelectedIndex = 0;
            var selected = talks.Where(t => model.EventId is null || t.Identity.EventId == model.EventId).ToArray();
            days.ItemsSource = new[] { new Choice(null, "All assigned days") }.Concat(selected.Select(t => new Choice(t.DayId, t.DayName)).Distinct()).ToArray();
            days.SelectedValue = model.DayId;
            if (model.DayId is null) days.SelectedIndex = 0;
            halls.ItemsSource = selected.Select(t => new Choice(t.HallId, t.HallName)).Distinct().ToArray();
            halls.SelectAll(); model.SelectHalls(halls.SelectedItems.Cast<Choice>().Select(h => h.Id!));
            talkSelector.ItemsSource = selected;
            events.IsEnabled = days.IsEnabled = halls.IsEnabled = talkSelector.IsEnabled = model.IsAvailable;
        }
        finally { updating = false; }
    }

    private static TabItem Tab(string name, UIElement content) => new() { Header = name, Content = new Border { Padding = new(16), Child = content }, Background = Brushes.White };
    private static Border Panel(UIElement child, string color) => new() { Child = child, Background = Brush(color), CornerRadius = new(6), Padding = new(12), Margin = new(0, 12, 0, 12) };
    private static StackPanel Field(string label, UIElement control) => new() { Margin = new(0, 8, 0, 8), Children = { Text(label, 12, 600), control } };
    private static Button Button(string label, RoutedEventHandler? handler)
    {
        var button = new Button { Content = Text(label, 12, 600), Padding = new(12, 6, 12, 6), Margin = new(0, 6, 0, 6),
            Background = Brush("#DAF3F4"), Foreground = Brush("#005B66"), HorizontalAlignment = HorizontalAlignment.Left };
        AutomationProperties.SetName(button, label); if (handler is not null) button.Click += handler; return button;
    }
    private static TextBlock Text(string text, double size, int weight = 400) => new() { Text = text, FontSize = size,
        FontFamily = new(new Uri("pack://application:,,,/"), $"./Assets/Fonts/#Manrope {weight}"), Foreground = Brush("#1B212F"),
        TextWrapping = TextWrapping.Wrap, Margin = new(0, 3, 0, 3) };
    private static SolidColorBrush Brush(string color) => (SolidColorBrush)new BrushConverter().ConvertFromString(color)!;
    private DataGrid Table(string source, params (string Header, string Path)[] columns)
    {
        var table = new DataGrid { AutoGenerateColumns = false, IsReadOnly = true, CanUserAddRows = false, CanUserDeleteRows = false,
            MinHeight = 160, MaxHeight = 430, Margin = new(0, 12, 0, 0), HeadersVisibility = DataGridHeadersVisibility.Column,
            Background = Brushes.White, BorderBrush = Brush("#DCE1E6"), RowHeaderWidth = 0 };
        foreach (var column in columns) table.Columns.Add(new DataGridTextColumn { Header = column.Header, Binding = new Binding(column.Path), MinWidth = 110 });
        table.SetBinding(ItemsControl.ItemsSourceProperty, source); return table;
    }
    private sealed class NotConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture) => value is not true;
        public object ConvertBack(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture) => Binding.DoNothing;
    }
}
