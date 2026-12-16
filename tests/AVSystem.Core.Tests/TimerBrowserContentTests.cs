using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using AVSystem.Core.Timers;
using AVSystem.Infrastructure.TimerContent;

namespace AVSystem.Core.Tests;

// Capability assertions must never print live/read-only bearer values on failure.
#pragma warning disable xUnit2009

public sealed class TimerBrowserContentTests
{
    private sealed class Clock : TimeProvider
    {
        private long ticks;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => ticks;
        public void Advance(double seconds) => ticks += TimeSpan.FromSeconds(seconds).Ticks;
    }

    [Fact]
    public void ReadingMailboxDoesNotRunACompetingCountdownAndFreshnessIsMonotonic()
    {
        var clock = new Clock(); var engine = new PresentationTimer(clock); var content = new TimerBrowserContent(clock);
        Assert.True(((PresenterTimerContent)content.Read(true)).Stale);
        Assert.False(((AudienceTimerContent)content.Read(false)).Visible);
        engine.Start(); clock.Advance(1.25); content.Publish(engine.Read(), true);
        Assert.Equal(599, ((AudienceTimerContent)content.Read(false)).RemainingSeconds);
        clock.Advance(2);
        var stale = (AudienceTimerContent)content.Read(false);
        Assert.True(stale.Stale); Assert.False(stale.Visible); Assert.Equal(599, stale.RemainingSeconds);
        // Only the actual engine's next reading advances displayed time.
        content.Publish(engine.Read(), true);
        Assert.Equal(597, ((AudienceTimerContent)content.Read(false)).RemainingSeconds);
        Assert.False(((PresenterTimerContent)content.Read(true)).Stale);
    }

    [Fact]
    public void EnginePauseResumeResetExpiryAndVisibilityAreProjectedWithoutCommandsOrAudio()
    {
        var clock = new Clock(); var engine = new PresentationTimer(clock); var content = new TimerBrowserContent(clock);
        engine.Configure(new(TimeSpan.FromSeconds(4), TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(1)));
        engine.Start(); clock.Advance(1); engine.Pause(); content.Publish(engine.Read(), true);
        Assert.Equal("Paused", ((AudienceTimerContent)content.Read(false)).RunState);
        clock.Advance(10); content.Publish(engine.Read(), true);
        Assert.Equal(3, ((AudienceTimerContent)content.Read(false)).RemainingSeconds);
        engine.Resume(); clock.Advance(2); content.Publish(engine.Read(), true);
        Assert.Equal("Critical", ((PresenterTimerContent)content.Read(true)).Cue);
        clock.Advance(1); content.Publish(engine.Read(), true);
        var expired = (PresenterTimerContent)content.Read(true);
        Assert.Equal(0, expired.RemainingSeconds); Assert.Equal("Expired", expired.RunState); Assert.False(expired.FlashDimmed);
        engine.Reset(); content.Publish(engine.Read(), false);
        var reset = (PresenterTimerContent)content.Read(true);
        Assert.Equal(4, reset.RemainingSeconds); Assert.Equal("Ready", reset.RunState); Assert.False(reset.Visible);
    }

    [Fact]
    public void PresenterUsesAuthoritativeFlashPhaseAndAudienceNeverReceivesPrivateCueFields()
    {
        var clock = new Clock(); var engine = new PresentationTimer(clock); var content = new TimerBrowserContent(clock);
        engine.Start(); clock.Advance(540.5); content.Publish(engine.Read(), true);
        var presenter = (PresenterTimerContent)content.Read(true);
        Assert.True(presenter.FlashDimmed); Assert.Equal("Critical", presenter.Cue);
        var audience = JsonSerializer.Serialize(content.Read(false)).ToLowerInvariant();
        foreach (var privateField in new[] { "cue", "flash", "warning", "critical", "context", "speaker", "threshold", "sound" })
            Assert.DoesNotContain(privateField, audience);
        engine.Pause(); content.Publish(engine.Read(), true);
        Assert.False(((PresenterTimerContent)content.Read(true)).FlashDimmed);
    }

