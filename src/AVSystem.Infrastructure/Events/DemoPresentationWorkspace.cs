using AVSystem.Core.Domain;
using AVSystem.Core.Events;
using AVSystem.Infrastructure.Persistence.Local;
using Microsoft.EntityFrameworkCore;
using System.Text.Json;
using System.Security.Cryptography;

namespace AVSystem.Infrastructure.Events;

// Projects the isolated Demo agenda into the existing event-package schema.
// No API, device transport or scanner is substituted for a real service.
public sealed record PresentationOperatorIdentity(string? Id, string DisplayName, string Kind);
public sealed record PresentationReviewDecision(string Status, string? ReviewerId, string? ReviewerName,
    string? IdentitySource, DateTime ReviewedAtUtc, string Notes);
public sealed record PresentationDefaultSelection(Guid VersionId, string? UserId, string? UserName,
    DateTime SelectedAtUtc, string? IdentitySource);

public sealed class DemoPresentationWorkspace(string root, Func<bool>? authorizeReview = null,
    Func<PresentationOperatorIdentity>? currentOperator = null)
{
    private readonly PresentationLifecycleService lifecycle = new();
    private readonly PresentationImportReadinessService import = new();
    private EventPackageLayout? layout;
    private Guid eventId;
    public IReadOnlyDictionary<Guid, string> DeviceStatus { get; private set; } = new Dictionary<Guid, string>();
    public IReadOnlyDictionary<Guid, string> ReviewStatus { get; private set; } = new Dictionary<Guid, string>();
    public IReadOnlyDictionary<Guid, string> ReviewHistory { get; private set; } = new Dictionary<Guid, string>();
    public IReadOnlyDictionary<Guid, PresentationReviewDecision> ReviewDecisions { get; private set; } = new Dictionary<Guid, PresentationReviewDecision>();
    public IReadOnlyDictionary<Guid, PresentationOperatorIdentity> Uploaders { get; private set; } = new Dictionary<Guid, PresentationOperatorIdentity>();
    public IReadOnlyDictionary<Guid, string> VersionNotes { get; private set; } = new Dictionary<Guid, string>();
    public IReadOnlyDictionary<Guid, Guid> ExplicitDefaults { get; private set; } = new Dictionary<Guid, Guid>();
    public IReadOnlyDictionary<Guid, PresentationDefaultSelection> DefaultSelections { get; private set; } = new Dictionary<Guid, PresentationDefaultSelection>();
    private LocalDbContext Open() => new LocalDbContextFactory().CreateDbContext([layout!.DatabasePath]);

    public async Task InitializeAsync(CatalogEvent catalog, IEnumerable<AgendaSlot> slots)
    {
        layout = await new EventPackageService().CreateAsync(root, catalog.Name, catalog.Year, catalog.Id);
        await using var db = Open();
        await using var tx = await db.Database.BeginTransactionAsync();
        var ev = await db.Events.SingleAsync(e => e.ExternalEventId == catalog.Id);
        eventId = ev.Id;
        var days = await db.EventDays.Where(x => x.LocalEventId == eventId).ToDictionaryAsync(x => x.ExternalDayId);
        var halls = await db.Halls.Where(x => x.LocalEventId == eventId).ToDictionaryAsync(x => x.ExternalHallId);
        var sessions = await db.Sessions.Where(x => x.LocalEventId == eventId).ToDictionaryAsync(x => x.ExternalSessionId);
        var people = await db.Speakers.Where(x => x.LocalEventId == eventId).ToDictionaryAsync(x => x.ExternalSpeakerId);
        var talks = await db.Talks.Where(x => x.LocalEventId == eventId).Include(x => x.TalkSpeakers)
            .Include(x => x.Presentations).ToDictionaryAsync(x => x.ExternalTalkId);
        foreach (var day in catalog.Days)
            if (!days.ContainsKey(day.Id)) days.Add(day.Id, db.EventDays.Add(new() { LocalEvent = ev, ExternalDayId = day.Id, DayNumber = day.Number, EventDate = day.Date }).Entity);
        foreach (var hall in catalog.Halls)
            if (!halls.ContainsKey(hall.Id)) halls.Add(hall.Id, db.Halls.Add(new() { LocalEvent = ev, ExternalHallId = hall.Id, Name = hall.Name }).Entity);
        foreach (var session in catalog.Sessions)
            if (!sessions.ContainsKey(session.Id)) sessions.Add(session.Id, db.Sessions.Add(new() { LocalEvent = ev, EventDay = days[session.DayId], Hall = halls[session.HallId], ExternalSessionId = session.Id, Title = session.Title }).Entity);
        var timeZone = TimeZoneInfo.FindSystemTimeZoneById(catalog.Timezone);
        foreach (var slot in slots)
        {
            var location = sessions[slot.SessionId];
            if (!talks.TryGetValue(slot.TalkId, out var talk))
                talk = db.Talks.Add(new() { LocalEvent = ev, ExternalTalkId = slot.TalkId, Session = location, Title = slot.Title }).Entity;
            talk.Session = location;
            talk.Title = slot.Title;
            talk.DurationMinutes = (int)(slot.End - slot.Start).TotalMinutes;
            talk.ScheduledStartUtc = TimeZoneInfo.ConvertTimeToUtc(location.EventDay.EventDate!.Value.ToDateTime(slot.Start), timeZone);
            var requested = new HashSet<Guid>();
            for (var i = 0; i < slot.Speakers.Length; i++)
            {
                var speaker = slot.Speakers[i];
                if (!people.TryGetValue(speaker.Id, out var person))
                    people.Add(speaker.Id, person = db.Speakers.Add(new() { LocalEvent = ev, ExternalSpeakerId = speaker.Id, DisplayName = speaker.Name }).Entity);
                else person.DisplayName = StaticEventCatalogProvider.NormalizeLegacySpeakerName(catalog, person.ExternalSpeakerId, person.DisplayName);
                requested.Add(person.Id);
                var relation = talk.TalkSpeakers.FirstOrDefault(x => x.LocalSpeakerId == person.Id)
                    ?? db.TalkSpeakers.Add(new() { Talk = talk, Speaker = person }).Entity;
                relation.IsPrimary = i == 0;
            }
            db.TalkSpeakers.RemoveRange(talk.TalkSpeakers.Where(x => !requested.Contains(x.LocalSpeakerId)).ToArray());
            var official = catalog.Talks.FirstOrDefault(t => t.Id == slot.TalkId);
            if (official is not null)
                foreach (var presentation in official.Presentations.Where(p => talk.Presentations.All(x => x.StablePresentationId != p.Id)))
                    db.Presentations.Add(new() { LocalEvent = ev, Talk = talk, StablePresentationId = presentation.Id, Title = presentation.Title });
        }
        await db.SaveChangesAsync();
        await tx.CommitAsync();
    }

    public async Task<List<LocalTalk>> ReadAsync()
    {
        await using var db = Open();
        var talks = await db.Talks.AsNoTracking().AsSplitQuery().Where(x => x.LocalEventId == eventId)
            .Include(x => x.TalkSpeakers).ThenInclude(x => x.Speaker)
            .Include(x => x.Presentations).ThenInclude(x => x.Versions)
            .Include(x => x.Presentations).ThenInclude(x => x.RuntimeState)
            .Include(x => x.Session)
            .OrderBy(x => x.ScheduledStartUtc).ThenBy(x => x.ExternalTalkId).ToListAsync();
        var queue = (await db.SyncQueue.AsNoTracking().Where(x => x.LocalEventId == eventId).ToListAsync())
            .ToLookup(x => x.LocalPresentationVersionId);
        var assignments = (await db.DeviceAssignments.AsNoTracking().Where(x => x.LocalEventId == eventId).ToListAsync())
            .ToLookup(x => x.LocalHallId);
        var deviceStatus = new Dictionary<Guid, string>();
        foreach (var talk in talks)
        foreach (var version in talk.Presentations.SelectMany(p => p.Versions))
        {
            try
            {
                var path = PresentationImportReadinessService.ResolvePackagePath(layout!.RootPath, version.InternalRelativePath ?? version.RelativePath);
                if (!File.Exists(path)) version.IsLocallyAvailable = false;
            }
            catch (ArgumentException) { version.IsLocallyAvailable = false; }
            var hall = talk.Session.LocalHallId;
            var devices = assignments[hall].Select(x => x.LocalDeviceId).ToHashSet();
            if (devices.Count == 0) continue;
            var latest = queue[version.Id].Where(q => q.LocalHallId == hall && q.LocalDeviceId is { } id && devices.Contains(id))
                .GroupBy(q => q.LocalDeviceId).Select(g => g.OrderByDescending(q => q.CreatedAtUtc).First()).ToArray();
            var verified = latest.Count(q => q.State == LocalSyncState.Succeeded && !string.IsNullOrEmpty(q.AcknowledgementId) &&
                string.Equals(q.ExpectedSha256, version.ChecksumSha256, StringComparison.OrdinalIgnoreCase));
            var pending = latest.Count(q => q.State is LocalSyncState.Running or LocalSyncState.Pending or LocalSyncState.AwaitingReconciliation);
            var failed = latest.Count(q => q.State == LocalSyncState.Failed);
            deviceStatus[version.Id] = $"{verified} / {devices.Count} verified" +
                (pending == 0 ? "" : $" · {pending} pending") + (failed == 0 ? "" : $" · {failed} failed");
        }
        DeviceStatus = deviceStatus;
        var defaults = await db.DefaultVersionSelections.AsNoTracking().Where(d => d.Presentation.LocalEventId == eventId)
            .OrderByDescending(d => d.SelectedAtUtc).ThenByDescending(d => d.Id).ToListAsync();
        ExplicitDefaults = defaults.GroupBy(d => d.LocalPresentationId)
            .ToDictionary(g => g.Key, g => g.First().LocalPresentationVersionId);
        var audit = await db.AuditEvents.AsNoTracking().Where(a => a.LocalEventId == eventId &&
            (a.Action == "PresentationHumanReview" || a.Action == "PresentationVersionNote" || a.Action == "PresentationUploader" ||
                a.Action == "PresentationDefaultSelected")).ToListAsync();
        DefaultSelections = defaults.GroupBy(d => d.LocalPresentationId).ToDictionary(g => g.Key, g =>
        {
            var selection = g.First();
            var latest = audit.Where(a => a.Action == "PresentationDefaultSelected" && a.TargetId == selection.LocalPresentationId.ToString("D"))
                .OrderByDescending(a => a.OccurredAtUtc).ThenByDescending(a => a.Id).FirstOrDefault();
            using var payload = JsonDocument.Parse(latest?.AfterJson ?? "{}");
            var json = payload.RootElement;
            string? Text(string name) => json.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
            var matching = Guid.TryParse(Text("versionId"), out var versionId) && versionId == selection.LocalPresentationVersionId;
            return new PresentationDefaultSelection(selection.LocalPresentationVersionId,
                matching ? Text("actorId") : null,
                matching ? Text("actorDisplayName") ?? Text("actor") ?? selection.SelectedBy : selection.SelectedBy,
                selection.SelectedAtUtc, matching ? Text("identitySource") : null);
        });
        ReviewStatus = audit.Where(a => a.Action == "PresentationHumanReview" && Guid.TryParse(a.TargetId, out _))
            .GroupBy(a => Guid.Parse(a.TargetId!)).ToDictionary(g => g.Key,
                g => g.OrderByDescending(a => a.OccurredAtUtc).ThenByDescending(a => a.Id).First().Result!);
        ReviewHistory = audit.Where(a => a.Action == "PresentationHumanReview" && Guid.TryParse(a.TargetId, out _))
            .GroupBy(a => Guid.Parse(a.TargetId!)).ToDictionary(g => g.Key, g => string.Join("\n",
                g.OrderByDescending(a => a.OccurredAtUtc).ThenByDescending(a => a.Id).Select(ReviewSummary)));
        ReviewDecisions = audit.Where(a => a.Action == "PresentationHumanReview" && Guid.TryParse(a.TargetId, out _))
            .GroupBy(a => Guid.Parse(a.TargetId!)).ToDictionary(g => g.Key,
                g => ReadDecision(g.OrderByDescending(a => a.OccurredAtUtc).ThenByDescending(a => a.Id).First()));
        Uploaders = audit.Where(a => a.Action == "PresentationUploader" && Guid.TryParse(a.TargetId, out _))
            .GroupBy(a => Guid.Parse(a.TargetId!)).ToDictionary(g => g.Key,
                g => JsonSerializer.Deserialize<PresentationOperatorIdentity>(g.OrderBy(a => a.OccurredAtUtc).First().AfterJson!)!);
        VersionNotes = audit.Where(a => a.Action == "PresentationVersionNote" && Guid.TryParse(a.TargetId, out _))
            .GroupBy(a => Guid.Parse(a.TargetId!)).ToDictionary(g => g.Key,
                g => JsonSerializer.Deserialize<string>(g.First().AfterJson!) ?? "");
        return talks;
    }

    private static string ReviewSummary(LocalAuditEvent item)
    {
        var summary = $"{item.OccurredAtUtc.ToLocalTime():dd MMM yyyy · HH:mm} · {item.Result}";
        if (string.IsNullOrWhiteSpace(item.AfterJson)) return summary;
        using var payload = JsonDocument.Parse(item.AfterJson);
        return $"{summary} · {payload.RootElement.GetProperty("actor").GetString()} · {payload.RootElement.GetProperty("notes").GetString()}";
    }

    private static PresentationReviewDecision ReadDecision(LocalAuditEvent item)
    {
        using var payload = JsonDocument.Parse(item.AfterJson ?? "{}");
        string? Value(string name) => payload.RootElement.TryGetProperty(name, out var field) && field.ValueKind == JsonValueKind.String ? field.GetString() : null;
        return new(item.Result, Value("actorId"), Value("actorDisplayName") ?? Value("actor"), Value("identitySource"),
            item.OccurredAtUtc, Value("notes") ?? "");
    }

    public async Task<string> ImportAsync(Guid talkId, string? presentationKey, string path, string actor,
        string? notes = null, string? expectedSession = null, DateTime? expectedStart = null)
    {
        await using var db = Open();
        var talk = await db.Talks.Include(t => t.Presentations).Include(t => t.Session).SingleAsync(x => x.Id == talkId && x.LocalEventId == eventId);
        if (expectedSession is not null && (talk.Session.ExternalSessionId != expectedSession || talk.ScheduledStartUtc != expectedStart))
            throw new InvalidOperationException("The selected talk moved. Reopen upload and verify its assignment.");
        if (authorizeReview is not null) EnsureReviewAuthorized();
        var uploader = currentOperator?.Invoke();
        if (uploader is not null)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(uploader.Id);
            ArgumentException.ThrowIfNullOrWhiteSpace(uploader.DisplayName);
        }
        // Serialize registration for this package, including separate desktop processes.
        using var registrationLock = new FileStream(Path.Combine(layout!.RootPath, ".presentation-import.lock"),
            FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        if (presentationKey is not null && !talk.Presentations.Any(p => p.StablePresentationId == presentationKey))
            throw new InvalidOperationException("The presentation does not belong to the selected talk.");
        var key = presentationKey ?? talk.ExternalTalkId + "-PRES-01";
        var result = await import.ImportAsync(db, layout!.RootPath, talkId, path, actor, presentationKey: key);
        if (!result.Registration.AlreadyRegistered && uploader is not null)
        {
            db.AuditEvents.Add(new() { LocalEventId = eventId, Action = "PresentationUploader",
                TargetType = nameof(LocalPresentationVersion), TargetId = result.Registration.Version.Id.ToString("D"),
                Result = "Recorded", AfterJson = JsonSerializer.Serialize(uploader) });
            await db.SaveChangesAsync();
        }
        if (!result.Registration.AlreadyRegistered && !string.IsNullOrWhiteSpace(notes))
        {
            db.AuditEvents.Add(new() { LocalEventId = eventId, Action = "PresentationVersionNote",
                TargetType = nameof(LocalPresentationVersion), TargetId = result.Registration.Version.Id.ToString("D"),
                Result = "Recorded", AfterJson = JsonSerializer.Serialize(notes.Trim()) });
            await db.SaveChangesAsync();
        }
        return result.Registration.AlreadyRegistered
            ? "This file is already registered; no duplicate was added."
            : result.ValidationPassed ? "Version registered and checksum verified. Antivirus approval is pending." : "File validation failed.";
    }

    private void EnsureReviewAuthorized()
    {
        if (authorizeReview?.Invoke() != true)
            throw new UnauthorizedAccessException("The operator is not authorized to review presentations.");
    }

    public async Task<string?> ReviewUnavailableReasonAsync(Guid presentationId, Guid versionId)
    {
        try
        {
            await using var db = Open();
            await RequireReviewVersionAsync(db, presentationId, versionId);
            return null;
        }
        catch (Exception error) when (error is InvalidOperationException or UnauthorizedAccessException or IOException or ArgumentException)
        { return error.Message; }
    }

    private async Task<LocalPresentationVersion> RequireReviewVersionAsync(LocalDbContext db, Guid presentationId, Guid versionId)
    {
        EnsureReviewAuthorized();
        var version = await db.PresentationVersions.Include(v => v.Presentation).ThenInclude(p => p.RuntimeState)
            .SingleOrDefaultAsync(v => v.Id == versionId && v.LocalPresentationId == presentationId &&
                v.Presentation.LocalEventId == eventId)
            ?? throw new InvalidOperationException("The selected presentation version was not found in this event.");
        if (version.State == LocalFileState.Live || await db.PresentationVersions.AnyAsync(v => v.LocalPresentationId == presentationId && v.State == LocalFileState.Live) ||
            version.Presentation.RuntimeState is { ActiveVersionId: not null } or { OpenedVersionId: not null })
            throw new InvalidOperationException("This presentation is active or open for operation.");
        if (version.State == LocalFileState.Failed)
            throw new InvalidOperationException("This version is failed or quarantined and cannot be opened.");
        var decision = await db.AuditEvents.Where(a => a.LocalEventId == eventId && a.Action == "PresentationHumanReview" &&
            a.TargetId == versionId.ToString("D")).OrderByDescending(a => a.OccurredAtUtc).ThenByDescending(a => a.Id)
            .Select(a => a.Result).FirstOrDefaultAsync();
        if (decision == "Rejected") throw new InvalidOperationException("This presentation version was rejected and cannot be opened.");

        var rootPath = layout!.RootPath;
        var source = PresentationImportReadinessService.ResolvePackagePath(rootPath, version.InternalRelativePath ?? version.RelativePath);
        var extension = Path.GetExtension(source).ToLowerInvariant();
        if (!PresentationImportOptions.SupportedExtensions.Contains(extension))
            throw new InvalidOperationException("This file format is not supported for review.");

        var readiness = await import.EvaluateVersionAsync(db, rootPath, versionId);
        if (!readiness.IsReady || version.ScanStatus is not ("Passed" or "Complete"))
        {
            var failures = readiness.Checks.Where(c => c.Status != "Passed")
                .Select(c => $"{c.Name}: {c.Details}").ToList();
            if (version.ScanStatus is not ("Passed" or "Complete"))
                failures.Add($"Antivirus clearance is required ({version.ScanStatus}).");
            throw new InvalidOperationException(failures.Count > 0 ? string.Join(" ", failures) :
                "The registered file is not locally available or eligible.");
        }
        return version;
    }

    public async Task OpenForReviewAsync(Guid presentationId, Guid versionId, string actor,
        Action<string> openReviewCopy)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(actor);
        await using var db = Open();
        var version = await RequireReviewVersionAsync(db, presentationId, versionId);
        var source = PresentationImportReadinessService.ResolvePackagePath(layout!.RootPath, version.InternalRelativePath ?? version.RelativePath);
        var extension = Path.GetExtension(source).ToLowerInvariant();

        // Review is separate from operational playback; never point a viewer at the immutable original.
        var directory = Directory.CreateTempSubdirectory("Technite-Review-");
        var copy = Path.Combine(directory.FullName, $"review-v{version.VersionNumber}{extension}");
        try
        {
            await using (var input = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read))
            await using (var output = new FileStream(copy, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None))
            {
                await input.CopyToAsync(output);
                output.Position = 0;
                var hash = Convert.ToHexString(await SHA256.HashDataAsync(output));
                if (output.Length != version.FileSizeBytes || !hash.Equals(version.ChecksumSha256, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("The review copy does not match the registered file checksum.");
            }
            File.SetAttributes(copy, FileAttributes.ReadOnly);
            // Re-check current authorization, rejection and operational state after
            // copying: another operator may have changed them during the file I/O.
            db.ChangeTracker.Clear();
            await RequireReviewVersionAsync(db, presentationId, versionId);
            openReviewCopy(copy);
        }
        catch
        {
            if (File.Exists(copy))
            {
                File.SetAttributes(copy, FileAttributes.Normal);
                File.Delete(copy);
            }
            directory.Delete();
            throw;
        }
        db.AuditEvents.Add(new() { LocalEventId = eventId, Action = "PresentationReviewLaunch",
            TargetType = nameof(LocalPresentationVersion), TargetId = versionId.ToString("D"),
            Result = "Launch requested", AfterJson = JsonSerializer.Serialize(new { actor }) });
        await db.SaveChangesAsync();
    }

    public async Task ReviewAsync(Guid versionId, bool approve, string actor, string notes)
    {
        EnsureReviewAuthorized();
        ArgumentException.ThrowIfNullOrWhiteSpace(actor);
        if (!approve && string.IsNullOrWhiteSpace(notes))
            throw new InvalidOperationException("Enter a rejection reason.");
        var reviewer = currentOperator?.Invoke();
        if (currentOperator is not null)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(reviewer?.Id);
            ArgumentException.ThrowIfNullOrWhiteSpace(reviewer?.DisplayName);
        }
        await using var db = Open();
        await using var transaction = await db.Database.BeginTransactionAsync();
        var version = await db.PresentationVersions.Include(v => v.Presentation).ThenInclude(p => p.RuntimeState)
            .SingleOrDefaultAsync(v => v.Id == versionId && v.Presentation.LocalEventId == eventId)
            ?? throw new InvalidOperationException("The selected presentation version is unavailable in this event.");
        if (version.State == LocalFileState.Live || version.Presentation.RuntimeState is { ActiveVersionId: not null } or { OpenedVersionId: not null }
            || await db.PresentationVersions.AnyAsync(v => v.LocalPresentationId == version.LocalPresentationId && v.State == LocalFileState.Live))
            throw new InvalidOperationException("An active or open version cannot be reviewed.");
        var explicitDefault = await db.DefaultVersionSelections.Where(d => d.LocalPresentationId == version.LocalPresentationId)
            .OrderByDescending(d => d.SelectedAtUtc).ThenByDescending(d => d.Id).Select(d => (Guid?)d.LocalPresentationVersionId).FirstOrDefaultAsync();
        if (!approve && (explicitDefault == versionId || version.Presentation.DefaultVersionId == versionId))
            throw new InvalidOperationException("Select a different default before rejecting this version.");
        if (approve && (version.State == LocalFileState.Failed || version.ScanStatus is not ("Passed" or "Complete") ||
            !(await import.EvaluateVersionAsync(db, layout!.RootPath, versionId)).IsReady))
            throw new InvalidOperationException("Only an eligible, validated and scanned version can be approved.");
        EnsureReviewAuthorized();
        if (reviewer is not null && currentOperator!().Id != reviewer.Id)
            throw new UnauthorizedAccessException("The reviewer changed during this operation. Please retry.");
        db.AuditEvents.Add(new() { LocalEventId = eventId, Action = "PresentationHumanReview",
            TargetType = nameof(LocalPresentationVersion), TargetId = versionId.ToString("D"),
            Result = approve ? "Approved" : "Rejected", AfterJson = JsonSerializer.Serialize(new {
                actor = reviewer?.DisplayName ?? actor, actorId = reviewer?.Id,
                actorDisplayName = reviewer?.DisplayName ?? actor, identitySource = reviewer?.Kind, notes = notes.Trim() }) });
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
    }

    public async Task<string> ValidateAsync(Guid versionId)
    {
        await using var db = Open();
        var version = await db.PresentationVersions.Include(v => v.Presentation).ThenInclude(p => p.RuntimeState)
            .SingleAsync(v => v.Id == versionId && v.Presentation.LocalEventId == eventId);
        if (version.State == LocalFileState.Live || version.Presentation.RuntimeState?.ActiveVersionId == versionId ||
            version.Presentation.RuntimeState?.OpenedVersionId == versionId)
            throw new InvalidOperationException("An active or open version cannot be revalidated.");
        if (!await import.ValidateImportedFileAsync(db, layout!.RootPath, versionId))
            return "File verification failed. Check the registered file and checksum.";
        var scan = await import.CompleteScanAsync(db, layout.RootPath, versionId);
        return scan.Details;
    }

    public async Task PromoteAsync(Guid presentationId, Guid versionId, string actor)
    {
        if (authorizeReview is not null) EnsureReviewAuthorized();
        var selector = currentOperator?.Invoke();
        if (currentOperator is not null)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(selector?.Id);
            ArgumentException.ThrowIfNullOrWhiteSpace(selector?.DisplayName);
        }
        await using var db = Open();
        var item = await db.Presentations.Include(x => x.RuntimeState).Include(x => x.Versions)
            .SingleAsync(x => x.Id == presentationId && x.LocalEventId == eventId);
        if (!item.Versions.Any(v => v.Id == versionId))
            throw new InvalidOperationException("The version does not belong to the selected presentation.");
        if (item.RuntimeState is { ActiveVersionId: not null } or { OpenedVersionId: not null } ||
            item.Versions.Any(v => v.State == LocalFileState.Live))
            throw new InvalidOperationException("An active or open presentation cannot be promoted.");
        var readiness = await import.EvaluateVersionAsync(db, layout!.RootPath, versionId);
        if (!readiness.IsReady) throw new InvalidOperationException("The version is not ready for promotion.");
        if (authorizeReview is not null)
        {
            EnsureReviewAuthorized();
            var decision = await db.AuditEvents.Where(a => a.LocalEventId == eventId && a.Action == "PresentationHumanReview"
                && a.TargetId == versionId.ToString("D")).OrderByDescending(a => a.OccurredAtUtc).ThenByDescending(a => a.Id)
                .Select(a => a.Result).FirstOrDefaultAsync();
            if (decision != "Approved") throw new InvalidOperationException("Approve the eligible version before setting it as default.");
        }
        if (authorizeReview is not null) EnsureReviewAuthorized();
        if (selector is not null && currentOperator!().Id != selector.Id)
            throw new UnauthorizedAccessException("The operator changed during default selection. Please retry.");
        await lifecycle.SelectDefaultVersionAsync(db, presentationId, versionId, selector?.DisplayName ?? actor,
            selectedByUserId: selector?.Id, identitySource: selector?.Kind);
        if (item.LocalTalkId is { } talkId)
            await lifecycle.SynchronizeTalkFolderAsync(db, layout.RootPath, talkId);
    }
}
