using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace CopyFerry.Core.Security;

/// <summary>The PC's self-signed TLS certificate, made at first run. Stored as PKCS#12 encrypted with DPAPI (SPEC section 7).</summary>
public static class CertificateStore
{
    public static X509Certificate2 LoadOrCreate(string path)
    {
        if (File.Exists(path))
        {
            var pfx = ProtectedData.Unprotect(File.ReadAllBytes(path), null, DataProtectionScope.CurrentUser);
            return X509CertificateLoader.LoadPkcs12(pfx, null);
        }

        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var req = new CertificateRequest("CN=CopyFerry", key, HashAlgorithmName.SHA256);
        req.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature, critical: true));
        req.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension([new Oid("1.3.6.1.5.5.7.3.1")], critical: false)); // server auth
        using var cert = req.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(20));

        var bytes = cert.Export(X509ContentType.Pkcs12);
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        File.WriteAllBytes(path, ProtectedData.Protect(bytes, null, DataProtectionScope.CurrentUser));
        // Reload from PKCS#12: SChannel on Windows cannot use the ephemeral key CreateSelfSigned returns.
        return X509CertificateLoader.LoadPkcs12(bytes, null);
    }

    /// <summary>Lower-case hex SHA-256 of the DER certificate; the value the phone pins ("fp" in the QR code).</summary>
    public static string Fingerprint(X509Certificate2 cert) => Convert.ToHexStringLower(SHA256.HashData(cert.RawData));
}
