using System.Buffers.Binary;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text.Json;

namespace AVSystem.Infrastructure.Devices;

public sealed record ScreenMonitor(string Id, string Name, int Left, int Top, int Width, int Height, bool Primary)
{
    public override string ToString() => Name;
}
public sealed record ScreenOptions(int Width = 1280, int FramesPerSecond = 5, int Quality = 70)
{
    public void Validate()
    {
        if (Width is < 320 or > 1920 || FramesPerSecond is < 1 or > 15 || Quality is < 25 or > 90) throw new ArgumentException("Use width 320–1920, FPS 1–15 and JPEG quality 25–90.");
    }
    public ScreenOptions Clamp(ScreenOptions limit) => new(Math.Min(Width, limit.Width), Math.Min(FramesPerSecond, limit.FramesPerSecond), Math.Min(Quality, limit.Quality));
}
public sealed record ScreenManifest(ScreenMonitor[] Monitors, ScreenOptions Limits);
public sealed record ScreenRequest(string MonitorId, ScreenOptions Options);
public sealed record CapturedScreen(byte[] Jpeg, int Width, int Height);
public sealed record ScreenPacket(long Sequence, int Width, int Height, int CaptureMilliseconds, byte[] Jpeg);
public enum RemoteInputKind { Move, ButtonDown, ButtonUp, DoubleClick, Scroll, KeyDown, KeyUp, ReleaseAll }
public enum RemoteMouseButton { Left, Right, Middle }
public sealed record RemoteInput(RemoteInputKind Kind, string MonitorId, int X = 0, int Y = 0,
    RemoteMouseButton Button = RemoteMouseButton.Left, int Delta = 0, ushort VirtualKey = 0, ushort Modifiers = 0)
{
    public void Validate()
    {
        if (string.IsNullOrWhiteSpace(MonitorId) || MonitorId.Length > 512) throw new InvalidDataException("Invalid control monitor.");
        if (X is < 0 or > 32767 || Y is < 0 or > 32767 || Math.Abs(Delta) > 12000 || VirtualKey > 255 || Modifiers > 31)
            throw new InvalidDataException("Remote input is outside the allowed bounds.");
        if (Kind is RemoteInputKind.ButtonDown or RemoteInputKind.ButtonUp or RemoteInputKind.DoubleClick && !Enum.IsDefined(Button)) throw new InvalidDataException("Invalid mouse button.");
        if (Kind is RemoteInputKind.KeyDown or RemoteInputKind.KeyUp && VirtualKey == 0) throw new InvalidDataException("Invalid key.");
    }
}
public sealed record ControlStatus(bool Enabled, string Peer, string[] MonitorIds);

// Permission is intentionally separate from pairing, session-only, peer-specific and topology-specific.
public sealed class ScreenPermission
{
    private readonly object gate = new();
    private string? peer;
    private ScreenManifest? manifest;
    private CancellationTokenSource lifetime = new();
    public bool Granted { get { lock (gate) return manifest != null && !lifetime.IsCancellationRequested; } }
    public void Allow(string peerId, ScreenMonitor[] monitors, ScreenOptions limits)
    {
        limits.Validate();
        if (peerId.Length != 64 || peerId.Any(c => !Uri.IsHexDigit(c)) || monitors.Length is < 1 or > 32 || monitors.Select(m => m.Id).Distinct().Count() != monitors.Length ||
            monitors.Any(m => string.IsNullOrWhiteSpace(m.Id) || m.Id.Length > 512 || m.Width is < 1 or > 32768 || m.Height is < 1 or > 32768)) throw new ArgumentException("Select actual physical monitors and a paired device.");
        lock (gate) { lifetime.Cancel(); lifetime = new(); peer = peerId; manifest = new(monitors.ToArray(), limits); }
    }
    public void Revoke() { lock (gate) { peer = null; manifest = null; lifetime.Cancel(); } }
    public ScreenManifest? Read(string peerId) { lock (gate) return peer == peerId ? manifest : null; }
    public (ScreenMonitor Monitor, ScreenOptions Options, CancellationToken Token) Check(string peerId, ScreenRequest request)
    {
        request.Options.Validate();
        lock (gate)
        {
            var monitor = peer == peerId ? manifest?.Monitors.SingleOrDefault(m => m.Id == request.MonitorId) : null;
            if (monitor == null || lifetime.IsCancellationRequested) throw new UnauthorizedAccessException("Screen viewing is not locally authorized for this device and monitor.");
            return (monitor, request.Options.Clamp(manifest!.Limits), lifetime.Token);
        }
    }
}

