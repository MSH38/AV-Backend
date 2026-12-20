using AVSystem.Core.Domain;
using AVSystem.Infrastructure.Persistence.Local;
using Microsoft.EntityFrameworkCore;

namespace AVSystem.Core.Tests;

public sealed class LocalDataModelTests
{
    [Fact]
    public async Task Fresh_database_persists_talk_graph_versions_defaults_and_device_assignments()
    {
        var path = Path.Combine(Path.GetTempPath(), $"av-model-{Guid.NewGuid():N}.sqlite");
        var options = new DbContextOptionsBuilder<LocalDbContext>().UseSqlite($"Data Source={path};Pooling=False").Options;
        try
        {
            await using (var db = new LocalDbContext(options))
            {
                await db.Database.MigrateAsync();
                var localEvent = new LocalEvent { ExternalEventId = "DEMO-EVT-001", EventName = "Demo", EventYear = 2027, PackageName = "demo-2027" };
                var day = new LocalEventDay { LocalEvent = localEvent, ExternalDayId = "DEMO-DAY-01", DayNumber = 1 };
                var hallA = new LocalHall { LocalEvent = localEvent, ExternalHallId = "DEMO-HALL-A", Name = "Main Hall" };
                var hallB = new LocalHall { LocalEvent = localEvent, ExternalHallId = "DEMO-HALL-B", Name = "Hall B" };
                var session = new LocalSession { LocalEvent = localEvent, EventDay = day, Hall = hallA, ExternalSessionId = "DEMO-SES-01", Title = "Clinical Discovery" };
                var talk = new LocalTalk { LocalEvent = localEvent, Session = session, ExternalTalkId = "DEMO-TALK-01", Title = "Stable Talk" };
                var speaker1 = new LocalSpeaker { LocalEvent = localEvent, ExternalSpeakerId = "DEMO-SPK-01", DisplayName = "Speaker One" };
                var speaker2 = new LocalSpeaker { LocalEvent = localEvent, ExternalSpeakerId = "DEMO-SPK-02", DisplayName = "Speaker Two" };
                talk.TalkSpeakers = [new LocalTalkSpeaker { Talk = talk, Speaker = speaker1, IsPrimary = true }, new LocalTalkSpeaker { Talk = talk, Speaker = speaker2 }];
                var device = new LocalDevice { ExternalDeviceId = "DEMO-AV-01", DisplayName = "AV Prep 01", Role = "AVPreparation" };
                localEvent.DeviceAssignments = [new LocalDeviceAssignment { LocalEvent = localEvent, Hall = hallA, Device = device }, new LocalDeviceAssignment { LocalEvent = localEvent, Hall = hallB, Device = device }];
                var presentation = new LocalPresentation { LocalEvent = localEvent, Talk = talk, StablePresentationId = "DEMO-TALK-01-PRES-01", Title = "Stable Talk Slides" };
                var version1 = new LocalPresentationVersion { Presentation = presentation, StableVersionId = "DEMO-PRES-01-V01", VersionNumber = 1, RelativePath = "Event/Agenda/Day/ Hall/versions/1.pptx", R2ObjectKey = "demo/v1", ChecksumSha256 = "a", OriginalFileName = "talk-v1.pptx", Source = "Demo", ValidationStatus = "Valid", ScanStatus = "Passed", IsEligible = true };
                var version2 = new LocalPresentationVersion { Presentation = presentation, StableVersionId = "DEMO-PRES-01-V02", VersionNumber = 2, RelativePath = "Event/Agenda/Day/Hall/versions/2.pptx", R2ObjectKey = "demo/v2", ChecksumSha256 = "b", OriginalFileName = "talk-v2.pptx", Source = "Demo", ValidationStatus = "Valid", ScanStatus = "Passed", IsEligible = true };
                presentation.DefaultVersionSelection = new LocalDefaultVersionSelection { Presentation = presentation, Version = version2, SelectedBy = "test" };
                presentation.RuntimeState = new LocalPresentationRuntimeState { Presentation = presentation, ActiveVersion = version2, OpenedVersion = version1 };
                db.AddRange(localEvent, day, hallA, hallB, session, talk, speaker1, speaker2, device, presentation, version1, version2);
                await db.SaveChangesAsync();
            }

            await using (var db = new LocalDbContext(options))
            {
                var talk = await db.Talks.Include(x => x.TalkSpeakers).SingleAsync();
                Assert.Equal("DEMO-TALK-01", talk.ExternalTalkId);
                Assert.Equal(2, talk.TalkSpeakers.Count);
                Assert.Equal(2, await db.DeviceAssignments.CountAsync());
                Assert.Equal(2, await db.PresentationVersions.CountAsync());
                Assert.Single(await db.DefaultVersionSelections.ToListAsync());
                Assert.Single(await db.PresentationRuntimeStates.ToListAsync());
            }
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    [Fact]
    public async Task Composite_event_scope_rejects_cross_event_hall_relationship()
    {
        var options = new DbContextOptionsBuilder<LocalDbContext>().UseSqlite("Data Source=:memory:").Options;
        await using var db = new LocalDbContext(options);
        await db.Database.OpenConnectionAsync();
        await db.Database.MigrateAsync();
        var first = new LocalEvent { ExternalEventId = "E1", EventName = "One", EventYear = 2027, PackageName = "one" };
        var second = new LocalEvent { ExternalEventId = "E2", EventName = "Two", EventYear = 2027, PackageName = "two" };
        var day = new LocalEventDay { LocalEvent = first, ExternalDayId = "D1", DayNumber = 1 };
        var hall = new LocalHall { LocalEvent = first, ExternalHallId = "H1", Name = "Hall" };
        db.AddRange(first, second, day, hall);
        await db.SaveChangesAsync();
        db.Sessions.Add(new LocalSession { LocalEventId = second.Id, LocalEventDayId = day.Id, LocalHallId = hall.Id, ExternalSessionId = "S2", Title = "Invalid" });
        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }

    [Fact]
    public async Task Previous_schema_data_survives_alignment_and_remains_flagged_for_talk_reconciliation()
    {
        var path = Path.Combine(Path.GetTempPath(), $"av-legacy-{Guid.NewGuid():N}.sqlite");
        var options = new DbContextOptionsBuilder<LocalDbContext>().UseSqlite($"Data Source={path};Pooling=False").Options;
        var eventId = Guid.NewGuid();
        var speakerId = Guid.NewGuid();
        var presentationId = Guid.NewGuid();
        try
        {
            await using (var db = new LocalDbContext(options))
            {
                await db.Database.MigrateAsync("20261130143911_InitialLocalEventPackage");
                await db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO Events (Id, ExternalEventId, EventName, EventYear, PackageName, ActiveAgendaVersion, LastSynchronizedAtUtc) VALUES ({eventId}, {"legacy-event"}, {"Legacy"}, {2026}, {"legacy"}, {"current"}, {DateTime.UtcNow})");
                await db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO SpeakerFolders (Id, LocalEventId, StableSpeakerId, DisplayName, DayNumber, RelativePath) VALUES ({speakerId}, {eventId}, {"legacy-speaker"}, {"Legacy Speaker"}, {1}, {"Days/Day-01/legacy"})");
                await db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO Presentations (Id, LocalEventId, LocalSpeakerFolderId, StablePresentationId, Title, DefaultVersionId) VALUES ({presentationId}, {eventId}, {speakerId}, {"legacy-presentation"}, {"Legacy"}, {null})");
            }
            await using (var db = new LocalDbContext(options))
            {
                await db.Database.MigrateAsync();
                var presentation = await db.Presentations.SingleAsync();
                Assert.Equal(presentationId, presentation.Id);
                Assert.Null(presentation.LocalTalkId);
                Assert.Equal("legacy-presentation", presentation.StablePresentationId);
            }
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }
}
