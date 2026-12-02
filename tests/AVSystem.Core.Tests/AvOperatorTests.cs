using AVSystem.Core.AvOperator;
using AVSystem.Infrastructure.AvOperator;

namespace AVSystem.Core.Tests;

public sealed class AvOperatorTests
{
    private const string Hash = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
    private static readonly VersionIdentity Version = new(Guid.Parse("12345678-1234-1234-1234-123456789012"), VersionOrigin.Authoritative);
    private static OperatorContext Context(string hall = "hall-a", string actor = "operator-a", string device = "av-a") =>
        new(actor, device, [Grant(hall, actor, device)]);
    private static OperatorGrant Grant(string hall, string actor = "operator-a", string device = "av-a") =>
        new(actor, device, "event-a", hall, new HashSet<OperatorCapability> {
            OperatorCapability.ViewAssignedWork, OperatorCapability.Upload, OperatorCapability.InitiateTransfer, OperatorCapability.ViewHistory });
    private static TalkPresentation Talk(string id = "talk-a", string hall = "hall-a", string day = "day-1") => new()
    {
        Identity = new("event-a", id), EventName = "Test event", DayId = day, DayName = day,
        HallId = hall, HallName = hall, SessionName = "Test session", SpeakerId = "speaker-a",
        SpeakerName = "Test speaker", Title = id, Upload = UploadAvailability.Missing,
        TargetDeviceId = "podium-a", TargetDeviceName = "Test podium"
    };
    private static TalkPresentation Verified() => Talk() with
    {
        Upload = UploadAvailability.Accepted, SelectedVersion = new(Version, Hash, 100),
        Verification = new("podium-a", Version, VerificationState.Verified, Hash, 100, DateTimeOffset.UtcNow),
        Connection = PodiumConnection.Online
    };

    [Fact]
    public void One_workstation_can_view_multiple_authorized_halls()
    {
        var context = Context() with { Grants = [Grant("hall-a"), Grant("hall-b")] };
        Assert.Equal(2, OperatorRules.Filter([Talk(), Talk("talk-b", "hall-b"), Talk("talk-c", "hall-c")], context).Count);
    }

    [Fact]
    public void Two_operators_and_workstations_remain_scoped_to_their_grants()
    {
        var first = Context(); var second = Context("hall-b", "operator-b", "av-b");
        var talks = new[] { Talk(), Talk("talk-b", "hall-b") };
        Assert.Equal("hall-a", Assert.Single(OperatorRules.Filter(talks, first)).HallId);
        Assert.Equal("hall-b", Assert.Single(OperatorRules.Filter(talks, second)).HallId);
        Assert.Empty(OperatorRules.Filter(talks, first with { SourceDeviceId = "av-b" }));
        Assert.Empty(OperatorRules.Filter(talks, first with { OperatorId = "operator-b" }));
    }

    [Fact]
    public void Multiple_talks_and_days_for_the_same_speaker_are_not_collapsed()
    {
        var talks = new[] { Talk(), Talk("talk-b", day: "day-2") };
        Assert.Equal(2, OperatorRules.Filter(talks, Context()).Count);
        Assert.Equal("talk-b", Assert.Single(OperatorRules.Filter(talks, Context(), dayId: "day-2")).Identity.TalkId);
    }

    [Fact]
    public void Search_and_missing_filter_apply_to_talks_not_speakers()
    {
        var uploaded = Talk("uploaded") with { Upload = UploadAvailability.Accepted };
        var talks = new[] { Talk("missing"), uploaded, Talk("unknown") with { Upload = UploadAvailability.Unknown } };
        Assert.Equal("missing", Assert.Single(OperatorRules.Filter(talks, Context(), filter: PresentationFilter.Missing)).Identity.TalkId);
        Assert.Equal("uploaded", Assert.Single(OperatorRules.Filter(talks, Context(), search: " UPLOADED ")).Identity.TalkId);
        Assert.Equal(3, OperatorRules.Filter(talks, Context(), search: "TEST SPEAKER").Count);
        Assert.Empty(OperatorRules.Filter(talks, Context(), eventId: "another-event"));
        Assert.Empty(OperatorRules.Filter(talks, Context(), hallIds: new HashSet<string>()));
    }

    [Fact]
    public void Cloud_acceptance_is_not_podium_verification()
    {
        var talk = Talk() with { Upload = UploadAvailability.Accepted };
        Assert.False(talk.HasVerifiedSelectedFile);
        Assert.Single(OperatorRules.Filter([talk], Context(), filter: PresentationFilter.UploadedNotVerified));
        Assert.Empty(OperatorRules.Filter([talk], Context(), filter: PresentationFilter.VerifiedFiles));
    }

