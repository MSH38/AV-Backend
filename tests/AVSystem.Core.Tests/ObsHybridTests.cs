using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text.Json;
using AVSystem.Infrastructure.Obs;

namespace AVSystem.Core.Tests;

public sealed class ObsHybridTests
{
    [Fact]
    public async Task ProgramAndPreviewRemainIndependentAcrossDuplicateAndConsecutiveEvents()
    {
        await using var server = await Server.Start();
        var initial = server.Monitor.Snapshot;
        await server.Event("CurrentPreviewSceneChanged", new { sceneName = "Other" });
        await server.Event("CurrentPreviewSceneChanged", new { sceneName = "Other" });
        await Until(() => server.Monitor.Snapshot.EventSequence == 2);
        Assert.Equal("Main", server.Monitor.Snapshot.Program);
        Assert.Equal("Other", server.Monitor.Snapshot.Preview);
        await server.Event("CurrentProgramSceneChanged", new { sceneName = "Other" });
        await server.Event("CurrentPreviewSceneChanged", new { sceneName = "Main" });
        await Until(() => server.Monitor.Snapshot.EventSequence == 4);
        Assert.Equal("Other", server.Monitor.Snapshot.Program);
        Assert.Equal("Main", server.Monitor.Snapshot.Preview);
        Assert.Same(initial.Scenes, server.Monitor.Snapshot.Scenes);
        Assert.Equal(1, server.Counts["GetSceneList"]);
        // Assert the protocol flags, not just equality to the production constant.
        Assert.Equal(1231, server.Subscriptions);
    }

    [Fact]
    public async Task PreviewEventDuringReconciliationCannotBeOverwrittenByOldSceneList()
    {
        await using var server = await Server.Start(TimeSpan.FromMilliseconds(200), TimeSpan.FromMilliseconds(50));
        var injected = 0;
        server.BeforeResponse = async type =>
        {
            if (type == "GetSceneList" && Interlocked.Exchange(ref injected, 1) == 0)
            {
                server.Preview = "Other";
                await server.Event("CurrentPreviewSceneChanged", new { sceneName = "Other" });
            }
        };
        await Until(() => server.Monitor.Snapshot.Preview == "Other");
        for (var i = 0; i < 30; i++)
        {
            Assert.Equal("Other", server.Monitor.Snapshot.Preview);
            Assert.Equal("Main", server.Monitor.Snapshot.Program);
            await Task.Delay(10);
        }
        Assert.True(server.Counts["GetSceneList"] >= 3);
    }

    [Theory]
    [InlineData("CurrentProgramSceneChanged")]
    [InlineData("CurrentPreviewSceneChanged")]
    [InlineData("StudioModeStateChanged")]
    [InlineData("SceneItemEnableStateChanged")]
    [InlineData("InputMuteStateChanged")]
    [InlineData("InputVolumeChanged")]
    [InlineData("StreamStateChanged")]
    [InlineData("RecordStateChanged")]
    public async Task PushUpdatesObservedStateWithoutWaitingForInventory(string type)
    {
        await using var server = await Server.Start();
        var before = server.Monitor.Snapshot;
        if (type == "StudioModeStateChanged") server.StudioMode = false;
        await server.Event(type, type switch
        {
            "CurrentProgramSceneChanged" or "CurrentPreviewSceneChanged" => new { sceneName = "Other" },
            "StudioModeStateChanged" => new { studioModeEnabled = false },
            "SceneItemEnableStateChanged" => new { sceneName = "Main", sceneItemId = 1, sceneItemEnabled = false },
            "InputMuteStateChanged" => new { inputName = "Mic", inputMuted = true },
            "InputVolumeChanged" => new { inputName = "Mic", inputVolumeDb = -12.0, inputVolumeMul = 0.25 },
            _ => new { outputActive = true, outputState = "OBS_WEBSOCKET_OUTPUT_STARTED" }
        });
        await Until(() => server.Monitor.Snapshot.EventSequence > before.EventSequence);
        var current = server.Monitor.Snapshot;
        Assert.True(current.Connected); Assert.NotNull(current.LastEventAt);
        switch (type)
        {
            case "CurrentProgramSceneChanged": Assert.Equal("Other", current.Program); break;
            case "CurrentPreviewSceneChanged": Assert.Equal("Other", current.Preview); break;
            case "StudioModeStateChanged": Assert.False(current.StudioMode); Assert.Null(current.Preview); break;
            case "SceneItemEnableStateChanged": Assert.False(current.Sources[0].Visible); break;
            case "InputMuteStateChanged": Assert.True(current.Inputs[0].Muted); break;
            case "InputVolumeChanged": Assert.Equal(-12, current.Inputs[0].VolumeDb); Assert.Equal(0.25, current.Inputs[0].VolumeMultiplier); break;
            case "StreamStateChanged": Assert.True(current.Streaming); break;
            case "RecordStateChanged": Assert.True(current.Recording); Assert.False(current.RecordingPaused); break;
        }
        Assert.Same(before.Scenes, current.Scenes);
        Assert.Same(before.Monitors, current.Monitors);
        Assert.Equal(ObsMonitor.MonitoringSubscriptions, server.Subscriptions);
        Assert.Equal(0, server.Subscriptions & (1 << 16)); // Never subscribe to audio meters.
    }

