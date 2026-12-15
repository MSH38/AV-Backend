using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Threading;
using AVSystem.Core.Timers;
using AVSystem.Desktop.ViewModels;

namespace AVSystem.Desktop.Views;

public sealed class TimerSourcesView : StackPanel
{
    public TimerSourcesView(TimerSourcesController controller)
    {
        var form = new StackPanel { Margin = new(20) };
        var status = EventsDesign.Text(controller.Status, 12); status.TextWrapping = TextWrapping.Wrap;
        var feedback = EventsDesign.Text("", 11, 400, EventsDesign.Muted); feedback.TextWrapping = TextWrapping.Wrap;
        var port = Input("Timer source port", controller.Port.ToString(CultureInfo.InvariantCulture));
        var presenter = Input("Presenter Browser Source URL", "", true);
        var audience = Input("Audience Browser Source URL", "", true);
        void Field(string label, UIElement value)
        { form.Children.Add(EventsDesign.Gap(EventsDesign.Text(label, 12, 650), 12)); form.Children.Add(value); }
        Field("Loopback port", port);
        var buttons = new WrapPanel { Margin = new(0, 12, 0, 0) };
        var start = EventsDesign.Button("Start timer sources", async () =>
        {
            if (!int.TryParse(port.Text, NumberStyles.None, CultureInfo.InvariantCulture, out var number) || number is < 1 or > 65535)
            { feedback.Text = "Enter a port from 1 to 65535."; return; }
            await controller.StartAsync(number);
        }, "primary");
        var stop = EventsDesign.Button("Stop timer sources", async () => { await controller.StopAsync(); }, "outline");
        start.Margin = new(0, 0, 10, 0); buttons.Children.Add(start); buttons.Children.Add(stop); form.Children.Add(buttons);
        form.Children.Add(EventsDesign.Gap(status, 12));
        Field("Presenter Browser Source URL", presenter);
        form.Children.Add(EventsDesign.Gap(EventsDesign.Button("Copy presenter URL", () => Copy(presenter.Text)), 8));
        Field("Audience Browser Source URL", audience);
        form.Children.Add(EventsDesign.Gap(EventsDesign.Button("Copy audience URL", () => Copy(audience.Text)), 8));
        Task Copy(string value)
        {
            if (value.Length == 0) { feedback.Text = "Start timer sources first."; return Task.CompletedTask; }
            try { Clipboard.SetText(value); feedback.Text = "Source URL copied. Paste into an OBS Browser Source; the scoped access key is not an OBS password."; }
            catch (ExternalException) { feedback.Text = "Clipboard is busy. Select and copy the URL manually."; }
            return Task.CompletedTask;
        }
        var hint = EventsDesign.Text("In OBS, add a Browser Source manually and paste the appropriate URL. Use the dimensions below. Presenter content is private: never route it to audience scenes, recordings or streams. URLs carry separate read-only access keys; do not share presenter URLs. No OBS sources or scenes are created or changed by AV System.", 11, 400, EventsDesign.Muted);
        hint.TextWrapping = TextWrapping.Wrap; form.Children.Add(EventsDesign.Gap(hint, 14));
        var profiles = new WrapPanel(); profiles.Children.Add(Appearance(true)); profiles.Children.Add(Appearance(false));
        form.Children.Add(EventsDesign.Gap(profiles, 16));
        var presenterDimensions = GuideText("");
        var audienceDimensions = GuideText("");
        AutomationProperties.SetAutomationId(presenterDimensions, "ObsGuidePresenterDimensions");
        AutomationProperties.SetAutomationId(audienceDimensions, "ObsGuideAudienceDimensions");
        form.Children.Add(EventsDesign.Gap(SetupGuide(controller, presenterDimensions, audienceDimensions), 12));
        form.Children.Add(EventsDesign.Gap(feedback, 8));
        Children.Add(EventsDesign.Panel("OBS Timer Sources", form));
        var refresh = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        refresh.Tick += (_, _) => Update(); Loaded += (_, _) => { Update(); refresh.Start(); }; Unloaded += (_, _) => refresh.Stop();
        void Update()
        {
            if (status.Text != controller.Status) status.Text = controller.Status;
            if (presenter.Text != controller.PresenterUrl) presenter.Text = controller.PresenterUrl;
            if (audience.Text != controller.AudienceUrl) audience.Text = controller.AudienceUrl;
            start.IsEnabled = !controller.Busy && !controller.Running;
            stop.IsEnabled = !controller.Busy && controller.Running;
            port.IsEnabled = !controller.Busy && !controller.Running;
            UpdateDimensions(presenterDimensions, "Presenter", controller.Content.Appearance(true));
            UpdateDimensions(audienceDimensions, "Audience", controller.Content.Appearance(false));
        }

        static void UpdateDimensions(TextBlock text, string role, TimerBrowserAppearance appearance)
        {
            var value = $"{role} dimensions: Width {appearance.Width} px × Height {appearance.Height} px (applied source settings).";
            if (text.Text != value) text.Text = value;
        }

        FrameworkElement Appearance(bool isPresenter)
        {
            var label = isPresenter ? "Presenter" : "Audience";
            var current = controller.Content.Appearance(isPresenter);
            var panel = new StackPanel { Width = 285, Margin = new(0, 0, 18, 12) };
            panel.Children.Add(EventsDesign.Text(label + " appearance", 13, 700));
            TextBox Setting(string name, string initial)
            {
                panel.Children.Add(EventsDesign.Gap(EventsDesign.Text(name, 11, 500), 8));
                var field = Input(label + " " + name, initial); panel.Children.Add(field); return field;
            }
            var width = Setting("Width", current.Width.ToString()); var height = Setting("Height", current.Height.ToString());
            var size = Setting("Font size", current.FontSize.ToString());
            var digits = Setting("Digits color", current.Digits); var background = Setting("Background color", current.Background);
            var font = new ComboBox { ItemsSource = new[] { "Manrope", "monospace", "sans-serif" }, SelectedItem = current.Font };
            EventsDesign.StyleCombo(font); AutomationProperties.SetName(font, label + " font"); panel.Children.Add(EventsDesign.Gap(font, 10));
            var transparent = new CheckBox { Content = "Transparent background", IsChecked = current.Transparent, Margin = new(0, 10, 0, 0) };
            AutomationProperties.SetName(transparent, label + " transparent background");
            panel.Children.Add(transparent);
            var warning = isPresenter ? Setting("Warning color", current.Warning) : null;
            var critical = isPresenter ? Setting("Critical color", current.Critical) : null;
            panel.Children.Add(EventsDesign.Gap(EventsDesign.Button("Apply " + label.ToLowerInvariant() + " appearance", () =>
            {
                try
                {
                    var appearance = new TimerBrowserAppearance(int.Parse(width.Text, CultureInfo.InvariantCulture), int.Parse(height.Text, CultureInfo.InvariantCulture),
                        int.Parse(size.Text, CultureInfo.InvariantCulture), (string)font.SelectedItem, digits.Text, background.Text, transparent.IsChecked == true,
                        warning?.Text ?? "#FFFFFF", critical?.Text ?? "#FFFFFF");
                    controller.Content.Configure(isPresenter, appearance);
                    feedback.Text = label + " appearance applied for this AV session. Set matching Browser Source dimensions in OBS manually.";
                }
                catch (Exception error) when (error is ArgumentException or FormatException or OverflowException)
                { feedback.Text = "Use width 160–3840, height 80–2160, font size 16–600 and six-digit #RRGGBB colors."; }
                return Task.CompletedTask;
            }, "outline"), 12));
            return panel;
        }
    }

