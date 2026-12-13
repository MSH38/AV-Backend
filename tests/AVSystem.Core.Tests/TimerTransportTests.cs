using System.Net;
using System.Net.WebSockets;
using System.Security.Cryptography.X509Certificates;
using AVSystem.Core.Timers;
using AVSystem.Infrastructure.Timers;
namespace AVSystem.Core.Tests;

public sealed class TimerTransportTests
{
    private static TimerFrame Frame(string authority) => new(authority, Guid.NewGuid(), 1, "test/hall", "talk", new(TimerRunState.Running, TimeSpan.FromSeconds(10), TimeSpan.Zero, TimerCue.Normal), TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(1), true, DateTimeOffset.UtcNow);
    private static ClientWebSocket Client(X509Certificate2? client, string server)
    {
        var socket = new ClientWebSocket(); if (client != null) socket.Options.ClientCertificates.Add(client);
        socket.Options.RemoteCertificateValidationCallback = (_, certificate, _, _) => TimerIdentity.Trusted(certificate, server); return socket;
    }
    private static Uri Address(TimerReceiverHost host) => new(host.Addresses.Single().Replace("https://", "wss://") + "/timer");
    [Fact] public async Task Actual_mutual_TLS_socket_applies_and_acknowledges_state_and_rejects_duplicate()
    {
        using var server = TimerIdentity.Create("test-receiver"); using var sender = TimerIdentity.Create("test-authority");
        var receiver = new TimerReplica("test/hall", TimerIdentity.Id(sender));
        await using var host = new TimerReceiverHost(true);
        await host.Start(IPAddress.Loopback, 0, server, TimerIdentity.Id(sender), frame => Task.FromResult(new TimerReceiverReport(frame.Version, receiver.Apply(frame), "test renderer not attached", [], 0, DateTimeOffset.UtcNow)), receiver.BeginConnection, receiver.Disconnect);
        using var socket = Client(sender, TimerIdentity.Id(server)); using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        await socket.ConnectAsync(Address(host), timeout.Token); var message = Frame(TimerIdentity.Id(sender));
        await TimerWire.Send(socket, message, timeout.Token); Assert.True((await TimerWire.Receive<TimerReceiverReport>(socket, timeout.Token)).Accepted);
        await TimerWire.Send(socket, message, timeout.Token); Assert.False((await TimerWire.Receive<TimerReceiverReport>(socket, timeout.Token)).Accepted);
        Assert.Equal(1, receiver.Read()!.Version);
        socket.Abort();
    }
    [Theory] [InlineData(false)] [InlineData(true)]
    public async Task No_certificate_or_wrong_certificate_cannot_connect(bool wrong)
    {
        using var server = TimerIdentity.Create("test-receiver"); using var trusted = TimerIdentity.Create("trusted-authority"); using var attacker = TimerIdentity.Create("untrusted-device");
        await using var host = new TimerReceiverHost(); var called = false;
        await host.Start(IPAddress.Loopback, 0, server, TimerIdentity.Id(trusted), frame => { called = true; return Task.FromResult(new TimerReceiverReport(frame.Version, true, "", [], 0, DateTimeOffset.UtcNow)); }, () => { }, () => { });
        using var socket = Client(wrong ? attacker : null, TimerIdentity.Id(server)); using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(6));
        await Assert.ThrowsAnyAsync<Exception>(() => socket.ConnectAsync(Address(host), timeout.Token)); Assert.False(called);
    }
    [Fact] public async Task Wrong_server_pin_is_rejected_by_sender()
    {
        using var server = TimerIdentity.Create("receiver"); using var sender = TimerIdentity.Create("sender"); using var other = TimerIdentity.Create("wrong-pin");
        await using var host = new TimerReceiverHost();
        await host.Start(IPAddress.Loopback, 0, server, TimerIdentity.Id(sender), frame => Task.FromResult(new TimerReceiverReport(frame.Version, true, "", [], 0, DateTimeOffset.UtcNow)), () => { }, () => { });
        using var socket = Client(sender, TimerIdentity.Id(other)); using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(6));
        await Assert.ThrowsAnyAsync<Exception>(() => socket.ConnectAsync(Address(host), timeout.Token));
    }
    [Fact] public async Task Competing_trusted_session_and_non_timer_endpoint_are_rejected()
    {
        using var server = TimerIdentity.Create("receiver"); using var sender = TimerIdentity.Create("sender");
        await using var host = new TimerReceiverHost();
        await host.Start(IPAddress.Loopback, 0, server, TimerIdentity.Id(sender), frame => Task.FromResult(new TimerReceiverReport(frame.Version, true, "", [], 0, DateTimeOffset.UtcNow)), () => { }, () => { });
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        using var first = Client(sender, TimerIdentity.Id(server)); await first.ConnectAsync(Address(host), timeout.Token);
        using var second = Client(sender, TimerIdentity.Id(server)); await Assert.ThrowsAnyAsync<Exception>(() => second.ConnectAsync(Address(host), timeout.Token));
        using var control = Client(sender, TimerIdentity.Id(server)); await Assert.ThrowsAnyAsync<Exception>(() => control.ConnectAsync(new Uri(Address(host).AbsoluteUri.Replace("/timer", "/keyboard")), timeout.Token));
        first.Abort();
    }
    [Fact] public async Task Real_sender_reconnects_and_reconciles_without_restarting_authority()
    {
        using var server = TimerIdentity.Create("receiver"); using var sender = TimerIdentity.Create("sender");
        var receiver = new TimerReplica("test/hall", TimerIdentity.Id(sender)); var authority = new PresentationTimer(); authority.Start();
        var host = new TimerReceiverHost();
        Task<TimerReceiverReport> Apply(TimerFrame frame) => Task.FromResult(new TimerReceiverReport(frame.Version, receiver.Apply(frame), "", [], 0, DateTimeOffset.UtcNow));
        await host.Start(IPAddress.Loopback, 0, server, TimerIdentity.Id(sender), Apply, receiver.BeginConnection, receiver.Disconnect);
        var endpoint = Address(host); long version = 0; var session = Guid.NewGuid();
        var first = new TaskCompletionSource<TimerReceiverReport>(TaskCreationOptions.RunContinuationsAsynchronously);
        var second = new TaskCompletionSource<TimerReceiverReport>(TaskCreationOptions.RunContinuationsAsynchronously);
        var afterRestart = false;
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(25));
        var sending = TimerSender.Run(endpoint, sender, TimerIdentity.Id(server), () => Task.FromResult(new TimerFrame(TimerIdentity.Id(sender), session, Interlocked.Increment(ref version), "test/hall", "talk", authority.Read(), authority.Settings.Warning, authority.Settings.Critical, true, DateTimeOffset.UtcNow)),
            report => { if (afterRestart) second.TrySetResult(report); else first.TrySetResult(report); }, _ => { }, cancellation.Token);
        try {
            var before = await first.Task.WaitAsync(TimeSpan.FromSeconds(10)); var remaining = receiver.Read()!.Reading.Remaining;
            await host.DisposeAsync(); Assert.True(receiver.Read()!.Stale); await Task.Delay(1200);
            host = new(); afterRestart = true;
            await host.Start(IPAddress.Loopback, endpoint.Port, server, TimerIdentity.Id(sender), Apply, receiver.BeginConnection, receiver.Disconnect);
            var ack = await second.Task.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.True(ack.Version > before.Version); Assert.True(receiver.Read()!.Reading.Remaining < remaining);
            Assert.Equal(TimerRunState.Running, authority.Read().State);
        }
        finally { cancellation.Cancel(); try { await sending; } catch (OperationCanceledException) { } await host.DisposeAsync(); }
    }
}
