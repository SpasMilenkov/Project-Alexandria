using System.Diagnostics;
using AwesomeAssertions;
using Builder.Backups.Commands;
using Builder.Backups.Files;
using Builder.Backups.Models;
using Builder.Backups.PgBackRest.Models;
using Builder.Backups.PgBackRest.Services;
using Builder.Backups.Schedule;
using Builder.Backups.Status;
using Builder.Common;
using Builder.Restores.Services;
using Builder.SystemCheck;
using Builder.Tests.Backups.PgBackRest;
using Builder.Tests.Restores;
using NSubstitute;

namespace Builder.Tests.Backups.Commands;

public sealed class DatabaseBackupCommandTests : IDisposable
{
    private static readonly AlexandriaDatabase Dev = FakeBackupDocker.Local with { ContainerId = "2", Project = "alexandria-dev" };

    private readonly string _root = Directory.CreateTempSubdirectory("builder-backup-command-").FullName;
    private readonly ISystemChecker _checker = Substitute.For<ISystemChecker>();
    private readonly FakeBackupDocker _docker = new();
    private readonly FakePgBackRestDocker _pgBackRest = new();
    private readonly FakeRestoreDocker _restore = new([]);
    private readonly StringWriter _output = new();
    private readonly StringWriter _errors = new();

    public DatabaseBackupCommandTests() => _checker.GetDockerContextError().Returns((string?)null);

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public void Run_oneDatabase_needsNoProject()
    {
        Run(new BackupRequest()).Should().Be(0);

        _output.ToString().Should().Contain("Backup saved and tested: ").And.Contain("3 rows in 2 tables").And.Contain("Uploaded files are not included");
        _errors.ToString().Should().BeEmpty();
    }

    [Fact]
    public void Run_severalDatabases_asksForAProjectInsteadOfGuessing()
    {
        _docker.Databases = [Dev, FakeBackupDocker.Local];

        Run(new BackupRequest()).Should().Be(1);

        _errors.ToString().Should().Contain("--project").And.Contain("alexandria-dev, alexandria-local");
        _docker.Dumps.Should().Be(0);
    }

    [Fact]
    public void Run_chosenProject_isTheOneBackedUp()
    {
        _docker.Databases = [Dev, FakeBackupDocker.Local];

        Run(new BackupRequest { Project = "alexandria-dev" }).Should().Be(0);

        Directory.GetDirectories(Path.Combine(_root, "backups")).Should().ContainSingle()
            .Which.Should().Contain("alexandria-dev-");
    }

    [Fact]
    public void Run_regularBackupNotSetUp_saysWhere()
    {
        Run(new BackupRequest { Kind = BackupKind.Full }).Should().Be(1);

        _errors.ToString().Should().Contain("not set up");
    }

    [Fact]
    public void Run_stoppedDatabase_failsWithItsReason()
    {
        _docker.Databases = [FakeBackupDocker.Local with { Running = false }];

        Run(new BackupRequest()).Should().Be(1);

        _errors.ToString().Should().Contain("not running");
    }

    [Fact]
    public void Run_scheduledBackup_reportsItForTheAdminPage()
    {
        SetUpRegularBackups();

        Run(new BackupRequest { Automatic = true }).Should().Be(0);

        var status = Status()!;
        status.LastRun.Should().Match<BackupStatusRun>(run => run.Outcome == BackupOutcome.Succeeded && run.Kind == BackupKind.Full && run.Automatic);
        status.Copies.Should().ContainSingle().Which.LastBackupAt.Should().NotBeNull();
        status.Schedule!.NextRunAt.Should().BeCloseTo(DateTimeOffset.UtcNow.AddDays(1), TimeSpan.FromMinutes(1));
        _output.ToString().Should().NotContain("Warning");
    }

    // A failed scheduled backup is exactly what the admin page has to show
    [Fact]
    public void Run_failedBackup_isReportedWithItsOutcome()
    {
        SetUpRegularBackups();
        _pgBackRest.FailOn = "full backup into 1";

        Run(new BackupRequest { Kind = BackupKind.Full }).Should().Be(1);

        Status()!.LastRun!.Outcome.Should().Be(BackupOutcome.Failed);
    }

    [Fact]
    public void Run_stoppedBackupContainer_isReportedAsAStoppedStack()
    {
        SetUpRegularBackups();
        _docker.Databases = [FakeBackupDocker.Local with { Running = false }];

        Run(new BackupRequest { Automatic = true }).Should().Be(1);

        Status()!.LastRun!.Outcome.Should().Be(BackupOutcome.StackStopped);
    }

    // A drop in the window a failed log read missed must still be found by the next report
    [Fact]
    public void Report_logReadFailed_looksAgainFromTheSameStart()
    {
        SetUpRegularBackups(setUpAt: DateTimeOffset.UtcNow.AddHours(-2));
        _pgBackRest.DroppedChange = DateTimeOffset.UtcNow.AddHours(-1);
        _pgBackRest.LogsUnreadable = true;

        Reporter().Report(FakeBackupDocker.Local, null, TestContext.Current.CancellationToken).Should().BeNull();
        Status()!.ChangesDroppedAt.Should().BeNull();

        _pgBackRest.LogsUnreadable = false;
        Reporter().Report(FakeBackupDocker.Local, null, TestContext.Current.CancellationToken).Should().BeNull();

        Status()!.ChangesDroppedAt.Should().Be(_pgBackRest.DroppedChange);
    }

    [Fact]
    public void Report_reportInAnUnknownShape_isAWarningNotAFailure()
    {
        SetUpRegularBackups();
        _pgBackRest.FailOn = "info";
        _pgBackRest.Failure = new KeyNotFoundException("The given key 'stop' was not present.");

        var warning = Reporter().Report(FakeBackupDocker.Local, null, TestContext.Current.CancellationToken);

        warning.Should().Contain("admin page was not told").And.Contain("'stop'");
    }

