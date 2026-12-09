using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Navigation;
using System.Windows.Shapes;

namespace AVSystem.Desktop;

/// <summary>
/// Interaction logic for MainWindow.xaml
/// </summary>
public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        // Fit the initial window within the desktop work area, including at high DPI.
        var available = SystemParameters.WorkArea;
        MinWidth = Math.Min(MinWidth, available.Width * .9);
        MinHeight = Math.Min(MinHeight, available.Height * .9);
        Width = Math.Min(Width, available.Width * .9);
        Height = Math.Min(Height, available.Height * .9);
        var services = new AVSystem.Infrastructure.AvOperator.UnavailableAvOperatorServices();
        var eventsTestBuild = false;
#if STATIC_EVENTS_TEST_BUILD
        eventsTestBuild = true;
#endif
        var catalog = AVSystem.Core.Events.EventCatalogTestMode.IsEnabled(eventsTestBuild,
            Environment.GetEnvironmentVariable("TECHNITE_EVENTS_PROVIDER"))
            ? new AVSystem.Core.Events.EventCatalogWorkspace(new AVSystem.Infrastructure.Events.StaticEventCatalogProvider()) : null;
        DataContext = new AVSystem.Desktop.ViewModels.ShellViewModel(
            new AVSystem.Desktop.ViewModels.AvOperatorViewModel(services), catalog);
    }
}
