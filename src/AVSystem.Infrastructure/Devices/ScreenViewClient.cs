using System.Diagnostics;
using System.Net.Http.Json;
using System.Net.WebSockets;
using System.Text.Json;
using System.Security.Cryptography.X509Certificates;
using AVSystem.Infrastructure.Timers;

namespace AVSystem.Infrastructure.Devices;

public sealed record ReceivedScreen(Guid Connection, ScreenPacket Packet, long RequestedTimestamp, long ReceivedTimestamp);
public sealed class ScreenViewClient(X509Certificate2 identity, string peer, Func<Uri?> endpoint, Func<bool> trusted) : IAsyncDisposable
{
    private CancellationTokenSource? stopping;
    private Task? running;
    private readonly SemaphoreSlim lifecycle = new(1, 1);
    private string status = "Stopped — screen viewing is on demand.";
    private long bytes, frames;
    private ReceivedScreen? latest;
    private ClientWebSocket? controlSocket;
    private readonly SemaphoreSlim controlLock = new(1, 1);
    private bool controlStarted;
    public string Status => Volatile.Read(ref status);
    public ReceivedScreen? Latest => Volatile.Read(ref latest);
    public long PayloadBytes => Interlocked.Read(ref bytes);
    public long Frames => Interlocked.Read(ref frames);
    public event Action<ReceivedScreen>? Received;
    private HttpClient Http()
    {
        var handler = new HttpClientHandler { UseProxy = false, AllowAutoRedirect = false }; handler.ClientCertificates.Add(identity);
        handler.ServerCertificateCustomValidationCallback = (_, cert, _, _) => TimerIdentity.Trusted(cert, peer);
        return new(handler) { Timeout = TimeSpan.FromSeconds(3), MaxResponseContentBufferSize = 65536 };
    }
    public async Task<ScreenManifest> MonitorsAsync()
    {
        if (!trusted()) throw new UnauthorizedAccessException("Device trust has been revoked.");
        var address = endpoint() ?? throw new InvalidOperationException("The Podium has not enabled local screen-viewing permission.");
        using var client = Http(); var result = await client.GetFromJsonAsync<ScreenManifest>(new Uri(address, "screen/monitors")) ?? throw new InvalidDataException("No monitor permission.");
        if (result.Monitors == null || result.Limits == null || result.Monitors.Length is < 1 or > 32 || result.Monitors.Any(m => m == null || string.IsNullOrWhiteSpace(m.Id) || m.Id.Length > 512 || string.IsNullOrWhiteSpace(m.Name) || m.Name.Length > 512 || m.Width is < 1 or > 32768 || m.Height is < 1 or > 32768)) throw new InvalidDataException("Invalid monitor manifest.");
        result.Limits.Validate(); return result;
    }
    public async Task StartAsync(ScreenRequest request)
    {
        request.Options.Validate(); await lifecycle.WaitAsync().ConfigureAwait(false);
        try { await StopCore().ConfigureAwait(false); stopping = new(); Interlocked.Exchange(ref bytes, 0); Interlocked.Exchange(ref frames, 0); running = Task.Run(() => RunAsync(request, stopping.Token)); }
        finally { lifecycle.Release(); }
    }
    public async Task<ControlStatus> ControlStatusAsync()
    {
        if (!trusted()) throw new UnauthorizedAccessException("Device trust has been revoked.");
        using var client = Http(); return await client.GetFromJsonAsync<ControlStatus>(new Uri(endpoint() ?? throw new InvalidOperationException("No screen endpoint."), "screen/control/status")) ?? throw new InvalidDataException("No control status.");
    }
    public async Task StartControlAsync()
    {
        await controlLock.WaitAsync().ConfigureAwait(false);
        try
        {
            if (!trusted()) throw new UnauthorizedAccessException("Device trust has been revoked.");
            await StopControlCore().ConfigureAwait(false);
            var address = endpoint() ?? throw new InvalidOperationException("No screen endpoint.");
            var socket = new ClientWebSocket(); socket.Options.ClientCertificates.Add(identity); socket.Options.RemoteCertificateValidationCallback = (_, cert, _, _) => TimerIdentity.Trusted(cert, peer);
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3)); await socket.ConnectAsync(new UriBuilder(address) { Scheme = "wss", Path = "/screen/control" }.Uri, timeout.Token);
            controlSocket = socket; controlStarted = true; status = "Remote control authorized — active session.";
        }
        finally { controlLock.Release(); }
    }
    public async Task SendControlAsync(RemoteInput command)
    {
        command.Validate(); await controlLock.WaitAsync().ConfigureAwait(false);
        try
        {
            if (!controlStarted || controlSocket?.State != WebSocketState.Open) throw new InvalidOperationException("Remote control is not authorized for this session.");
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2)); await controlSocket.SendAsync(JsonSerializer.SerializeToUtf8Bytes(command), WebSocketMessageType.Text, true, timeout.Token);
        }
        catch { controlStarted = false; await StopControlCore().ConfigureAwait(false); throw; }
        finally { controlLock.Release(); }
    }
    public async Task StopControlAsync()
    {
        await controlLock.WaitAsync().ConfigureAwait(false); try { await StopControlCore().ConfigureAwait(false); } finally { controlLock.Release(); }
    }
    private async Task StopControlCore()
    {
        controlStarted = false; if (controlSocket != null) { try { if (controlSocket.State == WebSocketState.Open) await controlSocket.CloseAsync(WebSocketCloseStatus.NormalClosure, "ended", CancellationToken.None); } catch { } controlSocket.Dispose(); controlSocket = null; }
    }
    private async Task RunAsync(ScreenRequest request, CancellationToken ct)
    {
        var body = ScreenWire.Request(request);
        while (!ct.IsCancellationRequested && trusted())
        {
            try
            {
                var address = endpoint(); if (address == null) { status = "Waiting for explicit Podium screen permission."; await Task.Delay(1000, ct); continue; }
                using var socket = new ClientWebSocket(); socket.Options.ClientCertificates.Add(identity);
                socket.Options.RemoteCertificateValidationCallback = (_, cert, _, _) => TimerIdentity.Trusted(cert, peer);
                using var connect = CancellationTokenSource.CreateLinkedTokenSource(ct); connect.CancelAfter(TimeSpan.FromSeconds(3));
                status = "Connecting to separately authorized screen stream…";
                await socket.ConnectAsync(new UriBuilder(address) { Scheme = "wss", Path = "/screen/view" }.Uri, connect.Token);
                var connection = Guid.NewGuid(); long sequence = 0;
                while (!ct.IsCancellationRequested && socket.State == WebSocketState.Open && trusted())
                {
                    using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct); timeout.CancelAfter(TimeSpan.FromSeconds(3));
                    var requested = Stopwatch.GetTimestamp(); await socket.SendAsync(body.AsMemory(), WebSocketMessageType.Text, true, timeout.Token);
                    var payload = await ScreenWire.Receive(socket, WebSocketMessageType.Binary, ScreenWire.MaxJpeg + 32, timeout.Token);
                    var frame = ScreenWire.Decode(payload); if (frame.Sequence <= sequence || sequence == 0 && frame.Jpeg.Length == 0) throw new InvalidDataException("Outdated or empty initial screen frame."); sequence = frame.Sequence;
                    if (!trusted()) break;
                    var observed = new ReceivedScreen(connection, frame, requested, Stopwatch.GetTimestamp());
                    Interlocked.Add(ref bytes, body.Length + payload.Length); Interlocked.Increment(ref frames);
                    Received?.Invoke(observed); Volatile.Write(ref latest, observed); status = "Receiving authorized screen — view only, no remote input.";
                    var pause = TimeSpan.FromSeconds(1d / request.Options.FramesPerSecond) - Stopwatch.GetElapsedTime(requested);
                    if (pause > TimeSpan.Zero) await Task.Delay(pause, ct);
                }
            }
            catch (Exception error) when (error is OperationCanceledException or WebSocketException or IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException)
            { status = "Disconnected / permission ended — image cleared; reconnecting only while trusted and locally permitted."; }
            finally { Volatile.Write(ref latest, null); }
            if (!ct.IsCancellationRequested) try { await Task.Delay(1000, ct); } catch (OperationCanceledException) { }
        }
        Volatile.Write(ref latest, null); status = trusted() ? "Stopped." : "Device revoked — viewing stopped.";
    }
    public async Task StopAsync()
    {
        await lifecycle.WaitAsync().ConfigureAwait(false);
        try { await StopCore().ConfigureAwait(false); } finally { lifecycle.Release(); }
    }
    private async Task StopCore()
    {
        await StopControlAsync().ConfigureAwait(false);
        stopping?.Cancel(); Volatile.Write(ref latest, null);
        if (running != null) { await running.ConfigureAwait(false); running = null; }
        stopping?.Dispose(); stopping = null; status = "Stopped — no frames requested.";
    }
    public ValueTask DisposeAsync() => new(StopAsync());
}
