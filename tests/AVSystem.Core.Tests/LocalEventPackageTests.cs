using AVSystem.Core.Domain;
using AVSystem.Infrastructure.Persistence.Local;
using Microsoft.EntityFrameworkCore;

namespace AVSystem.Core.Tests;

public sealed class LocalEventPackageTests
{
    [Fact]
    public void Layout_creates_safe_event_and_doctor_paths()
    {
        var layout = EventPackageLayout.Create("C:/Packages", "International Cardiology / 2026", 2026);

            Assert.EndsWith("international-cardiology-2026", layout.RootPath, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("Days/Day-02/Doctor-spk-42-dr-ahmed-ali", EventPackageLayout.RelativeDoctorPath(2, "SPK-42", "Dr. Ahmed Ali").Replace('\\', '/'));
    }

    [Fact]
    public async Task Moving_doctor_folder_updates_all_local_paths_without_changing_ids()
    {
        var root = Path.Combine(Path.GetTempPath(), $"av-system-test-{Guid.NewGuid():N}");
        Directory.CreateDirectory(Path.Combine(root, "Days", "Day-02", "Doctor-spk-42-dr-ahmed"));
        var dbPath = Path.Combine(root, "event.sqlite");
        var options = new DbContextOptionsBuilder<LocalDbContext>().UseSqlite($"Data Source={dbPath};Pooling=False").Options;

        try
        {
            await using var db = new LocalDbContext(options);
            await db.Database.EnsureCreatedAsync();
            var localEvent = new LocalEvent { ExternalEventId = "event-1", EventName = "Event", EventYear = 2026, PackageName = "event-2026" };
            var speaker = new LocalSpeakerFolder
            {
                LocalEvent = localEvent,
                StableSpeakerId = "SPK-42",
                DisplayName = "Dr. Ahmed",
                DayNumber = 2,
                RelativePath = "Days/Day-02/Doctor-spk-42-dr-ahmed"
            };
            var presentation = new LocalPresentation { LocalEvent = localEvent, SpeakerFolder = speaker, StablePresentationId = "pres-1", Title = "Talk" };
            var version = new LocalPresentationVersion
            {
                Presentation = presentation,
                StableVersionId = "version-1",
                VersionNumber = 1,
                RelativePath = "Days/Day-02/Doctor-spk-42-dr-ahmed/Presentations/Presentation-pres-1/Version-001/talk.pptx",
                R2ObjectKey = "events/event-1/presentations/version-1/talk.pptx",
                ChecksumSha256 = "checksum"
            };
            db.AddRange(localEvent, speaker, presentation, version);
            await db.SaveChangesAsync();

            var speakerId = speaker.Id;
            var presentationId = presentation.Id;
            var versionId = version.Id;
            var source = Path.Combine(root, "Days", "Day-02", "Doctor-spk-42-dr-ahmed");
            Directory.CreateDirectory(Path.Combine(source, "Presentations"));
            await new DoctorFolderMoveService().MoveAsync(db, root, speakerId, 1);

            var reloaded = await db.SpeakerFolders.Include(x => x.Presentations).ThenInclude(x => x.Versions).SingleAsync(x => x.Id == speakerId);
            Assert.False(Directory.Exists(source));
            Assert.True(Directory.Exists(Path.Combine(root, "Days", "Day-01", "Doctor-spk-42-dr-ahmed")));
            Assert.Equal(speakerId, reloaded.Id);
            Assert.Equal(presentationId, reloaded.Presentations.Single().Id);
            Assert.Equal(versionId, reloaded.Presentations.Single().Versions.Single().Id);
            Assert.StartsWith("Days/Day-01/", reloaded.Presentations.Single().Versions.Single().RelativePath);
            Assert.Equal("events/event-1/presentations/version-1/talk.pptx", reloaded.Presentations.Single().Versions.Single().R2ObjectKey);
            await db.DisposeAsync();
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }
}
