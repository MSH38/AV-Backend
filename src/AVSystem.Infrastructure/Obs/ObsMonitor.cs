using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace AVSystem.Infrastructure.Obs;

public sealed record ObsSnapshot(bool Connected, string Message, string? Program = null,
    string? Preview = null, bool? Streaming = null, bool? Recording = null, DateTimeOffset? UpdatedAt = null)
{
    public bool Authenticated { get; init; }
    public string? ObsVersion { get; init; }
    public string? WebSocketVersion { get; init; }
    public int? RpcVersion { get; init; }
    public IReadOnlyList<string> Capabilities { get; init; } = [];
    public IReadOnlyList<string> Scenes { get; init; } = [];
    public IReadOnlyList<ObsSource> Sources { get; init; } = [];
    public IReadOnlyList<ObsInput> Inputs { get; init; } = [];
    public IReadOnlyList<ObsDisplay> Monitors { get; init; } = [];
    public ObsStatistics? Statistics { get; init; }
    public bool? StudioMode { get; init; }
    public bool? RecordingPaused { get; init; }
    public IReadOnlyList<string> Issues { get; init; } = [];
    public long EventSequence { get; init; }
    public DateTimeOffset? LastEventAt { get; init; }
    public long ConnectionEpoch { get; init; }
    public bool IsFresh => Connected && UpdatedAt is { } at && DateTimeOffset.UtcNow - at < TimeSpan.FromSeconds(10);
}

public sealed record ObsSource(string Scene, string Name, string? Kind, int? ItemId, bool? Visible, bool IsGroup);
public sealed record ObsInput(string Name, string? Kind, bool? Muted, double? VolumeDb, double? VolumeMultiplier, string AudioStatus);
public sealed record ObsDisplay(string Name, int? Index, int? Width, int? Height, int? X, int? Y);
public sealed record ObsStatistics(double? CpuPercent, double? MemoryMb, double? Fps, double? RenderMs,
    double? RenderSkipped, double? RenderTotal, double? OutputSkipped, double? OutputTotal, double? DiskMb);
public sealed record ObsConnectionTestResult(bool Success, bool Authenticated, string Message);

/// <summary>OBS WebSocket v5. Only fixed read requests are exposed; no production commands.</summary>
public sealed partial class ObsMonitor
{
    // Closed allowlist: this adapter cannot dispatch arbitrary or mutating OBS requests.
    private static readonly HashSet<string> Reads = new(StringComparer.Ordinal)
    {
        "GetVersion", "GetSceneList", "GetSceneItemList", "GetGroupSceneItemList", "GetInputList",
        "GetInputMute", "GetInputVolume", "GetStreamStatus", "GetRecordStatus", "GetMonitorList",
        "GetStats", "GetStudioModeEnabled"
    };
    public const int MonitoringSubscriptions = 1 | 2 | 4 | 8 | 64 | 128 | 1024;
    private readonly TimeSpan reconciliationInterval;
    private readonly TimeSpan statisticsInterval;
    private readonly object stateGate = new();
    private int running;
    private long epoch;
    public ObsMonitor(TimeSpan? reconciliationInterval = null, TimeSpan? statisticsInterval = null)
    {
        this.reconciliationInterval = reconciliationInterval ?? TimeSpan.FromSeconds(60);
        this.statisticsInterval = statisticsInterval ?? TimeSpan.FromSeconds(5);
        if (this.reconciliationInterval <= TimeSpan.Zero || this.statisticsInterval <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(reconciliationInterval));
    }
    private ObsSnapshot snapshot = new(false, "Not connected");
    public ObsSnapshot Snapshot => Volatile.Read(ref snapshot);

    public void MarkDisconnected() => Volatile.Write(ref snapshot, new(false, "Disconnected by operator", UpdatedAt: Snapshot.UpdatedAt));

