using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Threading;
using AVSystem.Desktop.ViewModels;
using AVSystem.Infrastructure.Devices;
using AssignmentRole = AVSystem.Core.Domain.DeviceRole;

namespace AVSystem.Desktop.Views;

// Lovable Devices listing. The separate setup window retains the secure pairing workflow.
internal sealed class DevicesDashboardView : StackPanel
{
    private sealed record Card(string Id, string Name, string Host, string Ip, string Os, string Version,
        string Role, string Hall, string Seen, string Connection, string Files, string Diagnostics,
        DeviceResourceUsage? Usage = null, string Trust = "Not verified", string Timing = "Unavailable",
        string Latency = "Unavailable", string Uptime = "Unavailable", DeviceConnectivity? Network = null);

    private readonly Grid cards = new();
    private readonly Dictionary<string, Action<Card>> refreshCards = new();
    private readonly TextBox search = new();
    private readonly ComboBox hallFilter = new() { Width = 150, SelectedIndex = 0 };
    private readonly Func<string, FrameworkElement> icon;
    private readonly DevicesController controller;
    private readonly bool demo;
    private readonly Action openSynchronization;
    private readonly DemoDeviceSettings? deviceSettings;
    private readonly Action refreshDashboard;
    private Func<DemoDeviceConfiguration, string> savedVisibility = _ => "";
    private Border? deviceToast;
    private readonly bool isolatedDemo;
    private WindowsDeviceTelemetry? localSampler;
    private readonly ContentControl count = new() { VerticalAlignment = VerticalAlignment.Center };
    private string? expanded;
    private Card[] previous = [];
    private int previousColumns;

