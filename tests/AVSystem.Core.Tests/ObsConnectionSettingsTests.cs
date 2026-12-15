using System.Security.Cryptography;
using AVSystem.Infrastructure.Obs;

namespace AVSystem.Core.Tests;

// Equality diagnostics must never print credential values, even for generated test credentials.
#pragma warning disable xUnit2010

public class ObsConnectionSettingsTests
{
    [Fact]
    public void DpapiRoundTripPersistsOnlyCiphertextAndForgetRemovesCredential()
    {
        if (!OperatingSystem.IsWindows()) return;
        var root = Path.Combine(Path.GetTempPath(), "obs-settings-" + Guid.NewGuid().ToString("N"));
        try
        {
            var secret = Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N");
            var store = new ObsConnectionSettingsStore(root);
            store.Save(new("localhost", 4455), secret, true);
            var contents = File.ReadAllText(Path.Combine(root, "connection.json"));
            Assert.False(contents.Contains(secret, StringComparison.Ordinal));
            Assert.True(store.HasPassword);
            var restored = new ObsConnectionSettingsStore(root);
            Assert.True(string.Equals(secret, restored.ReadPassword(), StringComparison.Ordinal));
            restored.Save(new("127.0.0.1", 4456, true), null, true);
            Assert.Equal(new("127.0.0.1", 4456, true), restored.Load());
            Assert.True(string.Equals(secret, restored.ReadPassword(), StringComparison.Ordinal));
            restored.Save(restored.Load(), null, false);
            Assert.False(restored.HasPassword); Assert.Null(restored.ReadPassword());
            Assert.DoesNotContain("ProtectedPassword\":\"", File.ReadAllText(Path.Combine(root, "connection.json")));
            Assert.Single(Directory.GetFiles(root)); // No plaintext or backup/temp artifacts.
        }
        finally { if (Directory.Exists(root)) { foreach (var file in Directory.GetFiles(root)) File.Delete(file); Directory.Delete(root); } }
    }

    [Fact]
    public void CorruptedCredentialFailsClosedAndCanBeReplaced()
    {
        if (!OperatingSystem.IsWindows()) return;
        var root = Path.Combine(Path.GetTempPath(), "obs-corrupt-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            File.WriteAllText(Path.Combine(root, "connection.json"), """{"Settings":{"ServerAddress":"localhost","ServerPort":4455,"UseTls":false},"ProtectedPassword":"AAAA"}""");
            var store = new ObsConnectionSettingsStore(root);
            Assert.Throws<CryptographicException>(() => store.ReadPassword());
            var replacement = Guid.NewGuid().ToString("N");
            store.Save(new(), replacement, true);
            Assert.True(string.Equals(replacement, store.ReadPassword(), StringComparison.Ordinal));
        }
        finally { foreach (var file in Directory.GetFiles(root)) File.Delete(file); Directory.Delete(root); }
    }

    [Theory]
    [InlineData("ws://localhost", 4455)]
    [InlineData("user@localhost", 4455)]
    [InlineData("localhost/path", 4455)]
    [InlineData("localhost?secret=value", 4455)]
    [InlineData("localhost", 0)]
    [InlineData("localhost", 65536)]
    public void InvalidEndpointsCannotReachPersistence(string host, int port) => Assert.Throws<ArgumentException>(() => new ObsConnectionSettings(host, port).Endpoint());

    [Theory]
    [InlineData("localhost", false, "ws://localhost:4455/")]
    [InlineData("127.0.0.1", true, "wss://127.0.0.1:4455/")]
    [InlineData("::1", false, "ws://[::1]:4455/")]
    public void HostPortAndTlsBuildExpectedEndpoint(string host, bool tls, string expected) => Assert.Equal(expected, new ObsConnectionSettings(host, 4455, tls).Endpoint().AbsoluteUri);
}
#pragma warning restore xUnit2010
