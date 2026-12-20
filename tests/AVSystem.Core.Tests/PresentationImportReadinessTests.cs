using AVSystem.Core.Domain;
using AVSystem.Infrastructure.Persistence.Local;
using Microsoft.EntityFrameworkCore;

namespace AVSystem.Core.Tests;

public sealed class PresentationImportReadinessTests
{
    [Fact]
    public async Task USB_import_validates_manifest_and_remains_not_ready_until_scan_passes()
    {
        var root = Path.Combine(Path.GetTempPath(), $"av-import-{Guid.NewGuid():N}");
        var source = Path.Combine(Path.GetTempPath(), $"usb-{Guid.NewGuid():N}.pptx");
        Directory.CreateDirectory(root);
        await File.WriteAllBytesAsync(source, [0x50, 0x4B, 0x03, 0x04, 1, 2, 3]);
        var options = new DbContextOptionsBuilder<LocalDbContext>().UseSqlite($"Data Source={Path.Combine(root, "event.sqlite")};Pooling=False").Options;
        try
        {
            var talkId = await CreateTalkAsync(options);
            var scanner = new TestScanner(new FileScanResult(true, true, "Test scanner passed."));
            var service = new PresentationImportReadinessService(scanner: scanner);
            await using var db = new LocalDbContext(options);
            var imported = await service.ImportAsync(db, root, talkId, source, "operator");
            Assert.True(imported.ValidationPassed);
            Assert.Equal("Valid", imported.Registration.Version.ValidationStatus);
            Assert.Equal("Pending", imported.Registration.Version.ScanStatus);
            Assert.False(imported.Registration.Version.IsEligible);
            Assert.Single(await db.FileManifests.ToListAsync());

            var beforeScan = await service.EvaluateVersionAsync(db, root, imported.Registration.Version.Id);
            Assert.False(beforeScan.IsReady);
            Assert.Equal("Pending", Assert.Single(beforeScan.Checks, x => x.Name == "Scan").Status);

            await service.CompleteScanAsync(db, root, imported.Registration.Version.Id);
            var afterScan = await service.EvaluateVersionAsync(db, root, imported.Registration.Version.Id);
            Assert.True(afterScan.IsReady);
            Assert.Equal(LocalFileState.Prepared, (await db.PresentationVersions.SingleAsync()).State);
            Assert.True((await service.EvaluateTalkAsync(db, root, talkId)).IsReady);
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, true);
            if (File.Exists(source)) File.Delete(source);
        }
    }

    [Fact]
    public async Task Macro_enabled_and_invalid_files_are_rejected_before_registration()
    {
        var root = Path.Combine(Path.GetTempPath(), $"av-import-{Guid.NewGuid():N}");
        var source = Path.Combine(Path.GetTempPath(), $"usb-{Guid.NewGuid():N}.pptm");
        Directory.CreateDirectory(root);
        await File.WriteAllBytesAsync(source, [0x50, 0x4B, 0x03, 0x04]);
        var options = new DbContextOptionsBuilder<LocalDbContext>().UseSqlite($"Data Source={Path.Combine(root, "event.sqlite")};Pooling=False").Options;
        try
        {
            var talkId = await CreateTalkAsync(options);
            var service = new PresentationImportReadinessService();
            await using var db = new LocalDbContext(options);
            await Assert.ThrowsAsync<InvalidDataException>(() => service.ImportAsync(db, root, talkId, source, "operator"));
            Assert.Empty(await db.PresentationVersions.ToListAsync());
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, true);
            if (File.Exists(source)) File.Delete(source);
        }
    }

    [Fact]
    public async Task Tampering_with_the_internal_file_rejects_validation_and_readiness()
    {
        var root = Path.Combine(Path.GetTempPath(), $"av-import-{Guid.NewGuid():N}");
        var source = Path.Combine(Path.GetTempPath(), $"usb-{Guid.NewGuid():N}.pptx");
        Directory.CreateDirectory(root);
        await File.WriteAllBytesAsync(source, [0x50, 0x4B, 0x03, 0x04, 9]);
        var options = new DbContextOptionsBuilder<LocalDbContext>().UseSqlite($"Data Source={Path.Combine(root, "event.sqlite")};Pooling=False").Options;
        try
        {
            var talkId = await CreateTalkAsync(options);
            var service = new PresentationImportReadinessService();
            await using var db = new LocalDbContext(options);
            var imported = await service.ImportAsync(db, root, talkId, source, "operator");
            var internalPath = Path.Combine(root, imported.Registration.Version.InternalRelativePath!.Replace('/', Path.DirectorySeparatorChar));
            await File.WriteAllBytesAsync(internalPath, [0x50, 0x4B, 0x03, 0x04, 0]);
            Assert.False(await service.ValidateImportedFileAsync(db, root, imported.Registration.Version.Id));
            Assert.Equal("Rejected", (await db.PresentationVersions.SingleAsync()).ValidationStatus);
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, true);
            if (File.Exists(source)) File.Delete(source);
        }
    }

    private static async Task<Guid> CreateTalkAsync(DbContextOptions<LocalDbContext> options)
    {
        await using var db = new LocalDbContext(options);
        await db.Database.MigrateAsync();
        var ev = new LocalEvent { ExternalEventId = $"E-{Guid.NewGuid():N}", EventName = "Import", EventYear = 2027, PackageName = $"import-{Guid.NewGuid():N}" };
        var day = new LocalEventDay { LocalEvent = ev, ExternalDayId = "D", DayNumber = 1 };
        var hall = new LocalHall { LocalEvent = ev, ExternalHallId = "H", Name = "Hall" };
        var session = new LocalSession { LocalEvent = ev, EventDay = day, Hall = hall, ExternalSessionId = "S", Title = "Session" };
        var talk = new LocalTalk { LocalEvent = ev, Session = session, ExternalTalkId = "TALK", Title = "Talk" };
        var speaker = new LocalSpeaker { LocalEvent = ev, ExternalSpeakerId = "SPK", DisplayName = "Speaker" };
        talk.TalkSpeakers = [new LocalTalkSpeaker { Talk = talk, Speaker = speaker, IsPrimary = true }];
        db.AddRange(ev, day, hall, session, talk, speaker);
        await db.SaveChangesAsync();
        return talk.Id;
    }

    private sealed class TestScanner(FileScanResult result) : ILocalFileScanner
    {
        public Task<FileScanResult> ScanAsync(string absolutePath, CancellationToken cancellationToken = default) => Task.FromResult(result);
    }
}