    public DevicesDashboardView(DevicesController controller, bool demo, string hall, FrameworkElement viewport, Func<string, FrameworkElement> icon,
        Action openSynchronization, AVSystem.Core.Demo.DemoAdministrationWorkspace? administration,
        Func<AVSystem.Core.Events.CatalogEvent?> currentEvent, Func<Task> loadDemoEvent)
    {
        this.icon = icon;
        this.controller = controller;
        this.demo = demo;
        this.openSynchronization = openSynchronization;
        if (demo && administration != null)
        {
            var workspace = DemoDeviceWorkspace.Resolve(demo,
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                Environment.GetEnvironmentVariable(DemoDeviceWorkspace.OverrideVariable))!;
            isolatedDemo = workspace.IsIsolated;
            var seeds = Fixtures("Not verified").Select(c => new DemoDeviceConfiguration(c.Id, "", c.Name, c.Id switch
            {
                "DEV-MS-001" => AssignmentRole.MediaServer,
                "DEV-PD-001" or "DEV-PD-002" => AssignmentRole.Podium,
                "DEV-AV-001" => AssignmentRole.AvOperator,
                _ => AssignmentRole.Other
            }, null)).ToArray();
            // The static catalog contains fictional assignments, not live operating or paired devices.
            deviceSettings = new(workspace.Path, administration, currentEvent, seeds, _ => controller.Running || controller.Busy
                ? "Device management is running. Live operational and trust state cannot be verified from Demo."
                : null);
        }
        var heading = EventsDesign.Stack(EventsDesign.Text("Devices", 25, 800),
            EventsDesign.Gap(EventsDesign.Text("Assigned devices, local network connectivity, and application health.", 12, 400, EventsDesign.Muted), 5));
        ((TextBlock)heading.Children[0]).LineHeight = 33.75;
        ((TextBlock)heading.Children[1]).TextWrapping = TextWrapping.Wrap;
        var service = EventsDesign.Text("", 9, 400, EventsDesign.Muted);
        var vacantAuthority = Note("No Media Server assigned");
        var refresh = EventsDesign.Button("Refresh health", () => { Update(true); return Task.CompletedTask; }, "outline");
        var refreshIcon = icon("refresh-cw"); refreshIcon.Margin = new(0, 0, 8, 0);
        ((StackPanel)refresh.Content).Children.Insert(0, refreshIcon);
        ButtonShadow(refresh);
        var header = new DockPanel();
        var pair = EventsDesign.Button("Pair device", () => { ShowPairing(); return Task.CompletedTask; }, "outline");
        DockPanel.SetDock(pair, Dock.Right);
        pair.Margin = new(15, 0, 0, 0);
        header.Children.Add(pair);
        header.Children.Add(heading);
        Children.Add(header);
        var toolbar = new WrapPanel { Margin = new(0, viewport.ActualHeight <= 950 ? 17 : 23, 0, 18) };
        toolbar.Children.Add(SearchBox());
        EventsDesign.StyleCombo(hallFilter);
        AutomationProperties.SetName(hallFilter, "Hall filter");
        void LoadHallOptions() => hallFilter.ItemsSource = new[] { "All halls", "Hall not verified", hall }.Concat(deviceSettings?.Halls.Select(h => h.Name) ?? [])
            .Where(label => !string.IsNullOrWhiteSpace(label)).Distinct().ToArray();
        LoadHallOptions();
        hallFilter.SelectedIndex = 0;
        hallFilter.Margin = new(0, 0, 10, 0);
        toolbar.Children.Add(hallFilter);
        refresh.Margin = new(0, 0, 10, 0);
        toolbar.Children.Add(refresh);
        toolbar.Children.Add(count);
        Children.Add(toolbar);
        Children.Add(vacantAuthority);
        Children.Add(cards);
        var footer = new Grid { Margin = new(0, 20, 0, 0) };
        for (int i = 0; i < 3; i++) footer.ColumnDefinitions.Add(new());
        var sync = EventsDesign.Text("Last synchronized: Unavailable", 9, 400, EventsDesign.Muted);
        sync.HorizontalAlignment = HorizontalAlignment.Center;
        var product = EventsDesign.Text("Technite AV Operations · Prototype", 9, 400, EventsDesign.Muted);
        product.HorizontalAlignment = HorizontalAlignment.Right;
        foreach (var (text, column) in new[] { (service, 0), (sync, 1), (product, 2) })
        {
            text.TextWrapping = TextWrapping.Wrap;
            Grid.SetColumn(text, column);
            footer.Children.Add(text);
        }
        Children.Add(footer);

        void Update(bool force = false)
        {
            int columns = viewport.ActualWidth <= 720 ? 1 : viewport.ActualWidth <= 1000 ? 2 : 3;
            service.Text = demo ? "Demo · " + hall : controller.Running ? "Local device management running" : "Local device management stopped";
            var all = CurrentCards();
            vacantAuthority.Visibility = deviceSettings?.HasVacantMediaServerAssignment() == true
                ? Visibility.Visible : Visibility.Collapsed;
            var query = search.Text.Trim();
            var selectedHall = hallFilter.SelectedItem as string;
            var visible = all.Where(d => (selectedHall is null or "All halls" ||
                d.Hall == (selectedHall == "Hall not verified" ? "Not verified" : selectedHall)) &&
                $"{d.Name} {d.Host} {d.Ip}".Contains(query, StringComparison.OrdinalIgnoreCase)).ToArray();
            if (!force && columns == previousColumns && Equals(count.Tag, all.Length) &&
                previous.Select(LayoutIdentity).SequenceEqual(visible.Select(LayoutIdentity)))
            {
                foreach (var device in visible) refreshCards[device.Id](device);
                return;
            }
            previous = visible;
            previousColumns = columns;
            count.Tag = all.Length;
            var label = demo ? $"{all.Length} simulated devices" : $"{all.Length} local or trusted devices";
            var total = Badge(visible.Length < all.Length ? $"Showing {visible.Length} of {label}" : label, all.Length > 0);
            total.Height = 38; count.Content = total;
            cards.Children.Clear(); cards.RowDefinitions.Clear(); cards.ColumnDefinitions.Clear();
            refreshCards.Clear();
            for (int c = 0; c < columns; c++)
            {
                if (c != 0) cards.ColumnDefinitions.Add(new() { Width = new(18) });
                cards.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star) });
            }
            for (int i = 0; i < visible.Length; i++)
            {
                var device = visible[i];
                if (i % columns == 0) cards.RowDefinitions.Add(new() { Height = GridLength.Auto });
                var card = BuildCard(device, viewport.ActualWidth >= 1600 ? 23 : viewport.ActualWidth <= 720 ? 15 : 20,
                    () => { expanded = expanded == device.Id ? null : device.Id; Update(true); });
                if (i >= columns) card.Margin = new(0, 18, 0, 0);
                Grid.SetRow(card, i / columns); Grid.SetColumn(card, (i % columns) * 2);
                cards.Children.Add(card);
            }
            if (visible.Length == 0)
            {
                var message = EventsDesign.Text("No matching devices.", 12, 400, EventsDesign.Muted);
                Grid.SetColumnSpan(message, cards.ColumnDefinitions.Count);
                cards.Children.Add(message);
            }
        }

        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        timer.Tick += async (_, _) =>
        {
            var stopped = ConfigureSampler();
            Update();
            if (stopped != null) await stopped.DisposeAsync();
        };
        Loaded += async (_, _) =>
        {
            if (!demo) { ConfigureSampler(); timer.Start(); }
            else
            {
                await loadDemoEvent();
                if (!IsLoaded) return;
                LoadHallOptions();
                hallFilter.SelectedIndex = 0;
            }
            Update(true);
        };
        Unloaded += async (_, _) =>
        {
            timer.Stop();
            var stopped = localSampler;
            localSampler = null;
            if (stopped != null) await stopped.DisposeAsync();
        };
        SizeChanged += (_, _) => Update();
        search.TextChanged += (_, _) => Update();
        hallFilter.SelectionChanged += (_, _) => Update();
        refreshDashboard = () => Update(true);
        savedVisibility = config =>
        {
            var selectedHall = hallFilter.SelectedItem as string;
            var assignedHall = deviceSettings?.Halls.FirstOrDefault(h => h.Id == config.HallId)?.Name ?? "Not verified";
            if (selectedHall is not (null or "All halls") &&
                assignedHall != (selectedHall == "Hall not verified" ? "Not verified" : selectedHall))
                return " Select All halls to find it.";
            var card = CurrentCards().FirstOrDefault(d => d.Id == config.Id);
            var query = search.Text.Trim();
            return card != null && !$"{card.Name} {card.Host} {card.Ip}".Contains(query, StringComparison.OrdinalIgnoreCase)
                ? " Clear or adjust search to find it." : "";
        };
    }

    private WindowsDeviceTelemetry? ConfigureSampler()
    {
        if (!controller.Running)
        {
            localSampler ??= new(typeof(DevicesDashboardView).Assembly.GetName().Version?.ToString() ?? "Unavailable", () => null);
            return null;
        }
        var stopped = localSampler;
        localSampler = null;
        return stopped;
    }

    private Card[] CurrentCards()
    {
        if (!demo) return ReadDevices(controller, localSampler?.Read());
        var cards = Fixtures("Not verified").ToDictionary(card => card.Id);
        var configs = deviceSettings?.Configurations();
        if (configs is null) return cards.Values.ToArray();
        return configs.Select(config =>
        {
            var card = cards.GetValueOrDefault(config.Id) ?? new Card(config.Id, config.Name, "Unavailable", "Unavailable",
                "Unavailable", "Unavailable", "", "Not verified", "Never", "Unpaired", "Unavailable",
                "Local Demo registration only. No authenticated peer.", Trust: "Unpaired");
            return card with { Name = config.Name, Role = config.CustomRole ?? Role(config.Role),
                Hall = deviceSettings!.Halls.FirstOrDefault(h => h.Id == config.HallId)?.Name ?? "Not verified",
                Usage = config.Role != AssignmentRole.Other || config.Monitoring.HasFlag(DemoDeviceMonitoring.Health) ? card.Usage : null,
                Network = config.Role != AssignmentRole.Other || config.Monitoring.HasFlag(DemoDeviceMonitoring.Network) ? card.Network : null };
        }).ToArray();
    }

    private static Card LayoutIdentity(Card card) => card with
    {
        Seen = "", Connection = "", Diagnostics = "", Usage = null, Timing = "", Latency = "", Uptime = "", Network = null
    };

    private Border SearchBox()
    {
        const string placeholder = "Search device, hostname or IP…";
        search.FontFamily = EventsDesign.Font(400); search.FontSize = 12;
        search.BorderThickness = new(0); search.Background = Brushes.Transparent;
        search.VerticalContentAlignment = VerticalAlignment.Center;
        AutomationProperties.SetName(search, placeholder);
        var hint = EventsDesign.Text(placeholder, 12, 400, EventsDesign.Muted);
        hint.IsHitTestVisible = false;
        void UpdateHint() => hint.Visibility = search.Text.Length == 0 && !search.IsKeyboardFocused ? Visibility.Visible : Visibility.Collapsed;
        search.TextChanged += (_, _) => UpdateHint();
        search.IsKeyboardFocusedChanged += (_, _) => UpdateHint();
        var input = new Grid(); input.Children.Add(search); input.Children.Add(hint);
        var content = new DockPanel();
        var icon = EventsDesign.Icon("search"); icon.Margin = new(0, 0, 8, 0);
        content.Children.Add(icon); content.Children.Add(input);
        return new Border { Width = 260, Height = 38, Margin = new(0, 0, 10, 0), Padding = new(11, 0, 11, 0),
            Background = Brushes.White, BorderBrush = EventsDesign.B(EventsDesign.Line), BorderThickness = new(1), CornerRadius = new(6), Child = content };
    }

    private Border BuildCard(Card device, int padding, Action toggle)
    {
        var name = EventsDesign.Text(device.Name, 13, 750); name.TextWrapping = TextWrapping.Wrap;
        var heading = new DockPanel();
        var status = new ContentControl { Content = StatusBadge(device.Connection) };
        status.Margin = new(10, 0, 0, 0); DockPanel.SetDock(status, Dock.Right);
        heading.Children.Add(status);
        if (deviceSettings is { CanDelete: true } store && store.Find(device.Id) is { } configuration)
        {
            var mediaServer = DemoDeviceSettings.IsMediaServer(configuration);
            var remove = EventsDesign.Button("Delete device", () =>
            {
                if (mediaServer) ConfirmMediaServerRemoval(store, configuration);
                else ConfirmDelete(store, configuration);
                return Task.CompletedTask;
            }, "outline");
            remove.Width = 32;
            remove.Padding = new(0);
            remove.Margin = new(8, 0, 0, 0);
            remove.Background = EventsDesign.B("#FEE2E2");
            remove.BorderBrush = EventsDesign.B("#FEE2E2");
            remove.Content = new System.Windows.Shapes.Path { Width = 16, Height = 16, Stretch = Stretch.Uniform,
                Stroke = EventsDesign.B("#B91C1C"), StrokeThickness = 2, StrokeLineJoin = PenLineJoin.Round,
                Data = Geometry.Parse("M3 6H21 M8 6V3H16V6 M5 6L6 21H18L19 6 M10 10V17 M14 10V17") };
            remove.IsEnabled = !mediaServer || store.CanRemoveMediaServer;
            remove.ToolTip = remove.IsEnabled ? "Delete device" : "Media Server removal requires separate authorization.";
            ToolTipService.SetShowOnDisabled(remove, true);
            AutomationProperties.SetAutomationId(remove, "DeleteDevice:" + device.Id);
            remove.MouseEnter += (_, _) => remove.Background = EventsDesign.B("#FECACA");
            remove.PreviewMouseLeftButtonDown += (_, _) => remove.Background = EventsDesign.B("#FCA5A5");
            remove.PreviewMouseLeftButtonUp += (_, _) => remove.Background = EventsDesign.B("#FECACA");
            DockPanel.SetDock(remove, Dock.Right);
            heading.Children.Insert(0, remove);
        }
        var roleIcon = icon(device.Role == "Media Server" ? "monitor" : "laptop");
        roleIcon.Margin = new(0, 0, 8, 0); heading.Children.Add(roleIcon); heading.Children.Add(name);
        var fields = new Grid();
        fields.ColumnDefinitions.Add(new()); fields.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        void Field(string label, FrameworkElement value)
        {
            int row = fields.RowDefinitions.Count;
            fields.RowDefinitions.Add(new() { Height = GridLength.Auto });
            var key = EventsDesign.Text(label, 11, 400, EventsDesign.Muted); key.TextWrapping = TextWrapping.Wrap;
            key.Margin = new(0, row == 0 ? 0 : 12, 12, 0);
            value.Margin = new(0, row == 0 ? 0 : 12, 0, 0);
            Grid.SetRow(key, row); Grid.SetRow(value, row); Grid.SetColumn(value, 1);
            fields.Children.Add(key); fields.Children.Add(value);
        }
        foreach (var (label, value) in new[] { ("Stable device ID", device.Id), ("Hostname", device.Host), ("Local IP", device.Ip),
            ("Operating system", device.Os), ("App version", device.Version), ("Assigned role", device.Role), ("Hall setup", device.Hall) })
        {
            var text = EventsDesign.Text(label == "Stable device ID" && value.Length > 16 ? value[..12] + "…" : value, 11, 600);
            text.MaxWidth = 136; text.TextWrapping = TextWrapping.Wrap;
            Field(label, text);
        }
        var seen = EventsDesign.Text(device.Seen, 11, 600);
        Field("Last seen", seen);
        var files = Badge(device.Files, false);
        files.MinHeight = 22;
        Field("File state", files);
        var isExpanded = expanded == device.Id;
        var button = EventsDesign.Button(isExpanded ? "Hide diagnostics" : "View diagnostics", () => { toggle(); return Task.CompletedTask; }, "outline");
        ButtonShadow(button);
        AutomationProperties.SetAutomationId(button, "DeviceDiagnostics:" + device.Id);
        var manage = EventsDesign.Button("Manage device", () => { ShowManagement(device.Id); return Task.CompletedTask; }, "outline");
        AutomationProperties.SetAutomationId(manage, "DeviceManagement:" + device.Id);
        ButtonShadow(manage);
        button.Margin = new(0, 0, 8, 4);
        manage.Margin = new(0, 0, 0, 4);
        var actions = new WrapPanel { Children = { button, manage } };
        var usage = new ContentControl { Content = UsagePanel(device, false) };
        var network = new ContentControl { Content = NetworkPanel(device) };
        var body = EventsDesign.Stack(fields, EventsDesign.Gap(network, 14), EventsDesign.Gap(usage, 14), EventsDesign.Gap(actions, 16));
        TextBlock? diagnostics = null;
        if (isExpanded)
        {
            var detail = EventsDesign.Text(device.Diagnostics, 12); detail.TextWrapping = TextWrapping.Wrap; detail.LineHeight = 24;
            diagnostics = detail;
            body.Children.Add(new Border { Margin = new(0, 16, 0, 0), Padding = new(12), CornerRadius = new(4), Background = EventsDesign.B("#EEF0F3"), Child = detail });
        }
        var displayed = device;
        refreshCards[device.Id] = current =>
        {
            if (displayed.Connection != current.Connection) status.Content = StatusBadge(current.Connection);
            if (displayed.Network != current.Network) network.Content = NetworkPanel(current);
            if (displayed.Usage != current.Usage) usage.Content = UsagePanel(current, false);
            if (displayed.Seen != current.Seen) seen.Text = current.Seen;
            if (diagnostics != null && displayed.Diagnostics != current.Diagnostics) diagnostics.Text = current.Diagnostics;
            displayed = current;
        };
        return new Border { Background = Brushes.White, BorderBrush = EventsDesign.B(EventsDesign.Line), BorderThickness = new(1), CornerRadius = new(8),
            Effect = new DropShadowEffect { BlurRadius = 5, ShadowDepth = 2, Direction = 270, Opacity = .025 },
            Child = EventsDesign.Stack(new Border { Padding = new(19, 13, 19, 13), BorderBrush = EventsDesign.B(EventsDesign.Line), BorderThickness = new(0, 0, 0, 1), Child = heading },
                new Border { Padding = new(padding), Child = body }) };
    }

    private static Border Badge(string label, bool success) => SemanticBadge(label,
        success ? DeviceConnectionState.Connected : DeviceConnectionState.Unknown);

    private static Border StatusBadge(string label) => SemanticBadge(label, label switch
    {
        "Online" or "Connected" or "Trusted peer" or "Healthy" or "Available" or "Resources: Normal" => DeviceConnectionState.Connected,
        "Warning" or "Pending" or "Unpaired" or "Resources: Warning" => DeviceConnectionState.Degraded,
        "Offline" or "Disconnected" or "Missing" or "Critical" or "Resources: Critical" => DeviceConnectionState.Disconnected,
        _ => DeviceConnectionState.Unknown
    });

    private static (string Background, string Text, string Bright) NetworkColors(DeviceConnectionState state) => state switch
    {
        DeviceConnectionState.Connected => ("#DCFCE7", "#15803D", "#22C55E"),
        DeviceConnectionState.Degraded => ("#FEF3C7", "#B45309", "#F59E0B"),
        DeviceConnectionState.Disconnected => ("#FEE2E2", "#DC2626", "#EF4444"),
        _ => ("#F1F5F9", "#64748B", "#94A3B8")
    };

    private static Border SemanticBadge(string label, DeviceConnectionState state)
    {
        var (background, color, bright) = NetworkColors(state);
        var badge = new StackPanel { Orientation = Orientation.Horizontal };
        badge.Children.Add(new Ellipse { Width = 5, Height = 5, Fill = EventsDesign.B(bright), Margin = new(0, 0, 5, 0), VerticalAlignment = VerticalAlignment.Center });
        var text = EventsDesign.Text(label, 10, 650, color); text.LineHeight = 16;
        badge.Children.Add(text); badge.VerticalAlignment = VerticalAlignment.Center;
        return new Border { Child = badge, Padding = new(7, 3, 7, 3), CornerRadius = new(4), HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center, Background = EventsDesign.B(background) };
    }

    private FrameworkElement NetworkPanel(Card device)
    {
        var network = device.Network ?? DeviceConnectivity.Unknown;
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new());
        grid.ColumnDefinitions.Add(new() { Width = new(8) });
        grid.ColumnDefinitions.Add(new());
        int column = 0;
        foreach (var (label, key, reading) in new[] { ("LAN", "monitor", network.Lan), ("Internet", "wifi", network.Internet) })
        {
            var (background, foreground, bright) = NetworkColors(reading.State);
            var glyph = icon(key);
            glyph.Margin = new(0, 0, 4, 0);
            var caption = new StackPanel { Orientation = Orientation.Horizontal, Children = { glyph, EventsDesign.Text(label, 11, 650) } };
            var state = EventsDesign.Text(reading.State.ToString(), 11, 650, foreground);
            state.TextWrapping = TextWrapping.Wrap;
            var text = EventsDesign.Stack(caption, EventsDesign.Gap(state, 2));
            if (!string.IsNullOrEmpty(reading.Detail)) text.Children.Add(Note(reading.Detail));
            var panel = new Border { Background = EventsDesign.B(background), BorderBrush = EventsDesign.B(bright),
                BorderThickness = new(1), Padding = new(7), CornerRadius = new(6), Child = text };
            Grid.SetColumn(panel, column);
            grid.Children.Add(panel);
            column += 2;
        }
        return EventsDesign.Stack(EventsDesign.Text(demo ? "Network connectivity · Simulated" : "Network connectivity", 11, 650),
            EventsDesign.Gap(grid, 6));
    }

    private static Card[] Fixtures(string hall) => [
        new("DEV-MS-001", "Media Server", "TECHNITE-MS01", "192.168.10.10", "Windows 11 Pro 24H2", "1.0.0", "Media Server", hall, "Not measured", "Simulated", "Not measured", "Fictional Demo device. No authenticated heartbeat or file readiness is reported.", new(28, 42, 61),
            Network: new(new(DeviceConnectionState.Connected), new(DeviceConnectionState.Connected))),
        new("DEV-PD-001", "Podium Laptop", "TECHNITE-PD01", "192.168.10.20", "Windows 11 Pro 24H2", "1.0.0", "Podium", hall, "Not measured", "Simulated", "Not measured", "Fictional Demo device. No authenticated heartbeat or file readiness is reported.", new(74, 81, 77),
            Network: new(new(DeviceConnectionState.Connected), new(Detail: "Unavailable"))),
        new("DEV-AV-001", "AV Control Laptop", "TECHNITE-AV01", "192.168.10.30", "Windows 11 Pro 24H2", "1.0.0", Role(AssignmentRole.AvOperator), hall, "Not measured", "Simulated", "Not measured", "Fictional Demo device. No authenticated heartbeat or file readiness is reported.", new(94, 92, 97),
            Network: new(new(DeviceConnectionState.Degraded), new(DeviceConnectionState.Disconnected))),
        new("DEV-PD-002", "Backup Podium Laptop", "TECHNITE-PD02", "192.168.10.40", "Windows 11 Pro 24H2", "1.0.0", "Podium", hall, "Not measured", "Simulated offline", "Not measured", "Fictional offline scenario. No measurements are available.")];

    private static Card[] ReadDevices(DevicesController controller, DeviceTelemetry? localSample)
    {
        var measured = controller.ReadLocalTelemetry() ?? localSample;
        bool localFresh = measured is not null && DateTimeOffset.UtcNow - measured.SampledUtc is var age &&
            age >= TimeSpan.Zero && age <= TimeSpan.FromSeconds(8);
        var local = new Card("Local workstation", controller.Name, Environment.MachineName, controller.Running ? controller.Bind.ToString() : "Unavailable",
            Environment.OSVersion.VersionString, typeof(DevicesDashboardView).Assembly.GetName().Version?.ToString() ?? "Unavailable",
            Role(controller.Role), "Not verified", "Not applicable", "Current device", "Not verified", controller.Status,
            DeviceResourceUsage.From(measured, localFresh), "Local workstation", localFresh ? measured!.SampledUtc.ToLocalTime().ToString("T") : "Unavailable",
            Uptime: TimeSpan.FromMilliseconds(Environment.TickCount64).ToString(@"d\.hh\:mm\:ss"),
            Network: localFresh ? measured!.Connectivity : null);
        return [local, .. (controller.Registry?.Snapshot() ?? []).Where(p => !p.Revoked).Select(peer =>
        {
            var state = controller.State(peer);
            var health = controller.Health(peer.Device.Id);
            var sample = state == "Connected" && health.Fresh ? health.Sample : null;
            var disk = sample is { InventoryUtc: { } inventory, Disks: { Length: > 0 } disks } &&
                sample.SampledUtc - inventory >= TimeSpan.Zero && sample.SampledUtc - inventory < TimeSpan.FromSeconds(30)
                ? string.Join("; ", disks.Select(d => $"{d.Name}: {d.AvailableBytes / 1073741824d:F1} GiB free"))
                : "Unavailable";
            var detail = sample is null ? $"Trusted pairing. {health.Status}. No current measurements." :
                $"Trusted pairing. {health.Status}.\nCPU: {sample.CpuPercent?.ToString("F1") ?? "Unavailable"}{(sample.CpuPercent.HasValue ? "%" : "")} · Memory: {Memory(sample)}\nDisk: {disk}\nAuthenticated round trip: {health.RoundTripMilliseconds?.ToString("F1") ?? "Unavailable"} ms";
            return new Card(peer.Device.Id, peer.Device.Name, health.Sample?.Hostname ?? "Unavailable",
                new Uri(peer.Endpoint).Host, "Unavailable", health.Sample?.ApplicationVersion ?? "Unavailable", Role(peer.Device.Role), "Not verified",
                peer.LastSeenUtc?.ToLocalTime().ToString("g") ?? "Never", state, "Not verified", detail,
                DeviceResourceUsage.From(sample, sample is not null), "Trusted peer",
                sample?.SampledUtc.ToLocalTime().ToString("T") ?? (health.Sample is null ? "Unavailable" : "Stale"),
                sample is not null && health.RoundTripMilliseconds is double rtt ? $"{rtt:F1} ms" : "Unavailable",
                Network: new(DeviceConnection.PeerLan(state == "Connected", controller.Running, sample is null ? null : health.RoundTripMilliseconds),
                    sample?.Connectivity?.Internet ?? new(Detail: health.Sample is not null && sample is null ? "Stale" : "Not reported")));
        })];
    }

    private static string Role(DeviceRole role) => role == DeviceRole.MediaServer ? "Media Server" : "Podium";
    private static string Role(AssignmentRole role) => role switch
    {
        AssignmentRole.MediaServer => "Media Server",
        AssignmentRole.Podium => "Podium Laptop",
        AssignmentRole.AvOperator => "Audio Visual Laptop",
        _ => "Other"
    };

    private string OperationalBlock => demo
        ? "Demo devices cannot perform real device operations."
        : "Authenticated operator and event/hall authorization are unavailable in this application shell.";

    private static TextBlock Note(string text)
    {
        var block = EventsDesign.Text(text, 12, 400, EventsDesign.Muted);
        block.TextWrapping = TextWrapping.Wrap;
        return block;
    }

    private static string ResourceColor(DeviceResourceSeverity severity) => severity switch
    {
        DeviceResourceSeverity.Normal => "#197449",
        DeviceResourceSeverity.Warning => "#A36F00",
        DeviceResourceSeverity.Critical => "#CD3131",
        _ => EventsDesign.Muted
    };

    private static string ResourceFill(DeviceResourceSeverity severity) => severity switch
    {
        DeviceResourceSeverity.Normal => "#22C55E",
        DeviceResourceSeverity.Warning => "#F59E0B",
        DeviceResourceSeverity.Critical => "#EF4444",
        _ => "#94A3B8"
    };

    private FrameworkElement UsagePanel(Card card, bool details)
    {
        var usage = card.Usage ?? new();
        var heading = EventsDesign.Text(demo ? "Simulated telemetry" : $"Resource health · {usage.Overall}", 11, 650,
            demo ? EventsDesign.Muted : ResourceColor(usage.Overall));
        var panel = EventsDesign.Stack(heading);
        var measures = new (string Label, string Icon, double? Value, string? Capacity)[]
        {
            ("CPU", "monitor", usage.Cpu, null), ("RAM", "laptop", usage.Ram, usage.MemoryCapacity),
            ("Disk", "files", usage.Disk, usage.DiskCapacity)
        };
        foreach (var measure in measures)
        {
            var severity = DeviceResourceUsage.Severity(measure.Value);
            var header = new DockPanel();
            var reading = EventsDesign.Text(measure.Value is double value ? $"{value:F0}%" : "Unavailable", 11, 650, ResourceColor(severity));
            DockPanel.SetDock(reading, Dock.Right);
            header.Children.Add(reading);
            var resourceIcon = icon(measure.Icon);
            resourceIcon.Margin = new(0, 0, 6, 0);
            header.Children.Add(resourceIcon);
            header.Children.Add(EventsDesign.Text(measure.Label, 11, 600));
            var bar = new Grid { Height = 8, Margin = new(0, 4, 0, 0) };
            bar.Children.Add(new Border { Background = EventsDesign.B("#EEF2F6"), CornerRadius = new(4) });
            if (severity == DeviceResourceSeverity.Unavailable)
                bar.Children.Add(new Border { Width = 8, HorizontalAlignment = HorizontalAlignment.Left,
                    Background = EventsDesign.B(ResourceFill(severity)), CornerRadius = new(4) });
            else if (measure.Value is double percent && percent > 0)
            {
                bar.ColumnDefinitions.Add(new() { Width = new(percent, GridUnitType.Star) });
                bar.ColumnDefinitions.Add(new() { Width = new(100 - percent, GridUnitType.Star) });
                Grid.SetColumnSpan(bar.Children[0], 2);
                bar.Children.Add(new Border { Background = EventsDesign.B(ResourceFill(severity)), CornerRadius = new(4) });
            }
            var metric = EventsDesign.Stack(header, bar);
            if (details && measure.Capacity is string capacity) metric.Children.Add(EventsDesign.Gap(Note(capacity), 5));
            panel.Children.Add(EventsDesign.Gap(details ? Section(metric) : metric, 8));
        }
        return panel;
    }

    private static Border Section(UIElement content) => new()
    {
        Child = content, Padding = new(12), Background = Brushes.White, CornerRadius = new(8),
        BorderBrush = EventsDesign.B(EventsDesign.Line), BorderThickness = new(1)
    };

    private static Grid Facts(params (string Label, string Value)[] values)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star) });
        for (var i = 0; i < values.Length; i++)
        {
            if (i % 2 == 0) grid.RowDefinitions.Add(new() { Height = GridLength.Auto });
            var field = EventsDesign.Stack(EventsDesign.Text(values[i].Label, 11, 650), Note(values[i].Value));
            field.Margin = new(0, 0, 10, 8);
            Grid.SetRow(field, i / 2);
            Grid.SetColumn(field, i % 2);
            grid.Children.Add(field);
        }
        return grid;
    }

    private Button UnavailableAction(string label)
    {
        var button = EventsDesign.Button(label, () => Task.CompletedTask, "outline");
        button.IsEnabled = false;
        button.ToolTip = OperationalBlock;
        ToolTipService.SetShowOnDisabled(button, true);
        button.Margin = new(0, 0, 8, 4);
        return button;
    }

    private void ShowPairing()
    {
        Action closePairing = () => { };
        var content = EventsDesign.Stack(Note(OperationalBlock), EventsDesign.Gap(Note(demo
            ? "No LAN discovery or pairing is performed for fictional devices."
            : controller.Status), 8));
        if (isolatedDemo && deviceSettings is { CanDiscoverFixture: true } discoveryScope)
            content.Children.Add(EventsDesign.Gap(DiscoveryPanel(discoveryScope), 12));
        else content.Children.Add(EventsDesign.Gap(UnavailableAction("Discover LAN devices"), 12));
        if (!demo)
        {
            foreach (var candidate in controller.Candidates.DistinctBy(x => x.Device.Id))
                content.Children.Add(Note($"{candidate.Device.Name} · {Role(candidate.Device.Role)} · " +
                    (controller.Registry?.Trusted(candidate.Device.Id) == true ? "Trusted peer" : "Discovered, not trusted")));
        }
        if (deviceSettings is { CanRegister: true } store)
            content.Children.Add(EventsDesign.Gap(EventsDesign.Button("Register Demo device", () =>
            {
                ShowRegistration(store, closePairing);
                return Task.CompletedTask;
            }, "outline"), 12));
        closePairing = PresentationsView.ShowModal(this, "Pair device", "Discovery does not grant trust. Pairing requires verified device identities and operator confirmation.",
            content, new Border(), 640, historyStyle: true, scope: "DevicePairing");
    }

    private FrameworkElement DiscoveryPanel(DemoDeviceSettings scope)
    {
        var result = Note("Isolated loopback only. Advertisements do not verify identity or grant pairing.");
        var rows = new StackPanel();
        CancellationTokenSource? scan = null;
        var cancel = EventsDesign.Button("Cancel discovery", () => { scan?.Cancel(); return Task.CompletedTask; }, "outline");
        cancel.IsEnabled = false;
        var start = EventsDesign.Button("Discover LAN devices", async () =>
        {
            if (scan is not null || !scope.CanDiscoverFixture || !rows.IsLoaded) return;
            using var operation = new CancellationTokenSource();
            scan = operation;
            cancel.IsEnabled = true;
            rows.Children.Clear();
            result.Text = "Scanning for compatible Technite peers on this workstation…";
            try
            {
                var devices = await DeviceDiscovery.ScanAsync(System.Net.IPAddress.Loopback, operation.Token);
                if (!rows.IsLoaded) return;
                result.Text = devices.Count == 0 ? "No compatible devices found." : $"{devices.Count} discovery hint(s). Identity not verified.";
                foreach (var peer in devices)
                {
                    var paired = controller.Registry?.Trusted(peer.Device.Id) == true;
                    rows.Children.Add(Note($"{peer.Device.Name} · {new Uri(peer.Endpoint).Authority} · {Role(peer.Device.Role)} · " +
                        (paired ? "Advertised ID matches a local pairing; this reply is unverified" : "Unpaired / unverified")));
                }
            }
            catch (OperationCanceledException) when (operation.IsCancellationRequested)
            { result.Text = "Discovery canceled."; }
            catch (Exception error) when (error is System.Net.Sockets.SocketException or System.Net.NetworkInformation.NetworkInformationException or System.IO.IOException)
            {
                result.Text = "Discovery failed. The local discovery socket or adapter is unavailable.";
                if (rows.IsLoaded) ShowDeviceToast("Discovery failed", result.Text, false);
            }
            finally { scan = null; cancel.IsEnabled = false; }
        }, "outline");
        start.Margin = new(0, 0, 8, 0);
        rows.Unloaded += (_, _) => scan?.Cancel();
        return EventsDesign.Stack(new WrapPanel { Children = { start, cancel } }, EventsDesign.Gap(result, 8), rows);
    }

    private void ConfirmDelete(DemoDeviceSettings store, DemoDeviceConfiguration device)
    {
        Action dismiss = () => { };
        bool deleting = false;
        var feedback = Note("");
        var cancel = EventsDesign.Button("Cancel", () => { dismiss(); return Task.CompletedTask; }, "outline");
        var remove = PresentationsView.HistoryButton("Delete device", () =>
        {
            if (deleting || !feedback.IsLoaded) return Task.CompletedTask;
            deleting = true;
            try { store.Delete(device.Id, device.EventId, device.HallId, device.Revision, true); }
            catch (Exception error) when (IsSaveError(error))
            {
                deleting = false;
                feedback.Text = SaveError(error);
                ShowDeviceToast("Device deletion failed", feedback.Text, false);
                return Task.CompletedTask;
            }
            dismiss();
            refreshDashboard();
            ShowDeviceToast("Device deleted successfully", $"{device.Name} was removed from this Demo event. No remote device or files were changed.", true);
            return Task.CompletedTask;
        }, "danger", "close");
        AutomationProperties.SetAutomationId(remove, "ConfirmDeleteDevice");
        cancel.Margin = new(0, 0, 12, 0);
        remove.Margin = new(0);
        var hall = store.Halls.FirstOrDefault(h => h.Id == device.HallId)?.Name ?? "Unassigned";
        dismiss = PresentationsView.ShowModal(this, "Delete device?", $"Are you sure you want to delete {device.Name}?",
            EventsDesign.Stack(Facts(("Device", device.Name), ("Role", device.CustomRole ?? Role(device.Role)), ("Hall", hall),
                ("Impact", "Removes the device from this Demo event. Audit history and presentation files are preserved.")), feedback),
            new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right, Children = { cancel, remove } },
            560, historyStyle: true, scope: "DeleteDevice");
    }

    private void ConfirmMediaServerRemoval(DemoDeviceSettings store, DemoDeviceConfiguration device)
    {
        Guid token;
        try { token = store.BeginMediaServerRemoval(device); }
        catch (Exception error) when (IsSaveError(error))
        {
            ShowDeviceToast("Media Server removal blocked", SaveError(error), false);
            return;
        }

        var hall = store.Halls.FirstOrDefault(h => h.Id == device.HallId)?.Name ?? "Unassigned";
        var warning = "Removing this assignment leaves its hall without Media Server authority unless another Media Server is already assigned. No other device is promoted.";
        ShowStage(false);

        void ShowStage(bool final)
        {
            Action dismiss = () => { };
            bool advancing = false;
            var feedback = Note("");
            var acknowledgement = new CheckBox { Content = "I understand the consequences of this removal." };
            var answer = AgendaView.Input("Type DELETE exactly");
            var action = PresentationsView.HistoryButton(final ? "Delete Media Server" : "Continue", () =>
            {
                try
                {
                    if (final) store.RemoveMediaServer(token, acknowledgement.IsChecked == true, answer.Text);
                    else store.ContinueMediaServerRemoval(token);
                }
                catch (Exception error) when (IsSaveError(error))
                {
                    feedback.Text = SaveError(error);
                    ShowDeviceToast("Media Server removal blocked", feedback.Text, false);
                    return Task.CompletedTask;
                }
                advancing = !final;
                dismiss();
                if (final)
                {
                    refreshDashboard();
                    ShowDeviceToast("Media Server removed successfully", $"{device.Name} was removed from this Demo event.", true);
                }
                else ShowStage(true);
                return Task.CompletedTask;
            }, "danger", "close");
            AutomationProperties.SetAutomationId(action, final ? "ConfirmMediaServerRemoval" : "ContinueMediaServerRemoval");
            var cancel = EventsDesign.Button("Cancel", () => { dismiss(); return Task.CompletedTask; }, "outline");
            cancel.Margin = new(0, 0, 12, 0);
            action.Margin = new(0);
            var impact = Note(warning);
            impact.Foreground = EventsDesign.B("#A36F00");
            var body = EventsDesign.Stack(Facts(("Device", device.Name), ("Role", "Media Server"), ("Hall", hall)),
                EventsDesign.Gap(impact, 8));
            if (final)
            {
                body.Children.Add(EventsDesign.Gap(Facts(("Authenticated operator", store.ActorName ?? "Unavailable")), 8));
                body.Children.Add(EventsDesign.Gap(acknowledgement, 12));
                body.Children.Add(EventsDesign.Gap(EventsDesign.Text("Type DELETE exactly", 11, 650), 12));
                body.Children.Add(EventsDesign.Gap(answer, 4));
                AutomationProperties.SetAutomationId(acknowledgement, "AcknowledgeMediaServerRemoval");
                AutomationProperties.SetAutomationId(answer, "TypeMediaServerRemoval");
                void UpdateAction() => action.IsEnabled = acknowledgement.IsChecked == true && answer.Text == "DELETE";
                acknowledgement.Checked += (_, _) => UpdateAction();
                acknowledgement.Unchecked += (_, _) => UpdateAction();
                answer.TextChanged += (_, _) => UpdateAction();
                UpdateAction();
            }
            body.Children.Add(feedback);
            dismiss = PresentationsView.ShowModal(this, final ? "Confirm Media Server removal" : "Remove Media Server?",
                final ? "This removes the selected Demo device assignment only." : "The Media Server is responsible for live hall timers and presentation operations.",
                body, new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right, Children = { cancel, action } },
                560, () => { if (!advancing) store.CancelMediaServerRemoval(token); return true; },
                historyStyle: true, scope: final ? "MediaRemovalFinal" : "MediaRemovalWarning");
        }
    }

    private sealed class CustomFields
    {
        internal TextBox Name { get; } = AgendaView.Input("Custom role name");
        internal CheckBox Health { get; } = new() { Content = "Device health monitoring (local Demo display)" };
        internal CheckBox Network { get; } = new() { Content = "LAN and Internet monitoring (local Demo display)" };
        internal StackPanel Panel { get; }
        internal DemoDeviceMonitoring Monitoring =>
            (Health.IsChecked == true ? DemoDeviceMonitoring.Health : DemoDeviceMonitoring.None) |
            (Network.IsChecked == true ? DemoDeviceMonitoring.Network : DemoDeviceMonitoring.None);
        internal CustomFields(bool canEdit, string? name = null, DemoDeviceMonitoring monitoring = DemoDeviceMonitoring.None)
        {
            Name.Text = name ?? "";
            Name.IsReadOnly = !canEdit;
            Health.IsEnabled = Network.IsEnabled = canEdit;
            Health.IsChecked = monitoring.HasFlag(DemoDeviceMonitoring.Health);
            Network.IsChecked = monitoring.HasFlag(DemoDeviceMonitoring.Network);
            Panel = EventsDesign.Stack(EventsDesign.Text("Custom role name", 11, 650), EventsDesign.Gap(Name, 4),
                EventsDesign.Gap(EventsDesign.Text("Monitoring", 11, 650), 8), EventsDesign.Gap(Health, 10), EventsDesign.Gap(Network, 12),
                EventsDesign.Gap(Note("Unavailable for Other devices: presentation receipt, playback and review; timers and speaker cues; remote viewing and assistance; synchronization, readiness and OBS monitoring. No authorized operational capability provider is connected."), 12));
        }
    }

    private void ShowRegistration(DemoDeviceSettings store, Action closePairing)
    {
        var name = AgendaView.Input("Display name");
        var description = AgendaView.Input("Description (optional)");
        var roles = Enum.GetValues<AssignmentRole>();
        var role = new ComboBox { ItemsSource = roles.Select(Role).ToArray(), SelectedIndex = 0 };
        var halls = store.Halls.ToArray();
        var hall = new ComboBox { ItemsSource = new[] { "Unassigned" }.Concat(halls.Select(h => h.Name)).ToArray(), SelectedIndex = 0 };
        EventsDesign.StyleCombo(role);
        EventsDesign.StyleCombo(hall);
        AutomationProperties.SetName(role, "Device role");
        AutomationProperties.SetName(hall, "Hall assignment");
        var custom = new CustomFields(store.CanConfigureCustom);
        void UpdateRole() => custom.Panel.Visibility = role.SelectedIndex >= 0 && roles[role.SelectedIndex] == AssignmentRole.Other
            ? Visibility.Visible : Visibility.Collapsed;
        role.SelectionChanged += (_, _) => UpdateRole();
        UpdateRole();
        var feedback = Note("");
        var form = EventsDesign.Stack(Note($"Event: {store.EventName ?? "Unavailable"}"),
            EventsDesign.Gap(Note("Display name"), 8), name, EventsDesign.Gap(Note("Device role"), 8), role,
            EventsDesign.Gap(Note("Hall assignment"), 8), hall, EventsDesign.Gap(Note("Description (optional)"), 8),
            description, EventsDesign.Gap(custom.Panel, 8), EventsDesign.Gap(feedback, 8));
        Action close = () => { };
        bool submitting = false;
        var save = EventsDesign.Button("Save local registration", () =>
        {
            if (submitting || !form.IsLoaded) return Task.CompletedTask;
            submitting = true;
            DemoDeviceConfiguration created;
            try
            {
                var selected = roles[role.SelectedIndex];
                created = store.Register(name.Text, selected, hall.SelectedIndex > 0 ? halls[hall.SelectedIndex - 1].Id : null,
                    selected == AssignmentRole.Other ? custom.Name.Text : null, description.Text,
                    selected == AssignmentRole.Other ? custom.Monitoring : DemoDeviceMonitoring.None);
            }
            catch (Exception e) when (IsSaveError(e))
            {
                submitting = false;
                feedback.Text = SaveError(e);
                ShowDeviceToast("Device creation failed", feedback.Text, false);
                return Task.CompletedTask;
            }
            var detail = SavedDeviceDetail(store, created, "Local configuration saved. Secure pairing is still required.") + savedVisibility(created);
            close();
            closePairing();
            refreshDashboard();
            ShowDeviceToast("Device created successfully", detail, true);
            return Task.CompletedTask;
        }, "primary");
        close = PresentationsView.ShowModal(this, "Register Demo device", "Local registration only. The device remains unpaired.",
            form, save, 640, historyStyle: true, scope: "DeviceRegistration");
    }

    private void ShowManagement(string deviceId)
    {
        Card? Resolve() => CurrentCards().SingleOrDefault(card => card.Id == deviceId);
        var device = Resolve();
        if (device is null)
        {
            PresentationsView.ShowModal(this, "Device unavailable", "The selected device is no longer available.",
                new Border(), new Border(), 640, historyStyle: true, scope: "DeviceManagement");
            return;
        }

        var status = new ContentControl();
        var overview = new ContentControl();
        var tabs = new WrapPanel();
        var section = new ContentControl();
        var content = EventsDesign.Stack(status, EventsDesign.Gap(tabs, 12), EventsDesign.Gap(section, 12));
        Action close = () => { };
        var settings = DeviceSettingsPanel(device, () => close());
        var sync = EventsDesign.Button("Open synchronization", () => { close(); openSynchronization(); return Task.CompletedTask; }, "outline");
        var pages = new (string Label, string Icon, UIElement Body)[]
        {
            ("Overview", "monitor", overview),
            ("Remote access", "monitor", EventsDesign.Stack(
                Section(EventsDesign.Stack(EventsDesign.Text("View device screen", 13, 750),
                    EventsDesign.Gap(Note("No authenticated screen session."), 6),
                    EventsDesign.Gap(UnavailableAction("View screen"), 8))),
                EventsDesign.Gap(Section(EventsDesign.Stack(EventsDesign.Text("Remote assistance", 13, 750),
                    EventsDesign.Gap(Note(OperationalBlock), 6),
                    EventsDesign.Gap(UnavailableAction("Start assistance"), 8))), 10))),
            ("Files", "files", EventsDesign.Stack(Section(Facts(("Required presentation versions", "Unavailable"),
                    ("Verified files", "Unavailable"), ("Missing files", "Unavailable"), ("Pending transfers", "Unavailable"),
                    ("Failed transfers", "Unavailable"), ("Destination readiness", "Unavailable"))),
                EventsDesign.Gap(Note(OperationalBlock), 8),
                EventsDesign.Gap(new WrapPanel { Children = { UnavailableAction("Sync missing files"), sync } }, 12))),
            ("Settings", "settings", settings)
        };
        var tabButtons = new List<Button>();
        int selectedTab = 0;
        void PaintTab(Button button, int index)
        {
            bool active = index == selectedTab;
            button.Background = EventsDesign.B(active ? EventsDesign.Primary : button.IsMouseOver ? EventsDesign.Accent : EventsDesign.Background);
            button.Foreground = active ? Brushes.White : EventsDesign.B(EventsDesign.Fg);
            if (button.Content is StackPanel { Children.Count: > 0 } content &&
                content.Children[0] is Viewbox { Child: Canvas canvas })
                foreach (var shape in canvas.Children.OfType<Shape>()) shape.Stroke = button.Foreground;
        }
        void Select(int index)
        {
            selectedTab = index;
            section.Content = pages[index].Body;
            for (int i = 0; i < tabButtons.Count; i++)
            {
                AutomationProperties.SetItemStatus(tabButtons[i], i == index ? "Selected" : "Not selected");
                PaintTab(tabButtons[i], i);
            }
        }
        for (int i = 0; i < pages.Length; i++)
        {
            int index = i;
            var tab = EventsDesign.Button(pages[i].Label, () => { Select(index); return Task.CompletedTask; }, "outline", pages[i].Icon);
            var tabIcon = icon(pages[i].Icon);
            tabIcon.Margin = new(0, 0, 8, 0);
            var tabContent = (StackPanel)tab.Content;
            tabContent.Children.RemoveAt(0);
            tabContent.Children.Insert(0, tabIcon);
            tab.MouseEnter += (_, _) => PaintTab(tab, index);
            tab.MouseLeave += (_, _) => PaintTab(tab, index);
            AutomationProperties.SetAutomationId(tab, "DeviceTab:" + pages[i].Label);
            tab.Margin = new(0, 0, 8, 4);
            tabButtons.Add(tab);
            tabs.Children.Add(tab);
        }
        Card? displayed = null;
        void Refresh()
        {
            var current = Resolve();
            if (current == displayed && status.Content is not null) return;
            displayed = current;
            if (current is null)
            {
                status.Content = Note("Device unavailable or trust revoked.");
                overview.Content = Note("No current device data.");
                return;
            }
            var badges = new WrapPanel();
            foreach (var badge in new[] { StatusBadge(current.Connection), StatusBadge(current.Trust),
                StatusBadge(demo ? "Simulated telemetry" : $"Resources: {current.Usage?.Overall ?? DeviceResourceSeverity.Unavailable}") })
            {
                badge.Margin = new(0, 0, 8, 4);
                badges.Children.Add(badge);
            }
            status.Content = EventsDesign.Stack(Note($"{current.Name} · {current.Host} · {current.Role} · Hall: {current.Hall}"), EventsDesign.Gap(badges, 8));
            overview.Content = EventsDesign.Stack(NetworkPanel(current), EventsDesign.Gap(UsagePanel(current, true), 12),
                EventsDesign.Gap(Section(Facts(("Hostname", current.Host), ("IP address", current.Ip),
                    ("Operating system", current.Os), ("Application version", current.Version), ("Uptime", current.Uptime),
                    ("Last heartbeat", current.Seen), ("Latency", current.Latency), ("Telemetry time", current.Timing),
                    ("Hall assignment", current.Hall), ("Device role", current.Role))), 12));
        }
        Select(0);
        Refresh();
        var refresh = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        refresh.Tick += (_, _) => Refresh();
        content.Unloaded += (_, _) => refresh.Stop();
        close = PresentationsView.ShowModal(this, device.Name, "Device management", content, new Border(), 680,
            historyStyle: true, scope: "DeviceManagement");
        refresh.Start();
    }

    private FrameworkElement DeviceSettingsPanel(Card device, Action close)
    {
        var store = deviceSettings;
        if (store?.Find(device.Id) is not { } before)
            return Section(EventsDesign.Stack(ReadOnlyField("Display name", device.Name),
                EventsDesign.Gap(ReadOnlyField("Role", device.Role), 8), EventsDesign.Gap(ReadOnlyField("Hall assignment", device.Hall), 8),
                EventsDesign.Gap(Note(demo ? "This simulated device has no configurable role." : OperationalBlock), 8)));

        var name = AgendaView.Input("Display name", before.Name);
        name.IsReadOnly = !store.CanRename;
        AutomationProperties.SetName(name, "Display name");
        var roles = Enum.GetValues<AssignmentRole>();
        var role = new ComboBox { ItemsSource = roles.Select(Role).ToArray(), SelectedIndex = Array.IndexOf(roles, before.Role),
            IsEnabled = store.CanChangeRole };
        var hallIds = new string?[] { null }.Concat(store.Halls.Select(h => h.Id)).ToArray();
        var hall = new ComboBox { ItemsSource = new[] { "Unassigned" }.Concat(store.Halls.Select(h => h.Name)).ToArray(),
            SelectedIndex = Math.Max(0, Array.IndexOf(hallIds, before.HallId)), IsEnabled = store.CanAssignHall };
        EventsDesign.StyleCombo(role);
        EventsDesign.StyleCombo(hall);
        AutomationProperties.SetName(role, "Device role");
        void DescribeRole() => role.ToolTip = role.SelectedIndex >= 0 && roles[role.SelectedIndex] == AssignmentRole.AvOperator
            ? "AV operations workstation. Access requires operator authorization; this assignment does not grant live hall authority." : null;
        role.SelectionChanged += (_, _) => DescribeRole();
        DescribeRole();
        AutomationProperties.SetName(hall, "Hall assignment");
        var feedback = Note("Settings are saved locally for this simulated device. No remote configuration is applied.");
        var validation = Note("");
        var description = AgendaView.Input("Description (optional)", before.Description ?? "");
        description.IsReadOnly = !store.CanRename;
        var custom = new CustomFields(store.CanConfigureCustom, before.CustomRole, before.Monitoring);
        var cancel = EventsDesign.Button("Cancel", () => { close(); return Task.CompletedTask; }, "outline");
        cancel.Margin = new(0, 0, 12, 0);
        var form = EventsDesign.Stack(EventsDesign.Text("Display name", 11, 650), EventsDesign.Gap(name, 4),
            EventsDesign.Gap(EventsDesign.Text("Device role", 11, 650), 8), EventsDesign.Gap(role, 4),
            EventsDesign.Gap(EventsDesign.Text("Hall assignment", 11, 650), 8), EventsDesign.Gap(hall, 4),
            EventsDesign.Gap(Note("Description (optional)"), 8), description, EventsDesign.Gap(custom.Panel, 8),
            EventsDesign.Gap(feedback, 8), validation);
        DemoDeviceConfiguration Draft()
        {
            var selected = roles[role.SelectedIndex];
            return before with { Name = name.Text.Trim(), Role = selected, HallId = hallIds[hall.SelectedIndex],
                Description = string.IsNullOrWhiteSpace(description.Text) ? null : description.Text.Trim(),
                CustomRole = selected == AssignmentRole.Other && !string.IsNullOrWhiteSpace(custom.Name.Text) ? custom.Name.Text.Trim() : null,
                Monitoring = selected == AssignmentRole.Other ? custom.Monitoring : DemoDeviceMonitoring.None };
        }
        Button save = null!;
        bool submitting = false;
        bool confirming = false;
        void Validate()
        {
            var draft = Draft();
            custom.Panel.Visibility = draft.Role == AssignmentRole.Other ? Visibility.Visible : Visibility.Collapsed;
            var invalid = draft.Name.Length is < 1 or > 80 || draft.Name.Any(char.IsControl);
            var missingCustomRole = draft.Role == AssignmentRole.Other && draft.Role != before.Role && draft.CustomRole == null;
            validation.Text = invalid ? "Enter a device name of 1–80 characters without control characters." :
                missingCustomRole ? "Enter a custom role name." :
                !store.CanRename && !store.CanChangeRole && !store.CanAssignHall ? "Your role has read-only access." : "";
            save.IsEnabled = !submitting && !confirming && !invalid && !missingCustomRole && draft != before &&
                (draft.Name == before.Name || store.CanRename) && (draft.Role == before.Role || store.CanChangeRole) &&
                (draft.HallId == before.HallId || store.CanAssignHall) &&
                (draft.Description == before.Description || store.CanRename) &&
                (draft.CustomRole == before.CustomRole && draft.Monitoring == before.Monitoring || store.CanConfigureCustom);
        }
        void Persist(DemoDeviceConfiguration draft, bool confirmed)
        {
            if (submitting || !form.IsLoaded) return;
            submitting = true;
            try
            {
                before = store.Save(draft, confirmed);
            }
            catch (Exception e) when (IsSaveError(e))
            {
                submitting = false;
                feedback.Text = SaveError(e);
                ShowDeviceToast("Device settings save failed", feedback.Text, false);
                Validate();
                return;
            }
            var detail = SavedDeviceDetail(store, before, "Saved locally. No remote configuration was applied.") + savedVisibility(before);
            close();
            refreshDashboard();
            ShowDeviceToast("Device settings saved successfully", detail, true);
        }
        string HallName(string? id) => store.Halls.FirstOrDefault(h => h.Id == id)?.Name ?? "Unassigned";
        save = EventsDesign.Button("Save changes", () =>
        {
            if (submitting || confirming || !form.IsLoaded) return Task.CompletedTask;
            var draft = Draft();
            if (before.Role == draft.Role && before.HallId == draft.HallId &&
                before.Monitoring == draft.Monitoring && before.CustomRole == draft.CustomRole) Persist(draft, false);
            else
            {
                confirming = true;
                var actions = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right };
                actions.Unloaded += (_, _) => { confirming = false; Validate(); };
                Action dismiss = () => { };
                bool confirmationUsed = false;
                var back = EventsDesign.Button("Cancel", () => { dismiss(); return Task.CompletedTask; }, "outline");
                back.Margin = new(0, 0, 12, 0);
                var confirm = EventsDesign.Button("Confirm changes", () =>
                {
                    if (confirmationUsed || !actions.IsLoaded) return Task.CompletedTask;
                    confirmationUsed = true;
                    dismiss();
                    Persist(draft, true);
                    return Task.CompletedTask;
                }, "primary");
                actions.Children.Add(back);
                actions.Children.Add(confirm);
                dismiss = PresentationsView.ShowModal(this, "Confirm device changes", before.Name, 
                    Facts(("Previous role", Role(before.Role)), ("New role", Role(draft.Role)), ("Previous hall", HallName(before.HallId)),
                        ("New hall", HallName(draft.HallId)), ("Actor", store.ActorName ?? "Unavailable"),
                        ("Previous custom role", before.CustomRole ?? "None"), ("New custom role", draft.CustomRole ?? "None"),
                        ("Previous monitoring", before.Monitoring.ToString()), ("New monitoring", draft.Monitoring.ToString()),
                        ("Impact", "Changes the local Demo configuration only. No live operations are affected.")),
                    actions, 560, historyStyle: true, scope: "DeviceSettingsConfirm");
            }
            return Task.CompletedTask;
        }, "primary");
        name.TextChanged += (_, _) => Validate();
        role.SelectionChanged += (_, _) => Validate();
        hall.SelectionChanged += (_, _) => Validate();
        description.TextChanged += (_, _) => Validate();
        custom.Name.TextChanged += (_, _) => Validate();
        foreach (var check in new[] { custom.Health, custom.Network })
        {
            check.Checked += (_, _) => Validate();
            check.Unchecked += (_, _) => Validate();
        }
        Validate();
        form.Children.Add(EventsDesign.Gap(new WrapPanel { Children = { cancel, save } }, 16));
        return Section(form);
    }

    private static FrameworkElement ReadOnlyField(string label, string value)
    {
        var field = AgendaView.Input(label);
        field.Text = value;
        field.IsReadOnly = true;
        AutomationProperties.SetName(field, label);
        return EventsDesign.Stack(EventsDesign.Text(label, 11, 650), EventsDesign.Gap(field, 4));
    }

    private static bool IsSaveError(Exception error) => error is ArgumentException or UnauthorizedAccessException
        or InvalidOperationException or System.IO.IOException or System.Text.Json.JsonException;

    private static string SaveError(Exception error) => error switch
    {
        System.IO.IOException or System.Text.Json.JsonException => "Could not write device settings and audit. Check access to the Demo workspace and retry.",
        UnauthorizedAccessException => "Device settings could not be saved. Check your device permissions and access to the Demo workspace.",
        _ => error.Message
    };

    private static string SavedDeviceDetail(DemoDeviceSettings store, DemoDeviceConfiguration config, string detail)
    {
        var hall = store.Halls.FirstOrDefault(h => h.Id == config.HallId)?.Name;
        return hall is null ? $"{config.Name}. {detail}" : $"{config.Name} · {hall}. {detail}";
    }

    private void ShowDeviceToast(string heading, string detail, bool success)
    {
        DependencyObject? ancestor = this;
        while (ancestor is not null && ancestor is not LovableShell) ancestor = VisualTreeHelper.GetParent(ancestor);
        if (ancestor is not LovableShell shell) return;
        if (deviceToast is not null) shell.Children.Remove(deviceToast);
        var tint = success ? "#DCFCE7" : "#FEE2E2";
        var color = success ? "#15803D" : "#B91C1C";
        var toast = new Border
        {
            MaxWidth = 400, Margin = new(16, 72, 22, 16), Padding = new(12),
            Background = EventsDesign.B(tint), BorderBrush = EventsDesign.B(color), BorderThickness = new(1),
            CornerRadius = new(8), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top,
            Effect = new DropShadowEffect { BlurRadius = 9, ShadowDepth = 2, Opacity = .15 }
        };
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        void Dismiss()
        {
            timer.Stop();
            shell.Children.Remove(toast);
            if (ReferenceEquals(deviceToast, toast)) deviceToast = null;
        }
        var close = EventsDesign.Button("Dismiss", () => { Dismiss(); return Task.CompletedTask; }, "ghost");
        DockPanel.SetDock(close, Dock.Right);
        close.Margin = new(8, 0, 0, 0);
        var badge = EventsDesign.Text(success ? "✓" : "!", 14, 750, color);
        badge.Margin = new(0, 0, 8, 0);
        badge.VerticalAlignment = VerticalAlignment.Top;
        var title = EventsDesign.Text(heading, 13, 750, color);
        title.TextWrapping = TextWrapping.Wrap;
        toast.Child = new DockPanel { Children = { close, badge, EventsDesign.Stack(title, EventsDesign.Gap(Note(detail), 4)) } };
        Grid.SetColumn(toast, Math.Max(0, shell.ColumnDefinitions.Count - 1));
        Panel.SetZIndex(toast, 1000);
        AutomationProperties.SetLiveSetting(toast, success ? AutomationLiveSetting.Polite : AutomationLiveSetting.Assertive);
        AutomationProperties.SetAutomationId(toast, "DeviceSaveNotification");
        timer.Tick += (_, _) => Dismiss();
        toast.Unloaded += (_, _) => timer.Stop();
        deviceToast = toast;
        shell.Children.Add(toast);
        if (success) timer.Start();
    }

    private static void ButtonShadow(Button button) => button.Effect = new DropShadowEffect { BlurRadius = 3, ShadowDepth = 1, Direction = 270, Opacity = .1 };
    private static string Memory(DeviceTelemetry sample) => sample.RamUsedBytes is long used && sample.RamTotalBytes is long total
        ? $"{used / 1073741824d:F1} / {total / 1073741824d:F1} GiB" : "Unavailable";
}
