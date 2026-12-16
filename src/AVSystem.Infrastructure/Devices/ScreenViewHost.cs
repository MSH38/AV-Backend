using System.Net;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using AVSystem.Infrastructure.Timers;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Server.Kestrel.Https;
using Microsoft.Extensions.Logging;

namespace AVSystem.Infrastructure.Devices;

// Dedicated media listener: never sends frames through device heartbeats or timer sockets.
public sealed class ScreenViewHost(DeviceRegistry registry, ScreenPermission permission,
    ControlPermission controlPermission,
    Func<ScreenMonitor, ScreenOptions, CancellationToken, Task<CapturedScreen>> capture,
    Func<RemoteInput, CancellationToken, Task> input) : IAsyncDisposable
{
    private WebApplication? app;
    private readonly CancellationTokenSource stopping = new();
    private readonly SemaphoreSlim sessions = new(2, 2);
    private int active;
    private long frames, bytes;
    public Uri? Address { get; private set; }
    public int Active => Volatile.Read(ref active);
    public long Frames => Interlocked.Read(ref frames);
    public long PayloadBytes => Interlocked.Read(ref bytes);
    private bool Trusted(string id) => registry.Trusted(id) && registry.Snapshot().Any(p => p.Device.Id == id && p.Device.Role == DeviceRole.MediaServer);
    public ScreenViewHost(DeviceRegistry registry, ScreenPermission permission, Func<ScreenMonitor, ScreenOptions, CancellationToken, Task<CapturedScreen>> capture)
        : this(registry, permission, new ControlPermission(), capture, (_, _) => Task.CompletedTask) { }
    public async Task StartAsync(IPAddress bind, int port, X509Certificate2 identity)
    {
        if (app != null || stopping.IsCancellationRequested || !DeviceRegistry.LanAddress(bind)) throw new InvalidOperationException("Use an explicit local private IPv4 and a new stream host.");
        var builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions { Args = [], EnvironmentName = "Production" }); builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(o => {
            o.AddServerHeader = false; o.Limits.MaxConcurrentConnections = 8; o.Limits.MaxRequestBodySize = 0;
            o.Listen(bind, port, listen => listen.UseHttps(tls => {
                tls.ServerCertificate = identity; tls.ClientCertificateMode = ClientCertificateMode.RequireCertificate;
                tls.ClientCertificateValidation = (cert, _, _) => Trusted(TimerIdentity.Id(cert)) && TimerIdentity.Trusted(cert, TimerIdentity.Id(cert));
            }));
        });
        var host = builder.Build(); host.UseWebSockets();
        host.Run(async context => {
            context.Response.Headers.CacheControl = "no-store";
            var cert = await context.Connection.GetClientCertificateAsync(); var id = cert == null ? "" : TimerIdentity.Id(cert);
            if (context.Request.Method != "GET" || context.Request.QueryString.HasValue || context.Request.Headers.Origin.Count != 0 || !Trusted(id) || permission.Read(id) == null && controlPermission.Read(id) == null)
            { context.Response.StatusCode = 403; return; }
            if (context.Request.Path == "/screen/monitors") { await context.Response.WriteAsJsonAsync(permission.Read(id)); return; }
            if (context.Request.Path == "/screen/control/status") { await context.Response.WriteAsJsonAsync(controlPermission.Read(id) ?? new ControlStatus(false, id, [])); return; }
            if (context.Request.Path == "/screen/control" && context.WebSockets.IsWebSocketRequest)
            {
                using var socket = await context.WebSockets.AcceptWebSocketAsync();
                try
                {
                    while (socket.State == WebSocketState.Open && !stopping.IsCancellationRequested)
                    {
                        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stopping.Token, context.RequestAborted); timeout.CancelAfter(TimeSpan.FromSeconds(10));
                        var command = JsonSerializer.Deserialize<RemoteInput>(await ScreenWire.Receive(socket, WebSocketMessageType.Text, 2048, timeout.Token)) ?? throw new InvalidDataException("Missing control command.");
                        var controlToken = controlPermission.Check(id, command); using var linked = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token, controlToken);
                        await input(command, linked.Token);
                    }
                }
                catch (Exception e) when (e is OperationCanceledException or WebSocketException or IOException or JsonException or UnauthorizedAccessException or InvalidDataException) { }
                finally { try { await input(new(RemoteInputKind.ReleaseAll, ""), CancellationToken.None); } catch { } }
                return;
            }
            if (context.Request.Path != "/screen/view" || !context.WebSockets.IsWebSocketRequest) { context.Response.StatusCode = 404; return; }
            if (!await sessions.WaitAsync(0)) { context.Response.StatusCode = 409; return; }
            Interlocked.Increment(ref active);
            try
            {
                using var socket = await context.WebSockets.AcceptWebSocketAsync(); byte[]? previous = null; long sequence = 0;
                while (socket.State == WebSocketState.Open && !stopping.IsCancellationRequested)
                {
                    using var idle = CancellationTokenSource.CreateLinkedTokenSource(stopping.Token, context.RequestAborted); idle.CancelAfter(TimeSpan.FromSeconds(5));
                    var request = JsonSerializer.Deserialize<ScreenRequest>(await ScreenWire.Receive(socket, WebSocketMessageType.Text, 4096, idle.Token));
                    if (request?.Options == null || request.MonitorId == null || request.MonitorId.Length > 512 || !Trusted(id)) break;
                    var grant = permission.Check(id, request);
                    using var timeout = CancellationTokenSource.CreateLinkedTokenSource(idle.Token, grant.Token);
                    using var termination = grant.Token.Register(socket.Abort);
                    var watch = System.Diagnostics.Stopwatch.StartNew();
                    var frame = await capture(grant.Monitor, grant.Options, timeout.Token);
                    timeout.Token.ThrowIfCancellationRequested(); _ = permission.Check(id, request); if (!Trusted(id)) break;
                    var hash = SHA256.HashData(frame.Jpeg); var changed = previous == null || !hash.AsSpan().SequenceEqual(previous); previous = hash;
                    var payload = ScreenWire.Encode(new(++sequence, frame.Width, frame.Height, (int)watch.ElapsedMilliseconds, changed ? frame.Jpeg : []));
                    await socket.SendAsync(payload.AsMemory(), WebSocketMessageType.Binary, true, timeout.Token);
                    Interlocked.Increment(ref frames); Interlocked.Add(ref bytes, payload.Length);
                    var delay = TimeSpan.FromSeconds(1d / grant.Options.FramesPerSecond) - watch.Elapsed;
                    if (delay > TimeSpan.Zero) await Task.Delay(delay, timeout.Token);
                }
            }
            catch (Exception e) when (e is OperationCanceledException or WebSocketException or IOException or JsonException or UnauthorizedAccessException or ArgumentException) { }
            finally { Interlocked.Decrement(ref active); sessions.Release(); }
        });
        try { await host.StartAsync().ConfigureAwait(false); app = host; Address = new(host.Urls.Single()); }
        catch { await host.DisposeAsync().ConfigureAwait(false); throw; }
    }
    public async ValueTask DisposeAsync()
    {
        stopping.Cancel();
        await Task.Run(async () => {
            if (app != null) { using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(4)); try { await app.StopAsync(timeout.Token); } catch (OperationCanceledException) { } await app.DisposeAsync(); app = null; }
        }).ConfigureAwait(false); Address = null;
    }
}
