using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
namespace AVSystem.Infrastructure.Timers;

public static class TimerIdentity
{
    public static string Id(X509Certificate certificate) => certificate.GetCertHashString(HashAlgorithmName.SHA256);
    public static bool Trusted(X509Certificate? certificate, string expected)
    {
        if (certificate == null) return false;
        using var publicCopy = X509CertificateLoader.LoadCertificate(certificate.Export(X509ContentType.Cert));
        return string.Equals(Id(publicCopy), expected, StringComparison.OrdinalIgnoreCase)
            && publicCopy.NotBefore.ToUniversalTime() <= DateTime.UtcNow && publicCopy.NotAfter.ToUniversalTime() > DateTime.UtcNow;
    }
    public static X509Certificate2 Create(string name)
    {
        using var key = RSA.Create(3072);
        var request = new CertificateRequest("CN=" + name, key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.KeyEncipherment, true));
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(new OidCollection { new("1.3.6.1.5.5.7.3.1"), new("1.3.6.1.5.5.7.3.2") }, true));
        var names = new SubjectAlternativeNameBuilder(); names.AddDnsName("localhost"); names.AddDnsName(Environment.MachineName); names.AddIpAddress(System.Net.IPAddress.Loopback);
        request.CertificateExtensions.Add(names.Build());
        using var certificate = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-5), DateTimeOffset.UtcNow.AddYears(1));
        // Schannel needs an imported key container rather than a request's transient key.
        var secret = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        return X509CertificateLoader.LoadPkcs12(certificate.Export(X509ContentType.Pfx, secret), secret, X509KeyStorageFlags.UserKeySet | X509KeyStorageFlags.Exportable);
    }
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    public static X509Certificate2 Local(string role)
    {
        var label = "TechniteTimer-" + role;
        using var store = new X509Store(StoreName.My, StoreLocation.CurrentUser); store.Open(OpenFlags.ReadWrite);
        foreach (var certificate in store.Certificates)
            if (certificate.FriendlyName == label && certificate.HasPrivateKey && certificate.NotAfter.ToUniversalTime() > DateTime.UtcNow) return certificate;
        using var generated = Create(label + "-" + Environment.MachineName);
        var secret = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var identity = X509CertificateLoader.LoadPkcs12(generated.Export(X509ContentType.Pfx, secret), secret, X509KeyStorageFlags.UserKeySet | X509KeyStorageFlags.PersistKeySet);
        identity.FriendlyName = label; store.Add(identity); return identity;
    }
}
