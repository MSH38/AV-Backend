using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Automation;
using AVSystem.Core.Demo;
using AVSystem.Infrastructure.Devices;
using AVSystem.Desktop.ViewModels;

namespace AVSystem.Desktop.Views;

public sealed class DemoAdministrationView : StackPanel
{
    private readonly DemoAdministrationWorkspace model;
    private readonly DevicesController devices;
    private readonly Action<string> navigate;
    private readonly TextBlock feedback = EventsDesign.Text("Demo identity and authorization are local only.", 11, 400, EventsDesign.Muted);
    public DemoAdministrationView(DemoAdministrationWorkspace model, DevicesController devices, string page, Action<string> navigate)
    {
        this.model = model; this.devices = devices; this.navigate = navigate; Margin = new(0, 0, 0, 20);
        Children.Add(EventsDesign.Text(page == "users" ? "Users & Roles" : page == "settings" ? "Settings" : "Devices", 25, 800));
        Children.Add(EventsDesign.Gap(EventsDesign.Text(page == "users" ? "Operator assignments, granular permissions, and role templates." : page == "settings" ? "Local workstation preferences and hall production configuration." : "Assigned devices, local network connectivity, and application health.", 12, 400, EventsDesign.Muted), 8));
        var demoNotice = EventsDesign.Text("DEMO / TEST DATA · Fictional identities and simulated devices · No real authentication or network operations", 10, 650, "#7A4D00"); demoNotice.TextWrapping = TextWrapping.NoWrap;
        Children.Add(new Border { Background = EventsDesign.B("#FFF8E1"), BorderBrush = EventsDesign.B(EventsDesign.Line), BorderThickness = new(1), CornerRadius = new(4), Padding = new(9, 6, 9, 6), Margin = new(0, 0, 0, 14), Child = demoNotice });
        if (page == "users") BuildUsers(); else if (page == "settings") BuildSettings(); else BuildDevices();
    }
    private void BuildUsers()
    {
        var tabs = new WrapPanel { Margin = new(0, 0, 0, 20) }; var content = new Border { HorizontalAlignment = HorizontalAlignment.Stretch, Background = Brushes.White, BorderBrush = EventsDesign.B(EventsDesign.Line), BorderThickness = new(1), CornerRadius = new(8), Child = UsersTab() }; AutomationProperties.SetName(tabs, "Users and roles tabs");
        void Select(string name, Button active) { content.Child = name switch { "Roles & permissions" => RolesTab(), "Device assignments" => AssignmentTab(), "Hall setups" => HallTab(), _ => UsersTab() }; foreach (var child in tabs.Children.OfType<Button>()) child.Background = child == active ? EventsDesign.B(EventsDesign.Accent) : Brushes.Transparent; }
        foreach (var name in new[] { "Users", "Roles & permissions", "Device assignments", "Hall setups" }) { Button? button = null; button = EventsDesign.Button(name, () => { Select(name, button!); return Task.CompletedTask; }, "ghost"); tabs.Children.Add(button); if (name == "Users") button.Background = EventsDesign.B(EventsDesign.Accent); }
        Children.Add(tabs); Children.Add(content);
    }
    private UIElement UsersTab()
    {
        var root = new StackPanel { Margin = new(0) };
        var list = new DataGrid { AutoGenerateColumns = false, IsReadOnly = true, CanUserAddRows = false, HeadersVisibility = DataGridHeadersVisibility.Column, Height = 245, GridLinesVisibility = DataGridGridLinesVisibility.Horizontal, RowHeaderWidth = 0, Background = Brushes.White, BorderBrush = EventsDesign.B(EventsDesign.Line), BorderThickness = new(1), FontFamily = EventsDesign.Font(400), FontSize = 12, Margin = new(0, 0, 0, 16) };
        EventsDesign.StyleDataGrid(list);
        var operatorTemplate = new DataTemplate(); var opPanel = new FrameworkElementFactory(typeof(StackPanel)); var opName = new FrameworkElementFactory(typeof(TextBlock)); opName.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding("Name")); opName.SetValue(TextBlock.FontWeightProperty, FontWeights.SemiBold); opName.SetValue(TextBlock.FontSizeProperty, 11.0); var opSub = new FrameworkElementFactory(typeof(TextBlock)); opSub.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding("Secondary")); opSub.SetValue(TextBlock.FontSizeProperty, 10.0); opSub.SetValue(TextBlock.ForegroundProperty, EventsDesign.B(EventsDesign.Muted)); opPanel.AppendChild(opName); opPanel.AppendChild(opSub); operatorTemplate.VisualTree = opPanel;
        list.Columns.Add(new DataGridTemplateColumn { Header = "Operator", CellTemplate = operatorTemplate, Width = new(1.5, DataGridLengthUnitType.Star) });
        list.Columns.Add(new DataGridTextColumn { Header = "Role", Binding = new System.Windows.Data.Binding("Role"), Width = new(1.1, DataGridLengthUnitType.Star) });
        list.Columns.Add(new DataGridTextColumn { Header = "Assigned device", Binding = new System.Windows.Data.Binding("AssignedDevice"), Width = new(1.1, DataGridLengthUnitType.Star) });
        var statusTemplate = new DataTemplate(); var statusBorder = new FrameworkElementFactory(typeof(Border)); statusBorder.SetValue(Border.BackgroundProperty, EventsDesign.B("#E0F7EB")); statusBorder.SetValue(Border.CornerRadiusProperty, new CornerRadius(4)); statusBorder.SetValue(Border.PaddingProperty, new Thickness(7, 3, 7, 3)); var statusText = new FrameworkElementFactory(typeof(TextBlock)); statusText.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding("Status")); statusText.SetValue(TextBlock.ForegroundProperty, EventsDesign.B("#007049")); statusText.SetValue(TextBlock.FontSizeProperty, 10.0); statusBorder.AppendChild(statusText); statusTemplate.VisualTree = statusBorder;
        list.Columns.Add(new DataGridTemplateColumn { Header = "Status", CellTemplate = statusTemplate, Width = new(.8, DataGridLengthUnitType.Star) });
        AutomationProperties.SetName(list, "Event operators"); root.Children.Add(EventsDesign.Panel("Event operators", list));
        void Refresh()
        {
            list.ItemsSource = model.Users.ToArray();
        }
        Refresh();
        return root;
    }
    private string MediaServerOperator => model.Users.SingleOrDefault(u => u.Id == DemoAdministrationWorkspace.DevelopmentOperatorId)?.Name ?? "Unavailable";
    private UIElement AssignmentTab() => EventsDesign.Panel("Device assignments", EventsDesign.Text($"Media Server · {MediaServerOperator}\nPodium A · Youssef Ibrahim\nAV Control Laptop · Nadia Farouk\n\nAssignments are fictional demo records and do not alter the trusted-device registry.", 12));
    private UIElement HallTab() => EventsDesign.Panel("Hall setups", EventsDesign.Text($"Grand Ballroom · {MediaServerOperator} · Assigned\nHall B · Youssef Ibrahim · Assigned\nHall C · Nadia Farouk · Assigned\n\nProduction authority remains with the existing OBS and timer services.", 12));
    private UIElement RolesTab()
    {
        var root = new StackPanel { Margin = new(14) }; var selected = new ComboBox { ItemsSource = model.Roles.ToArray(), DisplayMemberPath = "Name", SelectedIndex = 0, Width = 280 }; EventsDesign.StyleCombo(selected); var perms = EventsDesign.Text("", 12); var update = new Button();
        void Render() { if (selected.SelectedItem is DemoRole r) perms.Text = string.Join("\n", r.Permissions.Select(x => "☑  " + x)); }
        selected.SelectionChanged += (_, _) => Render(); Render(); root.Children.Add(EventsDesign.Text("Role templates", 14, 700)); root.Children.Add(selected); root.Children.Add(EventsDesign.Gap(perms, 12)); root.Children.Add(EventsDesign.Text("Permission checks are enforced by the demo service before user and settings mutations. They never grant real device access.", 11, 400, EventsDesign.Muted)); return root;
    }
    private void BuildSettings()
    {
        var root = new StackPanel(); var retention = new ComboBox { ItemsSource = new[] { "30", "90", "180", "0" }, SelectedItem = model.Settings.RetentionDays, Width = 180 }; EventsDesign.StyleCombo(retention); var time = new ComboBox { ItemsSource = new[] { "Egypt Standard Time · UTC+2", "UTC" }, SelectedItem = model.Settings.TimeZone, Width = 250 }; EventsDesign.StyleCombo(time); var audible = new CheckBox { Content = "Audible alert notifications", IsChecked = model.Settings.AudibleAlerts, Margin = new(0, 8, 0, 8), FontFamily = EventsDesign.Font(400), FontSize = 12 }; var api = InputBox("API base URL", 320); api.Text = model.Settings.ApiBaseUrl; var net = new ComboBox { ItemsSource = new[] { "Local network", "Offline workstation" }, SelectedItem = model.Settings.NetworkMode, Width = 220 }; EventsDesign.StyleCombo(net);
        var initial = (model.Settings.RetentionDays, model.Settings.TimeZone, model.Settings.AudibleAlerts, model.Settings.NetworkMode, model.Settings.ApiBaseUrl);
        var save = EventsDesign.Button("Save settings", async () => { try { await model.SaveSettingsAsync(new(retention.SelectedItem?.ToString() ?? "90", time.SelectedItem?.ToString() ?? "UTC", audible.IsChecked == true, net.SelectedItem?.ToString() ?? "Local network", api.Text.Trim())); feedback.Text = "Local demo workstation settings saved."; } catch (Exception ex) { feedback.Text = ex.Message; } }, "primary");
        var cancel = EventsDesign.Button("Cancel", () => { retention.SelectedItem = initial.Item1; time.SelectedItem = initial.Item2; audible.IsChecked = initial.Item3; net.SelectedItem = initial.Item4; api.Text = initial.Item5; feedback.Text = "Unsaved settings changes were cancelled."; return Task.CompletedTask; }, "outline");
        var actions = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right }; actions.Children.Add(cancel); actions.Children.Add(save); root.Children.Add(actions);
        var top = new Grid(); top.ColumnDefinitions.Add(new ColumnDefinition { Width = new(1.4, GridUnitType.Star) }); top.ColumnDefinitions.Add(new ColumnDefinition { Width = new(.8, GridUnitType.Star) }); var general = EventsDesign.Panel("General & appearance", FormRows(("Offline cache retention", retention), ("Time zone", time), ("", audible), ("Network mode", net))); var about = EventsDesign.Panel("Technite Audiovisual Event Operations System", EventsDesign.Text("Application version\n1.0.0 · Demo build\n\nData storage\nLocal demo state\n\nIntegration state\nNo live OBS or device connection is simulated.", 11, 400, EventsDesign.Muted)); top.Children.Add(general); Grid.SetColumn(about, 1); about.Margin = new(14, 0, 0, 0); top.Children.Add(about); root.Children.Add(EventsDesign.Gap(top, 14));
        root.Children.Add(EventsDesign.Gap(EventsDesign.Panel("Network and device configuration", EventsDesign.Text("Uses existing authenticated device services only; demo mode does not reconnect simulated devices.", 11, 400, EventsDesign.Muted)), 14)); root.Children.Add(EventsDesign.Gap(EventsDesign.Panel("OBS configuration", EventsDesign.Text("Use OBS & Outputs for the existing DPAPI-backed OBS settings. No simulated connection is reported here.", 11, 400, EventsDesign.Muted)), 14)); root.Children.Add(EventsDesign.Gap(EventsDesign.Panel("API configuration", FormRows(("Base URL placeholder", api), ("Availability", EventsDesign.Text("Unsupported: no backend API is configured.", 11, 400, "#A36F00")))), 14)); root.Children.Add(EventsDesign.Gap(EventsDesign.Panel("Local storage, timers, cues and alarms", EventsDesign.Text("Demo retention is local-only. Existing timer authority and cue services remain unchanged; use Timers & Cues for supported timer settings.", 11, 400, EventsDesign.Muted)), 14)); Children.Add(root); Children.Add(EventsDesign.Gap(feedback, 8));
    }
    private void BuildDevices()
    {
        var search = InputBox("Search simulated devices", 300); var cards = new UniformGrid { Columns = 3, Width = 1000, HorizontalAlignment = HorizontalAlignment.Left }; void Refresh() { cards.Children.Clear(); foreach (var d in DemoAdministrationWorkspace.FilterSimulatedDevices(search.Text)) cards.Children.Add(DeviceCard(d)); } search.TextChanged += (_, _) => Refresh(); var simulated = new StackPanel { Margin = new(14) }; simulated.Children.Add(new WrapPanel { Children = { search, EventsDesign.Text("  3 simulated devices · never authenticated", 11, 600, "#A36F00") } }); simulated.Children.Add(EventsDesign.Gap(cards, 14)); Refresh(); simulated.Children.Add(EventsDesign.Gap(EventsDesign.Panel("Real device services", EventsDesign.Text("Discovery, manual connection, secure pairing, trusted-device management, remote screen viewing, remote input, telemetry and setup guides remain available through the existing Devices service. Simulated cards above cannot invoke any of those operations.", 11, 400, EventsDesign.Muted)), 14)); var tabs = new TabControl { Height = 690 }; tabs.Items.Add(new TabItem { Header = "Simulated devices", Content = simulated }); tabs.Items.Add(new TabItem { Header = "Authenticated devices", Content = new DevicesView(devices) }); Children.Add(tabs);
    }
    private static Border DeviceCard(DemoSimulatedDevice d) { var body = new StackPanel(); body.Children.Add(EventsDesign.Text($"{d.Role} · {d.Hostname} · {d.Status}", 11, 500, EventsDesign.Muted)); body.Children.Add(EventsDesign.Gap(EventsDesign.Text($"CPU {d.Cpu}\nRAM {d.Memory}\nStorage {d.Storage}\nLatency {d.Latency}\nDisplay {d.Display}\nLast seen {d.LastSeen}", 11), 8)); body.Children.Add(EventsDesign.Text("SIMULATED · no pairing, network, telemetry, viewing or input-control operation", 10, 600, "#A36F00")); var card = EventsDesign.Panel(d.Name, body); card.Margin = new(6); return card; }
    private static StackPanel FormRows(params (string, FrameworkElement)[] rows) { var p = new StackPanel(); foreach (var (label, element) in rows) { if (!string.IsNullOrWhiteSpace(label)) p.Children.Add(EventsDesign.Text(label, 11, 650, EventsDesign.Muted)); p.Children.Add(EventsDesign.Gap(element, 8)); } return p; }
    private static TextBox InputBox(string automationName, double width) { var box = new TextBox { Width = width, Padding = new(11, 8, 11, 8), FontFamily = EventsDesign.Font(400), FontSize = 12, Foreground = EventsDesign.B(EventsDesign.Fg), Background = Brushes.White, BorderBrush = EventsDesign.B(EventsDesign.Line), BorderThickness = new(1), MinHeight = 38 }; AutomationProperties.SetName(box, automationName); return box; }
    private static StackPanel Field(string label, Control input) => FormRows((label, input));
}
