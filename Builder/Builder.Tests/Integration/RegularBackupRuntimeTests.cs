using System.Globalization;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.RegularExpressions;
using AwesomeAssertions;
using Builder.Backups.Files;
using Builder.Backups.Models;
using Builder.Backups.PgBackRest.Models;
using Builder.Backups.PgBackRest.Services;
using Builder.Backups.Services;
using Builder.Common;
using Builder.Restores.Models;
using Builder.Restores.Services;
using Builder.Upgrades.Services;

namespace Builder.Tests.Integration;

// Sets up regular backups on disposable stacks shaped like Alexandria's and brings back what the
// backups hold. The S3 bucket is a Garage behind a TLS proxy, since pgBackRest only speaks HTTPS.
[Trait("Category", "Docker")]
public sealed class RegularBackupRuntimeTests : IDisposable
{
    private const string GarageImage = "dxflrs/garage:v2.2.0";
    private const string ProxyImage = "alexandria-local-nginx:latest";
    private const string Bucket = "backups";

    private readonly string _root = Directory.CreateTempSubdirectory("builder-pgbackrest-runtime-").FullName;
    private readonly string _storage = "builder-pgbackrest-s3-" + Guid.NewGuid().ToString("N")[..12];
    private readonly ProcessRunner _runner = new();
    private readonly List<PgBackRestTestStack> _stacks = [];
    private readonly CancellationToken _token = TestContext.Current.CancellationToken;
    private bool _storageStarted;

    public void Dispose()
    {
        if (Environment.GetEnvironmentVariable("ALEXANDRIA_BUILDER_DOCKER_TESTS") == "1")
        {
            foreach (var stack in _stacks) stack.Remove();

            if (_storageStarted)
            {
                var docker = _stacks[0];
                docker.Docker(CancellationToken.None, "rm", "--force", "--volumes", _storage + "-garage", _storage + "-proxy");
                docker.Docker(CancellationToken.None, "network", "rm", _storage);
            }
        }

        Directory.Delete(_root, recursive: true);
    }

    [DockerFact]
    public void SetUp_backsUpEveryChangeAndRestoresAMomentAndTheNewest()
    {
        var stack = NewStack();
        var database = stack.Start();
        var passphrase = BackupPassphrase.Generate();

        var setup = Setup(stack).Run(Pg().ReadStack(database, _token),
            new BackupSetupRequest { Folder = stack.BackupFolder, EncryptLocal = true, Passphrase = passphrase }, null, _token);

        setup.FirstBackups.Should().ContainSingle().Which.Kind.Should().Be(BackupKind.Full);
        setup.FirstBackups[0].Migration.Should().Be("20261201000000_Fixture");
        stack.Sql("SHOW archive_mode").Should().Be("on");
        File.ReadAllText(stack.EnvironmentFile).Should().Contain($"PGBACKREST_REPOSITORY='{setup.Folder}'");
        stack.Leaks(passphrase).Should().BeEmpty();

        database = stack.Current(database);
        new RegularBackup(Pg()).Run(database, BackupKind.Incremental, null, _token).Backups.Should().ContainSingle()
            .Which.Kind.Should().Be(BackupKind.Incremental);

        stack.Mark("before");
        _token.WaitHandle.WaitOne(TimeSpan.FromSeconds(2));
        var moment = DateTimeOffset.Parse(stack.Sql("SELECT to_char(now() AT TIME ZONE 'UTC', 'YYYY-MM-DD\"T\"HH24:MI:SS\"Z\"')"),
            CultureInfo.InvariantCulture);
        _token.WaitHandle.WaitOne(TimeSpan.FromSeconds(2));
        stack.Mark("after");
        stack.Archive();

        var restored = Restore(database, new RestorePoint { Kind = RestorePointKind.Time, Time = moment });

        stack.Markers().Should().Be("before");
        restored.Warnings.Should().ContainSingle();
        stack.Volumes().Should().Contain(restored.KeptVolume);
        stack.WaitForApp();
        stack.Sql("SELECT pg_is_in_recovery()").Should().Be("f");
        stack.Sql("SELECT count(*) FROM pg_ls_archive_statusdir() " +
                  "WHERE name = substr(pg_walfile_name(pg_current_wal_lsn()), 1, 8) || '.history.done'").Should().Be("1");

        stack.Mark("newest");
        stack.Archive();

        Restore(stack.Current(database), new RestorePoint { Kind = RestorePointKind.Latest });

        stack.Markers().Should().Be("before,newest");
        var regular = new RegularBackup(Pg());
        var (_, settings, container) = regular.Open(stack.Current(database), _token);
        regular.List(container, settings, _token).Count(backup => backup.Kind == BackupKind.Full).Should().Be(3);
        stack.Require("ps", "--all", "--quiet", "--filter", "label=" + PgBackRestCli.HelperLabel).Should().BeEmpty();
    }