public sealed class ControlPermission
{
    private readonly object gate = new();
    private string? peer;
    private HashSet<string> monitors = [];
    private CancellationTokenSource lifetime = new();
    public bool Granted { get { lock (gate) return peer != null && monitors.Count > 0 && !lifetime.IsCancellationRequested; } }
    public void Allow(string peerId, IEnumerable<string> monitorIds)
    {
        var selected = monitorIds.Where(x => !string.IsNullOrWhiteSpace(x) && x.Length <= 512).Distinct().ToArray();
        if (peerId.Length != 64 || peerId.Any(c => !Uri.IsHexDigit(c)) || selected.Length is < 1 or > 32) throw new ArgumentException("Select a paired device and physical monitors.");
        lock (gate) { lifetime.Cancel(); lifetime = new(); peer = peerId; monitors = selected.ToHashSet(); }
    }
    public void Revoke() { lock (gate) { peer = null; monitors.Clear(); lifetime.Cancel(); } }
    public ControlStatus? Read(string peerId) { lock (gate) return peer == peerId && !lifetime.IsCancellationRequested ? new(true, peerId, monitors.ToArray()) : null; }
    public CancellationToken Check(string peerId, RemoteInput input)
    {
        input.Validate(); lock (gate)
        { if (peer != peerId || !monitors.Contains(input.MonitorId) || lifetime.IsCancellationRequested) throw new UnauthorizedAccessException("Remote control is not locally authorized."); return lifetime.Token; }
    }
}

public static class ScreenWire
{
    public const int MaxJpeg = 4 * 1024 * 1024;
    public static byte[] Encode(ScreenPacket frame)
    {
        if (frame.Jpeg.Length > MaxJpeg || frame.Width is < 1 or > 1920 || frame.Height is < 1 or > 1080 || frame.Sequence < 1) throw new InvalidDataException("Invalid screen frame.");
        var bytes = new byte[32 + frame.Jpeg.Length]; "AVS3"u8.CopyTo(bytes);
        BinaryPrimitives.WriteInt64BigEndian(bytes.AsSpan(4), frame.Sequence);
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(12), frame.Width); BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(16), frame.Height);
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(20), frame.CaptureMilliseconds); BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(24), frame.Jpeg.Length);
        frame.Jpeg.CopyTo(bytes, 32); return bytes;
    }
    public static ScreenPacket Decode(byte[] bytes)
    {
        if (bytes.Length < 32 || bytes.Length > MaxJpeg + 32 || !bytes.AsSpan(0, 4).SequenceEqual("AVS3"u8)) throw new InvalidDataException("Invalid screen packet.");
        var sequence = BinaryPrimitives.ReadInt64BigEndian(bytes.AsSpan(4)); var w = BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(12)); var h = BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(16));
        var ms = BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(20)); var length = BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(24));
        if (sequence < 1 || w is < 1 or > 1920 || h is < 1 or > 1080 || ms is < 0 or > 60000 || length != bytes.Length - 32) throw new InvalidDataException("Screen packet bounds rejected.");
        return new(sequence, w, h, ms, bytes[32..]);
    }
    public static async Task<byte[]> Receive(WebSocket socket, WebSocketMessageType expected, int limit, CancellationToken ct)
    {
        using var memory = new MemoryStream(); var buffer = new byte[8192];
        while (true)
        {
            var result = await socket.ReceiveAsync(buffer.AsMemory(), ct);
            if (result.MessageType != expected) throw new InvalidDataException("Screen stream closed or unexpected message type.");
            if (memory.Length + result.Count > limit) throw new InvalidDataException("Screen message exceeds bounds.");
            memory.Write(buffer, 0, result.Count); if (result.EndOfMessage) return memory.ToArray();
        }
    }
    public static byte[] Request(ScreenRequest request) => JsonSerializer.SerializeToUtf8Bytes(request);
}
