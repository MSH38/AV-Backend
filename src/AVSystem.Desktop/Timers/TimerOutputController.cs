using System.Security.Cryptography.X509Certificates;
using System.Windows;
using System.Windows.Threading;
using AVSystem.Core.Timers;
using AVSystem.Infrastructure.Timers;
namespace AVSystem.Desktop.Timers;

public sealed class TimerOutputController : IDisposable
{
    public LocalTimerOutputs Local { get; } = new();
    private readonly TimerWorkspace workspace;
    private readonly Func<string, bool>? revoked;
    private readonly DispatcherTimer refresh = new() { Interval = TimeSpan.FromMilliseconds(400) };
    private readonly Guid session = Guid.NewGuid();
    private long version;
    private readonly Dictionary<string, (CancellationTokenSource Cancel, Task Sender)> senders = [];
    private readonly Dictionary<string, string> remoteStatuses = [];
    private readonly Dictionary<string, IReadOnlyList<TimerDisplayInfo>> inventories = [];
    private readonly Dictionary<string, IReadOnlyList<TimerRoute>> routes = [];
    public IReadOnlyList<TimerDisplayInfo> RemoteDisplays(string endpoint) => inventories.GetValueOrDefault(endpoint, []);
    public void Route(string endpoint, IEnumerable<TimerDisplayInfo> selected)
    {
        if (!senders.ContainsKey(endpoint)) throw new InvalidOperationException("Connect this receiver before assigning its displays.");
        var targets = selected.ToArray();
        if (targets.Any(d => !d.Authorized || d.LogicalId == Guid.Empty)) throw new InvalidOperationException("The Podium operator must authorize each selected physical display and role first.");
        routes[endpoint] = targets.Select(d => new TimerRoute(d.LogicalId, d.Id, d.Presenter)).ToArray();
    }
    public bool Visible { get; set; } = true;
    public string RemoteStatus => remoteStatuses.Count == 0 ? "Remote delivery unavailable: not paired or connected." : string.Join("\n", remoteStatuses.Select(p => p.Key + ": " + p.Value));
    public string Summary => $"Local assigned renderers: {Local.Count}. {Local.Status}\n{RemoteStatus}";
    public TimerOutputController(TimerWorkspace workspace, Func<string, bool>? revoked = null)
    {
        this.workspace = workspace;
        this.revoked = revoked;
        refresh.Tick += (_, _) => Local.Update(new(workspace.Timer.Read(), Visible, false, workspace.ContextLabel, version));
        refresh.Start();
    }
    public void Connect(Uri endpoint, X509Certificate2 identity, string peer, string channel)
    {
        if (revoked?.Invoke(peer) == true) throw new InvalidOperationException("This device was revoked. Pair it again explicitly before timer delivery.");
        if (string.IsNullOrWhiteSpace(channel)) throw new ArgumentException("Enter the agreed event/hall channel on both devices.");
        if (endpoint.Scheme != "wss" || endpoint.AbsolutePath != "/timer" || endpoint.Query.Length != 0 || endpoint.Fragment.Length != 0 || endpoint.UserInfo.Length != 0) throw new ArgumentException("Use wss://podium-host:port/timer without query, fragment or credentials.");
        var key = endpoint.AbsoluteUri;
        if (senders.TryGetValue(key, out var existing) && !existing.Sender.IsCompleted) throw new InvalidOperationException("This receiver is already connected or reconnecting.");
        var connection = new CancellationTokenSource(); var dispatcher = Application.Current.Dispatcher;
        var ownedIdentity = new X509Certificate2(identity);
        var sender = TimerSender.Run(endpoint, ownedIdentity, peer,
            async () => await dispatcher.InvokeAsync(() => new TimerFrame(TimerIdentity.Id(ownedIdentity), session, ++version, channel, workspace.ContextLabel, workspace.Timer.Read(), workspace.Timer.Settings.Warning, workspace.Timer.Settings.Critical, Visible, DateTimeOffset.UtcNow, Routes: routes.GetValueOrDefault(key, []))),
            report => dispatcher.BeginInvoke(() => { if (!connection.IsCancellationRequested) { inventories[key] = report.Displays; remoteStatuses[key] = report.Accepted
                ? $"Receiver acknowledged version {report.Version} at {report.ObservedAtUtc:HH:mm:ss} UTC; {report.Renderers} assigned renderers. Presentation readiness unknown."
                : "Receiver state/route issue: " + report.Result; } }),
            status => dispatcher.BeginInvoke(() => { if (!connection.IsCancellationRequested) remoteStatuses[key] = status; }), connection.Token, () => revoked?.Invoke(peer) != true);
        senders[key] = (connection, sender);
        _ = sender.ContinueWith(_ => ownedIdentity.Dispose(), TaskScheduler.Default);
    }
    public void Disconnect() { foreach (var pair in senders) { pair.Value.Cancel.Cancel(); remoteStatuses[pair.Key] = "Disconnected. Receiver may show a stale estimate."; } }
    public void Dispose() { Disconnect(); refresh.Stop(); Local.Dispose(); }
}
