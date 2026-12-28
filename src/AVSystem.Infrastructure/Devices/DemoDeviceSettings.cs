using System.Text.Json;
using AVSystem.Core.Demo;
using AVSystem.Core.Events;
using AssignmentRole = AVSystem.Core.Domain.DeviceRole;

namespace AVSystem.Infrastructure.Devices;

[Flags]
public enum DemoDeviceMonitoring { None = 0, Health = 1, Network = 2 }

public sealed record DemoDeviceConfiguration(string Id, string EventId, string Name,
    [property: System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<AssignmentRole>))]
    AssignmentRole Role, string? HallId, long Revision = 0, string? CustomRole = null,
    string? Description = null, DemoDeviceMonitoring Monitoring = DemoDeviceMonitoring.None, bool Removed = false);
public sealed record DemoDeviceChange(DemoDeviceConfiguration? Before, DemoDeviceConfiguration After,
    string ActorId, string ActorName, DateTimeOffset SavedAt, string? Result = null, string? TrustRevocation = null,
    string? AuthorityOutcome = null);

// This store never mutates the trusted registry, live roles, or remote devices.
public sealed class DemoDeviceSettings(string path, DemoAdministrationWorkspace administration,
    Func<CatalogEvent?> currentEvent, IReadOnlyList<DemoDeviceConfiguration> seeds,
    Func<DemoDeviceConfiguration, string?>? mediaRemovalBlock = null)
{
    public const string ChangeRolePermission = "Change device role";
    public const string AssignHallPermission = "Assign device hall";
    public const string ConfigureCustomDevicePermission = "Configure custom Demo devices";
    public const string DeleteDevicePermission = "Delete Demo devices";
    public const string RemoveMediaServerPermission = "Remove Demo Media Server";
    private sealed record Removal(Guid Token, DemoDeviceConfiguration Device, string ActorId, DateTimeOffset Expires, bool Continued);
    private Removal? pendingRemoval;
    private sealed record Snapshot(DemoDeviceConfiguration[] Devices, DemoDeviceChange[] Audit);
    private Snapshot Read() => File.Exists(path)
        ? JsonSerializer.Deserialize<Snapshot>(File.ReadAllText(path)) ?? throw new InvalidDataException("Invalid Demo device settings.")
        : new([], []);

    public string? ActorName => administration.Users.Count > 0 ? administration.CurrentUser.Name : null;
    private bool Allowed(string permission) => administration.Users.Count > 0 && administration.Can(permission);
    public bool CanRename => Allowed("View events") && Allowed("Manage devices");
    public bool CanChangeRole => Allowed("View events") && Allowed(ChangeRolePermission);
    public bool CanAssignHall => Allowed("View events") && Allowed(AssignHallPermission);
    public bool CanConfigureCustom => CanChangeRole && Allowed(ConfigureCustomDevicePermission);
    public bool CanRegister => CanRename && CanChangeRole && CanAssignHall;
    public bool CanDelete => Allowed("View events") && Allowed(DeleteDevicePermission);
    public bool CanRemoveMediaServer => CanDelete && Allowed(RemoveMediaServerPermission);
    public static bool IsMediaServer(DemoDeviceConfiguration device) =>
        device.Role == AssignmentRole.MediaServer || device.Id == "DEV-MS-001";

    public bool HasVacantMediaServerAssignment()
    {
        if (!Allowed("View events") || currentEvent() is not { } catalog) return false;
        var snapshot = Read();
        var current = Configurations();
        return snapshot.Devices.Any(device => device.EventId == catalog.Id && device.Removed && IsMediaServer(device)
            && !current.Any(peer => peer.Role == AssignmentRole.MediaServer && peer.HallId == device.HallId));
    }
    public bool CanDiscoverFixture => Allowed("View events") && Allowed("View devices");
    public string? EventName => currentEvent()?.Name;
    public IReadOnlyList<CatalogHall> Halls =>
        Allowed("View events") && currentEvent() is { } catalog ? catalog.Halls : [];

    public DemoDeviceConfiguration? Find(string id) => currentEvent() is { } catalog
        ? Find(Read(), catalog.Id, id) : null;

    public IReadOnlyList<DemoDeviceConfiguration> Configurations()
    {
        if (!Allowed("View events") || currentEvent() is not { } catalog) return [];
        var snapshot = Read();
        return seeds.Select(seed => Find(snapshot, catalog.Id, seed.Id)).OfType<DemoDeviceConfiguration>()
            .Concat(snapshot.Devices.Where(device => !device.Removed && device.EventId == catalog.Id && seeds.All(seed => seed.Id != device.Id))).ToArray();
    }

    private DemoDeviceConfiguration? Find(Snapshot snapshot, string eventId, string id)
    {
        var seed = seeds.SingleOrDefault(x => x.Id == id);
        var saved = snapshot.Devices.SingleOrDefault(x => x.Id == id && x.EventId == eventId);
        return saved is { Removed: true } ? null : saved ?? (seed is null ? null : seed with { EventId = eventId });
    }

    public DemoDeviceConfiguration Register(string name, AssignmentRole role, string? hallId, string? customRole,
        string? description, DemoDeviceMonitoring monitoring)
    {
        if (!CanRegister || currentEvent() is not { } catalog)
            throw new UnauthorizedAccessException("Device registration requires event, role and hall authorization.");
        return Write(new("DEMO-" + Guid.NewGuid().ToString("N"), catalog.Id, name, role, hallId,
            CustomRole: customRole, Description: description, Monitoring: monitoring), true, true);
    }

    public DemoDeviceConfiguration Save(DemoDeviceConfiguration requested, bool confirmed) => Write(requested, confirmed, false);

    private DemoDeviceConfiguration Write(DemoDeviceConfiguration requested, bool confirmed, bool registering)
    {
        var catalog = currentEvent();
        if (catalog is null || catalog.Id != requested.EventId || !Allowed("View events"))
            throw new UnauthorizedAccessException("The selected event is outside the current authorized scope.");

        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        using var writer = new FileStream(path + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        var snapshot = Read();
        var before = registering ? null : Find(snapshot, catalog.Id, requested.Id) ?? throw new InvalidOperationException("Device no longer exists.");
        if (before is not null && before.Revision != requested.Revision) throw new InvalidOperationException("Settings changed. Reopen the device and retry.");
        var name = requested.Name.Trim();
        if (name.Length is < 1 or > 80 || name.Any(char.IsControl))
            throw new ArgumentException("Enter a device name of 1–80 characters without control characters.");
        string? custom = string.IsNullOrWhiteSpace(requested.CustomRole) ? null : requested.CustomRole.Trim();
        string? description = string.IsNullOrWhiteSpace(requested.Description) ? null : requested.Description.Trim();
        if (custom is { Length: > 60 } || custom?.Any(char.IsControl) == true || description is { Length: > 240 } || description?.Any(char.IsControl) == true)
            throw new ArgumentException("Use at most 60 characters for a custom role and 240 for its description, without control characters.");
        if ((requested.Monitoring & ~(DemoDeviceMonitoring.Health | DemoDeviceMonitoring.Network)) != 0)
            throw new ArgumentException("The requested capability is unavailable.");
        if (requested.Role != AssignmentRole.Other && (custom != null || requested.Monitoring != DemoDeviceMonitoring.None))
            throw new ArgumentException("Custom roles and monitoring preferences require the Other role.");
        var rename = name != before?.Name;
        var roleChange = requested.Role != before?.Role;
        var hallChange = requested.HallId != before?.HallId;
        var customChange = custom != before?.CustomRole || requested.Monitoring != (before?.Monitoring ?? DemoDeviceMonitoring.None);
        var descriptionChange = description != before?.Description;
        if (rename && !CanRename || roleChange && !CanChangeRole || hallChange && !CanAssignHall ||
            customChange && !CanConfigureCustom || descriptionChange && !CanRename)
            throw new UnauthorizedAccessException("The current operator cannot change one or more selected fields.");
        if (!rename && !roleChange && !hallChange && !customChange && !descriptionChange) throw new InvalidOperationException("No changes to save.");
        if (requested.Role == AssignmentRole.Other && (registering || roleChange) && custom is null)
            throw new ArgumentException("Enter a custom role name.");
        if (!Enum.IsDefined(requested.Role)) throw new ArgumentException("Select a supported device role.");
        if (requested.HallId is { } hall && !catalog.Halls.Any(h => h.Id == hall))
            throw new ArgumentException("Select a hall in the current event.");
        var peers = seeds.Select(x => Find(snapshot, catalog.Id, x.Id)).OfType<DemoDeviceConfiguration>().Concat(snapshot.Devices.Where(x =>
            !x.Removed && x.EventId == catalog.Id && seeds.All(seed => seed.Id != x.Id))).Where(x => x.Id != requested.Id).ToArray();
        if (rename && peers.Any(x => string.Equals(x.Name, name, StringComparison.OrdinalIgnoreCase)))
            throw new ArgumentException("A device with this name already exists in the event.");
        if (roleChange || hallChange || customChange)
        {
            if (!confirmed) throw new InvalidOperationException("Confirm the role or hall change first.");
            if (before is { Role: AssignmentRole.MediaServer, HallId: not null } && (roleChange || hallChange) ||
                requested.Role == AssignmentRole.MediaServer && requested.HallId != null &&
                peers.Any(x => x.Role == AssignmentRole.MediaServer && x.HallId == requested.HallId))
                throw new InvalidOperationException("The change would replace or move a hall's Media Server.");
        }
        var actor = administration.CurrentUser;
        var after = requested with { Name = name, CustomRole = custom, Description = description, Removed = false,
            Revision = checked((before?.Revision ?? 0) + 1) };
        var next = new Snapshot([.. snapshot.Devices.Where(x => x.Id != after.Id || x.EventId != after.EventId), after],
            [.. snapshot.Audit, new(before, after, actor.Id, actor.Name, DateTimeOffset.UtcNow)]);
        Commit(next);
        return after;
    }

    public Guid BeginMediaServerRemoval(DemoDeviceConfiguration expected)
    {
        ValidateMediaRemoval(Read(), expected);
        var token = Guid.NewGuid();
        pendingRemoval = new(token, expected, administration.CurrentUser.Id, DateTimeOffset.UtcNow.AddMinutes(5), false);
        return token;
    }

    public void CancelMediaServerRemoval(Guid token)
    {
        if (pendingRemoval?.Token == token) pendingRemoval = null;
    }

    public void ContinueMediaServerRemoval(Guid token)
    {
        var confirmation = RequireRemoval(token, false);
        ValidateMediaRemoval(Read(), confirmation.Device);
        pendingRemoval = confirmation with { Continued = true };
    }

    public void RemoveMediaServer(Guid token, bool acknowledged, string answer)
    {
        var confirmation = RequireRemoval(token, true);
        if (!acknowledged || !string.Equals(answer, "DELETE", StringComparison.Ordinal))
            throw new InvalidOperationException("Acknowledge the warning and type DELETE exactly.");
        pendingRemoval = null;
        DeleteCore(confirmation.Device.Id, confirmation.Device.EventId, confirmation.Device.HallId,
            confirmation.Device.Revision, confirmation.Device);
    }

    private Removal RequireRemoval(Guid token, bool continued)
    {
        if (pendingRemoval is not { } confirmation || confirmation.Token != token ||
            confirmation.Continued != continued || confirmation.Expires <= DateTimeOffset.UtcNow)
            throw new InvalidOperationException("This confirmation is missing or expired. Start removal again.");
        if (!CanRemoveMediaServer || administration.CurrentUser.Id != confirmation.ActorId)
            throw new UnauthorizedAccessException("The current operator cannot complete this Media Server confirmation.");
        return confirmation;
    }

    private void ValidateMediaRemoval(Snapshot snapshot, DemoDeviceConfiguration expected)
    {
        if (!CanRemoveMediaServer || currentEvent() is not { } catalog || catalog.Id != expected.EventId ||
            expected.HallId is { } hall && !catalog.Halls.Any(h => h.Id == hall))
            throw new UnauthorizedAccessException("Media Server removal requires separate permission and an authorized event and hall.");
        var current = Find(snapshot, catalog.Id, expected.Id);
        if (current != expected || !IsMediaServer(expected))
            throw new InvalidOperationException("The device or assignment changed. Start removal again.");
        var block = mediaRemovalBlock is null ? "The Media Server's operational and trust state could not be verified." : mediaRemovalBlock(current);
        if (block is not null) throw new InvalidOperationException(block);
    }

    public void Delete(string id, string eventId, string? expectedHallId, long expectedRevision, bool confirmed)
    {
        if (!confirmed) throw new InvalidOperationException("Confirm deletion before removing this device.");
        DeleteCore(id, eventId, expectedHallId, expectedRevision, null);
    }

    private void DeleteCore(string id, string eventId, string? expectedHallId, long expectedRevision,
        DemoDeviceConfiguration? confirmedMediaServer)
    {
        if (!CanDelete || currentEvent() is not { } catalog || catalog.Id != eventId)
            throw new UnauthorizedAccessException("The current operator cannot delete devices in this event.");
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        using var writer = new FileStream(path + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        var snapshot = Read();
        var current = Find(snapshot, eventId, id) ?? throw new InvalidOperationException("Device no longer exists.");
        if (current.Revision != expectedRevision || current.HallId != expectedHallId)
            throw new InvalidOperationException("The device assignment changed. Reopen the confirmation and retry.");
        if (current.HallId is { } hallId && !catalog.Halls.Any(h => h.Id == hallId))
            throw new UnauthorizedAccessException("The device hall is outside the current event.");
        if (confirmedMediaServer is not null) ValidateMediaRemoval(snapshot, confirmedMediaServer);
        else if (IsMediaServer(current))
            throw new InvalidOperationException("Use the separate Media Server removal confirmations.");
        var actor = administration.CurrentUser;
        var removed = current with { Removed = true, Revision = checked(current.Revision + 1) };
        Commit(new([.. snapshot.Devices.Where(x => x.Id != id || x.EventId != eventId), removed],
            [.. snapshot.Audit, new(current, removed, actor.Id, actor.Name, DateTimeOffset.UtcNow, "Removed locally", "Not applicable: Demo device",
                confirmedMediaServer is null ? null : "Demo assignment removed; no live authority or automatic promotion")]));
    }

    private void Commit(Snapshot next)
    {
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temporary, JsonSerializer.Serialize(next));
            File.Move(temporary, path, overwrite: true);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }
}
