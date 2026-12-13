using System.Net.WebSockets;
using System.Text.Json;
namespace AVSystem.Infrastructure.Timers;

public static class TimerWire
{
    private static readonly JsonSerializerOptions Options = new() {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter(allowIntegerValues: false) }
    };
    public static async Task Send<T>(WebSocket socket, T message, CancellationToken cancellationToken)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(message, Options);
        if (bytes.Length > 65536) throw new InvalidDataException("Timer message exceeds limit.");
        await socket.SendAsync(bytes.AsMemory(), WebSocketMessageType.Text, true, cancellationToken);
    }
    public static async Task<T> Receive<T>(WebSocket socket, CancellationToken cancellationToken)
    {
        using var message = new MemoryStream(); var buffer = new byte[4096];
        while (true) {
            var received = await socket.ReceiveAsync(buffer.AsMemory(), cancellationToken);
            if (received.MessageType != WebSocketMessageType.Text) throw new InvalidDataException("Expected a timer JSON message.");
            message.Write(buffer, 0, received.Count);
            if (message.Length > 65536) throw new InvalidDataException("Timer message exceeds limit.");
            if (received.EndOfMessage) return JsonSerializer.Deserialize<T>(message.ToArray(), Options) ?? throw new InvalidDataException("Empty timer message.");
        }
    }
}
