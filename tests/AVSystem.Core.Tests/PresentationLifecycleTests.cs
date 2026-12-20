using System.Security.Cryptography;
using AVSystem.Core.Domain;
using AVSystem.Infrastructure.Persistence.Local;
using Microsoft.EntityFrameworkCore;

namespace AVSystem.Core.Tests;

public sealed class PresentationLifecycleTests
{
    [Fact]
    public async Task Registration_is_immutable_deduplicated_and_persistent()
    {
        var root = Path.Combine(Path.GetTempPath(), $"av-lifecycle-{Guid.NewGuid():N}");
        var source = Path.Combine(Path.GetTempPath(), $"speaker-{Guid.NewGuid():N}.pptx");
        Directory.CreateDirectory(root);
        await File.WriteAllBytesAsync(source, [1, 2, 3, 4, 5]);
        var dbPath = Path.Combine(root, "event.sqlite");
        var options = new DbContextOptionsBuilder<LocalDbContext>().UseSqlite($"Data Source={dbPath};Pooling=False").Options;
        try
        {
            Guid talkId;
            await using (var db = new LocalDbContext(options))
            {
                await db.Database.MigrateAsync();
                var ev = new LocalEvent { ExternalEventId = "LIFE-EVT", EventName = "Lifecycle", EventYear = 2027, PackageName = "lifecycle" };
                var day = new LocalEventDay { LocalEvent = ev, ExternalDayId = "LIFE-DAY-01", DayNumber = 1 };
                var hall = new LocalHall { LocalEvent = ev, ExternalHallId = "LIFE-HALL-01", Name = "Main / Hall" };
                var session = new LocalSession { LocalEvent = ev, EventDay = day, Hall = hall, ExternalSessionId = "LIFE-SES-01", Title = "Session" };
                var talk = new LocalTalk { LocalEvent = ev, Session = session, ExternalTalkId = "LIFE-TALK-01", Title = "Talk: Safe / Stable" };
                var speaker = new LocalSpeaker { LocalEvent = ev, ExternalSpeakerId = "LIFE-SPK-01", DisplayName = "Dr. A / B" };
                talk.TalkSpeakers = [new LocalTalkSpeaker { Talk = talk, Speaker = speaker, IsPrimary = true }];
                db.AddRange(ev, day, hall, session, talk, speaker);
                await db.SaveChangesAsync();
                talkId = talk.Id;
            }

            var service = new PresentationLifecycleService();
            await using (var db = new LocalDbContext(options))
            {
                var first = await service.RegisterAsync(db, root, talkId, source, "SpeakerUpload");
                Assert.False(first.AlreadyRegistered);
                Assert.Equal(5, first.Version.FileSizeBytes);
                Assert.Equal(Convert.ToHexString(SHA256.HashData([1, 2, 3, 4, 5])).ToLowerInvariant(), first.Version.ChecksumSha256);
                Assert.True(File.Exists(Path.Combine(root, first.Version.InternalRelativePath!.Replace('/', Path.DirectorySeparatorChar))));
                var duplicate = await service.RegisterAsync(db, root, talkId, source, "SpeakerUpload");
                Assert.True(duplicate.AlreadyRegistered);
                Assert.Equal(first.Version.Id, duplicate.Version.Id);
                Assert.Single(await db.PresentationVersions.ToListAsync());
            }

            await using (var db = new LocalDbContext(options))
            {
                var version = await db.PresentationVersions.SingleAsync();
                version.IsEligible = true;
                version.ValidationStatus = "Valid";
                version.ScanStatus = "Passed";
                await db.SaveChangesAsync();
                var presentation = await db.Presentations.SingleAsync();
                var selected = await service.SelectDefaultVersionAsync(db, presentation.Id, version.Id, "operator-1");
                Assert.Equal(version.Id, selected.Id);
                await service.SynchronizeTalkFolderAsync(db, root, talkId);
                await service.SetOpenedVersionAsync(db, presentation.Id, version.Id);
                var reloaded = await db.PresentationVersions.SingleAsync();
                Assert.StartsWith("Agenda/Day-01/", reloaded.RelativePath);
                Assert.True(File.Exists(Path.Combine(root, reloaded.RelativePath.Replace('/', Path.DirectorySeparatorChar))));
                Assert.Single(await db.DefaultVersionSelections.ToListAsync());
            }

            await using (var db = new LocalDbContext(options))
            {
                var presentation = await db.Presentations.SingleAsync();
                var state = await db.PresentationRuntimeStates.SingleAsync();
                Assert.Equal(presentation.DefaultVersionId, state.OpenedVersionId);
                Assert.Single(await db.DefaultVersionSelections.ToListAsync());
            }
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, true);
            if (File.Exists(source)) File.Delete(source);
        }
    }

    [Fact]
    public async Task Explicit_default_is_not_replaced_by_a_new_eligible_upload_and_active_move_is_deferred()
    {
        var root = Path.Combine(Path.GetTempPath(), $"av-lifecycle-{Guid.NewGuid():N}");
        var source1 = Path.Combine(Path.GetTempPath(), $"speaker-{Guid.NewGuid():N}-1.pptx");
        var source2 = Path.Combine(Path.GetTempPath(), $"speaker-{Guid.NewGuid():N}-2.pptx");
        Directory.CreateDirectory(root);
        await File.WriteAllBytesAsync(source1, [10, 11]);
        await File.WriteAllBytesAsync(source2, [20, 21, 22]);
        var options = new DbContextOptionsBuilder<LocalDbContext>().UseSqlite($"Data Source={Path.Combine(root, "event.sqlite")};Pooling=False").Options;
        try
        {
            Guid talkId;
            await using (var db = new LocalDbContext(options))
            {
                await db.Database.MigrateAsync();
                var ev = new LocalEvent { ExternalEventId = "E", EventName = "Event", EventYear = 2027, PackageName = "event" };
                var day = new LocalEventDay { LocalEvent = ev, ExternalDayId = "D", DayNumber = 1 };
                var hall = new LocalHall { LocalEvent = ev, ExternalHallId = "H", Name = "Hall" };
                var session = new LocalSession { LocalEvent = ev, EventDay = day, Hall = hall, ExternalSessionId = "S", Title = "Session" };
                var talk = new LocalTalk { LocalEvent = ev, Session = session, ExternalTalkId = "TALK-1", Title = "Original" };
                var speaker = new LocalSpeaker { LocalEvent = ev, ExternalSpeakerId = "SPK", DisplayName = "Speaker" };
                talk.TalkSpeakers = [new LocalTalkSpeaker { Talk = talk, Speaker = speaker, IsPrimary = true }];
                db.AddRange(ev, day, hall, session, talk, speaker);
                await db.SaveChangesAsync();
                talkId = talk.Id;
            }

            var service = new PresentationLifecycleService();
            await using (var db = new LocalDbContext(options))
            {
                var first = await service.RegisterAsync(db, root, talkId, source1, "SpeakerUpload", "TALK-1-PRES");
                first.Version.IsEligible = true; first.Version.ValidationStatus = "Valid"; first.Version.ScanStatus = "Passed";
                await db.SaveChangesAsync();
                await service.SelectDefaultVersionAsync(db, first.Presentation.Id, first.Version.Id, "speaker");
                await service.SetOpenedVersionAsync(db, first.Presentation.Id, first.Version.Id);
                var second = await service.RegisterAsync(db, root, talkId, source2, "SpeakerUpload", "TALK-1-PRES");
                second.Version.IsEligible = true; second.Version.ValidationStatus = "Valid"; second.Version.ScanStatus = "Passed";
                await db.SaveChangesAsync();
                var resolved = await service.ResolveDefaultVersionAsync(db, first.Presentation.Id);
                Assert.Equal(first.Version.Id, resolved!.Id);

                var talk = await db.Talks.SingleAsync(x => x.Id == talkId);
                talk.Title = "Changed title";
                await db.SaveChangesAsync();
                await service.SynchronizeTalkFolderAsync(db, root, talkId);
                Assert.Contains(await db.PendingOperations.ToListAsync(), x => x.State == "Pending" || x.State == "Running");
                Assert.Equal(first.Version.Id, (await db.PresentationRuntimeStates.SingleAsync()).OpenedVersionId);
            }
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, true);
            if (File.Exists(source1)) File.Delete(source1);
            if (File.Exists(source2)) File.Delete(source2);
        }
    }
}