    [DockerFact]
    public void BackupContainerGone_databaseKeepsRunning()
    {
        const string crash = "terminating any other active server processes";
        var (stack, _) = StackWithBackups();

        stack.Compose("stop", "--timeout", "5", "pgbackrest");
        stack.Mark("unsent");
        stack.Sql("SELECT pg_switch_wal()");
        var log = string.Empty;
        stack.WaitUntil(() =>
        {
            log = stack.Compose("logs", "postgres");

            return log.Contains("archive command failed", StringComparison.Ordinal) || log.Contains(crash, StringComparison.Ordinal);
        });

        log.Should().NotContain(crash);
        stack.Markers().Should().Be("unsent");
    }

    // Powering off stops both containers at once, so Postgres can't send its last changes.
    [DockerFact]
    public void BothContainersStopped_databaseStopsCleanlyInTime()
    {
        var (stack, database) = StackWithBackups();
        var backups = stack.Compose("ps", "--quiet", "--no-trunc", "pgbackrest").Trim();
        stack.Mark("unsent");

        stack.Require("stop", backups, database.ContainerId);

        stack.Compose("logs", "postgres").Should().Contain("database system is shut down").And.NotContain("abnormal database system shutdown");
        stack.Require("inspect", "--format", "{{.State.ExitCode}}", database.ContainerId).Trim().Should().Be("0");
    }

    [DockerFact]
    public void Restore_dumpFolder_replacesTheDatabaseAndKeepsTheOldOne()
    {
        var stack = NewStack();
        var database = stack.Start();
        stack.Mark("dumped");
        var folders = new BackupFolders { Default = Path.Combine(_root, "dumps"), Work = Path.Combine(_root, "work") };
        var dump = new DatabaseBackup(new BackupDocker(_runner), folders, TimeProvider.System).Run(database, null, folders.Default, null, _token);
        stack.Mark("later");

        var restored = Restore(database, new RestorePoint { Kind = RestorePointKind.Dump, DumpFolder = dump.Folder });

        stack.Markers().Should().Be("dumped");
        stack.Volumes().Should().Contain(restored.KeptVolume);
        stack.WaitForApp();
    }

    // Also covers two stacks sharing one env file's folder, the bucket going away and coming back,
    // and a lost machine brought back on another stack from the bucket and the passphrase alone.
    [DockerFact]
    public void SetUp_withBucket_survivesItGoingAwayAndRecoversALostMachine()
    {
        var bucket = StartStorage();
        var first = NewStack(storage: true);
        var database = first.Start();
        var passphrase = BackupPassphrase.Generate();
        var request = new BackupSetupRequest { Folder = first.BackupFolder, EncryptLocal = false, S3 = bucket, Passphrase = passphrase };

        var setup = Setup(first).Run(Pg().ReadStack(database, _token), request, null, _token);

        setup.FirstBackups.Select(backup => backup.Repository).Should().Equal(BackupRepository.Folder, BackupRepository.Bucket);
        first.Leaks(passphrase).Should().BeEmpty();
        first.Leaks(bucket.SecretKey).Should().BeEmpty();

        // With the proxy gone the bucket's name no longer resolves, like a home connection that is down.
        first.Require("stop", _storage + "-proxy");
        first.Mark("while away");
        var duringOutage = () => new RegularBackup(Pg()).Run(first.Current(database), BackupKind.Full, null, _token);
        duringOutage.Should().Throw<Exception>().WithMessage("Saved: full backup in the backup folder*S3 bucket*");
        first.Require("start", _storage + "-proxy");
        first.Archive();

        first.Mark("lost");
        first.Archive();
        first.Compose("stop");

        var second = NewStack(storage: true);
        var replacement = second.Start();
        var recovery = Recovery(second);
        var secondStack = Pg().ReadStack(replacement, _token);
        var recover = request with { Folder = second.BackupFolder };

        var wrong = () => recovery.Connect(secondStack, recover with { Passphrase = BackupPassphrase.Generate() }, _token);
        wrong.Should().Throw<Exception>().Which.Message.Should().NotContain(passphrase);
        Pg().ReadSettings(secondStack, _token).Should().BeNull();

        var connection = recovery.Connect(secondStack, recover, _token);
        connection.Stanzas.Should().Contain(first.Project);
        Pg().ReadSettings(secondStack, _token).Should().BeNull();
        var recovered = recovery.Recover(replacement, secondStack, recover, connection, first.Project, null, _token);

        recovered.Warnings.Should().ContainSingle();
        second.Markers().Should().Be("lost,while away");
        second.WaitForApp();
        second.Mark("continued");
        second.Archive();
        var regular = new RegularBackup(Pg());
        var (_, settings, container) = regular.Open(second.Current(replacement), _token);
        settings.Stanza.Should().Be(first.Project);
        regular.List(container, settings, _token).Where(backup => backup.FinishedAt > DateTimeOffset.UtcNow.AddMinutes(-2))
            .Select(backup => backup.Repository).Should().Contain([BackupRepository.Folder, BackupRepository.Bucket]);
    }