    [Fact]
    public async Task InterleavedEventAndResponseUseOneReceivePumpAndRetainCollections()
    {
        await using var server = await Server.Start(statistics: TimeSpan.FromMilliseconds(80));
        var initial = server.Monitor.Snapshot;
        server.BeforeResponse = async type => { if (type == "GetStats") await server.Event("InputMuteStateChanged", new { inputName = "Mic", inputMuted = true }); };
        await Until(() => server.Monitor.Snapshot.Inputs[0].Muted == true);
        await Until(() => server.Counts.GetValueOrDefault("GetStats") >= 4);
        Assert.True(server.Monitor.Snapshot.Connected);
        Assert.Same(initial.Scenes, server.Monitor.Snapshot.Scenes);
        Assert.Same(initial.Sources, server.Monitor.Snapshot.Sources);
        Assert.Equal(1, server.Counts["GetSceneList"]);
    }

    [Fact]
    public async Task ReconciliationRepairsMissedEventsAndReusesUnchangedInventory()
    {
        await using var server = await Server.Start(TimeSpan.FromMilliseconds(250), TimeSpan.FromMilliseconds(50));
        var initial = server.Monitor.Snapshot;
        server.Program = "Other"; // Deliberately no event.
        await Until(() => server.Monitor.Snapshot.Program == "Other");
        Assert.Same(initial.Scenes, server.Monitor.Snapshot.Scenes);
        Assert.Same(initial.Sources, server.Monitor.Snapshot.Sources);
        Assert.Same(initial.Inputs, server.Monitor.Snapshot.Inputs);
        Assert.Same(initial.Monitors, server.Monitor.Snapshot.Monitors);
    }

    [Fact]
    public async Task UnsupportedStatisticsStillRequireARealServerHeartbeat()
    {
        await using var server = await Server.Start(statistics: TimeSpan.FromMilliseconds(60), supportsStatistics: false);
        var initial = server.Monitor.Snapshot.UpdatedAt;
        await Until(() => server.Counts.GetValueOrDefault("GetVersion") >= 3);
        Assert.True(server.Monitor.Snapshot.UpdatedAt > initial);
        Assert.Null(server.Monitor.Snapshot.Statistics);
        Assert.True(server.Monitor.Snapshot.Connected);
        Assert.Equal(1, server.Counts["GetSceneList"]);
        Assert.False(server.Counts.ContainsKey("GetStats"));
        Assert.Contains("GetStats: unsupported", server.Monitor.Snapshot.Issues);
    }

    [Fact]
    public async Task EventDuringReconciliationCannotBeOverwrittenByAnOldResponse()
    {
        await using var server = await Server.Start(TimeSpan.FromMilliseconds(200), TimeSpan.FromMilliseconds(50));
        var injected = 0;
        server.BeforeResponse = async type =>
        {
            if (type == "GetSceneList" && Interlocked.Exchange(ref injected, 1) == 0)
            { server.Program = "Other"; await server.Event("CurrentProgramSceneChanged", new { sceneName = "Other" }); }
        };
        await Until(() => server.Monitor.Snapshot.Program == "Other");
        for (var i = 0; i < 30; i++) { Assert.Equal("Other", server.Monitor.Snapshot.Program); await Task.Delay(10); }
        Assert.True(server.Counts["GetSceneList"] >= 3);
    }

