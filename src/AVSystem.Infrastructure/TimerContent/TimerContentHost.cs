using System.Net;
using System.Reflection;
using AVSystem.Core.Timers;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.Logging;

namespace AVSystem.Infrastructure.TimerContent;

/// <summary>Offline loopback content only. No timer commands, OBS commands, LAN listeners or audio.</summary>
public sealed class TimerContentHost(TimerBrowserContent content, TimerSourceKeys keys, AVSystem.Core.Speakers.SpeakerContent? speakers = null) : IAsyncDisposable
{
    private WebApplication? app;
    public Uri? Address { get; private set; }
    public string SourceUrl(bool presenter) => Address is { } address ? keys.SourceUrl(address, presenter) : "";

    public string SpeakerUrl => Address is { } address ? keys.SpeakerUrl(address) : "";
    public async Task StartAsync(int port = 4460, CancellationToken cancellationToken = default)
    {
        if (app != null) throw new InvalidOperationException("Timer sources already running.");
        if (port is < 0 or > 65535) throw new ArgumentOutOfRangeException(nameof(port));
        var builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions { Args = [], EnvironmentName = "Production" });
        builder.Logging.ClearProviders(); // Never log request URLs, capability headers or connection secrets.
        builder.WebHost.ConfigureKestrel(options =>
        {
            options.AddServerHeader = false;
            options.Limits.MaxRequestBodySize = 0;
            options.Limits.MaxConcurrentConnections = 32;
            options.Listen(IPAddress.Loopback, port);
        });
        var host = builder.Build();
        host.Use(async (context, next) =>
        {
            var response = context.Response;
            response.Headers.CacheControl = "no-store";
            response.Headers["Referrer-Policy"] = "no-referrer";
            response.Headers["X-Content-Type-Options"] = "nosniff";
            response.Headers["Content-Security-Policy"] = "default-src 'none'; script-src 'self'; style-src 'self' 'unsafe-inline'; font-src 'self'; connect-src 'self'; frame-ancestors 'none'; base-uri 'none'; form-action 'none'";
            // Numeric host check rejects DNS rebinding, even though the socket is loopback-only.
            var origin = context.Request.Headers.Origin.ToString();
            if (context.Request.Host.Host != "127.0.0.1" || context.Connection.RemoteIpAddress is not { } remote || !IPAddress.IsLoopback(remote)
                || origin.Length != 0 && origin != "http://" + context.Request.Host.Value)
            { response.StatusCode = 403; return; }
            if (!HttpMethods.IsGet(context.Request.Method)) { response.StatusCode = 405; return; }
            await next(context);
        });
        MapTimerContent(host);
        host.MapGet("/speaker", () => TypedResults.Content("<!doctype html><html><head><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width,initial-scale=1\"><title>Public speaker</title><link rel=\"stylesheet\" href=\"/assets/speaker.css\"><script defer src=\"/assets/speaker.js\"></script></head><body><main id=\"speaker\" hidden></main></body></html>", "text/html; charset=utf-8"));
        host.MapGet("/speaker/state", (HttpContext context) =>
        {
            var auth = context.Request.Headers.Authorization.ToString();
            if (!auth.StartsWith("Bearer ", StringComparison.Ordinal) || !keys.AuthorizeSpeaker(auth[7..])) return Results.Unauthorized();
            return Results.Json(speakers?.Read() ?? new AVSystem.Core.Speakers.SpeakerSample(null, new(), true));
        });
        host.MapGet("/assets/speaker.js", () => TypedResults.Bytes(Asset("speaker.js"), "text/javascript; charset=utf-8"));
        host.MapGet("/assets/speaker.css", () => TypedResults.Bytes(Asset("speaker.css"), "text/css; charset=utf-8"));
        try
        {
            await host.StartAsync(cancellationToken).ConfigureAwait(false);
            Address = new Uri(host.Urls.Single());
            app = host;
        }
        catch { await host.DisposeAsync().ConfigureAwait(false); throw; }
    }

    private void MapTimerContent(WebApplication host)
    {
        foreach (var role in new[] { "presenter", "audience" })
        {
            var presenter = role == "presenter";
            host.MapGet("/" + role, () => TypedResults.Content(Page(presenter), "text/html; charset=utf-8"));
            host.MapGet("/" + role + "/state", Results<JsonHttpResult<object>, UnauthorizedHttpResult> (HttpContext context) =>
            {
                var authorization = context.Request.Headers.Authorization.ToString();
                if (!authorization.StartsWith("Bearer ", StringComparison.Ordinal) || !keys.Authorize(presenter, authorization[7..]))
                    return TypedResults.Unauthorized();
                return TypedResults.Json(content.Read(presenter));
            });
        }
        host.MapGet("/assets/timer.js", () => TypedResults.Bytes(Asset("timer.js"), "text/javascript; charset=utf-8"));
        host.MapGet("/assets/timer.css", () => TypedResults.Bytes(Asset("timer.css"), "text/css; charset=utf-8"));
        host.MapGet("/assets/manrope.ttf", () => TypedResults.Bytes(Asset("manrope.ttf"), "font/ttf"));
        host.MapGet("/assets/font-license.txt", () => TypedResults.Bytes(Asset("font-license.txt"), "text/plain; charset=utf-8"));
    }

    private static string Page(bool presenter) => "<!doctype html><html lang=\"en\"><head><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width,initial-scale=1\"><title>" +
        (presenter ? "Presenter timer" : "Audience timer") + "</title><link rel=\"stylesheet\" href=\"/assets/timer.css\"><script defer src=\"/assets/timer.js\"></script></head><body data-role=\"" +
        (presenter ? "presenter" : "audience") + "\"><main id=\"frame\"><div id=\"digits\">--:--</div>" +
        (presenter ? "<div id=\"cue\"></div><div id=\"stale\">STALE — waiting for Media Server</div>" : "") + "</main></body></html>";

    private static byte[] Asset(string name)
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("TimerContent." + name)
            ?? throw new InvalidOperationException("Bundled timer asset missing.");
        using var bytes = new MemoryStream(); stream.CopyTo(bytes); return bytes.ToArray();
    }

    public async ValueTask DisposeAsync()
    {
        var host = app; app = null; Address = null;
        if (host == null) return;
        // WPF Exit is synchronous and cannot pump dispatcher continuations. ASP.NET
        // host teardown can capture its caller's context internally, so enter the
        // entire teardown on the pool, not just this method's await continuation.
        await Task.Run(async () =>
        {
            try
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
                try { await host.StopAsync(timeout.Token).ConfigureAwait(false); }
                catch (OperationCanceledException) when (timeout.IsCancellationRequested) { /* Bound shutdown; disposal closes remaining connections. */ }
            }
            finally { await host.DisposeAsync().ConfigureAwait(false); }
        }).ConfigureAwait(false);
    }
}
