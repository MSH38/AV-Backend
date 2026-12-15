using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text.Json;
using AVSystem.Infrastructure.Obs;

namespace AVSystem.Core.Tests;

public class ObsAcceptanceProtocolTests
{
    private static int FreePort()
    { var probe = new TcpListener(IPAddress.Loopback, 0); probe.Start(); var port = ((IPEndPoint)probe.LocalEndpoint).Port; probe.Stop(); return port; }

    [Fact]
    public async Task RefusedConnectionIsSpecificAndDoesNotStartMonitoring()
    {
        var monitor = new ObsMonitor();
        var result = await monitor.TestConnectionAsync(new($"ws://127.0.0.1:{FreePort()}/"), null);
        Assert.False(result.Success); Assert.False(monitor.Snapshot.Connected);
        Assert.Contains("Connection refused", result.Message);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RpcOneNegotiationResponseCorrelationAndTestSocketCleanup(bool wrongResponseId)
    {
        var port = FreePort();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(12));
        var token = timeout.Token;
        using var listener = new HttpListener(); listener.Prefixes.Add($"http://127.0.0.1:{port}/"); listener.Start();
        var monitor = new ObsMonitor();
        var task = monitor.TestConnectionAsync(new($"ws://127.0.0.1:{port}/"), null, token);
        var context = await listener.GetContextAsync().WaitAsync(token);
        using var socket = (await context.AcceptWebSocketAsync(null)).WebSocket;
        await Send(socket, new { op = 0, d = new { rpcVersion = 2 } }, token);
        var identify = await Read(socket, token);
        Assert.Equal(1, identify.GetProperty("d").GetProperty("rpcVersion").GetInt32());
        Assert.Equal(0, identify.GetProperty("d").GetProperty("eventSubscriptions").GetInt32());
        await Send(socket, new { op = 2, d = new { negotiatedRpcVersion = 1 } }, token);
        var request = (await Read(socket, token)).GetProperty("d");
        Assert.Equal("GetVersion", request.GetProperty("requestType").GetString());
        await Send(socket, new { op = 7, d = new { requestId = wrongResponseId ? "incorrect-id" : request.GetProperty("requestId").GetString(), requestStatus = new { result = true }, responseData = new { obsVersion = "test-fixture" } } }, token);
        Assert.Equal(!wrongResponseId, (await task).Success);
        Assert.False(monitor.Snapshot.Connected);
        // Test Connection must dispose its transport, not leave an idle extra client session.
        await Assert.ThrowsAnyAsync<WebSocketException>(async () => await socket.ReceiveAsync(new ArraySegment<byte>(new byte[64]), token));
    }

    [Fact]
    public async Task UnsupportedNegotiatedRpcFailsBeforeInventoryRequests()
    {
        var port = FreePort();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(12));
        using var listener = new HttpListener(); listener.Prefixes.Add($"http://127.0.0.1:{port}/"); listener.Start();
        var monitor = new ObsMonitor();
        var test = monitor.TestConnectionAsync(new($"ws://127.0.0.1:{port}/"), null, timeout.Token);
        using var socket = (await (await listener.GetContextAsync().WaitAsync(timeout.Token)).AcceptWebSocketAsync(null)).WebSocket;
        await Send(socket, new { op = 0, d = new { rpcVersion = 2 } }, timeout.Token);
        await Read(socket, timeout.Token);
        await Send(socket, new { op = 2, d = new { negotiatedRpcVersion = 2 } }, timeout.Token);
        Assert.False((await test).Success);
        Assert.False(monitor.Snapshot.Connected);
        await Assert.ThrowsAnyAsync<WebSocketException>(async () => await socket.ReceiveAsync(new ArraySegment<byte>(new byte[64]), timeout.Token));
    }

    [Fact]
    public async Task CancellingMonitoringDisposesSocketAndDoesNotReconnect()
    {
        var port = FreePort();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(12));
        using var stop = new CancellationTokenSource();
        var token = timeout.Token;
        using var listener = new HttpListener(); listener.Prefixes.Add($"http://127.0.0.1:{port}/"); listener.Start();
        var monitor = new ObsMonitor();
        var run = monitor.RunAsync(new($"ws://127.0.0.1:{port}/"), null, stop.Token);
        var context = await listener.GetContextAsync().WaitAsync(token);
        using var socket = (await context.AcceptWebSocketAsync(null)).WebSocket;
        await Send(socket, new { op = 0, d = new { rpcVersion = 1 } }, token);
        await Read(socket, token);
        // Cancel while waiting for Identified: no inventory or production requests can be sent.
        stop.Cancel(); await run.WaitAsync(TimeSpan.FromSeconds(2));
        Assert.False(monitor.Snapshot.Connected); Assert.Contains("Disconnected", monitor.Snapshot.Message);
        await Assert.ThrowsAnyAsync<WebSocketException>(async () => await socket.ReceiveAsync(new ArraySegment<byte>(new byte[64]), token));
        await Assert.ThrowsAsync<TimeoutException>(async () => await listener.GetContextAsync().WaitAsync(TimeSpan.FromSeconds(3.2)));
    }

    private static Task Send(WebSocket socket, object value, CancellationToken token) => socket.SendAsync(new ArraySegment<byte>(JsonSerializer.SerializeToUtf8Bytes(value)), WebSocketMessageType.Text, true, token);
    private static async Task<JsonElement> Read(WebSocket socket, CancellationToken token)
    { var buffer = new byte[8192]; var received = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), token); using var doc = JsonDocument.Parse(buffer.AsMemory(0, received.Count)); return doc.RootElement.Clone(); }
}
