using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Input;

namespace AVSystem.Desktop.ViewModels;

public sealed class ShellViewModel : INotifyPropertyChanged
{
    private string _currentPageTitle = "Overview";
    private string _currentPageDescription = "Select an event to begin preparing the local event package.";
    private string _currentPageKey = "overview";

    public ShellViewModel()
    {
        NavigateCommand = new RelayCommand(parameter => SelectPage(parameter?.ToString()));
        NavigationItems =
        [
            new("Overview", "overview", true), new("Events", "events"), new("Live Control", "live-control"),
            new("Agenda", "agenda"), new("Presentations", "presentations"), new("Devices", "devices"),
            new("Synchronization", "synchronization"), new("Readiness", "readiness"),
            new("Recovery", "recovery"), new("Audit Log", "audit")
        ];
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    public ObservableCollection<NavigationItem> NavigationItems { get; }
    public ICommand NavigateCommand { get; }
    public string CurrentPageTitle { get => _currentPageTitle; private set => SetField(ref _currentPageTitle, value); }
    public string CurrentPageDescription { get => _currentPageDescription; private set => SetField(ref _currentPageDescription, value); }
    public string CurrentPageKey { get => _currentPageKey; private set => SetField(ref _currentPageKey, value); }
    public string CurrentEventText => "No event selected";
    public string ConnectionText => "Offline-ready";
    public string SynchronizationText => "Not synchronized";

    private void SelectPage(string? key)
    {
        var item = NavigationItems.FirstOrDefault(x => x.Key == key);
        if (item is null) return;
        foreach (var navigationItem in NavigationItems)
            navigationItem.IsActive = navigationItem.Key == item.Key;
        CurrentPageKey = item.Key;
        CurrentPageTitle = item.Title;
        CurrentPageDescription = item.Key switch
        {
            "overview" => "Select an event to begin preparing the local event package.",
            "events" => "Search and open an event from the AV System API.",
            "live-control" => "Live control will be enabled after an event and hall setup are selected.",
            "agenda" => "The latest synchronized agenda will appear here.",
            "presentations" => "Presentation versions and local file availability will appear here.",
            "devices" => "Registered hall devices and their health will appear here.",
            "synchronization" => "Download progress, checksums, retries, and failures will appear here.",
            "readiness" => "The event readiness checklist will appear here.",
            "recovery" => "Recovery package export and restore will appear here.",
            "audit" => "Local audit events waiting for cloud submission will appear here.",
            _ => "This workspace is not available yet."
        };
    }

    private void SetField<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return;
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}

public sealed class NavigationItem(string title, string key, bool isActive = false) : INotifyPropertyChanged
{
    private bool _isActive = isActive;

    public event PropertyChangedEventHandler? PropertyChanged;
    public string Title { get; } = title;
    public string Key { get; } = key;
    public bool IsActive
    {
        get => _isActive;
        set
        {
            if (_isActive == value) return;
            _isActive = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsActive)));
        }
    }
}

public sealed class RelayCommand(Action<object?> execute) : ICommand
{
    public event EventHandler? CanExecuteChanged
    {
        add => CommandManager.RequerySuggested += value;
        remove => CommandManager.RequerySuggested -= value;
    }
    public bool CanExecute(object? parameter) => true;
    public void Execute(object? parameter) => execute(parameter);
}