    private S3Repository StartStorage()
    {
        _storageStarted = true;
        var proxy = Path.Combine(_root, "proxy");
        Directory.CreateDirectory(proxy);
        WriteProxy(proxy);
        File.WriteAllText(Path.Combine(_root, "garage.toml"),
            $"""
            metadata_dir = "/var/lib/garage/meta"
            data_dir = "/var/lib/garage/data"
            db_engine = "sqlite"
            replication_factor = 1
            rpc_bind_addr = "[::]:3901"
            rpc_public_addr = "127.0.0.1:3901"
            rpc_secret = "{Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32))}"

            [s3_api]
            s3_region = "garage"
            api_bind_addr = "[::]:3900"
            """);
        Readable(_root, Path.Combine(_root, "garage.toml"));
        Readable(proxy, Path.Combine(proxy, "nginx.conf"), Path.Combine(proxy, "s3.crt"), Path.Combine(proxy, "s3.key"));

        var docker = new PgBackRestTestStack(_runner, Path.Combine(_root, "storage"), null, _token);
        docker.Require("network", "create", "--internal", _storage);
        docker.Require("run", "--detach", "--name", _storage + "-garage", "--network", _storage, "--network-alias", "garage",
            "--volume", Path.Combine(_root, "garage.toml") + ":/etc/garage.toml:ro", GarageImage);
        docker.Require("run", "--detach", "--name", _storage + "-proxy", "--network", _storage, "--network-alias", "s3",
            "--volume", proxy + ":/proxy:ro", "--entrypoint", "nginx", ProxyImage, "-c", "/proxy/nginx.conf", "-g", "daemon off;");

        string Garage(params string[] arguments) => docker.Require(["exec", _storage + "-garage", "/garage", .. arguments]);

        var node = string.Empty;
        docker.WaitUntil(() => (node = docker.Docker(_token, "exec", _storage + "-garage", "/garage", "node", "id", "--quiet").StandardOutput.Trim()).Length > 0);
        Garage("layout", "assign", "-z", "dc1", "-c", "1G", node.Split('@')[0]);
        Garage("layout", "apply", "--version", "1");
        Garage("bucket", "create", Bucket);
        var key = Garage("key", "create", "pgbackrest");
        Garage("bucket", "allow", "--read", "--write", "--owner", Bucket, "--key", "pgbackrest");

        return new S3Repository
        {
            Endpoint = "s3:8443",
            Bucket = Bucket,
            Region = "garage",
            AccessKey = Regex.Match(key, @"Key ID:\s*(\S+)").Groups[1].Value,
            SecretKey = Regex.Match(key, @"Secret key:\s*(\S+)").Groups[1].Value,
            VerifyTls = false,
        };
    }

    // Terminates TLS and passes the bytes on, so S3's signatures stay intact.
    private static void WriteProxy(string folder)
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = new CertificateRequest("CN=s3", key, HashAlgorithmName.SHA256);
        var names = new SubjectAlternativeNameBuilder();
        names.AddDnsName("s3");
        request.CertificateExtensions.Add(names.Build());
        using var certificate = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));

        File.WriteAllText(Path.Combine(folder, "s3.crt"), certificate.ExportCertificatePem());
        File.WriteAllText(Path.Combine(folder, "s3.key"), key.ExportPkcs8PrivateKeyPem());
        File.WriteAllText(Path.Combine(folder, "nginx.conf"),
            """
            events {}
            stream {
              server {
                listen 8443 ssl;
                ssl_certificate /proxy/s3.crt;
                ssl_certificate_key /proxy/s3.key;
                proxy_pass garage:3900;
              }
            }
            """);
    }

    private static void Readable(string folder, params string[] files)
    {
        if (OperatingSystem.IsWindows()) return;

        File.SetUnixFileMode(folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute |
                                     UnixFileMode.GroupRead | UnixFileMode.GroupExecute | UnixFileMode.OtherRead | UnixFileMode.OtherExecute);

        foreach (var file in files) File.SetUnixFileMode(file, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead);
    }

    private (PgBackRestTestStack Stack, AlexandriaDatabase Database) StackWithBackups()
    {
        var stack = NewStack();
        var database = stack.Start();
        Setup(stack).Run(Pg().ReadStack(database, _token),
            new BackupSetupRequest { Folder = stack.BackupFolder, EncryptLocal = true, Passphrase = BackupPassphrase.Generate() }, null, _token);

        return (stack, stack.Current(database));
    }

    private PgBackRestTestStack NewStack(bool storage = false)
    {
        var stack = new PgBackRestTestStack(_runner, Path.Combine(_root, "stack-" + _stacks.Count), storage ? _storage : null, _token);
        _stacks.Add(stack);

        return stack;
    }

    private RestoreResult Restore(AlexandriaDatabase database, RestorePoint point) => NewRestore().Run(database, point, null, _token);

    private DatabaseRestore NewRestore() => new(Pg(), new RestoreDocker(_runner), new UpgradeDocker(_runner), TimeProvider.System);

    private BackupRecovery Recovery(PgBackRestTestStack stack) => new(Pg(), Setup(stack), NewRestore(), TimeProvider.System);

    private BackupSetup Setup(PgBackRestTestStack stack) => new(Pg(), new BackupFolders { Default = stack.BackupFolder }, TimeProvider.System);

    private PgBackRestDocker Pg() => new(_runner);
}
