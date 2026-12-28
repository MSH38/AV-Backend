using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text.Json;

namespace AVSystem.Infrastructure.Devices;

public sealed record DiscoveryPacket(string Magic, int Version, string Kind, string Nonce, DeviceDescriptor? Device);

// Bounded, untrusted discovery hints only. Every candidate must subsequently prove its TLS identity and be approved.
public sealed class DeviceDiscovery : IAsyncDisposable
{
    public const int DiscoveryPort = 7444;
    private UdpClient? listener;
    private Task? receive;
    private readonly CancellationTokenSource stopping = new();
    public static IPAddress[] Interfaces() => NetworkInterface.GetAllNetworkInterfaces()
        .Where(n => n.OperationalStatus == OperationalStatus.Up)
        .SelectMany(n => n.GetIPProperties().UnicastAddresses).Select(a => a.Address)
        .Where(DeviceRegistry.LanAddress).Append(IPAddress.Loopback).Distinct().ToArray();
    public static bool Compatible(DiscoveryPacket? packet) => packet is { Magic: "TECHNITE_AV_D1", Version: 1 } &&
        packet.Kind is "query" or "reply" && packet.Nonce != null && packet.Nonce.Length == 32 && packet.Nonce.All(Uri.IsHexDigit);
    public void Start(IPAddress address, Func<DeviceDescriptor> description, int port = DiscoveryPort)
    {
        if (listener != null) throw new InvalidOperationException("Discovery already running.");
        // Binding to the selected NIC's unicast address can drop broadcast packets on Windows.
        // Receive on IPv4 wildcard but reply only on the explicitly selected LAN subnet.
        var udp = new UdpClient(AddressFamily.InterNetwork);
        udp.Client.ExclusiveAddressUse = false; udp.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
        try { udp.Client.Bind(new IPEndPoint(IPAddress.Any, port)); listener = udp; }
        catch { udp.Dispose(); throw; }
        var subnet = NetworkInterface.GetAllNetworkInterfaces().SelectMany(n => n.GetIPProperties().UnicastAddresses)
            .FirstOrDefault(a => a.Address.Equals(address))?.IPv4Mask ?? IPAddress.Parse("255.0.0.0");
        receive = Task.Run(async () => {
            var recent = new Dictionary<string, DateTimeOffset>();
            while (!stopping.IsCancellationRequested)
            {
                try
                {
                    var message = await udp.ReceiveAsync(stopping.Token);
                    if (message.Buffer.Length > 2048 || !SameSubnet(address, message.RemoteEndPoint.Address, subnet)) continue;
                    var packet = JsonSerializer.Deserialize<DiscoveryPacket>(message.Buffer);
                    if (!Compatible(packet) || packet!.Kind != "query") continue;
                    var key = message.RemoteEndPoint.Address.ToString(); var now = DateTimeOffset.UtcNow;
                    if (recent.TryGetValue(key, out var last) && now - last < TimeSpan.FromSeconds(1)) continue;
                    if (recent.Count >= 128) recent.Clear(); recent[key] = now;
                    var bytes = JsonSerializer.SerializeToUtf8Bytes(new DiscoveryPacket("TECHNITE_AV_D1", 1, "reply", packet.Nonce, description()));
                    await udp.SendAsync(bytes, message.RemoteEndPoint, stopping.Token);
                }
                catch (Exception e) when (e is JsonException or SocketException or OperationCanceledException or InvalidDataException) { }
            }
        });
    }
    public static bool SameSubnet(IPAddress local, IPAddress remote, IPAddress mask)
    {
        var a = local.GetAddressBytes(); var b = remote.GetAddressBytes(); var m = mask.GetAddressBytes();
        return a.Length == 4 && b.Length == 4 && m.Length == 4 && Enumerable.Range(0, 4).All(i => (a[i] & m[i]) == (b[i] & m[i]));
    }
    public static async Task<IReadOnlyList<DeviceCandidate>> ScanAsync(IPAddress local, CancellationToken ct = default, int port = DiscoveryPort, IPAddress? destination = null)
    {
        using var udp = new UdpClient(new IPEndPoint(local, 0)); udp.EnableBroadcast = true;
        var nonce = Guid.NewGuid().ToString("N");
        var address = NetworkInterface.GetAllNetworkInterfaces().SelectMany(n => n.GetIPProperties().UnicastAddresses).FirstOrDefault(a => a.Address.Equals(local));
        var mask = address?.IPv4Mask ?? IPAddress.Parse("255.0.0.0");
        var bytes = local.GetAddressBytes(); var bits = mask.GetAddressBytes();
        var broadcast = destination ?? (IPAddress.IsLoopback(local) ? IPAddress.Loopback : new IPAddress(Enumerable.Range(0, 4).Select(i => (byte)(bytes[i] | ~bits[i])).ToArray()));
        var request = JsonSerializer.SerializeToUtf8Bytes(new DiscoveryPacket("TECHNITE_AV_D1", 1, "query", nonce, null));
        await udp.SendAsync(request, new IPEndPoint(broadcast, port), ct);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct); timeout.CancelAfter(TimeSpan.FromSeconds(2));
        var found = new Dictionary<string, DeviceCandidate>();
        try
        {
            while (!timeout.IsCancellationRequested && found.Count < 64)
            {
                UdpReceiveResult response;
                try { response = await udp.ReceiveAsync(timeout.Token); }
                catch (SocketException error) when (error.SocketErrorCode is SocketError.ConnectionReset or SocketError.ConnectionRefused)
                {
                    // A UDP port-unreachable response (notably on Windows loopback)
                    // means no listener answered this probe, not adapter failure.
                    continue;
                }
                if (response.Buffer.Length > 2048 || !SameSubnet(local, response.RemoteEndPoint.Address, mask)) continue;
                try
                {
                    var packet = JsonSerializer.Deserialize<DiscoveryPacket>(response.Buffer);
                    if (!Compatible(packet) || packet!.Kind != "reply" || packet.Nonce != nonce || packet.Device == null) continue;
                    packet.Device.Validate();
                    found[packet.Device.Id] = new(packet.Device, new UriBuilder("https", response.RemoteEndPoint.Address.ToString(), packet.Device.Port).Uri.AbsoluteUri);
                }
                catch (Exception e) when (e is JsonException or InvalidDataException) { }
            }
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { }
        return found.Values.ToArray();
    }
    public async ValueTask DisposeAsync()
    {
        stopping.Cancel();
        if (receive != null) await receive.ConfigureAwait(false);
        listener?.Dispose(); listener = null;
    }
}
