using System.Security.Cryptography.X509Certificates;
using AwesomeAssertions;
using Builder.Backups.PgBackRest.Services;

namespace Builder.Tests.Backups.PgBackRest;

public sealed class BackupCertificateFactoryTests
{
    private const string EcdsaWithSha384 = "1.2.840.10045.4.3.3";

    [Fact]
    public void Create_usesP384SignedWithSha384_andChainsToItsOwnAuthority()
    {
        var certificates = BackupCertificateFactory.Create(TimeProvider.System);
        using var authority = X509Certificate2.CreateFromPem(certificates.Authority);

        foreach (var (certificate, key) in new[]
                 {
                     (certificates.ServerCertificate, certificates.ServerKey),
                     (certificates.ClientCertificate, certificates.ClientKey),
                 })
        {
            using var leaf = X509Certificate2.CreateFromPem(certificate, key);
            using var publicKey = leaf.GetECDsaPublicKey();

            publicKey!.KeySize.Should().Be(384);
            leaf.SignatureAlgorithm.Value.Should().Be(EcdsaWithSha384);
            leaf.HasPrivateKey.Should().BeTrue();

            using var chain = new X509Chain();
            chain.ChainPolicy.TrustMode = X509ChainTrustMode.CustomRootTrust;
            chain.ChainPolicy.CustomTrustStore.Add(authority);
            chain.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;

            chain.Build(leaf).Should().BeTrue();
        }

        authority.GetECDsaPublicKey()!.KeySize.Should().Be(384);
        authority.SignatureAlgorithm.Value.Should().Be(EcdsaWithSha384);
    }
}
