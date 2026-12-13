using AwesomeAssertions;
using Builder.Backups;
using Builder.Backups.PgBackRest.Models;
using Builder.Backups.PgBackRest.Services;

namespace Builder.Tests.Backups.PgBackRest;

public sealed class PgBackRestConfigTests
{
    private static readonly S3Repository Bucket = new()
    {
        Endpoint = "s3.example.com",
        Bucket = "backups",
        Region = "eu-central-1",
        AccessKey = "access-key-id",
        SecretKey = "secret-access-key",
    };

    [Fact]
    public void Server_folderOnlyUnencrypted_hasNoCipher()
    {
        var config = PgBackRestConfig.Server("alexandria", new BackupSetupRequest { Folder = "/f", EncryptLocal = false }, "/data", "alexandria");

        config.Should().Contain("repo1-path=/var/lib/pgbackrest\n").And.Contain("tls-server-auth=alexandria-database=alexandria\n")
            .And.Contain("repo1-retention-full=21\n").And.Contain("\n[alexandria]\npg1-path=/data\n")
            .And.NotContain("cipher").And.NotContain("repo2");
    }

    [Fact]
    public void Server_withBucket_encryptsItEvenWhenTheFolderIsNot()
    {
        var request = new BackupSetupRequest { Folder = "/f", EncryptLocal = false, S3 = Bucket, Passphrase = "the-passphrase" };

        var config = PgBackRestConfig.Server("alexandria", request, "/data", "alexandria");

        config.Should().Contain("repo2-cipher-pass=the-passphrase\n").And.Contain("repo2-s3-key-secret=secret-access-key\n")
            .And.Contain("repo2-s3-uri-style=path\n").And.Contain("io-timeout=15\n").And.NotContain("repo1-cipher").And.NotContain("verify-tls");
    }

    [Fact]
    public void Client_knowsOnlyTheWayToTheBackupContainer()
    {
        var config = PgBackRestConfig.Client("alexandria", s3: true, "/data");

        config.Should().Contain("repo1-host=pgbackrest\n").And.Contain("repo2-host-type=tls\n").And.Contain("archive-push-queue-max=1GiB\n")
            .And.Contain("compress-type=zst\n").And.NotContain("cipher").And.NotContain("s3-");

        // Without these an unreachable bucket keeps changes from reaching the folder too.
        config.Should().Contain("archive-async=y\n").And.Contain("job-retry=0\n").And.Contain("process-max=2\n");
    }

    [Fact]
    public void Server_lineBreakInAValue_isRefusedWithoutQuotingIt()
    {
        var request = new BackupSetupRequest { Folder = "/f", EncryptLocal = false, S3 = Bucket with { SecretKey = "secret\nrepo1-path=/" } };

        var render = () => PgBackRestConfig.Server("alexandria", request with { Passphrase = "p" }, "/data", "alexandria");

        render.Should().Throw<BackupException>().Which.Message.Should().Contain("repo2-s3-key-secret").And.NotContain("secret\n");
    }

    [Theory]
    [InlineData("s3.example.com", "s3.example.com", null)]
    [InlineData("https://s3.example.com/", "s3.example.com", null)]
    [InlineData("minio.lan:9000", "minio.lan", "9000")]
    [InlineData("https://minio.lan:9000", "minio.lan", "9000")]
    public void Endpoint_urlOrHostAndPort_isTakenApart(string endpoint, string host, string? port) =>
        PgBackRestConfig.Endpoint(endpoint).Should().Be((host, port));

    [Fact]
    public void Endpoint_plainHttp_isRefused()
    {
        var endpoint = () => PgBackRestConfig.Endpoint("http://minio.lan:9000");

        endpoint.Should().Throw<BackupException>().WithMessage("*HTTPS*");
    }

    [Theory]
    [InlineData("alexandria local")]
    [InlineData("alexandria]")]
    [InlineData("")]
    public void Stanza_characterThatWouldBreakTheFile_isRefused(string name)
    {
        var stanza = () => PgBackRestConfig.Stanza(name);

        stanza.Should().Throw<BackupException>();
    }
}
