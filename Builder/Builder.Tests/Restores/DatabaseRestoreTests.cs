using System.Text.Json;
using AwesomeAssertions;
using Builder.Backups;
using Builder.Backups.Files;
using Builder.Backups.Models;
using Builder.Backups.PgBackRest.Models;
using Builder.Backups.Schedule;
using Builder.Backups.Status;
using Builder.Common;
using Builder.Configuration;
using Builder.Restores;
using Builder.Restores.Models;
using Builder.Restores.Services;
using Builder.Tests.Backups;
using Builder.Tests.Backups.PgBackRest;
using Builder.Tests.Upgrades;
using Builder.Updates.Models;
using Builder.Updates.Services;
using NSubstitute;

namespace Builder.Tests.Restores;

public sealed class DatabaseRestoreTests : IDisposable
{
    private static readonly RestorePoint Latest = new() { Kind = RestorePointKind.Latest };

    private readonly string _root = Directory.CreateTempSubdirectory("builder-restore-").FullName;
    private readonly List<string> _steps = [];
    private readonly FakePgBackRestDocker _backups = new();
    private readonly FakeRestoreDocker _docker;
    private readonly FakeUpgradeDocker _stack;
    private readonly CancellationToken _token = TestContext.Current.CancellationToken;

    public DatabaseRestoreTests()
    {
        _docker = new FakeRestoreDocker(_steps);
        _stack = new FakeUpgradeDocker(new FakeBackupDocker()) { OnStep = _steps.Add };
        _backups.Settings = new BackupSettings { Stanza = "alexandria-local", LocalEncrypted = false, S3 = true, SetUpAt = DateTimeOffset.UnixEpoch };
        _backups.Saved.Add(("20261209-000000F", "full", 1, 1_765_000_000));
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public void Run_latest_keepsACopyGivesBackThePasswordsAndBacksUpAfterwards()
    {
        var result = Run(Latest);

        _steps.Should().Equal("read passwords", "stop api nginx", "stop db-1", "keep copy", "pgbackrest restore", "start database",
            "apply passwords", "report", "mark timeline", "start api nginx");
        _docker.PasswordHashes.Should().Be(_stack.PasswordHashes);
        _backups.Steps.Should().EndWith(["archiving on in db-1", "restart database", "create stanza", "check", "full backup into 1",
            "full backup into 2"]);
        result.KeptVolume.Should().MatchRegex("^data-before-restore-\\d{8}T\\d{6}Z$");
        result.Rows.Should().Be(3);
        result.Warnings.Should().ContainSingle().Which.Should().Be(RestoreText.FilesMayDiffer);
    }

    [Fact]
    public void Run_newerMigrationThanTheSourceKnows_putsThePreviousDatabaseBack()
    {
        _docker.Restored = _docker.Restored with { LatestMigration = "20270101000000_Future" };

        var run = () => Run(Latest);

        run.Should().Throw<RestoreException>().WithMessage("*newer version of Alexandria*put back and runs again.");
        _steps.Should().EndWith(["report", "stop db-1", "copy back", "start database", "start api nginx"]).And.NotContain("mark timeline");
        _backups.Steps.Should().NotContain(["archiving on in db-1", "full backup into 1"]);
    }

    [Fact]
    public void Run_failsBeforeTheCopy_startsTheUntouchedDatabaseWithoutCopyingBack()
    {
        _docker.FailOn = "keep copy";

        var run = () => Run(Latest);

        run.Should().Throw<RestoreException>().WithMessage("keep copy failed. The database was not changed.");
        _steps.Should().EndWith(["keep copy", "start database", "start api nginx"]).And.NotContain("copy back");
    }

    [Fact]
    public void Run_backupsOfAnotherPostgresVersion_changeNothing()
    {
        _backups.BackupsPostgresMajor = 17;

        var run = () => Run(Latest);

        run.Should().Throw<RestoreException>().WithMessage("*Postgres 17*");
        _steps.Should().BeEmpty();
    }

    [Fact]
    public void Run_notEnoughSpaceForTheCopy_changesNothing()
    {
        _docker.Free = 1000;

        var run = () => Run(Latest);

        run.Should().Throw<RestoreException>().WithMessage("Not enough free space*");
        _steps.Should().BeEmpty();
    }

    [Fact]
    public void Run_noRegularBackups_refusesAnythingButADump()
    {
        _backups.Settings = null;

        var run = () => Run(Latest);

        run.Should().Throw<RestoreException>().WithMessage("*not set up*");
    }

    [Fact]
    public void Run_failedBackupAfterwards_isAWarningNotAFailure()
    {
        _backups.FailOn = "check";

        var result = Run(Latest);

        result.Warnings.Should().Contain(warning => warning.Contains("full backup after it failed"));
        _steps.Should().NotContain("copy back");
    }

    // The restored database may already have sent changes, so putting the previous one back would clash with them
    [Fact]
    public void Run_archivingFailsToStartAgain_keepsTheRestoredDatabaseAndWarns()
    {
        _backups.FailOn = "restart database";

        var result = Run(Latest);

        _steps.Should().NotContain("copy back").And.EndWith("start api nginx");
        _backups.Steps.Should().NotContain("full backup into 1");
        result.Warnings.Should().Contain(warning => warning.Contains("did not start again"));
    }

    [Fact]
    public void Run_backupAfterwards_isReportedForTheAdminPage()
    {
        _backups.WorkingDirectory = _root;
        var runner = Substitute.For<IProcessRunner>();
        runner.Run(default!, default, _token).ReturnsForAnyArgs(new ProcessResult(1, string.Empty, "Failed to connect to bus"));
        var reporter = new BackupStatusReporter(_backups, new BackupSchedule(runner, _root, ["/opt/Builder"]), TimeProvider.System);

        new DatabaseRestore(_backups, _docker, _stack, TimeProvider.System, reporter)
            .Run(FakeBackupDocker.Local with { ContainerId = "db-1", Running = false }, Latest, null, _token);

        BackupStatusFile.Read(BackupStatusFile.PathFor(_root, "alexandria-local"))!.LastRun
            .Should().Match<BackupStatusRun>(run => run.Kind == BackupKind.Full && run.Outcome == BackupOutcome.Succeeded);
    }

    [Fact]
    public void SourceFolder_builderInstallation_isTheSavedCheckout()
    {
        var source = Path.Combine(_root, "source");
        var migrations = Directory.CreateDirectory(Path.Combine(source, "Backend", "Alexandria.Data", "Migrations")).FullName;
        File.WriteAllText(Path.Combine(migrations, "20261201000000_Latest.cs"), string.Empty);
        var config = new InstallationConfig { SchemaVersion = 2, ProjectName = "test", InstallPath = _root, SourceRoot = source };
        File.WriteAllText(Path.Combine(_root, "alexandria-config.json"), JsonSerializer.Serialize(config, AlexandriaJsonContext.Default.InstallationConfig));

        MigrationCheck.FromSource(MigrationCheck.SourceFolder(_root)).Should().Be("20261201000000_Latest");
        MigrationCheck.SourceFolder(source).Should().Be(source);
    }

    [Fact]
    public void Run_dumpWithOtherRows_putsThePreviousDatabaseBack()
    {
        var folder = WriteDump(FakeBackupDocker.With(("public.Files", 4), ("public.Tags", 0)));

        var run = () => Run(new RestorePoint { Kind = RestorePointKind.Dump, DumpFolder = folder });

        run.Should().Throw<RestoreException>().WithMessage("*does not match*");
        _steps.Should().Contain("copy back");
        _backups.Steps.Should().Equal("archiving off", "restart database");
    }

    [Fact]
    public void Run_dump_pausesArchivingUntilItStandsAndBacksUpAfterwards()
    {
        var result = Run(new RestorePoint { Kind = RestorePointKind.Dump, DumpFolder = WriteDump(_docker.Restored) });

        _steps.Should().Equal("read passwords", "stop api nginx", "stop db-1", "keep copy", "start database", "load dump", "report",
            "start api nginx");
        _backups.Steps.Should().StartWith(["archiving off", "restart database", "archiving on in db-1", "restart database"])
            .And.EndWith(["full backup into 1", "full backup into 2"]);
        result.Warnings.Should().ContainSingle();
    }

    [Fact]
    public void Run_dumpIntoADatabaseThatDoesNotArchive_leavesArchivingAlone()
    {
        _backups.Archiving = false;

        Run(new RestorePoint { Kind = RestorePointKind.Dump, DumpFolder = WriteDump(_docker.Restored) });

        _backups.Steps.Should().BeEmpty();
    }

    // A broken database cannot answer, but the apps beside it still have to stop while it is replaced
    [Fact]
    public void Run_stoppedDatabase_restoresWithoutItsPasswordsAndStopsTheApps()
    {
        Run(Latest, running: false);

        _steps.Should().Equal("stop api nginx", "stop db-1", "keep copy", "pgbackrest restore", "start database", "report", "mark timeline",
            "start api nginx");
    }

    [Fact]
    public void Run_stoppedDatabaseFails_putsItBackStopped()
    {
        _docker.FailOn = "report";

        var run = () => Run(Latest, running: false);

        run.Should().Throw<RestoreException>();
        _steps.Should().EndWith(["report", "stop db-1", "copy back", "start api nginx"]);
    }

    // Going back later would replace what was restored
    [Fact]
    public void Run_updateWasCutOff_isRefusedBeforeAnythingStops()
    {
        new UpdateFolder(_root).Save(new UpdateRecord
        {
            Phase = UpdatePhase.Switching, Project = "p", From = "0.1.0", To = "0.2.0", StartedAt = DateTimeOffset.UnixEpoch, HelperImage = "image", Services = [],
        });

        var run = () => new DatabaseRestore(_backups, _docker, _stack, TimeProvider.System).Run(FakeBackupDocker.Local with { Folder = _root }, Latest, null, _token);

        run.Should().Throw<BackupException>().WithMessage("*cut off*");
        _steps.Should().BeEmpty();
    }

    private RestoreResult Run(RestorePoint point, bool running = true) =>
        new DatabaseRestore(_backups, _docker, _stack, TimeProvider.System)
            .Run(FakeBackupDocker.Local with { ContainerId = "db-1", Running = running }, point, null, _token);

    private string WriteDump(DatabaseSnapshot snapshot)
    {
        var folder = Path.Combine(_root, "dump");
        var dump = Path.Combine(_root, "database.dump");
        Directory.CreateDirectory(folder);
        File.WriteAllText(dump, "dump");
        BackupFiles.WriteArchive(folder, dump, new BackupManifest
        {
            Project = "alexandria-local",
            PostgresVersion = "18.7",
            LatestMigration = "20261201000000_Latest",
            CreatedAt = DateTimeOffset.UnixEpoch,
            BuilderVersion = "test",
            Tables = snapshot.Tables,
        });
        BackupFiles.WriteChecksums(folder);

        return folder;
    }
}
