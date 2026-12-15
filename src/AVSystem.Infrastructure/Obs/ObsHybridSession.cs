using System.Net.WebSockets;
using System.Text.Json;
using System.Threading.Channels;

namespace AVSystem.Infrastructure.Obs;

public sealed partial class ObsMonitor
{
    private static IReadOnlyList<T> Reuse<T>(IReadOnlyList<T> previous, T[] next) => previous.SequenceEqual(next) ? previous : next;

    private static ObsStatistics? Statistics(JsonElement stats) => stats.ValueKind == JsonValueKind.Undefined ? null :
        new(Number(stats, "cpuUsage"), Number(stats, "memoryUsage"), Number(stats, "activeFps"), Number(stats, "averageFrameRenderTime"),
            Number(stats, "renderSkippedFrames"), Number(stats, "renderTotalFrames"), Number(stats, "outputSkippedFrames"),
            Number(stats, "outputTotalFrames"), Number(stats, "availableDiskSpace"));

    // Exactly one receive owner and one outstanding request per connection. No event history,
    // credentials, response dictionary, or previous snapshots are retained by this session.
    private sealed class Session : IAsyncDisposable
    {
        private readonly ObsMonitor owner;
        private readonly ClientWebSocket socket;
        private readonly long connectionEpoch;
        private readonly CancellationTokenSource stop;
        private readonly SemaphoreSlim requestGate = new(1, 1);
        private readonly Channel<bool> wake = Channel.CreateBounded<bool>(new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropWrite, SingleReader = true });
        private readonly Task pump;
        private readonly object responseGate = new();
        private (string Id, TaskCompletionSource<JsonElement> Completion)? pending;
        public long Generation { get; private set; }
        public volatile bool InventoryDirty;

        public Session(ObsMonitor owner, ClientWebSocket socket, long epoch, CancellationToken token)
        {
            this.owner = owner; this.socket = socket; connectionEpoch = epoch;
            stop = CancellationTokenSource.CreateLinkedTokenSource(token);
            Interlocked.Increment(ref ObsDiagnostics.Log.Sessions);
            pump = PumpAsync();
        }

