using System.Net;
using AVSystem.Infrastructure.Devices;

namespace AVSystem.Core.Tests;

public sealed class DeviceConnectivityTests
{
    [Fact]
    public async Task Internet_probe_failure_does_not_invalidate_an_authenticated_lan_heartbeat()
    {
        using var http = new HttpClient(new Probe(_ => throw new HttpRequestException(HttpRequestError.NameResolutionError)));
        var internet = await DeviceConnectivity.ProbeInternetAsync(http, new("https://probe.example/"), default);
        var network = new DeviceConnectivity(DeviceConnection.PeerLan(true, true, 4), internet);
        Assert.Equal(DeviceConnectionState.Degraded, network.Internet.State);
        Assert.Equal("DNS resolution failed", network.Internet.Detail);
        Assert.Equal(DeviceConnectionState.Connected, network.Lan.State);
        Assert.Equal(DeviceConnectionState.Disconnected, DeviceConnection.PeerLan(false, true, null).State);
        Assert.Equal(DeviceConnectionState.Unknown, DeviceConnection.PeerLan(false, false, null).State);
    }

    [Theory]
    [InlineData(HttpStatusCode.NoContent, DeviceConnectionState.Connected)]
    [InlineData(HttpStatusCode.Redirect, DeviceConnectionState.Degraded)]
    [InlineData(HttpStatusCode.ServiceUnavailable, DeviceConnectionState.Degraded)]
    public async Task Https_probe_requires_expected_response(HttpStatusCode code, DeviceConnectionState expected)
    {
        using var http = new HttpClient(new Probe(_ => new(code)));
        Assert.Equal(expected, (await DeviceConnectivity.ProbeInternetAsync(http, new("https://probe.example/"), default)).State);
    }

    private sealed class Probe(Func<HttpRequestMessage, HttpResponseMessage> reply) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(reply(request));
    }
}
