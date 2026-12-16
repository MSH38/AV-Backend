using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Threading;
using AVSystem.Desktop.ViewModels;
using AVSystem.Infrastructure.Devices;

namespace AVSystem.Desktop.Views;

public sealed class ScreenSharingView : StackPanel
{
    public ScreenSharingView(DevicesController controller)
    {
        var form = new StackPanel { Margin = new(20) }; Children.Add(EventsDesign.Panel("Local screen-viewing permission — separate from pairing", form));
        var peers = new ListBox { Height = 90, DisplayMemberPath = "Device.Name" }; AutomationProperties.SetName(peers, "Screen viewing Media Server");
        form.Children.Add(EventsDesign.Text("Select the paired Media Server that may view the explicitly selected physical monitors. Permission lasts only this application session.", 12)); form.Children.Add(peers);
        var monitors = new ListBox { Height = 140, DisplayMemberPath = "Name", SelectionMode = SelectionMode.Multiple }; AutomationProperties.SetName(monitors, "Share physical monitors"); form.Children.Add(monitors);
        var consent = new CheckBox { Content = "I explicitly authorize this Media Server to view ONLY the selected monitors. They may contain private windows.", Margin = new(0, 10, 0, 8) }; AutomationProperties.SetName(consent, "Confirm screen viewing permission");
        var controlConsent = new CheckBox { Content = "Separately authorize remote mouse/keyboard control on ONLY these monitors (view-only remains the default).", Margin = new(0, 4, 0, 8) }; AutomationProperties.SetName(controlConsent, "Confirm remote control permission");
        peers.SelectionChanged += (_, _) => consent.IsChecked = false; monitors.SelectionChanged += (_, _) => consent.IsChecked = false;
        TextBox Field(string label, string value) { form.Children.Add(EventsDesign.Gap(EventsDesign.Text(label, 11), 8)); var box = new TextBox { Text = value }; AutomationProperties.SetName(box, label); form.Children.Add(box); return box; }
        var port = Field("Screen TLS port", "7447"); var width = Field("Share max width", "1280"); var fps = Field("Share FPS limit", "5"); var quality = Field("Share JPEG quality limit", "70");
        form.Children.Add(consent); form.Children.Add(controlConsent); var feedback = EventsDesign.Text("No permission is granted automatically. No frames are captured or input accepted until separately authorized.", 11); feedback.TextWrapping = TextWrapping.Wrap;
        form.Children.Add(EventsDesign.Button("Refresh share monitors", () => { monitors.ItemsSource = AVSystem.Desktop.Devices.PhysicalScreenCapture.Monitors(); consent.IsChecked = false; return Task.CompletedTask; }, "outline"));
        form.Children.Add(EventsDesign.Gap(EventsDesign.Button("Allow screen viewing", async () => {
            try
            {
                if (consent.IsChecked != true || peers.SelectedItem is not TrustedDevice peer || monitors.SelectedItems.Count == 0) throw new InvalidOperationException("Select a paired Media Server, physical monitor(s), and explicitly confirm viewing permission.");
                if (!int.TryParse(port.Text, out var p) || !int.TryParse(width.Text, out var w) || !int.TryParse(fps.Text, out var f) || !int.TryParse(quality.Text, out var q)) throw new ArgumentException("Use whole-number stream settings.");
                await controller.AllowScreenSharingAsync(peer.Device.Id, monitors.SelectedItems.Cast<ScreenMonitor>().ToArray(), new(w, f, q), p);
                var controlGranted = controlConsent.IsChecked == true;
                if (controlGranted) await controller.AllowRemoteControlAsync(peer.Device.Id, monitors.SelectedItems.Cast<ScreenMonitor>().Select(m => m.Id).ToArray());
                consent.IsChecked = controlConsent.IsChecked = false; feedback.Text = controlGranted ? "Viewing and control permission granted." : "Viewing permission granted; remote control remains OFF.";
            }
            catch (Exception error) when (error is ArgumentException or InvalidOperationException or System.IO.IOException or UnauthorizedAccessException) { feedback.Text = "Screen permission was not enabled: " + error.Message; }
        }, "primary"), 10));
        form.Children.Add(EventsDesign.Gap(EventsDesign.Button("Cancel remote control and release all input", () => { controller.StopRemoteControl(); feedback.Text = "Remote control cancelled locally; all held keys and buttons released."; return Task.CompletedTask; }, "outline"), 10));
        form.Children.Add(EventsDesign.Gap(feedback, 8));
        var state = EventsDesign.Text(controller.ScreenStatus, 12); state.TextWrapping = TextWrapping.Wrap; AutomationProperties.SetAutomationId(state, "PodiumScreenShareStatus"); form.Children.Add(state);
        var guide = EventsDesign.Text("1. Start Podium device management and pair securely first. Pairing does not grant screen access.\n2. Select the intended paired Media Server and refresh/select actual physical monitors. No Windows display number is assumed to be audience or presenter.\n3. Set a separate unused TLS port, width, FPS and quality limits; confirm and Allow. Defaults favor low-cost LAN viewing (1280 wide, 5 FPS, JPEG 70). Maximum output is 1920 × 1080, 15 FPS. No firewall rules are changed.\n4. On Media Server Devices, select this Podium and Open remote screen view. Refresh permitted monitors, choose one, then Start. Multiple Podiums can be viewed independently.\n5. This Podium can terminate immediately using the pinned button or the local emergency hotkey shown above, even while another app is foreground. Permission is not saved across restart or device revocation. A changed monitor needs new local approval; no silent fallback occurs.\n6. Temporary network loss recovers while trust and local permission remain valid. The viewer clears disconnected frames and marks stale frames. Fullscreen operates only on the Media Server's viewer. No Windows session, locking, PowerPoint automation, OBS mutations, remote input or file transfer is used. Protected content/GPU overlays may appear black. Do not authorize private screens unintentionally.", 11); guide.TextWrapping = TextWrapping.Wrap;
        form.Children.Add(new Expander { Header = "Screen viewing setup guide", Content = guide, Margin = new(0, 10, 0, 0) });
        string key = ""; var refresh = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        refresh.Tick += (_, _) => {
            state.Text = controller.ScreenStatus + "\n" + controller.ControlStatus;
            var available = (controller.Registry?.Snapshot() ?? []).Where(d => !d.Revoked && d.Device.Role == DeviceRole.MediaServer).ToArray();
            var next = string.Join("|", available.Select(p => p.Device.Id + p.Device.Name));
            if (next != key) { key = next; var id = (peers.SelectedItem as TrustedDevice)?.Device.Id; peers.ItemsSource = available; peers.SelectedItem = available.SingleOrDefault(p => p.Device.Id == id); }
        };
        Loaded += (_, _) => refresh.Start(); Unloaded += (_, _) => refresh.Stop();
    }
}
