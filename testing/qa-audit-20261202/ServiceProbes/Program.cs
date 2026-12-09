using System.Text.Json;
using AVSystem.Core.Domain;
using AVSystem.Infrastructure.Persistence.Local;
using Microsoft.EntityFrameworkCore;

// QA-only caller of existing services. Every database and moved file is newly
// allocated below this unique temporary root. No production paths or connections.
var fixtureRoot = Path.Combine(Path.GetTempPath(), "technite-qa-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(fixtureRoot);
var observations = new List<object>();
async Task Probe(string id, Func<Task<object>> body)
{
    try { observations.Add(new { id, execution = "Completed", observed = await body() }); }
    catch (Exception ex) { observations.Add(new { id, execution = "ProbeError", error = ex.ToString() }); }
}
LocalDbContext Db(string root) => new(new DbContextOptionsBuilder<LocalDbContext>()
    .UseSqlite($"Data Source={Path.Combine(root, "probe.sqlite")};Pooling=False").Options);
async Task<(LocalDbContext db, LocalSpeakerFolder folder, LocalPresentationVersion version, LocalAgendaItem agenda)> Seed(string label, LocalFileState state = LocalFileState.Available, string? relative = null)
{
    var root = Path.Combine(fixtureRoot, label);
    Directory.CreateDirectory(root);
    var db = Db(root);
    await db.Database.EnsureCreatedAsync();
    var ev = new LocalEvent { ExternalEventId = label, EventName = label, EventYear = 2026, PackageName = label };
    var folder = new LocalSpeakerFolder { LocalEvent = ev, StableSpeakerId = "doctor-qa", DisplayName = "QA Doctor", DayNumber = 2, RelativePath = relative ?? "Days/Day-02/Doctor-doctor-qa-qa-doctor" };
    var presentation = new LocalPresentation { LocalEvent = ev, SpeakerFolder = folder, StablePresentationId = "p-qa", Title = "QA" };
    var version = new LocalPresentationVersion { Presentation = presentation, StableVersionId = "v-qa", VersionNumber = 1, R2ObjectKey = "qa-not-uploaded", RelativePath = folder.RelativePath + "/qa.txt", ChecksumSha256 = new string('a',64), FileSizeBytes = 8, State = state };
    var agenda = new LocalAgendaItem { LocalEvent = ev, SpeakerFolder = folder, ExternalAgendaItemId = "talk-qa", DayNumber = 2, Title = "QA" };
    db.AddRange(ev, folder, presentation, version, agenda);
    await db.SaveChangesAsync();
    var source = Path.GetFullPath(Path.Combine(root, folder.RelativePath));
    if (!source.StartsWith(fixtureRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) throw new Exception("QA containment guard");
    Directory.CreateDirectory(source);
    await File.WriteAllTextAsync(Path.Combine(source,"qa.txt"),"QA bytes");
    return (db, folder, version, agenda);
}
await Probe("DB01", async () => {
    var root = Path.Combine(fixtureRoot,"packages");
    var service = new EventPackageService();
    var first = await service.CreateAsync(root,"Same named conference",2026,"event-A");
    string? secondError = null;
    try { await service.CreateAsync(root,"Same named conference",2026,"event-B"); }
    catch (DbUpdateException ex) { secondError = ex.InnerException?.Message ?? ex.Message; }
    await using var db = new LocalDbContext(new DbContextOptionsBuilder<LocalDbContext>().UseSqlite($"Data Source={first.DatabasePath};Pooling=False").Options);
    return new { first.RootPath, samePackage = first.RootPath == EventPackageLayout.Create(root,"Same named conference",2026).RootPath, secondError, events = await db.Events.Select(e=>e.ExternalEventId).ToArrayAsync(), newestSyncTimestamp = await db.Events.MaxAsync(e=>e.LastSynchronizedAtUtc), actualSynchronizationPerformed = false };
});
await Probe("DB02", async () => {
    var root = Path.Combine(fixtureRoot,"repeat");
    var service = new EventPackageService();
    var layout = await service.CreateAsync(root,"Repeat",2026,"event-repeat");
    await service.CreateAsync(root,"Repeat",2026,"event-repeat");
    await using var db = new LocalDbContext(new DbContextOptionsBuilder<LocalDbContext>().UseSqlite($"Data Source={layout.DatabasePath};Pooling=False").Options);
    return new { count = await db.Events.CountAsync(), migrations = (await db.Database.GetAppliedMigrationsAsync()).ToArray() };
});
await Probe("MOVE01", async () => {
    var (db, folder, version, agenda) = await Seed("move-prepared",LocalFileState.Prepared);
    await using (db) {
        var root = Path.Combine(fixtureRoot,"move-prepared");
        var old = Path.Combine(root,folder.RelativePath);
        var id = version.Id;
        await new DoctorFolderMoveService().MoveAsync(db,root,folder.Id,1);
        return new { movedDespitePrepared = !Directory.Exists(old), folderDay = folder.DayNumber, agendaDay = agenda.DayNumber, version.State, stableVersionPreserved = version.Id == id, fileExists = File.Exists(Path.Combine(root,version.RelativePath)), auditCount = await db.AuditEvents.CountAsync() };
    }
});
await Probe("MOVE02", async () => {
    var (db, folder, version, _) = await Seed("move-invalid-day");
    await using (db) {
        await new DoctorFolderMoveService().MoveAsync(db,Path.Combine(fixtureRoot,"move-invalid-day"),folder.Id,-1);
        return new { acceptedNegativeDay = folder.DayNumber == -1, folder.RelativePath, versionPath = version.RelativePath };
    }
});
await Probe("MOVE03", async () => {
    var (db, folder, _, _) = await Seed("move-outside-package",relative:"../qa-owned-sibling");
    await using (db) {
        var root = Path.Combine(fixtureRoot,"move-outside-package");
        var old = Path.GetFullPath(Path.Combine(root,folder.RelativePath));
        await new DoctorFolderMoveService().MoveAsync(db,root,folder.Id,1);
        return new { oldWasOutsidePackageButInsideQaRoot = !old.StartsWith(root + Path.DirectorySeparatorChar), movedOutsidePackageSource = !Directory.Exists(old), resultingPath = folder.RelativePath };
    }
});
await Probe("DB03", async () => {
    var (db, folder, firstVersion, _) = await Seed("cross-default");
    await using (db) {
        var second = new LocalPresentation { LocalEventId = folder.LocalEventId, SpeakerFolder = folder, StablePresentationId = "other-presentation", Title = "Other" };
        var otherVersion = new LocalPresentationVersion { Presentation = second, StableVersionId = "other-version", VersionNumber = 1, R2ObjectKey = "qa", RelativePath = "qa", ChecksumSha256 = new string('b',64) };
        db.AddRange(second,otherVersion); await db.SaveChangesAsync();
        var first = await db.Presentations.SingleAsync(p=>p.Id == firstVersion.LocalPresentationId);
        first.DefaultVersionId = otherVersion.Id; await db.SaveChangesAsync();
        return new { acceptedCrossPresentationDefault = first.DefaultVersionId == otherVersion.Id, firstPresentationId = first.Id, defaultVersionOwner = otherVersion.LocalPresentationId };
    }
});
await Probe("MOVE04", async () => {
    var (db, folder, _, _) = await Seed("move-existing-target");
    await using (db) {
        var root = Path.Combine(fixtureRoot,"move-existing-target");
        var old = Path.Combine(root,folder.RelativePath);
        Directory.CreateDirectory(Path.Combine(root,EventPackageLayout.RelativeDoctorPath(1,folder.StableSpeakerId,folder.DisplayName)));
        string? error=null;
        try { await new DoctorFolderMoveService().MoveAsync(db,root,folder.Id,1); }
        catch(IOException ex) { error=ex.Message; }
        return new { rejected = error is not null, sourcePreserved = Directory.Exists(old), folderDay = folder.DayNumber, error };
    }
});
await Probe("DB04", async () => {
    var (db, folder, _, _) = await Seed("multi-day");
    await using (db) {
        db.Add(new LocalSpeakerFolder { LocalEventId=folder.LocalEventId,StableSpeakerId=folder.StableSpeakerId,DisplayName=folder.DisplayName,DayNumber=3,RelativePath="Days/Day-03/Doctor-qa" });
        string? error=null;
        try { await db.SaveChangesAsync(); } catch(DbUpdateException ex) { error=ex.InnerException?.Message ?? ex.Message; }
        return new { secondDayFolderRejected = error is not null, error };
    }
});
var report = new { fixtureRoot, utc=DateTimeOffset.UtcNow, scope="Only unique QA-owned temporary fixtures. No PostgreSQL connection. No cleanup/deletion.",observations };
Console.WriteLine(JsonSerializer.Serialize(report,new JsonSerializerOptions { WriteIndented=true }));