    [Fact]
    public void Verification_is_specific_to_device_version_hash_size_and_timestamp()
    {
        var talk = Verified(); var proof = talk.Verification!;
        Assert.True(talk.HasVerifiedSelectedFile);
        Assert.False((talk with { Verification = proof with { DeviceId = "podium-b" } }).HasVerifiedSelectedFile);
        Assert.False((talk with { Verification = proof with { Version = new(Guid.NewGuid(), VersionOrigin.Authoritative) } }).HasVerifiedSelectedFile);
        Assert.False((talk with { Verification = proof with { ChecksumSha256 = new string('b', 64) } }).HasVerifiedSelectedFile);
        Assert.False((talk with { Verification = proof with { FileSizeBytes = 99 } }).HasVerifiedSelectedFile);
        Assert.False((talk with { Verification = proof with { VerifiedAt = null } }).HasVerifiedSelectedFile);
        Assert.False((talk with { Verification = proof with { State = VerificationState.Staged } }).HasVerifiedSelectedFile);
        Assert.False((talk with { SelectedVersion = new(Version, "not-a-hash", 100) }).HasVerifiedSelectedFile);
    }

    [Fact]
    public void New_immutable_version_does_not_change_the_selected_or_live_version()
    {
        var selected = Verified(); var newUpload = new PresentationVersionReference(new(Guid.NewGuid(), VersionOrigin.Authoritative), Hash, 100);
        Assert.NotEqual(selected.SelectedVersion!.Identity, newUpload.Identity);
        Assert.Equal(Version, selected.SelectedVersion.Identity);
        Assert.True(selected.HasVerifiedSelectedFile);
        Assert.False((selected with { SelectedVersion = newUpload }).HasVerifiedSelectedFile);
        // Filenames deliberately do not identify versions; no upload or file mutation runs here.
    }

    [Theory]
    [InlineData(PodiumConnection.Stale)]
    [InlineData(PodiumConnection.Offline)]
    [InlineData(PodiumConnection.Unknown)]
    public void Stored_verification_does_not_imply_current_playback_readiness(PodiumConnection connection)
    {
        var talk = Verified() with { Connection = connection, Playback = PlaybackReadiness.Ready };
        Assert.True(talk.HasVerifiedSelectedFile);
        Assert.False(talk.IsReadyForPlayback);
        Assert.Equal(connection, talk.Connection);
    }

    [Fact]
    public void Verified_bytes_without_playback_evidence_are_not_playback_ready()
    {
        Assert.False(Verified().IsReadyForPlayback);
        Assert.True((Verified() with { Playback = PlaybackReadiness.Ready }).IsReadyForPlayback);
    }

    [Fact]
    public void Unauthorized_cross_hall_event_or_target_transfer_is_denied()
    {
        Assert.True(OperatorRules.CanInitiateTransfer(Context(), Talk(), "event-a", "hall-a", "podium-a"));
        Assert.False(OperatorRules.CanInitiateTransfer(Context(), Talk(), "event-a", "hall-b", "podium-a"));
        Assert.False(OperatorRules.CanInitiateTransfer(Context(), Talk(), "event-b", "hall-a", "podium-a"));
        Assert.False(OperatorRules.CanInitiateTransfer(Context(), Talk(), "event-a", "hall-a", "podium-b"));
        Assert.False(OperatorRules.CanInitiateTransfer(null, Talk(), "event-a", "hall-a", "podium-a"));
    }

    [Fact]
    public void Administration_does_not_implicitly_grant_upload_transfer_or_live_control()
    {
        var context = Context() with { Grants = [Grant("hall-a") with { Capabilities = new HashSet<OperatorCapability> { OperatorCapability.Administer } }] };
        Assert.False(OperatorRules.IsAuthorized(context, "event-a", "hall-a", OperatorCapability.Upload));
        Assert.False(OperatorRules.IsAuthorized(context, "event-a", "hall-a", OperatorCapability.InitiateTransfer));
        Assert.DoesNotContain(Enum.GetNames<OperatorCapability>(), n => n.Contains("Live") || n.Contains("Delete"));
    }

    [Fact]
    public void Provisional_and_authoritative_references_cannot_be_silently_equated()
    {
        var talk = Verified();
        Assert.False((talk with { Verification = talk.Verification! with { Version = Version with { Origin = VersionOrigin.Provisional } } }).HasVerifiedSelectedFile);
    }

