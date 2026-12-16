using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace AVSystem.Infrastructure.TimerContent;

/// <summary>Separate read-only bearer capabilities, never OBS or Podium credentials.</summary>
public sealed class TimerSourceKeys
{
    private readonly string presenter, audience;
    private string speaker = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
    private TimerSourceKeys(string presenter, string audience) { this.presenter = presenter; this.audience = audience; }
    public static TimerSourceKeys Generate() => new(Convert.ToHexString(RandomNumberGenerator.GetBytes(32)), Convert.ToHexString(RandomNumberGenerator.GetBytes(32)));
    public override string ToString() => "Protected timer source capabilities";
    public string SourceUrl(Uri address, bool isPresenter) => new Uri(address, isPresenter ? "presenter" : "audience").AbsoluteUri + "#token=" + (isPresenter ? presenter : audience);
    public bool Authorize(bool isPresenter, string value) => value.Length == 64 &&
        CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(value), Encoding.ASCII.GetBytes(isPresenter ? presenter : audience));

    public string SpeakerUrl(Uri address) => new Uri(address, "speaker").AbsoluteUri + "#token=" + SpeakerToken;
    private string SpeakerToken => speaker;
    public bool AuthorizeSpeaker(string value) => value.Length == 64 && CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(value), Encoding.ASCII.GetBytes(SpeakerToken));

    public static TimerSourceKeys LoadOrCreate(string? file = null)
    {
        file ??= Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Technite", "AVSystem", "TimerSources", "access.bin");
        var keys = LoadPair(file);
        // Independent DPAPI-protected capability; existing timer credentials and URLs are untouched.
        keys.speaker = LoadPair(file + ".speaker").presenter;
        return keys;
    }

    private static TimerSourceKeys LoadPair(string? file)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("Persistent source keys require Windows DPAPI.");
        file ??= Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Technite", "AVSystem", "TimerSources", "access.bin");
        if (File.Exists(file))
        {
            var plain = Protect(File.ReadAllBytes(file), false);
            try
            {
                var values = Encoding.ASCII.GetString(plain).Split('\n');
                if (values.Length != 2 || values.Any(x => x.Length != 64 || x.Any(c => !Uri.IsHexDigit(c))) || values[0] == values[1])
                    throw new CryptographicException("Invalid timer source keys.");
                return new(values[0], values[1]);
            }
            finally { CryptographicOperations.ZeroMemory(plain); }
        }
        var keys = Generate();
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(file))!);
        var bytes = Encoding.ASCII.GetBytes(keys.presenter + "\n" + keys.audience);
        try
        {
            using var stream = new FileStream(file, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            stream.Write(Protect(bytes, true));
        }
        finally { CryptographicOperations.ZeroMemory(bytes); }
        return keys;
    }

    [StructLayout(LayoutKind.Sequential)] private struct Blob { public int Length; public IntPtr Data; }
    [DllImport("crypt32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern bool CryptProtectData(ref Blob input, string? description, IntPtr entropy, IntPtr reserved, IntPtr prompt, int flags, out Blob output);
    [DllImport("crypt32.dll", SetLastError = true)] private static extern bool CryptUnprotectData(ref Blob input, IntPtr description, IntPtr entropy, IntPtr reserved, IntPtr prompt, int flags, out Blob output);
    [DllImport("kernel32.dll")] private static extern IntPtr LocalFree(IntPtr memory);
    private static byte[] Protect(byte[] bytes, bool encrypt)
    {
        var input = new Blob { Length = bytes.Length, Data = Marshal.AllocHGlobal(Math.Max(1, bytes.Length)) }; Blob output = default;
        try
        {
            Marshal.Copy(bytes, 0, input.Data, bytes.Length);
            var ok = encrypt ? CryptProtectData(ref input, "Technite timer sources", IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 1, out output)
                : CryptUnprotectData(ref input, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 1, out output);
            if (!ok) throw new CryptographicException("Could not unlock timer source keys for this Windows user.");
            var result = new byte[output.Length]; Marshal.Copy(output.Data, result, 0, result.Length); return result;
        }
        finally
        {
            Marshal.Copy(new byte[input.Length], 0, input.Data, input.Length); Marshal.FreeHGlobal(input.Data);
            if (output.Data != IntPtr.Zero) { Marshal.Copy(new byte[output.Length], 0, output.Data, output.Length); LocalFree(output.Data); }
        }
    }
}