    private static TextBlock GuideText(string value)
    {
        var text = EventsDesign.Text(value, 12);
        text.TextWrapping = TextWrapping.Wrap;
        text.Margin = new(0, 6, 0, 0);
        return text;
    }

    private static Expander GuideSection(string title, UIElement content)
    {
        var section = new Expander {
            Header = GuideText(title), Content = content,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            FontFamily = EventsDesign.Font(500), FontSize = 12,
            Foreground = EventsDesign.B(EventsDesign.Fg), Background = EventsDesign.B(EventsDesign.Background),
            BorderBrush = EventsDesign.B(EventsDesign.Line), BorderThickness = new(1), Padding = new(12)
        };
        AutomationProperties.SetName(section, title);
        return section;
    }

    private static Expander SetupGuide(TimerSourcesController controller, TextBlock presenterDimensions, TextBlock audienceDimensions)
    {
        var body = new StackPanel { Margin = new(4, 8, 4, 4) };
        var steps = new[] {
            "Copy the Presenter or Audience Browser Source URL from AV System.",
            "Open OBS Studio.",
            "Select the desired scene.",
            "In the Sources panel, click + and select Browser.",
            "Select Create New and enter a recognizable source name.",
            "Ensure Local File is unchecked.",
            "Paste the copied URL into the URL field.",
            "Set Width and Height to the recommended dimensions below for that source. Apply appearance changes in AV System first.",
            "Leave Shutdown source when not visible unchecked (recommended).",
            "Leave Refresh browser when scene becomes active unchecked (recommended).",
            "Click OK.",
            "Position and resize the timer inside OBS.",
            "Keep the timer source above the presentation source in the Sources list.",
            "Start the timer from Timers & Cues in AV System."
        };
        for (var i = 0; i < steps.Length; i++)
        {
            var row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new(30) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new(1, GridUnitType.Star) });
            row.Children.Add(GuideText($"{i + 1}."));
            var instruction = GuideText(steps[i]); Grid.SetColumn(instruction, 1); row.Children.Add(instruction);
            body.Children.Add(row);
        }
        body.Children.Add(EventsDesign.Gap(EventsDesign.Text("Recommended configuration", 12, 700), 16));
        body.Children.Add(GuideText("Source type: Browser"));
        body.Children.Add(GuideText("Presenter source name: Technite Presenter Timer"));
        body.Children.Add(GuideText("Audience source name: Technite Audience Timer"));
        body.Children.Add(presenterDimensions); body.Children.Add(audienceDimensions);
        body.Children.Add(GuideText("Local File: Disabled\nShutdown source when not visible: Disabled\nRefresh browser when scene becomes active: Disabled"));
        body.Children.Add(EventsDesign.Gap(EventsDesign.Text("Important notes", 12, 700), 16));
        foreach (var note in new[] {
            "Presenter Timer includes warnings and flashing. Audience Timer shows clean countdown digits without presenter-only cues.",
            "Configure each Browser Source once while its URL remains valid. Reuse it across scenes with Add Existing.",
            "The timer works without internet connectivity. AV System must be running with timer sources started.",
            "AV System controls the countdown. OBS controls positioning, scaling, visibility and production outputs.",
            "Never place presenter-only sources in audience production scenes, recordings or streams.",
            "Scoped Browser Source URLs contain access keys. Do not share them publicly."
        }) body.Children.Add(GuideText("• " + note));
        var troubleshooting = new StackPanel { Margin = new(4, 8, 4, 4) };
        foreach (var advice in new[] {
            "Timer not appearing: check the source visibility eye, the selected scene and whether the timer output is enabled in AV System.",
            "Incorrect source URL: copy the correct role's complete URL again from AV System, including its access-key fragment. Keep Local File unchecked.",
            "Timer content service unavailable: open OBS & Outputs and Start timer sources. Check its status and use the same port as the configured URL.",
            "Incorrect source dimensions: match OBS Width and Height to the applied dimensions above; use OBS transforms for positioning and scaling.",
            "Timer hidden behind another source: move the Browser Source above the presentation in the Sources list.",
            "Stale presenter or hidden audience: restore AV System and its timer content service. These are deliberate safeguards when fresh authoritative state is unavailable.",
            "Browser Source refresh: after correcting the connection or URL, use Refresh cache of current page in OBS Browser Source properties if needed.",
            "AV System not running: open AV System and start timer sources. OBS does not run a separate countdown."
        }) troubleshooting.Children.Add(GuideText(advice));
        var help = GuideSection("Troubleshooting", troubleshooting);
        help.IsExpanded = controller.SetupTroubleshootingExpanded;
        help.Expanded += (_, e) => { if (e.Source == help) controller.SetupTroubleshootingExpanded = true; };
        help.Collapsed += (_, e) => { if (e.Source == help) controller.SetupTroubleshootingExpanded = false; };
        body.Children.Add(EventsDesign.Gap(help, 14));
        var guide = GuideSection("How to Add the Timer to OBS", body);
        guide.IsExpanded = controller.SetupGuideExpanded;
        guide.Expanded += (_, e) => { if (e.Source == guide) controller.SetupGuideExpanded = true; };
        guide.Collapsed += (_, e) => { if (e.Source == guide) controller.SetupGuideExpanded = false; };
        return guide;
    }

    private static TextBox Input(string name, string value, bool readOnly = false)
    {
        var field = new TextBox { Text = value, IsReadOnly = readOnly, MinHeight = 34, Padding = new(8, 6, 8, 6),
            FontFamily = EventsDesign.Font(400), FontSize = 12, BorderBrush = EventsDesign.B(EventsDesign.Line),
            TextWrapping = readOnly ? TextWrapping.Wrap : TextWrapping.NoWrap };
        AutomationProperties.SetName(field, name); return field;
    }
}