    [Fact]
    public async Task BurstIsReducedWithoutQueuedSnapshotsOrDuplicateRun()
    {
        await using var server = await Server.Start();
        await Assert.ThrowsAsync<InvalidOperationException>(() => server.Monitor.RunAsync(server.Endpoint, null, server.Token));
        for (var i = 0; i < 100; i++) await server.Event("InputVolumeChanged", new { inputName = "Mic", inputVolumeDb = -i, inputVolumeMul = 0.5 });
        await Until(() => server.Monitor.Snapshot.EventSequence == 100);
        Assert.Equal(-99, server.Monitor.Snapshot.Inputs[0].VolumeDb);
        Assert.Equal(1, server.Counts["GetVersion"]);
        Assert.Equal(1, server.Counts["GetSceneList"]);
    }

    [Fact]
    public async Task PauseResumeAndUnknownEventsAreSafe()
    {
        await using var server = await Server.Start();
        await server.Event("RecordStateChanged", new { outputActive = true, outputState = "OBS_WEBSOCKET_OUTPUT_PAUSED" });
        await Until(() => server.Monitor.Snapshot.RecordingPaused == true);
        await server.Event("RecordStateChanged", new { outputActive = true, outputState = "OBS_WEBSOCKET_OUTPUT_RESUMED" });
        await Until(() => server.Monitor.Snapshot.RecordingPaused == false);
        await server.Event("FutureEvent", new { });
        await Until(() => server.Monitor.Snapshot.EventSequence == 3);
        Assert.True(server.Monitor.Snapshot.Connected);
    }

