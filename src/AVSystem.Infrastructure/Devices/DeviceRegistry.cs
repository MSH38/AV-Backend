using System.Net;
using System.Security.Cryptography;
using System.Text.Json;

namespace AVSystem.Infrastructure.Devices;

[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<DeviceRole>))]
public enum DeviceRole { MediaServer, Podium }
/// <summary>Public, versioned identity metadata; never a grant of authority or display access.</summary>
public sealed record DeviceDescriptor(string Id, string Name, DeviceRole Role, int Port, int Protocol = 1)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public DeviceTelemetry? Health { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public int? ScreenPort { get; init; }
    public void Validate()
    {
        if (Protocol != 1 || !Enum.IsDefined(Role) || Port is < 1 or > 65535 || Id == null || Id.Length != 64 || Id.Any(c => !Uri.IsHexDigit(c)) ||
            string.IsNullOrWhiteSpace(Name) || Name.Length > 80 || Name.Any(char.IsControl))
            throw new InvalidDataException("Invalid or incompatible device description.");
    }
}
public sealed record TrustedDevice(DeviceDescriptor Device, string Endpoint, bool Revoked, DateTimeOffset? LastSeenUtc);
public sealed record DeviceRegistryData(int Version, string Name, TrustedDevice[] Devices);

// Only public identities and trust decisions are stored; private keys remain in the existing certificate store.
public sealed class DeviceRegistry
{
    public event Action<string>? AccessRevoked;
    private readonly object gate = new();
    private readonly string path;
    private DeviceRegistryData data;
    private DateTimeOffset lastSaved = DateTimeOffset.MinValue;
    public static string DefaultPath(DeviceRole role) => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Technite", "AVSystem", "Devices", role + ".json");
    public DeviceRegistry(DeviceRole role, string? file = null)
    {
        path = file ?? DefaultPath(role);
        data = File.Exists(path) ? JsonSerializer.Deserialize<DeviceRegistryData>(File.ReadAllText(path)) ?? throw new InvalidDataException("Empty device registry.")
            : new(1, Environment.MachineName + " " + role, []);
        if (data.Version != 1 || data.Devices == null || string.IsNullOrWhiteSpace(data.Name) || data.Devices.Any(d => d?.Device == null) || data.Devices.Length > 64 || data.Devices.Select(d => d.Device.Id).Distinct().Count() != data.Devices.Length)
            throw new InvalidDataException("Unsupported or invalid device registry. No trust was loaded.");
        foreach (var entry in data.Devices) { entry.Device.Validate(); _ = Address(entry.Endpoint); }
    }
    public string Name { get { lock (gate) return data.Name; } }
    public TrustedDevice[] Snapshot() { lock (gate) return data.Devices.ToArray(); }
    public bool Trusted(string id) { lock (gate) return data.Devices.Any(d => d.Device.Id == id && !d.Revoked) && !Revoked(id); }
    public bool Revoked(string id)
    {
        lock (gate)
        {
            // Existing timer windows may have their own registry instance. Observe revocation across them.
            try
            {
                var current = File.Exists(path) ? JsonSerializer.Deserialize<DeviceRegistryData>(File.ReadAllText(path)) : data;
                return current?.Version != 1 || current.Devices == null || current.Devices.Any(d => d?.Device == null || d.Device.Id == id && d.Revoked);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { return true; }
        }
    }
    public void Rename(string name)
    {
        name = name.Trim();
        if (name.Length is < 1 or > 80 || name.Any(char.IsControl)) throw new ArgumentException("Use a device name of 1–80 printable characters.");
        lock (gate) Save(data with { Name = name });
    }
    public void Trust(DeviceDescriptor device, string endpoint)
    {
        device = device with { Health = null, ScreenPort = null }; // Volatile observations and screen consent never become persisted trust.
        device.Validate(); _ = Address(endpoint);
        lock (gate)
        {
            if (!data.Devices.Any(d => d.Device.Id == device.Id) && data.Devices.Length >= 64) throw new InvalidOperationException("Device registry limit reached.");
            Save(data with { Devices = data.Devices.Where(d => d.Device.Id != device.Id).Append(new(device, endpoint, false, null)).ToArray() }, device.Id);
        }
    }
    public void Revoke(string id)
    {
        lock (gate) Save(data with { Devices = data.Devices.Select(d => d.Device.Id == id ? d with { Revoked = true } : d).ToArray() });
        AccessRevoked?.Invoke(id);
    }
    public void Seen(string id, DeviceDescriptor? observed = null)
    {
        if (observed != null) observed = observed with { Health = null, ScreenPort = null };
        lock (gate)
        {
            var found = data.Devices.FirstOrDefault(d => d.Device.Id == id && !d.Revoked);
            if (found == null || Revoked(id)) return;
            if (observed != null) { observed.Validate(); if (observed.Id != id || observed.Role != found.Device.Role || observed.Port != found.Device.Port) throw new InvalidDataException("Trusted peer identity/role/port changed."); }
            var now = DateTimeOffset.UtcNow;
            var next = data with { Devices = data.Devices.Select(d => d == found ? d with { Device = observed ?? d.Device, LastSeenUtc = now } : d).ToArray() };
            // Persist at most once per device per 30 seconds, but update in-memory last-seen every heartbeat.
            if (found.LastSeenUtc == null || observed != null && observed.Name != found.Device.Name || now - lastSaved >= TimeSpan.FromSeconds(30)) Save(next); else data = next;
        }
    }
    public void Flush() { lock (gate) Save(data); }
    private void Save(DeviceRegistryData next, string? explicitlyApproved = null)
    {
        // Never erase a revocation made by another local window/process during a later heartbeat/flush.
        if (File.Exists(path))
        {
            var latest = JsonSerializer.Deserialize<DeviceRegistryData>(File.ReadAllText(path)) ?? throw new InvalidDataException("Invalid registry.");
            if (latest.Version != 1 || latest.Devices == null || latest.Devices.Any(d => d?.Device == null)) throw new InvalidDataException("Invalid registry.");
            foreach (var revoked in latest.Devices.Where(d => d.Revoked && d.Device.Id != explicitlyApproved))
                next = next with { Devices = next.Devices.Where(d => d.Device.Id != revoked.Device.Id).Append(revoked).ToArray() };
        }
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try { File.WriteAllText(temp, JsonSerializer.Serialize(next)); File.Move(temp, path, true); data = next; lastSaved = DateTimeOffset.UtcNow; }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
    public static Uri Address(string value)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) || uri.Scheme != "https" || uri.AbsolutePath != "/" ||
            uri.Query.Length != 0 || uri.Fragment.Length != 0 || uri.UserInfo.Length != 0 || !IPAddress.TryParse(uri.Host, out var ip) || !LanAddress(ip))
            throw new ArgumentException("Use https://LAN-IPv4:port (no credentials, path, query or fragment).");
        return uri;
    }
    public static bool LanAddress(IPAddress address)
    {
        var b = address.GetAddressBytes();
        return b.Length == 4 && (b[0] == 127 || b[0] == 10 || b[0] == 192 && b[1] == 168 || b[0] == 172 && b[1] is >= 16 and <= 31 || b[0] == 169 && b[1] == 254);
    }
}
