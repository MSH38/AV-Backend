using System.Net;
using System.Security.Cryptography.X509Certificates;
using AVSystem.Core.Timers;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Server.Kestrel.Https;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
namespace AVSystem.Infrastructure.Timers;

// LAN-only timer-state receiver, not a Cloud API or remote-input endpoint.
public sealed class TimerReceiverHost(bool diagnostics = false) : IAsyncDisposable
{
    private WebApplication? app;
    private readonly SemaphoreSlim session = new(1, 1);
    private readonly CancellationTokenSource stopping = new();
    public IReadOnlyCollection<string> Addresses => app?.Urls.ToArray() ?? [];
    public async Task Start(IPAddress address, int port, X509Certificate2 identity, string trustedAuthority,
        Func<TimerFrame, Task<TimerReceiverReport>> apply, Action connected, Action disconnected, CancellationToken cancellationToken = default, Func<bool>? accessAllowed = null)
    {
        var builder = WebApplication.CreateSlimBuilder(); builder.Logging.ClearProviders();
        if (diagnostics) { builder.Logging.AddConsole(); builder.Logging.SetMinimumLevel(LogLevel.Debug); }
        builder.WebHost.ConfigureKestrel(options => options.Listen(address, port, listen => listen.UseHttps(https => {
            https.ServerCertificate = identity; https.ClientCertificateMode = ClientCertificateMode.RequireCertificate;
            https.ClientCertificateValidation = (cert, _, _) => accessAllowed?.Invoke() != false && TimerIdentity.Trusted(cert, trustedAuthority);
        })));
        app = builder.Build(); app.UseWebSockets();
        app.Run(async context => {
            if (context.Request.Path != "/timer" || !context.WebSockets.IsWebSocketRequest
                || accessAllowed?.Invoke() == false || !TimerIdentity.Trusted(await context.Connection.GetClientCertificateAsync(), trustedAuthority)) { context.Response.StatusCode = 403; return; }
            if (!await session.WaitAsync(0)) { context.Response.StatusCode = 409; return; }
            try {
                using var socket = await context.WebSockets.AcceptWebSocketAsync();
                connected();
                while (socket.State == System.Net.WebSockets.WebSocketState.Open) {
                    using var timeout = CancellationTokenSource.CreateLinkedTokenSource(context.RequestAborted, stopping.Token); timeout.CancelAfter(TimeSpan.FromSeconds(5));
                    var frame = await TimerWire.Receive<TimerFrame>(socket, timeout.Token);
                    if (accessAllowed?.Invoke() == false) break;
                    if (frame.Authority != trustedAuthority) throw new InvalidDataException("Authority identity mismatch.");
                    await TimerWire.Send(socket, await apply(frame), timeout.Token);
                }
            }
            catch (Exception e) when (e is OperationCanceledException or System.Net.WebSockets.WebSocketException or InvalidDataException or System.Text.Json.JsonException) { }
            finally { disconnected(); session.Release(); }
        });
        await app.StartAsync(cancellationToken);
    }
    public async ValueTask DisposeAsync() { stopping.Cancel(); if (app != null) { await app.StopAsync(); await app.DisposeAsync(); app = null; } }
}
