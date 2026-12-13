using System.Configuration;
using System.Data;
using System.Windows;

namespace AVSystem.Desktop;

/// <summary>
/// Interaction logic for App.xaml
/// </summary>
public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        ShutdownMode = ShutdownMode.OnMainWindowClose;
        MainWindow = e.Args.Contains("--timer-receiver", StringComparer.Ordinal)
            ? new AVSystem.Desktop.Timers.TimerOutputSetup() : new AVSystem.Desktop.MainWindow();
        MainWindow.Show();
    }
}

