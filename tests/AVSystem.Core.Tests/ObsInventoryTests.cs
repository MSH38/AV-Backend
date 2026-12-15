using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text.Json;
using AVSystem.Infrastructure.Obs;

namespace AVSystem.Core.Tests;

public class ObsInventoryTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task InventorySynchronizesAndOptionalFailuresRemainTruthful(bool partial)
    {
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var token = stop.Token;
        var probe = new TcpListener(IPAddress.Loopback, 0); probe.Start();
        var port = ((IPEndPoint)probe.LocalEndpoint).Port; probe.Stop();
        using var listener = new HttpListener(); listener.Prefixes.Add($"http://127.0.0.1:{port}/"); listener.Start();
        var monitor = new ObsMonitor(TimeSpan.FromMilliseconds(100), TimeSpan.FromMilliseconds(300));
        var run = monitor.RunAsync(new($"ws://127.0.0.1:{port}/"), null, token);
        try
        {
            var context = await listener.GetContextAsync().WaitAsync(token);
            using var socket = (await context.AcceptWebSocketAsync(null)).WebSocket;
            await Send(socket, new { op = 0, d = new { rpcVersion = 1 } }, token);
            await Read(socket, token);
            await Send(socket, new { op = 2, d = new { negotiatedRpcVersion = 1 } }, token);
            string[] reads = ["GetVersion", "GetSceneList", "GetStreamStatus", "GetRecordStatus", "GetStudioModeEnabled", "GetStats", "GetMonitorList", "GetInputList", "GetSceneItemList", "GetGroupSceneItemList", "GetInputMute", "GetInputVolume"];
            for (var cycle = 1; cycle <= 2;)
            {
                var request = await Read(socket, token);
                Assert.Equal(6, request.GetProperty("op").GetInt32());
                var data = request.GetProperty("d"); var type = data.GetProperty("requestType").GetString()!;
                Assert.Contains(type, reads); // Any write request fails the test.
                object? result = type switch
                {
                    "GetVersion" => new { obsVersion = "33.0.3", obsWebSocketVersion = "5.7.6", rpcVersion = 1, availableRequests = reads.Where(x => !partial || x != "GetStats").ToArray() },
                    "GetSceneList" => new { currentProgramSceneName = "Main", currentPreviewSceneName = "Preview", scenes = new[] { new { sceneName = "Main" } } },
                    "GetStreamStatus" or "GetRecordStatus" => new { outputActive = cycle == 2, outputPaused = false },
                    "GetStudioModeEnabled" => new { studioModeEnabled = true },
                    "GetStats" => new { cpuUsage = 2.5, memoryUsage = 100, activeFps = 59.94, averageFrameRenderTime = 1.2 },
                    "GetMonitorList" when !partial => new { monitors = new[] { new { monitorName = "Display", monitorIndex = 0, monitorWidth = 1920, monitorHeight = 1080 } } },
                    "GetInputList" => new { inputs = new[] { new { inputName = "Image", inputKind = "image_source" }, new { inputName = "Mic", inputKind = "wasapi_input_capture" } } },
                    "GetSceneItemList" => new { sceneItems = new[] { new { sourceName = "Camera", inputKind = "dshow_input", sceneItemId = 1, sceneItemEnabled = cycle == 2, isGroup = false }, new { sourceName = "Group", inputKind = "group", sceneItemId = 2, sceneItemEnabled = true, isGroup = true } } },
                    "GetGroupSceneItemList" => new { sceneItems = new[] { new { sourceName = "Image", inputKind = "image_source", sceneItemId = 3, sceneItemEnabled = true } } },
                    "GetInputMute" when data.GetProperty("requestData").GetProperty("inputName").GetString() == "Mic" => new { inputMuted = cycle == 2 },
                    "GetInputVolume" => new { inputVolumeDb = cycle == 2 ? -12 : -6, inputVolumeMul = 0.5 },
                    _ => null
                };
                await Send(socket, new { op = 7, d = new { requestId = data.GetProperty("requestId").GetString(), requestStatus = new { result = result != null, code = result != null ? 100 : type == "GetInputMute" ? 604 : 600 }, responseData = result } }, token);
                if (type != "GetInputVolume") continue;
                while (monitor.Snapshot.Inputs.LastOrDefault()?.Muted != (cycle == 2)) await Task.Delay(15, token);
                var s = monitor.Snapshot;
                Assert.True(s.IsFresh); Assert.Equal("33.0.3", s.ObsVersion); Assert.Single(s.Scenes);
                Assert.Equal(3, s.Sources.Count); Assert.Equal(cycle == 2, s.Sources[0].Visible);
                Assert.Null(s.Inputs[0].Muted); Assert.Equal(cycle == 2 ? -12 : -6, s.Inputs[1].VolumeDb);
                if (partial) { Assert.Null(s.Statistics); Assert.Empty(s.Monitors); Assert.Contains("GetStats: unsupported", s.Issues); Assert.Contains("GetMonitorList: OBS error 600", s.Issues); }
                else { Assert.Equal(59.94, s.Statistics!.Fps); Assert.Equal(1920, Assert.Single(s.Monitors).Width); Assert.Empty(s.Issues); }
                cycle++;
            }
        }
        finally { stop.Cancel(); try { await run; } catch (OperationCanceledException) { } }
    }

    [Fact]
    public void StaleSnapshotsAreNotFresh() => Assert.False(new ObsSnapshot(true, "old", UpdatedAt: DateTimeOffset.UtcNow.AddSeconds(-11)).IsFresh);

    private static async Task Send(WebSocket socket, object value, CancellationToken token)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(value); var half = bytes.Length / 2;
        await socket.SendAsync(new ArraySegment<byte>(bytes, 0, half), WebSocketMessageType.Text, false, token);
        await socket.SendAsync(new ArraySegment<byte>(bytes, half, bytes.Length - half), WebSocketMessageType.Text, true, token);
    }
    private static async Task<JsonElement> Read(WebSocket socket, CancellationToken token)
    {
        var buffer = new byte[65536]; var result = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), token);
        using var json = JsonDocument.Parse(buffer.AsMemory(0, result.Count)); return json.RootElement.Clone();
    }
}
