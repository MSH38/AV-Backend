using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text.Json;
using AVSystem.Infrastructure.Obs;

namespace AVSystem.Core.Tests;

public class ObsMonitorTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RealSocketAuthenticatesReadsSynchronizesAndClearsOnDisconnect(bool authenticate)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var token = deadline.Token;
        var portProbe = new TcpListener(IPAddress.Loopback, 0);
        portProbe.Start();
        var port = ((IPEndPoint)portProbe.LocalEndpoint).Port;
        portProbe.Stop();
        using var listener = new HttpListener();
        listener.Prefixes.Add($"http://127.0.0.1:{port}/");
        listener.Start();
        var monitor = new ObsMonitor(TimeSpan.FromMilliseconds(100), TimeSpan.FromMilliseconds(300));
        var run = monitor.RunAsync(new Uri($"ws://127.0.0.1:{port}/"), "password", token);
        try
        {
            var context = await listener.GetContextAsync().WaitAsync(token);
            using var socket = (await context.AcceptWebSocketAsync(null)).WebSocket;
            object hello = authenticate
                ? new { op = 0, d = (object)new { rpcVersion = 1, authentication = new { salt = "salt", challenge = "challenge" } } }
                : new { op = 0, d = (object)new { rpcVersion = 1 } };
            await Send(socket, hello, token);
            var identify = await Read(socket, token);
            Assert.Equal(1, identify.GetProperty("op").GetInt32());
            Assert.Equal(ObsMonitor.MonitoringSubscriptions, identify.GetProperty("d").GetProperty("eventSubscriptions").GetInt32());
            if (authenticate)
                Assert.Equal(ObsMonitor.Authenticate("password", "salt", "challenge"), identify.GetProperty("d").GetProperty("authentication").GetString());
            await Send(socket, new { op = 2, d = new { negotiatedRpcVersion = 1 } }, token);
            var versionRequest = (await Read(socket, token)).GetProperty("d");
            Assert.Equal("GetVersion", versionRequest.GetProperty("requestType").GetString());
            await Send(socket, new { op = 7, d = new { requestId = versionRequest.GetProperty("requestId").GetString(), requestStatus = new { result = true }, responseData = new { obsVersion = "33.0.3", obsWebSocketVersion = "5.7.6", availableRequests = new[] { "GetSceneList", "GetStreamStatus", "GetRecordStatus" } } } }, token);
            for (var cycle = 0; cycle < 2; cycle++)
            {
                foreach (var expected in new[] { "GetSceneList", "GetStreamStatus", "GetRecordStatus" })
                {
                    var request = await Read(socket, token);
                    Assert.Equal(6, request.GetProperty("op").GetInt32());
                    var data = request.GetProperty("d");
                    Assert.Equal(expected, data.GetProperty("requestType").GetString());
                    object response = expected == "GetSceneList"
                        ? new { currentProgramSceneName = $"Program {cycle}", currentPreviewSceneName = "Preview" }
                        : new { outputActive = cycle == 1 };
                    await Send(socket, new { op = 7, d = new { requestId = data.GetProperty("requestId").GetString(), requestStatus = new { result = true }, responseData = response } }, token);
                }
                await Until(() => monitor.Snapshot.Program == $"Program {cycle}", token);
                Assert.True(monitor.Snapshot.Connected);
                Assert.Equal(cycle == 1, monitor.Snapshot.Streaming);
                Assert.Equal(cycle == 1, monitor.Snapshot.Recording);
            }
            socket.Abort();
            await Until(() => !monitor.Snapshot.Connected, token);
            Assert.Null(monitor.Snapshot.Program);
            Assert.Null(monitor.Snapshot.Streaming);
            var reconnect = await listener.GetContextAsync().WaitAsync(token);
            using var recovered = (await reconnect.AcceptWebSocketAsync(null)).WebSocket;
            await Send(recovered, hello, token);
            await Read(recovered, token);
            await Send(recovered, new { op = 2, d = new { negotiatedRpcVersion = 1 } }, token);
            var v = (await Read(recovered, token)).GetProperty("d");
            await Send(recovered, new { op = 7, d = new { requestId = v.GetProperty("requestId").GetString(), requestStatus = new { result = true }, responseData = new { obsVersion = "33.0.3", obsWebSocketVersion = "5.7.6", availableRequests = new[] { "GetSceneList", "GetStreamStatus", "GetRecordStatus" } } } }, token);
            foreach (var expected in new[] { "GetSceneList", "GetStreamStatus", "GetRecordStatus" })
            {
                var d = (await Read(recovered, token)).GetProperty("d");
                Assert.Equal(expected, d.GetProperty("requestType").GetString());
                object response = expected == "GetSceneList" ? new { currentProgramSceneName = "Recovered", currentPreviewSceneName = "Preview" } : new { outputActive = false };
                await Send(recovered, new { op = 7, d = new { requestId = d.GetProperty("requestId").GetString(), requestStatus = new { result = true }, responseData = response } }, token);
            }
            await Until(() => monitor.Snapshot.Program == "Recovered", token);
            Assert.True(monitor.Snapshot.IsFresh);
        }
        finally
        {
            deadline.Cancel();
            try { await run; } catch (OperationCanceledException) { }
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AuthenticationFailureOrTimeoutClearsStateAndDoesNotLeakSecrets(bool rejectAuthentication)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(12));
        var token = deadline.Token;
        var probe = new TcpListener(IPAddress.Loopback, 0); probe.Start();
        var port = ((IPEndPoint)probe.LocalEndpoint).Port; probe.Stop();
        using var listener = new HttpListener(); listener.Prefixes.Add($"http://127.0.0.1:{port}/"); listener.Start();
        var monitor = new ObsMonitor(TimeSpan.FromMilliseconds(100), TimeSpan.FromMilliseconds(300));
        var run = monitor.RunAsync(new($"ws://127.0.0.1:{port}/"), "sensitive-test-secret", token);
        try
        {
            var context = await listener.GetContextAsync().WaitAsync(token);
            using var socket = (await context.AcceptWebSocketAsync(null)).WebSocket;
            await Send(socket, new { op = 0, d = new { rpcVersion = 1, authentication = new { salt = "salt", challenge = "challenge" } } }, token);
            await Read(socket, token);
            if (rejectAuthentication) await socket.CloseOutputAsync((WebSocketCloseStatus)4009, "", token);
            else
            {
                await Send(socket, new { op = 2, d = new { negotiatedRpcVersion = 1 } }, token);
                await Read(socket, token); // Deliberately stall GetVersion.
            }
            await Until(() => monitor.Snapshot.Message.Contains(rejectAuthentication ? "Authentication failed" : "timed out"), token);
            Assert.False(monitor.Snapshot.Connected);
            Assert.Empty(monitor.Snapshot.Scenes);
            Assert.DoesNotContain("sensitive-test-secret", monitor.Snapshot.Message);
        }
        finally { deadline.Cancel(); try { await run; } catch (OperationCanceledException) { } }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TestConnectionAuthenticatesAndReadsVersionOnlyOrReportsRejection(bool reject)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(12));
        var token = deadline.Token;
        var probe = new TcpListener(IPAddress.Loopback, 0); probe.Start();
        var port = ((IPEndPoint)probe.LocalEndpoint).Port; probe.Stop();
        using var listener = new HttpListener(); listener.Prefixes.Add($"http://127.0.0.1:{port}/"); listener.Start();
        var secret = Guid.NewGuid().ToString("N");
        var monitor = new ObsMonitor(TimeSpan.FromMilliseconds(100), TimeSpan.FromMilliseconds(300));
        var testing = monitor.TestConnectionAsync(new($"ws://127.0.0.1:{port}/"), secret, token);
        var context = await listener.GetContextAsync().WaitAsync(token);
        using var socket = (await context.AcceptWebSocketAsync(null)).WebSocket;
        await Send(socket, new { op = 0, d = new { rpcVersion = 1, authentication = new { salt = "salt", challenge = "challenge" } } }, token);
        var identify = await Read(socket, token);
        Assert.True(identify.GetProperty("d").GetProperty("authentication").GetString() == ObsMonitor.Authenticate(secret, "salt", "challenge"));
        Assert.Equal(0, identify.GetProperty("d").GetProperty("eventSubscriptions").GetInt32());
        if (reject) await socket.CloseOutputAsync((WebSocketCloseStatus)4009, "", token);
        else
        {
            await Send(socket, new { op = 2, d = new { negotiatedRpcVersion = 1 } }, token);
            var data = (await Read(socket, token)).GetProperty("d");
            Assert.Equal("GetVersion", data.GetProperty("requestType").GetString());
            await Send(socket, new { op = 7, d = new { requestId = data.GetProperty("requestId").GetString(), requestStatus = new { result = true }, responseData = new { obsVersion = "33.0.3" } } }, token);
        }
        var result = await testing;
        Assert.Equal(!reject, result.Success); Assert.Equal(!reject, result.Authenticated);
        Assert.False(result.Message.Contains(secret, StringComparison.Ordinal));
        Assert.False(monitor.Snapshot.Connected); // A test never starts operational monitoring.
    }

    private static async Task Until(Func<bool> condition, CancellationToken token)
    {
        while (!condition()) await Task.Delay(20, token);
    }
    private static Task Send(WebSocket socket, object value, CancellationToken token) =>
        socket.SendAsync(new ArraySegment<byte>(JsonSerializer.SerializeToUtf8Bytes(value)), WebSocketMessageType.Text, true, token);
    private static async Task<JsonElement> Read(WebSocket socket, CancellationToken token)
    {
        var buffer = new byte[8192];
        var result = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), token);
        using var json = JsonDocument.Parse(buffer.AsMemory(0, result.Count));
        return json.RootElement.Clone();
    }
}