    [Fact]
    public async Task ReplacedSnapshotsAreCollectibleRatherThanAnEventHistory()
    {
        await using var server = await Server.Start(statistics: TimeSpan.FromMilliseconds(60));
        var references = new List<WeakReference>();
        for (var i = 0; i < 40; i++)
        {
            references.Add(WeakSnapshot(server.Monitor));
            await server.Event("InputVolumeChanged", new { inputName = "Mic", inputVolumeDb = -i, inputVolumeMul = 0.5 });
            var expected = i + 1;
            await Until(() => server.Monitor.Snapshot.EventSequence >= expected);
        }
        var reads = server.Counts.GetValueOrDefault("GetStats");
        await Until(() => server.Counts.GetValueOrDefault("GetStats") >= reads + 2);
        // Forced collection is confined to this isolated unit test for weak-reference lifetime
        // verification. The application and real stability run never force collection.
        GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
        Assert.True(references.Count(x => !x.IsAlive) >= 38);
        Assert.True(server.Monitor.Snapshot.Connected);
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static WeakReference WeakSnapshot(ObsMonitor monitor) => new(monitor.Snapshot);

    private static async Task Until(Func<bool> condition)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(8));
        while (!condition()) await Task.Delay(5, deadline.Token);
    }

    private sealed class Server : IAsyncDisposable
    {
        private readonly HttpListener listener = new();
        private readonly CancellationTokenSource lifetime = new(TimeSpan.FromSeconds(20));
        private readonly SemaphoreSlim sendGate = new(1);
        private WebSocket socket = null!;
        private Task run = null!, serve = null!;
        public ObsMonitor Monitor { get; }
        public Uri Endpoint { get; }
        public CancellationToken Token => lifetime.Token;
        public int Subscriptions;
        public volatile string Program = "Main";
        public volatile string Preview = "Main";
        public volatile bool StudioMode = true;
        public Func<string, Task>? BeforeResponse;
        private readonly bool supportsStatistics;
        public ConcurrentDictionary<string, int> Counts { get; } = new();
        private Server(TimeSpan? reconciliation, TimeSpan? statistics, bool supportsStatistics)
        {
            this.supportsStatistics = supportsStatistics;
            Monitor = new(reconciliation, statistics);
            var probe = new TcpListener(IPAddress.Loopback, 0); probe.Start();
            var port = ((IPEndPoint)probe.LocalEndpoint).Port; probe.Stop();
            Endpoint = new($"ws://127.0.0.1:{port}/");
            listener.Prefixes.Add($"http://127.0.0.1:{port}/"); listener.Start();
        }
        public static async Task<Server> Start(TimeSpan? reconciliation = null, TimeSpan? statistics = null, bool supportsStatistics = true)
        {
            var server = new Server(reconciliation, statistics, supportsStatistics);
            server.run = server.Monitor.RunAsync(server.Endpoint, null, server.Token);
            server.serve = server.Serve();
            try { await Until(() => server.Monitor.Snapshot.Connected); return server; }
            catch { await server.DisposeAsync(); throw; }
        }
        private async Task Serve()
        {
            socket = (await (await listener.GetContextAsync().WaitAsync(Token)).AcceptWebSocketAsync(null)).WebSocket;
            await Send(new { op = 0, d = new { rpcVersion = 1 } });
            Subscriptions = (await Read()).GetProperty("d").GetProperty("eventSubscriptions").GetInt32();
            await Send(new { op = 2, d = new { negotiatedRpcVersion = 1 } });
            string[] reads = ["GetSceneList", "GetInputList", "GetSceneItemList", "GetInputMute", "GetInputVolume", "GetStreamStatus", "GetRecordStatus", "GetStudioModeEnabled", "GetMonitorList", "GetStats"];
            while (!Token.IsCancellationRequested)
            {
                var request = (await Read()).GetProperty("d");
                var type = request.GetProperty("requestType").GetString()!;
                Assert.Contains(type, reads.Append("GetVersion"));
                Counts.AddOrUpdate(type, 1, (_, count) => count + 1);
                object data = type switch
                {
                    "GetVersion" => new { obsVersion = "33", obsWebSocketVersion = "5", rpcVersion = 1, availableRequests = reads.Where(x => supportsStatistics || x != "GetStats").ToArray() },
                    "GetSceneList" => new { currentProgramSceneName = Program, currentPreviewSceneName = StudioMode ? Preview : null, scenes = new[] { new { sceneName = "Main" }, new { sceneName = "Other" } } },
                    "GetInputList" => new { inputs = new[] { new { inputName = "Mic", inputKind = "wasapi_input_capture" } } },
                    "GetSceneItemList" => new { sceneItems = new[] { new { sourceName = "Mic", sceneItemId = 1, sceneItemEnabled = true } } },
                    "GetInputMute" => new { inputMuted = false },
                    "GetInputVolume" => new { inputVolumeDb = 0, inputVolumeMul = 1 },
                    "GetStreamStatus" or "GetRecordStatus" => new { outputActive = false, outputPaused = false },
                    "GetStudioModeEnabled" => new { studioModeEnabled = StudioMode },
                    "GetMonitorList" => new { monitors = new[] { new { monitorName = "Display", monitorIndex = 0 } } },
                    _ => new { cpuUsage = 1, activeFps = 30 }
                };
                if (BeforeResponse is { } callback) await callback(type);
                await Send(new { op = 7, d = new { requestId = request.GetProperty("requestId").GetString(), requestStatus = new { result = true, code = 100 }, responseData = data } });
            }
        }
        public Task Event(string type, object data) => Send(new { op = 5, d = new { eventType = type, eventData = data } });
        private async Task Send(object data)
        {
            await sendGate.WaitAsync(Token);
            try { await socket.SendAsync(new ArraySegment<byte>(JsonSerializer.SerializeToUtf8Bytes(data)), WebSocketMessageType.Text, true, Token); }
            finally { sendGate.Release(); }
        }
        private async Task<JsonElement> Read()
        {
            using var bytes = new MemoryStream(); var buffer = new byte[8192]; WebSocketReceiveResult result;
            do { result = await socket.ReceiveAsync(buffer, Token); bytes.Write(buffer, 0, result.Count); } while (!result.EndOfMessage);
            using var json = JsonDocument.Parse(bytes.ToArray()); return json.RootElement.Clone();
        }
        public async ValueTask DisposeAsync()
        {
            lifetime.Cancel(); socket?.Abort();
            try { await run; } catch (OperationCanceledException) { }
            try { await serve; } catch (Exception ex) when (ex is OperationCanceledException or WebSocketException or ObjectDisposedException or JsonException) { }
            socket?.Dispose(); listener.Close(); lifetime.Dispose(); sendGate.Dispose();
            Assert.False(Monitor.Snapshot.Connected);
        }
    }
}