    [Theory]
    [InlineData(100, 320, "#FFFFFF", "Manrope")]
    [InlineData(960, 20, "#FFFFFF", "Manrope")]
    [InlineData(960, 320, "url(evil)", "Manrope")]
    [InlineData(960, 320, "#FFFFFF", "external-font")]
    public void UnsafeOrInvalidAppearanceCannotReachSources(int width, int height, string color, string font)
    {
        var content = new TimerBrowserContent();
        Assert.Throws<ArgumentException>(() => content.Configure(false, new(Width: width, Height: height, Digits: color, Font: font)));
    }

    [Fact]
    public void PresenterAndAudienceAppearanceAreIndependent()
    {
        var content = new TimerBrowserContent(); content.Configure(false, new(Width: 1280, Height: 400, Transparent: false, Digits: "#123456"));
        Assert.Equal(960, content.Appearance(true).Width);
        var audience = (AudienceTimerContent)content.Read(false);
        Assert.Equal(1280, audience.Appearance.Width); Assert.False(audience.Appearance.Transparent); Assert.Equal("#123456", audience.Appearance.Digits);
    }

    [Fact]
    public async Task RealLoopbackServerSeparatesCapabilitiesRejectsControlsAndBundlesOfflineAssets()
    {
        var content = new TimerBrowserContent(); var engine = new PresentationTimer(); engine.Start(); content.Publish(engine.Read(), true);
        var keys = TimerSourceKeys.Generate(); await using var host = new TimerContentHost(content, keys);
        await host.StartAsync(0);
        Assert.Equal("127.0.0.1", host.Address!.Host);
        using var client = new HttpClient { BaseAddress = host.Address };
        var presenterToken = new Uri(host.SourceUrl(true)).Fragment[7..];
        var audienceToken = new Uri(host.SourceUrl(false)).Fragment[7..];
        Assert.False(presenterToken == audienceToken);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/presenter/state")).StatusCode);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", audienceToken);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/presenter/state")).StatusCode);
        var audience = await client.GetAsync("/audience/state");
        Assert.Equal(HttpStatusCode.OK, audience.StatusCode); Assert.True(audience.Headers.CacheControl!.NoStore);
        var json = await audience.Content.ReadAsStringAsync(); Assert.DoesNotContain("cue", json); Assert.False(json.Contains(audienceToken));
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", presenterToken);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/presenter/state")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/audience/state")).StatusCode);
        Assert.Equal(HttpStatusCode.MethodNotAllowed, (await client.PostAsync("/presenter/state", new StringContent(""))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/start")).StatusCode);
        using var foreign = new HttpRequestMessage(HttpMethod.Get, "/presenter/state"); foreign.Headers.Add("Origin", "http://evil.invalid");
        Assert.Equal(HttpStatusCode.Forbidden, (await client.SendAsync(foreign)).StatusCode);
        using var rebind = new HttpRequestMessage(HttpMethod.Get, "/presenter"); rebind.Headers.Host = "evil.invalid";
        Assert.Equal(HttpStatusCode.Forbidden, (await client.SendAsync(rebind)).StatusCode);
        var page = await client.GetStringAsync("/audience"); Assert.DoesNotContain("id=\"cue\"", page); Assert.DoesNotContain("https:", page);
        Assert.False(page.Contains(presenterToken));
        Assert.True((await client.GetByteArrayAsync("/assets/manrope.ttf")).Length > 1000);
        Assert.Contains("font-face", await client.GetStringAsync("/assets/timer.css"));
        Assert.Contains("OFL", await client.GetStringAsync("/assets/font-license.txt"));
        await host.DisposeAsync(); // Idempotent cleanup and port release.
        await Assert.ThrowsAsync<HttpRequestException>(() => client.GetAsync("/presenter"));
    }

    [Fact]
    public async Task SynchronousDesktopExitMustNotRequirePumpingTheCallingSynchronizationContext()
    {
        var content = new TimerBrowserContent(); var host = new TimerContentHost(content, TimerSourceKeys.Generate());
        await host.StartAsync(0);
        var posted = new System.Collections.Concurrent.ConcurrentQueue<(SendOrPostCallback Callback, object? State)>();
        var context = new QueuedContext(posted); using var finished = new ManualResetEventSlim();
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            SynchronizationContext.SetSynchronizationContext(context);
            // Deliberately reproduce synchronous WPF Exit on a dedicated thread, not the xUnit worker.
#pragma warning disable xUnit1031
            try { host.DisposeAsync().AsTask().GetAwaiter().GetResult(); }
#pragma warning restore xUnit1031
            catch (Exception error) { failure = error; }
            finally { finished.Set(); }
        }) { IsBackground = true };
        thread.Start();
        var completedWithoutPump = finished.Wait(TimeSpan.FromSeconds(3));
        // Always unwind a failing reproduction instead of leaking the test host/thread.
        var deadline = System.Diagnostics.Stopwatch.StartNew();
        while (!finished.IsSet && deadline.Elapsed < TimeSpan.FromSeconds(5))
        {
            while (posted.TryDequeue(out var continuation)) continuation.Callback(continuation.State);
            await Task.Delay(10);
        }
        Assert.Null(failure); Assert.True(completedWithoutPump, "Content host shutdown captured the desktop synchronization context.");
    }

    private sealed class QueuedContext(System.Collections.Concurrent.ConcurrentQueue<(SendOrPostCallback Callback, object? State)> queue) : SynchronizationContext
    { public override void Post(SendOrPostCallback callback, object? state) => queue.Enqueue((callback, state)); }

    [Fact]
    public async Task PortConflictAndContentShutdownDoNotStopTheAuthoritativeTimer()
    {
        var clock = new Clock(); var engine = new PresentationTimer(clock); engine.Start();
        var content = new TimerBrowserContent(clock); content.Publish(engine.Read(), true);
        await using var first = new TimerContentHost(content, TimerSourceKeys.Generate()); await first.StartAsync(0);
        await using var conflict = new TimerContentHost(content, TimerSourceKeys.Generate());
        await Assert.ThrowsAnyAsync<IOException>(() => conflict.StartAsync(first.Address!.Port));
        await first.DisposeAsync(); clock.Advance(3); content.Publish(engine.Read(), true);
        var state = (PresenterTimerContent)content.Read(true);
        Assert.Equal("Running", state.RunState); Assert.Equal(597, state.RemainingSeconds);
    }

    [Fact]
    public void ScopedKeysPersistAsCiphertextForThisWindowsUserAndUrlsRemainStable()
    {
        if (!OperatingSystem.IsWindows()) return;
        var root = Path.Combine(Path.GetTempPath(), "timer-keys-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
        var file = Path.Combine(root, "access.bin");
        try
        {
            var first = TimerSourceKeys.LoadOrCreate(file); var second = TimerSourceKeys.LoadOrCreate(file);
            var address = new Uri("http://127.0.0.1:4460/");
            Assert.True(first.SourceUrl(address, true) == second.SourceUrl(address, true));
            var token = new Uri(first.SourceUrl(address, true)).Fragment[7..];
            Assert.False(Encoding.ASCII.GetString(File.ReadAllBytes(file)).Contains(token));
            Assert.True(second.Authorize(true, token)); Assert.False(second.Authorize(false, token));
            Assert.False(second.ToString().Contains(token));
            Assert.True(first.SpeakerUrl(address) == second.SpeakerUrl(address));
            var speakerToken = new Uri(first.SpeakerUrl(address)).Fragment[7..];
            Assert.False(Encoding.ASCII.GetString(File.ReadAllBytes(file + ".speaker")).Contains(speakerToken));
            Assert.True(second.AuthorizeSpeaker(speakerToken));
            Assert.False(second.Authorize(false, speakerToken));
            Assert.False(second.AuthorizeSpeaker(token));
        }
        finally { File.Delete(file); File.Delete(file + ".speaker"); Directory.Delete(root); }
    }
}
