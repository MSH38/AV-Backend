using System.Text.Json;
using System.Globalization;

namespace AVSystem.Core.Demo;

public sealed record DemoUser(string Id, string Name, string Email, string Role, string AssignedDevice, bool Enabled)
{
    public string Status => Enabled ? "Active" : "Inactive";
    public string Secondary => Id == "USR-001" ? "Current operator" : "Event team";
    public string Initials => string.Concat(Name.Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(2)
        .Select(word => StringInfo.GetNextTextElement(word))).ToUpperInvariant();
    public string ProfileRole => Id == DemoAdministrationWorkspace.DevelopmentOperatorId ? DemoAdministrationWorkspace.OperatorRoleLabel : Role;
    public override string ToString() => $"{Name} · {Role} · {(Enabled ? "Active" : "Inactive")} · {AssignedDevice}";
}
public sealed record DemoRole(string Name, string[] Permissions);
public sealed record DemoAdminActivity(string Id, string Message, DateTimeOffset At, string? ActorId = null, string? ActorName = null);
public sealed record DemoSettings(string RetentionDays = "90", string TimeZone = "Egypt Standard Time · UTC+2", bool AudibleAlerts = false, string NetworkMode = "Local network", string ApiBaseUrl = "Not configured");
public sealed record DemoSimulatedDevice(string Id, string Name, string Hostname, string Role, string Status, string LastSeen, string Cpu, string Memory, string Storage, string Latency, string Display);

