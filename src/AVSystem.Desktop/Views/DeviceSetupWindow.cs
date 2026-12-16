using System.Windows;
using System.Windows.Controls;
using AVSystem.Desktop.ViewModels;
using AVSystem.Infrastructure.Devices;

namespace AVSystem.Desktop.Views;

public sealed class DeviceSetupWindow : Window
{
    private readonly DevicesController devices = new(DeviceRole.Podium);
    public DeviceSetupWindow()
    {
        Title = "Technite Podium — Devices (no timer authority)"; Width = 1050; Height = 850; MinWidth = 650; MinHeight = 480;
        Background = EventsDesign.B("#F5F7F9");
        var page = new StackPanel { Margin = new(22) };
        page.Children.Add(EventsDesign.Button("Open visual timer receiver", () => { new Timers.TimerOutputSetup().Show(); return Task.CompletedTask; }, "outline"));
        page.Children.Add(new DevicesView(devices));
        Content = new ScrollViewer { Content = page, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        Closed += (_, _) => devices.Dispose();
    }
}
