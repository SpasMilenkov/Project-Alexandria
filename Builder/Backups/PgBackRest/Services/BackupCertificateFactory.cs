using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Builder.Backups.PgBackRest.Models;

namespace Builder.Backups.PgBackRest.Services;

internal static class BackupCertificateFactory
{
    private const string ServerAuthentication = "1.3.6.1.5.5.7.3.1";
    private const string ClientAuthentication = "1.3.6.1.5.5.7.3.2";

    // Nothing renews them, and an expired one stops archiving, so they outlast the installation.
    private const int ValidYears = 20;

    public static BackupCertificates Create(TimeProvider time)
    {
        var now = time.GetUtcNow();
        var notBefore = now.AddMinutes(-5);
        var notAfter = now.AddYears(ValidYears);

        using var authorityKey = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var authorityRequest = new CertificateRequest("CN=Alexandria backups", authorityKey, HashAlgorithmName.SHA256);
        authorityRequest.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, true, 0, true));
        authorityRequest.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign, true));
        authorityRequest.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(authorityRequest.PublicKey, false));
        using var authority = authorityRequest.CreateSelfSigned(notBefore, notAfter.AddDays(1));

        var server = Leaf(authority, "CN=" + PgBackRestConfig.ServiceHost, ServerAuthentication, PgBackRestConfig.ServiceHost, notBefore, notAfter);
        var client = Leaf(authority, "CN=" + PgBackRestConfig.ClientName, ClientAuthentication, null, notBefore, notAfter);

        return new BackupCertificates
        {
            Authority = authority.ExportCertificatePem(),
            ServerCertificate = server.Certificate,
            ServerKey = server.Key,
            ClientCertificate = client.Certificate,
            ClientKey = client.Key,
        };
    }

    private static (string Certificate, string Key) Leaf(X509Certificate2 authority, string subject, string usage, string? dnsName,
        DateTimeOffset notBefore, DateTimeOffset notAfter)
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = new CertificateRequest(subject, key, HashAlgorithmName.SHA256);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature, true));
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension([new Oid(usage)], false));

        if (dnsName is not null)
        {
            var names = new SubjectAlternativeNameBuilder();
            names.AddDnsName(dnsName);
            request.CertificateExtensions.Add(names.Build());
        }

        using var certificate = request.Create(authority, notBefore, notAfter, RandomNumberGenerator.GetBytes(16));

        return (certificate.ExportCertificatePem(), key.ExportPkcs8PrivateKeyPem());
    }
}
