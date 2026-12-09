using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using AVSystem.Core.Domain;
using AVSystem.Infrastructure.Persistence.Local;
using Microsoft.EntityFrameworkCore;

namespace AVSystem.Core.Tests;

public sealed class DoctorFolderMoveSafetyTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(int.MinValue)]
    public async Task QA006_Invalid_target_day_is_rejected_without_mutation(int day)
    {
        await using var fixture = await MoveFixture.CreateAsync();
        await fixture.AssertRejectedUnchangedAsync<ArgumentOutOfRangeException>(() => fixture.MoveAsync(day));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task QA006_Same_invalid_day_cannot_bypass_validation(int day)
    {
        await using var fixture = await MoveFixture.CreateAsync();
        fixture.Folder.DayNumber = day;
        await fixture.Db.SaveChangesAsync();
        await fixture.AssertRejectedUnchangedAsync<ArgumentOutOfRangeException>(() => fixture.MoveAsync(day));
    }

    [Fact]
    public async Task QA006_Invalid_day_is_rejected_before_database_or_path_access()
    {
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            new DoctorFolderMoveService().MoveAsync(null!, "not-a-package", Guid.Empty, 0));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(int.MinValue)]
    public async Task QA006_Public_day_path_builders_reject_non_positive_days(int day)
    {
        await using var fixture = await MoveFixture.CreateAsync();
        var layout = new EventPackageLayout(fixture.PackageRoot);
        await fixture.AssertRejectedUnchangedAsync<ArgumentOutOfRangeException>(() => Task.FromResult(layout.DayPath(day)));
        await fixture.AssertRejectedUnchangedAsync<ArgumentOutOfRangeException>(() => Task.FromResult(EventPackageLayout.RelativeDoctorPath(day, "qa", "QA Doctor")));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(100)]
    [InlineData(int.MaxValue)]
    public async Task QA006_Valid_positive_days_have_no_invented_maximum(int day)
    {
        await using var fixture = await MoveFixture.CreateAsync();
        var id = fixture.Version.Id;
        await fixture.MoveAsync(day);
        await using var read = fixture.NewReadContext();
        var folder = await read.SpeakerFolders.SingleAsync();
        var version = await read.PresentationVersions.SingleAsync();
        Assert.Equal(day, folder.DayNumber);
        Assert.Equal(id, version.Id);
        Assert.Equal(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 }, File.ReadAllBytes(Path.Combine(fixture.PackageRoot, version.RelativePath)));
        var layout = new EventPackageLayout(fixture.PackageRoot);
        Assert.Equal(Path.Combine(fixture.PackageRoot, "Days", $"Day-{day:00}"), layout.DayPath(day));
        Assert.Equal($"Days/Day-{day:00}/Doctor-qa-qa-doctor", EventPackageLayout.RelativeDoctorPath(day, "qa", "QA Doctor").Replace('\\', '/'));
    }

    [Theory]
    [InlineData(LocalFileState.Prepared, 1)]
    [InlineData(LocalFileState.Live, 1)]
    [InlineData(LocalFileState.Prepared, 2)]
    [InlineData(LocalFileState.Live, 2)]
    public async Task QA001_Protected_folder_is_rejected_without_mutation(LocalFileState state, int day)
    {
        await using var fixture = await MoveFixture.CreateAsync();
        fixture.Version.State = state;
        await fixture.Db.SaveChangesAsync();
        await fixture.AssertRejectedUnchangedAsync<InvalidOperationException>(() => fixture.MoveAsync(day));
    }

    [Fact]
    public async Task QA001_One_protected_version_rejects_the_entire_mixed_folder()
    {
        await using var fixture = await MoveFixture.CreateAsync();
        fixture.Db.Add(new LocalPresentationVersion
        {
            Presentation = fixture.Version.Presentation,
            StableVersionId = "protected-second", VersionNumber = 2,
            RelativePath = fixture.SourceRelative + "/second.bin", R2ObjectKey = "qa-only",
            ChecksumSha256 = new string('b', 64), State = LocalFileState.Live
        });
        File.WriteAllBytes(Path.Combine(fixture.SourcePath, "second.bin"), [9, 10, 11]);
        await fixture.Db.SaveChangesAsync();
        await fixture.AssertRejectedUnchangedAsync<InvalidOperationException>(() => fixture.MoveAsync(1));
    }

    [Theory]
    [InlineData(LocalFileState.Prepared)]
    [InlineData(LocalFileState.Live)]
    public async Task QA001_Persisted_protection_is_checked_even_when_the_context_is_stale(LocalFileState state)
    {
        await using var fixture = await MoveFixture.CreateAsync();
        await using (var writer = fixture.NewWriteContext())
        {
            var version = await writer.PresentationVersions.SingleAsync();
            version.State = state;
            await writer.SaveChangesAsync();
        }
        Assert.Equal(LocalFileState.Available, fixture.Version.State);
        await fixture.AssertRejectedUnchangedAsync<InvalidOperationException>(() => fixture.MoveAsync(1));
    }

    [Theory]
    [InlineData(LocalFileState.Prepared)]
    [InlineData(LocalFileState.Live)]
    public async Task QA001_Unsaved_tracked_protection_is_not_persisted_or_bypassed(LocalFileState state)
    {
        await using var fixture = await MoveFixture.CreateAsync();
        fixture.Version.State = state;
        await fixture.AssertRejectedUnchangedAsync<InvalidOperationException>(() => fixture.MoveAsync(1));
    }

    [Theory]
    [InlineData(LocalFileState.Available)]
    [InlineData(LocalFileState.Pending)]
    [InlineData(LocalFileState.Downloading)]
    [InlineData(LocalFileState.Verifying)]
    [InlineData(LocalFileState.Failed)]
    public async Task QA001_Unprotected_states_retain_existing_move_behavior(LocalFileState state)
    {
        await using var fixture = await MoveFixture.CreateAsync();
        fixture.Version.State = state;
        await fixture.Db.SaveChangesAsync();
        var id = fixture.Version.Id;
        await fixture.MoveAsync(1);
        await using var read = fixture.NewReadContext();
        var version = await read.PresentationVersions.SingleAsync();
        Assert.Equal(id, version.Id);
        Assert.Equal(state, version.State);
        Assert.Equal(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 }, File.ReadAllBytes(Path.Combine(fixture.PackageRoot, version.RelativePath)));
    }

    [Fact]
    public async Task QA001_Protected_version_in_another_doctor_folder_does_not_block_this_move()
    {
        await using var fixture = await MoveFixture.CreateAsync();
        var otherFolder = new LocalSpeakerFolder
        {
            LocalEventId = fixture.Folder.LocalEventId, StableSpeakerId = "other-doctor",
            DisplayName = "Other", DayNumber = 2, RelativePath = "Days/Day-02/Doctor-other"
        };
        var otherPresentation = new LocalPresentation
        {
            LocalEventId = fixture.Folder.LocalEventId, SpeakerFolder = otherFolder,
            StablePresentationId = "other-presentation", Title = "Other"
        };
        var otherVersion = new LocalPresentationVersion
        {
            Presentation = otherPresentation, StableVersionId = "other-version", VersionNumber = 1,
            RelativePath = otherFolder.RelativePath + "/other.bin", R2ObjectKey = "qa-only",
            ChecksumSha256 = new string('c', 64), State = LocalFileState.Prepared
        };
        fixture.Db.AddRange(otherFolder, otherPresentation, otherVersion);
        await fixture.Db.SaveChangesAsync();
        await fixture.MoveAsync(1);
        await using var read = fixture.NewReadContext();
        var other = await read.PresentationVersions.SingleAsync(x => x.Id == otherVersion.Id);
        Assert.Equal(otherVersion.RelativePath, other.RelativePath);
        Assert.Equal(LocalFileState.Prepared, other.State);
    }

    [Theory]
    [InlineData("parent")]
    [InlineData("absolute")]
    [InlineData("contained-parent")]
    [InlineData("package-root")]
    public async Task QA002_Unsafe_source_is_rejected_without_mutation(string kind)
    {
        await using var fixture = await MoveFixture.CreateAsync();
        fixture.Folder.RelativePath = kind switch
        {
            "parent" => "../package-sibling",
            "absolute" => fixture.SourcePath,
            "contained-parent" => "Days/../" + fixture.SourceRelative,
            _ => "."
        };
        if (kind == "parent")
        {
            Directory.CreateDirectory(Path.Combine(fixture.ScopeRoot, "package-sibling"));
            File.WriteAllText(Path.Combine(fixture.ScopeRoot, "package-sibling", "qa.bin"), "sibling QA bytes");
        }
        fixture.Version.RelativePath = fixture.Folder.RelativePath + "/qa.bin";
        await fixture.Db.SaveChangesAsync();
        await fixture.AssertRejectedUnchangedAsync<ArgumentException>(() => fixture.MoveAsync(1));
    }

    [Theory]
    [InlineData("parent")]
    [InlineData("absolute")]
    [InlineData("contained-parent")]
    [InlineData("sibling-prefix")]
    [InlineData("folder-itself")]
    public async Task QA002_Unsafe_version_is_rejected_before_moving_any_files(string kind)
    {
        await using var fixture = await MoveFixture.CreateAsync();
        fixture.Version.RelativePath = kind switch
        {
            "parent" => "../package-sibling/qa.bin",
            "absolute" => Path.Combine(fixture.SourcePath, "qa.bin"),
            "contained-parent" => fixture.SourceRelative + "/nested/../qa.bin",
            "sibling-prefix" => fixture.SourceRelative + "-other/qa.bin",
            _ => fixture.SourceRelative
        };
        await fixture.Db.SaveChangesAsync();
        await fixture.AssertRejectedUnchangedAsync<ArgumentException>(() => fixture.MoveAsync(1));
    }

    [Fact]
    public async Task QA002_All_versions_are_validated_before_mutation()
    {
        await using var fixture = await MoveFixture.CreateAsync();
        fixture.Db.Add(new LocalPresentationVersion
        {
            Presentation = fixture.Version.Presentation,
            StableVersionId = "unsafe-second", VersionNumber = 2,
            RelativePath = "../package-sibling/second.bin", R2ObjectKey = "qa-only",
            ChecksumSha256 = new string('b', 64)
        });
        await fixture.Db.SaveChangesAsync();
        await fixture.AssertRejectedUnchangedAsync<ArgumentException>(() => fixture.MoveAsync(1));
    }

    [Fact]
    public async Task QA002_Same_day_does_not_bypass_unsafe_path_validation()
    {
        await using var fixture = await MoveFixture.CreateAsync();
        fixture.Version.RelativePath = "../package-sibling/qa.bin";
        await fixture.Db.SaveChangesAsync();
        await fixture.AssertRejectedUnchangedAsync<ArgumentException>(() => fixture.MoveAsync(2));
    }

    [Theory]
    [InlineData("source")]
    [InlineData("destination")]
    [InlineData("version")]
    [InlineData("package-root")]
    public async Task QA002_Reparse_point_is_rejected_without_mutation(string location)
    {
        await using var fixture = await MoveFixture.CreateAsync();
        var outside = Path.Combine(fixture.ScopeRoot, "qa-owned-link-target");
        Directory.CreateDirectory(outside);
        File.WriteAllText(Path.Combine(outside, "qa.bin"), "junction target QA bytes");
        var packageArgument = fixture.PackageRoot;
        var link = location switch
        {
            "source" => Path.Combine(fixture.PackageRoot, "linked-source"),
            "destination" => Path.Combine(fixture.PackageRoot, "Days", "Day-01"),
            "version" => Path.Combine(fixture.SourcePath, "linked-version"),
            _ => Path.Combine(fixture.ScopeRoot, "linked-package")
        };
        fixture.CreateDirectoryLink(link, location == "package-root" ? fixture.PackageRoot : outside);
        if (location == "source")
        {
            fixture.Folder.RelativePath = "linked-source";
            fixture.Version.RelativePath = "linked-source/qa.bin";
        }
        if (location == "version") fixture.Version.RelativePath = fixture.SourceRelative + "/linked-version/qa.bin";
        if (location == "package-root") packageArgument = link;
        await fixture.Db.SaveChangesAsync();
        await fixture.AssertRejectedUnchangedAsync<IOException>(() => fixture.MoveAsync(1, packageArgument));
    }

    [Fact]
    public async Task QA002_Valid_move_preserves_bytes_ids_and_rewrites_canonical_paths()
    {
        await using var fixture = await MoveFixture.CreateAsync();
        fixture.Folder.RelativePath = fixture.SourceRelative.Replace('/', '\\');
        fixture.Version.RelativePath = (fixture.SourceRelative + "/qa.bin").Replace('/', '\\');
        await fixture.Db.SaveChangesAsync();
        var id = fixture.Version.Id;
        var bytes = File.ReadAllBytes(Path.Combine(fixture.SourcePath, "qa.bin"));
        await fixture.MoveAsync(1);
        await using var read = fixture.NewReadContext();
        var version = await read.PresentationVersions.SingleAsync();
        Assert.Equal(id, version.Id);
        Assert.StartsWith("Days/Day-01/", version.RelativePath);
        Assert.Equal(bytes, File.ReadAllBytes(Path.Combine(fixture.PackageRoot, version.RelativePath)));
        Assert.False(Directory.Exists(fixture.SourcePath));
    }

    [Fact]
    public async Task QA002_Valid_same_day_is_a_no_op()
    {
        await using var fixture = await MoveFixture.CreateAsync();
        var before = await fixture.SnapshotAsync();
        await fixture.MoveAsync(2);
        Assert.Equal(before, await fixture.SnapshotAsync());
    }

    [Theory]
    [InlineData("volume")]
    [InlineData("relative")]
    [InlineData("traversal")]
    [InlineData("empty")]
    public async Task QA002_Invalid_package_root_is_rejected_without_mutation(string kind)
    {
        await using var fixture = await MoveFixture.CreateAsync();
        var root = kind switch
        {
            "volume" => Path.GetPathRoot(fixture.PackageRoot)!,
            "relative" => "package",
            "traversal" => fixture.PackageRoot + "/../package",
            _ => ""
        };
        await fixture.AssertRejectedUnchangedAsync<ArgumentException>(() => fixture.MoveAsync(1, root));
    }

    [Fact]
    public async Task QA002_File_cannot_be_used_as_package_root()
    {
        await using var fixture = await MoveFixture.CreateAsync();
        await fixture.AssertRejectedUnchangedAsync<DirectoryNotFoundException>(
            () => fixture.MoveAsync(1, Path.Combine(fixture.SourcePath, "qa.bin")));
    }

    [Theory]
    [InlineData("C:relative")]
    [InlineData("\\\\server\\share\\doctor")]
    [InlineData("\\doctor")]
    [InlineData("Days/Day-02/Doctor-qa-qa-doctor.")]
    [InlineData("Days/Day-02/Doctor-qa-qa-doctor ")]
    [InlineData("Days/Day-02/Doctor-qa-qa-doctor/qa.bin:stream")]
    public async Task QA002_Windows_rooted_and_ambiguous_stored_paths_are_rejected(string path)
    {
        await using var fixture = await MoveFixture.CreateAsync();
        fixture.Version.RelativePath = path;
        await fixture.Db.SaveChangesAsync();
        await fixture.AssertRejectedUnchangedAsync<ArgumentException>(() => fixture.MoveAsync(1));
    }

    private sealed class MoveFixture : IAsyncDisposable
    {
        public string ScopeRoot { get; } = Directory.CreateTempSubdirectory("technite-safety-batch1-").FullName;
        public string PackageRoot => Path.Combine(ScopeRoot, "package");
        public string SourceRelative => "Days/Day-02/Doctor-qa-qa-doctor";
        public string SourcePath => Path.Combine(PackageRoot, SourceRelative);
        public LocalDbContext Db { get; private set; } = null!;
        public LocalSpeakerFolder Folder { get; private set; } = null!;
        public LocalPresentationVersion Version { get; private set; } = null!;

        private MoveFixture() { }

        public static async Task<MoveFixture> CreateAsync()
        {
            var fixture = new MoveFixture();
            Directory.CreateDirectory(fixture.SourcePath);
            var db = new LocalDbContext(new DbContextOptionsBuilder<LocalDbContext>()
                .UseSqlite($"Data Source={Path.Combine(fixture.PackageRoot, "fixture.sqlite")};Pooling=False").Options);
            await db.Database.EnsureCreatedAsync();
            var ev = new LocalEvent { ExternalEventId = "qa-event", EventName = "QA", EventYear = 2026, PackageName = "package" };
            var folder = new LocalSpeakerFolder { LocalEvent = ev, StableSpeakerId = "qa", DisplayName = "QA Doctor", DayNumber = 2, RelativePath = fixture.SourceRelative };
            var presentation = new LocalPresentation { LocalEvent = ev, SpeakerFolder = folder, StablePresentationId = "qa-presentation", Title = "QA" };
            var version = new LocalPresentationVersion
            {
                Presentation = presentation, StableVersionId = "qa-version", VersionNumber = 1,
                RelativePath = fixture.SourceRelative + "/qa.bin", R2ObjectKey = "qa-only",
                ChecksumSha256 = new string('a', 64), FileSizeBytes = 8, State = LocalFileState.Available
            };
            db.AddRange(ev, folder, presentation, version,
                new LocalAgendaItem { LocalEvent = ev, SpeakerFolder = folder, ExternalAgendaItemId = "qa-talk", DayNumber = 2, Title = "QA" });
            await db.SaveChangesAsync();
            File.WriteAllBytes(Path.Combine(fixture.SourcePath, "qa.bin"), [1, 2, 3, 4, 5, 6, 7, 8]);
            fixture.Db = db;
            fixture.Folder = folder;
            fixture.Version = version;
            return fixture;
        }

        public LocalDbContext NewReadContext() => new(new DbContextOptionsBuilder<LocalDbContext>()
            .UseSqlite($"Data Source={Path.Combine(PackageRoot, "fixture.sqlite")};Mode=ReadOnly;Pooling=False").Options);

        public LocalDbContext NewWriteContext() => new(new DbContextOptionsBuilder<LocalDbContext>()
            .UseSqlite($"Data Source={Path.Combine(PackageRoot, "fixture.sqlite")};Pooling=False").Options);

        public Task MoveAsync(int day, string? root = null) => new DoctorFolderMoveService().MoveAsync(Db, root ?? PackageRoot, Folder.Id, day);

        public async Task AssertRejectedUnchangedAsync<T>(Func<Task> action) where T : Exception
        {
            var before = await SnapshotAsync();
            var trackedBefore = TrackedSnapshot();
            var error = await Record.ExceptionAsync(action);
            Assert.Equal(before, await SnapshotAsync());
            Assert.Equal(trackedBefore, TrackedSnapshot());
            Assert.IsAssignableFrom<T>(error);
        }

        private string TrackedSnapshot() => JsonSerializer.Serialize(Db.ChangeTracker.Entries()
            .OrderBy(entry => entry.Metadata.Name).ThenBy(entry => entry.Property("Id").CurrentValue?.ToString())
            .Select(entry => new
            {
                Type = entry.Metadata.Name, entry.State,
                Properties = entry.Properties.OrderBy(property => property.Metadata.Name)
                    .Select(property => new { property.Metadata.Name, property.CurrentValue, property.OriginalValue, property.IsModified })
            }));

        public async Task<string> SnapshotAsync()
        {
            await using var read = NewReadContext();
            var rows = JsonSerializer.Serialize(new
            {
                Events = await read.Events.AsNoTracking().OrderBy(x => x.Id).ToListAsync(),
                Folders = await read.SpeakerFolders.AsNoTracking().OrderBy(x => x.Id).ToListAsync(),
                Presentations = await read.Presentations.AsNoTracking().OrderBy(x => x.Id).ToListAsync(),
                Versions = await read.PresentationVersions.AsNoTracking().OrderBy(x => x.Id).ToListAsync(),
                Agenda = await read.AgendaItems.AsNoTracking().OrderBy(x => x.Id).ToListAsync(),
                Audit = await read.AuditEvents.AsNoTracking().OrderBy(x => x.Id).ToListAsync(),
                Queue = await read.SyncQueue.AsNoTracking().OrderBy(x => x.Id).ToListAsync()
            });
            var tree = new List<string>();
            void Walk(string directory)
            {
                foreach (var path in Directory.EnumerateFileSystemEntries(directory).Order(StringComparer.Ordinal))
                {
                    var relative = Path.GetRelativePath(ScopeRoot, path);
                    var attributes = File.GetAttributes(path);
                    if (attributes.HasFlag(FileAttributes.ReparsePoint))
                        tree.Add(relative + "|link|" + new DirectoryInfo(path).LinkTarget);
                    else if (attributes.HasFlag(FileAttributes.Directory)) { tree.Add(relative + "|directory"); Walk(path); }
                    else tree.Add(relative + "|file|" + Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))));
                }
            }
            Walk(ScopeRoot);
            return rows + "\n" + string.Join("\n", tree);
        }

        public void CreateDirectoryLink(string link, string target)
        {
            Assert.StartsWith(ScopeRoot + Path.DirectorySeparatorChar, Path.GetFullPath(link), StringComparison.OrdinalIgnoreCase);
            Assert.StartsWith(ScopeRoot + Path.DirectorySeparatorChar, Path.GetFullPath(target), StringComparison.OrdinalIgnoreCase);
            Directory.CreateDirectory(Path.GetDirectoryName(link)!);
            if (OperatingSystem.IsWindows())
            {
                var info = new ProcessStartInfo("cmd.exe") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
                foreach (var argument in new[] { "/c", "mklink", "/J", link, target }) info.ArgumentList.Add(argument);
                using var process = Process.Start(info)!;
                var output = process.StandardOutput.ReadToEnd() + process.StandardError.ReadToEnd();
                process.WaitForExit();
                Assert.True(process.ExitCode == 0, output);
            }
            else Directory.CreateSymbolicLink(link, target);
            Assert.True(File.GetAttributes(link).HasFlag(FileAttributes.ReparsePoint));
        }

        public async ValueTask DisposeAsync()
        {
            await Db.DisposeAsync();
            // Retain the uniquely allocated QA fixture for review. Never recursively
            // delete a tree whose junctions may have moved during a deliberately red test.
        }
    }
}
