using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using AVSystem.Infrastructure.Timers;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Server.Kestrel.Https;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace AVSystem.Infrastructure.Devices;

/// <summary>An untrusted discovery or TLS inspection result awaiting explicit human verification.</summary>
public sealed record DeviceCandidate(DeviceDescriptor Device, string Endpoint);
/// <summary>A client-certificate-bound request for local pairing approval.</summary>
public sealed record PairRequest(DeviceDescriptor Device);
/// <summary>A random, short-lived certificate-bound approval polling capability.</summary>
public sealed record PairTicket(string Ticket);
/// <summary>Local approval status, accessible only with the matching certificate and ticket.</summary>
public sealed record PairState(bool Approved);
public sealed record PendingDevice(DeviceCandidate Candidate, DateTimeOffset RequestedUtc);

// Management-only mutual TLS. Unknown certificates may request local approval, never use trusted routes.
public sealed class DeviceManagement(X509Certificate2 identity, DeviceRole role, DeviceRegistry registry, Func<DeviceTelemetry?>? telemetry = null, Func<int?>? screenPort = null, ILanPresentationTransferReceiver? transferReceiver = null) : IAsyncDisposable
{
    private readonly object gate = new();
    private readonly Dictionary<string, (PendingDevice Peer, string Ticket)> pending = [];
    private readonly Dictionary<string, (DeviceCandidate Candidate, string Ticket)> outgoing = [];
    private readonly CancellationTokenSource stopping = new();
    private sealed record PeerPoll(string Endpoint, CancellationTokenSource Cancel, Task Task);
    private readonly Dictionary<string, PeerPoll> pollers = [];
    private readonly DeviceHealthCache health = new();
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, int> screenPorts = new();
    private WebApplication? host;
    private Task? maintenance;
    private int disposed;
    public string Id => TimerIdentity.Id(identity);
    public DeviceRole Role => role;
    public DeviceRegistry Registry => registry;
    public DeviceHealthReading Health(string id) => registry.Trusted(id) ? health.Read(id) : new(null, false, "Not trusted", null, null, null);
    public Uri? ScreenEndpoint(string id)
    {
        var peer = registry.Snapshot().FirstOrDefault(p => p.Device.Id == id && !p.Revoked && p.Device.Role == DeviceRole.Podium);
        return peer != null && registry.Trusted(id) && screenPorts.TryGetValue(id, out var port) ? new UriBuilder(DeviceRegistry.Address(peer.Endpoint)) { Port = port }.Uri : null;
    }
    public Uri? Address { get; private set; }
    public DeviceDescriptor Description => new(Id, registry.Name, role, Address?.Port ?? 7445);
    public string Status { get; private set; } = "Stopped. No management listener is active.";
    public IReadOnlyList<PendingDevice> Pending { get { lock (gate) { Expire(); return pending.Values.Where(p => !registry.Trusted(p.Peer.Candidate.Device.Id)).Select(p => p.Peer).ToArray(); } } }
    public IReadOnlyList<DeviceCandidate> AwaitingApproval { get { lock (gate) return outgoing.Values.Select(p => p.Candidate).ToArray(); } }
    public async Task StartAsync(IPAddress bind, int port, CancellationToken cancellationToken = default)
    {
        if (host != null || stopping.IsCancellationRequested) throw new InvalidOperationException("Create a new management session before restarting.");
        if (!DeviceRegistry.LanAddress(bind)) throw new ArgumentException("Choose an explicit private LAN IPv4 or loopback address.");
        var builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions { Args = [], EnvironmentName = "Production" });
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(options => {
            options.AddServerHeader = false; options.Limits.MaxRequestBodySize = 4096; options.Limits.MaxConcurrentConnections = 32;
            options.Listen(bind, port, listen => listen.UseHttps(tls => {
                tls.ServerCertificate = identity; tls.ClientCertificateMode = ClientCertificateMode.RequireCertificate;
                tls.ClientCertificateValidation = (cert, _, _) => TimerIdentity.Trusted(cert, TimerIdentity.Id(cert));
            }));
        });
        var app = builder.Build();
        app.Use(async (context, next) => {
            context.Response.Headers.CacheControl = "no-store";
            // Not a browser API: no CORS and no browser-origin requests, even from the LAN.
            if (context.Request.Headers.Origin.Count != 0 || context.Connection.RemoteIpAddress is not { } remote || !DeviceRegistry.LanAddress(remote.MapToIPv4()))
            { context.Response.StatusCode = 403; return; }
            await next(context);
        });
        app.MapGet("/d1/identity", () => Results.Json(Description));
        app.MapPost("/d1/pair", async (HttpContext context) => {
            var cert = await context.Connection.GetClientCertificateAsync();
            if (cert == null) return Results.Unauthorized();
            var peer = await context.Request.ReadFromJsonAsync<PairRequest>();
            if (peer?.Device == null) return Results.BadRequest();
            try { peer.Device.Validate(); } catch (InvalidDataException) { return Results.BadRequest(); }
            var id = TimerIdentity.Id(cert);
            if (peer.Device.Id != id || id == Id || peer.Device.Role == role) return Results.BadRequest();
            lock (gate)
            {
                Expire();
                if (registry.Trusted(id) || pending.ContainsKey(id) || pending.Count >= 16) return Results.Conflict();
                var endpoint = new UriBuilder("https", context.Connection.RemoteIpAddress!.MapToIPv4().ToString(), peer.Device.Port).Uri.AbsoluteUri;
                var ticket = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
                pending[id] = (new(new(peer.Device, endpoint), DateTimeOffset.UtcNow), ticket);
                return Results.Json(new PairTicket(ticket), statusCode: 202);
            }
        });
        app.MapPost("/d1/pair-status", async (HttpContext context) => {
            var cert = await context.Connection.GetClientCertificateAsync();
            var ticket = await context.Request.ReadFromJsonAsync<PairTicket>();
            if (cert == null || ticket == null) return Results.Unauthorized();
            lock (gate)
            {
                Expire(); var id = TimerIdentity.Id(cert);
                if (!pending.TryGetValue(id, out var request) || request.Ticket != ticket.Ticket) return Results.NotFound();
                return Results.Json(new PairState(registry.Trusted(id)));
            }
        });
        app.MapGet("/d1/heartbeat", async (HttpContext context) => {
            var cert = await context.Connection.GetClientCertificateAsync();
            if (cert == null || !registry.Trusted(TimerIdentity.Id(cert))) return Results.Unauthorized();
            registry.Seen(TimerIdentity.Id(cert)); return Results.Json(Description with { Health = telemetry?.Invoke(), ScreenPort = role == DeviceRole.Podium ? screenPort?.Invoke() : null });
        });
        app.MapPost("/d1/revoke", async (HttpContext context) => {
            var cert = await context.Connection.GetClientCertificateAsync();
            if (cert == null || !registry.Trusted(TimerIdentity.Id(cert))) return Results.Unauthorized();
            var id = TimerIdentity.Id(cert); registry.Revoke(id); health.Remove(id); lock (gate) { pending.Remove(id); outgoing.Remove(id); }
            return Results.NoContent();
        });
        if (transferReceiver != null)
        {
            app.MapGet(LanPresentationTransferProtocol.CapabilitiesPath, async (HttpContext context) => {
                if (!TrustedPeer(context, out _)) return Results.Unauthorized();
                return Results.Json(await transferReceiver.CapabilitiesAsync(context.RequestAborted));
            });
            app.MapPost("/d5/transfer/initialize", async (HttpContext context) => {
                if (!TrustedPeer(context, out var peer)) return Results.Unauthorized();
                var metadata = await context.Request.ReadFromJsonAsync<LanTransferMetadata>(context.RequestAborted);
                if (metadata == null) return Results.BadRequest();
                LanTransferInitialization result;
                try { result = await transferReceiver.InitializeAsync(metadata, peer, context.RequestAborted); }
                catch (Exception error) when (error is InvalidDataException or UnauthorizedAccessException or InvalidOperationException or IOException or DbUpdateException)
                { result = new(false, $"Receiver rejected initialization: {error.Message}", null, 0); }
                return Results.Json(result, statusCode: result.Accepted ? 202 : 403);
            });
            app.MapPost("/d5/transfer/{id:guid}/content", async (HttpContext context, Guid id) => {
                if (!TrustedPeer(context, out var peer)) return Results.Unauthorized();
                if (context.Request.ContentLength is > LanPresentationTransferProtocol.DefaultMaximumFileBytes) return Results.BadRequest("Transfer exceeds the configured limit.");
                var metadata = new LanTransferMetadata(id, Guid.Empty, Guid.Empty, Guid.Empty, Guid.Empty, Guid.Empty, Guid.Empty, peer, Id, string.Empty, context.Request.ContentLength ?? 0, "presentation");
                // The receiver reconstructs authoritative metadata from the durable initialized attempt.
                LanTransferReceipt result;
                try { result = await transferReceiver.ReceiveAsync(metadata, peer, context.Request.Body, context.Request.ContentLength, context.RequestAborted); }
                catch (Exception error) when (error is InvalidDataException or UnauthorizedAccessException or InvalidOperationException or IOException or DbUpdateException)
                { result = new(false, false, false, null, 0, null, $"Receiver rejected content: {error.Message}"); }
                return Results.Json(result, statusCode: result.Accepted ? 200 : 422);
            });
            app.MapPost("/d5/transfer/{id:guid}/finalize", async (HttpContext context, Guid id) => {
                if (!TrustedPeer(context, out var peer)) return Results.Unauthorized();
                var result = await transferReceiver.FinalizeAsync(id, peer, context.RequestAborted);
                return Results.Json(result, statusCode: result.Accepted ? 200 : 422);
            });
            app.MapGet("/d5/transfer/{id:guid}/reconcile", async (HttpContext context, Guid id) => {
                if (!TrustedPeer(context, out var peer)) return Results.Unauthorized();
                return Results.Json(await transferReceiver.ReconcileAsync(id, peer, context.RequestAborted));
            });
            app.MapPost("/d5/transfer/{id:guid}/cancel", async (HttpContext context, Guid id) => {
                if (!TrustedPeer(context, out var peer)) return Results.Unauthorized();
                await transferReceiver.CancelAsync(id, peer, context.RequestAborted); return Results.NoContent();
            });
        }
        try { await app.StartAsync(cancellationToken).ConfigureAwait(false); host = app; Address = new(app.Urls.Single()); maintenance = Task.Run(() => MaintainAsync(stopping.Token)); Status = "Management online. Discovery never grants trust or timer/output permissions."; }
        catch { await app.DisposeAsync().ConfigureAwait(false); throw; }
    }
    private bool TrustedPeer(HttpContext context, out string peer)
    {
        peer = string.Empty;
        var certificate = context.Connection.GetClientCertificateAsync().GetAwaiter().GetResult();
        if (certificate == null) return false;
        peer = TimerIdentity.Id(certificate);
        return registry.Trusted(peer) && peer != Id;
    }
    private void Expire()
    {
        foreach (var id in pending.Where(p => DateTimeOffset.UtcNow - p.Value.Peer.RequestedUtc > TimeSpan.FromMinutes(2)).Select(p => p.Key).ToArray()) pending.Remove(id);
    }
    public void Approve(string id)
    {
        lock (gate)
        {
            Expire();
            if (!pending.TryGetValue(id, out var request)) throw new InvalidOperationException("Pairing request expired or was rejected.");
            if (role == DeviceRole.Podium && registry.Snapshot().Any(d => !d.Revoked && d.Device.Role == DeviceRole.MediaServer && d.Device.Id != id))
                throw new InvalidOperationException("Unpair the existing Media Server before approving another controller.");
            registry.Trust(request.Peer.Candidate.Device, request.Peer.Candidate.Endpoint);
        }
    }
    public void Reject(string id) { lock (gate) { pending.Remove(id); } }
    private HttpClient Client(string? expected, Action<string>? observed = null)
    {
        var handler = new HttpClientHandler { AllowAutoRedirect = false, UseProxy = false }; handler.ClientCertificates.Add(identity);
        handler.ServerCertificateCustomValidationCallback = (_, cert, _, _) => {
            if (cert == null) return false;
            var id = TimerIdentity.Id(cert); observed?.Invoke(id);
            return TimerIdentity.Trusted(cert, expected ?? id);
        };
        return new(handler) { Timeout = TimeSpan.FromSeconds(3), MaxResponseContentBufferSize = 65536 };
    }
    public async Task<DeviceCandidate> ProbeAsync(string endpoint, CancellationToken cancellationToken = default)
    {
        var address = DeviceRegistry.Address(endpoint); string? observed = null;
        using var client = Client(null, value => observed = value);
        var description = await client.GetFromJsonAsync<DeviceDescriptor>(new Uri(address, "d1/identity"), cancellationToken) ?? throw new InvalidDataException("No compatible device.");
        description.Validate();
        if (description.Id != observed || description.Id == Id || description.Role == role || description.Port != address.Port) throw new InvalidDataException("Device identity, role or endpoint does not match.");
        return new(description with { Health = null }, address.AbsoluteUri);
    }
    public async Task RequestPairAsync(DeviceCandidate peer, CancellationToken cancellationToken = default)
    {
        if (Address == null) throw new InvalidOperationException("Start management before requesting pairing.");
        peer.Device.Validate(); var endpoint = DeviceRegistry.Address(peer.Endpoint);
        if (peer.Device.Id == Id || peer.Device.Role == role) throw new ArgumentException("Pair opposite device roles only.");
        lock (gate) { if (outgoing.Count >= 16) throw new InvalidOperationException("Too many pending pairing requests."); }
        using var client = Client(peer.Device.Id);
        using var response = await client.PostAsJsonAsync(new Uri(endpoint, "d1/pair"), new PairRequest(Description), cancellationToken);
        response.EnsureSuccessStatusCode();
        var ticket = await response.Content.ReadFromJsonAsync<PairTicket>(cancellationToken) ?? throw new InvalidDataException("No approval ticket.");
        lock (gate) outgoing[peer.Device.Id] = (peer, ticket.Ticket);
        Status = "Pairing requested. The other device must verify your fingerprint and approve locally.";
    }
    public async Task UnpairAsync(string id)
    {
        var peer = registry.Snapshot().FirstOrDefault(d => d.Device.Id == id);
        // Revoke locally first, even when the remote endpoint is offline.
        registry.Revoke(id); health.Remove(id); lock (gate) { pending.Remove(id); outgoing.Remove(id); }
        if (peer == null) return;
        try { using var client = Client(id); using var response = await client.PostAsync(new Uri(DeviceRegistry.Address(peer.Endpoint), "d1/revoke"), null); }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException) { }
        Status = "Access revoked locally. Offline peers may retain their record, but cannot authenticate trusted operations here.";
    }
    private async Task MaintainAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            (DeviceCandidate Candidate, string Ticket)[] requests;
            lock (gate) { Expire(); requests = outgoing.Values.ToArray(); }
            foreach (var request in requests)
            {
                try
                {
                    using var client = Client(request.Candidate.Device.Id);
                    using var response = await client.PostAsJsonAsync(new Uri(DeviceRegistry.Address(request.Candidate.Endpoint), "d1/pair-status"), new PairTicket(request.Ticket), ct);
                    if (response.StatusCode == HttpStatusCode.NotFound) { lock (gate) { if (outgoing.TryGetValue(request.Candidate.Device.Id, out var current) && current.Ticket == request.Ticket) outgoing.Remove(request.Candidate.Device.Id); } continue; }
                    response.EnsureSuccessStatusCode();
                    var state = await response.Content.ReadFromJsonAsync<PairState>(ct);
                    if (state?.Approved == true)
                    {
                        lock (gate)
                        {
                            if (!outgoing.TryGetValue(request.Candidate.Device.Id, out var current) || current.Ticket != request.Ticket) continue;
                            if (role == DeviceRole.Podium && registry.Snapshot().Any(d => !d.Revoked && d.Device.Role == DeviceRole.MediaServer && d.Device.Id != request.Candidate.Device.Id)) continue;
                            registry.Trust(request.Candidate.Device, request.Candidate.Endpoint); outgoing.Remove(request.Candidate.Device.Id);
                        }
                    }
                }
                catch (Exception e) when (e is HttpRequestException or OperationCanceledException or System.Text.Json.JsonException or IOException) { }
            }
            // One sequential, reusable connection per peer; an offline Podium cannot stall another Podium.
            var peers = registry.Snapshot().Where(d => !d.Revoked && registry.Trusted(d.Device.Id)).ToDictionary(d => d.Device.Id);
            foreach (var id in pollers.Keys.ToArray())
                if (!peers.TryGetValue(id, out var peer) || peer.Endpoint != pollers[id].Endpoint || pollers[id].Task.IsCompleted)
                { var old = pollers[id]; old.Cancel.Cancel(); await old.Task.ConfigureAwait(false); old.Cancel.Dispose(); pollers.Remove(id); if (!peers.ContainsKey(id)) health.Remove(id); }
            foreach (var peer in peers.Values)
                if (!pollers.ContainsKey(peer.Device.Id))
                {
                    var cancel = CancellationTokenSource.CreateLinkedTokenSource(ct);
                    pollers[peer.Device.Id] = new(peer.Endpoint, cancel, Task.Run(() => PollPeerAsync(peer, cancel.Token)));
                }
            try { await Task.Delay(2000, ct); } catch (OperationCanceledException) { }
        }
        foreach (var poll in pollers.Values) poll.Cancel.Cancel();
        await Task.WhenAll(pollers.Values.Select(p => p.Task)).ConfigureAwait(false);
        foreach (var poll in pollers.Values) poll.Cancel.Dispose();
        pollers.Clear();
    }
    private async Task PollPeerAsync(TrustedDevice peer, CancellationToken ct)
    {
        using var client = Client(peer.Device.Id);
        var endpoint = new Uri(DeviceRegistry.Address(peer.Endpoint), "d1/heartbeat");
        while (!ct.IsCancellationRequested && registry.Trusted(peer.Device.Id))
        {
            try
            {
                var watch = System.Diagnostics.Stopwatch.StartNew();
                var remote = await client.GetFromJsonAsync<DeviceDescriptor>(endpoint, ct);
                watch.Stop();
                if (remote?.Id != peer.Device.Id) throw new InvalidDataException("Heartbeat identity mismatch.");
                remote.Validate(); remote.Health?.Validate();
                if (!registry.Trusted(peer.Device.Id)) break;
                registry.Seen(peer.Device.Id, remote);
                if (remote.ScreenPort is > 0 and <= 65535) screenPorts[peer.Device.Id] = remote.ScreenPort.Value; else screenPorts.TryRemove(peer.Device.Id, out _);
                if (remote.Health != null) health.Record(peer.Device.Id, remote.Health, watch.Elapsed.TotalMilliseconds);
                else health.Remove(peer.Device.Id); // D1 peers remain connected, but report health as unavailable.
            }
            catch (Exception e) when (e is HttpRequestException or OperationCanceledException or System.Text.Json.JsonException or IOException) { health.Failed(peer.Device.Id); }
            try { await Task.Delay(2000, ct); } catch (OperationCanceledException) { }
        }
    }
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref disposed, 1) != 0) return;
        stopping.Cancel();
        await Task.Run(async () => {
            if (host != null) { using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(4)); try { await host.StopAsync(timeout.Token).ConfigureAwait(false); } catch (OperationCanceledException) { } await host.DisposeAsync().ConfigureAwait(false); host = null; }
            if (maintenance != null) await maintenance.ConfigureAwait(false);
        }).ConfigureAwait(false);
        registry.Flush(); Address = null;
    }
}