// Demo-only administration state. It never writes to trusted devices, authentication, OBS, or telemetry services.
public sealed class DemoAdministrationWorkspace
{
    public const string DevelopmentLanguage = "en";
    public const string DevelopmentOperatorId = "USR-001";
    public const string DevelopmentOperatorName = "Mahmoud Heikal";
    public const string OperatorRoleLabel = "Media Server Operator";
    public const string LegacyOperatorName = "Mohamed Ali";
    public event Action? IdentityChanged;
    private sealed record Persisted(List<DemoUser> Users, List<DemoRole> Roles, DemoSettings Settings, List<DemoAdminActivity> Activity, string CurrentUserId);
    private readonly string path;
    private readonly object gate = new();
    private List<DemoUser> users = [];
    private List<DemoRole> roles = [];
    private List<DemoAdminActivity> activity = [];
    public DemoSettings Settings { get; private set; } = new();
    public string CurrentUserId { get; private set; } = "USR-001";
    public IReadOnlyList<DemoUser> Users { get { lock (gate) return users.ToArray(); } }
    public IReadOnlyList<DemoRole> Roles { get { lock (gate) return roles.ToArray(); } }
    public IReadOnlyList<DemoAdminActivity> Activity { get { lock (gate) return activity.ToArray(); } }
    public DemoUser CurrentUser => users.Single(x => x.Id == CurrentUserId);
    public static readonly DemoSimulatedDevice[] SimulatedDevices =
    [
        new("SIM-MS-01", "Media Server (simulated)", "TECHNITE-MS01", "Media Server", "Connected", "Just now", "23%", "6.2 / 16 GB", "184 GB free", "4 ms", "1920 × 1080 · 100% DPI"),
        new("SIM-PD-01", "Podium A (simulated)", "TECHNITE-PODIUM-A", "Podium", "Connected", "12 sec ago", "12%", "4.8 / 16 GB", "220 GB free", "8 ms", "3840 × 2160 · 150% DPI"),
        new("SIM-AV-01", "AV Control Laptop (simulated)", "TECHNITE-AV01", "AV Operator", "Attention", "2 min ago", "41%", "11.1 / 16 GB", "92 GB free", "18 ms", "2560 × 1440 · 125% DPI")
    ];
    public static IEnumerable<DemoSimulatedDevice> FilterSimulatedDevices(string query) => SimulatedDevices.Where(x => string.IsNullOrWhiteSpace(query) || $"{x.Name} {x.Hostname} {x.Role}".Contains(query, StringComparison.OrdinalIgnoreCase));
    public DemoAdministrationWorkspace(string path) => this.path = path;
    public async Task LoadAsync(CancellationToken ct = default)
    {
        users = DefaultsUsers(); roles = DefaultsRoles(); Settings = new(); activity = [new("demo-admin-loaded", "Demo administration loaded locally", DateTimeOffset.UtcNow)]; CurrentUserId = "USR-001";
        try
        {
            if (File.Exists(path))
            {
                var saved = JsonSerializer.Deserialize<Persisted>(await File.ReadAllTextAsync(path, ct));
                if (saved is not null) { users = saved.Users; roles = saved.Roles; Settings = saved.Settings; activity = saved.Activity.Take(30).ToList(); CurrentUserId = users.Any(x => x.Id == saved.CurrentUserId) ? saved.CurrentUserId : users.First(x => x.Enabled).Id; }
            }
        }
        catch (IOException) { }
        catch (JsonException) { }
        // Scope the compatibility update to the original fictional seed identity.
        // Do not rewrite user-created identities, activities, or historical audits.
        users = users.Select(u => u.Id == DevelopmentOperatorId && u.Name == LegacyOperatorName &&
            u.Email == "mohamed.ali@example.test" && u.AssignedDevice == "Media Server"
                ? u with { Name = DevelopmentOperatorName } : u).ToList();
        IdentityChanged?.Invoke();
    }
    public bool Can(string permission) => CurrentUser.Enabled && (CurrentUser.Role == "Super Admin" || roles.SingleOrDefault(x => x.Name == CurrentUser.Role)?.Permissions.Contains(permission) == true);
    public async Task SwitchUserAsync(string id) { lock (gate) { if (users.Any(x => x.Id == id && x.Enabled)) { CurrentUserId = id; Record("Switched demo current user to " + users.Single(x => x.Id == id).Name); } } await SaveAsync(); IdentityChanged?.Invoke(); }
    public async Task SetUserEnabledAsync(string id, bool enabled)
    {
        lock (gate)
        {
            if (!Can("Manage users")) throw new UnauthorizedAccessException("Current demo role cannot manage users.");
            var user = users.Single(x => x.Id == id);
            if (!enabled && user.Enabled && user.Role is "Super Admin" or "IT Administrator" && users.Count(x => x.Enabled && x.Role is "Super Admin" or "IT Administrator") == 1) throw new InvalidOperationException("The last enabled administrator cannot be deactivated.");
            users = users.Select(x => x.Id == id ? x with { Enabled = enabled } : x).ToList(); Record((enabled ? "Activated " : "Deactivated ") + user.Name);
        }
        await SaveAsync();
    }
    public async Task AddUserAsync(string name, string email, string role)
    {
        lock (gate) { if (!Can("Manage users")) throw new UnauthorizedAccessException("Current demo role cannot create users."); users.Add(new("USR-" + Guid.NewGuid().ToString("N")[..8], name.Trim(), email.Trim(), role, "Unassigned", true)); Record("Created demo user " + name.Trim()); }
        await SaveAsync();
    }
    public async Task EditUserAsync(string id, string name, string email, string role)
    {
        lock (gate) { if (!Can("Manage users")) throw new UnauthorizedAccessException("Current demo role cannot edit users."); users = users.Select(x => x.Id == id ? x with { Name = name.Trim(), Email = email.Trim(), Role = role } : x).ToList(); Record("Edited demo user " + name.Trim()); }
        await SaveAsync();
        IdentityChanged?.Invoke();
    }
    public async Task SaveSettingsAsync(DemoSettings settings) { if (settings.RetentionDays is not ("30" or "90" or "180" or "0")) throw new ArgumentException("Retention must be 30, 90, 180, or until manually archived."); if (settings.ApiBaseUrl != "Not configured" && !Uri.TryCreate(settings.ApiBaseUrl, UriKind.Absolute, out _)) throw new ArgumentException("API base URL must be an absolute URL or Not configured."); lock (gate) { if (!Can("Manage settings")) throw new UnauthorizedAccessException("Current demo role cannot change settings."); Settings = settings; Record("Saved local demo workstation settings"); } await SaveAsync(); }
    public async Task ResetAsync() { lock (gate) { users = DefaultsUsers(); roles = DefaultsRoles(); Settings = new(); CurrentUserId = "USR-001"; activity = [new("demo-admin-reset", "Demo users, roles and settings reset locally", DateTimeOffset.UtcNow)]; } await SaveAsync(); }
    private void Record(string message) => activity.Insert(0, new("admin-" + Guid.NewGuid().ToString("N"), message, DateTimeOffset.UtcNow, CurrentUser.Id, CurrentUser.Name));
    private async Task SaveAsync() { Persisted snapshot; lock (gate) snapshot = new(users.ToList(), roles.ToList(), Settings, activity.Take(30).ToList(), CurrentUserId); try { Directory.CreateDirectory(Path.GetDirectoryName(path)!); await File.WriteAllTextAsync(path, JsonSerializer.Serialize(snapshot, new JsonSerializerOptions { WriteIndented = true })); } catch (IOException) { } }
    private static List<DemoUser> DefaultsUsers() => [new(DevelopmentOperatorId, DevelopmentOperatorName, "mohamed.ali@example.test", "Super Admin", "Media Server", true), new("USR-002", "Dina Mostafa", "dina.mostafa@example.test", "IT Administrator", "Preparation workstation", true), new("USR-003", "Nadia Farouk", "nadia.farouk@example.test", "AV Operator", "AV Control Laptop", true), new("USR-004", "Youssef Ibrahim", "youssef.ibrahim@example.test", "Podium Operator", "Podium A", true), new("USR-005", "Salma Hassan", "salma.hassan@example.test", "Viewer", "Unassigned", false)];
    private static List<DemoRole> DefaultsRoles() => [new("Super Admin", ["All permissions"]), new("IT Administrator", ["Manage users", "Manage settings", "Manage devices", "View audit"]), new("AV Operator", ["View events", "Manage presentations", "Control timers", "View devices"]), new("Podium Operator", ["View events", "Control podium", "Control timers"]), new("Viewer", ["View events", "View devices"] )];
}
