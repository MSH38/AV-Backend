using System.IO;
using System.Security.Cryptography;
using System.Windows.Threading;
using AVSystem.Core.Timers;
using AVSystem.Desktop.Timers;
using AVSystem.Infrastructure.TimerContent;

namespace AVSystem.Desktop.ViewModels;

/// <summary>Publishes the existing timer reading on its owning UI thread, independent of OBS connectivity.</summary>
public sealed class TimerSourcesController : IDisposable
{
    private readonly TimerWorkspace workspace;
    private readonly TimerOutputController outputs;
    private readonly DispatcherTimer publisher = new() { Interval = TimeSpan.FromMilliseconds(100) };
    private TimerContentHost? host;
    public AVSystem.Core.Speakers.SpeakerContent Speakers { get; } = new();
    public string SpeakerUrl => host?.SpeakerUrl ?? "";
    public AVSystem.Core.Events.CatalogEvent? SpeakerEvent { get; set; }
    public AVSystem.Core.Events.CatalogTalk? SpeakerTalk { get; set; }
    public string? SpeakerFilterId { get; set; }
    public bool SpeakerGuideExpanded { get; set; }
    public TimerBrowserContent Content { get; } = new();
    public bool Running => host != null;
    public bool Busy { get; private set; }
    public string Status { get; private set; } = "Stopped — no timer Browser Sources are being served.";
    public string PresenterUrl => host?.SourceUrl(true) ?? "";
    public string AudienceUrl => host?.SourceUrl(false) ?? "";
    public int Port { get; private set; } = 4460;
    // View state survives responsive page reconstruction; no timer or OBS state is changed.
    public bool SetupGuideExpanded { get; set; }
    public bool SetupTroubleshootingExpanded { get; set; }

    public TimerSourcesController(TimerWorkspace workspace, TimerOutputController outputs)
    {
        this.workspace = workspace; this.outputs = outputs;
        publisher.Tick += (_, _) => Publish();
    }
    private void Publish() { Content.Publish(workspace.Timer.Read(), outputs.Visible); Speakers.Heartbeat(); }

    public async Task StartAsync(int port)
    {
        if (Busy || Running) return;
        Busy = true;
        TimerContentHost? starting = null;
        try
        {
            if (port is < 1 or > 65535) throw new ArgumentOutOfRangeException(nameof(port));
            starting = new(Content, TimerSourceKeys.LoadOrCreate(), Speakers);
            Publish();
            await starting.StartAsync(port);
            host = starting; starting = null; Port = port;
            publisher.Start();
            Status = "Serving read-only timer sources on loopback. OBS positioning, visibility and output routing remain manual.";
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or CryptographicException or InvalidOperationException or ArgumentException or System.Net.Sockets.SocketException)
        { Status = "Could not start timer sources. Check the port and this Windows user's protected local storage. Timer operation is unchanged."; }
        finally { if (starting != null) await starting.DisposeAsync(); Busy = false; }
    }

    public async Task StopAsync()
    {
        if (Busy) return;
        Busy = true; publisher.Stop(); Speakers.Invalidate();
        var previous = host; host = null;
        try { if (previous != null) await previous.DisposeAsync(); }
        finally { Busy = false; Status = "Stopped — presenter sources become stale; audience sources hide. The authoritative timer is unchanged."; }
    }

    public void Dispose()
    {
        publisher.Stop();
        var previous = host; host = null;
        if (previous != null) previous.DisposeAsync().AsTask().GetAwaiter().GetResult();
    }
}
