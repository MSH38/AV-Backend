using AVSystem.Core.Events;
using AVSystem.Core.Timers;

namespace AVSystem.Core.Speakers;

public sealed record PublicSpeaker(string Name, string? Title, string? Affiliation, string? Specialty, string Lecture, string? Session);
public sealed record SpeakerAppearance(int Width = 1200, int Height = 300, int FontSize = 36,
    string Foreground = "#FFFFFF", string Background = "#181E2A", bool Transparent = true,
    string Direction = "auto", string Language = "en", bool Name = true, bool Title = true,
    bool Affiliation = true, bool Specialty = true, bool Lecture = true, bool Session = true)
{
    public void Validate()
    {
        new TimerBrowserAppearance(Width, Height, FontSize, Digits: Foreground, Background: Background).Validate();
        if (Direction is not ("auto" or "rtl" or "ltr") || Language is not ("en" or "ar")) throw new ArgumentException("Choose supported language and direction.");
    }
}
public sealed record SpeakerSample(PublicSpeaker? Speaker, SpeakerAppearance Appearance, bool Stale);

// Only this explicit public projection crosses the content boundary. No catalog IDs or operator context.
public sealed class SpeakerContent(TimeProvider? clock = null)
{
    private readonly object gate = new();
    private readonly TimeProvider time = clock ?? TimeProvider.System;
    private long heartbeat;
    private bool alive;
    private PublicSpeaker? selected, published;
    private SpeakerAppearance appearance = new();
    public PublicSpeaker? Selected { get { lock (gate) return selected; } }
    public PublicSpeaker? Published { get { lock (gate) return published; } }
    public void Select(CatalogEvent? catalog, CatalogTalk? talk, string? speakerId = null)
    {
        lock (gate)
        {
            selected = null;
            if (catalog is null || talk is null || !catalog.Talks.Contains(talk)) return;
            var target = speakerId ?? talk.SpeakerId;
            if (!talk.SpeakerIds.Contains(target)) return;
            var person = catalog.Speakers.SingleOrDefault(s => s.Id == target);
            var session = catalog.Sessions.SingleOrDefault(s => s.Id == talk.SessionId);
            if (person != null) selected = new(person.Name, person.Title, person.Affiliation, person.Specialty, talk.Title, session?.Title);
        }
    }
    public void Publish() { lock (gate) { if (selected is null) throw new InvalidOperationException("Select a lecture with a known speaker first."); published = selected; } }
    public void Clear() { lock (gate) published = null; }
    public void Heartbeat() { lock (gate) { heartbeat = time.GetTimestamp(); alive = true; } }
    public void Invalidate() { lock (gate) { alive = false; published = null; } }
    public void Configure(SpeakerAppearance value) { value.Validate(); lock (gate) appearance = value; }
    public SpeakerSample Read()
    {
        lock (gate)
        {
            var stale = !alive || time.GetElapsedTime(heartbeat) >= TimeSpan.FromSeconds(2);
            var p = published; var a = appearance;
            return new(stale || p is null ? null : new(a.Name ? p.Name : "", a.Title ? p.Title : null,
                a.Affiliation ? p.Affiliation : null, a.Specialty ? p.Specialty : null,
                a.Lecture ? p.Lecture : "", a.Session ? p.Session : null), a, stale);
        }
    }
}
