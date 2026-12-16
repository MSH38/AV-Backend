using System.Net;
using System.Net.Http;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Threading;
using AVSystem.Desktop.ViewModels;
using AVSystem.Infrastructure.Devices;

namespace AVSystem.Desktop.Views;

public sealed record DeviceRow(string Id, string Name, string Role, string Endpoint, string Status, string LastSeen,
    string Hostname, string Freshness, string Cpu, string Ram, string Latency);

public sealed class DevicesView : StackPanel
{
    public DevicesView(DevicesController controller)
    {
        var form = new StackPanel { Margin = new(20) };
        Children.Add(EventsDesign.Text("Devices", 25, 800));
        var intro = EventsDesign.Text("Discover, verify and pair AV devices. The Media Server remains the central controller; discovery grants no trust, timer routing or remote control.", 12, 400, EventsDesign.Muted);
        intro.TextWrapping = TextWrapping.Wrap; Children.Add(EventsDesign.Gap(intro, 8));
        Children.Add(EventsDesign.Gap(EventsDesign.Panel("Device discovery & secure pairing", form), 18));
        void Label(string text) => form.Children.Add(EventsDesign.Gap(EventsDesign.Text(text, 12, 650), 10));
        TextBox Input(string label, string value, bool readOnly = false)
        {
            Label(label); var field = new TextBox { Text = value, IsReadOnly = readOnly, Padding = new(7) }; AutomationProperties.SetName(field, label); form.Children.Add(field); return field;
        }
        var name = Input("Device name", controller.Name);
        Label("Local role: " + controller.Role + " (Podium mode: start this application with --podium)");
        var identity = Input("Local device fingerprint", controller.Identity, true);
        var address = new ComboBox { ItemsSource = DeviceDiscovery.Interfaces().Select(a => a.ToString()).ToArray(), SelectedItem = controller.Bind.ToString() };
        EventsDesign.StyleCombo(address); AutomationProperties.SetName(address, "Management bind IP"); Label("Listen on this local IPv4 (choose LAN IP explicitly; loopback is local-only)"); form.Children.Add(address);
        var port = Input("Management TLS port", controller.Port.ToString());
        var actions = new WrapPanel { Margin = new(0, 10, 0, 0) }; form.Children.Add(actions);
        var feedback = EventsDesign.Text("", 11, 400, EventsDesign.Muted); feedback.TextWrapping = TextWrapping.Wrap;
        async Task Safe(Func<Task> action)
        {
            try { await action(); feedback.Text = "Operation completed. No presentation or OBS control was requested."; }
            catch (Exception error) when (error is ArgumentException or InvalidOperationException or System.IO.IOException or HttpRequestException or System.Net.Sockets.SocketException or UnauthorizedAccessException or OperationCanceledException or System.Text.Json.JsonException)
            { feedback.Text = "Device operation failed: " + error.Message; }
        }
        Button Action(string label, Func<Task> action, Panel? panel = null)
        {
            var button = EventsDesign.Button(label, () => Safe(action), "outline"); button.Margin = new(0, 7, 8, 0); (panel ?? form).Children.Add(button); return button;
        }
        var start = Action("Start device management", async () => {
            if (!int.TryParse(port.Text, out var number) || number is < 1 or > 65535 || address.SelectedItem is not string selected) throw new ArgumentException("Choose a local IP and a port from 1 to 65535.");
            await controller.StartAsync(name.Text, IPAddress.Parse(selected), number);
        }, actions);
        var stop = Action("Stop device management", controller.StopAsync, actions);
        Action("Save device name", () => { controller.Rename(name.Text); return Task.CompletedTask; }, actions);
        var status = EventsDesign.Text(controller.Status, 12); status.TextWrapping = TextWrapping.Wrap; form.Children.Add(EventsDesign.Gap(status, 12));
        Action("Discover LAN devices", controller.DiscoverAsync);
        var manual = Input("Manual device address", "https://127.0.0.1:7445");
        Action("Inspect manual IP", async () => { await controller.InspectAsync(manual.Text); });
        Label("Discovered / inspected devices — UNTRUSTED until explicitly paired");
        var candidates = new ListBox { Height = 130 }; AutomationProperties.SetName(candidates, "Discovered devices"); form.Children.Add(candidates);
        Label("Incoming pairing requests (expire after two minutes)");
        var pending = new ListBox { Height = 110 }; AutomationProperties.SetName(pending, "Incoming pairing requests"); form.Children.Add(pending);
        var fingerprint = EventsDesign.Text("Select a discovered device or incoming request to review its full fingerprint.", 12); fingerprint.TextWrapping = TextWrapping.Wrap; form.Children.Add(EventsDesign.Gap(fingerprint, 8));
        var consent = new CheckBox { Content = "I compared both full SHA-256 fingerprints on the two devices through a trusted channel.", Margin = new(0, 10, 0, 5) };
        AutomationProperties.SetName(consent, "Confirm device fingerprints"); form.Children.Add(consent);
        candidates.SelectionChanged += (_, _) => {
            consent.IsChecked = false;
            if (candidates.SelectedItem is DeviceCandidate peer) fingerprint.Text = $"UNTRUSTED {peer.Device.Name} / {peer.Device.Role}\nSHA-256: {peer.Device.Id}\n{peer.Endpoint}";
        };
        pending.SelectionChanged += (_, _) => {
            consent.IsChecked = false;
            if (pending.SelectedItem is PendingDevice request) fingerprint.Text = $"INCOMING {request.Candidate.Device.Name} / {request.Candidate.Device.Role}\nSHA-256: {request.Candidate.Device.Id}\nCompare this with the other device before approving.";
        };
        Action("Inspect selected device", async () => {
            if (candidates.SelectedItem is not DeviceCandidate peer) throw new InvalidOperationException("Select a device first.");
            var inspected = await controller.InspectAsync(peer.Endpoint);
            if (inspected.Device.Id != peer.Device.Id) throw new InvalidOperationException("Announcement did not match the TLS identity. Do not pair this hint.");
        });
        Action("Request pairing with selected device", async () => {
            if (consent.IsChecked != true || candidates.SelectedItem is not DeviceCandidate peer) throw new InvalidOperationException("Select a device and verify both full fingerprints first.");
            await controller.RequestAsync(peer); consent.IsChecked = false;
        });
        Action("Approve incoming pairing", () => {
            if (consent.IsChecked != true || pending.SelectedItem is not PendingDevice request) throw new InvalidOperationException("Select an incoming request and verify both fingerprints first.");
            controller.Approve(request.Candidate.Device.Id); consent.IsChecked = false; return Task.CompletedTask;
        });
        Action("Reject incoming pairing", () => {
            if (pending.SelectedItem is PendingDevice request) controller.Reject(request.Candidate.Device.Id); consent.IsChecked = false; return Task.CompletedTask;
        });
        var awaiting = EventsDesign.Text("", 11); awaiting.TextWrapping = TextWrapping.Wrap; form.Children.Add(awaiting);
        Label("Trusted device registry — management presence is not presentation/display readiness");
        var devices = new DataGrid { IsReadOnly = true, AutoGenerateColumns = false, CanUserAddRows = false, MinHeight = 130, MaxHeight = 260, SelectionMode = DataGridSelectionMode.Single };
        foreach (var column in new[] { ("Device", "Name"), ("Hostname", "Hostname"), ("Role", "Role"), ("Connection IP / port", "Endpoint"),
            ("Connection", "Status"), ("Telemetry", "Freshness"), ("System CPU", "Cpu"), ("RAM used / total", "Ram"), ("HTTP round trip", "Latency"), ("Last seen UTC", "LastSeen") })
            devices.Columns.Add(new DataGridTextColumn { Header = column.Item1, Binding = new System.Windows.Data.Binding(column.Item2), MaxWidth = 230 });
        AutomationProperties.SetName(devices, "Trusted devices"); form.Children.Add(devices);
        Label("Selected device — authenticated, read-only health");
        var healthDetails = EventsDesign.Text("Select a trusted device. Unknown metrics are never shown as zero or healthy.", 12);
        healthDetails.TextWrapping = TextWrapping.Wrap; AutomationProperties.SetAutomationId(healthDetails, "RemoteDeviceHealthDetails"); form.Children.Add(healthDetails);
        var healthNotice = EventsDesign.Text("CPU and RAM are whole-device OS measurements. PowerPoint running means its process exists, not that a presentation is live. Round trip measures this authenticated HTTP request, not one-way network latency. Display inventory does not prove audience/OBS isolation.", 11, 400, EventsDesign.Muted);
        healthNotice.TextWrapping = TextWrapping.Wrap; form.Children.Add(EventsDesign.Gap(healthNotice, 8));
        Action("Unpair / revoke selected device", async () => {
            if (devices.SelectedItem is not DeviceRow peer) throw new InvalidOperationException("Select a trusted or revoked device first.");
            await controller.UnpairAsync(peer.Id);
        });
        if (controller.Role == DeviceRole.MediaServer) Action("Open remote screen view", () => {
            if (devices.SelectedItem is not DeviceRow selected) throw new InvalidOperationException("Select a paired Podium first.");
            controller.OpenRemoteView(selected.Id).Show(); return Task.CompletedTask;
        });
        else form.Children.Add(EventsDesign.Gap(new ScreenSharingView(controller), 16));
        var guideText = EventsDesign.Text("1. On the Media Server open Devices. On each Podium start AVSystem.Desktop.exe --podium. Podium mode has no timer authority.\n2. Choose the actual LAN IPv4 and an unused TLS port (7445 by default), save a meaningful name, then Start. UDP discovery uses 7444. Configure firewall policy explicitly; this application changes no firewall rules.\n3. Discover devices, or enter https://IP:port and Inspect manual IP. Discovery and inspection do NOT grant trust.\n4. Compare both full SHA-256 fingerprints locally on the actual devices (or via a trusted independent channel). Confirm and Request pairing. On the other device select the incoming request, compare fingerprints, confirm and Approve. Never approve an unexpected request.\n5. Trusted devices reconnect automatically while management is running. Connected means authenticated management heartbeat only, not timer rendering, readiness or physical isolation. Last seen is UTC; stopped/stale devices show Disconnected.\n6. Unpair / revoke stops trusted management access immediately here and informs the remote device when reachable. An offline device may retain its record, but cannot authenticate here; pair again explicitly when needed.\n7. Timer delivery still requires its existing explicit event/hall and physical-display authorization. No screen viewing, input injection, file transfers or OBS control exist in D1. Presentation playback remains independent if this service stops.\nTrust/name persist per Windows user and role. Start listening explicitly after app restart; existing trusted peers then reconnect. IPv4 private/link-local LANs are supported; routed networks can use manual IP. Guest Wi-Fi, VLAN isolation, firewall policy and actual two-PC behavior need target-network acceptance.", 11);
        guideText.TextWrapping = TextWrapping.Wrap;
        var guide = new Expander { Header = "Device setup guide", Content = guideText, IsExpanded = controller.GuideExpanded, Margin = new(0, 12, 0, 0) };
        guide.Expanded += (_, _) => controller.GuideExpanded = true; guide.Collapsed += (_, _) => controller.GuideExpanded = false; form.Children.Add(guide); form.Children.Add(EventsDesign.Gap(feedback, 10));
        string candidateKey = "", pendingKey = "", rowsKey = "";
        void Refresh()
        {
            status.Text = controller.Status; identity.Text = controller.Identity;
            start.IsEnabled = !controller.Running && !controller.Busy; stop.IsEnabled = controller.Running && !controller.Busy;
            address.IsEnabled = port.IsEnabled = !controller.Running && !controller.Busy;
            var cs = controller.Candidates; var ck = string.Join("|", cs.Select(p => p.ToString()));
            if (ck != candidateKey) { candidateKey = ck; var id = (candidates.SelectedItem as DeviceCandidate)?.Device.Id; candidates.ItemsSource = cs; candidates.SelectedItem = cs.FirstOrDefault(c => c.Device.Id == id); }
            var ps = controller.Pending; var pk = string.Join("|", ps.Select(p => p.Candidate.Device.Id));
            if (pk != pendingKey) { pendingKey = pk; pending.ItemsSource = ps; }
            awaiting.Text = string.Join("\n", controller.Awaiting.Select(p => "Waiting for local approval on " + p.Device.Name));
            var rows = (controller.Registry?.Snapshot() ?? []).Select(p => {
                var health = controller.Health(p.Device.Id); var sample = health.Sample;
                return new DeviceRow(p.Device.Id, p.Device.Name, p.Device.Role == DeviceRole.MediaServer ? "Media Server" : "Podium", new Uri(p.Endpoint).Authority,
                    controller.State(p), p.LastSeenUtc?.ToString("yyyy-MM-dd HH:mm:ss 'UTC'") ?? "Never", sample?.Hostname ?? "Unknown", health.Status,
                    health.Fresh && sample?.CpuPercent is { } cpu ? $"{cpu:F1}%" : "Unknown", health.Fresh ? Memory(sample) : "Unknown (stale/offline)",
                    health.RoundTripMilliseconds is { } rtt ? $"{rtt:F1} ms" : "Unknown");
            }).ToArray();
            var rk = string.Join("|", rows.Select(r => r.ToString()));
            if (rk != rowsKey) { rowsKey = rk; var id = (devices.SelectedItem as DeviceRow)?.Id; devices.ItemsSource = rows; devices.SelectedItem = rows.FirstOrDefault(r => r.Id == id) ?? rows.FirstOrDefault(); }
            if (devices.SelectedItem is DeviceRow selected)
            {
                var health = controller.Health(selected.Id); var sample = health.Sample;
                var lines = new List<string> { $"{selected.Name} — {selected.Role} — {selected.Endpoint}", $"Connection: {selected.Status}; health: {health.Status}",
                    $"Hostname (last reported): {sample?.Hostname ?? "Unknown"}; application version (last reported): {sample?.ApplicationVersion ?? "Unknown"}",
                    $"Last seen: {selected.LastSeen}; health received: {health.ReceivedUtc?.ToString("yyyy-MM-dd HH:mm:ss 'UTC'") ?? "Never"}",
                    $"Health reply age: {(health.AgeSeconds is { } age ? $"{age:F1} s" : "Unknown")}; HTTP round trip: {selected.Latency}" };
                if (health.Fresh && sample != null)
                {
                    lines.Add($"System CPU: {selected.Cpu}; physical RAM used / total: {selected.Ram}");
                    lines.Add("PowerPoint process: " + (sample.PowerPointRunning is { } running ? running ? "Running" : "Not running" : "Unknown"));
                    lines.Add($"Remote sample: {sample.SampledUtc:yyyy-MM-dd HH:mm:ss} UTC; sequence {sample.Sequence}");
                    var inventoryFresh = sample.InventoryUtc is { } inventory && sample.SampledUtc - inventory >= TimeSpan.Zero && sample.SampledUtc - inventory < TimeSpan.FromSeconds(30);
                    lines.Add("Inventory sampled: " + (sample.InventoryUtc?.ToString("yyyy-MM-dd HH:mm:ss 'UTC'") ?? "Unavailable"));
                    lines.Add("Local fixed disks: " + (inventoryFresh && sample.Disks != null ? string.Join("; ", sample.Disks.Select(d => $"{d.Name} available {GiB(d.AvailableBytes)} / {GiB(d.TotalBytes)}")) : "Unknown / stale"));
                    lines.Add("Connected displays: " + (inventoryFresh && sample.Displays != null ? string.Join("; ", sample.Displays.Select(d => $"{d.Name}: {d.Width} × {d.Height}{(d.Primary ? " [primary]" : "")}")) : "Unknown / stale"));
                    if (sample.Notes.Length != 0) lines.Add(sample.Notes);
                }
                else lines.Add("Live CPU, RAM, PowerPoint, disk and display values: Unknown — no fresh authenticated telemetry. Last-reported identity/version above are historical, not a live health claim.");
                var detail = string.Join("\n", lines); if (healthDetails.Text != detail) healthDetails.Text = detail;
            }
            else healthDetails.Text = "No trusted device selected. No remote telemetry is available.";
        }
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) }; timer.Tick += (_, _) => Refresh();
        Loaded += (_, _) => { Refresh(); timer.Start(); }; Unloaded += (_, _) => timer.Stop();
    }
    private static string GiB(long bytes) => $"{bytes / 1073741824d:F2} GiB";
    private static string Memory(DeviceTelemetry? sample) => sample?.RamUsedBytes is { } used && sample.RamTotalBytes is { } total ? $"{GiB(used)} / {GiB(total)}" : "Unknown";
}