    public async Task<ObsConnectionTestResult> TestConnectionAsync(Uri endpoint, string? password, CancellationToken token = default)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(8));
        using var socket = new ClientWebSocket();
        try
        {
            await socket.ConnectAsync(endpoint, timeout.Token);
            var hello = await Receive(socket, timeout.Token);
            if (hello.GetProperty("op").GetInt32() != 0) throw new InvalidDataException();
            var authenticated = hello.GetProperty("d").TryGetProperty("authentication", out var auth);
            var identify = new Dictionary<string, object> { ["rpcVersion"] = 1, ["eventSubscriptions"] = 0 };
            if (authenticated) identify["authentication"] = Authenticate(password ?? "", auth.GetProperty("salt").GetString()!, auth.GetProperty("challenge").GetString()!);
            await Send(socket, new { op = 1, d = identify }, timeout.Token);
            var identified = await Receive(socket, timeout.Token);
            if (Integer(identified, "op") != 2 || Integer(identified.GetProperty("d"), "negotiatedRpcVersion") != 1) throw new InvalidDataException();
            _ = await Request(socket, "GetVersion", null, timeout.Token);
            return new(true, authenticated, authenticated ? "Test passed: authenticated OBS connection and version read confirmed." : "Test passed, but this OBS server does not require authentication.");
        }
        catch (Exception ex) when (ex is WebSocketException or IOException or InvalidDataException or JsonException or InvalidOperationException or KeyNotFoundException or OperationCanceledException)
        { return new(false, false, ConnectionError(ex, token.IsCancellationRequested)); }
    }

    private static string ConnectionError(Exception ex, bool cancelled)
    {
        if (cancelled) return "Disconnected";
        if (ex is ObsClosedException closed) return closed.Code == 4009
            ? "Authentication failed. Re-enter the OBS WebSocket password." : $"OBS closed the connection (code {closed.Code}).";
        if (ex is OperationCanceledException) return "OBS response timed out. Check the server address, port and firewall.";
        for (Exception? inner = ex; inner is not null; inner = inner.InnerException)
            if (inner is System.Net.Sockets.SocketException socket)
                return socket.SocketErrorCode == System.Net.Sockets.SocketError.ConnectionRefused ? "Connection refused. Enable the OBS WebSocket server and check its port."
                    : socket.SocketErrorCode is System.Net.Sockets.SocketError.HostNotFound or System.Net.Sockets.SocketError.NoData ? "Server address could not be resolved. Check the hostname."
                    : "Network connection failed. Check the server address, port and firewall.";
        return "OBS connection failed. Check the endpoint, TLS certificate and WebSocket v5 support.";
    }

    public async Task RunAsync(Uri endpoint, string? password, CancellationToken cancellationToken)
    {
        if (endpoint.Scheme is not ("ws" or "wss") || !string.IsNullOrEmpty(endpoint.UserInfo))
            throw new ArgumentException("Use a ws/wss endpoint without embedded credentials.", nameof(endpoint));
        if (Interlocked.CompareExchange(ref running, 1, 0) != 0) throw new InvalidOperationException("OBS monitoring is already running");
        try
        {
        while (!cancellationToken.IsCancellationRequested)
        {
            using var socket = new ClientWebSocket();
            try
            {
                using var connect = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                connect.CancelAfter(TimeSpan.FromSeconds(8));
                await socket.ConnectAsync(endpoint, connect.Token).ConfigureAwait(false);
                var hello = await Receive(socket, connect.Token).ConfigureAwait(false);
                if (hello.GetProperty("op").GetInt32() != 0) throw new InvalidDataException();
                var identify = new Dictionary<string, object> { ["rpcVersion"] = 1, ["eventSubscriptions"] = MonitoringSubscriptions };
                var authenticated = hello.GetProperty("d").TryGetProperty("authentication", out var auth);
                if (authenticated)
                    identify["authentication"] = Authenticate(password ?? "", auth.GetProperty("salt").GetString()!, auth.GetProperty("challenge").GetString()!);
                await Send(socket, new { op = 1, d = identify }, connect.Token).ConfigureAwait(false);
                var identified = await Receive(socket, connect.Token).ConfigureAwait(false);
                if (Integer(identified, "op") != 2 || Integer(identified.GetProperty("d"), "negotiatedRpcVersion") != 1) throw new InvalidDataException();
                var connectionEpoch = Interlocked.Increment(ref epoch);
                await using var session = new Session(this, socket, connectionEpoch, cancellationToken);
                var version = await session.RequestAsync("GetVersion", null, connect.Token);
                var nextReconciliation = DateTimeOffset.MinValue;
                var capabilities = version.GetProperty("availableRequests").EnumerateArray().Select(x => x.GetString()!).ToArray();
                var supported = capabilities.ToHashSet(StringComparer.Ordinal);
                while (!cancellationToken.IsCancellationRequested)
                {
                    var full = DateTimeOffset.UtcNow >= nextReconciliation || session.InventoryDirty;
                    var generation = session.Generation;
                    using var poll = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                    poll.CancelAfter(TimeSpan.FromSeconds(20));
                    var issues = new List<string>();
                    async Task<JsonElement> Read(string type, object? args = null, bool audioProbe = false)
                    {
                        if (!supported.Contains(type)) { if (!issues.Contains(type + ": unsupported")) issues.Add(type + ": unsupported"); return default; }
                        try { return await session.RequestAsync(type, args, poll.Token); }
                        catch (ObsReadException ex)
                        {
                            // InvalidResourceState (604) is returned for non-audio inputs.
                            if (!(audioProbe && ex.Code == 604)) issues.Add($"{type}: OBS error {ex.Code}");
                            return default;
                        }
                    }
                    if (!full)
                    {
                        var heartbeat = await Read("GetStats");
                        if (!supported.Contains("GetStats")) _ = await session.RequestAsync("GetVersion", null, poll.Token);
                        lock (stateGate)
                        {
                            var current = Snapshot;
                            var notices = current.Issues.Where(x => !x.StartsWith("GetStats:", StringComparison.Ordinal)).Concat(issues).Distinct().ToArray();
                            Volatile.Write(ref snapshot, current with { Statistics = Statistics(heartbeat), Issues = Reuse(current.Issues, notices), Message = notices.Length == 0 ? "Read-only monitoring" : "Connected with partial monitoring", UpdatedAt = DateTimeOffset.UtcNow });
                        }
                        await session.WaitAsync(statisticsInterval, cancellationToken);
                        continue;
                    }
                    var scenes = await Read("GetSceneList");
                    var stream = await Read("GetStreamStatus");
                    var record = await Read("GetRecordStatus");
                    var studio = await Read("GetStudioModeEnabled");
                    var stats = await Read("GetStats");
                    var displays = await Read("GetMonitorList");
                    var inputs = await Read("GetInputList");
                    var sources = new List<ObsSource>();
                    var groups = new HashSet<string>(StringComparer.Ordinal);
                    async Task ReadItems(string name, bool group)
                    {
                        var items = await Read(group ? "GetGroupSceneItemList" : "GetSceneItemList", new { sceneName = name });
                        foreach (var item in Array(items, "sceneItems"))
                        {
                            var sourceName = Text(item, "sourceName") ?? "Unnamed source";
                            var isGroup = Flag(item, "isGroup") == true;
                            sources.Add(new(name, sourceName, Text(item, "inputKind") ?? Text(item, "sourceType"), Integer(item, "sceneItemId"), Flag(item, "sceneItemEnabled"), isGroup));
                            if (isGroup && groups.Add(sourceName)) await ReadItems(sourceName, true);
                        }
                    }
                    var sceneNames = Array(scenes, "scenes").Select(x => Text(x, "sceneName") ?? "Unnamed scene").ToArray();
                    foreach (var name in sceneNames) await ReadItems(name, false);
                    var inputStates = new List<ObsInput>();
                    foreach (var input in Array(inputs, "inputs"))
                    {
                        var name = Text(input, "inputName") ?? "Unnamed input";
                        var mute = await Read("GetInputMute", new { inputName = name }, true);
                        var volume = mute.ValueKind == JsonValueKind.Undefined ? default : await Read("GetInputVolume", new { inputName = name }, true);
                        inputStates.Add(new(name, Text(input, "inputKind"), Flag(mute, "inputMuted"), Number(volume, "inputVolumeDb"), Number(volume, "inputVolumeMul"),
                            mute.ValueKind == JsonValueKind.Undefined ? "No audio status available (non-audio or unsupported)" : "Audio input"));
                    }
                    lock (stateGate)
                    {
                    if (session.Generation == generation)
                    {
                    var current = Snapshot;
                    Volatile.Write(ref snapshot, new(true, issues.Count == 0 ? "Read-only monitoring" : "Connected with partial monitoring", Text(scenes, "currentProgramSceneName"),
                        Text(scenes, "currentPreviewSceneName"), Flag(stream, "outputActive"), Flag(record, "outputActive"), DateTimeOffset.UtcNow)
                    {
                        Authenticated = authenticated, ObsVersion = Text(version, "obsVersion"), WebSocketVersion = Text(version, "obsWebSocketVersion"), RpcVersion = Integer(version, "rpcVersion"),
                        Capabilities = Reuse(current.Capabilities, capabilities), Scenes = Reuse(current.Scenes, sceneNames), Sources = Reuse(current.Sources, sources.ToArray()), Inputs = Reuse(current.Inputs, inputStates.ToArray()), StudioMode = Flag(studio, "studioModeEnabled"), RecordingPaused = Flag(record, "outputPaused"),
                        Monitors = Reuse(current.Monitors, Array(displays, "monitors").Select(x => new ObsDisplay(Text(x, "monitorName") ?? "Unnamed monitor", Integer(x, "monitorIndex"), Integer(x, "monitorWidth"), Integer(x, "monitorHeight"), Integer(x, "monitorPositionX"), Integer(x, "monitorPositionY"))).ToArray()),
                        Statistics = Statistics(stats), ConnectionEpoch = connectionEpoch, EventSequence = generation, LastEventAt = current.LastEventAt,
                        Issues = issues.Distinct().ToArray()
                    });
                    Interlocked.Increment(ref ObsDiagnostics.Log.Reconciliations);
                    session.InventoryDirty = false;
                    nextReconciliation = DateTimeOffset.UtcNow + reconciliationInterval;
                    }
                    }
                    await session.WaitAsync(session.Generation == generation ? statisticsInterval : TimeSpan.FromMilliseconds(100), cancellationToken);
                }
            }
            catch (Exception ex) when (ex is WebSocketException or IOException or InvalidDataException or JsonException or InvalidOperationException or KeyNotFoundException or OperationCanceledException)
            {
                var reason = ConnectionError(ex, cancellationToken.IsCancellationRequested);
                Volatile.Write(ref snapshot, new(false, reason, UpdatedAt: Snapshot.UpdatedAt));
            }
            if (!cancellationToken.IsCancellationRequested) await Task.Delay(TimeSpan.FromSeconds(3), cancellationToken);
        }
            }
        finally { Volatile.Write(ref running, 0); }
    }

    private static string? Text(JsonElement data, string key) => data.ValueKind == JsonValueKind.Object && data.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
    private static bool? Flag(JsonElement data, string key) => data.ValueKind == JsonValueKind.Object && data.TryGetProperty(key, out var v) && v.ValueKind is JsonValueKind.True or JsonValueKind.False ? v.GetBoolean() : null;
    private static double? Number(JsonElement data, string key) => data.ValueKind == JsonValueKind.Object && data.TryGetProperty(key, out var v) && v.TryGetDouble(out var n) ? n : null;
    private static int? Integer(JsonElement data, string key) => data.ValueKind == JsonValueKind.Object && data.TryGetProperty(key, out var v) && v.TryGetInt32(out var n) ? n : null;
    private static IEnumerable<JsonElement> Array(JsonElement data, string key) => data.ValueKind == JsonValueKind.Object && data.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.Array ? v.EnumerateArray() : [];

    public static string Authenticate(string password, string salt, string challenge)
    {
        static string Hash(string value) => Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
        return Hash(Hash(password + salt) + challenge);
    }

    private sealed class ObsReadException(int code) : IOException { public int Code { get; } = code; }
    private sealed class ObsClosedException(int code) : IOException { public int Code { get; } = code; }
    private static async Task<JsonElement> Request(ClientWebSocket socket, string type, object? args, CancellationToken token)
    {
        if (!Reads.Contains(type)) throw new InvalidOperationException("Not a read-only monitoring request");
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(3));
        token = timeout.Token;
        var id = Guid.NewGuid().ToString();
        await Send(socket, new { op = 6, d = new { requestType = type, requestId = id, requestData = args ?? new { } } }, token);
        var response = await Receive(socket, token);
        var data = response.GetProperty("d");
        if (response.GetProperty("op").GetInt32() != 7 || data.GetProperty("requestId").GetString() != id) throw new InvalidDataException("Unexpected OBS response");
        if (!data.GetProperty("requestStatus").GetProperty("result").GetBoolean()) throw new ObsReadException(data.GetProperty("requestStatus").GetProperty("code").GetInt32());
        return data.GetProperty("responseData");
    }

    private static Task Send(ClientWebSocket socket, object value, CancellationToken token) =>
        socket.SendAsync(new ArraySegment<byte>(JsonSerializer.SerializeToUtf8Bytes(value)), WebSocketMessageType.Text, true, token);

    private static async Task<JsonElement> Receive(ClientWebSocket socket, CancellationToken token)
    {
        using var message = new MemoryStream();
        var buffer = new byte[8192];
        WebSocketReceiveResult result;
        do
        {
            result = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), token).ConfigureAwait(false);
            if (result.MessageType == WebSocketMessageType.Close) throw new ObsClosedException((int)(result.CloseStatus ?? 0));
            if (result.MessageType != WebSocketMessageType.Text || message.Length + result.Count > 1024 * 1024) throw new InvalidDataException("Invalid OBS message");
            message.Write(buffer, 0, result.Count);
        } while (!result.EndOfMessage);
        using var json = JsonDocument.Parse(message.ToArray());
        return json.RootElement.Clone();
    }
}
