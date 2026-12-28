using System.Diagnostics;
using System.Net.NetworkInformation;

namespace AVSystem.Infrastructure.Devices;

public enum DeviceConnectionState { Unknown, Connected, Degraded, Disconnected }

public sealed record DeviceConnection(DeviceConnectionState State = DeviceConnectionState.Unknown, string Detail = "")
{
    public static DeviceConnection PeerLan(bool connected, bool monitoring, double? milliseconds) => connected
        ? new(DeviceConnectionState.Connected, milliseconds is double rtt ? $"Authenticated peer · {rtt:F1} ms" : "Authenticated peer")
        : monitoring ? new(DeviceConnectionState.Disconnected, "No current peer heartbeat") : new(Detail: "Peer monitoring stopped");
}

public sealed record DeviceConnectivity(DeviceConnection Lan, DeviceConnection Internet)
{
    public static DeviceConnectivity Unknown { get; } = new(new(), new());

    internal void Validate()
    {
        foreach (var status in new[] { Lan, Internet })
            if (status is null || !Enum.IsDefined(status.State) || status.Detail is null || status.Detail.Length > 160)
                throw new InvalidDataException("Invalid connectivity observation.");
    }

    internal static DeviceConnection LocalLink()
    {
        try
        {
            var adapters = NetworkInterface.GetAllNetworkInterfaces().Where(n => n.NetworkInterfaceType is
                NetworkInterfaceType.Ethernet or NetworkInterfaceType.GigabitEthernet or NetworkInterfaceType.Wireless80211).ToArray();
            var active = adapters.FirstOrDefault(n => n.OperationalStatus == OperationalStatus.Up);
            if (active is null) return adapters.Length == 0 ? new(Detail: "No supported adapter observed") :
                new(DeviceConnectionState.Disconnected, "No active Ethernet or Wi-Fi link");
            var type = active.NetworkInterfaceType == NetworkInterfaceType.Wireless80211 ? "Wi-Fi" : "Ethernet";
            var speed = active.Speed > 0 ? $" · {active.Speed / 1_000_000d:0.#} Mbps link" : "";
            return new(Detail: $"{type} link up{speed}; reachability unverified");
        }
        catch (NetworkInformationException) { return new(Detail: "Adapter state unavailable"); }
    }

    public static async Task<DeviceConnection> ProbeInternetAsync(HttpClient client, Uri endpoint, CancellationToken cancellationToken)
    {
        if (!endpoint.IsAbsoluteUri || endpoint.Scheme != Uri.UriSchemeHttps || endpoint.UserInfo.Length != 0)
            return new(Detail: "HTTPS probe is not configured");
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(3));
        var elapsed = Stopwatch.StartNew();
        try
        {
            using var reply = await client.GetAsync(endpoint, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false);
            return reply.StatusCode == System.Net.HttpStatusCode.NoContent
                ? new(DeviceConnectionState.Connected, $"HTTPS probe · {elapsed.ElapsedMilliseconds} ms")
                : new(DeviceConnectionState.Degraded, $"Endpoint responded with HTTP {(int)reply.StatusCode}; expected 204");
        }
        catch (HttpRequestException e) when (e.HttpRequestError == HttpRequestError.NameResolutionError)
        { return new(DeviceConnectionState.Degraded, "DNS resolution failed"); }
        catch (HttpRequestException) { return new(Detail: "HTTPS endpoint unreachable"); }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        { return new(Detail: "HTTPS endpoint timed out"); }
    }
}
