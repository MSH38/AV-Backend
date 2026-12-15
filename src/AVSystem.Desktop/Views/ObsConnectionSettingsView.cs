using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Threading;
using AVSystem.Desktop.ViewModels;
using AVSystem.Infrastructure.Obs;

namespace AVSystem.Desktop.Views;

public sealed class ObsConnectionSettingsView : StackPanel
{
    private readonly TextBox address = new(), port = new();
    private readonly PasswordBox password = new();
    private readonly CheckBox tls = new() { Content = "Use TLS (wss)" }, remember = new() { Content = "Remember password — Windows DPAPI, current user only" };
    private readonly TextBlock credential = EventsDesign.Text("", 11, 400, EventsDesign.Muted);
    private readonly TextBlock feedback = EventsDesign.Text("", 12);
    private readonly Button save, test, connect, disconnect;
    private readonly DispatcherTimer refresh = new() { Interval = TimeSpan.FromMilliseconds(200) };
    private readonly ObsConnectionController controller;
    private readonly ObsMonitor monitor;
    private bool revealFeedback;
    public ObsConnectionSettingsView(ObsConnectionController controller, ObsMonitor monitor)
    {
        this.controller = controller; this.monitor = monitor;
        address.Text = controller.Settings.ServerAddress; port.Text = controller.Settings.ServerPort.ToString(CultureInfo.InvariantCulture);
        tls.IsChecked = controller.Settings.UseTls; remember.IsChecked = controller.HasSavedPassword;
        feedback.TextWrapping = TextWrapping.Wrap; credential.TextWrapping = TextWrapping.Wrap;
        foreach (var input in new Control[] { address, port, password })
        { input.MinHeight = 36; input.Padding = new(10, 7, 10, 7); input.FontFamily = EventsDesign.Font(400); input.FontSize = 12; input.BorderBrush = EventsDesign.B(EventsDesign.Line); }
        AutomationProperties.SetName(address, "OBS server address"); AutomationProperties.SetName(port, "OBS server port");
        AutomationProperties.SetName(password, "OBS server password"); AutomationProperties.SetAutomationId(password, "ObsServerPassword");
        password.PasswordChar = '●';
        var form = new StackPanel { Margin = new(20) };
        void Field(string label, Control control)
        { form.Children.Add(EventsDesign.Gap(EventsDesign.Text(label, 12, 650), form.Children.Count == 0 ? 0 : 12)); form.Children.Add(EventsDesign.Gap(control, 5)); }
        Field("Server address", address); Field("Server port", port); Field("Server password", password);
        form.Children.Add(EventsDesign.Gap(credential, 7));
        form.Children.Add(EventsDesign.Gap(tls, 12)); form.Children.Add(EventsDesign.Gap(remember, 12));
        var actions = new WrapPanel { Margin = new(0, 16, 0, 0) };
        async Task Act(string action)
        {
            if (action != "disconnect" && !int.TryParse(port.Text, NumberStyles.None, CultureInfo.InvariantCulture, out _))
            { feedback.Text = "Enter a server port from 1 to 65535."; revealFeedback = true; return; }
            var settings = new ObsConnectionSettings(address.Text.Trim(), int.TryParse(port.Text, out var number) ? number : 4455, tls.IsChecked == true);
            // PasswordBox never exposes its value through a binding, data context, report or log.
            using var secure = password.SecurePassword;
            var entered = secure.Length == 0 ? null : password.Password;
            revealFeedback = false;
            var operation = controller.ExecuteAsync(action, settings, entered, remember.IsChecked == true);
            Update();
            await operation;
            if ((action == "connect" || action == "save" && remember.IsChecked == true) && !controller.Status.StartsWith("Invalid", StringComparison.Ordinal) && !controller.Status.StartsWith("Could not", StringComparison.Ordinal) && !controller.Status.StartsWith("Windows could not", StringComparison.Ordinal)) password.Clear();
            Update();
        }
        save = EventsDesign.Button("Save settings", () => Act("save"), "outline");
        test = EventsDesign.Button("Test Connection", () => Act("test"), "outline");
        connect = EventsDesign.Button("Connect", () => Act("connect"), "primary");
        disconnect = EventsDesign.Button("Disconnect", () => Act("disconnect"), "outline");
        foreach (var button in new[] { save, test, connect, disconnect }) { button.Margin = new(0, 0, 8, 8); actions.Children.Add(button); }
        form.Children.Add(actions); form.Children.Add(EventsDesign.Gap(feedback, 5));
        var hint = EventsDesign.Text("Host/IP only, for example 127.0.0.1. Default port: 4455. Leave password blank to reuse a saved credential. Uncheck Remember password and Save settings to remove it. Test Connection performs authentication and a version read only; it does not save. Connect saves your settings and starts read-only monitoring. No OBS production controls are sent.", 11, 400, EventsDesign.Muted);
        hint.TextWrapping = TextWrapping.Wrap; form.Children.Add(EventsDesign.Gap(hint, 12));
        Children.Add(EventsDesign.Panel("OBS Connection Settings", form));
        refresh.Tick += (_, _) => Update(); Loaded += (_, _) => { refresh.Start(); Update(); }; Unloaded += (_, _) => refresh.Stop();
    }

    private void Update()
    {
        if (!revealFeedback) feedback.Text = controller.Status;
        credential.Text = controller.HasSavedPassword ? "A DPAPI-protected password is saved for this Windows user. It is not displayed here." : "No saved password. Enter it manually above; it remains masked.";
        var busy = controller.IsBusy;
        save.IsEnabled = test.IsEnabled = !busy;
        connect.IsEnabled = !busy && !controller.IsMonitoring; disconnect.IsEnabled = !busy && controller.IsMonitoring;
        address.IsEnabled = port.IsEnabled = password.IsEnabled = tls.IsEnabled = remember.IsEnabled = !busy;
        if (!revealFeedback && controller.IsMonitoring && !monitor.Snapshot.Connected && !busy) feedback.Text = controller.Status + "\n" + monitor.Snapshot.Message;
    }
}
