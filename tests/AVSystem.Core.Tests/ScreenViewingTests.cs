using System.Buffers.Binary;
using System.Net;
using System.Net.Http.Json;
using System.Net.WebSockets;
using System.Security.Cryptography.X509Certificates;
using AVSystem.Infrastructure.Devices;
using AVSystem.Infrastructure.Timers;

namespace AVSystem.Core.Tests;

public sealed class ScreenViewingTests
{
    private static readonly ScreenMonitor Monitor = new("TEST-MONITOR", "Test-only monitor", 0, 0, 1920, 1080, true);
    private static async Task Until(Func<bool> ready)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(12));
        while (!ready()) await Task.Delay(50, timeout.Token);
    }
    private static HttpClient Client(X509Certificate2 identity, string pin)
    {
        var handler = new HttpClientHandler { UseProxy = false }; handler.ClientCertificates.Add(identity);
        handler.ServerCertificateCustomValidationCallback = (_, cert, _, _) => TimerIdentity.Trusted(cert, pin);
        return new(handler) { Timeout = TimeSpan.FromSeconds(4) };
    }
    [Fact]
    public void Consent_is_separate_peer_and_monitor_specific_revocable_and_bounded()
    {
        var policy = new ScreenPermission(); var id = new string('A',64);
        Assert.False(policy.Granted); Assert.Null(policy.Read(id));
        policy.Allow(id,[Monitor],new(640,2,55));
        var grant = policy.Check(id,new(Monitor.Id,new(1920,15,90)));
        Assert.Equal(new ScreenOptions(640,2,55),grant.Options);
        Assert.Throws<UnauthorizedAccessException>(()=>policy.Check(new string('B',64),new(Monitor.Id,new())));
        Assert.Throws<UnauthorizedAccessException>(()=>policy.Check(id,new("OTHER-MONITOR",new())));
        policy.Revoke(); Assert.True(grant.Token.IsCancellationRequested); Assert.False(policy.Granted);
        Assert.Throws<UnauthorizedAccessException>(()=>policy.Check(id,new(Monitor.Id,new())));
        Assert.Throws<ArgumentException>(()=>new ScreenOptions(4000,60,100).Validate());
    }
    [Fact]
    public void Remote_control_is_separate_default_denied_and_revocation_cancels_held_input()
    {
        var policy = new ControlPermission(); var id = new string('C', 64); var command = new RemoteInput(RemoteInputKind.KeyDown, Monitor.Id, VirtualKey: 0x11);
        Assert.False(policy.Granted); Assert.Null(policy.Read(id)); Assert.Throws<UnauthorizedAccessException>(() => policy.Check(id, command));
        policy.Allow(id, [Monitor.Id]); var token = policy.Check(id, command); Assert.True(policy.Read(id)!.Enabled);
        policy.Revoke(); Assert.True(token.IsCancellationRequested); Assert.False(policy.Granted); Assert.Throws<UnauthorizedAccessException>(() => policy.Check(id, command));
    }
    [Fact]
    public void Remote_input_rejects_unbounded_coordinates_and_keys()
    {
        Assert.Throws<InvalidDataException>(() => new RemoteInput(RemoteInputKind.Move, Monitor.Id, 32768, 0).Validate());
        Assert.Throws<InvalidDataException>(() => new RemoteInput(RemoteInputKind.KeyDown, Monitor.Id).Validate());
        Assert.Throws<InvalidDataException>(() => new RemoteInput(RemoteInputKind.Scroll, Monitor.Id, Delta: 12001).Validate());
    }
    [Fact]
    public void Binary_frames_reject_malformed_lengths_and_dimensions()
    {
        var packet = new ScreenPacket(1,640,360,12,[1,2,3]); var bytes = ScreenWire.Encode(packet); var decoded = ScreenWire.Decode(bytes);
        Assert.Equal(packet.Jpeg,decoded.Jpeg); Assert.Equal(640,decoded.Width);
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(24),10000); Assert.Throws<InvalidDataException>(()=>ScreenWire.Decode(bytes));
        Assert.Throws<InvalidDataException>(()=>ScreenWire.Decode([1,2,3]));
        Assert.Throws<InvalidDataException>(()=>ScreenWire.Encode(packet with { Width=4000 }));
    }
    [Fact]
    public async Task Paired_without_consent_is_denied_and_capture_is_on_demand_with_unchanged_suppression()
    {
        var root=Path.Combine(Path.GetTempPath(),"d3-"+Guid.NewGuid().ToString("N"));var file=Path.Combine(root,"registry.json");
        using var podium=TimerIdentity.Create("D3-test-podium");using var media=TimerIdentity.Create("D3-test-media");using var stranger=TimerIdentity.Create("D3-stranger");
        var registry=new DeviceRegistry(DeviceRole.Podium,file);var id=TimerIdentity.Id(media);registry.Trust(new(id,"Test media",DeviceRole.MediaServer,7445),"https://127.0.0.1:7445");
        var policy=new ScreenPermission();var captures=0;ScreenOptions? observed=null;
        await using var host=new ScreenViewHost(registry,policy,(_,options,_)=>{observed=options;Interlocked.Increment(ref captures);return Task.FromResult(new CapturedScreen([1,2,3],640,360));});
        try
        {
            await host.StartAsync(IPAddress.Loopback,0,podium);using var http=Client(media,TimerIdentity.Id(podium));
            Assert.Equal(HttpStatusCode.Forbidden,(await http.GetAsync(new Uri(host.Address!,"screen/monitors"))).StatusCode);Assert.Equal(0,captures);
            using var untrusted=Client(stranger,TimerIdentity.Id(podium));await Assert.ThrowsAsync<HttpRequestException>(()=>untrusted.GetAsync(new Uri(host.Address!,"screen/monitors")));
            policy.Allow(id,[Monitor],new(640,5,60));
            Assert.Single((await http.GetFromJsonAsync<ScreenManifest>(new Uri(host.Address!,"screen/monitors")))!.Monitors);Assert.Equal(0,captures);
            Assert.Equal(HttpStatusCode.NotFound,(await http.GetAsync(new Uri(host.Address!,"screen/keyboard"))).StatusCode);
            using var socket=new ClientWebSocket();socket.Options.ClientCertificates.Add(media);socket.Options.RemoteCertificateValidationCallback=(_,cert,_,_)=>TimerIdentity.Trusted(cert,TimerIdentity.Id(podium));
            using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(8));
            await socket.ConnectAsync(new UriBuilder(host.Address!){Scheme="wss",Path="/screen/view"}.Uri,timeout.Token);
            var request=ScreenWire.Request(new(Monitor.Id,new(1920,15,90)));
            await socket.SendAsync(request.AsMemory(),WebSocketMessageType.Text,true,timeout.Token);
            var first=ScreenWire.Decode(await ScreenWire.Receive(socket,WebSocketMessageType.Binary,ScreenWire.MaxJpeg+32,timeout.Token));Assert.NotEmpty(first.Jpeg);Assert.Equal(new ScreenOptions(640,5,60),observed);
            await socket.SendAsync(request.AsMemory(),WebSocketMessageType.Text,true,timeout.Token);
            var second=ScreenWire.Decode(await ScreenWire.Receive(socket,WebSocketMessageType.Binary,ScreenWire.MaxJpeg+32,timeout.Token));Assert.Empty(second.Jpeg);Assert.Equal(2,captures);
            policy.Revoke();await Until(()=>host.Active==0);Assert.Equal(2,captures);
            registry.Revoke(id);registry.Trust(new(id,"Test media",DeviceRole.MediaServer,7445),"https://127.0.0.1:7445");
            Assert.Equal(HttpStatusCode.Forbidden,(await http.GetAsync(new Uri(host.Address!,"screen/monitors"))).StatusCode);
        }
        finally{await host.DisposeAsync();File.Delete(file);Directory.Delete(root);}
    }
    [Fact]
    public async Task Viewer_clears_on_loss_recovers_with_consent_and_never_restores_revoked_permission()
    {
        var root=Path.Combine(Path.GetTempPath(),"d3-reconnect-"+Guid.NewGuid().ToString("N"));var file=Path.Combine(root,"registry.json");
        using var podium=TimerIdentity.Create("D3-recovery-podium");using var media=TimerIdentity.Create("D3-recovery-media");var id=TimerIdentity.Id(media);
        var registry=new DeviceRegistry(DeviceRole.Podium,file);registry.Trust(new(id,"Test media",DeviceRole.MediaServer,7445),"https://127.0.0.1:7445");
        var policy=new ScreenPermission();policy.Allow(id,[Monitor],new());registry.AccessRevoked+=_=>policy.Revoke();var count=0;
        Task<CapturedScreen> Capture(ScreenMonitor _,ScreenOptions options,CancellationToken ct){Interlocked.Increment(ref count);return Task.FromResult(new CapturedScreen([1,2,3],640,360));}
        var host=new ScreenViewHost(registry,policy,Capture);await host.StartAsync(IPAddress.Loopback,0,podium);var address=host.Address!;
        await using var viewer=new ScreenViewClient(media,TimerIdentity.Id(podium),()=>address,()=>true);
        try
        {
            await viewer.StartAsync(new(Monitor.Id,new()));await Until(()=>viewer.Latest!=null);var connection=viewer.Latest!.Connection;
            var port=address.Port;await host.DisposeAsync();await Until(()=>viewer.Latest==null);
            host=new(registry,policy,Capture);await host.StartAsync(IPAddress.Loopback,port,podium);
            await Until(()=>viewer.Latest!=null&&viewer.Latest.Connection!=connection);
            registry.Revoke(id);await Until(()=>viewer.Latest==null);var stopped=count;
            registry.Trust(new(id,"Test media",DeviceRole.MediaServer,7445),"https://127.0.0.1:7445");await Task.Delay(1200);Assert.Equal(stopped,count);Assert.False(policy.Granted);
            policy.Allow(id,[Monitor],new());await Until(()=>viewer.Latest!=null);Assert.True(viewer.PayloadBytes>0);
            await viewer.StopAsync();Assert.Null(viewer.Latest);
        }
        finally{await viewer.DisposeAsync();await host.DisposeAsync();File.Delete(file);Directory.Delete(root);}
    }
    [Fact]
    public async Task Two_podium_streams_are_independent_when_one_transport_disconnects()
    {
        var root=Path.Combine(Path.GetTempPath(),"d3-multiple-"+Guid.NewGuid().ToString("N"));
        var fileA=Path.Combine(root,"a.json");var fileB=Path.Combine(root,"b.json");
        using var media=TimerIdentity.Create("D3-multiple-media");using var certA=TimerIdentity.Create("D3-podium-a");using var certB=TimerIdentity.Create("D3-podium-b");
        var id=TimerIdentity.Id(media);var registryA=new DeviceRegistry(DeviceRole.Podium,fileA);var registryB=new DeviceRegistry(DeviceRole.Podium,fileB);
        var descriptor=new DeviceDescriptor(id,"Test-only Media Server",DeviceRole.MediaServer,7445);
        registryA.Trust(descriptor,"https://127.0.0.1:7445");registryB.Trust(descriptor,"https://127.0.0.1:7445");
        var policyA=new ScreenPermission();var policyB=new ScreenPermission();policyA.Allow(id,[Monitor],new());policyB.Allow(id,[Monitor],new());
        Task<CapturedScreen> Capture(ScreenMonitor _,ScreenOptions options,CancellationToken ct)=>Task.FromResult(new CapturedScreen([1,2,3],640,360));
        await using var hostA=new ScreenViewHost(registryA,policyA,Capture);await using var hostB=new ScreenViewHost(registryB,policyB,Capture);
        await hostA.StartAsync(IPAddress.Loopback,0,certA);await hostB.StartAsync(IPAddress.Loopback,0,certB);
        var addressA=hostA.Address!;var addressB=hostB.Address!;
        await using var a=new ScreenViewClient(media,TimerIdentity.Id(certA),()=>addressA,()=>true);
        await using var b=new ScreenViewClient(media,TimerIdentity.Id(certB),()=>addressB,()=>true);
        try
        {
            await a.StartAsync(new(Monitor.Id,new()));await b.StartAsync(new(Monitor.Id,new()));await Until(()=>a.Latest!=null&&b.Latest!=null);
            Assert.NotEqual(a.Latest!.Connection,b.Latest!.Connection);
            await hostA.DisposeAsync();await Until(()=>a.Latest==null);var count=b.Frames;
            await Until(()=>b.Frames>count+2);Assert.NotNull(b.Latest);
        }
        finally{await a.DisposeAsync();await b.DisposeAsync();await hostA.DisposeAsync();await hostB.DisposeAsync();File.Delete(fileA);File.Delete(fileB);Directory.Delete(root);}
    }
}