    [Fact]
    public void RunReported_backupStartedByHand_replacesAnEarlierFailure()
    {
        SetUpRegularBackups();
        _pgBackRest.FailOn = "full backup into 1";
        Run(new BackupRequest { Kind = BackupKind.Full }).Should().Be(1);
        _pgBackRest.FailOn = null;
        var warnings = new List<string>();
        var regular = new RegularBackup(_pgBackRest);

        Reporter().RunReported(FakeBackupDocker.Local, BackupKind.Incremental,
            () => regular.Run(FakeBackupDocker.Local, BackupKind.Incremental, null, TestContext.Current.CancellationToken), warnings,
            TestContext.Current.CancellationToken);

        Status()!.LastRun.Should().Match<BackupStatusRun>(run => run.Outcome == BackupOutcome.Succeeded && run.Kind == BackupKind.Incremental && !run.Automatic);
        warnings.Should().BeEmpty();
    }

    [Fact]
    public void Run_scheduledBackup_testsTheRestoreOnlyEveryTwoWeeks()
    {
        SetUpRegularBackups();

        Run(new BackupRequest { Automatic = true }).Should().Be(0);
        Run(new BackupRequest { Automatic = true }).Should().Be(0);

        _pgBackRest.Steps.Count(step => step.StartsWith("test restore", StringComparison.Ordinal)).Should().Be(1);
        Status()!.LastTestRestoreAt.Should().BeCloseTo(DateTimeOffset.UtcNow, TimeSpan.FromMinutes(1));
    }

    // A nonzero exit would make the timer retry, which backs up again instead of only testing
    [Fact]
    public void Run_scheduledTestFails_keepsTheBackupAndReportsTheTestOnItsOwn()
    {
        SetUpRegularBackups();
        _pgBackRest.FailOn = "test restore from 1";

        Run(new BackupRequest { Automatic = true }).Should().Be(0);

        var status = Status()!;
        status.LastRun!.Outcome.Should().Be(BackupOutcome.Succeeded);
        status.TestRestoreFailedAt.Should().NotBeNull();
        status.LastTestRestoreAt.Should().BeNull();
        _output.ToString().Should().Contain("The test restore failed");
    }

    [Fact]
    public void Run_testAfterAFailure_clearsIt()
    {
        SetUpRegularBackups();
        Run(new BackupRequest { Kind = BackupKind.Full }).Should().Be(0);
        _pgBackRest.FailOn = "test restore from 1";
        Run(new BackupRequest { TestRestore = true }).Should().Be(1);
        _pgBackRest.FailOn = null;

        Run(new BackupRequest { TestRestore = true }).Should().Be(0);

        Status()!.TestRestoreFailedAt.Should().BeNull();
        _errors.ToString().Should().Contain("The test restore failed");
    }

    [Fact]
    public void Run_testCannotStart_isNotReportedAsAFailedTest()
    {
        SetUpRegularBackups();
        Run(new BackupRequest { Kind = BackupKind.Full }).Should().Be(0);
        _restore.Free = 0;

        Run(new BackupRequest { TestRestore = true }).Should().Be(1);

        var status = Status()!;
        status.TestRestoreFailedAt.Should().BeNull();
        status.LastTestRestoreAt.Should().BeNull();
        _errors.ToString().Should().Contain("The test restore could not run").And.Contain("Not enough free space");
    }

    [Fact]
    public void Run_testCannotStartAfterAFailure_keepsTheFailure()
    {
        SetUpRegularBackups();
        Run(new BackupRequest { Kind = BackupKind.Full }).Should().Be(0);
        _pgBackRest.FailOn = "test restore from 1";
        Run(new BackupRequest { TestRestore = true }).Should().Be(1);
        _pgBackRest.FailOn = null;
        _restore.Free = 0;

        Run(new BackupRequest { TestRestore = true }).Should().Be(1);

        Status()!.TestRestoreFailedAt.Should().NotBeNull();
    }

    private void SetUpRegularBackups(DateTimeOffset? setUpAt = null)
    {
        _pgBackRest.WorkingDirectory = _root;
        _pgBackRest.Settings = new BackupSettings
        {
            Stanza = "alexandria-local",
            LocalEncrypted = true,
            S3 = false,
            SetUpAt = setUpAt ?? DateTimeOffset.UtcNow,
        };
    }

    private BackupStatusReporter Reporter() =>
        new(_pgBackRest, new BackupSchedule(new NoSystemd(), _root, ["/opt/Builder"]), TimeProvider.System);

    private int Run(BackupRequest request)
    {
        var folders = new BackupFolders
        {
            Default = Path.Combine(_root, "backups"),
            Work = Path.Combine(_root, "work"),
            FreeBytes = _ => long.MaxValue,
        };

        var regular = new RegularBackup(_pgBackRest);
        var test = new TestRestore(_pgBackRest, _restore, regular);

        return new DatabaseBackupCommand(_checker, _docker, folders, TimeProvider.System, regular, Reporter(), test)
            .Run(request, _output, _errors, TestContext.Current.CancellationToken);
    }

    private BackupStatus? Status() => BackupStatusFile.Read(BackupStatusFile.PathFor(_root, FakeBackupDocker.Local.Project));

    // As on a machine with cron only, where an automatic run is the only sign of a schedule.
    private sealed class NoSystemd : IProcessRunner
    {
        public ProcessResult Run(ProcessStartInfo startInfo, TimeSpan timeout, CancellationToken cancellationToken,
            Action<string>? onStandardOutput = null, Action<string>? onStandardError = null, bool captureOutput = true) =>
            new(1, string.Empty, "Failed to connect to bus");
    }
}
