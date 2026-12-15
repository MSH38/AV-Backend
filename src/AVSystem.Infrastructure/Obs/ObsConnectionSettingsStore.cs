using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace AVSystem.Infrastructure.Obs;

public sealed record ObsConnectionSettings(string ServerAddress = "127.0.0.1", int ServerPort = 4455, bool UseTls = false)
{
    public Uri Endpoint()
    {
        if (string.IsNullOrWhiteSpace(ServerAddress) || ServerAddress != ServerAddress.Trim() ||
            Uri.CheckHostName(ServerAddress) == UriHostNameType.Unknown || ServerPort is < 1 or > 65535)
            throw new ArgumentException("Enter a hostname or IP address only (for example 127.0.0.1), and a port from 1 to 65535. Do not include a URL, path or password.");
        return new UriBuilder(UseTls ? "wss" : "ws", ServerAddress, ServerPort).Uri;
    }
}

/// <summary>Only endpoint metadata and a current-user Windows DPAPI ciphertext reach disk.</summary>
public sealed class ObsConnectionSettingsStore(string? root = null)
{
    private readonly string file = Path.Combine(root ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Technite", "AVSystem", "OBS"), "connection.json");
    private sealed record Stored(ObsConnectionSettings Settings, string? ProtectedPassword);
    private Stored Read()
    {
        if (!File.Exists(file)) return new(new(), null);
        var stored = JsonSerializer.Deserialize<Stored>(File.ReadAllText(file));
        if (stored?.Settings is null) throw new InvalidDataException("Connection settings are invalid.");
        return stored;
    }
    public ObsConnectionSettings Load() { var settings = Read().Settings; _ = settings.Endpoint(); return settings; }
    public bool HasPassword => Read().ProtectedPassword is not null;
    public string? ReadPassword()
    {
        var stored = Read().ProtectedPassword;
        if (stored is null) return null;
        var plain = Transform(Convert.FromBase64String(stored), false);
        try { return Encoding.UTF8.GetString(plain); }
        finally { CryptographicOperations.ZeroMemory(plain); }
    }
    // null preserves the saved password; remember=false removes it. No plaintext backups/temp files.
    public void Save(ObsConnectionSettings settings, string? password, bool remember)
    {
        _ = settings.Endpoint();
        string? encrypted = null;
        if (remember)
        {
            if (password is null) encrypted = Read().ProtectedPassword;
            else
            {
                var plain = Encoding.UTF8.GetBytes(password);
                try { encrypted = Convert.ToBase64String(Transform(plain, true)); }
                finally { CryptographicOperations.ZeroMemory(plain); }
            }
        }
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        var temporary = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temporary, JsonSerializer.Serialize(new Stored(settings, encrypted)));
            File.Move(temporary, file, true);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Blob { public int Length; public IntPtr Data; }
    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CryptProtectData(ref Blob input, string? description, IntPtr entropy, IntPtr reserved, IntPtr prompt, int flags, out Blob output);
    [DllImport("crypt32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CryptUnprotectData(ref Blob input, IntPtr description, IntPtr entropy, IntPtr reserved, IntPtr prompt, int flags, out Blob output);
    [DllImport("kernel32.dll")] private static extern IntPtr LocalFree(IntPtr memory);
    private static byte[] Transform(byte[] bytes, bool protect)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("OBS password storage requires Windows DPAPI.");
        var input = new Blob { Length = bytes.Length, Data = Marshal.AllocHGlobal(Math.Max(1, bytes.Length)) };
        Blob output = default;
        try
        {
            Marshal.Copy(bytes, 0, input.Data, bytes.Length);
            // CRYPTPROTECT_UI_FORBIDDEN only. No LOCAL_MACHINE: protection is scoped to this Windows user.
            var ok = protect ? CryptProtectData(ref input, "Technite OBS connection", IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 1, out output)
                : CryptUnprotectData(ref input, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 1, out output);
            if (!ok) throw new CryptographicException("Windows could not protect or unlock the OBS credential for this user.");
            var result = new byte[output.Length]; Marshal.Copy(output.Data, result, 0, result.Length); return result;
        }
        finally
        {
            Marshal.Copy(new byte[input.Length], 0, input.Data, input.Length); Marshal.FreeHGlobal(input.Data);
            if (output.Data != IntPtr.Zero) { Marshal.Copy(new byte[output.Length], 0, output.Data, output.Length); LocalFree(output.Data); }
        }
    }
}
