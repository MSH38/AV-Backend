using System.Net.WebSockets;
using System.Security.Cryptography.X509Certificates;
using AVSystem.Core.Timers;
namespace AVSystem.Infrastructure.Timers;

public static class TimerSender
{
    public static async Task Run(Uri endpoint, X509Certificate2 identity, string receiver,
        Func<Task<TimerFrame>> snapshot, Action<TimerReceiverReport> report, Action<string> status, CancellationToken cancellationToken, Func<bool>? accessAllowed = null)
    {
        if (endpoint.Scheme != "wss" || endpoint.AbsolutePath != "/timer" || endpoint.Query.Length != 0 || endpoint.Fragment.Length != 0 || endpoint.UserInfo.Length != 0) throw new ArgumentException("Use wss://podium-host:port/timer without query, fragment or credentials.");
        while (!cancellationToken.IsCancellationRequested) {
            if (accessAllowed?.Invoke() == false) { status("Device access revoked. Explicit pairing is required before reconnecting."); return; }
            try {
                using var socket = new ClientWebSocket(); socket.Options.ClientCertificates.Add(identity);
                socket.Options.RemoteCertificateValidationCallback = (_, cert, _, _) => TimerIdentity.Trusted(cert, receiver);
                using var connectionTimeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken); connectionTimeout.CancelAfter(TimeSpan.FromSeconds(5));
                status("Connecting; no receiver acknowledgment yet."); await socket.ConnectAsync(endpoint, connectionTimeout.Token);
                while (socket.State == WebSocketState.Open && !cancellationToken.IsCancellationRequested) {
                    if (accessAllowed?.Invoke() == false) { status("Device access revoked. Timer delivery disconnected."); return; }
                    using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken); timeout.CancelAfter(TimeSpan.FromSeconds(4));
                    var frame = await snapshot(); await TimerWire.Send(socket, frame, timeout.Token);
                    var ack = await TimerWire.Receive<TimerReceiverReport>(socket, timeout.Token);
                    if (ack.Version != frame.Version || ack.Displays == null || ack.Displays.Count > 128 || ack.Displays.Any(d => d == null || string.IsNullOrWhiteSpace(d.Id))) throw new InvalidDataException("Invalid acknowledgment version or display inventory.");
                    report(ack); await Task.Delay(250, cancellationToken);
                }
            }
            catch (Exception e) when (e is WebSocketException or OperationCanceledException or InvalidDataException or System.Text.Json.JsonException or System.Security.Authentication.AuthenticationException) {
                status("Disconnected/stale: " + e.Message);
            }
            if (!cancellationToken.IsCancellationRequested) await Task.Delay(1500, cancellationToken);
        }
    }
}
