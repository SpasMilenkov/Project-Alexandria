using System.Globalization;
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
    private readonly string _root = Directory.CreateTempSubdirectory("builder-pgbackrest-runtime-").FullName;
    private readonly string _storage = "builder-pgbackrest-s3-" + Guid.NewGuid().ToString("N")[..12];
    private readonly ProcessRunner _runner = new();
    private readonly List<PgBackRestTestStack> _stacks = [];
    private readonly CancellationToken _token = TestContext.Current.CancellationToken;

    public void Dispose()
    {
        if (Environment.GetEnvironmentVariable("ALEXANDRIA_BUILDER_DOCKER_TESTS") == "1")
        {
            foreach (var stack in _stacks) stack.Remove();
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

    private PgBackRestTestStack NewStack(bool storage = false)
    {
        var stack = new PgBackRestTestStack(_runner, Path.Combine(_root, "stack-" + _stacks.Count), storage ? _storage : null, _token);
        _stacks.Add(stack);

        return stack;
    }

    private RestoreResult Restore(AlexandriaDatabase database, RestorePoint point) => NewRestore().Run(database, point, null, _token);

    private DatabaseRestore NewRestore() => new(Pg(), new RestoreDocker(_runner), new UpgradeDocker(_runner), TimeProvider.System);

    private BackupSetup Setup(PgBackRestTestStack stack) => new(Pg(), new BackupFolders { Default = stack.BackupFolder }, TimeProvider.System);

    private PgBackRestDocker Pg() => new(_runner);
}