        public async Task<JsonElement> RequestAsync(string type, object? args, CancellationToken token)
        {
            if (!Reads.Contains(type)) throw new InvalidOperationException("Not a read-only monitoring request");
            await requestGate.WaitAsync(token).ConfigureAwait(false);
            try
            {
                if (pump.IsCompleted) await pump.ConfigureAwait(false);
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token, stop.Token);
                timeout.CancelAfter(TimeSpan.FromSeconds(3));
                var id = Guid.NewGuid().ToString();
                var completion = new TaskCompletionSource<JsonElement>(TaskCreationOptions.RunContinuationsAsynchronously);
                lock (responseGate) pending = (id, completion);
                Interlocked.Increment(ref ObsDiagnostics.Log.Requests);
                Interlocked.Increment(ref ObsDiagnostics.Log.Pending);
                try
                {
                    await Send(socket, new { op = 6, d = new { requestType = type, requestId = id, requestData = args ?? new { } } }, timeout.Token).ConfigureAwait(false);
                    var data = await completion.Task.WaitAsync(timeout.Token).ConfigureAwait(false);
                    if (!data.GetProperty("requestStatus").GetProperty("result").GetBoolean()) throw new ObsReadException(data.GetProperty("requestStatus").GetProperty("code").GetInt32());
                    return data.GetProperty("responseData");
                }
                finally { lock (responseGate) pending = null; Interlocked.Decrement(ref ObsDiagnostics.Log.Pending); }
            }
            finally { requestGate.Release(); }
        }

        public async Task WaitAsync(TimeSpan interval, CancellationToken token)
        {
            if (pump.IsCompleted) await pump.ConfigureAwait(false);
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
            deadline.CancelAfter(interval);
            try { await wake.Reader.ReadAsync(deadline.Token).ConfigureAwait(false); }
            catch (OperationCanceledException) when (!token.IsCancellationRequested) { }
            if (pump.IsCompleted) await pump.ConfigureAwait(false);
        }

        private async Task PumpAsync()
        {
            try
            {
                while (!stop.IsCancellationRequested)
                {
                    var message = await Receive(socket, stop.Token).ConfigureAwait(false);
                    var op = message.GetProperty("op").GetInt32();
                    var data = message.GetProperty("d");
                    if (op == 7)
                    {
                        lock (responseGate)
                        {
                            if (pending is not { } request || Text(data, "requestId") != request.Id) throw new InvalidDataException("Unexpected OBS response");
                            request.Completion.TrySetResult(data);
                        }
                    }
                    else if (op == 5) ApplyEvent(Text(data, "eventType"), data.GetProperty("eventData"));
                    else throw new InvalidDataException("Unexpected OBS message");
                }
            }
            catch (Exception error)
            {
                lock (responseGate) pending?.Completion.TrySetException(error);
                throw;
            }
            finally { wake.Writer.TryWrite(true); }
        }

        private void ApplyEvent(string? type, JsonElement data)
        {
            lock (owner.stateGate)
            {
                Generation++;
                Interlocked.Increment(ref ObsDiagnostics.Log.Events);
                var current = owner.Snapshot;
                var next = current;
                var name = Text(data, "inputName");
                switch (type)
                {
                    case "CurrentProgramSceneChanged": next = current with { Program = Text(data, "sceneName") }; break;
                    case "CurrentPreviewSceneChanged": next = current with { Preview = Text(data, "sceneName") }; break;
                    case "StudioModeStateChanged":
                        next = current with { StudioMode = Flag(data, "studioModeEnabled"), Preview = Flag(data, "studioModeEnabled") == false ? null : current.Preview };
                        InventoryDirty = true; break;
                    case "SceneItemEnableStateChanged":
                        next = current with { Sources = Reuse(current.Sources, current.Sources.Select(x => x.Scene == Text(data, "sceneName") && x.ItemId == Integer(data, "sceneItemId") ? x with { Visible = Flag(data, "sceneItemEnabled") } : x).ToArray()) }; break;
                    case "InputMuteStateChanged":
                        next = current with { Inputs = Reuse(current.Inputs, current.Inputs.Select(x => x.Name == name ? x with { Muted = Flag(data, "inputMuted") } : x).ToArray()) }; break;
                    case "InputVolumeChanged":
                        next = current with { Inputs = Reuse(current.Inputs, current.Inputs.Select(x => x.Name == name ? x with { VolumeDb = Number(data, "inputVolumeDb"), VolumeMultiplier = Number(data, "inputVolumeMul") } : x).ToArray()) }; break;
                    case "StreamStateChanged": next = current with { Streaming = Flag(data, "outputActive") }; break;
                    case "RecordStateChanged":
                        next = current with { Recording = Flag(data, "outputActive"), RecordingPaused = Text(data, "outputState") == "OBS_WEBSOCKET_OUTPUT_PAUSED" }; break;
                    case "ExitStarted": throw new IOException("OBS is shutting down");
                    default:
                        // Structural/configuration events reconcile inventories. High-rate audio
                        // meters are deliberately not subscribed. Unknown events are harmless.
                        if (type is "SceneCreated" or "SceneRemoved" or "SceneNameChanged" or "SceneListChanged" or "SceneItemCreated" or "SceneItemRemoved" or "SceneItemListReindexed" or "InputCreated" or "InputRemoved" or "InputNameChanged" or "CurrentSceneCollectionChanged" or "CurrentProfileChanged") InventoryDirty = true;
                        break;
                }
                if (current.Connected && current.ConnectionEpoch == connectionEpoch)
                    Volatile.Write(ref owner.snapshot, next with { UpdatedAt = DateTimeOffset.UtcNow, LastEventAt = DateTimeOffset.UtcNow, EventSequence = Generation });
                if (InventoryDirty) wake.Writer.TryWrite(true);
            }
        }

        public async ValueTask DisposeAsync()
        {
            stop.Cancel(); socket.Abort();
            try { await pump.ConfigureAwait(false); } catch (Exception) { /* Observed by the request/scheduler; cleanup must finish. */ }
            requestGate.Dispose(); stop.Dispose();
            Interlocked.Decrement(ref ObsDiagnostics.Log.Sessions);
        }
    }
}