    [Fact]
    public async Task Unavailable_provider_never_invents_assignments_history_or_transfer_success()
    {
        var services = new UnavailableAvOperatorServices();
        var workspace = new OperatorWorkspace(services);
        await workspace.RefreshAsync();
        Assert.False(workspace.IsAvailable);
        Assert.Empty(workspace.AssignedTalks); Assert.Empty(workspace.VisibleTalks); Assert.Empty(workspace.History);
        Assert.False(services.IsAvailable);
        Assert.False((await services.StartAsync(new(new("event-a", "talk-a"), "hall-a", "podium-a", "not-opened.pptx", TransferMethod.DirectLan))).Started);
    }

    [Fact]
    public async Task Workspace_filters_and_hides_previous_data_after_provider_failure()
    {
        var provider = new TestSource(); var workspace = new OperatorWorkspace(provider);
        await workspace.RefreshAsync();
        Assert.Single(workspace.VisibleTalks);
        workspace.Search = "does-not-exist"; Assert.Empty(workspace.VisibleTalks);
        workspace.Search = ""; workspace.Filter = PresentationFilter.Missing; Assert.Single(workspace.VisibleTalks);
        provider.Fail = true; await workspace.RefreshAsync();
        Assert.False(workspace.IsAvailable); Assert.Empty(workspace.VisibleTalks); Assert.Empty(workspace.History);
        Assert.False(workspace.IsLoading);
    }

    [Fact]
    public async Task History_requires_its_own_hall_scoped_permission()
    {
        var context = Context();
        TransferHistoryEntry History(string hall) => new(Guid.NewGuid(), "operator-a", "av-a", new("event-a", "talk-a"),
            hall, "presentation-a", Version, DateTimeOffset.UtcNow, TransferMethod.Cloud, "podium-a", VerificationState.Unknown, 1, null, "Not reconciled");
        var workspace = new OperatorWorkspace(new SnapshotSource(new(true, "Test only", context, [Talk()], [History("hall-a"), History("hall-b")])));
        await workspace.RefreshAsync();
        Assert.Equal("hall-a", Assert.Single(workspace.History).HallId);
        var viewOnly = context with { Grants = [Grant("hall-a") with { Capabilities = new HashSet<OperatorCapability> { OperatorCapability.ViewAssignedWork } }] };
        workspace = new OperatorWorkspace(new SnapshotSource(new(true, "Test only", viewOnly, [Talk()], [History("hall-a")])));
        await workspace.RefreshAsync();
        Assert.Single(workspace.VisibleTalks); Assert.Empty(workspace.History);
    }

    [Fact]
    public async Task Unavailable_snapshot_cannot_smuggle_fixture_rows_or_context_into_UI()
    {
        var workspace = new OperatorWorkspace(new SnapshotSource(new(false, "Unavailable", Context(), [Talk()], [])));
        await workspace.RefreshAsync();
        Assert.False(workspace.IsAvailable); Assert.Empty(workspace.AssignedTalks);
    }

    [Fact(Skip = "Blocked: Cloud upload, identity, R2 and independent podium receiver contracts are not implemented.")]
    public void Cloud_upload_then_independent_podium_verification_end_to_end() { }
    [Fact(Skip = "Blocked: secure LAN protocol, offline authorization and durable transfer journal require approval.")]
    public void Offline_LAN_transfer_interruption_and_retry_end_to_end() { }
    [Fact(Skip = "Blocked: provisional identity mapping and reconciliation persistence require approved contracts.")]
    public void Reconnection_reconciles_provisional_versions_without_overwrite() { }
    [Fact(Skip = "Blocked: attributed transfer/audit persistence and restart integration are not implemented.")]
    public void Transfer_history_and_operator_attribution_survive_restart() { }

    private sealed class TestSource : IAvOperatorWorkspaceSource
    {
        public bool Fail { get; set; }
        public Task<OperatorWorkspaceSnapshot> ReadAsync(CancellationToken cancellationToken = default) => Fail ?
            throw new IOException("test-only provider failure") : Task.FromResult(new OperatorWorkspaceSnapshot(true, "Test fixture", Context(), [Talk()], []));
    }
    private sealed class SnapshotSource(OperatorWorkspaceSnapshot snapshot) : IAvOperatorWorkspaceSource
    {
        public Task<OperatorWorkspaceSnapshot> ReadAsync(CancellationToken cancellationToken = default) => Task.FromResult(snapshot);
    }
}
