using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Input;

namespace AVSystem.Desktop.ViewModels;

public sealed class ShellViewModel : INotifyPropertyChanged
{
    private const string LayoutDashboardIcon = "M4,3 H9 A1,1 0 0 1 10,4 V11 H3 V4 A1,1 0 0 1 4,3 Z M15,3 H20 A1,1 0 0 1 21,4 V8 A1,1 0 0 1 20,9 H14 V4 A1,1 0 0 1 15,3 Z M15,12 H20 A1,1 0 0 1 21,13 V20 A1,1 0 0 1 20,21 H14 V13 A1,1 0 0 1 15,12 Z M4,16 H9 A1,1 0 0 1 10,17 V20 A1,1 0 0 1 9,21 H3 V17 A1,1 0 0 1 4,16 Z";
    private const string CalendarDaysIcon = "M8,2 V6 M16,2 V6 M5,4 H19 A2,2 0 0 1 21,6 V20 A2,2 0 0 1 19,22 H5 A2,2 0 0 1 3,20 V6 A2,2 0 0 1 5,4 Z M3,10 H21 M8,14 H8.01 M12,14 H12.01 M16,14 H16.01 M8,18 H8.01 M12,18 H12.01 M16,18 H16.01";
    private const string RadioIcon = "M16.247,7.761 A6,6 0 0 1 16.247,16.239 M19.075,4.933 A10,10 0 0 1 19.075,19.067 M4.925,19.067 A10,10 0 0 1 4.925,4.933 M7.753,16.239 A6,6 0 0 1 7.753,7.761 M10,12 A2,2 0 1 0 14,12 A2,2 0 1 0 10,12";
    private const string ListOrderedIcon = "M11,5 H21 M11,12 H21 M11,19 H21 M4,4 H5 V9 M4,9 H6 M6.5,20 H3.4 C3.4,19 6,18.075 6,16.5 A1.5,1.5 0 0 0 3.4,15.48";
    private const string FilesIcon = "M15,2 H11 A2,2 0 0 0 9,4 V15 A2,2 0 0 0 11,17 H19 A2,2 0 0 0 21,15 V8 M16.706,2.706 A2.4,2.4 0 0 0 15,2 V7 A1,1 0 0 0 16,8 H21 A2.4,2.4 0 0 0 20.294,6.294 Z M5,7 A2,2 0 0 0 3,9 V20 A2,2 0 0 0 5,22 H13 A2,2 0 0 0 14.732,21";
    private const string UsersIcon = "M16,21 V19 A4,4 0 0 0 12,15 H6 A4,4 0 0 0 2,19 V21 M16,3.128 A4,4 0 0 1 16,10.872 M22,21 V19 A4,4 0 0 0 19,15.13 M13,7 A4,4 0 1 1 5,7 A4,4 0 0 1 13,7 Z";
    private const string MonitorIcon = "M4,3 H20 A2,2 0 0 1 22,5 V17 A2,2 0 0 1 20,19 H4 A2,2 0 0 1 2,17 V5 A2,2 0 0 1 4,3 Z M8,21 H16 M12,19 V21";
    private const string RefreshCwIcon = "M3,12 A9,9 0 0 1 12,3 A9.75,9.75 0 0 1 18.74,5.74 L21,8 M21,3 V8 H16 M21,12 A9,9 0 0 1 12,21 A9.75,9.75 0 0 1 5.26,18.26 L3,16 M8,16 H3 V21";
    private const string ShieldCheckIcon = "M20,13 C20,18 16.5,20.5 12.34,21.95 A1,1 0 0 1 11.67,21.94 C7.5,20.5 4,18 4,13 V6 A1,1 0 0 1 5,5 C7,5 9.5,3.8 11.24,2.28 A1.17,1.17 0 0 1 12.76,2.28 C14.51,3.81 17,5 19,5 A1,1 0 0 1 20,6 Z M9,12 L11,14 L15,10";
    private const string TvIcon = "M7,2 L12,7 L17,2 M4,7 H20 A2,2 0 0 1 22,9 V20 A2,2 0 0 1 20,22 H4 A2,2 0 0 1 2,20 V9 A2,2 0 0 1 4,7 Z";
    private const string TimerIcon = "M10,2 H14 M12,14 L15,11 M12,6 A8,8 0 1 1 12,22 A8,8 0 0 1 12,6 Z";
    private const string ArchiveRestoreIcon = "M3,3 H21 A1,1 0 0 1 22,4 V7 A1,1 0 0 1 21,8 H3 A1,1 0 0 1 2,7 V4 A1,1 0 0 1 3,3 Z M4,8 V19 A2,2 0 0 0 6,21 H8 M20,8 V19 A2,2 0 0 1 18,21 H16 M9,15 L12,12 L15,15 M12,12 V21";
    private const string ScrollTextIcon = "M15,12 H10 M15,8 H10 M19,17 V5 A2,2 0 0 0 17,3 H4 M8,21 H20 A2,2 0 0 0 22,19 V18 A1,1 0 0 0 21,17 H11 A1,1 0 0 0 10,18 V19 A2,2 0 1 1 6,19 V5 A2,2 0 1 0 2,5 V7 A1,1 0 0 0 3,8 H6";
    private const string UserCogIcon = "M10,15 H6 A4,4 0 0 0 2,19 V21 M14.305,16.53 L15.228,16.148 M15.228,13.852 L14.305,13.47 M16.852,12.228 L16.469,11.305 M16.852,17.772 L16.469,18.696 M19.148,12.228 L19.531,11.305 M19.53,18.696 L19.148,17.772 M20.772,13.852 L21.696,13.469 M20.772,16.148 L21.696,16.531 M21,15 A3,3 0 1 1 15,15 A3,3 0 0 1 21,15 Z M13,7 A4,4 0 1 1 5,7 A4,4 0 0 1 13,7 Z";
    private const string SettingsIcon = "M9.671,4.136 A2.34,2.34 0 0 1 14.33,4.136 A2.34,2.34 0 0 0 17.649,6.051 A2.34,2.34 0 0 1 19.979,10.084 A2.34,2.34 0 0 0 19.979,13.915 A2.34,2.34 0 0 1 17.649,17.948 A2.34,2.34 0 0 0 14.33,19.863 A2.34,2.34 0 0 1 9.671,19.863 A2.34,2.34 0 0 0 6.351,17.948 A2.34,2.34 0 0 1 4.021,13.915 A2.34,2.34 0 0 0 4.021,10.084 A2.34,2.34 0 0 1 6.351,6.051 A2.34,2.34 0 0 0 9.671,4.136 M15,12 A3,3 0 1 1 9,12 A3,3 0 0 1 15,12 Z";

