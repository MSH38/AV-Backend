using System.IO;
using System.Net;
using System.Security.Cryptography.X509Certificates;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using AVSystem.Core.Timers;
using AVSystem.Infrastructure.Timers;
namespace AVSystem.Desktop.Timers;

public sealed class TimerOutputSetup : Window
{
    private readonly LocalTimerOutputs outputs;
    private readonly TimerOutputController? source;
    private readonly X509Certificate2 identity;
    private readonly ListBox screens = new() { SelectionMode = SelectionMode.Multiple, Height = 170, DisplayMemberPath = "Name" };
    private readonly ComboBox role = new() { ItemsSource = new[] { "Presenter timer (cues and stale label)", "Audience timer only (no presenter messages)" }, SelectedIndex = 0 };
    private readonly CheckBox consent = new() { Content = "I have identified these dedicated timer displays and checked their audience/OBS routing.", Margin = new(0, 8, 0, 8) };
    private readonly TextBox channel = new() { ToolTip = "Same manually agreed event/hall channel on both devices." };
    private readonly TextBox endpoint = new() { Text = "wss://podium-host:7443/timer" };
    private readonly TextBox bind = new() { Text = "127.0.0.1" };
    private readonly TextBox port = new() { Text = "7443" };
    private readonly TextBlock status = Label("");
    private readonly TextBlock peerLabel = Label("No peer certificate selected.");
    private readonly TextBlock replicaPreview = Label("No authoritative state received.");
    private readonly DispatcherTimer poll = new() { Interval = TimeSpan.FromMilliseconds(400) };
    private readonly AVSystem.Infrastructure.Devices.DeviceRegistry deviceTrust;
    private string? peer;
    private TimerReceiverHost? host;
    private TimerReplica? replica;
    private readonly Dictionary<string, (Guid LogicalId, bool Presenter)> authorized = [];
    private readonly ListBox remoteScreens = new() { SelectionMode = SelectionMode.Multiple, Height = 140, DisplayMemberPath = "Name" };
    private string inventorySignature = "";
    private string receiverStatus = "Receiver not listening. No timer authority exists on this receiver.";
    public TimerOutputSetup(TimerOutputController? source = null)
    {
        deviceTrust = new(source == null ? AVSystem.Infrastructure.Devices.DeviceRole.Podium : AVSystem.Infrastructure.Devices.DeviceRole.MediaServer);
        this.source = source; outputs = source?.Local ?? new();
        identity = TimerIdentity.Local(source == null ? "Podium" : "MediaServer");
        Title = source == null ? "Technite Podium Timer Receiver — visual only" : "Technite Timer Output Routing";
        Width = 820; Height = 850; MinWidth = 560; MinHeight = 500;
        var page = new StackPanel { Margin = new(22) }; Content = new ScrollViewer { Content = page, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        page.Children.Add(Label(source == null ? "PODIUM VISUAL RECEIVER — no local timer commands or audio" : "MEDIA SERVER — authoritative local timer"));
        if (source == null) page.Children.Add(replicaPreview);
        System.Windows.Automation.AutomationProperties.SetName(screens, "Detected physical displays");
        System.Windows.Automation.AutomationProperties.SetName(role, "Timer display role");
        System.Windows.Automation.AutomationProperties.SetName(channel, "Timer channel");
        System.Windows.Automation.AutomationProperties.SetName(endpoint, "Podium endpoint");
        System.Windows.Automation.AutomationProperties.SetName(bind, "Receiver bind address");
        System.Windows.Automation.AutomationProperties.SetName(port, "Receiver TLS port");
        page.Children.Add(Label("Physical display assignments")); page.Children.Add(screens); page.Children.Add(Action("Refresh physical displays", Refresh));
        page.Children.Add(role); page.Children.Add(consent);
        page.Children.Add(Action(source == null ? "Authorize selected physical displays and role" : "Open selected timer outputs", () => {
            if (consent.IsChecked != true) throw new InvalidOperationException("Identify the displays and confirm their routing first. The software cannot independently inspect OBS capture configuration.");
            foreach (TimerDisplayInfo screen in screens.SelectedItems) {
                outputs.Rearm(screen.Id);
                if (source == null) authorized[screen.Id] = (Guid.NewGuid(), role.SelectedIndex == 0);
                else outputs.Open(screen.Id, role.SelectedIndex == 0);
            }
        }));
        page.Children.Add(Action("Close all physical outputs", () => { outputs.Stop(); if (source == null) authorized.Clear(); }));
        if (source != null) {
            var visible = new CheckBox { Content = "Timer outputs visible (local and paired receiver)", IsChecked = source.Visible, Margin = new(0, 8, 0, 8) };
            visible.Checked += (_, _) => source.Visible = true; visible.Unchecked += (_, _) => source.Visible = false; page.Children.Add(visible);
        }
        page.Children.Add(Label("Offline device pairing — TLS with explicitly pinned peer certificates"));
        var fingerprint = new TextBox { Text = TimerIdentity.Id(identity), IsReadOnly = true, TextWrapping = TextWrapping.Wrap }; page.Children.Add(fingerprint);
        page.Children.Add(Action("Export this device public certificate", () => {
            var dialog = new Microsoft.Win32.SaveFileDialog { Filter = "Public certificate (*.cer)|*.cer", Title = "Export timer device certificate", FileName = source == null ? "podium-timer.cer" : "media-server-timer.cer" };
            if (dialog.ShowDialog(this) == true) File.WriteAllBytes(dialog.FileName, identity.Export(X509ContentType.Cert));
        }));
        page.Children.Add(Action("Pair trusted peer public certificate", () => {
            if (source == null && host != null) throw new InvalidOperationException("Stop the receiver listener before changing its trusted Media Server.");
            var dialog = new Microsoft.Win32.OpenFileDialog { Filter = "Public certificate (*.cer)|*.cer", Title = "Select trusted timer peer certificate" };
            if (dialog.ShowDialog(this) != true) return;
            if (X509Certificate2.GetCertContentType(dialog.FileName) != X509ContentType.Cert) throw new InvalidOperationException("Select a public CER certificate, not a private-key/PFX file.");
            using var certificate = X509CertificateLoader.LoadCertificateFromFile(dialog.FileName);
            peer = TimerIdentity.Id(certificate); peerLabel.Text = "Selected peer SHA-256: " + peer + ". Compare out-of-band before connecting.";
        })); page.Children.Add(peerLabel);
        page.Children.Add(Label("Agreed event/hall channel (required on both devices)")); page.Children.Add(channel);
        if (source != null) {
            page.Children.Add(Label("Podium endpoint")); page.Children.Add(endpoint);
            page.Children.Add(Action("Connect paired Podium", () => source.Connect(new Uri(endpoint.Text), identity, peer ?? throw new InvalidOperationException("Pair the Podium certificate first."), channel.Text.Trim())));
            page.Children.Add(Action("Disconnect Podium", source.Disconnect));
            page.Children.Add(Label("Receiver-reported physical displays (authorize roles on the Podium, then select targets here)")); page.Children.Add(remoteScreens);
            page.Children.Add(Action("Apply selected remote targets", () => source.Route(new Uri(endpoint.Text).AbsoluteUri, remoteScreens.SelectedItems.Cast<TimerDisplayInfo>())));
            page.Children.Add(Action("Clear remote targets", () => source.Route(new Uri(endpoint.Text).AbsoluteUri, [])));
        } else {
            page.Children.Add(Label("Bind IP (loopback by default; choose the Podium LAN IP explicitly for LAN use)")); page.Children.Add(bind);
            page.Children.Add(Label("TLS port")); page.Children.Add(port);
            page.Children.Add(Action("Start authenticated timer receiver", async () => {
                if (host != null) throw new InvalidOperationException("Stop the existing listener first.");
                if (peer == null || string.IsNullOrWhiteSpace(channel.Text)) throw new InvalidOperationException("Pair a Media Server certificate and enter the agreed channel.");
                replica = new(channel.Text.Trim(), peer); host = new();
                try {
                    await host.Start(IPAddress.Parse(bind.Text), int.Parse(port.Text), identity, peer, async frame => await Dispatcher.InvokeAsync(() => {
                        var accepted = replica.Apply(frame);
                        var errors = new List<string>();
                        if (accepted && replica.Read() is { } projection) {
                            var requested = frame.Routes ?? [];
                            outputs.KeepOnly(requested.Where(r => authorized.TryGetValue(r.DisplayId, out var grant) && grant.LogicalId == r.LogicalId && grant.Presenter == r.Presenter).Select(r => r.DisplayId).ToHashSet());
                            foreach (var target in requested) {
                                if (!authorized.TryGetValue(target.DisplayId, out var grant) || grant.LogicalId != target.LogicalId || grant.Presenter != target.Presenter) { errors.Add("Display or logical role is not authorized locally."); continue; }
                                try { outputs.Open(target.DisplayId, target.Presenter); } catch (InvalidOperationException e) { errors.Add(e.Message); }
                            }
                            outputs.Update(projection);
                        }
                        receiverStatus = !accepted ? "State rejected (scope, identity, session or outdated version)." : errors.Count > 0 ? string.Join("; ", errors) : "Authoritative state received; visual renderer updated. Physical visibility not verified.";
                        var inventory = PhysicalDisplays.Enumerate().Select(d => authorized.TryGetValue(d.Id, out var grant) ? d with { LogicalId = grant.LogicalId, Authorized = true, Presenter = grant.Presenter, Name = d.Name + (grant.Presenter ? " [presenter authorized]" : " [audience timer authorized]") } : d).ToArray();
                        return new TimerReceiverReport(frame.Version, accepted && errors.Count == 0, receiverStatus, inventory, outputs.Count, DateTimeOffset.UtcNow);
                    }), () => Dispatcher.Invoke(() => replica.BeginConnection()), () => Dispatcher.BeginInvoke(() => { replica.Disconnect(); receiverStatus = "Disconnected — showing only a stale estimate of the last state."; }), accessAllowed: () => !deviceTrust.Revoked(peer));
                    receiverStatus = "Listening with mutual TLS: " + string.Join(", ", host.Addresses);
                } catch { await host.DisposeAsync(); host = null; throw; }
            }));
            page.Children.Add(Action("Stop receiver connection", async () => { if (host != null) await host.DisposeAsync(); host = null; replica?.Disconnect(); receiverStatus = "Receiver stopped; cached estimate is stale."; }));
        }
        if (source == null) page.Children.Add(Action("Open device discovery and pairing", () => new AVSystem.Desktop.Views.DeviceSetupWindow().Show()));
        page.Children.Add(status); Refresh();
        poll.Tick += (_, _) => {
            if (source == null && replica?.Read() is { } projection) {
                outputs.Update(projection);
                var seconds = (int)Math.Ceiling(projection.Reading.Remaining.TotalSeconds);
                replicaPreview.Text = $"Receiver estimate: {seconds/60:00}:{seconds%60:00} — {projection.Reading.State} — {(projection.Stale ? "STALE / disconnected" : "synchronized state")} — {(projection.Visible ? "visible" : "hidden")} — version {projection.Version}";
            }
            status.Text = outputs.Status + "\n" + (source?.RemoteStatus ?? receiverStatus);
            if (source == null) channel.IsEnabled = bind.IsEnabled = port.IsEnabled = host == null;
            if (source != null && Uri.TryCreate(endpoint.Text, UriKind.Absolute, out var uri)) {
                var inventory = source.RemoteDisplays(uri.AbsoluteUri);
                var signature = string.Join("|", inventory.Select(d => d.Id + d.LogicalId + d.Authorized));
                if (signature != inventorySignature) { inventorySignature = signature; remoteScreens.ItemsSource = inventory; }
            }
        }; poll.Start();
        Closed += async (_, _) => { poll.Stop(); if (source == null) { if (host != null) await host.DisposeAsync(); outputs.Dispose(); } identity.Dispose(); };
    }
    private void Refresh() { screens.ItemsSource = PhysicalDisplays.Enumerate(); consent.IsChecked = false; }
    private static TextBlock Label(string text) => new() { Text = text, TextWrapping = TextWrapping.Wrap, Margin = new(0, 8, 0, 5), FontSize = 13 };
    private Button Action(string text, System.Action action) => Action(text, () => { action(); return Task.CompletedTask; });
    private Button Action(string text, Func<Task> action)
    {
        var button = new Button { Content = text, Margin = new(0, 5, 0, 5), Padding = new(10, 6, 10, 6), HorizontalAlignment = HorizontalAlignment.Left };
        System.Windows.Automation.AutomationProperties.SetName(button, text);
        button.Click += async (_, _) => { try { await action(); } catch (Exception e) { status.Text = e.Message; MessageBox.Show(this, e.Message, "Timer output not started", MessageBoxButton.OK, MessageBoxImage.Warning); } };
        return button;
    }
}
