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
        var services = new AVSystem.Infrastructure.AvOperator.UnavailableAvOperatorServices();
        DataContext = new AVSystem.Desktop.ViewModels.ShellViewModel(
            new AVSystem.Desktop.ViewModels.AvOperatorViewModel(services));
    }
}
