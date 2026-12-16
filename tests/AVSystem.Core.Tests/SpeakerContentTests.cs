using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using AVSystem.Core.Events;
using AVSystem.Core.Speakers;
using AVSystem.Core.Timers;
using AVSystem.Infrastructure.Events;
using AVSystem.Infrastructure.TimerContent;
namespace AVSystem.Core.Tests;
public sealed class SpeakerContentTests
{
    private sealed class Clock : TimeProvider
    {
        public long Ticks;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp()=>Ticks;
    }
    [Fact]
    public async Task SelectionPublicationClearAndMissingMetadataAreIndependent()
    {
        var events=await new StaticEventCatalogProvider().GetEventsAsync(new()); var e=events.First();var talk=e.Talks.First();
        var c=new SpeakerContent();c.Heartbeat();c.Select(e,talk);Assert.Null(c.Read().Speaker);c.Publish();var first=c.Read().Speaker;
        Assert.NotNull(first);Assert.Equal(e.Speakers[0].Title,first.Title);Assert.Equal(e.Speakers[0].Affiliation,first.Affiliation);Assert.Equal(e.Speakers[0].Specialty,first.Specialty);
        c.Select(null,null);Assert.Equal(first,c.Read().Speaker);Assert.Throws<InvalidOperationException>(()=>c.Publish());
        c.Clear();Assert.Null(c.Read().Speaker);
    }
    [Fact]
    public async Task ArabicMetadataIsPreservedWithoutInventingOrExposingCatalogIdentity()
    {
        var original=(await new StaticEventCatalogProvider().GetEventsAsync(new())).First();var talk=original.Talks.First();
        var person=new CatalogSpeaker(talk.SpeakerId,"أحمد","دكتور","جامعة القاهرة","طب");
        var e=original with { Speakers=[person] };var c=new SpeakerContent();c.Select(e,talk);c.Publish();c.Heartbeat();
        Assert.Equal("أحمد",c.Read().Speaker!.Name);Assert.Equal("جامعة القاهرة",c.Read().Speaker!.Affiliation);
        Assert.Equal("طب",c.Read().Speaker!.Specialty);
        c.Configure(new(Direction:"rtl",Language:"ar"));Assert.Equal("rtl",c.Read().Appearance.Direction);
    }
    [Fact]
    public async Task FreshnessAndVisibleFieldsFailClosed()
    {
        var e=(await new StaticEventCatalogProvider().GetEventsAsync(new())).First();var clock=new Clock();var c=new SpeakerContent(clock);
        c.Select(e,e.Talks.First());c.Publish();Assert.Null(c.Read().Speaker);c.Heartbeat();Assert.NotNull(c.Read().Speaker);
        c.Configure(new(Name:false,Lecture:false,Session:false,Language:"ar",Direction:"rtl"));Assert.Equal("",c.Read().Speaker!.Name);Assert.Null(c.Read().Speaker!.Session);
        clock.Ticks=TimeSpan.FromSeconds(2).Ticks;Assert.True(c.Read().Stale);Assert.Null(c.Read().Speaker);
        c.Invalidate();c.Heartbeat();Assert.Null(c.Read().Speaker);
        Assert.Throws<ArgumentException>(()=>c.Configure(new(Direction:"bad")));
        Assert.Throws<ArgumentException>(()=>c.Configure(new(Foreground:"url(secret)")));
    }
    [Fact]
    public async Task HttpSpeakerCapabilityIsIsolatedAndContainsOnlyPublishedPublicFields()
    {
        // Authentication/HTTP checks must not depend on wall-clock freshness during a loaded full run.
        var keys=TimerSourceKeys.Generate();var c=new SpeakerContent(new Clock());var e=(await new StaticEventCatalogProvider().GetEventsAsync(new())).First();
        c.Select(e,e.Talks.First());c.Publish();c.Heartbeat();await using var host=new TimerContentHost(new(),keys,c);await host.StartAsync(0);
        using var client=new HttpClient { BaseAddress=host.Address };
        Assert.Equal(HttpStatusCode.Unauthorized,(await client.GetAsync("speaker/state")).StatusCode);
        string Token(string url)=>url.Split("#token=")[1];
        client.DefaultRequestHeaders.Authorization=new AuthenticationHeaderValue("Bearer",Token(host.SourceUrl(false)));
        Assert.Equal(HttpStatusCode.Unauthorized,(await client.GetAsync("speaker/state")).StatusCode);
        client.DefaultRequestHeaders.Authorization=new AuthenticationHeaderValue("Bearer",Token(host.SpeakerUrl));
        Assert.Equal(HttpStatusCode.Unauthorized,(await client.GetAsync("presenter/state")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,(await client.GetAsync("audience/state")).StatusCode);
        using var state=JsonDocument.Parse(await client.GetStringAsync("speaker/state"));
        Assert.Equal(new[]{"name","title","affiliation","specialty","lecture","session"},state.RootElement.GetProperty("speaker").EnumerateObject().Select(x=>x.Name));
        Assert.Equal(HttpStatusCode.MethodNotAllowed,(await client.PostAsync("speaker/state",null)).StatusCode);
        Assert.Contains("textContent",await client.GetStringAsync("assets/speaker.js"));
        c.Clear();using var cleared=JsonDocument.Parse(await client.GetStringAsync("speaker/state"));Assert.Equal(JsonValueKind.Null,cleared.RootElement.GetProperty("speaker").ValueKind);
    }
}