    private string _currentPageTitle = "Overview";
    private string _currentPageDescription = "Your live event, devices, and operations — at a glance.";
    private string _currentPageKey = "overview";

    public ShellViewModel(AvOperatorViewModel avOperator, AVSystem.Core.Events.EventCatalogWorkspace? events = null, AVSystem.Core.Events.DemoConferenceWorkspace? demo = null, AVSystem.Core.Demo.DemoAdministrationWorkspace? administration = null)
    {
        Devices = new DevicesController();
        if (System.Windows.Application.Current is { } deviceApp) deviceApp.Exit += (_, _) => Devices.Dispose();
        AvOperator = avOperator;
        Events = events;
        Demo = demo;
        Administration = administration;
        Timers = new AVSystem.Core.Timers.TimerWorkspace(events);
        TimerAudio = new TimerAudioController(Timers.Timer);
        TimerOutputs = new AVSystem.Desktop.Timers.TimerOutputController(Timers, peer => Devices.Registry == null || Devices.Registry.Revoked(peer));
        TimerSources = new TimerSourcesController(Timers, TimerOutputs);
        if (System.Windows.Application.Current is { } app) app.Exit += (_, _) => TimerAudio.Dispose();
        if (System.Windows.Application.Current is { } outputApp) outputApp.Exit += (_, _) => TimerOutputs.Dispose();
        if (System.Windows.Application.Current is { } sourceApp) sourceApp.Exit += (_, _) => TimerSources.Dispose();
        if (events != null) events.PropertyChanged += (_, e) => {
            if (e.PropertyName == nameof(events.ActiveEvent)) PropertyChanged?.Invoke(this, new(nameof(CurrentEventText)));
        };
        NavigateCommand = new RelayCommand(parameter => { pendingTalk = null; SelectPage(parameter?.ToString()); });
        NavigationItems =
        [
            new("Overview", "overview", LayoutDashboardIcon, "WORKSPACE", null, true),
            new("Events", "events", CalendarDaysIcon),
            new("Live Control", "live-control", RadioIcon),
            new("Agenda", "agenda", ListOrderedIcon),
            new("Presentations", "presentations", FilesIcon),
            new("Speakers", "speakers", UsersIcon),
            new("Devices", "devices", MonitorIcon, "OPERATIONS"),
            new("Synchronization", "synchronization", RefreshCwIcon, null, "2"),
            new("Readiness", "readiness", ShieldCheckIcon, null, "1"),
            new("OBS & Outputs", "outputs", TvIcon),
            new("Timers & Cues", "timers", TimerIcon),
            new("Recovery", "recovery", ArchiveRestoreIcon),
            new("Audit Log", "audit", ScrollTextIcon, "ADMINISTRATION"),
            new("Users & Roles", "users", UserCogIcon),
            new("Settings", "settings", SettingsIcon)
        ];
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    public ObservableCollection<NavigationItem> NavigationItems { get; }
    public ICommand NavigateCommand { get; }
    private AVSystem.Infrastructure.Events.TalkNavigation? pendingTalk;
    public async Task NavigateToTalkAsync(string page, AVSystem.Infrastructure.Events.TalkNavigation request)
    {
        if (page is not ("agenda" or "presentations")) throw new ArgumentException("Unsupported talk destination.");
        if (Events is not null && Events.ActiveEvent?.Id != request.EventId && Demo?.Catalog is { } catalog &&
            catalog.Id == request.EventId && Administration is { Users.Count: > 0 } admin && admin.Can("View events"))
            await Events.OpenAsync(request.EventId);
        pendingTalk = request;
        SelectPage(page);
    }
    public AVSystem.Infrastructure.Events.TalkNavigation? ConsumeTalkNavigation()
    {
        var request = pendingTalk;
        pendingTalk = null;
        return request;
    }
    public AVSystem.Infrastructure.Events.TalkNavigation? PendingTalkNavigation() => pendingTalk;
    public void CompleteTalkNavigation(AVSystem.Infrastructure.Events.TalkNavigation request)
    {
        if (ReferenceEquals(pendingTalk, request)) pendingTalk = null;
    }
    // Demo authorization is restricted to its loaded fictional event/halls.
    // Production has no connected identity/package and therefore fails closed.
    public bool MayViewTalk(string eventId, string hallId) => Demo?.Catalog is { } catalog &&
        catalog.Id == eventId && catalog.Halls.Any(h => h.Id == hallId) &&
        Administration is { Users.Count: > 0 } admin && admin.Can("View events");
    public AvOperatorViewModel AvOperator { get; }
    public AVSystem.Core.Events.EventCatalogWorkspace? Events { get; }
    public AVSystem.Core.Events.DemoConferenceWorkspace? Demo { get; }
    public AVSystem.Core.Demo.DemoAdministrationWorkspace? Administration { get; }
    public bool IsDemoMode => Demo != null;
    public AVSystem.Core.Timers.TimerWorkspace Timers { get; }
    public TimerAudioController TimerAudio { get; }
    public AVSystem.Desktop.Timers.TimerOutputController TimerOutputs { get; }
    public TimerSourcesController TimerSources { get; }
    public DevicesController Devices { get; }
    public string CurrentPageTitle { get => _currentPageTitle; private set => SetField(ref _currentPageTitle, value); }
    public string CurrentPageDescription { get => _currentPageDescription; private set => SetField(ref _currentPageDescription, value); }
    public string CurrentPageKey { get => _currentPageKey; private set => SetField(ref _currentPageKey, value); }
    public string CurrentEventText => Events?.ActiveEvent?.Name ?? "Egypt Innovation Summit 2026";
    public string ConnectionText => "Local network connected";
    public string SynchronizationText => "60% synchronized";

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
            "overview" => "Your live event, devices, and operations — at a glance.",
            "events" => "Search and open an event from the AV System API.",
            "live-control" => "Live control will be enabled after an event and hall setup are selected.",
            "agenda" => "The latest synchronized agenda will appear here.",
            "presentations" => "Presentation versions and local file availability will appear here.",
            "speakers" => "Speakers and their assigned agenda sessions will appear here.",
            "devices" => "Registered hall devices and their health will appear here.",
            "synchronization" => "Download progress, checksums, retries, and failures will appear here.",
            "readiness" => "The event readiness checklist will appear here.",
            "outputs" => "OBS scenes and logical presentation outputs will appear here.",
            "timers" => "Local presentation timer and operator-only visual cue preview.",
            "recovery" => "Recovery package export and restore will appear here.",
            "audit" => "Local audit events waiting for cloud submission will appear here.",
            "users" => "Users, roles, and permissions will appear here.",
            "settings" => "Desktop application and event settings will appear here.",
            "av-operator" => "Authorized talk-specific uploads, transfers and podium verification.",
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

public sealed class NavigationItem(string title, string key, string iconData, string? group = null, string? badge = null, bool isActive = false) : INotifyPropertyChanged
{
    private bool _isActive = isActive;

    public event PropertyChangedEventHandler? PropertyChanged;
    public string Title { get; } = title;
    public string Key { get; } = key;
    public string IconData { get; } = iconData;
    public string? Group { get; } = group;
    public string? Badge { get; } = badge;
    public bool HasGroup => !string.IsNullOrWhiteSpace(Group);
    public bool HasBadge => !string.IsNullOrWhiteSpace(Badge);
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
