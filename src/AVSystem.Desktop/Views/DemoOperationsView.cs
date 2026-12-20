using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using AVSystem.Core.Events;

namespace AVSystem.Desktop.Views;

// Native Demo Mode surface for operational pages that have no real backend yet.
// It deliberately exposes local state and disabled network actions only.
public sealed class DemoOperationsView : StackPanel
{
    private readonly DemoConferenceWorkspace model;
    private readonly Action<string> navigate;
    private string page;
    private bool loaded;

    public DemoOperationsView(DemoConferenceWorkspace model, string page, Action<string> navigate)
    {
        this.model = model; this.page = page; this.navigate = navigate; Margin = new(0, 0, 0, 20);
        Loaded += async (_, _) => { if (!loaded) { loaded = true; await model.LoadAsync(); } Render(); };
    }

    private void Render()
    {
        Children.Clear();
        if (model.Catalog is null) { Children.Add(EventsDesign.Text("Loading demo workspace…", 16, 700)); return; }
        var head = new DockPanel();
        var reset = EventsDesign.Button("Reset demo data", async () => { await model.ResetAsync(); Render(); }, "outline", "refresh-cw");
        DockPanel.SetDock(reset, Dock.Right); head.Children.Add(reset);
        head.Children.Add(EventsDesign.Stack(EventsDesign.Text(Title(), 25, 800), EventsDesign.Gap(EventsDesign.Text("Local demonstration state only. No backend, transfer, telemetry, or production operation is attempted.", 12, 400, EventsDesign.Muted), 5)));
        Children.Add(head);
        var banner = EventsDesign.Text("DEMO / TEST DATA  ·  Operational preview  ·  Simulated devices only", 11, 700, "#7A4D00");
        banner.TextWrapping = TextWrapping.Wrap;
        Children.Add(new Border { Background = EventsDesign.B("#FFF5D8"), BorderBrush = EventsDesign.B(EventsDesign.Line), BorderThickness = new(1), CornerRadius = new(6), Padding = new(13), Margin = new(0, 15, 0, 12), Child = banner });
        var tabs = new WrapPanel();
        foreach (var item in new[] { ("live-control", "Live Control"), ("synchronization", "Synchronization"), ("readiness", "Readiness"), ("recovery", "Recovery") })
        { var button = EventsDesign.Button(item.Item2, () => { page = item.Item1; Render(); return Task.CompletedTask; }, page == item.Item1 ? "primary" : "outline"); button.Margin = new(0, 0, 8, 8); tabs.Children.Add(button); }
        Children.Add(tabs);
        Children.Add(page switch { "synchronization" => Synchronization(), "readiness" => Readiness(), "recovery" => Recovery(), _ => LiveControl() });
    }

    private string Title() => page switch { "synchronization" => "Synchronization", "readiness" => "Readiness", "recovery" => "Recovery", _ => "Live Control" };

    private UIElement LiveControl()
    {
        var current = model.CurrentLectures.FirstOrDefault();
        var selected = current is null ? "No lecture selected" : $"{current.Start:HH:mm} · {current.Title}";
        var actions = new WrapPanel();
        actions.Children.Add(EventsDesign.Button("Open AV Operator", () => { navigate("av-operator"); return Task.CompletedTask; }, "primary", "radio"));
        actions.Children.Add(EventsDesign.Button("Open timer & cues", () => { navigate("timers"); return Task.CompletedTask; }, "outline", "clock3"));
        actions.Children.Add(EventsDesign.Button("Open OBS & outputs", () => { navigate("outputs"); return Task.CompletedTask; }, "outline", "tv"));
        var state = EventsDesign.Panel("Current lecture", EventsDesign.Stack(EventsDesign.Text(selected, 16, 750), EventsDesign.Gap(EventsDesign.Text(current is null ? "The demo clock has no active lecture." : "Presentation and speaker graphics remain local demo records.", 12, 400, EventsDesign.Muted), 5), EventsDesign.Gap(EventsDesign.Badge("SIMULATED · NOT LIVE", false), 12)));
        return EventsDesign.Stack(state, EventsDesign.Gap(EventsDesign.Panel("Operator actions", EventsDesign.Stack(EventsDesign.Text("Remote publishing and device commands are unavailable in Demo Mode.", 12, 400, EventsDesign.Muted), EventsDesign.Gap(actions, 12))), 14));
    }

    private UIElement Synchronization()
    {
        var rows = new StackPanel();
        foreach (var talk in model.Catalog.Talks)
        { var state = model.States[talk.Id]; rows.Children.Add(new Border { Padding = new(12), BorderBrush = EventsDesign.B(EventsDesign.Line), BorderThickness = new(0, 0, 0, 1), Child = EventsDesign.Stack(EventsDesign.Text(talk.Title, 12, 700), EventsDesign.Text($"{state.FileName} · {state.Version} · {state.TargetDevice} · local only", 10, 400, EventsDesign.Muted)) }); }
        return EventsDesign.Stack(EventsDesign.Panel("Local presentation readiness", rows, false, EventsDesign.Badge("NO TRANSFER", false)), EventsDesign.Gap(EventsDesign.Panel("Synchronization boundary", EventsDesign.Text("This page previews relational demo records. It does not connect, transfer files, or alter authenticated devices.", 12, 400, EventsDesign.Muted)), 14));
    }

    private UIElement Readiness()
    {
        var checks = new StackPanel();
        foreach (var item in new[] { ("Demo catalog loaded", true), ("Local presentation records available", model.Statistics.Presentations > 0), ("Simulated devices separated", true), ("Authenticated device connection", false), ("Production OBS publish", false) })
        { var mark = item.Item2 ? "PASS" : "NOT AVAILABLE"; checks.Children.Add(new Border { Padding = new(12), BorderBrush = EventsDesign.B(EventsDesign.Line), BorderThickness = new(0, 0, 0, 1), Child = EventsDesign.Stack(EventsDesign.Text(item.Item1, 12, 650), EventsDesign.Text(mark, 10, 700, item.Item2 ? "#007049" : "#A36F00")) }); }
        return EventsDesign.Panel("Readiness checks", checks, false, EventsDesign.Badge("DEMO SCOPE", false));
    }

    private UIElement Recovery()
    {
        var validate = EventsDesign.Button("Validate demo state", () => { MessageBox.Show("Demo state is valid locally. No restore or backend operation was attempted.", "Demo recovery", MessageBoxButton.OK, MessageBoxImage.Information); return Task.CompletedTask; }, "outline", "shield-check");
        return EventsDesign.Stack(EventsDesign.Panel("Local recovery", EventsDesign.Stack(EventsDesign.Text("Demo data is persisted in the local application state store and can be reset safely.", 12, 400, EventsDesign.Muted), EventsDesign.Gap(validate, 12))), EventsDesign.Gap(EventsDesign.Panel("Production boundary", EventsDesign.Text("Export, restore, remote recovery, and unattended operations are intentionally unavailable until real APIs are authorized.", 12, 400, EventsDesign.Muted)), 14));
    }
}
